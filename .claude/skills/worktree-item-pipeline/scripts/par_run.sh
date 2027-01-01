#!/usr/bin/env bash
# usage: par_run.sh <worktree> <P> <outfile> '<command template with {}>' key [key...]
# Runs the template once per key ({} becomes "$1", the key as one quoted argument; write {} unquoted in the template),
# P at a time, inside <worktree>.
#   example: par_run.sh "$WT" 3 /tmp/item7.txt 'npx tsx --test {}' src/lib/a.test.ts src/lib/b.test.ts
# A per-key lock ($TMPDIR/par_run_locks/<key>) stops two worktrees running the SAME test at once when tests
# share on-disk state (save files, ports, a dev DB); a lock older than RUN_TIMEOUT+90 s counts as stale: use one
# RUN_TIMEOUT for every run that shares keys. Refuses the main checkout (stale caches there made
# every debug-mode test hang for an hour) unless PAR_ALLOW_MAIN=1: git tells it from a linked worktree, so a separate
# clone is refused too. A folder outside git runs, unless MAIN names it.
# A key whose lock stays held for PAR_LOCK_WAIT seconds (default 1800) is not run: its line says rc=75 lock-timeout.
# Logs and locks go under $TMPDIR, default the client's temp folder. A lock records its holder's pid and is taken
# over at once when that pid is gone; a waiting run says who holds it every 30 s.
# Output: one line per key "<key> rc=<exit> err=<error-marker lines> t=<s>" and a final "DONE <green>/<keys> green", which is
# printed too. rc=missing = no result: the run of that key was killed, or never started because another one was.
# Exit: 0 every key green | 1 a key is red or has no result | 2 nothing ran: no keys, main checkout refused, VERDICT_ERROR_RE
# is no valid pattern, or <outfile> is no regular file that can be written (it is read back for the count).
# Green = rc=0 and err=0. Error markers: VERDICT_ERROR_RE (empty = none). Timeout per run: RUN_TIMEOUT (300).
set -uo pipefail
wt=${1:?worktree}; P=${2:?parallel}; out=${3:?outfile}; tmpl=${4:?command template}; shift 4
[ "$#" -gt 0 ] || { echo "par_run: no keys given" >&2; exit 2; }
is_main_checkout() {
  local dirs
  # The git dir of a main checkout is the common one; a linked worktree has its own below it. Outside git: no answer.
  if dirs=$(git -C "$wt" rev-parse --path-format=absolute --git-dir --git-common-dir 2>/dev/null); then
    [ "${dirs%%$'\n'*}" = "${dirs#*$'\n'}" ] && return 0
  fi
  [ -n "${MAIN:-}" ] && [ "$(cd "$wt" 2>/dev/null && pwd -P)" = "$(cd "$MAIN" && pwd -P)" ]
}
if [ -z "${PAR_ALLOW_MAIN:-}" ] && is_main_checkout; then
  echo "par_run: refusing the main checkout ($wt): pass a linked worktree (PAR_ALLOW_MAIN=1 overrides, for example for a separate clone)" >&2; exit 2
fi
printf '' | grep -qE -- "${VERDICT_ERROR_RE:-}"
[ $? -lt 2 ] || { echo "par_run: VERDICT_ERROR_RE is not a valid regular expression: /$VERDICT_ERROR_RE/" >&2; exit 2; }
tmp=${TMPDIR:-/tmp/claude}
. "$(dirname "${BASH_SOURCE[0]}")/lock.sh"
logd=$tmp/par_run_logs/$(basename "$wt"); mkdir -p "$logd" "$tmp/par_run_locks"
# tree_pids and kill_tree are copies of those in repeat_run.sh (skill flake-triage), since each skill is installed on its
# own: change all three.
# The processes of a tree, one line each: PID and, in Git Bash, Windows PID. Git Bash's ps lists PID, PPID, PGID and WINPID
# first, after a status letter on some lines (S for a stopped process), native programs (node) started from its shells
# included.
tree_pids() {
  if [ -r "/proc/$$/winpid" ]; then ps; else ps -eo pid=,ppid=; fi | awk -v root="$1" '
    { offset = ($1 ~ /^[0-9]+$/) ? 0 : 1; pid = $(1 + offset) }
    pid ~ /^[0-9]+$/ { parent[pid] = $(2 + offset); windows_pid[pid] = $(4 + offset) }
    END { for (pid in parent) {
      above = pid
      for (step = 0; step < 64 && above != root && (above in parent); step++) above = parent[above]
      if (above == root) print pid, windows_pid[pid]
    } }'
}

# Stops a process and everything it started. On Windows (Git Bash/MSYS) a plain kill misses native programs such as node
# or npx, so each process's Windows tree goes too (taskkill /T). That tree alone is not enough: Windows does not see a
# native grandchild under timeout and bash -c as part of it, so the list follows the shell's own parent links. All are
# frozen first, so a shell cannot start its next command meanwhile, and listed again for what started just before that.
# The number of programs this starts does not grow with the tree: each start is slow on a loaded Windows PC. A signal
# handler ignores further signals before it calls this: one to the whole process group would end the listing.
kill_tree() {
  local pid windows_pid pids=() windows_arguments=()
  kill -STOP $(tree_pids "$1" | cut -d' ' -f1) 2> /dev/null
  while read -r pid windows_pid; do
    pids+=("$pid")
    [ -n "$windows_pid" ] && windows_arguments+=(/PID "$windows_pid")
  done < <(tree_pids "$1")
  [ "${#windows_arguments[@]}" -gt 0 ] && MSYS_NO_PATHCONV=1 taskkill /T /F "${windows_arguments[@]}" > /dev/null 2>&1
  [ "${#pids[@]}" -gt 0 ] || return 0
  kill "${pids[@]}" 2> /dev/null
  kill -CONT "${pids[@]}" 2> /dev/null
}

# Runs a command and passes its exit code on; told to stop (by timeout, at the limit) it ends everything the command
# started. timeout alone signals only its own process group: what runs below a nested timeout goes on, and once the
# programs above it are gone nothing leads to it any more. The command gets a process group of its own (set -m), so that
# signal does not end them before the walk. One that ignores the stop is killed after 8 s. Not found on Windows: what runs
# below a timeout in a Git Bash that a Windows program (node) of the command started; heavy.mjs ends that too.
run_stoppable() {
  set -m
  (exec "$@") &
  local job=$!
  trap 'trap "" TERM INT HUP; kill_tree "$job"; for _ in {1..80}; do kill -0 "$job" 2> /dev/null || exit 124; sleep 0.1; done; kill -KILL -- "-$job"; exit 124' TERM INT HUP
  wait "$job"
}

# The count at the end reads the outfile back: /dev/stdout would wait for its own output for ever.
if [[ $out == /dev/std* || $out == /dev/fd/* ]] || ! : > "$out" || [ ! -f "$out" ]; then
  echo "par_run: <outfile> must be a regular file that can be written, it is read back for the count: $out" >&2; exit 2
fi
jobs=$(mktemp); printf '%s\n' "$@" > "$jobs"
run_one() {
  key=$1; wt=$2; out=$3; logd=$4; tmpl=$5; tmp=$6
  # The checksum of the full key keeps "a b" and "a_b" (same sanitized text) in different log and lock names.
  name=$(printf '%s' "$key" | tr -c 'A-Za-z0-9._-' '_')-$(printf '%s' "$key" | cksum | cut -d' ' -f1)
  lock=$tmp/par_run_locks/$name
  # Stale = older than one run can last (timeout + kill grace + margin), not a fixed 15 minutes.
  if ! acquire_lock "$lock" $(( ${RUN_TIMEOUT:-300} + 30 + 60 )) "${PAR_LOCK_WAIT:-1800}" 3 "par_run $key"; then
    echo "$key rc=75 err=0 t=0 log=lock-timeout" >> "$out"
    return 0
  fi
  # This run created the lock: remove it on any exit (a killed or failed run included).
  trap 'release_lock "$lock"' EXIT
  # The key travels as $1, never inside the code string: spaces and shell metacharacters in it stay plain text.
  cmd=${tmpl//\{\}/\"\$1\"}
  t0=$(date +%s)
  # The lock is released only when everything the run started has ended; the grace of 30 s is for that on a loaded PC.
  (cd "$wt" && timeout --kill-after=30 "${RUN_TIMEOUT:-300}" bash -c 'run_stoppable "$@"' _ bash -c "$cmd" _ "$key" < /dev/null > "$logd/$name.log" 2>&1)
  rc=$?
  trap - EXIT; release_lock "$lock"
  err=0
  if [ -n "${VERDICT_ERROR_RE:-}" ]; then
    err=$(sed 's/\x1b\[[0-9;]*m//g; s/\r$//' "$logd/$name.log" | grep -cE -- "$VERDICT_ERROR_RE")
  fi
  echo "$key rc=$rc err=$err t=$(( $(date +%s) - t0 )) log=$logd/$name.log" >> "$out"
}
export -f run_one tree_pids kill_tree run_stoppable acquire_lock release_lock lock_owner_epoch lock_is_stale steal_stale_lock
export announce_every
tr '\n' '\0' < "$jobs" | xargs -0 -P "$P" -I{KEY} bash -c 'run_one "$@"' _ {KEY} "$wt" "$out" "$logd" "$tmpl" "$tmp"
# xargs hands out no further key once a run was killed, so count the lines per key (a key can be given twice).
missing=$({ sed 's/^/R/' "$out"; sed 's/^/K/' "$jobs"; } | awk '
  { key = substr($0, 2) }
  /^R/ { if (sub(/ rc=[0-9]+ err=[0-9]* t=[0-9]+ log=.*/, "", key)) results[key]++; next }
  results[key]-- <= 0 { print key " rc=missing err=0 t=0 log=none" }')
[ -n "$missing" ] && printf '%s\n' "$missing" >> "$out"
total=$(grep -c '' "$jobs"); green=$(grep -cE ' rc=0 err=0 t=[0-9]+ log=' "$out")
rm -f "$jobs"
echo "DONE ${green:-0}/$total green" | tee -a "$out"
[ "${green:-0}" -eq "$total" ]

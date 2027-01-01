#!/usr/bin/env bash
# usage: verdict.sh [-t seconds] [-e error_regex] [-p required_pass_regex] [-l logfile] [-z] -- cmd [args...]
# Runs cmd bounded (timeout, stdin from /dev/null), logs to a file, strips ANSI codes and the CR of Windows line ends, and judges:
#   FAIL if exit != 0 (124/137 = hung, killed), if error_regex matches a line, or if
#   required_pass_regex is given and does not match (e.g. '^([^[:space:]]+[[:space:]])?fail 0$' for node --test, or a
#   test count), or if the log says no tests ran (ZERO_TESTS_RE: '# tests 0', 'ℹ tests 0', 'Ran 0 tests',
#   'collected 0 items', 'no tests found', 'No test matches the given testcase filter', ...),
#   unless another line reports a positive pass count (POSITIVE_PASS_RE): a run over several packages can print
#   "0 passed" for an empty one and "12 passed" for the rest.
#   -z allows a run with 0 tests (a command that is not a test runner).
# Prints one line: VERDICT PASS|FAIL (<reason>) log=<path>   and exits 0 (PASS) / 1 (FAIL) / 2 (usage, a log that
# cannot be written, or a pattern that is not a valid regular expression; the command did not run).
# Without -l the log goes to ${TMPDIR:-/tmp}/claude/logs (this client's temp folder). -l creates its folder.
# In Git Bash <path> is printed in the C:/ form, which file tools and PowerShell open too.
# Defaults: -t ${VERDICT_TIMEOUT:-300}, -e "${VERDICT_ERROR_RE}" (empty = no marker check).
set -uo pipefail
t=${VERDICT_TIMEOUT:-300}; err=${VERDICT_ERROR_RE:-}; pass=""; log=""; allow_zero=0
# Totals that mean "nothing ran" in common runners. "0 passed;" is left out: cargo prints it for every target without
# tests; so is "no tests to run": go test prints it for every package a -run filter does not match.
# node --test marks its totals with "#" (tap reporter) or "ℹ" (spec reporter, on Node 24 also the default when the output
# goes to a file). The mark is matched as any one word: grep counts "ℹ" as a letter in a UTF-8 locale and as three bytes
# in the C locale.
ZERO_TESTS_RE='^([^[:space:]]+[[:space:]])?tests 0$|Tests:[[:space:]]+0 total|^Ran 0 tests|collected 0 items|no tests? (found|ran|are available|is available|match(es|ed) the (given testcase )?filter)|no test files found|(^|[^0-9.])0 (tests? )?(passing|passed)([^;]|$)'
POSITIVE_PASS_RE='^([^[:space:]]+[[:space:]])?pass [1-9]|(^|[^0-9.])[1-9][0-9]* (tests? )?(passing|passed)|Passed:[[:space:]]+[1-9]'
usage() { echo "usage: verdict.sh [-t s] [-e re] [-p re] [-l log] [-z] -- cmd..." >&2; exit 2; }
while [ $# -gt 0 ]; do
  case $1 in
    -t) t=${2:-}; shift 2 || usage ;;
    -e) err=${2:-}; shift 2 || usage ;;
    -p) pass=${2:-}; shift 2 || usage ;;
    -l) log=${2:-}; shift 2 || usage ;;
    -z) allow_zero=1; shift ;;
    --) shift; break ;;
    *) usage ;;
  esac
done
[ $# -gt 0 ] || { echo "verdict.sh: no command" >&2; exit 2; }
[[ $t =~ ^[0-9]+([.][0-9]+)?[smhd]?$ ]] || { echo "verdict.sh: not a time limit in seconds: '$t'" >&2; exit 2; }
# grep exits 2 for a pattern it cannot read; after the run that would look like "no match" and switch the check off.
for re in "$err" "$pass"; do
  printf '' | grep -qE -- "$re"
  [ $? -lt 2 ] || { echo "verdict.sh: not a valid regular expression: /$re/" >&2; exit 2; }
done
if [ -z "$log" ]; then
  log_dir="${TMPDIR:-/tmp}/claude/logs"
  mkdir -p "$log_dir" || { echo "verdict.sh: cannot create $log_dir" >&2; exit 2; }
  log=$(mktemp "$log_dir/verdict.XXXXXX.log")
else mkdir -p -- "$(dirname -- "$log")"
fi
: > "$log" || { echo "verdict.sh: cannot write the log '$log'" >&2; exit 2; }
shown=$(cygpath -m "$log" 2> /dev/null) || shown=$log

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

# The grace of 30 s is for the tree walk on a loaded PC.
timeout --kill-after=30 "$t" bash -c "$(declare -f tree_pids kill_tree run_stoppable); run_stoppable \"\$@\"" _ "$@" < /dev/null > "$log" 2>&1
rc=$?
# The cleaned copy is a file: a large log is not held in a shell variable and piped through grep up to four times.
clean="$log.clean"
trap 'rm -f "$clean"' EXIT
sed 's/\x1b\[[0-9;]*m//g; s/\r$//' "$log" > "$clean"
reason=""
if [ "$rc" -eq 124 ] || [ "$rc" -eq 137 ]; then reason="hung, killed after ${t}s"
elif [ "$rc" -ne 0 ]; then reason="exit $rc"
elif [ -n "$err" ] && grep -qE -- "$err" "$clean"; then reason="exit 0 but logged: $(grep -m1 -E -- "$err" "$clean" | cut -c1-160)"
elif [ -n "$pass" ] && ! grep -qE -- "$pass" "$clean"; then reason="exit 0 but required pass line /$pass/ missing"
elif [ "$allow_zero" -eq 0 ] && grep -qiE -- "$ZERO_TESTS_RE" "$clean" && ! grep -qiE -- "$POSITIVE_PASS_RE" "$clean"; then reason="exit 0 but 0 tests ran (pass -z if that is expected)"
fi
if [ -z "$reason" ]; then echo "VERDICT PASS (exit 0) log=$shown"; exit 0; fi
echo "VERDICT FAIL ($reason) log=$shown"
exit 1

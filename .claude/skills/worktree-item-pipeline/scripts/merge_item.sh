#!/usr/bin/env bash
# usage: MAIN=<main checkout> [BASE=main] [LOCAL_FILES="project.godot"] [MERGE_STYLE=ff|no-ff] [MERGE_MESSAGE=<no-ff commit message>] [MERGE_LOCK_WAIT=900] merge_item.sh <branch>
#   From PowerShell run it through Git Bash: $env:MAIN='<main checkout>'; & "$env:ProgramFiles\Git\bin\bash.exe" merge_item.sh <branch>
# Moves the main checkout's BASE branch to <branch> under a short global lock (seconds: never run tests inside it).
# Optimistic protocol: the caller rebases and tests OUTSIDE the lock; here we only check that <branch> already
# contains BASE and move the pointer. If someone merged meanwhile -> exit 12 (rebase, retest, retry).
# LOCAL_FILES: one path per line (newline-separated, so names with spaces work; a single path needs no newline): files with UNCOMMITTED machine-local edits in the main checkout (e.g. editor plugin hunks) that a
# fast-forward touching them would refuse to overwrite: a copy of the file and its diff are saved, the file restored,
# the merge done, and the diff re-applied and unstaged.
# Exit: 0 "MERGED <tip>" | 10 merge failed, not a git checkout, or MERGE_RACE (no-ff merge landed on a moved BASE: check it by hand) | 11 MISSING_REF (branch or base does not exist) or MERGE_BASE_FAILED |
# 12 MAIN_MOVED | 13 merged, but a local hunk did not re-apply (file reset to the committed version, paths of
# the saved copy and patch printed) | 14 LOCK_TIMEOUT (the merge lock stayed held for MERGE_LOCK_WAIT seconds; it names the holder) | 2 usage
# The lock records its holder (pid, start time) and is taken over when that pid is gone or after 600 s; a waiter says
# who holds it every 30 s. land.mjs merges into the same checkout under its own land.lock: each side takes its own lock, then
# looks at the other's and gives its own back while that one is held. Scratch files (copies, patches) go to $TMPDIR, default the client's temp folder.
set -uo pipefail
br=${1:?usage: merge_item.sh <branch>}
M=${MAIN:?set MAIN to the main checkout path}
base=${BASE:-main}
style=${MERGE_STYLE:-ff}
tmp=${TMPDIR:-/tmp/claude}
mkdir -p "$tmp"
. "$(dirname "${BASH_SOURCE[0]}")/lock.sh"
key=$(printf '%s' "$M" | cksum | cut -d' ' -f1)
# The lock lives inside the repo's common git dir: every spelling of the path and every worktree reach the same folder.
common=$(git -C "$M" rev-parse --path-format=absolute --git-common-dir 2>/dev/null) || { echo "$M is not a git checkout"; exit 10; }
lock=$common/merge_item.lock
land_lock=$common/land.lock
land_pid() { sed -n 's/.*"pid":\([0-9]*\).*/\1/p' "$land_lock/owner.json" 2>/dev/null; }
land_holds() { # a running land.mjs holds its lock; only looked at, never taken over. Its limits: 30 min, 10 min without an owner
  local pid age limit=600
  [ -d "$land_lock" ] || return 1
  pid=$(land_pid)
  [ -n "$pid" ] && limit=1800
  age=$(( $(date +%s) - $(stat -c %Y "$land_lock" 2>/dev/null || echo 0) ))
  [ "$age" -le "$limit" ] || return 1
  [ -n "$pid" ] || return 0
  # kill -0 in Git Bash does not know a Windows pid: ps -W lists those; when it fails or lists nothing, the age decides
  if [ -r "/proc/$$/winpid" ]; then
    { ps -W 2>/dev/null || true; } | awk -v pid="$pid" '{ for (i = 1; i <= 5; i++) if ($i == pid) found = 1 } END { exit !(found || NR < 2) }'
  else
    kill -0 "$pid" 2>/dev/null
  fi
}
give_up_at=$(( $(date +%s) + ${MERGE_LOCK_WAIT:-900} )); told=
while :; do
  left=$(( give_up_at - $(date +%s) )); [ "$left" -gt 0 ] || left=0
  acquire_lock "$lock" 600 "$left" 2 merge_item || { echo "LOCK_TIMEOUT: merge lock $lock not free"; exit 14; }
  land_holds || break
  release_lock "$lock"
  [ "$(date +%s)" -lt "$give_up_at" ] || { echo "LOCK_TIMEOUT: land.mjs (pid $(land_pid)) holds its lock $land_lock"; exit 14; }
  [ -n "$told" ] || echo "merge_item: waiting for land.mjs, which holds the lock $land_lock" >&2
  told=1
  sleep 1
done
trap 'release_lock "$lock"' EXIT
cd "$M" || exit 10
# A missing branch or base is no reason to rebase and retry: report it as its own error, never as MAIN_MOVED.
for ref in "$base" "$br"; do
  git rev-parse --verify --quiet "$ref^{commit}" >/dev/null || { echo "MISSING_REF $ref: no such branch or commit in $M"; exit 11; }
done
[ "$(git rev-parse --abbrev-ref HEAD)" = "$base" ] || { echo "main checkout is not on $base"; exit 10; }
before=$(git rev-parse HEAD)
git merge-base --is-ancestor "$before" "$br"; ancestor=$?
# merge-base: 0 = base is in the branch, 1 = it is not (main moved), anything else = git error
[ "$ancestor" -eq 1 ] && { echo "MAIN_MOVED"; exit 12; }
[ "$ancestor" -ne 0 ] && { echo "MERGE_BASE_FAILED: git merge-base could not compare $base and $br"; exit 11; }

saved=()
# One file per line, so a name with spaces stays whole; blank lines are skipped.
while IFS= read -r f; do
  [ -n "$f" ] || continue
  # asked per file: a list of names quotes non-ASCII ones, and a pipe into grep -q can fail on a long list
  if ! git --literal-pathspecs diff --quiet "$base" "$br" -- "$f" && ! git diff --quiet -- "$f"; then
    # a name of its own per run: what an earlier run could not re-apply must stay
    p=$tmp/merge_item_${key}_$(printf '%s' "$f" | tr -c 'A-Za-z0-9._-' '_')_$(printf '%s' "$f" | cksum | cut -d' ' -f1)_$(date +%s)_$$.patch
    # the options keep the user's settings and attributes out of the patch (a plain diff is only for reading), and the
    # file itself is copied too: a patch may not apply. A file deleted here has nothing to copy.
    git diff --binary --full-index --no-color --no-ext-diff --no-textconv --src-prefix=a/ --dst-prefix=b/ -- "$f" > "$p" \
      && { [ ! -e "$f" ] || cp -p -- "$f" "$p.copy"; } && git checkout -- "$f" && saved+=("$f|$p")
  fi
done <<< "${LOCAL_FILES:-}"
restore() {
  local rc=0 e f p
  for e in "${saved[@]}"; do
    f=${e%%|*}; p=${e#*|}
    if git apply --3way --whitespace=nowarn "$p" 2>/dev/null; then
      git restore --staged -- "$f" 2>/dev/null
      rm -f -- "$p" "$p.copy"
    else
      # never leave conflict markers or an unmerged index in the main checkout: back to the committed file
      git reset -q -- "$f" 2>/dev/null; git checkout -- "$f"
      echo "LOCAL_HUNK_REAPPLY_FAILED $f: file reset to the committed version; re-apply by hand from the patch $p; your version of the file is $p.copy"; rc=13
    fi
  done
  return $rc
}

if [ "$style" = no-ff ]; then
  out=$(git merge --no-ff --no-edit ${MERGE_MESSAGE:+-m "$MERGE_MESSAGE"} "$br" 2>&1)
else
  out=$(git merge --ff-only "$br" 2>&1)
fi
mrc=$?
# A no-ff merge commit must sit directly on the commit that was HEAD before it: anything else means HEAD moved meanwhile.
if [ $mrc -eq 0 ] && [ "$style" = no-ff ] && [ "$(git rev-parse --quiet --verify 'HEAD^1' 2>/dev/null)" != "$before" ] \
   && [ "$(git rev-parse HEAD)" != "$before" ]; then
  out="MERGE_RACE: merge commit $(git rev-parse --short HEAD) is on $base but its first parent is not $before ($base moved meanwhile); check $base by hand, do not retry"; mrc=10
fi
restore; hrc=$?
if [ $mrc -ne 0 ]; then echo "$out"; exit 10; fi
echo "MERGED $(git rev-parse --short HEAD)"
[ $hrc -ne 0 ] && exit 13
exit 0

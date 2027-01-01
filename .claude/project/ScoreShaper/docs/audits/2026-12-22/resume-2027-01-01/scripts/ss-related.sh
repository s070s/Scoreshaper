#!/usr/bin/env bash
# bash ss-related.sh <folder>: builds everything, then runs the related test classes in three programs side by side.
cd "$1" || exit 1
mkdir -p /tmp/claude/test-temp /tmp/claude/ss-related-out
export TEMP="$(cygpath -w /tmp/claude/test-temp)" TMP="$(cygpath -w /tmp/claude/test-temp)"
echo "RELATED $(git log --oneline -1 | cut -c1-90)"
dotnet build GuitarProWizard.sln -c Debug --nologo -v q > /tmp/claude/ss-related-out/build.log 2>&1; code=$?
echo "BUILD exit $code"; tr -d '\r' < /tmp/claude/ss-related-out/build.log | rg 'error|warning' | sort -u | cut -c1-260 | head -12
[ $code -eq 0 ] || exit 1
node "$(cygpath -m /tmp/claude/ss-related.mjs)" "$1" b67ccea9 6ea41512 > /tmp/claude/ss-related.txt
n=0; pids=()
while IFS= read -r filter; do n=$((n+1)); ( dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --nologo --filter "$filter" < /dev/null > /tmp/claude/ss-related-out/$n.log 2>&1 ) & pids+=($!); done < /tmp/claude/ss-related.txt
failed=0; for p in "${pids[@]}"; do wait $p || failed=1; done
for i in 1 2 3; do tr -d '\r' < /tmp/claude/ss-related-out/$i.log | rg 'Passed!|Failed!' | cut -c1-120; tr -d '\r' < /tmp/claude/ss-related-out/$i.log | rg -A6 '^\s+Failed ' | cut -c1-260 | head -50; done
mapfile -t changed < <(git -c core.quotepath=off diff --name-only --diff-filter=d origin/main -- "*.cs")
dotnet format whitespace GuitarProWizard.sln --no-restore --verify-no-changes --include "${changed[@]}" > /tmp/claude/ss-related-out/style.log 2>&1; echo "SPACING exit $?"
exit $failed

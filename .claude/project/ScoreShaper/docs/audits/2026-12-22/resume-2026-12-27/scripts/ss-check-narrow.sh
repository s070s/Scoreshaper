#!/usr/bin/env bash
# bash ss-check-narrow.sh "<filter>": builds the joined state in ScoreShaper-check and runs the named tests.
cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper-check || exit 1
mkdir -p /tmp/claude/test-temp
# Tests added to a run that is already in the line: one use, then the file is moved away.
filter="$1"
if [ -s /tmp/claude/ss-narrow-extra.txt ]; then filter="$1|$(cat /tmp/claude/ss-narrow-extra.txt)"; mv -f /tmp/claude/ss-narrow-extra.txt /tmp/claude/ss-narrow-extra-used.txt; fi
echo "FILTER $filter"
export TEMP="$(cygpath -w /tmp/claude/test-temp)" TMP="$(cygpath -w /tmp/claude/test-temp)"
dotnet format GuitarProWizard.sln whitespace --no-restore --verify-no-changes --include $(git diff --name-only 1b57982e -- "*.cs") 2>&1 | tr -d "\r" | cut -c1-200 | head -5
dotnet build tests/GuitarProWizard.Tests -c Debug --nologo -v q 2>&1 | tr -d '\r' | rg 'error|Warn|Error' | sort -u | cut -c1-260 | head -12
dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --nologo --filter "$filter" 2>&1 | tr -d '\r' | rg -v '^$|InvokeMethod|MethodBaseInvoker' | cut -c1-300 | tail -45
exit "${PIPESTATUS[0]}"

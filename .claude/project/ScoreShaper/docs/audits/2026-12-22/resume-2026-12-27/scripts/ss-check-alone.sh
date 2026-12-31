#!/usr/bin/env bash
# Builds the joined state in the main folder and runs each named filter alone, one after another.
cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper || exit 1
mkdir -p /tmp/claude/test-temp
export TEMP="$(cygpath -w /tmp/claude/test-temp)" TMP="$(cygpath -w /tmp/claude/test-temp)"
git log --oneline -1
dotnet build tests/GuitarProWizard.Tests -c Debug --nologo -v q 2>&1 | tr -d '\r' | rg 'error|Warn|Error' | sort -u | cut -c1-260 | head -12
bad=0
for filter in "$@"; do
  echo "ALONE $filter"
  dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --nologo --logger "console;verbosity=normal" --filter "$filter" 2>&1 | tr -d '\r' | rg "^  (Passed|Failed) |Failed!|Passed!|Total tests|Passed:|took|costs|grew|extra" | cut -c1-300 | tail -12
  [ "${PIPESTATUS[0]}" -eq 0 ] || bad=1
done
exit $bad

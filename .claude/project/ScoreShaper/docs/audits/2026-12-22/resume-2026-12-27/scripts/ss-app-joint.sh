#!/usr/bin/env bash
# The whole app first (the tests do not build it), then the joint test.
cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper || exit 1
dotnet build GuitarProWizard.sln -c Debug --nologo -v q > /tmp/claude/ss-app-build.txt 2>&1
app=$?
echo "APP BUILD exit $app"
tr -d '\r' < /tmp/claude/ss-app-build.txt | rg 'error|warning' | sort -u | cut -c1-260 | head -12
[ $app -eq 0 ] || exit 1
cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project || exit 1
bash ScoreShaper/docs/audits/2026-12-22/fix-scripts/ss-joined.sh

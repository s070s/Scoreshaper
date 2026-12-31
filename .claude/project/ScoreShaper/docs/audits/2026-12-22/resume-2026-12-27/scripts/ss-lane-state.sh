#!/usr/bin/env bash
# bash ss-lane-state.sh <lane letter> <old saved diff> <new diff>: the lane's last test result and what changed in the sources since they were read.
g=/tmp/claude/ss-group-$1
command ls -la --time-style=+%H:%M $g | rg "log|txt" | awk '{printf "%s %s  ", $6, $7}'; echo
cat $g/build.log | tail -6 | cut -c1-300
rg -A6 "^  Failed " $g/green.log | cut -c1-320 | head -60
rg "Failed!|Passed!" $g/green.log | cut -c1-200
cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper-fix-$1 || exit 1
git diff -- src docs README.md release MAINTAINING.md | tr -d '\r' > "$3"
for x in $(git ls-files --others --exclude-standard src); do echo "+++ NEW $x" >> "$3"; tr -d '\r' < "$x" >> "$3"; done
echo "== changed since read"; diff "$2" "$3" | cut -c1-260

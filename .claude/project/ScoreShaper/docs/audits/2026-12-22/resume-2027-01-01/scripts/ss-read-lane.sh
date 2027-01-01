#!/usr/bin/env bash
# bash ss-read-lane.sh <lane letter> <group name, e.g. c46>: saves the read state and a short version of the lane's source changes.
cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper-fix-$1 || exit 1
P="src docs README.md release MAINTAINING.md"
git diff --stat 2>/dev/null | tail -1
git diff -- $P 2>/dev/null | tr -d '\r' > /tmp/claude/ss-$2-read.diff
git diff -U2 -- $P 2>/dev/null | tr -d '\r' > /tmp/claude/ss-$2-u.diff
for x in $(git ls-files --others --exclude-standard src release); do echo "+++ NEW $x"; tr -d '\r' < "$x"; done | tee -a /tmp/claude/ss-$2-read.diff >> /tmp/claude/ss-$2-u.diff
rg -v "^(index|diff|---)" /tmp/claude/ss-$2-u.diff | cut -c1-360 > /tmp/claude/ss-$2-short.diff
stat -c %s /tmp/claude/ss-$2-short.diff

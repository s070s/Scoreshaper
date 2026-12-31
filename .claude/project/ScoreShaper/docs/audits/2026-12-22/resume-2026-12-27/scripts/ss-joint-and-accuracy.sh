#!/usr/bin/env bash
cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project || exit 1
bash ScoreShaper/docs/audits/2026-12-22/fix-scripts/ss-joined.sh
joint=$?
bash /c/Users/GS/AppData/Local/Temp/claude/ss-accuracy.sh
accuracy=$?
echo "JOINT exit $joint, ACCURACY exit $accuracy"
[ $joint -eq 0 ] && [ $accuracy -eq 0 ]

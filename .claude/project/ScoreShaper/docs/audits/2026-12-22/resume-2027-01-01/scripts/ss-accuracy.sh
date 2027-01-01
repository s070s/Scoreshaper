#!/usr/bin/env bash
# The accuracy gate of the Audio Add-on on the joined state in the main folder.
cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper || exit 1
timeout 900 dotnet run --project tests/GuitarProWizard.AudioAccuracy -c Debug -- C:/Users/GS/AppData/Local/Temp/claude/ss-audio-set C:/Users/GS/AppData/Local/Temp/claude/ss-main-scores gate > /tmp/claude/ss-main-gate.log 2>&1
code=$?
echo "ACCURACY exit $code"
tr -d '\r' < /tmp/claude/ss-main-gate.log | rg 'FAILED|Accuracy gate|pitched .*cross|error' | head -40
exit $code

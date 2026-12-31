cd /c/Users/GS/AppData/Local/Temp/claude/ss-aud15
rm -rf d1
./demo/ScoreShaper.Cli.exe --input lib300 --output d1 --preset 'Practice loops at 70, 85 and 100%' | tail -6
echo === second run, same folders
./demo/ScoreShaper.Cli.exe --input lib300 --output d1 --preset 'Practice loops at 70, 85 and 100%' | tail -8

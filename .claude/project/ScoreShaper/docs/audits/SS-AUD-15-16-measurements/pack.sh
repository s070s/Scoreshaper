cd /c/Users/GS/AppData/Local/Temp/claude/ss-aud15
rm -rf packin packout pack_loops pack_retune pack_sheets pack_catalog
mkdir -p packin/a packin/b packin/c packin/cat
cp "lib300/Demo Song 001.gp" "lib300/Demo Song 002.gp" "lib300/Demo Song 003.gp" packin/a/
cp "lib300/Demo Song 004.gp" packin/b/
cp "lib300/Demo Song 005.gp" "lib300/Demo Song 006.gp" packin/c/
cp batches/b01/*.gp packin/cat/
./full/ScoreShaper.Cli.exe --input packin/a --output pack_loops --preset "Practice loops at 70, 85 and 100%" > pack1.log 2>&1
./full/ScoreShaper.Cli.exe --input packin/b --output pack_retune --preset "Retune to Drop D" > pack2.log 2>&1
./full/ScoreShaper.Cli.exe --input packin/c --output pack_sheets --preset "Printable practice sheets per instrument" > pack3.log 2>&1
./full/ScoreShaper.Cli.exe --input packin/cat --output pack_catalog --preset "Library catalog only" > pack4.log 2>&1
tail -n 3 pack1.log pack2.log pack3.log pack4.log

cd /c/Users/GS/AppData/Local/Temp/claude/ss-aud15
# Demo in runs of 10 versus full, loops preset; plus catalog and riff library across runs.
rm -rf lib30
mkdir lib30
for n in 1 2 3; do cp batches/b0$n/*.gp lib30/; done
ls lib30 | wc -l

OUT=bench2.csv
echo "job,edition,songs,run,milliseconds,detail" > $OUT
now() { date +%s%N; }
LOOPS="Practice loops at 70, 85 and 100%"

for run in 1 2 3; do
  # full, 30 songs, one run
  rm -rf bout
  s=$(now); ./full/ScoreShaper.Cli.exe --input lib30 --output bout --preset "$LOOPS" > bout.log 2>&1; e=$(now)
  echo "loops,full,30,$run,$(( (e - s) / 1000000 )),one run" >> $OUT
  # demo, 30 songs: 3 runs of 10 into the same output folder
  rm -rf bout
  total=0
  for n in 01 02 03; do
    s=$(now); ./demo/ScoreShaper.Cli.exe --input batches/b$n --output bout --preset "$LOOPS" > bout.log 2>&1; e=$(now)
    total=$(( total + (e - s) / 1000000 ))
  done
  echo "loops,demo,30,$run,$total,3 runs of 10" >> $OUT
  # demo, 300 songs: 30 runs of 10
  rm -rf bout
  total=0
  for n in $(seq 1 30); do
    b=$(printf "b%02d" $n)
    s=$(now); ./demo/ScoreShaper.Cli.exe --input batches/$b --output bout --preset "$LOOPS" > bout.log 2>&1; e=$(now)
    total=$(( total + (e - s) / 1000000 ))
  done
  echo "loops,demo,300,$run,$total,30 runs of 10" >> $OUT
done

# catalog: one full run over 300 against 30 demo runs (rows with data)
rm -rf cat_full cat_demo
./full/ScoreShaper.Cli.exe --input lib300 --output cat_full --preset "Library catalog only" > cat_full.log 2>&1
for n in $(seq 1 30); do b=$(printf "b%02d" $n); ./demo/ScoreShaper.Cli.exe --input batches/$b --output cat_demo --preset "Library catalog only" > cat_demo.log 2>&1; done
echo "catalog rows with a key, full run:"
cat cat_full/_reports/*/catalog.csv | rg -c '"[A-G][b#]?m?(/[A-G][b#]?m)?","[0-9]+%"'
echo "catalog files made by 30 demo runs:"
ls cat_demo/_reports | wc -l

# riff library: full on 300 versus demo 30 runs in the same output folder
rm -rf riff_full riff_demo
RIFF="1-bar riffs, each once in all songs"
./full/ScoreShaper.Cli.exe --input lib300 --output riff_full --preset "$RIFF" > riff_full.log 2>&1
for n in $(seq 1 30); do b=$(printf "b%02d" $n); ./demo/ScoreShaper.Cli.exe --input batches/$b --output riff_demo --preset "$RIFF" > riff_demo.log 2>&1; done
echo "riff files, full 300:"; find riff_full -name "*.gp" | wc -l
echo "riff files, demo 30 runs same folder:"; find riff_demo -name "*.gp" | wc -l
echo "riff files per run for first demo batches (see riff_demo)"; ls riff_demo | head

cd /c/Users/GS/AppData/Local/Temp/claude/ss-aud15
# Prepare libraries: lib100 = first 100 songs; batches b01..b30 of 10 songs each (demo "runs of 10")
rm -rf lib100 batches
mkdir lib100 batches
cp lib300/Demo\ Song\ 0[0-9][0-9].gp lib100/
cp lib300/Demo\ Song\ 100.gp lib100/
for n in $(seq 1 30); do
  b=$(printf "b%02d" $n)
  mkdir batches/$b
  for k in $(seq 1 10); do
    song=$(printf "Demo Song %03d.gp" $(( (n-1)*10 + k )))
    cp "lib300/$song" batches/$b/
  done
done
ls lib100 | wc -l

OUT=bench.csv
echo "job,edition,songs,run,milliseconds" > $OUT
now() { date +%s%N; }

timed() { # job edition songs run input preset
  rm -rf bout
  s=$(now)
  ./$2/ScoreShaper.Cli.exe --input $5 --output bout --preset "$6" > bout.log 2>&1
  code=$?
  e=$(now)
  echo "$1,$2,$3,$4,$(( (e - s) / 1000000 )),exit$code" >> $OUT
  tail -3 bout.log | head -1
}

for run in 1 2 3; do
  for job in retune loops sheets; do
    case $job in
      retune) preset="Retune to Drop D" ;;
      loops) preset="Practice loops at 70, 85 and 100%" ;;
      sheets) preset="Printable practice sheets per instrument" ;;
    esac
    timed $job full 100 $run lib100 "$preset"
    timed $job full 300 $run lib300 "$preset"
  done
done

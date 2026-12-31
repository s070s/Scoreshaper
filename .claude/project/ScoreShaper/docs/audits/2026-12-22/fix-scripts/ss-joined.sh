#!/usr/bin/env bash
# The joint test in ONE heavy place: one build, then the parts side by side as separate programs, then the timing tests alone.
#   HEAVY_POLL_MS=10000 node ~/.claude/scripts/heavy.mjs --gate -- bash <this file> [app folder] [parts at once, default 3]
# Every part is a separate process, so alphaTab's shared counters never mix. It also checks that no test is left out or runs twice.
# Results: /tmp/claude/ss-joined-out (<part>.log, slowest.txt). Compared with the old four parts on 709ef277: the same 23,958 tests.
APP="${1:-/c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper}"
AT_ONCE="${2:-3}"
HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="/tmp/claude/ss-joined-out"
cd "$APP" || exit 1
mkdir -p "$OUT" /tmp/claude/test-temp
# Defender leaves Temp\claude out, the normal Temp folder not; the tests write many small songs.
export TEMP="$(cygpath -w /tmp/claude/test-temp)" TMP="$(cygpath -w /tmp/claude/test-temp)"
echo "JOINED $(git log --oneline -1)"
started=$(date +%s)
dotnet build tests/GuitarProWizard.Tests -c Debug --nologo -v q; code=$?
echo "BUILD exit $code after $(( $(date +%s) - started )) s"
[ $code -eq 0 ] || exit 1

P="FullyQualifiedName~GuitarProWizard.Tests"
N="FullyQualifiedName!~GuitarProWizard.Tests"
UNDO="FullyQualifiedName!~UndoTests"
# Tests that hold a limit in milliseconds: slower beside other parts, so they run alone at the end;
# the last one measures the memory of the whole test program.
timed=(ATripletOverTwelveThousandNotes FortyThousandSelectedBeats SelectAllAndMoveOneGridStep Write_ABigSongIsFastEnough Redraw_OfAFourVoiceSongWithColour
  Sync_ModelAccessWithNoChange AWholeSongSelected_AndOneInsertedBar ThreeHundredBarsOfSixTracks LongSong_WithManyTracks_IsBuilt
  RemoveRepeats_LargeSongIsFast Find_LargeSongIsFast Reduce_ALargeSong_IsFast SoundingAndBarBeat_ALargeSong
  Stop_WhileReadingALongFile Stop_InEachStep_EndsWithinASecond RollItems_OfTenThousandSelectedNotes
  LoadingTheBankAndRendering_UseUnder150MegabytesMore)
TIMED_OUT=""; TIMED_ONLY=""; timed_part="timed"
for name in "${timed[@]}"; do
  TIMED_OUT="$TIMED_OUT&FullyQualifiedName!~$name"
  TIMED_ONLY="$TIMED_ONLY|FullyQualifiedName~$name"
done
# The Editor classes that stand straight in the folder Editing are cut in two by their first letter.
A_TO_G=""; NOT_A_TO_G=""
for letter in A B C D E F G; do
  A_TO_G="$A_TO_G|$P.Editing.$letter"
  NOT_A_TO_G="$NOT_A_TO_G&$N.Editing.$letter"
done
# The longest parts first, so that no long one is left over at the end.
names=(undo editing1 editing2 rest stage2 roll)
filters=(
  "FullyQualifiedName~UndoTests"
  "(${A_TO_G:1})&$UNDO$TIMED_OUT"
  "$P.Editing$NOT_A_TO_G&$N.Editing.PianoRoll&$N.Editing.Stage2&$UNDO$TIMED_OUT"
  "$N.Editing&$UNDO$TIMED_OUT"
  "$P.Editing.Stage2&$UNDO$TIMED_OUT"
  "$P.Editing.PianoRoll&$UNDO$TIMED_OUT"
)

run_part() {
  local begin=$(date +%s)
  dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --nologo --logger "trx;LogFileName=$1.trx" --results-directory "$(cygpath -w "$OUT")" --filter "$2" > "$OUT/$1.log" 2>&1
  local result=$?
  echo "$result" > "$OUT/$1.exit"
  echo "PART $1 exit $result after $(( $(date +%s) - begin )) s: $(tr -d '\r' < "$OUT/$1.log" | rg 'Passed!|Failed!  -' | cut -c1-95)"
}

rm -f "$OUT"/*.exit "$OUT"/*.trx "$OUT"/*.log
for index in "${!names[@]}"; do
  while [ "$(jobs -rp | wc -l)" -ge "$AT_ONCE" ]; do wait -n; done
  run_part "${names[$index]}" "${filters[$index]}" &
done
wait
run_part timed "${TIMED_ONLY:1}"
# The other session's work can slow a single run, each time another test. A real slowdown fails both times, so only the failed ones
# run again, and each of them must pass then; both results are printed.
if [ "$(cat "$OUT/timed.exit")" != "0" ]; then
  tr -d '\r' < "$OUT/timed.log" | rg -A2 '^\s+Failed ' | cut -c1-260
  again=$(tr -d '\r' < "$OUT/timed.log" | rg -o '^\s+Failed (GuitarProWizard\.[\w.]+)' -r 'FullyQualifiedName=$1' | sort -u | paste -sd '|')
  if [ -n "$again" ]; then
    cp "$OUT/timed.trx" "$OUT/timedfirst.trx"; timed_part="timedfirst"
    echo "TIMED second run: $again"
    run_part timed "$again"
  fi
fi

# The full code style check of every file changed since the last push (the groups only do the spacing).
begin=$(date +%s); style=0
mapfile -t changed < <(git -c core.quotepath=off diff --name-only --diff-filter=d origin/main -- "*.cs")
if [ ${#changed[@]} -gt 0 ]; then dotnet format GuitarProWizard.sln --no-restore --verify-no-changes --include "${changed[@]}" > "$OUT/style.log" 2>&1; style=$?; fi
echo "STYLE exit $style, ${#changed[@]} files, $(( $(date +%s) - begin )) s"

listed=$(dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --nologo --list-tests 2>/dev/null | tr -d '\r' | rg -c '^    GuitarProWizard\.Tests\.')
read -r ran twice < <(node "$(cygpath -m "$HERE/ss-distinct.mjs")" "$(cygpath -m "$OUT")" "${names[@]}" "$timed_part")
failed=0
[ $style -eq 0 ] || { failed=1; tr -d "\r" < "$OUT/style.log" | cut -c1-220 | head -20; }
for name in "${names[@]}" timed; do
  [ "$(cat "$OUT/$name.exit" 2>/dev/null)" = "0" ] || { failed=1; tr -d '\r' < "$OUT/$name.log" | rg -A6 '^\s+Failed ' | cut -c1-260 | head -40; }
done
echo "TESTS listed $listed, ran $ran, in two parts $twice, all in $(( $(date +%s) - started )) s"
if [ "$ran" != "$listed" ] || [ "$twice" != 0 ]; then echo "PARTS WRONG: a test is left out or runs twice"; failed=1; fi
node "$(cygpath -m "$HERE/ss-slowest.mjs")" "$(cygpath -m "$OUT")"
[ $failed -eq 0 ] && echo "JOINED GREEN" || echo "JOINED RED"
exit $failed

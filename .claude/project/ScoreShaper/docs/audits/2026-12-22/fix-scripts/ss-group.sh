#!/usr/bin/env bash
# One group of fixes in ONE heavy job: format, "fails without the fix" proof, final build and tests.
#   HEAVY_POLL_MS=10000 node ~/.claude/scripts/heavy.mjs --gate -- bash <this file> <lane letter> "<red filter>" "<green filter>" [app] [stubs folder]
# red filter   = only the new or changed tests; they run on the lane's last commit (without the repairs) in ScoreShaper-red-<letter> and must FAIL.
#                Use - to leave the red proof out (text-only groups).
# green filter = all classes the change can touch, with the repairs; must pass.
# app          = also build the whole solution (App or Cli changed).
# Runs from a copy of itself, so the script can be improved while jobs run.
if [ -z "$SS_HERE" ]; then
  export SS_HERE="$(cd "$(dirname "$0")" && pwd)"
  cp "$0" "/tmp/claude/ss-group-run-$1.sh" && exec bash "/tmp/claude/ss-group-run-$1.sh" "$@"
fi
HERE="$SS_HERE"
LETTER="$1"; RED="$2"; GREEN="$3"; WITH_APP="$4"; STUBS="$5"
ROOT="/c/Users/GS/Desktop/Dev/ScoreShaper"
LANE="$ROOT/ScoreShaper-fix-$LETTER"
RED_FOLDER="$ROOT/ScoreShaper-red-$LETTER"
OUT="/tmp/claude/ss-group-$LETTER"
[ -n "$GREEN" ] && [ -d "$LANE" ] || { echo "usage: ss-group.sh <lane letter> <red filter or -> <green filter> [app] [stubs folder]"; exit 2; }
mkdir -p "$OUT" /tmp/claude/test-temp
export TEMP="$(cygpath -w /tmp/claude/test-temp)" TMP="$(cygpath -w /tmp/claude/test-temp)"
cd "$LANE" || exit 1
summary() { tr -d '\r' < "$1" | rg 'Passed!|Failed!  -|error [A-Z]+[0-9]+' | sort -u | cut -c1-260 | head -12; }
since() { echo "$(( $(date +%s) - $1 )) s"; }

begin=$(date +%s)
mapfile -t files < <(git -c core.quotepath=off status --porcelain -uall | rg -v '^.?D' | cut -c4- | rg '\.cs$')
format=0
# Spacing only (seconds); the full style check loads the whole solution (2 minutes) and runs once per joint test.
if [ ${#files[@]} -gt 0 ]; then dotnet format whitespace . --folder --include "${files[@]}" > "$OUT/format.log" 2>&1; format=$?; fi
echo "FORMAT exit $format, ${#files[@]} files, $(since $begin)"

red="left out"
if [ "$RED" != "-" ]; then
  begin=$(date +%s)
  if [ -n "$STUBS" ]; then node "$(cygpath -m "$HERE/ss-red-copy.mjs")" "$(cygpath -m "$LANE")" "$(cygpath -m "$RED_FOLDER")" "$(cygpath -m "$STUBS")"
  else node "$(cygpath -m "$HERE/ss-red-copy.mjs")" "$(cygpath -m "$LANE")" "$(cygpath -m "$RED_FOLDER")"; fi || exit 1
  # The code analysis is off here only: the same files pass it in the green build below.
  if (cd "$RED_FOLDER" && dotnet build tests/GuitarProWizard.Tests -c Debug --nologo -v q -p:RunAnalyzers=false) > "$OUT/red-build.log" 2>&1; then
    (cd "$RED_FOLDER" && dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --nologo --filter "$RED") > "$OUT/red.log" 2>&1
    red="$(tr -d '\r' < "$OUT/red.log" | rg 'Passed!|Failed!  -' | cut -c1-90)"
    echo "RED (without the repairs, failures wanted), $(since $begin): $red"
    echo "New tests that PASS without the repair (each needs a reason in the report):"
    (cd "$RED_FOLDER" && dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --nologo --filter "$RED" --list-tests) 2>/dev/null | tr -d '\r' | rg '^    Guitar' | sed 's/^ *//' | sort > "$OUT/red-all.txt"
    tr -d '\r' < "$OUT/red.log" | rg -o '^\s+Failed (GuitarProWizard.*) \[[^\]]*\]$' -r '$1' | sort > "$OUT/red-failed.txt"
    comm -23 "$OUT/red-all.txt" "$OUT/red-failed.txt" | head -40
  else
    echo "RED BUILD FAILED, $(since $begin): the new tests need names the old sources do not have; give a stubs folder"
    summary "$OUT/red-build.log"
  fi
fi

begin=$(date +%s)
if [ "$WITH_APP" = "app" ]; then dotnet build GuitarProWizard.sln -c Debug --nologo -v q > "$OUT/build.log" 2>&1
else dotnet build tests/GuitarProWizard.Tests -c Debug --nologo -v q > "$OUT/build.log" 2>&1; fi
build=$?
echo "BUILD exit $build, $(since $begin)"
[ $build -eq 0 ] || { summary "$OUT/build.log"; exit 1; }
begin=$(date +%s)
dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --nologo --filter "$GREEN" > "$OUT/green.log" 2>&1; green=$?
echo "GREEN exit $green, $(since $begin): $(summary "$OUT/green.log")"
[ $green -eq 0 ] || tr -d '\r' < "$OUT/green.log" | rg -A7 '^\s+Failed ' | cut -c1-300 | head -60
[ $format -eq 0 ] && [ $green -eq 0 ]

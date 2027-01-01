# Merges a joined commit into the main folder, only when no joint test runs. No --ff-only: ss-join.mjs commits the task records on main too, so main is ahead of `joined`. A waiting job is only the heavy.mjs process; a started one has a bash child.
# usage: bash ss-main-ff.sh <sha>
n=$(timeout 25 pwsh -NoProfile -NonInteractive -Command '@(Get-CimInstance Win32_Process | Where-Object { $_.Name -eq "bash.exe" -and $_.CommandLine -match "ss-(app-joint|joined|main-narrow|check-alone)" }).Count')
[ "$n" = "0" ] || { echo "BUSY: $n shells of a started job (or check failed): main folder not touched"; exit 1; }
git -C /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper merge -q --no-edit "$1" && git -C /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper log --oneline -1 | cut -c1-80

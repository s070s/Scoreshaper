cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project || exit 1
D=ScoreShaper/docs/audits/2026-12-22/fix-scripts
node $D/ss-join.mjs "$(cygpath -m /tmp/claude/ss-gd37.json)" 2>&1 | tail -15 || exit 1
git -C /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper-check status -s | head -5
git -C /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper-fix-d log --oneline -1
git -C /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper-fix-d status -s | head -3

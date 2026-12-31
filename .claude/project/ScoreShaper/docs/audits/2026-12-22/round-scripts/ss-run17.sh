# ss-run17.sh "<running text>" [findings id to commit] ["<what>"]   run from the handoffs root: rewrites the Running line and commits a finished findings file
f=$HOME/.claude/projects/C--Users-GS-Desktop-Dev-ScoreShaper-ScoreShaper/memory/wip-scoreshaper-audit.md; now=$(date +%H:%M)
sed -i -E "s/^Running at [0-9:]+: .*( Checked in round 17: )/Running at $now: $1\1/" "$f"; rg -o "^Running at.{0,150}" "$f"
if [ -n "$2" ]; then p=ScoreShaper/docs/audits/2026-12-22/findings/r17/$2.json; git add $p && git commit -q -m "ScoreShaper: audit 2026-12-22, seventeenth round: findings of $3" -- $p; fi; git status -s

# usage: ss-close15.sh "<ids comma>" <n of hints file> "<sed for the running text>" "<commit message>" [before.json]   (run from the handoffs root)
# The audit check and the task build do not depend on each other, so they run at the same time; the task check needs the finished build.
set -eo pipefail
A=ScoreShaper/docs/audits/2026-12-22; T=$(cygpath -m /tmp/claude); f=$HOME/.claude/projects/C--Users-GS-Desktop-Dev-ScoreShaper-ScoreShaper/memory/wip-scoreshaper-audit.md
ids=$1; n=$2; names=${ids//,/ }
timeout 30 node $T/ss-addto15.mjs $T/ss-hints-$n.json $T/ss-extra-$n.json --merge $names | { rg "BY HAND|NOTHING FOUND|OTHER TASK" || true; }
timeout 60 node $T/ss-hints.mjs $T/ss-hints-$n.json
[ -n "$5" ] && timeout 30 node $T/ss-before.mjs $T/$5 --write
text=$(rg -o "Running at [0-9:]+: .*" "$f" | head -1 | sed -E 's/^Running at [0-9:]+: //; s/ Checked in round 15: .*$//' | sed -E "$3")
timeout 60 node $T/ss-step.mjs r15 $ids "$text" & audit=$!
{ timeout 60 node tools/tasks.mjs build ScoreShaper | tail -1; timeout 60 node tools/tasks.mjs check ScoreShaper | tail -1; } & tasks=$!
wait $audit; wait $tasks
rg -o "Running at.{0,260}" "$f"
v=""; for i in $names; do v="$v $A/verdicts/r15/$i.json $A/findings/r15/$i.json"; done
git add ScoreShaper/tasks ScoreShaper/TASKS.md RESUME.md $A/{FINDINGS.md,QUESTIONS.md,kept.json,links.json,review.json,rounds.json,titles.tsv} $A/verdicts/r15/EXTRA.json $v
git commit -q -m "$4"; git status -s -- ScoreShaper | head -5; git log --oneline -1

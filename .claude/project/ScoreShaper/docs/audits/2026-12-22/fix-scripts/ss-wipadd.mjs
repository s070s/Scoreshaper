import fs from 'node:fs';const f=process.env.USERPROFILE+'/.claude/projects/C--Users-GS-Desktop-Dev-ScoreShaper-ScoreShaper/memory/wip-scoreshaper-audit.md';fs.appendFileSync(f,process.argv[2]+'\n');

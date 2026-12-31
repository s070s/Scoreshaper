import fs from 'node:fs';const M=process.env.USERPROFILE+'/.claude/projects/C--Users-GS-Desktop-Dev-ScoreShaper-ScoreShaper/memory/';
const put=(f,pairs)=>{let s=fs.readFileSync(M+f,'utf8');for(const[a,b]of pairs){if(!s.includes(a))throw new Error(f+': '+a);s=s.replace(a,()=>b)}fs.writeFileSync(M+f,s)};
const time=new Date().toLocaleTimeString('en-GB',{hour:'2-digit',minute:'2-digit'});
const f=M+'scoreshaper-state.md';let s=fs.readFileSync(f,'utf8');s=s.replace(/State 2026-12-2\d \d\d:\d\d:/,'State 2026-12-24 '+time+':');fs.writeFileSync(f,s);
put('scoreshaper-state.md',[['1,985 confirmed issues in 1,594 fix tasks SS-QB*, resume SS-QB-FIRST-01; audit round 15 runs','2,076 confirmed issues in 1,675 fix tasks SS-QB*, resume SS-QB-FIRST-01; audit round 16 runs'],
['14 rounds, 1,985 confirmed issues (14 critical, 146 high, 718 medium, 1,107 low), 1,594 fix tasks SS-QB, SS-QB5 to SS-QB14','15 rounds, 2,076 confirmed issues (14 critical, 147 high, 731 medium, 1,184 low), 1,675 fix tasks SS-QB, SS-QB5 to SS-QB15'],
['165, 20, 123, 136, 88, 96, 87, 94.','165, 20, 123, 136, 88, 96, 87, 94, 91.'],['round 15 runs since 2026-12-24','round 16 runs since 2026-12-24']]);
put('MEMORY.md',[['1,985 issues → 1,594 tasks SS-QB*','2,076 issues → 1,675 tasks SS-QB*'],['audit round 15 runs since 12-24','audit round 16 runs since 12-24']]);

// R17-VW22-001 and R4-E07-001 can be built in any order; the new loading step gets its place in the one order of SS-QB11-C01-C02
import fs from 'node:fs';
const p='ScoreShaper/docs/audits/2026-12-22/verdicts/r17/W22.json'; const j=JSON.parse(fs.readFileSync(p,'utf8'));
const e=Object.values(j.extra).find(x=>x.id==='R17-VW22-001')??j.extra['R17-VW22-001'];
const old='Build it before or with R4-E07-001.'; if(!e.fix.includes(old)) throw new Error('sentence not found');
e.fix=e.fix.replace(old,'R4-E07-001 looks for the last beat with notes, never at a rest, so the two can be built in any order.');
fs.writeFileSync(p,JSON.stringify(j,null,2)+'\n');
fs.writeFileSync(process.argv[2],JSON.stringify({notes:{'R11-VM16-002':"R17-VW22-001, a later task, adds one step to (B), only for .gp3 to .gp5: each beat without notes takes the loudness of the last beat with notes before it. It stands after every step that changes the loudness of notes (the values of the byte reader and R7-H15-001) and changes no beat that has notes."}}));
console.log('ok');

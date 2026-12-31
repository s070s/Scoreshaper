// R13-P23-001 and R13-P23-006: a plan for the empty task, and sentences meant for the audit out of the findings, the verdicts and the task files. --write to write
import fs from 'node:fs';import path from 'node:path';
const A='ScoreShaper/docs/audits/2026-12-22/',W=process.argv.includes('--write');
const cuts=[
 [' An order after R7-H07-004 is not needed.',''],
 [' round-scripts/ss-links11.mjs puts R11-M07-001 after R1-C05-002 and R8-U07-001 only.',''],
 [' The words are right. The order after SS-QB7-C05-C01 is left out: it is a low task near place 1,235, and when R11-M07-001 calls the shared method, R7-H07-004 repairs both places by itself later.',' R7-H07-004 (SS-QB7-C05-C01) comes later and repairs both places by itself, because R11-M07-001 calls the shared method.'],
 ['; the exact words for both are in the verdict.','.'],
 [' No order is written between the two repairs: round-scripts/ss-links11.mjs names R11-M08-002 only after R11-M08-001.',''],
 ['True and wider than M22 says.','True and wider.'],
 [', and no order says so.',', which is built before it.'],
 ['R7-H17-002 is number 699 in the simulated work order and lets','R7-H17-002 is built first and lets'],
 [' and is ordered only after R7-H20-001 and R5-F02-001 (round-scripts/ss-links11.mjs:27)',''],
 [' The order holds back nothing important, both are medium.',''],
];
const tasks=['SS-QB11-C05-B02','SS-QB11-C06-B03','SS-QB11-C09-C01'];
const files=[A+'findings/r11/M22.json',A+'verdicts/r11/M22.json',...tasks.map(t=>'ScoreShaper/tasks/'+t+'.json')];
for(const f of files){let t=fs.readFileSync(f,'utf8');const n=cuts.map(([a,b])=>{const x=JSON.stringify(a).slice(1,-1),y=JSON.stringify(b).slice(1,-1);const c=t.split(x).length-1;t=t.split(x).join(y);return c});console.log(path.basename(path.dirname(f)),path.basename(f),n.join(' '));if(W)fs.writeFileSync(f,t)}

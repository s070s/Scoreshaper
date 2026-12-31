// R17-W02-003 gets the words the check of W19 found for it
import fs from 'node:fs';
const a='ScoreShaper/docs/audits/2026-12-22/';
const read=f=>JSON.parse(fs.readFileSync(a+f,'utf8')), write=(f,j)=>fs.writeFileSync(a+f,JSON.stringify(j,null,2)+'\n');
const nineteen=read('verdicts/r17/W19.json'), own=nineteen.verdicts['R17-W19-001'];
const match=own.why.match(/ADD TO R17-W02-003 \(R17-W02-003\): '([^']*)'/); if(!match) throw new Error('words not found');
own.why=own.why.replace(match[0],`Put into the repair of R17-W02-003: '${match[1]}'`); write('verdicts/r17/W19.json',nineteen);
const second=read('verdicts/r17/W02.json'), verdict=second.verdicts['R17-W02-003'];
const finding=read('findings/r17/W02.json').findings.find(f=>f.id==='R17-W02-003');
const fix=verdict.fix||finding.fix; if(fix.includes('NextOnString must then look')) throw new Error('already there');
verdict.fix=fix.trim()+' '+match[1]; write('verdicts/r17/W02.json',second); console.log(verdict.fix.slice(-700));

// two corrections of plans that were confirmed as written: their words stand only in the auditor's file
import fs from 'node:fs';
const A='ScoreShaper/docs/audits/2026-12-22/';
const f=JSON.parse(fs.readFileSync(A+'findings/r16/T27.json','utf8')).findings;
const p=A+'verdicts/r16/T27.json'; const v=JSON.parse(fs.readFileSync(p,'utf8'));
const pairs={'R16-T27-002':'R15-S04-003','R16-T27-004':'R15-VS28-001'}; const notes={};
for(const [id,known] of Object.entries(pairs)){
  const fix=f.find(x=>x.id===id).fix; const m=fix.match(/^ADD TO (\S+) \(([^)]*)\): '([\s\S]*)'\s*$/);
  if(!m||!m[2].includes(known)) throw new Error('unexpected text '+id+': '+fix.slice(0,120));
  v.verdicts[id].fix=fix; notes[known]=`(${id}; goes before the plan where the two differ) ${m[3]}`;
}
fs.writeFileSync(p,JSON.stringify(v,null,2)+'\n');
fs.writeFileSync(process.argv[2],JSON.stringify({round:'r16',together:[],notes,tasks:{},extra:{}},null,1));
console.log(Object.entries(notes).map(([k,t])=>k+' '+t.length).join('; '));

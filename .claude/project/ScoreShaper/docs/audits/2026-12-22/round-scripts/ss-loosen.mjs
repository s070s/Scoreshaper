// node ss-loosen.mjs <finding> <first finding> : takes one build order back (links.json, ss-links12.mjs and the written task)
import fs from 'node:fs';import path from 'node:path';
const [f,first]=process.argv.slice(2);const A='ScoreShaper/docs/audits/2026-12-22/';const map=JSON.parse(fs.readFileSync(A+'task-map.json','utf8'));
const cut=(file,change)=>{const old=fs.readFileSync(file,'utf8');const next=change(old);if(next===old)throw new Error('nothing changed: '+file);fs.writeFileSync(file,next);console.log('ok',file)};
cut(A+'links.json',s=>s.split('\n').map(l=>l.trimStart().startsWith(`"${f}": [`)?l.replace(`,"${first}"`,'').replace(`"${first}",`,''):l).join('\n'));
cut(path.join(import.meta.dirname,'ss-links12.mjs'),s=>s.split('\n').map(l=>l.trimStart().startsWith(`'${f}': [`)?l.replace(`, '${first}'`,'').replace(`'${first}', `,''):l).join('\n'));
JSON.parse(fs.readFileSync(A+'links.json','utf8'));
const id=map[f],gone=map[first];
cut('ScoreShaper/tasks/'+id+'.json',s=>{const nl=s.endsWith('\n')?'\n':'';const t=JSON.parse(s);t.tracking.depends_on=t.tracking.depends_on.filter(d=>d!==gone);t.implementation.guidance=t.implementation.guidance.map(g=>g.startsWith('Do this after ')?g.replace(`, ${gone}`,'').replace(`${gone}, `,''):g);return JSON.stringify(t,null,2)+nl});

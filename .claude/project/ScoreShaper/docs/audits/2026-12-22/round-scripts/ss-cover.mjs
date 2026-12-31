import fs from 'node:fs';import {execFileSync} from 'node:child_process';
const R='C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper';
const files=execFileSync('git',['-C',R,'ls-files'],{encoding:'utf8',maxBuffer:1e8}).split('\n').filter(Boolean);
const src=files.filter(f=>/^src\/.*\.(cs|xaml)$/.test(f));
const kept=JSON.parse(fs.readFileSync('kept.json','utf8'));
const n=new Map(src.map(f=>[f,0]));const base=new Map();for(const f of src){const b=f.split('/').pop();base.set(b,[...(base.get(b)??[]),f])}
for(const k of kept){const t=[k.proof,k.fix,k.root_cause].join(' ');const s=new Set();for(const m of t.matchAll(/[\w.\/]+\.(?:cs|xaml)\b/g)){const b=m[0].split('/').pop();const c=base.get(b);if(!c)continue;const full=c.find(f=>f.endsWith(m[0]))??(c.length===1?c[0]:null);if(full)s.add(full)}for(const f of s)n.set(f,n.get(f)+1)}
const rows=src.map(f=>({f,n:n.get(f),l:fs.readFileSync(R+'/'+f,'utf8').split('\n').length}));
const zero=rows.filter(r=>r.n===0);
console.log('src files',rows.length,'lines',rows.reduce((a,r)=>a+r.l,0),'no finding names it',zero.length,'lines',zero.reduce((a,r)=>a+r.l,0));
const g={};for(const r of zero){const d=r.f.split('/').slice(1,4).join('/').replace(/\/[^/]*\.(cs|xaml)$/,'');(g[d]??={c:0,l:0});g[d].c++;g[d].l+=r.l}
console.table(Object.entries(g).sort((a,b)=>b[1].l-a[1].l).slice(0,40).map(([d,v])=>({d,...v})));
console.log(zero.sort((a,b)=>b.l-a.l).slice(0,40).map(r=>r.l+' '+r.f).join('\n'));
fs.writeFileSync(process.argv[2],JSON.stringify(rows));

import fs from 'node:fs';const A='ScoreShaper/docs/audits/2026-12-22/';
const save=(f,o,old)=>fs.writeFileSync(f,JSON.stringify(o,null,old.match(/\n( +)"/)[1].length)+(old.endsWith('\n')?'\n':''));
// 1 the plan of the empty task
const why=JSON.parse(fs.readFileSync(A+'verdicts/r13/P23.json','utf8')).verdicts['R13-P23-001'].why;
const words=why.match(/after the word Fix: '([^']*)'/)[1];
let f=A+'verdicts/r9/U10.json',old=fs.readFileSync(f,'utf8'),v=JSON.parse(old);const e=v.extra.find(x=>x.id==='R9-VU10-001');if(!e.fix.startsWith(words)){e.fix=words+' '+e.fix;save(f,v,old)}
f='ScoreShaper/tasks/SS-QB9-C02-C03.json';old=fs.readFileSync(f,'utf8');let n=0;const walk=o=>{for(const k of Object.keys(o)){if(typeof o[k]==='string'){if(/ Fix:\s*$/.test(o[k])||/^R9-VU10-001:\s*$/.test(o[k])){o[k]=o[k].trimEnd()+' '+words;n++;console.log('put into',k)}}else if(o[k]&&typeof o[k]==='object')walk(o[k])}};const t=JSON.parse(old);walk(t);save(f,t,old);console.log(n,'places');
// the words are in the plan now, so they do not come a second time as a note
f=A+'verdicts/r13/P23.json';old=fs.readFileSync(f,'utf8');v=JSON.parse(old);v.verdicts['R13-P23-001'].why=v.verdicts['R13-P23-001'].why.replace("ADD TO SS-QB9-C02-C03 (R9-VU10-001), in place of the empty text after the word Fix: '","New plan of R9-VU10-001 (SS-QB9-C02-C03): '");save(f,v,old);
// 2 the older plan of R11-M22-006
const plan='SS-QB7-C09-B04 (R7-H17-002) is built first; both ways then share one set of bytes.';
f=A+'findings/r11/M22.json';old=fs.readFileSync(f,'utf8');v=JSON.parse(old);const m=v.findings.find(x=>x.id==='R11-M22-006');if(!m.fix.startsWith(plan)){m.fix=plan+' '+m.fix;save(f,v,old)}
f='ScoreShaper/tasks/SS-QB11-C09-C01.json';old=fs.readFileSync(f,'utf8');const x='Its older plan: ORDER R11-M10-002 after SS-QB7-C09-B04.';console.log('older plan',old.split(x).length-1);fs.writeFileSync(f,old.split(x).join('Its older plan: '+plan));

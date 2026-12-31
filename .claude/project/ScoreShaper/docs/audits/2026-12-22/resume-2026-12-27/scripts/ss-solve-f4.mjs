import fs from 'node:fs';
const root=process.argv[2]+'/';
function solve(f,fix){const raw=fs.readFileSync(root+f,'utf8');const crlf=raw.includes('\r\n');let n=0;
 let t=raw.replace(/\r\n/g,'\n').replace(/<<<<<<< [^\n]*\n([\s\S]*?)\|\|\|\|\|\|\| [^\n]*\n[\s\S]*?=======\n[\s\S]*?>>>>>>> [^\n]*\n/g,(_,a)=>fix(a,n++));
 fs.writeFileSync(root+f,crlf?t.replace(/\n/g,'\r\n'):t);console.log(f,n);}
const rep=(a,x,y)=>{if(a.split(x).length!==2)throw new Error(x);return a.replace(x,()=>y);};
solve('docs/manual/guide.md',(a,n)=>n===0?rep(rep(rep(a,'per technique: check it','per technique: tick it'),'none checked =','none ticked ='),'last map used; check **Normal**','last map used; tick **Normal**'):rep(a,'By repeats,','Between repeat signs,'));
solve('tests/GuitarProWizard.Tests/Help/ResultsPageRulesTests.cs',a=>a);

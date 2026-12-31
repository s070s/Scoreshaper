// node ss-related.mjs <folder> <base> <pin base>: test classes whose file changed since <base>, plus the ones that read an app file changed since <pin base>. Prints one filter per line, three lines.
import fs from 'node:fs';import {execFileSync} from 'node:child_process';
const [dir,base,pin]=process.argv.slice(2);
const git=(...a)=>execFileSync('git',['-C',dir,...a],{encoding:'utf8'}).split('\n').filter(Boolean);
const files=new Set(git('diff','--name-only','--diff-filter=d',base,'--','tests/GuitarProWizard.Tests').filter(f=>f.endsWith('.cs')));
const app=git('diff','--name-only','--diff-filter=d',pin,'--','src/GuitarProWizard.App').map(f=>f.split('/').pop());
for(const f of git('ls-files','tests/GuitarProWizard.Tests').filter(f=>f.endsWith('Tests.cs'))){const t=fs.readFileSync(dir+'/'+f,'utf8');if(t.includes('AppSource')&&app.some(n=>t.includes('"'+n+'"')))files.add(f);}
const classes=new Set();
for(const f of files){const t=fs.readFileSync(dir+'/'+f,'utf8');if(!/\[(Fact|Theory|StaFact|SkippableFact)/.test(t))continue;const ns=(t.match(/^namespace ([\w.]+)/m)||[])[1];for(const m of t.matchAll(/^public (?:sealed |static |partial )*class (\w+)/gm))classes.add(ns+'.'+m[1]);}
const list=[...classes].sort();const parts=[[],[],[]];list.forEach((c,i)=>parts[i%3].push('FullyQualifiedName~'+c+'.'));
for(const p of parts)console.log(p.join('|'));
console.error(list.length+' classes, '+app.length+' app files');

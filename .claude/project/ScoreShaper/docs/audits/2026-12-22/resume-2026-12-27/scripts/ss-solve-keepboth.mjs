import fs from 'node:fs';
// node ss-solve-keepboth.mjs <files…>: ours, then theirs, without the parent's lines; keeps the line endings.
for (const f of process.argv.slice(2)) {
  const raw=fs.readFileSync(f,'utf8'); const crlf=raw.includes('\r\n'); let t=raw.replace(/\r\n/g,'\n');
  let n=0; t=t.replace(/<<<<<<< [^\n]*\n([\s\S]*?)\|\|\|\|\|\|\| [^\n]*\n[\s\S]*?=======\n([\s\S]*?)>>>>>>> [^\n]*\n/g,(_,a,b)=>{n++;return a+b;});
  fs.writeFileSync(f,crlf?t.replace(/\n/g,'\r\n'):t); console.log(f,n);
}

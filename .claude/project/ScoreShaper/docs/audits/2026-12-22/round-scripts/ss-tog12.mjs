// node ss-tog12.mjs "R12-a R12-b" "R12-c R12-d"   findings that become one task (together in ss-links12.mjs)
import fs from 'node:fs';import path from 'node:path';const p=path.join(import.meta.dirname,'ss-links12.mjs');let s=fs.readFileSync(p,'utf8');
for(const g of process.argv.slice(2)){const line=`  ${JSON.stringify(g.split(/\s+/))},\n`;if(!s.includes(line))s=s.replace('const together = [\n',()=>'const together = [\n'+line)}
fs.writeFileSync(p,s);

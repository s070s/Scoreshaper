// node ss-tog18.mjs "R18-a R18-b" "R18-c R18-d"   findings that become one task (together in ss-links18.mjs)
import fs from 'node:fs';import path from 'node:path';const p=path.join(import.meta.dirname,'ss-links18.mjs');let s=fs.readFileSync(p,'utf8');
for(const g of process.argv.slice(2)){const line=`  ${JSON.stringify(g.split(/\s+/))},\n`;if(!s.includes(line))s=s.replace('const together = [\n',()=>'const together = [\n'+line)}
fs.writeFileSync(p,s);

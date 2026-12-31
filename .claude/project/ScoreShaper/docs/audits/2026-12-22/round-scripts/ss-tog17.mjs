// node ss-tog17.mjs "R17-a R17-b" "R17-c R17-d"   findings that become one task (together in ss-links17.mjs)
import fs from 'node:fs';import path from 'node:path';const p=path.join(import.meta.dirname,'ss-links17.mjs');let s=fs.readFileSync(p,'utf8');
for(const g of process.argv.slice(2)){const line=`  ${JSON.stringify(g.split(/\s+/))},\n`;if(!s.includes(line))s=s.replace('const together = [\n',()=>'const together = [\n'+line)}
fs.writeFileSync(p,s);

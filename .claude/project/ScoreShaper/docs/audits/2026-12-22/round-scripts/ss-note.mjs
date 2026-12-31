import fs from 'node:fs';
fs.appendFileSync(process.argv[2], `\n${process.argv[3]}\n`);

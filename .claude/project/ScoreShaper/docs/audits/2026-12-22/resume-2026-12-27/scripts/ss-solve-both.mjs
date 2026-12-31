// node ss-solve-both.mjs <file>: both sides added methods at the same place; keep ours, then theirs.
import fs from 'node:fs';
let text = fs.readFileSync(process.argv[2], 'utf8');
const nl = text.includes('\r\n') ? '\r\n' : '\n';
let count = 0;
text = text.replaceAll('\r\n', '\n').replace(/^<<<<<<< .*\n([\s\S]*?)^\|\|\|\|\|\|\| .*\n([\s\S]*?)^=======\n([\s\S]*?)^>>>>>>> .*\n/gm, (_, ours, base, theirs) => {
  if (base) throw new Error('not only additions');
  count++;
  return ours + '    }\n\n' + theirs;
});
console.log('solved', count);
fs.writeFileSync(process.argv[2], text.replaceAll('\n', nl));

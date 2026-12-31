// node ss-changelog.mjs "<group>" "<line>" ["<line>" ...]: adds the lines under one group of "2.11.0 (unreleased)", keeping the file's line ends.
// Run in the main app folder. "--repair" first takes out the headings that an older version of this script made from lines.
import fs from 'node:fs';

const file = 'release/CHANGELOG.txt';
const groups = ['Editing', 'Piano roll', 'Files', 'Sound', 'Results', 'Windows'];
const text = fs.readFileSync(file, 'utf8');
const lineEnd = text.includes('\r\n') ? '\r\n' : '\n';
let lines = text.split(/\r?\n/);
const top = lines.findIndex(line => line.startsWith('2.11.0'));
const endOf = () => lines.findIndex((line, place) => place > top && /^\d+\.\d+\.\d+ \(/.test(line));

const args = process.argv.slice(2);
if (args[0] === '--repair') {
  const wrong = lines.findIndex((line, place) => place > top && place < endOf() && line !== '' && !line.startsWith('- ') && !line.startsWith(' ') && !groups.includes(line));
  if (wrong > 0) lines.splice(wrong, endOf() - wrong);
  args.shift();
}
const [group, ...entries] = args;
if (!groups.includes(group)) throw new Error(`unknown group "${group}": one of ${groups.join(', ')}`);
if (entries.length === 0 || entries.some(entry => !entry || entry.startsWith('- ') || groups.includes(entry))) throw new Error('every entry must be a sentence');

let at = lines.findIndex((line, place) => place > top && place < endOf() && line === group);
if (at < 0) {
  const end = endOf();
  lines.splice(end, 0, group, '');
  at = end;
}
let last = at;
while (lines[last + 1] !== '' && last + 1 < endOf()) last++;
lines.splice(last + 1, 0, ...entries.map(entry => '- ' + entry));
fs.writeFileSync(file, lines.join(lineEnd));
console.log(`${entries.length} line(s) under ${group}`);

// node ss-find.mjs <regex> [<regex> ...]: open tasks whose text matches all patterns
import fs from 'node:fs';
const folder = 'C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project/ScoreShaper/tasks/';
const patterns = process.argv.slice(2).map(text => new RegExp(text, 'i'));
for (const name of fs.readdirSync(folder).filter(name => name.endsWith('.json') && !name.startsWith('.'))) {
  const text = fs.readFileSync(folder + name, 'utf8');
  if (!patterns.every(pattern => pattern.test(text))) continue;
  const title = (text.match(/"title":\s*"((?:[^"\\]|\\.)*)"/) ?? ['', ''])[1];
  console.log(name.replace('.json', ''), '|', title.slice(0, 190));
}

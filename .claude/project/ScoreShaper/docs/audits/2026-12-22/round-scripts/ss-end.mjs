// node ss-end.mjs <spec.json>: writes the State line of a finished round into HANDOFF.md and the memory notes.
import fs from 'node:fs';
const spec = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const must = (text, from, to, where) => { if (text.split(from).length !== 2) throw new Error(`${where}: ${text.split(from).length - 1} times: ${from.slice(0, 90)}`); return text.replace(from, () => to); };
const time = new Date().toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
const handoff = 'ScoreShaper/HANDOFF.md';
let text = fs.readFileSync(handoff, 'utf8');
const newline = text.includes('\r\n') ? '\r\n' : '\n';
for (const [from, to] of spec.handoff) text = must(text, from, to, handoff);
const mark = `## State${newline}`;
text = must(text, mark, `${mark}${spec.line.replace('{time}', time)}${newline}`, handoff);
const memory = `${process.env.USERPROFILE}/.claude/projects/C--Users-GS-Desktop-Dev-ScoreShaper-ScoreShaper/memory/`;
const files = Object.entries(spec.memory).map(([name, pairs]) => {
  let content = fs.readFileSync(memory + name, 'utf8');
  for (const [from, to] of pairs) content = must(content, from, to, name);
  if (name === 'scoreshaper-state.md') content = content.replace(/State 2026-12-2\d \d\d:\d\d: full audit/, `State ${spec.day} ${time}: full audit`);
  return [memory + name, content];
});
if (process.argv.includes('--write')) { fs.writeFileSync(handoff, text); for (const [path, content] of files) fs.writeFileSync(path, content); }
console.log(process.argv.includes('--write') ? 'written' : 'dry run ok');

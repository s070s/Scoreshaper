// usage: node ss-hints.mjs <input.json> ; input = { notes: {finding: text}, together: [[a,b]], extra: {id: {verdict, why}} , round }
import fs from 'node:fs';
const input = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const A = 'ScoreShaper/docs/audits/2026-12-22/';
const read = (path) => JSON.parse(fs.readFileSync(path, 'utf8'));
const map = read(A + 'task-map.json');
let links = fs.readFileSync(A + 'links.json', 'utf8');
for (const group of input.together ?? []) links = links.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
for (const [id, text] of Object.entries(input.notes ?? {})) {
  const known = JSON.parse(links).notes[id];
  if (known === undefined) links = links.replace('"notes": {\n', () => `"notes": {\n  ${JSON.stringify(id)}: ${JSON.stringify(text)},\n`);
  else links = links.replace(`${JSON.stringify(id)}: ${JSON.stringify(known)}`, () => `${JSON.stringify(id)}: ${JSON.stringify(known + ' ' + text)}`);
}
JSON.parse(links);
fs.writeFileSync(A + 'links.json', links);
for (const [id, text] of Object.entries(input.notes ?? {})) {
  if (!map[id]) continue; // a finding without a task yet gets the note from links.json
  const path = `ScoreShaper/tasks/${map[id]}.json`;
  const before = fs.readFileSync(path, 'utf8');
  const data = JSON.parse(before);
  if (data.tracking.status !== 'todo') throw new Error(`${map[id]} is not open`);
  data.implementation.guidance.push(`${id}: ${text}`);
  fs.writeFileSync(path, JSON.stringify(data, null, 2) + (before.endsWith('\n') ? '\n' : ''));
}
// older tasks that belong to no finding: { tasks: { taskId: text } }
for (const [task, text] of Object.entries(input.tasks ?? {})) {
  const path = `ScoreShaper/tasks/${task}.json`;
  const before = fs.readFileSync(path, 'utf8');
  const data = JSON.parse(before);
  if (data.tracking.status !== 'todo') throw new Error(`${task} is not open`);
  data.implementation.guidance.push(text);
  fs.writeFileSync(path, JSON.stringify(data, null, 2) + (before.endsWith('\n') ? '\n' : ''));
}
if (input.extra) {
  const path = `${A}verdicts/${input.round}/EXTRA.json`;
  const file = fs.existsSync(path) ? read(path) : { id: 'EXTRA', round: input.round, verdicts: {} };
  Object.assign(file.verdicts, input.extra);
  fs.writeFileSync(path, JSON.stringify(file, null, 1) + '\n');
}

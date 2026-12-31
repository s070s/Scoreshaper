// node ss-before.mjs <before.json> [--write]: older open tasks wait for the tasks of new findings; those (and what they wait for) move to just before the older task
import fs from 'node:fs';
const before = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const map = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/task-map.json', 'utf8'));
const dir = 'ScoreShaper/tasks/';
const tasks = new Map(fs.readdirSync(dir).filter((f) => f.endsWith('.json') && f !== 'index.json').map((f) => { const text = fs.readFileSync(dir + f, 'utf8'); const task = JSON.parse(text); return [task.task_id, { file: dir + f, text, task }]; }));
const order = (id) => tasks.get(id).task.tracking.execution_order;
const touched = new Set();
const pairs = Object.entries(before).flatMap(([fresh, olds]) => olds.map((old) => [map[fresh] ?? fresh, map[old] ?? old]));
for (const [fresh, old] of pairs) { const list = tasks.get(old).task.tracking.depends_on; if (!list.includes(fresh)) { list.push(fresh); touched.add(old); } }
pairs.sort((a, b) => order(a[1]) - order(b[1]));
for (const [fresh, old] of pairs) {
  const chain = []; // what must be done before `old` but stands behind it, deepest first
  const visit = (id) => { if (chain.includes(id) || !tasks.has(id)) return; for (const next of tasks.get(id).task.tracking.depends_on) visit(next); if (order(id) > order(old)) chain.push(id); };
  visit(fresh);
  if (chain.length === 0) { console.log(old, 'waits for', fresh, '(already earlier)'); continue; }
  const lower = Math.max(...[...tasks.keys()].map(order).filter((o) => o < order(old)));
  const step = (order(old) - lower) / (chain.length + 1);
  chain.forEach((id, i) => { tasks.get(id).task.tracking.execution_order = Number((lower + step * (i + 1)).toFixed(12)); touched.add(id); });
  console.log(old, order(old), 'waits for', fresh, '; moved forward:', chain.map((id) => `${id} ${order(id)}`).join(', '));
}
console.log('touched', touched.size);
if (process.argv.includes('--write')) for (const id of touched) { const t = tasks.get(id); fs.writeFileSync(t.file, JSON.stringify(t.task, null, 2) + (t.text.endsWith('\n') ? '\n' : '')); }

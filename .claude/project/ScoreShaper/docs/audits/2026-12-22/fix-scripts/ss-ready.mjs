// Lists the next tasks whose depends_on are all done, in the real order: node ss-ready.mjs <count>
import fs from 'node:fs';
const count = Number(process.argv[2] ?? 20);
const order = JSON.parse(fs.readFileSync(new URL('ss-real.json', import.meta.url), 'utf8'));
const read = id => { const file = `ScoreShaper/tasks/${id}.json`; return fs.existsSync(file) ? JSON.parse(fs.readFileSync(file, 'utf8')) : null; };
let shown = 0;
for (const [id] of Object.entries(order).sort((a, b) => a[1] - b[1])) {
  const task = read(id);
  if (!task || task.tracking.status !== 'todo') continue;
  const open = (task.tracking.depends_on ?? []).filter(other => { const found = read(other); return found && found.tracking.status !== 'done'; });
  if (open.length > 0) continue;
  const files = (task.context.relevant_files || []).map(f => (f.path || f).split('/').pop()).slice(0, 5).join(' ');
  console.log(`${id} | ${task.task.title.replace(/^Fix /, '').slice(0, 110)} | ${files}`);
  if (++shown >= count) break;
}

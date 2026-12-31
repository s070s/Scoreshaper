// Lists open parent tasks whose subtasks are all done (run in handoffs).
import fs from 'node:fs';
const folder = 'ScoreShaper/tasks';
const open = fs.readdirSync(folder).filter(name => /^SS-QB.*\.json$/.test(name)).map(name => JSON.parse(fs.readFileSync(`${folder}/${name}`, 'utf8')));
const openIds = new Set(open.map(task => task.task_id));
for (const task of open) {
  const done = fs.readdirSync(`${folder}/done`).some(name => new RegExp(`^${task.task_id}-?[A-Z0-9]+\\.json$`).test(name) && name !== `${task.task_id}.json`);
  const children = [...openIds].some(id => id !== task.task_id && id.startsWith(task.task_id) && /^-?\d+/.test(id.slice(task.task_id.length)));
  if (done && !children) console.log(task.task_id, task.tracking.status, task.task.title.slice(0, 80));
}

// Real order of work: the first open task (byOrder) whose depends_on are all done, again and again.
// Writes ss-real.json {id: place} and lists sentences whose "there already" / "later task" does not fit that order.
import fs from 'node:fs';
import path from 'node:path';
const dir = 'ScoreShaper/tasks';
const audit = 'ScoreShaper/docs/audits/2026-12-22/';
const tasks = fs.readdirSync(dir).filter(f => /^SS-.*\.json$/.test(f)).map(f => JSON.parse(fs.readFileSync(path.join(dir, f), 'utf8'))).filter(t => t.tracking);
const open = tasks.filter(t => t.tracking.status !== 'done');
open.sort((a, b) => a.tracking.execution_order - b.tracking.execution_order || (a.task_id < b.task_id ? -1 : 1));
const done = new Set(tasks.filter(t => t.tracking.status === 'done').map(t => t.task_id));
const place = {};
let n = 0;
const waiting = new Set(open);
while (waiting.size) {
  const next = open.find(t => waiting.has(t) && t.tracking.depends_on.every(id => done.has(id) || !tasks.some(x => x.task_id === id)));
  if (!next) break;
  waiting.delete(next); done.add(next.task_id); place[next.task_id] = ++n;
}
fs.writeFileSync(process.env.TEMP + '/claude/ss-real.json', JSON.stringify(place));
console.log('open', open.length, 'placed', n, 'stuck', waiting.size);
const map = JSON.parse(fs.readFileSync(audit + 'task-map.json', 'utf8'));
const taskOf = id => typeof map[id] === 'string' ? map[id] : map[id]?.task ?? map[id]?.[0];
const early = /(is|are) (there|built|in place|done)( already)?\b|already (there|built|made|done|exists)|has (already )?(run|been built|been done|changed)|runs? before|built before|was built|an earlier task|comes before/i;
const late = /a later task|later tasks?|built later|comes later|runs? after|is built after|not (there|exist|built) yet|does not exist yet|comes after/i;
const rows = [];
for (const t of open) {
  const { tracking, ...rest } = t; const text = JSON.stringify(rest);
  const own = place[t.task_id];
  for (const s of new Set(text.replace(/\\n/g, '\n').split(/(?<=[.;:!?])\s+|\n/))) {
    const e = early.test(s), l = late.test(s);
    if (!e && !l) continue;
    const ids = new Set([...s.matchAll(/SS-[A-Z0-9]+(?:-[A-Z0-9]+)+/g)].map(m => m[0]).filter(id => place[id]));
    for (const m of s.matchAll(/R\d+-[A-Z]+\d+-\d{3}/g)) { const id = taskOf(m[0]); if (id && place[id]) ids.add(id); }
    ids.delete(t.task_id);
    for (const id of ids) {
      const before = place[id] < own;
      if (l && !e && before) rows.push(['LATE?', t.task_id, own, id, place[id], s]);
      if (e && !l && !before) rows.push(['EARLY?', t.task_id, own, id, place[id], s]);
    }
  }
}
fs.writeFileSync(process.env.TEMP + '/claude/ss-real-rows.json', JSON.stringify(rows, null, 1));
console.log('rows', rows.length, 'LATE?', rows.filter(r => r[0] === 'LATE?').length, 'EARLY?', rows.filter(r => r[0] === 'EARLY?').length);
for (const r of rows) console.log(r[0], r[1], r[2], '|', r[3], r[4], '|', r[5].slice(0, 260));

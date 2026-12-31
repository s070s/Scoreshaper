// node ss-blockers.mjs [N]: the ready tasks (no open dependency, status todo) with how many open high and medium tasks wait for them, directly or through others.
import fs from 'node:fs';
const dir = 'C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project/ScoreShaper/tasks/';
const tasks = new Map();
for (const f of fs.readdirSync(dir)) {
  const m = f.match(/^(SS-QB[\w-]*-([ABC])\d+)\.json$/); if (!m) continue;
  const text = fs.readFileSync(dir + f, 'utf8'); const j = JSON.parse(text); const deps = [];
  const walk = o => { if (o && typeof o === 'object') for (const [k, v] of Object.entries(o)) { if (k === 'depends_on' && Array.isArray(v)) deps.push(...v.map(x => typeof x === 'string' ? x : x.task_id ?? x.id)); else walk(v); } };
  walk(j);
  tasks.set(m[1], { sev: m[2], deps, status: j.tracking?.status, title: j.task?.title ?? '' });
}
for (const t of tasks.values()) t.open = t.deps.filter(d => tasks.has(d));
const back = new Map(); for (const [id, t] of tasks) for (const d of t.open) (back.get(d) ?? back.set(d, []).get(d)).push(id);
const behind = id => { const seen = new Set(); const go = x => { for (const n of back.get(x) ?? []) if (!seen.has(n)) { seen.add(n); go(n); } }; go(id); return [...seen]; };
const rows = [...tasks].filter(([, t]) => !t.open.length && t.status === 'todo').map(([id, t]) => { const b = behind(id); return { id, t, a: b.filter(x => tasks.get(x).sev === 'A').length, m: b.filter(x => tasks.get(x).sev === 'B').length }; });
rows.sort((x, y) => (y.t.sev === 'A') - (x.t.sev === 'A') || y.a - x.a || y.m - x.m || x.t.sev.localeCompare(y.t.sev));
const n = { A: 0, B: 0, C: 0 }; for (const t of tasks.values()) n[t.sev]++;
console.log(`open: high ${n.A}, medium ${n.B}, low ${n.C}; ready ${rows.length}`);
for (const r of rows.slice(0, Number(process.argv[2] ?? 30))) console.log(`${r.id}  frees ${r.a} high ${r.m} medium | ${r.t.title.slice(0, 150)}`);

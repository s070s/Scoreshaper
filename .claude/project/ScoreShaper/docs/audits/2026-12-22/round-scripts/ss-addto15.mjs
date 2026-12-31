// node ss-addto12.mjs <out.json> <extras.json or -> [--merge] J05 J01 U03 ... (round 10). Texts "ADD TO <task> (<finding>)[, in place of ...]: '<words>'" become the input of ss-hints.mjs.
// --merge: findings and extras of reviews (J files) are joined with the known finding whose repair they correct (review.json merged).
import fs from 'node:fs';
const A = 'ScoreShaper/docs/audits/2026-12-22/', ROUND = 'r15';
const args = process.argv.slice(2).filter((a) => a !== '--merge');
const [out, extrasFile, ...names] = args;
const map = JSON.parse(fs.readFileSync(A + 'task-map.json', 'utf8'));
const review = JSON.parse(fs.readFileSync(A + 'review.json', 'utf8'));
const kept = JSON.parse(fs.readFileSync(A + 'kept.json', 'utf8'));
const keptAs = new Map(kept.flatMap((f) => [[f.id, f.id], ...f.also.map((o) => [o.id, f.id])]));
const reviews = JSON.parse(fs.readFileSync(A + 'lanes.json', 'utf8')).sweeps.filter((t) => /S23|S2[5-8]|S30/.test(t.id)).map((t) => t.id);
const isReview = (n) => reviews.includes(n);
const notes = {}, tasks = {}, first = {};
const put = (m, k, t) => { if (m[k]?.includes(t)) return; m[k] = m[k] ? m[k] + ' ' + t : t; };
for (const n of names) {
  const v = JSON.parse(fs.readFileSync(`${A}verdicts/${ROUND}/${n}.json`, 'utf8'));
  const dead = (x) => ['refuted'].includes(x.verdict);
  const texts = [...Object.entries(v.verdicts).flatMap(([id, x]) => (dead(x) ? [[id, x.why || '']] : [[id, x.why || ''], [id, (x.why || '').includes('ADD TO ') ? '' : x.fix || '']])), ...(v.extra || []).map((e) => [e.id, e.fix || ''])];
  for (const [id, text] of texts) for (const part of text.split(/ADD TO /).slice(1)) {
    const m0 = part.match(/^(\S+?)(?: \(([^)]*)\))?(, in place of [^:]*)?: '((?:[^']|(?<=\w)'(?=\w))*)'/);
    if (!m0) { console.log('BY HAND', id, part.slice(0, 200)); continue; }
    const place = m0[3] ? m0[3].slice(2).replace(/^i/, 'I') + ': ' : '';
    const tag = isReview(n) ? `(${id}; goes before the plan where the two differ) ` : m0[4].includes(id) ? '' : `(${id}) `;
    const words = tag + place + m0[4].replace(/^\(goes before the plan[^)]*\) ?/, '');
    const named = (m0[2] || '').match(/R\d+-V?[A-Z]+\d+-\d+/)?.[0] || (/^R\d+-/.test(m0[1]) ? m0[1] : null);
    const finding = named && (keptAs.get(named) ?? named);
    if (finding && (map[finding] || finding.startsWith('R15'))) {
      if (map[finding] && /^SS-/.test(m0[1]) && map[finding] !== m0[1]) console.log('OTHER TASK', id, m0[1], finding, map[finding]);
      put(notes, finding, words); first[id] ??= finding;
    } else put(tasks, m0[1], words + ' (audit of 2026-12-22)');
  }
  if (!isReview(n)) for (const [id, x] of Object.entries(v.verdicts)) if (!dead(x) && x.verdict !== 'duplicate' && first[id] && !(x.fix || '').trim()) console.log('JOIN BY HAND?', id, first[id]);
  if (isReview(n)) for (const id of [...Object.entries(v.verdicts).filter(([, x]) => !dead(x) && x.verdict !== 'duplicate').map(([k]) => k), ...(v.extra || []).map((e) => e.id)]) {
    console.log('JOIN', id, '->', first[id] ?? 'NOTHING FOUND');
    if (first[id] && process.argv.includes('--merge')) review.merged[id] = first[id];
  }
}
if (process.argv.includes('--merge')) fs.writeFileSync(A + 'review.json', JSON.stringify(review, null, 1) + '\n');
const extra = extrasFile === '-' ? {} : JSON.parse(fs.readFileSync(extrasFile, 'utf8'));
fs.writeFileSync(out, JSON.stringify({ round: ROUND, together: [], notes, tasks, extra }, null, 1));
for (const [k, t] of Object.entries({ ...notes, ...tasks })) console.log(k, map[k] ?? '', t.length, t.slice(0, 90));

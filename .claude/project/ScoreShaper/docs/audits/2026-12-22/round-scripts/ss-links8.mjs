// run from the handoffs root: node ss-links8.mjs [--write]
// `after`: the round 8 finding is built after these. `before`: the round 8 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
const path = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R8-U10-003': ['R1-C03-006', 'R3-D14-003', 'R7-H06-004'], 'R8-U09-002': ['R2-B02-004', 'R7-H20-003'],
  'R8-U01-001': ['R1-C12-009', 'R1-C12-008'], 'R8-U02-001': ['R7-VU04-001'], 'R8-U02-002': ['R5-U02-001'], 'R8-U03-001': ['R5-F03-002'], 'R8-U03-002': ['R7-H07-005'], 'R8-U03-003': ['R7-H08-004', 'R7-H08-002', 'R8-U03-001'],
  'R8-U04-001': ['R1-U04-002', 'R7-H03-003'], 'R8-VU04-001': ['R1-U04-002'], 'R8-VU04-002': ['R3-D20-002'], 'R8-VU05-001': ['R7-H03-001', 'R3-D02-001'],
  'R8-VU06-001': ['R1-U06-004', 'R2-U04-001', 'R7-H10-005'], 'R8-VU06-002': ['R7-H10-006', 'R2-B04-007'], 'R8-U07-001': ['R1-C05-002', 'R1-C05-004'], 'R8-VU07-001': ['R2-B01-005', 'R5-F03-003', 'R7-H13-001', 'R2-B01-003'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R8-U10-002': ['R1-C07-009'], 'R8-U09-001': ['R2-B16-005'],
  'R8-U05-001': ['R4-E13-005'],
};
const together = [
  ['R8-U04-001', 'R8-VU04-001'],
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 8 findings without a link:', list.filter((f) => f.id.startsWith('R8') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(path, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(path, text);
  fs.writeFileSync(process.env.TEMP + '/claude/ss-before8.json', JSON.stringify(before, null, 1));
  console.log('written');
}

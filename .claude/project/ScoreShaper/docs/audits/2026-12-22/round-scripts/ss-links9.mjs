// run from the handoffs root: node ss-links9.mjs [--write]
// `after`: the round 9 finding is built after these. `before`: the round 9 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R9-K05-002': ['R9-K01-001'], 'R9-K03-001': ['R1-U06-001', 'R1-U06-004', 'R2-B15-010'], 'R9-VK02-001': ['R1-C04-001'],
  'R9-K05-001': ['R1-C10-011'], 'R9-K05-005': ['R5-U09-001'], 'R9-K05-010': ['R5-F19-001'], 'R9-VK03-001': ['R3-D01-008'],
  'R9-K11-002': ['R1-C01-002'], 'R9-K11-004': ['R1-C04-006'], 'R9-K07-001': ['R2-B01-001', 'R1-C07-001'], 'R9-VK07-002': ['R9-K07-001', 'R3-D20-002'],
  'R9-K08-002': ['R1-C11-005'], 'R9-K15-003': ['R6-G15-006'], 'R9-K14-003': ['R1-U03-006'],
  'R9-K16-001': ['R3-D06-002', 'R9-K01-002'], 'R9-K17-002': ['R9-K15-004'], 'R9-VK18-001': ['R4-E01-001'], 'R9-VK18-002': ['R9-VK18-001'],
  'R9-K19-001': ['R4-E07-002'], 'R9-K19-002': ['R2-B05-003'], 'R9-K19-003': ['R2-B03-011'], 'R9-K01-005': ['R4-E07-002'], 'R9-VK01-001': ['R4-E07-002'], 'R9-VK19-001': ['R4-E07-002', 'R4-E06-004'], 'R9-VK20-001': ['R2-B02-004'],
  'R9-U01-003': ['R2-U09-004'], 'R9-U02-001': ['R1-C02-001', 'R1-C02-002'], 'R9-U03-002': ['R2-U03-003'], 'R9-U03-003': ['R7-VH02-001', 'R4-E11-002'], 'R9-U04-001': ['R5-U05-004'], 'R9-VU04-001': ['R2-B03-002'],
  'R9-U05-001': ['R6-G03-001'], 'R9-U07-001': ['R1-C12-012'], 'R9-U07-002': ['R1-C11-006'],
  'R9-K02-003': ['R7-H07-006'], 'R9-K03-002': ['R4-VE12-001'], 'R9-K03-004': ['R3-D05-001'], 'R9-K04-001': ['R1-C02-008'], 'R9-K06-002': ['R1-C02-003'], 'R9-K06-003': ['R1-C02-003'], 'R9-K09-002': ['R1-C17-015', 'R3-D17-003'],
  'R9-U06-002': ['R7-U06-002'], 'R9-U06-004': ['R3-D12-003', 'R1-C17-018'], 'R9-U06-005': ['R5-U06-001', 'R1-C01-012', 'R6-U08-001'], 'R9-U08-001': ['R6-U08-001'], 'R9-VU08-001': ['R1-C05-013', 'R6-G12-001'],
  'R9-U09-001': ['R1-C18-012'], 'R9-U10-001': ['R5-F15-003'], 'R9-U10-003': ['R1-C09-009'], 'R9-U10-004': ['R1-C15-005'], 'R9-VU10-001': ['R1-U02-004'],
  'R9-K10-006': ['R3-U01-001'], 'R9-K10-009': ['R1-C15-005'], 'R9-K12-002': ['R4-E04-001'], 'R9-K12-003': ['R3-D07-001'], 'R9-K13-006': ['R2-B05-001', 'R6-U06-003'], 'R9-K13-008': ['R1-U08-002'], 'R9-K14-002': ['R1-C06-022', 'R2-B17-005', 'R1-C03-012'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R9-K07-001': ['R3-D20-002'], 'R9-VK07-001': ['R5-U08-001'], 'R9-K08-001': ['R1-C11-005'], 'R9-K15-002': ['R1-C14-013'],
  'R9-K17-001': ['R7-H19-004'], 'R9-K18-001': ['R7-H10-003'], 'R9-U02-001': ['R1-U02-003'], 'R9-VU04-001': ['R6-U03-001'], 'R9-K02-002': ['R1-C04-001'], 'R9-U04-001': ['R1-C06-014'],
};
const together = [
  ['R9-K10-001', 'R9-K10-002'],
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 9 findings without a link:', list.filter((f) => f.id.startsWith('R9') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before9.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

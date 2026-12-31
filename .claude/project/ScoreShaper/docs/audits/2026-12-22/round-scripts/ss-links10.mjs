// run from the handoffs root: node ss-links10.mjs [--write]
// `after`: the round 10 finding is built after these. `before`: the round 10 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R10-VU10-001': ['R10-U10-001'],
  'R10-U10-002': ['R5-F10-006'],
  'R10-U10-001': ['R1-C14-002', 'R4-E06-001'],
  'R10-U09-005': ['R1-C14-008', 'R1-C14-007'],
  'R10-U09-004': ['R3-U09-003'],
  'R10-U09-002': ['R9-K17-002'],
  'R10-U09-001': ['R1-C06-010'],
  'R10-VU08-002': ['R10-U08-004', 'R6-U01-001'],
  'R10-U08-004': ['R1-C01-018'],
  'R10-U08-003': ['R10-U08-001'],
  'R10-U06-004': ['R10-U06-001', 'R6-G01-001'],
  'R10-U05-002': ['R10-U05-001'],
  'R10-VU02-002': ['R1-C13-002'],
  'R10-U03-001': ['R9-U03-002', 'R10-U01-003', 'R3-U03-002'],
  'R10-U02-002': ['R6-U02-001'],
  'R10-U02-001': ['R1-U02-009'],
  'R10-VL18-002': ['R9-K19-004'],
  'R10-U01-002': ['R1-U06-010'],
  'R10-U01-001': ['R10-L12-002'],
  'R10-L18-003': ['R3-D04-012'],
  'R10-L18-001': ['R3-D20-002', 'R1-C07-002', 'R2-B01-001'],
  'R10-L19-003': ['R1-C11-008'],
  'R10-L19-001': ['R9-K02-002'],
  'R10-L17-003': ['R3-D13-003'],
  'R10-VL17-001': ['R10-L17-001'],
  'R10-L16-004': ['R1-U09-001'],
  'R10-L16-001': ['R6-U09-003'],
  'R10-L15-007': ['R10-L15-002'],
  'R10-L15-006': ['R3-D09-005'],
  'R10-L15-003': ['R3-D04-012'],
  'R10-L15-002': ['R3-D09-005'],
  'R10-L14-007': ['R7-H16-003', 'R4-U06-003', 'R1-C09-008'],
  'R10-L14-006': ['R7-VU08-001'],
  'R10-L14-001': ['R6-U05-004'],
  'R10-L13-002': ['R1-C02-003', 'R9-K06-003'],
  'R10-VL12-001': ['R3-U03-001'],
  'R10-L12-002': ['R3-D15-004'],
  'R10-L12-001': ['R4-E05-001', 'R4-E05-002', 'R7-H08-001'],
  'R10-L11-007': ['R10-L11-003', 'R6-G03-002', 'R7-H14-012'],
  'R10-L11-006': ['R1-C04-015'],
  'R10-L11-005': ['R5-U06-001'],
  'R10-L11-004': ['R3-D18-003'],
  'R10-L11-003': ['R3-D18-003', 'R1-C04-005'],
  'R10-VL09-001': ['R3-VD12-001'],
  'R10-L09-009': ['R6-G03-001'],
  'R10-L09-006': ['R1-C04-004'],
  'R10-L09-005': ['R1-C04-009'],
  'R10-L09-004': ['R6-G05-004', 'R6-G01-001'],
  'R10-L09-002': ['R1-C04-009'],
  'R10-L09-001': ['R6-G01-001'],
  'R10-VL08-001': ['R1-C10-013', 'R5-U07-001'],
  'R10-L08-002': ['R1-C10-004', 'R2-B11-008'],
  'R10-L08-001': ['R1-C06-013', 'R7-H12-005'],
  'R10-L07-004': ['R1-C05-015', 'R4-E13-003'],
  'R10-L07-002': ['R1-U06-001', 'R9-K03-001'],
  'R10-VL06-002': ['R7-H15-006'],
  'R10-VL06-001': ['R1-C08-001'],
  'R10-L03-002': ['R2-B03-009'],
  'R10-L03-001': ['R4-E07-002', 'R2-B03-007'],
  'R10-L06-004': ['R10-L06-002'],
  'R10-L05-002': ['R6-G08-005', 'R6-G16-001', 'R2-B02-002'],
  'R10-VL05-001': ['R10-L05-002', 'R8-VU06-001'],
  'R10-L05-003': ['R10-L05-001'],
  'R10-L04-002': ['R6-G17-001', 'R10-L04-001'],
  'R10-L04-001': ['R5-U04-002', 'R2-U04-003'],
  'R10-L02-006': ['R2-U06-003', 'R1-U06-003'],
  'R10-L02-002': ['R2-B15-002', 'R6-U08-001'],
  'R10-L02-001': ['R7-U06-002', 'R9-U06-002', 'R2-U06-003'],
  'R10-L01-006': ['R1-U06-001', 'R1-U06-004', 'R9-K03-001', 'R2-B15-002'],
  'R10-L01-005': ['R2-B15-007', 'R10-L01-002'],
  'R10-L01-003': ['R2-B15-008'],
  'R10-L01-002': ['R2-B15-002'],
  'R10-L01-001': ['R2-B15-008', 'R3-D04-002'],
  'R10-L22-001': ['R5-F17-002'],
  'R10-VL02-001': ['R1-C09-006'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R10-U08-002': ['R7-H19-002'],
  'R10-U01-003': ['R9-U07-001'],
  'R10-L17-001': ['R4-E18-003'],
  'R10-L14-004': ['R3-U04-004'],
  'R10-L13-001': ['R9-K06-001'],
  'R10-VL08-001': ['R1-C10-014'],
  'R10-L06-001': ['R3-D02-003'],
  'R10-L03-001': ['R1-C06-013'],
  'R10-L05-001': ['R2-B03-015'],
};
const together = [
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 10 findings without a link:', list.filter((f) => f.id.startsWith('R10') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before10.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

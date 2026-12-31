// run from the handoffs root: node ss-links16.mjs [--write]
// `after`: the round 16 finding is built after these. `before`: the round 16 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R16-VU10-001': ['R5-F20-002'],
  'R16-U10-002': ['R1-U03-002', 'R1-C18-004'],
  'R16-U10-001': ['R7-H06-004', 'R9-K11-001', 'R1-U10-010'],
  'R16-U09-003': ['R1-C09-008', 'R4-E06-003', 'R7-H16-002', 'R16-U04-001'],
  'R16-U09-002': ['R14-Q04-002', 'R2-B11-005'],
  'R16-U09-001': ['R2-B05-004', 'R15-U09-001'],
  'R16-VU08-001': ['R9-K19-001', 'R5-F07-006'],
  'R16-U08-001': ['R1-C02-003', 'R1-C03-004'],
  'R16-U07-001': ['R4-E15-004'],
  'R16-VU07-001': ['R4-E15-004'],
  'R16-U06-001': ['R14-VU10-001', 'R11-VM16-002'],
  'R16-U04-001': ['R7-H09-003', 'R9-K19-001', 'R7-H16-002'],
  'R16-VU05-001': ['R14-Q13-003'],
  'R16-U05-002': ['R1-VC13-002', 'R2-U07-001', 'R16-VT13-001'],
  'R16-U05-001': ['R5-F12-002'],
  'R16-U02-001': ['R1-C09-005', 'R3-U02-001', 'R12-U04-003', 'R3-U10-003', 'R1-U02-003'],
  'R16-VU01-001': ['R2-B18-004'],
  'R16-U01-001': ['R1-C07-007', 'R14-Q19-004', 'R10-L06-001'],
  'R16-T25-003': ['R2-B03-011', 'R3-VU07-002', 'R15-VS10-001'],
  'R16-VT24-001': ['R4-E06-008', 'R16-T24-001'],
  'R16-T24-001': ['R7-U08-002'],
  'R16-T23-001': ['R13-P18-001', 'R1-C08-005'],
  'R16-VT22-002': ['R2-B12-003'],
  'R16-VT22-001': ['R4-E03-002', 'R15-VS21-001'],
  'R16-T22-001': ['R1-VC01-001', 'R2-B12-002'],
  'R16-T20-002': ['R4-E09-007', 'R3-D09-006', 'R7-U08-002', 'R6-G07-001', 'R1-C06-002'],
  'R16-T20-001': ['R16-T09-001', 'R4-E11-003', 'R3-D04-004', 'R3-D05-001', 'R7-H06-003', 'R3-D10-001'],
  'R16-T19-001': ['R7-VH06-001', 'R14-VQ28-001', 'R15-S14-001', 'R9-VK06-001'],
  'R16-VT17-001': ['R12-U02-002', 'R1-U02-004'],
  'R16-T17-001': ['R1-C02-015', 'R2-B16-007', 'R2-B16-008'],
  'R16-VT15-003': ['R5-F12-002', 'R11-U01-001', 'R4-E19-001'],
  'R16-VT15-002': ['R13-P08-001', 'R2-B05-004'],
  'R16-VT15-001': ['R4-E22-002', 'R6-G04-004', 'R5-F12-002'],
  'R16-T14-006': ['R1-C14-006'],
  'R16-T14-005': ['R1-C14-006', 'R1-C14-013'],
  'R16-VT16-001': ['R1-C02-001', 'R1-C02-002', 'R1-C02-012'],
  'R16-T16-003': ['R1-U02-004'],
  'R16-VT13-003': ['R1-C09-016'],
  'R16-VT13-002': ['R12-U10-001'],
  'R16-VT13-001': ['R3-D03-010', 'R2-U04-003'],
  'R16-T13-006': ['R15-U01-002'],
  'R16-T13-005': ['R1-C17-014', 'R6-G04-003'],
  'R16-T13-003': ['R2-U07-003', 'R11-U07-001', 'R14-Q14-004'],
  'R16-T13-001': ['R1-C12-017', 'R2-U04-003', 'R4-E22-002'],
  'R16-VT12-001': ['R13-VP14-001', 'R10-L15-005'],
  'R16-T12-003': ['R10-L15-004'],
  'R16-T12-001': ['R1-C17-011'],
  'R16-T11-005': ['R4-E15-004', 'R11-M04-001'],
  'R16-T11-004': ['R1-C10-009'],
  'R16-T11-003': ['R2-B09-002'],
  'R16-T11-002': ['R1-C10-011'],
  'R16-T11-001': ['R4-E15-004', 'R11-M04-001'],
  'R16-T10-002': ['R3-D04-008'],
  'R16-T10-001': ['R2-B03-011', 'R9-K19-003', 'R6-G16-003'],
  'R16-T09-002': ['R4-E08-001', 'R4-E08-002', 'R3-D01-009', 'R7-H07-004', 'R2-B03-011'],
  'R16-T09-001': ['R4-E11-003', 'R3-D04-004', 'R7-H06-003'],
  'R16-T08-001': ['R4-U08-003'],
  'R16-T07-001': ['R4-E17-006', 'R4-U07-003', 'R5-F02-002'],
  'R16-VT06-001': ['R16-T06-001'],
  'R16-T06-002': ['R11-M02-001', 'R4-U08-001', 'R16-T06-001'],
  'R16-T06-001': ['R1-C10-003', 'R4-U09-002', 'R6-U07-001', 'R12-N11-001'],
  'R16-T05-004': ['R8-VU06-002'],
  'R16-T05-003': ['R2-B15-008', 'R10-L18-002'],
  'R16-T05-002': ['R2-U06-002'],
  'R16-T05-001': ['R3-D04-006'],
  'R16-T04-002': ['R10-L14-003', 'R6-U09-001'],
  'R16-T04-001': ['R9-K01-004'],
  'R16-VT01-001': ['R14-VQ03-001', 'R10-L03-002'],
  'R16-T01-001': ['R2-B03-004', 'R9-K19-001', 'R2-B11-003', 'R10-L03-002'],
  'R16-T03-002': ['R7-H14-001', 'R7-VH15-001', 'R7-H15-001', 'R16-T02-001'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R16-T10-002': ['R6-G08-003'],
};
const together = [
  ["R16-T17-001","R16-T17-002","R16-T17-004","R16-T17-005"],
  ["R16-T13-002","R16-T13-003"],
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 16 findings without a link:', list.filter((f) => f.id.startsWith('R16') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before16.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

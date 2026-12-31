// run from the handoffs root: node ss-links18.mjs [--write]
// `after`: the round 18 finding is built after these. `before`: the round 18 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R18-VU07-002': ['R3-VU07-002', 'R1-C10-003', 'R16-T06-001'],
  'R18-U07-002': ['R17-W09-002'],
  'R18-U07-001': ['R1-C11-006'],
  'R18-VU07-001': ['R9-K01-001', 'R4-E15-004'],
  'R18-U09-001': ['R5-U05-003', 'R11-VU09-001', 'R12-N06-003'],
  'R18-U05-001': ['R5-F06-005', 'R7-H11-004'],
  'R18-VU02-002': ['R18-VU02-001'],
  'R18-VU02-001': ['R12-U01-003'],
  'R18-X18-002': ['R9-K15-001', 'R10-VL18-001'],
  'R18-X18-001': ['R1-C04-012', 'R12-VN01-001', 'R3-D18-004'],
  'R18-X17-001': ['R1-C03-002'],
  'R18-VX15-002': ['R8-U10-001'],
  'R18-VX15-001': ['R6-G18-003'],
  'R18-X15-001': ['R3-D12-001'],
  'R18-VX14-002': ['R1-C11-010'],
  'R18-VX14-001': ['R3-D03-008', 'R12-N02-007'],
  'R18-X13-001': ['R7-VU05-002', 'R11-M19-001', 'R11-M19-002'],
  'R18-X12-002': ['R1-C11-005', 'R1-C11-007'],
  'R18-X11-004': ['R9-K05-009'],
  'R18-X11-001': ['R7-U05-002'],
  'R18-X10-004': ['R4-E11-002', 'R8-U10-002', 'R7-U03-002', 'R3-D04-012'],
  'R18-X10-002': ['R4-E11-013'],
  'R18-X10-001': ['R2-B15-008', 'R7-H10-003', 'R3-D04-002'],
  'R18-X09-002': ['R6-G02-001', 'R4-E17-007'],
  'R18-VX09-001': ['R11-VM16-002'],
  'R18-VX08-001': ['R15-VU09-001', 'R18-X08-002', 'R16-T06-001'],
  'R18-X08-003': ['R16-T06-001', 'R7-VU05-002', 'R16-VT06-001'],
  'R18-X08-002': ['R1-C10-010'],
  'R18-X08-001': ['R1-C10-001', 'R1-C10-003', 'R1-C10-006'],
  'R18-X07-003': ['R4-E09-002', 'R4-E17-003', 'R18-X07-001'],
  'R18-X07-002': ['R2-B05-006'],
  'R18-X07-001': ['R2-B11-003', 'R7-U08-001', 'R5-U05-004', 'R2-U04-001', 'R1-C05-011', 'R2-B03-007'],
  'R18-X06-001': ['R8-U05-001', 'R8-VU06-001'],
  'R18-X05-001': ['R2-B04-005', 'R1-C06-003'],
  'R18-VX04-002': ['R1-C03-005', 'R2-B15-010'],
  'R18-VX04-001': ['R15-S04-004'],
  'R18-X04-007': ['R1-C11-003'],
  'R18-X04-006': ['R5-U09-001'],
  'R18-X04-004': ['R4-E15-006'],
  'R18-X04-003': ['R5-U09-001', 'R4-U09-001'],
  'R18-X04-002': ['R4-E15-005'],
  'R18-X03-005': ['R14-Q22-002'],
  'R18-X03-002': ['R5-F13-004'],
  'R18-X03-001': ['R1-C09-003', 'R1-C12-004', 'R7-H07-001'],
  'R18-X02-004': ['R4-E17-006', 'R4-U07-003', 'R5-F02-002', 'R16-T07-001'],
  'R18-X02-001': ['R7-VH15-001', 'R17-VW22-001', 'R5-F03-004', 'R16-T03-002'],
  'R18-VX01-001': ['R18-X01-001', 'R5-F07-003'],
  'R18-X01-002': ['R2-B15-007'],
  'R18-X01-001': ['R2-B04-007'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R17-W01-001': ['R17-W05-003'],
};
const together = [
  ["R18-VU07-001","R18-U07-001","R18-U07-002"],
  ["R18-X16-001","R18-VX16-001"],
  ["R18-X08-003","R18-VX04-002"],
  ["R18-X04-004","R18-X04-005"],
  ["R18-X02-001","R18-X02-002"],
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 18 findings without a link:', list.filter((f) => f.id.startsWith('R18') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before18.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

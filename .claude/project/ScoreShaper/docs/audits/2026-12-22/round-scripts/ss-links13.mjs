// run from the handoffs root: node ss-links13.mjs [--write]
// `after`: the round 13 finding is built after these. `before`: the round 13 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R13-U09-005': ['R1-U09-009', 'R10-U10-001'],
  'R13-U09-003': ['R13-U09-001'],
  'R13-U09-001': ['R13-U09-002'],
  'R13-U09-002': ['R13-VU09-001', 'R1-U09-014'],
  'R13-VU10-001': ['R2-U02-002', 'R13-U10-001', 'R5-U02-005'],
  'R13-U10-003': ['R1-C12-007'],
  'R13-U10-002': ['R1-C02-008'],
  'R13-U10-001': ['R1-U02-001', 'R4-E04-001'],
  'R13-VU08-002': ['R13-U08-004', 'R1-C01-013', 'R12-U01-003', 'R12-U04-004'],
  'R13-U08-004': ['R2-B07-002', 'R1-U08-013'],
  'R13-U08-003': ['R12-VN16-001'],
  'R13-U08-002': ['R12-VN16-001', 'R6-VG12-003', 'R13-U08-003'],
  'R13-VU04-001': ['R4-E07-001'],
  'R4-E17-003': ['R13-U05-002'],
  'R4-E17-005': ['R13-U05-001'],
  'R13-U05-001': ['R1-C10-012'],
  'R13-U04-003': ['R1-C05-010', 'R4-E07-002'],
  'R13-U04-002': ['R2-B03-007', 'R2-B03-008'],
  'R13-U04-001': ['R2-B03-008', 'R13-U04-002'],
  'R13-U07-002': ['R1-U07-009', 'R1-C12-017'],
  'R13-U07-001': ['R2-B10-003'],
  'R13-U06-003': ['R6-VG12-001', 'R2-B10-007'],
  'R13-U06-001': ['R1-U06-007'],
  'R13-VU01-001': ['R7-VH16-002'],
  'R13-VU01-002': ['R13-U01-002'],
  'R13-U01-002': ['R10-VU01-001'],
  'R4-E03-003': ['R13-U01-001'],
  'R13-VP21-002': ['R4-E14-005', 'R5-U03-001'],
  'R13-VP21-001': ['R1-C05-001'],
  'R13-P20-002': ['R9-K09-001', 'R1-C17-005', 'R13-P13-002'],
  'R13-P19-001': ['R2-B05-008'],
  'R13-P18-003': ['R1-C02-011'],
  'R13-P18-002': ['R13-P06-001', 'R1-C06-007', 'R2-B03-007', 'R2-B03-008'],
  'R13-P18-001': ['R1-C14-011'],
  'R13-VP15-001': ['R6-U10-001', 'R13-P14-001'],
  'R13-P15-001': ['R11-VM16-002'],
  'R13-VP14-001': ['R10-L15-005'],
  'R13-P17-001': ['R13-P09-002'],
  'R13-P16-002': ['R5-U09-007'],
  'R13-P14-001': ['R6-U10-001', 'R9-K18-002'],
  'R13-P13-003': ['R2-U04-006', 'R12-U04-004'],
  'R13-P13-002': ['R9-K09-001'],
  'R13-P13-001': ['R2-B08-007', 'R3-D08-002'],
  'R13-P12-002': ['R5-U05-001', 'R1-U03-005', 'R7-H17-002'],
  'R13-P12-001': ['R5-U06-003'],
  'R13-P11-002': ['R5-U08-001', 'R9-VK07-001'],
  'R13-P11-001': ['R1-U08-001'],
  'R13-P10-003': ['R7-H09-003'],
  'R13-P10-002': ['R11-VU06-001'],
  'R13-P10-001': ['R11-M01-001', 'R4-E09-005'],
  'R13-VP09-002': ['R1-U02-001'],
  'R13-VP09-001': ['R13-U10-001', 'R1-C17-003', 'R12-U09-002', 'R4-E04-004'],
  'R13-P09-003': ['R1-C08-004', 'R5-F14-001', 'R3-D18-005'],
  'R13-P09-002': ['R1-C15-006'],
  'R13-P09-001': ['R5-F14-005', 'R4-U04-004'],
  'R13-VP07-001': ['R6-G16-001'],
  'R13-P08-001': ['R5-F19-002'],
  'R13-P07-002': ['R12-N10-002', 'R1-C06-005', 'R1-C06-011', 'R5-F06-005'],
  'R13-P07-001': ['R13-P06-001', 'R2-B03-012'],
  'R13-VP06-001': ['R6-G03-001'],
  'R13-VP05-001': ['R7-H03-001', 'R3-D02-001', 'R12-U05-003'],
  'R13-P06-002': ['R1-C06-013', 'R11-M07-004'],
  'R13-P06-001': ['R3-D02-002', 'R5-U03-001', 'R4-U08-001', 'R7-H11-001', 'R11-M17-001'],
  'R13-VP04-001': ['R6-G01-004', 'R11-VM16-002'],
  'R13-VP02-001': ['R13-P02-002'],
  'R13-P02-004': ['R10-U08-003'],
  'R13-P02-003': ['R11-VM16-002'],
  'R13-P02-002': ['R7-H13-001', 'R2-VB01-001', 'R11-VM16-002'],
  'R13-P02-001': ['R9-K11-002', 'R12-N01-013', 'R11-VM16-002'],
  'R13-P01-004': ['R1-U04-001', 'R6-U01-001'],
  'R13-P01-002': ['R7-H16-001', 'R7-H14-002'],
  'R13-P01-001': ['R4-E01-001', 'R11-VM16-002'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R13-VU09-001': ['R1-U09-014'],
  'R13-U10-002': ['R1-C02-012', 'R9-K12-003'],
  'R13-U03-002': ['R3-U03-002', 'R1-C09-017'],
  'R6-G05-003': ['R12-N05-001'],
  'R1-C16-004': ['R1-C13-003', 'R1-C18-002'],
  'R13-VP21-001': ['R12-VN02-002'],
  'R13-P20-001': ['R2-B05-001', 'R9-VK01-001'],
  'R13-P18-003': ['R12-U01-002'],
  'R13-VP08-001': ['R6-G13-008'],
};
const together = [
  ["R13-U05-001","R13-U05-002"],
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 13 findings without a link:', list.filter((f) => f.id.startsWith('R13') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before13.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

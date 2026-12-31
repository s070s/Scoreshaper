// run from the handoffs root: node ss-links11.mjs [--write]
// `after`: the round 11 finding is built after these. `before`: the round 11 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R11-VU09-002': ['R11-U09-002'],
  'R11-VU09-001': ['R1-U09-002'],
  'R11-U09-002': ['R1-U09-002'],
  'R11-U09-001': ['R6-G04-004'],
  'R11-VU10-002': ['R1-U10-004'],
  'R11-U08-002': ['R1-U08-003'],
  'R11-U07-002': ['R2-B08-006', 'R10-U07-001', 'R9-K09-002'],
  'R11-U07-001': ['R2-U07-003', 'R5-F18-002'],
  'R11-VU06-001': ['R5-F01-001'],
  'R11-U05-002': ['R1-C06-003'],
  'R11-U06-002': ['R1-C13-001'],
  'R11-U03-001': ['R4-E11-014'],
  'R11-U04-001': ['R10-L06-003', 'R10-L22-001'],
  'R11-VU02-001': ['R9-K18-002'],
  'R11-U02-002': ['R3-U02-001', 'R1-C09-005', 'R3-U10-003'],
  'R11-U02-001': ['R4-E03-001', 'R1-U02-001'],
  'R11-U01-001': ['R1-C09-003', 'R7-H03-006'],
  'R11-VM18-008': ['R6-G01-001'],
  'R11-VM18-006': ['R6-G01-001'],
  'R11-VM18-005': ['R6-G01-001'],
  'R11-VM18-004': ['R6-G01-001'],
  'R11-VM18-003': ['R6-G01-001'],
  'R11-VM18-002': ['R6-G01-001'],
  'R11-M18-003': ['R6-G01-001'],
  'R11-VM18-001': ['R6-G01-001', 'R11-M05-001'],
  'R11-M18-007': ['R11-M18-008'],
  'R11-M18-006': ['R7-H13-002'],
  'R11-M18-005': ['R11-M05-001', 'R11-VM18-001'],
  'R11-M18-002': ['R6-G01-001', 'R5-F03-001'],
  'R11-VM16-002': ['R11-M16-001', 'R11-M17-001', 'R11-M01-001', 'R7-H07-005', 'R6-G03-002', 'R6-G02-003', 'R5-F03-001'],
  'R11-M17-001': ['R7-VU08-001', 'R2-VB01-001', 'R7-H13-001', 'R7-VH03-001'],
  'R11-VM16-001': ['R7-H07-005', 'R1-U04-002', 'R11-M16-001'],
  'R11-M16-003': ['R1-U04-002', 'R11-M16-001'],
  'R11-M16-002': ['R11-M16-001', 'R8-VU04-001', 'R7-H14-003'],
  'R11-M16-001': ['R1-U04-002', 'R8-VU04-001'],
  'R11-M10-002': ['R7-H20-001', 'R5-F02-001', 'R7-H17-002'],
  'R11-M10-001': ['R9-VK18-001'],
  'R11-M09-003': ['R2-B13-003', 'R1-C09-007'],
  'R11-M09-002': ['R4-E22-002', 'R5-F11-002'],
  'R11-M09-001': ['R4-E14-006', 'R9-K19-001', 'R2-B11-007'],
  'R11-M08-001': ['R2-U05-001'],
  'R11-M07-004': ['R1-C06-013'],
  'R11-M07-003': ['R2-B15-003'],
  'R11-M07-002': ['R11-M01-001'],
  'R11-M07-001': ['R1-C05-002', 'R8-U07-001', 'R4-E08-001', 'R4-E08-002'],
  'R11-M08-002': ['R7-H13-005', 'R3-D02-002'],
  'R11-M19-001': ['R4-VE12-001'],
  'R11-M19-002': ['R11-M19-001'],
  'R11-M06-003': ['R6-U02-001'],
  'R11-M06-001': ['R5-F03-006', 'R7-H07-006'],
  'R11-M05-003': ['R1-C04-005', 'R10-L11-003'],
  'R11-M05-001': ['R6-G01-001'],
  'R11-VM04-001': ['R10-L08-001', 'R1-C10-003'],
  'R11-M04-006': ['R11-M04-002'],
  'R11-M04-003': ['R7-H12-006'],
  'R11-M04-002': ['R10-L08-002'],
  'R11-M04-001': ['R4-E15-004'],
  'R11-M14-002': ['R2-U03-002', 'R3-D15-004', 'R7-H08-005'],
  'R11-VM02-001': ['R6-G17-001', 'R1-C06-012'],
  'R11-M03-001': ['R1-C06-015', 'R6-U09-001'],
  'R11-M02-001': ['R1-C05-001', 'R1-C06-008'],
  'R11-M13-001': ['R4-E05-001', 'R4-E05-002'],
  'R11-M12-003': ['R4-E07-001'],
  'R11-M11-005': ['R6-G18-001', 'R1-C05-017'],
  'R11-M11-004': ['R11-M11-003'],
  'R11-M11-003': ['R11-M01-001', 'R1-C05-011'],
  'R11-M01-001': ['R7-H14-005', 'R7-H14-006', 'R6-U04-001'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R8-U10-001': ['R1-U10-008'],
  'R11-U09-001': ['R6-G06-004'],
  'R1-C06-010': ['R1-C03-001'],
  'R11-VU06-001': ['R8-VU06-001'],
  'R11-U06-002': ['R5-F11-002'],
  'R2-VB01-001': ['R6-G16-002', 'R3-D02-002'],
  'R6-U05-004': ['R6-G03-005'],
  'R2-B03-007': ['R1-C05-007'],
  'R9-K05-004': ['R7-VU04-002'],
  'R11-M09-001': ['R11-M04-005'],
  'R11-M08-001': ['R11-M08-002'],
  'R11-VM04-002': ['R3-D20-002', 'R10-L18-001'],
  'R11-M14-001': ['R1-U03-003'],
  'R11-M03-001': ['R10-L04-003'],
  'R11-M12-003': ['R4-E14-004'],
  'R11-M01-001': ['R10-L02-001', 'R7-H10-004'],
};
const together = [
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 11 findings without a link:', list.filter((f) => f.id.startsWith('R11') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before11.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

// run from the handoffs root: node ss-links15.mjs [--write]
// `after`: the round 15 finding is built after these. `before`: the round 15 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R15-U10-003': ['R9-K09-001', 'R13-P13-002', 'R13-P20-002'],
  'R15-U10-002': ['R1-C02-009', 'R2-B07-001', 'R1-C02-012'],
  'R15-S14-001': ['R14-VQ28-001'],
  'R15-VU07-001': ['R1-C10-009', 'R4-E17-001', 'R5-U07-002'],
  'R15-VU06-001': ['R6-U08-001', 'R7-H19-002'],
  'R15-U06-002': ['R15-S15-002', 'R4-E12-001', 'R2-B15-002'],
  'R15-U06-001': ['R10-L06-002', 'R6-G16-001', 'R3-D15-007'],
  'R15-VU09-002': ['R1-U09-018'],
  'R15-VU09-001': ['R15-U09-001'],
  'R15-U09-001': ['R1-C09-003', 'R2-B11-005'],
  'R15-U08-001': ['R2-U08-003'],
  'R15-VU05-001': ['R3-D15-005', 'R1-U07-002', 'R7-H15-006'],
  'R15-U05-002': ['R3-D15-005', 'R4-E17-007', 'R6-G02-001', 'R7-H13-003', 'R7-H15-006'],
  'R15-U05-001': ['R1-C12-011', 'R15-VU01-001'],
  'R15-U04-002': ['R2-U03-002', 'R3-D15-004'],
  'R15-U04-001': ['R11-M03-001', 'R9-K01-002', 'R14-Q05-004', 'R14-Q05-003'],
  'R15-VU03-001': ['R3-VU07-002'],
  'R15-U03-001': ['R12-U04-004'],
  'R15-U03-002': ['R1-U04-001', 'R8-U10-001'],
  'R15-U02-004': ['R1-C02-003', 'R13-VU10-001'],
  'R15-U02-002': ['R2-B10-001', 'R10-U08-004'],
  'R15-U02-001': ['R4-U02-001', 'R1-U02-002', 'R5-U02-003'],
  'R15-VU01-001': ['R11-M09-002'],
  'R15-U01-002': ['R15-U01-001'],
  'R15-VS28-001': ['R11-M01-001'],
  'R15-S29-002': ['R2-B06-003'],
  'R15-S24-001': ['R11-U03-001', 'R2-B15-007', 'R7-H06-001'],
  'R15-VS21-001': ['R4-E03-002'],
  'R15-VS22-001': ['R15-S22-001'],
  'R15-S22-002': ['R4-U08-001', 'R7-H11-001', 'R7-H11-003', 'R14-Q03-001'],
  'R15-S22-001': ['R4-E17-001', 'R10-VL05-001', 'R5-F07-003'],
  'R15-VS20-001': ['R5-F14-004'],
  'R15-S18-003': ['R15-VS07-001'],
  'R15-S18-004': ['R1-U10-001'],
  'R15-S18-001': ['R2-B10-003'],
  'R15-VS15-002': ['R2-U06-002'],
  'R15-S15-002': ['R2-B15-002'],
  'R15-VS16-001': ['R15-S16-001'],
  'R15-S16-001': ['R6-G06-007', 'R13-P04-002'],
  'R15-VS14-001': ['R1-C02-003'],
  'R15-S14-002': ['R7-U01-002', 'R7-H09-001'],
  'R15-S11-002': ['R7-U10-005'],
  'R15-S11-001': ['R7-U10-005'],
  'R15-VS10-001': ['R3-VU07-002'],
  'R15-S10-002': ['R1-C14-005', 'R7-H13-004'],
  'R15-S09-002': ['R2-B04-006'],
  'R15-S09-001': ['R7-U05-001', 'R2-B04-005'],
  'R15-VS07-001': ['R15-S08-001'],
  'R15-S06-003': ['R2-U02-007'],
  'R15-S06-001': ['R1-C02-012'],
  'R15-S05-003': ['R5-F10-002'],
  'R15-S05-002': ['R2-U09-001', 'R2-U09-003'],
  'R15-S05-001': ['R2-B13-002'],
  'R15-S04-006': ['R1-C17-009', 'R3-U07-005'],
  'R15-S04-004': ['R4-E15-003'],
  'R15-S04-007': ['R14-Q15-002'],
  'R15-S04-003': ['R14-Q15-002'],
  'R15-S04-001': ['R1-C17-009'],
  'R15-VS03-001': ['R1-U09-010'],
  'R15-S03-003': ['R3-D19-002'],
  'R15-S03-001': ['R1-C09-007'],
  'R15-S02-004': ['R9-K12-002', 'R14-Q09-002'],
  'R15-S02-003': ['R15-S02-001', 'R2-U09-001'],
  'R15-VS01-001': ['R13-P16-001'],
  'R15-S01-004': ['R9-K09-001', 'R13-P20-002'],
  'R15-S01-003': ['R2-B06-003'],
  'R15-S01-002': ['R15-S01-001', 'R1-C18-008', 'R1-U09-020'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R15-S03-002': ['R4-E06-003'],
};
const together = [
  ["R15-U01-001","R15-U01-002"],
  ["R15-S16-001","R15-VS16-001"],
  ["R15-S11-001","R15-S11-002"],
  ["R15-S08-001","R15-VS07-001"],
  ["R15-S01-001","R15-S04-005"],
  ["R15-S04-003","R15-S04-007"],
  ["R15-S03-003","R15-S04-002"],
  ["R15-S02-001","R15-S02-003"],
  ["R15-S01-001","R15-S01-002"],
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 15 findings without a link:', list.filter((f) => f.id.startsWith('R15') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before15.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

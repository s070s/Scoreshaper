// run from the handoffs root: node ss-links12.mjs [--write]
// `after`: the round 12 finding is built after these. `before`: the round 12 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R12-U09-005': ['R12-U09-004'],
  'R12-U10-001': ['R2-B10-001'],
  'R12-U09-004': ['R1-C14-008', 'R1-C18-006'],
  'R12-U09-002': ['R1-C17-003', 'R3-D10-004'],
  'R12-N10-002': ['R11-VM16-002'],
  'R12-N06-001': ['R11-VM16-002'],
  'R12-N05-001': ['R11-VM16-002'],
  'R12-VN02-002': ['R11-VM16-002'],
  'R12-VN01-001': ['R11-VM16-002'],
  'R12-N01-013': ['R11-VM16-002'],
  'R12-N01-012': ['R11-VM16-002'],
  'R12-N01-008': ['R11-VM16-002'],
  'R12-N01-004': ['R11-VM16-002'],
  'R12-N01-002': ['R11-VM16-002'],
  'R12-U08-003': ['R5-F15-001'],
  'R12-U08-001': ['R1-U10-004', 'R5-F15-001'],
  'R12-U07-001': ['R5-U04-001', 'R3-D03-010'],
  'R12-U06-002': ['R12-U06-001'],
  'R12-U06-001': ['R5-F05-004', 'R1-U06-003', 'R10-L02-006'],
  'R12-U04-003': ['R1-C09-005'],
  'R12-U04-001': ['R7-H07-005', 'R11-VM16-002'],
  'R12-U03-002': ['R3-D14-002'],
  'R12-U03-001': ['R6-G12-002'],
  'R12-U02-002': ['R1-C02-008'],
  'R12-U02-001': ['R3-D07-001'],
  'R12-U01-003': ['R1-C01-009', 'R11-VU02-001'],
  'R12-U01-002': ['R12-N04-011'],
  'R12-VN18-002': ['R5-U09-001'],
  'R12-VN18-001': ['R6-G05-003'],
  'R12-N17-002': ['R1-C06-011'],
  'R12-N17-001': ['R6-G05-003', 'R1-C03-005', 'R1-C03-011'],
  'R12-VN15-001': ['R5-U09-001', 'R5-U07-001'],
  'R12-N14-001': ['R10-L01-002', 'R3-D03-004', 'R8-VU06-001', 'R11-VU06-001'],
  'R12-N13-003': ['R10-L15-001'],
  'R12-N13-001': ['R5-F04-004', 'R5-F04-001'],
  'R12-N12-001': ['R3-U07-002', 'R1-C10-012', 'R4-E17-002'],
  'R12-N11-002': ['R6-U07-001', 'R12-N11-001'],
  'R12-N11-001': ['R6-U07-001'],
  'R12-N10-003': ['R3-D03-008'],
  'R12-N10-001': ['R2-VB01-001', 'R3-D02-002', 'R11-M17-001'],
  'R12-VN09-001': ['R3-D03-002', 'R1-C05-004'],
  'R12-N08-001': ['R2-VB01-001', 'R11-M17-001', 'R7-H13-005', 'R4-E16-002'],
  'R12-N06-002': ['R4-E11-005', 'R4-E11-006'],
  'R12-VN02-003': ['R12-N02-004', 'R11-VM16-002'],
  'R12-VN02-001': ['R11-M18-009'],
  'R12-VN05-001': ['R7-H13-006', 'R1-C07-004'],
  'R12-N05-002': ['R7-H13-001', 'R11-M16-001', 'R11-VM16-002'],
  'R12-N02-004': ['R6-U01-001', 'R11-VM16-002'],
  'R12-N02-003': ['R11-M18-004', 'R11-VM16-002'],
  'R12-N02-007': ['R3-D03-008'],
  'R12-N02-002': ['R12-N02-007', 'R11-VM16-002'],
  'R12-VN01-002': ['R12-N03-002', 'R11-VM16-002'],
  'R12-VN03-001': ['R2-B07-004'],
  'R12-N03-003': ['R1-C01-018'],
  'R12-N04-007': ['R10-L11-001'],
  'R12-N04-004': ['R3-U01-002'],
  'R12-N04-002': ['R3-U01-001', 'R9-U06-005'],
  'R12-N01-006': ['R11-M18-004', 'R11-VM16-002'],
  'R12-VN01-005': ['R1-C01-008', 'R12-N02-004', 'R11-VM16-002'],
  'R12-VN01-004': ['R11-VM18-006'],
  'R12-N01-010': ['R11-VM18-008', 'R11-VM16-002'],
  'R12-N01-005': ['R11-M18-002'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R12-U05-001': ['R1-C03-001', 'R2-B11-002'],
  'R7-U05-001': ['R11-U05-001'],
  'R7-H07-005': ['R6-U04-001'],
  'R1-C03-002': ['R7-H11-001', 'R7-U08-001'],
  'R10-U01-003': ['R9-U03-002'],
  'R1-U09-001': ['R1-C09-006'],
  'R9-K07-001': ['R1-C07-008'],
  'R11-M18-003': ['R2-B01-002'],
  'R12-VN16-001': ['R3-U08-001'],
  'R3-D05-002': ['R4-E11-005'],
  'R5-U04-001': ['R1-U02-005'],
  'R12-N02-007': ['R4-E17-003'],
  'R12-N04-001': ['R10-L11-001'],
};
const together = [
  ["R12-U05-001","R12-VU05-001"],
  ["R12-U01-002","R12-U01-003"],
  ["R12-N15-001","R12-VN15-001"],
  ["R12-N13-002","R12-N13-004"],
  ["R12-N04-006","R12-N04-008","R12-N04-011"],
  ["R12-N04-003","R12-N04-004"],
  ["R12-N04-002","R12-N04-005","R12-N04-009"],
  ["R12-VN01-004","R12-N01-012"],
  ["R12-VN01-001","R12-N01-009"],
  ["R12-N01-008","R12-VN01-003"],
  ["R12-N01-006","R12-N01-013"],
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 12 findings without a link:', list.filter((f) => f.id.startsWith('R12') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before12.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

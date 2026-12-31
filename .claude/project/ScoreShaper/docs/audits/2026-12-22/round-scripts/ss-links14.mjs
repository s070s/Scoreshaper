// run from the handoffs root: node ss-links14.mjs [--write]
// `after`: the round 14 finding is built after these. `before`: the round 14 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R14-VU09-005': ['R7-H13-001', 'R14-U09-001', 'R11-VM16-002'],
  'R14-VU09-004': ['R7-H07-005', 'R1-C01-002', 'R11-VM16-002'],
  'R14-VU09-003': ['R7-H07-005', 'R11-VM16-002'],
  'R14-VU09-002': ['R7-H07-005', 'R11-M13-002', 'R11-M13-003', 'R11-VM16-002'],
  'R14-VU09-001': ['R7-H07-005', 'R11-VM16-002'],
  'R14-U09-002': ['R12-U09-005'],
  'R14-U09-001': ['R7-VH02-001', 'R1-C01-002', 'R3-U04-004', 'R6-U01-001', 'R7-H14-001', 'R11-VM16-002'],
  'R14-VU10-001': ['R11-VM16-002', 'R7-H16-001'],
  'R14-U05-002': ['R14-Q12-003'],
  'R14-U05-001': ['R1-U10-007', 'R12-U10-001'],
  'R14-VQ28-001': ['R14-Q28-001'],
  'R14-Q28-001': ['R1-C01-001'],
  'R14-VU04-001': ['R9-U01-001', 'R9-VK13-001'],
  'R14-U03-001': ['R10-U01-001'],
  'R14-Q27-001': ['R7-U10-005', 'R7-H18-004', 'R12-U04-002'],
  'R14-U02-001': ['R1-C04-005', 'R10-L11-003'],
  'R14-Q26-002': ['R7-U10-005', 'R10-U01-003'],
  'R14-Q26-001': ['R1-C13-004', 'R1-C14-018'],
  'R14-Q23-001': ['R4-E13-003', 'R1-C05-007', 'R10-L07-004'],
  'R14-VQ22-002': ['R7-U10-005'],
  'R14-Q22-003': ['R10-L15-003'],
  'R14-Q22-002': ['R7-VU08-002', 'R2-B10-004', 'R5-U07-003'],
  'R14-VQ22-001': ['R14-Q22-001'],
  'R14-Q22-001': ['R4-E09-005'],
  'R14-Q21-001': ['R3-VD20-001'],
  'R14-Q20-003': ['R4-E03-002', 'R14-Q14-001'],
  'R14-Q20-002': ['R1-C07-003'],
  'R14-Q20-001': ['R11-M14-001', 'R3-D01-007'],
  'R14-Q19-004': ['R1-C07-007'],
  'R14-Q19-002': ['R1-C14-020'],
  'R14-Q19-001': ['R1-C05-002'],
  'R14-VQ18-002': ['R1-C06-011', 'R12-N17-002'],
  'R14-Q18-003': ['R4-E09-001', 'R5-F17-001', 'R13-VP21-002'],
  'R14-Q18-002': ['R13-U09-005'],
  'R14-Q18-001': ['R13-VP06-001', 'R6-G03-001'],
  'R14-Q17-001': ['R1-VC11-001', 'R1-C11-001', 'R1-C05-002'],
  'R14-Q16-001': ['R1-U04-002'],
  'R14-Q15-002': ['R5-F17-004'],
  'R14-Q14-003': ['R9-K18-002'],
  'R14-Q14-005': ['R3-D04-003'],
  'R14-Q14-004': ['R2-U07-003'],
  'R14-Q13-003': ['R5-F11-001', 'R1-C14-023'],
  'R14-Q13-002': ['R4-E22-002', 'R6-G04-004'],
  'R14-Q13-001': ['R4-E16-002', 'R5-F18-002'],
  'R14-VQ12-001': ['R11-VM16-002'],
  'R14-Q10-003': ['R5-F04-001'],
  'R14-Q10-002': ['R3-VU07-001'],
  'R14-Q10-001': ['R5-F04-004'],
  'R14-Q11-001': ['R2-U02-007'],
  'R14-Q09-007': ['R7-U08-002', 'R4-E09-008'],
  'R14-Q09-006': ['R4-E01-002', 'R1-C18-013', 'R5-F14-007'],
  'R14-Q09-003': ['R1-C16-004'],
  'R14-Q09-002': ['R9-U03-001', 'R2-U08-002'],
  'R14-Q09-001': ['R13-VU06-001', 'R2-B17-002'],
  'R14-VQ08-001': ['R13-U06-001'],
  'R14-Q08-005': ['R2-B10-003'],
  'R14-Q08-004': ['R13-U08-002', 'R13-U08-003'],
  'R14-Q08-003': ['R13-U06-001'],
  'R14-Q08-002': ['R4-E18-006', 'R1-C12-018'],
  'R14-Q08-001': ['R9-VK07-001'],
  'R14-Q07-002': ['R1-C12-002'],
  'R14-Q07-001': ['R1-C12-002'],
  'R14-VQ03-001': ['R6-G04-001'],
  'R14-Q06-006': ['R4-E03-003', 'R2-B16-001', 'R1-C17-013', 'R13-VU01-002'],
  'R14-Q06-005': ['R1-C17-002'],
  'R14-Q06-004': ['R1-C17-002', 'R14-Q06-001'],
  'R14-Q06-003': ['R7-VH16-001'],
  'R14-Q06-002': ['R1-U02-003', 'R9-K04-002', 'R5-F10-001'],
  'R14-Q06-001': ['R1-C17-002'],
  'R14-VQ05-001': ['R2-B03-009', 'R6-G08-005'],
  'R14-Q05-004': ['R14-Q05-003'],
  'R14-Q05-003': ['R14-Q03-002', 'R11-M03-001'],
  'R14-Q05-002': ['R14-VQ03-001', 'R7-U04-003'],
  'R14-VQ04-001': ['R4-E07-002', 'R9-K19-001'],
  'R14-Q04-004': ['R4-E07-002', 'R7-H11-004', 'R9-K01-004'],
  'R14-Q04-003': ['R2-B03-007', 'R7-H10-001'],
  'R14-Q04-002': ['R4-E07-002', 'R2-B11-005'],
  'R14-Q02-002': ['R10-L19-001', 'R5-F10-001'],
  'R14-Q03-003': ['R10-L04-001'],
  'R14-Q03-002': ['R14-VQ03-001', 'R4-E07-001', 'R2-B05-004', 'R2-B03-009', 'R6-U09-001', 'R11-M03-001'],
  'R14-Q03-001': ['R2-B03-002', 'R9-VU04-001'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R14-Q18-001': ['R2-B04-004'],
  'R14-Q16-001': ['R8-VU04-001'],
  'R14-VQ12-001': ['R1-U03-001'],
  'R14-VQ03-001': ['R13-VU04-001'],
  'R14-Q01-001': ['R13-U05-002', 'R4-E17-005', 'R4-E17-003'],
};
const together = [
  ["R14-Q28-001","R14-VQ28-001"],
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 14 findings without a link:', list.filter((f) => f.id.startsWith('R14') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before14.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

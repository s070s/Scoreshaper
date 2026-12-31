// run from the handoffs root: node ss-links17.mjs [--write]
// `after`: the round 17 finding is built after these. `before`: the round 17 finding must be built BEFORE these older ones (older tasks get a dependency, see the end).
import fs from 'node:fs';
import path from 'node:path';
const file = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const list = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/kept.json', 'utf8'));
const keptAs = new Map(list.flatMap((f) => [[f.id, f.id], ...f.also.map((other) => [other.id, f.id])]));
const after = {
  'R17-VU09-001': ['R1-C18-005'],
  'R17-U08-001': ['R2-B15-004', 'R9-VK18-002', 'R9-VK18-001'],
  'R17-VU10-002': ['R5-F15-002', 'R5-F15-003', 'R9-U10-001'],
  'R17-VU10-001': ['R3-U10-001', 'R1-C02-011'],
  'R17-VU05-001': ['R2-B15-008'],
  'R17-VU03-001': ['R9-K18-001'],
  'R17-U03-002': ['R2-U05-001'],
  'R17-VU02-001': ['R7-VU08-001'],
  'R17-U04-001': ['R2-VB01-001', 'R11-M17-001', 'R11-M08-001', 'R11-M08-002'],
  'R17-U01-001': ['R4-VE12-001', 'R9-K03-002', 'R9-U06-001', 'R11-M19-001'],
  'R17-VW22-001': ['R11-VM16-002', 'R7-H15-001'],
  'R17-W22-004': ['R2-B10-002', 'R5-F12-002'],
  'R17-W22-001': ['R16-VT15-002', 'R4-U04-001'],
  'R17-VW20-001': ['R5-F01-004'],
  'R17-VW19-001': ['R5-U05-004', 'R11-M03-001'],
  'R17-W21-001': ['R4-E12-003'],
  'R17-W20-001': ['R4-E10-002', 'R14-Q19-004', 'R10-L18-001'],
  'R17-W19-001': ['R11-M03-001', 'R9-VK01-001'],
  'R17-W18-001': ['R4-E08-003', 'R7-H11-003'],
  'R17-W16-005': ['R15-U01-003'],
  'R17-W16-003': ['R6-U01-002', 'R1-U10-010'],
  'R17-W16-002': ['R9-U01-001', 'R1-C14-013'],
  'R17-W16-001': ['R1-C08-001'],
  'R17-W15-002': ['R1-U01-001'],
  'R17-W15-001': ['R5-U02-002', 'R1-U02-010', 'R1-C02-006', 'R9-K04-001'],
  'R17-VW14-001': ['R16-T20-001'],
  'R17-W14-001': ['R2-B04-004', 'R10-L01-003', 'R6-G07-001'],
  'R17-W13-002': ['R16-U05-002'],
  'R17-VW11-001': ['R4-E22-002', 'R6-G04-004'],
  'R17-W09-003': ['R4-E15-004', 'R4-E14-003'],
  'R17-W09-002': ['R9-K01-001', 'R4-E15-004'],
  'R17-W09-001': ['R14-Q19-001', 'R1-C05-002'],
  'R17-W08-003': ['R7-U05-002', 'R7-U05-004'],
  'R17-W08-002': ['R7-U05-002', 'R7-U05-004'],
  'R17-W07-003': ['R5-F07-001'],
  'R17-W07-002': ['R2-B11-004', 'R16-U09-002'],
  'R17-W07-001': ['R2-B05-001', 'R4-E08-003', 'R7-H11-003', 'R17-W18-001'],
  'R17-W06-001': ['R1-C01-005', 'R4-U07-001', 'R4-U05-003'],
  'R17-W05-003': ['R1-C06-019', 'R2-B05-001', 'R7-H11-003'],
  'R17-W04-002': ['R7-U01-002'],
  'R17-W04-001': ['R2-B01-006', 'R1-C06-011', 'R11-VM16-002'],
  'R17-W01-002': ['R3-D01-002', 'R11-VU06-001', 'R10-L06-002'],
  'R17-W01-001': ['R3-D01-002', 'R3-D01-003', 'R6-G16-001', 'R11-VU06-001'],
  'R17-W03-001': ['R1-C05-011', 'R11-VM16-002', 'R5-F03-001', 'R13-P02-002'],
  'R17-VW02-001': ['R3-U04-001', 'R2-U04-001'],
  'R17-W02-003': ['R1-C10-015'],
  'R17-W02-002': ['R5-F01-003', 'R7-H12-008', 'R1-C05-011'],
  'R17-W02-001': ['R2-U04-001', 'R11-M01-001'],
};
// new finding -> older findings whose task must wait for it
const before = {
  'R17-W11-001': ['R15-S04-004', 'R16-VT15-001'],
};
const together = [
];
let bad = 0;
const ids = [...Object.entries(after).flat(2), ...Object.entries(before).flat(2), ...together.flat()];
for (const id of ids) if (keptAs.get(id) !== id) { bad++; console.log(id, keptAs.has(id) ? `is kept as ${keptAs.get(id)}` : 'unknown'); }
const linked = new Set(ids);
console.log(Object.keys(after).length, 'orders', bad, 'to correct; round 17 findings without a link:', list.filter((f) => f.id.startsWith('R17') && !linked.has(f.id)).map((f) => f.id).join(' '));
if (bad === 0 && process.argv.includes('--write')) {
  let text = fs.readFileSync(file, 'utf8');
  const known = JSON.parse(text);
  for (const group of together) if (!known.together.some((g) => JSON.stringify(g) === JSON.stringify(group))) text = text.replace('"together": [\n', `"together": [\n  ${JSON.stringify(group)},\n`);
  text = text.replace('"after": {\n', '"after": {\n' + Object.entries(after).filter(([id]) => !known.after[id]).map(([id, first]) => `  ${JSON.stringify(id)}: ${JSON.stringify(first)},\n`).join(''));
  JSON.parse(text);
  fs.writeFileSync(file, text);
  fs.writeFileSync(path.join(import.meta.dirname, 'ss-before17.json'), JSON.stringify(before, null, 1));
  console.log('written');
}

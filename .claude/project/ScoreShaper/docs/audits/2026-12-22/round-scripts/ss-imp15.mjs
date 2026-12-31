import fs from 'node:fs';
const v = JSON.parse(fs.readFileSync('ScoreShaper/docs/audits/2026-12-22/verdicts/r15/S28.json', 'utf8')).verdicts['R15-S28-006'].why;
const notes = {};
const lines = v.slice(v.indexOf('Named there, only the line is missing:')).split('BY HAND: ').slice(1);
for (const line of lines) {
  const m = line.match(/^(SS-[A-Z0-9-]+) \((R\d+-[A-Z0-9-]+)\): ([\s\S]*?)(?: Not named there yet, so the place is new:)?\s*$/);
  if (!m) { console.log('NOT READ', line.slice(0, 80)); continue; }
  notes[m[2]] = `The one order of all steps in ScoreReader.Import stands in SS-QB11-C01-C02 (R11-VM16-002): ${m[3].trim()}`;
}
notes['R11-VM16-002'] = '(R15-S28-006, steps of later tasks that had no place yet) (B): the tempo marks that a song hides are hidden here too (R8-U03-002), after all other tempo mark steps, also the sorting; the numbers of the endings (R7-H14-009) anywhere; finger numbers (R10-U06-002) at the end of (B), after the joined grace notes. (D) 4: the harmonics of MusicXML files by the pitch as the file writes it (R10-L09-001) after strings and ties and before the transposition of (D) 5; the bends that are only held over a tie (R10-L09-004) after strings, ties and R12-VN02-003. (D), before the sound of a part is chosen by its name (R12-VN01-002): the names of the parts (R6-G01-004); directly after it, at the end of (D): the finger numbers of guitars and basses (R10-U06-004), because it asks for the sound of the track. (E), first, or anywhere after (D): the limit for huge repeat counts (R9-K10-003). (G), at its end and before (H): the transposition of Capella and alphaTex songs (R2-B01-004). (K): the staff view settings of R10-VL09-001 and R11-M13-004. No step of Import: R9-K10-001 stands in NestingGuard, before the first read.';
const file = process.argv[2];
fs.writeFileSync(file, JSON.stringify({ round: 'r15', together: [], notes, tasks: {}, extra: {} }, null, 1));
console.log(Object.keys(notes).length, 'notes'); for (const [k, t] of Object.entries(notes).slice(12, 28)) console.log(k, t.slice(95));

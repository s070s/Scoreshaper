import fs from 'node:fs';
const [,, note, ...ids] = process.argv;
for (const id of ids) {
  const f = `ScoreShaper/tasks/${id}.json`; const raw = fs.readFileSync(f, 'utf8');
  const n = (raw.match(/"resume_note": (null|"(?:[^"\\]|\\.)*")/g) || []).length;
  if (n !== 1) throw new Error(id + ' ' + n);
  fs.writeFileSync(f, raw.replace(/"resume_note": (null|"(?:[^"\\]|\\.)*")/, (m, old) => `"resume_note": ${JSON.stringify(old === 'null' ? note : JSON.parse(old) + ' ' + note)}`));
}

import fs from 'node:fs';
const A = 'ScoreShaper/docs/audits/2026-12-22/links.json';
const jobs = [
  ['SS-QB-C05-B02', 'R2-B03-004 and R16-T01-001, later tasks, take', 'R2-B03-004, there already, and R16-T01-001, a later task, take'],
  ['SS-QB15-C14-C01', '(SS-QB6-C09-C11, a later task) makes', '(SS-QB6-C09-C11, there already) makes'],
  ['SS-QB15-C15-C01', '(R17-W18-001, a later task, repairs it)', '(R17-W18-001, there already, repairs it)'],
];
for (const [task, from, to] of jobs) for (const file of [`ScoreShaper/tasks/${task}.json`, A]) {
  const text = fs.readFileSync(file, 'utf8'); const count = text.split(from).length - 1;
  if (count) { const next = text.split(from).join(to); JSON.parse(next); fs.writeFileSync(file, next); }
  console.log(task, file.split('/').pop(), count);
}

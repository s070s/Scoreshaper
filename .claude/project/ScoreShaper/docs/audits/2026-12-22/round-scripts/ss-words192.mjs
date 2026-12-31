// R16-U08-001 stays a task of its own: one release holds all repairs, so the version of the list of parts is raised once, in SS-QB-C03-A01
import fs from 'node:fs';
const p='ScoreShaper/docs/audits/2026-12-22/verdicts/r16/U08.json'; const j=JSON.parse(fs.readFileSync(p,'utf8')); const v=j.verdicts['R16-U08-001'];
const cut=/ADD TO SS-QB-C03-A01 \(R1-C02-003\): '[^']*'\.? ?/; if(!cut.test(v.why)) throw new Error('words not found');
v.why=v.why.replace(cut,'The repair is a task of its own after SS-QB-C03-A01: both come in the same release, so the version is raised only once, there. ');
const old='Build it inside SS-QB-C03-A01 (R1-C02-003), in its second commit, because everything it changes in MusicReader changes the fingerprints and _reports/part-index.tsv gets a new version only once, there.';
if(!v.fix.startsWith(old)) throw new Error('fix has other words');
v.fix=v.fix.replace(old,'Build it after SS-QB-C03-A01 (R1-C02-003), which gives _reports/part-index.tsv its new version. This repair changes the fingerprints too, but both come in the same release, so do not raise the version a second time; look only that the version of SS-QB-C03-A01 has not been released before.');
fs.writeFileSync(p,JSON.stringify(j,null,2)+'\n'); console.log('ok');

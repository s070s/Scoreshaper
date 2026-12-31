// R13-P25-003, P25-004, P26-003, P26-004, P26-005: sources of two older findings and the text scripts
import fs from 'node:fs';const A='ScoreShaper/docs/audits/2026-12-22/';
const save=(f,o,old)=>fs.writeFileSync(f,JSON.stringify(o,null,old.match(/\n( +)"/)[1].length)+(old.endsWith('\n')?'\n':''));
const once=(t,a,b)=>{if(t.split(a).length!==2)throw new Error('not once: '+a.slice(0,90));return t.replace(a,()=>b)};
// 1 plan of R4-E04-001
const w25=JSON.parse(fs.readFileSync(A+'verdicts/r13/P25.json','utf8')).verdicts;
const plan=w25['R13-P25-004'].why.match(/ADD TO SS-QB-C04-A04 [^:]*: '([^']*)'/)[1];
let f=A+'verdicts/r4/E04.json',old=fs.readFileSync(f,'utf8'),v=JSON.parse(old);
const keep=v.verdicts['R4-E04-001'].fix.match(/Keep the tolerance of one minute[\s\S]*? holds that\)\./)[0];
v.verdicts['R4-E04-001'].fix=plan+' '+keep;save(f,v,old);
// 2 answer of R7-H18-002
f=A+'findings/r7/H18.json';old=fs.readFileSync(f,'utf8');v=JSON.parse(old);const q=v.findings.find(x=>x.id==='R7-H18-002').question;
const chosen='Only for whole songs: in Compare songs and in Skip same music',why='A drummer plays the same thing, and which number a file has depends on its writer. Repeats and riffs keep the numbers apart, because 84 bars of the songs were written with the other drum on purpose.';
const before=`-> ${q.chosen} (${q.why})`;q.options[1]=chosen;q.chosen=chosen;q.why=why;save(f,v,old);
f='ScoreShaper/tasks/SS-QB7-C03-C06.json';let t=fs.readFileSync(f,'utf8');fs.writeFileSync(f,once(t,before,`-> ${chosen} (${why})`));
f=A+'verdicts/r13/P25.json';t=fs.readFileSync(f,'utf8');fs.writeFileSync(f,once(t,'ADD TO SS-QB7-C03-C06 (R7-H18-002), in place of the settled answer: ','New reason for the settled answer of R7-H18-002 (SS-QB7-C03-C06): '));
// 3 task-texts.mjs
f=A+'task-texts.mjs';t=fs.readFileSync(f,'utf8');
t=once(t,'const SOURCE_MARK = ',`// The four documents of the handoffs folder when only their name stands there (R13-P26-003).
const BARE_HANDOFF_FILE = /(?<![\\w./\\\\-])(PIANO-ROLL-SPEC|PIANO-ROLL-REQUIREMENTS|DECISIONS|EDITOR-FEATURES)\\.md/g;
const HANDOFF_FOLDER = { "PIANO-ROLL-SPEC": "", "PIANO-ROLL-REQUIREMENTS": "", DECISIONS: "questionnaire/2026-12-plan/", "EDITOR-FEATURES": "research/" };
// The finished guide page is built once, at release (R13-P26-004).
const GUIDE_PAGE_SENTENCE = / (?:Build|Make) (?:the (?:HTML )?guide|release\\/ScoreShaper-Guide\\.html) again(?: from the guide| with the project's own script)?\\.(?=\\s|$)/g;
const GUIDE_PAGE_CLAUSE = /,? (?:and|then) (?:build|make) (?:the (?:HTML )?guide|release\\/ScoreShaper-Guide\\.html) again(?! with release\\/)/g;
const SOURCE_MARK = `);
t=once(t,'"C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project/ScoreShaper/docs/$1.md");','"C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project/ScoreShaper/docs/$1.md")\n  .replace(GUIDE_PAGE_SENTENCE, "").replace(GUIDE_PAGE_CLAUSE, "")\n  .replace(BARE_HANDOFF_FILE, (_, name) => `C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project/ScoreShaper/docs/${HANDOFF_FOLDER[name]}${name}.md`);');
fs.writeFileSync(f,t);
// 4 text-only tasks whose words name a test class
f=A+'make-tasks.mjs';t=fs.readFileSync(f,'utf8');
fs.writeFileSync(f,once(t,'  if (isTextOnly) return [{ command: "git diff --check"','  if (isTextOnly && findings.every((finding) => rules.namesInFix(finding, links.notes[finding.id]).length === 0)) return [{ command: "git diff --check"'));
f=A+'repair-tasks.mjs';t=fs.readFileSync(f,'utf8');const own='  const own = findings.flatMap((finding) => rules.namesInFix(finding, links.notes[finding.id]));\n';
t=once(t,own,'');fs.writeFileSync(f,once(t,'  if (isTextOnly && !/',own+'  if (isTextOnly && own.length === 0 && !/'));

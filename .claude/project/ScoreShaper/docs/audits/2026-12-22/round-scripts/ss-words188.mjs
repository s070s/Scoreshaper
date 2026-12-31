import fs from 'node:fs';
const p='ScoreShaper/docs/audits/2026-12-22/verdicts/r16/T01.json';
const j=JSON.parse(fs.readFileSync(p,'utf8'));
const add={
 'R16-T01-001':" Point (4) holds for both ways of EnterRest: after SS-QB10-C08-B01 (R10-L03-002) a note shorter than the chosen length gets its rest from DeleteBeatsCommand.LeaveRests and never comes to Enter. Give that call the widened list too, in the same undo step, and let the cursor beat number go down in the same way. Test: the Rest key with the length 1/4 on an eighth with one and with two grace notes: no grace beat is left, the rest is an eighth, the next letter goes to the next beat, one Undo.",
 'R16-VT01-001':" The steps that move the cursor on after an entry stand in one small method of NoteEntry, which Enter and the short way of EnterRest (R10-L03-002) both use. Test: the Rest key on an eighth before a note with a grace note: the cursor stands on the main note."
};
for(const [id,t] of Object.entries(add)){
  const list=[...(Array.isArray(j.verdicts)?j.verdicts:Object.entries(j.verdicts).map(([k,v])=>Object.assign(v,{__k:k}))),...(j.extras||j.extra||[])];
  const v=list.find(x=>x.id===id||x.__k===id);
  if(!v||!v.fix){console.log('NOT FOUND or no fix',id,v&&Object.keys(v));continue}
  if(v.fix.includes(t.trim())){console.log('there',id);continue}
  v.fix+=t; console.log('ok',id);
}
for(const v of (Array.isArray(j.verdicts)?j.verdicts:Object.values(j.verdicts))) delete v.__k;
if(process.argv[2]==='--write') fs.writeFileSync(p,JSON.stringify(j,null,2)+'\n');

// node ss-rv.mjs r16 T02 T03 : prints verdicts and extras in readable form (run from the handoffs root)
import fs from 'node:fs';const [round,...ids]=process.argv.slice(2);
for(const id of ids){const v=JSON.parse(fs.readFileSync(`ScoreShaper/docs/audits/2026-12-22/verdicts/${round}/${id}.json`,'utf8'));
for(const[k,x]of Object.entries(v.verdicts))console.log('\n##',k,x.verdict,x.severity||'',x.confidence||'',x.title||'',x.duplicate_of||'','\nWHY',x.why.slice(0,5200),x.fix?'\nFIX '+x.fix.slice(0,3200):'');
for(const e of v.extra||[])console.log('\nEXTRA',e.id,e.severity,e.confidence,e.title,'\nP',e.problem,'\nPROOF',e.proof.slice(0,2600),'\nFIX',e.fix)}

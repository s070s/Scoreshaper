// makes the round 12 versions of the working scripts and adapts check-audit.mjs, fixes.mjs and BRIEF.md; run once from the audit folder after round 11 is closed
import fs from 'node:fs';import path from 'node:path';const T=import.meta.dirname+path.sep;
const put=(from,to,change)=>{const old=fs.readFileSync(from,'utf8');const next=change(old);if(next===old)throw new Error('nothing changed: '+from);fs.writeFileSync(to,next);console.log('ok',path.basename(to))};
const must=(s,a,b)=>{if(!s.includes(a))throw new Error('not found: '+a);return s.replaceAll(a,b)};
put(T+'ss-addto11.mjs',T+'ss-addto12.mjs',s=>must(must(must(must(s,"ROUND = 'r11'","ROUND = 'r12'"),"startsWith('R11')","startsWith('R12')"),"ss-addto11.mjs","ss-addto12.mjs"),".chains.filter((t) => t.rounds)",".dives.filter((t) => /N19|N20|N21|N22/.test(t.id))"));
put(T+'ss-close11.sh',T+'ss-close12.sh',s=>must(must(must(must(must(s,'ss-close11','ss-close12'),'ss-addto11','ss-addto12'),'round 11','round 12'),'ss-step.mjs r11','ss-step.mjs r12'),'/r11/','/r12/'));
put(T+'ss-ex11.mjs',T+'ss-ex12.mjs',s=>must(s,'verdicts/r11/','verdicts/r12/'));
put(T+'ss-order11.mjs',T+'ss-order12.mjs',s=>must(must(s,'verdicts/r11','verdicts/r12'),'ss-links11','ss-links12').replaceAll('round 11','round 12'));
put(T+'ss-link11add.mjs',T+'ss-link12add.mjs',s=>must(s,'ss-links11','ss-links12').replaceAll('ss-link11add','ss-link12add').replaceAll('round 11','round 12'));
put(T+'ss-links11.mjs',T+'ss-links12.mjs',s=>must(s,'ss-links11','ss-links12').replaceAll('ss-before11','ss-before12').replaceAll('round 11','round 12').replaceAll("startsWith('R11')","startsWith('R12')").replace(/const after = \{[^]*?\n\};/,'const after = {\n};').replace(/const before = \{[^]*?\n\};/,'const before = {\n};'));
put('check-audit.mjs','check-audit.mjs',s=>must(s,'[CUBDEFGHJKLM]','[CUBDEFGHJKLMN]'));
put('fixes.mjs','fixes.mjs',s=>must(must(s,'...(plan.chains ?? [])]','...(plan.chains ?? []), ...(plan.dives ?? [])]'),'or one of round 11 (all findings of a round)','or one of round 11 or 12 (all findings of a round)'));
put('BRIEF.md','BRIEF.md',s=>must(s,'the journey in `users[].eleventh`. Earlier rounds found more','the journey in `users[].eleventh`. In round 12 it is a dive (`N01`..., `dives` in `lanes.json`: files from other programs element by element, one kind of number or index\nfollowed everywhere, long rows of tools, the quietest files, or planned repairs that meet) or a user with the journey in `users[].twelfth`. Earlier rounds found more'));
const helper=(s)=>s.replaceAll('round 11','round 12').replaceAll('findings\\r11','findings\\r12').replaceAll('findings/r11','findings/r12').replaceAll('verdicts/r11','verdicts/r12').replaceAll('verdicts\\r11','verdicts\\r12').replaceAll('ids R11-','ids R12-');
const copies=(s)=>must(s,'made by the auditors of round 10 and of this round lie','made by the auditors of rounds 10 and 11 and of this round lie');
put(T+'r11-auditor.md',T+'r12-auditor.md',s=>copies(must(must(helper(s),'`chains` for M01-M22, `users[].eleventh` for U01-U10','`dives` for N01-N22, `users[].twelfth` for U01-U10'),'About 1,600 findings','About 1,700 findings')));
put(T+'r11-checker.md',T+'r12-checker.md',s=>copies(helper(s)));

import fs from 'node:fs';import readline from 'node:readline';
const f=process.env.USERPROFILE+'/.claude/projects/C--Users-GS-Desktop-handoffs/21294cde-cfc2-47e1-9865-04c5f3cdd70c.jsonl';
const rl=readline.createInterface({input:fs.createReadStream(f)});const out=[];
for await(const line of rl){if(!line.includes('"subagent_type"'))continue;let j;try{j=JSON.parse(line)}catch{continue}for(const c of j.message?.content??[])if(c.type==='tool_use'&&c.name==='Agent')out.push([c.input.name,c.input.model,c.input.effort,c.input.subagent_type,c.input.prompt])}
console.log(out.length);for(const n of process.argv.slice(2)){const x=out.filter(o=>o[0]===n).pop();console.log('\n#####',x?x.slice(0,4).join(' ')+'\n'+x[4]:n+' none')}
console.log(out.slice(-12).map(o=>o[0]).join(' '));

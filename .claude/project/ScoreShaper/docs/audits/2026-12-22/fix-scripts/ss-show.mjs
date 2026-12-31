// node ss-show.mjs <objective chars> <guidance chars> ID...  (run in handoffs)
import fs from 'node:fs';
const [objective, guidance, ...ids] = process.argv.slice(2);
for (const id of ids) {
  const task = JSON.parse(fs.readFileSync(`ScoreShaper/tasks/${id}.json`, 'utf8'));
  console.log(`===== ${id}\nTITLE: ${task.task.title}\nFILES: ${(task.context?.relevant_files ?? []).map(file => (file.path ?? file).split(/[\\/]/).pop()).join(', ')}\nOBJ: ${task.task.objective.slice(0, +objective)}`);
  for (const line of task.implementation.guidance ?? []) {
    if (/goes before|together|must also|Do this after|Which plan|Settled/i.test(line)) console.log(' - ' + line.slice(0, +guidance));
  }
}

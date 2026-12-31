// Several `tasks.mjs set` in one go: the lists are written once at the end instead of once per task.
// Run in the handoffs folder: node ss-set.mjs done@<sha> SS-A SS-B doing SS-C SS-D
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const tool = path.resolve('tools/tasks.mjs');
let source = fs.readFileSync(tool, 'utf8');
const swap = (from, to) => {
  if (source.split(from).length !== 2) throw new Error(`tasks.mjs changed: "${from}" is not there exactly once`);
  source = source.replace(from, () => to);
};
swap('  buildProject(projectId);\n  if (!options["no-root"]) buildRootResume();\n  console.log(`${taskId} -> ${status}`);\n}\n\n// ---------- check', '  console.log(`${taskId} -> ${status}`);\n}\n\n// ---------- check');
swap('if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();', 'export { commandSet, buildProject, buildRootResume };');
source = source.replaceAll('import.meta.url', JSON.stringify(pathToFileURL(tool).href));
const copy = path.join(process.env.TEMP, 'claude', 'ss-set-tool.mjs');
fs.writeFileSync(copy, source);
const { commandSet, buildProject, buildRootResume } = await import(pathToFileURL(copy).href);

let status = null;
let commit;
for (const word of process.argv.slice(2)) {
  if (!word.startsWith('SS-')) {
    [status, commit] = word.split('@');
    continue;
  }
  commandSet('ScoreShaper', word, status, commit ? { commit } : {});
}
buildProject('ScoreShaper');
buildRootResume();

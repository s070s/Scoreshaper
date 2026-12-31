// node ss-copy.mjs <names...>: copies working scripts from the temp folder into the audit's round-scripts folder (run from the handoffs root)
import fs from 'node:fs';import path from 'node:path';
for (const name of process.argv.slice(2)) fs.copyFileSync(path.join(import.meta.dirname, name), 'ScoreShaper/docs/audits/2026-12-22/round-scripts/' + name);

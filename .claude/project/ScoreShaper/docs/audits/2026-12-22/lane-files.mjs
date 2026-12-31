#!/usr/bin/env node
// Prints the files each lane owns with line counts; exits 1 when a tracked source file has no owner.
//   node lane-files.mjs [LANE]      no lane: one summary line per lane; an id with E (or --slices) uses the round 4 cut, F17-F19 the quiet files of round 5, G17-G20 the loud files of round 6, H19-H20 the files of round 7, K17-K20 the files of round 9
import { checks, crossings, lanes, ownedFiles, probes, slices, workings } from "./audit-lib.mjs";

const wantsSlices = process.argv[2] === "--slices" || process.argv[2]?.startsWith("E");
const only = process.argv[2] === "--slices" ? undefined : process.argv[2];
const isPart = /^[FGHK]/.test(only ?? "");
const { byLane, unowned } = ownedFiles(isPart ? [...crossings, ...checks, ...probes, ...workings].filter((part) => part.id === only) : wantsSlices ? slices : lanes);
for (const [lane, files] of byLane) {
  if (only && lane !== only) continue;
  if (only) for (const file of files) console.log(`${file.lines}\t${file.path}`);
  else console.log(`${lane}\t${files.length} files\t${files.reduce((sum, file) => sum + file.lines, 0)} lines`);
}
if (unowned.length > 0 && !isPart) {
  console.error(`no owner: ${unowned.join(", ")}`);
  process.exit(1);
}

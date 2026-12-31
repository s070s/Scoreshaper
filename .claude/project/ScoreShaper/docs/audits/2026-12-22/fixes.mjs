#!/usr/bin/env node
// The planned repairs one review of round 8 (medium findings) or 10 (low findings), or one of round 11 to 18 (all findings of some rounds, or only those of one severity), has to read. Node 24, no dependencies.
//
//   node fixes.mjs J01 [from] [count]    findings of the review's parts (by the lane in their task id), 20 at a time unless told otherwise
import { readJson } from "./audit-lib.mjs";

const [id, from = "1", count = "20"] = process.argv.slice(2);
const plan = readJson("lanes.json");
const review = [...(plan.reviews ?? []), ...(plan.trials ?? []), ...(plan.chains ?? []), ...(plan.dives ?? []), ...(plan.searches ?? []), ...(plan.quests ?? []), ...(plan.sweeps ?? []), ...(plan.surveys ?? []), ...(plan.studies ?? []), ...(plan.finals ?? [])].find((item) => item.id === id);
if (!review?.taskLanes && !review?.rounds && !review?.ids) throw new Error(`${id} is no review with a list of repairs`);

const taskMap = readJson("task-map.json");
const { notes = {} } = readJson("links.json");
const laneOf = (finding) => taskMap[finding.id]?.match(/-(C\d\d|FIRST)/)?.[1];
const list = readJson("kept.json").filter((finding) => (review.ids ? review.ids.includes(finding.id) : review.rounds
  ? review.rounds.some((round) => finding.id.startsWith(`${round}-`)) && (!review.severity || finding.severity === review.severity)
  : finding.severity === (review.severity ?? "medium") && review.taskLanes.includes(laneOf(finding))));

const start = Number(from) - 1;
console.log(`${list.length} findings; these are ${from} to ${Math.min(list.length, start + Number(count))}`);
for (const finding of list.slice(start, start + Number(count))) {
  console.log(`\n=== ${finding.id} (${taskMap[finding.id]}) ${finding.title}\nPROOF ${finding.proof}\nFIX ${finding.fix}${notes[finding.id] ? `\nHINTS ${notes[finding.id]}` : ""}`);
}

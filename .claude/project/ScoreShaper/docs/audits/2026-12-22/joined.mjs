#!/usr/bin/env node
// The joined findings one sweep of round 15 has to read: each with its own text, then the finding that stayed with its fix and added words. Node 24, no dependencies.
//
//   node joined.mjs S23 [from] [count]    20 at a time unless told otherwise
import fs from "node:fs";
import path from "node:path";
import { readJson } from "./audit-lib.mjs";

const [id, from = "1", count = "20"] = process.argv.slice(2);
const sweep = (readJson("lanes.json").sweeps ?? []).find((item) => item.id === id);
if (!sweep?.joinedRounds) throw new Error(`${id} is no sweep with a list of joined findings`);

/** Every finding of every round by its id: those of the auditors and the extras of the checkers. */
function readAllFindings() {
  const all = new Map();
  for (const folder of ["findings", "verdicts"]) {
    for (const round of fs.readdirSync(path.join(import.meta.dirname, folder))) {
      for (const name of fs.readdirSync(path.join(import.meta.dirname, folder, round)).filter((file) => file.endsWith(".json"))) {
        const data = readJson(path.join(folder, round, name));
        for (const finding of (folder === "findings" ? data.findings : data.extra) ?? []) all.set(finding.id, finding);
      }
    }
  }
  return all;
}

const taskMap = readJson("task-map.json");
const { notes = {} } = readJson("links.json");
const all = readAllFindings();
const hasWords = ({ joined, stayed }) => (notes[stayed.id] ?? "").includes(joined);
const list = readJson("kept.json").flatMap((stayed) => (stayed.also ?? []).map((joined) => ({ joined: joined.id, stayed })))
  .filter(({ joined }) => sweep.joinedRounds.some((round) => joined.startsWith(`${round}-`)))
  // those of which no word stands in the task that stayed come first
  .sort((a, b) => Number(hasWords(a)) - Number(hasWords(b)));

const start = Number(from) - 1;
console.log(`${list.length} joined findings; these are ${from} to ${Math.min(list.length, start + Number(count))}`);
for (const { joined, stayed } of list.slice(start, start + Number(count))) {
  const own = all.get(joined);
  console.log(`\n=== ${joined} ${own?.title ?? "(text not found)"}\nPROOF ${own?.proof}\nITS FIX ${own?.fix}`);
  console.log(`--- STAYED ${stayed.id} (${taskMap[stayed.id]}) ${stayed.title}\nPROOF ${stayed.proof}\nFIX ${stayed.fix}${notes[stayed.id] ? `\nADDED WORDS ${notes[stayed.id]}` : ""}`);
}

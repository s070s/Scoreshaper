#!/usr/bin/env node
// Writes known.tsv: what the auditors must not report again (old findings, open tasks, work the owner skipped).
//   node make-known.mjs
import fs from "node:fs";
import path from "node:path";
import { HERE } from "./audit-lib.mjs";

const TASKS = path.join(HERE, "..", "..", "..", "tasks");
const OLD_AUDIT = path.join(HERE, "..", "2026-12", "kept.json");
const cell = (text) => String(text ?? "").replace(/\s+/g, " ").trim();
const rows = ["kind\tid\ttitle\tnote"];

for (const finding of JSON.parse(fs.readFileSync(OLD_AUDIT, "utf8"))) {
  rows.push(["old-finding", finding.id, cell(finding.title), "fixed in 2.6.0"].join("\t"));
}

function readTasks(folder) {
  return fs.readdirSync(folder).filter((name) => name.endsWith(".json") && name !== "index.json")
    .map((name) => JSON.parse(fs.readFileSync(path.join(folder, name), "utf8")));
}

for (const task of readTasks(TASKS)) rows.push(["open-task", task.task_id, cell(task.task.title), task.tracking.status].join("\t"));
for (const task of readTasks(path.join(TASKS, "done"))) {
  const note = cell(task.tracking.execution_history?.resume_note);
  if (/skip|not built|owner/i.test(note)) rows.push(["done-note", task.task_id, cell(task.task.title), note.slice(0, 400)].join("\t"));
}

fs.writeFileSync(path.join(HERE, "known.tsv"), rows.join("\n") + "\n");
console.log(`${rows.length - 1} known rows`);

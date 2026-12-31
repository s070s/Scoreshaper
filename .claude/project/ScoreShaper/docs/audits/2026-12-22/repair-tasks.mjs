#!/usr/bin/env node
// Puts the rules of task-texts.mjs (review J09 of round 8) into the fix tasks that exist already. Node 24, no dependencies.
//
//   node repair-tasks.mjs [--apply]
//
// Without --apply it only counts. It can be run again at any time, for example after hints were added to a task: a second run changes
// nothing that is right already. Only open SS-QB tasks that fix findings are touched; `tasks.mjs build` and `check` come after it.

import fs from "node:fs";
import path from "node:path";
import { HERE, readJson } from "./audit-lib.mjs";
import * as rules from "./task-texts.mjs";

const TASKS = path.join(HERE, "..", "..", "..", "tasks");
const kept = readJson("kept.json");
const taskMap = readJson("task-map.json", {});
const links = { notes: {}, counts: {}, ...readJson("links.json", {}) };
const byId = new Map(kept.map((finding) => [finding.id, finding]));
const keptAs = new Map(kept.flatMap((finding) => [[finding.id, finding.id], ...finding.also.map((other) => [other.id, finding.id])]));
const findingsOf = Object.groupBy(kept.filter((finding) => taskMap[finding.id]), (finding) => taskMap[finding.id]);

const OLD_CODE_ONLY = /was judged from the code only \(the audit did not run the app\): reproduce it first; if it does not happen, close it with that note\./;
const OLD_SAME_CAUSE = /^Same root cause, fix together \(([^)]+)\):/;
const RELATED = "Other findings named here: ";
const PLAN = "Which plan counts: ";
const BEFORE_LINE = "Line numbers are those of app main";
const LEFT_OPEN = /\s*ADD TO R7-H13-001:[\s\S]*$/; // SS-QB7-C01-B15: the only one without quotes, at the end of the text
const TEST_CLASS = /FullyQualifiedName~(\w+)/g;
const counts = {};
const count = (name) => { counts[name] = (counts[name] ?? 0) + 1; };
const unknown = new Set();

/** The same value with every text in it changed by `change`. */
function eachText(value, change) {
  if (typeof value === "string") return change(value);
  if (Array.isArray(value)) return value.map((item) => eachText(item, change));
  if (value && typeof value === "object") return Object.fromEntries(Object.entries(value).map(([key, item]) => [key, eachText(item, change)]));
  return value;
}

function repairLine(line) {
  if (OLD_CODE_ONLY.test(line)) { count("reproduce first"); return line.replace(OLD_CODE_ONLY, rules.CODE_ONLY); }
  if (line.startsWith("Owner run rules: red test first") && line !== rules.RUN_RULES) { count("run rules"); return rules.RUN_RULES; }
  const second = line.match(OLD_SAME_CAUSE);
  if (!second) return line;
  count("second plan");
  return line.replace(OLD_SAME_CAUSE, rules.samePlace(second[1])).replace(" Its fix: ", ` ${rules.OLDER_PLAN} `);
}

function relatedLine(task, findings, oldLine) {
  const own = new Set(findings.flatMap((finding) => [finding.id, ...finding.also.map((other) => other.id)]));
  const text = [...task.requirements.functional.map((row) => row.description), ...task.implementation.guidance.filter((line) => !line.startsWith(RELATED))].join("\n");
  const named = new Set([...rules.namedFindings(text), ...(oldLine.match(/R\d+-V?[A-Z]+\d\d-\d{3}(?= = task )/g) ?? [])]);
  for (const id of named) if (!keptAs.has(id)) unknown.add(`${id} in ${task.task_id}`);
  const parts = [...named].filter((id) => !own.has(id) && taskMap[keptAs.get(id)] && taskMap[keptAs.get(id)] !== task.task_id)
    .map((id) => `${id} = task ${taskMap[keptAs.get(id)]} (${byId.get(keptAs.get(id)).title})`);
  return parts.length === 0 ? "" : `${RELATED}${parts.join("; ")}.`;
}

function repairGuidance(task, findings) {
  const lines = task.implementation.guidance.map(repairLine);
  const beforeEnd = (line) => { const at = lines.findIndex((item) => item.startsWith(BEFORE_LINE)); lines.splice(at < 0 ? lines.length : at, 0, line); };
  if (findings.some(rules.isAppOnly) && !lines.includes(rules.APP_ONLY_LINE)) { count("App files only"); beforeEnd(rules.APP_ONLY_LINE); }
  const plan = links.counts[task.task_id];
  if (plan && !lines.some((line) => line.startsWith(PLAN))) { count("which plan counts"); lines.unshift(PLAN + plan); }
  task.implementation.guidance = lines;

  const at = lines.findIndex((line) => line.startsWith(RELATED));
  const old = at < 0 ? "" : lines[at];
  const now = relatedLine(task, findings, old);
  if (now === old) return;
  count("findings named with their task");
  if (at >= 0) lines.splice(at, 1);
  if (now) beforeEnd(now);
}

function repairCommands(task, findings) {
  const { commands } = task.validation;
  const isTest = (row) => row.command.startsWith("dotnet test ");
  const isTextOnly = !commands.some(isTest);
  const sources = findings.map((finding) => finding.proof).join(" ");
  const own = findings.flatMap((finding) => rules.namesInFix(finding, links.notes[finding.id]));
  if (isTextOnly && own.length === 0 && !/\btests\/[\w/.]+\.cs\b/.test(sources)) return; // text or release scripts: git diff --check stays
  const old = [...new Set(commands.filter(isTest).flatMap((row) => [...row.command.matchAll(TEST_CLASS)].map((match) => match[1])))];
  const isRight = old.length > 0 && old.every(rules.testClass);
  const names = [...new Set(isRight ? [...old.map(rules.testClass), ...own] : findings.flatMap((finding) => rules.testNames(finding, links.notes[finding.id])))];
  const rows = [
    { command: "dotnet build -c Debug", purpose: "warnings fail the build", required: true },
    { command: rules.testCommand(names), purpose: rules.TEST_PURPOSE, required: true },
  ];
  if (JSON.stringify(rows) === JSON.stringify(commands)) return;
  count(isTextOnly ? "test command added" : isRight ? "test command made strict" : names.length > 0 ? "test command corrected" : "test command to fill in");
  task.validation.commands = rows;
}

let touched = 0;
for (const [id, findings] of Object.entries(findingsOf)) {
  const file = path.join(TASKS, `${id}.json`);
  if (!fs.existsSync(file)) continue; // done and moved away
  const text = fs.readFileSync(file, "utf8");
  let task = JSON.parse(text);
  if (task.tracking.status === "done") continue;
  const { tracking, ...words } = task;
  const cleaned = eachText(words, (value) => rules.cleanText(id === "SS-QB7-C01-B15" ? value.replace(LEFT_OPEN, "") : value));
  if (JSON.stringify(cleaned) !== JSON.stringify(words)) count("words for another task or short paths");
  task = Object.fromEntries(Object.keys(task).map((key) => [key, key === "tracking" ? tracking : cleaned[key]]));
  repairGuidance(task, findings);
  repairCommands(task, findings);
  const now = `${JSON.stringify(task, null, 2)}${text.endsWith("\n") ? "\n" : ""}`;
  if (now === text) continue;
  touched++;
  if (process.argv.includes("--apply")) fs.writeFileSync(file, now);
}
console.log(`${touched} of ${Object.keys(findingsOf).length} tasks ${process.argv.includes("--apply") ? "written" : "would change"}`, counts);
if (unknown.size > 0) console.log("named, but in no list:", [...unknown].join(", "));

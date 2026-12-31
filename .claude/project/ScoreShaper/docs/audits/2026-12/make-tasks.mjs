#!/usr/bin/env node
// Turns the kept audit findings (kept.json, written by check-audit.mjs) into fix tasks (task SS-QA-TASKS).
// Node 24, no dependencies. Writes rows files into tasks-rows/ and task-map.json; the main session then runs
// `node tools/tasks.mjs import` for parents.json and `split` for each <parent>.json (see the printed commands).
//
//   node ScoreShaper/docs/audits/2026-12/make-tasks.mjs
//
// One parent per lane and band: A = Critical and High, B = Medium, C = Low. Bands A, then B, then C, so every
// Critical and High is fixed before any Medium. A and B get one subtask per finding; C groups up to LOW_GROUP lows of
// the same area, so each subtask stays one clear change of at most about 300 changed lines.

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const OUT = path.join(HERE, "tasks-rows");
const LOW_GROUP = 4;
const FIRST_ORDER = 1229.995; // SS-QA
const LAST_ORDER = 1230; // SS-2
const AUDIT_FOLDER = "ScoreShaper/docs/audits/2026-12";
const BANDS = [
  { id: "A", severities: ["critical", "high"], words: "Critical and High" },
  { id: "B", severities: ["medium"], words: "Medium" },
  { id: "C", severities: ["low"], words: "Low" },
];
const DOC_AREAS = new Set(["help", "language"]);

const kept = JSON.parse(fs.readFileSync(path.join(HERE, "kept.json"), "utf8"));
const lanes = JSON.parse(fs.readFileSync(path.join(HERE, "lanes.json"), "utf8")).lanes;

const short = (text, most) => (text.length <= most ? text : `${text.slice(0, most - 1).trimEnd()}…`);
const laneNumber = (laneId) => laneId.split("-")[0];

// The scoped test of a finding: a test class its proof names, else the class of the first source file + "Tests".
function scopedTest(finding) {
  const named = finding.proof.match(/tests\/[\w./-]*?(\w+Tests)\.cs/);
  if (named) return named[1];
  const source = finding.proof.match(/src\/[\w./-]*?(\w+?)(?:\.\w+)?\.(?:cs|xaml)/);
  return source ? `${source[1]}Tests` : null;
}

function commandsFor(findings) {
  const commands = [{ command: "dotnet build -c Debug", purpose: "warnings fail the build" }];
  const tests = [...new Set(findings.map(scopedTest).filter(Boolean))];
  for (const test of tests) {
    commands.push({
      command: `dotnet test tests/GuitarProWizard.Tests -c Debug --filter "FullyQualifiedName~${test}"`,
      purpose: "scoped tests of the changed code (use the matching test class when this name does not exist; add the test there)",
    });
  }
  return commands;
}

function subtaskRow(id, findings) {
  const first = findings[0];
  const onlyDocs = findings.every((finding) => DOC_AREAS.has(finding.area));
  const settled = findings.filter((finding) => finding.question).map((finding) =>
    `Settled (${finding.id}): ${finding.question.text} -> ${finding.question.chosen} (${finding.question.why})`);
  return {
    id,
    title: short(findings.length === 1 ? `Fix ${first.id}: ${first.title}` : `Fix ${findings.length} ${first.area} findings: ${findings.map((finding) => finding.id).join(", ")}`, 160),
    objective: findings.map((finding) => `${finding.id}: ${finding.fix}`).join(" "),
    source_type: "technical_design",
    source_ref: `${AUDIT_FOLDER}/FINDINGS.md (${findings.map((finding) => finding.id).join(", ")})`,
    fr: findings.map((finding) => `${finding.id} (${finding.severity}, ${finding.area}): ${finding.problem} Fix: ${finding.fix}`),
    ac: findings.map((finding) => ({
      description: `${finding.id} no longer happens: ${finding.how_to_see ?? finding.problem}${onlyDocs ? " (text checked against the code)" : " A test pins the fixed behaviour."}`,
      verification_method: onlyDocs ? "source_inspection" : "automated_test",
    })),
    guidance: [
      ...findings.map((finding) => `Proof ${finding.id}: ${finding.proof}`),
      ...settled,
      ...findings.filter((finding) => finding.open_task).map((finding) => `${finding.id} touches open task ${finding.open_task}: fix only what is broken today.`),
      "Owner run rules: code + tests for the changed rules only, scoped dotnet test --filter, format, commit; no unfiltered dotnet test, no live checks or guide HTML per task (the full suite runs once after the last fix task).",
      "Guide text (docs/manual/guide.md) changes with the code when the finding names it; the HTML is made at release.",
    ],
    files: [...new Set(findings.flatMap((finding) => [...finding.proof.matchAll(/((?:src|tests|docs)\/[\w./-]+\.(?:cs|xaml|md))/g)].map((match) => match[1])))]
      .slice(0, 8).map((filePath) => ({ path: filePath, purpose: "named in the finding's proof" })),
    own_commands_only: true,
    commands: commandsFor(findings),
  };
}

fs.mkdirSync(OUT, { recursive: true });
const parents = [];
const splits = [];
const taskMap = {};

for (const band of BANDS) {
  for (const lane of lanes) {
    const mine = kept.filter((finding) => finding.lane === lane.id && band.severities.includes(finding.severity))
      .sort((a, b) => band.severities.indexOf(a.severity) - band.severities.indexOf(b.severity) || a.id.localeCompare(b.id));
    if (mine.length === 0) continue;
    const parentId = `SS-QA-FIX-${laneNumber(lane.id)}-${band.id}`;
    const groups = band.id === "C"
      ? Object.values(Object.groupBy(mine, (finding) => finding.area)).flatMap((list) =>
        Array.from({ length: Math.ceil(list.length / LOW_GROUP) }, (_, index) => list.slice(index * LOW_GROUP, (index + 1) * LOW_GROUP)))
      : mine.map((finding) => [finding]);
    const rows = groups.map((group, index) => {
      const id = group.length === 1 ? `SS-QA-FIX-${group[0].id.replace(/^QA-/, "")}` : `${parentId}${index + 1}`;
      for (const finding of group) taskMap[finding.id] = id;
      return subtaskRow(id, group);
    });
    parents.push({
      id: parentId,
      status: "todo",
      title: `Audit fixes: ${lane.title} (${band.words})`,
      objective: `Fix the ${mine.length} ${band.words} findings of audit lane ${lane.id} (${AUDIT_FOLDER}/FINDINGS.md); each subtask is one clear change with its scoped test.`,
      source_type: "technical_design",
      source_ref: `${AUDIT_FOLDER}/FINDINGS.md`,
      fr: [`Every subtask of ${parentId} is done and its findings no longer happen.`],
      ac: [{ description: "All subtasks done; build has no warnings; their scoped tests pass.", verification_method: "automated_test" }],
      own_commands_only: true,
      commands: [{ command: "dotnet build -c Debug", purpose: "warnings fail the build" }],
    });
    splits.push({ parentId, file: `${parentId}.json`, count: rows.length });
    fs.writeFileSync(path.join(OUT, `${parentId}.json`), JSON.stringify(rows, null, 1) + "\n");
  }
}

// Parent orders spread evenly between SS-QA and SS-2; split puts each parent's subtasks just below it.
const step = (LAST_ORDER - FIRST_ORDER) / (parents.length + 1);
parents.forEach((parent, index) => { parent.order = Number((FIRST_ORDER + step * (index + 1)).toFixed(9)); });
fs.writeFileSync(path.join(OUT, "parents.json"), JSON.stringify(parents, null, 1) + "\n");
fs.writeFileSync(path.join(HERE, "task-map.json"), JSON.stringify(taskMap, null, 1) + "\n");

console.log(`parents ${parents.length}, subtasks ${splits.reduce((sum, split) => sum + split.count, 0)}, findings mapped ${Object.keys(taskMap).length} of ${kept.length}`);
console.log(`node tools/tasks.mjs import ScoreShaper ${AUDIT_FOLDER}/tasks-rows/parents.json --no-root`);
for (const split of splits) console.log(`node tools/tasks.mjs split ScoreShaper ${split.parentId} ${AUDIT_FOLDER}/tasks-rows/${split.file} --no-root`);

#!/usr/bin/env node
// Checks the whole-app audit (tasks SS-QA-AUDIT, SS-QA-Q, SS-QA-TASKS) and writes FINDINGS.md and QUESTIONS.md.
// Node 24, no dependencies. Exits 1 on any problem.
//
//   node ScoreShaper/docs/audits/2026-12/check-audit.mjs [--stage audit|tasks]
//
// Inputs next to this file: inventory.json (build-inventory.mjs), lanes.json, findings/<lane>.json (one per lane),
// review.json (the main session's verdicts: dropped, merged, severity changes, open tasks), and at stage "tasks"
// task-map.json (finding id -> task id or "no-change").

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const AREAS = ["ai-feel", "functional", "sound", "ui", "ux", "help", "language", "performance"];
const SEVERITIES = ["critical", "high", "medium", "low"];
const CONFIDENCE = ["confirmed", "likely"];
const stage = process.argv.includes("--stage") ? process.argv[process.argv.indexOf("--stage") + 1] : "audit";
const problems = [];

const readJson = (name, fallback) => {
  const file = path.join(HERE, name);
  if (!fs.existsSync(file)) return fallback;
  return JSON.parse(fs.readFileSync(file, "utf8").replace(/^﻿/, ""));
};

const inventory = readJson("inventory.json").rows;
const lanes = readJson("lanes.json").lanes;
const review = readJson("review.json", { dropped: {}, merged: {}, severity: {}, open_task: {} });

// ---------- which lane owns which row ----------

const owner = new Map();
for (const row of inventory) {
  const lane = lanes.find((item) => !item.cross && item.components.includes(row.component) && (!item.kinds || item.kinds.includes(row.kind)));
  if (!lane) problems.push(`row ${row.id}: no lane owns component ${row.component}`);
  else owner.set(row.id, lane.id);
}

// ---------- findings files ----------

const rowIds = new Set(inventory.map((row) => row.id));
const findings = [];
const addedRows = [];
for (const lane of lanes) {
  const data = readJson(path.join("findings", `${lane.id}.json`), null);
  if (!data) { problems.push(`lane ${lane.id}: findings/${lane.id}.json missing`); continue; }
  for (const row of data.added_rows ?? []) {
    if (!row.id || !row.kind || !row.name || !row.source) problems.push(`lane ${lane.id}: added row needs id, kind, name, source (${JSON.stringify(row).slice(0, 80)})`);
    else if (rowIds.has(row.id)) problems.push(`lane ${lane.id}: added row ${row.id} already exists`);
    else { rowIds.add(row.id); addedRows.push({ ...row, lane: lane.id }); }
  }
  if (!lane.cross) {
    const checked = new Set(data.checked_rows ?? []);
    const missing = [...owner].filter(([, laneId]) => laneId === lane.id).map(([id]) => id).filter((id) => !checked.has(id));
    if (missing.length > 0) problems.push(`lane ${lane.id}: ${missing.length} owned rows not checked (first: ${missing.slice(0, 3).join(", ")})`);
  }
  for (const finding of data.findings ?? []) findings.push({ ...finding, lane: lane.id });
}

const seen = new Set();
for (const finding of findings) {
  const where = `finding ${finding.id ?? "(no id)"} (${finding.lane})`;
  if (!finding.id) problems.push(`${where}: no id`);
  if (seen.has(finding.id)) problems.push(`${where}: duplicate id`);
  seen.add(finding.id);
  if (!AREAS.includes(finding.area)) problems.push(`${where}: area "${finding.area}" is not one of ${AREAS.join(", ")}`);
  if (!SEVERITIES.includes(finding.severity)) problems.push(`${where}: severity "${finding.severity}"`);
  if (!CONFIDENCE.includes(finding.confidence)) problems.push(`${where}: confidence "${finding.confidence}"`);
  for (const field of ["title", "problem", "proof", "fix"]) if (!String(finding[field] ?? "").trim()) problems.push(`${where}: empty ${field}`);
  for (const id of finding.rows ?? []) if (!rowIds.has(id)) problems.push(`${where}: row ${id} is not in the inventory or added rows`);
  const lane = lanes.find((item) => item.id === finding.lane);
  if (!lane?.cross && (finding.rows ?? []).length === 0) problems.push(`${where}: names no row`);
  const question = finding.question;
  if (question) {
    if (!question.text || !Array.isArray(question.options) || question.options.length < 2) problems.push(`${where}: a question needs text and at least 2 options`);
    else if (!question.options.includes(question.chosen)) problems.push(`${where}: the chosen answer is not one of the options`);
    if (!String(question.why ?? "").trim()) problems.push(`${where}: the chosen answer has no why`);
  }
}

// ---------- the main session's review ----------

for (const [id, into] of Object.entries(review.merged ?? {})) {
  if (!seen.has(id) || !seen.has(into)) problems.push(`review.merged: ${id} -> ${into} names an unknown finding`);
}
for (const id of [...Object.keys(review.dropped ?? {}), ...Object.keys(review.severity ?? {}), ...Object.keys(review.open_task ?? {})]) {
  if (!seen.has(id)) problems.push(`review: unknown finding ${id}`);
}
for (const [id, severity] of Object.entries(review.severity ?? {})) if (!SEVERITIES.includes(severity)) problems.push(`review.severity ${id}: "${severity}"`);

const kept = findings
  .filter((finding) => !(finding.id in (review.dropped ?? {})) && !(finding.id in (review.merged ?? {})))
  .map((finding) => {
    // A merged finding gives its rows and id to the one it joins, so the fix task covers both.
    const joined = findings.filter((other) => review.merged?.[other.id] === finding.id);
    return {
      ...finding,
      rows: [...new Set([...(finding.rows ?? []), ...joined.flatMap((other) => other.rows ?? [])])],
      also: joined.map((other) => other.id),
      severity: review.severity?.[finding.id] ?? finding.severity,
      open_task: review.open_task?.[finding.id] ?? finding.open_task ?? null,
    };
  });
fs.writeFileSync(path.join(HERE, "kept.json"), JSON.stringify(kept, null, 1) + "\n");

// ---------- stage tasks: every kept finding lands in exactly one task ----------

if (stage === "tasks") {
  const map = readJson("task-map.json", null);
  if (!map) problems.push("task-map.json missing");
  else {
    for (const finding of kept) if (!map[finding.id]) problems.push(`finding ${finding.id}: in no task (task-map.json)`);
    for (const id of Object.keys(map)) if (!kept.some((finding) => finding.id === id)) problems.push(`task-map.json: ${id} is not a kept finding`);
  }
}

// ---------- reports ----------

const order = (finding) => SEVERITIES.indexOf(finding.severity);
const count = (list, key) => list.reduce((totals, item) => ({ ...totals, [item[key]]: (totals[item[key]] ?? 0) + 1 }), {});
const cell = (value) => String(value ?? "").replace(/\|/g, "/").replace(/\n/g, " ");
const bySeverity = count(kept, "severity");
const lines = [
  "# ScoreShaper whole-app audit 2026-12: findings",
  "",
  "Generated by `node check-audit.mjs` from `findings/*.json` and `review.json`. Rules: `RUBRIC.md`. Inventory: `INVENTORY.md`.",
  "",
  `Inventory rows ${inventory.length} (+${addedRows.length} added by the lanes); findings kept ${kept.length} of ${findings.length} ` +
    `(${Object.keys(review.dropped ?? {}).length} dropped, ${Object.keys(review.merged ?? {}).length} merged).`,
  "",
  "| Severity | Count |",
  "|---|---|",
  ...SEVERITIES.map((severity) => `| ${severity} | ${bySeverity[severity] ?? 0} |`),
  "",
  "| Lane | Critical | High | Medium | Low | Total |",
  "|---|---|---|---|---|---|",
  ...lanes.map((lane) => {
    const mine = kept.filter((finding) => finding.lane === lane.id);
    const totals = count(mine, "severity");
    return `| ${lane.id} ${lane.title} | ${SEVERITIES.map((severity) => totals[severity] ?? 0).join(" | ")} | ${mine.length} |`;
  }),
  "",
  "| Area | Count |",
  "|---|---|",
  ...AREAS.map((area) => `| ${area} | ${kept.filter((finding) => finding.area === area).length} |`),
  "",
];
for (const severity of SEVERITIES) {
  lines.push(`## ${severity[0].toUpperCase()}${severity.slice(1)}`, "");
  for (const finding of kept.filter((item) => item.severity === severity).sort((a, b) => a.id.localeCompare(b.id))) {
    lines.push(
      `### ${finding.id} ${finding.title}`,
      "",
      `Area ${finding.area}, ${finding.confidence}; rows ${(finding.rows ?? []).join(", ") || "(app-wide)"}${finding.open_task ? `; open task ${finding.open_task}` : ""}.`,
      "",
      `- Problem: ${cell(finding.problem)}`,
      `- Proof: ${cell(finding.proof)}`,
      finding.how_to_see ? `- How to see it: ${cell(finding.how_to_see)}` : null,
      `- Fix: ${cell(finding.fix)}`,
      finding.question ? `- Settled: ${cell(finding.question.text)} → **${cell(finding.question.chosen)}** (${cell(finding.question.why)})` : null,
      "",
    );
  }
}
fs.writeFileSync(path.join(HERE, "FINDINGS.md"), lines.filter((line) => line !== null).join("\n"));

const questions = kept.filter((finding) => finding.question).sort((a, b) => order(a) - order(b) || a.id.localeCompare(b.id));
const questionLines = [
  "# ScoreShaper whole-app audit 2026-12: settled questions",
  "",
  `Generated by \`node check-audit.mjs\`. ${questions.length} questions, one per finding with more than one sensible fix, time or scope. ` +
    "Each answer is the least convoluted, most intuitive, simple correct one, preselected and not asked of the owner.",
  "",
  "| # | Finding | Severity | Question | Options | Chosen | Why |",
  "|---|---|---|---|---|---|---|",
  ...questions.map((finding, index) =>
    `| ${index + 1} | ${finding.id} | ${finding.severity} | ${cell(finding.question.text)} | ${finding.question.options.map(cell).join(" / ")} | **${cell(finding.question.chosen)}** | ${cell(finding.question.why)} |`),
  "",
];
fs.writeFileSync(path.join(HERE, "QUESTIONS.md"), questionLines.join("\n"));

console.log(`findings ${findings.length}, kept ${kept.length} (${SEVERITIES.map((severity) => `${severity} ${bySeverity[severity] ?? 0}`).join(", ")}), questions ${questions.length}, added rows ${addedRows.length}`);
if (problems.length > 0) {
  for (const problem of problems.slice(0, 60)) console.error(`problem: ${problem}`);
  if (problems.length > 60) console.error(`... and ${problems.length - 60} more`);
  process.exit(1);
}

#!/usr/bin/env node
// Checks this audit and writes kept.json, titles.tsv, FINDINGS.md and QUESTIONS.md. Node 24, no dependencies. Exits 1 on any problem.
//
//   node check-audit.mjs --file findings/r1/C05.json    check one auditor's or checker's file only
//   node check-audit.mjs [--stage audit|tasks]          check everything; stage tasks also checks task-map.json
//
// Inputs: findings/<round>/<ID>.json, verdicts/<round>/<ID>.json, review.json (the main session's final word:
// dropped, merged, changed), rounds.json (which ids each round must have), task-map.json (finding id -> task id).

import fs from "node:fs";
import path from "node:path";
import { APP, HERE, lanes, ownedFiles, ownerOf, readJson } from "./audit-lib.mjs";

const SEVERITIES = ["critical", "high", "medium", "low"];
const CONFIDENCE = ["confirmed", "likely"];
const VERDICTS = ["confirmed", "changed", "refuted", "duplicate", "unverified"];
const CHANGEABLE = ["severity", "confidence", "needs_live", "title", "problem", "proof", "root_cause", "how_to_see", "fix", "area", "question"];
const AREAS = [
  "functional", "data-loss", "reliability", "security", "sound", "performance", "ui", "ux", "accessibility", "help",
  "language", "ai-feel", "test-health", "maintainability", "dependencies", "release-docs",
];
const REQUIRED_TEXTS = ["title", "problem", "proof", "how_to_see", "root_cause", "fix"];
const PATH_LINE = /((?:src|tests|docs|release)\/[\w./ +-]+?\.\w+|[\w.-]+\.(?:md|props|json|sln)):(\d+)/g;

const problems = [];
const option = (name) => (process.argv.includes(name) ? process.argv[process.argv.indexOf(name) + 1] : null);

// ---------- one finding, one verdict ----------

const lineCounts = new Map();
function lineCount(file) {
  if (!lineCounts.has(file)) {
    const full = path.join(APP, file);
    lineCounts.set(file, fs.existsSync(full) ? fs.readFileSync(full, "utf8").split("\n").length : 0);
  }
  return lineCounts.get(file);
}

function checkFinding(finding, where) {
  if (!/^R\d+-V?[CUBDEFGHJKLMNPQSTWX]\d\d-\d{3}$/.test(finding.id ?? "")) problems.push(`${where}: id "${finding.id}"`);
  if (!AREAS.includes(finding.area)) problems.push(`${where}: area "${finding.area}"`);
  if (!SEVERITIES.includes(finding.severity)) problems.push(`${where}: severity "${finding.severity}"`);
  if (!CONFIDENCE.includes(finding.confidence)) problems.push(`${where}: confidence "${finding.confidence}"`);
  if (typeof finding.needs_live !== "boolean") problems.push(`${where}: needs_live must be true or false`);
  for (const field of REQUIRED_TEXTS) if (!String(finding[field] ?? "").trim()) problems.push(`${where}: empty ${field}`);
  const cited = [...String(finding.proof ?? "").matchAll(PATH_LINE)];
  if (cited.length === 0) problems.push(`${where}: proof names no path:line`);
  for (const [, file, line] of cited) {
    const count = lineCount(file);
    if (count === 0) problems.push(`${where}: proof file ${file} does not exist`);
    else if (Number(line) > count) problems.push(`${where}: ${file} has only ${count} lines, not ${line}`);
  }
  const question = finding.question;
  if (!question) return;
  if (!question.text || !Array.isArray(question.options) || question.options.length < 2) problems.push(`${where}: a question needs text and 2 options`);
  else if (!question.options.includes(question.chosen)) problems.push(`${where}: chosen is not one of the options`);
  if (!String(question.why ?? "").trim()) problems.push(`${where}: the chosen answer has no why`);
}

function checkVerdict(id, verdict, where) {
  if (!VERDICTS.includes(verdict.verdict)) problems.push(`${where} ${id}: verdict "${verdict.verdict}"`);
  if (!String(verdict.why ?? "").trim()) problems.push(`${where} ${id}: no why`);
  if (verdict.severity && !SEVERITIES.includes(verdict.severity)) problems.push(`${where} ${id}: severity "${verdict.severity}"`);
  if (verdict.area && !AREAS.includes(verdict.area)) problems.push(`${where} ${id}: area "${verdict.area}"`);
  if (verdict.verdict === "duplicate" && !verdict.duplicate_of) problems.push(`${where} ${id}: duplicate_of is missing`);
}

function finish(summary) {
  console.log(summary);
  for (const problem of problems.slice(0, 80)) console.error(`problem: ${problem}`);
  if (problems.length > 80) console.error(`... and ${problems.length - 80} more`);
  process.exit(problems.length > 0 ? 1 : 0);
}

function checkFindingsFile(data, where) {
  if (!Array.isArray(data.checked) || data.checked.length === 0) problems.push(`${where}: "checked" is empty`);
  const lane = lanes.find((item) => item.id === data.id);
  if (lane) {
    const checked = new Set(data.checked);
    const missing = ownedFiles().byLane.get(lane.id).map((file) => file.path).filter((file) => !checked.has(file));
    if (missing.length > 0) problems.push(`${where}: ${missing.length} own files not in "checked" (first: ${missing.slice(0, 3).join(", ")})`);
  }
  for (const finding of data.findings ?? []) checkFinding(finding, `${where} ${finding.id}`);
}

function checkVerdictsFile(data, where, findings) {
  for (const finding of findings) if (!data.verdicts?.[finding.id]) problems.push(`${where}: no verdict for ${finding.id}`);
  for (const [id, verdict] of Object.entries(data.verdicts ?? {})) checkVerdict(id, verdict, where);
  for (const finding of data.extra ?? []) checkFinding(finding, `${where} ${finding.id}`);
}

// ---------- one file ----------

const single = option("--file");
if (single) {
  const data = readJson(single);
  if (single.includes("verdicts")) checkVerdictsFile(data, single, readJson(single.replace("verdicts", "findings")).findings ?? []);
  else checkFindingsFile(data, single);
  finish(`${single}: ${(data.findings ?? Object.keys(data.verdicts ?? {})).length} entries, ${problems.length} problems`);
}

// ---------- everything ----------

const { unowned } = ownedFiles();
for (const file of unowned) problems.push(`source file ${file} belongs to no lane`);

const review = { dropped: {}, merged: {}, changed: {}, ...readJson("review.json", {}) };
const rounds = readJson("rounds.json", {});
const findings = [];
const verdicts = new Map();
for (const [round, ids] of Object.entries(rounds)) {
  for (const id of ids) {
    const data = readJson(`findings/${round}/${id}.json`, null);
    if (!data) { problems.push(`findings/${round}/${id}.json is missing`); continue; }
    checkFindingsFile(data, `${round}/${id}`);
    for (const finding of data.findings ?? []) findings.push({ ...finding, by: id, round });
    const judged = readJson(`verdicts/${round}/${id}.json`, null);
    if ((data.findings ?? []).length === 0 && !judged) continue; // nothing to judge; a checker may still have found something new
    if (!judged) { problems.push(`verdicts/${round}/${id}.json is missing`); continue; }
    checkVerdictsFile(judged, `verdicts/${round}/${id}`, data.findings);
    for (const [findingId, verdict] of Object.entries(judged.verdicts ?? {})) verdicts.set(findingId, verdict);
    for (const finding of judged.extra ?? []) {
      findings.push({ ...finding, by: `V${id}`, round });
      verdicts.set(finding.id, { verdict: "confirmed", why: "Found by a checker; confirmed by the main session." });
    }
  }
}

// The second look at the findings that checkers added themselves (verdicts/<round>/EXTRA.json) replaces their automatic "confirmed".
for (const round of Object.keys(rounds)) {
  for (const [id, verdict] of Object.entries(readJson(`verdicts/${round}/EXTRA.json`, {}).verdicts ?? {})) {
    checkVerdict(id, verdict, `verdicts/${round}/EXTRA`);
    verdicts.set(id, verdict);
  }
}

const byId = new Map();
for (const finding of findings) {
  if (byId.has(finding.id)) problems.push(`${finding.id}: used twice`);
  byId.set(finding.id, finding);
}
for (const id of [...Object.keys(review.dropped), ...Object.keys(review.merged), ...Object.keys(review.changed)]) {
  if (!byId.has(id)) problems.push(`review.json: unknown finding ${id}`);
}

// The finding a merged or duplicate one ends in (follows chains; the main session's merges win).
function target(id, depth = 0) {
  const next = review.merged[id] ?? (verdicts.get(id)?.verdict === "duplicate" && !(id in review.changed) ? verdicts.get(id).duplicate_of : null);
  if (!next) return id;
  if (!byId.has(next)) { problems.push(`${id}: merged into unknown ${next}`); return id; }
  if (depth > 10) { problems.push(`${id}: merge loop`); return id; }
  return target(next, depth + 1);
}

const isOut = (id) => id in review.dropped || (verdicts.get(id)?.verdict === "refuted" && !(id in review.changed));
const worst = (list) => SEVERITIES[Math.min(...list.map((severity) => SEVERITIES.indexOf(severity)))];
const pick = (source) => Object.fromEntries(CHANGEABLE.filter((field) => source?.[field] !== undefined).map((field) => [field, source[field]]));
const settled = findings.map((finding) => ({ ...finding, ...pick(verdicts.get(finding.id)), ...pick(review.changed[finding.id]) }));
const settledById = new Map(settled.map((finding) => [finding.id, finding]));

const kept = settled.filter((finding) => !isOut(finding.id) && target(finding.id) === finding.id).map((finding) => {
  const joined = settled.filter((other) => other.id !== finding.id && !isOut(other.id) && target(other.id) === finding.id);
  const files = [...String(finding.proof).matchAll(PATH_LINE)].map((match) => match[1]);
  return {
    ...finding,
    severity: review.changed[finding.id]?.severity ?? worst([finding.severity, ...joined.map((other) => other.severity)]),
    also: joined.map((other) => ({ id: other.id, title: other.title, proof: other.proof, fix: other.fix, note: verdicts.get(other.id)?.why ?? "" })),
    lane: files.map(ownerOf).find(Boolean) ?? "C16",
    verdict: verdicts.get(finding.id)?.verdict ?? "none",
  };
});
for (const finding of settled) {
  const into = target(finding.id);
  if (into !== finding.id && isOut(into) && !isOut(finding.id)) problems.push(`${finding.id}: merged into ${into}, which is dropped`);
  if (!verdicts.has(finding.id)) problems.push(`${finding.id}: no verdict`);
}

if (option("--stage") === "tasks") {
  const map = readJson("task-map.json", {});
  for (const finding of kept) if (!map[finding.id]) problems.push(`${finding.id}: in no task`);
  for (const id of Object.keys(map)) if (!kept.some((finding) => finding.id === id)) problems.push(`task-map.json: ${id} is not kept`);
}

// ---------- reports ----------

const write = (name, text) => fs.writeFileSync(path.join(HERE, name), text);
const cell = (value) => String(value ?? "").replace(/\|/g, "/").replace(/\s*\n\s*/g, " ");
const total = (list, field, value) => list.filter((finding) => finding[field] === value).length;
write("kept.json", JSON.stringify(kept, null, 1) + "\n");
write("titles.tsv", ["id\tseverity\tarea\ttitle", ...kept.map((finding) => [finding.id, finding.severity, finding.area, cell(finding.title)].join("\t"))].join("\n") + "\n");

const refuted = settled.filter((finding) => isOut(finding.id));
const merged = settled.length - refuted.length - kept.length;
const severityCells = (list) => `${SEVERITIES.map((severity) => total(list, "severity", severity)).join(" | ")} | ${list.length}`;
const lines = [
  "# ScoreShaper full audit 2026-12-22: findings", "",
  "Generated by `node check-audit.mjs`. Rules: `RUBRIC.md`. App 2.10.0, main `d56aaf70`; read only, nothing was run.", "",
  `Reported ${settled.length}, rejected ${refuted.length}, merged with another ${merged}, **kept ${kept.length}**.`, "",
  "| | Critical | High | Medium | Low | Total |", "|---|---|---|---|---|---|", `| All kept | ${severityCells(kept)} |`,
  ...Object.keys(rounds).map((round) => `| Found in round ${round.slice(1)} | ${severityCells(kept.filter((finding) => finding.round === round))} |`), "",
  "| Fixed in lane | Critical | High | Medium | Low | Total |", "|---|---|---|---|---|---|",
  ...[...lanes].sort((a, b) => a.id.localeCompare(b.id)).map((lane) => `| ${lane.id} ${lane.title} | ${severityCells(kept.filter((finding) => finding.lane === lane.id))} |`), "",
  "| Area | Count |", "|---|---|", ...AREAS.map((area) => `| ${area} | ${total(kept, "area", area)} |`), "",
];
for (const severity of SEVERITIES) {
  lines.push(`## ${severity[0].toUpperCase()}${severity.slice(1)}`, "");
  for (const finding of kept.filter((item) => item.severity === severity).sort((a, b) => a.id.localeCompare(b.id))) {
    lines.push(`### ${finding.id} ${finding.title}`, "",
      `Area ${finding.area}, ${finding.confidence}${finding.needs_live ? ", not checked live" : ""}, lane ${finding.lane}${finding.also.length > 0 ? `, also ${finding.also.map((other) => other.id).join(", ")}` : ""}${finding.open_task ? `, open task ${finding.open_task}` : ""}.`, "",
      `- Problem: ${cell(finding.problem)}`, `- Proof: ${cell(finding.proof)}`, `- How to see it: ${cell(finding.how_to_see)}`,
      `- Root cause: ${cell(finding.root_cause)}`, `- Fix: ${cell(finding.fix)}`,
      ...(finding.question ? [`- Settled: ${cell(finding.question.text)} → **${cell(finding.question.chosen)}** (${cell(finding.question.why)})`] : []), "");
  }
}
lines.push("## Rejected", "", ...refuted.map((finding) => `- ${finding.id} ${cell(finding.title)}: ${cell(review.dropped[finding.id] ?? verdicts.get(finding.id)?.why)}`), "");
write("FINDINGS.md", lines.join("\n"));

const questions = kept.filter((finding) => finding.question);
write("QUESTIONS.md", [
  "# ScoreShaper full audit 2026-12-22: settled questions", "",
  `Generated by \`node check-audit.mjs\`. ${questions.length} fixes had more than one sensible way; the simplest correct one is chosen. "Owner" marks choices only the owner can make.`, "",
  "| Finding | Severity | Owner | Question | Options | Chosen | Why |", "|---|---|---|---|---|---|---|",
  ...questions.map((finding) => `| ${finding.id} | ${finding.severity} | ${finding.question.owner_question ? "yes" : ""} | ${cell(finding.question.text)} | ${finding.question.options.map(cell).join(" / ")} | **${cell(finding.question.chosen)}** | ${cell(finding.question.why)} |`), "",
].join("\n"));

finish(`reported ${settled.length}, rejected ${refuted.length}, merged ${merged}, kept ${kept.length} (${SEVERITIES.map((severity) => `${severity} ${total(kept, "severity", severity)}`).join(", ")}), questions ${questions.length}`);

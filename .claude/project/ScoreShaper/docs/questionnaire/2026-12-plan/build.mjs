// Merges the question files into questions.json and DECISIONS.md, checks them, and writes the page (index.html).
// Run: node build.mjs   (fails on a bad question; prints counts)
import fs from "node:fs";
import path from "node:path";

const folder = path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1"));
const PARTS = [
  ["e2", "Editor stage 2"], ["e3", "Editor stage 3"], ["e4", "Editor stage 4"], ["au", "Audio input stage 2"],
  ["pf", "Performance"], ["ac", "Detection accuracy"], ["up", "Upkeep"], ["rl", "Release 2.6.0"],
];
const KINDS = ["what", "how", "when"];

const problems = [];
const all = [];
const seenIds = new Set();
const seenText = new Set();
for (const [file, item] of PARTS) {
  const full = path.join(folder, `${file}.json`);
  if (!fs.existsSync(full)) { problems.push(`${file}.json missing`); continue; }
  const list = JSON.parse(fs.readFileSync(full, "utf8").replace(/^﻿/, ""));
  for (const q of list) {
    const where = `${file}.json ${q.id}`;
    if (seenIds.has(q.id)) problems.push(`${where}: duplicate id`);
    seenIds.add(q.id);
    const text = String(q.question || "").trim().toLowerCase();
    if (seenText.has(text)) problems.push(`${where}: same question twice`);
    seenText.add(text);
    if (!KINDS.includes(q.kind)) problems.push(`${where}: kind ${q.kind}`);
    if (!Array.isArray(q.options) || q.options.length < 2 || q.options.length > 4) problems.push(`${where}: options`);
    else if (!Number.isInteger(q.recommended) || q.recommended < 0 || q.recommended >= q.options.length) problems.push(`${where}: recommended`);
    for (const field of ["topic", "question", "why", "source"]) if (!String(q[field] || "").trim()) problems.push(`${where}: no ${field}`);
    all.push({ id: q.id, item, topic: q.topic, kind: q.kind, question: q.question, options: q.options, recommended: q.recommended, why: q.why, source: q.source });
  }
}
if (problems.length) { console.error(problems.slice(0, 40).join("\n")); console.error(`${problems.length} problems`); process.exit(1); }

fs.writeFileSync(path.join(folder, "questions.json"), "[\n" + all.map((q) => JSON.stringify(q)).join(",\n") + "\n]\n");

const decisions = ["# Settled answers (SS-PLAN-Q, 2026-12-15)", "", `${all.length} questions; the owner accepted every recommended answer.`, ""];
for (const [, item] of PARTS) {
  decisions.push(`## ${item}`, "");
  for (const q of all.filter((x) => x.item === item)) decisions.push(`- **${q.id}** (${q.topic}, ${q.kind}) ${q.question} → **${q.options[q.recommended]}**. ${q.why}`);
  decisions.push("");
}
fs.writeFileSync(path.join(folder, "DECISIONS.md"), decisions.join("\n"));

const counts = PARTS.map(([, item]) => [item, all.filter((q) => q.item === item).length]);
const page = fs.readFileSync(path.join(folder, "page.html"), "utf8")
  .replace("/*COUNTS*/[]", JSON.stringify(counts))
  .replaceAll("{{TOTAL}}", all.length.toLocaleString("en-GB"));
fs.writeFileSync(path.join(folder, "index.html"), page);
console.log(`${all.length} questions`, counts.map(([i, n]) => `${i} ${n}`).join(", "));

#!/usr/bin/env node
// Turns the question page's answers into the numbered piano-roll requirements (SS-PR-SPEC).
// The owner accepted every recommended answer on 2026-12-12 ("go with the recommended answers"), so the answers
// are the recommendations. A later answer change goes into ANSWER_CHANGES below (question id -> option texts).
//   node ScoreShaper/docs/questionnaire/piano-roll/requirements.mjs
import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const OUT_FILE = path.join(HERE, "..", "..", "PIANO-ROLL-REQUIREMENTS.md");
const SCRIPTS = ["expand.js", "features-1.js", "features-2.js", "features-3.js", "features-4.js", "features-5.js", "general.js"];
const ANSWER_CHANGES = {};

const STAGE_WORDS = { A: "Stage 1", B: "Stage 2", C: "Stage 3" };
const GP_WORDS = { s: "stored in .gp", r: "rounded in .gp", m: "MIDI only", "-": "no song change" };
const ORDER_RANK = { Early: 0, In: 1, Late: 2 };
// Per-capability questions shown on each requirement line even when they equal the default.
const ALWAYS_SHOWN = ["where", "key", "mouse", "group"];
// Question types whose answers belong to one capability only (its own values, name and gesture): never a default.
const PER_CAPABILITY = /^(d\d+|o\d+|name|mouse|words)$/;

function loadQuestions() {
  const sandbox = { window: {} };
  sandbox.globalThis = sandbox;
  vm.createContext(sandbox);
  for (const file of SCRIPTS) vm.runInContext(fs.readFileSync(path.join(HERE, file), "utf8"), sandbox, { filename: file });
  const page = sandbox.window;
  return page.PRQ.expand(page.PRF || [], page.PRG || []);
}

function answerOf(question) {
  const changed = ANSWER_CHANGES[question.id];
  if (changed) return changed.join(" + ");
  return question.rec.map((index) => question.opts[index].t).join(" + ");
}

function templateKey(question) {
  return question.id.split(".")[1];
}

function cell(text) {
  return String(text).replace(/\|/g, "/");
}

// The most common answer per question type among the capabilities that are built.
function findDefaults(builtCaps) {
  const counts = new Map();
  for (const cap of builtCaps) {
    for (const question of cap.qs) {
      const key = templateKey(question);
      if (key === "build" || key === "stage" || PER_CAPABILITY.test(key)) continue;
      if (!counts.has(key)) counts.set(key, new Map());
      const answers = counts.get(key);
      const answer = answerOf(question);
      answers.set(answer, (answers.get(answer) ?? 0) + 1);
    }
  }
  const defaults = new Map();
  for (const [key, answers] of counts) {
    const [best] = [...answers.entries()].sort((a, b) => b[1] - a[1]);
    defaults.set(key, { answer: best[0], uses: best[1] });
  }
  return defaults;
}

function questionTextFor(builtCaps, key) {
  const cap = builtCaps.find((c) => c.qs.some((question) => templateKey(question) === key));
  const sample = cap.qs.find((question) => templateKey(question) === key);
  return sample.q.split(`"${cap.name}"`).join("the capability");
}

function orderRank(cap) {
  const question = cap.qs.find((q) => templateKey(q) === "order");
  if (!question) return 1;
  return ORDER_RANK[answerOf(question).split(/[ :]/)[0]] ?? 1;
}

function capabilityLines(cap, defaults) {
  const lines = [`- **FR-${cap.id} ${cap.name}** (${GP_WORDS[cap.gp]}): ${cap.what}`];
  const details = [];
  for (const question of cap.qs) {
    const key = templateKey(question);
    if (key === "build" || key === "stage" || key === "order") continue;
    const answer = answerOf(question);
    const isDefault = defaults.get(key)?.answer === answer;
    if (isDefault && !ALWAYS_SHOWN.includes(key)) continue;
    // A capability's own values are labelled by their question, since d1 or o2 means nothing to a reader.
    const label = /^[do]\d+$/.test(key) ? question.q.split(`"${cap.name}"`).join("it").replace(/\?$/, "") : key;
    details.push(`${label}: ${answer}`);
  }
  if (details.length > 0) lines.push(`  - ${details.join("; ")}`);
  return lines;
}

function generalSection(group) {
  const lines = [`### ${group.id}. ${group.title}`, ""];
  if (group.id === "GD") return lines.concat(toolTable(group), [""]);
  for (const question of group.qs) lines.push(`- **BR-${question.id}** ${question.q} → ${answerOf(question)}`);
  lines.push("");
  return lines;
}

// GD asks five questions per existing tool; a table reads easier than 280 lines.
function toolTable(group) {
  const rows = new Map();
  for (const question of group.qs) {
    const name = (question.q.match(/"([^"]+)"/) ?? [])[1] ?? "?";
    if (!rows.has(name)) rows.set(name, []);
    rows.get(name).push(answerOf(question));
  }
  const lines = [
    "Each existing Editor tool in the piano roll (BR-GD1 to BR-GD280, five answers per tool):",
    "",
    "| Tool | In the roll's right-click Tools menu | Works on | While its settings are open | Same key in the roll | Keeps exact MIDI values |",
    "|---|---|---|---|---|---|",
  ];
  for (const [name, answers] of rows) lines.push(`| ${cell(name)} | ${answers.map(cell).join(" | ")} |`);
  return lines;
}

function main() {
  const result = loadQuestions();
  const areas = result.groups.filter((group) => group.kind === "area");
  const generals = result.groups.filter((group) => group.kind !== "area");
  const allCaps = areas.flatMap((area) => area.caps.map((cap) => ({ ...cap, area })));
  const isBuilt = (cap) => answerOf(cap.qs.find((q) => templateKey(q) === "build")).startsWith("Yes");
  const builtCaps = allCaps.filter(isBuilt);
  const defaults = findDefaults(builtCaps);

  const lines = [
    "# Piano roll: requirements",
    "",
    "Generated by `node ScoreShaper/docs/questionnaire/piano-roll/requirements.mjs` from the question page's answers. Do not edit",
    "by hand: change the answer (ANSWER_CHANGES in the script) and run it again. The design is in `PIANO-ROLL-SPEC.md`.",
    "",
    "Answers: the owner accepted every recommended answer on 2026-12-12 (\"go with the recommended answers\"; the page's saved",
    "answers were empty). Out of scope (owner 2026-12-12): synth plug-in hosting and built-in synths, voice to MIDI, audio",
    "scanning, mixer and effects, video, trigger cues, linking several windows, audio rendering.",
    "",
    `Counts: ${builtCaps.length} capabilities built (${["A", "B", "C"].map((s) => `${builtCaps.filter((c) => c.stage === s).length} in ${STAGE_WORDS[s]}`).join(", ")}), ` +
      `${allCaps.filter((c) => c.build === "L").length} later, ${allCaps.filter((c) => c.build === "N").length} not built.`,
    "",
    "## 1. General rules (BR)",
    "",
  ];
  for (const group of generals) lines.push(...generalSection(group));

  lines.push("## 2. Defaults for every capability (D)", "", "Each FR line below lists only the answers that differ from these, plus where, key, mouse and group.", "");
  for (const [key, value] of [...defaults.entries()].sort((a, b) => a[0].localeCompare(b[0]))) {
    lines.push(`- **D-${key}** ${questionTextFor(builtCaps, key)} → ${value.answer} (${value.uses} capabilities)`);
  }
  lines.push("");

  let section = 3;
  for (const stage of ["A", "B", "C"]) {
    lines.push(`## ${section}. ${STAGE_WORDS[stage]} capabilities (FR)`, "");
    section += 1;
    for (const area of areas) {
      const caps = builtCaps.filter((cap) => cap.stage === stage && cap.area.id === area.id).sort((a, b) => orderRank(a) - orderRank(b));
      if (caps.length === 0) continue;
      lines.push(`### ${area.id}. ${area.title}`, "");
      for (const cap of caps) lines.push(...capabilityLines(cap, defaults));
      lines.push("");
    }
  }

  lines.push(`## ${section}. Later and not built`, "");
  for (const [label, code] of [["Later (not in this build)", "L"], ["Not built", "N"]]) {
    const caps = allCaps.filter((cap) => cap.build === code);
    lines.push(`**${label}** (${caps.length}): ${caps.map((cap) => `${cap.id} ${cap.name}`).join("; ")}.`, "");
  }

  fs.writeFileSync(OUT_FILE, lines.join("\n"), "utf8");
  console.log(`${builtCaps.length} built capabilities; wrote ${path.relative(process.cwd(), OUT_FILE)}`);
}

main();

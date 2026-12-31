#!/usr/bin/env node
// Turns the kept findings (kept.json, written by check-audit.mjs) that have no task yet into fix tasks. Node 24, no dependencies.
//
//   node make-tasks.mjs [--prefix SS-QB] [--apply]
//
// Without --apply it only writes the rows to the temp folder and prints the counts. With --apply it also runs `tasks.mjs import` and
// `split`, sets the waits between tasks and writes task-map.json (finding -> task). A later round of the audit uses a new prefix
// (SS-QB5 for round 5): tasks that exist stay as they are, new ones land in the room kept for them, the closing tasks wait for all.
//
// First one parent for all Criticals; then one parent per lane and band: A = High, B = Medium, C = Low; all A, then all B, then all C.
// Critical, A and B get one subtask per finding; C groups up to LOW_GROUP lows of one area whose fixes touch the same lane. links.json
// changes that: `first` = findings fixed before all others, `together` = lists of findings that are one task, `after` = { finding:
// [findings that must be fixed before it] }, `notes` = { finding: a hint for its task }, `live` = findings whose own fix asks for a look
// at the running app; what others wait for moves up into their band. The words that every task gets are in task-texts.mjs. Closing tasks: full test suite, live look, release. All of it comes before the 2.10 videos.

import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { execFileSync } from "node:child_process";
import { HERE, lanes, readJson } from "./audit-lib.mjs";
import * as rules from "./task-texts.mjs";

const option = (name, fallback) => (process.argv.includes(name) ? process.argv[process.argv.indexOf(name) + 1] : fallback);
const PREFIX = option("--prefix", "SS-QB");
const HANDOFFS = path.join(HERE, "..", "..", "..", "..");
const TASKS = path.join(HERE, "..", "..", "..", "tasks");
const OUT = path.join(os.tmpdir(), "claude", "ss-tasks-rows", PREFIX); // only a step on the way to the task files
const AUDIT = "ScoreShaper/docs/audits/2026-12-22";
const NEXT_TASK = "SS-MED210-SCENES"; // the fixes come before this task
const CLOSING_IDS = ["SS-QB-SUITE", "SS-QB-LIVE", "SS-QB-PICTURES", "SS-QB-RELEASE"];
const LOW_GROUP = 4;
const TITLE_LENGTH = 160;
const SEVERITIES = ["critical", "high", "medium", "low"];
// from and to: the band's share of the room before the videos. A run fills a third of what is free in a band, so later rounds find room.
const BANDS = [
  { id: "0", severities: ["critical"], words: "first of all", from: 0, to: 0.03 },
  { id: "A", severities: ["high"], words: "High", from: 0.03, to: 0.38 },
  { id: "B", severities: ["medium"], words: "Medium", from: 0.38, to: 0.7 },
  { id: "C", severities: ["low"], words: "Low", from: 0.7, to: 0.95 },
];
const CLOSING_FROM = 0.95;
const FILL = 1 / 3;
const TEXT_AREAS = new Set(["help", "language", "release-docs", "dependencies"]);
const FILE = /((?:src|tests|docs|release)\/[\w./ +-]+?\.\w+)(?=[:\s),;]|$)/g;

const kept = readJson("kept.json");
const taskMap = readJson("task-map.json", {});
const links = { first: [], together: [], after: {}, notes: {}, live: [], ...readJson("links.json", {}) };
const byId = new Map(kept.map((finding) => [finding.id, finding]));
const keptAs = new Map(kept.flatMap((finding) => [[finding.id, finding.id], ...finding.also.map((other) => [other.id, finding.id])]));
const open = kept.filter((finding) => !taskMap[finding.id]);
const problems = [];

const short = (text) => (text.length <= TITLE_LENGTH ? text : `${text.slice(0, TITLE_LENGTH - 1).trimEnd()}…`);
const filesOf = (text) => [...String(text).matchAll(FILE)].map((match) => match[1]);
const bySeverity = (a, b) => SEVERITIES.indexOf(a.severity) - SEVERITIES.indexOf(b.severity) || a.id.localeCompare(b.id);
const writeJson = (file, value) => fs.writeFileSync(file, `${JSON.stringify(value, null, 1)}\n`);

function known(id, where) {
  const own = keptAs.get(id);
  if (!own) problems.push(`links.json ${where}: unknown finding ${id}`);
  return own;
}

// ---------- which findings are one task, and in which band ----------

const groupOf = new Map(); // finding id -> the findings of its task
for (const list of links.together) {
  const members = list.map((id) => byId.get(known(id, "together"))).filter((finding) => finding && !taskMap[finding.id]);
  const all = [...new Set(members.flatMap((finding) => groupOf.get(finding.id) ?? [finding]))];
  for (const finding of all) groupOf.set(finding.id, all);
}
for (const finding of open) if (!groupOf.has(finding.id)) groupOf.set(finding.id, [finding]);
const groups = [...new Set(groupOf.values())];
for (const group of groups) group.sort(bySeverity);

const before = new Map(groups.map((group) => [group, new Set()])); // group -> groups that must be done first
const doneBefore = new Map(groups.map((group) => [group, new Set()])); // group -> tasks of earlier runs it waits for
for (const [id, list] of Object.entries(links.after)) {
  const group = groupOf.get(known(id, "after"));
  if (!group) continue;
  for (const other of list.map((item) => known(item, "after")).filter(Boolean)) {
    if (taskMap[other]) doneBefore.get(group).add(taskMap[other]);
    else if (groupOf.get(other) !== group) before.get(group).add(groupOf.get(other));
  }
}
const isFirst = new Set(links.first.map((id) => groupOf.get(known(id, "first"))).filter(Boolean));
const band = new Map(groups.map((group) => [group, isFirst.has(group) ? 0 : BANDS.findIndex((item) => item.severities.includes(group[0].severity))]));
for (let moved = true; moved;) { // what others wait for moves up into their band
  moved = false;
  for (const [group, list] of before) {
    for (const other of list) {
      if (band.get(other) > band.get(group)) { band.set(other, band.get(group)); moved = true; }
    }
  }
}
const isWaitedFor = new Set([...before.values()].flatMap((list) => [...list]));
const isAlone = (group) => group.length > 1 || isWaitedFor.has(group) || before.get(group).size > 0 || doneBefore.get(group).size > 0;

// Lows of one lane, grouped by area, at most LOW_GROUP in a task.
function groupLows(findings) {
  return Object.values(Object.groupBy(findings, (finding) => finding.area)).flatMap((list) =>
    Array.from({ length: Math.ceil(list.length / LOW_GROUP) }, (_, index) => list.slice(index * LOW_GROUP, (index + 1) * LOW_GROUP)));
}

// ---------- one row ----------

function commandsFor(findings) {
  const isTextOnly = findings.every((finding) => filesOf(finding.proof).every((file) => !/^(?:src|tests)\//.test(file)));
  if (isTextOnly && findings.every((finding) => rules.namesInFix(finding, links.notes[finding.id]).length === 0)) return [{ command: "git diff --check", purpose: "text-only change: no whitespace damage; read the changed text against the code" }];
  const names = [...new Set(findings.flatMap((finding) => rules.testNames(finding, links.notes[finding.id])))];
  return [
    { command: "dotnet build -c Debug", purpose: "warnings fail the build" },
    { command: rules.testCommand(names), purpose: rules.TEST_PURPOSE },
  ];
}

function titleOf(findings) {
  const [first, ...rest] = findings;
  if (rest.length === 0) return short(`Fix ${first.id}: ${first.title}`);
  if (links.together.some((list) => list.includes(first.id))) return short(`Fix ${findings.map((finding) => finding.id).join(" + ")}: ${first.title}`);
  return short(`Fix ${findings.length} small ${first.area} issues: ${findings.map((finding) => finding.title).join("; ")}`);
}

// The other findings that the texts name, with the task that fixes them.
function relatedLines(findings, allMap) {
  const own = new Set(findings.flatMap((finding) => [finding.id, ...finding.also.map((other) => other.id)]));
  const texts = findings.flatMap((finding) => [finding.problem, finding.proof, finding.fix, finding.root_cause, links.notes[finding.id] ?? "", ...finding.also.flatMap((other) => [other.proof, other.fix, other.note ?? ""])]);
  const named = rules.namedFindings(texts.map(rules.cleanText).join("\n"));
  const parts = [...named].filter((id) => !own.has(id) && keptAs.has(id))
    .map((id) => `${id} = task ${allMap[keptAs.get(id)]} (${byId.get(keptAs.get(id)).title})`);
  return parts.length === 0 ? [] : [`Other findings named here: ${parts.join("; ")}.`];
}

const cleaned = (value) => (typeof value === "string" ? rules.cleanText(value) : Array.isArray(value) ? value.map(cleaned)
  : value && typeof value === "object" ? Object.fromEntries(Object.entries(value).map(([key, item]) => [key, cleaned(item)])) : value);

function subtaskRow(id, findings, needs, allMap) {
  const onlyText = findings.every((finding) => TEXT_AREAS.has(finding.area));
  return {
    id,
    title: titleOf(findings),
    objective: findings.map((finding) => `${finding.id}: ${finding.fix}`).join(" "),
    source_type: "technical_design",
    source_ref: `${AUDIT}/FINDINGS.md (${findings.map((finding) => finding.id).join(", ")})`,
    fr: findings.map((finding) => `${finding.id} (${finding.severity}, ${finding.area}): ${finding.problem} Fix: ${finding.fix}`),
    ac: findings.map((finding) => ({
      description: `${finding.id} no longer happens. How to see it: ${finding.how_to_see}${onlyText ? " (text checked against the code)" : " A test pins the fixed behaviour where the Core library holds it."}`,
      verification_method: onlyText ? "source_inspection" : "automated_test",
    })),
    guidance: [
      ...(needs.length > 0 ? [`Do this after ${needs.join(", ")}: this fix stands on it.`] : []),
      ...(findings.length > 1 && findings[0].severity !== "low" ? ["These findings touch the same code and are fixed in one go; when the change passes about 300 lines, commit them one after another in the order given."] : []),
      ...findings.filter((finding) => links.notes[finding.id]).map((finding) => links.notes[finding.id]),
      ...findings.filter((finding) => finding.needs_live || finding.confidence === "likely").map((finding) =>
        `${finding.id} ${rules.CODE_ONLY}`),
      ...findings.map((finding) => `Root cause ${finding.id}: ${finding.root_cause}`),
      ...findings.map((finding) => `Proof ${finding.id}: ${finding.proof}`),
      ...findings.flatMap((finding) => finding.also.map((other) => `${rules.samePlace(other.id)} ${other.title}. ${other.proof} ${rules.OLDER_PLAN} ${other.fix}${other.note ? ` Checker: ${other.note}` : ""}`)),
      ...relatedLines(findings, allMap),
      ...findings.filter((finding) => finding.question).map((finding) =>
        `${finding.question.owner_question ? "Owner question with a default" : "Settled"} (${finding.id}): ${finding.question.text} -> ${finding.question.chosen} (${finding.question.why})`),
      ...findings.filter((finding) => finding.open_task).map((finding) => `${finding.id} touches open task ${finding.open_task}: fix only what is broken today.`),
      "Line numbers are those of app main d56aaf70; earlier fixes may have moved them: search by symbol.",
      ...(findings.some(rules.isAppOnly) ? [rules.APP_ONLY_LINE] : []),
      rules.RUN_RULES,
      "Guide text (docs/manual/guide.md) and CHANGELOG change with the code when a user would notice the fix; the guide HTML is made at release.",
    ],
    files: [...new Set(findings.flatMap((finding) => [...filesOf(finding.proof), ...filesOf(finding.fix)]))].slice(0, 10)
      .map((file) => ({ path: file, purpose: "named in the finding" })),
    own_commands_only: true,
    commands: commandsFor(findings),
  };
}

// ---------- parents and their rows ----------

// The tasks of one parent in their order, only that a task comes after the ones it waits for.
function inWorkingOrder(list) {
  const left = [...list];
  const sorted = [];
  while (left.length > 0) {
    const next = left.findIndex((group) => ![...before.get(group)].some((other) => left.includes(other)));
    sorted.push(...left.splice(Math.max(0, next), 1));
  }
  return sorted;
}

const parents = [];
const newMap = {};
const sortedLanes = [...lanes].sort((a, b) => a.id.localeCompare(b.id));
BANDS.forEach((bandInfo, bandIndex) => {
  const laneList = bandIndex === 0 ? [{ id: "FIRST", title: "what other fixes stand on, and what loses or damages music" }] : sortedLanes;
  for (const lane of laneList) {
    const mine = inWorkingOrder(groups.filter((group) => band.get(group) === bandIndex && (bandIndex === 0 || group[0].lane === lane.id))
      .sort((a, b) => isFirst.has(b) - isFirst.has(a) || bySeverity(a[0], b[0])));
    if (mine.length === 0) continue;
    const parentId = bandIndex === 0 ? `${PREFIX}-FIRST` : `${PREFIX}-${lane.id}-${bandInfo.id}`;
    const tasks = bandInfo.id === "C" ? [...mine.filter(isAlone), ...groupLows(mine.filter((group) => !isAlone(group)).flat())] : mine;
    const list = tasks.map((findings, index) => ({ id: `${parentId}${bandIndex === 0 ? "-" : ""}${String(index + 1).padStart(2, "0")}`, findings }));
    for (const { id, findings } of list) for (const finding of findings) newMap[finding.id] = id;
    parents.push({
      bandIndex, list,
      row: {
        id: parentId, status: "todo",
        title: `Audit 2 fixes: ${lane.title} (${bandInfo.words})`,
        objective: `Fix the ${mine.flat().length} findings of ${parentId} (${AUDIT}/FINDINGS.md); each subtask is one clear change with its scoped test.`,
        source_type: "technical_design", source_ref: `${AUDIT}/FINDINGS.md`,
        fr: [`Every subtask of ${parentId} is done and its findings no longer happen.`],
        ac: [{ description: "All subtasks done; the build has no warnings; their scoped tests pass.", verification_method: "automated_test" }],
        own_commands_only: true,
        commands: [{ command: "dotnet build -c Debug", purpose: "warnings fail the build" }],
      },
    });
  }
});
const allMap = { ...taskMap, ...newMap };
const waits = {}; // task -> tasks it waits for; set after all splits, because a split knows only tasks that exist
for (const parent of parents) {
  parent.rows = parent.list.map(({ id, findings }) => {
    const group = groupOf.get(findings[0].id);
    const needs = [...new Set([...[...before.get(group)].map((other) => newMap[other[0].id]), ...doneBefore.get(group)])];
    if (needs.length > 0) waits[id] = needs;
    return cleaned(subtaskRow(id, findings, needs, allMap));
  });
}

// ---------- orders ----------

const allTasks = [TASKS, path.join(TASKS, "done")].flatMap((folder) => fs.readdirSync(folder).filter((file) => file.endsWith(".json") && file !== "index.json")
  .map((file) => JSON.parse(fs.readFileSync(path.join(folder, file), "utf8"))));
// Tasks of this prefix that no finding points to yet are left from a run that broke off half way; they are written again.
const isLeftover = Object.values(taskMap).some((id) => id.startsWith(`${PREFIX}-`)) ? () => false : (task) => task.task_id.startsWith(`${PREFIX}-`);
const existing = allTasks.filter((task) => !isLeftover(task));
const leftovers = allTasks.filter(isLeftover).length;
const isOurs = (task) => /^SS-QB\d*-/.test(task.task_id);
const last = existing.find((task) => task.task_id === NEXT_TASK).tracking.execution_order;
const ROOM = 50; // when no open task comes earlier; done tasks in between do no harm
const first = Math.max(last - ROOM, ...existing.filter((task) => !isOurs(task) && task.tracking.status !== "done").map((task) => task.tracking.execution_order).filter((order) => order < last));
const place = (share) => first + (last - first) * share;
const round = (order) => Number(order.toFixed(9));
BANDS.forEach((bandInfo, bandIndex) => {
  const mine = parents.filter((parent) => parent.bandIndex === bandIndex);
  // New parents stand behind the last older parent of their band and before whatever task comes next.
  const parentId = bandIndex === 0 ? /-FIRST$/ : new RegExp(`-C\\d\\d-${bandInfo.id}$`);
  const orders = (tasks) => tasks.map((task) => task.tracking.execution_order);
  const olderInBand = orders(existing.filter((task) => isOurs(task) && parentId.test(task.task_id)));
  const start = Math.max(place(bandInfo.from), ...olderInBand);
  const later = orders(existing.filter((task) => isOurs(task) || task.tracking.status !== "done")).filter((order) => order > start);
  const to = olderInBand.length > 0 && later.length > 0 ? Math.min(...later) : place(bandInfo.to);
  const step = ((to - start) * FILL) / Math.max(1, mine.length);
  mine.forEach((parent, index) => { parent.row.order = round(start + step * (index + 1)); });
});

// ---------- closing tasks (written again in every run while they are still to do) ----------

const olderParents = existing.filter((task) => isOurs(task) && !CLOSING_IDS.includes(task.task_id) && /-(FIRST|C\d\d-[ABC])$/.test(task.task_id)).map((task) => task.task_id);
const fixParents = [...new Set([...olderParents, ...parents.map((parent) => parent.row.id)])];
const needsLook = (finding) => finding.needs_live || finding.confidence === "likely" || links.live.includes(finding.id);
const liveChecks = kept.filter(needsLook).map((finding) => `${finding.id} ${finding.title} (task ${allMap[finding.id]})`);
const closing = [
  {
    id: CLOSING_IDS[0], status: "todo", title: "Audit 2: full test suite once after all fixes", depends_on: fixParents,
    objective: "Run the whole test suite once on the commit that holds every audit fix, and fix what it finds.",
    source_type: "technical_design", source_ref: `${AUDIT}/FINDINGS.md`,
    fr: ["The full suite passes on one clean commit that contains all SS-QB fixes."],
    ac: [{ description: "Full suite: 0 failed; the counts are in the task note.", verification_method: "automated_test" }],
    own_commands_only: true,
    commands: [{ command: "node ~/.claude/scripts/heavy.mjs --cache --gate -- dotnet test tests/GuitarProWizard.Tests -c Release", purpose: "full suite (heavy slot: ask when another session needs it)" }],
  },
  {
    id: CLOSING_IDS[1], status: "todo", title: "Audit 2: live look on the hidden desktop at what the code alone could not settle", depends_on: [CLOSING_IDS[0]],
    objective: "Look at every finding that was judged without running the app, on the hidden desktop with the media-pipeline walk scripts, and fix what is still wrong.",
    source_type: "technical_design", source_ref: `${AUDIT}/FINDINGS.md`,
    fr: liveChecks.length > 0 ? [rules.LIVE_FIRST_LINE, ...liveChecks.map((text) => `Look at: ${text}`)] : ["Run the release walk scripts; no finding waits for a live look."],
    ac: [{ description: "Each item has a picture or a recorded result; the release walks of Full and Demo have 0 FAIL. Sound stays for the owner's ears.", verification_method: "manual_verification" }],
    own_commands_only: true,
    commands: [{ command: "pwsh -NoProfile -File ScoreShaper/media-pipeline/capture-release-smoke.ps1", purpose: "smoke walk; use the matching capture-*.ps1 walk for each screen" }],
  },
  { // R12-VN22-001
    id: CLOSING_IDS[2], status: "todo", title: "Audit 2: raise the version, then take the guide, store and website pictures again that show something the fixes changed", depends_on: [CLOSING_IDS[1]],
    objective: "Look at each picture of the shop page and the website beside the repaired app and take those again that show something that changed, so a buyer sees the app he gets. No picture of the shop page has a version in its name, so no script finds an old one.",
    source_type: "technical_design", source_ref: `${AUDIT}/FINDINGS.md (R12-VN22-001)`,
    files: [{ path: "release/make-images.ps1", purpose: "makes the covers from the store pictures" }, { path: "release/STORE-LISTING.md", purpose: "section 4: which pictures there are and their version" }, { path: "release/SITE-MEDIA.md", purpose: "sizes of the website copies in site/media" }],
    fr: [
      "First the version in Directory.Build.props is raised to 2.11.0 (the next free number when that one is taken).",
      "All 16 pictures of the guide (docs/manual/guide.md, release/images/guide-2.10.0-...) are taken again on the new version with the scripts of .claude/project/ScoreShaper/media-pipeline, under names with the new version; the names in the guide are changed and the old pictures go. release/make-manual.ps1 stops when a picture does not carry the version.",
      "Each of release/images/screenshot-1 to screenshot-17 and demo-loop.gif was compared with the repaired app; those that show something that changed (for example the results table, the right-click menu, the fretboard, the piano roll) are taken again with the scripts of .claude/project/ScoreShaper/media-pipeline on the hidden desktop.",
      "The covers (release/make-images.ps1) and the copies in site/media (sizes in release/SITE-MEDIA.md) are made again from the new pictures.",
      "release/STORE-LISTING.md, section 4, names the new version. The pictures go to the shop page only after the owner says go, together with the zips.",
    ],
    ac: [{ description: "Every picture that shows a changed place has a new date; the list of all pictures with 'same' or 'taken again' is in the task note; no text about the pictures names 2.10.0; pwsh release/make-manual.ps1 ends without an error.", verification_method: "manual_verification" }],
    own_commands_only: true,
    commands: [{ command: "rg -n \"2[.]10[.]0\" release/STORE-LISTING.md release/SITE-MEDIA.md", purpose: "finds nothing about the pictures any more" }, { command: "pwsh release/make-manual.ps1", purpose: "makes the guide page; it stops at a picture of an old version" }],
  },
  {
    id: CLOSING_IDS[3], status: "todo", title: "Audit 2: release with all fixes (changelog, guide, zips; upload only on the owner's go)", depends_on: [CLOSING_IDS[2]],
    objective: "Make the next ScoreShaper release with the audit fixes, so the videos show the fixed app: changelog, guide HTML, Full and Demo zips and the add-on, smoke, then ask the owner for the upload go. Done means every line of the requirements, each with its result in the task note.",
    source_type: "technical_design", source_ref: "ScoreShaper/HANDOFF.md (release recipe) and MAINTAINING.md in the app repo",
    fr: [
      "release/CHANGELOG.txt: the heading (unreleased) has the month; the lines are grouped and short, one for each change a user notices.",
      "The library check of MAINTAINING.md runs over the big song folder with its six presets: every new refusal and every changed count is explained by a named repair, and the new counts are the new baseline there; the budget tests of MAINTAINING.md pass.",
      "The suite runs once more on the commit that is packed, because the live look, the pictures and the version changed it: release/make-release.ps1 runs without -SkipTests.",
      "The add-on changed too (R3-D13-001, R9-VK07-001, R5-VF20-001): it is built with release/make-addon.ps1, whose accuracy gate must pass; its zip and checksum belong to the release.",
      "No text for users names 2.10.0 as the current version (docs/manual/guide.md, release/itch-install.txt, release/STORE-LISTING.md, release/itch-description.html); itch-description.html has a block New in 2.11.",
      "The zips are built and smoke-checked.",
      "The butler upload (three channels: windows, windows-demo, windows-audio-addon) and the tag happen only after the owner says go. The owner then gets one list of what to paste or upload by hand: the shop page with its pictures and the whole folder site, so that no public text names Capella any more.", "HANDOFF.md State has the checks and SHA-256 values."],
    ac: [{ description: "Smoke on the built Full and Demo zips passes; checksums are in release/itch-install.txt and STORE-LISTING.md.", verification_method: "manual_verification" }],
    own_commands_only: true,
    commands: [{ command: "node ~/.claude/scripts/heavy.mjs --gate -- pwsh release/make-release.ps1", purpose: "full suite and the zips (heavy slot)" }, { command: "node ~/.claude/scripts/heavy.mjs -- pwsh release/make-addon.ps1", purpose: "the add-on with its accuracy gate (heavy slot)" }],
  },
].map((row, index) => ({ ...row, order: round(place(CLOSING_FROM + ((1 - CLOSING_FROM) * (index + 1)) / 5)) }));
for (const task of existing) {
  if (CLOSING_IDS.includes(task.task_id) && task.tracking.status !== "todo") problems.push(`${task.task_id} is ${task.tracking.status}: set it back to todo before adding fixes`);
}

// ---------- write and apply ----------

for (const finding of kept) if (!allMap[finding.id]) problems.push(`${finding.id}: in no task`);
fs.rmSync(OUT, { recursive: true, force: true });
fs.mkdirSync(OUT, { recursive: true });
writeJson(path.join(OUT, "parents.json"), parents.map((parent) => parent.row));
writeJson(path.join(OUT, "closing.json"), closing);
for (const parent of parents) writeJson(path.join(OUT, `${parent.row.id}.json`), parent.rows);
const subtasks = parents.reduce((sum, parent) => sum + parent.rows.length, 0);
console.log(`${open.length} findings without a task -> ${parents.length} parents, ${subtasks} subtasks (${BANDS.map((bandInfo, index) =>
  `${bandInfo.id} ${parents.filter((parent) => parent.bandIndex === index).reduce((sum, parent) => sum + parent.rows.length, 0)}`).join(", ")}), ${Object.keys(waits).length} wait for another; orders ${first} to ${last}`);
for (const problem of problems) console.error(`problem: ${problem}`);
if (problems.length > 0) process.exit(1);
if (!process.argv.includes("--apply")) process.exit(0);

const tool = (...args) => execFileSync("node", ["tools/tasks.mjs", ...args], { cwd: HANDOFFS, encoding: "utf8", maxBuffer: 1 << 26 });
const rowsFile = (name) => path.join(OUT, `${name}.json`);
tool("import", "ScoreShaper", rowsFile("parents"), ...(leftovers > 0 ? ["--force"] : []), "--no-root");
for (const parent of parents) tool("split", "ScoreShaper", parent.row.id, rowsFile(parent.row.id), "--no-root");
tool("import", "ScoreShaper", rowsFile("closing"), "--force", "--no-root");

function addWaits(id, ids) {
  const file = path.join(TASKS, `${id}.json`);
  const task = JSON.parse(fs.readFileSync(file, "utf8"));
  task.tracking.depends_on = [...new Set([...task.tracking.depends_on, ...ids])];
  fs.writeFileSync(file, `${JSON.stringify(task, null, 2)}\n`);
}
for (const [id, ids] of Object.entries(waits)) addWaits(id, ids);
addWaits(NEXT_TASK, [CLOSING_IDS.at(-1)]);
writeJson(path.join(HERE, "task-map.json"), allMap);
console.log(tool("build", "ScoreShaper").trim().split("\n").at(-1));
console.log(tool("check", "ScoreShaper").trim().split("\n").at(-1));

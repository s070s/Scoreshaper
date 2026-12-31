// One bookkeeping step: node ss-step.mjs <round> <checked ids or -> "<running text>"  (adds ids to rounds.json, rewrites the Running line, prints the counts)
import fs from "node:fs";
import { execFileSync } from "node:child_process";
const [round, ids, text] = process.argv.slice(2);
const A = "C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project/ScoreShaper/docs/audits/2026-12-22";
const wip = "C:/Users/GS/.claude/projects/C--Users-GS-Desktop-Dev-ScoreShaper-ScoreShaper/memory/wip-scoreshaper-audit.md";
const rounds = JSON.parse(fs.readFileSync(`${A}/rounds.json`, "utf8"));
if (ids !== "-") rounds[round] = [...new Set([...(rounds[round] ?? []), ...ids.split(",")])].sort();
fs.writeFileSync(`${A}/rounds.json`, JSON.stringify(rounds, null, 1) + "\n");
const now = new Date().toTimeString().slice(0, 5);
const old = fs.readFileSync(wip, "utf8");
const line = `Running at ${now}: ${text} Checked in round ${round.slice(1)}: ${(rounds[round] ?? ["none"]).join(", ")}.`;
const next = old.replace(/Running at \d\d:\d\d: [^\n]*(?![^]*Running at \d\d:\d\d: )/, () => line);
if (next === old) { console.error("wip line not found"); process.exit(1); }
fs.writeFileSync(wip, next);
if (ids !== "-") process.stdout.write(execFileSync("node", ["check-audit.mjs"], { cwd: A, encoding: "utf8" }));

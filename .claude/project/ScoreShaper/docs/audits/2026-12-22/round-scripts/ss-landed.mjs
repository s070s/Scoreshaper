// node ss-landed.mjs r8 r9 ...   lists every "ADD TO" text of the verdicts of these rounds whose words stand in no task file (run from the handoffs root)
import fs from "node:fs";
const A = "ScoreShaper/docs/audits/2026-12-22/", dir = "ScoreShaper/tasks/";
const guidance = {};
for (const f of fs.readdirSync(dir)) if (/^SS-.*json$/.test(f)) guidance[f.slice(0, -5)] = (JSON.parse(fs.readFileSync(dir + f, "utf8")).implementation?.guidance ?? []).join("\n");
const all = Object.values(guidance).join("\n");
const map = JSON.parse(fs.readFileSync(A + "task-map.json", "utf8"));
const kept = JSON.parse(fs.readFileSync(A + "kept.json", "utf8"));
const keptAs = new Map(kept.flatMap((f) => [[f.id, f.id], ...f.also.map((o) => [o.id, f.id])]));
let count = 0; const missing = [], elsewhere = [];
for (const round of process.argv.slice(2)) for (const f of fs.readdirSync(A + "verdicts/" + round)) {
  const v = JSON.parse(fs.readFileSync(A + "verdicts/" + round + "/" + f, "utf8"));
  if (!v.verdicts) continue;
  const parts = [...Object.entries(v.verdicts), ...(v.extra || []).map((e) => [e.id, { fix: e.fix }])];
  for (const [id, x] of parts) for (const text of new Set([x.why || "", x.fix || ""])) for (const part of text.split("ADD TO ").slice(1)) {
    const m = part.match(/^(\S+?)(?: \(([^)]*)\))?(, in place of [^:]*)?: '([^]*?)'/);
    if (!m) { if (/^(SS-|R\d)/.test(part)) missing.push(["NO QUOTE", round, f, id, part.slice(0, 120)].join(" | ")); continue; }
    count++;
    const words = m[4].replace(/^\(goes before[^)]*\) ?/, "").trim().slice(0, 60);
    const task = /^SS-/.test(m[1]) ? m[1] : map[keptAs.get(m[1]) ?? m[1]];
    if (!all.includes(words)) missing.push([round, f, id, m[1], m[2] || "", words].join(" | "));
    else if (task && !(guidance[task] ?? "").includes(words)) elsewhere.push([round, id, "asked for", task, "stands in", Object.keys(guidance).filter((t) => guidance[t].includes(words)).join(" ")].join(" "));
  }
}
console.log(count, "texts;", missing.length, "in no task;", elsewhere.length, "in another task");
console.log(missing.join("\n")); console.log("--"); console.log(elsewhere.join("\n"));

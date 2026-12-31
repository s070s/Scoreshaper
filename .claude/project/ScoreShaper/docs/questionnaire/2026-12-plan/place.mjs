// Gives a parent row file and its subtask rows fixed execution orders: the parent at <order>,
// its subtasks in file order just below it (within 0.009), then imports both with --force.
// Run from the handoffs root: node ScoreShaper/docs/questionnaire/2026-12-plan/place.mjs <PARENT> <order> [subtask rows file]
import fs from "node:fs";
import path from "node:path";
import { execFileSync } from "node:child_process";

const [parentId, orderText, rowsFileName] = process.argv.slice(2);
const order = Number(orderText);
if (!parentId || !Number.isFinite(order)) throw new Error("usage: place.mjs <PARENT> <order> [rows file]");

const ROWS = path.join("ScoreShaper", "docs", "questionnaire", "2026-12-plan", "rows");
const SPAN = 0.009; // subtasks sit inside (order - SPAN, order)

const runImport = (file) => console.log(execFileSync("node", ["tools/tasks.mjs", "import", "ScoreShaper", file, "--force", "--no-root"], { encoding: "utf8" }).trim());

const subtaskFile = path.join(ROWS, rowsFileName ?? `${parentId}.json`);
const subtaskRows = fs.existsSync(subtaskFile) ? JSON.parse(fs.readFileSync(subtaskFile, "utf8")) : [];

// The parent is the integration step: it depends on its own needs and on every subtask (as split sets it).
const parentFile = path.join(ROWS, `${parentId}.parent.json`);
const parentRows = JSON.parse(fs.readFileSync(parentFile, "utf8"));
const subtaskIds = new Set(subtaskRows.map((row) => row.id));
// What the parent itself waits for (another item); every subtask inherits it, as split does.
const inherited = (parentRows[0].depends_on ?? []).filter((id) => !subtaskIds.has(id));
for (const row of subtaskRows) row.depends_on = [...new Set([...inherited, ...(row.depends_on ?? [])])];
parentRows[0].order = order;
parentRows[0].owner_required = false;
parentRows[0].depends_on = [...new Set([...inherited, ...subtaskIds])];
fs.writeFileSync(parentFile, JSON.stringify(parentRows, null, 1));
runImport(parentFile);

if (subtaskRows.length) {
  const rows = subtaskRows;
  rows.forEach((row, index) => { row.order = Number((order - SPAN + (index * SPAN) / rows.length).toFixed(9)); });
  fs.writeFileSync(subtaskFile, JSON.stringify(rows, null, 1));
  runImport(subtaskFile);
}

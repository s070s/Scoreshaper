// Tests for tools/split-import.mjs and tools/split-pointers.mjs. Run: node --test tools/split-import.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const TOOL_DIR = path.dirname(fileURLToPath(import.meta.url));

// A handoffs root with project Demo (tasks DM-001 todo, DM-002 todo) and a code root holding src/game.gd.
function makeRoot() {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "split-import-test-"));
  const codeRoot = path.join(root, "code");
  fs.mkdirSync(path.join(codeRoot, "src"), { recursive: true });
  fs.writeFileSync(path.join(codeRoot, "src", "game.gd"), "extends Node\n");
  fs.mkdirSync(path.join(root, "Demo"));
  fs.writeFileSync(
    path.join(root, "Demo", "project.json"),
    JSON.stringify({
      project_id: "Demo",
      title: "Demo project",
      repository_root: codeRoot,
      target_projects: ["."],
      target_frameworks: ["Godot 4"],
      sdk_version: "4.7",
      background: "A demo.",
      technical: ["Keep it small."],
    }),
  );
  const rowsDir = path.join(root, "rows");
  fs.mkdirSync(rowsDir);
  writeJson(path.join(root, "seed.json"), [
    { id: "DM-001", title: "First", objective: "Do one." },
    { id: "DM-002", title: "Second", objective: "Do two.", depends_on: ["DM-001"] },
  ]);
  assert.equal(run(root, "tasks.mjs", "import", "Demo", path.join(root, "seed.json")).code, 0);
  return { root, rowsDir };
}

function writeJson(filePath, value) {
  fs.writeFileSync(filePath, JSON.stringify(value));
}

function run(root, tool, ...args) {
  const result = spawnSync(process.execPath, [path.join(TOOL_DIR, tool), ...args], {
    encoding: "utf8",
    env: { ...process.env, HANDOFFS_ROOT: root },
  });
  return { code: result.status, out: result.stdout + result.stderr };
}

function readTask(root, id) {
  return JSON.parse(fs.readFileSync(path.join(root, "Demo", "tasks", `${id}.json`), "utf8"));
}

function row(id, extra = {}) {
  return {
    id,
    title: `Do ${id}`,
    objective: `Outcome of ${id}.`,
    ac: [{ description: "test passes", verification_method: "unit_test" }],
    verify: "unit_test",
    files: [{ path: "src/game.gd", purpose: "change: add a function" }],
    ...extra,
  };
}

test("dry run reports counts and writes nothing; --apply splits top-down", () => {
  const { root, rowsDir } = makeRoot();
  writeJson(path.join(rowsDir, "DM-002.rows.json"), [row("DM-002-a"), row("DM-002-b", { depends_on: ["DM-002-a"] })]);
  writeJson(path.join(rowsDir, "DM-002-b.rows.json"), [
    row("DM-002-b-a", { files: [{ path: "src/new_part.gd", purpose: "create: the new part" }] }),
    row("DM-002-b-b", { files: [{ path: "src/new_part.gd", purpose: "change: fill in the new part" }] }),
  ]);

  const dry = run(root, "split-import.mjs", "Demo", "--rows-dir", rowsDir, "DM-001", "DM-002");
  assert.equal(dry.code, 0, dry.out);
  assert.match(dry.out, /^DM-001: whole$/m);
  assert.match(dry.out, /^DM-002: 4 subtasks$/m);
  assert.equal(fs.existsSync(path.join(root, "Demo", "tasks", "DM-002-a.json")), false);

  const applied = run(root, "split-import.mjs", "Demo", "--apply", "--rows-dir", rowsDir, "DM-002");
  assert.equal(applied.code, 0, applied.out);
  assert.match(applied.out, /applied 2 split\(s\)/);
  assert.deepEqual(readTask(root, "DM-002").tracking.depends_on, ["DM-001", "DM-002-a", "DM-002-b"]);
  assert.deepEqual(readTask(root, "DM-002-b").tracking.depends_on, ["DM-001", "DM-002-a", "DM-002-b-a", "DM-002-b-b"]);
  assert.equal(run(root, "tasks.mjs", "check", "Demo").code, 0);
});

test("a file an imported task creates counts as present for a later split", () => {
  const { root, rowsDir } = makeRoot();
  writeJson(path.join(rowsDir, "DM-001.rows.json"), [
    row("DM-001-a", { files: [{ path: "src/guard.gd", purpose: "create: the guard" }] }),
  ]);
  assert.equal(run(root, "split-import.mjs", "Demo", "--apply", "--rows-dir", rowsDir, "DM-001").code, 0);
  writeJson(path.join(rowsDir, "DM-002.rows.json"), [
    row("DM-002-a", { files: [{ path: "src/guard.gd", purpose: "change: use the guard" }] }),
  ]);
  const dry = run(root, "split-import.mjs", "Demo", "--rows-dir", rowsDir, "DM-002");
  assert.equal(dry.code, 0, dry.out);
});

test("a task whose rows wait for another task's rows is imported after it", () => {
  const { root, rowsDir } = makeRoot();
  writeJson(path.join(rowsDir, "DM-001.rows.json"), [row("DM-001-a", { depends_on: ["DM-002-a"] })]);
  writeJson(path.join(rowsDir, "DM-002.rows.json"), [row("DM-002-a")]);
  const applied = run(root, "split-import.mjs", "Demo", "--apply", "--rows-dir", rowsDir, "DM-001", "DM-002");
  assert.equal(applied.code, 0, applied.out);
  assert.match(applied.out, /^DM-002: 1 subtasks\nDM-001: 1 subtasks$/m);
  assert.ok(readTask(root, "DM-001-a").tracking.depends_on.includes("DM-002-a"));
});

test("a glob path passes when it matches a file and fails when it matches none", () => {
  const { root, rowsDir } = makeRoot();
  writeJson(path.join(rowsDir, "DM-002.rows.json"), [
    row("DM-002-a", { files: [{ path: "src/*.gd", purpose: "change: every script" }] }),
    row("DM-002-b", { files: [{ path: "src/*.tres", purpose: "change: every resource" }] }),
  ]);
  const dry = run(root, "split-import.mjs", "Demo", "--rows-dir", rowsDir, "DM-002");
  assert.equal(dry.code, 1);
  assert.doesNotMatch(dry.out, /DM-002-a/);
  assert.match(dry.out, /DM-002-b: file not found and not marked as new: src\/\*\.tres/);
});

test("dry run lists every problem and exits 1", () => {
  const { root, rowsDir } = makeRoot();
  writeJson(path.join(rowsDir, "DM-002.rows.json"), [
    row("DM-002-a", { depends_on: ["DM-002-b"] }),
    row("DM-002-b", { verify: undefined, ac: [] }),
    row("DM-002-c", { files: [{ path: "src/missing.gd", purpose: "change: edit it" }] }),
    row("DM-001", { order: 5 }),
    row("DM-002-d", { source_type: "audit_finding" }),
  ]);
  const dry = run(root, "split-import.mjs", "Demo", "--rows-dir", rowsDir, "DM-002");
  assert.equal(dry.code, 1);
  assert.match(dry.out, /DM-002-a: depends_on DM-002-b is neither a task nor an earlier row/);
  assert.match(dry.out, /DM-002-b: missing verify/);
  assert.match(dry.out, /DM-002-b: needs ac/);
  assert.match(dry.out, /DM-002-c: file not found and not marked as new: src\/missing.gd/);
  assert.match(dry.out, /DM-001: id must start with DM-002-/);
  assert.match(dry.out, /DM-001: id already used/);
  assert.match(dry.out, /DM-001: must not set order or status/);
  assert.match(dry.out, /DM-002-d: bad source_type audit_finding \(one of user_request, repository_issue, specification, technical_design, other\)/);
});

test("rows deeper than four levels are refused", () => {
  const { root, rowsDir } = makeRoot();
  let parentId = "DM-002";
  for (let level = 1; level <= 5; level += 1) {
    const childId = `${parentId}-a`;
    writeJson(path.join(rowsDir, `${parentId}.rows.json`), [row(childId)]);
    parentId = childId;
  }
  const dry = run(root, "split-import.mjs", "Demo", "--rows-dir", rowsDir, "DM-002");
  assert.equal(dry.code, 1);
  assert.match(dry.out, /DM-002-a-a-a-a: level 5 is deeper than 4/);
});

test("split-pointers adds new files and guidance once", () => {
  const { root } = makeRoot();
  const pointersPath = path.join(root, "pointers.json");
  writeJson(pointersPath, {
    "DM-001": { guidance: ["Reuse Game.start at src/game.gd:1."], files: [{ path: "src/game.gd", purpose: "read" }] },
  });
  const first = run(root, "split-pointers.mjs", "Demo", pointersPath);
  assert.equal(first.code, 0, first.out);
  assert.match(first.out, /DM-001: \+1 files, \+1 guidance/);
  const second = run(root, "split-pointers.mjs", "Demo", pointersPath);
  assert.equal(second.out, "");
  const task = readTask(root, "DM-001");
  assert.deepEqual(task.implementation.guidance, ["Reuse Game.start at src/game.gd:1."]);
  assert.deepEqual(task.context.relevant_files, [{ path: "src/game.gd", purpose: "read" }]);
  assert.equal(run(root, "tasks.mjs", "check", "Demo").code, 0);
});

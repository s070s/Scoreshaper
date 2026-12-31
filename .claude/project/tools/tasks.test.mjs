// Tests for tools/tasks.mjs. Run: node --test tools/tasks.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const TOOL = path.join(path.dirname(fileURLToPath(import.meta.url)), "tasks.mjs");

function makeRoot() {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "handoffs-test-"));
  const projectFolder = path.join(root, "Demo");
  fs.mkdirSync(projectFolder);
  fs.writeFileSync(
    path.join(projectFolder, "project.json"),
    JSON.stringify({
      project_id: "Demo",
      title: "Demo project",
      repository_root: "C:\\demo",
      target_projects: ["."],
      target_frameworks: ["net10.0"],
      sdk_version: "10.0.403",
      background: "A demo.",
      technical: ["Keep it small."],
      validation_commands: [{ command: "dotnet test", purpose: "tests", required: true }],
    }),
  );
  return root;
}

function run(root, ...args) {
  const result = spawnSync(process.execPath, [TOOL, ...args], {
    encoding: "utf8",
    env: { ...process.env, HANDOFFS_ROOT: root },
  });
  return { code: result.status, out: result.stdout + result.stderr };
}

function writeRows(root, rows) {
  const rowsPath = path.join(root, "rows.json");
  fs.writeFileSync(rowsPath, JSON.stringify(rows));
  return rowsPath;
}

const SAMPLE_ROWS = [
  { id: "DM-001", title: "Done thing", objective: "Did it.", status: "done", done_date: "2026-11-01", done_commit: "abc1234" },
  {
    id: "DM-002",
    title: "Owner check",
    objective: "Owner checks the phone.",
    status: "blocked_owner",
    owner_required: true,
    human: { reason: "physical device access", action_required: "Test on phone", resume_condition: "Owner reports result" },
  },
  { id: "DM-003", title: "Next thing", objective: "Do the next thing.", done_when: "Tests pass.", verify: "unit_test" },
  { id: "DM-004", title: "Later thing", objective: "Do later.", depends_on: ["DM-003"] },
];

test("import, build and check pass on a valid project", () => {
  const root = makeRoot();
  const imported = run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  assert.equal(imported.code, 0, imported.out);
  const checked = run(root, "check");
  assert.equal(checked.code, 0, checked.out);
  const markdown = fs.readFileSync(path.join(root, "Demo", "TASKS.md"), "utf8");
  assert.equal((markdown.match(/▶ RESUME HERE/g) ?? []).length, 1);
  assert.ok(markdown.indexOf("▶ RESUME HERE") < markdown.indexOf("**DM-003**"));
  assert.ok(markdown.indexOf("**DM-002**") < markdown.indexOf("▶ RESUME HERE"));
  const task = JSON.parse(fs.readFileSync(path.join(root, "Demo", "tasks", "DM-003.json"), "utf8"));
  assert.equal(task.validation.commands[0].command, "dotnet test");
  assert.equal(task.acceptance_criteria[0].verification_method, "unit_test");
  assert.equal(task.context.sdk_version, "10.0.403");
  const done = JSON.parse(fs.readFileSync(path.join(root, "Demo", "tasks", "done", "DM-001.json"), "utf8"));
  assert.equal(done.tracking.done_commit, done.tracking.git.completion_commit);
  assert.equal(done.tracking.done_date, "2026-11-01");
});

test("set moves the resume point and keeps done fields in sync", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const doing = run(root, "set", "Demo", "DM-003", "doing", "--base", "1111111");
  assert.equal(doing.code, 0, doing.out);
  const doneRun = run(root, "set", "Demo", "DM-003", "done", "--commit", "2222222");
  assert.equal(doneRun.code, 0, doneRun.out);
  const task = JSON.parse(fs.readFileSync(path.join(root, "Demo", "tasks", "done", "DM-003.json"), "utf8"));
  assert.equal(fs.existsSync(path.join(root, "Demo", "tasks", "DM-003.json")), false);
  assert.equal(task.tracking.execution_history.attempt_count, 1);
  assert.equal(task.tracking.git.completion_commit, "2222222");
  assert.equal(task.tracking.done_commit, "2222222");
  const index = JSON.parse(fs.readFileSync(path.join(root, "Demo", "tasks", "index.json"), "utf8"));
  assert.equal(index.resume_task_id, "DM-004");
  assert.equal(run(root, "check").code, 0);
});

test("resume waits on the owner when only owner tasks are left", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS.slice(0, 2)));
  const index = JSON.parse(fs.readFileSync(path.join(root, "Demo", "tasks", "index.json"), "utf8"));
  assert.equal(index.resume_task_id, "DM-002");
  assert.equal(index.resume_label, "waiting on owner");
});

test("check catches broken tasks", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const filePath = path.join(root, "Demo", "tasks", "DM-004.json");
  const task = JSON.parse(fs.readFileSync(filePath, "utf8"));
  task.tracking.depends_on = ["DM-999"];
  delete task.context.background;
  task.task.title = "{{short_actionable_title}}";
  fs.writeFileSync(filePath, JSON.stringify(task, null, 2) + "\n");
  const checked = run(root, "check");
  assert.equal(checked.code, 1);
  assert.match(checked.out, /depends_on unknown task DM-999/);
  assert.match(checked.out, /keys differ from the template/);
  assert.match(checked.out, /unfilled/);
});

test("check catches a dependency cycle", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const filePath = path.join(root, "Demo", "tasks", "DM-003.json");
  const task = JSON.parse(fs.readFileSync(filePath, "utf8"));
  task.tracking.depends_on = ["DM-004"];
  fs.writeFileSync(filePath, JSON.stringify(task, null, 2) + "\n");
  const checked = run(root, "check");
  assert.equal(checked.code, 1);
  assert.match(checked.out, /dependency cycle DM-003 > DM-004 > DM-003/);
});

test("check accepts JSX double braces in a brief", () => {
  const root = makeRoot();
  const rows = [{ id: "DM-001", title: "JSX", objective: "x", guidance: ['<Hours later={{ chosen: true }} />'] }];
  assert.equal(run(root, "import", "Demo", writeRows(root, rows)).code, 0);
  const checked = run(root, "check");
  assert.equal(checked.code, 0, checked.out);
});

test("import rejects unsafe ids without writing any file", () => {
  const root = makeRoot();
  const rows = [
    { id: "DM-001", title: "Fine", objective: "x" },
    { id: "DM:002", title: "Bad id", objective: "y" },
  ];
  const imported = run(root, "import", "Demo", writeRows(root, rows));
  assert.notEqual(imported.code, 0);
  assert.equal(fs.existsSync(path.join(root, "Demo", "tasks")), false);
});

test("check rejects owner tasks without human details", () => {
  const root = makeRoot();
  const rows = [{ id: "DM-001", title: "Owner", objective: "x", status: "blocked_owner" }];
  assert.equal(run(root, "import", "Demo", writeRows(root, rows)).code, 0);
  const checked = run(root, "check");
  assert.equal(checked.code, 1);
  assert.match(checked.out, /owner task needs human_intervention/);
});

function readTask(root, id) {
  return JSON.parse(fs.readFileSync(path.join(root, "Demo", "tasks", `${id}.json`), "utf8"));
}

test("split puts subtasks just below the parent, nested three levels deep", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const level1 = [
    { id: "DM-004-a", title: "Interface", objective: "Add the interface." },
    { id: "DM-004-b", title: "Body", objective: "Fill it in.", depends_on: ["DM-004-a"] },
  ];
  const first = run(root, "split", "Demo", "DM-004", writeRows(root, level1));
  assert.equal(first.code, 0, first.out);
  const level2 = run(root, "split", "Demo", "DM-004-b", writeRows(root, [
    { id: "DM-004-b-a", title: "Half one", objective: "First half." },
    { id: "DM-004-b-b", title: "Half two", objective: "Second half." },
  ]));
  assert.equal(level2.code, 0, level2.out);
  const level3 = run(root, "split", "Demo", "DM-004-b-a", writeRows(root, [
    { id: "DM-004-b-a-a", title: "Quarter", objective: "First quarter." },
  ]));
  assert.equal(level3.code, 0, level3.out);

  const parent = readTask(root, "DM-004");
  assert.deepEqual(parent.tracking.depends_on, ["DM-003", "DM-004-a", "DM-004-b"]);
  const middle = readTask(root, "DM-004-b");
  assert.deepEqual(middle.tracking.depends_on, ["DM-003", "DM-004-a", "DM-004-b-a", "DM-004-b-b"]);
  const leaf = readTask(root, "DM-004-b-a-a");
  assert.deepEqual(leaf.tracking.depends_on, ["DM-003", "DM-004-a"]);
  assert.deepEqual(leaf.task.source, { type: "technical_design", reference: "split from DM-004-b-a" });

  const index = JSON.parse(fs.readFileSync(path.join(root, "Demo", "tasks", "index.json"), "utf8"));
  assert.deepEqual(
    index.tasks.map((task) => task.task_id),
    ["DM-001", "DM-002", "DM-003", "DM-004-a", "DM-004-b-a-a", "DM-004-b-a", "DM-004-b-b", "DM-004-b", "DM-004"],
  );
  const subtaskOrders = index.tasks.filter((task) => task.task_id.startsWith("DM-004-")).map((task) => task.execution_order);
  assert.ok(subtaskOrders.every((order) => order > 30 && order < 40), subtaskOrders.join(", "));
  assert.equal(run(root, "check").code, 0);
});

test("a subtask with its own commands does not get the project's commands", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const rows = [
    { id: "DM-004-a", title: "Own", objective: "x", commands: [{ command: "dotnet test --filter A", purpose: "scoped" }] },
    { id: "DM-004-b", title: "None", objective: "y" },
  ];
  assert.equal(run(root, "split", "Demo", "DM-004", writeRows(root, rows)).code, 0);
  assert.deepEqual(
    readTask(root, "DM-004-a").validation.commands.map((item) => item.command),
    ["dotnet test --filter A"],
  );
  assert.deepEqual(readTask(root, "DM-004-b").validation.commands.map((item) => item.command), ["dotnet test"]);
});

test("split refuses bad parents and rows without writing", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const row = [{ id: "DM-NEW", title: "New", objective: "x" }];
  assert.match(run(root, "split", "Demo", "DM-001", writeRows(root, row)).out, /DM-001 is done: it cannot be split/);
  assert.match(run(root, "split", "Demo", "DM-002", writeRows(root, row)).out, /DM-002 is blocked_owner: it cannot be split/);
  assert.match(run(root, "split", "Demo", "DM-999", writeRows(root, row)).out, /no task DM-999 in Demo/);
  const existing = [{ id: "DM-003", title: "Clash", objective: "x" }];
  assert.match(run(root, "split", "Demo", "DM-004", writeRows(root, existing)).out, /row 0: task DM-003 already exists/);
  const forward = [
    { id: "DM-NEW-a", title: "A", objective: "x", depends_on: ["DM-NEW-b"] },
    { id: "DM-NEW-b", title: "B", objective: "y" },
  ];
  assert.match(
    run(root, "split", "Demo", "DM-004", writeRows(root, forward)).out,
    /row 0: depends_on DM-NEW-b is neither a task nor an earlier row/,
  );
  assert.equal(fs.existsSync(path.join(root, "Demo", "tasks", "DM-NEW.json")), false);
  assert.deepEqual(readTask(root, "DM-004").tracking.depends_on, ["DM-003"]);
});

test("split fails when the orders leave no room", () => {
  const root = makeRoot();
  const tight = [
    { id: "DM-001", title: "One", objective: "x", order: 1 },
    { id: "DM-002", title: "Two", objective: "y", order: 1.0000001 },
  ];
  run(root, "import", "Demo", writeRows(root, tight));
  const split = run(root, "split", "Demo", "DM-002", writeRows(root, [{ id: "DM-002-a", title: "A", objective: "z" }]));
  assert.notEqual(split.code, 0);
  assert.match(split.out, /no room for 1 subtask\(s\) between orders 1 and 1.0000001/);
});

test("done tasks live in tasks/done and move back when reopened", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const tasksDir = path.join(root, "Demo", "tasks");
  assert.equal(fs.existsSync(path.join(tasksDir, "done", "DM-001.json")), true);
  assert.equal(fs.existsSync(path.join(tasksDir, "DM-001.json")), false);
  const markdown = fs.readFileSync(path.join(root, "Demo", "TASKS.md"), "utf8");
  assert.match(markdown, /\*\*DM-001\*\*.*\[json\]\(tasks\/done\/DM-001\.json\)/);
  assert.match(markdown, /\*\*DM-003\*\*.*\[json\]\(tasks\/DM-003\.json\)/);

  const reopened = run(root, "set", "Demo", "DM-001", "todo");
  assert.equal(reopened.code, 0, reopened.out);
  assert.equal(fs.existsSync(path.join(tasksDir, "DM-001.json")), true);
  assert.equal(fs.existsSync(path.join(tasksDir, "done", "DM-001.json")), false);
  assert.equal(run(root, "check").code, 0);
});

test("build moves a task whose status was changed by hand, and check reports it until then", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const filePath = path.join(root, "Demo", "tasks", "DM-004.json");
  const task = JSON.parse(fs.readFileSync(filePath, "utf8"));
  task.tracking.status = "done";
  fs.writeFileSync(filePath, JSON.stringify(task, null, 2) + "\n");
  const checked = run(root, "check");
  assert.equal(checked.code, 1);
  assert.match(checked.out, /DM-004\.json: a done task belongs in tasks\/done\/DM-004\.json/);
  assert.equal(run(root, "build").code, 0);
  assert.equal(fs.existsSync(filePath), false);
  assert.equal(fs.existsSync(path.join(root, "Demo", "tasks", "done", "DM-004.json")), true);
  assert.equal(run(root, "check").code, 0);
});

test("check reports a task present in both folders", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const tasksDir = path.join(root, "Demo", "tasks");
  fs.copyFileSync(path.join(tasksDir, "done", "DM-001.json"), path.join(tasksDir, "DM-001.json"));
  assert.equal(run(root, "build").code, 0);
  const checked = run(root, "check");
  assert.equal(checked.code, 1);
  assert.match(checked.out, /duplicate task_id DM-001/);
  const set = run(root, "set", "Demo", "DM-001", "done");
  assert.notEqual(set.code, 0);
  assert.match(set.out, /DM-001 is in both Demo\/tasks and Demo\/tasks\/done/);
});

test("build leaves a file whose name does not match its task_id where it is", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const tasksDir = path.join(root, "Demo", "tasks");
  const misnamed = path.join(tasksDir, "done", "OTHER.json");
  fs.renameSync(path.join(tasksDir, "done", "DM-001.json"), misnamed);
  const task = JSON.parse(fs.readFileSync(misnamed, "utf8"));
  task.tracking.status = "todo";
  task.tracking.timestamps.completed_at = null;
  task.tracking.done_date = null;
  task.tracking.done_commit = null;
  task.tracking.git.completion_commit = null;
  fs.writeFileSync(misnamed, JSON.stringify(task, null, 2) + "\n");
  assert.equal(run(root, "build").code, 0);
  assert.equal(fs.existsSync(misnamed), true);
  assert.equal(fs.existsSync(path.join(tasksDir, "DM-001.json")), false);
  assert.match(run(root, "check").out, /file name must be <task_id>\.json/);
});

test("import --force replaces a task in the other folder", () => {
  const root = makeRoot();
  run(root, "import", "Demo", writeRows(root, SAMPLE_ROWS));
  const reopened = [{ ...SAMPLE_ROWS[0], status: "todo", done_date: null, done_commit: null }];
  assert.equal(run(root, "import", "Demo", writeRows(root, reopened), "--force").code, 0);
  const tasksDir = path.join(root, "Demo", "tasks");
  assert.equal(fs.existsSync(path.join(tasksDir, "DM-001.json")), true);
  assert.equal(fs.existsSync(path.join(tasksDir, "done", "DM-001.json")), false);
});

test("import refuses to overwrite without --force", () => {
  const root = makeRoot();
  const rowsPath = writeRows(root, SAMPLE_ROWS);
  assert.equal(run(root, "import", "Demo", rowsPath).code, 0);
  assert.notEqual(run(root, "import", "Demo", rowsPath).code, 0);
  assert.equal(run(root, "import", "Demo", rowsPath, "--force").code, 0);
});

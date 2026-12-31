#!/usr/bin/env node
// Validate the rows files written for a project's split and, with --apply, run `tasks.mjs split` on them top-down.
//
//   node tools/split-import.mjs <Project> [--apply] [--rows-dir <dir>] <task id>...
//
// Rows files: <rows dir>/<parent id>.rows.json, one per split parent (level 1 in <TASK>.rows.json, the children of
// row <TASK>-b in <TASK>-b.rows.json, and so on). The rows dir defaults to %TEMP%\claude\<project lowercase>-split.
// File paths in rows are relative to the project's repository_root (project.json).
// The root folder is the parent of this tools folder, or HANDOFFS_ROOT when set (used by the tests).

import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const TOOL_DIR = path.dirname(fileURLToPath(import.meta.url));
const ROOT = process.env.HANDOFFS_ROOT ? path.resolve(process.env.HANDOFFS_ROOT) : path.dirname(TOOL_DIR);
const TASKS_TOOL = path.join(TOOL_DIR, "tasks.mjs");
// Levels of subtasks allowed below an original task.
const MAX_DEPTH = 4;
// A file purpose matching this says the file is new, so it need not exist yet.
const CREATES_FILE = /creat|new file|add (a|the) file|added by [A-Z0-9]+-/i;
const REQUIRED_TEXT_FIELDS = ["title", "objective", "verify"];
const GLOB_CHARS = /[*?]/;
// Must match SOURCE_TYPES in tasks.mjs, whose check refuses any other source type after the split is applied.
const SOURCE_TYPES = ["user_request", "repository_issue", "specification", "technical_design", "other"];

function fail(message) {
  console.error(`error: ${message}`);
  process.exit(1);
}

function readJson(filePath) {
  return JSON.parse(fs.readFileSync(filePath, "utf8").replace(/^﻿/, ""));
}

function parseArguments(args) {
  const [projectId, ...rest] = args;
  if (!projectId) fail("usage: split-import.mjs <Project> [--apply] [--rows-dir <dir>] <task id>...");
  let apply = false;
  let rowsDir = null;
  const taskIds = [];
  for (let index = 0; index < rest.length; index += 1) {
    const argument = rest[index];
    if (argument === "--apply") apply = true;
    else if (argument === "--rows-dir") rowsDir = rest[++index];
    else taskIds.push(argument);
  }
  if (taskIds.length === 0) fail("name at least one task id");
  rowsDir ??= path.join(process.env.TEMP ?? os.tmpdir(), "claude", `${projectId.toLowerCase()}-split`);
  return { projectId, apply, rowsDir, taskIds };
}

// Task files of a project: open ones in tasks/, done ones in tasks/done/ (tasks.mjs keeps them there).
function taskFilePaths(projectId) {
  const tasksDir = path.join(ROOT, projectId, "tasks");
  if (!fs.existsSync(tasksDir)) fail(`no tasks folder in ${projectId}`);
  return [tasksDir, path.join(tasksDir, "done")]
    .filter((folder) => fs.existsSync(folder))
    .flatMap((folder) => fs.readdirSync(folder)
      .filter((name) => name.endsWith(".json") && name !== "index.json")
      .map((name) => path.join(folder, name)));
}

// Files an existing task says it creates count as present, so a later split may build on them.
function pathsCreatedByTasks(projectId, codeRoot) {
  const created = new Set();
  for (const taskPath of taskFilePaths(projectId)) {
    const task = readJson(taskPath);
    for (const file of task.context?.relevant_files ?? []) {
      if (!file.path || !CREATES_FILE.test(file.purpose ?? "")) continue;
      created.add(path.isAbsolute(file.path) ? file.path : path.join(codeRoot, file.path));
    }
  }
  return created;
}

// Walks the rows files below one task, depth first, collecting problems and the split order (a parent before its children).
class SplitChecker {
  constructor(rowsDir, codeRoot, knownIds, createdPaths) {
    this.rowsDir = rowsDir;
    this.codeRoot = codeRoot;
    this.knownIds = knownIds;
    this.problems = [];
    this.plan = [];
    this.createdPaths = createdPaths;
  }

  readRows(parentId) {
    const rowsPath = path.join(this.rowsDir, `${parentId}.rows.json`);
    if (!fs.existsSync(rowsPath)) return null;
    try {
      const rows = readJson(rowsPath);
      if (Array.isArray(rows) && rows.length > 0) return { rowsPath, rows };
      this.problems.push(`${rowsPath}: not a non-empty array`);
    } catch (error) {
      this.problems.push(`${rowsPath}: bad JSON (${error.message})`);
    }
    return null;
  }

  checkFiles(row, where) {
    if (!Array.isArray(row.files) || row.files.length === 0) {
      this.problems.push(`${where}: needs files`);
      return;
    }
    for (const file of row.files) {
      if (!file.path || !file.purpose) {
        this.problems.push(`${where}: file entry needs path and purpose`);
        continue;
      }
      const fullPath = path.isAbsolute(file.path) ? file.path : path.join(this.codeRoot, file.path);
      if (CREATES_FILE.test(file.purpose)) this.createdPaths.add(fullPath);
      // A glob such as data/vehicle_*.tres names a set of files: at least one must exist.
      const present = GLOB_CHARS.test(file.path)
        ? fs.globSync(file.path.replace(/\\/g, "/"), { cwd: this.codeRoot }).length > 0
        : fs.existsSync(fullPath);
      if (!present && !this.createdPaths.has(fullPath)) {
        this.problems.push(`${where}: file not found and not marked as new: ${file.path}`);
      }
    }
  }

  checkRow(row, parentId, where) {
    if (!row.id?.startsWith(`${parentId}-`)) this.problems.push(`${where}: id must start with ${parentId}-`);
    if (this.knownIds.has(row.id)) this.problems.push(`${where}: id already used`);
    for (const key of REQUIRED_TEXT_FIELDS) if (!row[key]) this.problems.push(`${where}: missing ${key}`);
    if (!Array.isArray(row.ac) || row.ac.length === 0) this.problems.push(`${where}: needs ac`);
    (row.ac ?? []).forEach((item, index) => {
      if (!item.description || !item.verification_method) {
        this.problems.push(`${where}: ac[${index}] needs description and verification_method`);
      }
    });
    for (const id of row.depends_on ?? []) {
      if (!this.knownIds.has(id)) this.problems.push(`${where}: depends_on ${id} is neither a task nor an earlier row`);
    }
    if (row.order !== undefined || row.status !== undefined) this.problems.push(`${where}: must not set order or status`);
    if (row.source_type !== undefined && !SOURCE_TYPES.includes(row.source_type)) {
      this.problems.push(`${where}: bad source_type ${row.source_type} (one of ${SOURCE_TYPES.join(", ")})`);
    }
    this.checkFiles(row, where);
  }

  // Returns the number of subtasks at and below parentId.
  walk(parentId, depth) {
    const found = this.readRows(parentId);
    if (!found) return 0;
    if (depth > MAX_DEPTH) {
      this.problems.push(`${parentId}: level ${depth} is deeper than ${MAX_DEPTH}`);
      return 0;
    }
    this.plan.push([parentId, found.rowsPath]);
    found.rows.forEach((row, index) => {
      this.checkRow(row, parentId, `${parentId}.rows.json[${index}] ${row.id ?? "?"}`);
      this.knownIds.add(row.id);
    });
    let count = found.rows.length;
    for (const row of found.rows) count += this.walk(row.id, depth + 1);
    return count;
  }
}

// Every row id and depends_on entry in the rows files below one task (no validation; walk() does that).
function collectRows(rowsDir, taskId) {
  const ids = new Set();
  const needs = new Set();
  const pending = [taskId];
  while (pending.length > 0) {
    const rowsPath = path.join(rowsDir, `${pending.pop()}.rows.json`);
    if (!fs.existsSync(rowsPath)) continue;
    let rows;
    try {
      rows = readJson(rowsPath);
    } catch {
      continue;
    }
    for (const row of Array.isArray(rows) ? rows : []) {
      if (!row.id) continue;
      ids.add(row.id);
      for (const id of row.depends_on ?? []) needs.add(id);
      pending.push(row.id);
    }
  }
  return { ids, needs };
}

// Import order: a task whose rows wait for another listed task's rows comes after it; otherwise the given order.
function importOrder(rowsDir, taskIds) {
  const rowsByTask = new Map(taskIds.map((taskId) => [taskId, collectRows(rowsDir, taskId)]));
  const ordered = [];
  const placed = new Set();
  while (ordered.length < taskIds.length) {
    const next = taskIds.find((taskId) => {
      if (placed.has(taskId)) return false;
      const { needs } = rowsByTask.get(taskId);
      return taskIds.every((other) => other === taskId || placed.has(other) || ![...rowsByTask.get(other).ids].some((id) => needs.has(id)));
    });
    // A cycle between tasks: keep the given order and let walk() report the dependency that cannot be met.
    const chosen = next ?? taskIds.find((taskId) => !placed.has(taskId));
    ordered.push(chosen);
    placed.add(chosen);
  }
  return ordered;
}

// The splits before a failed one stay written (each is its own task-file change), so a failure names them and the
// commands that finish the rest by hand: rerunning --apply would refuse the rows already imported as used ids.
function applyPlan(projectId, plan) {
  for (const [index, [parentId, rowsPath]] of plan.entries()) {
    const result = spawnSync(process.execPath, [TASKS_TOOL, "split", projectId, parentId, rowsPath, "--no-root"], {
      encoding: "utf8",
    });
    if (result.status === 0) continue;
    const applied = plan.slice(0, index).map(([appliedParent]) => appliedParent);
    const remaining = plan.slice(index).map(([restParent, restRows]) => `  node tools/tasks.mjs split ${projectId} ${restParent} "${restRows}" --no-root`);
    fail(
      `split ${parentId} failed:\n${result.stdout}${result.stderr}\n` +
        `applied before it (${applied.length}): ${applied.join(", ") || "none"}\n` +
        `after fixing it, run the rest:\n${remaining.join("\n")}\n  node tools/tasks.mjs build ${projectId}`,
    );
  }
  console.log(`applied ${plan.length} split(s)`);
}

function main() {
  const { projectId, apply, rowsDir, taskIds } = parseArguments(process.argv.slice(2));
  const projectPath = path.join(ROOT, projectId, "project.json");
  if (!fs.existsSync(projectPath)) fail(`no project.json in ${projectId}`);
  const codeRoot = readJson(projectPath).repository_root;
  const knownIds = new Set(taskFilePaths(projectId).map((taskPath) => path.basename(taskPath, ".json")));
  for (const taskId of taskIds) if (!knownIds.has(taskId)) fail(`no task ${taskId} in ${projectId}`);

  const checker = new SplitChecker(rowsDir, codeRoot, knownIds, pathsCreatedByTasks(projectId, codeRoot));
  const summary = importOrder(rowsDir, taskIds).map((taskId) => {
    const total = checker.walk(taskId, 1);
    return `${taskId}: ${total === 0 ? "whole" : `${total} subtasks`}`;
  });
  console.log(summary.join("\n"));
  if (checker.problems.length > 0) fail(`${checker.problems.length} problem(s):\n${checker.problems.join("\n")}`);
  if (apply) applyPlan(projectId, checker.plan);
}

main();

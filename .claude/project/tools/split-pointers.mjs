#!/usr/bin/env node
// Append code pointers (guidance lines and relevant files) to tasks kept whole by a split.
//
//   node tools/split-pointers.mjs <Project> <pointers.json>
//
// pointers.json: { "<task id>": { "guidance": ["..."], "files": [{ "path": "...", "purpose": "..." }] } }
// Lines and files the task already has are skipped, so a rerun changes nothing.
// The root folder is the parent of this tools folder, or HANDOFFS_ROOT when set (used by the tests).

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const TOOL_DIR = path.dirname(fileURLToPath(import.meta.url));
const ROOT = process.env.HANDOFFS_ROOT ? path.resolve(process.env.HANDOFFS_ROOT) : path.dirname(TOOL_DIR);

function fail(message) {
  console.error(`error: ${message}`);
  process.exit(1);
}

function readJson(filePath) {
  return JSON.parse(fs.readFileSync(filePath, "utf8").replace(/^﻿/, ""));
}

function addPointers(task, extra) {
  const knownPaths = new Set(task.context.relevant_files.map((file) => file.path));
  const newFiles = (extra.files ?? []).filter((file) => !knownPaths.has(file.path));
  const newLines = (extra.guidance ?? []).filter((line) => !task.implementation.guidance.includes(line));
  task.context.relevant_files.push(...newFiles);
  task.implementation.guidance.push(...newLines);
  return { files: newFiles.length, guidance: newLines.length };
}

function main() {
  const [projectId, pointersPath] = process.argv.slice(2);
  if (!projectId || !pointersPath) fail("usage: split-pointers.mjs <Project> <pointers.json>");
  const tasksDir = path.join(ROOT, projectId, "tasks");
  // Open tasks are in tasks/, done ones in tasks/done/ (tasks.mjs keeps them there).
  const findTaskPath = (taskId) =>
    [path.join(tasksDir, `${taskId}.json`), path.join(tasksDir, "done", `${taskId}.json`)].find((candidate) => fs.existsSync(candidate));
  const pointers = readJson(pointersPath);
  const timestamp = new Date().toISOString().replace(/\.\d{3}Z$/, "Z");
  for (const taskId of Object.keys(pointers)) {
    if (!findTaskPath(taskId)) fail(`no task ${taskId} in ${projectId}`);
  }
  for (const [taskId, extra] of Object.entries(pointers)) {
    const taskPath = findTaskPath(taskId);
    const task = readJson(taskPath);
    const added = addPointers(task, extra);
    if (added.files + added.guidance === 0) continue;
    task.tracking.timestamps.updated_at = timestamp;
    fs.writeFileSync(taskPath, JSON.stringify(task, null, 2) + "\n", "utf8");
    console.log(`${taskId}: +${added.files} files, +${added.guidance} guidance`);
  }
}

main();

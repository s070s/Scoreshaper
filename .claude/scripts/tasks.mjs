#!/usr/bin/env node
// Task tracking for one project, kept in the project's own .agents/project/ folder. Node 24, no dependencies.
//
//   node tasks.mjs init [--title T] [--prefix P] [--git tracked|ignored|local]   set up .agents/project/ (never overwrites)
//   node tasks.mjs git-mode <tracked|ignored|local>     keep .agents/project/ in git, in .gitignore, or in .git/info/exclude
//   node tasks.mjs import <rows.json> [--force]         expand compact rows into full task files
//   node tasks.mjs build                                write TASKS.md and tasks/index.json; rewrites older task files as 2.3
//   node tasks.mjs add <task_id> --title T --objective O [--order N] [--depends-on id,id] [--files path=purpose]
//                                         [--criteria text] [--verify method] [--requirements "FR-001=text" | text]
//                                         [--nfr "NFR-001|category|target|method=text"] [--guidance text]
//                                         [--out-of-scope text] [--command "command # purpose"]
//                                         one new task from options (--files, --criteria, --requirements and the last four repeat)
//   node tasks.mjs edit <task_id> [--title T] [--objective O] [--order N] [--depends-on id,id | --no-depends-on]
//                                         [--files path=purpose] [--criteria text] [--verify method] [--requirements ...]
//                                         [--nfr ...] [--guidance text] [--out-of-scope text] [--command ...]
//                                         changes content fields, never the status; a list option replaces the whole list,
//                                         so repeat it for every entry that stays; without --verify new criteria keep
//                                         the method all the old ones share
//   node tasks.mjs drop <task_id> --reason text         status dropped: the task stays, covers nothing, blocks nothing
//   node tasks.mjs split <task_id> <rows.json>          import subtasks just below the parent; the parent depends on all of them
//   node tasks.mjs next                                 the resume task: id, title, objective, file
//   node tasks.mjs show <task_id> [--full]              title, status, dependencies, files, criteria, commands, stored notes and limits;
//                                         --full adds the fixed texts of the template (rules, checks, retry limit, report format)
//   node tasks.mjs set <task_id> <status> [--commit sha] [--base sha] [--branch name]
//                                         [--error text] [--note text] [--date YYYY-MM-DD]
//                                         [--result AC-001=pass:evidence ...] [--force] [--retry]
//                                         blocked_owner also needs --reason, --action and --resume (unless the file has them);
//                                         done needs a passing result for every criterion; doing and done need done dependencies;
//                                         doing from another status is refused once attempt_count reaches the template's retry limit (--retry)
//   node tasks.mjs check                                validate everything; exit 1 on any problem
//   node tasks.mjs coverage                             every live REQUIREMENTS.md ID is named by a task, or by a planned or later
//                                         batch of TASK-PLAN.md; exit 1 if not
//   node tasks.mjs requirements                         validate REQUIREMENTS.md itself (IDs, targets, guards, methods, sources)
//   node tasks.mjs template                             write task-template.json from the commented template
//   node tasks.mjs adopt <handoffs project folder> [--git mode] [--force]   copy a handoffs project in (source kept)
//
// Every command takes --root <dir>; without it the project root is the git top-level of the current folder.
// The task template is project/task-template.jsonc next to this script's scripts folder.

import crypto from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const SCRIPT_DIR = path.dirname(fileURLToPath(import.meta.url));
const TEMPLATE_JSONC = path.join(SCRIPT_DIR, "..", "project", "task-template.jsonc");

const PROJECT_SUBDIR = path.join(".agents", "project");
const CONFIG_SCHEMA = "2.1";
const TASK_SCHEMA = "2.3";
const SCHEMA_2_2 = "2.2";
const PREVIOUS_TASK_SCHEMA = "2.1";
const LEGACY_TASK_SCHEMA = "2.0";
// `set` moves a task between these; "dropped" is reached only through `drop`.
const STATUSES = ["todo", "doing", "blocked", "blocked_owner", "done"];
const DROPPED_STATUS = "dropped";
const ALL_STATUSES = [...STATUSES, DROPPED_STATUS];
// "not_recorded" marks a task that was done before schema 2.2: its criteria never had a result, and none is invented.
const RESULT_STATUSES = ["pass", "fail", "not_recorded"];
const RESULT_OPTION = /^(AC-\d+)=(pass|fail):(.+)$/s;
const LIST_SEPARATOR = /\s*,\s*/;
// Orders of split subtasks: the parent's order minus a small step each, so they sort just below it.
// Subtasks are spread between the highest order below the parent and the parent; a step smaller than this is no room.
const MIN_SPLIT_ORDER_STEP = 0.001;
const ADD_ORDER_STEP = 10;
const DEFAULT_VERIFICATION_METHOD = "source_inspection";
const SOURCE_TYPES = ["user_request", "repository_issue", "specification", "technical_design", "other"];
const STATUS_MARKS = { todo: "[ ]", doing: "[~]", blocked: "[!]", blocked_owner: "[owner]", done: "[x]", dropped: "[-]" };
const GIT_MODES = ["tracked", "ignored", "local"];
// Windows-safe file names: letters, digits, dot, dash, underscore; no reserved device names.
const SAFE_ID = /^[A-Za-z0-9][A-Za-z0-9._-]*[A-Za-z0-9]$/;
const RESERVED_NAMES = /^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\..*)?$/i;
const SAFE_PREFIX = /^[A-Za-z][A-Za-z0-9]*$/;
const MAX_PREFIX_LENGTH = 6;
const DATE_OR_TIMESTAMP = /^\d{4}-\d{2}-\d{2}(T\d{2}:\d{2}:\d{2}Z)?$/;
// The resume label of a project with no task file yet (after init, before import); session start prints it.
const NO_TASKS_LABEL = "no tasks";
const ALL_DONE_LABEL = "all done";
// The resume label when tasks are open but each waits for an id without a task file or, in a circle, for another one.
const BROKEN_DEPENDENCY_LABEL = "waiting on an unknown or circular dependency, run check";
const GENERATED_NOTE = "Generated by `tasks.mjs build`. Do not edit by hand: change the task files or use `tasks.mjs set`.";
const MEMORY_INDEX_TEXT = "# Project memory\n\nOne line per memory file: `- [Title](file.md) - what it holds`.\n";
// The marker line lets git-mode find and remove only the ignore line it wrote itself.
const IGNORE_MARKER = "# Added by tasks.mjs git-mode: keeps .agents/project/ out of git";
// Used when the file's last line had no newline: removal then also takes back the newline the block added to it.
const IGNORE_MARKER_JOINED = `${IGNORE_MARKER} (after a last line without a newline)`;
const IGNORE_PATTERN = ".agents/project/";
// What adopt copies from a handoffs project folder into .agents/project/archive/handoffs/<folder name>/.
const ADOPT_ARCHIVE_ITEMS = ["project.json", "HANDOFF.md", "SPEC.md", "docs", "archive"];
const GIT_TIMEOUT_MS = 15000;
// Content fields of a task that may hold any keys (compareShape does not compare their keys with the template).
const FREE_FORM_KEYS = new Set(["context.runtime_versions"]);
const VALUE_OPTIONS = new Set([
  "root", "title", "prefix", "git", "base", "branch", "commit", "error", "note", "date", "reason", "action", "resume",
  "objective", "order", "depends-on", "verify", "files", "criteria", "requirements", "result",
  "nfr", "guidance", "out-of-scope", "command",
]);
// Options that may be given more than once; their values are collected into a list.
const REPEATABLE_OPTIONS = new Set(["files", "criteria", "requirements", "result", "nfr", "guidance", "out-of-scope", "command"]);
const FLAG_OPTIONS = new Set(["force", "retry", "no-depends-on", "full"]);
const CONTENT_OPTIONS = [
  "title", "objective", "order", "depends-on", "no-depends-on", "files", "criteria", "verify", "requirements",
  "nfr", "guidance", "out-of-scope", "command",
];
// The options each command reads, besides --root. Another one is refused: its value would be lost without a word.
const COMMAND_OPTIONS = {
  init: ["title", "prefix", "git"],
  import: ["force"],
  add: CONTENT_OPTIONS,
  edit: CONTENT_OPTIONS,
  drop: ["reason"],
  show: ["full"],
  set: ["base", "branch", "commit", "date", "error", "note", "reason", "action", "resume", "result", "force", "retry"],
  adopt: ["title", "prefix", "git", "force"],
};
const USAGE =
  "usage: tasks.mjs init | git-mode | import | build | add | edit | drop | split | next | show | set | check | coverage | requirements | template | adopt (see the header of tasks.mjs)";
// Commands that write under .agents/project/: they run one at a time per project (see withProjectLock).
const LOCKED_COMMANDS = new Set(["init", "git-mode", "import", "build", "add", "edit", "drop", "split", "set", "adopt"]);
// Commands that write one task file and then rebuild the lists: a broken task file stops them before the write.
const TASK_WRITING_COMMANDS = new Set(["add", "edit", "drop", "split", "set"]);
const LOCK_WAIT_MS = Number(process.env.TASKS_LOCK_WAIT_MS) > 0 ? Number(process.env.TASKS_LOCK_WAIT_MS) : 10000;
const LOCK_STALE_MS = 60000; // a lock held longer than this, or by a dead process, is taken over
const LOCK_POLL_MS = 50;
const LOCK_OWNER_FILE = "owner.json";
// Every key a row (import, split) may hold; the "Row fields" list of skill project-tasks plus parent_id, which split sets. A key
// outside it is refused, because rowToTask would drop it without a word.
const KNOWN_ROW_FIELDS = new Set([
  "id", "title", "objective", "order", "status", "depends_on", "owner_required", "human", "blocked_by", "resume_note",
  "base_commit", "branch", "created_at", "completed_at", "done_date", "done_commit", "parent_id",
  "fr", "br", "nfr", "ac", "done_when", "verify",
  "files", "components", "commands", "guidance", "in_scope", "out_of_scope", "technical", "additional", "background",
  "stack", "target_frameworks", "sdk_version", "runtime_versions", "target_projects", "source_type", "source_ref",
  "allow_new_dependencies", "allowed_packages", "forbidden_packages", "restricted_paths", "allow_deletion",
]);
// Likely slips of a model writing rows, with the key they mean.
const ROW_FIELD_HINTS = {
  dependencies: "depends_on", dependency: "depends_on", depends: "depends_on", dependson: "depends_on",
  acceptance_criteria: "ac", criteria: "ac", description: "objective", name: "title",
  requirements: "fr", functional: "fr", file: "files", command: "commands", priority: "order",
};
// Requirement IDs of REQUIREMENTS.md (skill project-requirements): functional, non-functional, business rule, edge case.
const REQUIREMENTS_FILE = "REQUIREMENTS.md";
const NO_REQUIREMENT_ROWS = `${REQUIREMENTS_FILE}: no requirement rows found`;
const REQUIREMENT_ID = /^(FR|NFR|BR|EC)-\d+$/;
// The mark of a task-local requirement ID (FR-L001): a plain-text requirement of one task, not a REQUIREMENTS.md row.
const LOCAL_ID_MARK = "L";
const DROPPED_NOTE = /^\s*dropped:/i;
const REQUIREMENT_ID_IN_TEXT = /\b(?:FR|NFR|BR|EC)-\d+\b/g;
// What the `requirements` command checks (skill project-requirements): the verification methods it allows, and
// which table is which by its columns.
const VERIFICATION_METHODS = ["unit_test", "integration_test", "e2e_test", "benchmark", "security_scan", "source_inspection", "manual_verification"];
const WELL_FORMED_ID = /^(FR|NFR|BR|EC)-\d{3,}$/;
const DROPPED_CELL = /^dropped:/i;
const FUNCTIONAL_ID = /\bFR-\d+\b/g;
const HAS_DIGIT = /\d/;
// The batches of a large task list (skill project-task-list). The tasks of a written batch exist; a planned one is written
// when its turn comes; a later one belongs to a later release.
const PLAN_FILE = "TASK-PLAN.md";
const WRITTEN_BATCH = "written";
const PLANNED_BATCH = "planned";
const LATER_BATCH = "later";
const BATCH_STATES = [WRITTEN_BATCH, PLANNED_BATCH, LATER_BATCH];

// ---------- small helpers ----------

function fail(message) {
  console.error(`error: ${message}`);
  process.exit(1);
}

function nowIso() {
  return new Date().toISOString().replace(/\.\d{3}Z$/, "Z");
}

function readJson(filePath) {
  try {
    return JSON.parse(fs.readFileSync(filePath, "utf8").replace(/^﻿/, ""));
  } catch (error) {
    return fail(`${filePath}: ${error.message}`);
  }
}

function toJsonText(value) {
  return JSON.stringify(value, null, 2) + "\n";
}

// Line endings do not count when generated text is compared with the file on disk (core.autocrlf checks out CRLF).
function normalizeLineEndings(text) {
  return text.replace(/\r\n/g, "\n");
}

const RENAME_RETRY_CODES = new Set(["EPERM", "EACCES", "EBUSY"]);
const RENAME_ATTEMPTS = 10;
const RENAME_WAIT_MS = 50;

function sleepSync(milliseconds) {
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, milliseconds);
}

// Windows can refuse a rename for a moment while a scanner or reader holds the target, so retry before giving up.
function renameWithRetry(fromPath, toPath) {
  for (let attempt = 1; ; attempt += 1) {
    try {
      fs.renameSync(fromPath, toPath);
      return;
    } catch (error) {
      if (!RENAME_RETRY_CODES.has(error.code) || attempt >= RENAME_ATTEMPTS) throw error;
      sleepSync(RENAME_WAIT_MS);
    }
  }
}

// Writes to a temp file in the same folder, then renames it over the target, so a crash never leaves a half-written file.
function writeText(filePath, text) {
  writeThroughTemp(filePath, normalizeLineEndings(text), "utf8");
}

function writeThroughTemp(filePath, text, encoding) {
  requireLockStillHeld();
  fs.mkdirSync(path.dirname(filePath), { recursive: true });
  const tempPath = `${filePath}.${process.pid}.tmp`;
  try {
    fs.writeFileSync(tempPath, text, encoding);
    renameWithRetry(tempPath, filePath);
  } finally {
    fs.rmSync(tempPath, { force: true });
  }
}

// ---------- one writer at a time ----------

// The lock is a folder in the temp folder named by a hash of the project root, so no file lands in the repo.
function lockDirFor(root) {
  const key = path.resolve(root).toLowerCase();
  const hash = crypto.createHash("sha1").update(key).digest("hex").slice(0, 16);
  return path.join(os.tmpdir(), `agents-tasks-lock-${hash}`);
}

function isProcessAlive(pid) {
  try {
    process.kill(pid, 0);
    return true;
  } catch (error) {
    return error.code === "EPERM";
  }
}

function readLockOwner(lockDir) {
  try {
    const owner = JSON.parse(fs.readFileSync(path.join(lockDir, LOCK_OWNER_FILE), "utf8"));
    return Number.isInteger(owner.pid) ? owner : null;
  } catch {
    return null;
  }
}

// Stale: the owner process is dead or the lock is old (the pid may have been reused). Without a readable owner file the
// folder's own age counts.
function lockIsStale(lockDir) {
  const owner = readLockOwner(lockDir);
  const startedAt = owner ? Date.parse(owner.startedAt) : fs.statSync(lockDir, { throwIfNoEntry: false })?.mtimeMs ?? Date.now();
  const isOld = !(Date.now() - startedAt < LOCK_STALE_MS);
  return owner ? isOld || !isProcessAlive(owner.pid) : isOld;
}

// Takeovers are serialized by a second folder (the guard), and the verdict is checked under it, so two waiting runs
// never remove a lock that the other one has just taken over.
function removeStaleLock(lockDir) {
  const guard = `${lockDir}.takeover`;
  const guardAge = Date.now() - (fs.statSync(guard, { throwIfNoEntry: false })?.mtimeMs ?? Date.now());
  if (guardAge > LOCK_STALE_MS) fs.rmSync(guard, { recursive: true, force: true });
  try {
    fs.mkdirSync(guard);
  } catch {
    return; // another run is taking over
  }
  try {
    if (lockIsStale(lockDir)) removeLockFolder(lockDir); // refused: the wait loop tries again
  } catch {
    // Windows can refuse even the look at a folder that is being removed: the wait loop tries again
  } finally {
    fs.rmSync(guard, { recursive: true, force: true });
  }
}

const LOCK_BUSY_CODES = new Set(["EEXIST", "EPERM", "EACCES", "EBUSY"]);

// Windows can refuse this for a moment while a scanner or the indexer holds the folder; returns the last error, or null
// when the folder is gone. The owner file can be deleted by then: it is written again, because a lock without an owner
// blocks every run until it is old. Never over a file that is there: another run may have made the folder anew.
function removeLockFolder(lockDir) {
  const owner = readLockOwner(lockDir);
  try {
    fs.rmSync(lockDir, { recursive: true, force: true, maxRetries: RENAME_ATTEMPTS, retryDelay: RENAME_WAIT_MS });
    return null;
  } catch (error) {
    if (!fs.existsSync(lockDir)) return null;
    try {
      if (owner) fs.writeFileSync(path.join(lockDir, LOCK_OWNER_FILE), JSON.stringify(owner), { flag: "wx" });
    } catch {
      // still there, or refused too: then the age of the folder counts
    }
    return error;
  }
}

// The lock folder of this run while it holds one.
let heldLockDir = null;

// A run held longer than the stale age can lose its lock to another one: writing then would drop that run's change.
function requireLockStillHeld() {
  if (heldLockDir && readLockOwner(heldLockDir)?.pid !== process.pid) fail("the lock was taken over, nothing written; run again");
}

// { lockDir } once this run holds the lock, or { busyMessage } when it was not free in time. A refused write of the owner
// file is tried again in the folder this run made, which goes away with it: without an owner it would block everyone.
function acquireProjectLock(root) {
  const lockDir = lockDirFor(root);
  const deadline = Date.now() + LOCK_WAIT_MS;
  let isMade = false;
  for (;;) {
    try {
      if (!isMade) fs.mkdirSync(lockDir);
      isMade = true;
      fs.writeFileSync(path.join(lockDir, LOCK_OWNER_FILE), JSON.stringify({ pid: process.pid, startedAt: new Date().toISOString() }));
      return { lockDir };
    } catch (error) {
      const isBusy = LOCK_BUSY_CODES.has(error.code);
      const isLate = Date.now() >= deadline;
      if (isMade && (!isBusy || isLate)) removeLockFolder(lockDir);
      if (!isMade && (error.code === "ENOENT" || error.code === "ENOTDIR")) {
        return { busyMessage: `the project lock ${lockDir} could not be made (${error.code}): the temp folder does not exist` };
      }
      if (!isBusy) throw error;
      if (error.code === "EEXIST") removeStaleLock(lockDir);
      if (isLate) {
        const reason = error.code === "EEXIST" ? `another tasks.mjs run holds the project lock (${lockDir})` : `the project lock ${lockDir} could not be made (${error.code})`;
        return { busyMessage: `${reason}; run again in a moment` };
      }
      sleepSync(LOCK_POLL_MS);
    }
  }
}

// Runs body with the project's lock held; when it stays taken, the result is that of whenBusy(message). `fail` ends the
// process, so the lock is also released on exit.
function withProjectLock(root, body, whenBusy = fail) {
  const { lockDir, busyMessage } = acquireProjectLock(root);
  if (!lockDir) return whenBusy(busyMessage);
  heldLockDir = lockDir;
  let released = false;
  const release = () => {
    if (released) return;
    released = true;
    heldLockDir = null;
    // Another run took the lock over: it is that run's now.
    const owner = readLockOwner(lockDir);
    if (owner && owner.pid !== process.pid) return;
    const error = removeLockFolder(lockDir);
    if (!error) return;
    // The work is done and this process ends: the next run takes the lock of a dead owner over.
    const takeover = readLockOwner(lockDir) ? "the next run takes it over" : "it is taken over after a minute";
    console.error(`warning: lock folder ${lockDir} not removed (${error.code ?? error.message}); ${takeover}`);
  };
  process.on("exit", release);
  try {
    return body();
  } finally {
    release();
  }
}

// Writes the file only when it does not exist yet; records what it created.
function writeIfMissing(filePath, text, created) {
  if (fs.existsSync(filePath)) return;
  writeText(filePath, text);
  created.push(filePath);
}

function clone(value) {
  return structuredClone(value);
}

function asList(value) {
  if (value === undefined || value === null) return [];
  return Array.isArray(value) ? value : [value];
}

// The entries of a list in a task file that are objects: check names any other one, and show leaves it out.
function objectsOf(value) {
  return asList(value).filter(isPlainObject);
}

// Code-point order, so the generated files are the same bytes on every PC whatever its locale.
function compareText(left, right) {
  if (left < right) return -1;
  if (left > right) return 1;
  return 0;
}

function byOrder(left, right) {
  const orderDifference = left.tracking.execution_order - right.tracking.execution_order;
  if (orderDifference !== 0) return orderDifference;
  return compareText(left.task_id, right.task_id);
}

function numberedIds(prefix, count) {
  return Array.from({ length: count }, (_, index) => `${prefix}-${String(index + 1).padStart(3, "0")}`);
}

// IDs for requirements a row gives as plain text: task-local (FR-L001), so `coverage` never takes them for the
// project's REQUIREMENTS.md IDs (FR-001).
function localIds(prefix, count) {
  return Array.from({ length: count }, (_, index) => `${prefix}-${LOCAL_ID_MARK}${String(index + 1).padStart(3, "0")}`);
}

function isSafeId(id) {
  // tasks/index.json is the generated list, so no task may take that name.
  if (typeof id !== "string" || id.toLowerCase() === "index") return false;
  return SAFE_ID.test(id) && !RESERVED_NAMES.test(id);
}

// Repo-relative path for files inside the project root; others (a worktree's shared .git/info/exclude) stay absolute.
function shortPath(root, filePath) {
  const relative = path.relative(root, filePath);
  const outside = relative === ".." || relative.startsWith(`..${path.sep}`) || path.isAbsolute(relative);
  if (outside) return filePath;
  return relative.split(path.sep).join("/");
}

function runGit(cwd, args) {
  const result = spawnSync("git", args, { cwd, encoding: "utf8", timeout: GIT_TIMEOUT_MS, windowsHide: true });
  if (result.status !== 0) return null;
  return result.stdout.trim();
}

// git's own words (LC_ALL=C) for a folder that is in no work tree.
const OUTSIDE_WORK_TREE = /not a git repository|must be run in a work tree/;

// For the calls that look for the repository: null only when there is none (or no git). A repository git refuses or a git
// that does not answer ends the run, so it is not taken for a folder without one.
function findInRepository(cwd, args) {
  const env = { ...process.env, LC_ALL: "C" };
  const result = spawnSync("git", args, { cwd, encoding: "utf8", timeout: GIT_TIMEOUT_MS, windowsHide: true, env });
  if (result.status === 0) return result.stdout.trim();
  if (result.error?.code === "ENOENT" || OUTSIDE_WORK_TREE.test(result.stderr ?? "")) return null;
  // rev-parse --verify --quiet: the name is no commit, which the caller reports.
  if (result.status === 1) return null;
  const reason = result.error?.code ?? String(result.stderr).trim().split("\n")[0];
  return fail(`git failed in ${cwd}: ${reason}`);
}

// The texts schema 2.3 keeps only in the template: task files carry none of them (nothing reads them from a task).
// The other paths hold the rule and check lists that every task used to copy; "execution" and "output" are whole blocks.
const FIXED_TEXT_PATHS = [
  ["constraints", "repository_rules"],
  ["implementation", "rules"],
  ["validation", "checks"],
  ["validation", "existing_test_failures"],
  ["validation", "unavailable_checks"],
  ["execution"],
  ["output"],
];

// The retry limit comes from the template, since a task file holds no execution block.
function retryLimit() {
  const maxAttempts = loadFullTemplate().execution?.failure_handling?.retry_policy?.max_attempts;
  return Number.isInteger(maxAttempts) && maxAttempts >= 1 ? maxAttempts : null;
}

// A copy of the task without the fixed texts; a parent object without the key is left as it is.
function withoutFixedTexts(task) {
  const stripped = { ...task };
  for (const keys of FIXED_TEXT_PATHS) {
    const parentKey = keys.length === 2 ? keys[0] : null;
    if (parentKey === null) {
      delete stripped[keys[0]];
    } else if (isPlainObject(stripped[parentKey])) {
      stripped[parentKey] = { ...stripped[parentKey] };
      delete stripped[parentKey][keys[1]];
    }
  }
  return stripped;
}

// The task shape every task file has: the template without its fixed texts.
function loadTemplate() {
  return withoutFixedTexts(loadFullTemplate());
}

// The template file holds only whole-line // comments, so stripping those lines yields strict JSON.
let fullTemplateCache = null;

// Parsed once per run; callers that change a block work on a copy.
function loadFullTemplate() {
  if (fullTemplateCache !== null) return fullTemplateCache;
  if (!fs.existsSync(TEMPLATE_JSONC)) fail(`task template not found: ${TEMPLATE_JSONC}`);
  const text = fs.readFileSync(TEMPLATE_JSONC, "utf8");
  const strictText = text
    .split(/\r?\n/)
    .filter((line) => !/^\s*\/\//.test(line))
    .join("\n");
  fullTemplateCache = JSON.parse(strictText);
  return fullTemplateCache;
}

// ---------- project root and paths ----------

function resolveRoot(options) {
  if (options.root) {
    const root = path.resolve(options.root);
    if (!fs.existsSync(root)) fail(`--root ${root} does not exist`);
    return root;
  }
  // One call gives the top level and the common git dir (git 2.31 and later).
  const paths = findInRepository(process.cwd(), ["rev-parse", "--path-format=absolute", "--show-toplevel", "--git-common-dir"]);
  if (!paths) fail("not inside a git repository: pass --root <dir>");
  const [topLevel, commonDir] = paths.split("\n").map((line) => path.resolve(line.trim()));
  if (fs.existsSync(path.join(topLevel, PROJECT_SUBDIR))) return topLevel;
  // A linked worktree has no copy of an untracked or ignored project folder: use the main worktree's when it has one.
  if (!commonDir || path.basename(commonDir) !== ".git") return topLevel;
  const mainTop = path.dirname(commonDir);
  return fs.existsSync(path.join(mainTop, PROJECT_SUBDIR)) ? mainTop : topLevel;
}

function projectPaths(root) {
  const dir = path.join(root, PROJECT_SUBDIR);
  return {
    root,
    dir,
    config: path.join(dir, "config.json"),
    tasks: path.join(dir, "tasks"),
    index: path.join(dir, "tasks", "index.json"),
    tasksMarkdown: path.join(dir, "TASKS.md"),
    memoryIndex: path.join(dir, "memory", "MEMORY.md"),
    templateCopy: path.join(dir, "task-template.json"),
    archive: path.join(dir, "archive", "handoffs"),
  };
}

// ---------- config ----------

// Prefix from the folder name: its capitals ("TailorAgents" -> "TA"), else word initials, else its first letters.
function derivePrefix(folderName) {
  const capitals = folderName.replace(/[^A-Z0-9]/g, "");
  const initials = folderName
    .split(/[^A-Za-z0-9]+/)
    .filter(Boolean)
    .map((word) => word[0])
    .join("")
    .toUpperCase();
  const letters = folderName.replace(/[^A-Za-z0-9]/g, "").toUpperCase();
  const candidates = [capitals, initials, letters.slice(0, 3)].map((text) => text.slice(0, MAX_PREFIX_LENGTH));
  const prefix = candidates.find((text) => text.length >= 2 && SAFE_PREFIX.test(text));
  return prefix ?? "TASK";
}

function defaultConfig(root, options) {
  const folderName = path.basename(root);
  return {
    schema: CONFIG_SCHEMA,
    project_id: folderName,
    title: options.title ?? folderName,
    prefix: options.prefix ?? derivePrefix(folderName),
    git: options.git ?? "tracked",
    repository_root: ".",
    target_projects: ["."],
    stack: [],
    runtime_versions: {},
    background: "",
    technical: [],
    additional: [],
    allowed_packages: [],
    forbidden_packages: [],
    restricted_paths: [],
    validation_commands: [],
  };
}

function loadConfig(paths) {
  if (!fs.existsSync(paths.config)) fail(`no ${shortPath(paths.root, paths.config)}: run tasks.mjs init`);
  return readJson(paths.config);
}

// Every new task copies these three fields: a wrong shape in them would fail each row with a message about the row's
// task file. Accepts exactly what the copy accepts (a stack item may be a plain text, `required` may be missing).
function configShapeProblems(config) {
  const problems = [];
  asList(config.stack).map(toStackItem).forEach((item, index) => {
    if (!isStackItem(item)) problems.push(`config.json: stack[${index}] needs a name and a version text or null`);
  });
  const versions = config.runtime_versions ?? {};
  if (!isPlainObject(versions) || !Object.values(versions).every((version) => typeof version === "string")) {
    problems.push('config.json: runtime_versions must be an object of version texts, like {"node": "24.11.0"}; leave out a runtime with no pinned version');
  }
  asList(config.validation_commands).forEach((item, index) => {
    if (!isFilledText(item?.command) || !isFilledText(item?.purpose)) {
      problems.push(`config.json: validation_commands[${index}] must be {"command": "...", "purpose": "..."}, both non-empty texts: fill them in in .agents/project/config.json`);
    }
  });
  return problems;
}

// For the commands that make new tasks from config.json.
function loadConfigForNewTasks(paths) {
  const config = loadConfig(paths);
  failWithProblems(configShapeProblems(config), "in config.json; nothing was written");
  return config;
}

function isFilledText(value) {
  return typeof value === "string" && value.trim() !== "";
}

function isStackItem(item) {
  return typeof item?.name === "string" && (item.version === null || typeof item.version === "string");
}

function validateSetupOptions(options) {
  if (options.git !== undefined && !GIT_MODES.includes(options.git)) fail(`--git must be one of ${GIT_MODES.join(", ")}`);
  if (options.prefix !== undefined && !SAFE_PREFIX.test(options.prefix)) fail("--prefix must be letters and digits, starting with a letter");
  if (options.title !== undefined && options.title.trim() === "") fail("--title must not be empty");
}

// ---------- schema 2.0 -> 2.1 ----------

function toStackItem(value) {
  if (value && typeof value === "object") return { name: value.name, version: value.version ?? null };
  return { name: String(value), version: null };
}

function legacyRuntimeVersions(sdkVersion) {
  return sdkVersion ? { sdk: sdkVersion } : {};
}

// Schema 2.0 (the handoffs repo) named .NET fields; 2.1 names them for any stack. Every other key keeps its place.
function migrateContext(oldContext) {
  const context = {};
  for (const [key, value] of Object.entries(oldContext)) {
    if (key === "target_frameworks") context.stack = asList(value).map(toStackItem);
    else if (key === "sdk_version") context.runtime_versions = legacyRuntimeVersions(value);
    else context[key] = value;
  }
  return context;
}

// The result of a criterion that has none yet: null, or "not_recorded" for a task that was already done.
function emptyResult(isDone) {
  return isDone ? { status: "not_recorded", evidence: null } : null;
}

// Schema 2.2 added tracking.parent_id (set by `split`) and a result per acceptance criterion.
function migrateTo22(task) {
  const isDone = task.tracking?.status === "done";
  return {
    ...task,
    schema_version: SCHEMA_2_2,
    tracking: { ...task.tracking, parent_id: null },
    acceptance_criteria: asList(task.acceptance_criteria).map((criterion) => ({ ...criterion, result: emptyResult(isDone) })),
  };
}

// The fixed texts the template changed after schema 2.2 (2.3's "execution" and "output" texts, then the task rules'
// implementation rules and ambiguity policy); an untouched 2.2 file still carries these.
const TEXTS_OF_SCHEMA_2_2 = {
  reportAction: "Produce the required structured execution report with verification evidence.",
  outputFormat: "json",
  firstReportingRule: "Return valid JSON without additional Markdown formatting.",
  ambiguityPolicy:
    "Use explicit requirements and repository evidence. Do not invent requirements. Report unresolved material ambiguities that prevent correct implementation.",
  implementationRules: [
    "Inspect the existing implementation before modifying files.",
    "Prefer existing abstractions, components, and dependencies.",
    "Implement the smallest complete change satisfying all requirements.",
    "Follow existing error-handling, asynchronous programming, and dependency-injection conventions where applicable.",
    "Avoid speculative functionality and unsupported assumptions.",
    "Avoid unnecessary abstractions and complexity.",
    "Keep changes directly related to the task objective.",
  ],
};

// The template's fixed text at `keys`, with the schema 2.2 wording where the template changed it since.
function schema22Value(template, keys) {
  if (keys.join(".") === "implementation.rules") return structuredClone(TEXTS_OF_SCHEMA_2_2.implementationRules);
  const value = structuredClone(keys.reduce((child, key) => child?.[key], template));
  if (keys[0] === "execution") {
    const reportStep = value?.workflow?.find((step) => step.step === "report");
    if (reportStep) reportStep.action = TEXTS_OF_SCHEMA_2_2.reportAction;
    if (value?.failure_handling) value.failure_handling.ambiguity_policy = TEXTS_OF_SCHEMA_2_2.ambiguityPolicy;
  }
  if (keys[0] === "output") {
    value.format = TEXTS_OF_SCHEMA_2_2.outputFormat;
    if (Array.isArray(value.reporting_rules)) value.reporting_rules[0] = TEXTS_OF_SCHEMA_2_2.firstReportingRule;
  }
  return value;
}

// Writes one stderr line for each fixed text a migration dropped because it differed from the template.
function reportDroppedTexts(task) {
  for (const key of task.droppedFixedTexts ?? []) {
    process.stderr.write(`${task.task_id}: ${key} differed from the template and was dropped\n`);
  }
}

// Schema 2.3 dropped the fixed texts (rules, checks, execution, output): they live only in the template.
// A fixed text that differs from the template (and from its 2.2 wording) is dropped; the keys ride on the migrated task
// as the non-enumerable `droppedFixedTexts`, and the commands that write the file report them (reportDroppedTexts).
// 2.0 and 2.1 files also carry tracking.execution_history.max_attempts, which nothing reads any more.
function migrateTo23(task) {
  const template = loadFullTemplate();
  const droppedKeys = [];
  for (const keys of FIXED_TEXT_PATHS) {
    const taskValue = keys.reduce((child, key) => (isPlainObject(child) ? child[key] : undefined), task);
    if (taskValue === undefined) continue;
    const templateValue = keys.reduce((child, key) => child?.[key], template);
    const taskText = JSON.stringify(taskValue);
    if (taskText !== JSON.stringify(templateValue) && taskText !== JSON.stringify(schema22Value(template, keys))) droppedKeys.push(keys.join("."));
  }
  const migrated = { ...withoutFixedTexts(task), schema_version: TASK_SCHEMA };
  if (isPlainObject(task.tracking?.execution_history)) {
    const { max_attempts: _unused, ...history } = task.tracking.execution_history;
    migrated.tracking = { ...task.tracking, execution_history: history };
  }
  Object.defineProperty(migrated, "droppedFixedTexts", { value: droppedKeys, enumerable: false });
  return migrated;
}

// Reads 2.0, 2.1 and 2.2 files as 2.3; the file changes only when a command writes the task back (every task-writing
// command for its own task, `build` for all).
export function migrateTask(task) {
  let migrated = task;
  if (migrated?.schema_version === LEGACY_TASK_SCHEMA) {
    migrated = { ...migrated, schema_version: PREVIOUS_TASK_SCHEMA, context: migrateContext(migrated.context ?? {}) };
  }
  if (migrated?.schema_version === PREVIOUS_TASK_SCHEMA) migrated = migrateTo22(migrated);
  if (migrated?.schema_version === SCHEMA_2_2) migrated = migrateTo23(migrated);
  return migrated;
}

// Every task file that reads as a JSON object, and one "<label>/<name>: <message>" line for each that does not.
function readTaskEntries(tasksDir, label = "tasks") {
  const entries = [];
  const errors = [];
  if (!fs.existsSync(tasksDir)) return { entries, errors };
  const names = fs.readdirSync(tasksDir).filter((name) => name.endsWith(".json") && name !== "index.json").sort(compareText);
  for (const name of names) {
    try {
      const data = migrateTask(JSON.parse(fs.readFileSync(path.join(tasksDir, name), "utf8").replace(/^﻿/, "")));
      if (isPlainObject(data)) entries.push({ file: name, data });
      else errors.push(`${label}/${name}: ${NO_TASK_OBJECT}`);
    } catch (error) {
      errors.push(`${label}/${name}: ${error.message}`);
    }
  }
  return { entries, errors };
}

const NO_TASK_OBJECT = "not a JSON object";

// What is missing in a task that the lists and the resume point are built from, or null; `check` reports the rest.
function taskShapeProblem(task) {
  if (!isPlainObject(task)) return NO_TASK_OBJECT;
  if (task.task?.title === undefined) return "task.title is missing";
  if (!isPlainObject(task.tracking)) return "tracking is missing";
  if (typeof task.tracking.execution_order !== "number") return "tracking.execution_order must be a number";
  if (!Array.isArray(task.tracking.depends_on)) return "tracking.depends_on must be a list";
  if (!Array.isArray(task.acceptance_criteria) || !task.acceptance_criteria.every(isPlainObject)) return "acceptance_criteria must be a list of objects";
  return null;
}

// Every task file, or a stop naming all the broken ones at once: a list built without a file would be wrong.
function loadTaskEntries(tasksDir, label = "tasks") {
  const { entries, errors } = readTaskEntries(tasksDir, label);
  for (const { file, data } of entries) {
    const problem = taskShapeProblem(data);
    if (problem) errors.push(`${label}/${file}: ${problem}`);
  }
  if (errors.length > 0) fail(`${errors.length} task file(s) cannot be read (fix them, then run again):\n${errors.join("\n")}`);
  return entries;
}

// ---------- import: compact row -> full template task ----------

// A requirement is a plain text (numbered FR-L001, FR-L002, ... in the task) or {id, description},
// so a task can keep the IDs of the project's REQUIREMENTS.md.
function requirementItem(item, fallbackId) {
  if (item && typeof item === "object") return { id: item.id ?? fallbackId, description: item.description };
  return { id: fallbackId, description: item };
}

function buildRequirements(row) {
  const functionalItems = asList(row.fr);
  const functionalSource = functionalItems.length > 0 ? functionalItems : [row.objective];
  const functionalFallbackIds = localIds("FR", functionalSource.length);
  const functional = functionalSource.map((item, index) => requirementItem(item, functionalFallbackIds[index]));
  const nonFunctional = asList(row.nfr).map((item, index) => ({
    id: item.id ?? localIds("NFR", index + 1)[index],
    category: item.category,
    description: item.description,
    target: item.target ?? null,
    verification_method: item.verification_method,
  }));
  const businessRules = asList(row.br).map((item, index) => requirementItem(item, localIds("BR", index + 1)[index]));
  return {
    functionalIds: functional.map((item) => item.id),
    requirements: { functional, non_functional: nonFunctional, business_rules: businessRules },
  };
}

function buildAcceptance(row, functionalIds, isDone = row.status === "done") {
  const criteria = asList(row.ac);
  if (criteria.length === 0) {
    return [
      {
        id: "AC-001",
        requirement_ids: functionalIds,
        description: row.done_when ?? row.objective,
        verification_method: row.verify ?? DEFAULT_VERIFICATION_METHOD,
        result: emptyResult(isDone),
      },
    ];
  }
  return criteria.map((item, index) => ({
    id: numberedIds("AC", index + 1)[index],
    // An empty or missing list means the criterion covers every functional requirement.
    requirement_ids: asList(item.requirement_ids).length > 0 ? item.requirement_ids : functionalIds,
    description: item.description,
    verification_method: item.verification_method,
    result: emptyResult(isDone),
  }));
}

function mergeCommands(rowCommands, projectCommands) {
  const merged = [];
  const seen = new Set();
  for (const item of [...asList(rowCommands), ...asList(projectCommands)]) {
    if (seen.has(item.command)) continue;
    seen.add(item.command);
    merged.push({ command: item.command, purpose: item.purpose, required: item.required ?? true });
  }
  return merged;
}

// Rows may still use the 2.0 names target_frameworks and sdk_version.
function rowStack(row, config) {
  return asList(row.stack ?? row.target_frameworks ?? config.stack).map(toStackItem);
}

function rowRuntimeVersions(row, config) {
  if (row.runtime_versions) return row.runtime_versions;
  if (row.sdk_version) return legacyRuntimeVersions(row.sdk_version);
  return config.runtime_versions ?? {};
}

// The pattern alone lets 2026-02-30 through: Date.parse refuses such a day or makes another one of it.
function isExistingDate(text) {
  if (!DATE_OR_TIMESTAMP.test(text)) return false;
  const time = Date.parse(text);
  return !Number.isNaN(time) && new Date(time).toISOString().startsWith(text.slice(0, 10));
}

function normaliseDate(value) {
  if (!value) return null;
  return String(value);
}

function rowToTask(row, config, template, timestamp) {
  const task = clone(template);
  const isDone = row.status === "done";
  const ownerRequired = row.owner_required === true || row.status === "blocked_owner";
  const human = row.human ?? {};
  const completedAt = isDone ? normaliseDate(row.completed_at ?? row.done_date) : null;
  const doneCommit = isDone ? row.done_commit ?? null : null;

  task.task_id = row.id;

  const tracking = task.tracking;
  tracking.project_id = config.project_id;
  tracking.execution_order = row.order;
  tracking.status = row.status ?? "todo";
  tracking.owner_required = ownerRequired;
  tracking.depends_on = asList(row.depends_on);
  tracking.parent_id = row.parent_id ?? null;
  tracking.blocked_by = asList(row.blocked_by);
  tracking.human_intervention = {
    required: ownerRequired && !isDone,
    reason: human.reason ?? null,
    action_required: human.action_required ?? null,
    resume_condition: human.resume_condition ?? null,
  };
  tracking.execution_history.resume_note = row.resume_note ?? null;
  tracking.git = { base_commit: row.base_commit ?? null, completion_commit: doneCommit, branch: row.branch ?? null };
  tracking.timestamps = {
    created_at: row.created_at ?? timestamp,
    updated_at: timestamp,
    completed_at: completedAt,
  };
  tracking.done_date = completedAt ? completedAt.slice(0, 10) : null;
  tracking.done_commit = doneCommit;

  task.task.title = row.title;
  task.task.objective = row.objective;
  task.task.source = { type: row.source_type ?? "specification", reference: row.source_ref ?? null };

  task.context = {
    repository_root: config.repository_root ?? ".",
    target_projects: asList(row.target_projects ?? config.target_projects),
    stack: rowStack(row, config),
    runtime_versions: rowRuntimeVersions(row, config),
    background: row.background ?? config.background ?? "",
    relevant_files: asList(row.files).map((item) => ({ path: item.path, purpose: item.purpose })),
    existing_components: asList(row.components),
  };

  const { functionalIds, requirements } = buildRequirements(row);
  task.requirements = requirements;

  task.constraints.scope = { in_scope: asList(row.in_scope ?? row.objective), out_of_scope: asList(row.out_of_scope) };
  task.constraints.technical = [...asList(config.technical), ...asList(row.technical)];
  task.constraints.dependencies = {
    allow_new_dependencies: row.allow_new_dependencies ?? false,
    allowed_packages: asList(row.allowed_packages ?? config.allowed_packages),
    forbidden_packages: asList(row.forbidden_packages ?? config.forbidden_packages),
  };
  task.constraints.file_operations.allow_deletion = row.allow_deletion ?? false;
  task.constraints.file_operations.restricted_paths = [...asList(config.restricted_paths), ...asList(row.restricted_paths)];
  task.constraints.additional = [...asList(config.additional), ...asList(row.additional)];

  task.implementation.guidance = asList(row.guidance);
  task.acceptance_criteria = buildAcceptance(row, functionalIds);
  task.validation.commands = mergeCommands(row.commands, config.validation_commands);
  return task;
}

function isPlainObject(value) {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

// Row fields whose items are objects, and those whose items may also be plain texts.
const OBJECT_ITEM_FIELDS = ["nfr", "ac", "files", "commands"];
const TEXT_OR_OBJECT_ITEM_FIELDS = ["fr", "br"];
// The keys rowToTask reads of the objects inside a row ("Row fields" of skill project-tasks).
const KNOWN_ITEM_KEYS = {
  nfr: ["id", "category", "description", "target", "verification_method"],
  ac: ["description", "verification_method", "requirement_ids"],
  files: ["path", "purpose"],
  commands: ["command", "purpose", "required"],
  fr: ["id", "description"],
  br: ["id", "description"],
  stack: ["name", "version"],
  human: ["reason", "action_required", "resume_condition"],
};

function validateRowItems(row, index) {
  for (const field of OBJECT_ITEM_FIELDS) {
    if (!asList(row[field]).every(isPlainObject)) fail(`row ${index}: every ${field} item must be an object`);
  }
  for (const field of TEXT_OR_OBJECT_ITEM_FIELDS) {
    if (!asList(row[field]).every((item) => typeof item === "string" || isPlainObject(item))) {
      fail(`row ${index}: every ${field} item must be a text or an object`);
    }
  }
  if (!isPlainObject(row.human ?? {})) fail(`row ${index}: human must be an object`);
  for (const [field, known] of Object.entries(KNOWN_ITEM_KEYS)) {
    const unknown = asList(row[field]).filter(isPlainObject).flatMap(Object.keys).find((key) => !known.includes(key));
    if (unknown !== undefined) fail(`row ${index}: unknown key ${unknown} in ${field}; its keys are ${known.join(", ")}`);
  }
}

// A key rowToTask does not read would be dropped silently (a task that waits for nothing, criteria that vanish).
function validateRowKeys(row, index) {
  const unknown = Object.keys(row).find((key) => !KNOWN_ROW_FIELDS.has(key));
  if (unknown === undefined) return;
  const hint = Object.hasOwn(ROW_FIELD_HINTS, unknown) ? ` (did you mean ${ROW_FIELD_HINTS[unknown]}?)` : "";
  fail(`row ${index}: unknown field ${unknown}${hint}; the fields are listed under Row fields in skill project-tasks`);
}

function validateRows(rows) {
  if (!Array.isArray(rows)) fail("the rows file must hold a JSON array");
  const seenIds = new Set();
  rows.forEach((row, index) => {
    if (!isPlainObject(row)) fail(`row ${index} must be an object`);
    validateRowKeys(row, index);
    if (!row.id || !row.title || !row.objective) fail(`row ${index} needs id, title and objective`);
    if (!isSafeId(row.id)) fail(`row ${index}: id "${row.id}" is not a safe file name`);
    // Windows file names ignore case, so ids that differ only in case are the same id.
    if (seenIds.has(row.id.toLowerCase())) fail(`row ${index}: duplicate id ${row.id}`);
    seenIds.add(row.id.toLowerCase());
    if (row.status !== undefined && !STATUSES.includes(row.status)) fail(`row ${index}: status must be one of ${STATUSES.join(", ")}`);
    if (row.order !== undefined && !Number.isFinite(row.order)) fail(`row ${index}: order must be a number`);
    validateRowItems(row, index);
  });
}

// Converts every row; the JSON round trip gives the exact data the file will hold, so check sees what check will see later.
function buildImportEntries(rows, config, template, firstOrder) {
  const timestamp = nowIso();
  return rows.map((row, index) => {
    if (row.order === undefined) row.order = firstOrder + index * ADD_ORDER_STEP;
    try {
      const task = rowToTask(row, config, template, timestamp);
      return { file: `${row.id}.json`, data: JSON.parse(toJsonText(task)) };
    } catch (error) {
      return fail(`row ${index}: ${error.message}`);
    }
  });
}

// Problems of the changed tasks themselves, and the dependency problems of these and of the tasks that depend on them: a
// new order of a changed task can make it "ordered later".
function changeProblems(template, config, changed, allEntries) {
  const problems = [];
  changed.forEach((entry) => checkTask(template, config, entry, problems));
  const changedIds = new Set(changed.map((entry) => entry.data.task_id));
  const scopeFiles = new Set(changed.map((entry) => entry.file));
  for (const entry of allEntries) {
    if (asList(entry.data.tracking?.depends_on).some((id) => changedIds.has(id))) scopeFiles.add(entry.file);
  }
  problems.push(...dependencyProblems(allEntries, scopeFiles));
  return problems;
}

// The problems the change adds: every problem of the new entries, and for a changed one (a task `split` or `edit`
// rewrites) and the tasks that depend on either only what the files on disk did not have already.
function importProblems(paths, config, template, entries, changedEntries = []) {
  const storedEntries = loadTaskEntries(paths.tasks);
  const allChanged = [...entries, ...changedEntries];
  const entryById = new Map([...storedEntries, ...allChanged].map((entry) => [entry.data.task_id, entry]));
  const problems = changeProblems(template, config, allChanged, [...entryById.values()]);
  if (problems.length === 0) return problems;
  // A stored task of the wrong shape excuses nothing: the lists could not be built from it after the write.
  const changedFiles = new Set(allChanged.map((entry) => entry.file));
  const storedChanged = storedEntries.filter((entry) => changedFiles.has(entry.file) && hasTemplateShape(template, entry.data));
  const storedProblems = new Set(changeProblems(template, config, storedChanged, storedEntries));
  const isOfNewEntry = (problem) =>
    entries.some((entry) => problem.startsWith(`tasks/${entry.file}`) || idsOfCycleProblem(problem).includes(entry.data.task_id));
  return problems.filter((problem) => isOfNewEntry(problem) || !storedProblems.has(problem));
}

function failWithProblems(problems, outcome) {
  if (problems.length === 0) return;
  problems.forEach((problem) => console.error(problem));
  fail(`${problems.length} problem(s) ${outcome}`);
}

// Whether `replacement` would erase what was recorded in the stored task since it was imported or adopted. An adopted task
// brings its own history along, so everything is compared with the replacement; edited content does not count.
function losesWork(stored, replacement, storedEntries) {
  const before = stored.tracking ?? {};
  const after = replacement.tracking;
  const history = before.execution_history ?? {};
  const nextHistory = after.execution_history ?? {};
  const nextResults = new Map(asList(replacement.acceptance_criteria).map((item) => [item.id, JSON.stringify(item.result)]));
  const isLostResult = (item) => ["pass", "fail"].includes(item?.result?.status) && nextResults.get(item.id) !== JSON.stringify(item.result);
  // set in the stored task, and another value or none in the replacement
  const isLost = (value, next) => Boolean(value) && value !== next;
  const isLostSubtask = ({ data }) =>
    data.tracking?.parent_id === stored.task_id &&
    asList(before.depends_on).includes(data.task_id) &&
    !asList(after.depends_on).includes(data.task_id);
  return (
    (before.status !== "todo" && before.status !== after.status) ||
    (history.attempt_count ?? 0) > (nextHistory.attempt_count ?? 0) ||
    ["last_error", "resume_note"].some((key) => isLost(history[key], nextHistory[key])) ||
    OWNER_DETAILS.some(({ field }) => isLost(before.human_intervention?.[field], after.human_intervention?.[field])) ||
    isLost(before.git?.completion_commit, after.git?.completion_commit) ||
    isLost(before.done_date, after.done_date) ||
    isLost(before.parent_id, after.parent_id) ||
    asList(stored.acceptance_criteria).some(isLostResult) ||
    storedEntries.some(isLostSubtask)
  );
}

// The stored tasks by file name in lower case: Windows file names ignore case.
function entriesByFile(storedEntries) {
  return new Map(storedEntries.map((entry) => [entry.file.toLowerCase(), entry]));
}

// Stops, with or without --force, when a new entry would take the place of a stored task that holds work.
function requireNoLostWork(storedEntries, newEntries) {
  const storedByFile = entriesByFile(storedEntries);
  const ids = newEntries.flatMap(({ data }) => {
    const stored = storedByFile.get(`${data.task_id}.json`.toLowerCase());
    return stored && losesWork(stored.data, data, storedEntries) ? [stored.data.task_id] : [];
  });
  if (ids.length > 0) fail(`${ids.join(", ")} hold(s) work that would be lost (status, results, attempts, notes, owner details, completion or subtasks): use edit to change a task, or leave its row out of the import; nothing was written`);
}

// Validates and converts every row, and checks every target, before writing anything: a bad row never leaves half an import.
function prepareRows(paths, config, template, rows, force, changedEntries = []) {
  validateRows(rows);
  rows.forEach((row) => requireSameCase(paths, row.id));
  const targets = rows.map((row) => path.join(paths.tasks, `${row.id}.json`));
  const storedEntries = loadTaskEntries(paths.tasks);
  const storedByFile = entriesByFile(storedEntries);
  const replaced = rows.map((row) => storedByFile.get(`${row.id}.json`.toLowerCase()));
  // A replaced task keeps its place when the row names none.
  rows.forEach((row, index) => (row.order ??= replaced[index]?.data.tracking?.execution_order));
  const entries = buildImportEntries(rows, config, template, nextOrder(storedEntries));
  requireNoLostWork(storedEntries, entries);
  const existing = replaced.find(Boolean);
  if (existing && !force) {
    fail(`${shortPath(paths.root, path.join(paths.tasks, existing.file))} exists: use edit to change a task (--force replaces your own fresh import)`);
  }
  failWithProblems(importProblems(paths, config, template, entries, changedEntries), "in the rows; nothing was imported");
  return { entries, targets };
}

function commandImport(paths, rowsPath, force) {
  const config = loadConfigForNewTasks(paths);
  const template = loadTemplate();
  const rows = readJson(path.resolve(rowsPath));
  const { entries, targets } = prepareRows(paths, config, template, rows, force);
  entries.forEach((entry, index) => writeText(targets[index], toJsonText(entry.data)));
  buildProject(paths, config);
  console.log(`imported ${rows.length} tasks`);
}

// ---------- dependencies ----------

function isClosedStatus(status) {
  return status === "done" || status === DROPPED_STATUS;
}

// Every path of depends_on that leads back to its start, each cycle once, as the ids along it.
function findCycles(entryById) {
  const cycles = [];
  const visiting = [];
  const finished = new Set();
  const visit = (id) => {
    visiting.push(id);
    for (const dependencyId of asList(entryById.get(id).data.tracking?.depends_on)) {
      if (dependencyId === id || !entryById.has(dependencyId) || finished.has(dependencyId)) continue;
      if (visiting.includes(dependencyId)) cycles.push([...visiting.slice(visiting.indexOf(dependencyId)), dependencyId]);
      else visit(dependencyId);
    }
    visiting.pop();
    finished.add(id);
  };
  for (const id of [...entryById.keys()].sort(compareText)) {
    if (!finished.has(id)) visit(id);
  }
  return cycles;
}

// The order means something only while both tasks are still open.
function isOrderedLater(dependency, tracking) {
  if (isClosedStatus(tracking.status) || isClosedStatus(dependency?.status)) return false;
  return dependency?.execution_order > tracking.execution_order;
}

function entryDependencyProblems(entry, entryById) {
  const problems = [];
  const where = `tasks/${entry.file}`;
  const tracking = entry.data.tracking ?? {};
  for (const id of asList(tracking.depends_on)) {
    if (id === entry.data.task_id) problems.push(`${where}: depends_on itself`);
    else if (!entryById.has(id)) problems.push(`${where}: depends_on unknown task ${id}`);
    else if (isOrderedLater(entryById.get(id).data.tracking, tracking)) problems.push(`${where}: depends_on ${id}, which is ordered later`);
  }
  if (tracking.parent_id && !entryById.has(tracking.parent_id)) problems.push(`${where}: parent_id unknown task ${tracking.parent_id}`);
  return problems;
}

const CYCLE_PREFIX = "dependency cycle: ";
const CYCLE_ARROW = " -> ";

function cycleProblem(cycle) {
  return `${CYCLE_PREFIX}${cycle.join(CYCLE_ARROW)}`;
}

// The ids along the cycle a problem line reports; none for any other problem.
function idsOfCycleProblem(problem) {
  return problem.startsWith(CYCLE_PREFIX) ? problem.slice(CYCLE_PREFIX.length).split(CYCLE_ARROW) : [];
}

// Unknown, self and later-ordered dependencies and cycles. scopeFiles (a Set of file names) limits the report to those
// tasks, so a command that changes some tasks never complains about the others.
function dependencyProblems(entries, scopeFiles = null) {
  const entryById = new Map(entries.map((entry) => [entry.data.task_id, entry]));
  const inScope = (entry) => scopeFiles === null || scopeFiles.has(entry.file);
  const problems = entries.filter(inScope).flatMap((entry) => entryDependencyProblems(entry, entryById));
  for (const cycle of findCycles(entryById)) {
    if (cycle.some((id) => inScope(entryById.get(id)))) problems.push(cycleProblem(cycle));
  }
  return problems;
}

// Dependencies that are neither done nor dropped (an unknown id counts as open).
function openDependencies(task, entries) {
  const statusById = new Map(entries.map((entry) => [entry.data.task_id, entry.data.tracking?.status]));
  return asList(task.tracking.depends_on).filter((id) => !isClosedStatus(statusById.get(id)));
}

// ---------- resume point ----------

function findResume(tasks, nextBatch = null) {
  const ordered = [...tasks].sort(byOrder);
  const statusById = new Map(ordered.map((task) => [task.task_id, task.tracking.status]));
  // A dropped dependency no longer blocks anything.
  const dependenciesDone = (task) => task.tracking.depends_on.every((id) => isClosedStatus(statusById.get(id)));
  // A doing task that still waits for an open dependency (forced, or a parent just split) is not the resume point.
  const doing = ordered.find((task) => task.tracking.status === "doing" && dependenciesDone(task));
  if (doing) return { task: doing, label: "in progress" };
  const workable = ordered.find(
    (task) => task.tracking.status === "todo" && !task.tracking.owner_required && dependenciesDone(task),
  );
  if (workable) return { task: workable, label: "next task" };
  const blocked = ordered.find((task) => task.tracking.status === "blocked" && !task.tracking.owner_required);
  if (blocked) return { task: blocked, label: "blocked" };
  const owner = ordered.find((task) => !isClosedStatus(task.tracking.status) && task.tracking.owner_required);
  if (owner) return { task: owner, label: "waiting on owner" };
  const open = ordered.find((task) => !isClosedStatus(task.tracking.status));
  if (open) return { task: open, label: BROKEN_DEPENDENCY_LABEL };
  if (nextBatch) return { task: null, label: batchLabel(nextBatch) };
  return { task: null, label: tasks.length === 0 ? NO_TASKS_LABEL : ALL_DONE_LABEL };
}

function batchLabel(batch) {
  return `write the next batch: ${`${batch.name} ${batch.goal}`.trim()}`;
}

// The sentence for a project without a task to resume.
function idleText(label) {
  if (label === NO_TASKS_LABEL) return "no tasks yet";
  return label === ALL_DONE_LABEL ? "all tasks are done" : label;
}

// ---------- TASK-PLAN.md: the batches of a large task list ----------

// The batch rows of TASK-PLAN.md with their line numbers; null when the project has no such file.
function readBatches(paths) {
  const planPath = path.join(paths.dir, PLAN_FILE);
  if (!fs.existsSync(planPath)) return null;
  const batches = [];
  let columns = null;
  fs.readFileSync(planPath, "utf8").split(/\r?\n/).forEach((rawLine, index) => {
    if (!rawLine.trim().startsWith("|")) columns = null;
    const cells = tableCellsOf(rawLine);
    if (!cells) return;
    const names = cells.map((cell) => cell.toLowerCase());
    if (names[0] === "batch" && names.includes("covers") && names.includes("state")) {
      columns = names;
      return;
    }
    if (!columns) return;
    const cellOf = (name) => cells[columns.indexOf(name)] ?? "";
    batches.push({
      line: index + 1,
      name: cells[0],
      goal: cellOf("goal"),
      ids: cellOf("covers").match(REQUIREMENT_ID_IN_TEXT) ?? [],
      state: cellOf("state").toLowerCase(),
    });
  });
  return batches;
}

function nextPlannedBatch(paths) {
  return (readBatches(paths) ?? []).find((batch) => batch.state === PLANNED_BATCH) ?? null;
}

function batchProblems(batches, requiredIds) {
  if (batches.length === 0) return [`${PLAN_FILE}: no batch table found (columns Batch, Release, Goal, Covers, Tasks, State)`];
  const problems = [];
  for (const batch of batches) {
    const label = `${PLAN_FILE}:${batch.line}: ${batch.name}`;
    if (!BATCH_STATES.includes(batch.state)) problems.push(`${label} has the state "${batch.state}", not one of ${BATCH_STATES.join(", ")}`);
    for (const id of batch.ids) {
      if (!requiredIds.has(id)) problems.push(`${label} covers ${id}, which ${REQUIREMENTS_FILE} does not list (or lists as dropped)`);
    }
  }
  return problems;
}

// ---------- build: TASKS.md and index.json ----------

function taskLine(task) {
  const tracking = task.tracking;
  const mark = STATUS_MARKS[tracking.status] ?? "[?]";
  const parts = [`- ${mark} **${task.task_id}** ${task.task.title}`];
  if (tracking.status === "done") {
    const doneBits = [tracking.done_date, tracking.done_commit].filter(Boolean).join(", ");
    if (doneBits) parts.push(`(${doneBits})`);
  } else if (tracking.status === DROPPED_STATUS) {
    parts.push("(dropped)");
  } else {
    if (tracking.status !== "todo") parts.push(`\`${tracking.status}\``);
    if (tracking.depends_on.length > 0) parts.push(`after ${tracking.depends_on.join(", ")}`);
    if (tracking.owner_required) parts.push("· owner");
  }
  parts.push(`[json](tasks/${task.task_id}.json)`);
  return parts.join(" ");
}

function renderTasksMarkdown(config, tasks, nextBatch) {
  const ordered = [...tasks].sort(byOrder);
  const resume = findResume(ordered, nextBatch);
  const openCount = ordered.filter((task) => !isClosedStatus(task.tracking.status)).length;
  const droppedCount = ordered.filter((task) => task.tracking.status === DROPPED_STATUS).length;
  const doneCount = ordered.length - openCount - droppedCount;
  const ownerCount = ordered.filter((task) => !isClosedStatus(task.tracking.status) && task.tracking.owner_required).length;
  // The dropped part appears only when a task is dropped, so TASKS.md of a project without one stays as it was.
  const droppedPart = droppedCount > 0 ? ` · Dropped: ${droppedCount}` : "";
  const droppedMark = droppedCount > 0 ? ", [-] dropped" : "";
  const lines = [
    `# ${config.title ?? config.project_id} - tasks`,
    "",
    GENERATED_NOTE,
    "",
    `Open: ${openCount} · Done: ${doneCount} · Waiting on owner: ${ownerCount}${droppedPart}`,
    "",
  ];
  if (resume.task) {
    lines.push(`**Resume (${resume.label}):** ${resume.task.task_id} ${resume.task.task.title} - [json](tasks/${resume.task.task_id}.json)`);
  } else {
    lines.push(`**Resume:** ${idleText(resume.label)}.`);
  }
  lines.push("", `Marks: [x] done, [ ] todo, [~] doing, [!] blocked, [owner] waiting on the owner${droppedMark}.`, "", "## Tasks in execution order", "");
  for (const task of ordered) {
    if (resume.task && task.task_id === resume.task.task_id) lines.push("", "### ▶ RESUME HERE", "");
    lines.push(taskLine(task));
  }
  if (!resume.task) lines.push("", `### ▶ RESUME HERE (${resume.label === ALL_DONE_LABEL ? ALL_DONE_LABEL : idleText(resume.label)})`);
  return lines.join("\n") + "\n";
}

function renderIndex(tasks, nextBatch) {
  const ordered = [...tasks].sort(byOrder);
  const resume = findResume(ordered, nextBatch);
  return {
    generated_note: GENERATED_NOTE,
    resume_task_id: resume.task ? resume.task.task_id : null,
    resume_label: resume.label,
    tasks: ordered.map((task) => ({
      task_id: task.task_id,
      execution_order: task.tracking.execution_order,
      status: task.tracking.status,
      owner_required: task.tracking.owner_required,
      depends_on: task.tracking.depends_on,
      title: task.task.title,
    })),
  };
}

function generatedFiles(paths, config) {
  const tasks = loadTaskEntries(paths.tasks).map((entry) => entry.data);
  const nextBatch = nextPlannedBatch(paths);
  return [
    { file: paths.tasksMarkdown, text: renderTasksMarkdown(config, tasks, nextBatch) },
    { file: paths.index, text: toJsonText(renderIndex(tasks, nextBatch)) },
  ];
}

function buildProject(paths, config) {
  generatedFiles(paths, config).forEach((item) => writeText(item.file, item.text));
}

// Writes back every task file that is not in the current schema yet.
function migrateTaskFiles(paths) {
  for (const { file, data } of loadTaskEntries(paths.tasks)) {
    const filePath = path.join(paths.tasks, file);
    if (readJson(filePath).schema_version === TASK_SCHEMA) continue;
    reportDroppedTexts(data);
    writeText(filePath, toJsonText(data));
  }
}

function commandBuild(paths) {
  const config = loadConfig(paths);
  migrateTaskFiles(paths);
  buildProject(paths, config);
  console.log("built TASKS.md and tasks/index.json");
}

// ---------- set: move a task through its lifecycle ----------

// A task that was done already keeps its date, also an unknown one (null), unless --date gives another.
function applyCompletion(tracking, status, options, timestamp, wasDone) {
  if (status === "done") {
    const storedDate = tracking.timestamps.completed_at ?? tracking.done_date ?? null;
    const completedAt = options.date ?? (wasDone ? storedDate : timestamp);
    tracking.timestamps.completed_at = completedAt;
    tracking.done_date = completedAt?.slice(0, 10) ?? null;
    tracking.git.completion_commit = options.commit ?? tracking.git.completion_commit ?? null;
    tracking.done_commit = tracking.git.completion_commit;
    tracking.human_intervention.required = false;
    return;
  }
  tracking.timestamps.completed_at = null;
  tracking.done_date = null;
  tracking.git.completion_commit = null;
  tracking.done_commit = null;
  tracking.human_intervention.required = tracking.owner_required;
}

// option name -> human_intervention field, with the option's flag for the error message.
const OWNER_DETAILS = [
  { option: "reason", field: "reason" },
  { option: "action", field: "action_required" },
  { option: "resume", field: "resume_condition" },
];

// A blocked_owner task is an owner task; check demands its three human details, so set refuses to save without them.
function applyOwnerBlock(tracking, options, taskId) {
  const human = tracking.human_intervention;
  for (const { option, field } of OWNER_DETAILS) human[field] = options[option] ?? human[field];
  const missing = OWNER_DETAILS.filter(({ field }) => !human[field]).map(({ option }) => `--${option}`);
  if (missing.length > 0) fail(`${taskId}: blocked_owner needs ${missing.join(", ")}`);
  tracking.owner_required = true;
}

const TRACKING_PARTS = ["timestamps", "git", "human_intervention", "execution_history"];

// Reads one task file; a 2.0, 2.1 or 2.2 file comes back as 2.3 and is written back as 2.3 by the command that changes it.
// `isWriting` is set by the commands that write the task back: only they report the fixed texts the migration drops, and
// only they need every part of tracking.
function loadTaskFile(paths, taskId, isWriting = false) {
  const filePath = path.join(paths.tasks, `${taskId}.json`);
  if (!isSafeId(taskId) || !fs.existsSync(filePath)) fail(`no task file ${shortPath(paths.root, filePath)}`);
  requireSameCase(paths, taskId);
  const task = migrateTask(readJson(filePath));
  const missingPart = isWriting ? TRACKING_PARTS.find((key) => !isPlainObject(task?.tracking?.[key])) : undefined;
  const problem = taskShapeProblem(task) ?? (missingPart ? `tracking.${missingPart} is missing` : null);
  if (problem) fail(`tasks/${taskId}.json: ${problem}`);
  if (task.schema_version !== TASK_SCHEMA) fail(`${taskId}: schema_version ${task.schema_version} is not ${TASK_SCHEMA}`);
  if (isWriting) reportDroppedTexts(task);
  return { filePath, task };
}

function stripQuotes(text) {
  return text.replace(/^"(.*)"$/s, "$1");
}

// --result AC-001=pass:evidence (repeatable) -> Map criterion id -> {status, evidence}. Every problem fails before any write.
function parseResultOptions(values, task) {
  const knownIds = new Set(asList(task.acceptance_criteria).map((criterion) => criterion.id));
  const results = new Map();
  for (const text of asList(values)) {
    const match = RESULT_OPTION.exec(text);
    const evidence = match ? stripQuotes(match[3].trim()).trim() : "";
    if (!match || evidence === "") fail(`--result "${text}" is malformed: use AC-001=pass:<evidence> or AC-001=fail:<evidence>`);
    const [, criterionId, status] = match;
    if (!knownIds.has(criterionId)) fail(`${task.task_id}: ${criterionId} is not a criterion of this task`);
    if (results.has(criterionId)) fail(`--result names ${criterionId} twice`);
    results.set(criterionId, { status, evidence });
  }
  return results;
}

function applyResults(task, results) {
  for (const criterion of asList(task.acceptance_criteria)) {
    if (results.has(criterion.id)) criterion.result = results.get(criterion.id);
  }
}

// A task is done only when every criterion has a result and none failed.
function requireDoneResults(task) {
  const criteria = asList(task.acceptance_criteria);
  const missing = criteria.filter((criterion) => !criterion.result).map((criterion) => criterion.id);
  if (missing.length > 0) fail(`${task.task_id}: done needs a result for ${missing.join(", ")} (--result ${missing[0]}=pass:<evidence>)`);
  const failed = criteria.filter((criterion) => criterion.result.status === "fail").map((criterion) => criterion.id);
  if (failed.length > 0) fail(`${task.task_id}: ${failed.join(", ")} failed, so the task is not done`);
}

function requireDependenciesClosed(paths, task, options) {
  if (options.force === true) return;
  const open = openDependencies(task, loadTaskEntries(paths.tasks));
  if (open.length > 0) fail(`${task.task_id}: depends on ${open.join(", ")}, which is not done (use --force to go on anyway)`);
}

const COMMIT_HASH = /^[0-9a-f]{4,}$/i;

// The hash to record for a --commit or --base value: a given hash as it is, for HEAD or a branch the short hash of its
// commit now, because such a name moves on. It must name a commit of the project's repository; a project outside git has
// nothing to check against.
function resolveCommit(root, optionName, name) {
  if (name === undefined || findInRepository(root, ["rev-parse", "--git-dir"]) === null) return name;
  const hash = name.startsWith("-") ? null : runGit(root, ["rev-parse", "--verify", "--quiet", `${name}^{commit}`]);
  if (!hash) fail(`${optionName} ${name} is not a commit of this repository`);
  if (COMMIT_HASH.test(name) && hash.startsWith(name.toLowerCase())) return name;
  return runGit(root, ["rev-parse", "--short", hash]) ?? hash;
}

// The template's retry limit (execution.failure_handling.retry_policy.max_attempts, counting the first attempt): another
// `set doing` past it is refused, so a task that keeps failing goes to blocked or the owner instead of looping.
// Only --retry skips it: --force also skips the dependency check.
function requireAttemptsLeft(task, options) {
  if (options.retry === true) return;
  const maxAttempts = retryLimit();
  if (maxAttempts === null) return;
  const attemptCount = task.tracking.execution_history.attempt_count;
  if (attemptCount < maxAttempts) return;
  fail(
    `${task.task_id}: ${attemptCount} attempts used, max_attempts is ${maxAttempts}: analyse the failure and set it blocked (--error <why>) or blocked_owner instead; --retry allows one more attempt (--force would also skip the dependency check)`,
  );
}

// Options that only one status stores.
function requireStatusOptions(status, options) {
  const given = (names) => names.filter((name) => options[name] !== undefined).map((name) => `--${name}`).join(", ");
  const ownerOnly = given(OWNER_DETAILS.map(({ option }) => option));
  if (status !== "blocked_owner" && ownerOnly) {
    fail(`set ${status} does not take ${ownerOnly} (only blocked_owner does; --error stores what failed, --note how to resume)`);
  }
  const doneOnly = given(["commit", "date"]);
  if (status !== "done" && doneOnly) fail(`set ${status} does not take ${doneOnly} (only done does)`);
}

function commandSet(paths, taskId, status, options) {
  if (!STATUSES.includes(status)) fail(`status must be one of ${STATUSES.join(", ")}`);
  requireStatusOptions(status, options);
  if (options.date !== undefined && !isExistingDate(options.date)) fail("--date must be an existing day, YYYY-MM-DD or YYYY-MM-DDTHH:MM:SSZ");
  options.commit = resolveCommit(paths.root, "--commit", options.commit);
  options.base = resolveCommit(paths.root, "--base", options.base);
  const config = loadConfig(paths);
  const { filePath, task } = loadTaskFile(paths, taskId, true);
  const tracking = task.tracking;
  if (tracking.status === DROPPED_STATUS) fail(`${taskId} is dropped: add a new task instead`);
  const results = parseResultOptions(options.result, task);
  if (status === "doing" || status === "done") requireDependenciesClosed(paths, task, options);
  // A doing re-run (an agent resuming in a new session) is no new attempt: only a doing entered from another status counts.
  const startsAttempt = status === "doing" && tracking.status !== "doing";
  if (startsAttempt) requireAttemptsLeft(task, options);
  // A task that leaves done loses its results: the next done needs fresh ones.
  if (tracking.status === "done" && status !== "done") asList(task.acceptance_criteria).forEach((criterion) => (criterion.result = null));
  applyResults(task, results);
  if (status === "done") requireDoneResults(task);
  const timestamp = nowIso();
  // Leaving blocked_owner always releases owner_required, including a flag set at import, and clears the step's details:
  // the next blocked_owner is another step and needs its own.
  if (tracking.status === "blocked_owner" && status !== "blocked_owner") {
    tracking.owner_required = false;
    for (const { field } of OWNER_DETAILS) tracking.human_intervention[field] = null;
  }
  const wasDone = tracking.status === "done";
  tracking.status = status;
  tracking.timestamps.updated_at = timestamp;
  if (startsAttempt) tracking.execution_history.attempt_count += 1;
  if (status === "doing") tracking.execution_history.last_attempt_at = timestamp;
  if (options.base) tracking.git.base_commit = options.base;
  if (options.branch) tracking.git.branch = options.branch;
  if (options.error) tracking.execution_history.last_error = options.error;
  if (options.note) tracking.execution_history.resume_note = options.note;
  if (status === "blocked_owner") applyOwnerBlock(tracking, options, taskId);
  applyCompletion(tracking, status, options, timestamp, wasDone);
  writeText(filePath, toJsonText(task));
  buildProject(paths, config);
  console.log(`${taskId} -> ${status}`);
  if (wasDone && status !== "done") noteDoneDependants(paths, taskId);
}

// A note, not a check problem: a task finished with --force may depend on an open one.
function noteDoneDependants(paths, taskId) {
  const dependants = loadTaskEntries(paths.tasks)
    .map((entry) => entry.data)
    .filter((task) => task.tracking?.status === "done" && asList(task.tracking.depends_on).includes(taskId))
    .map((task) => task.task_id);
  if (dependants.length > 0) console.log(`note: done tasks depend on it: ${dependants.join(", ")}`);
}

// ---------- add, edit, drop, split ----------

function requireText(optionName, value) {
  if (value.trim() === "") fail(`${optionName} must not be empty`);
  return value.trim();
}

function parseOrderOption(value) {
  const order = Number(value);
  if (value.trim() === "" || !Number.isFinite(order)) fail("--order must be a number");
  return order;
}

// --depends-on a,b -> ["a", "b"]; --no-depends-on -> []; neither -> undefined (leave as it is).
function dependsFromOptions(options) {
  if (options["no-depends-on"] === true && options["depends-on"] !== undefined) fail("--depends-on and --no-depends-on exclude each other");
  if (options["no-depends-on"] === true) return [];
  if (options["depends-on"] === undefined) return undefined;
  const ids = [...new Set(options["depends-on"].trim().split(LIST_SEPARATOR).filter(Boolean))];
  if (ids.length === 0) fail("--depends-on needs at least one task id (--no-depends-on clears the list)");
  return ids;
}

// --files path=purpose: the "=" keeps a Windows drive letter's colon out of the way; backslashes become "/".
function parseFileOptions(values) {
  return asList(values).map((text) => {
    const separator = text.indexOf("=");
    const filePath = text.slice(0, Math.max(separator, 0)).trim().replace(/\\/g, "/");
    const purpose = text.slice(separator + 1).trim();
    if (separator === -1 || filePath === "" || purpose === "") fail(`--files "${text}" is malformed: use path=purpose`);
    return { path: filePath, purpose };
  });
}

const REQUIREMENT_OPTION = /^((?:FR|BR)-[A-Za-z0-9]+)=(.+)$/s;
const OTHER_REQUIREMENT_OPTION = /^[A-Z]{2,4}-[A-Za-z0-9]+=/;

// --requirements "FR-001=text" or "BR-001=text" keeps an ID of REQUIREMENTS.md; plain text becomes a task-local functional one.
function parseRequirementOptions(values) {
  const functional = [];
  const businessRules = [];
  for (const text of asList(values)) {
    const match = REQUIREMENT_OPTION.exec(text);
    if (match) (match[1].startsWith("BR") ? businessRules : functional).push({ id: match[1], description: match[2].trim() });
    else if (OTHER_REQUIREMENT_OPTION.test(text)) fail(`--requirements "${text}": only FR- and BR- IDs are given here (use --nfr for NFR rows)`);
    else functional.push(text);
  }
  return { fr: functional, br: businessRules };
}

// The target may hold "=" and the text both separators, so only the method ends at the first "=".
const NFR_OPTION = /^(NFR-[A-Za-z0-9]+)\|([^|]+)\|([^|]*)\|([^|=]+)=(.+)$/s;

// --nfr "NFR-001|performance|<= 200 ms|benchmark=text" -> an nfr row item; an empty target means there is none.
function parseNfrOptions(values) {
  return values.map((option) => {
    const [id, category, target, method, text] = (NFR_OPTION.exec(option) ?? []).slice(1).map((part) => part.trim());
    if (!id || !category || !method || !text) fail(`--nfr "${option}" is malformed: use "NFR-001|category|target|method=text" (the target may be empty)`);
    return { id, category, description: text, target: target || null, verification_method: method };
  });
}

// --command "command # purpose": not "=", which many commands hold themselves (a forgotten purpose would then cut the command).
function parseCommandOptions(values) {
  return values.map((text) => {
    const separator = text.lastIndexOf(" # ");
    const command = text.slice(0, Math.max(separator, 0)).trim();
    const purpose = text.slice(separator + 3).trim();
    if (command === "" || purpose === "") fail(`--command "${text}" is malformed: use "command # purpose"`);
    return { command, purpose };
  });
}

// The content options as the row fields they stand for; an option not given leaves its field out.
function contentFromOptions(options) {
  if (options.verify !== undefined && options.criteria === undefined) fail("--verify needs --criteria");
  const content = {};
  if (options.files !== undefined) content.files = parseFileOptions(options.files);
  if (options.criteria !== undefined) {
    const method = options.verify === undefined ? DEFAULT_VERIFICATION_METHOD : requireText("--verify", options.verify);
    content.ac = options.criteria.map((description) => ({ description: requireText("--criteria", description), verification_method: method }));
  }
  if (options.requirements !== undefined) Object.assign(content, parseRequirementOptions(options.requirements));
  if (options.nfr !== undefined) content.nfr = parseNfrOptions(options.nfr);
  if (options.guidance !== undefined) content.guidance = options.guidance.map((text) => requireText("--guidance", text));
  if (options["out-of-scope"] !== undefined) content.out_of_scope = options["out-of-scope"].map((text) => requireText("--out-of-scope", text));
  if (options.command !== undefined) content.commands = parseCommandOptions(options.command);
  return content;
}

// The task file of an id, found without regard to case (Windows file names ignore it); undefined when there is none.
function findTaskFile(paths, id) {
  if (!fs.existsSync(paths.tasks)) return undefined;
  const fileName = `${id}.json`;
  const names = fs.readdirSync(paths.tasks);
  // The exact name first: a folder that already holds both spellings (Linux) stays usable.
  return names.find((name) => name === fileName) ?? names.find((name) => name.toLowerCase() === fileName.toLowerCase());
}

// Windows opens a file under any letter case, so a wrong one would be written into the task and fail check.
function requireSameCase(paths, id) {
  const fileName = findTaskFile(paths, id);
  if (fileName && fileName !== `${id}.json`) fail(`no task ${id}: the task is ${fileName.slice(0, -".json".length)}`);
}

function requireNewIds(paths, ids) {
  const taken = ids.find((id) => findTaskFile(paths, id));
  if (taken) fail(`task ${taken} already exists: ids are never reused`);
}

function nextOrder(entries) {
  const orders = entries.map((entry) => entry.data.tracking?.execution_order).filter(Number.isFinite);
  return orders.length === 0 ? ADD_ORDER_STEP : Math.max(...orders) + ADD_ORDER_STEP;
}

function commandAdd(paths, taskId, options) {
  if (!options.title || !options.objective) fail("add needs --title and --objective");
  const config = loadConfigForNewTasks(paths);
  const template = loadTemplate();
  requireNewIds(paths, [taskId]);
  const row = {
    id: taskId,
    title: requireText("--title", options.title),
    objective: requireText("--objective", options.objective),
    order: options.order === undefined ? nextOrder(loadTaskEntries(paths.tasks)) : parseOrderOption(options.order),
    depends_on: dependsFromOptions(options) ?? [],
    ...contentFromOptions(options),
  };
  const { entries, targets } = prepareRows(paths, config, template, [row], false);
  writeText(targets[0], toJsonText(entries[0].data));
  buildProject(paths, config);
  console.log(`added ${taskId}`);
}

function requirementIdSet(task) {
  const { functional, non_functional: nonFunctional, business_rules: businessRules } = task.requirements;
  return new Set([...functional, ...nonFunctional, ...businessRules].map((item) => item.id));
}

// Replaces the requirement lists the options name.
function applyRequirementEdits(task, content) {
  const given = { objective: task.task.objective, fr: content.fr, br: content.br, nfr: content.nfr };
  const { requirements } = buildRequirements(given);
  const idsBefore = requirementIdSet(task);
  if (asList(content.fr).length > 0) task.requirements.functional = requirements.functional;
  if (asList(content.br).length > 0) task.requirements.business_rules = requirements.business_rules;
  if (content.nfr) task.requirements.non_functional = requirements.non_functional;
  dropRemovedRequirementIds(task, idsBefore);
}

// A criterion must not name a requirement the task no longer has; one left with none covers all functional requirements.
function dropRemovedRequirementIds(task, idsBefore) {
  const idsAfter = requirementIdSet(task);
  const removed = new Set([...idsBefore].filter((id) => !idsAfter.has(id)));
  const functionalIds = task.requirements.functional.map((item) => item.id);
  for (const criterion of asList(task.acceptance_criteria)) {
    const kept = asList(criterion.requirement_ids).filter((id) => !removed.has(id));
    criterion.requirement_ids = kept.length > 0 ? kept : functionalIds;
  }
}

// The commands given replace the task's; the project's validation_commands stay in every task, as import puts them there,
// and a command that was optional stays optional.
function editedCommands(task, content, config) {
  const requiredBefore = new Map(asList(task.validation.commands).map((item) => [item.command, item.required]));
  const given = content.commands.map((item) => ({ ...item, required: requiredBefore.get(item.command) }));
  return mergeCommands(given, config.validation_commands);
}

// A list option replaces the whole list: both lengths are printed, so an entry left out by mistake shows.
function replacedList(name, before, after) {
  return `${name} ${asList(before).length} -> ${asList(after).length}`;
}

function applyContentEdits(task, content, config) {
  const changed = [];
  if (content.files) {
    changed.push(replacedList("files", task.context.relevant_files, content.files));
    task.context.relevant_files = content.files;
  }
  if (asList(content.fr).length > 0 || asList(content.br).length > 0 || content.nfr) {
    const allRequirements = () => [
      ...task.requirements.functional, ...task.requirements.non_functional, ...task.requirements.business_rules,
    ];
    const before = allRequirements();
    applyRequirementEdits(task, content);
    changed.push(replacedList("requirements", before, allRequirements()));
  }
  if (content.ac) {
    if (task.tracking.status === "done") fail(`${task.task_id} is done: its criteria cannot change`);
    const functionalIds = task.requirements.functional.map((item) => item.id);
    changed.push(replacedList("criteria", task.acceptance_criteria, content.ac));
    task.acceptance_criteria = buildAcceptance({ ac: content.ac }, functionalIds, false);
  }
  if (content.guidance) {
    changed.push(replacedList("guidance", task.implementation.guidance, content.guidance));
    task.implementation.guidance = content.guidance;
  }
  if (content.out_of_scope) {
    changed.push(replacedList("out_of_scope", task.constraints.scope.out_of_scope, content.out_of_scope));
    task.constraints.scope.out_of_scope = content.out_of_scope;
  }
  if (content.commands) {
    const before = task.validation.commands;
    task.validation.commands = editedCommands(task, content, config);
    changed.push(replacedList("commands", before, task.validation.commands));
  }
  return changed;
}

// `add` and `import` copy the objective into a requirement, a criterion and the scope when these are not given: the copies
// follow a new objective, and a changed criterion loses its result. A requirement with an ID of REQUIREMENTS.md keeps its
// wording. Returns the names of the copies it replaced.
function replaceObjectiveCopies(task, objective) {
  const old = task.task.objective;
  if (objective === old) return [];
  const requirements = asList(task.requirements?.functional)
    .filter((item) => item.description === old && String(item.id).startsWith(`FR-${LOCAL_ID_MARK}`));
  const criteria = asList(task.acceptance_criteria).filter((item) => item.description === old);
  if (criteria.length > 0 && task.tracking.status === "done") {
    fail(`${task.task_id} is done: its criteria cannot change, and ${criteria[0].id} repeats the objective`);
  }
  for (const item of [...requirements, ...criteria]) item.description = objective;
  for (const criterion of criteria) criterion.result = null;
  const scope = task.constraints.scope;
  const inScope = asList(scope.in_scope);
  if (inScope.includes(old)) scope.in_scope = inScope.map((item) => (item === old ? objective : item));
  return [...requirements, ...criteria].map((item) => item.id).concat(inScope.includes(old) ? ["in_scope"] : []);
}

// New criteria given without --verify keep the method all the old ones share; undefined (the default) when they differ.
function sharedVerificationMethod(task) {
  const methods = new Set(asList(task.acceptance_criteria).map((criterion) => criterion.verification_method));
  return methods.size === 1 ? [...methods][0] || undefined : undefined;
}

// Applies the options to the task in memory; returns the names of the fields it changed.
function applyEdits(task, options, config) {
  const changed = [];
  if (options.title !== undefined) {
    task.task.title = requireText("--title", options.title);
    changed.push("title");
  }
  if (options.objective !== undefined) {
    const objective = requireText("--objective", options.objective);
    const copies = replaceObjectiveCopies(task, objective);
    task.task.objective = objective;
    changed.push(copies.length > 0 ? `objective (also in ${copies.join(", ")})` : "objective");
  }
  if (options.order !== undefined) {
    task.tracking.execution_order = parseOrderOption(options.order);
    changed.push("order");
  }
  const dependsOn = dependsFromOptions(options);
  if (dependsOn !== undefined) {
    changed.push(replacedList("depends_on", task.tracking.depends_on, dependsOn));
    task.tracking.depends_on = dependsOn;
  }
  const keepsMethod = options.criteria !== undefined && options.verify === undefined;
  changed.push(...applyContentEdits(task, contentFromOptions(keepsMethod ? { ...options, verify: sharedVerificationMethod(task) } : options), config));
  return changed;
}

function commandEdit(paths, taskId, options) {
  const config = loadConfig(paths);
  const template = loadTemplate();
  const { filePath, task } = loadTaskFile(paths, taskId, true);
  if (task.tracking.status === DROPPED_STATUS) fail(`${taskId} is dropped: it cannot be edited`);
  const shapeProblems = [];
  compareShape(template, task, `tasks/${taskId}.json`, shapeProblems);
  failWithProblems(shapeProblems, "in the task; nothing was changed");
  const changed = applyEdits(task, options, config);
  if (changed.length === 0) fail(`edit needs at least one of ${CONTENT_OPTIONS.filter((name) => name !== "verify").map((name) => `--${name}`).join(", ")}`);
  task.tracking.timestamps.updated_at = nowIso();
  // Check the edited task as `check` would, before the file is touched.
  const entry = { file: `${taskId}.json`, data: JSON.parse(toJsonText(task)) };
  failWithProblems(importProblems(paths, config, template, [], [entry]), "after the edit; nothing was changed");
  if (task.tracking.status === "done" && options["depends-on"] !== undefined) requireNoOpenDependency(paths, task);
  writeText(filePath, toJsonText(task));
  buildProject(paths, config);
  console.log(`${taskId} edited: ${changed.join(", ")}`);
}

function requireNoOpenDependency(paths, task) {
  const open = openDependencies(task, loadTaskEntries(paths.tasks));
  if (open.length > 0) fail(`${task.task_id} is done: it cannot depend on the open ${open.join(", ")}`);
}

function commandDrop(paths, taskId, options) {
  if (options.reason === undefined || options.reason.trim() === "") fail("drop needs --reason <text>");
  const config = loadConfig(paths);
  const { filePath, task } = loadTaskFile(paths, taskId, true);
  const tracking = task.tracking;
  if (tracking.status === DROPPED_STATUS) fail(`${taskId} is already dropped`);
  if (tracking.status === "done") fail(`${taskId} is done: a done task cannot be dropped`);
  tracking.status = DROPPED_STATUS;
  // The "dropped:" note is what `coverage` reads in tasks dropped before this status existed.
  const oldNote = tracking.execution_history.resume_note;
  const noteBefore = oldNote ? ` (note before: ${oldNote})` : "";
  tracking.execution_history.resume_note = `dropped: ${options.reason.trim()}${noteBefore}`;
  tracking.human_intervention.required = false;
  tracking.timestamps.updated_at = nowIso();
  writeText(filePath, toJsonText(task));
  buildProject(paths, config);
  console.log(`${taskId} -> ${DROPPED_STATUS}`);
}

function unique(items) {
  return [...new Set(items)];
}

// Rows without an order are spread between the highest existing order below the parent and the parent (so a second
// split never collides with the first one's subtasks); an order the row gives must be below the parent's.
// Every subtask also inherits the parent's own prerequisites.
function giveSubtaskFields(rows, parent, inherited, existingEntries) {
  const parentOrder = parent.tracking.execution_order;
  const lowerOrders = existingEntries
    .map((entry) => entry.data.tracking?.execution_order)
    .filter((order) => Number.isFinite(order) && order < parentOrder);
  const previousOrder = lowerOrders.length > 0 ? Math.max(...lowerOrders) : parentOrder - ADD_ORDER_STEP;
  const step = (parentOrder - previousOrder) / (rows.length + 1);
  if (step < MIN_SPLIT_ORDER_STEP) {
    fail(`no room for ${rows.length} subtask(s) between orders ${previousOrder} and ${parentOrder}: edit --order to make room`);
  }
  rows.forEach((row, index) => {
    row.parent_id = parent.task_id;
    row.depends_on = unique([...inherited, ...asList(row.depends_on)]);
    if (row.order === undefined) row.order = previousOrder + step * (index + 1);
    else if (row.order >= parentOrder) fail(`row ${index}: order ${row.order} must be below ${parent.task_id}'s order ${parentOrder}`);
  });
}

// Subtasks get orders below the parent and inherit its prerequisites, so none of those may share the parent's order.
function requireOwnOrder(parent, entries) {
  const parentOrder = parent.tracking.execution_order;
  const dependencies = asList(parent.tracking.depends_on);
  const same = entries.find(({ data }) => dependencies.includes(data.task_id) && data.tracking?.execution_order === parentOrder);
  if (same) fail(`${parent.task_id} has the same order as ${same.data.task_id}: give it a higher one with edit --order first`);
}

function requireOpenSubtaskRows(rows) {
  rows.forEach((row, index) => {
    if (row.status === "done") fail(`row ${index}: a subtask cannot start as done (done rows are only for importing history)`);
  });
}

// The subtasks an interrupted split already wrote. The parent is written first, so such a split shows by a row's id that
// the parent waits for and that has no task file.
function writtenSubtaskIds(paths, parent, rows, storedEntries) {
  const isMissing = (row) => asList(parent.tracking.depends_on).includes(row.id) && !findTaskFile(paths, row.id);
  if (!rows.some(isMissing)) return new Set();
  return new Set(storedEntries.filter(({ data }) => data.tracking?.parent_id === parent.task_id).map(({ data }) => data.task_id));
}

function commandSplit(paths, parentId, rowsPath) {
  const config = loadConfigForNewTasks(paths);
  const template = loadTemplate();
  const { filePath, task: parent } = loadTaskFile(paths, parentId, true);
  if (isClosedStatus(parent.tracking.status)) fail(`${parentId} is ${parent.tracking.status}: it cannot be split`);
  const rows = readJson(path.resolve(rowsPath));
  validateRows(rows);
  if (rows.length === 0) fail("the rows file holds no rows");
  requireOpenSubtaskRows(rows);
  const storedEntries = loadTaskEntries(paths.tasks);
  const writtenIds = writtenSubtaskIds(paths, parent, rows, storedEntries);
  const newRows = rows.filter((row) => !writtenIds.has(row.id));
  requireNewIds(paths, newRows.map((row) => row.id));
  const rowIds = rows.map((row) => row.id);
  const inherited = asList(parent.tracking.depends_on).filter((id) => !rowIds.includes(id));
  requireOwnOrder(parent, storedEntries);
  giveSubtaskFields(newRows, parent, inherited, storedEntries);
  // The parent becomes the integration step: it keeps its own prerequisites, also waits for every subtask, and goes
  // back to todo so that the resume point reaches the subtasks first.
  parent.tracking.depends_on = unique([...inherited, ...rowIds]);
  if (parent.tracking.status === "doing" || parent.tracking.status === "blocked") parent.tracking.status = "todo";
  parent.tracking.timestamps.updated_at = nowIso();
  const parentEntry = { file: `${parentId}.json`, data: JSON.parse(toJsonText(parent)) };
  const { entries, targets } = prepareRows(paths, config, template, newRows, false, [parentEntry]);
  writeText(filePath, toJsonText(parent));
  entries.forEach((entry, index) => writeText(targets[index], toJsonText(entry.data)));
  buildProject(paths, config);
  const writtenCount = rows.length - newRows.length;
  console.log(`split ${parentId} into ${rows.length} tasks${writtenCount > 0 ? ` (${writtenCount} written by an earlier run)` : ""}`);
}

// ---------- next and show ----------

function commandNext(paths) {
  loadConfig(paths);
  const nextBatch = nextPlannedBatch(paths);
  const resume = findResume(loadTaskEntries(paths.tasks).map((entry) => entry.data), nextBatch);
  if (!resume.task) return console.log(nextBatch ? `${resume.label} (${PLAN_FILE}, skill project-task-list)` : idleText(resume.label));
  const task = resume.task;
  console.log(`${resume.label}: ${task.task_id} ${task.task.title}`);
  console.log(`status: ${task.tracking.status}`);
  console.log(`objective: ${task.task.objective}`);
  // What a blocked or interrupted task stored for the next session.
  const history = task.tracking.execution_history ?? {};
  if (history.resume_note) console.log(`resume_note: ${history.resume_note}`);
  if (history.last_error) console.log(`last_error: ${history.last_error}`);
  console.log(`file: tasks/${task.task_id}.json`);
  // The open tasks all wait for something, but the next batch can be written meanwhile.
  const isWaiting = !["doing", "todo"].includes(task.tracking.status) || task.tracking.owner_required;
  if (nextBatch && isWaiting) console.log(`also open: ${batchLabel(nextBatch)}`);
}

function resultText(result) {
  if (!result) return "no result";
  return result.evidence ? `${result.status}: ${result.evidence}` : result.status;
}

function describeTask(task, statusById) {
  const dependencies = asList(task.tracking.depends_on).map((id) => `${id} (${statusById.get(id) ?? "unknown"})`);
  const lines = [
    `${task.task_id} ${task.task.title}`,
    `status: ${task.tracking.status} (order ${task.tracking.execution_order})`,
    `objective: ${task.task.objective}`,
    `depends_on: ${dependencies.length > 0 ? dependencies.join(", ") : "none"}`,
    "files:",
    ...objectsOf(task.context?.relevant_files).map((file) => `  - ${file.path} - ${file.purpose}`),
    "criteria:",
    ...asList(task.acceptance_criteria).map(
      (item) => `  - ${item.id} [${resultText(item.result)}] ${item.description} (${item.verification_method})`,
    ),
    "commands:",
    ...objectsOf(task.validation?.commands).map((item) => `  - ${item.command}${item.required ? "" : " (optional)"} - ${item.purpose}`),
  ];
  if (task.tracking.parent_id) lines.splice(1, 0, `parent: ${task.tracking.parent_id}`);
  lines.push(...storedNoteLines(task));
  return lines;
}

// A "name:" line and its "  - item" lines for a list; nothing for an empty list, so show stays short.
function listLines(name, items) {
  return items.length > 0 ? [`${name}:`, ...items.map((item) => `  - ${item}`)] : [];
}

function requirementTexts(task) {
  const requirements = task.requirements ?? {};
  const functional = objectsOf(requirements.functional).filter((item) => item?.description !== task.task.objective);
  const plainText = (item) => `${item.id} ${item.description}`;
  const nonFunctional = objectsOf(requirements.non_functional).map((item) => {
    const target = item.target ? `target ${item.target}` : null;
    return `${plainText(item)} (${[item.category, target, item.verification_method].filter(Boolean).join(", ")})`;
  });
  return [...functional.map(plainText), ...nonFunctional, ...objectsOf(requirements.business_rules).map(plainText)];
}

// Everything the constraints of a task forbid or allow beyond the template's defaults; in_scope only when it says more
// than the objective.
function limitLines(task) {
  const { scope, technical, dependencies, file_operations: fileOperations, additional } = task.constraints ?? {};
  const lines = [
    ...listLines("in_scope", asList(scope?.in_scope).filter((item) => item !== task.task.objective)),
    ...listLines("out_of_scope", asList(scope?.out_of_scope)),
    ...listLines("restricted_paths", asList(fileOperations?.restricted_paths)),
    ...listLines("technical", asList(technical)),
    ...listLines("additional", asList(additional)),
    ...listLines("allowed_packages", asList(dependencies?.allowed_packages)),
    ...listLines("forbidden_packages", asList(dependencies?.forbidden_packages)),
  ];
  if (dependencies?.allow_new_dependencies) lines.push("allow_new_dependencies: true");
  if (fileOperations?.allow_deletion) lines.push("allow_deletion: true");
  return lines;
}

// The fields a reader of `show` needs and would else open the task file for: what the task stored when it stopped,
// the git facts, and the limits. Empty ones are left out, and so are an owner step and an error that are over.
function storedNoteLines(task) {
  const history = task.tracking.execution_history ?? {};
  const human = task.tracking.human_intervention ?? {};
  const git = task.tracking.git ?? {};
  const lines = listLines("blocked_by", asList(task.tracking.blocked_by));
  if (history.resume_note) lines.push(`resume_note: ${history.resume_note}`);
  if (history.last_error && task.tracking.status !== "done") lines.push(`last_error: ${history.last_error}`);
  if (human.required && human.reason) lines.push(`owner step: ${human.reason}; action: ${human.action_required}; resume when: ${human.resume_condition}`);
  if (git.base_commit || git.branch) lines.push(`git: base ${git.base_commit ?? "none"}, branch ${git.branch ?? "none"}`);
  lines.push(...listLines("guidance", asList(task.implementation?.guidance)));
  lines.push(...limitLines(task));
  lines.push(...listLines("requirements", requirementTexts(task)));
  return lines;
}

// The fixed texts of the template (rules, checks, retry limit, report format), as one JSON block under a heading.
function fixedTextLines() {
  const template = loadFullTemplate();
  const fixed = {};
  for (const keys of FIXED_TEXT_PATHS) fixed[keys.join(".")] = keys.reduce((child, key) => child?.[key], template);
  return ["fixed texts (from task-template.jsonc, not stored in task files):", ...toJsonText(fixed).trimEnd().split("\n")];
}

function commandShow(paths, taskId, full) {
  loadConfig(paths);
  const { task } = loadTaskFile(paths, taskId);
  // A broken file elsewhere does not stop show: it only leaves its task's status unknown.
  const statusById = new Map(readTaskEntries(paths.tasks).entries.map((entry) => [entry.data.task_id, entry.data.tracking?.status]));
  const lines = describeTask(task, statusById);
  if (full) lines.push(...fixedTextLines());
  lines.forEach((line) => console.log(line));
}

// ---------- check ----------

function compareShape(templateValue, actualValue, where, problems, keyPath = "") {
  if (Array.isArray(templateValue)) {
    if (!Array.isArray(actualValue)) return problems.push(`${where}: expected an array`);
    const itemTemplate = templateValue[0];
    if (itemTemplate && typeof itemTemplate === "object") {
      actualValue.forEach((item, index) => compareShape(itemTemplate, item, `${where}[${index}]`, problems, keyPath));
    }
    return;
  }
  if (!templateValue || typeof templateValue !== "object") return;
  if (!actualValue || typeof actualValue !== "object" || Array.isArray(actualValue)) {
    return problems.push(`${where}: expected an object`);
  }
  if (FREE_FORM_KEYS.has(keyPath)) return;
  const missing = Object.keys(templateValue).filter((key) => !Object.hasOwn(actualValue, key));
  const extra = Object.keys(actualValue).filter((key) => !Object.hasOwn(templateValue, key));
  const differences = [
    ...(missing.length > 0 ? [`missing: ${missing.join(", ")}`] : []),
    ...(extra.length > 0 ? [`not in the template: ${extra.join(", ")}`] : []),
  ];
  if (differences.length > 0) problems.push(`${where}: keys differ from the template (${differences.join("; ")})`);
  for (const key of Object.keys(templateValue)) {
    const childPath = keyPath ? `${keyPath}.${key}` : key;
    if (key in actualValue) compareShape(templateValue[key], actualValue[key], `${where}.${key}`, problems, childPath);
  }
}

function hasTemplateShape(template, task) {
  const problems = [];
  compareShape(template, task, "", problems);
  return problems.length === 0;
}

// The template's own {{...}} texts. Other text with {{ }} (a GitHub Actions, Vue or Jinja expression) is content.
let placeholderTextsCache = null;
function placeholderTexts() {
  placeholderTextsCache ??= new Set(JSON.stringify(loadFullTemplate()).match(/\{\{[^{}]+\}\}/g));
  return placeholderTextsCache;
}

function findPlaceholders(value, where, found) {
  if (typeof value === "string" && placeholderTexts().has(value)) found.push(where);
  if (value && typeof value === "object") {
    for (const [key, child] of Object.entries(value)) findPlaceholders(child, `${where}.${key}`, found);
  }
}

function checkStack(task, where, problems) {
  const stack = task.context?.stack ?? [];
  if (!asList(stack).every(isStackItem)) problems.push(`${where}: context.stack items need a name and a version string or null`);
  const versions = task.context?.runtime_versions ?? {};
  const badVersion = Object.values(versions).find((version) => typeof version !== "string");
  if (badVersion !== undefined) problems.push(`${where}: context.runtime_versions values must be strings`);
}

function checkRequirementLinks(task, where, problems) {
  const requirements = task.requirements ?? {};
  const allIds = [...asList(requirements.functional), ...asList(requirements.non_functional), ...asList(requirements.business_rules)].map(
    (item) => item?.id,
  );
  const known = new Set(allIds);
  if (known.size !== allIds.length) problems.push(`${where}: requirement ids must be unique`);
  for (const criterion of asList(task.acceptance_criteria).filter(isPlainObject)) {
    const covered = asList(criterion.requirement_ids);
    if (covered.length === 0) problems.push(`${where}: ${criterion.id} covers no requirement`);
    covered.filter((id) => !known.has(id)).forEach((id) => problems.push(`${where}: ${criterion.id} names unknown requirement ${id}`));
  }
}

// Every criterion of a done task has a result, and none of them failed.
function checkResults(task, where, problems) {
  const isDone = task.tracking?.status === "done";
  for (const criterion of asList(task.acceptance_criteria).filter(isPlainObject)) {
    const result = criterion.result ?? null;
    if (result === null) {
      if (isDone) problems.push(`${where}: ${criterion.id} has no result, but the task is done`);
    } else if (!RESULT_STATUSES.includes(result.status)) {
      problems.push(`${where}: ${criterion.id} result status must be one of ${RESULT_STATUSES.join(", ")}`);
    } else if (isDone && result.status === "fail") {
      problems.push(`${where}: ${criterion.id} failed, but the task is done`);
    }
  }
}

function checkTracking(tracking, where, problems) {
  if (!ALL_STATUSES.includes(tracking.status)) problems.push(`${where}: bad status ${tracking.status}`);
  if (typeof tracking.execution_order !== "number") problems.push(`${where}: execution_order must be a number`);
  if (tracking.status === "blocked_owner" && !tracking.owner_required) problems.push(`${where}: blocked_owner needs owner_required true`);
  if (tracking.owner_required && !isClosedStatus(tracking.status)) {
    const human = tracking.human_intervention ?? {};
    if (!human.required || !human.reason || !human.action_required || !human.resume_condition) {
      problems.push(`${where}: owner task needs human_intervention required, reason, action_required, resume_condition`);
    }
  }
  if (tracking.status === "done") {
    // Historic done tasks may have no known date or commit (null, never invented); when present they must agree.
    const completedAt = tracking.timestamps?.completed_at ?? null;
    const expectedDate = completedAt ? String(completedAt).slice(0, 10) : null;
    if (tracking.done_date !== expectedDate) problems.push(`${where}: done_date must match timestamps.completed_at`);
    if (tracking.done_commit !== tracking.git?.completion_commit) problems.push(`${where}: done_commit must equal git.completion_commit`);
  } else if (tracking.timestamps?.completed_at || tracking.done_commit || tracking.done_date) {
    problems.push(`${where}: only done tasks may have completion data`);
  }
}

// Template values that no command sets and none reads; a task file keeps them as they are.
const FIXED_VALUES = [
  ["constraints.file_operations.allow_creation", true],
  ["constraints.file_operations.allow_modification", true],
  ["validation.expected_result", "all_required_checks_pass"],
];

function checkFixedValues(task, where, problems) {
  for (const [field, fixed] of FIXED_VALUES) {
    const value = field.split(".").reduce((node, key) => node?.[key], task);
    // a missing value is compareShape's problem
    if (value !== undefined && value !== fixed) problems.push(`${where}: ${field} must stay ${JSON.stringify(fixed)} (no command changes or reads it)`);
  }
}

function checkTask(template, config, entry, problems) {
  const task = entry.data;
  const where = `tasks/${entry.file}`;
  compareShape(template, task, where, problems);
  if (`${task.task_id}.json` !== entry.file) problems.push(`${where}: file name must be <task_id>.json`);
  if (!isSafeId(task.task_id)) problems.push(`${where}: task_id is not a safe file name`);
  if (!SOURCE_TYPES.includes(task.task?.source?.type)) problems.push(`${where}: bad source type ${task.task?.source?.type}`);
  if (task.schema_version !== template.schema_version) problems.push(`${where}: schema_version must be ${template.schema_version}`);
  if (task.tracking?.project_id !== config.project_id) problems.push(`${where}: tracking.project_id must be ${config.project_id}`);
  const placeholders = [];
  findPlaceholders(task, where, placeholders);
  placeholders.forEach((place) => problems.push(`${place}: unfilled {{placeholder}}`));
  checkTracking(task.tracking ?? {}, where, problems);
  checkStack(task, where, problems);
  checkRequirementLinks(task, where, problems);
  checkResults(task, where, problems);
  checkFixedValues(task, where, problems);
}

function checkConfig(paths, config, problems) {
  const missing = Object.keys(defaultConfig(paths.root, {})).filter((key) => !(key in config));
  missing.forEach((key) => problems.push(`config.json: missing key ${key}`));
  if (config.schema !== CONFIG_SCHEMA) problems.push(`config.json: schema must be ${CONFIG_SCHEMA}`);
  if (typeof config.project_id !== "string" || config.project_id === "") problems.push("config.json: project_id must be a non-empty string");
  problems.push(...configShapeProblems(config));
  if (!GIT_MODES.includes(config.git)) problems.push(`config.json: git must be one of ${GIT_MODES.join(", ")}`);
  else gitModeProblems(paths.root, config.git).forEach((problem) => problems.push(problem));
}

function checkGeneratedFiles(paths, config, tasks, problems) {
  const markdown = renderTasksMarkdown(config, tasks, nextPlannedBatch(paths));
  if ((markdown.match(/▶ RESUME HERE/g) ?? []).length !== 1) problems.push("TASKS.md needs exactly one resume marker");
  const stale = generatedFiles(paths, config).find((item) => !fs.existsSync(item.file) || normalizeLineEndings(fs.readFileSync(item.file, "utf8")) !== normalizeLineEndings(item.text));
  if (stale) problems.push("TASKS.md or tasks/index.json is out of date (run build)");
}

// Every problem `check` reports, and the number of tasks it looked at.
function projectProblems(paths, config) {
  const template = loadTemplate();
  const problems = [];
  checkConfig(paths, config, problems);
  const { entries, errors } = readTaskEntries(paths.tasks);
  problems.push(...errors);
  const ids = new Set();
  for (const entry of entries) {
    checkTask(template, config, entry, problems);
    if (ids.has(String(entry.data.task_id).toLowerCase())) problems.push(`duplicate task_id ${entry.data.task_id}`);
    ids.add(String(entry.data.task_id).toLowerCase());
  }
  problems.push(...dependencyProblems(entries));
  // The generated files are compared only once the tasks themselves are valid: rendering needs sound tracking data.
  if (problems.length === 0) checkGeneratedFiles(paths, config, entries.map((entry) => entry.data), problems);
  return { problems, taskCount: entries.length };
}

// A command that changes a task writes several files, one after the other. So problems found without the project lock are
// looked for once more with it, and only what is still there counts.
function settledProblems(paths) {
  const found = projectProblems(paths, loadConfig(paths));
  if (found.problems.length === 0) return found;
  const whenBusy = () => {
    console.error("note: the project lock was not free, so another run may still be writing: run check again when it has ended");
    return found;
  };
  try {
    return withProjectLock(paths.root, () => projectProblems(paths, loadConfig(paths)), whenBusy);
  } catch (error) {
    // a temp folder that is read-only, full or gone: the problems found are still worth telling
    console.error(`note: no second look with the project lock (${error.code ?? error.message})`);
    return found;
  }
}

function commandCheck(paths) {
  const { problems, taskCount } = settledProblems(paths);
  if (problems.length > 0) {
    problems.forEach((problem) => console.error(problem));
    console.error(`${problems.length} problem(s)`);
    process.exit(1);
  }
  console.log(`ok: ${taskCount} task(s) checked`);
}

// ---------- coverage ----------

// The requirement IDs of REQUIREMENTS.md, whatever the columns of their table: the first cell of each table row. A row
// with a cell that starts with "dropped:" is not live; hasRows tells a file of dropped rows from one without any ID.
function requirementIdsOf(markdown) {
  const live = new Set();
  let hasRows = false;
  for (const line of markdown.split(/\r?\n/)) {
    const [id, ...cells] = tableCellsOf(line) ?? [];
    if (!REQUIREMENT_ID.test(id ?? "")) continue;
    hasRows = true;
    if (!cells.some((cell) => DROPPED_CELL.test(cell))) live.add(id);
  }
  return { live, hasRows };
}

// Every requirement ID a task names: its requirement lists, its acceptance criteria's requirement_ids, and IDs cited
// in their descriptions (edge cases are cited there).
function referencedIdsOf(task) {
  const requirements = task.requirements ?? {};
  const texts = [
    ...asList(requirements.functional).map((item) => item?.id),
    ...asList(requirements.non_functional).map((item) => item?.id),
    ...asList(requirements.business_rules).map((item) => item?.id),
    ...asList(task.acceptance_criteria).flatMap((item) => [...asList(item?.requirement_ids), item?.description]),
  ];
  const ids = new Set();
  for (const text of texts) {
    if (typeof text !== "string") continue;
    for (const match of text.matchAll(REQUIREMENT_ID_IN_TEXT)) ids.add(match[0]);
  }
  return ids;
}

function commandCoverage(paths) {
  const requirementsPath = path.join(paths.dir, REQUIREMENTS_FILE);
  if (!fs.existsSync(requirementsPath)) fail(`${REQUIREMENTS_FILE} not found in ${paths.dir} (skill project-requirements)`);
  const { live: required, hasRows } = requirementIdsOf(fs.readFileSync(requirementsPath, "utf8"));
  const entries = loadTaskEntries(paths.tasks);
  const covered = new Set();
  const problems = hasRows ? [] : [NO_REQUIREMENT_ROWS];
  for (const entry of entries) {
    // A dropped task (`drop`, or older ones marked `set <id> done --note "dropped: <reason>"`) covers nothing.
    if (entry.data.tracking?.status === DROPPED_STATUS) continue;
    if (DROPPED_NOTE.test(entry.data.tracking?.execution_history?.resume_note ?? "")) continue;
    for (const id of referencedIdsOf(entry.data)) {
      covered.add(id);
      if (!required.has(id)) problems.push(`tasks/${entry.file}: names ${id}, which ${REQUIREMENTS_FILE} does not list (or lists as dropped)`);
    }
  }
  const batches = readBatches(paths);
  if (batches) problems.push(...batchProblems(batches, required));
  const withoutTask = [...required].filter((id) => !covered.has(id)).sort();
  const idsInState = (state) => new Set((batches ?? []).filter((batch) => batch.state === state).flatMap((batch) => batch.ids));
  const [planned, later] = [idsInState(PLANNED_BATCH), idsInState(LATER_BATCH)];
  const uncovered = withoutTask.filter((id) => !planned.has(id) && !later.has(id));
  const planHint = batches ? `, and no planned or later batch of ${PLAN_FILE}` : "";
  uncovered.forEach((id) => problems.push(`${id}: no task covers it${planHint}`));
  if (problems.length > 0) {
    problems.forEach((problem) => console.error(problem));
    console.error(`${problems.length} problem(s)`);
    process.exit(1);
  }
  if (!batches) return console.log(`ok: ${required.size} requirement(s) covered by ${entries.length} task(s)`);
  const plannedCount = withoutTask.filter((id) => planned.has(id)).length;
  const laterCount = withoutTask.length - plannedCount;
  console.log(
    `ok: ${required.size} requirement(s): ${required.size - withoutTask.length} covered by ${entries.length} task(s), `
      + `${plannedCount} in planned batches, ${laterCount} left for later`,
  );
}

// ---------- requirements: REQUIREMENTS.md checked on its own ----------

const TABLE_SEPARATOR_ROW = /^\|[\s|:-]+\|?$/;

function splitTableRow(line) {
  // `\|` is a pipe inside a cell, as in GitHub Markdown; an unescaped pipe, also inside backticks, ends the cell.
  const cells = line.replace(/^\|/, "").replace(/(?<!\\)\|$/, "").split(/(?<!\\)\|/);
  return cells.map((cell) => cell.replaceAll("\\|", "|").trim());
}

// The cells of a table row without bold and code marks, for `requirements` and `coverage` alike; null for a line that is
// no row or the line under a header.
function tableCellsOf(rawLine) {
  const line = rawLine.trim();
  if (!line.startsWith("|") || TABLE_SEPARATOR_ROW.test(line)) return null;
  return splitTableRow(line).map((cell) => cell.replace(/[*`]/g, "").trim());
}

// Which requirement table a header belongs to, by its columns (skill project-requirements); null for the
// assumption and open-question tables.
function tableKind(columns) {
  if (columns.includes("guards")) return "EC";
  if (columns.includes("target")) return "NFR";
  if (columns.includes("rule")) return "BR";
  if (columns.includes("requirement")) return "FR";
  return null;
}

// The columns of each requirement table in skill project-requirements, by the kind of its IDs.
const TABLE_COLUMNS = {
  FR: "ID, Requirement, Source, Verification",
  NFR: "ID, Category, Requirement, Target, Verification",
  BR: "ID, Rule, Source, Verification",
  EC: "ID, Case, Expected behaviour, Guards, Verification",
};

// Every row of the requirement tables (line number, table kind, ID and cells by column name), and the rows with a
// requirement ID that stand in no known table. A table that does not start with ID may only name requirements (a trace
// table), so its rows count as unknown only when no other table lists the ID.
function requirementRowsOf(markdown) {
  const rows = [];
  const unknownRows = [];
  let columns = null;
  markdown.split(/\r?\n/).forEach((rawLine, index) => {
    if (!rawLine.trim().startsWith("|")) columns = null;
    const cells = tableCellsOf(rawLine);
    if (!cells) return;
    const [id] = cells;
    if (id.toLowerCase() === "id") {
      columns = cells.map((cell) => cell.toLowerCase());
      return;
    }
    const kind = columns ? tableKind(columns) : null;
    if (!kind) {
      if (REQUIREMENT_ID.test(id)) unknownRows.push({ line: index + 1, id, startsWithId: columns !== null });
      return;
    }
    const byColumn = Object.fromEntries(columns.map((name, position) => [name, cells[position] ?? ""]));
    rows.push({ line: index + 1, kind, id, cells: byColumn });
  });
  const knownIds = new Set(rows.map((row) => row.id));
  return { rows, unknownRows: unknownRows.filter((row) => row.startsWithId || !knownIds.has(row.id)) };
}

function verificationProblem(cell) {
  const methods = cell.split(LIST_SEPARATOR).filter(Boolean);
  if (methods.length === 0) return "has no verification method";
  const unknown = methods.find((method) => !VERIFICATION_METHODS.includes(method));
  return unknown ? `verification "${unknown}" is not one of ${VERIFICATION_METHODS.join(", ")}` : null;
}

function requirementRowProblems(row, functionalIds) {
  const problems = [];
  const label = `${REQUIREMENTS_FILE}:${row.line}: ${row.id}`;
  if (!WELL_FORMED_ID.test(row.id) || !row.id.startsWith(`${row.kind}-`)) problems.push(`${label} is not a well-formed ${row.kind}-### ID`);
  if ("source" in row.cells && row.cells.source === "") problems.push(`${label} has no source`);
  // A dropped row keeps its ID and source; what it no longer promises is not checked.
  if (DROPPED_CELL.test(row.cells.verification ?? "")) return problems;
  const verification = verificationProblem(row.cells.verification ?? "");
  if (verification) problems.push(`${label} ${verification}`);
  if (row.kind === "NFR" && !HAS_DIGIT.test(row.cells.target)) problems.push(`${label} needs a measurable target (a number with its unit, or a named standard with its version)`);
  if (row.kind === "EC") problems.push(...guardProblems(row, label, functionalIds));
  return problems;
}

function guardProblems(row, label, functionalIds) {
  const guarded = row.cells.guards.match(FUNCTIONAL_ID) ?? [];
  if (guarded.length === 0) return [`${label} guards no functional requirement (name an FR-### in Guards)`];
  return guarded.filter((id) => !functionalIds.has(id)).map((id) => `${label} guards ${id}, which is not a row of ${REQUIREMENTS_FILE}`);
}

function commandRequirements(paths) {
  const requirementsPath = path.join(paths.dir, REQUIREMENTS_FILE);
  if (!fs.existsSync(requirementsPath)) fail(`${REQUIREMENTS_FILE} not found in ${paths.dir} (skill project-requirements)`);
  const { rows, unknownRows } = requirementRowsOf(fs.readFileSync(requirementsPath, "utf8"));
  const problems = unknownRows.map(({ line, id }) => {
    const kind = id.slice(0, id.indexOf("-"));
    return `${REQUIREMENTS_FILE}:${line}: ${id} is not checked, because its table is not known: a table of ${kind} rows needs the columns ${TABLE_COLUMNS[kind]}`;
  });
  if (rows.length === 0 && unknownRows.length === 0) problems.push(NO_REQUIREMENT_ROWS);
  const functionalIds = new Set(rows.filter((row) => row.kind === "FR").map((row) => row.id));
  const firstLineOfId = new Map();
  for (const row of rows) {
    if (firstLineOfId.has(row.id)) problems.push(`${REQUIREMENTS_FILE}:${row.line}: ${row.id} is already used on line ${firstLineOfId.get(row.id)}`);
    else firstLineOfId.set(row.id, row.line);
    problems.push(...requirementRowProblems(row, functionalIds));
  }
  if (problems.length > 0) {
    problems.forEach((problem) => console.error(problem));
    console.error(`${problems.length} problem(s)`);
    process.exit(1);
  }
  console.log(`ok: ${rows.length} requirement row(s) checked`);
}

// ---------- git modes ----------

function splitLines(text) {
  return text === "" ? [] : text.split(/(?<=\n)/);
}

function markedBlockIndex(lines) {
  const isMarker = (line) => line.trimEnd() === IGNORE_MARKER || line.trimEnd() === IGNORE_MARKER_JOINED;
  return lines.findIndex((line, index) => isMarker(line) && lines[index + 1]?.trimEnd() === IGNORE_PATTERN);
}

// latin1 is one character per byte, so a file in a Windows code page is written back as it was; the marker is ASCII.
function readIgnoreFile(filePath) {
  return fs.existsSync(filePath) ? fs.readFileSync(filePath, "latin1") : "";
}

function hasMarkedBlock(filePath) {
  if (!filePath) return false;
  return markedBlockIndex(splitLines(readIgnoreFile(filePath))) !== -1;
}

// Appends the marker and the ignore line, in the file's own line ending; returns true when the file changed.
function addMarkedBlock(filePath) {
  if (hasMarkedBlock(filePath)) return false;
  const text = readIgnoreFile(filePath);
  const startsAsUtf16 = text.startsWith("\xff\xfe") || text.startsWith("\xfe\xff");
  if (startsAsUtf16) fail(`${filePath} is UTF-16: save it as UTF-8, then run again`);
  const newline = text.includes("\r\n") ? "\r\n" : "\n";
  const needsSeparator = text !== "" && !text.endsWith("\n");
  const separator = needsSeparator ? newline : "";
  const marker = needsSeparator ? IGNORE_MARKER_JOINED : IGNORE_MARKER;
  writeThroughTemp(filePath, `${text}${separator}${marker}${newline}${IGNORE_PATTERN}${newline}`, "latin1");
  return true;
}

// Removes only the marker and the ignore line git-mode wrote; every other line stays as it was.
// A block that added a newline to an unterminated last line takes that newline back, so the file is restored byte for byte.
function removeMarkedBlock(filePath) {
  if (!hasMarkedBlock(filePath)) return false;
  const lines = splitLines(readIgnoreFile(filePath));
  const index = markedBlockIndex(lines);
  const wasJoined = lines[index].trimEnd() === IGNORE_MARKER_JOINED;
  const wasAtEnd = index + 2 === lines.length;
  lines.splice(index, 2);
  if (wasJoined && wasAtEnd && index > 0) lines[index - 1] = lines[index - 1].replace(/\r?\n$/, "");
  writeThroughTemp(filePath, lines.join(""), "latin1");
  return true;
}

function gitignoreFile(root) {
  return path.join(root, ".gitignore");
}

// Asked of git, not by comparing paths: a link or a short Windows name in the root would look like another folder.
function isGitTopLevel(root) {
  return findInRepository(root, ["rev-parse", "--show-prefix"]) === "";
}

// .git/info/exclude of the main repository: a linked worktree shares it through the common git dir.
// Null for a root below the git top level: the line matches only there, so for this project it is another project's line.
function excludeFile(root) {
  if (!isGitTopLevel(root)) return null;
  const commonDir = findInRepository(root, ["rev-parse", "--path-format=absolute", "--git-common-dir"]);
  if (!commonDir) return null;
  return path.join(path.resolve(commonDir), "info", "exclude");
}

function requireLocalModeRoot(root) {
  if (!findInRepository(root, ["rev-parse", "--show-toplevel"])) fail("git mode local needs a git repository");
  if (!isGitTopLevel(root)) fail("git mode local needs the project root to be the git top-level folder");
}

// Writes the marked line where the mode wants it and removes it from .gitignore otherwise; returns the files it changed.
// The shared exclude file is cleaned only when this project is switching away from local: in a linked worktree that file
// belongs to every worktree, so a project that never used local mode must not strip another worktree's line.
function applyGitMode(root, mode, previousMode) {
  if (mode === "local") requireLocalModeRoot(root);
  const changed = [];
  const gitignore = gitignoreFile(root);
  const exclude = excludeFile(root);
  if (mode === "ignored" ? addMarkedBlock(gitignore) : removeMarkedBlock(gitignore)) changed.push(gitignore);
  if (exclude && mode === "local" && addMarkedBlock(exclude)) changed.push(exclude);
  if (exclude && mode !== "local" && previousMode === "local" && removeMarkedBlock(exclude)) {
    changed.push(exclude);
    console.log("note: other worktrees of this repository share that exclude file; their local mode line is gone too");
  }
  return changed;
}

// Mode tracked with a rule of the user (in a .gitignore or the global excludes file) that keeps the records out of git.
function trackedModeProblems(root) {
  const file = `${IGNORE_PATTERN}config.json`;
  const isIgnored = runGit(root, ["check-ignore", "-q", "--no-index", "--", file]) !== null;
  if (!isIgnored) return [];
  const rule = runGit(root, ["check-ignore", "-v", "--no-index", "--", file])?.split("\t")[0];
  return [`git mode tracked, but git ignores ${file} by the rule ${rule}: change that rule, or run git-mode ignored or local`];
}

function gitModeProblems(root, mode) {
  const exclude = excludeFile(root);
  const inGitignore = hasMarkedBlock(gitignoreFile(root));
  const inExclude = hasMarkedBlock(exclude);
  if (mode === "tracked" && (inGitignore || inExclude)) return ["git mode tracked, but a tasks.mjs ignore line is present (run git-mode tracked)"];
  if (mode === "ignored" && (!inGitignore || inExclude)) return ["git mode ignored, but .gitignore does not hold the tasks.mjs line alone (run git-mode ignored)"];
  if (mode === "local" && !exclude) {
    // Another mode is offered only when git places the root below its top level: git may also just give no answer (not
    // installed, a folder of another owner), and switching to tracked then would let git see the private records later.
    const isBelowTopLevel = Boolean(runGit(root, ["rev-parse", "--show-prefix"]));
    return [isBelowTopLevel
      ? "git mode local, but the project root is not the git top-level folder (run git-mode tracked or ignored)"
      : "git mode local, but git gave no answer for the project root (run git status there to see why)"];
  }
  if (mode === "tracked") return trackedModeProblems(root);
  if (mode === "local" && (!inExclude || inGitignore)) return ["git mode local, but .git/info/exclude does not hold the tasks.mjs line alone (run git-mode local)"];
  return [];
}

// What the mode alone does not reach: ignoring does not untrack files git already tracks, and mode tracked does not undo
// an ignore rule of the user. Both are said, never changed silently.
function noteGitState(root, mode) {
  if (mode === "tracked") return trackedModeProblems(root).forEach((problem) => console.log(`note: ${problem}`));
  const tracked = runGit(root, ["ls-files", "--", PROJECT_SUBDIR.split(path.sep).join("/")]);
  if (tracked) console.log("note: files under .agents/project/ are already tracked; `git rm -r --cached .agents/project` stops tracking them");
}

function commandGitMode(paths, mode) {
  if (!GIT_MODES.includes(mode)) fail(`git mode must be one of ${GIT_MODES.join(", ")}`);
  const config = loadConfig(paths);
  // An explicit run is a repair: a non-local mode always removes the shared exclude line, even when config already says so.
  const changed = applyGitMode(paths.root, mode, mode === "local" ? config.git : "local");
  if (config.git !== mode) {
    config.git = mode;
    writeText(paths.config, toJsonText(config));
  }
  changed.forEach((file) => console.log(`updated ${shortPath(paths.root, file)}`));
  noteGitState(paths.root, mode);
  console.log(`git mode: ${mode}`);
}

// ---------- init ----------

// Creates every missing part of .agents/project/ and applies the git mode; existing files stay untouched.
function scaffold(paths, newConfig, options) {
  const created = [];
  const existing = fs.existsSync(paths.config) ? readJson(paths.config) : null;
  if (existing && options.git && existing.git !== options.git) {
    fail(`config.json says git mode ${existing.git}: use git-mode ${options.git} to switch`);
  }
  const sharedExcludeHasLine = hasMarkedBlock(excludeFile(paths.root));
  if (!existing && options.git && options.git !== "local" && sharedExcludeHasLine) {
    fail("the shared .git/info/exclude keeps .agents/project/ out of git (another worktree uses local mode): use --git local");
  }
  // A new project in a repo whose shared exclude file already holds the local line (the main repo or another worktree
  // uses local mode) defaults to local too; a "tracked" default would make init strip that line.
  const joinsLocalMode = !existing && !options.git && sharedExcludeHasLine;
  const config = existing ?? (joinsLocalMode ? { ...newConfig, git: "local" } : newConfig);
  // Refuse an impossible git mode before writing anything.
  if (config.git === "local") requireLocalModeRoot(paths.root);
  writeIfMissing(paths.config, toJsonText(config), created);
  fs.mkdirSync(paths.tasks, { recursive: true });
  writeIfMissing(paths.memoryIndex, MEMORY_INDEX_TEXT, created);
  const changed = applyGitMode(paths.root, config.git, existing?.git);
  return { config, created, changed, configExisted: existing !== null };
}

function reportChanges(root, created, changed) {
  created.forEach((file) => console.log(`created ${shortPath(root, file)}`));
  changed.forEach((file) => console.log(`updated ${shortPath(root, file)}`));
}

function commandInit(paths, options) {
  validateSetupOptions(options);
  const { config, created, changed } = scaffold(paths, defaultConfig(paths.root, options), options);
  generatedFiles(paths, config).forEach((item) => writeIfMissing(item.file, item.text, created));
  reportChanges(paths.root, created, changed);
  if (created.length === 0 && changed.length === 0) console.log("already set up: nothing changed");
  noteGitState(paths.root, config.git);
  console.log(`git mode: ${config.git}`);
}

// ---------- adopt: bring a handoffs project folder into the repo ----------

function configFromHandoffs(project, root, options) {
  const config = defaultConfig(root, options);
  return {
    ...config,
    project_id: project.project_id ?? config.project_id,
    title: options.title ?? project.title ?? config.title,
    prefix: options.prefix ?? project.prefix ?? config.prefix,
    target_projects: asList(project.target_projects ?? config.target_projects),
    stack: asList(project.stack ?? project.target_frameworks).map(toStackItem),
    runtime_versions: project.runtime_versions ?? legacyRuntimeVersions(project.sdk_version),
    background: project.background ?? "",
    technical: asList(project.technical),
    additional: asList(project.additional),
    allowed_packages: asList(project.allowed_packages),
    forbidden_packages: asList(project.forbidden_packages),
    restricted_paths: asList(project.restricted_paths),
    validation_commands: asList(project.validation_commands),
  };
}

function adoptConflicts(paths, entries, archiveFolder, archiveItems) {
  const taskTargets = entries.map((entry) => path.join(paths.tasks, `${entry.data.task_id}.json`));
  const archiveTargets = archiveItems.map((name) => path.join(archiveFolder, name));
  return [...taskTargets, ...archiveTargets].filter((target) => fs.existsSync(target));
}

// A handoffs project may order an open task before one it waits for. The open tasks then share out their own orders again,
// in the sequence in which `next` reaches them; tasks in a cycle come last, for `check` to report. Returns how many changed.
function orderByDependencies(tasks) {
  const waiting = tasks.filter((task) => !isClosedStatus(task.tracking.status)).sort(byOrder);
  const orders = waiting.map((task) => task.tracking.execution_order);
  if (!orders.every(Number.isFinite)) return 0;
  const openIds = new Set(waiting.map((task) => task.task_id));
  let changedCount = 0;
  for (const order of orders) {
    const ready = waiting.findIndex((task) => !task.tracking.depends_on.some((id) => openIds.has(id)));
    const [task] = waiting.splice(Math.max(ready, 0), 1);
    openIds.delete(task.task_id);
    if (task.tracking.execution_order !== order) changedCount += 1;
    task.tracking.execution_order = order;
  }
  return changedCount;
}

function commandAdopt(paths, sourceFolder, options) {
  validateSetupOptions(options);
  const source = path.resolve(sourceFolder);
  const sourceConfig = path.join(source, "project.json");
  if (!fs.existsSync(sourceConfig)) fail(`no project.json in ${source}`);
  const project = readJson(sourceConfig);
  // A handoffs project keeps its done tasks in tasks/done/ and the others in tasks/.
  const sourceTasks = path.join(source, "tasks");
  const doneEntries = loadTaskEntries(path.join(sourceTasks, "done"), "tasks/done").map((entry) => ({ ...entry, file: `done/${entry.file}` }));
  const entries = [...loadTaskEntries(sourceTasks), ...doneEntries];
  const seenIds = new Set();
  entries.forEach((entry) => {
    if (!isSafeId(entry.data.task_id)) fail(`${entry.file}: task_id is not a safe file name`);
    // Windows file names ignore case, so ids that differ only in case are the same id.
    const fileId = String(entry.data.task_id).toLowerCase();
    if (seenIds.has(fileId)) fail(`${entry.file}: duplicate task_id ${entry.data.task_id}`);
    seenIds.add(fileId);
  });
  const archiveItems = ADOPT_ARCHIVE_ITEMS.filter((name) => fs.existsSync(path.join(source, name)));
  // One archive folder per adopted project, so a second adopt never overwrites the first one's archive.
  const archiveFolder = path.join(paths.archive, path.basename(source));
  // Check every target before writing anything, so a conflict never leaves half an adopt.
  requireNoLostWork(loadTaskEntries(paths.tasks), entries);
  const conflicts = adoptConflicts(paths, entries, archiveFolder, archiveItems);
  if (conflicts.length > 0 && !options.force) fail(`${shortPath(paths.root, conflicts[0])} exists (use --force to overwrite)`);
  const reorderedCount = orderByDependencies(entries.map((entry) => entry.data));
  const { config, created, changed, configExisted } = scaffold(paths, configFromHandoffs(project, paths.root, options), options);
  for (const entry of entries) {
    reportDroppedTexts(entry.data);
    // Tasks are written as 2.3 (loadTaskEntries already migrated them) and belong to this project's id and root.
    entry.data.tracking.project_id = config.project_id;
    entry.data.context = { ...entry.data.context, repository_root: config.repository_root };
    writeText(path.join(paths.tasks, `${entry.data.task_id}.json`), toJsonText(entry.data));
  }
  for (const name of archiveItems) {
    fs.cpSync(path.join(source, name), path.join(archiveFolder, name), { recursive: true, force: true });
  }
  buildProject(paths, config);
  reportChanges(paths.root, created, changed);
  if (configExisted) console.log(`kept the existing config.json; the handoffs project.json is in archive/handoffs/${path.basename(source)}/`);
  console.log(`adopted ${entries.length} tasks and ${archiveItems.length} archive item(s) from ${source}`);
  // Folders such as research or scripts stay the owner's choice, as some are large.
  const copied = new Set([...ADOPT_ARCHIVE_ITEMS, "tasks", "TASKS.md"]);
  const left = fs.readdirSync(source).filter((name) => !copied.has(name)).sort();
  if (left.length > 0) console.log(`not copied: ${left.join(", ")}`);
  if (reorderedCount > 0) console.log(`${reorderedCount} open task(s) got another execution_order, so that each comes after what it depends on`);
  const { problems } = projectProblems(paths, config);
  if (problems.length > 0) console.log(`${problems.length} problem(s) left: run check`);
}

// ---------- template ----------

function commandTemplate(paths) {
  writeText(paths.templateCopy, toJsonText(loadFullTemplate()));
  console.log(`wrote ${shortPath(paths.root, paths.templateCopy)}`);
}

// ---------- command line ----------

function parseOptions(args) {
  const options = {};
  const positional = [];
  for (let index = 0; index < args.length; index += 1) {
    const arg = args[index];
    if (!arg.startsWith("--")) {
      positional.push(arg);
      continue;
    }
    const name = arg.slice(2);
    if (FLAG_OPTIONS.has(name)) options[name] = true;
    else if (!VALUE_OPTIONS.has(name)) fail(`unknown option ${arg}`);
    else if (args[index + 1] === undefined) fail(`${arg} needs a value`);
    else {
      options[name] = REPEATABLE_OPTIONS.has(name) ? [...(options[name] ?? []), args[index + 1]] : args[index + 1];
      index += 1;
    }
  }
  return { options, positional };
}

function requireCommandOptions(command, options) {
  const allowed = COMMAND_OPTIONS[command] ?? [];
  const foreign = Object.keys(options).filter((name) => name !== "root" && !allowed.includes(name));
  if (foreign.length > 0) fail(`${command} does not take ${foreign.map((name) => `--${name}`).join(", ")}`);
}

function requireCount(positional, count, usage) {
  if (positional.length !== count) fail(`usage: ${usage}`);
}

function main() {
  const [command, ...rest] = process.argv.slice(2);
  const { options, positional } = parseOptions(rest);
  const commands = {
    init: () => requireCount(positional, 0, "init [--title T] [--prefix P] [--git tracked|ignored|local]"),
    "git-mode": () => requireCount(positional, 1, "git-mode <tracked|ignored|local>"),
    import: () => requireCount(positional, 1, "import <rows.json> [--force]"),
    build: () => requireCount(positional, 0, "build"),
    add: () => requireCount(positional, 1, "add <task_id> --title T --objective O [options]"),
    edit: () => requireCount(positional, 1, "edit <task_id> [options]"),
    drop: () => requireCount(positional, 1, "drop <task_id> --reason text"),
    split: () => requireCount(positional, 2, "split <task_id> <rows.json>"),
    next: () => requireCount(positional, 0, "next"),
    show: () => requireCount(positional, 1, "show <task_id> [--full]"),
    set: () => requireCount(positional, 2, "set <task_id> <status> [options]"),
    check: () => requireCount(positional, 0, "check"),
    coverage: () => requireCount(positional, 0, "coverage"),
    requirements: () => requireCount(positional, 0, "requirements"),
    template: () => requireCount(positional, 0, "template"),
    adopt: () => requireCount(positional, 1, "adopt <handoffs project folder> [--git mode] [--force]"),
  };
  if (!Object.hasOwn(commands, command ?? "")) fail(USAGE);
  commands[command]();
  requireCommandOptions(command, options);
  const paths = projectPaths(resolveRoot(options));
  if (LOCKED_COMMANDS.has(command)) {
    return withProjectLock(paths.root, () => {
      if (TASK_WRITING_COMMANDS.has(command)) loadTaskEntries(paths.tasks);
      return runCommand(command, paths, positional, options);
    });
  }
  return runCommand(command, paths, positional, options);
}

function runCommand(command, paths, positional, options) {
  if (command === "init") return commandInit(paths, options);
  if (command === "git-mode") return commandGitMode(paths, positional[0]);
  if (command === "import") return commandImport(paths, positional[0], options.force === true);
  if (command === "build") return commandBuild(paths);
  if (command === "add") return commandAdd(paths, positional[0], options);
  if (command === "edit") return commandEdit(paths, positional[0], options);
  if (command === "drop") return commandDrop(paths, positional[0], options);
  if (command === "split") return commandSplit(paths, positional[0], positional[1]);
  if (command === "next") return commandNext(paths);
  if (command === "show") return commandShow(paths, positional[0], options.full === true);
  if (command === "set") return commandSet(paths, positional[0], positional[1], options);
  if (command === "check") return commandCheck(paths);
  if (command === "coverage") return commandCoverage(paths);
  if (command === "requirements") return commandRequirements(paths);
  if (command === "template") return commandTemplate(paths);
  return commandAdopt(paths, positional[0], options);
}

// Importing the file (in tests) must not run a command. Real paths on both sides, in any letter case: Node resolves the
// started file to its real path, so through a linked config folder the typed path differs and nothing would run.
function isStartedDirectly() {
  if (!process.argv[1]) return false;
  try {
    return fs.realpathSync(fileURLToPath(import.meta.url)).toLowerCase() === fs.realpathSync(process.argv[1]).toLowerCase();
  } catch {
    return false;
  }
}

if (isStartedDirectly()) main();

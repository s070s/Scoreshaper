#!/usr/bin/env node
// Gathers the decisions a project still waits for, from what is marked in its files. Read-only; Node 24, no
// dependencies.
//
//   node open-decisions.mjs [--repo <folder>] [--tasks <folder>] [--file <file>]... [--json]
//   node open-decisions.mjs ... --since <earlier --json output>     also: what is answered since, and what that unblocks
//
// Read are the task files (.agents/project/tasks, or --tasks) and the Markdown files of .agents/project, docs and the
// project folder itself; --file adds one more, such as a ledger or wip.md. An entry counts as open when it is
//   - a task with the status blocked_owner,
//   - an item or table row under a heading "Open questions" or "Open decisions",
//   - a line with OPEN:, DECISION NEEDED: or TBD, or an item "blocked (owner)" of a ledger,
//   - a table row whose cell says "owner decision", or "owner" in a Status or Route column (an audit registry),
// and it is answered when it is struck through, ticked [x], or says "Answered <date>: ..." (also decided, resolved,
// dropped). The same ID in two places is one decision; answered in one of them is answered.
import fs from 'node:fs';
import path from 'node:path';
import { parseArgs } from 'node:util';
import { findTaskFolder, gitFolders, readTaskFiles } from '../../progress-report/scripts/task-sources.mjs';

const EXIT_USAGE = 2;
const MAX_TEXT_CHARS = 300;
const PROJECT_FOLDER = path.join('.agents', 'project');
// tasks: read as task files; archive: closed work
const SKIPPED_FOLDERS = new Set(['tasks', 'archive', 'node_modules', '.git']);
// generated from the task files
const SKIPPED_FILES = new Set(['TASKS.md']);
const CLOSED_STATUSES = new Set(['done', 'dropped']);
const OPTIONS = {
  repo: { type: 'string' }, tasks: { type: 'string' }, file: { type: 'string', multiple: true },
  since: { type: 'string' }, json: { type: 'boolean' },
};

const HEADING = /^(#{1,6})\s+(.*)$/;
const OPEN_HEADING = /\bopen (?:questions?|decisions?)\b/i;
const LIST_ITEM = /^\s*(?:[-*+]|\d+[.)])\s+/;
const OPEN_MARK = /\b(?:OPEN(?: QUESTION| DECISION)?|DECISION NEEDED)\s*:|\bTBD\b/;
const LEDGER_MARK = /\b([A-Za-z][\w.]*(?:-[\w.]+)+):?\s+blocked \(owner\).*/;
const DECISION_CELL = /^(?:owner decision|open decision|open question|decision needed)$/i;
const OWNER_CELL = /^owner$/i;
const STATE_COLUMN = /^(?:route|status|state)$/i;
const ANSWER_COLUMN = /^(?:answer|decision)$/i;
const TABLE_RULE = /^\s*\|[\s|:-]+\|?\s*$/;
const ANSWERED = /~~|\[x\]|\b(?:answered|answer|decided|resolved|dropped)\b(?:\s*\(?\d{4}-\d{2}-\d{2}\)?)?\s*:\s*\S|\b(?:answered|decided|resolved|dropped)\s+\(?(?:\d{4}-\d{2}-\d{2}|D-?\d+)/i;
const LEADING_ID = /^[\s*~`[\]x]*([A-Z][A-Za-z0-9]*(?:-[A-Za-z0-9]+)*-\d+)\b/;
const ID_IN_TEXT = /\b[A-Z][A-Za-z0-9]*(?:-[A-Za-z0-9]+)*-\d+\b/g;

class UsageError extends Error {}

function withoutInlineCode(text) {
  return text.replace(/`[^`]*`/g, '');
}

function oneLine(text) {
  const joined = text.replace(/\s+/g, ' ').trim();
  return joined.length <= MAX_TEXT_CHARS ? joined : `${joined.slice(0, MAX_TEXT_CHARS)}...`;
}

// ---------- Markdown files ----------

// The blocks of a Markdown text: a list item or paragraph with its following lines, or one table row. Each is
// { line, text, cells, columns, isInOpenSection }; code blocks are left out.
function blocksOf(markdown) {
  const blocks = [];
  let openLevel = 0;
  let columns = null;
  let isInCode = false;
  let current = null;
  markdown.split(/\r?\n/).forEach((text, index) => {
    if (/^\s*(?:```|~~~)/.test(text)) isInCode = !isInCode;
    const heading = isInCode ? null : HEADING.exec(text);
    if (heading) {
      const level = heading[1].length;
      if (OPEN_HEADING.test(heading[2])) openLevel = level;
      else if (level <= openLevel) openLevel = 0;
    }
    const isTable = text.trimStart().startsWith('|');
    if (!isTable) columns = null;
    if (isInCode || heading || text.trim() === '' || TABLE_RULE.test(text)) {
      current = null;
      return;
    }
    const block = { line: index + 1, text: text.trim(), cells: null, columns, isInOpenSection: openLevel > 0 };
    if (isTable) {
      block.cells = text.trim().replace(/^\||\|$/g, '').split('|').map(cell => cell.trim());
      if (columns) blocks.push(block);
      else columns = block.cells;
      current = null;
      return;
    }
    if (current && !LIST_ITEM.test(text)) {
      current.text += ` ${block.text}`;
      return;
    }
    current = block;
    blocks.push(block);
  });
  return blocks;
}

function isOpenRow(block) {
  return block.cells.some((cell, index) => DECISION_CELL.test(cell) || (OWNER_CELL.test(cell) && STATE_COLUMN.test(block.columns[index] ?? '')));
}

function isMarkedOpen(block) {
  if (block.cells && isOpenRow(block)) return true;
  // in an open section every item and row counts, a sentence around them does not
  if (block.isInOpenSection && (block.cells || LIST_ITEM.test(block.text))) return true;
  const text = withoutInlineCode(block.text);
  return OPEN_MARK.test(text) || LEDGER_MARK.test(text);
}

function isAnswered(block) {
  if (ANSWERED.test(block.text)) return true;
  return Boolean(block.cells) && block.cells.some((cell, index) => cell !== '' && ANSWER_COLUMN.test(block.columns[index] ?? ''));
}

// One marked block as { id, text, source, isAnswered }.
function decisionFromBlock(block, source) {
  const ledger = LEDGER_MARK.exec(block.text);
  const text = ledger?.[0] ?? (block.cells ? block.cells.filter(Boolean).join(' | ') : block.text.replace(LIST_ITEM, ''));
  const id = ledger?.[1] ?? LEADING_ID.exec(text)?.[1] ?? null;
  return { id, text: oneLine(text), source: `${source}:${block.line}`, isAnswered: isAnswered(block) };
}

function markdownBelow(folder) {
  if (!fs.existsSync(folder)) return [];
  return fs.readdirSync(folder, { withFileTypes: true }).flatMap(entry => {
    const fullPath = path.join(folder, entry.name);
    if (entry.isDirectory()) return SKIPPED_FOLDERS.has(entry.name) ? [] : markdownBelow(fullPath);
    return entry.name.endsWith('.md') && !SKIPPED_FILES.has(entry.name) ? [fullPath] : [];
  });
}

function markdownFiles(repo, extraFiles) {
  const inRoot = fs.readdirSync(repo).filter(name => name.endsWith('.md')).map(name => path.join(repo, name));
  return [...new Set([...markdownBelow(path.join(repo, PROJECT_FOLDER)), ...markdownBelow(path.join(repo, 'docs')), ...inRoot, ...extraFiles])];
}

// The path from the project folder, or the full one for a file outside it.
function shortPath(repo, filePath) {
  const relative = path.relative(repo, filePath);
  return (relative.startsWith('..') || path.isAbsolute(relative) ? filePath : relative).split(path.sep).join('/');
}

function decisionsInFile(repo, filePath) {
  return blocksOf(fs.readFileSync(filePath, 'utf8')).filter(isMarkedOpen).map(block => decisionFromBlock(block, shortPath(repo, filePath)));
}

// ---------- task files ----------

function decisionFromTask(repo, { file, filePath }) {
  const { reason, action_required: action } = file.tracking.human_intervention ?? {};
  const text = [file.task?.title, reason, action].filter(Boolean).join(' | ');
  return { id: file.task_id, text: oneLine(text), source: shortPath(repo, filePath), isAnswered: false };
}

// ---------- one list ----------

// Entries with the same ID, or the same words, are one decision; it is answered when one of them is.
function mergeEntries(entries) {
  const byKey = new Map();
  for (const entry of entries) {
    const key = entry.id ?? entry.text.toLowerCase().replace(/[^\p{L}\p{N}]+/gu, ' ');
    const merged = byKey.get(key) ?? { id: entry.id, text: entry.text, sources: [], isAnswered: false };
    merged.sources.push(entry.source);
    merged.isAnswered ||= entry.isAnswered;
    byKey.set(key, merged);
  }
  return [...byKey.values()].filter(decision => !decision.isAnswered);
}

// The open tasks that name one of the IDs in their text.
function tasksNaming(openTasks, id) {
  return openTasks.filter(({ words }) => words.has(id)).map(({ file }) => file.task_id);
}

// The tasks that wait for these ones, directly or behind another.
function withDependents(openTasks, ids) {
  const waiting = new Set(ids);
  for (const id of waiting) {
    for (const { file } of openTasks) if ((file.tracking.depends_on ?? []).includes(id)) waiting.add(file.task_id);
  }
  return [...waiting];
}

// The open decisions, each { id, text, sources, waits }: documents first, then the tasks that wait for the owner. A task
// that names a listed decision waits for that one and is no decision of its own.
function gatherDecisions(options) {
  const files = markdownFiles(options.repo, options.files);
  const inDocuments = mergeEntries(files.flatMap(file => decisionsInFile(options.repo, file)));
  const openTasks = options.taskFolder ? readTaskFiles(options.taskFolder).files.filter(({ file }) => !CLOSED_STATUSES.has(file.tracking.status))
    .map(entry => ({ ...entry, words: new Set(JSON.stringify(entry.file).match(ID_IN_TEXT) ?? []) })) : [];
  const documentIds = inDocuments.map(decision => decision.id).filter(Boolean);
  const ownerTasks = openTasks.filter(({ file, words }) => file.tracking.status === 'blocked_owner' && !documentIds.some(id => words.has(id)));
  const inTasks = mergeEntries(ownerTasks.map(entry => decisionFromTask(options.repo, entry)));
  const decisions = [...inDocuments, ...inTasks].map(({ id, text, sources }) => {
    const named = id === null ? [] : tasksNaming(openTasks, id).filter(taskId => documentIds.includes(id) || taskId === id);
    return { id, text, sources, waits: withDependents(openTasks, named) };
  });
  const dependencies = Object.fromEntries(openTasks.map(({ file }) => [file.task_id, file.tracking.depends_on ?? []]));
  return { decisions, dependencies, documents: files.length, tasks: openTasks.length };
}

// ---------- after the answers ----------

const nameOf = decision => decision.id ?? decision.text;

function readEarlier(filePath) {
  try {
    const earlier = JSON.parse(fs.readFileSync(filePath, 'utf8').replace(/^\uFEFF/, ''));
    if (Array.isArray(earlier.decisions)) return earlier;
  } catch {
    // not JSON: the message below says what is needed
  }
  throw new UsageError(`--since ${filePath} is not the saved --json output of an earlier run`);
}

// What is answered since the earlier run and which tasks no longer wait for a decision, each with the open tasks it
// still comes after.
function changesSince(earlier, current) {
  const openNames = new Set(current.decisions.map(nameOf));
  const answered = earlier.decisions.filter(decision => !openNames.has(nameOf(decision)));
  const stillWaiting = new Set(current.decisions.flatMap(decision => decision.waits));
  const unblocked = [...new Set(answered.flatMap(decision => decision.waits))].filter(id => id in current.dependencies && !stillWaiting.has(id));
  return {
    answered: answered.map(nameOf),
    unblocked: unblocked.map(id => ({ id, after: current.dependencies[id].filter(dependency => dependency in current.dependencies) })),
  };
}

// ---------- output ----------

function decisionLines(decision, index) {
  const text = decision.id && !decision.text.startsWith(decision.id) ? `${decision.id} ${decision.text}` : decision.text;
  const waits = decision.waits.length > 0 ? decision.waits.join(', ') : 'nothing marked';
  return [`${index + 1}. ${text}`, `   source: ${decision.sources.join(', ')}; waits: ${waits}`];
}

function changeLines({ answered, unblocked }) {
  const names = unblocked.map(({ id, after }) => (after.length > 0 ? `${id} (after ${after.join(', ')})` : id));
  return [`answered now: ${answered.join(', ') || 'none'}`, `unblocked now: ${names.join(', ') || 'none'}`];
}

function reportText(report, changes) {
  const count = report.decisions.length === 0 ? 'no open decisions' : `${report.decisions.length} open decisions`;
  return [
    ...(changes ? changeLines(changes) : []),
    `${count} (${report.documents} documents and ${report.tasks} open tasks read)`,
    ...report.decisions.flatMap(decisionLines),
  ].join('\n');
}

// ---------- options ----------

function existingPath(name, value) {
  const fullPath = path.resolve(value);
  if (!fs.existsSync(fullPath)) throw new UsageError(`--${name} ${fullPath} does not exist`);
  return fullPath;
}

function readOptions(args) {
  let values;
  try {
    values = parseArgs({ args, options: OPTIONS }).values;
  } catch (error) {
    throw new UsageError(error.message.split('\n')[0]);
  }
  const repo = existingPath('repo', values.repo ?? '.');
  const checkouts = gitFolders(repo);
  return {
    repo,
    taskFolder: values.tasks ? existingPath('tasks', values.tasks) : findTaskFolder([repo, ...checkouts]),
    files: (values.file ?? []).map(file => existingPath('file', file)),
    earlier: values.since ? readEarlier(existingPath('since', values.since)) : null,
    json: Boolean(values.json),
  };
}

function main() {
  try {
    const options = readOptions(process.argv.slice(2));
    const report = gatherDecisions(options);
    const changes = options.earlier && changesSince(options.earlier, report);
    console.log(options.json ? JSON.stringify({ ...report, changes }) : reportText(report, changes));
  } catch (error) {
    console.error(`open-decisions: ${error.message.split('\n')[0]}`);
    process.exitCode = error instanceof UsageError ? EXIT_USAGE : 1;
  }
}

main();

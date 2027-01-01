// Working time of a project from the client's own session records, for progress.mjs. Of every record only the time
// stamps and the folder the session started in are used, never its text. Read-only.
//
// A session's time stamps become spans: stamps closer together than the idle limit belong to one span, a longer gap is
// idle time. A total is the length of all spans laid over each other, so parallel sessions count once.
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

// The config folder below which the client keeps its session records, or "none" when their place or shape is not known.
const RECORDS_FOLDER = 'projects';
const CONFIG_DIR_ENV = 'CLAUDE_CONFIG_DIR';
const CONFIG_DIR_DEFAULTS = '~/.claude'.split('|');
const DURATIONS_FILE = path.join(os.tmpdir(), 'claude', 'durations.jsonl');
// a record names its start folder in its first lines; the second size is for a record whose first line is long
const HEAD_SIZES = [64 * 1024, 2 * 1024 * 1024];
const NEW_LINE = 10;
const STAMP_KEY = '"timestamp"';
// lines longer than this are not read whole when their time stamp can be told from their first or last part
const LONG_LINE = 4096;
const HASH_LENGTH = 12;
const UUID_AT_END = /[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

// ---------- spans: [start, end] in milliseconds ----------

export function spansOf(stamps, idleMs) {
  const spans = [];
  for (const stamp of stamps.toSorted((left, right) => left - right)) {
    const last = spans.at(-1);
    if (last && stamp - last[1] <= idleMs) last[1] = stamp;
    else spans.push([stamp, stamp]);
  }
  return spans;
}

export function mergeSpans(spans) {
  const merged = [];
  for (const [start, end] of spans.toSorted((left, right) => left[0] - right[0])) {
    const last = merged.at(-1);
    if (last && start <= last[1]) last[1] = Math.max(last[1], end);
    else merged.push([start, end]);
  }
  return merged;
}

// The length of the spans between two times, each moment counted once.
export function lengthBetween(spans, from, to) {
  const clipped = spans.map(([start, end]) => [Math.max(start, from), Math.min(end, to)]).filter(([start, end]) => end > start);
  return mergeSpans(clipped).reduce((sum, [start, end]) => sum + end - start, 0);
}

// The moment at which the newest part of the spans begins: `share` of their time lies after it.
export function startOfNewest(spans, share) {
  const merged = mergeSpans(spans);
  let left = share * merged.reduce((sum, [start, end]) => sum + end - start, 0);
  for (const [start, end] of merged.toReversed()) {
    if (end - start >= left) return end - left;
    left -= end - start;
  }
  return merged[0]?.[0] ?? null;
}

// ---------- reading the records ----------

function parseLine(text) {
  try {
    const entry = JSON.parse(text);
    return entry && typeof entry === 'object' ? entry : null;
  } catch {
    // a line still being written, or a damaged one
    return null;
  }
}

// The folder a line names: each client writes it in another field.
function folderOf(entry) {
  const candidates = [entry.cwd, entry.payload?.cwd, entry.data?.context?.cwd, entry.data?.cwd];
  return candidates.find(value => typeof value === 'string' && value !== '') ?? null;
}

function readHead(filePath, size) {
  const descriptor = fs.openSync(filePath, 'r');
  try {
    const buffer = Buffer.alloc(size);
    return buffer.toString('utf8', 0, fs.readSync(descriptor, buffer, 0, size, 0));
  } finally {
    fs.closeSync(descriptor);
  }
}

function startFolder(filePath) {
  for (const size of HEAD_SIZES) {
    for (const line of readHead(filePath, size).split('\n')) {
      const entry = parseLine(line);
      const folder = entry && folderOf(entry);
      if (folder) return folder;
    }
  }
  return null;
}

// The time stamp of one line. Records reach gigabytes, nearly all of it in long lines, so a long line is not read whole
// when its own stamp is its first field, or when what follows its last stamp closes just one object (inside a text the
// key has backslashes, so it is never found there).
function stampOf(bytes) {
  if (bytes.length <= LONG_LINE) return Date.parse(parseLine(bytes.toString('utf8'))?.timestamp);
  const first = parseLine(`${/^\{"timestamp":"[^"\\]*"/.exec(bytes.toString('latin1', 0, 64))?.[0]}}`);
  if (first) return Date.parse(first.timestamp);
  const key = bytes.lastIndexOf(STAMP_KEY);
  if (key < 0) return NaN;
  const last = bytes.length - key <= LONG_LINE ? parseLine(`{${bytes.toString('utf8', key)}`) : null;
  return Date.parse((last ?? parseLine(bytes.toString('utf8')))?.timestamp);
}

// The time stamps of one record. The file is cut into lines as bytes: a record can be longer than one text may be.
function stampsOf(filePath) {
  const bytes = fs.readFileSync(filePath);
  const stamps = [];
  let start = 0;
  while (start < bytes.length) {
    const lineEnd = bytes.indexOf(NEW_LINE, start);
    const end = lineEnd < 0 ? bytes.length : lineEnd;
    const time = stampOf(bytes.subarray(start, end));
    if (!Number.isNaN(time)) stamps.push(time);
    start = end + 1;
  }
  return stamps;
}

function listFolder(folder) {
  try {
    return fs.readdirSync(folder, { withFileTypes: true });
  } catch {
    return [];
  }
}

function recordsBelow(folder) {
  return listFolder(folder).flatMap(entry => {
    const fullPath = path.join(folder, entry.name);
    if (entry.isDirectory()) return recordsBelow(fullPath);
    return entry.name.endsWith('.jsonl') ? [fullPath] : [];
  });
}

// ---------- where each client keeps them: { id, main, others } per session ----------

// projects/<start folder with every other character as "-">/<id>.jsonl, the session's helpers below <id>/
function projectRecords(root, folders) {
  const prefixes = folders.map(folder => path.resolve(folder).replace(/[^A-Za-z0-9]/g, '-').toLowerCase());
  const matching = listFolder(root).filter(entry => entry.isDirectory() && prefixes.some(prefix => entry.name.toLowerCase().startsWith(prefix)));
  return matching.flatMap(({ name }) => listFolder(path.join(root, name)).filter(entry => entry.isFile() && entry.name.endsWith('.jsonl')).map(entry => {
    const main = path.join(root, name, entry.name);
    const others = recordsBelow(main.slice(0, -'.jsonl'.length));
    return { id: path.basename(entry.name, '.jsonl'), main, others };
  }));
}

// session-state/<id>/events.jsonl
function stateRecords(root) {
  return listFolder(root).filter(entry => entry.isDirectory())
    .map(entry => ({ id: entry.name, main: path.join(root, entry.name, 'events.jsonl'), others: [] }))
    .filter(record => fs.existsSync(record.main));
}

// sessions/<year>/<month>/<day>/rollout-<time>-<id>.jsonl
function datedRecords(root) {
  return recordsBelow(root).map(main => {
    const name = path.basename(main, '.jsonl');
    return { id: UUID_AT_END.exec(name)?.[0] ?? name, main, others: [] };
  });
}

const RECORD_LISTS = { projects: projectRecords, 'session-state': stateRecords, sessions: datedRecords };

function expandConfigDir(template) {
  if (template.startsWith('~')) return path.join(os.homedir(), template.slice(1));
  const variable = /^\$(\w+)/.exec(template);
  if (!variable) return template;
  const value = process.env[variable[1]];
  return value ? path.join(value, template.slice(variable[0].length)) : null;
}

function configDir() {
  return process.env[CONFIG_DIR_ENV] || CONFIG_DIR_DEFAULTS.map(expandConfigDir).find(Boolean);
}

// One spelling per folder: the real path, forward slashes, lower case where the file system ignores the case.
function normalFolder(folder) {
  let real = path.resolve(folder);
  try {
    real = fs.realpathSync.native(real);
  } catch {
    // a folder deleted since: its written path is all there is
  }
  const slashed = real.split(path.sep).join('/');
  return process.platform === 'win32' ? slashed.toLowerCase() : slashed;
}

function isInside(folder, projectFolders) {
  const name = normalFolder(folder);
  return projectFolders.some(projectFolder => name === projectFolder || name.startsWith(`${projectFolder}/`));
}

function readSession(record, projectFolders) {
  const folder = startFolder(record.main);
  if (!folder || !isInside(folder, projectFolders)) return null;
  const stamps = [record.main, ...record.others].flatMap(stampsOf);
  return stamps.length > 0 ? { id: record.id, stamps } : null;
}

// The sessions that started in one of the project's folders: { known, sessions: [{ id, stamps }], unreadable }.
// known = false when this client's records have no place or shape we know.
export function readSessions(folders) {
  const listRecords = RECORD_LISTS[RECORDS_FOLDER];
  if (!listRecords) return { known: false, sessions: [], unreadable: 0 };
  const projectFolders = folders.map(normalFolder);
  const sessions = [];
  let unreadable = 0;
  for (const record of listRecords(path.join(configDir(), RECORDS_FOLDER), folders)) {
    try {
      const session = readSession(record, projectFolders);
      if (session) sessions.push(session);
    } catch {
      unreadable += 1;
    }
  }
  return { known: true, sessions, unreadable };
}

// ---------- measured runs ----------

// The runs heavy.mjs measured in the project's folders: [{ program, seconds, span }]. It names a project by a short hash
// of its folder (its projectHash function), and `at` is the end of the run.
export function readRuns(gitFolders) {
  const hashes = new Set(gitFolders.map(folder => crypto.createHash('sha256').update(folder.toLowerCase()).digest('hex').slice(0, HASH_LENGTH)));
  let text = '';
  try {
    text = fs.readFileSync(DURATIONS_FILE, 'utf8');
  } catch {
    return [];
  }
  return text.split('\n').map(parseLine)
    .filter(entry => entry && hashes.has(entry.projectHash) && entry.seconds > 0 && !Number.isNaN(Date.parse(entry.at)))
    .map(entry => ({ program: String(entry.program), seconds: entry.seconds, span: [Date.parse(entry.at) - entry.seconds * 1000, Date.parse(entry.at)] }));
}

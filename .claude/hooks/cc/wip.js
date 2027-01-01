'use strict';
// The session's wip memory file (<config dir>/projects/<project>/memory/wip.md), which stop.js checks and session-start.js
// names after a compaction, and the other notes of that folder that a session start names.
const fs = require('fs');
const path = require('path');
const paths = require('./paths');

// enough of a wip memory to hold its frontmatter
const WIP_HEAD_BYTES = 2048;
// the pending-cleanup note that skill session-closeout writes
const CLEANUP_NOTE = /^project-.*cleanup\.md$/i;
// a ledger of skill program-ledger: in quotes or backticks, else a path from a drive (C:/, /c/) or ~/ on, which may hold
// spaces (a Windows user name can), else one without spaces; of a Markdown link its target, of two paths on a line the one
const LEDGER_PATH = /\[[^\]\r\n]*\]\(<?([^()<>\r\n]+\.ledger\.md)|[`"']([^`"'\r\n]+\.ledger\.md)[`"']|(?<![\w.~\\/-])((?:[A-Za-z]:|\/[A-Za-z]|~)[\\/](?:(?!\s[\/~])[^`"'()<>|*:,;\r\n])*?\.ledger\.md)|([^\s`"'()<>|*]+\.ledger\.md)/;

// The project memory folder name: the Windows path with every non-alphanumeric character as '-'
// (<config dir>/projects/<slug>/memory/wip.md: the client's memory folder, which its rules name).
function projectSlug(directory) {
  return directory.replace(/\//g, '\\').replace(/[^A-Za-z0-9]/g, '-');
}

function samePath(first, second) {
  const normalize = value => (process.platform === 'win32' ? path.resolve(value).toLowerCase() : path.resolve(value));
  return normalize(first) === normalize(second);
}

// The session's project folder when the transcript is the client's own, <config dir>/projects/<project>/<id>.jsonl
// (Claude Code keeps the project's memory folder beside it, named after the folder the session was launched in);
// null for a transcript elsewhere, such as an adapter's stand-in written to the temp folder at each stop.
function nativeProjectDir(transcriptPath) {
  if (typeof transcriptPath !== 'string' || transcriptPath === '') return null;
  const projectDir = path.dirname(path.resolve(transcriptPath));
  return samePath(path.dirname(projectDir), path.join(paths.configDir(), 'projects')) ? projectDir : null;
}

// True when the wip memory's frontmatter names another session as the one that wrote it (originSessionId, where the
// client records one): a session that moved into another project's folder finds that project's own sessions' wip there.
function isOtherSessionsWip(wipFile, sessionId) {
  if (typeof sessionId !== 'string' || sessionId === '') return false;
  let head = '';
  try {
    const descriptor = fs.openSync(wipFile, 'r');
    try {
      const buffer = Buffer.alloc(WIP_HEAD_BYTES);
      head = buffer.toString('utf8', 0, fs.readSync(descriptor, buffer, 0, WIP_HEAD_BYTES, 0));
    } finally {
      fs.closeSync(descriptor);
    }
  } catch {
    return false;
  }
  const frontmatter = /^---\r?\n([\s\S]*?)\r?\n---/.exec(head.replace(/^﻿/, ''));
  const origin = frontmatter && /^\s*originSessionId:\s*["']?([^\s"'#]+)/m.exec(frontmatter[1]);
  return Boolean(origin) && origin[1] !== sessionId;
}

// The transcript's own project folder first (it holds the launch folder's memory even when cwd is a repo below it or
// no repo at all), then the folders derived from the given directories, unless another session wrote their wip.
// Returns { file, otherSession }, or null when there is none. otherSession: another session wrote the launch folder's
// wip, either an earlier one whose task this session took over or one that runs beside it, so the caller must not say
// that this session may delete it.
function findWipFile(transcriptPath, directories, sessionId) {
  const projectDir = nativeProjectDir(transcriptPath);
  const nativeWipFile = projectDir ? path.join(projectDir, 'memory', 'wip.md') : null;
  if (nativeWipFile && fs.existsSync(nativeWipFile)) return { file: nativeWipFile, otherSession: isOtherSessionsWip(nativeWipFile, sessionId) };
  const projectsDir = path.join(paths.configDir(), 'projects');
  const wipFiles = directories.map(directory => path.join(projectsDir, projectSlug(directory), 'memory', 'wip.md'));
  const file = wipFiles.find(wipFile => fs.existsSync(wipFile) && !isOtherSessionsWip(wipFile, sessionId));
  return file ? { file, otherSession: false } : null;
}

// The memory folders of the project, in the order of findWipFile.
function memoryFolders(transcriptPath, directories) {
  const projectsDir = path.join(paths.configDir(), 'projects');
  const projectDirs = [nativeProjectDir(transcriptPath), ...directories.map(directory => path.join(projectsDir, projectSlug(directory)))];
  return projectDirs.filter(Boolean).map(projectDir => path.join(projectDir, 'memory'));
}

// The project's pending-cleanup notes, from the first memory folder that holds any.
function findCleanupNotes(transcriptPath, directories) {
  for (const memoryDir of memoryFolders(transcriptPath, directories)) {
    let names = [];
    try { names = fs.readdirSync(memoryDir); } catch { /* no memory folder */ }
    const notes = names.filter(name => CLEANUP_NOTE.test(name)).sort();
    if (notes.length > 0) return notes.map(name => path.join(memoryDir, name));
  }
  return [];
}

// The path of the program ledger that the wip memory names, or null.
function ledgerNamedIn(wipFile) {
  try {
    const match = LEDGER_PATH.exec(fs.readFileSync(wipFile, 'utf8'));
    return match && match.slice(1).find(Boolean);
  } catch {
    return null;
  }
}

// The path of the program ledger that a wip memory of the project names, or null. A ledger goes from session to session, so
// another session's wip counts when this session was launched in one of the directories; after a move into another
// project's folder it does not (as in findWipFile).
function findLedger(transcriptPath, directories, sessionId) {
  const projectDir = nativeProjectDir(transcriptPath);
  const projectsDir = path.join(paths.configDir(), 'projects');
  const launchedHere = projectDir !== null && directories.some(directory => samePath(projectDir, path.join(projectsDir, projectSlug(directory))));
  for (const [index, memoryDir] of memoryFolders(transcriptPath, directories).entries()) {
    const wipFile = path.join(memoryDir, 'wip.md');
    const own = launchedHere || (projectDir !== null && index === 0);
    const ledger = own || !isOtherSessionsWip(wipFile, sessionId) ? ledgerNamedIn(wipFile) : null;
    if (ledger) return ledger;
  }
  return null;
}

module.exports = {
  findCleanupNotes,
  findLedger,
  findWipFile,
  nativeProjectDir,
};

'use strict';
// Reading git state: `git status --porcelain -z` entries and the dirty paths of a repo with their size and mtime,
// and where a session keeps its snapshot of them per repo.
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
const paths = require('./paths');
const proc = require('./proc');

// Longer than this and the hook's own time budget (session-start's 20 s) would leave no time for its other steps.
const GIT_STATUS_TIMEOUT_MS = 10000;

// Parses `git status --porcelain -z` output: NUL-separated "XY path" entries, unquoted;
// a rename or copy is followed by one extra entry holding the old path, which is skipped.
function parsePorcelainZ(text) {
  const entries = text.split('\0');
  const parsed = [];
  for (let index = 0; index < entries.length; index++) {
    const entry = entries[index];
    // the branch line of --branch is no path
    if (entry.length < 4 || entry.startsWith('## ')) continue;
    const state = entry.slice(0, 2);
    parsed.push({ state, filePath: entry.slice(3) });
    if (/[RC]/.test(state)) index++;
  }
  return parsed;
}

// True when git failed only because there is no repository to ask: outside one, in a bare one or inside .git. Any
// other failure is git's own (another owner's repo, a damaged index). The words are git's untranslated ones (LC_ALL=C).
function isNoRepository(result) {
  return result.status === 128 && /not a git repository|must be run in a work tree/.test(result.stderr);
}

// Dirty paths of the whole repo cwd is in (not only below cwd): status plus size and mtime, so a re-edited file
// differs from its snapshot. -uall lists each untracked file, so an edit inside an untracked folder is seen too.
// The paths are relative to the top level whatever the cwd, so snapshots taken in different subfolders compare.
// null when git failed or timed out: an empty result would pass for "nothing dirty" as a snapshot or at stop.
function dirtySignatures(cwd, topLevel) {
  const snapshot = statusSnapshot(cwd, topLevel);
  return snapshot && snapshot.signatures;
}

// { signatures: as dirtySignatures, branchLine: the "## ..." line of git status -sb } from one run, or null.
function statusSnapshot(cwd, topLevel) {
  // GIT_OPTIONAL_LOCKS=0: a read-only status must not take index.lock away from the user's own git commands
  const status = proc.run('git', ['-C', cwd, 'status', '--porcelain', '-z', '--branch', '-uall'],
    { env: { ...process.env, GIT_OPTIONAL_LOCKS: '0' }, timeout: GIT_STATUS_TIMEOUT_MS });
  if (status.status !== 0 || status.errorCode) return null;
  const signatures = {};
  for (const { state, filePath } of parsePorcelainZ(status.stdout)) {
    let fileState = '';
    try {
      const stats = fs.statSync(path.join(topLevel, filePath.replace(/\/$/, '')));
      fileState = `${stats.size}:${stats.mtimeMs}`;
    } catch {
      // deleted or unreadable: the status alone identifies it
    }
    signatures[filePath] = `${state}|${fileState}`;
  }
  const first = status.stdout.split('\0')[0];
  return { signatures, branchLine: first.startsWith('## ') ? first : null };
}

// Hex characters of the top level's hash in a snapshot file name: enough to tell a session's repos apart.
const TOP_LEVEL_HASH_LENGTH = 12;

// The session's snapshot of one repo: session-<id>-<hash of the top level>.snapshot beside the start file, so a
// session that works in several repos keeps one baseline per repo. Paths compare case-insensitively on Windows.
function repoSnapshotFilePath(sessionId, topLevel) {
  const sessionSnapshot = paths.snapshotFilePath(sessionId);
  if (!sessionSnapshot) return null;
  const resolved = path.resolve(topLevel);
  const key = process.platform === 'win32' ? resolved.toLowerCase() : resolved;
  const hash = crypto.createHash('sha256').update(key).digest('hex').slice(0, TOP_LEVEL_HASH_LENGTH);
  return sessionSnapshot.replace(/\.snapshot$/, `-${hash}.snapshot`);
}

module.exports = {
  dirtySignatures,
  isNoRepository,
  repoSnapshotFilePath,
  statusSnapshot,
};

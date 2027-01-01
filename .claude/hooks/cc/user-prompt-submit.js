'use strict';
// UserPromptSubmit (a client without hook events runs it from its plugin per prompt): one line with the local time and
// the time since the session started, plus the busy orphans sweep.js queued since the last prompt.
const fs = require('fs');
const lib = require('./boot').loadLib('user-prompt-submit', 'context');

// older entries may name processes that have exited (or PIDs reused) since
const BUSY_REPORT_MAX_AGE_MS = 60 * 60 * 1000;
const BYPASS_MODE = 'bypassPermissions';
const BYPASS_NOTE = 'mode bypassPermissions\n';

// The queue is taken by renaming it to a name of this process first, then read and deleted: a sweep that writes a new
// queue meanwhile creates a fresh file, which this prompt neither reads nor deletes. (The name matches the sweep's
// 7-day cleanup of leftover busy-orphans temp files.)
function takeBusyReports() {
  let reports = [];
  const taken = `${lib.BUSY_ORPHANS_FILE}.${process.pid}.tmp`;
  try {
    fs.renameSync(lib.BUSY_ORPHANS_FILE, taken);
  } catch {
    return [];
  }
  // an unshown queue (too old or unreadable) must not leave its processes marked as reported: the next sweep reports
  // them again
  try {
    const fresh = Date.now() - fs.statSync(taken).mtimeMs < BUSY_REPORT_MAX_AGE_MS;
    if (fresh) reports = JSON.parse(fs.readFileSync(taken, 'utf8'));
    else fs.rmSync(lib.SEEN_BUSY_FILE, { force: true });
  } catch {
    fs.rmSync(lib.SEEN_BUSY_FILE, { force: true });
  }
  try {
    fs.rmSync(taken, { force: true });
  } catch {
    // the reports are read; the sweep removes the leftover file after 7 days
  }
  return Array.isArray(reports) ? reports : [];
}

// The session's start in epoch seconds, or now. A start file that is missing or was read and holds no time is written;
// one that cannot be read (a virus scanner's lock) may hold the real start and stays.
function startSecondsOf(startFile, nowSeconds) {
  const stored = lib.readStartSeconds(startFile);
  if (stored !== null) return stored;
  try {
    fs.readFileSync(startFile);
  } catch (error) {
    if (error.code !== 'ENOENT') return nowSeconds;
  }
  lib.tryWriteFile('user-prompt-submit', startFile, String(nowSeconds));
  return nowSeconds;
}

lib.main('user-prompt-submit', input => {
  const now = new Date();
  const nowSeconds = Math.floor(now.getTime() / 1000);
  const sessionId = lib.field(input, 'session_id');
  const startFile = lib.startFilePath(sessionId);
  // a session in use keeps its files from the sweep's cleanup of files untouched for 7 days
  lib.touchSessionFiles(sessionId);
  const startSeconds = startFile ? startSecondsOf(startFile, nowSeconds) : nowSeconds;
  const elapsedSeconds = Math.max(0, nowSeconds - startSeconds);
  lib.writeOut(`now ${lib.localIso(now)} | elapsed ${lib.formatDuration(elapsedSeconds)}\n`);
  // the global rules explain this line: ask-first items count as approved while it shows
  if (lib.field(input, 'permission_mode') === BYPASS_MODE) lib.writeOut(BYPASS_NOTE);
  const reports = takeBusyReports();
  if (reports.length > 0) lib.writeOut(`${lib.formatBusyReports(reports)}\n`);
});

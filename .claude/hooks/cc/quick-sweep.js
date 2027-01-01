'use strict';
// The quick sweep of shell calls: at most every few minutes, one shell call starts a detached orphans-only sweep run
// (sweep.js --orphans), so stale find.exe from killed commands, other agents or scripts are stopped during a long
// session too. Deciding takes one file create or one stat, so no shell call pays a hook process for it: the Copilot and
// Codex adapters and the OpenCode plugin call quickRunDue() in their own process and start the run themselves, and
// Claude Code's pre-bash.js calls startOrphansRunIfDue() (audit3 Z1-01, L4-03).
// Node built-ins only at load time; paths.js (which reads client.json) loads at the first claim, so a broken client.json
// costs only the sweep, never the caller.
const childProcess = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');

const QUICK_INTERVAL_MS = 5 * 60 * 1000;
const MARKER_NAME = 'sweep.last';
const SWEEP_SCRIPT = path.join(__dirname, 'sweep.js');
const ORPHANS_ARGS = ['--orphans'];

function markerFile() {
  const paths = require('./paths');
  paths.ensureTempDir();
  return path.join(paths.TEMP_DIR, MARKER_NAME);
}

// The marker's status while it is younger than the interval, else null.
function recentStats(marker) {
  try {
    const stats = fs.statSync(marker);
    return Date.now() - stats.mtimeMs < QUICK_INTERVAL_MS ? stats : null;
  } catch {
    return null;
  }
}

function createMarker(marker) {
  try {
    fs.writeFileSync(marker, '', { flag: 'wx' });
    return true;
  } catch {
    return false;
  }
}

// Parallel shell calls claim at the same moment: only the one that creates the marker file starts a run.
// An outdated marker goes to whoever renames it away first.
function claimQuickRun() {
  const marker = markerFile();
  if (createMarker(marker)) return true;
  if (recentStats(marker)) return false;
  const claimed = `${marker}.${process.pid}`;
  try {
    fs.renameSync(marker, claimed);
  } catch {
    return false;
  }
  const others = recentStats(claimed);
  fs.rmSync(claimed, { force: true });
  if (!others) return createMarker(marker);
  // another call claimed in between: its marker goes back with its time. Not by renaming, which would replace the
  // marker a third call may have made meanwhile.
  if (createMarker(marker)) fs.utimesSync(marker, others.atime, others.mtime);
  return false;
}

// True when this call claimed the interval's run, so the caller starts `sweep.js --orphans` detached. Never throws: a
// failure only skips this round. Tests set AGENT_SWEEP_NO_CHILD=1 to check the claim without a detached run that could
// outlive their temp folder.
function quickRunDue() {
  try {
    return claimQuickRun() && process.env.AGENT_SWEEP_NO_CHILD !== '1';
  } catch {
    return false;
  }
}

// For pre-bash.js (Claude Code): starts the orphans-only run when this call claimed the interval. Never throws and never
// waits for the run.
function startOrphansRunIfDue() {
  try {
    if (!quickRunDue()) return;
    const child = childProcess.spawn(process.execPath, [SWEEP_SCRIPT, ...ORPHANS_ARGS], {
      // not the project folder: Windows refuses to delete a folder that is a running program's working folder; and not
      // the temp folder, where Windows might find a stray pwsh.exe first
      cwd: os.homedir(), detached: true, stdio: 'ignore', windowsHide: true,
    });
    child.on('error', () => {});
    child.unref();
  } catch {
    // the next shell call after the interval tries again
  }
}

module.exports = { quickRunDue, startOrphansRunIfDue };

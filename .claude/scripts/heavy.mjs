// Runs one CPU-heavy job (build, test suite, browser, benchmark) the way the rules ask, with no reasoning needed:
// waits for a free heavy slot and a calm PC, runs at below-normal priority, writes the full output to a log in
// <temp>/claude/logs and prints only a short summary. Usage:
//   node ~/.claude/scripts/heavy.mjs [--pwsh] [--cache] [--gate] -- <command>
// --pwsh runs the command in PowerShell 7; otherwise it runs in Git Bash with pipefail, so a test run piped into tail
// keeps its failure (leave the pipe out: the full log is kept). Exit code: the command's own, 75 when no
// slot came free within the wait limit, 2 for a usage error (no --, an unknown option), 70 for an internal heavy.mjs
// error (not the job's), 127 when the shell could not be started.
// --cache (test suites and gates only, never benchmarks or flake reruns): when the cwd is inside a git checkout with
// no uncommitted or untracked files, a pass (exit 0) is stored under the checkout's tree hash, the cwd inside it and
// the command; the same command on the same clean tree within CACHE_MAX_AGE_MS then prints the stored result again
// without running. The same code, already tested, is not tested twice (implementer, reviewer, landing gate). The tree
// hash describes the checkout around the cwd only: start heavy.mjs in the folder under test. The cache is off, with the
// reason printed, in a folder git ignores and for a command that works in a folder outside the checkout or that git
// ignores (cd, git -C, npm --prefix), or names a path in another checkout (a submodule belongs to this one, and a path
// behind an ignored link, such as a linked node_modules, does not count). The files the command names
// (outside the checkout or ignored ones too) are hashed with the pass: after a change of one the command runs again. What
// those files load, and a folder named outside the checkout, stay unseen. HEAVY_NO_CACHE=1 runs the command whatever is
// stored. A failure of a --cache run removes the stored pass of the same tree, cwd and command.
// --gate (landing gates, full suites, e2e): waits ahead of every job without it and up to MAX_GATE_WAIT_MS; a job
// already running keeps its slot. Every waiting job prints its place in line.
// The CPU check ("a calm PC") applies only while no other heavy job runs: a running heavy job's own load would otherwise
// keep every further slot shut, and the slot count already limits how many heavy jobs run at once. The free-RAM floor
// applies only while another heavy job runs: it exists to stop heavy jobs stacking; with none running, waiting cannot
// free the RAM the user's own programs hold, so a lone job below the floor runs and says so.
// When the process that started heavy.mjs has gone (TaskStop on Windows ends only the outer shell), heavy.mjs ends its
// job's whole tree and exits; while waiting for a slot it just leaves the line. SIGINT, SIGTERM and SIGHUP do the same.
// Each says so in one "heavy: stopped" line, in the output and at the end of the log. A caller that does not answer even
// at the start is not watched, which a note says.
// The slot count is PC-wide: each agent client keeps its slot locks in its own temp folder, so heavy.mjs also counts
// the heavy.mjs jobs of every other client in the process list (by script name; its own parent chain left out, so a
// heavy job that runs heavy.mjs again never waits for itself). Every heavy.mjs ranks all jobs by process start time,
// so all of them agree on which jobs hold the slots. A heavy.mjs started inside a running heavy job (found through its
// parent chain, or HEAVY_PARENT_PID, which heavy.mjs sets for its job) runs in that job's slot at once, and nobody
// counts it as a job of its own. Where the parent chain breaks, only its own client knows (its lock names the outer
// heavy.mjs); another client then counts two jobs, which costs a needless wait, never a job too many.
import { spawn, spawnSync } from 'node:child_process';
import crypto from 'node:crypto';
import { createRequire } from 'node:module';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { StringDecoder } from 'node:string_decoder';
import { fileURLToPath } from 'node:url';
import { bashCommand, killProcessTree } from './git-bash.mjs';

const require = createRequire(import.meta.url);
const HOOKS_DIR = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'hooks', 'cc');
const lib = require(path.join(HOOKS_DIR, 'lib.js'));
const { CONTROL_CHARACTER_PATTERN, UTF8_OUTPUT } = require(path.join(HOOKS_DIR, 'procscan.js'));

// A number from the environment (0 included), else the fallback.
function numberFromEnvironment(name, fallback) {
  const value = Number(process.env[name]);
  return process.env[name] && Number.isFinite(value) ? value : fallback;
}

// Without a PC profile, assume the safest values install.ps1 would ever pick.
const FALLBACK_HEAVY_SLOTS = 1;
const FALLBACK_RAM_FLOOR_GB = 2;
const CPU_SAMPLE_MS = 1000;
// Overridable so tests need not wait minutes, nor depend on how busy the test machine is.
const CPU_BUSY_LIMIT_PERCENT = numberFromEnvironment('HEAVY_CPU_LIMIT_PERCENT', 70);
const POLL_MS = numberFromEnvironment('HEAVY_POLL_MS', 30 * 1000);
const MAX_WAIT_MS = numberFromEnvironment('HEAVY_MAX_WAIT_MS', 5 * 60 * 1000);
// --gate (a landing gate, full suite or e2e run whose result the work waits on): it goes ahead of every waiting job
// without --gate and waits this long for a slot, so scoped runs cannot starve it into exit 75
const MAX_GATE_WAIT_MS = numberFromEnvironment('HEAVY_GATE_MAX_WAIT_MS', 30 * 60 * 1000);
// --cache: the commands that change the folder the rest of a command line runs in
const CHANGE_FOLDER_COMMANDS = new Set(['cd', 'chdir', 'pushd', 'set-location', 'sl', 'push-location']);
const RETURN_FOLDER_COMMANDS = new Set(['popd', 'pop-location']);
// options whose value is the folder a program works in (git -C, npm --prefix, yarn --cwd, pnpm --dir, uv --directory,
// env --chdir)
const FOLDER_OPTIONS = new Set(['-C', '--prefix', '--cwd', '--dir', '--directory', '--chdir']);
// words before a command that leave it the command of its line (NAME=value words too)
const SHELL_KEYWORDS = new Set(['{', '!', 'if', 'then', 'elif', 'else', 'while', 'until', 'do', 'time']);
const ASSIGNMENT_WORD = /^[A-Za-z_]\w*=/;
// bash -c, bash -lc, pwsh -Command, cmd /c (//c in Git Bash): the next word is a command line of its own
const SHELL_COMMAND_OPTION = /^(?:-\w*c|-command|\/{1,2}c)$/i;
// the ones whose command line keeps a backslash as a path separator, as pwsh -c does
const WINDOWS_COMMAND_OPTION = /^(?:-command|\/{1,2}c)$/i;
const POWERSHELL_PROGRAM = /(?:^|[\\/])(?:pwsh|powershell)(?:\.exe)?$/i;
// grep and rg read -c as "count the matches": the word after it is their pattern
const MATCH_COUNTING_PROGRAM = /(?:^|[\\/])(?:[efr]?grep|rg)(?:\.exe)?$/;
// this client's skills folder, for one client not in its config dir; in double quotes, since a config dir moved by the
// client's variable can hold an apostrophe and no Windows path holds a double quote
const SKILLS_DIR = "$HOME/.claude/tailor-agents/skills";
// spawnSync stops a child whose output passes 1 MB: the file list of a big repo needs more
const GIT_LIST_MAX_BYTES = 512 * 1024 * 1024;
const NO_SLOT_EXIT_CODE = 75;
// the caller (the process that started heavy.mjs) ended: checked this often, ends with the code a hang-up gives
const PARENT_POLL_MS = numberFromEnvironment('HEAVY_PARENT_POLL_MS', 3000);
const PARENT_GONE_EXIT_CODE = 129;
// noted at the start, as in land.mjs: Git Bash and other shells can leave a script with a parent that has ended already
const PARENT_GONE_AT_START = parentGone();
const USAGE_EXIT_CODE = 2;
const INTERNAL_ERROR_EXIT_CODE = 70;
// what shells return for a command they cannot find
const START_FAILED_EXIT_CODE = 127;
// what a shell returns for a program that wrote into a closed pipe (SIGPIPE)
const CLOSED_PIPE_EXIT_CODE = 141;
const KNOWN_OPTIONS = ['--pwsh', '--cache', '--gate'];
const USAGE_TEXT = 'usage: node heavy.mjs [--pwsh] [--cache] [--gate] -- <command>';
const CACHE_DIR = path.join(lib.TEMP_DIR, 'heavy-cache');
const HOUR_MS = 60 * 60 * 1000;
// A day: long enough for the review and the landing of one task, short enough that a date-dependent test runs again.
const CACHE_MAX_AGE_MS = numberFromEnvironment('HEAVY_CACHE_MAX_AGE_MS', 24 * HOUR_MS);
const CACHE_KEY_LENGTH = 32;
// a bigger file that a command names (a program, a disk image) counts by its size and time, not by its content
const MAX_HASHED_FILE_BYTES = 16 * 1024 * 1024;
const GIT_TIMEOUT_MS = 30000;
// A lock's stored owner start time and the one Windows reports differ by the moment node needs to start up, which
// an antivirus scan of node.exe can stretch to many seconds; a reused PID would also need a node started this close.
const START_TIME_TOLERANCE_MS = 30000;
const START_TIME_TIMEOUT_MS = 15000;
const TAIL_LINES = 20;
// a pass prints only the end of the tail: the runner's summary lines carry its facts
const PASS_TAIL_LINES = 10;
const MAX_TAIL_LINE_LENGTH = 400;
// how long leaving waits for the log's last writes
const LOG_END_WAIT_MS = 500;
// how long a job's output pipes may stay open after its shell exited
const PIPE_DRAIN_MS = 2000;
const BYTES_PER_GB = 1024 ** 3;
const LOCK_DIR = path.join(lib.TEMP_DIR, 'heavy');
const LOCK_SUFFIX = '.lock';
const LOCK_TEMP_SUFFIX = '.tmp';
// a lock change wakes a waiting run after this pause, so a burst of changes costs one check
const LOCK_CHANGE_DEBOUNCE_MS = 200;
const RENAME_ATTEMPTS = 10;
const RENAME_RETRY_MS = 50;
const RENAME_RETRY_CODES = ['EPERM', 'EBUSY', 'EACCES'];
const LOG_DIR = path.join(lib.TEMP_DIR, 'logs');
const DURATIONS_FILE = path.join(lib.TEMP_DIR, 'durations.jsonl');
// durations.jsonl keeps the last lines only; each names the program and short hashes of the command line and the
// project folder.
const MAX_DURATION_LINES = 2000;
const DURATION_TRIM_SLACK_LINES = 500;
const DURATIONS_LOCK_WAIT_MS = 2000;
const DURATIONS_LOCK_RETRY_MS = 20;
const DURATIONS_LOCK_STALE_MS = 10000;
const SHORT_HASH_LENGTH = 12;
// a longer first word is cut: a file name has at most 255 characters
const MAX_PROGRAM_NAME_LENGTH = 40;
const PROCESS_LIST_TIMEOUT_MS = 15000;
const PROCESS_LIST_MAX_BYTES = 64 * 1024 * 1024;
// Starts each PowerShell helper of heavy.mjs, so another heavy.mjs never takes a helper for a running job.
const HELPER_MARKER = '$heavyHelper = 1';
// heavy.mjs as the script of a node process, from any folder (each client runs its own copy)
const HEAVY_SCRIPT_PATTERN = /(?:^|[\\/])heavy\.mjs$/i;
// a heavy.mjs whose child is one of these (not a helper) runs its job
const JOB_SHELL_NAMES = new Set(['bash.exe', 'pwsh.exe', 'powershell.exe']);
// node options whose value is the next word (unless written as --option=value), so that word is not the script
const NODE_OPTIONS_WITH_VALUE = new Set(['-r', '--require', '--import', '--loader', '--experimental-loader', '-C', '--conditions']);
// set for the job, so a heavy.mjs inside it knows it runs in this job's slot even where the parent chain breaks
const PARENT_PID_VARIABLE = 'HEAVY_PARENT_PID';
// a lock owner liveLocks could not look up: its lock is kept, since a needless wait beats two jobs in one slot
const OWNER_UNKNOWN = 'unknown';
// command lines only of the programs the check reads them from, so the list stays small. In UTF-8: the console's code
// page turns an arrow or a bullet of a command line into a control character and a curly quote into a plain one, which
// break the JSON.
const PROCESS_LIST_SCRIPT = [
  HELPER_MARKER,
  UTF8_OUTPUT,
  // an error would otherwise be printed and passed over, and the cut-off list end with exit 0
  "$ErrorActionPreference = 'Stop'",
  "$list = @(Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,Name,CommandLine,CreationDate,SessionId | ForEach-Object { [pscustomobject]@{ i = $_.ProcessId; s = $_.SessionId; pp = $_.ParentProcessId; n = $_.Name; c = $(if ($_.Name -match '^(node|pwsh|powershell)\\.exe$') { $_.CommandLine } else { '' }); t = $(if ($_.CreationDate) { ([DateTimeOffset]$_.CreationDate).ToUnixTimeMilliseconds() } else { 0 }) } })",
  'ConvertTo-Json -InputObject $list -Compress',
].join('; ');

// Quotes one word for the target shell, so `-- printf '%s' "a  b"` keeps its words as they were passed.
// PowerShell splits or refuses a bare word such as -Dname.x=y or -tags=a,b at the dot or comma, and drops @name.
function quoteWord(word, usePwsh) {
  const staysWhole = /^[A-Za-z0-9_\/.:=@%+,-]+$/.test(word) && !(usePwsh && /^-(?!-)[^:]*[.,]|^@/.test(word));
  if (staysWhole) return word;
  // PowerShell also ends a '...' string at a curly single quote
  return usePwsh ? `'${word.replace(/['\u2018-\u201b]/g, '$&$&')}'` : `'${word.replace(/'/g, "'\\''")}'`;
}

// Options before --, the command after it: one word is a whole command line, used as is; several words are quoted
// one by one. Without --, an option such as --pwsh would silently become part of the command, so -- is required.
function parseArguments(argv) {
  const separator = argv.indexOf('--');
  if (separator === -1) return { error: 'no -- before the command' };
  const options = argv.slice(0, separator);
  const unknown = options.filter(option => !KNOWN_OPTIONS.includes(option));
  if (unknown.length > 0) return { error: `unknown option(s): ${unknown.join(' ')}` };
  const words = argv.slice(separator + 1);
  const usePwsh = options.includes('--pwsh');
  const useCache = options.includes('--cache');
  const isGate = options.includes('--gate');
  const quotedWords = words.map(word => quoteWord(word, usePwsh));
  // PowerShell reads a quoted first word as a string, not a program: the call operator runs it
  const callOperator = usePwsh && words.length > 1 && quotedWords[0] !== words[0] ? '& ' : '';
  const command = words.length === 1 ? words[0].trim() : callOperator + quotedWords.join(' ');
  if (!command) return { error: 'no command after --' };
  return { usePwsh, useCache, isGate, command };
}

// Whether a listed heavy.mjs process was started with --gate (an option before its --), so every client's heavy.mjs
// sees the same gates, including those of clients whose locks it cannot read.
function isGateCommandLine(commandLine) {
  const words = String(commandLine || '').match(/"[^"]*"|\S+/g) || [];
  const separator = words.indexOf('--');
  return (separator === -1 ? words : words.slice(0, separator)).includes('--gate');
}

function readLimits() {
  const profile = lib.readPcProfile();
  if (!profile) console.log('heavy: no pc-profile.json, using 1 slot and a 2 GB RAM floor (run install.ps1)');
  const slots = Number.isInteger(profile?.heavySlots) && profile.heavySlots > 0 ? profile.heavySlots : FALLBACK_HEAVY_SLOTS;
  const ramFloorGb = typeof profile?.freeRamFloorGb === 'number' ? profile.freeRamFloorGb : FALLBACK_RAM_FLOOR_GB;
  return { slots, ramFloorGb };
}

function readLock(lockPath) {
  try {
    return JSON.parse(fs.readFileSync(lockPath, 'utf8'));
  } catch {
    return null;
  }
}

// This process's start time in ms since 1970, on the clock Windows reports for every process.
function ownStartTime() {
  return Math.round(Date.now() - process.uptime() * 1000);
}

// Runs a PowerShell helper script in pwsh, or in Windows PowerShell when pwsh is not installed. Only a missing pwsh
// tries the other one: after a timeout on a busy PC, the same query would only time out a second time.
function runPowerShell(script, options) {
  let result;
  for (const shell of ['pwsh', 'powershell.exe']) {
    result = spawnSync(shell, ['-NoProfile', '-NonInteractive', '-Command', script], { encoding: 'utf8', windowsHide: true, ...options });
    if (result.error?.code !== 'ENOENT') break;
  }
  return result;
}

// Image name (lower case, without .exe) and start time (ms since 1970, null when Windows does not say) of each running
// process among the PIDs, in one Get-Process call (tasklist, unlike Get-Process, can hang for minutes when it runs at
// below-normal priority on a busy PC, as a heavy job's own heavy.mjs does). A PID missing from the result has ended;
// null when PowerShell failed, so nothing is known.
function processDetails(pids) {
  const details = new Map();
  if (pids.length === 0) return details;
  const script = `${HELPER_MARKER}; Get-Process -Id ${pids.join(',')} -ErrorAction SilentlyContinue | ForEach-Object { $start = try { ([DateTimeOffset]$_.StartTime).ToUnixTimeMilliseconds() } catch { '' }; '{0} {1} {2}' -f $_.Id, $_.ProcessName, $start }; exit 0`;
  const result = runPowerShell(script, { timeout: START_TIME_TIMEOUT_MS });
  if (result.status !== 0) return null;
  for (const line of (result.stdout || '').split(/\r?\n/)) {
    const fields = line.trim().match(/^(\d+) (.+?)(?: (\d+))?$/);
    if (fields) details.set(Number(fields[1]), { image: fields[2].toLowerCase(), startedAt: fields[3] ? Number(fields[3]) : null });
  }
  return details;
}

// A lock holds while its heavy.mjs still runs. Checking the image (node) and the start time, not only the PID, keeps
// a PID Windows reused for another program, or for another node process, from holding a slot. An unknown start time
// (a lock from an older heavy.mjs, or Windows does not say) keeps the lock: a needless wait beats two jobs in one
// slot. A job whose heavy.mjs was killed hard loses its shell with it (Node starts that inside a Windows job object that
// closes with heavy.mjs; a program below the shell can run on until a sweep finds it); its stale lock stays, which the
// next run removes.
function lockHolds(lock, details) {
  const owner = details.get(lock.ownerPid);
  if (owner === OWNER_UNKNOWN) return true;
  if (!owner || owner.image !== 'node') return false;
  if (typeof lock.startedAt !== 'number' || owner.startedAt === null) return true;
  return Math.abs(owner.startedAt - lock.startedAt) <= START_TIME_TOLERANCE_MS;
}

// The lock owners as lockHolds reads them, judged from the process list this check already read. Only an owner the
// list does not show (a job that started after the list was read, or a list a test gave) costs a Get-Process call.
function ownerDetails(pids, processes) {
  if (!processes) return processDetails(pids) || new Map(pids.map(pid => [pid, OWNER_UNKNOWN]));
  const listed = new Map(processes.map(entry => [entry.i, entry]));
  const details = new Map();
  const missing = [];
  for (const pid of pids) {
    const entry = listed.get(pid);
    if (entry) details.set(pid, { image: String(entry.n || '').toLowerCase().replace(/\.exe$/, ''), startedAt: entry.t || null });
    else missing.push(pid);
  }
  const looked = processDetails(missing);
  for (const pid of missing) details.set(pid, looked ? looked.get(pid) : OWNER_UNKNOWN);
  return details;
}

// The owner PID a lock's file name gives (<pid>.lock), or null.
function pidFromLockName(name) {
  const match = name.match(/^(\d+)\.lock$/);
  return match ? Number(match[1]) : null;
}

// Removes a lock. A refused removal (an antivirus scan or a reader holds the file) never ends a run or replaces its
// result: a lock whose job has ended counts for nothing, and the next check or run tries again.
function removeLock(lockPath) {
  try {
    fs.rmSync(lockPath, { force: true });
  } catch {
    // left for the next check
  }
}

// this run's own lock as written, for a check while the file cannot be read or has gone
let ownLock = null;

// Puts this run's own lock back when another job removed it: without it the job has no place in line for the others.
function restoreOwnLock(lockPath) {
  try {
    writeLock(lockPath, ownLock);
  } catch {
    // the next check tries again; this check still counts the lock kept in memory
  }
}

// Live locks, oldest first; locks of jobs that died without cleaning up are removed. When the owners cannot be looked
// up, every readable lock counts as live: a needless wait beats two jobs in one slot. This run's own lock is never
// removed here, and put back when it has gone. A lock that cannot be read (an antivirus scan can hold one for a moment)
// is removed only when the PID in its name is no live node process; meanwhile its job, if any, is still counted from
// the process list.
function liveLocks(processes) {
  const ownName = `${process.pid}${LOCK_SUFFIX}`;
  const locks = [];
  const others = [];
  const unreadable = [];
  const temporaries = [];
  let ownListed = false;
  for (const name of fs.readdirSync(LOCK_DIR)) {
    // a <pid>.lock.tmp is a lock being written; only one whose writer is gone is a leftover
    const temporaryPid = pidFromLockName(name.slice(0, -LOCK_TEMP_SUFFIX.length));
    if (name.endsWith(`${LOCK_SUFFIX}${LOCK_TEMP_SUFFIX}`) && temporaryPid !== null && temporaryPid !== process.pid) {
      temporaries.push({ lockPath: path.join(LOCK_DIR, name), ownerPid: temporaryPid });
      continue;
    }
    if (!name.endsWith(LOCK_SUFFIX)) continue;
    const lockPath = path.join(LOCK_DIR, name);
    const lock = readLock(lockPath);
    if (name === ownName) {
      ownListed = true;
      const own = lock?.ownerPid === process.pid ? lock : ownLock;
      if (own) locks.push(own);
    } else if (lock) {
      others.push({ lockPath, lock });
    } else {
      unreadable.push({ lockPath, ownerPid: pidFromLockName(name) });
    }
  }
  if (!ownListed && ownLock) {
    restoreOwnLock(path.join(LOCK_DIR, ownName));
    locks.push(ownLock);
  }
  // only whole PIDs go into the PowerShell command; a lock with any other owner is broken
  const ownerPids = [...new Set([...others.map(({ lock }) => lock.ownerPid), ...unreadable.map(({ ownerPid }) => ownerPid), ...temporaries.map(({ ownerPid }) => ownerPid)]
    .filter(pid => Number.isInteger(pid) && pid > 0))];
  const details = ownerDetails(ownerPids, processes);
  for (const { lockPath, lock } of others) {
    if (lockHolds(lock, details)) locks.push(lock);
    else removeLock(lockPath);
  }
  for (const { lockPath, ownerPid } of [...unreadable, ...temporaries]) {
    if (!lockHolds({ ownerPid }, details)) removeLock(lockPath);
  }
  return sortedLocks(locks);
}

function sortedLocks(locks) {
  return locks.sort((first, second) => first.takenAt - second.takenAt || first.ownerPid - second.ownerPid);
}

// Written under a temporary name and then renamed, so another job never reads a half-written lock (and removes it
// as broken); liveLocks skips the temporary name. An antivirus scan can hold a just-written file for a moment.
// Synchronous, so liveLocks can put back this run's own lock in the middle of a check.
function writeLock(lockPath, fields) {
  const temporaryPath = `${lockPath}${LOCK_TEMP_SUFFIX}`;
  fs.writeFileSync(temporaryPath, JSON.stringify(fields));
  for (let attempt = 1; ; attempt++) {
    try {
      fs.renameSync(temporaryPath, lockPath);
      return;
    } catch (error) {
      if (attempt >= RENAME_ATTEMPTS || !RENAME_RETRY_CODES.includes(error.code)) throw error;
      pauseMs(RENAME_RETRY_MS);
    }
  }
}

function cpuTotals() {
  let idle = 0;
  let total = 0;
  for (const cpu of os.cpus()) {
    idle += cpu.times.idle;
    total += Object.values(cpu.times).reduce((sum, value) => sum + value, 0);
  }
  return { idle, total };
}

// The CPU load over CPU_SAMPLE_MS: from a sample already started ({ totals, at }) or from now.
async function cpuBusyPercent(started = { totals: cpuTotals(), at: Date.now() }) {
  const before = started.totals;
  const remainingMs = Math.max(0, CPU_SAMPLE_MS - (Date.now() - started.at));
  await new Promise(resolve => setTimeout(resolve, remainingMs));
  const after = cpuTotals();
  const total = after.total - before.total;
  return total > 0 ? Math.round(100 * (1 - (after.idle - before.idle) / total)) : 0;
}

let processListWarned = false;

// Every process as { i: PID, pp: parent PID, n: image name, c: command line (node and PowerShell only), t: start time
// in ms since 1970 }, or null when it cannot be read. Tests pass a fixed list in HEAVY_PROCESS_LIST_FILE.
function readProcessList() {
  const listFile = process.env.HEAVY_PROCESS_LIST_FILE;
  const parse = text => {
    try {
      // a command line can hold raw control characters, which JSON.parse refuses
      const list = JSON.parse(text.replace(/^﻿/, '').replace(CONTROL_CHARACTER_PATTERN, ' '));
      return Array.isArray(list) ? list : null;
    } catch {
      return null;
    }
  };
  if (listFile) {
    try {
      return parse(fs.readFileSync(listFile, 'utf8'));
    } catch {
      return null;
    }
  }
  const result = runPowerShell(PROCESS_LIST_SCRIPT, { timeout: PROCESS_LIST_TIMEOUT_MS, maxBuffer: PROCESS_LIST_MAX_BYTES });
  const list = result.status === 0 ? parse(result.stdout || '') : null;
  // a list without the process that asked for it is incomplete: what it lacks would look gone
  return list && list.some(entry => entry.i === process.pid) ? list : null;
}

let hiddenSessionsWarned = false;

// Slot locks live in each Windows user's own temp folder, and another user's node processes show no command line, so a
// heavy.mjs of another signed-in user cannot be counted: says so once per run when such node processes exist.
function warnOfHiddenSessions(list, nodeEntries) {
  // the entry of this process (its parent's when the list was taken just before this run started, as in a test list)
  const ownSession = (list || []).find(entry => entry.i === process.pid)?.s ?? (list || []).find(entry => entry.i === process.ppid)?.s;
  if (hiddenSessionsWarned || ownSession === undefined) return;
  const hidden = nodeEntries.filter(entry => !entry.c && entry.s !== undefined && entry.s !== ownSession);
  if (hidden.length === 0) return;
  hiddenSessionsWarned = true;
  console.log(`heavy: ${hidden.length} node process(es) of other Windows sessions hide their command lines; heavy jobs of other users cannot be counted`);
}

// The process list, or null (then only this client's own locks count); says so once per run, also when the list hides
// the command lines of node processes (as a sandbox may), since then no heavy.mjs of another client can be seen. Only
// when every node process hides it (this heavy.mjs is one of them): an elevated node process always hides its own.
function processList() {
  const list = readProcessList();
  const nodeEntries = (list || []).filter(entry => String(entry.n || '').toLowerCase() === 'node.exe');
  const hidesCommandLines = nodeEntries.length > 0 && nodeEntries.every(entry => !entry.c);
  if ((!list || hidesCommandLines) && !processListWarned) {
    const detail = list ? ' (node command lines hidden)' : '';
    console.log(`heavy: could not read the process list${detail}; counting only this client's heavy jobs`);
    processListWarned = true;
  }
  warnOfHiddenSessions(list, nodeEntries);
  return list;
}

// The PIDs of the processes that started the entry, nearest first, as far as the list follows them.
function parentChain(entry, processesById) {
  const chain = [];
  const seen = new Set([entry.i]);
  let child = entry;
  while (child && !seen.has(child.pp)) {
    const parent = processesById.get(child.pp);
    // a parent that started after its child is another program that got a reused PID
    if (!parent || parent.t > child.t) break;
    chain.push(parent.i);
    seen.add(parent.i);
    child = parent;
  }
  return chain;
}

// The heavy.mjs whose job started this one, from HEAVY_PARENT_PID, or null.
function heavyParentPid() {
  const pid = Number(process.env[PARENT_PID_VARIABLE]);
  return Number.isInteger(pid) && pid > 0 && pid !== process.pid ? pid : null;
}

// This process and the processes that started it: a heavy job that runs heavy.mjs again must not wait for itself.
function ownAncestors(processesById) {
  const ancestors = new Set([process.pid, process.ppid]);
  const parent = processesById.get(process.ppid);
  if (parent) for (const pid of parentChain(parent, processesById)) ancestors.add(pid);
  const heavyParent = heavyParentPid();
  if (heavyParent) ancestors.add(heavyParent);
  return ancestors;
}

// The script a node command line runs: its first word after the program that is neither an option nor an option's value.
function scriptOf(commandLine) {
  const words = (String(commandLine).match(/"[^"]*"|\S+/g) || []).slice(1).map(word => word.replace(/^"|"$/g, ''));
  for (let index = 0; index < words.length; index++) {
    if (!words[index].startsWith('-')) return words[index];
    if (NODE_OPTIONS_WITH_VALUE.has(words[index])) index++;
  }
  return '';
}

// heavy.mjs as the script, not as an argument of another script
function isHeavyProcess(entry) {
  return String(entry.n || '').toLowerCase() === 'node.exe' && HEAVY_SCRIPT_PATTERN.test(scriptOf(entry.c || ''));
}

// A heavy.mjs runs its job while one of its children is a shell that is not one of its PowerShell helpers.
function runsJob(heavyEntry, processes) {
  return processes.some(child => child.pp === heavyEntry.i && child.t >= heavyEntry.t
    && JOB_SHELL_NAMES.has(String(child.n || '').toLowerCase()) && !String(child.c || '').includes(HELPER_MARKER));
}

// The listed heavy.mjs processes that run a job: their own shell child, or one of a heavy.mjs inside them (a node shim
// shows only itself to the others, while the real heavy.mjs under it runs the job).
function runningHeavyPids(heavyPids, processesById, processes) {
  const running = new Set();
  for (const pid of heavyPids) {
    const entry = processesById.get(pid);
    if (!runsJob(entry, processes)) continue;
    running.add(pid);
    for (const parentPid of parentChain(entry, processesById)) if (heavyPids.has(parentPid)) running.add(parentPid);
  }
  return running;
}

// The outermost heavy.mjs above this run that runs no job (a node shim that started it), or null.
function outermostShim(heavyPids, runningHeavy, processesById) {
  const parent = processesById.get(process.ppid);
  if (!parent) return null;
  const chain = [parent.i, ...parentChain(parent, processesById)];
  const shims = chain.filter(pid => heavyPids.has(pid) && !runningHeavy.has(pid));
  return shims.length > 0 ? processesById.get(shims.at(-1)) : null;
}

// Every heavy job this run must count: this client's live locks and, from the process list, every other heavy.mjs
// (another client's, whose locks live in its own temp folder, or one of this client's that has not written its lock
// yet). Each job's place in line is its process start time; a lock of a PID missing from the list keeps its takenAt.
// A heavy.mjs with another listed heavy.mjs in its parent chain (run inside that one's job, or started through a node
// shim) is left out: the outer one already counts, ranked by its own start time and running while it or a heavy.mjs
// inside it runs a job. The same for a lock that names a counted job as its parent, where the parent chain is broken
// (a named PID that started later is another program). So this run, when a shim started it, takes the shim's place in
// line, the one the others see.
function heavyJobs(locks, processes) {
  const processesById = new Map((processes || []).map(entry => [entry.i, entry]));
  const heavyParent = heavyParentPid();
  const ancestors = processes ? ownAncestors(processesById) : new Set([process.pid, ...(heavyParent ? [heavyParent] : [])]);
  const heavyPids = new Set((processes || []).filter(isHeavyProcess).map(entry => entry.i));
  const insideOtherHeavy = pid => {
    const entry = processesById.get(pid);
    return Boolean(entry) && parentChain(entry, processesById).some(parentPid => heavyPids.has(parentPid));
  };
  const runningHeavy = runningHeavyPids(heavyPids, processesById, processes || []);
  const shim = outermostShim(heavyPids, runningHeavy, processesById);
  const lockedPids = new Set(locks.map(lock => lock.ownerPid));
  const jobs = locks.map(lock => ({
    ownerPid: lock.ownerPid,
    order: (lock.ownerPid === process.pid && shim?.t) || processesById.get(lock.ownerPid)?.t || lock.takenAt,
    running: lock.running === true || runningHeavy.has(lock.ownerPid),
    gate: lock.gate === true || isGateCommandLine(processesById.get(lock.ownerPid)?.c),
    parentPid: lock.parentPid,
    unlocked: false,
  }));
  for (const entry of processes || []) {
    if (!heavyPids.has(entry.i) || lockedPids.has(entry.i) || entry.i === process.pid) continue;
    jobs.push({ ownerPid: entry.i, order: entry.t, running: runningHeavy.has(entry.i), gate: isGateCommandLine(entry.c), unlocked: true });
  }
  const orderOf = new Map(jobs.map(job => [job.ownerPid, job.order]));
  // a job above this run stays: it gives this run its slot
  const insideNamedHeavy = job => !ancestors.has(job.ownerPid) && orderOf.get(job.parentPid) <= job.order;
  return jobs
    .filter(job => job.ownerPid === process.pid || !(insideOtherHeavy(job.ownerPid) || insideNamedHeavy(job)))
    .map(job => ({ ...job, ancestor: job.ownerPid !== process.pid && ancestors.has(job.ownerPid) }));
}

// Why the job cannot start now (null when it can), and whether another heavy job is running. Takes the lock first,
// then checks its place in line, so two jobs starting together cannot both take the last slot.
function slotState(limits, processes) {
  const jobs = heavyJobs(liveLocks(processes), processes);
  // Inside a running heavy job this job runs in that job's slot: queueing would make the outer job wait for a job
  // that waits for it. A heavy.mjs ancestor that runs no job (a node shim that started this one) gives no slot.
  const heavyParent = heavyParentPid();
  if (jobs.some(job => job.ancestor && (job.running || job.ownerPid === heavyParent))) return { reason: null, otherJobRuns: true, insideHeavyJob: true };
  // the parent chain is not in line (it waits for this job), but its running job still counts for the CPU check
  const line = jobs.filter(job => !job.ancestor).sort((first, second) => lineRank(first) - lineRank(second)
    || first.order - second.order || first.ownerPid - second.ownerPid);
  const place = line.findIndex(job => job.ownerPid === process.pid);
  const otherJobRuns = jobs.some(job => job.ownerPid !== process.pid && job.running);
  if (place !== -1 && place < limits.slots) return { reason: null, otherJobRuns };
  const ahead = place === -1 ? line : line.slice(0, place);
  const unlockedAhead = ahead.filter(job => job.unlocked).length;
  // jobs with no lock here: another client's, or one of this client's that has not written its lock yet
  const others = unlockedAhead > 0 ? `, ${unlockedAhead} of them by heavy.mjs jobs seen only in the process list` : '';
  const gatesAhead = ahead.filter(job => job.gate && !job.running).length;
  const placeText = place === -1 ? '' : `; place ${place + 1} in line${gatesAhead > 0 ? `, ${gatesAhead} waiting gate(s) ahead` : ''}`;
  return { reason: `all ${limits.slots} heavy slot(s) in use${others}${placeText}`, otherJobRuns };
}

// Running jobs keep their slots; among the waiting ones gates go first, each group by start time.
function lineRank(job) {
  if (job.running) return 0;
  return job.gate ? 1 : 2;
}

async function waitReason(limits) {
  // the CPU sample starts before the process list query, so the two overlap and the run starts about 0.65 s sooner
  const sampleStart = { totals: cpuTotals(), at: Date.now() };
  const processes = processList();
  const slot = slotState(limits, processes);
  if (slot.reason) return slot.reason;
  // the CPU check only while no other heavy job runs (see the top of this file)
  if (!slot.otherJobRuns) {
    let busy = await cpuBusyPercent(sampleStart);
    // the query's own load is in that sample, so it can only read too high: a busy reading is measured again, alone
    if (busy >= CPU_BUSY_LIMIT_PERCENT) busy = await cpuBusyPercent();
    if (busy >= CPU_BUSY_LIMIT_PERCENT) return `CPU at ${busy} %`;
  }
  // checked again: another job may have taken the slot during the CPU sample. With a new process list then: a gate that
  // started meanwhile goes ahead of this job, and a gate has to see that an older waiting job started
  const recheck = slotState(limits, slot.otherJobRuns ? processes : processList());
  if (recheck.reason) return recheck.reason;
  const freeGb = os.freemem() / BYTES_PER_GB;
  if (freeGb >= limits.ramFloorGb) return null;
  const ramText = `free RAM ${freeGb.toFixed(1)} GB below the ${limits.ramFloorGb} GB floor`;
  // the floor stops heavy jobs stacking: a job inside a running heavy job runs in that job's slot, and waiting for the
  // floor there would make the outer job wait for a job that waits for it
  if (recheck.otherJobRuns && !recheck.insideHeavyJob) return ramText;
  console.log(`heavy: ${ramText}; running anyway (${recheck.insideHeavyJob ? 'inside a running heavy job' : 'no other heavy job'})`);
  return null;
}

function waitLimitMs(isGate) {
  return isGate ? Math.max(MAX_GATE_WAIT_MS, MAX_WAIT_MS) : MAX_WAIT_MS;
}

// A lock of this client going away (its job ended) frees a slot at once: waiting out the whole poll would idle up to
// POLL_MS. Other clients' jobs are still seen at the next poll, the last one at the end of the wait (limitMs from now).
function sleepUntilPollOrLockChange(limitMs) {
  return new Promise(resolve => {
    let watcher = null;
    let debounce = null;
    const timer = setTimeout(done, Math.min(POLL_MS, limitMs));
    function done() {
      clearTimeout(timer);
      clearTimeout(debounce);
      watcher?.close();
      resolve();
    }
    try {
      watcher = fs.watch(LOCK_DIR, (eventType, name) => {
        // this run's own lock being written or put back is no change
        if (!debounce && !String(name).startsWith(`${process.pid}${LOCK_SUFFIX}`)) debounce = setTimeout(done, LOCK_CHANGE_DEBOUNCE_MS);
      });
      watcher.on('error', () => {});
    } catch {
      // no watching here: the poll alone decides
    }
  });
}

// Waits for a slot; once it has one, marks its lock as running, so other jobs skip the CPU check.
async function takeSlot(lockPath, limits, isGate) {
  const lock = { ownerPid: process.pid, startedAt: ownStartTime(), takenAt: Date.now(), running: false, gate: isGate, parentPid: heavyParentPid() ?? undefined };
  ownLock = lock;
  writeLock(lockPath, lock);
  const deadline = Date.now() + waitLimitMs(isGate);
  let reason = await waitReason(limits);
  let printedReason = null;
  while (reason) {
    if (Date.now() >= deadline) return reason;
    // one line per cause, not per poll (a CPU reading that only moves by a few percent is the same cause)
    const reasonKey = reason.replace(/^CPU at \d+ %/, 'CPU busy');
    if (reasonKey !== printedReason) console.log(`heavy: waiting (${reason})`);
    printedReason = reasonKey;
    await sleepUntilPollOrLockChange(deadline - Date.now());
    reason = await waitReason(limits);
  }
  ownLock = { ...lock, running: true };
  writeLock(lockPath, ownLock);
  return null;
}

// pwsh -Command ends with 1 for any last command that failed: this line after it passes a program's own code on.
const PWSH_EXIT_CODE_LINE = 'if (-not $?) { if ($LASTEXITCODE) { exit $LASTEXITCODE }; exit 1 }';

// The script for pwsh -Command: PowerShell writes in the console's code page unless told otherwise, and the log and the
// tail are UTF-8. A script that begins with using or param (comments before them count for nothing) goes without that
// line: these have to stand first.
function pwshScript(command) {
  const startsAsScript = /^(?:\s|<#[\s\S]*?#>|#[^\n]*\n)*(?:using\s|param\s*\(|\[cmdletbinding)/i.test(command);
  return [...(startsAsScript ? [] : [UTF8_OUTPUT]), command, PWSH_EXIT_CODE_LINE].join('\n');
}

// Bash with pipefail: a pipe otherwise gives the exit code of its last stage only, and `npm test | tail` always passes.
// null when the shell is not found (checked before the wait for a slot): never a bare `bash`, which can resolve to
// WSL's bash.exe in System32 (see lib.findGitBash)
function shellFor(usePwsh, command) {
  if (usePwsh) return lib.resolveCommand('pwsh') ? { program: 'pwsh', args: ['-NoProfile', '-NonInteractive', '-Command', pwshScript(command)] } : null;
  const bash = lib.findGitBash();
  return bash ? { program: bash, ...bashCommand(bash, command) } : null;
}

// The program name of a command line, safe for a file name.
// Leading NAME=value words, `$env:NAME=value;` assignments and an `env` word are skipped (quoted parts stay whole),
// so a secret in `TOKEN=x npm test` or `(TOKEN=x npm test)` never becomes the name; nor does any other word with a =.
function firstWordOf(command) {
  const words = (command.trim().match(/(?:[^\s"']+|"[^"]*"|'[^']*')+/g) || []).map(word => word.replace(/^[({!]+/, '')).filter(Boolean);
  const isAssignment = word => /^(\$env:)?[A-Za-z_]\w*\+?=/.test(word);
  let insideAssignment = false;
  const program = words.find(word => {
    if (isAssignment(word)) {
      insideAssignment = !word.endsWith(';') && /^\$env:/.test(word);
      return false;
    }
    // the rest of an assignment such as `$env:NAME=a b; npm test` runs up to the word that ends in ';'
    if (insideAssignment) {
      insideAssignment = !word.endsWith(';');
      return false;
    }
    return word !== 'env';
  }) || 'job';
  if (program.includes('=')) return 'job';
  return path.basename(program).replace(/[^A-Za-z0-9_.-]/g, '').slice(0, MAX_PROGRAM_NAME_LENGTH) || 'job';
}

function logPathFor(command) {
  const firstWord = firstWordOf(command);
  const stamp = lib.localIso(new Date()).replace(/[:]/g, '').replace('T', '-');
  // the PID keeps two jobs started in the same second with the same first word from sharing one log
  return path.join(LOG_DIR, `${stamp}-${process.pid}-${firstWord}.log`);
}

// Below-normal priority for this process before the job starts: the job and all its children inherit it,
// with no gap between start and a later priority change.
function lowerOwnPriority() {
  try {
    os.setPriority(0, os.constants.priority.PRIORITY_BELOW_NORMAL);
  } catch {
    // not allowed here: the job runs at normal priority
  }
}

// Ends the job and everything it started, by exact PIDs (elsewhere than on Windows by the job's process group, which its
// shell leads, see runJob). A --pwsh job can start Git Bash programs too.
function stopJob(child) {
  if (!child || child.exitCode !== null || child.signalCode !== null) return;
  killProcessTree(child.pid, process.platform === 'win32' ? lib.findGitBash() : null);
}

// Whether the process that started this heavy.mjs has ended (signal 0 only looks; EPERM means it lives).
function parentGone() {
  try {
    process.kill(process.ppid, 0);
    return false;
  } catch (error) {
    return error.code === 'ESRCH';
  }
}

// A progress meter redraws one line with \r: only its last state is kept, and a line is cut at MAX_TAIL_LINE_LENGTH.
// The log keeps the full output.
function shortTailLine(line) {
  const lastState = line.slice(line.lastIndexOf('\r') + 1);
  return lastState.length > MAX_TAIL_LINE_LENGTH ? `${lastState.slice(0, MAX_TAIL_LINE_LENGTH)}…` : lastState;
}

// What shortTailLine needs of a line that is still being written, so output without line breaks is never scanned again
// from its start. A \r at the end stays: the next chunk may begin with the \n that belongs to it.
function unfinishedLine(line) {
  const lastState = line.slice(line.lastIndexOf('\r', line.length - 2) + 1);
  if (lastState.length <= MAX_TAIL_LINE_LENGTH + 2) return lastState;
  return lastState.slice(0, MAX_TAIL_LINE_LENGTH + 1) + (lastState.endsWith('\r') ? '\r' : '');
}

// Collects the last lines of one output stream; a decoder per stream keeps lines and UTF-8 characters whole.
function tailCollector(tail) {
  const decoder = new StringDecoder('utf8');
  let partial = '';
  return {
    add(chunk) {
      const lines = (partial + decoder.write(chunk)).split(/\r?\n/);
      partial = unfinishedLine(lines.pop());
      tail.push(...lines.map(shortTailLine));
      tail.splice(0, Math.max(0, tail.length - TAIL_LINES));
    },
    finish() {
      const rest = partial + decoder.end();
      if (rest) tail.push(shortTailLine(rest));
    },
  };
}

function runJob(shell, logPath, onStart) {
  return new Promise(resolve => {
    const log = fs.createWriteStream(logPath);
    // a refused or full log costs only the log: the job runs on, and later writes to the closed stream do nothing
    log.on('error', error => console.log(`heavy: log not complete (${error.code || error.message})`));
    const tail = [];
    const output = tailCollector(tail);
    const errors = tailCollector(tail);
    let startFailed = false;
    const env = { ...process.env, [PARENT_PID_VARIABLE]: String(process.pid) };
    const child = spawn(shell.program, shell.args, { stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true, env, detached: process.platform !== 'win32', ...shell.spawnOptions });
    onStart(child, log);
    // leave() can end the log while the stopped job's last output still arrives
    const writeLog = chunk => { if (!log.writableEnded) log.write(chunk); };
    child.stdout.on('data', chunk => { writeLog(chunk); output.add(chunk); });
    child.stderr.on('data', chunk => { writeLog(chunk); errors.add(chunk); });
    child.on('error', error => {
      // a shell that cannot start ends with a negative system error code (-4058); it is reported as 127 instead
      startFailed = true;
      const message = `heavy: could not start ${shell.program}: ${error.message}\n`;
      log.write(message);
      errors.add(Buffer.from(message));
    });
    let finished = false;
    const finish = (code, signal) => {
      if (finished) return;
      finished = true;
      output.finish();
      errors.finish();
      // a job ended by a signal has no exit code; report it the way shells do (128 + signal number)
      const signalNumber = signal ? os.constants.signals[signal] || 0 : 0;
      const exitCode = startFailed ? START_FAILED_EXIT_CODE : code ?? (signalNumber ? 128 + signalNumber : 1);
      log.end(() => resolve({ code: exitCode, signal, tail: tail.slice(-TAIL_LINES) }));
    };
    // The job ends with its shell, not with its pipes: a background process that inherited them would otherwise keep
    // the slot held. After the exit the pipes get PIPE_DRAIN_MS to hand over their last output, then they are closed.
    child.on('exit', (code, signal) => {
      setTimeout(() => {
        child.stdout.destroy();
        child.stderr.destroy();
        finish(code, signal);
      }, PIPE_DRAIN_MS).unref();
    });
    child.on('close', (code, signal) => finish(code, signal));
  });
}

function shortHash(text) {
  return crypto.createHash('sha256').update(text).digest('hex').slice(0, SHORT_HASH_LENGTH);
}

// A line from an older heavy.mjs holds the whole command line, which can carry a token or a password: it keeps only
// the program and the hash. A broken line is dropped.
function redactedDurationLine(line) {
  try {
    const { command, ...rest } = JSON.parse(line);
    if (typeof command !== 'string') return line;
    return JSON.stringify({ at: rest.at, program: firstWordOf(command), commandHash: shortHash(command), ...rest });
  } catch {
    return null;
  }
}

// Keeps the last MAX_DURATION_LINES lines, with older full command lines redacted; rewrites the file (atomically) only
// when it holds DURATION_TRIM_SLACK_LINES more, or a full command line.
function trimDurations() {
  const lines = fs.readFileSync(DURATIONS_FILE, 'utf8').split('\n').filter(Boolean);
  const hasCommandLines = lines.some(line => line.includes('"command":'));
  // trimmed in steps of DURATION_TRIM_SLACK_LINES, so a file at its cap is not rewritten by every run
  if (lines.length <= MAX_DURATION_LINES + DURATION_TRIM_SLACK_LINES && !hasCommandLines) return;
  const kept = lines.slice(-MAX_DURATION_LINES).map(redactedDurationLine).filter(Boolean);
  lib.writeFileAtomic(DURATIONS_FILE, kept.join('\n') + '\n');
}

function pauseMs(milliseconds) {
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, milliseconds);
}

// Runs the action while holding durations.jsonl.lock, so a job's trim never rewrites the file over another job's
// line appended meanwhile. A lock older than DURATIONS_LOCK_STALE_MS is from a killed job; after
// DURATIONS_LOCK_WAIT_MS the action runs anyway, since a lost duration line beats a job that never reports.
function withDurationsLock(action) {
  const lockPath = `${DURATIONS_FILE}.lock`;
  let held = false;
  for (let waited = 0; !held && waited < DURATIONS_LOCK_WAIT_MS; waited += DURATIONS_LOCK_RETRY_MS) {
    try {
      fs.closeSync(fs.openSync(lockPath, 'wx'));
      held = true;
    } catch (error) {
      if (error.code !== 'EEXIST') break;
      const age = Date.now() - (fs.statSync(lockPath, { throwIfNoEntry: false })?.mtimeMs ?? Date.now());
      if (age > DURATIONS_LOCK_STALE_MS) removeLock(lockPath);
      else pauseMs(DURATIONS_LOCK_RETRY_MS);
    }
  }
  try {
    action();
  } finally {
    if (held) removeLock(lockPath);
  }
}

// Tells the projects in durations.jsonl apart without their paths: the hash of the checkout's root, else of the working
// folder, in lower case with forward slashes.
function projectHash() {
  const folder = gitOutput(['rev-parse', '--show-toplevel']) ?? realExistingPath(process.cwd());
  return shortHash(folder.split(path.sep).join('/').toLowerCase());
}

// One line per run: the program and short hashes tell the runs of one command in one project apart without storing
// either. A lost line only costs a later estimate: the job's own result stands.
function recordDuration(command, seconds, code) {
  try {
    const entry = { at: new Date().toISOString(), program: firstWordOf(command), commandHash: shortHash(command), projectHash: projectHash(), seconds, exitCode: code };
    withDurationsLock(() => {
      fs.appendFileSync(DURATIONS_FILE, JSON.stringify(entry) + '\n');
      try {
        trimDurations();
      } catch {
        // the line is recorded; the next run trims
      }
    });
  } catch (error) {
    console.log(`heavy: duration not recorded (${error.code || error.message})`);
  }
}

// GIT_OPTIONAL_LOCKS=0: git status must not take index.lock, which would make another session's commit fail.
function gitRun(args, options = {}) {
  const run = spawnSync('git', args, { encoding: 'utf8', windowsHide: true, timeout: GIT_TIMEOUT_MS, env: { ...process.env, GIT_OPTIONAL_LOCKS: '0' }, ...options });
  return { output: run.status === 0 ? (run.stdout || '').trim() : null, status: run.status, error: run.error };
}

function gitOutput(args, options) {
  return gitRun(args, options).output;
}

// Reads a command line from `start`: { tokens, end, unclosed }. The tokens are the words without their quotes and the
// operators between them ({ operator: true }); comments are left out. $(...) and `...` stay part of their word, which
// also holds the tokens inside each of them (substitutions); such an inner line ends at `closing`. unclosed: the line
// ended inside a quote or a substitution, so it was not read as the shell reads it (a here-document with an apostrophe).
function shellTokens(command, usePwsh, start = 0, closing = '') {
  const escape = usePwsh ? '`' : '\\';
  const tokens = [];
  let word = null;
  let substitutions = [];
  let quote = '';
  let depth = 0;
  let unclosed = false;
  const endWord = () => {
    if (word !== null) tokens.push({ text: word, substitutions });
    word = null;
    substitutions = [];
  };
  for (let at = start; at < command.length; at++) {
    const character = command[at];
    if (character === closing && (closing === '`' || (!quote && depth === 0))) {
      endWord();
      return { tokens, end: at, unclosed };
    }
    // inside double quotes bash keeps a backslash before any other character
    const escapes = character === escape && quote !== "'" && (!quote || usePwsh || /[$`"\\\n]/.test(command[at + 1] ?? ''));
    const isDollar = command.startsWith('$(', at);
    if (quote !== "'" && (isDollar || (character === '`' && !usePwsh))) {
      const inner = shellTokens(command, usePwsh, at + (isDollar ? 2 : 1), isDollar ? ')' : '`');
      word = (word ?? '') + command.slice(at, inner.end + 1);
      substitutions.push(inner.tokens);
      unclosed ||= inner.unclosed;
      at = inner.end;
    } else if (escapes) {
      at++;
      // an escaped line end only continues the line
      if (command[at] !== '\n') word = (word ?? '') + (command[at] ?? '');
    } else if (character === quote) {
      quote = '';
    } else if (quote) {
      word += character;
    } else if (character === '"' || character === "'") {
      quote = character;
      word ??= '';
    } else if (character === '#' && word === null) {
      // up to the line end, which still ends the command before the comment
      const lineEnd = command.indexOf('\n', at);
      at = (lineEnd === -1 ? command.length : lineEnd) - 1;
    } else if (/[\n;&|()<>]/.test(character)) {
      if (character === '(') depth++;
      if (character === ')') depth--;
      endWord();
      tokens.push({ text: character, operator: true });
    } else if (/\s/.test(character)) {
      endWord();
    } else {
      word = (word ?? '') + character;
    }
  }
  endWord();
  return { tokens, end: command.length, unclosed: unclosed || quote !== '' || closing !== '' };
}

// The absolute path a word names in the folder, or null when only the shell knows it: a command substitution, or a
// variable that is not set here or that the command sets itself. A network path is not looked up (null too).
function pathOfWord(word, folder, command) {
  const names = [...word.matchAll(/\$\{?(\w+)/g)].map(match => match[1]);
  const setByCommand = name => name === 'OLDPWD' || new RegExp(`(?:^|[\\s;&|(])\\$?${name}\\s*=`, 'i').test(command);
  if (/\$\(|`/.test(word) || names.some(setByCommand)) return null;
  const expanded = lib.foreign.expandWord(word.replace(/\$PWD\b|\$\{PWD\}/g, () => folder));
  if (expanded === null || expanded.includes('$') || expanded.startsWith('//')) return null;
  return path.resolve(folder, expanded);
}

// The real path of the nearest part of the path that exists, so a link or junction counts as the folder it leads to.
function realExistingPath(filePath) {
  try {
    return fs.realpathSync.native(filePath);
  } catch {
    const parent = path.dirname(filePath);
    return parent === filePath ? filePath : realExistingPath(parent);
  }
}

// Whether the folder is a submodule of the checkout: the tree hash holds its commit, and git status shows its changes.
function isSubmodule(folder, toplevel) {
  const relative = path.relative(toplevel, folder).split(path.sep).join('/');
  return /^160000 /.test(gitOutput(['--literal-pathspecs', 'ls-files', '-s', '--', relative], { cwd: toplevel }) ?? '');
}

// The root of the checkout the path lies in: toplevel itself (its submodules included), or another one (also when that
// is nested in this one); null when it lies in none.
function checkoutRootOf(filePath, toplevel) {
  let folder = realExistingPath(filePath);
  while (path.relative(toplevel, folder) !== '') {
    if (fs.existsSync(path.join(folder, '.git')) && !isSubmodule(folder, toplevel)) return folder;
    const parent = path.dirname(folder);
    if (parent === folder) return null;
    folder = parent;
  }
  return toplevel;
}

// Whether the path is one of the client's own scripts, in a config dir or skills folder kept in git: they run the test,
// they are not it. A checkout inside those folders (a worktree a client keeps there) is not the client's own.
function isOwnFile(filePath, root) {
  return [lib.configDir(), lib.foreign.expandWord(SKILLS_DIR)].filter(Boolean).map(realExistingPath)
    .some(own => lib.foreign.isWithin(realExistingPath(filePath), own) && lib.foreign.isWithin(own, root));
}

// Whether the path leaves this checkout through a link that git ignores, such as a node_modules linked to the one of
// the main checkout: the hash says as little about it as about any other ignored file. A tracked link does not count.
function passesIgnoredLink(filePath, toplevel) {
  let part = filePath;
  while (checkoutRootOf(path.dirname(part), toplevel) !== toplevel) {
    if (path.dirname(part) === part) return false;
    part = path.dirname(part);
  }
  if (!fs.lstatSync(part, { throwIfNoEntry: false })?.isSymbolicLink()) return false;
  return gitRun(['check-ignore', '-q', '--', `./${path.basename(part)}`], { cwd: realExistingPath(path.dirname(part)) }).status === 0;
}

// What the path stands for when a part of it holds a wildcard: the matches of the path up to that part; else nothing.
function wildcardMatches(filePath) {
  const { root } = path.parse(filePath);
  const parts = filePath.slice(root.length).split(path.sep);
  const at = parts.findIndex(part => /[*?[]/.test(part));
  if (at === -1) return [];
  const parent = path.join(root, ...parts.slice(0, at));
  // ** is a plain * to bash; as a glob it would walk the whole tree
  return fs.globSync(parts[at].replace(/\*+/g, '*'), { cwd: parent }).map(name => path.join(parent, name));
}

// Whether the path, or one its first wildcard matches (../wt-*/test.sh), lies in another checkout. The client's own
// scripts and what an ignored link leads to do not count.
function namesOtherCheckout(filePath, toplevel) {
  const otherRootOf = named => {
    const root = checkoutRootOf(named, toplevel);
    return root === toplevel ? null : root;
  };
  const paths = otherRootOf(filePath) ? [filePath] : wildcardMatches(filePath);
  return paths.some(named => {
    const root = otherRootOf(named);
    return root !== null && !isOwnFile(named, root) && !passesIgnoredLink(named, toplevel);
  });
}

// What the file holds, as a hash; null when the path is no readable file.
function fileMark(filePath) {
  try {
    const stats = fs.statSync(filePath);
    if (!stats.isFile()) return null;
    if (stats.size > MAX_HASHED_FILE_BYTES) return `${stats.size} ${stats.mtimeMs}`;
    return crypto.createHash('sha256').update(fs.readFileSync(filePath)).digest('hex');
  } catch {
    return null;
  }
}

// One hash over the content of every file the paths name, a wildcard's matches included; '' when they name none.
function namedFilesHash(paths) {
  const marks = paths.flatMap(named => [named, ...wildcardMatches(named)]).map(fileMark).filter(Boolean);
  return marks.length > 0 ? shortHash(marks.join('\n')) : '';
}

// Whether git ignores the folder, so the tree hash says nothing about its files; also when git cannot tell. A folder
// with tracked files is not ignored. Asked in the folder itself, since git answers for a submodule only inside it.
function isIgnoredFolder(folder) {
  return gitRun(['check-ignore', '-q', '.'], { cwd: realExistingPath(folder) }).status !== 1;
}

// { folder } the word names for a command to work in, or { reason } why the tree hash does not cover that folder.
function workFolder(word, folder, command, toplevel) {
  const target = word === '-' || /[*?[]/.test(word) ? null : pathOfWord(word, folder, command);
  if (target === null) return { reason: `only the shell knows which folder ${word} is` };
  if (checkoutRootOf(target, toplevel) !== toplevel) return { reason: `the command works in ${word}, outside this checkout` };
  if (isIgnoredFolder(target)) return { reason: `the command works in ${word}, which git ignores` };
  return { folder: target };
}

const UNCLOSED_REASON = 'heavy.mjs cannot tell where a quote or $( of the command ends; put the command in a script of this checkout';

// Why the tree hash of the checkout does not describe what the command tests, or null: the command works in a folder
// the hash does not cover, or names a path in another checkout. The client's own scripts and an ignored link
// (node_modules) may be named. Read word by word as a shell would, for the forms an agent writes; it is no full shell
// parser. Every path the command names, but for the target of a > or >>, is added to namedPaths.
function otherFolderReason(command, usePwsh, toplevel, startFolder, namedPaths) {
  const { tokens, unclosed } = shellTokens(command, usePwsh);
  if (unclosed) return UNCLOSED_REASON;
  return otherFolderInTokens(tokens, command, usePwsh, toplevel, startFolder, namedPaths);
}

// The same for the tokens of the command, or of a $(...) in it, whose cd leaves the folder of the command as it is.
function otherFolderInTokens(tokens, command, usePwsh, toplevel, startFolder, namedPaths) {
  const outerFolders = [];
  const pushedFolders = [];
  let folder = startFolder;
  let atCommandStart = true;
  let program = '';
  let judgedUpTo = -1;
  for (const [index, { text, operator, substitutions = [] }] of tokens.entries()) {
    for (const inner of substitutions) {
      const reason = otherFolderInTokens(inner, command, usePwsh, toplevel, folder, namedPaths);
      if (reason) return reason;
    }
    // the folder of a cd is judged from the folder before it, not once more from the one it leads to
    if (index <= judgedUpTo) continue;
    if (operator) {
      // a ( ... ) subshell gives the folder back
      if (text === '(') outerFolders.push(folder);
      if (text === ')') folder = outerFolders.pop() ?? folder;
      atCommandStart = !'<>'.includes(text);
      continue;
    }
    const commandName = atCommandStart ? text.toLowerCase() : '';
    atCommandStart = atCommandStart && (SHELL_KEYWORDS.has(text) || ASSIGNMENT_WORD.test(text));
    if (commandName && !atCommandStart) program = commandName;
    const nextWord = tokens[index + 1]?.operator ? undefined : tokens[index + 1]?.text;
    if (CHANGE_FOLDER_COMMANDS.has(commandName)) {
      judgedUpTo = folderOperandIndex(tokens, index + 1);
      const changed = workFolder(tokens[judgedUpTo]?.text ?? '~', folder, command, toplevel);
      if (changed.reason) return changed.reason;
      if (commandName.startsWith('push')) pushedFolders.push(folder);
      folder = changed.folder;
      continue;
    }
    if (RETURN_FOLDER_COMMANDS.has(commandName)) folder = pushedFolders.pop() ?? folder;
    const takesCommandLine = commandName === 'eval' || (SHELL_COMMAND_OPTION.test(text) && !MATCH_COUNTING_PROGRAM.test(program));
    if (takesCommandLine && /\s/.test(nextWord ?? '')) {
      const keepsBackslash = WINDOWS_COMMAND_OPTION.test(text) || POWERSHELL_PROGRAM.test(program);
      const reason = otherFolderReason(nextWord, keepsBackslash, toplevel, folder, namedPaths);
      if (reason) return reason;
    }
    // --prefix=<folder>, NAME=<path>, make -C<folder>
    const [, name, value] = text.match(/^((?:--?)?[\w-]+)=(.*)$/s) ?? text.match(/^(-C)([.~/\\$].*)$/s) ?? [null, text, null];
    const folderWord = FOLDER_OPTIONS.has(name) ? value ?? nextWord : undefined;
    const worked = folderWord === undefined ? {} : workFolder(folderWord, folder, command, toplevel);
    if (worked.reason) return worked.reason;
    const named = /[\n]|:\/\//.test(value ?? text) ? null : pathOfWord(value ?? text, folder, command);
    if (named !== null && namesOtherCheckout(named, toplevel)) {
      return `the command names ${value ?? text}, in another git checkout`;
    }
    const isOutput = tokens[index - 1]?.operator && tokens[index - 1].text === '>';
    if (named !== null && !isOutput) namedPaths.push(named);
  }
  return null;
}

// Where the folder a cd or its like changes to stands: its first word that is no option (-Path, --) and not cmd's /d;
// -1 without one (the home folder).
function folderOperandIndex(tokens, start) {
  const end = tokens.findIndex((token, index) => index >= start && token.operator);
  const words = tokens.slice(start, end === -1 ? undefined : end).map(token => token.text);
  const found = words.findIndex((word, index) => !/^-(?:-$|\w)/.test(word) && !(word.toLowerCase() === '/d' && index < words.length - 1));
  return found === -1 ? -1 : start + found;
}

// What a cached result is filed under, or why the cache is off for this run: the tree hash only describes the files
// when nothing is uncommitted or untracked (ignored files, such as build output, do not count). The status flags
// override a repo's own settings that would hide untracked files or changed submodules. The hash describes only this
// checkout, without the folders it ignores: a command that tests another one must not be filed under it. namedFiles, the
// hash of the files the command names, is kept beside the pass and not in the key: a failure then counts for the
// command, whatever those files held.
function cacheKeyFor(command, usePwsh) {
  const top = gitRun(['rev-parse', '--show-toplevel']);
  if (top.error) return { reason: `git could not run (${top.error.code || top.error.message})` };
  const toplevel = top.output;
  if (toplevel === null) return { reason: 'not inside a git checkout' };
  const status = gitOutput(['status', '--porcelain', '--untracked-files=normal', '--ignore-submodules=none']);
  if (status === null) return { reason: 'git status failed' };
  if (status !== '') return { reason: 'uncommitted or untracked files' };
  // git status does not show edits to assume-unchanged (lower-case tag) or skip-worktree ('S') files; ls-files lists only
  // the folder it runs in
  const tags = gitOutput(['ls-files', '-v'], { cwd: toplevel, maxBuffer: GIT_LIST_MAX_BYTES });
  if (tags === null) return { reason: 'git ls-files failed' };
  if (tags.split('\n').some(line => /^[a-zS] /.test(line))) return { reason: 'files hidden from git status (assume-unchanged or skip-worktree)' };
  const tree = gitOutput(['rev-parse', 'HEAD^{tree}']);
  if (tree === null) return { reason: 'no commit yet' };
  const checkout = realExistingPath(path.resolve(toplevel));
  const namedPaths = [];
  const otherFolder = isIgnoredFolder(process.cwd())
    ? 'git ignores this folder' : otherFolderReason(command, usePwsh, checkout, process.cwd(), namedPaths);
  if (otherFolder === UNCLOSED_REASON) return { reason: otherFolder };
  if (otherFolder) return { reason: `${otherFolder}; start heavy.mjs in the folder under test` };
  const relativeCwd = path.relative(path.resolve(toplevel), process.cwd()).split(path.sep).join('/');
  // pipefail in the key: a pass an older heavy.mjs stored without it may be a failure that a pipe hid
  const shell = usePwsh ? 'pwsh' : 'bash -o pipefail';
  // the environment that commonly changes what a suite does: CI mode, NODE_ENV and the Node version
  const environment = [process.env.CI || '', process.env.NODE_ENV || '', process.version];
  const key = crypto.createHash('sha256').update([tree, relativeCwd, shell, command, ...environment].join('\n')).digest('hex').slice(0, CACHE_KEY_LENGTH);
  return { key, tree, namedFiles: namedFilesHash(namedPaths) };
}

function cachePathFor(key) {
  return path.join(CACHE_DIR, `${key}.json`);
}

// Beside a stored pass: when a run filed under the key last failed. It is never printed as a result.
function failurePathFor(key) {
  return path.join(CACHE_DIR, `${key}.failed.json`);
}

// In ms since 1970; 0 when no failure is noted.
function lastFailureAt(key) {
  try {
    return JSON.parse(fs.readFileSync(failurePathFor(key), 'utf8')).failedAt;
  } catch {
    return 0;
  }
}

// A stored pass younger than CACHE_MAX_AGE_MS, newer than the last failure and of the same named files, or null.
function readCachedPass({ key, namedFiles }) {
  try {
    const entry = JSON.parse(fs.readFileSync(cachePathFor(key), 'utf8'));
    const isCurrent = Date.now() - entry.storedAt <= CACHE_MAX_AGE_MS && entry.storedAt > lastFailureAt(key);
    return isCurrent && entry.namedFiles === namedFiles ? entry : null;
  } catch {
    return null;
  }
}

// A failure makes an older pass of the same key worthless. The note outlasts the pass, so a run that started before the
// failure does not store its own pass afterwards; each step is tried even when the other is refused.
function noteFailure(key) {
  const passPath = cachePathFor(key);
  const hadPass = fs.existsSync(passPath);
  const steps = [
    () => {
      fs.mkdirSync(CACHE_DIR, { recursive: true });
      lib.writeFileAtomic(failurePathFor(key), JSON.stringify({ failedAt: Date.now() }));
    },
    () => fs.rmSync(passPath, { force: true }),
  ];
  for (const step of steps) {
    try {
      step();
    } catch (error) {
      console.log(`heavy: failure not noted in the cache (${error.code || error.message})`);
    }
  }
  if (hadPass && !fs.existsSync(passPath)) console.log('heavy: stored pass removed (the same command has now failed on this tree)');
}

// Removes entries past their age, so the folder stays small.
function pruneCache() {
  for (const name of fs.readdirSync(CACHE_DIR)) {
    const filePath = path.join(CACHE_DIR, name);
    const ageMs = Date.now() - (fs.statSync(filePath, { throwIfNoEntry: false })?.mtimeMs ?? Date.now());
    if (ageMs > CACHE_MAX_AGE_MS) fs.rmSync(filePath, { force: true });
  }
}

// Stores a pass only when the run left the tree and the files its command names as it found them: a job that changed
// them tested other code. Not
// when the same command failed on this tree since the run started (two runs side by side): the failure counts.
async function storePass(cache, command, usePwsh, startedAt, seconds, logPath, tail) {
  const after = cacheKeyFor(command, usePwsh);
  if (after.key !== cache.key) {
    console.log(`heavy: pass not cached (${after.reason || 'the job changed the files'})`);
    return;
  }
  fs.mkdirSync(CACHE_DIR, { recursive: true });
  pruneCache();
  // taken before the check, so a failure noted after it is newer than this pass
  const storedAt = Date.now();
  if (lastFailureAt(cache.key) >= startedAt) {
    console.log('heavy: pass not cached (the same command failed on this tree while it ran)');
    return;
  }
  if (after.namedFiles !== cache.namedFiles) {
    console.log('heavy: pass not cached (a file that the command names changed while it ran)');
    return;
  }
  // a temporary file of its own per process: two runs storing one key together never share it
  lib.writeFileAtomic(cachePathFor(cache.key), JSON.stringify({ storedAt, tree: cache.tree, namedFiles: cache.namedFiles, commandHash: shortHash(command), seconds, logPath, tail }));
}

function printCachedPass(entry) {
  const when = lib.localIso(new Date(entry.storedAt));
  console.log(`heavy: exit 0 (cached: this command passed on the same clean tree ${entry.tree.slice(0, 10)} at ${when}, in ${entry.seconds} s; HEAVY_NO_CACHE=1 runs it again) | log ${entry.logPath}`);
  if (entry.tail.length > 0) console.log(entry.tail.slice(-PASS_TAIL_LINES).join('\n'));
}

async function main() {
  const { usePwsh, useCache, isGate, command, error } = parseArguments(process.argv.slice(2));
  if (error) {
    console.error(`heavy: ${error}\n${USAGE_TEXT}`);
    return USAGE_EXIT_CODE;
  }
  for (const directory of [LOCK_DIR, LOG_DIR]) fs.mkdirSync(directory, { recursive: true });
  // HEAVY_NO_CACHE=1 skips only the reading: the forced run still replaces or removes the stored pass
  const readPass = wanted => (process.env.HEAVY_NO_CACHE === '1' ? null : readCachedPass(wanted));
  let cache = useCache ? cacheKeyFor(command, usePwsh) : null;
  if (cache?.key) {
    const cached = readPass(cache);
    if (cached) {
      printCachedPass(cached);
      return 0;
    }
  } else if (cache) {
    console.log(`heavy: cache off for this run (${cache.reason})`);
  }
  const limits = readLimits();
  const lockPath = path.join(LOCK_DIR, `${process.pid}${LOCK_SUFFIX}`);
  let job = null;
  let jobLog = null;
  // Ctrl+C, a termination signal or a hang-up while waiting or running: stop the job's whole tree by PID and free the
  // slot before exiting
  const leave = (exitCode, cause) => {
    stopJob(job);
    removeLock(lockPath);
    // the log and a redirected output are still read after the caller has gone: a cut-off run must not look complete
    const stopped = `heavy: stopped (${cause}), exit ${exitCode}, the job ${job ? 'did not finish' : 'was not started'}\n`;
    if (jobLog && !jobLog.writableEnded) jobLog.write(stopped);
    try {
      // written at once, since the exit below waits for no stream
      fs.writeSync(process.stdout.fd, stopped);
    } catch {
      // nobody reads the output any more: the exit code stays
    }
    // the log's queued writes need the event loop: end the stream first, but never hang on it
    if (!jobLog) process.exit(exitCode);
    setTimeout(() => process.exit(exitCode), LOG_END_WAIT_MS).unref();
    jobLog.end(() => process.exit(exitCode));
  };
  for (const [signal, exitCode] of [['SIGINT', 130], ['SIGTERM', 143], ['SIGHUP', 129]]) process.once(signal, () => leave(exitCode, signal));
  // TaskStop and a killed shell end only the process they started: when the caller is gone nobody waits for the result,
  // so a waiting run leaves the line and a running job is ended with its tree
  if (PARENT_GONE_AT_START) {
    console.log('heavy: note: the program that started this run does not answer, so its end is not watched');
  } else {
    setInterval(() => {
      if (parentGone()) leave(PARENT_GONE_EXIT_CODE, 'its caller ended');
    }, PARENT_POLL_MS).unref();
  }
  try {
    // before the wait: a PC without Git Bash would otherwise wait for a slot and then fail
    const shell = shellFor(usePwsh, command);
    if (!shell) {
      console.log(usePwsh
        ? 'heavy: could not start pwsh: not found on PATH (install PowerShell 7)'
        : 'heavy: Git Bash not found, so the shell could not be started (install Git for Windows or set gitBash in pc-profile.json)');
      return START_FAILED_EXIT_CODE;
    }
    const waitStartedAt = Date.now();
    const reason = await takeSlot(lockPath, limits, isGate);
    if (reason) {
      console.log(`heavy: not started after ${Math.round((Date.now() - waitStartedAt) / 1000)} s (${reason}); ask before running it anyway`);
      return NO_SLOT_EXIT_CODE;
    }
    // the same command may have passed on this tree while this run waited, and the tree may have changed meanwhile
    if (cache?.key) {
      cache = cacheKeyFor(command, usePwsh);
      const passedWhileWaiting = cache.key ? readPass(cache) : null;
      if (passedWhileWaiting) {
        printCachedPass(passedWhileWaiting);
        return 0;
      }
    }
    const logPath = logPathFor(command);
    const startedAt = Date.now();
    lowerOwnPriority();
    const result = await runJob(shell, logPath, (child, log) => {
      job = child;
      jobLog = log;
    });
    const seconds = Math.round((Date.now() - startedAt) / 100) / 10;
    recordDuration(command, seconds, result.code);
    if (cache?.key && result.code === 0) {
      try {
        await storePass(cache, command, usePwsh, startedAt, seconds, logPath, result.tail);
      } catch (cacheError) {
        // a lost cache entry only costs a later rerun; the job's own result stands
        console.log(`heavy: pass not cached (${cacheError.code || cacheError.message})`);
      }
    } else if (cache?.key) {
      // the key from before the job: a failing run often leaves reports behind, which would turn the cache off now
      noteFailure(cache.key);
    }
    const signalText = result.signal ? ` (${result.signal})` : '';
    console.log(`heavy: exit ${result.code}${signalText} after ${seconds} s | log ${logPath}`);
    const printedTail = result.code === 0 ? result.tail.slice(-PASS_TAIL_LINES) : result.tail;
    if (printedTail.length > 0) console.log(printedTail.join('\n'));
    if (result.code === CLOSED_PIPE_EXIT_CODE) {
      console.log('heavy: exit 141: a stage of a pipe wrote after the next one had stopped reading (| head, | grep -q); run the command without that pipe, heavy.mjs keeps the full log and prints only the tail');
    }
    return result.code;
  } finally {
    removeLock(lockPath);
  }
}

try {
  process.exitCode = await main();
} catch (error) {
  // told apart from a failing job (whose own code is passed through)
  console.error(`heavy: internal error: ${error.stack || error.message || error}`);
  process.exitCode = INTERNAL_ERROR_EXIT_CODE;
}

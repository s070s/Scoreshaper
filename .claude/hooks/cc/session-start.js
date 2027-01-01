'use strict';
// SessionStart: time, workflow settings, project resume task, personal instruction file, git state and task list into context; records the session start time. (A client without hook
// events runs it from its plugin on the first prompt of a primary agent and adds its output to the system prompt.)
const fs = require('fs');
const os = require('os');
const path = require('path');
const lib = require('./boot').loadLib('session-start', 'context', ['./git', './wip']);
// lib.js does not re-export the per-repo snapshot path
const git = require('./git');
const wip = require('./wip');

// Lines per section (its `$ command` header included), so a long git status or task list cannot push out the git log:
// the context lines above the sections (ten at most) plus these come to about 65 lines.
const STATUS_MAX_LINES = 20;
const LOG_MAX_LINES = 11;
const TASK_LIST_MAX_LINES = 12;
const RESUME_LINE_MAX_CHARS = 240;
// The project's local instruction file is shown up to this length: a client may keep only a preview of a longer hook output.
const LOCAL_INSTRUCTIONS_MAX_CHARS = 4000;
// A commit subject or status line can run to paragraph length; the head of it shows the repo's message style.
const GIT_LINE_MAX_CHARS = 120;
// The commits Claude Code's own gitStatus block already lists (the 5 newest) when client.json nativeGitStatus is set.
const NATIVE_LOG_COMMITS = 5;
const LOG_COMMITS = 10;
const RESUME_INDEX_MAX_BYTES = 1024 * 1024;
// workflow.mjs runs before the git commands; a stall must not use up the time they need
const WORKFLOW_TIMEOUT_MS = 5000;
const COMPACT_NOTE = lib.client.compactNote;
const JUSTFILE_NAMES = ['justfile', 'Justfile', '.justfile'];
const MISE_FILE_NAMES = ['mise.toml', '.mise.toml'];
const BYTES_PER_GB = 1024 ** 3;
// install.ps1 rounds the RAM it reads; allow for that rounding
const RAM_TOLERANCE_GB = 1;
// hooks.log can hold megabytes; the errors since the last start are at its end
const LOG_TAIL_BYTES = 64 * 1024;
// a hook that failed and let the call through: proc.js main() writes these
const HOOK_ERROR_PATTERN = /^(\S+) ([\w-]+): error: (.*)$/;
const LAST_START_FILE = 'session-start.last';

function outputLines(result) {
  if (result.status !== 0) return [];
  return result.stdout.replace(/\s+$/, '').split(/\r?\n/).filter(line => line !== '');
}

function hasAnyFile(directory, names) {
  return names.some(name => fs.existsSync(path.join(directory, name)));
}

// True when one of the names exists in cwd or in a folder above it up to the repo top (just and mise search upward too).
function hasFileUpToRoot(cwd, root, names) {
  const top = path.resolve(root);
  for (let directory = path.resolve(cwd); ; directory = path.dirname(directory)) {
    if (hasAnyFile(directory, names)) return true;
    if (directory.toLowerCase() === top.toLowerCase() || path.dirname(directory) === directory) return false;
  }
}

function shortLine(line) {
  return line.length <= GIT_LINE_MAX_CHARS ? line : `${line.slice(0, GIT_LINE_MAX_CHARS - 3)}...`;
}

// git's own first error line, or why it did not run.
function failureText(result) {
  return result.stderr.trim().split(/\r?\n/)[0] || lib.describeRunFailure(result);
}

// One just or mise list under its command; a failed run says why, an empty list is left out.
function taskSection(header, result) {
  if (result.status !== 0) return [shortLine(`${header} (failed: ${failureText(result)})`)];
  const lines = outputLines(result);
  return lines.length === 0 ? [] : cappedSection([header, ...lines].map(shortLine), TASK_LIST_MAX_LINES);
}

function readTail(file, byteCount) {
  const descriptor = fs.openSync(file, 'r');
  try {
    const size = fs.fstatSync(descriptor).size;
    const buffer = Buffer.alloc(Math.min(size, byteCount));
    fs.readSync(descriptor, buffer, 0, buffer.length, size - buffer.length);
    return buffer.toString('utf8');
  } finally {
    fs.closeSync(descriptor);
  }
}

// One line naming the hooks that failed since the previous session start: only hooks.log records them, and nothing else
// says to look there. null without any, at the first start, or when either file cannot be read.
function hookErrorLine(now) {
  try {
    const marker = path.join(lib.TEMP_DIR, LAST_START_FILE);
    const previous = fs.existsSync(marker) ? Date.parse(fs.readFileSync(marker, 'utf8')) : NaN;
    lib.writeFileAtomic(marker, now.toISOString());
    if (Number.isNaN(previous) || !fs.existsSync(lib.LOG_FILE)) return null;
    const errors = readTail(lib.LOG_FILE, LOG_TAIL_BYTES).split('\n')
      .map(line => HOOK_ERROR_PATTERN.exec(line.trim()))
      .filter(match => match && Date.parse(match[1]) > previous);
    if (errors.length === 0) return null;
    const [, , hook, message] = errors[errors.length - 1];
    return `${shortLine(`hook errors since the last session start (${errors.length}): ${hook}: ${message}`)}; all in ${lib.LOG_FILE}`;
  } catch {
    return null;
  }
}

// A truthy environment value: set, and not "0" or "false".
function envIsOn(name) {
  const value = (process.env[name] || '').trim().toLowerCase();
  return value !== '' && value !== '0' && value !== 'false';
}

// The value of a settings key in a JSON settings file; undefined when the file or the key is missing or unreadable.
function settingValue(file, key) {
  try {
    const settings = JSON.parse(fs.readFileSync(file, 'utf8'));
    return settings && typeof settings === 'object' ? settings[key] : undefined;
  } catch {
    return undefined;
  }
}

// True when the client's own context already carries the git status and the 5 newest commits (Claude Code's gitStatus
// block): client.json nativeGitStatus lists the environment variables that switch that block off, and the settings key
// (includeGitInstructions) that does the same when false. The client merges its settings files (docs/CLIENT-FACTS.md),
// so the key is read in the config dir's settings.json and then in the project's files (root = the repo top), and the
// last file that sets it wins.
function nativeGitStatusShown(root) {
  const native = lib.client.nativeGitStatus;
  if (!native) return false;
  if ((native.offWhenEnv || []).some(envIsOn)) return false;
  const settingsFiles = [
    path.join(lib.configDir(), 'settings.json'),
    ...(native.projectSettingsFiles || []).map(relativeFile => path.join(root, relativeFile)),
  ];
  const values = settingsFiles.map(file => settingValue(file, native.offWhenSetting)).filter(value => typeof value === 'boolean');
  return values.length === 0 || values[values.length - 1] !== false;
}

// The lines of `git status -sb` under their command. With the native block shown only the branch line is wanted, which
// the snapshot's run has already read (branchLine); without it a second run leaves the untracked files out.
function statusSection(cwd, nativeShown, branchLine) {
  const header = nativeShown ? '$ git status -sb (branch line; the files are in the gitStatus block above)' : '$ git status -sb';
  if (nativeShown && branchLine) return [header, branchLine];
  const gitEnv = { ...process.env, GIT_OPTIONAL_LOCKS: '0', LC_ALL: 'C' };
  const untracked = nativeShown ? ['-uno'] : [];
  const result = lib.run('git', ['-C', cwd, '-c', 'color.ui=never', 'status', '-sb', ...untracked], { env: gitEnv });
  if (result.status !== 0) return [`$ git status -sb (failed: ${failureText(result)})`];
  const lines = outputLines(result);
  return [header, ...(nativeShown ? lines.slice(0, 1) : lines)];
}

// The branch line of `git status -sb` and the later commits: what the native block lacks (its ahead/behind and older log).
function gitSections(cwd, nativeShown, branchLine) {
  const statusLines = statusSection(cwd, nativeShown, branchLine);
  const logArguments = nativeShown ? ['--skip', String(NATIVE_LOG_COMMITS), '-n', String(LOG_COMMITS - NATIVE_LOG_COMMITS)] : ['-n', String(LOG_COMMITS)];
  const logHeader = `$ git log --oneline ${logArguments.join(' ')}`;
  const logLines = outputLines(lib.run('git', ['-C', cwd, 'log', '--oneline', ...logArguments]));
  return [
    ...cappedSection(statusLines.map(shortLine), STATUS_MAX_LINES),
    ...cappedSection([logHeader, ...logLines].map(shortLine), LOG_MAX_LINES),
  ];
}

// One line when the CPU threads or RAM differ from what install.ps1 recorded, so its limits get refreshed.
function hardwareNotice() {
  const profile = lib.readPcProfile();
  if (!profile) return `no pc-profile.json: run install.ps1 -Clients ${lib.client.id} so limits fit this PC`;
  const threads = os.cpus().length;
  const ramGb = Math.round(os.totalmem() / BYTES_PER_GB);
  const threadsChanged = Number.isInteger(profile.threads) && profile.threads !== threads;
  const ramChanged = typeof profile.ramGb === 'number' && Math.abs(profile.ramGb - ramGb) > RAM_TOLERANCE_GB;
  if (!threadsChanged && !ramChanged) return null;
  return `hardware changed since the last install (${profile.threads} -> ${threads} threads, ${profile.ramGb} -> ${ramGb} GB): `
    + `run install.ps1 -Clients ${lib.client.id} -SkipToolkit -SkipPlugins`;
}

// The active workflow settings as one line (scripts/workflow.mjs line, which reads the project file from cwd); null when
// the script is missing. A script that fails is named: its settings may forbid a commit.
function workflowLine(cwd) {
  const configDir = lib.configDir();
  const script = path.join(configDir, 'scripts', 'workflow.mjs');
  if (!fs.existsSync(script) || !fs.existsSync(cwd)) return null;
  const result = lib.run(process.execPath, [script, 'line', '--config-dir', configDir], { cwd, timeout: WORKFLOW_TIMEOUT_MS });
  if (result.status !== 0) return shortLine(`workflow: settings could not be read (${lib.describeRunFailure(result)}): ask before committing`);
  const line = result.stdout.trim();
  return line === '' ? null : line;
}

// One line with the project's resume task, from the index that scripts/tasks.mjs build writes (resume_task_id and
// resume_label are already decided there); null when there is no index or it is not the expected shape.
function oneLine(text) {
  return text.replace(/[\r\n]/g, ' ');
}

// The main worktree of a repo: the parent of its common git dir. Null for a bare repo or a submodule.
function mainWorktree(commonDir) {
  return commonDir && path.basename(commonDir) === '.git' ? path.dirname(commonDir) : null;
}

// The repo top that holds relativePath. A linked worktree has no copy of an uncommitted, ignored or local file or folder
// (.agents/project): when its own is missing, the main worktree's is used; the worktree's own wins when it exists.
function topHolding(relativePath, top, commonDir) {
  if (fs.existsSync(path.join(top, relativePath))) return top;
  const mainTop = mainWorktree(commonDir);
  return mainTop && fs.existsSync(path.join(mainTop, relativePath)) ? mainTop : top;
}

function resumeTaskLine(projectRoot) {
  const indexFile = path.join(projectRoot, '.agents', 'project', 'tasks', 'index.json');
  try {
    if (fs.statSync(indexFile).size > RESUME_INDEX_MAX_BYTES) return null;
    const index = JSON.parse(fs.readFileSync(indexFile, 'utf8'));
    if (index === null || typeof index !== 'object' || typeof index.resume_label !== 'string') return null;
    const label = oneLine(index.resume_label);
    if (index.resume_task_id === null) return `project tasks: ${label}`.slice(0, RESUME_LINE_MAX_CHARS);
    if (typeof index.resume_task_id !== 'string') return null;
    const task = Array.isArray(index.tasks) ? index.tasks.find(entry => entry && entry.task_id === index.resume_task_id) : null;
    const title = task && typeof task.title === 'string' ? ` ${oneLine(task.title)}` : '';
    return `project tasks, resume (${label}): ${oneLine(index.resume_task_id)}${title}`.slice(0, RESUME_LINE_MAX_CHARS);
  } catch (error) {
    return null;
  }
}

// One line naming the project memory index when it holds entries (a "- " line each), so a fact an agent recorded
// there is found in the next session; null when the file is missing, unreadable, over 1 MB or has no entry.
function projectMemoryLine(projectRoot) {
  const memoryFile = path.join(projectRoot, '.agents', 'project', 'memory', 'MEMORY.md');
  try {
    if (fs.statSync(memoryFile).size > RESUME_INDEX_MAX_BYTES) return null;
    const entries = fs.readFileSync(memoryFile, 'utf8').split(/\r?\n/).filter(line => line.startsWith('- ')).length;
    return entries === 0 ? null : `project memory: ${entries} ${entries === 1 ? 'entry' : 'entries'} in ${memoryFile}`;
  } catch (error) {
    return null;
  }
}

// The project's local instruction file (the user's personal, git-ignored rules) under a header with its path, for a client
// that does not read it itself (client.json showLocalInstructions); no lines when it is missing or blank.
function localInstructionLines(top, commonDir, cwd) {
  if (!lib.client.showLocalInstructions) return [];
  const name = lib.client.localInstructionFile;
  const file = path.join(top ? topHolding(name, top, commonDir) : cwd, name);
  const header = `personal overrides for this project, ${file}:`;
  let text = '';
  try {
    text = fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '').trim();
  } catch (error) {
    return error.code === 'ENOENT' ? [] : [`${header} could not be read (${error.code || error.message})`];
  }
  if (text === '') return [];
  const lines = [header, ...text.slice(0, LOCAL_INSTRUCTIONS_MAX_CHARS).split(/\r?\n/)];
  const left = text.length - LOCAL_INSTRUCTIONS_MAX_CHARS;
  if (left > 0) lines.push(`... (+${left} more characters: read the rest in that file)`);
  return lines;
}

// The section's lines, cut to maxLines with a marker saying how many were left out.
function cappedSection(lines, maxLines) {
  if (lines.length <= maxLines) return lines;
  return [...lines.slice(0, maxLines - 1), `... (+${lines.length - maxLines + 1} more)`];
}

lib.main('session-start', input => {
  const source = lib.field(input, 'source');
  const cwdField = lib.field(input, 'cwd');
  const cwd = typeof cwdField === 'string' && cwdField !== '' ? cwdField : process.cwd();
  const now = new Date();
  const lines = [`now ${lib.localIso(now)} local | ${now.toISOString().slice(0, 19)}Z UTC`];

  // kept when it exists, so a resumed session keeps its original start; touched, so the sweep keeps it
  const sessionId = lib.field(input, 'session_id');
  const startFile = lib.startFilePath(sessionId);
  lib.touchSessionFiles(sessionId); // the start, attributed and per-repo snapshot files
  if (startFile && !fs.existsSync(startFile)) lib.tryWriteFile('session-start', startFile, String(Math.floor(now.getTime() / 1000)));
  // one call gives the top level and the common git dir (git 2.31 and later)
  const topLevel = lib.run('git', ['-C', cwd, 'rev-parse', '--path-format=absolute', '--show-toplevel', '--git-common-dir'],
    { env: { ...process.env, LC_ALL: 'C' } });
  if (topLevel.status !== 0 && !lib.isNoRepository(topLevel)) {
    lines.push(shortLine(`git failed (${failureText(topLevel)}): no git lines and no uncommitted check until it works`));
  }
  const [top = null, commonDirText = null] = topLevel.status === 0 ? topLevel.stdout.trim().split('\n').map(line => line.trim()) : [];
  const commonDir = commonDirText ? path.resolve(commonDirText) : null;
  const transcriptPath = lib.field(input, 'transcript_path');
  const foundWip = wip.findWipFile(transcriptPath, top ? [cwd, top] : [cwd], sessionId);
  // only when there is a wip memory to read, and with its path
  if (source === 'compact' && foundWip) {
    const otherNote = '. Another session wrote it: continue or delete it only if this session took over its task.';
    lines.push(`${COMPACT_NOTE} The file: ${foundWip.file}${foundWip.otherSession ? otherNote : ''}`);
  }
  // Named here, so that no session loads these skills only to look. The worktrees of a repo share the memory folder of its
  // main one (docs/CLIENT-FACTS.md).
  const directories = [cwd, top, mainWorktree(commonDir)].filter(Boolean);
  const cleanupNotes = wip.findCleanupNotes(transcriptPath, directories);
  if (cleanupNotes.length > 0) lines.push(`pending cleanup: ${cleanupNotes.join(', ')} (skill session-closeout, "At the start of a session")`);
  const ledger = wip.findLedger(transcriptPath, directories, sessionId);
  if (ledger) lines.push(`program ledger: ${ledger} (skill program-ledger)`);
  const notice = hardwareNotice();
  if (notice) lines.push(notice);
  const hookErrors = source === 'compact' ? null : hookErrorLine(now);
  if (hookErrors) lines.push(hookErrors);
  const workflow = workflowLine(cwd);
  if (workflow) lines.push(workflow);
  // the task index sits under the repo top (scripts/tasks.mjs), whatever folder the session was launched in
  const projectRoot = top ? topHolding(path.join('.agents', 'project'), top, commonDir) : cwd;
  const resumeLine = resumeTaskLine(projectRoot);
  if (resumeLine) lines.push(resumeLine);
  const memoryLine = projectMemoryLine(projectRoot);
  if (memoryLine) lines.push(memoryLine);
  lines.push(...localInstructionLines(top, commonDir, cwd));

  if (top) {
    // what is already uncommitted in this repo now, so the Stop hook only blocks for changes made later; one file per
    // repo (a stop in another repo finds none and goes by the session start time instead)
    const snapshotFile = git.repoSnapshotFilePath(sessionId, top);
    let snapshot = null;
    if (source !== 'compact' && snapshotFile && !fs.existsSync(snapshotFile)) {
      // no snapshot when git failed: a wrong one would count the user's own dirty files as the session's
      snapshot = git.statusSnapshot(cwd, top);
      if (snapshot) lib.tryWriteFile('session-start', snapshotFile, JSON.stringify(snapshot.signatures));
    }
    lines.push(...gitSections(cwd, nativeGitStatusShown(top), snapshot && snapshot.branchLine));
    // the cheap file check first: the PATH walk of resolveCommand costs tens of ms
    if (hasFileUpToRoot(cwd, top, JUSTFILE_NAMES)) {
      const just = lib.resolveCommand('just');
      if (just) lines.push(...taskSection('$ just --list', lib.run(just, ['--list'], { cwd })));
    }
    if (hasFileUpToRoot(cwd, top, MISE_FILE_NAMES)) {
      const mise = lib.resolveCommand('mise');
      if (mise) lines.push(...taskSection('$ mise tasks', lib.run(mise, ['tasks'], { cwd })));
    }
  }

  lib.writeOut(lines.join('\n') + '\n');
});

'use strict';
// What sweep.js and the stop-stale-processes skill share about this PC's processes: the Windows process list and Git
// Bash's own process table, which process is orphaned (its starter is gone) or left behind by a killed shell, which
// kinds this tooling starts (Git's Unix tools, wait-loop shells, test browsers, lighthouse runs, heavy.mjs and test
// runs), the stop/report verdict of the sweep, the command-line masking for logs, and the stop by PID that checks the
// start time first. The caller loads lib.js through boot.js before requiring this file.
const fs = require('fs');
const os = require('os');
const path = require('path');

const lib = require('./lib');
const waitloop = require('./waitloop');
const LOGGED_COMMAND_CHARS = 200;
// masking rarely lengthens a command line, so the first 1000 characters hold the 200 that are logged
const REDACTED_INPUT_CHARS = 1000;
// the value after a flag naming a password, token, secret, key or credential (--access-token, --client-secret,
// --private-key-passphrase, -Token:x; with a slash only when : or = follows: /password:x, not the path /secrets …)
const SECRET_VALUE_PATTERN = /((?:^|[\s"'])(?:--?|\/(?=[\w-]+[:=]))[\w-]*(?:password|passwd|passphrase|pass|pwd|token|secret|key|credential)s?(?:=|:\s*|\s+))(?!\*{3}(?:["'\s\\]|$))("[^"]*"|'[^']*'|\S+)/gi;
// such a flag with : or =, or openssl's pass:, whose argument is quoted as a whole ("/password:two words"): up to the
// closing quote
const QUOTED_SECRET_ARGUMENT_PATTERN = /((?:^|\s)(\\?["'])(?:(?:--?|\/(?:p(?:roperty)?:)?)[\w-]*(?:password|passwd|passphrase|pass|pwd|token|secret|key|credential)s?[:=]|pass:)(?!\s*\2))(?:\\\2|(?!\2).)+/gi;
// an Authorization header's name, with the quote that closes it in JSON or a PowerShell hashtable; its value (any
// scheme) goes up to the closing quote around the header and takes what is glued to that quote ("... Bearer "abc) unless
// that starts with a separator, as in JSON. Unquoted it is one word, or two for a scheme and its value: any word after a
// known scheme, but no flag, quoted text or URL after another one
const AUTHORIZATION_NAME_PATTERN = /authorization(?:\\?["'])?\s*[:=]\s*/gi;
const GLUED_TO_QUOTE = String.raw`(?:(?![,;&|)}\]])(?:"[^"]*"|'[^']*'|\S)+)?`;
const GLUED_TO_QUOTE_PATTERN = new RegExp(`^${GLUED_TO_QUOTE}`);
// a header whose quote closes before any value but its scheme: the value is what follows the quote
const HEADER_WITHOUT_VALUE = /^\s*(?:(?:bearer|basic|token|apikey)\s*)?$/i;
const QUOTED_VALUE = `(?:"[^"]*"|'[^']*')${GLUED_TO_QUOTE}`;
const UNQUOTED_AUTHORIZATION_VALUE = new RegExp(String.raw`^(?:(?:bearer|basic|token|apikey)\s+(?:${QUOTED_VALUE}|\S+)`
  + String.raw`|${QUOTED_VALUE}|\S+(?:\s+(?!-|["']|\S*:\/\/)\S+)?)`, 'i');
// npm's //registry/:_authToken and :_password, set or passed with a space or =
const NPM_SECRET_PATTERN = /((?:^|[\s"'/:])_(?:auth(?:token)?|password)(?:=|\s+))("[^"]*"|'[^']*'|\S+)/gi;
// openssl's -passin pass:VALUE and -passout pass:VALUE
const OPENSSL_PASSWORD_PATTERN = /((?:^|[\s"'])pass:)("[^"]*"|'[^']*'|[^\s"']+)/gi;
// mysql's -pVALUE: lower-case and attached only, so -p 3000, mkdir -p and -Path stay readable
const ATTACHED_PASSWORD_PATTERN = /((?:^|\s)-p)(?=[^\s-])(\S+)/g;
// the password of a user:password@host URL, which may hold an @ itself: up to the last one before the path (the
// lookbehind, unlike \b, keeps long dotted words fast)
const URL_PASSWORD_PATTERN = /((?<![\w+.-])[a-z][\w+.-]*:\/\/[^\s/:@]*:)[^\s/]+@/gi;
// NAME=value (PGPASSWORD=..., set API_KEY=..., /p:Password=...) where NAME holds a secret-like word
const ASSIGNED_SECRET_PATTERN = /((?:^|[\s&|;:"'?])[\w.-]*(?:password|passwd|passphrase|pwd|token|secret|(?:api|access|private|client|secret|account|subscription|ssh)[_.-]?key|credential)[\w.-]*\s*=\s*)("[^"]*"|'[^']*'|[^\s&|;"']+)/gi;
// a JSON member named like a secret ("password":"x", also with the quotes escaped as in a shell argument)
const JSON_SECRET_PATTERN = /(\\?"[\w.-]*(?:password|passwd|passphrase|pwd|token|secret|api[_-]?key|credential)[\w.-]*\\?"\s*:\s*)(\\?"[^"]*"|'[^']*')/gi;
// ConvertTo-SecureString "x" -AsPlainText: the plain text sits in front of the switch
const SECURE_STRING_PATTERN = /(ConvertTo-SecureString\s+(?:-String\s+)?)("[^"]*"|'[^']*'|[^\s"']+)(?=\s+-AsPlainText)/gi;
// a header value after a header name ending in key, token, secret, password, auth or cookie (X-Api-Key: ...,
// X-Auth-Token: ..., Cookie: ...)
const HEADER_SECRET_PATTERN = /((?:^|[\s"'=])[\w-]*(?:(?:api|access|private|client|secret|account|subscription|ssh)[_.-]?key|key-id|token|secret|password|auth|cookie):\s*(?:(?:bearer|basic|token|apikey)\s+)?)("[^"]*"|'[^']*'|[^\s"']+)/gi;
// a Cookie header holds several name=value pairs: everything up to the closing quote or the line end goes
const COOKIE_HEADER_PATTERN = /((?:^|[\s"'=])cookie:\s*)[^"'\r\n]+/gi;
// a quoted -u "user:pass word": the whole password up to the closing quote goes
const QUOTED_USER_PASSWORD_PATTERN = /((?:^|\s)(?:-u\s*|--user(?:=|\s+))(["'])[^"':]*:)[^"']*(?=\2)/g;
// curl's -u user:password and --user user:password (a URL after -u is not one)
const USER_PASSWORD_PATTERN = /((?:^|\s)(?:-u\s*|--user(?:=|\s+))[^\s:]+:)(?!\/\/)("[^"]*"|'[^']*'|\S+)/g;
// sqlcmd and bcp: -P VALUE
const SQL_PASSWORD_PATTERN = /(\b(?:sqlcmd|bcp)\b[^|&;]*?\s-P\s*)("[^"]*"|'[^']*'|\S+)/gi;
// az, docker, npm, gh ... login -p VALUE / --password VALUE (not login.js or --login)
const LOGIN_PASSWORD_PATTERN = /((?<![\w.-])login(?![\w.-])[^|&;]*?\s(?:-p|--password)(?:=|\s+))("[^"]*"|'[^']*'|\S+)/gi;
// raw control characters other than tab, line feed and carriage return, which make JSON.parse throw
const CONTROL_CHARACTER_PATTERN = /[\u0000-\u0008\u000B\u000C\u000E-\u001F]/g;
const LONG_WORD_PATTERN = /[A-Za-z0-9+=_-]{32,}/g;
// a base64 secret may hold slashes (an AWS secret access key does)
const LONG_WORD_WITH_SLASH_PATTERN = /[A-Za-z0-9+/=_-]{32,}/g;
// a run that starts with a slash or follows one of these is a path (/usr/lib/..., C:/Users/..., ./src/..., ~/x), not a key
const PATH_PRECEDING_CHARACTERS = '.:\\~';
const MASK = '***';
// busy = at least a minute of CPU time, averaging a quarter of one core or more since it started
const BUSY_MIN_CPU_MS = 60 * 1000;
const BUSY_CORE_SHARE = 0.25;
// Git's Unix tools (bash, find, grep, sed, xargs, ...) only ever run under a shell, so an orphan there is a leftover.
// Not mise or WinGet: their node.exe or an agent's executable may be the user's dev server or session; not mingw64
// (git gc).
const TOOL_FOLDER_PATTERNS = ['\\git\\usr\\bin\\'];
const GIT_BIN_FOLDER = '\\bin\\';
const GIT_BASH_NAME = 'bash.exe';
// the user's terminal windows and key agents, which outlive their launcher on purpose
const NEVER_STOPPED_NAMES = new Set(['mintty.exe', 'ssh-agent.exe', 'gpg-agent.exe']);

const MSYS_PATH_PATTERN = '\\usr\\bin\\';
// one line per Git Bash process: its Git Bash PID, Windows PID, parent, session leader and ignored-signal mask (hex),
// read with bash builtins only (fast)
const MSYS_TABLE_SCRIPT = 'for d in /proc/[0-9]*; do read -r w < "$d/winpid" && read -r p < "$d/ppid" && read -r s < "$d/sid" || continue; g=0; while read -r k v; do [ "$k" = "SigIgn:" ] && { g=$v; break; }; done < "$d/status"; echo "${d#/proc/} $w $p $s $g"; done 2>/dev/null; true';
// a shell that exits normally hands its jobs to init; a force-killed one leaves them pointing at itself
const MSYS_INIT_PID = 1;
const SIGHUP_IGNORED_BIT = 1;
const MAX_ANCESTOR_STEPS = 64;
// the program part of a command line (a quoted path or one word), and the shortest arguments that alone match an exec
// stub (shorter ones, such as `sleep 1`'s, could be any shell's)
const PROGRAM_PREFIX = /^\s*(?:"[^"]*"|\S+)\s*/;
const MIN_STUB_ARGUMENTS_LENGTH = 8;
// both start times come from the same Windows value; the margin only absorbs rounding
const START_TIME_TOLERANCE_MS = 100;

// Windows' System process: its start time is the boot time as the clock showed it then
const SYSTEM_PID = 4;
const CLOCK_SET_BACK_MARGIN_MS = 2 * 60 * 1000;
// cmd.exe with /c as one of its first switches (/d /s /c): it runs one command and waits for it
const COMMAND_CMD_PATTERN = /^(?:\/(?![ck])[a-z](?::\w+)?\s*)*\/c/i;

const PROFILE_ROOT_NAME = 'browser-profiles';

// lib.run cuts each query short when less of the hook's own timeout is left
// (AGENT_SWEEP_QUERY_TIMEOUT_MS: tests shorten it)
const QUERY_TIMEOUT_MS = Number(process.env.AGENT_SWEEP_QUERY_TIMEOUT_MS) || 20000;

const BROWSER_NAMES = new Set(['chrome.exe', 'chrome-headless-shell.exe', 'msedge.exe', 'firefox.exe']);
// Playwright's WebKit; Python's Playwright command is also a playwright.exe
const WEBKIT_PATH_PATTERN = /\\webkit-[^\\]*\\/;
const GIT_SHELL_NAMES = new Set(['bash.exe', 'sh.exe']);
const POWERSHELL_NAMES = new Set(['pwsh.exe', 'powershell.exe']);
// Git's own shells only: WSL's System32\bash.exe and others are the user's.
const GIT_SHELL_FOLDERS = ['\\git\\bin\\', '\\git\\usr\\bin\\'];
// A loop keyword (until/while, PowerShell do { } and for (;;)) and, later, a wait that starts a statement (the words of
// pre-bash's wait-loop check), so a search for the text 'while.*sleep' is no loop.
// The statement start and the wait words are pre-bash's (waitloop.js), so while sleep 5, (sleep 5), command sleep,
// /usr/bin/sleep and [Threading.Thread]::Sleep count too. The loop keyword is only looked at, not consumed: a loop
// condition that is itself the wait (while sleep 5) still starts a statement.
const WAIT_LOOP_PATTERN = new RegExp(String.raw`(?:(?:^|[\s;{(&|'"])(?=(?:until|while)\b)|\bdo(?=\s*\{)|\bfor\s*\(\(?\s*;\s*;)[\s\S]*?`
  + `${waitloop.STATEMENT_START}(?:${waitloop.WAIT_COMMANDS}|${waitloop.THREAD_SLEEP_CALL_START})`, 'i');
// The command line an agent's shell tool starts (docs/CLIENT-FACTS.md): Git Bash with -c; PowerShell in a form that
// client.json agentWaitLoopForms names (each client lists the forms its sweep may stop). A wait loop in
// any other form, Codex's tool shell included (its command line is not recorded yet), may be the user's own: reported,
// never stopped.
const GIT_SHELL_SCRIPT = /\s-c\s/i;
// Processes this set-up's agents leave behind (2026-11-24: TaskStop ends only the outer shell, so timeout -> heavy.mjs ->
// bash -> node --test chains and `node -e "for(;;){}"` load generators run on): a node CPU burner, a run of a client's
// heavy.mjs (<config dir>/scripts/heavy.mjs), and any node process (a node --test run and its workers) whose command
// line names a test folder of this client's own temp folder (<temp>/<tempName>/test-*). Stopped only when orphaned,
// with their children first. An endless loop alone is no burner: it may sleep between its rounds (a poller), so it
// must keep a core busy, and one started with nohup is the caller's on purpose.
const BURNER_PATTERN = /\s(?:-e|--eval|-p|--print)\s[\s\S]*?(?:for\s*\(\s*;\s*;\s*\)|while\s*\(\s*(?:true|1)\s*\))/i;
// any heavy.mjs (the skill asks before it stops a session's job that holds one), and one started as <folder>/scripts/heavy.mjs: the
// folder (quoted or not; empty or relative for a relative path) and whether the -- before heavy.mjs's command follows
const HEAVY_RUN_PATTERN = /^(?:"[^"]*"|\S+)\s+(?:-\S+\s+)*(?:"[^"]*[\\/]heavy\.mjs"|\S*[\\/]heavy\.mjs)(?:\s|$)/i;
const SCRIPTS_HEAVY_PATTERN = /^(?:"[^"]*"|\S+)\s+(?:-\S+\s+)*(?:"((?:[^"]*[\\/])?)scripts[\\/]heavy\.mjs"|((?:\S*[\\/])?)scripts[\\/]heavy\.mjs)(?=\s|$)((?:\s+--[a-z]+)*\s+--(?=\s|$))?/i;
const TEST_FOLDER_PREFIX = 'test-';

// pwsh and Windows PowerShell write in the console's code page (437 here) unless told otherwise: a non-ASCII user
// folder would come back as question marks and match none of the own-folder checks. Only the process list is asked for;
// the load line (--report) gets its CPU and RAM from node.
const UTF8_OUTPUT = '[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)';
const PROCESS_QUERY = [
  UTF8_OUTPUT,
  // an error would otherwise be printed and passed over, and the empty or cut-off list end with exit 0
  "$ErrorActionPreference = 'Stop'",
  '$procs = Get-CimInstance Win32_Process | ForEach-Object { [pscustomobject]@{ i = $_.ProcessId; pp = $_.ParentProcessId; n = $_.Name; p = $_.ExecutablePath; c = $_.CommandLine; k = [long](($_.KernelModeTime + $_.UserModeTime) / 10000); t = $(if ($_.CreationDate) { ([DateTimeOffset]$_.CreationDate).ToUnixTimeMilliseconds() } else { 0 }) } }',
  '[pscustomobject]@{ procs = @($procs) } | ConvertTo-Json -Compress -Depth 4',
].join('; ');

// logName: the hooks.log name of the caller. null (one log line) when the text is not JSON even without its control characters: only the process part is skipped.
function parseSystemState(text, logName) {
  try {
    return JSON.parse(text.replace(CONTROL_CHARACTER_PATTERN, ' '));
  } catch (error) {
    lib.log(logName, `process list unreadable, skipping the process part: ${error.message}`);
    return null;
  }
}

// A list without the process that asked for it is incomplete: what it lacks would look gone and unused.
function completeState(state, logName) {
  if (!state) return null;
  if (Array.isArray(state.procs) && state.procs.some(processInfo => processInfo.i === process.pid)) return state;
  lib.log(logName, 'process list unusable (it does not name this run), skipping the process part');
  return null;
}

// How far the clock went back since the boot, 0 when it did not.
function clockSetBackMs(processesById) {
  const system = processesById.get(SYSTEM_PID);
  if (!system || !system.t) return 0;
  const setBackMs = system.t - (Date.now() - os.uptime() * 1000);
  return setBackMs > CLOCK_SET_BACK_MARGIN_MS ? setBackMs : 0;
}

// A parent created after its child means the parent PID was reused. After the clock was set back, a child started since
// has an earlier time than its live parent, by no more than the clock went back.
function startedAfter(parent, child, processesById) {
  return Boolean(parent.t && child.t && parent.t - child.t > clockSetBackMs(processesById));
}

function logClockSetBack(state, logName) {
  if (!state || !Array.isArray(state.procs)) return state;
  const setBackMs = clockSetBackMs(new Map(state.procs.map(processInfo => [processInfo.i, processInfo])));
  if (setBackMs > 0) lib.log(logName, `the clock was set back about ${Math.round(setBackMs / 60000)} min since the boot: start times are read with that margin`);
  return state;
}

function readSystemState(logName) {
  // tests pass a fixed process list instead of this PC's
  if (process.env.AGENT_SWEEP_STATE_FILE) return logClockSetBack(parseSystemState(fs.readFileSync(process.env.AGENT_SWEEP_STATE_FILE, 'utf8'), logName), logName);
  const failures = [];
  for (const shell of ['pwsh', 'powershell.exe']) {
    const result = lib.run(shell, ['-NoProfile', '-NonInteractive', '-Command', PROCESS_QUERY], { timeout: QUERY_TIMEOUT_MS });
    if (result.status === 0 && result.stdout.trim() !== '') return logClockSetBack(completeState(parseSystemState(result.stdout, logName), logName), logName);
    failures.push(`${shell}: ${lib.describeRunFailure(result)}`);
  }
  // lib.run reports a timeout and a program that could not start alike (status -1): without this line the sweep would
  // silently do nothing on a loaded PC
  lib.log(logName, `process query failed (${failures.join('; ')}), no process list`);
  return null;
}

function parseMsysTable(text) {
  const byWindowsPid = new Map();
  const byPid = new Map();
  for (const line of text.split(/\r?\n/)) {
    const fields = line.trim().split(/\s+/);
    const [pid, windowsPid, parentPid, sessionPid] = fields.slice(0, 4).map(Number);
    if (!Number.isInteger(windowsPid) || windowsPid <= 0) continue;
    // only the lowest bit (SIGHUP) matters, and the full 64-bit mask does not fit a JavaScript number
    const ignoresHangup = (parseInt(String(fields[4] || '0').slice(-1), 16) & SIGHUP_IGNORED_BIT) !== 0;
    const entry = { pid, windowsPid, parentPid, sessionPid, ignoresHangup };
    byWindowsPid.set(windowsPid, entry);
    byPid.set(pid, entry);
  }
  return { byWindowsPid, byPid, livePids: new Set(byPid.keys()) };
}

let gitBashLookup;

// Looked up once per run (it may ask git); null when there is none.
function gitBashPath() {
  if (gitBashLookup === undefined) gitBashLookup = lib.findGitBash();
  return gitBashLookup;
}

// The folders of Git's own programs: the usual install folders, plus those of the Git Bash this PC uses (Scoop,
// PortableGit or another folder: <root>\bin\bash.exe or <root>\usr\bin\bash.exe), in the form executablePath gives.
let gitFolders;

function gitProgramFolders() {
  if (gitFolders) return gitFolders;
  const bash = gitBashPath();
  const normalized = bash ? path.win32.normalize(bash).toLowerCase() : '';
  const suffix = [`${MSYS_PATH_PATTERN}${GIT_BASH_NAME}`, `${GIT_BIN_FOLDER}${GIT_BASH_NAME}`].find(candidate => normalized.endsWith(candidate));
  // the root keeps its closing backslash
  const root = suffix ? normalized.slice(0, normalized.length - suffix.length + 1) : null;
  gitFolders = {
    toolFolders: root ? [...TOOL_FOLDER_PATTERNS, `${root}usr${GIT_BIN_FOLDER}`] : TOOL_FOLDER_PATTERNS,
    shellFolders: root ? [...GIT_SHELL_FOLDERS, `${root}${GIT_BIN_FOLDER.slice(1)}`, `${root}usr${GIT_BIN_FOLDER}`] : GIT_SHELL_FOLDERS,
  };
  return gitFolders;
}

// Stands for a table that could not be read: no Git Bash program counts as orphaned then, and any other program that
// looks parentless may have been started by a live Git Bash (Windows lists it with a parent that has exited).
const UNREADABLE_MSYS_TABLE = { byWindowsPid: new Map(), byPid: new Map(), livePids: new Set(), unreadable: true };

// logName: as for readSystemState. null on a PC without Git Bash, UNREADABLE_MSYS_TABLE when the query failed.
function readMsysTable(logName) {
  if (process.env.AGENT_SWEEP_MSYS_FILE) {
    // tests: a missing file stands for a table that could not be read
    if (!fs.existsSync(process.env.AGENT_SWEEP_MSYS_FILE)) return UNREADABLE_MSYS_TABLE;
    return parseMsysTable(fs.readFileSync(process.env.AGENT_SWEEP_MSYS_FILE, 'utf8'));
  }
  const bash = gitBashPath();
  if (!bash) return null;
  const result = lib.run(bash, ['--noprofile', '--norc', '-c', MSYS_TABLE_SCRIPT], { timeout: QUERY_TIMEOUT_MS });
  if (result.status === 0) return parseMsysTable(result.stdout);
  lib.log(logName, `Git Bash process table query failed (${lib.describeRunFailure(result)})`);
  return UNREADABLE_MSYS_TABLE;
}

// A path as the checks compare it: resolved . and .., forward slashes, lower case, one trailing slash, so a prefix
// check never takes a sibling such as <own temp folder>-x for the own temp folder.
function comparablePath(filePath) {
  return `${lib.normalizeSlashes(path.win32.normalize(filePath)).toLowerCase().replace(/\/+$/, '')}/`;
}

// Every spelling of %TEMP% a command line may contain (long and 8.3 form), and of this client's own temp folder in it.
function tempScope() {
  const temps = new Set();
  for (const temp of [os.tmpdir(), process.env.TEMP, process.env.TMP].filter(Boolean)) {
    temps.add(comparablePath(temp));
    try {
      temps.add(comparablePath(fs.realpathSync.native(temp)));
    } catch {
      // keep the given form
    }
  }
  const ownTemps = [...temps].map(temp => comparablePath(`${temp}${lib.client.tempName}`));
  return { temps: [...temps], ownTemps };
}

function isUnderAny(comparable, prefixes) {
  return prefixes.some(prefix => comparable.startsWith(prefix));
}

function ownAncestors(processesById) {
  const ancestors = new Set([process.pid]);
  let current = processesById.get(process.pid);
  while (current && !ancestors.has(current.pp)) {
    ancestors.add(current.pp);
    current = processesById.get(current.pp);
  }
  return ancestors;
}

function windowsParentGone(processInfo, processesById) {
  const parent = processesById.get(processInfo.pp);
  if (!parent) return true;
  return startedAfter(parent, processInfo, processesById);
}

function msysEntryOf(processInfo, msysTable) {
  return msysTable ? msysTable.byWindowsPid.get(processInfo.i) : undefined;
}

// The arguments of a command line: what follows the program, quoted or bare.
function commandArguments(processInfo) {
  return String(processInfo.c || '').replace(PROGRAM_PREFIX, '').trim();
}

// A command line's text as the exec stub check compares it: bash has taken the quotes out of what the program got.
function plainText(text) {
  return lib.normalizeSlashes(text.replace(/\\?["']/g, '')).toLowerCase();
}

// The first argument of a Git shell that is no option, as its base name (run.sh of `bash -e tests/run.sh all`); null
// when it runs a -c text or no script.
function scriptNameOf(processInfo) {
  const words = commandArguments(processInfo).match(/"[^"]*"|'[^']*'|\S+/g) || [];
  for (let index = 0; index < words.length; index++) {
    if (/^-[a-z]*c$/i.test(words[index])) return null;
    if (/^[-+]o$/i.test(words[index])) index++; // -o pipefail
    else if (!/^[-+]/.test(words[index])) return path.posix.basename(plainText(words[index]));
  }
  return null;
}

const isGitShell = processInfo => GIT_SHELL_NAMES.has(String(processInfo.n || '').toLowerCase());

// True when the live Git Bash process `stub` ran the program: its text holds the program's arguments, or names the
// program (find, node), or for a script, which its shell runs, the script. The names alone count too, because bash fills
// in variables, ~ and globs before the program gets its arguments.
function startedByStub(processInfo, stub) {
  const stubText = plainText(commandArguments(stub));
  const programArguments = plainText(commandArguments(processInfo));
  if (programArguments.length >= MIN_STUB_ARGUMENTS_LENGTH && stubText.includes(programArguments)) return true;
  const name = isGitShell(processInfo) ? scriptNameOf(processInfo) : String(processInfo.n || '').toLowerCase().replace(/\.exe$/, '');
  if (!name) return false;
  const escapedName = name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  return new RegExp(`(?:^|[\\s;&|(){}=\`/])${escapedName}(?:\\.exe)?(?=$|[\\s;&|(){}<>\`])`).test(stubText);
}

// The shells a Git Bash program may have replaced (exec, as `bash -c "<script> ..."` does with its last command): live
// Git Bash processes missing from the table, started no later than the program. Such a stub's Windows process stays while
// the program runs, but the program's own Windows parent (a helper of the exec) may be gone already (seen 2026-12-20
// under heavy.mjs). { matching, others }: the ones startedByStub, and the other shells that run a -c text or a script.
function execStubsOf(processInfo, processesById, msysTable) {
  const matching = [];
  const others = [];
  for (const candidate of processesById.values()) {
    if (candidate.i === processInfo.i || msysEntryOf(candidate, msysTable)) continue;
    if (!executablePath(candidate).includes(MSYS_PATH_PATTERN)) continue;
    if (candidate.t && processInfo.t && candidate.t > processInfo.t + START_TIME_TOLERANCE_MS) continue;
    if (startedByStub(processInfo, candidate)) matching.push(candidate);
    else if (isGitShell(candidate) && (/\s-[a-z]*c\s/i.test(String(candidate.c || '')) || scriptNameOf(candidate))) others.push(candidate);
  }
  return { matching, others };
}

// Whether the Windows program that started a Git Bash session leader still runs: 'alive', 'gone', or 'unsure' when its
// own parent is gone and a live exec stub is there that does not name it (the program came from a variable).
// A Git Bash program started by a Windows program (an agent, pwsh, node) leads its own session.
// Its Windows parent can be a Git Bash stub that is not in the table (the shell that replaced itself with the
// program): look past those to the Windows program that started it.
function launcherState(processInfo, processesById, msysTable, seen = new Set()) {
  let current = processInfo;
  for (let step = 0; step < MAX_ANCESTOR_STEPS; step++) {
    seen.add(current.i);
    if (windowsParentGone(current, processesById)) {
      const { matching, others } = execStubsOf(current, processesById, msysTable);
      const states = matching.filter(stub => !seen.has(stub.i)).map(stub => launcherState(stub, processesById, msysTable, seen));
      if (states.includes('alive')) return 'alive';
      if (states.length > 0) return states.includes('unsure') ? 'unsure' : 'gone';
      return others.some(stub => !seen.has(stub.i)) ? 'unsure' : 'gone';
    }
    const parent = processesById.get(current.pp);
    const isStub = executablePath(parent).includes(MSYS_PATH_PATTERN) && !msysEntryOf(parent, msysTable);
    if (!isStub) return 'alive';
    current = parent;
  }
  return 'alive';
}

// A Git Bash program is orphaned when the shell that ran the command (its session leader) is gone. A force-killed
// shell leaves its children with the dead shell as parent (taskkill /T misses them: their Windows parent has already
// exited), and a program under a surviving middle one (timeout, xargs) shares the leader too. A session leader is
// orphaned when the Windows program that started it is gone. A Git Bash program missing from the table (unreadable,
// or another Git install) never counts. 'orphan', 'unsure' (launcherState) or null.
function orphanState(processInfo, processesById, msysTable) {
  const orphanWhen = isOrphaned => (isOrphaned ? 'orphan' : null);
  const msysEntry = msysEntryOf(processInfo, msysTable);
  if (msysEntry) {
    if (msysEntry.sessionPid !== msysEntry.pid) return orphanWhen(!msysTable.livePids.has(msysEntry.sessionPid));
    if (msysEntry.parentPid !== MSYS_INIT_PID) return orphanWhen(!msysTable.livePids.has(msysEntry.parentPid));
    const launcher = launcherState(processInfo, processesById, msysTable);
    return launcher === 'unsure' ? 'unsure' : orphanWhen(launcher === 'gone');
  }
  if (executablePath(processInfo).includes(MSYS_PATH_PATTERN)) return null;
  return orphanWhen(windowsParentGone(processInfo, processesById));
}

// True when the process runs below a cmd.exe /c whose own starter is gone: that cmd only waits for it (npx.cmd, npm.cmd).
function isBelowOrphanedCmd(processInfo, processesById, msysTable) {
  if (msysEntryOf(processInfo, msysTable)) return false;
  let child = processInfo;
  for (let step = 0; step < MAX_ANCESTOR_STEPS; step++) {
    const parent = processesById.get(child.pp);
    if (!parent || startedAfter(parent, child, processesById)) return false;
    if (String(parent.n || '').toLowerCase() !== 'cmd.exe' || !COMMAND_CMD_PATTERN.test(commandArguments(parent))) return false;
    if (orphanState(parent, processesById, msysTable) === 'orphan') return true;
    child = parent;
  }
  return false;
}

// An unsure one counts too: the skill asks about it. verdict() never stops it.
function isOrphan(processInfo, processesById, msysTable) {
  return orphanState(processInfo, processesById, msysTable) !== null;
}

// Left behind by a killed shell or crashed launcher, not started to outlive it: walking up, the first ancestor whose
// parent is gone still points at that dead parent (a shell that exits normally hands its jobs to init), or is a
// session leader whose Windows launcher is gone; and nothing on the way ignores hang-ups (nohup). A job started with
// a trailing & or nohup is the caller's on purpose: reported, never stopped.
function leftByKilledShell(processInfo, processesById, msysTable) {
  let entry = msysEntryOf(processInfo, msysTable);
  for (let step = 0; entry && step < MAX_ANCESTOR_STEPS; step++) {
    if (entry.ignoresHangup) return false;
    if (entry.parentPid === MSYS_INIT_PID) {
      const leader = entry.sessionPid === entry.pid && processesById.get(entry.windowsPid);
      return Boolean(leader) && launcherState(leader, processesById, msysTable) === 'gone';
    }
    const parent = msysTable.byPid.get(entry.parentPid);
    if (!parent) return true;
    entry = parent;
  }
  return false;
}

function isFind(processInfo) {
  return String(processInfo.n || '').toLowerCase() === 'find.exe';
}

// node running the lighthouse package (its own path or the npm shim in .bin) or `npx lighthouse`; a folder or script
// of the user's that only has the word in its name is no run
const LIGHTHOUSE_PATTERN = /\/node_modules\/(?:\.bin\/+(?:\.\.\/)?)?lighthouse(?=[\/"\s]|$)|\/npx-cli\.js"?\s+(?:-\S+\s+)*"?lighthouse(?=[@"\s]|$)/;

function isLighthouse(processInfo) {
  if (String(processInfo.n || '').toLowerCase() !== 'node.exe') return false;
  return LIGHTHOUSE_PATTERN.test(lib.normalizeSlashes(String(processInfo.c || '')).toLowerCase());
}

// the npm shim starts the server by a path with backslashes
function isPlaywrightMcp(processInfo) {
  if (String(processInfo.n || '').toLowerCase() !== 'node.exe') return false;
  return lib.normalizeSlashes(String(processInfo.c || '')).toLowerCase().includes('@playwright/mcp');
}

// Lighthouse run the way the global rules ask (TEMP under this client's browser-profiles) names that folder in its own
// command line or in its Chrome's --user-data-dir; any other lighthouse may be the user's or another client's.
function isOwnLighthouse(processInfo, processesById, scope) {
  const ownProfileRoots = scope.ownTemps.map(ownTemp => `${ownTemp}${PROFILE_ROOT_NAME}`);
  const mentionsProfiles = candidate => {
    const commandLine = lib.normalizeSlashes(candidate.c || '').toLowerCase();
    return ownProfileRoots.some(root => commandLine.includes(root));
  };
  if (mentionsProfiles(processInfo)) return true;
  return [...processesById.values()].some(child => child.pp === processInfo.i && mentionsProfiles(child));
}

function isBrowser(processInfo) {
  const name = String(processInfo.n || '').toLowerCase();
  return BROWSER_NAMES.has(name) || (name === 'playwright.exe' && WEBKIT_PATH_PATTERN.test(executablePath(processInfo)));
}

// The --user-data-dir (Firefox: -profile) of a browser's command line, comparable; null without one. An unquoted path
// ends before the next flag, which Firefox writes with one dash.
function browserProfile(processInfo) {
  const profile = /(?:--user-data-dir[= ]|\s-profile )(?:"([^"]*)"|([^"]+?)"?(?=\s+--?[a-z]|$))/.exec(String(processInfo.c || '').toLowerCase());
  return profile ? comparablePath(profile[1] || profile[2]) : null;
}

// A browser some tooling started for a test: headless, or with its profile anywhere in %TEMP%.
function isTestBrowser(processInfo, scope) {
  if (!isBrowser(processInfo)) return false;
  const profile = browserProfile(processInfo);
  return /(?:^|\s)--?headless/.test(String(processInfo.c || '').toLowerCase()) || Boolean(profile && isUnderAny(profile, scope.temps));
}

function isOwnBrowser(processInfo, scope) {
  const profile = browserProfile(processInfo);
  return Boolean(profile && isUnderAny(profile, scope.ownTemps));
}

// A Git Bash or PowerShell shell whose command is a sleep-based wait loop (until/while … sleep, PowerShell while …
// Start-Sleep): it only waits for some text, so once the program that started it is gone nothing reads what it finds,
// and one whose text never comes runs on for good. (A loop under a live client is that client's: its stop check
// covers it, see client.json backgroundTasks; 2026-11-18 one ran 11 h after its agent ended.)
function isWaitLoopShell(processInfo) {
  const name = String(processInfo.n || '').toLowerCase();
  const isGitsOwnShell = GIT_SHELL_NAMES.has(name) && gitProgramFolders().shellFolders.some(folder => executablePath(processInfo).includes(folder));
  return (isGitsOwnShell || POWERSHELL_NAMES.has(name)) && WAIT_LOOP_PATTERN.test(String(processInfo.c || ''));
}

let powershellForms = null;

// client.json agentWaitLoopForms as case-blind expressions, matched against the command line with a space in front
// (client.js checked at load that each compiles and matches no blank line); without the field no PowerShell wait loop
// counts as an agent's (each is reported only).
function powershellWaitLoopForms() {
  if (!powershellForms) powershellForms = (lib.client.agentWaitLoopForms || []).map(text => new RegExp(text, 'i'));
  return powershellForms;
}

// A wait loop in the form an agent's shell tool starts it, as opposed to one the user may have started on purpose.
function isAgentWaitLoop(processInfo) {
  if (!isWaitLoopShell(processInfo)) return false;
  const commandLine = ` ${String(processInfo.c || '')}`;
  if (GIT_SHELL_NAMES.has(String(processInfo.n || '').toLowerCase())) return GIT_SHELL_SCRIPT.test(commandLine);
  return powershellWaitLoopForms().some(form => form.test(commandLine));
}

// Git's find (usr\bin) only: Windows' own find.exe (System32) and others may be the user's.
function isGitFind(processInfo) {
  return isFind(processInfo) && executablePath(processInfo).includes(MSYS_PATH_PATTERN);
}

function isCpuBurner(processInfo, msysTable) {
  if (!BURNER_PATTERN.test(String(processInfo.c || '')) || !isBusy(processInfo)) return false;
  const msysEntry = msysEntryOf(processInfo, msysTable);
  return !(msysEntry && msysEntry.ignoresHangup);
}

// Whether the folder is a client's config dir: this client's, another installed client's, or a dot-folder, as every
// client's config dir is by default (here below another home folder).
function isClientConfigDir(folder) {
  const configDir = path.resolve(folder);
  return path.basename(configDir).startsWith('.') || comparablePath(configDir) === comparablePath(path.resolve(lib.configDir()))
    || lib.foreign.foreignRootOfPath(configDir) !== null;
}

// A run of a client's own heavy.mjs. A project can have a scripts/heavy.mjs too: an absolute path must lead to a config
// dir, and a relative one, whose folder nobody knows, needs the -- without which this heavy.mjs runs nothing.
function isClientHeavyRun(commandLine) {
  const match = SCRIPTS_HEAVY_PATTERN.exec(commandLine);
  if (!match) return false;
  const [, quotedFolder, plainFolder, commandMark] = match;
  const folder = quotedFolder ?? plainFolder;
  return path.isAbsolute(folder) ? isClientConfigDir(folder) : commandMark !== undefined;
}

function isOwnToolProcess(processInfo, scope, msysTable) {
  if (String(processInfo.n || '').toLowerCase() !== 'node.exe') return false;
  const commandLine = String(processInfo.c || '');
  if (isClientHeavyRun(commandLine) || isCpuBurner(processInfo, msysTable)) return true;
  const comparableLine = lib.normalizeSlashes(commandLine).toLowerCase();
  return scope.ownTemps.some(ownTemp => comparableLine.includes(`${ownTemp}${TEST_FOLDER_PREFIX}`));
}

// The orphans this sweep stops: Git's find, agent-started wait-loop shells (Git's bash.exe launcher, PowerShell), this client's own
// test browsers and lighthouse runs, and Playwright MCP servers (their command line names no owner, and their client
// has exited).
function isSweepTarget(processInfo, scope, processesById) {
  if (isFind(processInfo)) return isGitFind(processInfo);
  if (isWaitLoopShell(processInfo)) return isAgentWaitLoop(processInfo);
  if (isBrowser(processInfo)) return isOwnBrowser(processInfo, scope);
  if (isLighthouse(processInfo)) return isOwnLighthouse(processInfo, processesById, scope);
  return isPlaywrightMcp(processInfo);
}

// hooks.log stays on disk: the value after a password or token flag, a NAME=value secret, a key/token/Authorization
// header, a URL's or curl's -u user:password or a login command's -p is masked, and so is any long word mixing letters and digits (a token, key or hash).
function redactCommandLine(commandLine) {
  // cut before masking: the patterns must not run over a 32k-character word, and the log keeps only the first 200
  return maskAuthorization(commandLine.replace(/\s+/g, ' ').slice(0, REDACTED_INPUT_CHARS))
    .replace(QUOTED_SECRET_ARGUMENT_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(SECRET_VALUE_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(NPM_SECRET_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(OPENSSL_PASSWORD_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(JSON_SECRET_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(SECURE_STRING_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(ATTACHED_PASSWORD_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(ASSIGNED_SECRET_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(COOKIE_HEADER_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(HEADER_SECRET_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(QUOTED_USER_PASSWORD_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(USER_PASSWORD_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(SQL_PASSWORD_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(LOGIN_PASSWORD_PATTERN, (match, prefix) => `${prefix}${MASK}`)
    .replace(URL_PASSWORD_PATTERN, (match, prefix) => `${prefix}${MASK}@`)
    .replace(LONG_WORD_WITH_SLASH_PATTERN, maskLongWord);
}

// True for a quote with no backslash in front: it opens or closes a quoted part of a command line.
function isPlainQuote(text, index) {
  return (text[index] === '"' || text[index] === "'") && text[index - 1] !== '\\';
}

// Where the quoted part that holds the character at `start` ends (the end of the text when nothing closes it); -1 when
// it is in no quoted part.
function quotedPartEnd(text, start) {
  let quote = null;
  for (let index = 0; index < text.length; index++) {
    if (index >= start && quote === null) return -1;
    if (!isPlainQuote(text, index)) continue;
    if (quote === null) quote = text[index];
    else if (text[index] === quote) {
      if (index >= start) return index;
      quote = null;
    }
  }
  return quote === null ? -1 : text.length;
}

// The command line with the value of every Authorization header masked, whatever its scheme.
function maskAuthorization(commandLine) {
  let masked = '';
  let copiedTo = 0;
  for (const match of commandLine.matchAll(AUTHORIZATION_NAME_PATTERN)) {
    const start = match.index + match[0].length;
    if (match.index < copiedTo || start === commandLine.length) continue;
    masked += `${commandLine.slice(copiedTo, start)}${MASK}`;
    copiedTo = start;
    let pattern = UNQUOTED_AUTHORIZATION_VALUE;
    const quotedEnd = quotedPartEnd(commandLine, start);
    if (quotedEnd >= 0) {
      masked += commandLine.charAt(quotedEnd);
      copiedTo = quotedEnd + 1;
      if (HEADER_WITHOUT_VALUE.test(commandLine.slice(start, quotedEnd))) {
        // curl -H "Authorization:" https://… takes the header out: a flag or URL after the space is no value
        const gap = /^ +(?!-|\S*:\/\/)/.exec(commandLine.slice(copiedTo));
        if (gap) copiedTo += gap[0].length;
      } else pattern = GLUED_TO_QUOTE_PATTERN;
    }
    const value = pattern.exec(commandLine.slice(copiedTo));
    if (value) copiedTo += value[0].length;
  }
  return masked + commandLine.slice(copiedTo);
}

// A long run mixing letters and digits is a token, key or hash. A run with slashes is masked only when it is no path;
// a path still gets its slash-free pieces masked (a long key inside a path).
function maskLongWord(word, offset, commandLine) {
  const isPath = word.includes('/') && (word.startsWith('/') || PATH_PRECEDING_CHARACTERS.includes(commandLine[offset - 1]));
  if (isPath) return word.replace(LONG_WORD_PATTERN, maskLongPiece);
  return maskLongPiece(word);
}

function maskLongPiece(word) {
  return /\d/.test(word) && /[A-Za-z]/.test(word) ? MASK : word;
}

// Path and the start of the command line in the log show which program started it, so the source can be fixed.
function describe(target) {
  const commandLine = redactCommandLine(String(target.c || '')).slice(0, LOGGED_COMMAND_CHARS);
  return `${target.i} ${target.n} (${target.p || 'path unknown'}) ${commandLine}`;
}

function coreSharePercent(processInfo) {
  const ageMs = processInfo.t > 0 ? Date.now() - processInfo.t : 0;
  return ageMs > 0 ? Math.round(((Number(processInfo.k) || 0) / ageMs) * 100) : 0;
}

function isBusy(processInfo) {
  return (Number(processInfo.k) || 0) >= BUSY_MIN_CPU_MS && coreSharePercent(processInfo) >= BUSY_CORE_SHARE * 100;
}

// Normalized: Windows lists the shells Git's launcher starts as ...\Git\bin\..\usr\bin\bash.exe.
function executablePath(processInfo) {
  const executable = String(processInfo.p || '');
  return executable === '' ? '' : path.win32.normalize(executable).toLowerCase();
}

function isLeftoverTool(processInfo) {
  const name = String(processInfo.n || '').toLowerCase();
  return !NEVER_STOPPED_NAMES.has(name) && gitProgramFolders().toolFolders.some(pattern => executablePath(processInfo).includes(pattern));
}

// Windows' own programs, and ones whose path cannot be read (system, other users), are never reported.
function isReportable(processInfo) {
  const windowsFolder = `${(process.env.SystemRoot || 'C:\\Windows').toLowerCase()}\\`;
  const executable = executablePath(processInfo);
  return executable !== '' && !executable.startsWith(windowsFolder);
}

// 'stop', 'unsure', 'report' or null. 'unsure': it would be stopped, but Git Bash's table could not be read, so a live
// Git Bash may have started it (the sweep leaves it alone, the skill asks). A wait loop in Git's launcher (git\bin) is
// sure all the same: only a Windows program starts that one, a Git Bash finds usr\bin first.
// Git Bash programs: a find, wait-loop shell or busy Unix tool a killed shell left behind is stopped; one started on
// purpose, or any other busy one, is reported. Other programs: the known leftovers are stopped, other busy ones,
// lighthouse runs and test browsers that are not this client's reported.
function verdict(processInfo, processesById, msysTable, scope) {
  const sure = msysTable && msysTable.unreadable ? 'unsure' : 'stop';
  // unsure: it may be a running job of an open session
  if (orphanState(processInfo, processesById, msysTable) !== 'orphan') {
    // below a waiting cmd only the kinds stopped as they are: a busy program of the user's is not reported for it
    if (!isBelowOrphanedCmd(processInfo, processesById, msysTable)) return null;
    return isOwnToolProcess(processInfo, scope, msysTable) || isSweepTarget(processInfo, scope, processesById) ? sure : null;
  }
  if (isOwnToolProcess(processInfo, scope, msysTable)) return sure;
  const busy = isBusy(processInfo);
  if (msysEntryOf(processInfo, msysTable)) {
    const leftover = leftByKilledShell(processInfo, processesById, msysTable);
    if (leftover && (isGitFind(processInfo) || isAgentWaitLoop(processInfo) || (busy && isLeftoverTool(processInfo)))) return 'stop';
    const reportable = busy || (leftover && isWaitLoopShell(processInfo));
    return reportable && isReportable(processInfo) ? 'report' : null;
  }
  const isGitLoop = GIT_SHELL_NAMES.has(String(processInfo.n || '').toLowerCase()) && isWaitLoopShell(processInfo);
  if (isSweepTarget(processInfo, scope, processesById)) return isGitLoop ? 'stop' : sure;
  // an orphaned lighthouse, test browser or wait loop that is not provably ours is the user's (or its own client's)
  const othersLeftover = isLighthouse(processInfo) || isTestBrowser(processInfo, scope) || isWaitLoopShell(processInfo);
  if ((busy || othersLeftover) && isReportable(processInfo)) return 'report';
  return null;
}

function stopScript(targets) {
  const pairs = targets.map(target => `'${Number(target.i)}:${Number(target.t)}'`).join(',');
  return [
    UTF8_OUTPUT,
    `@(${pairs}) | ForEach-Object {`,
    '$id, $start = $_ -split ":"',
    '$p = Get-Process -Id ([int]$id) -ErrorAction SilentlyContinue',
    `if ($p -and [Math]::Abs(([DateTimeOffset]$p.StartTime).ToUnixTimeMilliseconds() - [long]$start) -le ${START_TIME_TOLERANCE_MS}) {`,
    'try { Stop-Process -Id $p.Id -Force -ErrorAction Stop; "stopped $id" } catch { "failed $id" } } }',
  ].join('; ');
}

// The process list is a few seconds old by now: a target that exited may have handed its PID to a new program, so
// each is stopped only while its start time still matches. What a failed or timed-out run had already stopped counts,
// and only the rest goes to the second shell. Returns the IDs stopped, or null when no PowerShell started.
function stopIfUnchanged(targets) {
  const stoppedIds = new Set();
  let started = false;
  for (const shell of ['pwsh', 'powershell.exe']) {
    const left = targets.filter(target => !stoppedIds.has(Number(target.i)));
    if (left.length === 0) break;
    const result = lib.run(shell, ['-NoProfile', '-NonInteractive', '-Command', stopScript(left)], { timeout: QUERY_TIMEOUT_MS });
    for (const match of result.stdout.matchAll(/stopped (\d+)/g)) stoppedIds.add(Number(match[1]));
    if (result.status === 0) return stoppedIds;
    started = started || result.status > 0 || result.errorCode === 'ETIMEDOUT';
  }
  return started ? stoppedIds : null;
}

// PID plus start time, so a reused PID counts as a new process.
function processKey(processInfo) {
  return `${processInfo.i}:${processInfo.t}`;
}

// A stopped wait loop takes the shells and Git tools below it along (the Git Bash shell under Git's launcher, its
// sleep), which still have a live parent in this list; one started with nohup stays, a Git Bash program stays when
// Git Bash's table is unreadable (nohup cannot be told), and a child that started before its parent holds a reused PID.
function withWaitLoopChildren(targets, candidates, msysTable, processesById) {
  const result = new Set(targets);
  const parents = new Map(targets.filter(isAgentWaitLoop).map(target => [target.i, target]));
  for (let step = 0; parents.size > 0 && step < MAX_ANCESTOR_STEPS; step++) {
    const children = candidates.filter(candidate => {
      const parent = parents.get(candidate.pp);
      if (!parent || result.has(candidate) || startedAfter(parent, candidate, processesById)) return false;
      if ((!msysTable || msysTable.unreadable) && executablePath(candidate).includes(MSYS_PATH_PATTERN)) return false;
      const msysEntry = msysEntryOf(candidate, msysTable);
      if (msysEntry && msysEntry.ignoresHangup) return false;
      return isWaitLoopShell(candidate) || isLeftoverTool(candidate);
    });
    parents.clear();
    for (const child of children) {
      result.add(child);
      parents.set(child.i, child);
    }
  }
  return [...result];
}

// a console host ends with the programs in its console
const CONSOLE_HOST_NAME = 'conhost.exe';

// True when the candidate runs below a process of the tree: by its Windows parent (a child that started before its
// parent holds a reused PID), or by its Git Bash parent or session leader (Windows lists a program started by a live Git
// Bash with a parent that has exited). Never a console host, a key agent or terminal window (they outlive their launcher
// on purpose), nor a Git Bash job started with nohup (without the table, no Git Bash program: nohup cannot be told).
function runsBelow(candidate, treeIds, processesById, msysTable) {
  const name = String(candidate.n || '').toLowerCase();
  if (name === CONSOLE_HOST_NAME || NEVER_STOPPED_NAMES.has(name)) return false;
  if ((!msysTable || msysTable.unreadable) && executablePath(candidate).includes(MSYS_PATH_PATTERN)) return false;
  const msysEntry = msysEntryOf(candidate, msysTable);
  if (msysEntry && msysEntry.ignoresHangup) return false;
  const msysRelatives = msysEntry ? [msysEntry.parentPid, msysEntry.sessionPid].map(pid => msysTable.byPid.get(pid)) : [];
  if (msysRelatives.some(relative => relative && relative.windowsPid !== candidate.i && treeIds.has(relative.windowsPid))) return true;
  const parent = processesById.get(candidate.pp);
  return Boolean(parent) && treeIds.has(parent.i) && !startedAfter(parent, candidate, processesById);
}

// What a stopped test run, heavy.mjs, burner or Playwright MCP server started (its test workers, its job shells),
// children before parents. Stopped by PID, one by one: a parent's death ends no child.
function withToolDescendants(targets, candidates, scope, msysTable, processesById) {
  const roots = targets.filter(target => isOwnToolProcess(target, scope) || isPlaywrightMcp(target));
  const treeIds = new Set(roots.map(root => root.i));
  const descendants = [];
  let grew = roots.length > 0;
  for (let step = 0; grew && step < MAX_ANCESTOR_STEPS; step++) {
    const found = candidates.filter(candidate => !treeIds.has(candidate.i) && runsBelow(candidate, treeIds, processesById, msysTable));
    for (const candidate of found) treeIds.add(candidate.i);
    descendants.push(...found.filter(candidate => !targets.includes(candidate)));
    grew = found.length > 0;
  }
  return [...descendants.reverse(), ...targets];
}

module.exports = {
  CONTROL_CHARACTER_PATTERN,
  HEAVY_RUN_PATTERN,
  PROFILE_ROOT_NAME,
  QUERY_TIMEOUT_MS,
  UTF8_OUTPUT,
  browserProfile,
  comparablePath,
  coreSharePercent,
  describe,
  executablePath,
  isBrowser,
  isBusy,
  isLeftoverTool,
  isLighthouse,
  isOrphan,
  isOwnToolProcess,
  isReportable,
  isTestBrowser,
  isUnderAny,
  isWaitLoopShell,
  leftByKilledShell,
  msysEntryOf,
  ownAncestors,
  processKey,
  readMsysTable,
  readSystemState,
  redactCommandLine,
  runsBelow,
  stopIfUnchanged,
  tempScope,
  verdict,
  windowsParentGone,
  withToolDescendants,
  withWaitLoopChildren,
};

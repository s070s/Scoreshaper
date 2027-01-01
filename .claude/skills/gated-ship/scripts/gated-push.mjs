// Gated push: runs the check chain, then the end-to-end command N times, and pushes the tested commit only if every
// step exited 0, the working tree stayed clean and HEAD is still the tested SHA. Prints pass/fail counts.
// Usage:
//   node gated-push.mjs --repo <path> --chain "<cmd1> && <cmd2> && ..." [--step "<cmd>"]... [--e2e "<cmd>" --runs 2]
//                       [--remote origin] [--branch main] [--dry-run] [--log <file>] [--step-timeout <minutes, default 30>]
//   node gated-push.mjs --repo <path> --from-log <file> [--remote origin] [--branch main]
// --chain is split on "&&" outside quotes so each command is reported separately; --step adds more commands after it.
// A step with a pipe is refused (exit 2): its exit code would be that of the last command, so a failing suite would pass.
// Each command runs in a shell of its own, in --repo. One that only changes its shell (cd web, set CI=1) is refused (exit 2):
// the next one would run without it, e.g. the tests of the repo root instead of web's. Write --step "cd web && npm test".
// At least one check is required: with none the script refuses (exit 2) instead of pushing an untested commit.
// Commands run through the platform shell (cmd.exe on Windows, /bin/sh elsewhere); environment variables pass through.
// --dry-run runs every check but does not push. --from-log pushes without rerunning the checks, only when that log's
// last SUMMARY is a passed dry run of the commit HEAD is on now and of this run's branch.
// A step (or e2e run) that exceeds --step-timeout is killed with its whole process tree and counts as failed.
// When the program that started the gate has ended (a stopped background task, a closed shell), the running step is
// killed with its tree and nothing is pushed.
// The first failed e2e run ends the gate (reason "e2e run <n>/<N> failed"); the counts stay in the SUMMARY.
// A step's output is shown as it comes; when it fails, its last lines are repeated next to the FAIL line (and in --log).
// With --from-log the same --chain/--step/--e2e/--remote must be given again: the dry run's SUMMARY holds their hash.
// HEAD must be on --branch (or detached, e.g. a temp merge worktree): a feature checkout is never pushed onto main.
import { spawn, spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { appendFileSync, existsSync, readFileSync } from "node:fs";
import { resolve as resolvePath } from "node:path";

// A credential prompt or dead network must not hang a background gate forever. GATED_PUSH_TIMEOUT_MS: tests only.
const PUSH_TIMEOUT_MS = Number(process.env.GATED_PUSH_TIMEOUT_MS ?? 180_000);
const DEFAULT_STEP_TIMEOUT_MINUTES = 30;
const FAILED_STEP_TAIL_LINES = 40;
const RECENT_OUTPUT_CHARS = 20_000;
const PIPE_DRAIN_MS = 2000; // after the step's shell exits, how long its output pipes may stay open
const PROCESS_TABLE_TIMEOUT_MS = 10_000;
const KILL_TIMEOUT_MS = 30_000;
const LS_REMOTE_TIMEOUT_MS = 30_000; // the question to the remote after a push that did not answer
const WINDOWS_PROCESSES_SCRIPT = "Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,CreationDate | ForEach-Object { '{0} {1} {2}' -f $_.ProcessId, $_.ParentProcessId, $(if ($_.CreationDate) { ([DateTimeOffset]$_.CreationDate).ToUnixTimeMilliseconds() } else { 0 }) }";
const CALLER_PID = process.ppid;
// noted at the start: Git Bash and other shells can leave a script with a parent that has ended already, and a caller
// that does not answer even now cannot be told from one that ends later
const CALLER_ANSWERS_AT_START = isAnswering(CALLER_PID);
const CALLER_POLL_MS = 1000;
const KNOWN_FLAGS = new Set(["--repo", "--chain", "--step", "--e2e", "--runs", "--remote", "--branch", "--dry-run", "--log", "--step-timeout", "--from-log"]);

function readArguments(argv) {
  const options = { step: [] };
  for (let index = 0; index < argv.length; index++) {
    if (!KNOWN_FLAGS.has(argv[index])) { console.error(`unknown option ${argv[index]}; known: ${[...KNOWN_FLAGS].join(" ")}`); process.exit(2); }
    const key = argv[index].slice("--".length);
    if (key === "dry-run") { options.dryRun = true; continue; }
    const value = argv[++index];
    if (value === undefined || KNOWN_FLAGS.has(value)) { console.error(`--${key} needs a value`); process.exit(2); }
    if (key === "step") options.step.push(value);
    else options[key] = value;
  }
  return options;
}

// Split "a && b" into commands, but not on an "&&" inside single or double quotes.
function splitChain(chain) {
  const parts = []; let current = ""; let quote = null;
  for (let index = 0; index < chain.length; index++) {
    const char = chain[index];
    if (quote) { if (char === quote) quote = null; current += char; continue; }
    if (char === '"' || char === "'") { quote = char; current += char; continue; }
    if (char === "&" && chain[index + 1] === "&") { parts.push(current); current = ""; index++; continue; }
    current += char;
  }
  parts.push(current);
  return parts.map((part) => part.trim()).filter(Boolean);
}

// Whether the command holds a pipe outside quotes ("||" is none), read as the step's shell reads it: cmd.exe knows only
// double quotes and escapes with ^ outside them, /bin/sh knows both quotes and escapes with a backslash.
function hasPipe(command) {
  const isCmd = process.platform === "win32";
  let quote = null;
  for (let index = 0; index < command.length; index++) {
    const char = command[index];
    if (isCmd ? char === "^" && !quote : char === "\\" && quote !== "'") { index++; continue; }
    if (quote) { if (char === quote) quote = null; continue; }
    if (char === '"' || (char === "'" && !isCmd)) { quote = char; continue; }
    if (char !== "|") continue;
    if (command[index + 1] !== "|") return true;
    index++;
  }
  return false;
}

// Whether the command is a single one that only changes the shell it runs in: a cd, pushd, set, export, sourced file or bare
// VAR=x, in the forms of cmd.exe and /bin/sh. Quoted text is cut first, so a separator inside it does not count; a redirect
// and a closing "|| exit 1" are cut too, because they run no program.
const SHELL_STATE_ONLY = new RegExp([
  String.raw`^(?:cd|chdir)(?:$|[\s\\]|\.\.|/d\s)`, // cmd.exe also takes cd.. and cd\web without a space
  String.raw`^(?:pushd|popd|set|setlocal|export|unset|source|\.)(?:$|\s)`,
  String.raw`^\w+=\S*(?:\s+\w+=\S*)*$`,
].join("|"), "i");
const REDIRECT = /(?:&|\d*)>{1,2}&?\s*[^\s;&|<>]+/g;
const CLOSING_EXIT = /\s*\|\|\s*exit(?:\s+\/b)?(?:\s+[^\s;&|"']+)?\s*$/i;
function changesOnlyItsShell(command) {
  const unquoted = command.replace(/"[^"]*"|'[^']*'/g, "q").replace(REDIRECT, "").replace(CLOSING_EXIT, "").trim();
  return !/[;&|\n]/.test(unquoted) && SHELL_STATE_ONLY.test(unquoted);
}

// GIT_OPTIONAL_LOCKS=0: git status must not take index.lock, which would make another session's commit fail.
function git(repo, args, extra = {}) {
  const result = spawnSync("git", ["-C", repo, ...args], { encoding: "utf8", env: { ...process.env, GIT_OPTIONAL_LOCKS: "0" }, ...extra });
  const timedOut = result.error?.code === "ETIMEDOUT";
  return { ok: result.status === 0, status: result.status, timedOut, output: (result.stdout || "").trim(), error: (result.stderr || result.error?.message || "").trim() };
}

// git against the remote: no credential prompt, and a time limit.
function remoteGit(repo, args, timeout = PUSH_TIMEOUT_MS) {
  return git(repo, args, { timeout, env: { ...process.env, GIT_TERMINAL_PROMPT: "0" } });
}

// Why the push would be refused before anything is run, or null. A failed fetch (a branch the remote does not have yet,
// no network) says nothing here: the push reports it.
function movedRemoteProblem(repo, remote, branch, testedSha) {
  if (!remoteGit(repo, ["fetch", "--quiet", "--no-tags", remote, `refs/heads/${branch}`]).ok) return null;
  if (git(repo, ["merge-base", "--is-ancestor", "FETCH_HEAD", testedSha]).status !== 1) return null;
  return `${remote}/${branch} has commits that HEAD lacks: merge them into ${branch}, then run the gate on the new commit`;
}

function log(options, line) {
  console.log(line);
  if (options.log) appendFileSync(options.log, line + "\n");
}

// Git's own bash (a bare "bash" can be the WSL launcher), or null.
function findGitBash() {
  const execPath = spawnSync("git", ["--exec-path"], { encoding: "utf8", windowsHide: true, timeout: PROCESS_TABLE_TIMEOUT_MS }).stdout?.trim();
  const bash = execPath ? resolvePath(execPath, "..", "..", "..", "bin", "bash.exe") : "";
  return existsSync(bash) ? bash : null;
}

// The numbers of each output line that matches; none when the program is missing or does not end in time.
function numbersFromOutput(program, args, pattern) {
  const output = spawnSync(program, args, { encoding: "utf8", windowsHide: true, timeout: PROCESS_TABLE_TIMEOUT_MS }).stdout || "";
  return output.split(/\r?\n/).map((line) => pattern.exec(line)).filter(Boolean).map((match) => match.slice(1).map(Number));
}

// Every process with its parent and its start time (ms since 1970, 0 when Windows does not say).
function windowsProcesses() {
  for (const shell of ["pwsh", "powershell.exe"]) {
    const rows = numbersFromOutput(shell, ["-NoProfile", "-NonInteractive", "-Command", WINDOWS_PROCESSES_SCRIPT], /^(\d+) (\d+) (\d+)$/);
    if (rows.length > 0) return rows.map(([pid, parentPid, startedAt]) => ({ pid, parentPid, startedAt }));
  }
  return [];
}

// Git Bash's own process table, in Windows PIDs. The Windows parent of a program under timeout or a nested bash is a
// copy of the shell that has ended already; only this table still names the program above it.
function gitBashProcesses(bash) {
  // the columns are PID, PPID, PGID and WINPID, after a letter for a stopped process
  const rows = numbersFromOutput(bash, ["--noprofile", "--norc", "-c", "/usr/bin/ps"], /^\s*(?:[A-Z]\s+)?(\d+)\s+(\d+)\s+\d+\s+(\d+)\s/);
  const windowsPids = new Map(rows.map(([pid, , windowsPid]) => [pid, windowsPid]));
  return rows.map(([, parentPid, windowsPid]) => ({ pid: windowsPid, parentPid: windowsPids.get(parentPid) }));
}

// The PIDs of the process and everything it started, each parent before its children.
function windowsTree(rootPid, bash) {
  const processes = windowsProcesses();
  const startTimes = new Map(processes.map((entry) => [entry.pid, entry.startedAt]));
  // a parent that started after its child is another program that got a reused PID
  const links = processes.filter((entry) => entry.startedAt >= (startTimes.get(entry.parentPid) ?? 0));
  // read last, right before the kill: taskkill /T finds by itself what Windows links to these processes meanwhile
  if (bash) links.push(...gitBashProcesses(bash));
  const tree = new Set([rootPid]);
  // the loop also visits what it adds to the set
  for (const pid of tree) {
    for (const link of links) if (link.parentPid === pid && link.pid !== process.pid) tree.add(link.pid);
  }
  return [...tree];
}

// Kills a process and everything it started. This and the four functions above are a copy of the client's
// scripts/git-bash.mjs, since a skill is installed on its own: change both. Windows has no process groups, and taskkill /T
// follows only Windows' own parent links, which break below Git Bash programs. So the tree is collected first, from both
// process tables: a killed parent takes its links with it. Where a table cannot be read, taskkill /T still finds what it
// can. Elsewhere the process leads a group of its own (detached) and the group gets the signal.
function killProcessTree(pid) {
  if (process.platform === "win32") {
    const processIds = windowsTree(pid, findGitBash()).flatMap((treePid) => ["/PID", String(treePid)]);
    // a taskkill that hangs must not hold the caller's cleanup for ever
    spawnSync("taskkill", ["/T", "/F", ...processIds], { stdio: "ignore", windowsHide: true, timeout: KILL_TIMEOUT_MS });
    return;
  }
  try {
    process.kill(-pid, "SIGKILL");
  } catch {
    // the group is already gone
  }
}

// Whether the program that started this script has ended: stopping a task or a shell ends only the process it started,
// and this script lives on. Windows keeps the ended parent's pid; elsewhere the orphan gets a new parent.
function callerGone() {
  if (process.ppid !== CALLER_PID) return true;
  return CALLER_ANSWERS_AT_START && !isAnswering(CALLER_PID);
}

// Signal 0 only looks; EPERM means the process lives.
function isAnswering(pid) {
  try { process.kill(pid, 0); return true; } catch (error) { return error.code !== "ESRCH"; }
}

function stopWithoutCaller(options, summary) {
  if (!callerGone()) return;
  summary.reason = "the program that started this gate has ended (a stopped task or a closed shell): stopped, nothing pushed";
  finish(options, summary, 1);
}

// Runs one step with a timeout; resolves { passed, timedOut }. On timeout, and when the caller has ended, the whole
// process tree is killed.
function runCommand(options, command) {
  return new Promise((resolve) => {
    const started = Date.now();
    const child = spawn(command, { cwd: options.repo, shell: true, stdio: ["inherit", "pipe", "pipe"], env: process.env, detached: process.platform !== "win32" });
    let recentOutput = ""; // the end of what the step printed (stdout and stderr), for the failure report
    const passOn = (stream, chunk) => {
      stream.write(chunk);
      recentOutput = (recentOutput + chunk.toString()).slice(-RECENT_OUTPUT_CHARS);
    };
    child.stdout.on("data", (chunk) => passOn(process.stdout, chunk));
    child.stderr.on("data", (chunk) => passOn(process.stderr, chunk));
    let killed = null; // the label of the result line once this script ended the step
    let settled = false;
    let shellExited = false;
    const settle = (exitCode) => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      clearInterval(callerPoll);
      const seconds = Math.round((Date.now() - started) / 1000);
      const passed = !killed && exitCode === 0;
      if (!passed) {
        const tail = recentOutput.split(/\r?\n/).filter((line) => line.trim()).slice(-FAILED_STEP_TAIL_LINES);
        if (tail.length) log(options, `--- last ${tail.length} lines of the failed step ---\n${tail.join("\n")}\n---`);
      }
      const label = killed ?? `${exitCode === 0 ? "PASS" : "FAIL"}  exit=${exitCode}`;
      log(options, `${label}  ${seconds}s  ${command}`);
      resolve({ passed, timedOut: killed?.startsWith("TIMEOUT") ?? false });
    };
    const kill = (label) => {
      // an exited shell has its status already and its pid may belong to another program by now: kill nothing then
      if (shellExited || killed) return;
      killed = label;
      killProcessTree(child.pid);
      setTimeout(() => settle(1), 5_000).unref(); // a survivor holding the handle must not hang the gate
    };
    const timer = setTimeout(() => kill(`TIMEOUT  limit=${stepTimeoutMs / 1000}s`), stepTimeoutMs);
    const callerPoll = setInterval(() => { if (callerGone()) kill("STOPPED  caller ended"); }, CALLER_POLL_MS);
    child.on("error", () => settle(1));
    // The step ends with its shell, not with its pipes: a background program that outlives it holds them open.
    child.on("exit", (code) => {
      shellExited = true;
      setTimeout(() => {
        child.stdout.destroy();
        child.stderr.destroy();
        settle(code ?? 1);
      }, PIPE_DRAIN_MS).unref();
    });
    child.on("close", (code) => settle(code ?? 1));
  });
}

function stateProblem(repo, testedSha) {
  const head = git(repo, ["rev-parse", "HEAD"]);
  if (!head.ok) return `git rev-parse failed: ${head.error}`;
  if (head.output !== testedSha) return `HEAD moved from ${testedSha} to ${head.output} during the checks`;
  const dirty = git(repo, ["status", "--porcelain", "--untracked-files=no"]);
  if (!dirty.ok) return `git status failed: ${dirty.error}`;
  if (dirty.output) return `tracked files changed during the checks:\n${dirty.output}`;
  return null;
}

// One hash of everything the gate was asked to run, so --from-log can tell a dry run of other checks from this one.
function gateHash(options, steps, e2eRuns, remote) {
  const request = JSON.stringify({ steps, e2e: options.e2e ?? null, e2eRuns, remote });
  return createHash("sha256").update(request).digest("hex").slice(0, 16);
}

function finish(options, summary, exitCode) {
  log(options, "SUMMARY " + JSON.stringify(summary));
  process.exit(exitCode);
}

// The last SUMMARY of a --dry-run log counts as "tested" only when everything passed on this exact commit.
function dryRunProblem(file, testedSha, branch, gate) {
  if (!existsSync(file)) return `log not found: ${file}`;
  const line = readFileSync(file, "utf8").split(/\r?\n/).filter((text) => text.startsWith("SUMMARY ")).pop();
  if (!line) return "no SUMMARY line in the log";
  let previous; try { previous = JSON.parse(line.slice("SUMMARY ".length)); } catch { return "unreadable SUMMARY line"; }
  if (previous.testedSha !== testedSha) return `the log tested ${previous.testedSha}, HEAD is ${testedSha}`;
  if (previous.branch !== branch) return `the log tested branch ${previous.branch}, this run pushes ${branch}`;
  if (previous.gateHash !== gate) return "the log's dry run used other checks, e2e command or remote than this call (give the same --chain/--step/--e2e/--runs/--remote)";
  const allPassed = previous.stepsTotal > 0 && previous.stepsPassed === previous.stepsTotal && previous.e2ePassed === previous.e2eTotal;
  if (!allPassed || !String(previous.reason ?? "").startsWith("dry run")) return "the log is not a fully passed dry run";
  return null;
}

// The counts of the accepted dry run, so the report's SUMMARY says what passed.
function dryRunCounts(file) {
  const line = readFileSync(file, "utf8").split(/\r?\n/).filter((text) => text.startsWith("SUMMARY ")).pop();
  const { stepsPassed, e2ePassed } = JSON.parse(line.slice("SUMMARY ".length));
  return { stepsPassed, e2ePassed };
}

// A caller that ends takes the reading end of the output pipe along. Without a listener the next output would end this
// script on the spot, and the running step would live on; so it goes on until its look at the caller stops both.
for (const stream of [process.stdout, process.stderr]) stream.on("error", (error) => { if (error.code !== "EPIPE") throw error; });

const options = readArguments(process.argv.slice(2));
if (!options.repo) { console.error("missing --repo"); process.exit(2); }
const steps = [...splitChain(options.chain ?? ""), ...options.step];
const e2eRuns = options.e2e ? Number(options.runs ?? 1) : 0;
if (!options["from-log"] && !steps.length) { console.error("no checks given (--chain/--step); refusing to push an untested commit"); process.exit(2); }
if (options.e2e && !(Number.isInteger(e2eRuns) && e2eRuns >= 1)) { console.error("--runs must be an integer >= 1"); process.exit(2); }
const piped = [...steps, options.e2e ?? ""].find(hasPipe);
if (piped) { console.error(`a check with a pipe is refused, its exit code is that of the last command: ${piped} (leave out "| tail": a failed step's last lines are printed anyway)`); process.exit(2); }
const lost = steps.find(changesOnlyItsShell);
if (lost) {
  // without its "|| exit 1": cmd.exe reads "a || exit 1 && b" as "a || (exit 1 && b)" and would pass without running b
  const example = `${lost.replace(CLOSING_EXIT, "")} && <command>`;
  console.error(`a check that only changes its own shell is refused, the next check would run without it: ${lost} (put it in one check with its command: --step "${example}")`);
  process.exit(2);
}
const stepTimeoutMinutes = Number(options["step-timeout"] ?? DEFAULT_STEP_TIMEOUT_MINUTES);
if (!(stepTimeoutMinutes > 0)) { console.error("--step-timeout must be a positive number of minutes"); process.exit(2); }
const stepTimeoutMs = stepTimeoutMinutes * 60_000;
const remote = options.remote ?? "origin";
const current = git(options.repo, ["branch", "--show-current"]).output;
const branch = options.branch ?? current;
if (current && branch && current !== branch) { console.error(`HEAD is on ${current}, not ${branch}; merge into ${branch} first (--no-ff)`); process.exit(2); }

const testedSha = git(options.repo, ["rev-parse", "HEAD"]).output;
if (!testedSha) { console.error(`not a git repo or no commits: ${options.repo}`); process.exit(2); }
const summary = { testedSha, branch, stepsPassed: 0, stepsTotal: steps.length, e2ePassed: 0, e2eTotal: e2eRuns, pushed: false, gateHash: gateHash(options, steps, e2eRuns, remote) };
const startStatus = git(options.repo, ["status", "--porcelain", "--untracked-files=no"]);
if (!startStatus.ok) { summary.reason = `git status failed: ${startStatus.error}`; finish(options, summary, 1); }
if (startStatus.output) { summary.reason = "uncommitted changes before the checks"; finish(options, summary, 1); }
if (!branch) { summary.reason = "detached HEAD and no --branch given"; finish(options, summary, 1); }
const moved = movedRemoteProblem(options.repo, remote, branch, testedSha);
if (moved) { summary.reason = moved; finish(options, summary, 1); }

if (options["from-log"]) {
  const problem = dryRunProblem(options["from-log"], testedSha, branch, summary.gateHash);
  if (problem) { summary.reason = `--from-log refused: ${problem}`; finish(options, summary, 1); }
  summary.fromLog = options["from-log"];
  Object.assign(summary, dryRunCounts(options["from-log"]));
} else {
  if (!CALLER_ANSWERS_AT_START) log(options, "note: the program that started this run does not answer, so its end is not watched");
  log(options, `gated-push ${testedSha} → ${remote}/${branch} (${steps.length} steps, e2e ×${e2eRuns})`);
  for (const step of steps) {
    const outcome = await runCommand(options, step);
    stopWithoutCaller(options, summary);
    if (!outcome.passed) { summary.reason = `${outcome.timedOut ? "step timed out" : "step failed"}: ${step}`; finish(options, summary, 1); }
    summary.stepsPassed++;
  }
  for (let run = 1; run <= e2eRuns; run++) {
    const outcome = await runCommand(options, options.e2e);
    stopWithoutCaller(options, summary);
    if (!outcome.passed) { summary.reason = `e2e run ${run}/${e2eRuns} ${outcome.timedOut ? "timed out" : "failed"}; the remaining runs were not started`; finish(options, summary, 1); }
    summary.e2ePassed++;
  }
}

const problem = stateProblem(options.repo, testedSha);
if (problem) { summary.reason = problem; finish(options, summary, 1); }
if (options.dryRun) { summary.reason = "dry run: all checks passed, push skipped"; finish(options, summary, 0); }

stopWithoutCaller(options, summary);
// Push the exact tested commit, not whatever the branch points to by then. No prompts: fail instead of hanging.
const push = remoteGit(options.repo, ["push", remote, `${testedSha}:refs/heads/${branch}`]);
summary.pushed = push.ok;
if (push.timedOut) {
  // the push may have arrived, or git or the server may still finish it: ask the remote, and never call it not pushed
  const onRemote = remoteGit(options.repo, ["ls-remote", remote, `refs/heads/${branch}`], LS_REMOTE_TIMEOUT_MS);
  summary.pushed = onRemote.output.startsWith(testedSha) || "unknown";
  const outcome = summary.pushed === true ? "the remote has the commit" : "it may still finish: look with git ls-remote before anything else";
  summary.reason = `push timed out after ${PUSH_TIMEOUT_MS / 1000}s (credential prompt or network); ${outcome}`;
} else if (!push.ok) summary.reason = `push refused: ${push.error.split("\n").slice(-3).join(" ")}`;
finish(options, summary, summary.pushed === true ? 0 : 1);

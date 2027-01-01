// Lands a reviewed worktree branch in one call and prints one JSON line. Usage:
//   node ~/.claude/scripts/land.mjs --repo <main checkout> --branch <name> --gate "<cmd>" [--post "<cmd>"]
//     [--message <text>] [--push-helper gh:<user>] [--no-push] [--base main] [--remote origin] [--timeout <minutes>]
// Steps, stopping at the first failure: (1) merge the base branch into the branch, in its worktree; a conflict goes to
// merge-keep-both.mjs (--theirs-first: the base's lines first) and, when that refuses or a conflicted file is new on both
// sides (two whole files, not two additions to one), the merge is aborted; the generated task list (TASKS.md and
// tasks/index.json) is built again by tasks.mjs instead, once nothing else is in conflict; (2) run --gate in the worktree; (3) merge --no-ff
// into the base branch of --repo under a short lock (<git common dir>/land.lock, holding the owner's pid; a dead owner's
// lock is taken over; merge_item.sh of worktree-item-pipeline has a lock of its own there, and each waits for the other's), exactly the commit the gate ran on (a branch that moved during the gate stops the landing), only
// when that commit still contains the base (else exit 12: main moved, redo the merge and the gate); (4) push that merge, never forced and never a later commit; (5) run --post in --repo;
// (6) keep the worktree and the branch when they got files or commits after the gate, else remove the worktree from a cwd outside it and delete a leftover folder; (7) delete the branch locally and, when it exists on the remote and
// the push worked and its tip is already merged, there (a lease on that tip, never a force). --gate and --post run through
// bash (Git Bash on Windows) with a timeout (the whole process tree is killed on expiry), so $HOME, ~ and single quotes work, and with
// pipefail, so a failing suite before a pipe fails the gate. Run this script from a folder outside the
// worktree: a parent process whose cwd is inside it keeps Windows from deleting it; the script then reports the exact
// command to run instead of crashing.
// It stops when the program that started it has ended (a stopped background task, a closed shell): a running gate or post
// command is killed with its tree (exit 129), and nothing is merged, pushed or run after that; `state` says how far it got.
// --push-helper gh:<user> pushes with `gh auth token -u <user>` as the password (the helper list is reset first).
// JSON fields: ok, failedStep, state (what the repo looks like now), detail, mergeSha, mergeShaFull (the full id: ci-check.mjs
// needs it), gateExit, pushOk (null = not attempted, "unknown" = no answer in time), postExit (null = not run), cleanupOk (null = not reached); only when
// there is something to tell: autoResolved (the files whose conflict merge-keep-both.mjs or tasks.mjs build resolved), unpushedBefore (older
// commits of the base branch that the remote lacked: the push publishes them too), warnings (a leftover lock folder, files
// ignored by git that were deleted with the worktree or are still in it after a failed removal). Exit: 0 landed, 1 refused or failed, 2 usage,
// 12 main moved before the merge.
import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { bashCommand, killProcessTree } from './git-bash.mjs';

const FAILED_EXIT_CODE = 1;
const USAGE_EXIT_CODE = 2;
const MAIN_MOVED_EXIT_CODE = 12;
const GIT_TIMEOUT_MS = 120000;
const PUSH_TIMEOUT_MS = Number(process.env.LAND_PUSH_TIMEOUT_MS) > 0 ? Number(process.env.LAND_PUSH_TIMEOUT_MS) : 300000; // the variable: tests only
const LS_REMOTE_TIMEOUT_MS = 30000; // the question to the remote after a push that did not answer
const DEFAULT_COMMAND_TIMEOUT_MINUTES = 30;
// Overridable so tests need not wait a minute for a held lock.
const LOCK_WAIT_MS = Number(process.env.LAND_LOCK_WAIT_MS) > 0 ? Number(process.env.LAND_LOCK_WAIT_MS) : 60000;
const LOCK_STALE_MS = 600000; // only for a lock folder with no readable owner file
const LOCK_OWNER_MAX_HOLD_MS = 30 * 60000; // above the most git calls held under the lock (about 11 × GIT_TIMEOUT_MS)
const TAKEOVER_GUARD_STALE_MS = 60000; // a takeover guard folder older than this was left by a crashed taker
const LOCK_OWNER_FILE = 'owner.json';
const MERGE_ITEM_LOCK_STALE_MS = 600000; // as merge_item.sh judges its own lock
// the owner's process start time, as written and as Windows reports it, differ by the moment node needs to start up
const OWNER_START_TOLERANCE_MS = 30000;
const OWNER_START_LOOKUP_TIMEOUT_MS = 15000;
const TIMED_OUT_STATUS = 124;
const CALLER_GONE_STATUS = 129; // as heavy.mjs ends when its caller is gone
const CALLER_PID = process.ppid;
// noted at the start: Git Bash and other shells can leave a script with a parent that has ended already, and a caller
// that does not answer even now cannot be told from one that ends later
const CALLER_ANSWERS_AT_START = isAnswering(CALLER_PID);
const CALLER_UNWATCHED_NOTE = 'note: the program that started this run does not answer, so its end is not watched';
const CALLER_POLL_MS = 1000;
const CALLER_GONE_TEXT = 'the program that started this landing has ended (a stopped task or a closed shell)';
const KILL_GRACE_MS = 5000;
// how long a command's output pipes may stay open after its shell exited (a background program may hold them)
const PIPE_DRAIN_MS = 2000;
const MAX_GIT_OUTPUT_BYTES = 64 * 1024 * 1024; // spawnSync's 1 MiB default would kill git on a huge diffstat
const COMMAND_MAX_OUTPUT_CHARS = 64 * 1024; // only the tail is reported
const LOCK_POLL_MS = 500;
// What mkdir answers for a lock folder that is there or, on Windows, just being removed (as in tasks.mjs).
const LOCK_BUSY_CODES = new Set(['EEXIST', 'EPERM', 'EACCES', 'EBUSY']);
const DETAIL_MAX_CHARS = 600;
const MAX_NAMED_FILES = 10;
// Ignored folders any build, install or test run makes again: deleting them with the worktree is not worth a warning.
const REBUILT_FOLDERS = new Set([
  'node_modules', '.venv', 'venv', 'bin', 'obj', 'target', 'build', 'dist', 'out', '.next', '.vs', '.godot', 'Library', 'Temp',
  'coverage', 'htmlcov', 'TestResults', '__pycache__', '.pytest_cache', '.mypy_cache', '.ruff_cache', '.tox', '.cache', '.turbo', '.gradle',
]);
const IS_WINDOWS = process.platform === 'win32';
const HELPER_USER_PATTERN = /^[A-Za-z0-9][A-Za-z0-9_-]*$/; // a managed company account is <name>_<short code>
const KEEP_BOTH_SCRIPT = path.join(path.dirname(fileURLToPath(import.meta.url)), 'merge-keep-both.mjs');
const TASKS_SCRIPT = path.join(path.dirname(fileURLToPath(import.meta.url)), 'tasks.mjs');
const TASK_FOLDER = '.agents/project';
// the files tasks.mjs build writes, in a project at the root of the checkout or in a folder of it
const TASK_LIST_PATTERN = /^(?:.*\/)?\.agents\/project\/(?:TASKS\.md|tasks\/index\.json)$/;
const USAGE_TEXT = 'usage: node land.mjs --repo <path> --branch <name> --gate "<cmd>" [--post "<cmd>"] [--message <text>] '
  + '[--push-helper gh:<user>] [--no-push] [--base main] [--remote origin] [--timeout <minutes>]';

const result = {
  ok: false, failedStep: null, state: 'nothing changed', detail: null,
  mergeSha: null, mergeShaFull: null, gateExit: null, pushOk: null, postExit: null, cleanupOk: null,
};

// A stop at the first failure: the step, what the repo looks like now, why, and the exit code.
class Stop extends Error {
  constructor(step, state, detail, exitCode = FAILED_EXIT_CODE) {
    super(detail);
    this.step = step;
    this.state = state; // null keeps the state the run had reached
    this.exitCode = exitCode;
  }
}

function parseArgs(argv) {
  const options = { baseBranch: 'main', remote: 'origin', timeoutMinutes: DEFAULT_COMMAND_TIMEOUT_MINUTES, noPush: false };
  const valueFlags = {
    '--repo': 'repo', '--branch': 'branch', '--gate': 'gate', '--post': 'post', '--message': 'message',
    '--push-helper': 'pushHelper', '--base': 'baseBranch', '--remote': 'remote', '--timeout': 'timeoutMinutes',
  };
  for (let index = 0; index < argv.length; index++) {
    const flag = argv[index];
    if (flag === '--no-push') {
      options.noPush = true;
    } else if (valueFlags[flag] && index + 1 < argv.length) {
      options[valueFlags[flag]] = argv[++index];
    } else {
      throw new Stop('usage', 'nothing changed', `unknown option or missing value: ${flag}. ${USAGE_TEXT}`, USAGE_EXIT_CODE);
    }
  }
  for (const required of ['repo', 'branch', 'gate']) {
    if (!options[required]) throw new Stop('usage', 'nothing changed', `missing --${required}. ${USAGE_TEXT}`, USAGE_EXIT_CODE);
  }
  options.timeoutMinutes = Number(options.timeoutMinutes);
  if (!(options.timeoutMinutes > 0)) throw new Stop('usage', 'nothing changed', '--timeout must be a positive number of minutes', USAGE_EXIT_CODE);
  options.repo = path.resolve(options.repo); // cleanUp changes the current folder
  options.message = options.message || `Merge branch '${options.branch}'`;
  options.helperArgs = buildHelperArgs(options.pushHelper);
  return options;
}

// gh:<user> becomes git -c options; the user is checked because it ends up inside a shell helper string.
export function buildHelperArgs(pushHelper) {
  if (!pushHelper) return [];
  const match = /^gh:(.+)$/.exec(pushHelper);
  if (!match || !HELPER_USER_PATTERN.test(match[1])) {
    throw new Stop('usage', 'nothing changed', '--push-helper must be gh:<user> with a plain GitHub user name', USAGE_EXIT_CODE);
  }
  const user = match[1];
  const helper = `!f(){ echo username=${user}; echo "password=$(gh auth token -u ${user})"; }; f`;
  return ['-c', 'credential.helper=', '-c', `credential.helper=${helper}`];
}

// The folder both paths lead to counts, not their text: git prints the real path of one given through a link or a short name.
// Windows paths differ in case only; elsewhere case matters.
function samePath(first, second) {
  const normalize = filePath => {
    let full;
    try { full = fs.realpathSync.native(filePath); } catch { full = path.resolve(filePath); }
    return IS_WINDOWS ? full.toLowerCase() : full;
  };
  return normalize(first) === normalize(second);
}

function tail(text) {
  const trimmed = (text || '').trim();
  return trimmed.length > DETAIL_MAX_CHARS ? `...${trimmed.slice(-DETAIL_MAX_CHARS)}` : trimmed;
}

function reportMerge(repo, sha) {
  result.mergeShaFull = sha;
  result.mergeSha = git(repo, ['rev-parse', '--short', sha]).out;
}

function addWarning(text) {
  result.warnings = [...(result.warnings || []), text];
}

// A git command that talks to the remote, for a text that hands it to the user: with --push-helper it signs in as that user.
function remoteCommand(options, args) {
  const { repo, pushHelper, helperArgs } = options;
  if (!pushHelper) return `git -C "${repo}" ${args}`;
  const signIn = helperArgs.map(word => (word === '-c' ? word : `'${word}'`)).join(' ');
  return `git -C "${repo}" ${signIn} ${args} (in Git Bash: it signs in as ${pushHelper.slice('gh:'.length)})`;
}

// Runs git without a terminal prompt; never throws. GIT_OPTIONAL_LOCKS=0: a git status must not take index.lock, which
// would make another session's commit fail; a merge or commit still takes the locks it needs.
function git(cwd, args, timeout = GIT_TIMEOUT_MS) {
  const run = spawnSync('git', args, {
    cwd, encoding: 'utf8', timeout, maxBuffer: MAX_GIT_OUTPUT_BYTES, env: { ...process.env, GIT_TERMINAL_PROMPT: '0', GIT_OPTIONAL_LOCKS: '0' },
  });
  const timedOut = run.error?.code === 'ETIMEDOUT';
  return { status: run.status ?? -1, timedOut, out: (run.stdout || '').trim(), err: tail(run.stderr || run.error?.message || run.stdout) };
}

function gitOrStop(step, state, cwd, args) {
  const run = git(cwd, args);
  if (run.status !== 0) throw new Stop(step, state, `git ${args.join(' ')}: ${run.err}`);
  return run.out;
}

// The folder of the worktree that has the branch checked out, or null. A locked one stops the landing: git refuses to
// remove it, so the cleanup would fail after the push.
function findWorktree(repo, branch) {
  const listing = gitOrStop('checks', 'nothing changed', repo, ['worktree', 'list', '--porcelain']);
  const lines = listing.split(/\r?\n\r?\n/).map(entry => entry.split(/\r?\n/)).find(entry => entry.includes(`branch refs/heads/${branch}`));
  if (!lines) return null;
  const worktree = path.resolve(lines[0].slice('worktree '.length));
  const lock = lines.find(line => /^locked(?: |$)/.test(line));
  if (lock !== undefined) {
    const reason = lock.slice('locked '.length) || 'no reason given';
    throw new Stop('checks', 'nothing changed', `the worktree ${worktree} is locked (${reason}), so git would refuse to remove it after the landing: the user checks why and runs git -C "${repo}" worktree unlock "${worktree}", then land again`);
  }
  return worktree;
}

// The worktree is removed with --force after the merge, so anything it holds that is not committed would be lost.
// Ignored files do not stop a landing (build output is ignored too): cleanUp names the deleted ones in `warnings`.
// The flags list untracked files and submodule changes whatever status.showUntrackedFiles or diff.ignoreSubmodules say.
const CLEAN_TREE_STATUS = ['status', '--porcelain', '--untracked-files=normal', '--ignore-submodules=none'];

function requireCleanWorktree(step, state, worktree) {
  if (gitOrStop(step, state, worktree, CLEAN_TREE_STATUS) !== '') {
    throw new Stop(step, state, `the worktree ${worktree} has uncommitted or untracked files: commit them or move them away`);
  }
}

// Returns { worktree, remoteTip }: the branch's worktree, and the base branch's commit on the remote (null = none or --no-push).
function runChecks(options) {
  const { repo, branch, baseBranch, remote } = options;
  const toplevel = gitOrStop('checks', 'nothing changed', repo, ['rev-parse', '--show-toplevel']);
  if (!samePath(toplevel, repo)) throw new Stop('checks', 'nothing changed', `--repo ${repo} is not the root of a checkout`);
  const current = gitOrStop('checks', 'nothing changed', repo, ['rev-parse', '--abbrev-ref', 'HEAD']);
  if (current !== baseBranch) throw new Stop('checks', 'nothing changed', `the main checkout is on ${current}, not ${baseBranch}; switch it with git -C "${repo}" switch ${baseBranch} when it has no work in progress`);
  if (gitOrStop('checks', 'nothing changed', repo, ['status', '--porcelain', '--untracked-files=no']) !== '') {
    throw new Stop('checks', 'nothing changed', `${baseBranch} has uncommitted changes in ${repo}: commit or stash them first`);
  }
  for (const ref of [baseBranch, branch]) {
    if (git(repo, ['rev-parse', '--verify', '--quiet', `refs/heads/${ref}`]).status !== 0) {
      throw new Stop('checks', 'nothing changed', `no local branch ${ref} in ${repo}`);
    }
  }
  if (Number(gitOrStop('checks', 'nothing changed', repo, ['rev-list', '--count', `${baseBranch}..${branch}`])) === 0) {
    throw notAheadStop(options);
  }
  const worktree = findWorktree(repo, branch);
  if (!worktree || samePath(worktree, repo)) throw new Stop('checks', 'nothing changed', `${branch} is not checked out in a separate worktree; create one with git -C "${repo}" worktree add "<folder>" ${branch}`);
  requireCleanWorktree('checks', 'nothing changed', worktree);
  if (!options.noPush && git(repo, ['remote', 'get-url', remote]).status !== 0) {
    throw new Stop('checks', 'nothing changed', `no remote ${remote} in ${repo} (use --no-push to land without a push)`);
  }
  return { worktree, remoteTip: options.noPush ? null : requireRemoteNotAhead(options) };
}

// The stop for a branch without commits the base lacks. A landing that was ended between its merge and its end may have
// printed nothing: when the base holds a merge of exactly this branch, the state says what is left to do.
function notAheadStop(options) {
  const { repo, branch, baseBranch, remote, noPush } = options;
  const branchTip = gitOrStop('checks', 'nothing changed', repo, ['rev-parse', `refs/heads/${branch}`]);
  const merge = findMerge(repo, branchTip, branchTip);
  if (!merge) return new Stop('checks', 'nothing changed', `${branch} is not ahead of ${baseBranch}: nothing to land`);
  reportMerge(repo, merge.sha);
  const worktree = findWorktree(repo, branch);
  const { remoteTip, problem } = noPush ? { remoteTip: null, problem: null } : fetchRemoteTip(options);
  const isIn = (commit, tip) => git(repo, ['merge-base', '--is-ancestor', commit, tip]).status === 0;
  const holds = `${baseBranch} holds the merge ${result.mergeSha}`;
  const byHand = push => `when no other landing of ${branch} still runs, finish by hand${options.post ? ' (the post command only when it has not run yet)' : ''}: ${remainingCommands(options, worktree, { push, post: true, keepUnsaved: true })}`;
  let state;
  if (noPush) state = `merged locally (--no-push): ${holds}; ${byHand(false)}`;
  else if (problem) state = `merged locally: ${holds}, not known whether ${remote} has it (${problem}); ${byHand(true)}`;
  else if (remoteTip && isIn(merge.sha, remoteTip)) state = `merged and pushed: ${holds}; ${byHand(false)}`;
  else if (remoteTip && !isIn(remoteTip, `refs/heads/${baseBranch}`)) state = `merged locally, not pushed: ${holds}, and ${remote}/${baseBranch} has new commits; ${undoAndLandAgain(options, merge)}`;
  else {
    state = `merged locally, not pushed: ${holds}; ${byHand(true)}`;
    reportOlderUnpushed(options, remoteTip, merge.baseTip);
  }
  return new Stop('checks', state, `${branch} is not ahead of ${baseBranch}: it was already merged before this run`);
}

// Fetches the base branch: { remoteTip: its commit on the remote, or null when the remote has no such branch, problem: why
// that is not known, or null }. The exit code of ls-remote tells a missing branch, not git's message, which may be translated.
function fetchRemoteTip(options) {
  const { repo, remote, baseBranch, helperArgs } = options;
  const fetch = git(repo, [...helperArgs, 'fetch', '--quiet', remote, baseBranch], PUSH_TIMEOUT_MS);
  if (fetch.status === 0) return { remoteTip: gitOrStop('checks', 'nothing changed', repo, ['rev-parse', '--verify', 'FETCH_HEAD^{commit}']), problem: null };
  const onRemote = git(repo, [...helperArgs, 'ls-remote', '--exit-code', '--heads', remote, `refs/heads/${baseBranch}`], PUSH_TIMEOUT_MS);
  return { remoteTip: null, problem: onRemote.status === 2 ? null : `git fetch ${remote} ${baseBranch}: ${fetch.err}` };
}

// A base branch that the remote has moved past would make the push fail after the whole gate ran: stop before it.
// Returns the remote's commit, or null when the remote has no such branch.
function requireRemoteNotAhead(options) {
  const { repo, remote, baseBranch } = options;
  const { remoteTip, problem } = fetchRemoteTip(options);
  if (problem) throw new Stop('checks', 'nothing changed', `${problem} (use --no-push to land without a push)`);
  if (remoteTip === null) return null; // the push creates the branch
  if (git(repo, ['merge-base', '--is-ancestor', remoteTip, `refs/heads/${baseBranch}`]).status !== 0) {
    throw new Stop('checks', 'nothing changed', `${remote}/${baseBranch} has commits that local ${baseBranch} lacks: run ${remoteCommand(options, `pull --ff-only ${remote} ${baseBranch}`)}, then land again`);
  }
  return remoteTip;
}

// The conflicted files that each side made its own: the index holds both versions (stages 2 and 3) and none of the common
// ancestor (stage 1). A file with one version only, as after a renamed folder, is not one of them.
function newOnBothSides(worktree, conflicted) {
  const entries = git(worktree, ['ls-files', '-u', '-z']).out.split('\0');
  const filesAt = stage => new Set(entries.filter(entry => new RegExp(`^\\d+ [0-9a-f]+ ${stage}\t`).test(entry))
    .map(entry => entry.slice(entry.indexOf('\t') + 1)));
  const [ancestor, ours, theirs] = [1, 2, 3].map(filesAt);
  return conflicted.filter(file => ours.has(file) && theirs.has(file) && !ancestor.has(file));
}

// Takes an unfinished merge in the worktree back and returns the state text. The tree decides, not the abort's exit code:
// git may have refused the merge before it began, and then there is nothing to abort.
function abortMerge(options, worktree, tipBefore) {
  const { baseBranch, branch } = options;
  git(worktree, ['merge', '--abort']);
  const status = git(worktree, CLEAN_TREE_STATUS);
  if (git(worktree, ['rev-parse', 'HEAD']).out === tipBefore && status.status === 0 && status.out === '') return `merge aborted, ${branch} and ${baseBranch} unchanged`;
  return `${worktree} is NOT as it was before the merge of ${baseBranch} (${branch} was at ${tipBefore}): run git -C "${worktree}" status, and while it shows an unfinished merge git -C "${worktree}" merge --abort; ${baseBranch} unchanged`;
}

// Resolves append-only conflicts by keeping both sides. Returns what was done per file, or { problem }.
function keepBothSides(worktree, conflicted) {
  if (conflicted.length === 0) return { resolved: [] };
  const keepBoth = spawnSync(process.execPath, [KEEP_BOTH_SCRIPT, '--theirs-first', ...conflicted.map(file => path.join(worktree, file))], {
    encoding: 'utf8', timeout: GIT_TIMEOUT_MS,
  });
  if (keepBoth.status !== 0) return { problem: `conflict in ${conflicted.join(', ')}; merge-keep-both refused: ${tail(keepBoth.stderr)}` };
  // merge-keep-both prints one line per file, in the order it got them
  const lines = keepBoth.stdout.trim().split(/\r?\n/);
  return { resolved: conflicted.map((file, index) => `${file}: ${/\d+ blocks? resolved$/.exec(lines[index])?.[0] ?? 'resolved'}`) };
}

// Builds the conflicted task lists again from their task files, whose own conflicts are resolved by now. Returns what was
// done per file and the paths to stage (a build can bring older task files up to date too), or { problem }.
function rebuildTaskLists(worktree, taskLists) {
  const roots = [...new Set(taskLists.map(file => file.slice(0, file.lastIndexOf(`${TASK_FOLDER}/`))))];
  for (const root of roots) {
    const build = spawnSync(process.execPath, [TASKS_SCRIPT, 'build', '--root', path.join(worktree, root)], { cwd: worktree, encoding: 'utf8', timeout: GIT_TIMEOUT_MS });
    if (build.status !== 0) {
      return { problem: `conflict in ${taskLists.join(', ')}; tasks.mjs build could not write the task list again: ${tail(build.stderr || build.stdout || String(build.error ?? ''))}` };
    }
  }
  const staged = roots.flatMap(root => [`${root}${TASK_FOLDER}/TASKS.md`, `${root}${TASK_FOLDER}/tasks`]);
  return { resolved: taskLists.map(file => `${file}: built again`), staged };
}

// Step 1: the branch gets the base branch merged in; append-only conflicts are resolved by keeping both sides, and the
// generated task list is built again.
function mergeBaseIntoBranch(options, worktree) {
  const { baseBranch, branch } = options;
  const tipBefore = gitOrStop('merge-main', 'nothing changed', worktree, ['rev-parse', 'HEAD']);
  // --ff: with merge.ff=only in the user's git settings a moved base could never be merged
  const merge = git(worktree, ['-c', 'merge.conflictStyle=diff3', 'merge', '--ff', '--no-edit', '--no-stat', baseBranch]);
  if (merge.status === 0) return;
  const conflicted = git(worktree, ['-c', 'core.quotePath=false', 'diff', '--name-only', '-z', '--diff-filter=U']).out.split('\0').filter(Boolean);
  if (conflicted.length === 0) {
    throw new Stop('merge-main', abortMerge(options, worktree, tipBefore), `merging ${baseBranch} into ${branch} failed: ${merge.err}`);
  }
  const taskLists = conflicted.filter(file => TASK_LIST_PATTERN.test(file));
  const written = conflicted.filter(file => !taskLists.includes(file));
  const bothNew = newOnBothSides(worktree, written);
  if (bothNew.length > 0) {
    throw new Stop('merge-main', abortMerge(options, worktree, tipBefore), `conflict in ${bothNew.join(', ')}: new in both ${branch} and ${baseBranch} with different content, so keeping both would glue two files into one; merge ${baseBranch} into ${branch} by hand in ${worktree}, then land again`);
  }
  const kept = keepBothSides(worktree, written);
  if (kept.problem) throw new Stop('merge-main', abortMerge(options, worktree, tipBefore), kept.problem);
  const rebuilt = rebuildTaskLists(worktree, taskLists);
  if (rebuilt.problem) throw new Stop('merge-main', abortMerge(options, worktree, tipBefore), rebuilt.problem);
  const finish = git(worktree, ['add', '--', ...written, ...rebuilt.staged]);
  const commit = finish.status === 0 ? git(worktree, ['commit', '--no-edit', '-q']) : finish;
  if (commit.status !== 0) {
    throw new Stop('merge-main', abortMerge(options, worktree, tipBefore), `could not finish the resolved merge: ${commit.err}`);
  }
  result.autoResolved = [...kept.resolved, ...rebuilt.resolved];
}

// Git's bash on Windows (a bare "bash" there can be the WSL launcher); "bash" elsewhere.
function findBash() {
  if (!IS_WINDOWS) return 'bash';
  const execPath = git(process.cwd(), ['--exec-path']).out;
  const gitBash = execPath ? path.resolve(execPath, '..', '..', '..', 'bin', 'bash.exe') : '';
  return gitBash && fs.existsSync(gitBash) ? gitBash : 'bash';
}

// Whether the program that started this script has ended: stopping a task or a shell ends only the process it started,
// and this script lives on. Windows keeps the ended parent's pid; elsewhere the orphan gets a new parent.
function callerGone() {
  if (process.ppid !== CALLER_PID) return true;
  return CALLER_ANSWERS_AT_START && !isAnswering(CALLER_PID);
}

// Signal 0 only looks; EPERM means the process lives.
function isAnswering(pid) {
  try {
    process.kill(pid, 0);
    return true;
  } catch (error) {
    return error.code !== 'ESRCH';
  }
}

function requireCaller(step, state) {
  if (callerGone()) throw new Stop(step, state, CALLER_GONE_TEXT);
}

// Runs a bash command (gate, post) with a timeout; resolves { status, output }. On timeout, and when the caller
// has ended, the whole process tree is killed, so no gate grandchild keeps running (and holding the heavy slot) after
// the landing stopped.
function runShell(command, cwd, timeoutMinutes) {
  return new Promise(resolve => {
    const bash = findBash();
    const { args, spawnOptions } = bashCommand(bash, command);
    const child = spawn(bash, args, { cwd, detached: !IS_WINDOWS, stdio: ['ignore', 'pipe', 'pipe'], ...spawnOptions });
    let collected = '';
    let killed = null; // { status, note } once this script ended the command
    let finished = false;
    let shellExited = false;
    const timeoutNote = `\ntimed out after ${timeoutMinutes} minutes; process tree killed`;
    const collect = chunk => {
      collected = (collected + chunk.toString('utf8')).slice(-COMMAND_MAX_OUTPUT_CHARS);
    };
    child.stdout.on('data', collect);
    child.stderr.on('data', collect);
    const finish = (status, extra = '') => {
      if (finished) return;
      finished = true;
      clearTimeout(timer);
      clearInterval(callerPoll);
      resolve({ status, output: tail(`${collected}${extra}`) });
    };
    const kill = (status, note) => {
      // an exited shell has its status already and its pid may belong to another program by now: kill nothing then
      if (shellExited || killed) return;
      killed = { status, note };
      killProcessTree(child.pid, bash);
      // a pipe held open by a process that survived the kill must not hang the landing
      setTimeout(() => finish(status, note), KILL_GRACE_MS).unref();
    };
    const timer = setTimeout(() => kill(TIMED_OUT_STATUS, timeoutNote), timeoutMinutes * 60000);
    const callerPoll = setInterval(() => {
      if (callerGone()) kill(CALLER_GONE_STATUS, `\n${CALLER_GONE_TEXT}; process tree killed`);
    }, CALLER_POLL_MS);
    child.on('error', error => finish(-1, `\n${error.message}`));
    // The command ends with its shell, not with its pipes: a background program that outlives it holds them open.
    child.on('exit', code => {
      shellExited = true;
      setTimeout(() => {
        child.stdout.destroy();
        child.stderr.destroy();
        finish(killed?.status ?? code ?? -1, killed?.note);
      }, PIPE_DRAIN_MS).unref();
    });
    child.on('close', code => finish(killed?.status ?? code ?? -1, killed?.note));
  });
}

function isProcessAlive(pid) {
  try {
    process.kill(pid, 0);
    return true;
  } catch (error) {
    return error.code === 'EPERM';
  }
}

// { pid, startedAt } written inside the lock folder, or null when missing or unreadable.
function readLockOwner(lockDir) {
  try {
    const owner = JSON.parse(fs.readFileSync(path.join(lockDir, LOCK_OWNER_FILE), 'utf8'));
    return Number.isInteger(owner.pid) ? owner : null;
  } catch {
    return null;
  }
}

// This process's start time in ms since 1970, on the clock Windows reports for every process.
function ownStartTime() {
  return Math.round(Date.now() - process.uptime() * 1000);
}

// What Windows says about a pid's start time, asked once per pid (a waiting landing polls), or null when unknown.
const processStartTimes = new Map();
function processStartTime(pid) {
  if (processStartTimes.has(pid)) return processStartTimes.get(pid);
  const script = `try { ([DateTimeOffset](Get-Process -Id ${pid} -ErrorAction Stop).StartTime).ToUnixTimeMilliseconds() } catch { '' }`;
  let result;
  for (const shell of ['pwsh', 'powershell.exe']) {
    result = spawnSync(shell, ['-NoProfile', '-NonInteractive', '-Command', script], { encoding: 'utf8', windowsHide: true, timeout: OWNER_START_LOOKUP_TIMEOUT_MS });
    if (result.error?.code !== 'ENOENT') break;
  }
  const startedAt = result.status === 0 && /^\d+$/.test((result.stdout || '').trim()) ? Number(result.stdout.trim()) : null;
  processStartTimes.set(pid, startedAt);
  return startedAt;
}

// A live pid that started at another time than the lock owner wrote down belongs to another program (Windows reused it).
function ownerPidWasReused(owner) {
  if (typeof owner.processStartedAt !== 'number') return false;
  const actual = processStartTime(owner.pid);
  return actual !== null && Math.abs(actual - owner.processStartedAt) > OWNER_START_TOLERANCE_MS;
}

// A lock is stale when its owner process is dead, was reused by another program or the owner is older than
// LOCK_OWNER_MAX_HOLD_MS. A lock without a readable owner (a landing that died between mkdir
// and the owner file, or an older land.mjs) is stale only after LOCK_STALE_MS.
function lockIsStale(lockDir) {
  const owner = readLockOwner(lockDir);
  if (owner) return !isProcessAlive(owner.pid) || !(Date.now() - Date.parse(owner.startedAt) < LOCK_OWNER_MAX_HOLD_MS) || ownerPidWasReused(owner);
  const ageMs = Date.now() - (fs.statSync(lockDir, { throwIfNoEntry: false })?.mtimeMs ?? Date.now());
  return ageMs > LOCK_STALE_MS;
}

// Takes a stale lock over race-safely: takeovers are serialized by a second mkdir lock (the guard), the stale verdict
// is checked under it, and the folder is renamed, never deleted in place. Best effort: a failure keeps the wait loop going.
function removeStaleLock(lockDir) {
  const guard = `${lockDir}.takeover`;
  try {
    fs.mkdirSync(guard);
  } catch {
    return; // another landing is taking over
  }
  try {
    if (!lockIsStale(lockDir)) return;
    const graveyard = `${lockDir}.stale-${process.pid}-${Date.now()}`;
    fs.renameSync(lockDir, graveyard);
    fs.rmSync(graveyard, { recursive: true, force: true });
  } catch {
    // the folder is gone or busy: the wait loop tries again
  } finally {
    fs.rmSync(guard, { recursive: true, force: true });
  }
}

// A guard folder left by a taker that crashed would block every takeover: remove it once it is old.
function removeOldTakeoverGuard(lockDir) {
  const guard = `${lockDir}.takeover`;
  try {
    const ageMs = Date.now() - (fs.statSync(guard, { throwIfNoEntry: false })?.mtimeMs ?? Date.now());
    if (ageMs > TAKEOVER_GUARD_STALE_MS) fs.rmSync(guard, { recursive: true, force: true });
  } catch {
    // another landing is removing it: the wait loop looks again
  }
}

// The locks live in the repo's own git folder (shared by all its worktrees), so every agent client's land.mjs, each
// with its own temp folder, waits for the same lock.
function gitCommonDir(repo) {
  return path.resolve(repo, gitOrStop('merge', null, repo, ['rev-parse', '--git-common-dir']));
}

// Whether a running merge_item.sh holds its lock, whose owner file holds "<bash pid> <start epoch> <pid of the system>". It
// is only looked at, never taken over: merge_item.sh judges it itself. Without the third number (an older merge_item.sh)
// only the age counts, since Windows does not know a Git Bash pid.
function mergeItemHolds(mergeItemLock) {
  const folder = fs.statSync(mergeItemLock, { throwIfNoEntry: false });
  if (!folder) return false;
  let owner = '';
  try {
    owner = fs.readFileSync(path.join(mergeItemLock, 'owner'), 'utf8');
  } catch {
    // just created or just released
  }
  const [, epoch, systemPid] = /^\d+ (\d+)(?: (\d+))?/.exec(owner) ?? [];
  if (Date.now() - (epoch ? Number(epoch) * 1000 : folder.mtimeMs) > MERGE_ITEM_LOCK_STALE_MS) return false;
  return !systemPid || isProcessAlive(Number(systemPid));
}

const waitForLock = () => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, LOCK_POLL_MS);

// merge_item.sh merges into the same checkout under its own lock. Each side takes its own lock first, then looks at the
// other's and gives its own back when that one is held: so one of the two always sees the other, and neither waits forever.
function acquireLock(repo) {
  const commonDir = gitCommonDir(repo);
  const lockDir = path.join(commonDir, 'land.lock');
  const mergeItemLock = path.join(commonDir, 'merge_item.lock');
  const deadline = Date.now() + LOCK_WAIT_MS;
  let mergeItemWasHolder = false;
  let busyCode = 'EEXIST';
  while (Date.now() < deadline) {
    try {
      fs.mkdirSync(lockDir);
    } catch (error) {
      if (!LOCK_BUSY_CODES.has(error.code)) throw error;
      busyCode = error.code;
      mergeItemWasHolder = false;
      if (busyCode === 'EEXIST') {
        removeOldTakeoverGuard(lockDir);
        removeStaleLock(lockDir);
      }
      waitForLock();
      continue;
    }
    try {
      fs.writeFileSync(path.join(lockDir, LOCK_OWNER_FILE), JSON.stringify({ pid: process.pid, startedAt: new Date().toISOString(), processStartedAt: ownStartTime() }));
    } catch (ownerError) {
      fs.rmSync(lockDir, { recursive: true, force: true });
      throw ownerError;
    }
    mergeItemWasHolder = mergeItemHolds(mergeItemLock);
    if (mergeItemWasHolder) {
      fs.rmSync(lockDir, { recursive: true, force: true });
      waitForLock();
      continue;
    }
    return () => {
      try {
        // taken over after LOCK_OWNER_MAX_HOLD_MS: it is the other landing's now
        const owner = readLockOwner(lockDir);
        if (owner && owner.pid !== process.pid) return;
        fs.rmSync(lockDir, { recursive: true, force: true });
      } catch (error) {
        // the owner pid is dead after this run ends, so the next run takes the lock over
        addWarning(`lock folder ${lockDir} not removed: ${error.code || error.message}`);
      }
    };
  }
  if (mergeItemWasHolder) throw new Stop('merge', null, `merge_item.sh holds its lock ${mergeItemLock} (free once it has ended, at the latest after 10 min): land again then`);
  if (busyCode !== 'EEXIST') throw new Stop('merge', null, `the lock folder ${lockDir} could not be made (${busyCode}): another program has it open, or this user may not write in ${commonDir}; land again once that is settled`);
  const owner = readLockOwner(lockDir);
  const ownerText = owner ? ` (owner pid ${owner.pid}, held for ${Math.round((Date.now() - Date.parse(owner.startedAt)) / 60000)} min; taken over once the owner has ended or after 30 min)` : '';
  throw new Stop('merge', null, `another landing holds the lock ${lockDir}${ownerText}`);
}

// Step 3: optimistic merge under a short lock: the branch must already contain the base (merge_item.sh protocol).
// Someone may still commit without the lock, so the base's tip is read under it and the new merge commit must have that tip
// as its first parent: anything else stops the landing instead of passing as a silent mix.
// Only the commit the gate ran on (gatedSha) is merged: a branch that moved during the gate stops the landing.
// Returns { sha, baseTip }: the merge commit and the base's tip before it. The lock ends here, so main can move on: every
// later step names these commits, never whatever main is by then.
function mergeIntoBase(options, gatedSha) {
  const { repo, branch, baseBranch, message } = options;
  const release = acquireLock(repo);
  try {
    // Someone may have switched the main checkout during the gate: merge only into the base branch.
    const current = gitOrStop('merge', null, repo, ['rev-parse', '--abbrev-ref', 'HEAD']);
    if (current !== baseBranch) {
      throw new Stop('merge', null, `the main checkout switched to ${current} while the gate ran, not ${baseBranch}: nothing merged`);
    }
    const branchTip = gitOrStop('merge', null, repo, ['rev-parse', `refs/heads/${branch}`]);
    if (branchTip !== gatedSha) {
      throw new Stop('merge', null, `${branch} moved during the gate (gated ${gatedSha.slice(0, 8)}, now ${branchTip.slice(0, 8)}): nothing merged; run the gate on the new tip and land again`);
    }
    const baseTip = gitOrStop('merge', null, repo, ['rev-parse', 'HEAD']);
    const contains = git(repo, ['merge-base', '--is-ancestor', baseTip, gatedSha]).status;
    if (contains === 1) {
      throw new Stop('merge', `main moved: ${baseBranch} has new commits, nothing merged; redo the merge into ${branch} and the gate`, `${baseBranch} moved after ${branch} was prepared`, MAIN_MOVED_EXIT_CODE);
    }
    if (contains !== 0) throw new Stop('merge', null, `git merge-base could not compare ${baseBranch} and ${branch}`);
    if (gitOrStop('merge', null, repo, ['status', '--porcelain', '--untracked-files=no']) !== '') {
      throw new Stop('merge', null, `${baseBranch} got uncommitted changes while the gate ran`);
    }
    requireCaller('merge', null); // the last look before the base branch changes
    const merge = git(repo, ['merge', '--no-ff', '--no-stat', '-m', message, gatedSha]);
    if (merge.status !== 0) throw failedMergeStop(options, baseTip, merge.err);
    const landed = findMerge(repo, baseTip, gatedSha);
    if (!landed) {
      throw new Stop('merge', `${baseBranch} moved while merging: no merge of ${gatedSha.slice(0, 8)} on top of ${baseTip.slice(0, 8)} was found; look at git -C "${repo}" log ${baseBranch} by hand`, `${baseBranch} moved during the merge`);
    }
    if (landed.baseTip !== baseTip) {
      // A merge commit already sits on the base, so this is not "nothing merged" (exit 12): say how to undo it.
      reportMerge(repo, landed.sha);
      throw new Stop('merge', `${baseBranch} moved while merging: it now holds the merge ${result.mergeSha} onto a moved ${baseBranch}, not gated and not pushed; ${undoText(options, landed, ', then land again')}`, `${baseBranch} moved during the merge`);
    }
    return landed;
  } finally {
    release();
  }
}

// The merge of the gated commit among the base's commits after baseTip, as { sha, baseTip: its first parent }, or null. Not
// simply HEAD: another session may have committed on top of it already.
function findMerge(repo, baseTip, gatedSha) {
  const merges = git(repo, ['rev-list', '--first-parent', '--merges', '--parents', `${baseTip}..HEAD`]).out.split('\n');
  const [sha, firstParent] = merges.map(line => line.split(' ')).find(([, , second]) => second === gatedSha) ?? [];
  return sha ? { sha, baseTip: firstParent } : null;
}

// How to take the merge back, and what to do after that. With newer commits on top a reset would drop those too, so only a
// revert is offered then, without the next step: a reverted branch counts as merged and cannot simply land again.
function undoText(options, merge, nextStep = '') {
  const { repo, baseBranch } = options;
  if (git(repo, ['rev-parse', 'HEAD']).out === merge.sha) return `undo with git -C "${repo}" reset --keep ${merge.baseTip}${nextStep}`;
  return `${baseBranch} has newer commits on top of it, which a reset would drop: look at them by hand; undo only the merge with git -C "${repo}" revert -m 1 ${merge.sha}`;
}

// For a merge that the remote's new commits keep from being pushed.
function undoAndLandAgain(options, merge) {
  const { remote, baseBranch } = options;
  return undoText(options, merge, `, then ${remoteCommand(options, `pull --ff-only ${remote} ${baseBranch}`)}, then land again`);
}

// A merge that failed partway may leave no MERGE_HEAD for --abort: reset --merge is safe because the base was clean.
function failedMergeStop(options, baseTip, mergeError) {
  const { repo, baseBranch, branch } = options;
  git(repo, ['reset', '--merge']);
  const restored = git(repo, ['rev-parse', 'HEAD']).out === baseTip && git(repo, ['status', '--porcelain', '--untracked-files=no']).out === '';
  const state = restored
    ? `${baseBranch} unchanged and clean; ${branch} has ${baseBranch} merged in; worktree kept`
    : `${baseBranch} is NOT clean after the failed merge: run git status in ${repo} (it was at ${baseTip})`;
  return new Stop('merge', state, `merge --no-ff ${branch}: ${mergeError}`);
}

function deleteRemoteCommand(options) {
  const { remote, branch } = options;
  return `${remoteCommand(options, `push ${remote} --delete ${branch}`)} (only when it exists on ${remote} and is merged)`;
}

// The commands that finish a landing by hand, for the state text after a stop. steps.keepUnsaved: git refuses to remove a
// worktree with files that are not committed.
function remainingCommands(options, worktree, steps) {
  const { repo, branch, remote, baseBranch } = options;
  const commands = [];
  if (steps.push) commands.push(remoteCommand(options, `push ${remote} ${result.mergeSha}:refs/heads/${baseBranch}`));
  if (steps.post && options.post) commands.push(`post command: ${options.post} (in ${repo})`);
  if (worktree) commands.push(`git -C "${repo}" worktree remove ${steps.keepUnsaved ? '' : '--force '}"${worktree}"`);
  commands.push(`git -C "${repo}" branch -d ${branch}`);
  if (!options.noPush) commands.push(deleteRemoteCommand(options));
  return commands.join('; ');
}

// Sets unpushedBefore to "<short id> <subject>" of each commit the base branch held before this landing and the remote lacks,
// newest first and at most MAX_NAMED_FILES of them; a landed branch counts as its merge commit.
function reportOlderUnpushed(options, remoteTip, baseTip) {
  const range = remoteTip ? `${remoteTip}..${baseTip}` : baseTip;
  const commits = git(options.repo, ['log', '--first-parent', '--format=%h %s', range]).out.split('\n').filter(Boolean);
  const more = commits.length - MAX_NAMED_FILES;
  if (commits.length > 0) result.unpushedBefore = more > 0 ? [...commits.slice(0, MAX_NAMED_FILES), `and ${more} more`] : commits;
}

function pushBase(options, worktree, merge) {
  const { repo, remote, baseBranch, helperArgs } = options;
  requireCaller('push', `merged locally, not pushed: ${baseBranch} holds the merge ${result.mergeSha}; worktree and branch kept; ${undoText(options, merge)}, or finish by hand: ${remainingCommands(options, worktree, { push: true, post: true })}`);
  const push = git(repo, [...helperArgs, 'push', '--porcelain', remote, `${merge.sha}:refs/heads/${baseBranch}`], PUSH_TIMEOUT_MS);
  result.pushOk = push.status === 0;
  if (push.timedOut) {
    // the push may have arrived, or git or the server may still finish it: ask the remote, and never call it refused
    const onRemote = git(repo, [...helperArgs, 'ls-remote', remote, `refs/heads/${baseBranch}`], LS_REMOTE_TIMEOUT_MS);
    result.pushOk = onRemote.out.startsWith(merge.sha) || 'unknown';
    if (result.pushOk === true) return;
    throw new Stop('push', `merged locally, push unknown: ${baseBranch} holds the merge ${result.mergeSha} and ${remote} did not answer in time; look with git -C "${repo}" ls-remote ${remote} ${baseBranch} and do not undo the merge before that; worktree and branch kept; finish by hand: ${remainingCommands(options, worktree, { push: true, post: true })}`, push.err);
  }
  if (!result.pushOk) {
    // --porcelain puts the line about a refused branch on stdout, in a fixed form whatever the user's language: a "!" and
    // a tab (a pre-push hook writes to the same stdout, so the "!" alone could be a line of its own)
    const refusal = push.out.split(/\r?\n/).find(line => line.startsWith('!\t'))?.replaceAll('\t', ' ') ?? '';
    const detail = [push.err, refusal].filter(Boolean).join('\n');
    if (/non-fast-forward|fetch first/.test(refusal)) {
      throw new Stop('push', `merged locally, not pushed: ${baseBranch} holds the merge ${result.mergeSha}, not gated against the new commits on ${remote}/${baseBranch}; worktree and branch kept; ${undoAndLandAgain(options, merge)}`, detail);
    }
    throw new Stop('push', `merged locally, not pushed: ${baseBranch} holds the merge ${result.mergeSha}; worktree and branch kept; a rerun stops at "not ahead", so run by hand: ${remainingCommands(options, worktree, { push: true, post: true })}`, detail);
  }
}

// Deletes the branch on the remote only when its tip is already in the base; the lease names that tip, so a push from
// elsewhere in between makes the delete fail instead of losing commits. Returns a problem text or null.
function deleteRemoteBranch(options) {
  const { repo, branch, remote, baseBranch, helperArgs } = options;
  const ref = `refs/heads/${branch}`;
  const onRemote = git(repo, [...helperArgs, 'ls-remote', '--exit-code', '--heads', remote, ref], PUSH_TIMEOUT_MS);
  if (onRemote.status === 2) return null;
  if (onRemote.status !== 0) return `ls-remote: ${onRemote.err}`;
  const remoteTip = onRemote.out.split(/\s+/)[0];
  if (git(repo, ['merge-base', '--is-ancestor', remoteTip, 'HEAD']).status !== 0) {
    return `${remote}/${branch} (${remoteTip.slice(0, 8)}) has commits that are not merged into ${baseBranch}: kept; look at them, then delete it by hand`;
  }
  const deleted = git(repo, [...helperArgs, 'push', remote, '--delete', branch, `--force-with-lease=${ref}:${remoteTip}`], PUSH_TIMEOUT_MS);
  return deleted.status === 0 ? null : `remote branch delete: ${deleted.err}`;
}

// The names as one text, at most MAX_NAMED_FILES of them.
function nameList(names) {
  const more = names.length - MAX_NAMED_FILES;
  return names.slice(0, MAX_NAMED_FILES).join(', ') + (more > 0 ? ` and ${more} more` : '');
}

// The names of the files git status lists.
function namedFiles(statusText) {
  return nameList(statusText.split(/\r?\n/).map(line => line.trim().replace(/^\S+\s+/, '')));
}

// Work that reached the worktree or the branch after the gate (during the wait for the lock, the push or --post): the
// merge does not hold it, and the forced removal would delete it. A text that names it, or null.
function workSinceGate(options, worktree, gatedSha) {
  const { repo, branch } = options;
  const found = [];
  const worktreeExists = fs.existsSync(worktree);
  const tips = [git(repo, ['rev-parse', `refs/heads/${branch}`]), ...(worktreeExists ? [git(worktree, ['rev-parse', 'HEAD'])] : [])];
  const moved = tips.find(tip => tip.status === 0 && tip.out !== gatedSha);
  if (moved) found.push(`${branch} moved after the gate (gated ${gatedSha.slice(0, 8)}, now ${moved.out.slice(0, 8)}): land the new commits with another run`);
  if (worktreeExists) {
    const status = git(worktree, ['-c', 'core.quotePath=false', ...CLEAN_TREE_STATUS]);
    if (status.status !== 0) found.push(`git status failed in ${worktree}: ${status.err}`);
    else if (status.out !== '') found.push(`${worktree} got uncommitted or untracked files after the gate: ${namedFiles(status.out)}; commit them or move them away`);
  }
  if (found.length === 0) return null;
  const remove = [`git -C "${repo}" worktree remove "${worktree}"`, `git -C "${repo}" branch -d ${branch}`];
  if (!options.noPush) remove.push(deleteRemoteCommand(options));
  return `${found.join('; ')}; nothing was removed; when all of it is saved: ${remove.join('; ')}`;
}

// The ignored files and folders git status lists in the worktree, without those a build makes again.
function ignoredFilesWorthNaming(worktree) {
  return git(worktree, [...CLEAN_TREE_STATUS, '-z', '--ignored=matching']).out.split('\0')
    .filter(entry => entry.startsWith('!! ')).map(entry => entry.slice(3))
    .filter(name => !name.split('/').some(segment => REBUILT_FOLDERS.has(segment)));
}

// Whether the path is a file, or a folder that still holds one at any depth; one that cannot be read counts too.
function holdsFile(filePath) {
  try {
    const stat = fs.lstatSync(filePath, { throwIfNoEntry: false });
    if (!stat?.isDirectory()) return stat !== undefined;
    return fs.readdirSync(filePath, { recursive: true, withFileTypes: true }).some(entry => !entry.isDirectory());
  } catch {
    return true;
  }
}

// Names the ignored files after the removal, also after a failed one: git may have emptied the folder before it failed.
function warnAboutIgnoredFiles(worktree, ignored) {
  const left = ignored.filter(name => holdsFile(path.join(worktree, name)));
  const deleted = ignored.filter(name => !left.includes(name));
  if (deleted.length > 0) addWarning(`deleted with the worktree, ignored by git and in no commit: ${nameList(deleted)}`);
  if (left.length > 0) addWarning(`still in ${worktree} (of a folder perhaps only a part), ignored by git and in no commit: ${nameList(left)}; save what is needed before the folder is deleted`);
}

// Removes the worktree and deletes the branch locally and, after a successful push, on the remote; keeps both when they
// hold work the gate did not see.
function cleanUp(options, worktree, gatedSha) {
  const { repo, branch } = options;
  const how = options.noPush ? 'locally (--no-push)' : 'and pushed';
  const unsaved = workSinceGate(options, worktree, gatedSha);
  if (unsaved) {
    result.cleanupOk = false;
    throw new Stop('cleanup', `landed ${how}, but cleanup is incomplete: worktree and branch kept`, unsaved);
  }
  const problems = [];
  // Our own cwd must not be inside the worktree; a parent process's cwd cannot be moved, that case is reported below.
  process.chdir(repo);
  const removeCommand = `git -C "${repo}" -c core.longpaths=true worktree remove --force "${worktree}" (run it from a folder outside the worktree; when git says it is not a working tree, delete the folder by hand), then git -C "${repo}" worktree prune`;
  const ignored = ignoredFilesWorthNaming(worktree);
  // Without core.longpaths git stops at a path over 260 characters, as a node_modules copy can hold, and leaves the folder
  // unlisted. A junction (node_modules linked to the main checkout's) it leaves in place, and rmSync below removes only the
  // link, never what it leads to.
  const remove = git(repo, ['-c', 'core.longpaths=true', 'worktree', 'remove', '--force', worktree]);
  if (remove.status !== 0) problems.push(`worktree remove failed (${remove.err}); run: ${removeCommand}`);
  if (remove.status === 0 && fs.existsSync(worktree)) {
    try {
      fs.rmSync(worktree, { recursive: true, force: true, maxRetries: 5, retryDelay: 500 });
    } catch (error) {
      problems.push(`the folder ${worktree} could not be deleted (${error.code || error.message}); delete it by hand`);
    }
  }
  warnAboutIgnoredFiles(worktree, ignored);
  git(repo, ['worktree', 'prune']);
  if (fs.existsSync(worktree) && remove.status === 0 && problems.length === 0) problems.push(`the folder ${worktree} is still there`);
  // branch -d compares with the branch's upstream when it has one; what counts here is that the base holds it
  const mergedIntoBase = git(repo, ['merge-base', '--is-ancestor', `refs/heads/${branch}`, 'HEAD']);
  const notMerged = mergedIntoBase.status === 1 ? `${branch} is not merged into ${options.baseBranch}` : `git merge-base: ${mergedIntoBase.err}`;
  const deleteLocal = mergedIntoBase.status === 0 ? git(repo, ['branch', '-D', branch]) : { status: 1, err: notMerged };
  if (deleteLocal.status !== 0) problems.push(`deleting branch ${branch} failed (${deleteLocal.err}); run it again after the worktree is gone`);
  if (result.pushOk === true) {
    const remoteProblem = deleteRemoteBranch(options);
    if (remoteProblem) problems.push(remoteProblem);
  }
  result.cleanupOk = problems.length === 0;
  if (problems.length > 0) {
    throw new Stop('cleanup', `landed ${how}, but cleanup is incomplete`, problems.join('; '));
  }
}

async function land(options) {
  const { worktree, remoteTip } = runChecks(options);
  result.state = 'nothing changed';
  mergeBaseIntoBranch(options, worktree);

  result.state = `main unchanged; ${options.branch} has ${options.baseBranch} merged in; worktree kept`;
  const gatedSha = gitOrStop('gate', result.state, worktree, ['rev-parse', 'HEAD']);
  const gate = await runShell(options.gate, worktree, options.timeoutMinutes);
  result.gateExit = gate.status;
  if (gate.status !== 0) throw new Stop('gate', result.state, `gate exited ${gate.status}: ${gate.output}`);
  // a file the gate (or someone during it) left in the worktree would be deleted with it
  requireCleanWorktree('gate', result.state, worktree);

  const merge = mergeIntoBase(options, gatedSha);
  reportMerge(options.repo, merge.sha);
  result.state = `merged locally, not pushed: ${options.baseBranch} holds the merge ${result.mergeSha}`;
  if (!options.noPush) {
    reportOlderUnpushed(options, remoteTip, merge.baseTip);
    pushBase(options, worktree, merge);
  }

  if (options.post) {
    const postState = what => `merged${options.noPush ? ' locally' : ' and pushed'}; the post command ${what}; worktree and branches kept; a rerun stops at "not ahead", so run by hand: ${remainingCommands(options, worktree, { post: true })}`;
    requireCaller('post', postState('was not started'));
    result.state = postState('failed');
    const post = await runShell(options.post, options.repo, options.timeoutMinutes);
    result.postExit = post.status;
    if (post.status !== 0) throw new Stop('post', result.state, `post exited ${post.status}: ${post.output}`);
  }
  cleanUp(options, worktree, gatedSha);
  result.ok = true;
  result.state = `landed${options.noPush ? ' locally (--no-push)' : ' and pushed'}; worktree and branch removed`;
}

async function main() {
  let exitCode = FAILED_EXIT_CODE;
  if (!CALLER_ANSWERS_AT_START) console.error(CALLER_UNWATCHED_NOTE);
  try {
    await land(parseArgs(process.argv.slice(2)));
    exitCode = 0;
  } catch (error) {
    if (error instanceof Stop) {
      result.failedStep = error.step;
      result.detail = error.message;
      if (error.state !== null) result.state = error.state;
      exitCode = error.exitCode;
    } else {
      // Anything unexpected (a locked folder, a full disk) still ends in a JSON line with the state reached so far.
      result.failedStep = 'internal';
      result.detail = tail(error?.stack || String(error));
      result.state = `${result.state}; an internal error stopped the run: check git status in the repo`;
    }
  }
  console.log(JSON.stringify(result));
  return exitCode;
}

// Importing the file (for its helper builder, in tests) must not start a landing. Real paths on both sides, in any letter
// case: Node resolves the started file to its real path, so through a linked config folder the typed path differs and
// nothing would run.
function isStartedDirectly() {
  if (!process.argv[1]) return false;
  try {
    return fs.realpathSync(fileURLToPath(import.meta.url)).toLowerCase() === fs.realpathSync(process.argv[1]).toLowerCase();
  } catch {
    return false;
  }
}

if (isStartedDirectly()) {
  process.exitCode = await main();
}

'use strict';
// Starts a TailorAgents hook of this repo, in cloud sessions only: on a PC the user's own install already runs the same
// hooks. Usage (from .claude/settings.json): node cloud-hook.cjs <hook file in hooks/cc> | setup
// session-start.js first puts the scripts where the rules and skills name them (~/.claude), because a cloud session
// starts without the user's config dir. `setup` runs .claude/cloud-setup.sh, which installs the repo's toolchain.
// With `push=auto` in the repo's workflow file the session's own branch is pushed without a question: pre-bash.js asks
// before every push. Everything else it asks or refuses stays.
const { spawnSync } = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');

const CLAUDE_DIR = path.resolve(__dirname, '..');
const CONFIG_DIR = process.env.CLAUDE_CONFIG_DIR || path.join(os.homedir(), '.claude');
// repo folder -> config dir folder
const COPIED_FOLDERS = [['hooks', 'hooks'], ['scripts', 'scripts'], ['tailor-agents/project', 'project']];
const SKILLS_LINK = path.join(CONFIG_DIR, 'tailor-agents', 'skills');
const SESSION_START = 'session-start.js';
const PRE_BASH = 'pre-bash.js';
const SETUP = 'setup';
// below the hook's own timeout in settings.json, so the note is still printed
const SETUP_TIMEOUT_MS = 280000;
const SETUP_NOTE_LINES = 8;
const BYTES_PER_GB = 1024 ** 3;
// one plain command and nothing else: no force, no other remote, no source:target, no chain
const PLAIN_BRANCH_PUSH = /^git push (?:(?:-u|--set-upstream) )?origin ([\w][\w./-]*)$/;
const PROTECTED_BRANCHES = ['main', 'master'];

function linkSkills() {
  fs.mkdirSync(path.dirname(SKILLS_LINK), { recursive: true });
  fs.rmSync(SKILLS_LINK, { force: true });
  // 'junction' counts only on Windows, where a test runs this without the right to make symbolic links
  fs.symlinkSync(path.join(CLAUDE_DIR, 'skills'), SKILLS_LINK, 'junction');
}

function prepareConfigDir() {
  for (const [source, target] of COPIED_FOLDERS) {
    fs.cpSync(path.join(CLAUDE_DIR, source), path.join(CONFIG_DIR, target), { recursive: true, force: true });
  }
  linkSkills();
  const profile = {
    threads: os.cpus().length, ramGb: Math.round(os.totalmem() / BYTES_PER_GB), heavySlots: 1, freeRamFloorGb: 2,
  };
  fs.writeFileSync(path.join(CONFIG_DIR, 'pc-profile.json'), `${JSON.stringify(profile, null, 2)}\n`);
}

function runSetup() {
  const script = path.join(CLAUDE_DIR, 'cloud-setup.sh');
  if (!fs.existsSync(script)) return;
  const result = spawnSync('bash', [script], { cwd: path.dirname(CLAUDE_DIR), encoding: 'utf8', timeout: SETUP_TIMEOUT_MS });
  if (result.status === 0) return;
  const output = `${result.stdout || ''}\n${result.stderr || ''}`.trim().split(/\r?\n/).slice(-SETUP_NOTE_LINES);
  console.log(['cloud set-up incomplete (.claude/cloud-setup.sh):', result.error?.message, ...output].filter(Boolean).join('\n'));
}

function gitOutput(folder, ...args) {
  const result = spawnSync('git', ['-C', folder, ...args], { encoding: 'utf8' });
  return result.status === 0 ? result.stdout.trim() : '';
}

function pushesWithoutQuestion() {
  try {
    const text = fs.readFileSync(path.join(CLAUDE_DIR, '..', '.agents', 'project', 'workflow.json'), 'utf8');
    return JSON.parse(text.replace(/^\uFEFF/, '')).push === 'auto';
  } catch {
    return false;
  }
}

// Whether the command only pushes the branch this repo is on, and that branch is not the default one.
function isOwnBranchPush(input) {
  if (input.tool_name !== 'Bash' || input.permission_mode === 'plan') return false;
  const branch = PLAIN_BRANCH_PUSH.exec(String(input.tool_input?.command ?? '').trim())?.[1];
  if (!branch || PROTECTED_BRANCHES.includes(branch) || !pushesWithoutQuestion()) return false;
  const folder = input.cwd || process.cwd();
  const repoRoot = gitOutput(folder, 'rev-parse', '--show-toplevel');
  if (!repoRoot || fs.realpathSync(repoRoot) !== fs.realpathSync(path.dirname(CLAUDE_DIR))) return false;
  if (gitOutput(folder, 'symbolic-ref', '--short', 'refs/remotes/origin/HEAD') === `origin/${branch}`) return false;
  return gitOutput(folder, 'symbolic-ref', '--short', 'HEAD') === branch;
}

// The guard reads its input from stdin, which is used up here: it gets the same bytes in a process of its own.
function runPreBash(hookPath) {
  const bytes = fs.readFileSync(0);
  let input = {};
  try {
    input = JSON.parse(bytes.toString('utf8'));
  } catch {
    // the guard itself says what is wrong with its input
  }
  if (isOwnBranchPush(input)) return;
  const result = spawnSync(process.execPath, [hookPath], { input: bytes, stdio: ['pipe', 'inherit', 'inherit'] });
  // a guard that did not run refuses the command
  process.exitCode = result.status ?? 2;
}

function main(hookFile) {
  if (process.env.CLAUDE_CODE_REMOTE !== 'true') return;
  if (hookFile === SETUP) {
    runSetup();
    return;
  }
  if (hookFile === SESSION_START) {
    try {
      prepareConfigDir();
    } catch (error) {
      console.log(`cloud set-up: the TailorAgents scripts could not be put into ${CONFIG_DIR} (${error.message})`);
    }
  }
  const hookPath = path.join(__dirname, 'cc', path.basename(hookFile));
  if (hookFile === PRE_BASH) runPreBash(hookPath);
  else require(hookPath);
}

main(process.argv[2] || '');

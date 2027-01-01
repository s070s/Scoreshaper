// Picks the smallest model and effort that should do a task, and the next pair after one fell short. Usage:
//   node model-fit.mjs pick --kind <kind> [--size s|m|l] [--spec exact|clear|open] [--check auto|manual] [--risk low|high]
//                           [--parts <n>] [--exhaustive]
//   node model-fit.mjs next --from <model>/<effort> [--failed-pairs <n>]
//   node model-fit.mjs record --kind <kind> [same signals as pick] --pair <model>/<effort> --outcome first|fixed|failed
//   node model-fit.mjs stats
// All take --config-dir <dir>, else env AGENTS_CONFIG_DIR, else the config dir this skill is installed for (the skill
// passes none: the shell guard refuses a command that names it). The record <config dir>/model-fit.json holds the signals, the
// pair, the outcome and the day of the last 200 tasks: no project name, path or text.
// Exit: 0 ok, 1 the record cannot be read or written, 2 usage, 3 no stronger pair left.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const FAILED_EXIT_CODE = 1;
const USAGE_EXIT_CODE = 2;
const NO_STRONGER_EXIT_CODE = 3;

const MODELS = ['haiku', 'sonnet', 'opus', 'fable'];
const EFFORTS = ['low', 'medium', 'high', 'xhigh', 'max'];
// Cheapest first. max is left out: it costs much more, often for no gain.
const LADDER = [
  'haiku/low', 'haiku/medium', 'haiku/high', 'sonnet/medium', 'sonnet/high',
  'opus/medium', 'opus/high', 'opus/xhigh', 'fable/high', 'fable/xhigh',
];
const rungOf = (pair) => LADDER.indexOf(pair);
// A wrong result here costs more than the model: never below this pair.
const SAFE_PAIR = 'opus/high';
const SAFE_KINDS = ['review', 'security', 'release'];
// At low effort a model is likelier to skip a step or a check, so only these kinds start or fall that low.
const LOW_EFFORT_KINDS = ['search', 'mechanical'];
const FIXED_STARTS = { search: 'haiku/low', mechanical: 'haiku/low', docs: 'haiku/medium', design: 'opus/high' };
const KINDS = ['search', 'mechanical', 'docs', 'implement', 'debug', 'design', ...SAFE_KINDS];

// Each signal with its values; the default is the harder case, so a forgotten signal never picks too small.
const SIGNALS = {
  size: { values: ['s', 'm', 'l'], fallback: 'm' },
  spec: { values: ['exact', 'clear', 'open'], fallback: 'open' },
  check: { values: ['auto', 'manual'], fallback: 'manual' },
  risk: { values: ['low', 'high'], fallback: 'low' },
};
const OUTCOMES = ['first', 'fixed', 'failed'];

const WORKFLOW_SCRIPT = path.join('scripts', 'workflow.mjs');
const RECORD_FILE_NAME = 'model-fit.json';
const RECORD_LIMIT = 200;
const RECENT_TASKS = 5;
const FAILURES_TO_START_HIGHER = 2;
const CLEAN_TASKS_TO_TRY_LOWER = 3;
// Two pairs that fell short: the task is harder than its signals said, so stop climbing in small steps.
const FAILED_PAIRS_BEFORE_JUMP = 2;
const ULTRACODE_MIN_PARTS = 6;

const COMMAND_OPTIONS = {
  pick: ['kind', ...Object.keys(SIGNALS), 'parts', 'exhaustive'],
  next: ['from', 'failed-pairs'],
  record: ['kind', ...Object.keys(SIGNALS), 'pair', 'outcome'],
  stats: [],
};

class UsageError extends Error {}
class FailedError extends Error {}

function parseArguments(argv) {
  const [command, ...rest] = argv;
  if (!Object.hasOwn(COMMAND_OPTIONS, command ?? '')) throw new UsageError(`command must be one of ${Object.keys(COMMAND_OPTIONS).join('|')}`);
  const options = {};
  for (let index = 0; index < rest.length; index += 1) {
    const name = rest[index].replace(/^--/, '');
    const isKnown = rest[index].startsWith('--') && (name === 'config-dir' || COMMAND_OPTIONS[command].includes(name));
    if (!isKnown) throw new UsageError(`${command} does not take ${rest[index]}`);
    if (name === 'exhaustive') {
      options.exhaustive = true;
      continue;
    }
    index += 1;
    if (rest[index] === undefined) throw new UsageError(`--${name} needs a value`);
    options[name] = rest[index];
  }
  return { command, options };
}

function requireOneOf(name, value, allowed) {
  if (!allowed.includes(value)) throw new UsageError(`--${name} must be ${allowed.join('|')}`);
  return value;
}

function requireCount(name, value) {
  if (!/^[1-9]\d{0,5}$/.test(value)) throw new UsageError(`--${name} must be a whole number from 1 up`);
  return Number(value);
}

function requirePair(name, value) {
  const [model, effort, ...extra] = (value ?? '').split('/');
  if (!MODELS.includes(model) || !EFFORTS.includes(effort) || extra.length > 0) {
    throw new UsageError(`--${name} must be <model>/<effort> with ${MODELS.join('|')} and ${EFFORTS.join('|')}`);
  }
  return value;
}

function readSignals(options) {
  const task = { kind: requireOneOf('kind', options.kind, KINDS) };
  for (const [name, { values, fallback }] of Object.entries(SIGNALS)) task[name] = requireOneOf(name, options[name] ?? fallback, values);
  return task;
}

const taskLabel = (task) => [task.kind, task.size, task.spec, task.check, task.risk].join(' ');

// Mostly the config dir holds the skills folder; a client that keeps its skills elsewhere has it in its own variable or
// default folder (the render fills both in).
function installedConfigDir() {
  const aboveSkills = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
  const fromVariable = process.env['CLAUDE_CONFIG_DIR'];
  const defaultDir = '$HOME/.claude'.replace('$HOME', os.homedir());
  return [aboveSkills, fromVariable, defaultDir].find((folder) => folder && fs.existsSync(path.join(folder, WORKFLOW_SCRIPT)));
}

function recordPath(options) {
  const configDir = options['config-dir'] ?? process.env.AGENTS_CONFIG_DIR ?? installedConfigDir();
  if (!configDir) throw new UsageError('no config dir: pass --config-dir <dir> or set AGENTS_CONFIG_DIR');
  // A quoted "~/..." is not expanded by the shell.
  const expanded = /^~(?=$|[\\/])/.test(configDir) ? os.homedir() + configDir.slice(1) : configDir;
  return path.join(path.resolve(expanded), RECORD_FILE_NAME);
}

function readRecord(filePath) {
  if (!fs.existsSync(filePath)) return [];
  try {
    const { outcomes } = JSON.parse(fs.readFileSync(filePath, 'utf8'));
    if (!Array.isArray(outcomes)) throw new Error('it holds no "outcomes" list');
    return outcomes;
  } catch (error) {
    throw new FailedError(`record not read: ${filePath} (${error.message})`);
  }
}

// Written beside the file, then renamed, so a reader never sees half of it. Of two sessions that write in the same
// moment one entry can be lost: the record is a hint, not a ledger.
function writeRecord(filePath, outcomes) {
  const temporaryPath = `${filePath}.${process.pid}.tmp`;
  try {
    fs.writeFileSync(temporaryPath, `${JSON.stringify({ outcomes }, null, 1)}\n`);
    fs.renameSync(temporaryPath, filePath);
  } catch (error) {
    fs.rmSync(temporaryPath, { force: true });
    throw new FailedError(`record not written: ${filePath} (${error.code ?? error.message})`);
  }
}

function implementStart(task) {
  if (task.spec === 'open') return 'opus/medium';
  return { s: 'haiku/medium', m: 'sonnet/medium', l: 'sonnet/high' }[task.size];
}

// The lowest pair the record may lead to for this task.
function floorPair(task) {
  if (SAFE_KINDS.includes(task.kind) || task.risk === 'high') return SAFE_PAIR;
  return LOW_EFFORT_KINDS.includes(task.kind) ? 'haiku/low' : 'haiku/medium';
}

// The start pair from the signals alone, with the reason.
function startFromSignals(task) {
  if (SAFE_KINDS.includes(task.kind)) return { rung: rungOf(SAFE_PAIR), reason: `${task.kind} never runs below ${SAFE_PAIR}` };
  if (task.kind in FIXED_STARTS) {
    const rung = Math.max(rungOf(FIXED_STARTS[task.kind]), rungOf(floorPair(task)));
    return { rung, reason: task.risk === 'high' ? 'high risk' : `start for ${task.kind}` };
  }
  let rung = rungOf(task.kind === 'debug' ? 'sonnet/high' : implementStart(task));
  const reasons = [`${task.kind}, size ${task.size}, spec ${task.spec}`];
  // Without a check that runs by itself a wrong result is found late or not at all.
  if (task.check === 'manual') {
    rung += 1;
    reasons.push('one up: no automatic check');
  }
  if (task.risk === 'high' && rung < rungOf(SAFE_PAIR)) {
    rung = rungOf(SAFE_PAIR);
    reasons.push('high risk');
  }
  return { rung, reason: reasons.join(', ') };
}

// Moves the start up where this kind of task keeps failing on this PC, and one down where it always passes at once.
function adjustByRecord(start, task, outcomes) {
  const label = taskLabel(task);
  const recentAt = (rung) => outcomes.filter((entry) => entry.task === label && entry.pair === LADDER[rung]).slice(-RECENT_TASKS);
  const failuresAt = (rung) => recentAt(rung).filter((entry) => entry.outcome === 'failed').length;
  const isCleanAt = (rung) => {
    const latest = recentAt(rung).slice(-CLEAN_TASKS_TO_TRY_LOWER);
    return latest.length === CLEAN_TASKS_TO_TRY_LOWER && latest.every((entry) => entry.outcome === 'first');
  };
  let rung = start;
  while (rung < LADDER.length - 1 && failuresAt(rung) >= FAILURES_TO_START_HIGHER) rung += 1;
  if (rung > start) return { rung, reason: `record: ${LADDER[start]} failed here before` };
  const floor = rungOf(floorPair(task));
  while (rung > floor && isCleanAt(rung) && failuresAt(rung - 1) === 0) rung -= 1;
  return { rung, reason: rung < start ? `record: ${LADDER[rung + 1]} passed at once ${CLEAN_TASKS_TO_TRY_LOWER} times` : null };
}

function pickCommand(options) {
  const task = readSignals(options);
  const parts = options.parts === undefined ? 1 : requireCount('parts', options.parts);
  const start = startFromSignals(task);
  let outcomes = [];
  try {
    outcomes = readRecord(recordPath(options));
  } catch (error) {
    if (!(error instanceof FailedError)) throw error;
    process.stderr.write(`model-fit: ${error.message}\n`);
  }
  const adjusted = adjustByRecord(start.rung, task, outcomes);
  const needsWorkflow = options.exhaustive === true && parts >= ULTRACODE_MIN_PARTS;
  const reason = [start.reason, adjusted.reason].filter(Boolean).join('; ');
  return `pick: ${LADDER[adjusted.rung]} ultracode=${needsWorkflow ? 'on' : 'off'}\ntask: ${taskLabel(task)}\nwhy: ${reason}\n`;
}

// The first rung stronger than the pair: a pair off the ladder (sonnet/low, opus/max) sits between two rungs.
function rungAbove(pair) {
  if (LADDER.includes(pair)) return rungOf(pair) + 1;
  const strength = (value) => {
    const [model, effort] = value.split('/');
    return MODELS.indexOf(model) * EFFORTS.length + EFFORTS.indexOf(effort);
  };
  const rung = LADDER.findIndex((candidate) => strength(candidate) > strength(pair));
  return rung < 0 ? LADDER.length : rung;
}

function nextCommand(options) {
  const from = requirePair('from', options.from);
  const failedPairs = options['failed-pairs'] === undefined ? 1 : requireCount('failed-pairs', options['failed-pairs']);
  let rung = rungAbove(from);
  if (failedPairs >= FAILED_PAIRS_BEFORE_JUMP) rung = Math.max(rung, rungOf(SAFE_PAIR));
  if (rung >= LADDER.length) {
    process.exitCode = NO_STRONGER_EXIT_CODE;
    return `no stronger pair than ${from}: split the task or ask the user\n`;
  }
  return `next: ${LADDER[rung]}\n`;
}

function recordCommand(options) {
  const task = readSignals(options);
  const pair = requirePair('pair', options.pair);
  const outcome = requireOneOf('outcome', options.outcome, OUTCOMES);
  const filePath = recordPath(options);
  const day = new Date().toISOString().slice(0, 10);
  const outcomes = [...readRecord(filePath), { task: taskLabel(task), pair, outcome, day }];
  writeRecord(filePath, outcomes.slice(-RECORD_LIMIT));
  return `recorded: ${taskLabel(task)} ${pair} ${outcome}\n`;
}

function statsCommand(options) {
  const counts = new Map();
  for (const { task, pair, outcome } of readRecord(recordPath(options))) {
    const key = `${task}  ${pair}`;
    if (!counts.has(key)) counts.set(key, Object.fromEntries(OUTCOMES.map((name) => [name, 0])));
    counts.get(key)[outcome] += 1;
  }
  if (counts.size === 0) return 'no tasks recorded yet\n';
  const lines = [...counts].sort(([first], [second]) => first.localeCompare(second))
    .map(([key, count]) => `${key}  ${OUTCOMES.map((name) => `${name} ${count[name]}`).join('  ')}`);
  return `${lines.join('\n')}\n`;
}

const COMMANDS = { pick: pickCommand, next: nextCommand, record: recordCommand, stats: statsCommand };

try {
  const { command, options } = parseArguments(process.argv.slice(2));
  process.stdout.write(COMMANDS[command](options));
} catch (error) {
  if (!(error instanceof UsageError) && !(error instanceof FailedError)) throw error;
  process.stderr.write(`model-fit: ${error.message}\n`);
  process.exitCode = error instanceof UsageError ? USAGE_EXIT_CODE : FAILED_EXIT_CODE;
}

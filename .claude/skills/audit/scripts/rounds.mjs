// Prints the table of an audit's rounds and, as the last line, whether another round runs ("next: ...") or why the run
// ends ("stop: ..."). Read-only: the coordinator writes the state file (format in references/rounds.md). Usage:
//   node rounds.mjs <state.json>
// Exit: 0 ok, 1 missing or wrong state file, 2 bad arguments.
import fs from 'node:fs';

const FAILED_EXIT_CODE = 1;
const USAGE_EXIT_CODE = 2;
const UNTIL_CLEAN = 'until-clean';
// Most severe first (references/severity.md).
const SEVERITIES = ['critical', 'high', 'medium', 'low', 'info'];
const STOP_KEYS = ['no_open_from', 'quiet_rounds', 'until', 'usage_reached'];

class UsageError extends Error {}
class StateError extends Error {}

function requireThat(condition, message) {
  if (!condition) throw new StateError(message);
}

const isObject = (value) => value !== null && typeof value === 'object' && !Array.isArray(value);
const isCount = (value) => Number.isInteger(value) && value >= 0;
const isRoundNumber = (value) => Number.isInteger(value) && value >= 1;

function readState(filePath) {
  requireThat(fs.existsSync(filePath), `no such state file: ${filePath}`);
  try {
    return JSON.parse(fs.readFileSync(filePath, 'utf8').replace(/^\uFEFF/, ''));
  } catch {
    throw new StateError(`not valid JSON: ${filePath}`);
  }
}

function checkCounts(counts, label) {
  requireThat(isObject(counts), `${label} must be an object such as {"high": 1}`);
  for (const [severity, count] of Object.entries(counts)) {
    requireThat(SEVERITIES.includes(severity), `${label}: unknown severity "${severity}"`);
    requireThat(isCount(count), `${label}.${severity} must be a whole number`);
  }
}

function checkRound(round, number) {
  requireThat(isObject(round), `round ${number} must be an object`);
  requireThat(typeof round.full === 'boolean', `round ${number}: "full" must be true or false`);
  requireThat(round.full || typeof round.why === 'string', `round ${number} was not full: say it in "why"`);
  requireThat(typeof round.tested === 'string', `round ${number}: "tested" must say what was tested`);
  for (const key of ['found', 'confirmed', 'fixed']) requireThat(isCount(round[key]), `round ${number}: "${key}" must be a whole number`);
  for (const key of ['new', 'open']) checkCounts(round[key], `round ${number}: "${key}"`);
}

function checkStop(stop) {
  requireThat(isObject(stop), '"stop" must be an object');
  for (const key of Object.keys(stop)) requireThat(STOP_KEYS.includes(key), `unknown stop condition "${key}"; allowed: ${STOP_KEYS.join(', ')}`);
  if (stop.no_open_from !== undefined) requireThat(SEVERITIES.includes(stop.no_open_from), `no_open_from must be one of ${SEVERITIES.join(', ')}`);
  if (stop.quiet_rounds !== undefined) requireThat(isRoundNumber(stop.quiet_rounds), 'quiet_rounds must be a whole number from 1 up');
  if (stop.until !== undefined) requireThat(!Number.isNaN(Date.parse(stop.until)), 'until must be a date and time such as 2030-01-31T18:00');
}

function checkState(state) {
  requireThat(isObject(state), 'the state must be a JSON object');
  requireThat(state.rounds === UNTIL_CLEAN || isRoundNumber(state.rounds), `"rounds" must be a whole number from 1 up or "${UNTIL_CLEAN}"`);
  if (state.rounds === UNTIL_CLEAN) {
    requireThat(isRoundNumber(state.limit), `${UNTIL_CLEAN} needs "limit", the most rounds`);
    requireThat(SEVERITIES.includes(state.severity), `"severity" must be one of ${SEVERITIES.join(', ')}`);
  }
  requireThat(typeof state.fixing === 'boolean', '"fixing" must be true (the owner said yes) or false');
  requireThat(Array.isArray(state.done), '"done" must be the list of finished rounds');
  state.done.forEach((round, index) => checkRound(round, index + 1));
  checkStop(state.stop ?? {});
}

// How many of these counts are at or above the severity.
function countFrom(counts, severity) {
  return SEVERITIES.slice(0, SEVERITIES.indexOf(severity) + 1).reduce((sum, name) => sum + (counts[name] ?? 0), 0);
}

// "Clean": the last round was full and found nothing new. With fixing allowed, nothing found earlier may be open either.
function cleanReason(state, lastRound) {
  if (state.rounds !== UNTIL_CLEAN || !lastRound.full || countFrom(lastRound.new, state.severity) > 0) return null;
  const openCount = countFrom(lastRound.open, state.severity);
  if (state.fixing && openCount > 0) return null;
  const openText = openCount > 0 ? ` ${openCount} found earlier still open.` : '';
  return `clean. Round ${state.done.length}, a full round, found nothing new at or above ${state.severity}. `
    + `This does not prove that there are no faults.${openText}`;
}

function quietReason(quietRounds, done) {
  const lastRounds = done.slice(-quietRounds);
  const isQuiet = (round) => round.full && countFrom(round.new, 'info') === 0;
  if (lastRounds.length < quietRounds || !lastRounds.every(isQuiet)) return null;
  return `${quietRounds} full rounds in a row without a new confirmed finding`;
}

function addedStopReason(stop, done) {
  const lastRound = done.at(-1);
  if (stop.no_open_from !== undefined && lastRound.full && countFrom(lastRound.open, stop.no_open_from) === 0) {
    return `nothing at or above ${stop.no_open_from} is open`;
  }
  const quiet = stop.quiet_rounds === undefined ? null : quietReason(stop.quiet_rounds, done);
  if (quiet !== null) return quiet;
  if (stop.until !== undefined && Date.now() >= Date.parse(stop.until)) return `the time limit ${stop.until} is reached`;
  return stop.usage_reached === true ? 'the usage limit is reached' : null;
}

function lastRoundReason(state, lastRound) {
  if (state.rounds !== UNTIL_CLEAN) {
    if (state.done.length < state.rounds) return null;
    return state.rounds === 1 ? 'the 1 round is done' : `all ${state.rounds} rounds are done`;
  }
  if (state.done.length < state.limit) return null;
  return `the limit of ${state.limit} rounds is reached, not clean: the last round found ${countFrom(lastRound.new, state.severity)} new `
    + `at or above ${state.severity}, ${countFrom(lastRound.open, state.severity)} still open`;
}

function verdictLine(state) {
  const lastRound = state.done.at(-1);
  const reason = lastRound
    ? cleanReason(state, lastRound) ?? addedStopReason(state.stop ?? {}, state.done) ?? lastRoundReason(state, lastRound)
    : null;
  if (reason !== null) return `stop: ${reason}`;
  const nextNumber = state.done.length + 1;
  return state.rounds === UNTIL_CLEAN ? `next: round ${nextNumber}, until clean, at most ${state.limit}` : `next: round ${nextNumber} of ${state.rounds}`;
}

function countsText(counts) {
  const parts = SEVERITIES.filter((severity) => counts[severity] > 0).map((severity) => `${counts[severity]} ${severity}`);
  return parts.length > 0 ? parts.join(', ') : '0';
}

// A "|" or a line break in a text would break the table.
const cellText = (text) => text.replace(/\|/g, '/').replace(/\s+/g, ' ').trim();

function tableLines(done) {
  if (done.length === 0) return [];
  const rows = done.map((round, index) => {
    const name = round.full ? `${index + 1}` : `${index + 1} (not full: ${cellText(round.why)})`;
    const cells = [name, cellText(round.tested), round.found, round.confirmed, countsText(round.new), round.fixed, countsText(round.open)];
    return `| ${cells.join(' | ')} |`;
  });
  return ['| Round | Tested | Found | Confirmed | New | Fixed | Open |', '|---|---|---|---|---|---|---|', ...rows, ''];
}

function main() {
  const [stateFile, ...extra] = process.argv.slice(2);
  if (stateFile === undefined || extra.length > 0) throw new UsageError('usage: node rounds.mjs <state.json>');
  const state = readState(stateFile);
  checkState(state);
  process.stdout.write(`${[...tableLines(state.done), verdictLine(state)].join('\n')}\n`);
}

try {
  main();
} catch (error) {
  process.stderr.write(`rounds: ${String(error.message).split('\n')[0]}\n`);
  process.exitCode = error instanceof UsageError ? USAGE_EXIT_CODE : FAILED_EXIT_CODE;
}

// Prints a capacity estimate from the numbers it is given: load, requests in progress, bandwidth, stored data. Each
// line shows its formula, so a reader can check it. It reads and writes no file.
//   node capacity.mjs --requests-per-day 200000 [--peak-factor 5] [--response-ms 120] [--response-kb 30]
//                     [--writes-per-day 20000 --record-kb 2 --retention-days 365]
//   --users-per-day <n> --requests-per-user <n> stand in for --requests-per-day.
const SECONDS_PER_DAY = 86400;
const KILOBYTES_PER_GIGABYTE = 1e6;
const KILOBITS_PER_MEGABIT = 1000;
const BITS_PER_BYTE = 8;
const MILLISECONDS_PER_SECOND = 1000;
const DEFAULT_PEAK_FACTOR = 5;
const SIGNIFICANT_DIGITS = 3;
const USAGE_EXIT_CODE = 2;
const OPTIONS = ['requests-per-day', 'users-per-day', 'requests-per-user', 'peak-factor', 'response-ms', 'response-kb',
  'writes-per-day', 'record-kb', 'retention-days'];
const STORAGE_OPTIONS = ['writes-per-day', 'record-kb', 'retention-days'];
const OPTIONS_THAT_NEED_LOAD = ['peak-factor', 'response-ms', 'response-kb'];

class UsageError extends Error {}

function readOptions(args) {
  const values = {};
  // "--name=value" and "--name value" both work
  const words = args.flatMap(word => (word.startsWith('--') && word.includes('=') ? [word.slice(0, word.indexOf('=')), word.slice(word.indexOf('=') + 1)] : [word]));
  for (let index = 0; index < words.length; index += 2) {
    const name = words[index].replace(/^--/, '');
    if (!words[index].startsWith('--') || !OPTIONS.includes(name)) throw new UsageError(`unknown option ${words[index]}; known: ${OPTIONS.map(option => `--${option}`).join(' ')}`);
    const value = Number(words[index + 1]);
    if (!Number.isFinite(value) || value <= 0) throw new UsageError(`--${name} needs a number above 0`);
    values[name] = value;
  }
  return values;
}

// The options of a group are given together or not at all.
function hasWholeGroup(values, names) {
  const givenCount = names.filter(name => values[name] !== undefined).length;
  if (givenCount !== 0 && givenCount !== names.length) {
    const flags = names.map(name => `--${name}`);
    throw new UsageError(`${flags.slice(0, -1).join(', ')} and ${flags.at(-1)} belong together`);
  }
  return givenCount > 0;
}

function round(value) {
  return Number(value.toPrecision(SIGNIFICANT_DIGITS));
}

function requestsPerDay(values) {
  const hasUsers = hasWholeGroup(values, ['users-per-day', 'requests-per-user']);
  if (values['requests-per-day'] !== undefined) return values['requests-per-day'];
  return hasUsers ? values['users-per-day'] * values['requests-per-user'] : undefined;
}

function loadLines(values, dailyRequests) {
  const average = dailyRequests / SECONDS_PER_DAY;
  const peakFactor = values['peak-factor'] ?? DEFAULT_PEAK_FACTOR;
  const peak = average * peakFactor;
  const assumption = values['peak-factor'] === undefined ? ', assumption: no --peak-factor given' : '';
  const lines = [
    `average load: ${round(average)} requests/s (${dailyRequests} per day / ${SECONDS_PER_DAY} s)`,
    `peak load: ${round(peak)} requests/s (average x ${peakFactor}${assumption})`,
  ];
  const responseMs = values['response-ms'];
  if (responseMs) lines.push(`in progress at the peak: ${round(peak * responseMs / MILLISECONDS_PER_SECOND)} requests (peak x ${responseMs} ms)`);
  const responseKb = values['response-kb'];
  if (responseKb) lines.push(`bandwidth at the peak: ${round(peak * responseKb * BITS_PER_BYTE / KILOBITS_PER_MEGABIT)} Mbit/s (peak x ${responseKb} kB x ${BITS_PER_BYTE})`);
  return lines;
}

function storageLine(values) {
  const [writes, recordKb, days] = STORAGE_OPTIONS.map(name => values[name]);
  const gigabytes = writes * recordKb * days / KILOBYTES_PER_GIGABYTE;
  return `stored after ${days} days: ${round(gigabytes)} GB (${writes} per day x ${recordKb} kB x ${days}, without indexes and copies)`;
}

function estimate(values) {
  const dailyRequests = requestsPerDay(values);
  const hasStorage = hasWholeGroup(values, STORAGE_OPTIONS);
  if (dailyRequests === undefined) {
    const orphan = OPTIONS_THAT_NEED_LOAD.find(name => values[name] !== undefined);
    if (orphan) throw new UsageError(`--${orphan} needs the daily load (--requests-per-day, or --users-per-day with --requests-per-user)`);
    if (!hasStorage) throw new UsageError('nothing to calculate: give --requests-per-day, or --writes-per-day with --record-kb and --retention-days');
  }
  const lines = dailyRequests === undefined ? [] : loadLines(values, dailyRequests);
  return hasStorage ? [...lines, storageLine(values)] : lines;
}

try {
  console.log(estimate(readOptions(process.argv.slice(2))).join('\n'));
} catch (error) {
  if (!(error instanceof UsageError)) throw error;
  console.error(`capacity: ${error.message}`);
  process.exitCode = USAGE_EXIT_CODE;
}

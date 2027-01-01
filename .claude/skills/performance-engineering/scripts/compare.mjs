// Compares two sets of measured runs and says per metric: better, worse or no clear difference. It only reads files.
//   node compare.mjs <old.json> <new.json> [--higher <metric>]... [--max-worse <percent>]
// A file is a hyperfine --export-json file, or { "<metric>": [numbers of the single runs] }. Lower is better unless
// --higher names the metric. Exit code 0 = nothing worse, 1 = a metric is worse, 2 = wrong input.
import fs from 'node:fs';
import path from 'node:path';

const MINIMUM_RUNS = 10;
const SIGNIFICANT_DIGITS = 4;
const PERCENT = 100;
const WORSE_EXIT_CODE = 1;
const USAGE_EXIT_CODE = 2;
const VALUE_OPTIONS = ['--higher', '--max-worse'];

class UsageError extends Error {}

function readArguments(args) {
  const files = [];
  const higher = new Set();
  let maxWorse = Infinity;
  for (let index = 0; index < args.length; index += 1) {
    const word = args[index];
    if (!word.startsWith('--')) { files.push(word); continue; }
    if (!VALUE_OPTIONS.includes(word)) throw new UsageError(`unknown option ${word}; known: ${VALUE_OPTIONS.join(' ')}`);
    index += 1;
    if (word === '--higher') { higher.add(args[index]); continue; }
    maxWorse = Number.parseFloat(args[index]);
    if (!(maxWorse >= 0)) throw new UsageError('--max-worse needs a number of percent, for example 10');
  }
  if (files.length !== 2) throw new UsageError('give two files: compare.mjs <old.json> <new.json>');
  return { files, higher, maxWorse };
}

function readJson(file) {
  let text;
  try {
    text = fs.readFileSync(file, 'utf8');
  } catch (error) {
    throw new UsageError(`${path.basename(file)}: cannot be read (${error.code})`);
  }
  try {
    return JSON.parse(text);
  } catch {
    throw new UsageError(`${path.basename(file)}: not JSON`);
  }
}

// metric name -> its runs
function readMetrics(file) {
  const content = readJson(file);
  const entries = Array.isArray(content?.results) ? content.results.map(result => [result.command, result.times]) : Object.entries(content ?? {});
  for (const [name, runs] of entries) {
    const isValid = Array.isArray(runs) && runs.length > 0 && runs.every(Number.isFinite);
    if (!isValid) throw new UsageError(`${path.basename(file)}: "${name}" needs a list of numbers, one per run`);
  }
  return new Map(entries);
}

function summarize(runs) {
  const sorted = [...runs].sort((left, right) => left - right);
  const middle = Math.floor(sorted.length / 2);
  const median = sorted.length % 2 === 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
  return { median, min: sorted[0], max: sorted.at(-1), count: sorted.length };
}

function judge(before, after, isHigherBetter, maxWorse) {
  const isBelow = after.max < before.min;
  const isAbove = after.min > before.max;
  if (isHigherBetter ? isAbove : isBelow) return 'better';
  if (isHigherBetter ? isBelow : isAbove) return 'worse';
  const growth = changeInPercent(before, after);
  const loss = isHigherBetter ? -growth : growth;
  return loss > maxWorse ? 'worse' : 'no clear difference';
}

function changeInPercent(before, after) {
  return before.median === 0 ? 0 : (after.median - before.median) / Math.abs(before.median) * PERCENT;
}

function round(value) {
  return Number(value.toPrecision(SIGNIFICANT_DIGITS));
}

function describe(name, verdict, before, after) {
  const change = round(changeInPercent(before, after));
  const runCount = Math.min(before.count, after.count);
  const warning = runCount < MINIMUM_RUNS ? `, only ${runCount} runs: ${MINIMUM_RUNS} or more needed` : '';
  return `${name}: ${verdict}, median ${round(before.median)} -> ${round(after.median)} (${change > 0 ? '+' : ''}${change} %), `
    + `range ${round(before.min)}..${round(before.max)} -> ${round(after.min)}..${round(after.max)}${warning}`;
}

function compare({ files, higher, maxWorse }) {
  const [oldMetrics, newMetrics] = files.map(readMetrics);
  // one command each: the same measurement, although its path or version is written differently
  const isSinglePair = oldMetrics.size === 1 && newMetrics.size === 1;
  const oldRunsOf = name => (isSinglePair ? [...oldMetrics.values()][0] : oldMetrics.get(name));
  const sharedNames = [...newMetrics.keys()].filter(oldRunsOf);
  if (sharedNames.length === 0) throw new UsageError('no metric is in both files');
  const unknown = [...higher].find(name => !newMetrics.has(name));
  if (unknown !== undefined) throw new UsageError(`--higher ${unknown}: no such metric in the new file`);

  const lines = [];
  let hasWorse = false;
  for (const name of sharedNames) {
    const [before, after] = [summarize(oldRunsOf(name)), summarize(newMetrics.get(name))];
    const verdict = judge(before, after, higher.has(name), maxWorse);
    hasWorse ||= verdict === 'worse';
    lines.push(describe(name, verdict, before, after));
  }
  if (!isSinglePair) {
    for (const name of oldMetrics.keys()) if (!newMetrics.has(name)) lines.push(`${name}: only in the old file`);
    for (const name of newMetrics.keys()) if (!oldMetrics.has(name)) lines.push(`${name}: only in the new file`);
  }
  return { lines, hasWorse };
}

try {
  const { lines, hasWorse } = compare(readArguments(process.argv.slice(2)));
  console.log(lines.join('\n'));
  if (hasWorse) process.exitCode = WORSE_EXIT_CODE;
} catch (error) {
  if (!(error instanceof UsageError)) throw error;
  console.error(`compare: ${error.message}`);
  process.exitCode = USAGE_EXIT_CODE;
}

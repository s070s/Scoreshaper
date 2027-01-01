#!/usr/bin/env node
// How far a project is: tasks done of all, working time (total, today, this session), what this session finished, and
// what remains with the time it needs. Every figure is measured or called unknown. Read-only; Node 24, no dependencies.
//
//   node progress.mjs [--repo <folder>] [--tasks <folder>] [--ledger <file>] [--folder <folder>]...
//                     [--session <id>] [--session-start <time>] [--idle <minutes>] [--ratio <number>] [--json]
//
//   --repo           the project (default: the current folder)
//   --tasks          a tasks folder outside .agents/project/tasks, such as a handoffs folder's
//   --ledger         the ledger of skill program-ledger, read with its plan when there are no task files
//   --folder         one more folder whose sessions count for this project (sessions are found by their start folder)
//   --session        this session's id (default: the client's own variable)
//   --session-start  when this session began, for a client whose records are not known
//   --idle           the gap in minutes from which time counts as idle
//   --ratio          past actual time divided by estimated time (skill estimate-deadline), applied to the time left
//   --now            the time to report for (for tests)
import fs from 'node:fs';
import path from 'node:path';
import { parseArgs } from 'node:util';
import { findTaskFolder, gitFolders, readCommits, readLedger, readTaskFolder } from './task-sources.mjs';
import { lengthBetween, mergeSpans, readRuns, readSessions, spansOf, startOfNewest } from './work-time.mjs';

const SESSION_VARIABLE = 'CLAUDE_CODE_SESSION_ID';
const MINUTE_MS = 60 * 1000;
const IDLE_LIMIT_MINUTES = 15;
const EXIT_USAGE = 2;
// the newest part of the working time, whose pace is compared with that of all: a part of the time, not a number of
// tasks, because many tasks marked at one moment took no time between them
const RECENT_SHARE = 0.25;
const LOW_BELOW_TASKS = 5;
const MEDIUM_BELOW_TASKS = 20;
const MAX_STEADY_SPREAD = 1.5;
const MAX_LISTED = 10;
const HASH_LENGTH = 7;
const OPTIONS = {
  repo: { type: 'string' }, tasks: { type: 'string' }, ledger: { type: 'string' }, folder: { type: 'string', multiple: true },
  session: { type: 'string' }, 'session-start': { type: 'string' }, idle: { type: 'string' }, ratio: { type: 'string' },
  now: { type: 'string' }, json: { type: 'boolean' },
};

class UsageError extends Error {}

// ---------- options ----------

function numberOption(name, value, fallback) {
  if (value === undefined) return fallback;
  const number = Number(value);
  if (!(number > 0)) throw new UsageError(`--${name} needs a number above 0, not "${value}"`);
  return number;
}

function timeOption(name, value, fallback) {
  if (value === undefined) return fallback;
  const time = Date.parse(value);
  if (Number.isNaN(time)) throw new UsageError(`--${name} needs a time such as 2026-01-31T09:30, not "${value}"`);
  return time;
}

function pathOption(name, value) {
  if (value === undefined) return null;
  const fullPath = path.resolve(value);
  if (!fs.existsSync(fullPath)) throw new UsageError(`--${name} ${fullPath} does not exist`);
  return fullPath;
}

function readOptions(args) {
  let values;
  try {
    values = parseArgs({ args, options: OPTIONS }).values;
  } catch (error) {
    throw new UsageError(error.message.split('\n')[0]);
  }
  return {
    repo: pathOption('repo', values.repo) ?? process.cwd(),
    taskFolder: pathOption('tasks', values.tasks),
    ledger: pathOption('ledger', values.ledger),
    extraFolders: (values.folder ?? []).map(folder => path.resolve(folder)),
    session: values.session ?? process.env[SESSION_VARIABLE] ?? null,
    sessionStart: timeOption('session-start', values['session-start'], null),
    idleMs: numberOption('idle', values.idle, IDLE_LIMIT_MINUTES) * MINUTE_MS,
    ratio: numberOption('ratio', values.ratio, null),
    now: timeOption('now', values.now, Date.now()),
    json: Boolean(values.json),
  };
}

// ---------- tasks ----------

// { source, tasks, unreadable } from the task files, else the ledger; null when the project has neither.
function loadTasks(options, checkouts) {
  const folder = options.taskFolder ?? findTaskFolder(checkouts.length > 0 ? checkouts : [options.repo]);
  if (folder) {
    const { tasks, unreadable } = readTaskFolder(folder);
    if (tasks.length > 0) return { source: folder, tasks, unreadable };
  }
  const items = options.ledger && readLedger(options.ledger);
  return items ? { source: options.ledger, tasks: items, unreadable: 0 } : null;
}

function percentOf(part, whole) {
  return whole === 0 ? 0 : Math.round((100 * part) / whole);
}

// Done and total per group, "other" last; empty when no task names a group.
function groupCounts(counted) {
  const groups = new Map();
  for (const task of counted) {
    const name = task.group ?? 'other';
    const group = groups.get(name) ?? { name, done: 0, total: 0 };
    group.total += 1;
    if (task.status === 'done') group.done += 1;
    groups.set(name, group);
  }
  if (groups.size < 2) return [];
  const rank = group => (group.name === 'other' ? 1 : 0);
  return [...groups.values()].sort((left, right) => rank(left) - rank(right) || left.name.localeCompare(right.name));
}

// Open tasks that look finished: every criterion passed, or a commit names the task. Someone still has to check them.
function unmarkedTasks(openTasks, commits) {
  const commitByWord = new Map();
  for (const commit of commits) {
    for (const word of `${commit.subject}\n${commit.body}`.match(/[A-Za-z0-9](?:[\w.-]*\w)?/g) ?? []) {
      if (!commitByWord.has(word)) commitByWord.set(word, commit);
    }
  }
  return openTasks.flatMap(task => {
    if (task.allPassed) return [{ id: task.id, reason: 'all its criteria passed' }];
    const commit = commitByWord.get(task.id);
    return commit ? [{ id: task.id, reason: `commit ${commit.hash} names it` }] : [];
  });
}

function progressOf(loaded, commits) {
  const counted = loaded.tasks.filter(task => task.status !== 'dropped');
  const done = counted.filter(task => task.status === 'done').length;
  return {
    source: loaded.source,
    done,
    total: counted.length,
    percent: percentOf(done, counted.length),
    dropped: loaded.tasks.length - counted.length,
    unreadable: loaded.unreadable,
    groups: groupCounts(counted),
    unmarked: unmarkedTasks(counted.filter(task => task.status !== 'done'), commits),
  };
}

// The task with the time of its commit where its file holds no time of its own.
function withCommitTime(task, timeByHash) {
  if (task.doneAt !== null || !task.doneCommit) return task;
  return { ...task, doneAt: timeByHash.get(task.doneCommit.slice(0, HASH_LENGTH)) ?? null };
}

// ---------- working time ----------

function startOfDay(time) {
  const date = new Date(time);
  return new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();
}

function dateText(time) {
  const date = new Date(time);
  const twoDigits = number => String(number).padStart(2, '0');
  return `${date.getFullYear()}-${twoDigits(date.getMonth() + 1)}-${twoDigits(date.getDate())}`;
}

// A session's spans with the measured runs that only it can have started: no other session was open at that time.
function addRuns(sessions, runs) {
  for (const run of runs) {
    const [start, end] = run.span;
    const owners = sessions.filter(session => session.first <= end && session.last >= start);
    if (owners.length === 1) owners[0].spans.push(run.span);
  }
}

function loadSessions(records, runs, idleMs) {
  const sessions = records.sessions.map(({ id, stamps }) => {
    const spans = spansOf(stamps, idleMs);
    return { id, spans, first: spans[0][0], last: spans.at(-1)[1] };
  });
  addRuns(sessions, runs);
  return sessions;
}

function unknownReason(records) {
  return records.known ? 'no session records for this project folder' : 'this skill does not know where this client keeps its session records';
}

// Working and wall-clock time in milliseconds, null where it is unknown.
function timesOf(sessions, runs, records, current, options) {
  const spans = mergeSpans([...sessions.flatMap(session => session.spans), ...runs.map(run => run.span)]);
  const openSpans = mergeSpans(sessions.map(session => [session.first, session.last]));
  const today = startOfDay(options.now);
  const isKnown = sessions.length > 0;
  const between = (list, from) => (isKnown ? lengthBetween(list, from, options.now) : null);
  return {
    total: between(spans, 0),
    today: between(spans, today),
    session: current ? lengthBetween(current.spans, 0, options.now) : null,
    wall: { total: between(openSpans, 0), today: between(openSpans, today), session: current ? current.last - current.first : null },
    since: isKnown ? openSpans[0][0] : null,
    sessions: sessions.length,
    unreadable: records.unreadable,
    reason: isKnown ? null : unknownReason(records),
    spans,
  };
}

// ---------- this session ----------

function sessionResults(start, tasks, commits, now) {
  if (start === null) return null;
  const done = tasks.filter(task => task.status === 'done');
  const isInSession = time => time !== null && time >= start && time <= now;
  const withoutTime = done.filter(task => task.doneAt === null && task.doneDate);
  const startDate = dateText(start);
  return {
    start,
    tasks: done.filter(task => isInSession(task.doneAt) || (withoutTime.includes(task) && task.doneDate > startDate))
      .map(({ id, title }) => ({ id, title })),
    sameDay: withoutTime.filter(task => task.doneDate === startDate).map(task => task.id),
    commits: commits.filter(commit => commit.own && !commit.isMerge && isInSession(commit.time)).map(({ hash, subject }) => ({ hash, subject })),
  };
}

// ---------- what remains ----------

function surenessOf(count, low, high) {
  if (count < LOW_BELOW_TASKS) return 'low';
  if (count < MEDIUM_BELOW_TASKS || high > low * MAX_STEADY_SPREAD) return 'medium';
  return 'good';
}

// The working time per finished task, over all of it and over its newest part: { count, all, recent }. Only tasks
// finished after the records begin can be measured.
function paceOf(tasks, times) {
  if (times.since === null) return null;
  const doneTimes = tasks.filter(task => task.status === 'done' && task.doneAt >= times.since).map(task => task.doneAt).sort((left, right) => left - right);
  if (doneTimes.length === 0) return null;
  const last = doneTimes.at(-1);
  const worked = lengthBetween(times.spans, times.since, last);
  if (worked === 0) return null;
  const measured = times.spans.filter(([start]) => start < last).map(([start, end]) => [start, Math.min(end, last)]);
  const recentStart = startOfNewest(measured, RECENT_SHARE);
  const recentCount = doneTimes.filter(time => time > recentStart).length;
  return { count: doneTimes.length, all: worked / doneTimes.length, recent: worked * RECENT_SHARE / recentCount };
}

function remainingOf(tasks, times, ratio) {
  const count = status => tasks.filter(task => task.status === status).length;
  const [workable, owner, blocked] = [count('open'), count('owner'), count('blocked')];
  const remaining = { tasks: workable + owner + blocked, workable, owner, blocked, low: null, high: null, measuredTasks: 0, perTask: null, recentPerTask: null, ratio, sureness: null };
  const pace = paceOf(tasks, times);
  if (!pace) return remaining;
  const estimates = [pace.all, pace.recent].map(perTask => perTask * workable * (ratio ?? 1));
  const [low, high] = [Math.min(...estimates), Math.max(...estimates)];
  return { ...remaining, low, high, measuredTasks: pace.count, perTask: pace.all, recentPerTask: pace.recent, sureness: surenessOf(pace.count, low, high) };
}

function medianOf(numbers) {
  const sorted = numbers.toSorted((left, right) => left - right);
  return sorted[Math.floor(sorted.length / 2)];
}

// The measured runs per program, the most frequent first.
function runSummary(runs) {
  const programs = Map.groupBy(runs, run => run.program);
  return [...programs].map(([program, list]) => ({ program, runs: list.length, medianMs: medianOf(list.map(run => run.seconds)) * 1000 }))
    .sort((left, right) => right.runs - left.runs);
}

// ---------- the report ----------

function buildReport(options) {
  const checkouts = gitFolders(options.repo);
  const commits = readCommits(options.repo);
  const loaded = loadTasks(options, checkouts);
  const runs = readRuns(checkouts);
  const records = readSessions([...(checkouts.length > 0 ? checkouts : [options.repo]), ...options.extraFolders]);
  const sessions = loadSessions(records, runs, options.idleMs);
  const current = sessions.find(session => session.id === options.session) ?? null;
  const { spans, ...time } = timesOf(sessions, runs, records, current, options);
  const timeByHash = new Map(commits.map(commit => [commit.hash, commit.time]));
  const tasks = (loaded?.tasks ?? []).map(task => withCommitTime(task, timeByHash));
  return {
    now: options.now,
    idleMinutes: options.idleMs / MINUTE_MS,
    progress: loaded && progressOf(loaded, commits),
    time,
    session: sessionResults(options.sessionStart ?? current?.first ?? null, tasks, commits, options.now),
    remaining: loaded && remainingOf(tasks, { ...time, spans }, options.ratio),
    runs: runSummary(runs),
    firstCommit: commits.at(-1)?.time ?? null,
  };
}

function durationText(milliseconds) {
  if (milliseconds === null) return 'unknown';
  const minutes = Math.round(milliseconds / MINUTE_MS);
  if (minutes < 60) return `${minutes}m`;
  return `${Math.floor(minutes / 60)}h ${String(minutes % 60).padStart(2, '0')}m`;
}

function clockText(time) {
  const date = new Date(time);
  return `${dateText(time)} ${String(date.getHours()).padStart(2, '0')}:${String(date.getMinutes()).padStart(2, '0')}`;
}

function listText(items) {
  const rest = items.length - MAX_LISTED;
  return [...items.slice(0, MAX_LISTED), ...(rest > 0 ? [`and ${rest} more`] : [])];
}

function progressLines(progress) {
  if (!progress) return ['progress unknown: no task files and no ledger with a plan (--tasks <folder> or --ledger <file> names one)'];
  const lines = [`progress ${progress.done} of ${progress.total} tasks (${progress.percent}%), from ${progress.source}`];
  if (progress.groups.length > 0) lines.push(`  groups: ${progress.groups.map(group => `${group.name} ${group.done}/${group.total}`).join(', ')}`);
  if (progress.dropped > 0) lines.push(`  not counted: ${progress.dropped} dropped`);
  if (progress.unreadable > 0) lines.push(`  not read: ${progress.unreadable} damaged task files`);
  if (progress.unmarked.length > 0) lines.push(`  maybe finished, not marked: ${listText(progress.unmarked.map(item => `${item.id} (${item.reason})`)).join(', ')}`);
  return lines;
}

function timeLines(time, idleMinutes) {
  const triple = values => `total ${durationText(values.total)} | today ${durationText(values.today)} | this session ${durationText(values.session)}`;
  const lines = [`working time (gaps over ${idleMinutes} min left out, parallel sessions counted once)`];
  lines.push(`  ${triple(time)}${time.reason ? ` (${time.reason})` : ''}`);
  if (!time.reason) lines.push(`  wall clock: ${triple(time.wall)}`);
  if (!time.reason && time.session === null) lines.push('  this session: no record with its id (--session <id> names it)');
  return lines;
}

function sessionLines(session) {
  if (!session) return ['done in this session: unknown, its start is not known (--session-start <time> gives it)'];
  const lines = [`done in this session (since ${clockText(session.start)}): ${session.tasks.length} tasks, ${session.commits.length} commits`];
  lines.push(...listText(session.tasks.map(task => `${task.id} ${task.title}`)).map(text => `  ${text}`));
  if (session.sameDay.length > 0) lines.push(`  done that day, hour not recorded: ${listText(session.sameDay).join(', ')}`);
  lines.push(...listText(session.commits.map(commit => `${commit.hash} ${commit.subject}`)).map(text => `  commit ${text}`));
  return lines;
}

function estimateLine(remaining) {
  if (remaining.workable === 0) return '  time left: nothing to work on that is not waiting';
  if (remaining.high === null) return '  time left unknown: no finished task has both a time and session records';
  const range = durationText(remaining.low) === durationText(remaining.high) ? '' : ` (${durationText(remaining.low)} to ${durationText(remaining.high)})`;
  const ratio = remaining.ratio ? `past actual/estimate ratio ${remaining.ratio}` : 'no past estimate/actual ratio given';
  const middle = (remaining.low + remaining.high) / 2;
  return `  time left about ${durationText(middle)}${range} of working time, sureness ${remaining.sureness}: ${remaining.measuredTasks} finished tasks took `
    + `${durationText(remaining.perTask)} each, in the newest quarter of that time ${durationText(remaining.recentPerTask)}; ${ratio}`;
}

function remainingLines(remaining, runs) {
  if (!remaining) return ['what remains: unknown'];
  const lines = [`remaining ${remaining.tasks} tasks: ${remaining.workable} to work on, ${remaining.owner} wait for the owner, ${remaining.blocked} blocked`];
  lines.push(estimateLine(remaining));
  if (remaining.high !== null && remaining.owner + remaining.blocked > 0) lines.push('  not in that time: tasks that wait or are blocked');
  if (runs.length > 0) lines.push(`  measured runs: ${runs.slice(0, 3).map(run => `${run.program} ${run.runs}x, median ${durationText(run.medianMs)}`).join('; ')}`);
  return lines;
}

function coverageLine({ time, firstCommit }) {
  const parts = ['other PCs, other clients, deleted sessions, sessions started outside the project folder'];
  if (time.since !== null) {
    parts.push(`anything before ${dateText(time.since)}${firstCommit !== null && firstCommit < time.since ? ` (the first commit is of ${dateText(firstCommit)})` : ''}`);
  }
  if (time.unreadable > 0) parts.push(`${time.unreadable} unreadable records`);
  return `times cover ${time.sessions} sessions of this client on this PC; not covered: ${parts.join('; ')}`;
}

function reportText(report) {
  return [
    ...progressLines(report.progress),
    ...timeLines(report.time, report.idleMinutes),
    ...sessionLines(report.session),
    ...remainingLines(report.remaining, report.runs),
    coverageLine(report),
  ].join('\n');
}

function main() {
  try {
    const options = readOptions(process.argv.slice(2));
    const report = buildReport(options);
    console.log(options.json ? JSON.stringify(report) : reportText(report));
  } catch (error) {
    console.error(`progress: ${error.message.split('\n')[0]}`);
    process.exitCode = error instanceof UsageError ? EXIT_USAGE : 1;
  }
}

main();

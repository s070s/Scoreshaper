'use strict';
// Running a guard script and reading its answer, shared by the client adapters that wait for their guards (Codex,
// Copilot); each adapter words its own refusals and asks. Node built-ins only, so a broken client.json cannot stop an
// adapter from loading it; no hook runs this file itself.
const { spawnSync } = require('child_process');
const fs = require('fs');
const path = require('path');

const EXIT_BLOCK = 2;
const KILL_MARGIN_MS = 1000;
const DEFAULT_BUDGET_MS = 10000;
const OUT_OF_TIME = 'the hook event\'s time ran out';
const CONFIRMATION_SUFFIX = / \(skipped in Bypass permissions mode\)$/;

const isText = value => typeof value === 'string' && value !== '';

// runGuard(scriptName, args, payload, cwd) for one adapter: runs the script next to this file and waits for it, at most
// its budget and never past the event's deadline: { status, stdout, stderr, error }. A script that cannot start,
// outlasts its time or is not run because the event's time ran out counts as status -1 with the reason in `error`.
function guardRunner({ configDir, configDirEnv, budgets, timeLeftMs, log }) {
  return (scriptName, args, payload, cwd) => {
    const key = [scriptName, ...args].join(' ');
    const timeLeft = timeLeftMs();
    if (timeLeft <= 0) {
      log(`${key}: not run, ${OUT_OF_TIME}`);
      return { status: -1, stdout: '', stderr: '', error: OUT_OF_TIME };
    }
    // the hook ends its own children before this moment (proc.js), so a kill at it leaves none running
    const timeoutMs = Math.min(((budgets && budgets[key]) || DEFAULT_BUDGET_MS) + KILL_MARGIN_MS, timeLeft);
    const result = spawnSync(process.execPath, [path.join(__dirname, scriptName), ...args], {
      input: JSON.stringify(payload),
      encoding: 'utf8',
      cwd: cwd && fs.existsSync(cwd) ? cwd : undefined,
      env: { ...process.env, [configDirEnv]: configDir, AGENT_HOOK_DEADLINE_MS: String(Date.now() + timeoutMs) },
      timeout: timeoutMs,
      windowsHide: true,
    });
    if (result.error) log(`${key}: ${result.error.message}`);
    return {
      status: result.status === null ? -1 : result.status,
      stdout: result.stdout || '',
      stderr: result.stderr || '',
      error: result.error ? result.error.message : '',
    };
  };
}

// The hookSpecificOutput a guard that exited 0 printed, or null.
function hookDecision(result) {
  if (result.status !== 0 || result.stdout.trim() === '') return null;
  try {
    const output = JSON.parse(result.stdout).hookSpecificOutput;
    return output && typeof output === 'object' ? output : null;
  } catch {
    return null;
  }
}

// The context a guard's answer adds, or ''.
function contextOf(result) {
  const decision = hookDecision(result);
  return decision && isText(decision.additionalContext) ? decision.additionalContext : '';
}

// What a guard answered: { kind: 'allow' }, { kind: 'deny' | 'ask', reason } (exit 2 with its stderr, or a decision), or
// { kind: 'failed', detail, ranOutOfTime } for any status other than 0 and 2 (missing, crashed, killed, out of time).
function guardAnswer(result) {
  if (result.status !== 0 && result.status !== EXIT_BLOCK) {
    const firstStderrLine = String(result.stderr || '').split(/\r?\n/).map(line => line.trim()).find(Boolean);
    const error = result.error || '';
    // a guard that ran out of time is no broken install: the call can be tried again
    const ranOutOfTime = error === OUT_OF_TIME || /ETIMEDOUT$/.test(error);
    return { kind: 'failed', detail: firstStderrLine || error, ranOutOfTime };
  }
  if (result.status === EXIT_BLOCK) return { kind: 'deny', reason: String(result.stderr || '').trim() || 'refused by a guard script' };
  const decision = hookDecision(result);
  if (decision && decision.permissionDecision === 'deny') return { kind: 'deny', reason: decision.permissionDecisionReason || 'refused by a guard script' };
  if (decision && decision.permissionDecision === 'ask') {
    const reason = String(decision.permissionDecisionReason || 'this command needs the user\'s confirmation').replace(CONFIRMATION_SUFFIX, '');
    return { kind: 'ask', reason };
  }
  return { kind: 'allow' };
}

module.exports = { contextOf, guardAnswer, guardRunner };

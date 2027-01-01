---
name: test-suite
description: "Write all kinds of tests for a project, feature or spec: unit, integration, smoke, UAT. Not for test-first (tdd)."
---

# Test suite

Read the code or the specification, decide what is tested on which level, write those tests and prove that each one can fail.

The `workflow:` line stays in force. `tests=off`: the user's request for tests counts, but say it. How runs are scoped: the tests rule.

## 1. Read
1. The specification: `.agents/project/REQUIREMENTS.md`, SPEC.md, the text the user gave. Without one: the code, its README and its public interface.
2. The test set-up: runner, folders, names, helpers, and how one file is run. Look at two existing tests.
3. **A specification but no code yet** → make the plan (step 2). The user wants the feature too: hand the plan to skill tdd, one behaviour at a time, and stop here. The user wants only the tests: write them against the interface the specification names, and report them as red because the code is missing.

Something the tests depend on is unclear → ask, as `clarify` allows. Never write a guess into a test.

## 2. Plan
Fill in `assets/test-plan-template.md`. Save it as `.agents/project/TEST-PLAN.md` when that folder exists, else in the client's temp folder.

1. List the behaviours: the normal case, errors, limits and edge cases of each requirement. One row each.
2. Mark the risky ones: money, lost data, access rights, things that cannot be undone, code that broke before. They get their tests first.
3. Pick the level with `references/levels.md`: **the lowest level that can show the behaviour**. A rule in one function is a unit test, also when a screen shows it.
4. Leave out what the project does not need. A small library has no smoke or live tests. Say so in one line.
5. Behaviours that existing tests already show get a row with that test. Do not write it again.

Check: every requirement has a row, and each row could fail for a reason a user would notice.

`plan=full`: show the plan and wait for the answer. Otherwise go on.

## 3. Needs a yes
Ask once, in one message, before writing:
- No test set-up for this code, or a new test dependency (a runner, a browser, a mock library).
- A **live** test that does more than read. Name the target, the test data and how it is removed again.
- Test accounts on a server.

No yes → those rows get `not tested: <why>`. The rest goes on.

## 4. Write and run, level by level
Start with unit, then upward. For each row:
1. Write the test in the project's own set-up, style and folder. Tech rules: skill tech-guides (its testing guide).
2. Assert the exact result the requirement names, not what the code gives now.
3. Run it alone. It passes → step 4. It fails → step 5.
4. **See it fail.** Plant one fault in the code that the test must notice (turn a comparison round, drop a call), run the test, note the message, and take the fault out again. Check with `git diff` that the code is as before. Commit no planted fault.
   - No code may change (live, UAT)? Give the test a wrong expected value once instead.
   - It stays green with the fault? It checks nothing: make it stricter.
5. **A test that finds a fault is not bent to the code.** Read the requirement again. The code is wrong → fix it (skill debug-protocol); only when the request forbids code changes, report it with its `path:line` and leave the test red with result `fail`. Never skip it, never loosen it.
6. Write "Seen failing" and "Result" into the plan.

A test that is green once and red once: skill flake-triage, never a rerun until it is green.

Acceptance tests (a row of level uat, a manual script) -> read `references/uat.md` first.

## 5. Check and report
1. Run all new tests together once, then what `test_end` says.
2. `node "$HOME/.claude/tailor-agents/skills/test-suite/scripts/plan-check.mjs" "<plan>" --root "<project folder>" [--requirements "<REQUIREMENTS.md>"]`
   It names requirements without a row, tests that do not exist, tests never seen to fail, and red ones.
3. Report: requirement → tests → result; then what is not tested and why; then the faults found, fixed or open.
4. Commit as `commit` says. Docs: how to run a new kind of test goes into the README.

## Not for
- Test-first work on one change: skill tdd.
- Measuring how much is covered, mutation testing: skill test-coverage.
- Only running tests, or saying whether they pass: the tests rule, skill gate-and-ci-verdict.

## Gotchas
- A mock of the very thing under test: the test passes with the code gone.
- Test data that hides the fault: 2 × 3 + 5 × 1 and 2 + 3 + 5 + 1 are both 11. The planted fault shows it.

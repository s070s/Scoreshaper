---
name: gate-and-ci-verdict
description: Use before saying tests, build or CI pass, before merge/push, on red or suspiciously fast CI or a hanging run. Not for flakes (flake-triage).
---

# Gate and CI verdict

**A run is green only when it exited 0 AND logged no error marker AND finished inside its timeout AND actually ran the tests it was meant to run.** Exit code alone lies in both directions.

REQUIRED BACKGROUND: `finish-checklist` (evidence before claims). This skill says what counts as evidence for test and CI runs. With `gated-ship`, follow its flow and judge each step by this rule.

**Adapter:** `adapters/<project>.md` holds the test commands, error markers, debug mode, CI repo and summary line; other skills (worktree-item-pipeline, flake-triage) read their test facts from it. Without one, discover: the runner (package.json scripts, Makefile, CI yaml), how it reports failures, which strings mean "error" even at exit 0. A `.claude/project-profile.md` found by walking up from the working directory (also used by parallel-helpers / gated-ship; it may sit above the repo), when present, is a second source: read it before asking.

## The verdict rule

The commands here (`timeout`, `sed`, `${PIPESTATUS[0]}`, `verdict.sh`) are Git Bash; from PowerShell run them through Git Bash (`heavy.mjs` without `--pwsh` does).

1. Run bounded and non-interactive: `timeout --kill-after=10 <limit> <cmd> < /dev/null > <log> 2>&1` (without `< /dev/null` a debugger prompt waits forever).
2. Strip ANSI colour codes and Windows CR before grepping (`sed 's/\x1b\[[0-9;]*m//g; s/\r$//'`).
3. FAIL if any: exit code non-zero (124/137 = hung and killed: almost always an error inside an async path, not slowness), an error marker from the adapter, a "nothing matched / 0 tests ran" condition, fewer tests than expected.
4. Never judge by one pass string: runners print several formats.
5. Debug/strict modes (adapter, e.g. Godot `-d`, `NODE_OPTIONS=--trace-warnings`, `-Werror`) belong in the local gate, under timeout; they turn errors into hangs, so CI stays on the plain mode.

`scripts/verdict.sh` implements 1-3, but it knows the expected number of tests only from you: `-p '(^|[^0-9])412 passed'` (your runner's summary line with that number) fails a run without that line. `bash "$HOME/.claude/tailor-agents/skills/gate-and-ci-verdict/scripts/verdict.sh" -t 300 -e '^SCRIPT ERROR|debug>' -- <cmd...>` prints `VERDICT PASS|FAIL (<reason>) log=<path>` and exits 0/1 (log in `<temp>/logs` unless `-l <file>`). A run reporting 0 tests fails, even with exit 0, unless `-z` allows it or another line reports a positive pass count. Through the PC's job gate: `node <config dir>/scripts/heavy.mjs --cache -- bash "<skills dir>/gate-and-ci-verdict/scripts/verdict.sh" -t <seconds> -- <cmd...>`; `-t` must exceed the measured duration of `<cmd>`; on exit 124 read the log for an error first, then check whether the limit was too short.

### Shell traps that fake an exit code

| Trap | Effect | Use instead |
|---|---|---|
| `cmd \| tail; echo $?` | status of `tail` | `${PIPESTATUS[0]}` read immediately, or log to a file |
| `echo ...; echo exit=${PIPESTATUS[0]}` | an intervening command reset it | capture `rc=$?` on the next line |
| script ending `grep -c FAIL log` or `[ -n "$x" ] && echo` | exits 1 when nothing failed | end with an explicit `exit $rc` |
| CI step `shell: bash` | runs as `bash -e -o pipefail`: a loop stops at the first failing test | put loops in a script with its own `set -uo pipefail` and no `-e` |
| selector or glob matching nothing | "0 failed" = green | treat an empty selection as an error |

## Gate ladder, reading CI, writing runners and CI, common mistakes

Item, merge, phase and CI levels, how to read a CI run, runner and workflow rules and the mistakes table: `reference.md`. The CI level runs only with `ci=github-actions` (Settings in CLAUDE.md); with `ci=off` report "CI: off by setting". Find the CI run for the pushed SHA, never the newest row: `node "$HOME/.claude/tailor-agents/skills/gated-ship/scripts/ci-check.mjs" --repo <owner/name> --sha <sha> --branch <pushed branch> --timeout <minutes above the longest job>`. Judge by the log's summary line, the FAIL list and the job duration, not the badge. Never write "CI green" without a run id you read; no `gh` or token → "CI unchecked".

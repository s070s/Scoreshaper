---
name: workflow
description: "Show or set workflow leniency: models, questions, plan, tests, review, commit, push. /workflow"
---

# Workflow

Thirty-three settings decide how much ceremony the agent adds to a task and which models do it. They live in two JSON files: the user file `~/.claude/workflow.json` and the project file `<project root>/.agents/project/workflow.json`. Effective value = default, overridden by the user file, overridden by the project file.

The `workflow:` line printed at session start is authoritative for the session. Follow it over any remembered setting. A project file beats the user file. The line names only the keys a file sets (`workflow: defaults` when none does; every other key is at its default), and `ci` and `flow` are marked `(user)` when the user file sets them. A linked git worktree without its own `.agents/project` folder uses the main worktree's. Their order of precedence: the project file (marked under "project overrides"), then a `Settings:` line in the project's instruction file, then the user file (`(user)`), then the defaults (`ci=off`, `flow=per-task`). A line with `(ignored: …)` names keys in a file that the script skipped (unknown key or invalid value), or `whole file` when the file is not valid JSON or not an object; `(project file not read: …)` means git could not locate the project root (git not found, timed out or failed), so only the user file applies. Fix the file with `/workflow set` or `reset`.

## Usage

| Command | Does |
|---|---|
| `/workflow` | show effective values and where each comes from, then the menu below |
| `/workflow <strategy>` | write a strategy (preset) for everything: `strict`, `effective`, `tdd`, `balanced`, `autonomous`, `efficient` or `prototype` (table below) |
| `/workflow area a=level ...` | write one level for single areas (`planning`, `tests`, `review`, `git`), e.g. `area tests=efficient review=effective` |
| `/workflow set k=v ...` | change single keys, e.g. `set tests=tdd commit=ask`, or `set test_gate=push` (the related tests after each task, the whole suite must pass before every push) |
| `/workflow values` | list every key with its allowed values, every area level and the strategies |
| `/workflow reset` | delete the user file (back to defaults) |
| add `--project` | write or reset the project file instead of the user file |
| `/workflow versions [id=version ...]` | show or change the versions the toolkit installs on this PC (first read `references/tool-versions.md`) |

Run it with: `node "$HOME/.claude/scripts/workflow.mjs" <show|preset <name>|area a=level ...|set k=v ...|reset|line|values|review-kind> [--project] --config-dir "$HOME/.claude"`. `show --json` gives the values with their sources. Keys, values, areas and levels given to `set` and `area` are case-insensitive; preset names and the files are lower-case. A bad key, value, area or level, or a key or area given twice exits 1 and writes nothing; so does a settings file that is not valid JSON or not an object (fix or reset it first). The config dir must be absolute or start with `~`. The running session keeps its settings until the next `workflow:` line (new session, resume or compaction); the stop check and `review-kind` use the new values at once.

## Strategies (most thorough first)
| Strategy | Purpose |
|---|---|
| `strict` | every check at its most thorough: full planning, failing test first, the whole suite before every commit, strict review of every task, asks before commit and push |
| `effective` | the same planning and tests, an agent review of every task, the whole suite before every push, automatic commits |
| `tdd` | the defaults, but a failing test first (skill tdd) and the whole suite once after the last task |
| `balanced` | the defaults |
| `autonomous` | the defaults without mid-way questions: asks only when blocked, commits on its own, asks once before a push; tests and review stay on |
| `efficient` | least usage that still ends checked: tests written first and run once at the end, one review at the end |
| `prototype` | almost nothing: no tests, no review, never pushes |

## Strategies and areas
Three steps of detail, coarse to fine: a strategy, one level per area, a single key. The five level names mean the same in every area: `strict` = the most thorough value of every key; `effective` = most checks without an approval per commit; `balanced` = the defaults; `efficient` = least usage that still ends tested and reviewed once; `prototype` = almost no checks, never pushes. Each cell lists the values in the order of the area's keys.

| Area | Keys | strict | effective | balanced | efficient | prototype |
|---|---|---|---|---|---|---|
| planning | clarify, plan, requirements, tasks, docs, report | thorough, full, full, files, on, full | thorough, full, full, files, on, full | normal, brief, light, list, on, brief | blockers, brief, off, list, on, brief | off, off, off, off, off, brief |
| tests | tests, test_each_task, test_end, test_scope, test_gate | tdd, on, on, all, commit | tdd, on, on, all, push | after, on, off, all, off | first, off, on, all, off | off, off, off, related, off |
| review | review, review_small, review_at, review_push | strict, 40, task, agent | agent, 80, task, agent | sized, 80, auto, agent | sized, 80, end, off | off, 80, auto, off |
| git | commit, push | ask, ask | auto, ask | auto, ask | auto, ask | auto, never |

A level strategy (`preset <name>`) writes its level in all four areas plus `implement=on` and `audit_rounds=off`: no strategy turns audits on that start by themselves, and one set before is off again; `tdd` and `autonomous` write `balanced` with their changes (`values` lists them): every key except `ci`, `flow`, `deadline`, `guard_failure`, `secret_use`, `companies`, `vetoes` and the model keys. `area` writes only the keys of the areas it names and leaves the rest as they are. Any key can then be changed on its own with `set`; `implement`, `deadline`, `audit_rounds`, `ci`, `flow`, `guard_failure`, `secret_use`, `companies`, `vetoes`, the model keys and `review_always` are set to a value of your choice only with `set`.

## Models
`model`, `effort` and `ultracode` are for the main session, `searcher`, `implementer` and `reviewer` for the helpers (`set implementer=sonnet/high`); `auto` leaves the choice open. They act in Claude Code: `references/models.md` says how each is applied, now and in a new session. `model_fit=on` lets skill `model-fit` choose per task whatever they leave open.

## Menu (no arguments) and what each level means
For a bare `workflow` with no argument, or to say what one level means, read `references/change-settings.md`: the menu and the table of every key's levels.

## Combinations
- `tests=off` writes no tests; the runs still happen as `test_each_task`, `test_end` and `test_gate` say (existing tests).
- `test_each_task=off`: no scoped or single-test runs during the work, the per-task flow included.
- `tests=tdd` with `test_each_task=off`: each new test still runs before and after its code, filtered to itself (skill tdd); no other run.
- maintainable-code with `test_each_task=off`: one baseline and one closing run of the covering tests; no other run.
- An agent never sees the `workflow:` line: the brief of a coding agent names the `tests` and `test_*` keys the line sets, and the implementer takes a key it does not name at its default.
- `review=off` wins over `review_at` and `review_push`, not over `audit_rounds`.
- `audit_rounds` is no OK to change files: skill audit asks for that once, before the first round. A helper agent never starts these audits.
- `push=never`: the push review runs once at the end of the work.
- A gate tied to an event that never happens (`test_gate=push` or `review_at=push` with `push=never`; `test_gate=commit` with `commit=off`) runs once at the end instead.
- `test_end=on` runs on the final tree, after the last commit when commits are allowed.
- An older `workflow.json` (with `full_suite`, `test_writing`, or `tests=scoped`, `full`, `end` or `related`) is converted to these keys by plain `show` and by any write; `line` and `show --json` read it converted without writing. `tests=tdd` or `off` alone is read with its new meaning.

## A guard that cannot run
`guard_failure` says what happens when a guard hook times out or cannot start (Node broken or missing from the PATH). It is a user setting: `--project` is refused and a project file's value is ignored. Only the user chooses `go-on`: an agent never sets `guard_failure=go-on` by itself. The script saves it in `workflow.json` only (the guards keep agents out of the installed `settings.json`); the next `install.ps1 -Clients claude` writes it there as `onFailure` of the `PreToolUse` hooks, and every later install keeps it. It needs Claude Code 2.1.295 or later (`claude --version`); an older one goes on whatever the setting says.

## A secret file a program only uses
`secret_use=allow` lets the shell guard pass a program that is started with an `.env` file and an ssh login with a key file (the exact forms: `references/change-settings.md`); every read, copy or send of the file stays refused. A project file can set `refuse`, never loosen a user file's `refuse`, and a settings file that cannot be read counts as `refuse`. An agent never sets `secret_use=allow` by itself.

## What is enforced
Most levels are instructions to the agent; hooks check only `commit` and the push approval, not `push=never` or the gates before a push. Every `git push`, `land.mjs` run without `--no-push` and `gated-push.mjs` run without `--dry-run` needs the user's approval. Under `review=sized`, `review-kind` decides the kind, never your own guess. Before a push or a `review-kind` call, read `references/enforced.md`: which client asks or refuses what, and how `self` or `agent` is decided.

A level never overrides a hard rule: ask-first items, the built-in safety rules and a project's own instructions stay in force. `push=auto` covers only a normal push of the current branch to its upstream; a force push and any push or merge into main, shared or others' branches stay ask-first.

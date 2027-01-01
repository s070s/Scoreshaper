# Changing workflow settings

## Menu (no arguments)
Only a bare `workflow` with no argument starts the menu; every typed form (a strategy, `area`, `set`, `reset`, `values`, each with or without `--project`, and `versions`) just runs. Run `show` and print its effective values first; `show --json` gives each key's value and source, and `userValue` for a user-file value that the project file overrides. Ask with `AskUserQuestion` (at most 4 questions per call, 2-4 options each; `multiSelect` for the key pick; the automatic "Other" lets the user type a value); more than 4 options or keys: split into rounds, the likeliest options first and a last option "more…" opening the next round; with no such tool, use a numbered list answered by its number. The script stays the only writer of the files: never edit them by hand.
1. Action: "change values" or "reset to defaults". A third choice, "tool versions", goes to `references/tool-versions.md` instead: show them, ask what to change, run it. Reset: ask the scope (as in step 2), show the keys that file sets, each going back to the value it gets without that file (the user file's, `userValue` in `show --json`, or the default), then run `reset` (with `--project` for this project) after a yes, run `show` and print the new effective values; after a no, change nothing. Change values: go on with step 2.
2. Scope: "this project only" (adds `--project`) or "default for all projects" (the user file).
3. Detail: "one strategy for everything", "a level per area" or "single settings".
   - One strategy: the seven strategies, most thorough first, each with its purpose from the strategy table (split into rounds as the question tool needs).
   - A level per area: ask which areas to change (several allowed): planning, tests, review, git. Then for each picked area ask its level, each option with what it does in that area in plain words (from the table and "What each level means"), the current one marked when the area's keys match a level exactly.
4. Single settings: ask which areas to change (several allowed): Planning (`clarify`, `plan`, `requirements`, `tasks`, `deadline`, `docs`, `report`), Tests (`tests`, `test_each_task`, `test_end`, `test_scope`, `test_gate`), Review (`review`, `review_small`, `review_at`, `review_push`, `audit_rounds`), Git (`commit`, `push`), Models (`model`, `effort`, `ultracode`, `model_fit`, `searcher`, `implementer`, `reviewer`; Claude Code only), Organisation (`companies`, `vetoes`; skill orchestrator), Other (`implement`, `ci`, `flow`, `guard_failure`, `secret_use`; `guard_failure` with the user-file scope only). Then ask which keys of each picked area to change (several allowed). Then for each picked key list its allowed values in the table's order, each with the one-line meaning from the table "What each level means" below (the allowed values also print with `values`), and mark the current value (with the user-file scope, the value in the user file from `show --json`: `userValue`, else the value with source `user`, else the default). Do not restate a second list. `1+` stands for a number: offer 1, 2 and 3, and take another one as typed text. `claude-<id>` stands for a full model id `<model>/<effort>` for a pair such as `opus/high`, and `<companies>` for one or more companies with commas between, such as `software,game`, all typed text. A value the user types instead (an "Other" answer) goes to the script as given; it refuses a bad one. `review_always` takes globs, asked as typed text, and only with `--project` (the script refuses it for the user file).
5. Show the command that will run (`preset <name>`, `area a=level ...` or `set k=v ...`, with `--project` when chosen) and the keys that change, old value to new. With the user-file scope, name each picked key whose source is `project` as "still overridden in this project by the project file", here and after the run. After a yes, run it; then run `show` and print the new effective values. If the script exits 1, show its message, say nothing was written, and go back to step 3 (step 2 for a project-root error). After a no, change nothing.

## What each level means

Every list of a key's values (this table, `values`, the menus) puts them most detailed, safest and most time-consuming first, as the strategies run from `strict` to `prototype`. Where safest and most detailed differ, safest comes first: `push=never` does the least but publishes nothing; `commit=ask` before `auto` and `off` (an approval per commit, and a committed history to go back to).

| Key | Level | Agent behaviour |
|---|---|---|
| clarify | thorough | confirm scope, edge cases and acceptance criteria before planning |
| | normal | ask once, batched, what changes the plan or result |
| | blockers | ask only when blocked (no safe default, or an ask-first item) |
| | off | never ask; decide and state the choice in the report |
| plan | full | a full plan with edge cases, failure scenarios and the checks as steps |
| | brief | a short plan (steps, risks) before code |
| | off | no written plan; start work |
| requirements | full | every functional and non-functional requirement, business rule and edge case recorded in REQUIREMENTS.md through skill project-requirements before the plan, each with its verification method (acceptance criteria follow per task, skill project-tasks, or in the spec); the report maps each to evidence |
| | light | restate the request as a short checklist |
| | off | no requirement list |
| tasks | files | task files through skill project-tasks (`node "$HOME/.claude/scripts/tasks.mjs"`): each names the files it touches and its test and follows that skill's task rules |
| | list | a task list for work with 3 or more steps; each item is one clearly defined job of at most ~300 changed lines with its own check and acceptance criteria, no unrelated work, no guessed requirements |
| | off | no task breakdown |
| deadline | ask | each new task starts by asking for its target completion time, then tracks it with skill estimate-deadline |
| | off | the default: a deadline only when the user asks for one |
| implement | on | write the code |
| | off | analysis and plan only; change no files |
| tests | tdd | a failing test first for each behaviour, then the code (skill tdd) |
| | first | write the change's tests first (happy paths, errors, edge cases), then the code |
| | after | the default: the code, then tests for every changed behaviour (in the project's existing test setup; a new setup is ask-first) |
| | off | write no new tests |
| test_each_task | on | the default: after each task, run the tests related to it (the changed code, its dependents and the tests that read the changed files) |
| | off | no test runs while working |
| test_end | on | one run after the last task, on the committed tree, covering what `test_scope` says |
| | off | the default: no run at the end |
| test_scope | all | the default: the end run is the whole suite |
| | related | the end run is the tests related to the whole change |
| test_gate | commit | the whole suite passes before every commit |
| | push | the whole suite passes on the exact tree before every push; nothing is pushed while it fails |
| | off | the default: no gate |
| review | strict | one `reviewer` pass per task, fix every finding, and a re-review after every fix round, at most 2, then the main session |
| | agent | one `reviewer` pass per task, fix every finding; re-review only after a Critical/High fix, at most once (global Agents rules) |
| | sized | the default: self-review of the diff for a small low-risk change, else one `reviewer` pass as under `agent`; risky = built-in guard, security, permission, installer, migration, CI or dependency paths (a React hook file `hooks/use<Upper>…` is no guard code), or the project's `review_always` globs |
| | self | review your own diff |
| | off | no review |
| review_small | 40, 80, 150 | `sized` only: the most changed lines (added + deleted) a self-review may cover; default 80 |
| review_at | task | after each task, before its commit |
| | auto | as `flow` says (per-task: after each task; batch: once over the whole diff) |
| | end | once over the whole diff, after the last task, the commits of the work included: note `git rev-parse HEAD` before the first task (in the `wip` memory), then `review-kind --base <that commit>` |
| | push | once over everything not yet pushed, before the push, also with `review_push=off`: `review-kind --base "$(git merge-base HEAD <upstream>)"` |
| review_push | agent | the default: before a push, one `reviewer` pass over the unpushed commits that had only a self-review (the range); never a lighter review |
| | off | no review before a push |
| audit_rounds | until-clean | as `1+`, but repeated until a full round finds nothing new, with an upper limit on the rounds shown before the start |
| | 1+ | a whole number from 1 up (`audit_rounds=2`): that many audits run by themselves when a task is finished, before its report (skill audit, `references/rounds.md`) |
| | off | the default, also after every strategy: no audit starts by itself; the user can always call skill audit by hand |
| commit | ask | ask before each commit |
| | auto | commit at each working boundary |
| | off | never commit; leave changes uncommitted |
| push | never | never push |
| | ask | ask before every push |
| | auto | a standing instruction: push the current branch to its upstream after the checks pass |
| docs | on | update README and docs in the same change |
| | off | do not touch docs unless the task names them |
| report | full | changes, commands run, evidence per requirement, what is not verified |
| | brief | fewest words that carry every needed fact |
| ci | github-actions | keep the project's workflows working; after a push, watch CI once |
| | off | never add, edit or wait for CI; every check runs locally |
| flow | per-task | implement, the task's related tests (`test_each_task`), review, fix, commit for each task; the end run (`test_end`) after the last |
| | batch | implement all tasks, each task's related tests, one review of the whole diff (tasks already committed: `--base` as under `review_at=end`), fix, commit, then the end run (`test_end`) |
| guard_failure | refuse | the default: a call that a guard cannot check is refused; with Node broken, no command, edit or read runs until it is repaired from a plain terminal |
| | go-on | the call goes on without the check: a delete or push can run without a question |
| secret_use | refuse | a command that names a secret file is refused, also when a program only uses the file |
| | allow | the default: a program is started with an `.env` file, and ssh logs in with a key file; printing, copying or sending the file stays refused |
| model | fable | the main session runs on Fable: the most capable, twice the price of Opus |
| | opus | on Opus: complex and long work |
| | sonnet | on Sonnet: well-scoped work, half the price of Opus |
| | haiku | on Haiku: small, exact work at a fraction of the price |
| | claude-<id> | on exactly this model, e.g. `claude-opus-5-6` |
| | auto | the default: whatever the app's model menu or `model_fit` gives |
| effort | max | the main session thinks as long as it can: rarely worth its tokens |
| | xhigh | for the hardest long work |
| | high | for difficult work |
| | medium | what Opus, Sonnet and Haiku start from |
| | low | for simple, quick work |
| | auto | the default: whatever the app's effort menu or `model_fit` gives |
| ultracode | on | every substantive task runs with several helpers at once (Claude Code: as a Workflow): most thorough, most usage |
| | off | the default: only when the message or the app's own switch asks for it, or `model_fit` finds that a task needs one |
| model_fit | on | before each task skill model-fit picks the smallest model and effort that should do it, checks the result and steps up when it falls short |
| | off | the default: the fixed choices and the global Agents rules decide |
| searcher | fable | the search helper runs on Fable, at the effort its own file sets |
| | opus | on Opus, same effort |
| | sonnet | on Sonnet, same effort |
| | haiku | on Haiku, same effort |
| | <model>/<effort> | on this model at this effort, e.g. `opus/high` |
| | auto | the default: the model and effort in the helper's own file |
| implementer | fable | the coding helper runs on Fable, at the effort its own file sets |
| | opus | on Opus, same effort |
| | sonnet | on Sonnet, same effort |
| | haiku | on Haiku, same effort |
| | <model>/<effort> | on this model at this effort, e.g. `opus/high` |
| | auto | the default: the model and effort in the helper's own file |
| reviewer | fable | the review helper runs on Fable, at the effort its own file sets |
| | opus | on Opus, same effort |
| | sonnet | on Sonnet, same effort |
| | haiku | on Haiku, same effort |
| | <model>/<effort> | on this model at this effort, e.g. `opus/high` |
| | auto | the default: the model and effort in the helper's own file; below Opus with high effort a review misses more, so only the user sets that |
| companies | <companies> | skill orchestrator picks roles from these: `software`, `game`, `marketing`, `music`, `investing`; `software` is the default |
| | all | from every company |
| | off | the orchestrator starts only when you call it |
| vetoes | on | a stop by the security or legal reviewer holds a release in every permission mode |
| | auto | the default: it holds, but in bypass permissions mode the work goes on and the stop stands first in the report |
| | off | it never holds, it is only reported; for one session say "vetoes off" instead |

## What `secret_use=allow` lets through
`secret_use=allow` lets the shell guard pass these, and only these: `--env-file` (and `--env-file-if-exists`) of node, bun, tsx and `npx tsx` with a script file; `--env-file` of `docker run` with an image, of `docker compose` `up`, `run` or `build`, and of `uv run`; `ssh -i <key>` and `ssh -o IdentityFile=<key>`. A form that shows the values stays refused (`-e`, `-p`, `compose config`, `env`, `printenv` or a shell in the container or under `uv run`), and so does every other read, copy or send of the file. The started program gets the values, so a badly written one could still show them.

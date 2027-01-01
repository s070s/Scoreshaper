---
name: model-fit
description: "Pick the smallest model and effort for a task, check it, step up if it fails. Use when model_fit=on or asked."
---

# Model fit

Do each task with the least usage that still gives a correct result: start with the smallest pair of model and effort that should manage it, check the result against the task's criteria, and step up only when it falls short. Before the work no pair can promise a correct result; what makes it reliable is the check after it, so a task without a check gets one first.

Script: `node "$HOME/.claude/tailor-agents/skills/model-fit/scripts/model-fit.mjs" <pick|next|record|stats>`. It finds its record by itself: the shell guard refuses a command that names the config folder.

## What wins over a pick
1. What the user says in this conversation.
2. A model key set in the `workflow:` line (skill `workflow`): `implementer=sonnet/high` is used as it is. Only open keys are picked.
3. The floor: `review`, `security` and `release` (merge, push, deploy) never run below `opus/high`, and neither does a high-risk task (data loss, permissions, payments, migrations, a live site).

## Steps
1. **Write down what correct means**: each acceptance criterion with the command, test or observation that shows it. Unclear criteria are a question to the user, not a reason for a bigger model.
2. **Pick**: `pick --kind <kind> --size <s|m|l> --spec <exact|clear|open> --check <auto|manual> --risk <low|high>`, plus `--parts <n> --exhaustive` when the task has many independent parts that must all be covered. A signal left out counts as the harder case.

   | Signal | Values |
   |---|---|
   | kind | `search`, `mechanical` (the exact change is spelled out), `docs`, `implement`, `debug`, `design`, `review`, `security`, `release` |
   | size | `s` up to ~50 changed lines in 1-2 files, `m` up to ~300, `l` more: split it first (skill `task-decompose`) |
   | spec | `exact` = no choice left, `clear` = the goal and the place are known, `open` = decisions left |
   | check | `auto` = a test, build or script shows right or wrong, `manual` = someone has to judge |

3. **Say it in one line** before the work: pair, ultracode state, why. No question.
4. **Do it with that pair** (next section).
5. **Check**: run the check of every acceptance criterion and read the diff. The `reviewer` pass follows the `review` setting; with `review=off` the main session does this check itself. A helper's "done" is no evidence.
6. **Correct**: `record ... --pair <pair> --outcome first`. **Not correct**: next section but one.

## How a pair does the work
- **A helper** (normal case): its call carries the pair (how: skill `workflow`, `references/models.md`): `searcher` for search, `implementer` for changes, `reviewer` for reviews. The brief holds the criteria and their checks, since a small model does what the brief says and little more.
- **The main session itself** when the work is a handful of tool calls or under ~30 lines in files it has already read: a helper would spend more on reading them again. No pick needed then.
- **Switch the main session** (same file) only at the start of a session or between long tasks. A switch loses the prompt cache, so the whole conversation is read again at full price.
- **ultracode=on**: run the task with many helpers at once (same file), each with the picked pair, after a usage reading (skill `usage-pacing-and-stable-stop`). It is for breadth (audits, migrations over many files), never the answer to one hard problem.

## When the result is not correct
1. **Find out why first.** A missing fact, a wrong path or an unclear brief: repair the brief and run the same pair again; that is not the model's failure and is not recorded.
2. **One more chance for the pair: one fix round or one fresh try, never both.** A fix round when the approach is right and the findings are few: give the findings, exactly. A fresh try when the approach is wrong: undo only what that attempt changed and start again with a better brief.
3. **Check again.** Correct: `record ... --outcome fixed`. Still not: `record ... --outcome failed`, then `next --from <pair> --failed-pairs <pairs that fell short on this task>`. It gives the next pair up; after two failed pairs it goes to `opus/high` at least.
4. **Hand over what was learned**: the criteria, what failed with its output, what was tried. The stronger pair decides whether to keep or replace the work.
5. **Exit 3 (no stronger pair)** or usage near its limit: stop, split the task or ask the user, with what is known. Never report a task as done while a criterion fails.

`fable`, and `xhigh`, come only through `next` or the user's word.

## Why these pairs
Prices per million tokens in and out, checked 2026-12-31 (platform.claude.com, models overview and effort): Haiku 5.5 from $0.10 / $0.50, Sonnet 5.6 $2 / $10, Opus 5.6 $4 / $20, Fable 5.2 $8 / $40. How a plan's limits count each model is not published, so the prices stand in for it. `medium` is the documented start for Haiku, Sonnet and Opus. At `low` a model skips checks more often, so only search and spelled-out edits run there. `max` is left out: much more usage, often for no gain.

The record (`model-fit.json` in the config dir) moves the start: two failures in the last five tasks of the same signals start one pair higher, three clean first tries in a row try one pair lower. `stats` prints it. A new model generation: check the prices and the documented start levels, then delete the record.

## Mistakes
| Mistake | Instead |
|---|---|
| A bigger model for an unclear task | ask, or write the criteria first |
| Passing because the helper says so | run each criterion's check |
| A third try with the same pair | step up |
| Switching the main session for one small task | a helper with that pair |
| Recording every small edit | record only picked tasks |

# All open decisions of a project

Order: collect, then "The form" in SKILL.md, then write back.

## Collect the open decisions

1. Run the script in the project folder and keep its output for later (create the folder `<temp>/clarify` first):
   `node "$HOME/.claude/tailor-agents/skills/clarify-form/scripts/open-decisions.mjs" --json > "<temp>/clarify/<short-name>-open.json"`
   The same call without `--json` prints the list to read. Add `--tasks <folder>` when the task files are not in `.agents/project/tasks/`, and `--file <file>` for each ledger, `wip.md` or handoff note outside the project folder.
   It finds what is marked: `blocked_owner` tasks, items under "Open questions" or "Open decisions", `OPEN:`, `DECISION NEEDED:`, `TBD`, ledger items `blocked (owner)`, and audit rows routed to the owner.
2. Add what no file marks: questions this conversation left open.
3. Clean the list. Check: every entry left is one decision that only I can take.
   - Already answered in a later document, commit or message → drop it and write that answer back (table below).
   - Two entries that ask the same → one question with both sources.
   - A step only I can do (sign in, pay, test on a device) is no decision → name it below the form's link, not in it.
   - One entry with two decisions → two questions.
4. For each decision, note its source and what waits for it (`waits` in the output). Most waiting work first.

## In the form

A collected decision also names in the question what waits for it, and ends with its source ID in brackets, such as `(Q-004)`.

## Write back the answers to collected decisions

1. Write each answer to its source, with the date and my note in my own words:

   | Source | How |
   |---|---|
   | Task `blocked_owner` | `tasks.mjs set <id> todo --note "Owner <date>: <answer>"` (skill project-tasks). A tasks folder outside `.agents/project/`: the same fields, in the way that folder is kept |
   | `Q-###` or an entry marked open in a document | add `Answered <date>: <answer>` to the entry, then change the requirement or design line it decides (skill project-requirements or project-spec) |
   | Ledger or `wip.md` | a decision row `D-nn` and a new entry (skill program-ledger) |
   | Audit registry | the row's route: `now`, or `dropped <date>: <reason>` |
   | Only this conversation | the document that holds the project's decisions; none → the `wip.md` of this project |

   An answer in several sources goes into each of them.
2. Run the script again, with the same options and `--since "<temp>/clarify/<short-name>-open.json"`. Check: "answered now" names every decision I answered. One is missing → its entry is not marked as answered yet.
3. Tell me in a few lines what is decided, where it is written, what is unblocked now ("unblocked now" in the output) and what is still open.
4. Stop there. An answer decides; it does not start work. Begin an unblocked task only when I asked for that. An answer that names a step on the ask-first list (push, deploy, install, delete) is no yes to do it now. Commit the changed files as the `commit` key of the workflow line says.

## Gotchas

- An answer kept only in the chat is asked again next week: the write-back is part of the job.
- The answers name questions by number. Keep the form's file until all are written back, since its order is the only link to the sources.
- The script sees marks, not meaning: an old `TBD` nobody needs any more is for you to drop.

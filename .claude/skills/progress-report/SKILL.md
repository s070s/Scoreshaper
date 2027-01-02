---
name: progress-report
description: "Use on progress?, how far are we, hours worked, what remains. Not for a new estimate (estimate-deadline)."
---

# Progress report

Answers "how far are we" with measured figures: tasks done, working time, what this session finished, what remains and how long that takes. A script computes them from task files, git and the client's session records, never from memory.

This skill only reads. It starts, changes and commits nothing, also when the figures show that a task was never marked.

## Steps

1. **Run the script** in the project folder:

   `node "$HOME/.claude/tailor-agents/skills/progress-report/scripts/progress.mjs"`

   Add only what applies:

   | Option | When |
   |---|---|
   | `--tasks <folder>` | the task files are not in `.agents/project/tasks/`, for example in a handoffs folder |
   | `--ledger <file>` | there are no task files and the work runs from a ledger (skill program-ledger) |
   | `--folder <folder>` | sessions for this project were started in another folder; every session started there then counts in full |
   | `--ratio <number>` | project memory holds the past actual/estimate ratio (skill estimate-deadline); 1.3 means work took 30 % longer than estimated |
   | `--session-start <time>` | the output says the start of this session is not known: take it from the time line of the prompt note (now minus elapsed) |
   | `--repo <folder>` | the project is not the current folder |
   | `--idle <minutes>` | another idle limit than a gap of 15 minutes |

   Check: the first line names the source you expected. If it says `progress unknown`, look for the tasks folder or ledger once, then run it again with that option. If the start of this session is not known, run it again with `--session-start`: it then lists this session's commits, also when everything else stays unknown.

2. **Check the tasks "maybe finished, not marked"**: read each one's criteria and the commit it names. Say which are really finished. A commit can also only prepare a task. Do not mark them; name them, and mark them only when the user asks (skill project-tasks).

3. **Add what is running now**, if anything: each background task or helper, what it is for and what happens when it ends. The in-flight table of the ledger or `wip.md` lists them.

4. **Answer** in this order, one or two lines each, without the script's raw output:
   - Progress: done of total and percent; the groups that are still open.
   - Working time: total (with its start date), today, this session. Wall-clock time only as a separate figure.
   - Done in this session.
   - What remains, and the time left with its range, its basis and how sure it is.
   - What the times do not cover: the script's last line, in plain words.

   For a non-technical reader, skill owner-report has the wording. The user asks what a figure means, how it was computed or how sure it is -> read `references/figures.md`.

## Rules

- `unknown` stays "unknown" in the answer. Never fill it with a guess, a sum of your own or a figure from an older report.
- Never print or quote text from session records, and do not open them yourself.
- Never add wall-clock time to working time, and never present one as the other.
- The user wants a time per step for work that is not planned yet → skill estimate-deadline.

## Gotchas

- Counting tasks from headers or memory: boards drift. The script counts the files each time.
- Large tasks at the end: the time left assumes that the remaining tasks are like the finished ones. When you know they are bigger, say so beside the figure.
- Tasks finished in parallel by another session show under "done in this session", because only their time is known.
- A `.agents/project/TASK-PLAN.md` with `planned` batches: the script counts only tasks that are written. Give the planned number beside the percentage ("40 of 42 written tasks, about 80 more planned") and count them in the time left at the same time per task.
- Many tasks marked done at once (an import) make the pace look fast. The two paces in the output then differ widely: say so.

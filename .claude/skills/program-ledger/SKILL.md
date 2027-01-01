---
name: program-ledger
description: Use for work over sessions, compactions or days (multi-batch program, fix campaign), on resume, hand off, or when session start names a ledger.
---

# Program ledger

Run long programs from two files outside the repo: a **plan** (the spec, stable) and a **ledger** (the only live state, newest entry first, every entry ending in a `RESUME:` line). Every fact in either file is a snapshot: verify against git before acting on it.

**Adapter:** read the file in this skill's `adapters` folder whose name or first lines match the project (`<project>` = the main checkout's folder name, lowercased; the first line of `git worktree list`). If none matches, discover the "Adapter fields" below at run time and offer to write them into the project's own `.claude/project-profile.md`, never into this skill's folder. A `.claude/project-profile.md` found by walking up from the working directory (the profile of parallel-helpers / gated-ship; it may sit at the workspace root, above the repo) is a second source for the same facts: read it before asking.

## Files

| File | Holds | Never holds |
|---|---|---|
| `<plans_dir>/<project>-<program>.md` (plan) | phases/packages, item blocks (`#### <ID> <title>`), decision rows D-nn, supersession table, reconciliation map, traceability checklists | live status |
| `<plans_dir>/<project>-<program>.ledger.md` | entries (newest first), usage log, batch table, estimate | specs |

Outside the repo: no commit churn, survives worktree resets, parallel sessions can read it. Agents working on items **never edit either file**: the coordinator owns them. Never rename a file or memory entry that a program prompt cites by name; add a pointer instead. Templates: `assets/ledger-template.md`, `assets/plan-skeleton.md`.

Setting up a new program (before the first batch) -> `references/program-start.md`. Hand-off to another session, account or PC, or close-out -> `references/close-out.md`.

Setting up a program, finish with this check: plan file has every item block complete (`#### <ID>`, files, **red test**, acceptance, **conflicts/waits**), decisions table, supersessions, reconciliation map; ledger has the header (statuses), the in-flight table, a first entry ending in RESUME, the usage log; and the **resume protocol below is written into the ledger header**, so a session without this skill can still resume.

## Ledger entries

Shape (copy it):

```
- 2026-10-07 22:55 local. <ID> MERGED <sha> (<n> commits, <r> review rounds, new test <name>); <ID2> stale (evidence: <sha/file:line>).
  Flakes: <suite + mode + "green alone 3x">. Decisions: D47, D48. Follow-ups routed: <finding> -> <later ID>.
  In flight: <workflow ids>, worktrees <paths>, branches <names>. Usage 5h 31% / weekly 54%. Pushed a1b2..c3d4, CI <run id> green.
  OWNER (22:40, verbatim): "<quote>" -> interpreted as: <rule>.
  RESUME: <next items in order> -> <next gate> -> <push/CI>. Constraints: <standing rules that bind the next step>.
```

Rules:
- Take the timestamp from the machine (the time line of the session-start note or the prompt, else the shell's clock: `Get-Date -Format 'yyyy-MM-dd HH:mm zzz'` in PowerShell, `date '+%Y-%m-%d %H:%M %Z'` in Git Bash), never from your sense of time.
- Write an entry after every state change (item started, in review, merged, stale/wrong/blocked), every gate, every usage reading and every owner instruction. Statuses: `todo, in-progress, in-review, done (SHAs), merged->OWNER_ID, dropped (D-row), stale, wrong (evidence), blocked (owner)`.
- Owner instructions go in **verbatim with time and your interpretation**: rules change mid-program, and the next session obeys the quote.
- The `RESUME:` line must be executable by a stranger: item IDs, order, gate, and what is parked where (branch + tip SHA + "complete-looking / in progress, 5 commits + 1 WIP").
- Re-derive counts (open tasks, suites, findings) with a command every time; never copy a number from an older entry. Do not count tasks from headers only: include prose-only work.
- A package is done only when every line of its traceability checklist in the plan (requirement line -> item(s) + test(s)) is ticked with evidence (SHA, test name, result).

## In-flight table

The top of the ledger (and of a session's `wip.md`) is one table of what is running now, **edited in place**, never appended to, so a resume finds every agent id there.

```
| Task | Worktree | Branch | Agent (role, id) | State | Next step |
|---|---|---|---|---|---|
| T-12 | ../app-t-12 | t-12-collide | implementer abd2c9... | building | review, gate, land |
```

- Add the row in the same message as the agent launch; update it with the result; delete it when the task lands and add one `Done` line (`ID sha, rounds`).
- `wip.md` keeps only the ledger's path in backticks (the session start then names it), this table, `Done`, `Next`, `Decisions`, `Blockers` and one `Updated: <time>, usage <n>%` line; history belongs in git and the handoff files, not in a growing log.
- Size: about 300 characters per row or line, the whole file under 8 KB (the post-edit hook notes a bigger one); `Done` keeps the last 10 lines.

## Decisions (D-nn)

Plan table `| # | Decision | Effect |` (Effect = item/package IDs touched). Numbering continues across programs.
- **Delegated forks** (the user said "move on with your recommendations", or the program prompt delegates): pick the recommended option, record the D-row in the plan AND in any design doc it changes, report it in the next status line. Do not stop to ask.
- **Ask** (AskUserQuestion, recommended option first, one round of at most 4 questions) only for: irreversible actions outside the program, things only a human can do (logins, hardware, legal/branding), confirmations the harness requires.
- A rule that replaces an older one goes in the supersession table `| Older rule | Superseded by | Where |` so two documents never both claim authority. A plan or ledger that a new one replaces gets `SUPERSEDED by <file>` as its newest entry at that moment.

## Resume protocol

1. Read the ledger's newest entry and its `RESUME:` line (if several ledgers exist, the one marked live wins; superseded ones carry "SUPERSEDED by ..." as their newest entry).
2. Verify the snapshot: `git log --oneline -10`, `git status --short`, `git worktree list`, `git branch`; are recorded workflows/background tasks still running?
3. Reconcile: in-flight in the ledger but no worktree -> check `git log main` for the merge; merged -> record; missing -> relaunch. Held branches -> finish/review/merge before new work.
4. Take a usage reading before launching anything (see `usage-pacing-and-stable-stop`).
5. "resume" means continue without asking. Write an entry recording what you found.
6. No ledger at all: look in `plans_dir` and the repo's plan/todo files and `git log` for the last program; if exactly one candidate exists, resume it and say so; ask only if two are plausible.

When two owner instructions conflict, the most recent one wins; record both quotes and the resolution in the ledger.

## Owner phrasings (defaults; adapter may extend)

| User says | Do |
|---|---|
| resume / resume development | continue from the newest RESUME line, no questions |
| resume until all is finished | batch after batch; stop only for a genuine owner decision or a hard limit |
| progress? | skill progress-report with this ledger (`--ledger`); from here: in flight with what each task is FOR, next; start nothing |
| stop for now / stop at a clean boundary | skill `usage-pacing-and-stable-stop`, "On a breach or a stop request" and its wrap-up; this ledger gets the resume entry |
| do 1-4 / do B-37 | exactly those; an offer not named is declined |
| acceptance criteria: ... | report against every line; list what cannot be done and why |
| only print in chat | strictly read-only |

When the reader is a non-technical owner or client, format the status with `owner-report` (if installed). Status lines and "waiting" turns must say what each background task is for and what happens when it ends.

## Adapter fields

`plans_dir`, `program file names`, `item ID scheme`, `spec block locator` (e.g. `grep -n "^#### <ID> "`), `board files + open-task count command`, `program prompt path`, `timezone`, `memory names cited by prompts`, extra owner phrasings.

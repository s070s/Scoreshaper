---
name: session-closeout
description: Use when a session or milestone ends (wrap up, leave notes true) or session start names a pending cleanup. Not for program-ledger.
---

# Session closeout

The next session (maybe another account, weeks later) starts with only the notes: record the current truth with
dates, and leave no hidden leftovers (running servers, locked folders, half-merged branches), but never clean up what
another session is still using.

usage-pacing-and-stable-stop owns the budget gates, the hard-stop schedule and the merge/push/CI part of a wrap-up;
this skill does the notes, memory and cleanup. program-ledger keeps the multi-session plan and resume point: update its
ledger in step 4 when the project has one. Processes other sessions left running are stop-stale-processes' job, and
only when the user asks for it.

Script paths are in the skills' folders: `node "$HOME/.claude/tailor-agents/skills/<skill>/scripts/<file>"` (the quoted `$HOME`
form works in PowerShell and Git Bash; a quoted `~` is not expanded).

## 0. Read the project profile first
Read `.claude/project-profile.md` (walk up from the working directory) → "Workspace and repos" (which repos to check),
"Browser and servers" / `.claude/launch.json` (dev-server ports), "Bookkeeping": where the state lines live
(CLAUDE.md "Current state", context file), the memory folder and index, the todo queue + DONE log + schedule rules,
temp-folder patterns, worktree naming, the pending-cleanup memory name. If missing, ask once: which file holds the
project's current state; is there a done-log/schedule; which temp folders the work creates. Write the profile and
continue. Ports you cannot find: say so in the report rather than guessing a list.

## At the start of a session
The session-start note names the pending-cleanup memories (`project-*-cleanup.md` in the project's memory folder). If the
profile gives them another name, look in that folder yourself. Run their check (e.g. list the folders), delete what is
now free, report what is still locked, and delete the memory + its index line once nothing is left (else rewrite its
list to the current truth).

## Steps at the end
1. **Work landed first.** If usage-pacing-and-stable-stop ran the wrap-up, take its result (merged, pushed, CI
   verdict). Otherwise land work only through gated-ship and only with a push go (the profile's standing go for that
   repo, or the user's in this session); never push just to close the session. Anything left unmerged on purpose:
   name the branch and why.
2. **Find leftovers** (read-only). Run `git -C <repo> fetch` first (with a timeout), or read "pushed" as "as of the last
   fetch":
   `node "$HOME/.claude/tailor-agents/skills/session-closeout/scripts/leftovers.mjs" --repo <repo> [--repo <repo2>] --mine "<name glob>"... --temp "<glob>"... --logs "<folder>/*.log" --ports <dev ports>`
   Globs take `*` in the last path segment only (`C:/Users/me/tmp-*`, not `C:/**/tmp-*`): one `--temp` per profile
   pattern. `--mine` = the worktree and temp-folder names this session created (from the plan, the rules file or your own
   commands). **After a context compaction** (or a resume) your memory of what you created is gone: put in `--mine`
   only names a written record proves (the plan's helper table, the rules file, command output still visible);
   everything else is "not mine → ask", however familiar the name looks. Glob matching is case-insensitive on Windows
   and macOS (`My-Site-wt-*` = `my-site-wt-*`), case-sensitive on Linux.
   Only `--mine` items can come out `SAFE-TO-REMOVE (yours, merged, clean)`; merged, clean items of others say
   `MERGED-CLEAN (… ask …)`. Every date shows its age; `recent` (< 6 h) may be another session still running. A repo
   that is not a git repo, or an `origin/<base>` that cannot be compared, prints `unknown`: never read that as clean; a worktree whose git status fails shows `changed-files=unknown` and stays KEEP.
3. **Clean up only what this session created** (deleting a live session's worktree loses its uncommitted work):
   - stop its servers (preview_stop / its background task);
   - SAFE-TO-REMOVE worktrees, recent ones too: `node "$HOME/.claude/tailor-agents/skills/parallel-helpers/scripts/worktree.mjs" remove --repo <repo> --name <folder> --branch <branch>`
     (leave out `--branch` for a detached one; it refuses uncommitted work, git-ignored files that exist nowhere else,
     a locked worktree, one with another worktree inside, the main checkout and any folder `git worktree list` does not
     name for that repo, exit 1 with a `reason`: report the reason, never add `--force` or delete it another way);
   - its temp folders and logs: `node "$HOME/.claude/tailor-agents/skills/windows-dev-env/scripts/remove-folder.mjs" --path <folder>`
     on Windows (exit 1 = something refused or locked → step 7);
   - without those scripts -> `references/without-scripts.md`;
   - anything not matched by `--mine` (above all when recent), and anything unmerged or uncommitted: list it, never touch it, ask.
4. **Update the state notes** (absolute dates, commit SHAs, what is live, what is next). First compare every SHA the
   notes mention with the truth (`git -C <repo> rev-parse --short main`, the live version file): other sessions
   may have moved them:
   - the project instructions' "Current state" lines (short; point to records, don't duplicate them);
   - the project context file (a new short section per milestone);
   - the plan's record (`PLAN.md` result / `RESUME.md` for resumable jobs);
   - a `wip.md` or ledger that stays: its in-flight table true (rows of landed tasks removed, every running agent's
     id, worktree and next step present; format in program-ledger "In-flight table"), or `wip.md` deleted when done;
   - if the profile keeps a deploy baseline: confirm the last deploy was verified live and the baseline re-recorded;
     if not, it becomes a pending item.
5. **Update memory**: one fact per file, with frontmatter (`name`, `description`, `metadata.type`), **Why:** and
   **How to apply:** lines for feedback/project facts, `[[links]]` to related memories; update an existing file
   rather than duplicating; delete facts that turned out wrong. Add or edit ONE index line per file in the index
   (`- [Title](file.md) — hook`). Convert "today/tomorrow" to dates.
6. **Bookkeeping** (if the project has a queue): finished todos are moved (not deleted) to the archive folder, one
   DONE-log line each (`<ISO time with offset>  <id>  <repo>  <hash|retired>  <text>`), and their schedule rows removed.
   No matching todo → skip; never invent one.
7. **Pending items:** anything that could not be cleaned (locked folders, a server you could not stop, an item you
   asked about and got no answer) becomes a pending memory in the memory folder (the profile's file name,
   else `project-<topic>-cleanup.md`): what, where, the exact check/delete command, "check
   at the start of every session; delete this memory when done", plus an index line marked PENDING. If one already exists, rewrite its list to the current truth (grouped: waits for a
   restart / in use by <job>), don't append duplicates.
8. **Report** (owner-report format): what is done and live, and what was not finished, under Changes; a pending item only
   as a question or a human step. What comes next stays in the notes of steps 4 and 7.

## Hard rules
- Never delete another session's worktrees, temp folders or servers, unmerged work, or anything with uncommitted
  files; never purge the archive/quarantine; never force-push. Ask before deleting anything you did not create.
- Never push only to close a session; pushing follows gated-ship and its go.
- Never write secrets or tokens into notes or memory; real names/IDs only where the profile allows.
- Keep line endings of the files you edit.

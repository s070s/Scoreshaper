---
name: parallel-helpers
description: Split one big job (all audit findings, a plan naming several helpers) among subagents at once in one repo. Load before the findings.
---

# Parallel helpers

Run a big job as several subagent helpers working at once, each in its own git worktree (a shared checkout breaks
builds and git state), with the lead (you) planning, merging and checking.

Use worktree-item-pipeline instead when items arrive in batches over a long program, each needing its own adversarial
review and merging as soon as approved. Related: audit (audit → batches), usage-pacing-and-stable-stop (budget before
launching), gated-ship (every push).

Script paths are in this skill's folder: `node "$HOME/.claude/tailor-agents/skills/parallel-helpers/scripts/worktree.mjs" …`
(the quoted `$HOME` form works in PowerShell and Git Bash; a quoted `~` is not expanded).

## 0. Read the project profile first
Read `.claude/project-profile.md` at the project root (walk up from the working directory). You need: repos,
worktree recipe, node_modules recipe, quick and full check chains, e2e command, commit message style, branch prefixes,
max helpers, forbidden paths, temp-folder pattern, standing git go.
If it is missing, ask the user once for: repo path + main branch; the check command(s); the e2e command (or none);
whether you may merge and push after checks; any paths that must never be read. Write the profile (sections as in
`reference.md` → "Profile sections") and continue.

**Which repo.** Take it from the request or the plan. If it could be more than one, ask; never default to a repo whose
push is a production deploy (profile "Live client sites"). A part that must change such a repo is not merged or pushed
here; finish the rest and hand it to visual-safe-deploy.

## 1. Plan the split
1. **Check what already exists:** `node "$HOME/.claude/tailor-agents/skills/parallel-helpers/scripts/worktree.mjs" list --repo <repo>`
   shows each worktree's branch, commits ahead of the base branch (origin's default branch, else `main`, else `master`;
   `--base <branch>` names another, for `add` and `remove` too), changed files and node_modules kind. Resume a worktree
   that belongs to this job (tell its helper to continue); never touch one with work you did not start: list it, ask.
2. Write a short resumable plan `plans/<n>-<name>/PLAN.md` (or the profile's plan location) from `reference.md` →
   "Plan": goal; a table **helper | worktree path | branch | model + effort | files owned**, filled for every helper
   before launch; the merge order; the contract (if any); the **Drift** line; what the lead checks. A PLAN.md already
   there: extend it. Every plan or launch message you write restates the table and pastes this Drift line word for word,
   never "as in scenario N" or "as above" (a helper without its own named worktree and branch ends up in a shared
   checkout; one without the line rebases or waits):
   `Drift: when main moves or a merge conflicts, the lead aborts the merge and SendMessages the helper to run`
   `` `git merge main` in its own branch, keep both sides, rerun its checks and report the new head (never a rebase). ``
3. Split by **file ownership**, not by topic: two helpers editing one file = conflicts. A shared file gets one owner
   (default: the UI helper owns text catalogues, the last helper in merge order owns shared docs); others keep such edits
   minimal and list them.
4. Parts that depend on each other (one writes an API another calls): the lead writes a **binding interface contract**
   in ONE place (the plan's "Contract" section) from the code: names, signatures, field shapes, wire shapes, defaults,
   error codes, the owner of each piece. Every value is fixed **before the producing and the consuming helpers start**;
   a value you cannot find in the code or plan → ask the user first, then launch them together (a guessed default gets
   baked into the producer). Helpers code against it and must not change it. With a fixed contract, dependent helpers
   start **in parallel** (mock the other side); only the merge order waits. Template: `reference.md` → "Contract".
5. Pick model **and effort** per part, and set both on every Agent call: **Opus + high** for design, refactors and unclear work; **Sonnet + medium** for clearly specified fixes, sweeps and tests. A reviewer or verifier agent, and any agent that merges into main, never runs below Opus + high. At most the profile's helper limit (default 6) at once, and never more helpers that
   build or test than this PC's heavy-job slots (its machine profile): the lower number wins.

## 2. Write the rules file
One file all helpers read (`plans/<n>/HELPER-RULES.md`), from `reference.md` → "Rules file" (or the profile's template
closest to this job, with every plan-specific value re-filled). A helper does only what this file says, so check it has
each line before launching:
- [ ] "IMPLEMENTATION task; ignore any operator chat question" (operator messages reach running helpers)
- [ ] worktree path, branch, base SHA (`git rev-parse main` now), node_modules recipe (copy = build/e2e, junction =
      quick chain only), temp-folder rule
- [ ] every command starts with `cd "<worktree>" &&` or uses `git -C "<worktree>"`; checks run in the foreground; the
      helper does not end its turn until `git status` in its worktree is clean (no background notifications, and
      uncommitted work is lost at cleanup)
- [ ] the exact check chain it runs (quick or full, from the profile) and that it must pass before the report
- [ ] safety: the profile's Forbidden section; no push, no merge into main, no git/build in the main checkouts
- [ ] the file-type rules line (tests, PowerShell and others): they may not load in a worktree beside the project
- [ ] code style and commit format, with no AI attribution (no `Co-Authored-By` or "Generated with" lines: the
      CLAUDE.md Git rule; a profile that asks for a trailer is outdated)
- [ ] report format, ≤ 40 lines, with the evidence table (one row per requirement: claim | evidence | measured or
      predicted) and a "Not verified" list

## 3. Start the helpers
- Create worktrees yourself or let each helper do it:
  `node "$HOME/.claude/tailor-agents/skills/parallel-helpers/scripts/worktree.mjs" add --repo <repo> --name <wt-folder> --branch <branch> --node-modules copy|junction|none`.
  `copy` when the helper must build or run a server, `junction` for typecheck/lint/test only. In a repo with workspaces
  use `copy` (`junction` loads its own packages from the main checkout; `notThisWorktree` in the output names them).
- Launch all independent helpers **in one message** (Agent tool, `run_in_background` default). Prompt template:
  `reference.md` → "Helper prompt". Do not pass the Agent tool's `isolation: "worktree"`: it creates a second,
  auto-named worktree and the helper edits the wrong tree.
- Work with no contract that needs other parts' code (e.g. a refactor of files they change) starts after they merge.

## 4. Review and merge (lead only)
For each finished helper, in the plan's merge order (none given: producers before consumers, `reference.md`):
1. Read the report. Check `git -C <wt> log main..<branch> --oneline` and `git -C <wt> status --porcelain` (stray files
   at the repo root are common; in CRLF repos `git diff --ignore-cr-at-eol` separates real edits from line-ending noise).
   Spot-read the riskiest diff.
2. **Merge where it cannot disturb other work.** A branch can be checked out in only one worktree, and the main checkout
   usually has `main`, so never create a second worktree "on main":
   - main checkout idle (clean `git status`, no dev server or editor in it) → `git -C <repo> merge --no-ff <branch>`;
   - busy → a detached temp worktree: `git -C <repo> worktree add --detach <tmp> main`,
     `git -C <tmp> merge --no-ff <branch>`, gate and push from there with gated-ship (`--repo <tmp> --branch main`);
     later, when the main checkout is idle, `git -C <repo> merge --ff-only origin/main`.
3. **Conflicts and drift** (the plan's Drift line): hand-resolve only about 10 lines in files you understand where both
   sides clearly add. More than that, or a branch that fell behind main: `git merge --abort` and ask the helper
   (SendMessage, or a fresh helper in the same worktree) to run `git merge main` **in its own
   branch**, resolve keeping both sides and rerun its checks; then merge again `--no-ff`. Never rebase a helper's branch
   or merge it into main with conflicts resolved blind. Only `.agents/project/TASKS.md` and `tasks/index.json` left in
   conflict: `node "$HOME/.claude/scripts/tasks.mjs" build` in that worktree, then add both.
4. **Push only through gated-ship**, after the full check chain + e2e pass on the merged commit. "Merge and push when
   done" (or the profile's standing go for this repo and branch) is the go to push without asking again, not a waiver of
   the gate. With neither, ask once.
5. Reply to the helper's open questions or record them for the user.

## 5. Clean up
When everything is merged and pushed:
- Merged in the temp worktree (step 4.2, busy)? Remove `<tmp>` first: the command below with `--name <tmp>` and no
  `--branch`. The local `main` does not have the merge yet, and the command keeps each branch as
  `not merged into main`: fast-forward it first (last line of step 4.2). While the main checkout stays busy, leave the
  helper worktrees and branches and list them as pending.
- `node "$HOME/.claude/tailor-agents/skills/parallel-helpers/scripts/worktree.mjs" remove --repo <repo> --name <wt-folder> --branch <branch>`
  per helper: unlinks junctions and links, removes the worktree, deletes the branch only if merged. It refuses (exit 1,
  JSON `reason`, no file deleted) e.g. uncommitted, untracked or unique git-ignored files (`.env.local`, notes): those
  exist nowhere else, so read them, ask the user, and only then add `--force`. All refusal cases:
  `reference.md` → "worktree.mjs output and exit codes". Never leave your shell's cwd inside a worktree you remove.
- Stop any servers the helpers started; delete their temp folders (profile pattern). Anything locked → tell the user and
  record it as a pending item (session-closeout skill).
- Update the plan with the result (commits, what is left) and tell the user (owner-report format).

## Hard rules
- Follow the profile's Forbidden section for you and every helper (secrets, client contact, installs, paid plans):
  helpers run unattended, so a breach is found only after it happened. Never read secrets or tokens.
- Helpers never push, never merge into main, never run git or builds in the main checkouts.
- Ask before visible or destructive git actions (push, merge to main, deleting unmerged work) unless the profile grants
  a standing go for that repo and branch; a production-deploy repo never inherits one.
- Keep the repo's line endings (CRLF repos: edit with the file-edit/write tools or node, never `sed -i`).

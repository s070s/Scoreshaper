# gated-ship — reference

## gated-push.mjs
- A failed or timed-out step prints its last 40 lines before its FAIL line (also into `--log`); a passing step prints only what it prints itself. A flag value may start with `--` (e.g. `--flaky "--foo"`) unless it is exactly another flag of this script.
- `--repo` = local checkout path. `--chain` is split on `&&` outside quotes; `--step "<cmd>"` adds one command as is
  (use it for a command with `||`, `;` or a quoted `&&`).
- Each part of `--chain` and each `--step` runs in a shell of its own, in `--repo` (land.mjs runs its whole `--gate` in one):
  a `cd` or `set` holds only inside its own part. Write `--step "cd web && npm test"`, not `--chain "cd web && npm test"`.
- Commands run through the platform shell: cmd.exe on Windows, `/bin/sh` elsewhere. Bash-only syntax (`VAR=x cmd`,
  `MSYS_NO_PATHCONV=1 cmd`, `$(…)`) fails there as a FAIL step. Set environment variables in the shell that launches
  the script — PowerShell `$env:BASE_URL = "http://127.0.0.1:3200"`, Git Bash `export BASE_URL=…` — they pass through.
- Refusals, exit 2 (nothing run): no `--chain`/`--step` (a push with zero checks would push untested code); `--runs`
  not an integer ≥ 1; HEAD on a branch other than `--branch` (merge first; a detached temp merge worktree is allowed);
  an unknown option; a flag without a value; `--step-timeout` not a positive number; a check with a `|` outside quotes (the shell returns the
  exit code of the last command, so a failing suite before `| tail` would pass; no tail is needed, a failed step prints
  its last lines; `||` in a `--step` is fine); a check that is only a `cd`, `pushd`, `set`, `export` or the like (the next
  check would run without it, in the wrong folder).
- Stops, exit 1, with `reason` in the SUMMARY: tracked changes before the checks; a failed step; a step or e2e run over `--step-timeout` (minutes, default 30; its whole process tree is killed, reason `step timed out`); an e2e run that failed or timed out (the gate stops there: `e2e run <n>/<N> failed`, the later runs do not start; `e2ePassed` counts the runs before it);
  HEAD moved or tracked files changed during the checks; the push refused or timed out (3 min,
  `GIT_TERMINAL_PROMPT=0`: a credential prompt fails instead of hanging the background job); the program that started the
  gate ended (a stopped task or a closed shell: the running step is killed, nothing is pushed), so keep the shell that
  starts it open until it ends.
- Before the checks (also with `--from-log`) the remote branch is fetched: commits there that HEAD lacks stop the gate. A
  push that times out is `pushed: true` when `git ls-remote` shows the commit, else `"unknown"`: it may still finish.
- `--from-log <file>`: pushes without running checks only when the file's last `SUMMARY` is a passed `--dry-run` of the
  commit HEAD is on now, of the same `--branch`, and of the same checks: repeat `--chain`/`--step`/`--e2e`/`--runs`/`--remote`
  exactly (the SUMMARY holds their `gateHash`), with at least one step. Anything else → refused.
- Untracked files are not checked (`--untracked-files=no`). Before the gate, list them; delete only the files a
  helper or this job created (name each one in the report), and ask about the rest — never `git clean`.
- An e2e command that repeats itself runs with `--runs 1`; report it as the gate counts it plus the inner runs, e.g.
  `e2e <c>/<d> (each run = <k> runs of <command>)`, with `<k>` from the command line, so nobody reads a doubled count.
- The script runs the chain and then the e2e runs in one process, in `--repo`, with no hook between them. So the e2e
  server is started before the gate, from a detached worktree of the tested commit (`<Repo>-wt-e2e`, SKILL step 3),
  never from `--repo`: a build step there would rewrite the output folder under a running server. That worktree is
  not `--repo`, so the gate's HEAD and clean-tree checks are unaffected; the server's own files there are ignored.
  Stop it by PID and remove the worktree in step 7.

## land.mjs
A reviewed worktree branch lands in one call with
`node "$HOME/.claude/scripts/land.mjs" --repo <main checkout> --branch <name> --gate "<cmd>" [--post "<cmd>"] [--message <text>] [--push-helper gh:<user>] [--no-push] [--base main] [--remote origin] [--timeout <minutes>]`:
it merges main in (append-only conflicts via merge-keep-both.mjs, the generated task list built again with `tasks.mjs build`, anything else, also a file that is new on both sides, aborts), runs the gate in the
worktree, merges exactly the commit the gate ran on `--no-ff` under a lock (exit 12 = main moved: rerun; a commit added to the branch during the gate stops it with "moved during the gate": land again), pushes without force, runs `--post`, removes
the worktree and deletes the branch locally and on origin (only when origin's tip is already merged). `--gate` and
`--post` run through bash (Git Bash on Windows), so `$HOME`, `~` and single quotes work there, with `pipefail`: a failing suite before a pipe fails the gate. Pipe nothing to shorten the output (`detail` holds only its end): a passing gate that ends in `| head` or `| grep -q` can fail with 141. `--timeout` (default 30 minutes) kills the gate's or post's whole process tree; `gateExit`/`postExit` is then 124. When the program that started land.mjs has ended (a stopped task or a closed shell), a running gate or post is killed the same way (129) and nothing more is merged or pushed; `state` says how far it got. Run it from a folder
outside the worktree: a parent shell whose cwd is inside it keeps Windows from deleting it, and the script then
reports `failedStep: "cleanup"` with the exact command to run. Files or commits that reach the worktree after the
gate also give `failedStep: "cleanup"`: the worktree and the branch are kept. After a failed push or post a rerun stops at "not
ahead": `state` lists the commands to finish by hand. A push that timed out has `pushOk: "unknown"` unless the remote already shows the merge: look with `git ls-remote` before anything is undone. A run that was killed after its merge printed nothing:
start it again, and `state` says whether the push is missing and what is left to do. It prints one JSON line (`ok`, `failedStep`, `state`,
`detail`, `mergeSha`, `mergeShaFull` (for ci-check's `--sha`), `gateExit`, `pushOk`, `postExit`, `cleanupOk`); report from it. Also tell the user what these three
hold when they are there: `autoResolved`, the files whose conflict land.mjs resolved by keeping both sides or by building the task list again, which no reviewer saw (look
at those places yourself; a later run does not name them again), `unpushedBefore`, older commits of main that origin lacked and that the push publishes too, and `warnings`, such as
ignored files (a local settings file) that were deleted with the worktree, or are still there after a failed removal. It does not
replace this skill's gate for a project with a profile: pass that gate's chain as `--gate`. Write the gate as
`node "$HOME/.claude/scripts/heavy.mjs" --gate --cache -- <suite>` (`--gate` goes ahead of waiting scoped runs and
waits up to 30 minutes for a slot, not 5): when main has not moved, the merge leaves the reviewed tree
as it was and the gate reprints the pass the implementer or reviewer already got on it instead of running again.
That wait counts against land's `--timeout` (default 30 minutes): pass `--timeout` above 30 plus the suite's minutes.

## ci-check.mjs
- `--repo` = GitHub `owner/name`. Needs a signed-in `gh`; never prints tokens.
- Finds the runs of `--sha` (the full commit id: GitHub finds none for a short one; waits up to 6 × 10 s for them to appear, then until the list stops growing so a second
  workflow is not missed), watches each once, looks once more for runs that appeared meanwhile, prints `PASS|FAIL <workflow> run <id> <branch> (<event>)` and a JSON summary. Exit 0 only
  when at least one run succeeded and none failed. `SKIPPED` = skipped or neutral: not in `passed`/`total`, named in the summary's `skipped`; only such runs → CI unchecked, exit 1.
- `--branch <name>` (the pushed branch) counts only that branch's runs and waits for them. Without it all runs of the commit
  count, and finished runs of an earlier push of the same commit to another branch pass before the new run exists.
- Known flake (`--flaky <regex>`, repeatable; invalid regex → exit 2): reruns the failed jobs once, waits until the new
  attempt has started (otherwise the watch would return the old failure at once), watches again. A run already on
  attempt 2+ gets `note: … already a retry` and no rerun. A refused rerun is reported as `rerunError`.
- `gh` missing, an error or non-JSON answer, or no run for the commit → `{"note": "CI unchecked: <reason>"}`, exit 1.
- Prints each job's name, conclusion and seconds (also in the JSON `jobs`); `--summary-re <regex>` adds the last 5 log lines of each run that match it (`summary`). A failed run's `logTail` holds the LAST 25 error lines, timestamps stripped, each cut at 300 characters (no error line: the last lines of the log). `gh run watch` that returns while the run is still going is repeated until the run is completed or the deadline passes.
- `--no-rerun` reports a known flake without rerunning it. A value may start with `--` unless it is exactly another flag of this script; an unknown option → exit 2.
- `--timeout <minutes>` (default 30, decimals allowed) must exceed the longest job: a project whose CI job takes 47 minutes needs `--timeout 75`. When it passes: `CI unchecked: timed out ...`, exit 3.
- Tests: `GH_BIN=<node script that answers like gh>` and `CI_CHECK_WAIT_MS=10` exercise every path without GitHub.

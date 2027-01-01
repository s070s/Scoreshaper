# Integrator protocol (one approved item)

Inputs: branch `<br>`, worktree `<wt>`, main checkout `<MAIN>`, implementer's tests-to-rerun list, the review's problem list (every severity), adapter (cache rebuild, test discovery, modes), gate adapter (test command, verdict rule).

0. Fix every problem of the review's list, each in a new commit, and rerun the tests they touch.
1. `cd <wt> && git status --short` must be empty, else report `failed`.
2. `git rebase main`. On conflicts follow `references/conflicts.md` of skill branch-merge; for an item also:
   - keep BOTH intents; if both implement the same behaviour (two sounds for one event, two registrations), keep one and remove the other with its tests and docs, and say so;
   - docs: keep both paragraphs, renumber duplicate section numbers, fix references; counts are re-derived once at the end;
   - test expectations (child order, row counts, class lists): merge so both additions are present;
   - generated or binary files (translation binaries, lockfiles, import caches): take either side, then regenerate with the project's tool and verify both sides' keys are present; `.agents/project/TASKS.md` and `tasks/index.json`: once they are the only files left in conflict, run `node "$HOME/.claude/scripts/tasks.mjs" build` in `<wt>` and add both;
   - genuine design collision you cannot judge: `git rebase --abort`, return `needs_owner` with the question.
3. Rebuild caches in `<wt>` (adapter command). Tolerated exit codes per adapter.
4. Choose tests:
   - NEW = tests added by the branch: `git diff --name-only --diff-filter=A main...HEAD -- <test dirs>` -> every mode;
   - TOUCHED = tests that mention any changed source file's basename or class/module name: `git diff --name-only main...HEAD -- <src dirs>`, then `rg -uu -l -F -e <basename> -e <class or module name> <test dirs>` -> strict/debug mode (or the default mode if the project has one);
   - plus the implementer's list.
   Run them with the parallel runner pointed at `<wt>`; judge each with the verdict rule.
5. Red test: rerun it alone 3 times. All green, and the branch changes neither the test nor code it covers -> record as a load flake (suite + mode). A test that main does not have is not run there: run it 10 times in `<wt>` when the 3 reruns were green; any red alone = regression, all green = load flake (record). Any other test: `git worktree add --detach <tmp>/base-<ID> main`, rebuild caches there, run it there and in `<wt>`: once each when all 3 reruns were red, else 10 times each (`repeat_run.sh` of skill `flake-triage`). Red on main (the test itself ran and failed there) = pre-existing (record, do not fix); red only in `<wt>`, a red rerun included = regression of this branch (fix at the root in a new commit, rerun the failing and NEW tests); green in both and in all 3 reruns = load flake (record). Remove the base worktree (step 7's command without `--branch`). Never weaken an assertion, add a sleep or skip a check to get green.
6. Run `"$HOME/.claude/tailor-agents/skills/worktree-item-pipeline/scripts/merge_item.sh" <br>` with `MAIN=<MAIN>` set. Run it with `bash` in this shell (variables as `NAME=value bash <script>`). Its exit code:
   - 0 `MERGED <tip>` -> step 7;
   - 12 `MAIN_MOVED` -> `git rebase main` again (conflicts as in 2), rebuild caches, rerun NEW tests plus any test mentioning a file the new main commits changed (`git diff --name-only <old-main>..main`), retry;
   - 11 `MISSING_REF <name>` / `MERGE_BASE_FAILED` -> the branch or base does not exist (typo, deleted, wrong `BASE`): do not rebase or retry; report `failed` with the printed line;
   - 10 -> read the printed git error; MERGE_RACE = the merge commit is on main but main had moved: do not retry, report needs_owner with the printed line;
   - 14 `LOCK_TIMEOUT` -> the merge lock stayed held (the line names its holder): check that holder, wait, retry; never delete the lock by hand while its pid lives;
   - 13 -> merged, but a machine-local hunk did not re-apply (the file was reset to the committed version): continue with step 7 and report the printed paths (the saved copy of the file and its patch) so the owner can restore it.
   Never merge another way; never push; never stage machine-local files.
7. Verify `git -C <MAIN> log --oneline -1` is the reported tip, then, as a separate command: `cd <MAIN> && node "$HOME/.claude/tailor-agents/skills/parallel-helpers/scripts/worktree.mjs" remove --repo <MAIN> --name <wt> --branch <br>`. It unlinks junctions (`node_modules`) before anything is deleted, prunes, and deletes the branch only when it is merged. Exit 1 = nothing was removed, or not all of it: report the printed `reason`, `error` or `gitSaid` and the files it names, never add `--force` or delete another way; `"branchDeleted":false` = the branch was kept: report why. Not with git's own commands: it is not proven that they leave the target of a junction alone, and the branch delete is a question that you cannot answer.
8. Report (keep it compact; details stay in the run journal):

```json
{"merged": true, "status": "merged|needs_owner|failed", "main_tip": "abc1234",
 "conflicts_resolved": ["file: how both intents were kept"], "flakes": ["suite [mode]: green alone"],
 "preexisting_failures": ["suite: also red on main"], "regressions_fixed": ["sha: what"],
 "tests_run": 42, "summary": "<= 600 chars for the ledger"}
```

# Adapter: example web app (invented, shows the form)

Test commands and verdict: `gate-and-ci-verdict/adapters/example-web-app.md`. A real project keeps its own values in its project profile.

- Main checkout `<project root>`, branch `main`, merge style **no-ff** (`MERGE_STYLE=no-ff`, `MERGE_MESSAGE` = the merge commit's message). merge_item.sh still requires the branch to contain `main` first (rebase or `git merge main` into the feature branch, retest, then merge), so a merge commit never hides an untested combination.
- Bootstrap a worktree: `git merge --ff-only main`, then its own node_modules (a copy to build or run, a junction for type check, lint and unit tests only).
- Tests: NEW = added `*.test.ts`; TOUCHED = tests importing a changed module. Parallel runner: `par_run.sh <wt> 3 <out> 'npx tsx --test {}' <files>` with `VERDICT_ERROR_RE='^(not ok|✖) '`.
- Machine-local files: none tracked (`LOCAL_FILES=""`).
- Hot spots (serialize): shared content schemas, `next.config.ts`, `package.json` and its lockfile.

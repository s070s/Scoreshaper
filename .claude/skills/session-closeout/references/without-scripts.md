# Removing this session's worktrees without the scripts

For step 3 of `SKILL.md`, only when `worktree.mjs` or `remove-folder.mjs` is not there:
1. Remove a `node_modules` junction first (only the link: windows-dev-env `reference.md`).
2. Read `git -C <wt> status --porcelain --ignored` (git deletes ignored files without a word).
3. Then, each as a separate command: `git worktree remove <wt>` (no `--force`; a refusal means uncommitted work:
   report it), `git worktree prune`, `git branch -d <b>`.

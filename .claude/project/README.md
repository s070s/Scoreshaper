# Project records

Specification, task list, resume point, plans and history of this repo's project. Nothing outside this repo is needed.

| Folder | Project |
|---|---|
| `ScoreShaper/` | ScoreShaper |

## Start a session
1. Open `RESUME.md`: the resume task.
2. In the project folder read `HANDOFF.md` (owner rules, how to test), then `SPEC.md`, then `TASKS.md` (`▶ RESUME HERE` marks the next task).
3. Open `tasks/<task_id>.json` (done tasks: `tasks/done/`).

## Keep the tracking true
Run from the repo root (Node 24, no dependencies); every change also rebuilds `TASKS.md` and `RESUME.md`:
```
node .claude/project/tools/tasks.mjs set ScoreShaper <task_id> doing --base <sha> --branch <name>
node .claude/project/tools/tasks.mjs set ScoreShaper <task_id> done --commit <sha>
node .claude/project/tools/tasks.mjs set ScoreShaper <task_id> blocked --error "what failed" --note "how to resume"
node .claude/project/tools/tasks.mjs check            # must print ok before every commit of these files
```
- New tasks: `import <Project> <rows.json>`; subtasks: `split <Project> <parent_id> <rows.json>` (row fields: `ROW-FORMAT.md`); a whole decomposition: `tools/split-import.mjs`. The header of each tool lists its options.
- Statuses: `todo`, `doing`, `blocked`, `blocked_owner` (only the owner can do it), `done`. Change them with `set`, not by hand.
- `TASKS.md`, `tasks/index.json` and `RESUME.md` are generated.

## Old paths
Until 2026-12-31 these files lived in a separate "handoffs" repo. Where an old note or a done task says `Desktop\handoffs\<Project>` or "the handoffs folder", read `.claude/project/<Project>`; `node tools/tasks.mjs` there means `node .claude/project/tools/tasks.mjs`.

## Rules
- Never add secrets, tokens, `.env` contents or credential notes.
- UTF-8, LF. No AI attribution in commits.

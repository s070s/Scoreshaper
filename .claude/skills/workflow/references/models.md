# Applying the model settings

The `workflow:` line shows only the model keys a file sets. `auto`, or a key that is not in the line, is open: the app's menus decide, or skill `model-fit` when `model_fit=on`.

## Main session: `model` and `effort`
The desktop app starts every session with the model and effort of its own menus, and those beat every settings file. So the session switches itself:
1. When: the first message of a new session, before any other work, and right after the user sets either key in this session. Not after a resume or a compaction, and not again once the user picked another model or effort in the menu or in words: their pick wins until they say otherwise.
2. Compare with what runs now (the model name in the system prompt; `$CLAUDE_EFFORT` in a shell command for the effort). Same already: do nothing and say nothing.
3. Desktop app: `set_session_model` and `set_session_effort` of the session tools (load them with `ToolSearch`, query "set_session_model set_session_effort"), both with `session_id` "self". They take a full model id; an unknown one is refused with the list of valid ids: take the newest of the family the key names. They act from the next request on.
4. Terminal (no such tools): the agent cannot switch. Say once which command does it: `/model <name>` and `/effort <level>`.
5. A refusal (a scheduled or remotely started session, or the user says no): go on with what runs, and name it in the report.

A switch in the middle of long work makes the next request read the whole conversation again at full price: do it at the start or between tasks.

## `ultracode`
- `on` is the user's standing yes to multi-agent runs: plan a Workflow for every substantive task (load skill `workflow-authoring` first), not for questions, single edits or a handful of commands. Keep to the session's workflow size, and read the usage first (skill `usage-pacing-and-stable-stop`).
- `off` starts none by itself. The word in a message and the app's own switch still count, and so does `model_fit`.
- The effort level is a separate choice: `ultracode` does not raise it.

## Helpers: `searcher`, `implementer`, `reviewer`
- Every Agent call and every Workflow agent of that type passes the model, and the effort when the value holds one. With a model alone, the effort in the helper's own file stays.
- They replace the pairs that other texts name for the same job: the global Agents rules, `parallel-helpers` briefs, and `MODELS` in the `worktree-item-pipeline` template (`implement` = implementer; `review` and `integrate` = reviewer).
- A helper that fails with a pair the user fixed: say so and ask before another pair does the work.

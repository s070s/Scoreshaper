---
name: project-task-list
description: "Build the task list from the spec: prototype, MVP, complete or N tasks, by a deadline; every requirement covered."
---

# Task list

Turns `SPEC.md` and `REQUIREMENTS.md` into task files in `.agents/project/tasks/`, as many as the asked size, number and deadline allow, so the project can be built from them alone. The file format, the import and the status commands are skill project-tasks; this skill decides what the tasks are and proves nothing is missing.

`T` below = `node "$HOME/.claude/scripts/tasks.mjs"`.

## Inputs
`SPEC.md`, `REQUIREMENTS.md`, `DESIGN.md` (when there is one), `STACK.md`, `CONVENTIONS.md`, `ARCHITECTURE.md` and `config.json` in `.agents/project/`, and the existing `TASK-PLAN.md` and `tasks/` (extend, never duplicate). Missing spec or requirements → skill project-spec first.

## Size, number and deadline
The request names a size ("mvp"), a number ("120 tasks"), a date ("by 1 March") or several of them.

| Size | Takes in | Usual number of tasks |
|---|---|---|
| Prototype | the one flow that proves the idea | 15-30 |
| MVP | only the features the product cannot work without | 40-100 |
| Complete 1.0 | every feature of the first release | 200-500 |
| Large app or game | the same, for a large product | 500-1,000 |
| Mature product | years of releases | 2,500-9,000 |

1. **Estimate** - features x 6, plus 25 % for set-up, testing and fixes (50 features: about 375 tasks). Features are the rows of spec section 4.1 in the chosen release; a spec without it: count its flows. The formula decides, the table is a plausibility check: a small tool needs fewer.
2. **No size and no number named** - ask once, with the estimate for prototype, MVP and complete 1.0 in the question. With `clarify=off` or `blockers`: complete 1.0, named in the report.
3. **Number asked** - aim within about 10 %. Below the estimate: keep the most important features (priority in section 4.1) and move the rest to `later` batches. Above it: never pad or split only to reach the number; say how many the work really needs. The size rule of the task rules stays, so tasks are never made bigger to meet a number.
4. **Limit** - 500 tasks per release, a ceiling and never a target. More: one list per release, and only the first is planned in detail.
5. **Deadline** - a date in the request, else the answer to `deadline=ask`, else none. Tasks that fit = working hours until the date / hours per task.
   - Hours per task: the time per finished task that skill progress-report measures in this project, times the past actual/estimate ratio from project memory. Fewer than 5 finished tasks: another measured project, else your assumption, marked as one and recalculated after the first 5 tasks.
   - Working hours: how many hours a day agents work on it; unknown → part of the one question. Owner steps and waiting times are listed beside the result, never hidden in it.
   - **It does not fit** (also against an asked number or size) → say how many tasks fit and which features would not make it, then ask: fewer features, a later date, or keep both and accept the risk. With `clarify=off` or `blockers`: keep the date, move the least important features to `later`, and name them in the report.

## Batches and TASK-PLAN.md
More than about 50 tasks → plan the whole list as batches and write only the next 30-50 tasks in detail, because later tasks change with what the first ones teach. Up to about 50 tasks: everything at once; a plan file is then needed only for a deadline or for features left for later. "Write all" in the request → every batch now, one after the other (**Write all** below).

`.agents/project/TASK-PLAN.md`:

```markdown
# Task plan
Size: <prototype | mvp | complete 1.0 | N tasks>. Estimate: <features> features, about <N> tasks. Deadline: <date or none>.
Pace: <hours> h per task (<measured on n tasks | assumption>), <hours> h a day: about <N> tasks fit. Checked: <date>.
Writing: <next batch only | all batches>.

| Batch | Release | Goal | Covers | Tasks | State |
|---|---|---|---|---|---|
| B01 | mvp | Set-up and sign-in | FR-001, FR-002, NFR-003, EC-001 | 38 | written |
| B02 | mvp | Orders | FR-003, FR-004, BR-001 | 42 | planned |
| B03 | 1.0 | Reports | FR-010, EC-007 | 30 | later |
```

- `Covers` names every ID on its own, no ranges. `State`: `written` (its tasks exist), `planned` (this list, not written yet), `later` (not part of the asked size).
- The first batch holds the foundation and the first whole feature. Each next one delivers whole features, from data to interface, most important first.
- The BR, NFR and EC of a feature go into its batch; an NFR for the whole product goes into the batch that first can be measured against it.
- **Next batch** - when `T next` says so, or when the open tasks only wait: read the spec and what the last batch changed, correct the plan, recalculate the deadline, write the batch, set it to `written`. `T build` after every change of the plan.

- **Write all** - "write all", "all batches", "to the end", also for a plan that exists already: set `Writing: all batches`, then repeat for each `planned` batch in order: write its rows, `T import`, set it to `written`, `T build`, `T check` and `T coverage` both ok, next batch. No stop and no question between batches, except for a gap only the owner can fill: note it, go on with the batches it does not touch, and ask all of them together at the end. One batch at a time keeps each one checked and lets a new session go on at the first `planned` row. `later` batches stay as they are unless the request includes them. Finished when no row is `planned`. While the project is built, a finished batch still corrects the open tasks after it (`T edit`, `T add`, `T drop`).

## Build the list
Steps 1 and 2 cover the whole asked size; steps 3 to 7 the batch being written.
1. **Inventory** - list every requirement ID (FR, NFR, BR, EC) and every spec item that needs work: each flow, entity, interface, error path, migration.
2. **Groups, in this order** - foundation (project set-up, tooling, test set-up, CI only with `ci=github-actions`, from the `workflow:` line or the project's `Settings:` line), data and migrations, core logic per flow, interfaces per surface, error handling, non-functional work (performance, security, accessibility, observability), docs, release and owner checks.
3. **Cut** - by the task rules below; too big for them → skill task-decompose. A gap or ambiguity in the spec or requirements is asked of the owner (as the workflow `clarify` level allows), never filled by a guess.
4. **Order** - `depends_on` from real dependencies only; foundation first (`T check` reports a later-ordered dependency and cycles).
5. **Fill every row** as skill project-tasks step 3 describes; the row fields are in skill project-tasks (Row fields). Requirement IDs go in `fr` and `br` as `{id, description}`, in `nfr` as `{id, category, description, target, verification_method}` (plain `fr`/`br` texts get task-local IDs that cover nothing); `commands` must exist in the repo.
6. **Owner steps** - each owner-only step (sign-in, device test, approval, purchase) is its own `blocked_owner` task with `human` filled in.
7. `T requirements`, `T import <rows.json>`, then `T check`. A gap found later: `T add` one task or `T edit` a row.

## Prove it is complete
- `T coverage` must print ok: every live requirement ID is named by at least one task or by a `planned` or `later` batch, and no task or batch names an ID that `REQUIREMENTS.md` lacks. Each gap gets a task or its ID in an existing task (`T edit <id>` with `--requirements`, `--nfr` or `--criteria`; it replaces that list, so repeat the entries that stay), then run it again.
- Walk the spec once more: every flow, interface state and error path of the written batch is in some task's scope.
- Every task has at least one acceptance criterion with a verification method, and the last task of each group runs that group's tests.
- Every task meets the task rules below.

## Task rules
Every task meets all seven:
1. **Atomic scope**: one clearly defined job, said in one sentence with no "and"; a fresh agent can do it from its file alone.
2. **Size limit**: at most about 300 changed lines (aim for 100 to 300). Bigger, several components or open design choices → skill task-decompose.
3. **Independent testing**: its result is checkable on its own, without a later task, and it leaves the build and tests green.
4. **No assumptions**: a missing or ambiguous requirement is never guessed or filled with invented behaviour.
5. **Clarification first**: such a gap is a specific question to the owner before implementation, as the workflow `clarify` level allows (`normal` and `thorough` ask; `blockers` asks when no safe default exists; `off` decides and names the choice in the report); a gap that waits for the owner makes the task `blocked_owner`.
6. **Scope control**: no unrelated changes, refactoring or extra functionality; `out_of_scope` names what is left out where the line is not obvious.
7. **Explicit completion criteria**: expected behaviour and acceptance criteria, each with how it is checked (`ac` with `verification_method`, or `done_when` and `verify`; a row without either gets only its objective as its criterion, which is not enough).

## Rules
- Exactly one task owns each change; shared code is its own task that the others depend on (no copies across tasks).
- Report: the size, tasks written and planned, what is left for later, whether the deadline holds and on which pace, the coverage line, and the owner tasks.

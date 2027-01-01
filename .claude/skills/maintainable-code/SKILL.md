---
name: maintainable-code
description: "Refactor, dedupe, split, clean up code; cut tech debt; design lasting code (SOLID, KISS)."
---

# Maintainable code

Every implementation starts with "Before" and ends with "After". Between them pick the part: changing code that exists (cleanup, refactor, dedupe, split, technical debt) → "Existing code"; writing new code that has to last → "New code", after step 1 of "Existing code" when it goes into an existing repo. Restructuring keeps every observable behaviour, output, error and public interface the same unless the owner asked otherwise. The always-on Code rules apply throughout.

Not for choosing the architecture of a new system (skill system-design) or its technologies (skill tech-stack-architect).

## Before
1. Inspect the architecture on the path you will change: which module owns what, what it depends on, who calls it.
2. Pick the simplest design that meets the need and that the next developer can read, test and change. Clean Architecture, domain-driven design, CQRS and design patterns are options, never the starting point: each needs a need of this project you can name (a requirement, a second real use, a measured problem).
3. In doubt whether a principle applies → read its row in `references/principles.md`: when to use it, when not, how to check it.
4. Explain each significant decision (a new layer, module, dependency direction, pattern or public interface) in one or two sentences: what, why, which simpler option was not enough. No such decision → say nothing. A step that needs a yes (a new dependency, a new test setup, replacing a pattern of the project) is asked now.

## Existing code
### 0. Read before changing
- Read `.agents/project/CONVENTIONS.md` and `ARCHITECTURE.md`; none and the repo is new to you → skill project-conventions. Read the neighbouring files of each file to change.
- Follow their naming, coding standards and architectural patterns: a new or moved name, file or module looks like its neighbours.
- Respect the work of earlier developers: before removing or reshaping something odd, find why it is there (`git log -L`, `git blame`, its tests); a reason that still holds stays.
- Prefer consistency over a new pattern: reuse the existing helper, error handling and layering. Never swap an existing pattern for a preferred one; when the pattern itself is the problem, report it and ask.

### 1. Safety net first
- Run the tests that cover the code (the changed modules and what depends on them) and record the result. With `tests=off` write no new tests: name the uncovered code in the report. Else code with no tests around it → write characterization tests in the project's existing test setup first (they pin today's behaviour, bugs included); no test setup at all → adding one is ask-first.
- Start from a clean tree (commit first, as the workflow line's `commit` allows, or note the starting commit).

### 2. Find the problems with tools, not by eye
- Duplication: `ast-grep` patterns for repeated shapes, `rg -c` for repeated literals and calls, and the stack's analyzers (skill code-health).
- Size and complexity: `tokei` per file, the linter's complexity rules; long functions, deep nesting (more than 2 levels), long parameter lists.
- Responsibility: a file or function whose description needs "and" (parses and validates and saves), a module imported for one small part, a change that always touches the same set of files together, global state shared across modules.
- Unnecessary abstractions and dead weight (search for callers and implementers): an interface or base class with one implementation, a wrapper that only forwards, an option or parameter nobody varies, code nobody calls.
- List each finding with `path:line` and the smell before changing anything.

### 3. Plan the target
- One responsibility per function and per module; name each by what it does.
- One source per rule, constant and piece of knowledge; callers depend on it instead of copying it.
- Abstract only on a second real use; three similar lines that differ in meaning are not duplication. An abstraction that does not earn its place is inlined.
- Small interfaces between modules: pass data in, return results; no reaching into another module's internals; dependencies point one way (no cycles).
- Keep the project's existing structure, naming and idioms; follow its conventions for where new modules go.

### 4. Change in small steps
One mechanical move per step: extract function, extract module, move, rename (every reference updated with `rg -F` or ast-grep, docs included), replace duplicate with call, inline, introduce parameter object, split file. After each step: build and the covering tests green (`test_each_task=off`: the build only; the covering tests run once before the first and once after the last step), then commit as the workflow line's `commit` allows (one refactor kind per commit, message in the repo's style). A failing step is undone, not patched forward.

### 5. Finish
- Diff review: no behaviour change (same outputs, errors, logs, public signatures), no dead code left, no new dependency, no unrelated reformatting.
- Run the formatter and linter on the changed files and the full covering test set.
- Report: findings fixed (`path:line` before → after), what was left and why (for example no second use yet), test result.

## New code
Read `references/new-code.md` before writing new code that has to last: ownership of the feature, smallest design, separation, performance and resources, no short-term fix.

## After
Check the diff, fix what fails, then run the checks again. How to do each check is in `references/principles.md`.
1. SOLID, DRY and KISS: only the rows the diff touches.
2. Unnecessary abstractions and duplicated logic: "Find the problems with tools" above, on the changed files.
3. Dependency direction: list the imports the diff adds. None points from the decisions to UI, files, network or database, and none closes a cycle.
4. Build and run the related tests, as the workflow line's `test_*` keys say.
5. Report the architectural debt that remains: `path:line`, what it costs, the smallest fix. None found → one line that says so.

## Gotchas
- Layers, interfaces or a pattern in a small script: the principle was applied without a need. One file with clear functions is finished.
- A "cleanup" that changes an error message, log line or default is a behaviour change: ask first.
- A new pattern beside the old one leaves two to maintain.
- Code that looks dead may be reached by name (reflection, config, routes, scripts): search for the string too.

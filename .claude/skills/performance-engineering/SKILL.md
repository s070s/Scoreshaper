---
name: performance-engineering
description: "Profile and speed up a slow app: baseline, hotspots, load tests, one measured change at a time."
---

# Performance engineering

Finds why something is slow, makes it faster with proof, and keeps it fast. No change without a baseline.

Not here: comparing two commands or counting code → skill measure. The scores of a page → skill lighthouse. A design for load that does not exist yet → skill system-design. The request names a new database, search engine, cache or broker → skill tech-stack-architect decides and records it; only the measuring is done here.

Every build, test, profile and benchmark run below is a heavy job: `node "$HOME/.claude/scripts/heavy.mjs" -- <cmd>` (it
runs at below-normal priority, so baseline and later runs share the same conditions; keep the PC otherwise idle).
Output and profiles go to `<temp>/perf/`, never into the repo. Servers are the exception: start them through
`.claude/launch.json` or the preview tools, never a shell, and stop them by PID when done.

1. Plan: `node "${CLAUDE_SKILL_DIR}/scripts/plan.mjs" <project folder>`. It prints each stack it finds, the tech guides
   to read, the command per role (tests, coverage, analyze, security, cpu, memory, benchmark, load, page) of the first
   tool that is ready (several where the tools do different jobs, such as types and lint), and the missing tools in lists. The plan ends with what its "install now", "only after the user
   agrees" and "by hand" lines mean (skill fresh-pc-setup, `-DryRun` first); ask the "only after the user agrees" lines
   together with the goal questions of step 2, never run them before a yes. The project's own scripts (package.json,
   justfile, mise tasks) come before the printed commands.
2. Goal: what to make faster and how it is measured (a request, a page, a frame, a job, startup). Take it from the
   request; ask only when the request names none. Read the guides' Performance and Errors sections for the stack.
3. Correctness first: before any speed work the tests and the security commands must pass, and the project must build and
   pass the analyzers, linters and type checks it has set up itself, with its own settings (.NET: `dotnet build -c
   Release` without the plan's `-warnaserror -p:AnalysisMode=All`). A failure → skill debug-protocol, fixed first;
   measurements of broken code are worthless. Findings of rules or tools that only the plan adds go into the report, not
   fixed first (skill code-health fixes those).
4. Baseline: release or production build with symbols (the plan's notes say how), representative input and data size,
   warm-up runs, at least 10 measured runs or the tool's own statistics (hyperfine, BenchmarkDotNet, criterion,
   pytest-benchmark, Lighthouse median of 3 or more). Record per metric the command, median, min and max (or the
   tool's confidence interval) in `<temp>/perf/baseline.md`, plus the other metrics the tools report (memory,
   allocations, p95/p99 latency). Keep the single runs as well, in `<temp>/perf/baseline.json`: the export of hyperfine
   (`--export-json`) or `{ "<metric>": [<runs>] }`; step 6 reads that file. Load and stress runs: first read
   `references/load-and-regression.md`.
5. Profile the goal scenario: cpu first, then memory or allocations when time goes to GC or the heap grows; database
   time with the query plan; pages with the Lighthouse or trace breakdown. A running server is profiled by attaching
   to its PID for a fixed duration where the plan's notes give a form for that; else start it with the printed command.
   Read the code on the measured path (what the profile shows, and its callers), not every file. List the hotspots with
   `path:line`, inclusive and self time, and rank them by impact: share of the time x how often the scenario runs.
   For each, read its row in `references/topics.md` (runtime, database, architecture): how to confirm it, what helps.
6. Change loop, one hypothesis at a time, highest impact first. Before each change write the expected gain with its
   reason ("the query is 60 % of the request, the index should remove most of that"); a hotspot of 5 % can never give
   more than 5 %. Change → tests pass → measure exactly as in the baseline →
   `node "${CLAUDE_SKILL_DIR}/scripts/compare.mjs" <temp>/perf/baseline.json <temp>/perf/new.json`,
   which says better, worse or no clear difference per metric (`--higher <metric>` where more is better).
   Keep it only when the new range (min to max, or the confidence interval) does not overlap the baseline's,
   a second measured run confirms it, and no other recorded metric got worse beyond its own range; otherwise revert
   your own change. After a kept change `new.json` is the baseline of the next one; keep the first file for the report.
   Apply the guides' rules (algorithm and data structure, I/O and round trips, batching, caching with
   correct invalidation, allocation) before micro-tuning. Never trade correctness, security or a documented behavior
   for speed. A gain that makes the code harder to read needs its reason and its figure in a comment; a small one is not
   worth it (skill maintainable-code).
7. Stop when the goal is met, when the top hotspot lies outside the project's code (network, disk, an external
   service, the engine), or after two kept-nothing changes in a row. Name what remains and why.
8. Keep it fast: each kept change gets one guard against getting slower again, a counting test first, a benchmark
   comparison where only time shows it. How: `references/load-and-regression.md`, "Keep the improvement".
9. Report: a before/after table per metric (tool, runs, median, range), each kept change by `path:line` with its
   expected and real gain, its trade-off (memory, complexity, older data) and its guard, reverted ideas in one line each,
   the bottlenecks that remain with their share, and the tools that could not run with the reason.

Rules: report only measured speedups, the expected gain is a guess to test; compare only runs made the same way; a profile from a debug build or an
attached debugger does not count; load tests only against the user's own local or test servers and after a yes; new dependencies,
installs, an index on a live database and a changed architecture are asked first; query plans that
execute the query (`EXPLAIN ANALYZE`, `SET STATISTICS`, pgbench) only on a local or test copy of the database, with
writes inside a transaction that is rolled back.

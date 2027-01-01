---
name: flake-triage
description: Use when a test or CI check sometimes fails or hangs, or someone proposes rerun-until-green, sleep, longer timeout or skip.
---

# Flake triage

A "flake" is a hypothesis, not a diagnosis: most are real bugs (a product bug that shows 1 run in 6, a test racing its own fixture, an ordering difference between operating systems). **"Passed on rerun" is never a fix**, and loosening an assertion, adding a delay, raising a timeout or skipping a check is never the fix either. Instead of raising a timeout, find what the test waits for and poll that. Never call a flake unfixable: a 1-in-6 failure is a bug with a low trigger rate.

REQUIRED BACKGROUND: `debug-protocol` (root cause before fixes). Test commands and verdict rule: `gate-and-ci-verdict` (its adapter). Project injectors and pins: `adapters/<project>.md`. A `.claude/project-profile.md` found by walking up from the working directory (the profile of parallel-helpers / gated-ship; it may sit at the workspace root, above the repo) is a second source for the same facts: read it before asking.

## Repeat runs

Repeat one test with `bash "$HOME/.claude/tailor-agents/skills/flake-triage/scripts/repeat_run.sh" <N> [-L <K>] [-P <K>] [-z] [-p '<regex>'] -- <the one failing test or file>`, started through `heavy.mjs` (no `--cache`: a cached pass is not a rerun). Run it with `bash` in this shell (variables as `NAME=value bash <script>`).
- It judges each run with `verdict.sh` of `gate-and-ci-verdict`: the adapter's error pattern goes into `VERDICT_ERROR_RE`, and a run that reports 0 tests fails unless `-z` allows it.
- A name filter that matches nothing (`node --test --test-name-pattern` then counts the file as one passed test) and a skipped test still look like a pass. So give `-p '<regex for the line of the passed test, with its name>'`, which fails a run whose log lacks that line; for `node --test`: `'^ *(✔ <name> \(|ok [0-9]+ - <name>$)'`, with a backslash before special characters of the name (`(`, `[`, `.`, `+`, `?`). A runner that prints no names of passed tests needs its verbose option first (`pytest -v`, `dotnet test --logger "console;verbosity=normal"`). Without `-p`, check in the first log that the test ran and was not skipped.
- The script kills its load (test copies with their child processes, CPU loops) when a run ends or it gets Ctrl+C or TERM. A hard kill of the script leaves them to their own timeout, VERDICT_TIMEOUT + 40 s, which on Windows can miss a native grandchild such as node.

## Triage

```
red -> hang/timeout? -> read the log for an error first
    -> rerun ALONE 3x
         all green       -> LOAD-ONLY candidate  -> reproduce under injected load (step 4)
         some red        -> REAL NONDETERMINISM  -> instrument (step 3)
         all red         -> run on main (detached worktree)
                               red on main  -> PRE-EXISTING (record; fix as its own item)
                               green on main -> REGRESSION of this change (fix at root)
    -> red only on CI/other OS with a different but plausible result -> PLATFORM ORDER/PRECISION (step 5)
    -> red only after N runs -> STATE RATCHET (shared state survives between runs)
```

1. **Hang first.** A timeout (exit 124) is almost always an error inside an async path that never resumes, not a slow machine. Read the log for error markers before rerunning anything.
2. **Rerun alone 3x**, same mode as the red (debug-mode flakes and plain-mode flakes are different suites). Record suite + mode + results.
3. **Instrument, don't guess.** Compare cheap counters between a passing and a failing log (frames elapsed, items spawned, retries); probe the whole population, not one sample; A/B against the unmodified file before blaming your change (an A/B proves a count is OLD, never that it is HARMLESS). A warning that names its cause is a diagnosis to check: compare the numbers it prints with the code that decided to print them, and make surviving warnings print the measured quantity. If the first fix does not change the symptom, stop stacking guesses and take a new measurement.
4. **Reproduce load-only failures deterministically** with the project's load injector (adapter) or by running the suite under the same parallelism that failed. A fix is proven only under the same reproduction.
5. **Platform differences:** directory listings are sorted on Windows/NTFS and arbitrary on Linux CI; floating-point and physics edge cases differ; compare the values drawn in the CI log with a local run of the same seed.

Looking for the cause, or writing the fix -> `references/root-causes.md` (causes by signature with their fixes; tests that depend on a bug and proxy guards).

## Proof standard

- A flake fix needs: root cause written in the commit message; **10 runs alone (each mode that failed) + 3 runs under the load that failed** of the one failing test or file (never the whole suite for each run; run the whole suite once at the end), all green and with the test passed in the log, not skipped; for CI-only causes, two green CI runs.
- Load for those 3 runs: the project's injector (adapter) when it has one. `-L <K>` runs K CPU loops beside the test (K = the number of CPU cores) and fits every test. `-P <K>` runs K copies of the test itself: only for a test whose runs each have their own state (temp folder, port, save file, DB rows), or when shared state is the suspected cause; otherwise the copies break each other and the script makes the red. A `warning: ... copy ... ended` line means that run had less load than asked: it does not count as a run under load. No line comes for a copy that ends by itself in the second half of the run or less than 3 s before its end. A `warning: ... copy ... failed` line is a red of the test under load (unless the copies share state): the flake is not fixed; raise `<N>` until a measured run is red too and read its log.
- One commit per suite; never mix a flake fix with a feature.
- Prove the test still has teeth: reintroduce the defect (or the old wait) and watch it go red.
- Unresolved: no silent quarantine. Leave the suspected mechanism and the repro recipe next to the assertion, record it in the ledger's "Flakes to sweep" list, and file an item.

## Inside a merge pipeline

Integrators rerun a red test alone 3 times. All green, and the branch changes neither the test nor code it covers -> record as a load flake and continue. A test that main does not have is not run there (a missing test fails too): run it 10 times on the branch when the 3 reruns were green; any red alone -> regression, all green -> load flake (record). Any other test: A/B before the merge, on main and on the branch: once each when all 3 reruns were red, else 10 times each with `repeat_run.sh` (a bug that shows in 1 of 6 runs passes 3 reruns more often than not). Red on main (the test itself ran and failed there) -> pre-existing (record, don't fix in this item); red only on the branch, a red rerun included -> regression (fix); green on both and in all 3 reruns -> load flake (record). The coordinator sweeps the recorded flakes later with this skill; a flake list that only grows means CPU is oversubscribed (see `usage-pacing-and-stable-stop`).

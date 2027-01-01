# Adapter: example web app (invented, shows the form)

Test commands and verdict: `gate-and-ci-verdict/adapters/example-web-app.md`. A real project keeps its own values in its project profile.

- Load injector: `APP_STALL=<max_ms>[:pct]`, read by the test server, which then delays that share of its answers. Recipes: `2500:4` lumpy, `100:100` every answer slow.
- Known CI flake: a web font fetch during the build: rerun the failed jobs once; a second failure is real.
- Typical causes here: tests sharing a temp folder (each test its own `mkdtemp`); real timers (use the node test runner's `mock.timers`); unsorted `fs.readdir` feeding output order (Linux differs from NTFS); time zone or locale formatting (pin `TZ` and the locale); unmocked `fetch`.
- E2E: wait for UI state, never fixed sleeps.
- Proof runs: `repeat_run.sh 10 -- npx tsx --test <file>` with `VERDICT_ERROR_RE='^(not ok|✖) '`, then the same command under load with the injector, `APP_STALL=<the recipe that turned it red> repeat_run.sh 3 -- ...` (`-L <K>` adds CPU load). Never `-P`: its copies share one data folder.

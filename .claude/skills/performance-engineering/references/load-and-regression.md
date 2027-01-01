# Load, stress and regression tests

## Load and stress
Only against the user's own local or test servers, and only after the user agreed: a load run can fill disks, send mails and lock a shared database. `plan.mjs <project folder> --roles load` names the tool and its command.

| Kind | Question | How |
|---|---|---|
| Load | Does it hold the expected peak? | the peak from `DESIGN.md` or the requirements, 5 minutes after warm-up |
| Stress | Where does it break, and how? | raise the number of clients in steps (for example 10, 25, 50, 100, 200), one minute each, until errors appear or the rate stops rising |
| Spike | Does it recover? | normal load, a short jump to several times of it, normal load again |
| Soak | Does it leak? | normal load for an hour or more, memory and connections noted at the start and the end |

1. Write the pass line first: response time at the 95th and 99th percentile, error rate, requests per second. Take it from the requirements; none → ask.
2. Use data of real size and a mix of real requests. Outside services (mail, payment) are replaced by stand-ins.
3. The load tool must not be the bottleneck. Watch its own CPU; on one PC note that both share it.
4. Record per step: clients, requests per second, 50th, 95th and 99th percentile, errors, CPU and memory of the server.
5. The limit is the step where the rate stops rising while the response time grows. Profile the server at that step: that is the next hotspot.

Check: errors are counted, not only times. A fast run full of error answers has failed.

## Keep the improvement
Every kept improvement gets one guard, so that it cannot get lost unnoticed. Prefer the first kind that can show the gain.

1. **A count in the normal test suite**: number of queries, outside calls, allocations or items visited. It gives the same answer on every PC. Example: "the order list runs 2 queries for 50 orders".
2. **A growth check in the test suite**: count the steps for n and for 4n items and assert that they grow as expected. Counts again, no clock.
3. **A benchmark comparison** when only time shows the gain: a project task that runs the benchmark of the older version and of the new one on the same PC, in the same session, and then `compare.mjs <old.json> <new.json> --max-worse 10`. Exit code 1 means slower. Run it before a release, not with every test run.

Never assert a time in the normal test suite, and never compare with a figure from another PC: both fail for reasons outside the code. With `ci=off` on the workflow line no CI job is added for this.

Check the guard once: undo the improvement, see the guard fail, put it back.

## Find the commit
Something became slower and nobody knows when:
1. Confirm it: the benchmark on the last known good version and on today's, same PC, same session, with `compare.mjs`. "No clear difference" → stop, it is noise.
2. In a separate worktree run `git bisect start <bad> <good>`, then for each step build, run the benchmark and compare with the file of the good version. `git bisect run <script>` does it alone when the script exits with 0 for good, 1 for slower and 125 for "does not build".
3. `git bisect reset`, remove the worktree. Read the commit it names: the cause is a hypothesis until the change without it is fast again.

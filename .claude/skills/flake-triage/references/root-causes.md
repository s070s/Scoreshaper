# Root causes and their fixes

| Cause | Signature | Fix |
|---|---|---|
| Waiting a fixed number of frames/ticks/ms, then reading once | fails under load or on slower CI runners | poll the condition with a cap, stop when true |
| Two clocks: wall-clock deadline vs engine/game time | passes on a quiet machine, fails loaded | measure and wait in the system's own time or on its own state |
| Unseeded or global randomness, weather, time of day, ambient spawns | rare different outcome | seeded streams; pin weather/time; hold ambient spawners for the test |
| Unsorted directory scan feeding a seeded pick, list or save | green locally, red on CI with a plausible different value | sort every scan that feeds an ordered structure; guard it with a test |
| Shared on-disk state between runs or parallel copies (save files, temp dirs, ports, DB rows) | fails after N runs or when two sweeps overlap | per-test isolated state, reset at start; one sweep per suite set; per-test locks |
| Physics/space not settled; destroyed objects still present for a frame | rays report clear, leftover colliders hit | wait for real physics frames / the object's removal before asserting |
| Child process prints nothing under heavy load | empty capture, never a wrong one | relaunch on empty capture only; count attempts as evidence |
| Test passes only because of a bug, or asserts a proxy | goes red when a real fix lands | A/B the fix, ask what the test needed the old behaviour for; assert the real invariant |
| Test runner itself never launched (exit 127, empty log) | harness flake under load | treat as infrastructure: rerun is evidence, but cap parallelism |

## Tests that depend on the bug, and proxy guards
- Ask "what would change this assertion for a reason that is not a bug?": a hard-coded count, a duplicated list or an implied flag smells. Derive the expected value from the production source; for a planner, assert on the plan it outputs, not on one action's validity. Watch for tautologies (`check("...", true)`).
- A test branch that gets its setup by omission silently inverts when a default changes: state both branches. Long end-to-end tests assert liveness at the end; one that keeps its subject alive on purpose (god mode) says so.
- A convention copy-pasted instead of inherited is audited by enumerating what SHOULD hold it, not by reading the files that do; release an acquisition (pause, lock) on teardown, not only in the dismiss handler.
- Reports, briefs and review findings are snapshots: verify each premise at HEAD (`git log -S`), say plainly when it does not reproduce, and still fix the real residue.

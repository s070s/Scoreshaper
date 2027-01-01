# What the figures mean

- **Total** leaves out dropped tasks. Tasks that wait for the owner count as remaining, but not in the time left.
- **Working time** is the time with activity in a session: a gap over 15 minutes is idle (`--idle <minutes>` changes the limit). Sessions and helpers that ran at the same moment count once. A long run measured by `heavy.mjs` counts as work.
- **Wall-clock time** runs from the first to the last moment of a session, pauses included.
- **Time left** = working time per finished task × tasks that can be worked on (× the ratio, when given). The range compares the pace of all that time with the pace of its newest quarter.
- **Sureness**: low under 5 measured tasks, medium under 20 or when the pace changed by more than half, else good.
- A session belongs to the project it was started in. Records are read for their times only.

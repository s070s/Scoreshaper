# ScoreShaper SS-PERF result (2026-12-14)

Before = 2.5.0 (`BASELINE-2.5.0.md`, app 79ace27). After = app main `ef4fbf3` (pushed), measured with the same hidden-desktop script
(`media-pipeline/capture-perf-baseline.ps1`, result `%TEMP%\claude\ss-perf\ui-final`, 9.1 min, 0 problem reports) and the Core budget tests
(`tests/GuitarProWizard.Tests/Budgets`, run with `SCORESHAPER_BUDGETS=1`, command in the app's MAINTAINING.md).

| Budget (owner 2026-12-11) | Before (2.5.0) | After | Result |
|---|---|---|---|
| Cold start under 1.5 s | 3.12 s | 1.15 s p50, 1.23 s max | pass |
| Editor key or click to screen, 50 ms p95 (score) | type a fret 77 ms (miss) | every phase 12-39 ms p95; single samples up to 69 ms (length), one 271 ms delete and one 224 ms page move | pass at p95 |
| Same, piano roll | first draw (F3) 455 ms | F3 47 ms; every roll phase 4-30 ms p95 | pass |
| Play to first note within 30 ms | 25-26 ms p95 (Core) | 10-13 ms p95 with a silent output; real synth predicted 13-26 ms (not measured: GS synth would not open) | pass (Core) |
| MIDI key to note-on within 30 ms | under 0.01 ms (Core) | 0.005 ms p95 (Core); real keyboard and driver not measured | pass (Core) |
| A 1000-bar song opens within 1 s | 2.0 s p50, 3.5 s first | 1.34 s p50, 1.85 s max (Core 1.3-1.5 s; alphaTab XML parse is the floor) | miss |
| No UI freeze over 100 ms | open up to 3.5 s; 200-375 ms after each edit | none while editing (roll and score), except two single samples; open: 6 freezes up to 364 ms; library opens up to 462 ms | miss (owner decides) |
| Memory with the 1000-bar song open | 1.7 GB | 456 MB peak | pass |
| 50 library songs opened and closed | 412 MB, +6.5 % | 375 MB, +8 % (Core live heap 0 %) | pass |
| Memory under 500 MB on the library run | about 2.0 GB every preset | unchanged on main; branch `perf-memory-budget` (725eddf, not merged) gives 0.8-1.45 GB but 9-45 % slower | miss (owner decides) |
| Score tools and Undo/Redo within 1 s, whole 1000-bar song | 32 of 66 miss, worst 38 s | all under 1 s except Repeat Selected 1.2 s (accepted) | pass |
| Batch speed at least the baseline | baseline | unchanged code path on main | pass |

## What changed (app repo, 79ace27..ef4fbf3)

- Tools: id source and hash sets instead of whole-song scans (NoteCommands, Selection, roll tools, chord caches, LayoutWriter, Half/Double).
- Edits: the song's sound is written on a pool thread (SongReadGate; drawing and saving mark the song touched instead of waiting); range check and overview only for changed bars.
- Open: no-GC region and compacting collect for big songs, read on a pool thread with an "Opening..." cover, warm-ups after the first window.
- Start: ReadyToRun (+41 MB zip), lazy Editor/Audio/Settings pages, source-generated settings JSON, key table and MIDI scan after the window.
- Play: setup messages before a 10 ms lead, settings the synth holds are not resent (a bank change resends the program), notes-only loops wrap without a chase.
- Backups: the 5-minute backup copy (5-7 s on 1000 bars) is made on a pool thread; after 3 copies spoiled by edits the next is made on the window's thread.
- Review fixes (Opus): sound thread could crash during a no-GC region; double save question on open; bank vs held program; region size from a damaged file; doubled range warning; lost show error; spoiled sound after a timed-out edit.
- Guard: 13 budget tests (own category), each proved to fail with a deliberate slowdown.

## Open for the owner

- Big songs: opening over 1 s with 0.1-0.4 s freezes, and the library run over 500 MB, come from alphaTab building the whole Guitar Pro XML tree in memory. Meeting them needs an own streaming GPIF reader (several thousand lines, compared against alphaTab on all 1,163 Metal songs) or accepting today's levels.
- Real-device checks not possible here: Play-to-sound on the Windows GS synth (it stopped opening after the setup probe; a restart should bring it back) and a real MIDI keyboard.

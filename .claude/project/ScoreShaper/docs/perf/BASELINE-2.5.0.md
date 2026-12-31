# ScoreShaper 2.5.0 performance baseline (SS-PERF-BASELINE, 2026-12-13)

Measured on app repo 79ace27 (2.5.0 plus the benchmark command; no app change), Release builds, this PC (i5-9600K 6 cores,
32 GB, Windows 11), below-normal priority through heavy.mjs, other sessions sometimes using the PC. Song library:
`C:\Users\GS\Desktop\Metal` (1,163 songs); stress songs: CORPUS.md ("the 1000-bar song" = long-1000-bars-6-tracks.gp).

Raw tables and the full hotspot reports are in `baseline-2.5.0/`:
- `ui-table.txt`: the desktop app on a hidden desktop (`media-pipeline/capture-perf-baseline.ps1`, perf.log probes).
- `core-baseline.md`: the Core side (`tests/GuitarProWizard.Benchmarks baseline`: open, every score tool with Undo and
  Redo, piano roll, Play, MIDI key).
- `library-run.json`: the command line tool over the library with the six Library check presets (`measure-library-run.ps1`).
- `hotspots-ui.md`, `hotspots-core.md`: CPU and memory traces (dotnet-trace, dotnet-counters) behind every miss.

## Budgets

| Budget (owner 2026-12-11) | Measured 2.5.0 | Result |
|---|---|---|
| Cold start to first window under 1.5 s | p50 3.12 s, max 3.12 s (5 starts) | miss |
| Editor key or click to screen, p95 50 ms (score view) | move 23, type a fret 77, length 41, delete 47, copy/paste 35, extend selection 19, page/bar 42 ms | miss (type a fret) |
| Same, piano roll | pencil 39, drag 41, box select 5, erase 40, velocity lane 25, scroll 9, zoom 5 ms; first draw (F3) 455 ms | miss (first draw) |
| Play to first sound within 30 ms | from the start 25.0 ms, from the middle 25.5 ms p95 (Core, to the note-on handed to the output) | pass |
| MIDI keyboard key to sound within 30 ms | Core step under 0.01 ms; the Windows input and output parts are not measured yet (SS-PERF-PLAY adds the probe) | pass so far |
| A 1000-bar song opens within 1 s | app 2.0 s p50, 3.5 s first open; Core 3.3 s warm, 4.3 s cold | miss |
| No UI freeze over 100 ms | open: 11 (up to 3.5 s); 200-375 ms after each score and roll edit; F3 517 ms; 10% of library opens 200-1,100 ms | miss |
| Memory under 500 MB on the library run | command line: about 2.0 GB peak on every preset; app with 50 library songs opened and closed: 412 MB, growth 6.5% (pass) | miss |
| Memory with the 1000-bar song open (Editor budget) | 1.7 GB peak working set, 927 MB managed heap | miss |
| Score tools and Undo/Redo within 1 s on the whole 1000-bar song | 66 tools measured: 32 miss (8 did not finish in 90 s, euclid-pattern 38 s, repeat-selected 31 s); undo max 437 ms (pass); redo up to 38 s | miss |
| Batch speed at least the baseline | this table is the baseline (below) | - |

Batch speed (1,163 songs; every preset: Failed 1 = the damaged Mind Storm file; C/Am 724 failed and Drop D 384 failed,
the same refusals as MAINTAINING.md's Library check plus that file):

| Preset | Seconds | Songs per second | Peak MB |
|---|---:|---:|---:|
| Practice parts of about 16 bars, repeats left out | 402 | 2.9 | 2040 |
| Whole songs as MIDI files | 71 | 16.3 | 1288 |
| Whole songs as Guitar Pro files | 507 | 2.3 | 1993 |
| Songs moved to C/Am | 314 | 3.7 | 2013 |
| Songs retuned to Drop D | 648 | 1.8 | 2017 |
| Whole songs, one file per instrument | 562 | 2.1 | 1995 |

## Hotspots per miss (ranked; details and call paths in the two hotspot reports)

**Cold start (3.1 s; SS-PERF-START).**
1. Building the whole main window before it shows: `MainWindow.InitializeComponent` 25% (Editor, Settings, Audio and roll pages built although only Start shows) and the first layout of that tree 25-35%.
2. First System.Text.Json use for the settings: 13-15% (`SettingsStore.TryDeserialize`, `WizardSettings.Clone`).
3. `EditorTools`/`EditorKeys` tables built for the Editor page: 6%.
4. MIDI input device scan on the UI thread: 3%.
5. Underneath: no ReadyToRun, so everything is JIT-compiled on the UI thread.

Not the cause: the library song count (8 ms on a pool thread).

**Opening the 1000-bar song (2-3.5 s, 1.7 GB; SS-PERF-OPEN, SS-PERF-MEMORY).**
1. alphaTab's XML parser builds a full object tree of the 36.5 MB `score.gpif`: 61-68% of the time and about 1.2-1.4 GB allocated per open. The garbage collection of that tree is 65-70% of the wall time: the same load takes 0.89 s in a no-GC region and 1.3 s with a 1.5 GB gen0 budget, against 3.0 s.
2. alphaTab turns the tree into the model: 11-14%.
3. `NestingGuard.CheckXmlText` reads the XML a second time, one character at a time: 4-7%.
4. The first open in a session adds about 1 s of one-time warm-ups on the UI thread (`ScoreReader` and `SheetRenderer` static constructors).
5. Everything runs on the UI thread, so the window freezes.

Memory: what stays after the open is about 170 MB; the peak is the parse.

**Freeze after every edit (200-375 ms; SS-PERF-EDIT, SS-PERF-FREEZE).**
1. `EditorTransport.PrepareAhead` rebuilds the whole song's playback sound on the UI thread 400 ms after every edit, even when nobody presses Play. It does three passes:
   - writing MIDI: 35%
   - parsing it for the tempo clock: 33%
   - parsing it again and sorting about 190,000 events with a LINQ three-key sort: 33%

The drawing itself is small: the edit shows in 30-77 ms, and `SongOverview.Rebuild` (10 ms per frame) is the biggest piece of that.

**Piano roll first draw (455 ms; SS-PERF-EDIT).**
1. `MidiInputHub.SetVoice` opens the Windows synth on the UI thread: 75%. It also costs 375 ms at app close and 114 ms at start.
2. The other tracks are read: 11%.
3. Whole-song ruler and dynamics scans: 12%.

**Score tools (SS-PERF-TOOLSRUN).** Three causes explain nearly all 32 misses:
1. `NoteCommand.NextNoteId` and `RhythmCommand.NextBeatId` search the whole song for the highest id once per added note or beat. The cost is new notes × all notes, and euclid-pattern allocates 8.9 GB. This is 51-98% of the time in 11 tools: harmonize, chord-builder, chord-progression, map-subdivision, random-pattern, ostinato, polymeter, polyrhythm, euclid-pattern, repeat-selected and new-track.
2. `Selection.Atoms` removes duplicates with `List.Contains` over everything collected so far: 95-99% of the six select tools. The same code runs on add and subtract clicks with a big selection and in the roll tools.
3. `ChordWriting.CollectBeats` uses the same `List.Contains` pattern: 88-93% of arpeggio and strum, 13% of chord-builder.

The roll tools (set-length, build-chord, flip, chop, split-at-grid, ...) add `RollChangeCommand.SetPlacedAndDynamics` and further list scans. Only two of them were traced.

**Library run memory (2 GB; SS-PERF-BATCH, SS-PERF-MEMORY).**
1. Five songs at once, biggest first: `BatchProcessor.SongsAtOnce` is min(cores - 1, RAM / 700 MB), and the memory limit never bites on 32 GB.
2. One big song alone peaks at about 1 GB, because each song is parsed three times: read 59%, write 30%, and `OutputValidator.CheckGuitarPro` re-reading the written file 18%.
3. Server GC keeps more memory than is live: 3.2 GB against 1.7 GB peak with workstation GC.

There is no growth: memory only falls as the songs get smaller.

**Other slow opens seen.** wide-20-tracks-300-bars.mid takes 8.7 s: `MidiFileReader.KeyFor` walks all track chunks once per note (98%). A MIDI open spends 54% in the alphaTex text round trip (`MidiImporter.ToScore`).

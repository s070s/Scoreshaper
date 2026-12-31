# ScoreShaper Core hotspots behind the baseline misses (SS-PERF-BASELINE)

App repo head 79ace27 (Release, .NET 10), nothing changed in it. Method: dotnet-trace thread-time samples (speedscope) of the Benchmarks child (`baseline-tool`), a scratch probe (stage timers + `GC.GetAllocatedBytesForCurrentThread`, outside the repo), dotnet-counters on the CLI, plus GC knob experiments by environment variable. Shares are of the sampled time under the tool run; a sample of a stopped tool covers its first ~30 s. Scratch: `C:\Users\GS\AppData\Local\Temp\claude\ss-perf\hot-core` (traces\, probe\, analyze.mjs, tags.mjs, counters.mjs).

Two things that apply to everything:
- The baseline ran in the Benchmarks exe, which uses workstation concurrent GC. The shipped App and the CLI use Server GC + `ConserveMemory=7` (both csproj files). Open times in the App can therefore differ (see miss 1: 3.0 s vs 2.0 to 2.3 s for the same code).
- Most "slow" here is one of two mistakes: a whole-song scan repeated once per new note or beat (miss 2), and garbage collection of a very large short-lived object graph (miss 1 and 3).

---

## Miss 1: opening long-1000-bars-6-tracks.gp (3.3 s warm, 1.2 GB; long-5000-bars-2-tracks.gp 3.9 s)

Split of one warm open (probe, 4 opens, workstation GC like the baseline; EditorSongs.Open is these stages):

| Stage | ms | MB allocated | Whose code |
|---|---:|---:|---|
| ReadSongFile | 98 | 1.7 | ScoreShaper |
| NestingGuard.Check (unzips and scans the 36.5 MB XML once more, char by char) | 142 | 0 | ScoreShaper |
| ScoreReader.Load = alphaTab `ScoreLoader.LoadScoreFromBytes` (+ DrumKitFixer/BendSimplifier about 25 ms) | 3281 | 1179 | alphaTab |
| TempoFixer, NoteRangeWarnings, BarRules.FindLengthProblems, AudioCheck | 37 | 3.4 | ScoreShaper |

So alphaTab is about 92 % of the open, ScoreShaper's own work about 8 % (about 280 ms). The 1000-bar song unpacks to a 36.5 MB `score.gpif` (805 KB zipped); the 5000-bar song to 41.4 MB.

Ranked hotspots (trace, inclusive share of 3 warm opens; the GC cost lands inside these frames):
1. **Garbage collection of alphaTab's XML tree: about 65 to 70 % of the wall time.** Proof: GC pause 6.4 s of 14.5 s for 4 opens (workstation); inside a no-GC region the same load takes 0.89 s instead of 3.0 s; gen0 budget 1.5 GB (`DOTNET_GCgen0size/GCgen0MaxBudget=0x60000000`) 1.3 s; Server GC + ConserveMemory 7 (the App's setting) 2.0 s; concurrent GC off 2.7 s. 5000-bar song: 4.0 s default, 1.6 s in a no-GC region. Why: the whole tree (a very large number of small nodes) stays alive until parsing ends, so every gen0/gen1/gen2 pass copies and marks ever more live data, and the 73 MB text and 36 MB inflate buffers keep triggering gen2 passes (LOH). Where to change: `ScoreReader.Import` (Loading\ScoreReader.cs:100) and so `EditorSongs.Open` (Editing\EditorSongs.cs:71): around the alphaTab call start a no-GC region or a big gen0 budget when the zipped song is big (the gpif size is in the zip header, so small songs are not charged 1.8 GB up front); or set the gen0 budget in the runtimeconfig of the App and the Benchmarks. Trade-off measured: no-GC region and workstation gen0 budget peak at 1.3 GB working set; Server GC with a 1.5 GB budget 2.5 GB.
2. **alphaTab `XmlParser.Parse` (alphaTab dll, `AlphaTab.Xml.XmlParser`): 61 % inclusive, 38 % own time.** A machine-translated JavaScript character loop (`CharCodeAt` with `double` positions, `text += Substr(...)`, one `XmlNode` with child list and attribute map per element). It allocates 643 MB of the 1179 MB (55 %); `List.AddWithResize` 10 % and `Dictionary.TryInsert` 4.5 % are the node lists and maps. It is library code, not ours; the only code-side cures are: do not run it (cache) or do not feed it so much (see fix).
3. `GpifParser._parseDom` 14 %, `_buildModel` 5 %, `Score.Finish` about 3 %: alphaTab turning the tree into notes and beats (about 390 MB allocated together with the inflate step).
4. alphaTab `ZipReader/Inflate` 5.6 % (its own inflate, with growing `Uint8Array` copies).
5. `NestingGuard.Check` 4.0 % (`NestingGuard.CheckXmlText`, `reader.Read()` per character), ScoreShaper. It is a second full decompress of the same file; share the inflated bytes with the loader or read the depth with a span scan.
6. One time per process, not in a warm open: `ScoreReader..cctor` warm-up (imports, exports and MIDI-writes a small song) 390 ms; the cold open is 4.2 s for this reason.

Likely fix (one line): wrap the alphaTab load in a size-aware no-GC region or bigger gen0 budget (about 3x faster, measured), then cut `NestingGuard`'s second pass; to reach 1 s on a 36 MB gpif without that, keep a binary cache of the opened song keyed by file stamp.

The same song as .mid (0.9 s, 342 MB): `MidiImporter.ToScore` 1272 ms / 340 MB. It writes alphaTex text and parses it with alphaTab: `ScoreReader.ImportAlphaTex` 54 % (alphaTab alphaTex parser and importer, of which `Array.Copy`/`List.AddWithResize` in `AlphaTexParser._barBeats` 22 %), `MidiToAlphaTex.Write` 19 %, `MidiFileReader.Read` 14 %, `VoiceBuilder.Build` 10.5 %, `Score.Finish` 10 %, `MidiNoteValues.Attach` 7.5 %; unmanaged time (mostly GC) about 19 %. Fix: skip the alphaTex text round trip (build the Score model directly) in `MidiImporter.ToScore`.

Extra miss seen on the way: wide-20-tracks-300-bars.mid 8.7 s: `MidiFileReader.AddParts` (Midi\MidiFileReader.cs:225) groups every note with `KeyFor(chunks, chunk, channel)` (line 253), which walks all track chunks with `OfType`/`Select` per note: 98 % of the open. Fix: compute the key per chunk and channel once (dictionary) before the `GroupBy`.

---

## Miss 2: score tools on the whole 1000-bar song (whole song selected: every note is one selected item)

Groups, by one shared cause. Traces were taken for 17 tools; groups C and D are named from code plus the traces of one or two members, as noted.

### Group A (11 tools): whole-song id scan once per new note or beat
**Hotspot: `NoteCommand.NextNoteId` (Editing\NoteCommands.cs:110) and `RhythmCommand.NextBeatId` (Editing\RhythmCommands.cs:326).** Each call walks every track, staff, bar, voice, beat and note of the whole song with `SelectMany(...).Max()` to find the highest id. It is called once per added note or beat, so the cost is (new notes) x (all notes). It also creates LINQ garbage on every call (euclid-pattern allocates 8.9 GB per run). The rest of each trace is small.

| Tool (baseline) | NextNoteId | NextBeatId | Through | Other |
|---|---:|---:|---|---|
| harmonize (90 s stop) | 98 % | | `ChordWriting.Write` > `NoteCommand.AddNote` | |
| chord-builder (stop) | 75 % | | same | `ChordWriting.CollectBeats` 13 %, `ChordShapes.Search` 6 % |
| chord-progression (stop) | 83 % | 13 % | `ChordWriting.Write`, paste | |
| map-subdivision (stop) | | 96 % | `MapSubdivisionCommand.Change` > `RhythmCommand.InsertRest` | |
| random-pattern (stop) | 57 % | 35 % | `WritePatternCommand` > `InsertPatternCommand` > `PasteCommand.Write` (ClipboardCommands.cs:324-325) | |
| ostinato (stop) | 65 % | 33 % | same | |
| polymeter (stop) | 54 % | 45 % | same | |
| polyrhythm (stop) | 65 % | 33 % | same | |
| euclid-pattern (38 s run, 37.7 s redo) | 51 % | 49 % | same | undo fast (49 ms), redo repeats the whole scan |
| repeat-selected (31 s, redo 32 s) | | 91 % | `RepeatSelectedCommand` > `InsertBarsCommand.Apply` > `FillWithRests` (Editing\BarCommands.cs:193, one `InsertRest` per rest piece per new bar per track) | `InsertBarsCommand.NewColumn` 4 %, displace layout under 5 % |
| new-track (27 s, shown as "refused") | | 97 % | `InsertBarsCommand.FillWithRests` (via `AddTrackCommand`) and `NewTrackCommand.CopyBar` (Editing\NewTrackCommand.cs: `NextBeatId` once per bar) | |

(The eight tools that stopped at 90 s are the first eight rows with "stop"; the samples cover the first 30 s of each.)

Likely fix (one line): take the next free id once per command (a counter started from one scan, as `BeatSplitter.Apply` already does with `ref nextBeatId/nextNoteId`) and hand it down through `AddNote`, `InsertRest`, `InsertCopy`, `PasteCommand.Write`, `FillWithRests`, or keep a per-score highest-id cache that the id-taking code advances. This one change should take all 11 rows from minutes to well under a second; not yet measured (no edits allowed).

### Group B (6 tools): `Selection.Atoms` quadratic de-duplication
invert-selection, select-by-pitch, select-by-criteria, select-odd-even, select-alternating, select-with-offset (7 to 9 s in the baseline).
**Hotspot: `Selection.Atoms` (Editing\Selection.cs:304), 95 to 99 % of the run.** It builds the list of single-note items with `atoms.AddRange(parts.Where(part => !atoms.Contains(part)))`: `List.Contains` over everything collected so far, for every selected item, and `Combine` (Selection.cs:165) calls it twice (found items and current items); `Invert` (line 209) once. Traced: invert-selection (97 % own time in Atoms), select-by-pitch (99 %), select-with-offset (96 %, the `Where` lambda `<Atoms>b__2`). The other three go through the same `CombineByMode` call (GridSelect.cs:75 and :113, SelectBy.cs:108, PitchSelect.cs:61) and have the same 7 to 9 s: shared by code and by time, not separately traced.
Side effect: any mouse click or drag with a big selection and the toolbar mode Add or Subtract runs the same code (EditorMouse.cs:67 and :129), and every roll tool that adds placed notes (`Selection.Combine(..., Add)` in RollNoteTools, RollRhythmTools, RollTrackTools, RollDrumTools, RollCurveTools).
Likely fix (one line): in `Atoms` keep a `HashSet<SelectedItem>` of what is already in the list (`SelectedItem` is a record, so equality and hash already work).

### Group C (2 tools): `ChordWriting.CollectBeats` quadratic de-duplication
arpeggio and strum (3.4 s each; undo is 0.1 to 0.2 s, redo repeats the cost).
**Hotspot: `ChordWriting.CollectBeats` (Editing\ChordCommands.cs:13), 88 % (arpeggio) and 93 % (strum) of the sampled time.** Every selected note is one item, so a chord beat appears several times; `beats.Contains(beat)` scans the growing list for each item. Called by `BeatSplitter.Apply` (arpeggio and strum with a rhythm), `StrumCommand.Apply`, and also TremoloTool, BeatSplitting, SplitNotesCommand, ArpeggioTool, ChordBuilderTool (13 % of chord-builder). The remainder (cut, `BeatSnapshot.Take`, `BarRules.Finish`) is about 5 %.
Likely fix (one line): remember the beats already added in a `HashSet<Beat>` (reference equality) next to the list.

### Group D (not asked, seen in the same list): piano-roll tools
set-length (3.5 s sample), build-chord (8 s sample incl. redo), and by name set-pitch, set-fret, flip-*, fixed-length-percent, chop-notes, split-at-grid: `PianoRoll.RollChangeCommand.SetPlacedAndDynamics` (own time 15 % in set-length, 50 % in build-chord), `RollOperationSupport.SelectedNotes` (15 % / 5 %), plus Group B's `Selection.Atoms` (11 % / 21 %) and `List.Contains` (20 % / 10 %). Also list scans. Only set-length and build-chord were traced; the others are guessed from the same code path and not traced.

### Not traced
- compress-velocity, quantize etc. (refused rows) and the other 1.1 to 1.7 s tools (retrograde-inversion, displace, flip-*, ...): not sampled.
- The measured 90 s stop of 8 tools means no baseline time exists for them; after fixing group A, rerun the baseline to see the next hotspot behind it (the traces only show the first 30 s).

---

## Miss 3: CLI library run (peak about 2 GB on every preset, budget 500 MB)

Answer: **parallelism of the biggest songs plus a high per-song peak, made larger by Server GC; no growth.** Measured with dotnet-counters on `ScoreShaper.Cli.exe` over the full 1,163 Metal songs, preset "Whole songs as Guitar Pro files" (10 min 8 s, 1162 done, 1 failed, same as before).

Working set over the run (full-parallel default, MB): 3195 at 25 s, 2149 at 70 s, 1678 at 2 min, 1260 at 3 min, 864 to 951 at 4 to 5 min, about 700 at 8 min, 565 at 10 min. It only falls. Live heap after GC: 1.83 GB at the start (5 big songs) down to 0.2 GB at the end. (A first run ended at 3 min 19 s (cause not found; its counters were kept) and showed the same shape and a 3250 MB peak; my peak numbers are higher than the 2.0 GB of the earlier run harness, which I could not reconcile: mine are `dotnet.process.memory.working_set` at 2 s intervals.)

Causes, ranked:
1. **Five of the biggest songs start at once.** `BatchProcessor.ProcessAll` (Batch\BatchProcessor.cs, `ProcessAll`) sorts by file size, biggest first, and `SongsAtOnce` gives min(cores - 1 = 5, half of RAM / 700 MB = 22) = 5 songs. The memory limit never bites on this 32 GB PC, so the "memory per song" idea (`MemoryPerSongBytes` = 700 MB, line 17) is not a real limit. All five hit the alphaTab peak of miss 1 at the same time.
2. **One big song alone is already about 1 GB.** One-song run of Symphony X - Iconoclast: peak working set 956 MB, live heap after GC 676 MB, 11 s. The per-song peak is three XML trees one after another: reading the input (`ScoreReader.Load`, 59 % of the song's time), writing the output (`GuitarProWriter.ToBytes` via alphaTab export, 30 %), and re-reading the written file to check it (`OutputValidator.CheckGuitarPro`, 18 %, a second full alphaTab parse). So the 500 MB budget is below what one big song needs.
3. **Server GC retains it.** Same full run with workstation concurrent GC (`DOTNET_gcServer=0`, first 2.5 min): peak working set 1714 MB instead of 3195 MB (live heap after GC peaks at 1.6 GB, so the live data of five big songs is already above the budget); Server GC with `DOTNET_GCgen0MaxBudget=0x10000000` (256 MB): 2660 MB. Working set is much higher than live heap with Server GC (1.8 GB vs 0.6 GB at 2 min). `ConserveMemory=7` (Cli csproj) is already set.
4. Growth not found: the working set and the live heap only fall as songs get smaller, and the late part of the run (small songs) stays at 0.5 to 0.9 GB. I did not take a heap dump (no gcdump), so a small per-song leftover cannot be excluded; it would be hidden under the early peak anyway.

Likely fix (one line): schedule by memory, not by core count: weight each song by its unzipped gpif size (zip header) and let a big one start only when the weights in flight fit the budget (so the first minutes run one or two big songs, not five), and cut the per-song peak by not re-parsing the written file (validate from the Score just written) and by using workstation or a smaller gen0 budget in the CLI. With a budget of 500 MB the largest songs still need one song at a time. Files: Batch\BatchProcessor.cs (`ProcessAll`, `SongsAtOnce`, `MemoryPerSongBytes`), Validation\OutputValidator.cs:62 (`CheckGuitarPro`), GuitarProWizard.Cli.csproj and GuitarProWizard.App.csproj (GC settings).

---

## What I could not trace, and why
- select-by-criteria, select-odd-even, select-alternating were not sampled themselves (same call path and time as the three that were); chord-builder through polyrhythm, euclid, repeat-selected, new-track were sampled, but stopped tools only for their first 30 s.
- Allocation by call path: dotnet-trace gives no allocation stacks without extra tools (no gcdump, TraceEvent not available). I split allocation by stage with `GetAllocatedBytesForCurrentThread` instead (miss 1) and by GC counters (miss 3); the rest of the 1179 MB (about 390 MB model build, 140 MB inflate and text) is an estimate from CPU shares and the .NET-side unzip probe (140 MB), not a type-level count.
- The App's real open time and memory (Server GC, a window, other helper running): I measured it only by environment variables in a probe, not in the App.
- No fix was tried in the repo, so none of the "likely fix" speed-ups for miss 2 and 3 is measured; the GC knobs for miss 1 are.
- Timings were taken at below-normal priority with other jobs (the other helper, my own CLI runs) sharing the PC: use the shares and the before/after ratios, not the absolute milliseconds.

Left on disk (not deleted, per brief): `hot-core\cli-out-A`, `cli-out-A2`, `cli-out-B`, `cli-out-C`, `cli-out-one`, `cli-out-one2` (CLI outputs, a few GB in total), `hot-core\one-song` (a hard link to the Iconoclast song in Metal, not a copy). No process of mine is left running.

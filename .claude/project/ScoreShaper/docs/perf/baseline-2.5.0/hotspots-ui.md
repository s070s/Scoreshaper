# ScoreShaper desktop UI misses: ranked hotspots (SS-PERF-BASELINE)

Build: Release Full exe in ss-media/prebuild (app repo head 79ace27). Method: EventPipe CPU sampling (1 kHz sample profiler + runtime events) written by the app itself on the hidden desktop while the measuring script drove it (copies of the script that only add the DOTNET_EnableEventPipe variables for the app: `traced-baseline.ps1`; the original scripts are unchanged). Traces: `traces/*.nettrace` and `.speedscope.json` in this folder; helper scripts `analyze.mjs`, `find.mjs`. Plus dotnet-counters (GC, allocation) and a heap dump during one open, and four env-var experiments. Nothing was built, no source file changed.

Reading the numbers: times marked "ms (trace)" come from the traced runs, where tracing makes the app about 0.5-0.8 s slower at start and a little slower later, so use the shares, not the absolute values. Times marked "(real)" come from the untraced perf.log runs. Every "share" is measured; every "fix" effect is predicted (no build was allowed).

Harness check: UI Automation requests from the script cost the UI thread about 100 ms per 50 s of trace (AutomationPeer, ElementProxy), so the misses below are not caused by the measuring script.

---

## 1. Cold start: first window 3.1 s (budget 1.5 s)

The 3.1 s is all UI-thread work between `App.OnStartup` and the first render. The library song count is NOT the cause: `MainViewModel.LookForSongs` runs on a pool thread and took 8 ms; its "song count ready" mark only appears when the UI thread is free again (50 ms before "first window shown"). Single-file self-extraction is also not in the 3.1 s: the native libs are already extracted in `%TEMP%\.net\ScoreShaper\<hash>` (one folder per build; about 20 MB of native DLLs are written only on the first run of a new build, not measured here), and the traced run shows App.Main starting about 55 ms after the runtime started and "app starting" (340-390 ms real) being only `App..ctor` plus `App.InitializeComponent` (App.xaml resources, about 255 ms trace).

Ranked (UI thread, cold trace; the three blocks nest/add up to the whole span; shares of the 3.0-3.5 s span):

| # | Hotspot | ms (trace) | Share | Why slow | File:symbol to change |
|---|---|---|---|---|---|
| 1 | `MainWindow..ctor` -> `MainWindow.InitializeComponent` (BAML load of the whole window, including EditorView 190, SettingsPage 146, AudioView 30, PianoRollView 20, first `MediaContext` channel setup 150) | 810-850 | 25% | every page and its templates are built before the first window, although only the Start page shows | MainWindow.xaml, EditorView/SettingsPage/AudioView/PianoRollView created in XAML |
| 2 | `Window.ShowHelper` first layout and render: `ApplyTemplate` / `LoadTemplateXaml` 470-575, ScrollViewer measure 500, `DataBindEngine.Run` 450 (bindings of the big view model), TextBlock render 175 | 730-1500 | 25-35% | first measure of a large control tree, templates parsed from BAML the first time, hundreds of bindings attached at once | same XAML; fewer controls on first show |
| 3 | `MainViewModel.LoadStartSettings` -> `SettingsStore.TryDeserialize` -> `System.Text.Json` (reflection metadata for WizardSettings and every nested type built on the first call; `ReflectionEmitCachingMemberAccessor`, `DefaultJsonTypeInfoResolver.PopulateProperties`) | 415-510 | 13-15% | first use of reflection-based System.Text.Json, all JIT-compiled | Core/Settings/SettingsStore.cs (`JsonOptions`, `TryDeserialize`); also `WizardSettings.Clone` (Serialize + Deserialize round trip, 82 ms) in Core/Settings/WizardSettings.cs |
| 4 | `EditorViewModel..ctor` -> `EditorKeys.WithKey/ShortcutOf` -> `EditorKeys..cctor` -> `EditorTools..cctor` / `EditorTools.Build` | 220 | 6% | builds the whole tool table and key map at start for the Editor page the user has not opened | Core/Editing/EditorKeys.cs, EditorTools.cs; App/ViewModels/EditorViewModel.cs ctor (LengthChoices/MarkChoices call `EditorKeys.WithKey`) |
| 5 | `MidiInputViewModel..ctor` -> `MidiInputHub.Start` -> `Rescan` -> `WindowsMidiInput.ListDevices` / `Open` (winmm) | 105-120 | 3% | Windows MIDI device enumeration on the UI thread before the first window | App/Sound/MidiInputHub.cs `Start`/`Rescan`, called from App/ViewModels/MidiInputViewModel.cs:24 |
| 6 | `MainViewModel.CheckSettings` | 112 | 3% | validates all settings at start (first-call JIT) | App/ViewModels/MainViewModel.cs (ctor end) |
| 7 | `App.InitializeComponent` + `App..ctor` (resource dictionaries) | 255 | 7% | App.xaml merged dictionaries and brushes | App/App.xaml, PageStyles.xaml |

Underneath all of it: no ReadyToRun (`PublishReadyToRun` is not set in `release/make-release.ps1`, README publish line, or the csproj), so every app, Core, alphaTab, SkiaSharp and DryWetMidi method used at start is JIT-compiled on the UI thread (dotnet-counters on a later part of the session: 16,551 methods and 7.2 CPU-seconds of JIT over the session; the start itself could not be counted, see "could not trace"). WPF's own assemblies are already precompiled. Experiment: `DOTNET_TieredPGO=0` (env var, no build) gave cold 3.3 / 3.8 / 3.2 s against 3.7 / 3.9 / 4.0 s for the control run in the same session; the PC was busy with other helpers then (the untraced baseline is 3.1 s), so only "somewhat better, small" is established.

Likely fix (predicted): publish with `PublishReadyToRun=true` (plus `TieredPGO` off) for the largest cut; lazy-create SettingsPage/AudioView/PianoRollView/EditorView content on first visit; System.Text.Json source generation (or one warm-up on a pool thread) for settings; start `MidiInputHub` after `ContentRendered`.

---

## 2. Open of long-1000-bars-6-tracks.gp: 2.0-3.5 s, freeze up to 3.5 s, peak memory 1.7 GB (budget 500 MB)

All of it runs synchronously on the UI thread in `EditorViewModel.OpenPath` -> `EditorSongs.Open` -> `SongProcessor.ReadScore`. The file is 806 KB zipped but `Content/score.gpif` is 36.5 MB of XML (45:1).

Steady open (2nd and 3rd open, OpenPath 2057 ms trace; real 2.0 s):

| # | Hotspot | ms (trace) | Share of open | Why slow | File:symbol |
|---|---|---|---|---|---|
| 1 | `AlphaTab.Xml.XmlParser.Parse` (alphaTab's own recursive XML parser building a full DOM; self 1129, `Dictionary.TryInsert` 130 for attributes) | 1390 | 68% | builds an object DOM for 36.5 MB of XML, about 1.4 GB allocated per open (counters: 340-360 MB/s for 4 s) | Core/Loading/ScoreReader.cs `Import` -> `ScoreLoader.LoadScoreFromBytes` (alphaTab 1.8.4, Directory.Packages.props) |
| 2 | GPIF DOM to model: `GpifParser._parseDom` 149 + `_buildModel` 69 | 220 | 11% | alphaTab model construction | same call |
| 3 | `NestingGuard.Check` -> `CheckXmlText` (reads the 36.5 MB entry again, char by char with `StreamReader.Read()`) | 138 | 7% | a second full pass over the XML just to count tag depth | Core/Loading/NestingGuard.cs `CheckXmlText` |
| 4 | `ZipReader.Read` / `Inflate` (alphaTab's managed inflate) | 127 | 6% | managed inflate of 36.5 MB | same alphaTab call |
| 5 | `EditorViewModel.Show` -> `Redraw` -> `ShowFrame` (first window of the score) | 92 | 4% | alphaTab layout of the first window | App/ViewModels/EditorViewModel.cs `Show` |

First open of a session (OpenPath 4785 ms trace; real about 3.5 s) adds, on the UI thread:
- `ScoreReader..cctor` 583: static constructor imports a warm-up alphaTex song (`ImportAlphaTex`, 323 ms) so alphaTab tables are filled once (Core/Loading/ScoreReader.cs:23).
- `EditorSheet..cctor` -> `SheetRenderer..cctor` 415: draws a warm-up score (Core/Sheets/SheetRenderer.cs static constructor, triggered by `EditorSheet.BaseScale` at Core/Editing/EditorSheet.cs:25).
- JIT of importer/parser code (XML parse 1950 vs 1390 steady, `_parseDom` 489 vs 149, `_buildModel` 473 vs 69).

The second freeze after each open (805 ms real, first one; 660-870 ms in the traces) is `EditorTransport.PrepareAhead` (see section 3), 400 ms after the open.

Memory (measured with dotnet-counters during one open, and a heap dump after it): the peak is a transient. Gen2 grows to 652 MB while the DOM is built (the XML DOM survives long enough to be promoted), 9 gen2 collections and about 0.96 s of GC pause during the roughly 4.4 s open (about 20% of the freeze), working set 1.34 GB in that run (1.2 / 1.4 / 1.56 GB at the "Editor opened" mark of three consecutive opens, so it creeps up: the GC returns memory late, `System.GC.ConserveMemory=7` in the csproj plus Server GC). After the final GC the live managed heap is small: dump shows 451 MB total, of which 284 MB free and about 168 MB live objects (AlphaTab Note/Beat 37 MB, playback artifacts of `PrepareAhead` such as `SoundTimeline` tuples 21 MB, DryWetMidi events 7 MB, Midi note objects). So the steady heap is about 170 MB; the 500 MB budget is missed by the open-time peak, not by what stays.

Env experiment (3 opens each, same busy PC, so compare within the table): workstation GC (`DOTNET_gcServer=0`) lowered the working set mark (1.08 / 1.15 / 1.15 GB vs 1.2 / 1.4 / 1.56 GB) but made every open slower (5.5 / 4.1 / 3.8 s vs 4.0 / 2.2 / 2.2 s). So Server GC is not the problem; the allocation volume is.

Likely fix (predicted): (a) cut allocation: a streaming GPIF reader instead of alphaTab's DOM (large change), or a newer alphaTab if it has a cheaper XML path (not checked); (b) drop the second pass in `NestingGuard.CheckXmlText` (check depth while alphaTab parses, or read in big blocks); (c) move `ReadScore` off the UI thread with an "Opening..." state so the window never freezes; (d) run the two warm-ups (`ScoreReader..cctor`, `SheetRenderer..cctor`) on a pool thread after the first window; (e) after an open of a large file, one `GC.Collect(2, Forced, true, true)` so memory is returned.

---

## 3. Freeze after every score edit and every roll edit (200-375 ms, edit itself shows in 30-77 ms)

One hotspot explains it, and it is not a re-render: `EditorTransport.PrepareAhead` (App/ViewModels/EditorViewModel.cs:87-91 `prepareTimer`, restarted at :1045-1046 on every `History.Changed`, 400 ms, ApplicationIdle) rebuilds the whole-song playback sound on the UI thread, silently, even when the user never presses Play. The traced Score window (45 s, 47 key actions at about 1 per second) shows 27 prepares, one after each edit that was followed by 400 ms of quiet; the Roll window shows them after the roll edits the same way.

Per prepare (about 300 ms trace, real freeze 200-375 ms), measured over 27 prepares (8,176 ms):

| # | Hotspot | Share of the freeze | Why slow | File:symbol |
|---|---|---|---|---|
| 1 | `MidiWriter.ToBytes` (alphaTab `MidiFileGenerator` over all 1000 bars x 6 tracks, `MidiFile.ToBinary`, `NotePerformanceMidi.Apply`; runs on a helper thread via `TimeLimit.Run` while the UI thread waits in `Thread.Join`) | 35% (84 ms in the sampled one) | writes the entire song to MIDI bytes after a one-note edit | Core/Editing/EditorPlayback.cs:56; Core/Export/ScoreWriters.cs:73 `MidiWriter.ToBytes`, `TimeLimit.Run` |
| 2 | `MidiFileReader.Read(bytes)` for the `TempoClock` (DryWetMidi parse + `GetNotes`, `AddParts` group-by) | 33% | parses the same bytes again | Core/Editing/EditorPlayback.cs:57; Core/Midi/MidiFileReader.cs:42-45 |
| 3 | `SoundTimeline.From(bytes)` (DryWetMidi parse a second time 97 ms, `InPlayOrder` LINQ `OrderBy/ThenBy/ThenBy` sort 42 ms, `GetTimedEvents`) | 33% | third pass over the same MIDI data, sorts about 190,000 events with a three-key LINQ sort | Core/Editing/EditorPlayback.cs:59; Core/Playback/SoundTimeline.cs:60 `From`, `InPlayOrder` |

For comparison, what runs after the first paint besides it is small: `EditorViewModel.SettleWindow` -> `EditorPage.DrawWindow` 17-24 ms per edit; the work before the first paint (shown within 30-77 ms) is `EditorKeyActions.Do` about 34 ms mean, of which `SongOverview.Rebuild` about 10 ms (rebuilds all 6,000 cells on every frame, App/ViewModels/EditorViewModel.cs `ShowFrame`), `BarRules.FindLengthProblems` about 4 ms (whole score on every edit, Core/Editing/EditorScreen.cs `Finish`), `RedrawChangedLine` 4 ms. Roll edits (`PianoRollViewModel.ApplyToEditor` -> `EditorViewModel.ApplyRollEdit` -> `EditorScreen.Apply`, `RollChangeCommand.Apply`) cost about 36 ms mean before the paint and the same `PrepareAhead` after it (8.7 s of PrepareAhead in the 93 s Roll window).

Likely fix (predicted to remove about 90% of the freeze): do not prepare after edits (prepare on Play, or on a pool thread from a snapshot of the score taken on the UI thread); also parse the MIDI bytes once and share the result between `TempoClock` and `SoundTimeline` (cuts about a third), and sort with a key-struct array instead of the LINQ three-key sort.

---

## 4. Piano roll first draw (F3): paint 455 ms + key 103 ms, freeze 517 ms

`PianoRollViewModel.Show` -> `UpdateNow` took 499 ms (trace; matches the 517 ms freeze), of which:

| # | Hotspot | ms (trace) | Share | Why slow | File:symbol |
|---|---|---|---|---|---|
| 1 | `PianoRollViewModel.PublishLiveVoice` -> `MidiInputHub.SetVoice` -> `SoundDevice.IsAvailable` -> `WindowsMidiOutput.TryOpen` (`midiOutOpen` of the Windows GS Wavetable synth) | 377 | 75% | opens the sound device on the UI thread "so the first key is not slowed", even in a silent run with no Play and no keyboard | App/Sound/MidiInputHub.cs `SetVoice` (the `_ = SoundDevice.IsAvailable` line, about :90); App/Sound/WindowsMidiOutput.cs:87 `TryOpen`; App/ViewModels/PianoRollViewModel.MidiInput.cs:60 `PublishLiveVoice` |
| 2 | `RollSync..ctor` -> `RollOtherTracks.Refresh` -> `RollModel.Build` / `ReadAll` for the 5 faint other tracks | 55 | 11% | reads 5 x 1000 bars on the UI thread | Core/Editing/PianoRoll/RollSync.cs, RollOtherTracks.cs:28 `Refresh` |
| 3 | `AfterRead` (`RollRulerMarks.From`, `RollDynamicsMark.From`, `ReadDynamicsBeats`, `GuessFirstKey`) | 62 | 12% | whole-song scans | App/ViewModels/PianoRollViewModel.cs:508 |
| 4 | `Paint` (`RollPainter.Render`) after the size is known | 71-86 | (separate, second pass in the layout callback) | software drawing of the grid | Core/Editing/PianoRoll/RollPainter.cs |

The same `TryOpen` costs 375 ms again at app close (`App.OnExit` -> `SoundDevice.Close` -> `PlaybackEngine.SilenceAll` -> `Send` -> `TryOpen`: it opens the synth just to silence it) and 114 ms in the cold start (item 5 of section 1).

Likely fix (predicted -375 ms): open the output on a pool thread after the roll shows (or on first key/Play), and make `Close`/`Reset` skip when it was never opened.

---

## 5. Library opens: about 10% freeze 200-1,100 ms

Traced the 50-song Memory run (OpenPath per song, 90-370 ms apart from the first one):

| # | Hotspot | Cases | ms | Why slow | File:symbol |
|---|---|---|---|---|---|
| 1 | First open of the session: `ScoreReader..cctor` (warm-up import) + `SheetRenderer..cctor` (warm-up draw) + first-use JIT of the importer and first `ShowFrame` (OpenPath 1562 ms trace, 972 / 1086 ms real for the first file `A Dark Halo - Burn It All.gp5`) | 1 of 50 | 1000-1,560 | one-time static warm-ups run on the first Editor use | Core/Loading/ScoreReader.cs:23, Core/Sheets/SheetRenderer.cs static ctor |
| 2 | `SongProcessor.ReadScore` of ordinary Guitar Pro 7/8 files (30-55 KB): `GpifParser.ParseXml` 145-205 ms of a 240-370 ms OpenPath (XML DOM, `Voice.Finish` 75 ms self on one file, inflate) | the 200-370 ms group (about 10 of 50) | 170-300 | the same alphaTab import as section 2, synchronous on the UI thread | Core/Loading/ScoreReader.cs `Import`, Core/Editing/EditorSongs.cs:77 |
| 3 | `EditorViewModel.Show` -> `ShowFrame` first window | every open | 35-130 | alphaTab layout of the first window | EditorViewModel.cs `Show` |
| 4 | `EditorTransport.PrepareAhead` 400 ms after an open if the song is still open | 7 of 50 | 100-240 | same as section 3 | EditorViewModel.cs:87 |

Likely fix (predicted): warm-ups on a pool thread after the first window (removes 1.0 s of case 1); `ReadScore` off the UI thread (removes cases 2 and 3 as freezes); no PrepareAhead after open (removes case 4).

---

## Experiments (env vars only, same busy PC; Cold x3 + Open x3 each)

| Setting | Cold first window (s) | Open to drawn (s) | Working set at "Editor opened" (MB) |
|---|---|---|---|
| control | 3.7 / 3.9 / 4.0 | 4.0 / 2.2 / 2.2 | 1213 / 1411 / 1557 |
| `DOTNET_gcServer=0` | 3.6 / 3.4 / 3.1 | 5.5 / 4.1 / 3.8 | 1080 / 1154 / 1145 |
| `DOTNET_TieredPGO=0` | 3.3 / 3.8 / 3.2 | 3.5 / 2.1 / 2.2 | 1169 / 1480 / 1469 |
| both | 3.9 / 3.8 / 4.4 | 4.9 / 3.8 / 3.7 | 1066 / 1137 / 1126 |

Only the large differences mean something (workstation GC slows the open by 1.5-2 s); the cold numbers differ by less than the noise of a loaded PC.

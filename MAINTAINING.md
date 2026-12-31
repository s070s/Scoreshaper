# Maintaining ScoreShaper

How to keep the app building, safe and working for many years. Read this before any upgrade.
Open work is tracked in `.claude/project/ScoreShaper/TASKS.md`.

## What keeps the build the same

| File | What it fixes |
|---|---|
| `global.json` | The .NET SDK: 10.0, newest feature update, no previews. |
| `Directory.Packages.props` | Every package version, in one place. |
| `*/packages.lock.json` | The exact version of every package, also indirect ones. `release/make-release.ps1` refuses to build when they differ from the projects. |
| `Directory.Build.props` | Code checks pinned to the .NET 10 rule set; every warning stops the build. |
| `.gitattributes` | Line endings: CRLF on disk, LF in the repository, on every PC. |
| `.github/dependabot.yml` | Proposes package updates once a month, as one pull request. There is no build server (GitHub Actions is switched off): every check runs on this PC. |

The released `ScoreShaper.exe` contains its own .NET, so it keeps running on Windows 10 and 11 without any install,
also after Microsoft stops updating .NET 10.

## Yearly check (about 30 minutes)

1. Check the Dependabot pull request locally (`gh pr checkout <number>`, then `dotnet test -c Release`) and merge it when it passes; if it fails, see "Upgrade a package" below.
2. Run `dotnet build` and `dotnet test` on `main` once, to see that a Windows or SDK update broke nothing.
3. Look at the .NET support dates: <https://dotnet.microsoft.com/platform/support/policy/dotnet-core>.

## Upgrade .NET (needed before November 2028, when .NET 10 support ends)

Move only to a long-term version (even numbers: .NET 12 from November 2027, .NET 14 from November 2029).

1. In `global.json` set `"version"` to the new SDK, e.g. `12.0.100`.
2. In the four `.csproj` files change `net10.0` to `net12.0` (the app keeps its `-windows` ending).
3. In `Directory.Build.props` change `AnalysisLevel` to `12.0-recommended` and fix the new warnings.
4. Run `dotnet restore --force-evaluate` to renew the lock files.
5. Run the library check below, then `pwsh release/make-release.ps1`, and start the new `ScoreShaper.exe` once.

## Upgrade a package

1. Change its version in `Directory.Packages.props` and run `dotnet restore --force-evaluate`.
2. Run `dotnet test -c Release`.
3. For **AlphaTab** or **DryWetMidi** (they read and write the song files) also run the library check below.
   alphaTab changes its file model between versions; the tests in `tests/.../Loading` and `.../Pitch` show where.

## Library check (before every release with a changed reader, writer or .NET)

Run the command line tool on a big folder of real songs (1,000+ files of all kinds) with these presets, and compare
the failed counts with the last release. Baseline 2.7.0 (2026-12-16, 1,163 test songs; the damaged Joe Satriani - Mind
Storm.gp4 is in the folder and fails in every preset as "The file is damaged"): Practice parts of about 16 bars, repeats
left out, Whole songs as MIDI files, Whole songs as Guitar Pro files and Whole songs, one file per instrument: no other
failures. Songs moved to C/Am: 723 songs refused (702 notes below the lowest string, 14 chord notes without a free string,
5 above fret 24, 2 where neither direction fits). Songs retuned to Drop D: 383 refused (271 notes below the low D string,
99 chord notes without a free string, 7 above fret 24, 6 tied or slid notes that no single string holds). The same songs
and presets on the 2.5.0 build gave the same counts, the same reasons and the same files: MIDI files byte for byte, Guitar
Pro files apart from the chord-diagram ids alphaTab makes new on every save. A refusal names the note and bar; a song is
never written with a changed note:

```
dotnet run -c Release --project src/GuitarProWizard.Cli -- --input <songs> --output <empty folder> --preset "<name>"
```

Presets: `Practice parts of about 16 bars, repeats left out`, `Whole songs as MIDI files`, `Whole songs as Guitar Pro files`, `Songs moved to C/Am`,
`Songs retuned to Drop D`, `Whole songs, one file per instrument`. Every pitch change is checked note by note, so a wrong result shows up
as a failed song with a reason in `_reports/<time>/report.csv`.

## Preset names before 1.2.2

| Old name | New name |
|---|---|
| Split + match + remove duplicates | Practice parts of about 16 bars, repeats left out |
| Every 4 bars | Practice parts of 4 bars |
| Every 8 bars | Practice parts of 8 bars |
| Every 16 bars | Practice parts of 16 bars |
| Every 32 bars | Practice parts of 32 bars |
| Practice loops: 4 bars, each once | Practice parts of 4 bars, repeats left out |
| Every beat | Practice parts of 1 beat |
| Every 2 beats | Practice parts of 2 beats |
| Every 2 beats, each once | Practice parts of 2 beats, repeats left out |
| Practice loops of 4 bars, repeats left out | Practice parts of 4 bars, repeats left out |
| Practice loops of 1 beat | Practice parts of 1 beat |
| Practice loops of 2 beats | Practice parts of 2 beats |
| Practice loops of 2 beats, repeats left out | Practice parts of 2 beats, repeats left out |
| By sections | Practice parts by section |
| Each section once | Practice parts by section, repeats left out |
| By repeats | Practice parts between repeat signs |
| By empty bars | Practice parts cut at empty bars |
| Equal parts | Practice parts of equal length, 4 per song |
| Printable practice sheets per instrument | Printable practice sheets, one per instrument |
| Printable practice sheets | Printable practice sheets, whole band on one sheet |
| 1-bar riffs, each once in all songs | 1-bar riffs from all songs, repeats left out |
| Remove duplicate Patterns | Whole songs, repeats left out |
| Remove duplicate Patterns in any key | Whole songs, repeats left out in any key |
| Whole song → MIDI | Whole songs as MIDI files |
| Whole song → Guitar Pro | Whole songs as Guitar Pro files |
| Whole song, repeats written out | Whole songs, repeat signs written out |
| Plain notes only | Whole songs, plain notes only |
| One file per instrument | Whole songs, one file per instrument |
| One file per track | Whole songs, one file per track |
| Split guitar, bass and drums separately | Practice parts of about 16 bars, one set of files per instrument |
| Split every track separately | Practice parts of about 16 bars, one set of files per instrument |
| Split every instrument separately | Practice parts of about 16 bars, one set of files per instrument |
| Guitars only | Whole songs, guitars only |
| Bass only | Whole songs, bass only |
| Drums only | Whole songs, drums only |
| Backing track without guitars → MIDI | MIDI backing track without guitars |
| Backing track without bass → MIDI | MIDI backing track without bass |
| Backing track without drums → MIDI | MIDI backing track without drums |
| Split track by pitch | Tracks split into low and high at middle C |
| Merge tracks | Guitar tracks merged into one track |
| Standard track order | Tracks in standard order |
| Move every song to C/Am | Songs moved to C/Am |
| Retune to standard | Songs retuned to standard tuning |
| Retune to Drop D | Songs retuned to Drop D |
| Practice loops at 70, 85 and 100% | Practice loops of 4 bars at 70, 85 and 100 percent speed |
| Library catalog only | Catalogue of all songs, no new song files |
| Catalog of all songs, no new song files | Catalogue of all songs, no new song files |

The presets were renamed in 1.2.2, by the result a player wants. The old names still work in saved settings and as
`--preset "<old name>"`; the table above is `BuiltInPresets.OldNames`. Never remove an old name from it.

## Settings files

Settings and presets are in `%AppData%\ScoreShaper`. Each file records its `FormatVersion`.
When the meaning of a saved setting changes, raise `WizardSettings.CurrentFormatVersion` and add the upgrade step to
`SettingsStore.Upgrade`, and add the old file to `tests/.../SettingsCompatibilityTests.cs`. Values a version cannot
read keep their defaults, everything else is kept, and the original file is kept as a dated copy.

## Performance

Measure a Release build on a quiet PC (no other build, test run or game at the same time).

- **Benchmarks:** `tests/GuitarProWizard.Benchmarks` (BenchmarkDotNet) times the core code. It never ships and
  `dotnet test` does not run it. Run all with
  `dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- --filter *` (or one class, e.g. `--filter *OpenSong*`).
  Results (tables as `.md`, `.csv`, `.html`) go to `%TEMP%\ScoreShaper-benchmarks\results`, never into the repository.
  First result (2.2.0): opening a generated 200-bar Guitar Pro song takes about 105 ms and 38 MB.
- **Stress songs:** `dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- corpus <empty temp folder>` writes
  very long, wide, dense, changing and damaged songs as `.gp` and `.mid` (`StressSongs.cs`), opens each one the way the
  Editor does and exits 1 when one gives an unexpected result.
- **Baseline:** `dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- baseline <output folder> [stress songs folder] [song library folder]`
  times the Core side of the budgets (open, every score tool with Undo and Redo, piano roll, Play to the first note-on,
  MIDI key to note-on; stopwatch with warm-up, minutes not hours) and writes `baseline.md` and `baseline.json` into the folder.
  The stress songs default to `<temp>\claude\ss-corpus` (made by `corpus`), the library to `Metal` on the Desktop; both stay read-only.
- **Budget tests:** `tests/GuitarProWizard.Tests/Budgets` fail when a measured speed or memory budget of the Core code is missed, so a refactor
  can be checked: Editor edits (type a fret, length, delete, paste, roll pencil and velocity) under 50 ms p95 on the 1000-bar song, the redraw after a mark on that song with every mark and all six tracks shown (4 cores) at a median of 100 ms and at most 150 ms (measured: median about 9 ms), Play and a MIDI key
  to the first note-on under 30 ms p95, every Editor tool with its Undo and Redo under 1 s (Repeat Selected 1.5 s), opening the
  1000-bar song under 2.5 s (a regression guard: the owner budget of 1 s is not met), 50 songs opened and closed grow the memory under 10 %, the
  open 1000-bar song under 500 MB. They measure the clock, so `dotnet test` lists them as skipped; run them on a quiet PC (no other build, test run
  or game) in Release, without `--cache`, with
  `$env:SCORESHAPER_BUDGETS=1; dotnet test tests/GuitarProWizard.Tests -c Release --filter Category=Budget --logger "console;verbosity=detailed"`
  (about 3 minutes; the roll pencil edit is the tightest, p95 about 43 ms; the detailed log shows p50, p95 and the slowest sample of each test). Cold start and UI freezes are not guarded by a test: only
  the hidden-desktop script `.claude/project/ScoreShaper/media-pipeline/capture-perf-baseline.ps1` measures them.
- **Built-in timing:** start the app with the environment variable `SCORESHAPER_PERF=1` and it writes
  `%LocalAppData%\ScoreShaper\logs\perf.log` (`PerfLog`, `PerfProbes`): startup marks with memory, Editor key or click
  to drawn screen, Play (or a typed note) to the first note sent, every UI freeze over 100 ms with the input before it,
  and memory when the Editor opens a song and when the app closes. Piano-roll lines (`roll`) time opening the roll,
  a scroll or zoom paint, a drag step and an edit. Without the variable nothing is measured or written.
- **Start-up:** the window builds only the Start area before it shows. The Editor, Audio and All settings pages sit in `LazyArea`
  slots (`MainWindow.xaml`) and are built when first shown (`MainWindow` sets what each slot makes); a new page goes in a
  slot the same way, and a slot keeps `Visibility` Collapsed until its binding runs (WPF applies the bindings at the first
  layout, so a Visible slot would build its page for the first window). The Editor key table and the MIDI keyboard look start
  after the first window (`MainWindow.OnFirstRendered`). The release is published ready-to-run (`PublishReadyToRun`).
- **Profiling a running app:** `dotnet-trace` (where the time goes) and `dotnet-counters` (memory, garbage collection,
  thread pool), installed with `dotnet tool install -g dotnet-trace` and `dotnet tool install -g dotnet-counters`.
  `dotnet-trace collect --name ScoreShaper --output %TEMP%\scoreshaper.nettrace` records a trace (open it in Visual Studio
  or PerfView); `dotnet-counters monitor --name ScoreShaper` shows live numbers.

## Problem logs

Unexpected problems are saved with full details in `%LocalAppData%\ScoreShaper\logs` (newest 20 kept).
Ask a buyer who reports a crash for the newest `problem-*.txt` file there.

## Make a release

1. Raise `<Version>` in `Directory.Build.props`, add the changes to `release/CHANGELOG.txt` and replace its `(unreleased)`
   heading with the month, e.g. `1.2.2 (2026-11)`.
2. Run `pwsh release/make-release.ps1` (tests, publish, the full and the demo zip with checksums in `release/out`),
   Upload both: the demo as the free demo file.
3. For new store pictures run `pwsh release/make-images.ps1`.
4. For the Audio Add-on run `pwsh release/make-addon.ps1` (first the accuracy gate: it renders the generated test set into
   `%TEMP%\claude\ss-audio-set` when missing, downloading FluidSynth and a sound bank into temp and deleting them again, runs the add-on
   on it and compares with `tests/GuitarProWizard.AudioAccuracy/baseline.json`; a drop of more than 2 points or a changed tempo
   verdict stops the build before any zip. Then it publishes `src/GuitarProWizard.AudioAddon`, writes `files.sha256` and
   its `THIRD-PARTY-NOTICES.txt` (from `release/ADDON-NOTICES.txt` plus Basic Pitch's licence and NOTICE), packs `ScoreShaper-Audio-Addon-<version>-win-x64.zip`
   (the same bytes every time: sorted entries, fixed time stamps) with its checksum in `release/out`; it warns at 40 MB, stops at 150 MB, and
   stops when the zip rounded to 5 MB is not the size in `AudioAddonScreen.AddonSizeText`, the one size text the screen, the store texts and a test use). The folder holds only the add-on, NAudio, ONNX Runtime (its managed DLL and the win-x64
   `onnxruntime.dll`) and the `models` folder (no `GuitarProWizard.Core.dll`: the app's Core is used). The two models, their sources and
   hashes, and how to rebuild the beat_this one are in `release/model-sources.md`. A new NuGet package for the add-on needs its entry in
   `release/ADDON-NOTICES.txt` and, if it must ship, in its `$keep` list.
   Upload it with butler to channel `windows-audio-addon` (see `release/STORE-LISTING.md` section 6). The add-on's version is
   the app's `<Version>`, so rebuild and upload it with every release.

**One rule: change the exe only when needed, and bundle fixes into one release.** Windows counts how often it has seen
each downloaded exe, and every new build starts that count again, so buyers see "Windows protected your PC" again.
Collect text and small fixes and ship them together; the Help texts are built into the exe, so a text change is an exe change too.

The release script stops when `CHANGELOG.txt` still says "(unreleased)", when a package of the app's `packages.lock.json` (it includes Core's packages) is not named in
`THIRD-PARTY-NOTICES.txt` (add its entry and licence text), or when a file for the zip is missing. Each zip holds one folder
(`ScoreShaper-<version>\` or `ScoreShaper-Demo-<version>\`) and `.itch.toml` beside it for the itch.io app (butler pushes the zip, not the inner folder); the Demo carries `QUICK-START-Demo.txt` as its `QUICK-START.txt`.

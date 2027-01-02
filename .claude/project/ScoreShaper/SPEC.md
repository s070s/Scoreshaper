# ScoreShaper - specification and manual

Plain-English description of the whole project, written 2026-11-05 from the memory notes, the repo docs and the git history. The repo's `README.md` is the detailed product manual (every setting, rule and known limit); this file is the map around it. Facts that no source gave are marked `null` or "not recorded".

## 1. Purpose and status

ScoreShaper (code name GuitarProWizard; called TabWizard until 2026-10-07) is a commercial Windows program that works on whole folders of songs without opening Guitar Pro. It reads Guitar Pro, MIDI, MusicXML, Capella and alphaTex files and can:
- split songs into practice parts (every N bars or beats, by sections, by repeats, by empty bars) and find repeated Patterns and duplicates;
- change tracks (keep, remove, rename, reorder, duplicate, merge, split by pitch);
- transpose, move every song to one key and retune guitar and bass, with every note checked;
- write practice speeds (70%, 85% ... and a speed-up file);
- build a riff library (each riff once across all songs), a catalog of the songs and printable PDF practice sheets;
- watch a folder and process new songs automatically.

Business: one-time purchase, USD 17 on itch.io (changed 2026-11-06 from USD 19), free updates for 1.x. Sold on itch.io only: the Gumroad pages were deleted on 2026-11-22. A free Demo edition (same code, Process saves at most 10 songs per run) is on itch.io. Commercial licence, private repo, no code signing, no licence-key check in the app.

Status on 2026-11-06:
- Version 1.2.1 (Watch folder button fix) is built and on itch.io (2026-11-08), uploads pushed with butler. 42 presets, 498 tests. `main` at `fefe9a4`.
- Stores live since 2026-10-07. On 2026-11-06 itch.io had 7 views in 30 days (all from itch.io's own lists), 0 downloads and 0 sales. The diagnosis in `.claude/project/ScoreShaper/docs/SALES-PLAN.md` is: the problem is traffic, not the product.
- 2026-11-06 strangers-only push (`.claude/project/ScoreShaper/docs/SALES-PLAN.md` section 0): readable covers, the 1.2.0 demo video, 3 short videos, a looping GIF and every paste-ready text (`release/STORE-LISTING.md` section 9) are done. Targets after 4 weeks: 100+ outside visits, 15% demo downloads, 5% buying. Teachers and the Microsoft Store are on hold by owner choice.
- Next work (see `TASKS.md`): the owner's store page, video upload, discount, posting and listing steps, then measuring every Monday; translations and the detection-accuracy pass once sales show the page works.

## 2. Stack and versions

| Part | Version / note |
|---|---|
| .NET SDK | 10.0.100, `rollForward: latestFeature`, no previews (`global.json`) |
| Core, Cli, Tests | `net10.0`; App is WPF, `net10.0-windows` |
| alphaTab | 1.8.4 (reads and writes songs; file model changes between versions) |
| DryWetMIDI | Melanchall.DryWetMidi.Nativeless 8.0.3 (MIDI reading and writing) |
| SkiaSharp | 4.153.1 (PDF sheets, vector pages) |
| Bravura | music font from alphaTab's embedded resource (SIL OFL 1.1) |
| Tests | xunit 2.9.3, 498 tests; alphaTex test songs via `tests/GuitarProWizard.Tests/TestSongs.cs` |
| Release | self-contained single-file `ScoreShaper.exe` (about 140 MB), win-x64, runs without .NET installed |
| Build rules | every warning fails the build (`Directory.Build.props`, .NET 10 analysis level); package versions in `Directory.Packages.props`; exact versions locked in `*/packages.lock.json` |
| CI | None: GitHub Actions stripped and disabled 2026-11-08 (owner rule); every check runs locally. Dependabot opens one grouped NuGet PR a month, checked locally before merging |
| Product version | 1.2.1 (`Directory.Build.props`) |
| Support end | .NET 10 updates end November 2028 (move to .NET 12 LTS between Nov 2027 and Nov 2028) |

## 3. Repository layout and key files

Repo: `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper`, remote `https://github.com/s070s/Scoreshaper.git` (private; an older memory note spells it `GuitarProWizard.git`).

| Path | What |
|---|---|
| `src/GuitarProWizard.Core/` | all logic: Analysis, Batch, Building, Duplicates, Export, Library, Loading, Midi, Music, Pitch, Settings, Sheets, Splitting, Tracks, Validation, Watching |
| `src/GuitarProWizard.App/` | WPF app (view models in `ViewModels/`, `MainWindow`, `AboutWindow`, `HelpTexts.cs`) |
| `src/GuitarProWizard.Cli/` | command-line tool (same engine) |
| `tests/GuitarProWizard.Tests/` | tests, one folder per Core area |
| `release/` | `make-release.ps1`, `make-images.ps1`, `make-manual.ps1`, `STORE-LISTING.md`, `CHANGELOG.txt`, `EULA.txt`, `QUICK-START.txt`, `THIRD-PARTY-NOTICES.txt`, `ScoreShaper-Guide.html`, `images/` (store covers, 7 screenshots, `sample-sheet.pdf`), `video/` (gitignored), `out/` (zips and SHA-256 files) |
| `docs/manual/guide.md` | source of the user guide, turned into `release/ScoreShaper-Guide.html` |
| `docs/prompts/` | ready prompts for translations and detection accuracy (copies also in this folder's `docs/prompts/`) |
| `.claude/project/ScoreShaper/docs/specs/2026-10-03-guitarprowizard-design.md` | the original 1.0 design, historical |
| `README.md`, `MAINTAINING.md` | product manual; upkeep, library check, releases |
| `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `.gitattributes` | what keeps the build identical on every PC |
| `input/` | 1,162 real test songs (gitignored, mostly metal in low tunings) |

Key code: `Core/Pitch/KeyFinder.cs`, `StringPlacer.cs`, `PitchVerifier.cs`; `Core/Analysis/SectionFinder.cs`, `PatternFinder.cs`; `Core/Duplicates/`; `Core/Batch/BatchProcessor.cs`, `PartWriter`; `Core/Sheets/` (`SheetCanvas`, `SheetRenderer`, `PagePlanner`, `SheetCleaner`, `MeterGrid`, `SheetVerifier`, `SheetPdfWriter`); `Core/Watching/` (`FolderWatcher`, `FolderWatchRunner`); `Core/Settings/ProductInfo.cs` (name, store links, Demo edition).

## 4. Architecture and data

- A run goes: scan the songs folder, load each song with alphaTab (one at a time because alphaTab restarts its numbering per load), plan the parts (Preview shows names without building), build and write each part, then reopen and check every written file before it counts as done. A file that fails the check is deleted.
- Settings (`WizardSettings`) are saved as JSON in `%AppData%\ScoreShaper`, each file with a `FormatVersion`. Unreadable values fall back to defaults; the old file is kept as a dated copy. Raising the meaning of a setting means raising `WizardSettings.CurrentFormatVersion`, adding a step to `SettingsStore.Upgrade` and a case in `SettingsCompatibilityTests.cs`.
- Output: `<output>/<same subfolders>/<song>/<song> - NN - <section>.gp|.mid|.pdf`, plus `<output>/_reports/<time>/report.csv`, `log.txt`, `catalog.csv`, `catalog.html`.
- The riff library remembers riffs across runs in `_reports/part-index.tsv` (Batch/PartRegister).
- PDF sheets: alphaTab lays out a sheet copy (tidied rests, made from the part's own `.gp` bytes) and draws through the own `SheetCanvas` into SkiaSharp vector pages; `SheetVerifier` compares every note with the part; a failed sheet is a warning and the part's `.gp`/`.mid` stay.
- The Demo edition is the same code built with `-p:Edition=Demo`; there is no unlock, because the app has no licence check.
- Problem logs: `%LocalAppData%\ScoreShaper\logs\problem-<time>.txt` (newest 20 kept).
- Performance: about 0.8 s per song on 4 cores (10,000 files); riff preset on all 1,162 songs made 215,530 riffs in 41 minutes; "Printable practice sheets" about 23 minutes, "per instrument" about 45 minutes.

## 5. Features: done and planned

Done (history in `release/CHANGELOG.txt`):
- 1.0.0 (2026-10-03): reading Guitar Pro 3-8 and MIDI, splitting, Patterns, duplicate removal, track operations, GP7 and MIDI output with checks, 34 presets, WPF app and CLI.
- 1.1.0 (2026-10-04): transpose, move to key, retune, practice speeds, exact-copy and same-music handling, catalog and filters, MusicXML/Capella/alphaTex input, the Start tab with three steps, drum and bend fixes.
- 1.2.0 (2026-10-07 to 10): PDF practice sheets, watch folder, Help menu and user guide, riff library ("Also across songs", "Leave out silent parts", "Folder per instrument first", preset "1-bar riffs, each once in all songs"), presets "Printable practice sheets per instrument" and "Printable practice sheets" (42 presets), vocal detection by name / voice sound 85 / lyrics, several part-building fixes.
- 2026-10-28: free Demo edition (10 songs per run), new top section, Guitar category and tags.
- 2026-11-08: 1.2.1 (Watch folder fix); GitHub Actions stripped; USD 17; itch.io uploads now through butler channels `windows` and `windows-demo`.

Planned (see `TASKS.md` for order and detail):
- Store page fixes, video upload, promotion push to strangers, weekly measuring. Microsoft Store (MSIX) and teacher emails are on hold (owner choice, 2026-11-06).
- After sales prove the page: translations (German, Spanish, French, Portuguese Brazil, Italian, Greek; prompt `.claude/project/ScoreShaper/docs/prompts/translations.md`) and the detection-accuracy pass (`.claude/project/ScoreShaper/docs/prompts/detection-accuracy.md`).
- Owner request 2026-11-25 (`HANDOFF.md`, first State line): drag result parts into a DAW as MIDI (SS-DND); audio files as input through free offline models with stems and cross-checks (SS-AUDIO-RESEARCH); an editor in stages from the MuseScore and Guitar Pro manuals (SS-EDITOR-RESEARCH); an overhaul that holds them (SS-LOOK-RESEARCH, SS-UX-PROPOSAL). Each big one is a proposal first and is built only after the owner's yes (SS-V2-PLAN); the sales material follows (SS-V2-SALES).
- Owner request 2026-12-09: 58 editor score tools (SS-TL-*), waiting for the owner's go (SS-TL-GO); decisions in section 6.
- Upkeep: monthly Dependabot merges, yearly check, move to .NET 12.

Ideas not chosen: licence keys checked by the app (for example through Lemon Squeezy); Mac version (not until Windows sales show demand); paid ads and price below EUR 12 / USD 14 (sales plan section 10).

Decided against: downloading tabs from Ultimate Guitar or Songsterr (terms forbid it); code signing (too costly).
- 3.0 (in work since 2027-01-02, tasks `SS-30-*`, `docs/specs/2026-12-26-scoreshaper-3.0.md`): dashboard, song maps, pitch wheel and CC lanes, Analyzer, Generator, instrument views, more features, command line. Everything ships together.

## 6. Owner rules and decisions

The full list is in `HANDOFF.md` ("Owner rules") and in the memory file `project-decisions.md` (no decision IDs exist; entries are dated 2026-10-03 to 2026-10-10). In short:
- Key rule: a major key and its relative minor are one key, shown major first ("C/Am"); the notes played decide; ties are listed for the owner, never guessed.
- Transpose, key detection, retune, duplicates and difficulty must be 100% correct; an unplayable note in a track that is saved fails the song and nothing is written (a track left out of the saved file does not stop it; owner 2027-01-01). Sheets are checked note by note, but a failed sheet is only a warning.
- Exact copies go to the Recycle Bin, never permanent delete. Same-music songs are only skipped.
- Practice speeds: both separate files per speed and a speed-up file. Any input alphaTab reads is accepted.
- No tab scraping. No code signing or licence checks for now. The page Process (called Start before 3.0) stays at 3 steps. Settings labels use 1-3 plain musician words.
- Name ScoreShaper only (rejected: TabWizard, ScoreForge, PartForge, SongForge, LoopForge). Price USD 17 on itch.io; the "sell for EUR 100" request only meant "make it maximally professional".
- Marketing: honest itch.io AI disclosure (Yes: graphics, text, code); never buy the own product or fake reviews; promo uses generated demo songs only.
- Sheets: "Printable practice sheets per instrument" is the main sheets preset; "Fit at least 2 bars per line" is on by default from 1.2.2 (owner answer 2026-11-20, task SS-FIX-AUD-23; it was off before).
- Riff library: riffs per instrument family; "the same riff" means exactly the same incl. techniques and dynamics, also in another key or octave; drums exact only.
- Vocals: by name, voice sound 85 or sung lyrics; "Choir" and sound-layer names (Background, Pad, Ambient, FX) are not vocals.
- Audio input (owner answers 2026-12-06, SS-AUDIO-OK, questions in `docs/research/AUDIO-RESEARCH.md` section 13): build stage 1 now (licence-clean: single notes, voice, bass and drums, one instrument at a time; one instrument at a time is useful enough); stage 2 (Basic Pitch chords, beat_this tempo) waits until the owner has written permission from Spotify and JKU, a lawyer's opinion, or decides to accept the training-music doubt; full band mixes stay out until a stem splitter with a licence that allows selling exists. "Accept all unsure notes" is an always-shown button: pressing it is the user's choice, no separate setting. No own recordings: accuracy stays stated as "on generated music only".
- Editor (owner answers 2026-12-06, SS-EDITOR-OK, questions in `docs/research/EDITOR-PROPOSAL.md` section 8): build stage 1 now. The stage order stays, merged into 4 stages with a small first stage: 1 basic editor; 2 guitar techniques, drums, song structure and texts; 3 more notation, layout and print; 4 sound, practice and tools. All tracks or chosen ones on screen, smooth with all tracks on an office laptop (4 cores, 8 GB, built-in graphics; checked with the app limited to 4 cores). Input and output songs can be edited, saved over, renamed and deleted, and new songs created; every save-over, rename and delete asks in a confirmation dialog first, and the old file goes to the Recycle Bin. Tab and staff entry are equals, as in Guitar Pro.
- Overhaul (owner answers 2026-12-06, SS-UX-OK, questions in `docs/research/UX-PROPOSAL.md` section 8): a left rail with Start, Editor and Audio; the Start page keeps its 3 steps. No sample songs anywhere (rule kept). Get started list in the empty results area. Practice tools in Now playing (loop, 70 / 85 / 100 % speed, count-in, bar and beat counter). ScoreShaper blue by default, "Windows colour" as a choice on the Look page. Songs from audio are saved in the songs folder under "From audio". The Demo editor opens, edits and plays but never saves, renames or deletes, songs from audio included. Undo after Delete results. Downloads of FluidSynth and the GeneralUser GS sound bank into the temp folder are allowed for the generated audio test set (SS-AU-TESTSET), never shipped.
- Score tools (owner list and answers 2026-12-09, tasks SS-TL-*, gate SS-TL-GO): 58 editor tools in 16 groups (selection, pitch remap, melodic, harmony, playing techniques, pitch bend, velocity, humanize, timing, note length, bars, repeat, generators, tracks, instrument setup, interface), written as tasks only; building waits for the owner's go. Editor only (no Start tab batch); each tool works on the selection, from the menu bar, the right-click menu and a key, one undo step. MIDI-only values (exact velocity, timing offsets, longer sound, pitch-wheel curves, keyswitch notes) are exact in MIDI saves and drags; a Guitar Pro save rounds them to the nearest notation and warns once. Remap rules apply at once from the original pitches and a note landing on a same-time note stays separate. "Reverse Selection" is "Reverse Pitch Only" (rhythm kept); Retrograde mirrors notes, lengths and rests. Rotate turns pitches over the rhythm. "Duplicate Operations" = Repeat last tool. Ramp influence = ramp plus a 0-100 % blend. Remove Gaps = two tools (Lengthen into gaps, Close gaps). Soloize keeps highest/lowest/loudest/first (dialog). Selection to new Track (copy) or new Part (new song file). The app window always opens maximized. Generators fill the selected bars or a new track; Odd/Even/Alternating/Offset pick grid steps inside the selection; Rhythmic Displacement stays inside the selection; Ostinato follows each bar's chord; the Pattern Library holds user and built-in patterns incl. drums; Strum custom = strum rhythm and string order; "with overlap" = longer MIDI sound, let ring in Guitar Pro. Overlapping EDITOR-FEATURES rows moved from SS-ED-STAGE2/3/4 to these tasks (notes on those tasks).
- Working style: "work until everything is done" means build, tests, live run, docs, commit and push; short commands are full jobs; ask once before downloading or installing a tool; clean up temp drives and scratch.
- Audio 2 go (owner, 2026-12-20): the owner accepts the training-music doubt of Basic Pitch and beat_this (their licences allow selling, but part of their training music was research-only or copyrighted), so Audio 2 may be built and shipped.
- 3.0 order (owner 2027-01-02): the features of 3.0 are built before the PC steps of the release with the fixes. They stay on the working branch: main holds the fixes and the tighter Demo only (`b983d2b`), and 3.0 reaches main after that release. The tasks that need the accuracy pass (SS-3) still wait for it.

## 7. How to set up, build, test, run and release

Needs Windows and the .NET 10 SDK (`global.json` picks it). Run in the repo folder.

```
dotnet build
dotnet test
dotnet run --project src/GuitarProWizard.App
dotnet run --project src/GuitarProWizard.Cli -c Release -- --input <in> --output <out> --preset "<name>"
```

- Warnings fail the build; `Find_LargeSongIsFast` is a timing test that can fail on a busy PC (rerun when idle).
- A Release build fails while a CLI run uses `bin/Release` (build Debug then).
- Release (PC idle): `pwsh release/make-release.ps1` (tests, publish, full and demo zips with SHA-256 in `release/out`); `-Edition Demo|Full` packs one edition, `-SkipTests` skips tests. Store images: `pwsh release/make-images.ps1`. User guide: `pwsh release/make-manual.ps1`.
- Steps for a release: raise `<Version>` in `Directory.Build.props`, add to `release/CHANGELOG.txt`, run the script, update the stores (`release/STORE-LISTING.md` section 6; itch.io only through `butler push` at `C:/Users/GS/butler/butler.exe`, logged in as s070s, so download counters carry over), post an itch.io devlog.
- Library check before a release that changes a reader, writer or .NET: run the CLI on a folder of 1,000+ songs with the six presets listed in `MAINTAINING.md` and compare failed counts with the baseline there.
- Monthly: merge green Dependabot PRs; alphaTab or DryWetMIDI bumps need the `MAINTAINING.md` library check. Yearly: the check in `MAINTAINING.md`.
- Measure sales every Monday with the table in `.claude/project/ScoreShaper/docs/SALES-PLAN.md` section 9.

## 8. Conventions

- Beginner-readable C#, full-word names, CRLF on disk and LF in the repo (`.gitattributes`), PowerShell 7 scripts.
- Packages only through `Directory.Packages.props`; ask before adding one.
- Every behaviour change gets an xUnit test (alphaTex songs via `TestSongs.cs`).
- Commit messages: short, imperative or descriptive, one commit per logical change (see `git log`). No AI attribution.
- Store texts, images and the demo video stay in step with the features (`release/STORE-LISTING.md`).
- Reports: Changes; Issues; Questions for the owner; Steps only the owner can do.
- The repo has no CLAUDE.md (removed 2026-10-12); rules live in the global CLAUDE.md.

## 9. Gotchas

- Store version facts: itch.io on 1.2.1 since 2026-11-08; older memory notes saying "store still 1.1.0" and "launch price USD 14" are out of date.
- itch.io was not found in a search for "guitar pro" on 2026-10-28; the 2026-10-14 listing check (TASKS 1c) has no recorded result.
- `release/video` (gitignored) holds the 1.2.0 demo (60 s) and 3 short videos (33 s), each in 16:9 and 9:16, made 2026-11-06; `release/images/demo-loop.gif` is in Git. FFmpeg is not installed on its own: the FileOptimizer copy (`C:Program FilesFileOptimizerPlugins64fmpeg.exe`) has no ffprobe.
- Microsoft Store: individual developer registration is free (since September 2025) and the Store keeps 15% of each sale; the owner believed it costs money and put it on hold.
- The ready prompts in `docs/prompts/` contain dead facts: path `C:\Users\GS\Desktop\GuitarProWizard`, `.claude/CLAUDE.md` (no longer exists), "431 tests" (now 498), `docs/TASKS.md` (deleted from the repo; tasks live in this folder), "Opus 5.5". Fix these before pasting.
- alphaTab restarts numbering per song load, so songs load one at a time. Rare alphaTab hangs are cut off after 60 seconds per write.
- Release build fails while a CLI run uses `bin/Release`.
- The `ScoreShaper.txt` file in `C:\Users\GS\Desktop\Dev\ScoreShaper\` is an old copy of the detection-accuracy prompt and should be deleted.
- Reddit and the stores treat self-promotion and fake reviews as abuse; follow `.claude/project/ScoreShaper/docs/SALES-PLAN.md` section 5.

## 10. Open owner items

- TASKS 1a store test purchases, 1c itch.io listing check, 1d Greek accountant (έναρξη δραστηριότητας).
- Store page work, video upload, the itch.io launch sale, posts and directory listings (owner-only steps; see `TASKS.md`).

## 11. Glossary

| Term | Meaning |
|---|---|
| Part | one saved piece of a song (a section, a loop, a riff) |
| Pattern | a repeated stretch of bars found in a song |
| Riff library | each riff kept once across all songs and earlier runs |
| Preview / Process | plan the run without writing / run for real |
| Demo edition | free build, saves 5 songs in total; every limit is in `DemoLimits` (2.11.0) |
| Move to key | transpose each song to one chosen key |
| C/Am | a major key and its relative minor shown as one key |
| Preset | a named bundle of settings (42 built in) |
| alphaTex | text format for writing tabs, used for test and demo songs |
| MSIX | Windows app package format for the Microsoft Store |

## 12. Sources

- Memory (`C:\Users\GS\.claude\projects\C--Users-GS-Desktop-Dev-ScoreShaper-ScoreShaper\memory\`): `project-scoreshaper.md` (business, 1.2.0 contents), `project-decisions.md` (section 6), `reference-locations.md` (stores, locations, run times), `feedback-working-style.md`, `user-profile.md`.
- Plan: `C:\Users\GS\.claude\plans\i-want-you-to-fancy-moonbeam.md` (the "make it professional" plan, done; copy in `archive/`).
- Repo: `README.md` (features, limits), `MAINTAINING.md` (build keepers, upgrades, library check, releases), `docs/TASKS.md` (copy in `archive/`), `.claude/project/ScoreShaper/docs/SALES-PLAN.md` (copy in `docs/`), `docs/prompts/*`, `release/STORE-LISTING.md` (store kit and live settings), `release/CHANGELOG.txt`, `release/make-release.ps1`, `global.json`, `Directory.Build.props`, `git log` (dates and hashes).
- `HANDOFF.md` (previous handoff, 2026-11-04).

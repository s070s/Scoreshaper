# GuitarProWizard

Windows app that batch-processes Guitar Pro files without using the Guitar Pro program: split songs into smaller files, find repeated Patterns, remove duplicates, change tracks, and save as Guitar Pro (`.gp`) and/or MIDI (`.mid`). Source files are only read, never changed.

Full design: [docs/superpowers/specs/2026-10-03-guitarprowizard-design.md](docs/superpowers/specs/2026-10-03-guitarprowizard-design.md).

## Build and test

Needs the .NET 10 SDK on Windows.

```bash
dotnet build
```

```bash
dotnet test
```

## Run the app

```bash
dotnet run --project src/GuitarProWizard.App
```

Choose the input folder, the output folder and a preset, then press **Preview** (shows the plan, writes nothing) or **Process**. Settings and your own presets are kept in `%AppData%\GuitarProWizard\`.

## Make a release

```bash
dotnet publish src/GuitarProWizard.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Share only `publish\GuitarProWizard.exe` (about 140 MB). It runs on any 64-bit Windows PC without installing .NET. The file is not signed, so Windows may first show "Windows protected your PC": choose **More info**, then **Run anyway**.

## Run from the command line

```bash
dotnet run --project src/GuitarProWizard.Cli -c Release -- --input input --output output --preset "Whole song → MIDI"
```

Options: `--input <folder>` and `--output <folder>` (required), `--preset "<name>"` (default "Split + match + remove duplicates"), `--settings <file>` (a saved settings JSON file), `--dry-run` (Preview only). Exit code 0 = all fine, 1 = some files failed, 2 = bad options or settings.

Built-in presets: Split + match + remove duplicates · Whole song → MIDI · Every 8 / 16 / 32 bars · By sections · By repeats · By empty bars · Equal parts · Remove duplicate Patterns · One file per instrument · Split track by pitch · Merge tracks.

## Output

- `<output>/<same subfolders as input>/<song>/<song> - 01 - <section>.gp` (and `.mid`).
- `<output>/_reports/<date_time>/report.csv`: one row per part (source, outputs, status, original bars, section, Patterns, same as, tracks, warnings, time taken).
- `<output>/_reports/<date_time>/log.txt`: timestamps, errors, and the time-estimate checks at 25/50/75%.

**Clean output folder** (app button) deletes the `.gp` and `.mid` files, unfinished temporary files and the `_reports` folder in the output folder, then removes folders left empty. It asks first, keeps every other file, and refuses when the input folder is the output folder or inside it, or when the output folder is a whole drive.

Every written file is checked first (bar, track and note counts; the `.gp` is reopened; the `.mid` must have a MIDI header). A file that fails the check is deleted and the part is reported as Failed with the reason.

## Known limits

- Guitar Pro output is Guitar Pro 7 format (opens in Guitar Pro 7 and 8). Guitar Pro 8-only details that alphaTab cannot read are lost.
- MIDI comes from alphaTab, not Guitar Pro's own exporter, so playback can differ slightly.
- D.C./D.S./Coda jumps are not written out (a warning is shown).
- Section finding from the music is a rule-based estimate; section markers always win.
- Some files cannot be read by alphaTab 1.8.4 (for example damaged files or some Guitar Pro 7/8 archives); they are reported as Failed with alphaTab's reason. The app first retries Guitar Pro 7/8 archives after unpacking them itself.
- Preview plans every part and file name but does not build the scores, so problems that only appear while building (for example a failed "After split" track merge) show up during Process.
- "One file per track / family" plans each track or family on its own (its own sections, Patterns and duplicate removal).
- alphaTab can get stuck writing rare content (seen once: MIDI for a merged song). Each Guitar Pro or MIDI write has a 60-second limit; after that the part fails with a clear reason. The stuck work keeps one processor core busy until the app or command ends.
- A few old files hold notes that alphaTab's Guitar Pro writer cannot save (pitch outside 0-127); those parts fail with that reason.
- The app draws its window in software mode, because graphics-card drawing left blank areas on the test machine.
- In the test folder, 1 of 1,163 files cannot be read by alphaTab ("Joe Satriani - Mind Storm.gp4").

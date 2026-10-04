# TabWizard

Windows app that batch-processes Guitar Pro files (and MIDI files) without using the Guitar Pro program: split songs into smaller files, find repeated Patterns, remove duplicates, change tracks, and save as Guitar Pro (`.gp`) and/or MIDI (`.mid`). Source files are only read, never changed.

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

Choose the input folder, the output folder and a preset, then press **Preview** (shows the plan, writes nothing) or **Process**. Settings and your own presets are kept in `%AppData%\TabWizard\`.

## Make a release

```bash
dotnet publish src/GuitarProWizard.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

The result, `publish\TabWizard.exe` (about 140 MB), runs on any 64-bit Windows PC without installing .NET. Windows may first show "Windows protected your PC" for a new file, signed or not: choose **More info**, then **Run anyway**. The warning goes away once enough people have downloaded the file (see "Signing" in [release/STORE-LISTING.md](release/STORE-LISTING.md)). The program is called TabWizard; the code folders and namespaces keep the older internal name GuitarProWizard.

For the stores, run `pwsh release/make-release.ps1`: it runs the tests, builds the program, signs it when a certificate is set up (settings at the top of the script) and packs `release/out/TabWizard-<version>-win-x64.zip` with the quick start guide, the EULA, the third-party notices and the version history, plus a SHA-256 checksum. `pwsh release/make-images.ps1` makes the store covers from the screenshots in `release/images`. Store texts, price and step-by-step setup for Gumroad, itch.io and other stores are in [release/STORE-LISTING.md](release/STORE-LISTING.md). The version number lives in `Directory.Build.props`.

## Run from the command line

```bash
dotnet run --project src/GuitarProWizard.Cli -c Release -- --input input --output output --preset "Whole song → MIDI"
```

Options: `--input <folder>` and `--output <folder>` (required), `--preset "<name>"` (default "Split + match + remove duplicates"), `--settings <file>` (a saved settings JSON file), `--dry-run` (Preview only). Exit code 0 = all fine, 1 = some files failed, 2 = bad options or settings, 3 = stopped with Ctrl+C. With `--dry-run` the summary says "Planned" instead of "Successful".

Built-in presets (34):

| Group | Presets |
|---|---|
| Cutting songs into parts | Split + match + remove duplicates (default) · Every 4 / 8 / 16 / 32 bars · Practice loops: 4 bars, each once · Every beat · Every 2 beats · Every 2 beats, each once · By sections · Each section once · By repeats · By empty bars · Equal parts |
| Duplicates | Remove duplicate Patterns · Remove duplicate Patterns in any key |
| Whole songs | Whole song → MIDI · Whole song → Guitar Pro · Whole song, repeats written out · Plain notes only (no lyrics, chords, markers, dynamics or techniques) |
| Instruments in separate files | One file per instrument · One file per track · Split every track separately · Split every instrument separately · Split guitar, bass and drums separately · Guitars only · Bass only · Drums only |
| Play-along backing tracks | Backing track without guitars / bass / drums → MIDI |
| Track changes | Split track by pitch · Merge tracks · Standard track order (Vocals, Guitars, Keys, Bass, Drums) |

A song with nothing to keep (for example "Drums only" on a song without drums) is reported as Skipped with the reason, not as Failed.

"Split every track separately" and "Split every instrument separately" cut every track (or instrument family) on its own, with its own Patterns and duplicate removal, without a track list.

**Remove duplicates: Repeated parts only** drops whole parts that sound like an earlier part and never cuts anything out of a part; the "each once" presets use it, so a 4-bar practice loop always keeps its 4 bars. The default preset keeps "Both" on purpose (it also cuts repeats out of each part, for the shortest files); pick "Repeated parts only" on the Patterns & duplicates tab to keep parts whole, and presets saved after that keep it.

**Every N beats** (Split tab) cuts every bar into parts of N quarter beats (at least 1), for short practice loops. Each part is saved as a short bar (for example 2/4) and the report shows which beats it holds ("12 (beats 3-4)"). Parts never cross a bar line, and the part-length rules (minimum, maximum, snapping) are not used. A note is never cut: when a written note sounds across a cut, or is tied, slid or hammered into the next beat, that cut is left out and the part is longer (the report counts these). Rests across a cut are split into shorter rests, and drum hits may be shortened, because neither changes the sound. With one file per track or instrument, only that file's own notes can stop a cut.

## MIDI input

MIDI files (`.mid`, `.midi`) are read like Guitar Pro files (tick "MIDI (.mid)" on the Input tab; it is on by default) and go through every preset. They are converted with DryWetMIDI:

- Each MIDI track and instrument becomes a track; channel 10 becomes drums. Channels of one track that set the same instrument are joined (some writers put bent notes on a second channel); channels that never set an instrument stay separate tracks. Track names, instruments, time signatures and tempo changes are kept; a tempo change inside a bar stays at its place in the bar.
- Timing is rounded beat by beat: to 32nd notes, or to 16th-note triplets when a beat's notes clearly fit triplets better (this also covers swing). On MIDI copies of 146 songs 98.3% of notes start at exactly the right time (a straight 32nd grid alone could reach at most 92.9%). Beats that mix triplets with straight notes, quintuplets and 32nd-note triplets are rounded to the nearest point.
- MIDI has no tablature, so the app chooses strings and frets: standard guitar tuning (7 or 8 strings when the music goes lower, and all strings tuned down when it goes lower still), 4-string bass (5 strings, then tuned down, when needed), frets kept close to the previous chord. Tested on MIDI copies of 146 songs: 98.8% of the notes came back with the right pitch, and 212 of about 1 million notes were left out (too high, or more notes than strings). Other instruments (keys, strings, synths…) are written as plain notes without tab.
- Overlapping notes use up to 4 voices; beyond that notes are shortened or joined into chords. Notes that fit no string and drum sounds outside General MIDI 35–81 are left out. Every change is listed as a warning in the report.
- Playing techniques (bends, slides, palm mutes) are not in MIDI files, so they cannot be recovered.

## Output

- `<output>/<same subfolders as input>/<song>/<song> - 01 - <section>.gp` (and `.mid`).
- `<output>/_reports/<date_time>/report.csv`: one row per part (source, outputs, status, original bars, section, Patterns, same as, tracks, warnings, time taken).
- `<output>/_reports/<date_time>/log.txt`: timestamps, errors, and the time-estimate checks at 25/50/75%.

**Clean output folder** (app button) deletes the `.gp` and `.mid` files, unfinished temporary files and the `_reports` folder in the output folder, then removes folders left empty. It asks first, keeps every other file, and refuses when the input folder is the output folder or inside it, or when the output folder is a whole drive.

Every written file is checked first (bar, track and note counts; the `.gp` is reopened with alphaTab; the `.mid` is reopened with DryWetMIDI's strict reader, like other music programs would). A file that fails the check is deleted and the part is reported as Failed with the reason.

MIDI outputs are standard files: notes that ring past a part's end keep their "note stops" inside the track, and Guitar Pro 3-5 "no instrument change" marks are left out instead of being written as an invalid instrument.

## Splitting rules in short

- Parts start at the tempo, instrument, volume and pan in effect at their first bar, and held notes never reach outside a part.
- When no section, repeat or 4-bar boundary fits, a long part is cut into even pieces that keep the minimum length. Moving a cut to a nearby section never makes a part longer than the maximum, and a cut never goes through a repeat block that fits in one part.
- A pickup bar does not count in "Every N bars" or the 4-bar grid, so parts start on the first full bar of a phrase.
- **Leave out empty bars at start and end** removes only silent bars before the first note and after the last one; silent bars in the middle stay, so backing tracks and per-track files keep the song's timing. "By empty bars" cuts at long silent runs; bars where an output track still plays are kept.
- A repeat end without a start sign repeats from the song start (the first one) or from just after the previous repeat, everywhere in the app (parts, "By repeats", "Write out repeats" and the checks).

## Known limits

- Guitar Pro output is Guitar Pro 7 format (opens in Guitar Pro 7 and 8). Guitar Pro 8-only details that alphaTab cannot read are lost.
- MIDI comes from alphaTab, not Guitar Pro's own exporter, so playback can differ slightly.
- D.C./D.S./Coda jumps are not written out (a warning is shown).
- "Write out repeats" reads endings the way written music does: "1.", "2.", "3." play in turn, whatever count the repeat signs carry. alphaTab's own playback (and so MIDI of songs with repeats not written out) can differ on unusual ending layouts.
- Section finding from the music is a rule-based estimate; section markers always win.
- Some files cannot be read by alphaTab 1.8.4 (for example damaged files or some Guitar Pro 7/8 archives); they are reported as Failed with alphaTab's reason. The app first retries Guitar Pro 7/8 archives after unpacking them itself.
- Preview plans every part and file name but does not build the scores, so problems that only appear while building (for example a failed "After split" track merge) show up during Process.
- "One file per track / family" plans each track or family on its own (its own sections, Patterns and duplicate removal).
- alphaTab can get stuck writing rare content (seen once: MIDI for a merged song). Each Guitar Pro or MIDI write has a 60-second limit; after that the part fails with a clear reason. The stuck work keeps one processor core busy until the app or command ends.
- A few old files hold notes that alphaTab's Guitar Pro writer cannot save (pitch outside 0-127); those parts fail with that reason.
- The app draws its window in software mode, because graphics-card drawing left blank areas on the test machine.
- Song names longer than 60 characters are shortened in output folder and file names, and file names are shortened further when a full path would pass 250 characters (Windows' usual limit is 260).
- alphaTab restarts its internal numbering at every song load, so songs are loaded one at a time; building, writing and checking still run on several songs at once. "Work on several songs at once" uses every core but one, and no more songs than half the PC's memory allows (about 700 MB each, since alphaTab needed about 650 MB to load the largest test song). The biggest files start first.
- Speed (measured on 10,000 files, 4 cores): about 0.8 s per song; Guitar Pro saving is about 57% of the time and the full output check (reopening every file) about 30%. Because songs load one at a time, more than about 4 cores add little speed.
- Memory: loading one very large song briefly needs about 650 MB. "Write out repeats" can reach about 1.8 GB for a run, because each repeated bar needs another full copy of the song (alphaTab cannot copy bars).
- Settings and preset files that are damaged or miss a section fall back to defaults; the old file is kept next to it as a dated `.damaged-…json` copy.
- When a save gets stuck (see above), the run ends with a message asking to close and reopen the app to free the processor.
- The window uses WPF's built-in Windows 11 (Fluent) style and follows the Windows light or dark setting.
- In the test folder, 1 of 1,163 files cannot be read by alphaTab ("Joe Satriani - Mind Storm.gp4").
- A tempo mark of 0 BPM (seen in "Angra - Temple Of Hate") is ignored with a warning; at tempo 0 alphaTab wrote a 343 MB MIDI file (now 72 KB).
- Every N beats: a few files tie notes across several empty bars; after cutting, alphaTab no longer finds the start of such a tie, so the later note is played again instead of held (seen in 4 of 146 songs; timing is unchanged).
- Volume and pan changes inside a song (for example a fade-out) are kept in MIDI outputs but not in Guitar Pro outputs, because alphaTab's Guitar Pro writer saves only instrument and tempo changes. The track's starting volume and pan are kept in both.
- Files whose XML nests more than 1,000 levels deep, MIDI files longer than 10,000 bars and MIDI files with a 0-tick beat are refused as damaged (such files ended the whole run or filled the memory).
- Folder shortcuts (junctions and links) are followed, but each real folder is read only once.

## License

TabWizard is commercial software: copyright (c) 2026 s070s, all rights reserved (see [LICENSE](LICENSE)). Buyers use the program under the end-user license agreement in [release/EULA.txt](release/EULA.txt).

The libraries it uses keep their own licenses: [alphaTab](https://github.com/CoderLine/alphaTab) (MPL-2.0, with the Bravura font under the SIL Open Font License), [DryWetMIDI](https://github.com/melanchall/drywetmidi) (MIT), [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (MIT) and the .NET runtime and WPF (MIT). Their notices are in [release/THIRD-PARTY-NOTICES.txt](release/THIRD-PARTY-NOTICES.txt), which ships inside every release zip.

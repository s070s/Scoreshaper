# ScoreShaper

Windows app that batch-processes Guitar Pro files (and MIDI, MusicXML, Capella and alphaTex files) without using the Guitar Pro program: split songs into smaller files, find repeated music, leave out repeats, change tracks, transpose, move songs to one key, retune, make practice-speed versions, catalog and filter a library, and save as Guitar Pro (`.gp`) and/or MIDI (`.mid`). Source files are only read, never changed (the one exception: exact copies can be moved to the Recycle Bin when you choose that).

Upgrades, yearly checks and releases: [MAINTAINING.md](MAINTAINING.md). The original 1.0 design is kept in the project's handoffs notes (`handoffs/ScoreShaper/docs/specs/2026-10-03-guitarprowizard-design.md`).

## Build and test

Needs the .NET 10 SDK on Windows (`global.json` picks it). Every warning stops the build, and package versions come from the lock files.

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

The **Start** tab walks through the three steps every run needs: **1. Your songs** (the input folder), **2. What to do** (a preset, grouped, with one sentence on what it does) and **3. Save folder** (where the new files go); then press **Preview** (shows the plan, writes nothing) or **Process**. Every other setting is on the tabs shown by **Show all settings**. Before the first run the results area says what to do; the table shows plain statuses (Ready, Done, Failed, Skipped) and the most useful columns, with **More columns** for the rest. Settings and your own presets are kept in `%AppData%\ScoreShaper\`.

## Make a release

```bash
dotnet publish src/GuitarProWizard.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableSingleFileAnalyzer=false -o publish
```

The result, `publish\ScoreShaper.exe` (about 140 MB), runs on any 64-bit Windows PC without installing .NET. The file is not signed, so Windows may first show "Windows protected your PC": choose **More info**, then **Run anyway**. The program is called ScoreShaper; the code folders and namespaces keep the older internal name GuitarProWizard.

For the stores, run `pwsh release/make-release.ps1`: it runs the tests, builds the program and packs `release/out/ScoreShaper-<version>-win-x64.zip` with the quick start guide, the EULA, the third-party notices and the version history, plus a SHA-256 checksum. It also packs the free demo, `ScoreShaper-Demo-<version>-win-x64.zip` (`-Edition Full` or `-Edition Demo` packs only one). The demo is the same code built with `-p:Edition=Demo` (the `DEMO` constant, `ProductInfo.IsDemo`): Process saves at most `ProductInfo.DemoSongsPerRun` (10) songs per run, the first ones by name, and lists the rest as Skipped with a notice naming the store page (damaged songs do not use the limit up; the notice says what was saved and how to go on); Preview looks at every song and marks the ones past the limit "Over the Demo limit"; the window title says "ScoreShaper Demo" and a "Buy the full version" button opens the store page. `pwsh release/make-images.ps1` makes the store covers from the screenshots in `release/images`. Store texts, price and step-by-step setup for Gumroad, itch.io and other stores are in [release/STORE-LISTING.md](release/STORE-LISTING.md). The version number lives in `Directory.Build.props`.

## Run from the command line

```bash
dotnet run --project src/GuitarProWizard.Cli -c Release -- --input input --output output --preset "Whole songs as MIDI files"
```

Options: `--input <folder>` and `--output <folder>` (required), `--preset "<name>"` (default "Practice parts of about 16 bars, repeats left out"; a preset name from before 1.2.2 still works and the tool says its new name), `--settings <file>` (a saved settings JSON file), `--dry-run` (Preview only), `--key "<song>=<key>"` (pick the key of a song whose key is unclear; repeatable), `--only-chosen-keys` (process only those songs: the second pass of "Move to key"). Songs with an unclear key are printed with a ready-to-copy `--key` option. Exit code 0 = all fine, 1 = some files failed, 2 = bad options or settings, 3 = stopped with Ctrl+C, 4 = an unexpected problem (details saved in `%LocalAppData%\ScoreShaper\logs`). With `--dry-run` the summary says "Planned" instead of "Done".

Built-in presets (40; the old names of 1.2.1 and earlier are in the rename table of the guide):

| Group | Presets |
|---|---|
| Cutting songs into parts | Practice parts of about 16 bars, repeats left out (default) · Practice parts of 4 / 8 / 16 / 32 bars · Practice loops of 4 bars, repeats left out · Practice loops of 1 beat · Practice loops of 2 beats · Practice loops of 2 beats, repeats left out · Practice parts by section · Practice parts by section, repeats left out · Practice parts between repeat signs · Practice parts cut at empty bars · Practice parts of equal length, 4 per song · Printable practice sheets, one per instrument · Printable practice sheets, whole band on one sheet · 1-bar riffs from all songs, repeats left out |
| Leave out repeated music | Whole songs, repeats left out · Whole songs, repeats left out in any key |
| Whole songs | Whole songs as MIDI files · Whole songs as Guitar Pro files · Whole songs, repeat signs written out · Whole songs, plain notes only (no lyrics, chords, markers, dynamics or techniques) |
| Instruments in separate files | Whole songs, one file per instrument · Whole songs, one file per track · Practice parts of about 16 bars, one set of files per instrument · Whole songs, guitars only · Whole songs, bass only · Whole songs, drums only |
| Play-along backing tracks | MIDI backing track without guitars / bass / drums |
| Track changes | Tracks split into low and high at middle C · Guitar tracks merged into one track · Tracks in standard order (Vocals, Guitars, Keys, Bass, Drums) |
| Pitch, practice and library | Songs moved to C/Am · Songs retuned to standard tuning · Songs retuned to Drop D · Practice loops of 4 bars at 70, 85 and 100 percent speed · Catalog of all songs, no new song files |

A song with nothing to keep (for example "Whole songs, drums only" on a song without drums) is reported as Skipped with the reason, not as Failed.

"Practice parts of about 16 bars, one set of files per instrument" cuts every instrument family on its own, with its own repeats and leaving out repeats, without a track list. For a song with two guitar tracks it gives one guitar file; with **Files** on the Tracks tab set to "File per track" it gives one for each track. The three presets of 1.2.1 and earlier that did this separately for guitars, bass and drums, for every track and for every instrument are this one preset now; their old names still work in saved settings and on the command line and give their old output.

**Instrument families** come from each track's sound (General MIDI program), and drum tracks are always Drums. A track is Vocals when its name says so (vocal, voice, vox, singer, Voc., BV, voz, voix, voce, coro …), or when its name names no instrument (guitar, gtr, bass, keys, synth, rhythm, solo …) and it either uses the sound "Lead 6 (voice)" or plays a mostly single-note line (at most 1 beat in 10 a chord) with lyrics under at least half of its notes: Guitar Pro files often store the singer with a guitar, wind or synth sound, while lyrics copied onto a rhythm guitar sit on chords. Sound-layer names ("Background", "Pad", "Ambient", "FX") count as instrument names. Printed sheets use the families decided on the whole song (`SongJob.TrackFamilies`), so a singer keeps a notes-only staff even when the part drops its lyrics.

**Also across songs** (Repeats tab): parts with exactly the same music for the same instrument families are kept once. `PartFingerprint` writes the part's notes (start, length, pitch, and techniques with Match by = Exact) and time signatures as one text, with pitches counted from the part's lowest note when transposed copies match (from its octave with octave copies only; drums keep their sounds), and stores its SHA-256 hash; similarity below 100 % is not used. While songs run in parallel, `PartRegister` lets the earliest part (songs in run order, then parts in order) claim each music, so later parts with that music are not written; the check after the run (`LibraryChecks.MarkSamePartsAcrossSongs`) settles the rest the same way, so the result never depends on timing. Parts kept are listed in `_reports/part-index.tsv`; later runs into the same save folder (and the watch folder) skip music already listed while its file still exists. "Keep = Last" or more than one copy are decided only after the run. **Leave out silent parts** (Split tab) drops parts in which the saved tracks play no note; **Instrument folders (Guitars, Bass...)** (Output tab) puts every file under its instrument family folder. The preset "1-bar riffs from all songs, repeats left out" combines them: every bar of every track, Match by = Exact, transposed and octave copies match, Repeated parts, one file per track, Guitar Pro only, files named "{song} - {track} - bar {start:000}" in Guitars/, Bass/, Drums/ … On all 1,162 test songs (2026-10-10) every song worked: 215,530 unique riffs (Guitars 93,208, Drums 56,661, Bass 30,134 …, 1 GB) and 577,395 repeats left out (54,017 of them found in another song or track) in 41 minutes; a 59-song sample gives the same 13,106 riffs on every run.

**Remove: Repeated parts** drops whole parts that sound like an earlier part and never cuts anything out of a part; the presets "Practice loops of 4 bars, repeats left out", "Practice loops of 2 beats, repeats left out" and "Practice parts by section, repeats left out" use it, so a 4-bar practice loop always keeps its 4 bars. The default preset keeps "Both" on purpose (it also cuts repeats out of each part, for the shortest files); pick "Repeated parts" on the Repeats tab to keep parts whole, and presets saved after that keep it.

**Every N beats** (Split tab) cuts every bar into parts of N beats (at least 1), for short practice loops. Each part is saved as a short bar (for example 2/4) and the report shows which beats it holds ("12 (beats 3-4)"). Parts never cross a bar line, and the part-length rules (minimum, maximum, keep repeats whole, shorter last part, move cuts) are not used and greyed. The last beats of a bar that are fewer than N join the part before them (3 beats in 4/4 gives one 4-beat part per bar), so no part is shorter than asked. A note is never cut: when a written note sounds across a cut, or is tied, slid or hammered into the next beat, that cut is left out and the part is longer (the report counts these, and the notice above the results sums them up). Rests across a cut are split into shorter rests, and drum hits may be shortened, because neither changes the sound. With one file per track or instrument, only that file's own notes can stop a cut.

## Pitch: transpose, move to a key, retune

**Pitch** tab (under **Show all settings**). Drum tracks never change.

- **Transpose by semitones** moves every pitched note by the same amount (-24 to 24).
- **Transpose to key** moves each song from its own key to the chosen key, the shorter way (**Nearest**; when a note does not fit that way, the other way), or always **Up** or **Down**.
- **Retune** gives the chosen tracks (default "Guitars, Bass") a new tuning: Standard, Eb standard, D standard, Drop D, Drop C#, Drop C, a custom one such as `D2 A2 D3 G3 B3 E4`, or **Same frets**: with a transpose, the strings of every tab track move by the same semitones (down 2 = every string down 2), so every note keeps its string and fret and the move fits. Every note keeps sounding the same; only strings and frets change. 7- and 8-string guitars and 4-, 5- and 6-string basses get the matching form (Drop D on a 7-string is Drop A).

How the key is found: every pitched note adds the time it sounds to its note name (C, C#, D …); the key whose seven notes hold the most of that time wins. A major key and its relative minor share their notes, so they are one key, written major first: **C/Am**. The notes decide, not the key signature. The file's key signature is used only when it names one of the keys that fit best: then it settles a tie and gives the spelling (Gb/Ebm instead of F#/D#m). The report gives the key fit, the share of note time inside the key. When several keys fit equally well and the file names none of them (often in pentatonic riffs), the key is **unclear**: all fitting keys are listed ("D/Bm | G/Em | A/F#m"), and "Transpose to key" skips the song. Pick its key on the **Keys** tab of the results and press **Move chosen songs**; that second pass processes only those songs and updates their rows.

How notes are placed: each note stays on its string when it fits there (fret 0 to 24 minus the capo, or the highest fret the song already uses); otherwise it moves to the free string with the lowest frets. Notes joined by a tie, slide or hammer-on/pull-off stay together on one string. A natural harmonic moves to the harmonic place that gives the new pitch, or becomes an artificial harmonic of the same pitch. Trills, chord names, chord diagrams and key signatures move along; forced sharps and flats are cleared because the old spelling no longer fits.

Correctness: every changed song is saved, opened again and compared note by note with the plan (pitch, rhythm, playing techniques, strings within the frets, new tuning). A song where any note cannot be played after the change (below the lowest string, above the highest fret, or no free string) **fails** with the bar, track and note, and nothing is written for it; a failed change never leaves a half-changed song.

## Printed sheets (PDF)

**Output** tab: **PDF sheets** (or the preset "Printable practice sheets, whole band on one sheet", or "Printable practice sheets, one per instrument" for one shorter sheet per instrument family) writes `<part>.pdf` next to each part, one per practice speed (none for the speed-up file). Look: **Notation** tab → **Printed sheets** (paper, show, note size, bars per line, fit at least 2 bars per line, simplify rests, hide extra voice, multi-bar rests, hide empty staves, join tiny rests).

- alphaTab lays the part out (page layout) and draws through `Core/Sheets/SheetCanvas` into SkiaSharp vector pictures; letters are drawn as outlines (each text's outline made once per sheet and reused, which packs small) and music symbols as Bravura text (from alphaTab; the PDF stores only the symbols used), so no whole font is embedded (about 100-300 KB for 24 bars) and the same part always gives the same bytes. Each symbol's glyph is looked up once per run (`SheetMusicText`) and text widths are kept (`SheetCanvas`), because Skia reads fonts one thread at a time and parallel songs used to wait there. The sheet uses the part as read back by the .gp output check, so making it needs no extra file read (alphaTab reads one file at a time). `PagePlanner` never cuts a line of music at a page end and spreads full pages evenly.
- `SheetCleaner` works on a copy made from the part's own .gp bytes: rest stretches are rewritten by `MeterGrid` (each rest starts on a multiple of its length; compound meters group by dotted beats; a bar of rests becomes one whole-bar rest); rests carrying a fermata, triplet or grace note are kept, and bars with grace notes are left as written. Rest-only extra voices are hidden; "Join tiny rests" lengthens a note over a following rest of up to 1/32 or 1/16 when that gives a normal value.
- `SheetVerifier` then proves the copy holds every note with the same track, staff, bar, voice, start, string, fret, pitch or drum sound and tie (only gap closing may lengthen a note, within its limit). A sheet that fails, or a PDF that fails `OutputValidator.CheckPdf` (start/end marks, page count), is left out with the warning "PDF sheet not made"; the part's .gp/.mid stay.
- Sheets show only the chord boxes the part plays, and only boxes whose fingering the file gives (an empty box with every string crossed out is left off; the chord name above the notes stays). Section names are drawn by the sheet itself in a small boxed band above the line where they start (alphaTab would print them on the chord-name line, on top of chord names).
- The sheet copy gives every group of grace notes a name of its own: alphaTab names them only by time and voice, and two tracks with grace notes at the same moment then stop its layout.
- `PagePlanner` shrinks a line that does not fit into the rest of the current page when that page is still more than half empty and the line keeps at least three quarters of its size, so page 1 never holds only the tuning list. Full-band parts with fast solos can need a whole line per bar (alphaTab spaces all staves by the busiest one); the preset "Printable practice sheets, one per instrument" gives compact sheets per instrument family. "Fit at least 2 bars per line" (off by default, only with automatic bars per line) draws such a part again on a wider layout at 0.85, 0.75 and then 0.65 of the chosen size and keeps the size with the fewest one-bar lines (the last line does not count; the larger size wins a tie). Each piece carries its size (`SheetPiece.Size`; `SheetDrawing.MusicSize` is the lines' size), which `SheetPdfWriter` multiplies with `SheetWriter.DrawingScale(sheet)`; the tuning list and chord boxes are taken from the normal-size drawing, because the smaller drawing's own ones are laid out wider than the page. The tidied copy is reused because alphaTab's drawing does not change it.

## Watch folder

**Watch folder** (next to Process) uses `Core/Watching/FolderWatcher`: a file counts as complete after 2 s without change, the same size and write time twice, and when it can be opened; files in the save folder and temporary download names are ignored. Each batch runs through the normal Process path with only those songs (rows merge into the table). While watching, a green notice (`App/InfoBar`, kind Success) names the folder and has a Stop button. Settings are locked while watching; watching is off at every start; exact copies are never moved to the Recycle Bin while watching.

## Listen to a part

The **Play** button above the Parts list (and the Space key on the selected row) plays the selected part with Windows' built-in General MIDI synthesizer (Microsoft GS Wavetable Synth), so it needs no package, no sound bank and no internet; the Demo plays too. `App/PartPlayer` wraps WPF's `MediaPlayer`, which opens the `.mid` file (tested on Windows 11 build 26300: it plays `.mid` files and reports the position). `Core/Playback/PartPlayback` decides what to play: the full-speed file of the row (practice-speed files and the speed-up file only when there is no full-speed file), `.mid` before `.gp`. The part is always played from a temporary copy in `%TEMP%\ScoreShaper-play\<id>\` (a `.mid` is copied; a part saved only as Guitar Pro is read back and turned into MIDI with the same `MidiWriter`), because the player keeps its file locked for about a second after it stops and a run must be able to overwrite the part meanwhile; that folder is deleted when the sound ends or is stopped and when the window closes (folders a killed program left behind are removed after a day). The conversion runs off the window's thread. Playback never writes into the save folder, works while a run is going, and a part that cannot be played (deleted file, damaged file, Windows cannot open it) shows a short sentence next to the button. The sound is a simple preview and differs from Guitar Pro's; DryWetMIDI's playback would need the full package with native files and alphaTab's own synthesizer a SoundFont and an audio output library, so neither is used.

**Notes strip.** Next to Play, one strip (`App/PartPreview`) shows every note of the selected part and a vertical line for the place in it; it is one frozen bitmap plus one moved line, never one element per note and never a picture per row (the list can hold over 200,000 rows). `Core/Midi/NotePreview` turns the part's `MidiSong` into seconds with `TempoClock` (the tempo changes of a speed-up file are counted, so the axis is time, not ticks) and fits the notes to the strip's pixel size in one pass: per pixel column the notes of each track are merged into vertical runs, pitch runs from the part's lowest to highest note (at least one octave), drums have their own band at the bottom. The picture is made on a worker thread from the same notes Play uses (`PartPlayback.TryReadSong`: the chosen `.mid` read in memory, or the `.gp` turned into MIDI in memory with `MidiWriter`; nothing is written anywhere), at once for a single click (while the selection changes faster than every 100 ms, e.g. a held arrow key, each change waits 100 ms and an earlier build is cancelled), and again only when the part, the strip's size, the screen scaling, the theme or high contrast changes (checked only for light and dark at start-up; a live Windows switch and the high-contrast themes were not tried). Colours are the Fluent theme brushes (`DynamicResource`): the note colour is the accent colour, turned around the colour wheel for each next track; high contrast uses one colour. The line moves from one `DispatcherTimer` (about 30 times a second) that runs only while a part plays and the window is not minimised; nothing runs while idle. Click or drag moves the line at once and the sound follows (while dragging at most 10 times a second, plus one final move on release); the Left and Right keys move one beat (the note value of the time signature's lower number: an eighth in 6/8, a half in 2/2). A move is made by stopping the player and opening the same temporary file again at the new place (`PartPlayer.Seek`), so Windows' MIDI player cannot leave a note hanging. UI Automation sees the strip as a slider named "Notes of the selected part" with the place in seconds as its range value.

## Help and user guide

The **Help** button (F1 = user guide) shows the quick start, version history, license, third-party notices and support details, built into the program from `release/`. The guide is written in `docs/manual/guide.md`; `pwsh release/make-manual.ps1` builds `release/ScoreShaper-Guide.html` (one self-contained page, also shipped in the zip; `make-release.ps1` runs it first).

## Practice speeds

**Output** tab (under **Show all settings**). **Speeds (%)** such as `70, 85, 100` writes one set of files per speed, named like `Song - 01 (70%).gp` (the full-speed file `Song - 01 (100%).gp`); every tempo mark is multiplied by the speed. **Speed-up file** also writes one file per part that plays the part once at each speed, slowest first (`Song - 01 (speed-up).gp`).

## Library: copies, same music, catalog, filters

**Library** tab (under **Show all settings**).

- **Exact copies** (files whose every byte is the same, checked by size, SHA-256 and then byte by byte): Keep, Skip (only one of them is processed), or Recycle Bin (Process asks first, e.g. "Move 2 identical copies to the Recycle Bin? Kept: Alpha.atex", then moves the others to the Windows Recycle Bin, where they can be restored; Preview only lists them). The file with the shortest name always stays, then the oldest, then the first by path. Drives without a Recycle Bin (USB, network) are left alone.
- **Skip same music**: a song whose notes, rhythm, techniques, tempos and time signatures equal an earlier song's (by path), even in another file type, writes nothing. Equal songs are confirmed by reading both files again and are decided before any file is written; the catalog always names them.
- **Write catalog**: `catalog.csv` and `catalog.html` (click a heading to sort) in the run's report folder, one row per song: title, artist, album, key and key fit, tunings, tempo, length (as text and in seconds), bars, tracks, notes per second, techniques, level, same music as, exact copy of (also with Exact copies = Keep), status (a left-out song says why, e.g. "Skipped - tuning filter"). The HTML page has a search box and sort arrows. Output **Save as: Catalog only** writes just the catalog.
- **Filters**: only songs with one of the given tunings ("Standard, Drop D"; "Half step down" = "Eb standard"), keys ("C/Am, G/Em"; "C-Am" works too; unclear keys never match), main tempo (the tempo held longest) and level in range are processed; the others are Skipped with the reason. Empty or 0 = any, for tempo and level. A tuning no song has is named in a notice together with the tunings your songs do have.
- **Level** (1 easy to 10 hard) is a fixed formula, so the same file always gets the same level: notes per second ÷ 2 + kinds of playing techniques ÷ 2, rounded. Notes per second: for each pitched track, the notes started per second in each bar (a chord counts once, tied notes do not count); the speed that only the fastest 10% of bars go above; the busiest track counts. Techniques: bends, slides, hammer-ons, tapping, harmonics, palm mute, vibrato, whammy bar, tremolo picking, trills, slap and pop.

File name codes for these: `{artist}`, `{album}`, `{key}` (like `C-Am`, after any move), `{tuning}`, `{bpm}`, `{level}`.

## Other input files

MusicXML (`.musicxml`, `.mxl`, and plain `.xml` when ticked), Capella (`.capx`) and alphaTex (`.atex`, `.alphatex`) files are read by alphaTab and go through every preset like Guitar Pro files.

## MIDI input

MIDI files (`.mid`, `.midi`, and `.rmi`, a MIDI file in a RIFF wrapper) are read like Guitar Pro files (tick "MIDI (.mid, .midi)" under File types on the Start tab; it is on by default) and go through every preset. They are converted with DryWetMIDI:

- Each MIDI track and instrument becomes a track; channel 10 becomes drums. Channels of one track that set the same instrument are joined (some writers put bent notes on a second channel); channels that never set an instrument stay separate tracks. Track names, instruments, time signatures and tempo changes are kept; a tempo change inside a bar stays at its place in the bar.
- Timing is rounded beat by beat: to 32nd notes, or to 16th-note triplets when a beat's notes clearly fit triplets better (this also covers swing). On MIDI copies of 146 songs 98.3% of notes start at exactly the right time (a straight 32nd grid alone could reach at most 92.9%). Beats that mix triplets with straight notes, quintuplets and 32nd-note triplets are rounded to the nearest point.
- MIDI has no tablature, so the app chooses strings and frets: standard guitar tuning (7 or 8 strings when the music goes lower, and all strings tuned down when it goes lower still), 4-string bass (5 strings, then tuned down, when needed), frets kept close to the previous chord. Tested on MIDI copies of 146 songs: 98.8% of the notes came back with the right pitch, and 212 of about 1 million notes were left out (too high, or more notes than strings). Other instruments (keys, strings, synths…) are written as plain notes without tab.
- Overlapping notes use up to 4 voices; beyond that notes are shortened or joined into chords. Notes that fit no string and drum sounds outside General MIDI 35–81 are left out. Every change is listed as a warning in the report.
- Playing techniques (bends, slides, palm mutes) are not in MIDI files, so they cannot be recovered.

## Output

- `<output>/<same subfolders as input>/<song>/<song> - 01 - <section>.gp` (and `.mid`).
- `<output>/_reports/<date_time>/report.csv`: one row per part (the columns have the words of the results table: Song, New files, Status, Bars, Section, Cut at, Repeats, Left-out repeats, Same as, Tracks, Key, Level, Pitch changes, Warnings, Reason, Time taken, Details: the file library's own error text for a song that could not be read, kept for support). New files are paths inside the save folder, the status is the word of the window ("Done", "Skipped"), and bars read "bars 1-4" so a spreadsheet does not turn them into a date.
- `<output>/_reports/<date_time>/catalog.csv` and `catalog.html`: one row per song (see Library).
- `<output>/_reports/<date_time>/log.txt`: timestamps, errors, and the time-estimate checks at 25/50/75%.

**Delete…** (app button) moves the `.gp`, `.mid` and `.pdf` files, unfinished temporary files and the files of the `_reports` folder in the save folder to the Recycle Bin (it deletes them for good only on a drive without a Recycle Bin, and the question says so first), then removes folders left empty. A file that cannot be moved stays and is named. The move runs in the background (Windows needs about 0.04 s per file): the card counts the files and Stop run stops before the next one. It asks first, keeps every other file, and refuses when the input folder is the save folder or inside it, or when the save folder is a whole drive.

Every written file is checked first (bar, track and note counts; the `.gp` is reopened with alphaTab; the `.mid` is reopened with DryWetMIDI's strict reader, like other music programs would). A file that fails the check is deleted and the part is reported as Failed with the reason.

MIDI outputs are standard files: notes that ring past a part's end keep their "note stops" inside the track, and Guitar Pro 3-5 "no instrument change" marks are left out instead of being written as an invalid instrument.

## Splitting rules in short

- Parts start at the tempo, instrument, volume and pan in effect at their first bar, and held notes never reach outside a part.
- When no section, repeat or 4-bar boundary fits, a long part is cut into even pieces that keep the minimum length. Moving a cut to a nearby section never makes a part longer than the maximum, and a cut never goes through a repeat block that fits in one part.
- A pickup bar does not count in "Every N bars" or the 4-bar grid, so parts start on the first full bar of a phrase.
- **Trim empty bars** removes only silent bars before the first note and after the last one; silent bars in the middle stay, so backing tracks and per-track files keep the song's timing. "By empty bars" cuts at long silent runs; bars where an output track still plays are kept.
- A bar marked "repeat the previous bar" (or the previous two) counts as the bars it repeats when the song is analysed (empty bars, same music, patterns). In a part it stays a mark only when those bars come right before it; otherwise `SimileWriter` writes the repeated notes into it, so the part never plays an empty bar. A slur (Guitar Pro "legato") from the part's last note is removed, like a tie out of the part.
- A repeat end without a start sign repeats from the song start (the first one) or from just after the previous repeat, everywhere in the app (parts, "By repeats", "Write out repeats" and the checks).

## Known limits

- Guitar Pro output is Guitar Pro 7 format (opens in Guitar Pro 7 and 8). Guitar Pro 8-only details that alphaTab cannot read are lost.
- MIDI comes from alphaTab, not Guitar Pro's own exporter, so playback can differ slightly.
- D.C./D.S./Coda jumps are not written out (a warning is shown).
- "Write out repeats" reads endings the way written music does: "1.", "2.", "3." play in turn, whatever count the repeat signs carry. alphaTab's own playback (and so MIDI of songs with repeats not written out) can differ on unusual ending layouts.
- Section finding from the music is a rule-based estimate; section markers always win.
- Some files cannot be read by alphaTab 1.8.4 (for example damaged files or some Guitar Pro 7/8 archives); they are reported as Failed with a plain reason and what to do (the library's own error text is kept in the "details" column of report.csv). The app first retries Guitar Pro 7/8 archives after unpacking them itself.
- Preview plans every part and file name but does not build the scores, so problems that only appear while building (for example a failed "After split" track merge) show up during Process.
- "File per track" and "File per family" plan each track or family on its own (its own sections, repeats and leaving out repeats).
- alphaTab can get stuck writing rare content (seen once: MIDI for a merged song). Each Guitar Pro or MIDI write has a 60-second limit; after that the part fails with a clear reason. The stuck work keeps one processor core busy until the app or command ends.
- A few old files hold notes that alphaTab's Guitar Pro writer cannot save (pitch outside 0-127); those parts fail with that reason.
- The app draws its window in software mode, because graphics-card drawing left blank areas on the test machine.
- Song names longer than 60 characters are shortened in save folder and file names, and file names are shortened further when a full path would pass 250 characters (Windows' usual limit is 260).
- alphaTab restarts its internal numbering at every song load, so songs are loaded one at a time; building, writing and checking still run on several songs at once. "Use all processor cores" uses every core but one, and no more songs than half the PC's memory allows (about 700 MB each, since alphaTab needed about 650 MB to load the largest test song). The biggest files start first.
- Speed (measured on 10,000 files, 4 cores): about 0.8 s per song; Guitar Pro saving is about 57% of the time and the full output check (reopening every file) about 30%. Because songs load one at a time, more than about 4 cores add little speed.
- Memory: loading one very large song briefly needs about 650 MB. "Write out repeats" can reach about 1.8 GB for a run, because each repeated bar needs another full copy of the song (alphaTab cannot copy bars).
- Settings and preset files record their format version. Values that cannot be read (a damaged file, or a choice added by a newer version) keep their defaults and everything else is kept; the old file is kept next to it as a dated `.damaged-…json` or `.from-newer-version-…json` copy. A file without a needed section falls back to defaults.
- Unexpected problems are saved with full details in `%LocalAppData%\ScoreShaper\logs` (`problem-<time>.txt`, newest 20 kept); the window, the run log and the command line tool say where.
- Song files over 200 MB are refused as "too big to be a song". Process (not Preview) does not start when the save drive has less than 100 MB free.
- When a save gets stuck (see above), the run ends with a message asking to close and reopen the app to free the processor.
- The window uses WPF's built-in Windows 11 (Fluent) style and follows the Windows light or dark setting.
- Sizes (spacing, corners, type ramp, row height) and the icon font are tokens at the top of `App/App.xaml`. Every notice is one `App/InfoBar` (kinds Info, Success, Warning, Error; an optional button in its Action slot); high contrast uses system colours with an outline.
- One test file, "Joe Satriani - Mind Storm.gp4", was damaged (alphaTab could not read it) and was removed from the test folder on 2026-10-08; the test folder now has 1,162 songs.
- PDF sheets (preset "Printable practice sheets" on all 1,162 test songs, 2026-10-08): every song worked and every written part got its sheet (29,335 PDFs, about 300 KB each), none failed the note-by-note check; the run took 23 min (1.2 s per song). On a 25-song sample with the same settings, sheets make a run about 1.5 times as long as without them (34 s against 22 s; 41 s before the font and file-read changes); most of the extra time is alphaTab's page layout and writing the PDF. "Printable practice sheets per instrument" on the same songs: every song worked, all 85,340 parts got their sheet (45 min).
- A tempo mark of 0 BPM (seen in "Angra - Temple Of Hate") is ignored with a warning; at tempo 0 alphaTab wrote a 343 MB MIDI file (now 72 KB).
- Every N beats: a few files tie notes across several empty bars; after cutting, alphaTab no longer finds the start of such a tie, so the later note is played again instead of held (seen in 4 of 146 songs; timing is unchanged).
- Volume and pan changes inside a song (for example a fade-out) are kept in MIDI outputs but not in Guitar Pro outputs, because alphaTab's Guitar Pro writer saves only instrument and tempo changes. The track's starting volume and pan are kept in both.
- Files whose XML nests more than 1,000 levels deep, MIDI files longer than 10,000 bars and MIDI files with a 0-tick beat are refused as damaged (such files ended the whole run or filled the memory).
- Folder shortcuts (junctions and links) are followed, but each real folder is read only once.
- Bends: Guitar Pro 7 files store a bend as a start, one middle height and an end, and alphaTab reads a pre-bend back with only its start and end. Longer or other bend curves from older files are therefore reduced when a song is loaded (to start, peak and end; a pre-bend that goes past its start or end in between to start and end), so every .gp and .mid output has the same bends. Before, alphaTab's writer left bends with more than 4 points out completely.
- Drums: alphaTab's Guitar Pro 7 writer saved drum notes from Guitar Pro 3-6, MIDI and alphaTex files as the wrong drum sounds (a kick became a bongo). Every loaded song now gets alphaTab's standard drum list, and each drum note points at its own sound in it; drum notes that old files saved like guitar notes become real drum notes.
- Transpose and Move to key need every note to fit on the same instrument. On the 1,163 test songs (mostly metal in low tunings with solos up to the top frets), "Move every song to C/Am" moved 433 songs, left 6 with an unclear key waiting for a pick, and failed 724 whose notes cannot move that far without leaving the lowest string or passing fret 24 (each failure names the note and bar). With **Retune: Same frets** the strings move with the song: down 2 semitones then worked for 1,144 of the 1,163 songs; the rest hold notes that are already outside their strings in the original file (or cannot be read). In every run on all 1,163 songs, no written song had a single note different from the plan.

## License

ScoreShaper is commercial software: copyright (c) 2026 s070s, all rights reserved (see [LICENSE](LICENSE)). Buyers use the program under the end-user license agreement in [release/EULA.txt](release/EULA.txt).

The libraries it uses keep their own licenses: [alphaTab](https://github.com/CoderLine/alphaTab) (MPL-2.0, with the Bravura font under the SIL Open Font License), [DryWetMIDI](https://github.com/melanchall/drywetmidi) (MIT), [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (MIT) and the .NET runtime and WPF (MIT). Their notices are in [release/THIRD-PARTY-NOTICES.txt](release/THIRD-PARTY-NOTICES.txt), which ships inside every release zip.

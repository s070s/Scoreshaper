# SS-AUD-13 - Consumer audit: input formats and damaged files

Written 2026-11-20. Audit only: no code, text, store page or setting file was changed in the app or the repo (the settings folder was copied first and restored at the end, see section 7). Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say so ("needs real users"). Findings already written in SS-AUD-01 are quoted by their ID.

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 2 |
| Medium | 7 |
| Low | 4 |
| Info | 6 |
| **Total** | **19** |

The three that would lose a sale first:
1. **SS-AUD-13-01 (High)** - a MIDI file that is cut short (a half-finished download, a full disk) is read "tolerantly" and saved as **Done** with no warning: in my test a MIDI file cut at 60 % lost half of the bass notes and the whole piano track and the run reported success. (By the letter of BR-001 a silently incomplete song is a wrong result, which is Critical; I rate High because the cause is a damaged input, and ask the owner to decide.)
2. **SS-AUD-13-02 (High)** - on two of two fresh starts the program ended at once when the **Log** tab was selected before the first run and Preview was pressed (a UI Automation tool was attached); 20 "Something went wrong" problem files were written in two seconds. Needs a hand test by the owner to rule out the test tool as the trigger.
3. **SS-AUD-13-03 (Medium, but every buyer with one bad file meets it)** - 39 of the 46 failures in my damaged-file set are explained with a sentence from the file-reading library ("No compatible importer found for file", "Unexpected end of data within reader", "Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')"), none says what to do, and several give a wrong reason (three MIDI cases and the password-protected file).

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | **CLI** (`src/GuitarProWizard.Cli`, Release, built in the worktree at main `1b7a9ee`, alphaTab 1.8.4, DryWetMIDI 8.0.3) for all bulk format and damaged-file runs. **Windows app**: the 1.2.1 Demo zip from `release\out` (SHA-256 `7AEE9EC6...7FD0`, matches `.sha256.txt`) for everything about what the window shows; the Full zip (`E84E0E5D...E2E6`) only for the Help check in SS-AUD-11. Line numbers are from the worktree. |
| Songs: valid | The main set (21 files, 20 of them scanned by default) run through four presets: 3 alphaTex songs (`.atex`), 3 Guitar Pro 7 songs and 3 MIDI songs written by the app from them, 1 hand-written Guitar Pro 3 file (`.gp3`, built byte by byte by my script), 1 MusicXML `.musicxml` with the `<!DOCTYPE ...>` line MuseScore writes, 1 `.xml`, 1 compressed `.mxl`, and 8 MIDI shapes (type 0 one channel, type 1 with conductor + guitar + bass + piano chords, drums only, piano C1-C7 with two hands, human timing at 960 ticks per quarter, odd meters 6/8 and 7/8, format 2, one with no notes). Added for the MIDI-to-tab tests: a type 0 whole band in one track (6 channels), a type 0 with all 16 channels, and 3 MIDI files with guitar and bass notes outside the instrument's range. Everything is generated; no real music and nothing from `input/`. |
| Songs: damaged | 62 files in one folder (section 3.2), made by my scripts in my temp folder: zero bytes in 12 extensions, truncated, random bytes, text, a web page named `.gp5`, wrong extensions (10 combinations), password-protected zip named `.gp`, SMPTE MIDI, RIFF-wrapped MIDI, UTF-16 and BOM MusicXML, 5,000-level nested XML, an XML entity bomb, an external entity, a `.gpx` that claims 2 GB. Plus a folder with 22 unusual files (non-ASCII names, a 461-character path, read-only, hidden, `~$` temp file, other file types, a file locked by another program, a 201 MB file), a folder with 8 exact copies, and a folder with 1,000 generated songs. No repo file was damaged. |
| Not available | Real Guitar Pro 4, 5, 6 (`.gpx`) and 8 files and Capella (`.capx`) files: the repo has no fixtures (its tests build songs in code), `input/` is not allowed, and the app cannot write those formats. Only error behaviour was tested for them (section 3.2). See section 6. |
| Presets run on every valid song | "Practice loops: 4 bars, each once", "Retune to Drop D", "Move every song to C/Am", "Printable practice sheets", and "Whole song -> Guitar Pro" for MIDI to tab; the default "Split + match + remove duplicates" on the damaged folder. |
| Display | 1 screen, 1920x1200, 100 % scale (96 dpi), Windows 11 build 26300, light theme, no high contrast (flags 126 = off), English (US). I did **not** change any Windows setting. App window 1280x860. |
| Timing | The PC was shared with two other audit agents (CPU heavy jobs ran at the same time), so times are pessimistic. |
| Screenshots | `docs/audits/SS-AUD-13/` (6 small PNGs). |

## 2. Findings

### High

**SS-AUD-13-01 - High - A truncated MIDI file is saved as "Done" with no warning; half of its notes are missing**
- Place: `src/GuitarProWizard.Core/Midi/MidiFileReader.cs:20-27` (`NotEnoughBytesPolicy.Ignore`, `InvalidChunkSizePolicy.Ignore`, `MissedEndOfTrackPolicy.Ignore`), `Batch/SongProcessor.cs:329-343` (`ReadSong` adds no warning for MIDI).
- What the buyer sees (measured): my 3,054-byte type 1 MIDI (guitar 128 notes, bass 128, piano chords 80) cut after 60 % of its bytes (1,832 bytes) was read as a song of 16 bars with `Guitars (track 2)` 128 notes, `Bass (track 3)` **67** notes and **no** piano track. The log says `Success: truncated-half.mid`, the table shows "Done", the Notes column is empty, `report.csv` has an empty "warnings" cell. The same cut applied to a Guitar Pro file, a MusicXML or a `.mxl` is refused ("Unexpected end of data within reader" / "No compatible importer found for file"), so a buyer will assume the program checks all formats the same way.
- Why it costs a sale: the product promise is that every note is checked; here a damaged file turns into a clean-looking, incomplete song and the buyer learns it when the riff is missing at the rehearsal. That is the one result that makes people ask for a refund.
- Fix: the reader's leniency is useful (many real MIDI files have a wrong chunk size), so keep it but tell the buyer: compare each `MTrk` length with the bytes left in the file (and the last track's missing "end of track") and add a warning "This MIDI file ends early (1,832 of about 3,000 bytes): the end of the song may be missing." to the song's warnings so that the Notes column and `report.csv` show it; show songs with warnings as an amber "Done, check" chip. Optionally fail the song when more than half of the declared bytes are missing.
- Owner decision: whether a silently incomplete song is a Critical (the scale says so) and whether such a file should fail.

**SS-AUD-13-02 - High - The program terminated when a short run finished while the Log tab was open**
- Place: `src/GuitarProWizard.App/MainWindow.xaml.cs:23, 59-67` (`OnLogLinesChanged` calls `LogList.ScrollIntoView` inside the `CollectionChanged` event), `ViewModels/MainViewModel.Run.cs:208, 224, 243, 298-301` (log lines added), `MainWindow.xaml:805` (`LogList`).
- What happened (measured, Demo 1.2.1, with a UI Automation client attached to the window): on a fresh start I selected the **Log** tab (empty list) and pressed Preview on a folder that finishes at once (4 log lines in a few milliseconds): the process ended. It did so on both fresh starts I tried (PID 14432 at 06:37:33 and PID 13380 at 06:38:43). Each time the app wrote problem files `problem-2026-11-20_06-3x-xx.txt` at about 30 per second, 20 within two seconds (the folder keeps the newest 20), each with "System.InvalidOperationException: An ItemsControl is inconsistent with its items source ... ListBox Items.Count:4 with name 'LogList' ... Accumulated count 2 is different from actual count 4" (`Where: window`, the window's unhandled-exception handler). In the first window of the day the Log tab had been opened after a run had filled the list, and the same tab survived five more runs (a 1,000-song Preview, a 62-song Process, empty-folder Previews); a further burst of problem files appeared when that window was closed (06:36:39).
- Not confirmed: whether the crash needs the automation client (it reads the list's items through UI Automation while the list changes; a screen reader does the same) or happens by hand too. The code path is the classic one: `ScrollIntoView` is called from inside the collection's own change event, before the list has finished updating; it fits the pattern that a list that is on screen and still empty breaks at its first lines.
- Why it costs a sale: the Log tab is the first place a buyer looks after a Failed row ("where does it say why?"); a crash there ends the session, and the buyer's songs in that run are not reported.
- Fix: do the scrolling after the list has updated: `Dispatcher.BeginInvoke(() => LogList.ScrollIntoView(...), DispatcherPriority.Background)` (or a small behavior that scrolls on `LayoutUpdated`); add a test that adds log lines while the tab is open. Owner: please try by hand: open the Log tab, press Preview twice on a folder with 1-3 songs.
- The 20 problem files are in `%LocalAppData%\ScoreShaper\logs` (created 06:35 to 06:38 today; they may include the other audit agents' windows; I left them, the folder is a restricted path of the task).

### Medium

**SS-AUD-13-03 - Medium - Most failure messages are the library's sentences; none says what to do; four give a wrong reason**
- Place: `Batch/SongProcessor.cs:166` (`$"Could not read this file: {error.Message}"`), `:78` (`Unexpected problem: ...`), `Midi/MidiFileReader.cs:37, 42`, `Midi/MidiToAlphaTex.cs:27`, `Loading/NestingGuard.cs:82, 104, 136`, `Loading/ScoreReader.cs:93`.
- Measured (CLI, default preset, 62 damaged files, 46 failed): `Could not read this file: Unexpected end of data within reader` 19 times (empty files, text files, truncated Guitar Pro / MusicXML / Capella), `No compatible importer found for file` 16 (random bytes, a web page named `.gp5`, flipped first byte, corrupted middle, RIFF-wrapped MIDI, truncated MusicXML, bad alphaTex), `Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')` 3 (the password-protected zip, the XML entity bomb, the external entity), `The value of argument 'format' (112) is invalid for Enum type 'SmpteFormat'. (Parameter 'format')` 1 (random bytes after `MThd`). Clear ones: nesting too deep (1), "unpacks to more data than a song can hold; it is probably damaged" (2), SMPTE (1), "This MIDI file has no notes." (the valid-but-empty case), the 201 MB limit, the locked file ("The process cannot access the file '...' because it is being used by another process."). Wrong reasons: a MIDI cut after 10 bytes says "counts time in video frames (SMPTE)"; a MIDI with a track length larger than the file says "This MIDI file has no notes."; a MIDI with 40 corrupted bytes says "longer than 10,000 bars (a note probably lasts far too long)"; the password-protected zip and the entity files say "Index was out of range".
- Why: this is the message every buyer reads for the one or two odd files in a library (the guide says "a few damaged or unusual files cannot be read; the results give the reason for each"). A raw .NET sentence reads as a bug in ScoreShaper, not as a damaged file.
- Fix: one function that turns what was found into one of about eight fixed sentences, written for a musician, each with the next step: (1) empty file: "This file is empty (0 bytes). Download or export it again."; (2) not a song file (starts with `<html`, text, a zip with no score inside): "This is not a Guitar Pro, MIDI or MusicXML file (it looks like a web page / plain text)."; (3) cut short: "This file ends too early; it was probably not downloaded completely. Download or export it again."; (4) damaged: "The file is damaged and cannot be read. If you can open it in Guitar Pro, save it again as .gp."; (5) password-protected: "This file is protected with a password. Remove the password and try again." (a zip with the encryption flag); (6) unsupported kind (SMPTE MIDI, `.rmi`): "This kind of MIDI file is not supported; export it again as a standard MIDI file."; (7) in use: keep the current text but start with the file name and "close the program that has it open, then press Process again"; (8) too big: "..." with a capital T. Keep the raw sentence in `report.csv` column "details" and in `_reports\<time>\log.txt` for support. Before / after: Notes cell `Could not read this file: Unexpected end of data within reader` -> `This file is empty (0 bytes). Download or export it again.`
- Needs real users: whether buyers act on the new sentences.

**SS-AUD-13-04 - Medium - The reason is cut off in the table, and the Log tab lines are cut at the window edge**
- Place: `MainWindow.xaml:748` (`Notes` column, `MaxWidth="420"`, no wrap), `:751` (tooltip with the full text), `:745` (`Song` column `MaxWidth="260"`), `:805` (the log list).
- Seen (`01-demo-damaged-folder.png`, `02-show-only-failed.png`, `03-log-tab.png`): in the failed rows the Notes cell reads `Could not read this file: No compatible importer fo` and the rest is hidden; the full text is in a tooltip nobody knows about, or behind the horizontal scroll bar. In the Log tab the line `Failed: random-bytes-start-BCFZ.gpx - Could not read this file: The file unpacks to mo...` also runs out of the box. A failed row has an empty Part cell. The buyer sees "Failed" in red and cannot read why without extra steps.
- Fix: let the Notes cell wrap (`TextWrapping="Wrap"`, `MaxWidth` removed, row height auto) for Failed rows, or show the reason in a detail strip under the table when a row is selected; wrap the log lines (`TextWrapping="Wrap"` in the item template); put "(song)" in the Part cell of a failed row.

**SS-AUD-13-05 - Medium - Demo: unreadable and empty files use up the 10-song limit, and "Skipped" counts files that were never opened**
- Place: `Batch/BatchProcessor.cs:143-170` (`LeaveOutSongsBeyondLimit`: the first 10 files by name are processed, whatever they are), `:277` (the yellow text).
- Measured (Demo 1.2.1, 62 damaged files, `01-demo-damaged-folder.png`): "Done 1 / Failed 8 / Skipped 53" and "Demo version: 10 of 62 songs were processed (at most 10 per run)". The ten files taken (by name) were 8 damaged, 1 empty-of-notes and 1 good one; the other 52 files (38 that would have failed and 14 that would have worked) were marked "Skipped: Demo version: only 10 songs are saved per run." without having been looked at. A buyer who tries the Demo on a folder that contains a few `.gp5` files cut in half at the top of the alphabet sees almost nothing work. (Same family as SS-AUD-01-05 / -06; Preview in the Demo reads every file and shows the failures: dry run of the same folder says "Planned 15, Failed 46, Skipped 1".)
- Fix: take the first 10 files that can be read (count successes, not attempts), or at least do not count Failed songs against the limit; show the yellow note as "1 song saved; 8 could not be read; 53 not tried because of the Demo limit".

**SS-AUD-13-06 - Medium - MIDI notes outside the instrument's range are left out, the song still says "Done"**
- Place: `Midi/MidiToAlphaTex.cs:58` (`...notes could not be written (outside 6 strings and 24 frets) and were left out.`), `Batch/SongProcessor.cs` (a warning does not change the status).
- Measured: a guitar MIDI track with 20 notes up to MIDI pitch 100 saved 8 of them (`Guitars (track 1): 12 notes could not be written (outside 6 strings and 24 frets) and were left out.`); a bass track with 26 notes between 20 and 70 saved 20 and said so; notes below E2 are handled by adding strings (an 8-string tuning `F#1 B1 E2 A2 D3 G3 B3 E4`, no warning), which a 6-string player cannot play. The warning is in the Notes column; the chip and the status are the normal green "Done".
- Why: HANDOFF's rule is that an unplayable note fails the song and nothing is written; the rule is written for pitch changes, MIDI to tab is a different code path with a softer outcome. A buyer who converts a piano or vocal MIDI that is mis-labelled as guitar gets a song with 60 % of the notes missing and "Done".
- Fix (owner decision): either treat "more than X % of the notes left out" as Failed, or show every song with warnings as an amber "Done, check" chip with the count in the table's Notes cell (not only in the cell's tooltip); say in the warning which bars are affected.

**SS-AUD-13-07 - Medium - Files that are not read are never mentioned (`.xml` is off by default, hidden files, `~$` files, other extensions)**
- Place: `Loading/SourceScanner.cs:56-69` (extension, `~$` prefix, Hidden/System attribute), `Settings/WizardSettings.cs:77, 80` (`.xml` only in `All`), `Batch/BatchProcessor.cs:335` (the only hint: when **no** song was found).
- Measured: in my folder of 22 unusual files the log says `Found 13 song files.` and nothing about the rest: `hidden-song.gp` (hidden), `~$office-lock.gp`, `song.gp.bak`, `song.gp.txt`, `no-extension-song`, `songs-in-a-zip.zip`, `notes.txt`, `cover.jpg`, `manual.pdf` (9 files; the 201 MB file is read and fails). A folder of MuseScore 2 / Finale exports (`.xml`, the usual name of uncompressed MusicXML) reads as "No song files were found" or, with a few `.mxl` beside them, as a short list, with no hint that the `.xml` files exist and are switched off (the tick box tooltip says so, `MainWindow.xaml:92`, but only for a buyer who opens File types).
- Fix: count the files that were skipped and say it once in the log and the yellow notice: "Found 13 song files. Not read: 2 `.xml` files (tick `.xml` under File types to read them), 1 hidden file, 1 Office temp file, 5 files of other types." Add the supported extensions to the "No song files were found" text.
- Needs real users: how many have `.xml` MusicXML.

**SS-AUD-13-08 - Medium - Every `.gp` file the app writes has wrong checksums in its zip container**
- Place: written by `Loading/ScoreReader.cs:194-195` (`new Gp7Exporter().Export(...)`, alphaTab 1.8.4) through `Export/ScoreWriters.cs`; seen first while reading the app's own output back for the MIDI tests.
- Measured: `unzip -t` on a `.gp` written by the CLI reports `bad CRC` for `Content/BinaryStylesheet`, `Content/PartConfiguration`, `Content/LayoutConfiguration` and `Content/score.gpif`, and my own checker (inflate each entry and compare its CRC-32 with the stored one) shows all six entries (`VERSION` and the `Content/` folder entry too) with a stored value that is not the real one; sizes are right and alphaTab, the app's re-check and .NET read the files without complaint (they do not verify the checksum). Only the app's own output was checked (3 songs, same result).
- Why: alphaTab-written files are in wide use, but I could not test Guitar Pro here; tools that do verify the checksum (7-Zip, `unzip`, some sync and backup programs, a Windows Explorer "Extract all" of a renamed copy) show "CRC failed" on the file the buyer is paid to produce, which reads as "damaged file".
- Fix: needs Guitar Pro 8 to confirm. If it complains, write the zip with `System.IO.Compression` (the app already repacks zips in `ScoreReader.RepackUncompressed`, lines 110-126) after alphaTab has produced the entries; the note-by-note check stays valid because it reads the entries back.
- Owner: open one result `.gp` in Guitar Pro 8 and in 7-Zip ("Test archive").

**SS-AUD-13-09 - Medium - MIDI tracks come out with identical, uninformative names**
- Place: `Midi/MidiFileReader.cs` (`AddParts`, names), `Midi/MidiToAlphaTex.cs`.
- Measured: a type 0 file with 6 channels gave `Guitars (track 1)`, `Bass (track 1)`, `Drums (track 1)`, `Keys (track 1)`, `Guitars (track 1)` (the last is a different program on channel 5); a file with 16 channels gave `Keys (track 1)` four times, `Winds (track 1)` three times, `Synth (track 1)` three times, `Strings (track 1)` twice, `Guitars`, `Bass`, `Drums` and `Other` once, all "(track 1)". In a type 1 file the number is the MIDI track. The family word is useful, the number is the MIDI track number, which for type 0 is always 1 and means nothing to a musician.
- Why: with several tracks of the same name the Tracks tab ("Keep tracks", "Track changes") cannot name the one the buyer wants except by `#number`, and the Guitar Pro file shows the same name five times.
- Fix: use the MIDI track name when the file has one, else the General MIDI instrument name ("Acoustic Guitar (nylon)", "Electric Bass (finger)", "Drums") and the channel ("channel 5") instead of "(track n)"; keep the family word in the settings logic.

### Low

**SS-AUD-13-10 - Low - An impossible note in a readable file is written without a word**
- Place: `Loading/ScoreReader.cs` (no range check on load), `Validation/OutputValidator.cs`.
- Measured: an alphaTex file with fret 99 on a 6-string guitar ran through the default preset as "Done" and wrote `frets 0-99` into the `.gp` (the `.mid` was not inspected). Rare (alphaTex is a niche input; Guitar Pro itself refuses frets above 24) but it breaks the promise that every written note is checked.
- Fix: warn (or fail) when a note's fret is above the track's fret count or its pitch is outside 0-127.

**SS-AUD-13-11 - Low - Wording and form of the messages**
- Place: `Loading/ScoreReader.cs:93` ("the file is 201 MB, too big to be a song (the limit is 200 MB)." starts with a small letter after the colon and ends in a full stop), `SongProcessor.cs:166` (the same prefix "Could not read this file:" on every line, though the table row already says which file), the CLI line `Failed: zero-bytes.gpx - Could not read this file: ...` repeats the word.
- Fix: capital letters and full stops everywhere (one style), drop the prefix and let the table's Status carry it.

**SS-AUD-13-12 - Low - The "File types" boxes mix extensions and names, and only a tooltip says which Guitar Pro version**
- Place: `MainWindow.xaml:82-94` (labels `.gp .gpx .gp5 .gp4 .gp3 | MIDI (.mid) | MusicXML | .xml | Capella | alphaTex`), screenshot `06-file-types-open.png`.
- Seen: ten boxes in three columns; the first row says ".gp .gpx .gp5" with no word "Guitar Pro" (the tooltip says "Guitar Pro 7 and 8", "Guitar Pro 6", ...), "MIDI (.mid)" also reads `.midi`, "MusicXML" also reads `.mxl` and `.musicxml`, "Capella" is `.capx` only. A buyer with "Guitar Pro 5" files does not look for ".gp5".
- Fix: labels "Guitar Pro 7-8 (.gp)", "Guitar Pro 6 (.gpx)", "Guitar Pro 5 (.gp5)", "Guitar Pro 4 (.gp4)", "Guitar Pro 3 (.gp3)", "MIDI (.mid, .midi)", "MusicXML (.musicxml, .mxl)", "MusicXML as .xml", "Capella (.capx)", "alphaTex (.atex)", in one list in a single column, and a one-line note under it: "Other formats (.cap, .ptb, .tg, .mscz) cannot be read: export them as MusicXML or MIDI."

**SS-AUD-13-13 - Low - Common near-miss formats get no answer**
- Place: `Settings/WizardSettings.cs:66-77`.
- Measured: `.cap` (old Capella), `.rmi` (RIFF MIDI: renamed to `.mid` it fails with "No compatible importer found for file"), `.ptb` (Power Tab), `.tg` (TuxGuitar), `.mscz` (MuseScore) are not listed anywhere; a folder of them shows "No song files were found. Check the songs folder and, under File types, which kinds of files to read." and nothing says which kinds exist.
- Fix: as in -12, name the supported kinds in that message and in the guide ("Which song files can I use?", see SS-AUD-11-03); support RIFF-wrapped MIDI (skip the 20-byte header when the bytes start with `RIFF....RMIDdata`).

### Info

**SS-AUD-13-14 - Info - Wrong file names are no problem: files are read by what they contain**
- All 10 wrongly named files were read correctly: Guitar Pro 7 named `.gp5`, `.mid` and `.musicxml`; MIDI named `.gp` and `.gp3`; Guitar Pro 3 named `.gp` and `.mid`; MusicXML named `.gp` and `.mid`; `.mxl` named `.gp`. Only the extension decides whether a file is looked at (`SourceScanner.cs:61`), the content decides how (`SongProcessor.cs:350`, `FileSignatures.cs`). UTF-16 and UTF-8-with-BOM MusicXML were read; a Guitar Pro 7 file with 500 extra bytes appended was read. (Positive; owner may want to say so in the guide.)

**SS-AUD-13-15 - Info - Nothing the buyer owns was changed or deleted, in any test**
- I hashed every input file (SHA-256) before and after the runs on the 22-file unusual folder and the 8-file copies folder: identical (the only difference: the locked file could not be read by the checker while locked, expected). Failed songs wrote no folder and no leftover temporary file in the output (`fd -e tmp` finds none); successful songs wrote the `.gp`/`.mid` pair. With "Exact copies: Recycle Bin" and 4 pairs of identical files (1 good, 1 empty, 1 random bytes, 1 truncated), the first of each pair was kept and read, the copies were moved to the Recycle Bin with the reason `Exact copy of <name>; moved to the Recycle Bin.`; nothing was deleted for good. (The program moves copies of unreadable files too: harmless, recoverable, and the message is clear. I left those 4 small files in the Recycle Bin: they are my test files.)

**SS-AUD-13-16 - Info - Odd files and names that work**
- Read, processed and written correctly: non-Latin names with Polish letters, Japanese and an emoji; accents and double spaces; upper-case and mixed-case extensions (`.MID`, `.GP`, `.Midi`); a 461-character path 14 folders deep; nested folders (`nested\a\b\c`); a read-only file; an empty folder; a locked file fails with "The process cannot access the file '...' because it is being used by another process." and the run carries on (11 of 13 ok, 2 failed: the locked one and the 201 MB one); a 201 MB file fails with "the file is 201 MB, too big to be a song (the limit is 200 MB)" (no memory used, immediate); deeply nested XML (5,000 levels), an XML entity bomb and an external entity (`file:///C:/Windows/win.ini`) were refused or empty within 2 seconds and nothing was read from outside (the messages are wrong, see -03). Output folders for the same name with two extensions are `name (gp)` and `name (mid)`.

**SS-AUD-13-17 - Info - 1,000 files at once**
- 1,000 generated songs (80 bars, guitar + bass, about 4 KB each): CLI Preview (`--dry-run`) 22 s; CLI Process 3 min 16 s (4,000 parts; 1,000 Success, 0 failed; 55 MB written; CPU shared with two other audits); windowed Demo Preview of the same folder: 19 s, "Ready 1000", the table filled and scrolled normally (`04-preview-1000-songs.png`). Memory was not measured. With the Demo, Process saves 10 (SS-AUD-01-05).

**SS-AUD-13-18 - Info - Preview already shows damaged files**
- A Preview (or `--dry-run`) of the damaged folder reads every file and lists the failures ("Planned 15, Failed 46, Skipped 1"), so a buyer can see the bad files before anything is written. This is a selling point to state on the Start tab hint under "4. Go". Also good: the empty-folder notice "No song files were found. Check the songs folder and, under File types, which kinds of files to read." (`05-no-song-files.png`).

**SS-AUD-13-19 - Info - Formats and presets that work, and what the library baseline says**
- All 19 readable valid test songs went through "Practice loops: 4 bars, each once", "Retune to Drop D", "Move every song to C/Am" and "Printable practice sheets" with no failure (the 20th, the MIDI with no notes, fails with a clear sentence: "This MIDI file has no notes."); every part got its `.pdf` (checked by counting). MIDI to tab (Whole song -> Guitar Pro): type 0 and type 1, drums only (one Drums track), piano C1-C7 (stays a Keys track, no tab), 16 channels (16 tracks), human timing, 6/8 and 7/8, format 2, a tempo slow-down in the last bar all gave sensible tabs: guitar notes in open position (frets 0-3 for a line in E minor), bass on its low strings, tuning E2-E4. Notes below E2 on a guitar track get an 8-string tuning (see -06). `MAINTAINING.md` holds the library baseline (1,162 real songs: no failures for the split and conversion presets; 723 refused for C/Am and 383 for Drop D because notes would leave the instrument's range, with the note and bar named); I did not rerun it (no real songs here).

## 3. Coverage table

"ok" = tried in the running builds and nothing to report. Source lines are from the worktree at main `1b7a9ee`. "CLI" = Release build from the worktree; "Demo" = the 1.2.1 Demo zip.

### 3.1 Formats through the presets

| Format / file (extension) | Made by | Loops | Drop D | C/Am | Sheets | MIDI to tab (Whole song -> GP) | Verdict |
|---|---|---|---|---|---|---|---|
| alphaTex `.atex` (3 songs) | my generator | ok | ok | ok | ok | n/a | ok |
| Guitar Pro 7/8 `.gp` (3 songs) | the app from alphaTex | ok | ok | ok | ok | n/a | ok; -08 (output checksums) |
| Guitar Pro 3 `.gp3` (hand-written) | my script | ok (4 parts) | ok | ok | ok (4 PDFs) | n/a | ok |
| Guitar Pro 4 `.gp4`, 5 `.gp5`, 6 `.gpx`, 8 real files | - | - | - | - | - | - | not available (only errors tested, 3.2) |
| MIDI type 0, one channel | my script | ok | ok | ok | ok | ok (frets 0-3) | ok |
| MIDI type 0, whole band in one track (6 channels) | my script | - | - | - | - | ok (Guitars, Bass, Drums, Keys, Guitars) | -09 |
| MIDI type 0, 16 channels | my script | - | - | - | - | ok (16 tracks) | -09 |
| MIDI type 1 (conductor, guitar, bass, piano chords) | my script | ok | ok | ok | ok | ok (3 tracks) | ok |
| MIDI drums only (channel 10) | my script | ok | ok | ok | ok | ok (Drums track) | ok |
| MIDI piano C1-C7, two hands | my script | ok | ok | ok | ok | ok (Keys, no tab) | ok |
| MIDI human timing, 960 ticks per quarter | my script | ok | ok | ok | ok | ok (frets 0-22) | ok |
| MIDI 6/8 and 7/8 meters | my script | ok | ok | ok | ok | ok (12 bars) | ok |
| MIDI format 2 | my script | ok | ok | ok | ok | ok | ok |
| MIDI guitar notes below E2 / above fret 24, bass extremes | my script | - | - | - | - | ok with 8-string tuning / 12 of 20 notes left out / 6 of 26 left out | -06 |
| MIDI with no notes | my script | fails clearly | fails | fails | fails | fails | ok (message) |
| MusicXML `.musicxml` (with DOCTYPE) | my script | ok | ok | ok | ok | n/a | ok |
| MusicXML compressed `.mxl` | my script | ok | ok | ok | ok | n/a | ok |
| MusicXML `.xml` | my script | ok only with `.xml` ticked (CLI: settings file) | - | - | - | n/a | -07 |
| Capella `.capx` valid | - | - | - | - | - | - | not available (only random/empty bytes tested) |

### 3.2 Damaged and unusual files (CLI, default preset; Demo for the screen)

| Case (file names in my temp folder) | Result | Message the buyer gets | Verdict |
|---|---|---|---|
| Zero bytes, 12 extensions (`.gp .gpx .gp5 .gp4 .gp3 .mid .midi .musicxml .mxl .xml .capx .atex`) | Failed (`.xml` not scanned by default) | "Could not read this file: Unexpected end of data within reader" | -03, -07 |
| Truncated Guitar Pro 7 (50 % and 100 bytes), Guitar Pro 3 (50 %), `.mxl` (50 %) | Failed | "Unexpected end of data within reader" | -03 |
| Truncated MusicXML (50 %) | Failed | "No compatible importer found for file" | -03 |
| Truncated MIDI (60 %) | **Done**, notes missing | none | -01 |
| Truncated MIDI (10 bytes) | Failed | "counts time in video frames (SMPTE)" (wrong) | -03 |
| MIDI with track length larger than the file | Failed | "This MIDI file has no notes." (wrong) | -03 |
| MIDI with 40 corrupted bytes | Failed | "longer than 10,000 bars (a note probably lasts far too long)" | -03 |
| Random bytes `.gp .gp3 .gp4 .gp5 .gpx .mid .musicxml .mxl .capx` (6 KB) | Failed | "No compatible importer found for file" | -03 |
| Random bytes starting `PK` / `BCFZ` / `MThd` | Failed | "No compatible importer ..." / "unpacks to more data than a song can hold; it is probably damaged." / "The value of argument 'format' (112) is invalid for Enum type 'SmpteFormat'" | -03 |
| Text file named `.gp`, `.mid`, `.musicxml`, `.atex` | Failed | "Unexpected end of data within reader" | -03 |
| HTML page named `.gp5` | Failed | "No compatible importer found for file" | -03 |
| Guitar Pro 7 with first byte flipped / middle zeroed | Failed | "No compatible importer found for file" | -03 |
| Guitar Pro 7 with 500 bytes appended | Done | none needed | ok |
| Wrong extensions (10 combinations) | Done | none needed | ok (-14) |
| RIFF-wrapped MIDI (`.rmi` renamed `.mid`) | Failed | "No compatible importer found for file" | -03, -13 |
| UTF-16 and UTF-8-BOM MusicXML | Done | none needed | ok |
| Password-protected zip named `.gp` | Failed | "Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')" | -03 |
| SMPTE-division MIDI | Failed | "This MIDI file counts time in video frames (SMPTE), which is not supported." | ok (clear) |
| `.gpx` claiming 2 GB | Failed | "The file unpacks to more data than a song can hold; it is probably damaged." | ok |
| 5,000-level nested XML | Failed | "The file is nested too deeply to be read safely; it is probably damaged." | ok |
| XML entity bomb, external entity | Failed in under 2 s, nothing read | "Index was out of range ..." | -03 |
| alphaTex syntax error / empty / text | Failed / Skipped ("Nothing to save: the chosen tracks have no notes in this song.", warning "No bars left to split.") / Failed | "No compatible importer found for file" / see left / "Unexpected end of data" | -03 |
| alphaTex with fret 99 | Done | none | -10 |
| 201 MB file | Failed at once | "the file is 201 MB, too big to be a song (the limit is 200 MB)." | -11 |
| File locked by another program | Failed, run continues | "The process cannot access the file '...' because it is being used by another process." | ok |
| Read-only file | Done (the file is only read) | none needed | ok |
| Hidden file, `~$` file, `.bak`, `.gp.txt`, no extension, `.zip`, `.txt`, `.jpg`, `.pdf` | not read | none | -07 |
| Non-ASCII names, upper-case extensions, spaces | Done | none needed | ok (-16) |
| 461-character path, nested folders, empty folder | Done / nothing | none needed | ok (-16) |
| Folder with only other file types | 0 songs | "No song files were found. Check the songs folder and, under File types, which kinds of files to read." | ok (-13 for the list) |
| 8 exact copies (4 damaged pairs) with Recycle Bin | first kept, copies moved | "Exact copy of <name>; moved to the Recycle Bin." | ok (-15) |
| 1,000 files | all Done | none needed | ok (-17) |

### 3.3 Controls, labels and messages of this component

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| "1. Your songs" heading and hint "The folder with your song files. They are only read, never changed." | `MainWindow.xaml:71-72` | Demo | ok (true: hashes unchanged, -15) |
| Songs folder box (tooltip), Browse... | `MainWindow.xaml:73-75` | Demo (value set through UI Automation) | ok (SS-AUD-01-12 for names) |
| Red message "Choose your songs folder (step 1 on the Start tab); it must exist." | `SettingsValidator.cs:44` | Demo | SS-AUD-01-02 |
| "Include subfolders" (default on, tooltip) | `MainWindow.xaml:78-79` | Demo (nested folders read) | ok |
| "File types" expander and its 10 check boxes with tooltips (`.gp .gpx .gp5 .gp4 .gp3`, MIDI (.mid), MusicXML, `.xml`, Capella, alphaTex) | `MainWindow.xaml:80-97` | Demo (`06-file-types-open.png`); states read through UI Automation (`.xml` off, rest on) | -12, -07 |
| Preview / Process / Cancel buttons while reading damaged files | `MainWindow.xaml:642-649` | Demo | ok |
| Counts chips Ready / Done, Failed, Skipped and the progress "62 / 62" | `MainWindow.xaml:657-690` | Demo (`01-demo-damaged-folder.png`) | -05 |
| Yellow Demo note | `BatchProcessor.cs:277` | Demo | -05 (SS-AUD-01-06) |
| Yellow notice "No song files were found. ..." | `BatchProcessor.cs:335` | Demo (`05-no-song-files.png`) | ok; -07, -13 |
| Results table: Song, Part, Status, Notes columns for failed and skipped rows | `MainWindow.xaml:745-751` | Demo | -04 |
| "Show only failed" | `MainWindow.xaml:729-730` | Demo (`02-show-only-failed.png`) | -04 |
| Log tab lines "Failed: name - reason", "Skipped: ...", "Success: ...", "Finished: ..." | `MainViewModel.Run.cs:224-243, 298-301`, `MainWindow.xaml:805` | Demo (`03-log-tab.png`) | -04, -02 |
| `report.csv` columns "status", "reason", "warnings"; `log.txt`; `catalog.csv/html` for readable songs | `ReportWriter.cs`, `CatalogWriter.cs` | CLI (read) | ok; -03 (details column proposal) |
| CLI lines `Failed: <file> - <reason>`, totals line, exit codes 0/1/2/3/4 | `Cli/Program.cs:12-17, 176-178` | CLI (exit 1 when files failed; 0 for "no songs") | ok |
| Message families listed in section 3.2 | `SongProcessor.cs:56, 78, 166, 425, 442, 719`, `MidiFileReader.cs:37, 42`, `MidiToAlphaTex.cs:27, 58`, `NestingGuard.cs:82, 104, 136`, `ScoreReader.cs:93`, `LibraryChecks.cs:47` | CLI/Demo | -03, -06, -11 |
| Exact copies option (Keep / Skip / Recycle Bin) behaviour with damaged files | `Library/ExactCopies.cs`, `LibraryChecks.cs:47` | CLI (settings file) | ok (-15) |

## 4. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish; (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish (alignment, spacing, sizes, wording, states) | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Step 1 "Your songs" and File types | Yes for the folder; no for formats: the buyer must guess which box means "Guitar Pro 5" | Ten boxes in three columns, mixed naming; the expander closes into a grey bar that looks like a combo box | A checked list with plain names would match a Windows 11 settings page | -12, -07 |
| Results after a run with failures (Parts table) | Partly: red "Failed 8" is clear, the reason is hidden | The reason is cut at 420 px; the Part cell of a failed row is empty; the chip colours are good | Windows 11 shows an error list with the message wrapped or a detail pane | -04, -03 |
| Log tab | Partly: the buyer finds it by guessing | Monospace lines run out of the box; no copy button | A log with wrapping and a "Copy" button | -04, -02 |
| Empty state (no songs found) | Yes: yellow notice says what to check | Good: one notice, counts at zero | Matches an InfoBar | -07, -13 |
| Demo with many files | No: "Done 1 / Skipped 53" with a note about the limit | Notice is clear but long | InfoBar with a button would help (SS-AUD-01-06) | -05 |
| Failure of a damaged file (message text) | No: the sentence does not say what to do | Technical wording, inconsistent capital letters | Windows 11 apps say what happened and what to do | -03, -11 |
| Silent outcomes (truncated MIDI, dropped notes, ignored files) | No: nothing tells the buyer | Status "Done" in green although notes are missing | Windows apps show warning states | -01, -06, -07 |
| CLI output | Not for buyers (not shipped) | Clear progress and totals lines | n/a | ok |
| Keyboard and screen reader | The results table and Log are reachable; the crash on the Log tab (-02) is the issue | - | - | -02, SS-AUD-01-11/12 |

## 5. Proposed changes that alter the layout (for the SS-AUD-SUM yes or no)

1. **Results table, failed rows** (-04, -03): before = one line per row, Notes cut at 420 px; after = Failed rows show the new one-sentence reason wrapped over two lines in the Notes cell and the same text in a strip under the table when the row is selected; the Part cell says "(song)".
2. **Status chip "Done, check"** (-01, -06): before = every written song is a green "Done"; after = songs with warnings get an amber chip and a count in the progress card ("Done 1,000 - 3 need a look").
3. **File types** (-12): before = ten check boxes in three columns, three headings of different kinds; after = one column of ten lines with the full format names and the extensions in grey, and a one-line note about unsupported formats.
4. **Run summary line** (-07, -05): before = "Found 13 song files." and nothing else; after = "Found 13 song files. Not read: 2 .xml files (tick .xml to read them), 1 hidden file, 1 Office temp file, 5 other files."

## 6. Not covered and why

- Real Guitar Pro 4, 5, 6 (`.gpx`) and 8 files and Capella files: no fixtures in the repo, `input/` is not allowed, the app cannot write them. A hand-written Guitar Pro 3 file stands in for the old binary formats; `MAINTAINING.md` records the owner's own library check (1,162 songs).
- Songs from several real-world MIDI makers (Windows Media Player, Cubase, MuseScore exports): only my generated shapes.
- Password-protected files: Guitar Pro has no password; I used a zip with the "encrypted" flag, which is what a protected archive looks like.
- A network drive, a USB stick without a Recycle Bin (`ExactCopies.cs:114-124` has a message, not triggered), an antivirus that blocks reading, a file that changes while it is read.
- High-DPI scaling (125 %, 150 %), high contrast and dark theme: the task did not allow changing Windows settings.
- Printing or opening the written PDFs and `.gp` files in Guitar Pro: no Guitar Pro here (-08 needs it).
- A real first-time user: every verdict is an expert's.

## 7. Cleanup and state

- Processes started: Demo PID 3136 (closed with the window's close request), Demo PID 14432 and Demo PID 13380 (ended by the crash in -02; confirmed gone with `tasklist`), Full PID 15844 (closed), the file-lock holder PID 2992 (a hidden `pwsh` that held one file for 75 seconds; ended by itself and checked), CLI runs (finished), headless Edge runs for SS-AUD-11 (exited). No process of mine is left. Other `ScoreShaper.exe` processes seen in the list (PID 5876, 18004, 7264) belong to the other audit agents and were not touched.
- Settings: `%AppData%\ScoreShaper` was copied to my temp folder before the first start (`settings.json` 2,852 bytes, SHA-256 `c88149a3...`; `presets.json` 9,709 bytes, `262aa50e...`). My apps wrote `settings.json` when they closed; `settings.json` was put back from the copy at the end and is byte-identical again (SHA-256 `c88149a3...`, checked 06:49). I never changed or moved `presets.json`, and it has been **missing from the folder since about 06:36** (the app never deletes it, so another audit agent most likely moved it aside for a first-run test). I did not put it back, so that I do not collide with that agent's own restore; the pre-audit copy (9,709 bytes) is kept at `C:\Users\GS\AppData\Local\Temp\claude\ss-aud3-keep\presets.json`.
- `%LocalAppData%\ScoreShaper\logs` did not exist at the start; it now holds 20 problem files from the crashes in -02 (and possibly from other agents' windows). Left in place (restricted path).
- Windows Recycle Bin: 4 small test files of mine (the exact copies in -15).
- The repo, the worktree (`git status` clean) and the app were not changed. My temp folder `...\Temp\claude\ss-aud3` (songs, results, screenshots, tools) and my headless-browser profile folder were deleted at the end; only the `presets.json` copy above stays.

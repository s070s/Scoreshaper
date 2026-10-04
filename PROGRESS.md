# GuitarProWizard progress

- Start: 2026-10-03 11:09:16
- Deadline: 2026-10-03 13:09:16 (fix-and-verify only after 12:54:16)


## M0 Setup + spike — done 11:13
- alphaTab 1.8.4 API confirmed by compiling: ScoreLoader.LoadScoreFromBytes, Gp7Exporter.Export -> Uint8Array (bytes via Buffer.Raw), MidiFileGenerator + AlphaSynthMidiFileHandler(midiFile, smf1Mode: true) + MidiFile.Format=MultiTrack, Score.Finish, AlphaTexImporter.InitFromString/ReadScore, Staff.StringTuning (Tuning is read-only).
- SMF1 mode is required, otherwise MIDI 2.0 note-bend events throw.
- Load test: 1119/1163 input files load (6 in parallel, no thread errors, ~90 s). 44 fail with alphaTab format errors (mostly 'Invalid huffman' in .gp zips) -> reported as Failed; a zip re-pack retry is tried in the reader.
- Parallel files: safe -> on (half the CPU cores).


## M1 Contracts — done 11:18
- Settings + defaults, presets, store, validator; Music (MusicReader, BarInfoReader); Analysis/Splitting/Duplicates/Tracks contracts as stubs; Loading (ScoreReader with zip re-pack retry, ScoreSource, ScoreCopier, SourceScanner); Batch types.
- Decision: copies of a changed score are made by an in-memory Guitar Pro 7 export + reload (alphaTab has no clone).
- Next: M2 parallel modules A-D (subagents) + main session Building/Export/Validation/Batch/CLI. Time left ~1:48.


## M2 Parallel modules — 11:30
- Done: A (splitting/sections, 41 tests), B (patterns/duplicates, 28 tests), D (WPF app) merged; main session Building/Export/Validation/Batch/report/CLI done (27 tests).
- Waiting: C (track rules/operations). Batch tests need it.
- Decisions: one bar object can go into one part only (no alphaTab clone), so a BarPool loads another copy only when a bar is reused (written-out repeats, per-track files). Preview runs analysis, removal, split and naming but does not build scores (speed). 'One file per track/family' plans each group on its own (before split).
- Fix: alphaTab first-use race across threads -> one-time warm-up in ScoreReader static constructor.


## M3 Integrate — 12:05
- All modules merged; 203 tests green. Server GC tripled speed (1 core -> 3 cores busy). Files run in a fixed mixed order so the time estimate stays steady.
- Live test (CLI, all 1163 files): Split preset 1161 ok; Whole song -> MIDI 1162 ok; One file per instrument 1161 ok. Failures: Mind Storm.gp4 (alphaTab cannot read it), Forbidden City.gp4 (alphaTab cannot write one part: a note outside pitch 0-127). The ~40 'Invalid huffman' .gp files now load via the zip re-pack retry.
- Found: alphaTab MIDI generator hangs on one merged song (Merge tracks preset, Angra - Temple Of Hate). Fix: alphaTab writing runs under a 60 s time limit -> part Failed with a clear reason.
- Next: rerun Split and Family presets without other CPU load (25% estimates were +22/23% while I ran probes alongside), GUI test, README. Time left ~1:03.


## M4 GUI live test + M5 final — done 12:49 (time used ~1:41 of 2:00)
- WPF app: Preview on input/ (1163 files, 35 s, 1162 ok, 1 failed) and Process with 'Whole song -> MIDI' (1162 .mid, 59 s); screenshots checked. Fixed blank/black window drawing by switching the app to software drawing.
- Final CLI live test (all 1163 files): Split track by pitch 1161 ok (9 min 47 s); Split + match + remove duplicates 1161 ok, 9617 parts (8 min); One file per instrument 1161 ok, 4248 files (7 min 41 s); Whole song -> MIDI 1162 ok (1 min 40 s). Every failure has a reason; sampled outputs reopen; no leftover temp files; all time-estimate checks within ±20% (-10% .. +9%).
- Track copies of an unchanged song reload its bytes (pitch preset 41 min -> 10 min); snapshot export only when a bar is reused.
- Merge tracks preset: 14/15 sample files ok; 1 (Angra - Temple Of Hate) fails with 'MIDI writer did not finish within 60 seconds' (alphaTab hang).
- Build 0 warnings / 0 errors; 203 tests pass.


## After delivery — 12:56
- Decision (user): 'One file per track / family' stays as is (each track or family is split and de-duplicated on its own).
- Added 'Clean output folder' button: deletes this app's outputs (.gp, .mid, unfinished temp files, _reports) and empty folders after a Yes/No question (default No); keeps other files; refuses when input is the output folder or inside it, or the output is a drive root. 3 new tests (206 total). Live-tested in the app on output\gui: 1162 files + reports deleted, input/ untouched.
- Release: single-file exe via dotnet publish (README "Make a release"); exe renamed to GuitarProWizard.exe with an app icon; publish/ ignored by Git.
- Critical-issue fixes: new track-change rows start with an empty Tracks box and "Remove All" or an empty box is blocked before the run; closing during a run asks, stops cleanly and keeps the report; unexpected window errors show a message instead of closing the app (Clean output folder scan now inside error handling); results table shows Status and reason first plus "Show only failed"; unused field labels are grey and the unused "Folder per track or family" shows unticked; row button renamed "Delete row"; estimate checks are skipped in the log when a run is stopped. 209 tests. Live-tested in the app and in the published exe.

## Presets, fixes and new look (2026-10-03, after delivery)
- 29 built-in presets (16 new): practice loops, each section once, any-key duplicates, whole song to Guitar Pro, repeats written out, plain notes, one file per track, guitar/bass/drums separately, Guitars/Bass/Drums only, backing tracks without guitars/bass/drums, standard track order. Songs with nothing to keep are Skipped with a reason, not Failed.
- Tested: every preset in unit tests on a band song and a guitar-only song (PresetTests), and every preset over a 146-song sample of input/ (every 8th file, all 5 file types). All 145/146 or better apart from the known Forbidden City note and expected Merge limits (16 songs: more than 4 voices or notes that do not fit).
- Bugs found by the preset runs and fixed: "Playing techniques" off crashed on tied bends and whammy links (110/146 failed, now 145/146); random load failures when songs load at the same time (alphaTab resets global ids on every import, so imports now run one at a time; Whole song to MIDI on all 1163 songs 1 min 16 s, was 1 min 40 s); clear reasons for write-out-repeats and for tracks without notes.
- Fixed the 5 listed issues: long names shortened (song names to 60 characters, paths within 250); stuck saves reported with a restart message; results table filled in one go; a report that cannot be saved no longer hides the results; songs skipped because files exist are explained.
- New look: WPF built-in Fluent (Windows 11) theme, header, cards, accent Process button, count chips, message panels; follows light/dark mode. Checked in the app and in the published exe. 254 tests.

## MIDI input (2026-10-03, after delivery)
- Added Melanchall.DryWetMidi.Nativeless 8.0.3 (approved by the user). MIDI files (.mid/.midi, on by default) are converted MIDI → alphaTex → alphaTab song and then go through every preset unchanged.
- Conversion: one track per MIDI track and instrument (channels of the same instrument joined), drums from channel 10, time signatures and tempos per bar, 32nd-note grid, up to 4 voices, ties over bar lines. Strings and frets chosen by the app (6/7/8-string guitar, 4/5-string bass, tuned down when needed, frets near the previous chord); other instruments as plain notes.
- Tested: 13 unit tests (tracks, tunings, 3/4 start, tempo change, ties, full bars, drums, piano, channel joining, round trip, batch run) plus a live read-back of MIDI copies of all 1163 songs: Whole song → Guitar Pro 1162/1162 ok, Split + match + remove duplicates 1162/1162 ok (19,242 files), estimates within ±20%. On 146 songs 98.8% of notes came back with the right pitch; 212 of ~1,000,000 notes left out.
- Fixed on the way: alphaTex settings must come before a bar's beats; tolerant MIDI reading (instrument numbers above 127, wrong chunk sizes); time-estimate work per file capped at 20 × the median size (one 328 MB MIDI made all estimates wrong); "Found N song files" wording; the preset choice now keeps the whole Input tab. 267 tests.

## Triplets, beat parts, per-track presets, Temple of Hate (2026-10-03, after delivery)
- Temple of Hate: bar 180 has a tempo mark of 0 BPM; at tempo 0 alphaTab wrote 86 million pitch-bend steps (343 MB MIDI). Tempo marks below 1 BPM are now removed on load with a warning: 72 KB, 92 ms.
- MIDI triplets: grid of 24 steps per quarter; each beat is straight or triplet, judged by note starts. On 146 songs note starts exact 98.3% (was at most 92.9% on the straight grid).
- Every N beats (1-64 quarter beats per part): bars become short bars; held, tied, slid or hammered notes are never cut (the cut is left out), rests are split, drum hits may be shortened; each output file group is cut on its own. Sample of 146 songs: Every 2 beats 145/146 ok (Forbidden City known); every note's time and pitch unchanged in memory; per-track run 145/146, 176,275 files, 21% of cuts left out (55% when all tracks are written together).
- Presets: Every beat, Every 2 beats, Every 2 beats each once, Split every track separately, Split every instrument separately (34 presets). 283 tests.
- Live read-back of MIDI copies of all 1163 songs (Whole song → Guitar Pro): 1162/1162 ok after fixing the last drum hit after a triplet (it failed 4 files first). New 1-beat/2-beat option and the release exe checked in the app.

## App-wide review fixes (2026-10-04)
- Parts now start at the tempo in effect at their first bar, also after a tempo change in the middle of the previous bar; a mid-bar change in the first bar keeps the tempo before it.
- Merge counts capo and transposition (a capo-2 track no longer drops 2 semitones) and keeps each source voice in the same voice slot from bar to bar, so ties stay on their own track.
- A folder that cannot be opened is skipped with a notice instead of stopping the run; an input folder inside the output folder is refused.
- Settings and presets are saved through a temporary file; a damaged file is kept as a dated copy before it is replaced. Saving a preset under an existing own name asks first.
- 288 tests. Live: locked subfolder and nested output checked in the CLI; the replace question checked in the app. Sample of 146: default preset 145/146, Every 2 beats 145/146, Merge tracks 130/146 (the same 16 fail on the previous build: too many voices or notes that fit no string).

## Second review round (2026-10-04)
- Damaged inputs no longer end or freeze the run: XML nested over 1,000 levels (.gp, .gpx, MusicXML) and MIDI files over 10,000 bars or with a 0-tick beat are refused per file.
- MIDI outputs are now standard files: notes ringing past a part's end had their note-offs after the end marker (about 370 of 1,163 songs had such a part), and Guitar Pro 3 "no instrument change" (-1) was written as instrument 255. The output check now reopens each MIDI file with a strict reader.
- Parts: ties out of the last bar are cleared; instrument, volume and pan in effect are carried to the part start.
- "Leave out empty bars" only trims the start and end; silent bars in the middle stay.
- Write out repeats: endings play in turn ("1.", "2.", "3."), endings over several bars, endings without their own repeat sign, and a repeat start inside an ending.
- Files: folder shortcuts read once; unsafe names (".", "..", NUL, trailing dots) made safe; songs sharing a name in one folder (Song.gp, Song.gp5) get their own output folders.
- 306 tests. Whole library (1,163): default preset 1,161 ok (6 min 20 s), repeats written out 1,161 ok (21 min 37 s); the 2 failures are the known Mind Storm and Forbidden City.

## Third review round: logic, DRY, performance (2026-10-04)
- Profiled 10,000 files (8,141 Guitar Pro, 1,859 MIDI) on 4 cores: 1 h 22 min, 9,986 ok (the 14 failures are the 2 known songs x 7), peak 1.4 GB; the app's Preview of all 10,000 stayed responsive (worst 0.34 s).
- 40 logic fixes: duplicate removal never takes bars another repeat keeps; By empty bars keeps bars where output tracks play; one repeat rule everywhere; one shift for all tracks in transposed matching; even cuts that keep the minimum; snap never exceeds the maximum; Repeated parts only mode for the each-once presets; After-split rules count song track numbers; Preview names match Process; shared report rows (song warnings in the app); a part's .gp and .mid share one number; MIDI channels without an instrument stay apart; MIDI tempo changes inside a bar; pickup bars; command line exit code 3, Planned, strict options.
- 27 duplicates removed (ScoreFacts, FileSignatures, MusicLimits, InputFileTypes, SettingRules, TrackOperationNames, OutputFormats, CutRules, ReportRows, TempFolder).
- Speed: every core but one within a memory budget, biggest files first (146 songs: 79 s -> 58 s on 4 cores); write-out without save and reload (204 s -> 134 s); one matcher per song; beat parts group by group; conserve-memory GC (peak -10 to -18%); run memory freed in the app.
- Kept on purpose: the full reopen check (the user's choice) with its read back from disk, and one thread per save for the time limit (measured under 1% of the time).
- 330 tests.

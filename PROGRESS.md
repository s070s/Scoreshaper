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


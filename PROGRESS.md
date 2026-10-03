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


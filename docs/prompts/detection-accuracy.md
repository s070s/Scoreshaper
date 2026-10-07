# Prompt: make every detection method more accurate

Paste everything below the line into a new Claude Code session in this repository (model Opus 5.5, High effort).
The list of what the app detects today is in README.md and in this prompt's "Detectors in scope".

---

You are improving the accuracy of every detection method in ScoreShaper (repo: C:\Users\GS\Desktop\GuitarProWizard),
a .NET 10 WPF + CLI app that batch-processes Guitar Pro / MIDI / MusicXML files with alphaTab 1.8.4 and DryWetMIDI.
Follow .claude/CLAUDE.md exactly (beginner-readable code, CRLF, PowerShell 7, ask before adding dependencies,
finish with build + tests + live test, report format). Read MAINTAINING.md, README.md and docs/TASKS.md first.

## Goal
Make every detector measurably more accurate, with no regressions, no slower than +10% on a full run, and with
every result explainable in plain words. Work until all phases are done, then commit and push to main.

## Rules that must not change (the owner decided these)
- Major key and its relative minor are one key, shown major first ("C/Am"). The notes actually played decide the
  key; the file's key signature and accidentals are used only when they agree with the notes.
- When several keys fit equally well, list all of them and let the user pick in a second pass. Never guess.
- A note that cannot be played after a pitch change fails the song; a song is never changed half-way.
- Transpose, key detection, retune, duplicates (exact copies + same music) and difficulty level must stay 100%
  correct: exact copies = byte-identical; every pitch change is verified note by note (PitchVerifier).
- Same input → same output (deterministic, no randomness, no culture-dependent formatting).

## Detectors in scope (code locations)
1. Key: src/GuitarProWizard.Core/Pitch/KeyFinder.cs, KeyNames.cs
2. Section boundaries and naming: Analysis/SectionFinder.cs, CutRules.cs, RepeatBlockFinder.cs, EmptyBarFinder.cs
3. Patterns and duplicates: Analysis/PatternFinder.cs, PatternMatcher.cs, Duplicates/RepeatScanner.cs, DuplicateRemover.cs
4. Cut snapping and beat cuts: Splitting/SplitRules.cs, SplitBoundaries.cs, Building/BeatChunker.cs
5. Library facts: Library/SongFacts.cs (tempo, length, notes per second, techniques, fingerprint), SongLevel.cs
6. Tunings: Pitch/Tunings.cs (names for 4–8 strings, drop/standard/open/baritone, capo)
7. Fretting: Pitch/StringPlacer.cs (after pitch changes), Midi/TabPlanner.cs (MIDI import)
8. MIDI import: Midi/RhythmGrid.cs (straight/triplet/swing), VoiceBuilder.cs, MidiFileReader.cs (track/channel merging)
9. Instrument families: Music/InstrumentFamilies.cs (program, drum channel, track names)
10. File type and damage checks: Loading/FileSignatures.cs, NestingGuard.cs, TempoFixer.cs

## Phase 1 — Measure before changing anything
Build a repeatable benchmark (a test project folder or a small tools project; no new packages without asking) that
prints one accuracy table. Use ground truth that already exists, so no hand-labelling is needed:
- Sections: songs in input/ (about 1,163 real files, gitignored) that have section markers → hide the markers, run
  the music-only section finder, score boundary precision/recall within ±1 bar.
- Key: songs whose key signature never changes and agrees with the notes, plus synthetic alphaTex songs in every
  key, in major and minor, with chromatic passing notes, modulations, drums-only, and single-note songs. Count how
  often the result is right, wrong, or tied (unclear).
- Patterns/duplicates: synthetic songs with known repeats (exact, transposed, octave, small rhythm variations,
  ghost notes) plus repeat-sign songs written out (the written-out copies are known repeats).
- MIDI import: round-trip real GP files → app MIDI → import → compare rhythm, triplets, voices, tuning, string/fret
  choice against the original tab (percentage of notes with the same string and fret, same start, same length).
- Tunings and families: every track in input/ → list the names given; flag tracks whose name contradicts the
  family or tuning (e.g. "Bass" named track detected as Guitars).
- Level: check that the level ranks songs plausibly (e.g. the same song's easy and hard versions, tempo-scaled
  copies get higher levels when faster); report the spread of levels across the library.
Save the baseline table in docs/accuracy-baseline.md.

## Phase 2 — Improve
For each detector, find where it fails in the benchmark, fix the cause, and re-measure. Ideas to evaluate (keep
only what measurably helps):
- Key: weight notes by duration plus bass/first/last notes and cadences as tie-breakers ONLY when they make the
  answer certain (otherwise keep listing the tie); ignore grace notes and drums; report a key change per section
  when one part of the song clearly uses another key (plain words, for example "C/Am, then D/Bm from bar 65").
- Sections: add cues such as tracks entering/leaving, texture or note-density change, dynamics change, rehearsal
  text and lyrics gaps; tune the point weights on the marker benchmark; never cut inside a repeat block.
- Patterns: tolerance for ghost notes, small timing offsets and articulation-only differences when compare mode
  allows it; avoid false matches on near-empty or drum-only bars.
- MIDI: better triplet/swing detection, tuning choice for 7/8-string and bass ranges, fewer hand jumps,
  melody/chord voice splitting.
- Tunings: more common names (B standard, Drop A, Drop B, open tunings on 7 strings, capo shown separately).
- Families: drum channel 10, track names ("Lead", "Rhythm", "Bass", "Kick") when the program number disagrees.
- Level: calibrate the formula on the library spread; keep 1–10 and the plain explanation.
Every behaviour change needs xUnit tests (alphaTex songs via tests/GuitarProWizard.Tests/TestSongs.cs).

## Phase 3 — Prove it
- Benchmark table before vs after in docs/accuracy-baseline.md (keep both columns); no metric may get worse.
- dotnet test -c Release (all tests, currently 431, must pass; warnings stop the build).
- Live test: run the CLI over input/ with the presets "Split + match + remove duplicates", "Move every song to C/Am",
  "Retune to Drop D", "Whole song → Guitar Pro" and "Library catalog only"; failures must not increase (baseline:
  1 of 1,163 fails, "Mind Storm.gp4", unreadable by alphaTab); compare run time with the baseline.
- Start the app, run Preview once, and check the new results read plainly.
- Update README.md, release/CHANGELOG.txt, MAINTAINING.md (how to rerun the benchmark) and docs/TASKS.md.
- pwsh release/make-release.ps1 must succeed; commit with a clear message and push to main; the GitHub build must
  be green.

## Report (CLAUDE.md format)
Changes; Issues; Human Clarification Questions; Human Only Steps, with two sentences or fewer per point in plain
words. Include the before/after accuracy table.

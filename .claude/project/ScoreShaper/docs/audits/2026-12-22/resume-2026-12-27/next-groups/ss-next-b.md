# Next group, lane b (notes of 2026-12-27 by the group that did QB12-C15-C02 ... QB16-C02-C02; rg only, not run)
Paths under src/GuitarProWizard.Core. Task texts and added notes win. SS-QB-C12-C09 is done or its file is gone from tasks/.
- SS-QB7-C04-C02: present, large, alone: see the older entry below.
- SS-QB17-C07-C01: present (Editing/SongSaver ~309 writes without pruning chords; SongSaver is another lane's, ask). See below.
- SS-QB12-C07-C04: present: no InvertBeamDirection anywhere in src. See below.
- SS-QB12-C01-C07: present: no ChordNames.Transpose in Loading. See below.
- SS-QB9-C04-C01: present: no Hebrew reordering (only OldTextCodePage names the letters). See below.
- SS-QB-C02-C16: present: PartWriter ~116 builds before FileNamer.NameOutputs ~297; measure first (below).
- SS-QB14-C12-C01: present: nothing in Audio sets MaximumPolyphony; constructor of Audio/SampledSynth. Test AudioExportBudgetTests.
- SS-QB10-C12-C02: Audio/NoteCutter.Cut; one more test beside today's. Not looked at further.
- SS-QB10-C12-C03: comment plus one tie test; the sentence in the task was not found by rg, search by the meaning in the way-choosing code of Audio.
- SS-QB14-C12-C03: Audio/BeatTracker.Describe; tests BeatTrackerTests. Not looked at further.
- SS-QB13-C12-C02: rg "new MediaFoundationReader" finds nothing in Core: look in the Audio project/add-on or the App (two Open methods).
- SS-QB13-C12-C06: present: Audio refuses by AudioFile.ReadSeconds with AudioFailures/AudioContract.TooLong (AudioContract ~112); DecodeToMono counts frames instead.
- SS-QB12-C12-C01: present: Audio/AudioSongSaver.PlanPath ~55-58 still calls FileNamer.Shorten with MaxSongNameLength. AudioResultScreen.SaveLine is the second half. Small.
- SS-QB14-C04-C02: present: Sheets/SheetWriter.Draw ~61 has no room-on-page-1 value. Medium.
- SS-QB10-C02-C01: BarRanges is Music/BarRanges; PartReport has no bar words yet (not verified). Touches heading, report, App row name.
- SS-QB10-C04-C09: present: Editing/EditorPage ~257 turns EffectMarker on, Sheets/SheetRenderer ~70. Medium-large; EditorPage may be another lane's.
- Left by this group: README/guide are up to date for it; App words named below are still open.

- App words left by this group (App is another lane's): switch text of "Leave out silent parts" (SettingsPage.xaml), Split page hint at Shortest part; README.md still shows the old Recycle Bin question and "shortest name always stays".

# Left for a later task by this group
- SS-QB11-C01-C05: SkippedFiles.UnreadableMusicTypes is the one list; ReadFailures.Capella stays its own sentence.

# Older notes of earlier groups (not done by this group)
## SS-QB7-C04-C02 (tied note into a repeat is silent) - present, large, alone
- Export/ScoreWriters.Draft (~206): generator PlayWithSlides, then NoteStrokes, LeftOutMarks, LegatoSlideWheel.Apply(score, midiFile, lookup, tickShift, handler.WheelKeys), ... New step after LegatoSlideWheel and before the exact values.
- Reuse JumpBackChanges.JumpedTo(lookup) (~89, private: make internal) for the played bars that do not follow the written one; PlayedTies.IsHeldFromBefore(bar, note) for ties.
- Added notes: legato slide targets too (R17-W01-004), and one wheel event per struck note with the values of R18-X20-001 (needs the helper of SS-QB17-C01-B02, look in tasks/done). Loop start from R7-U01-001: strike once. Tests in ScoreWritersTests, byte guards for songs without repeats.

## SS-QB17-C07-C01 (dead chord names stay in the saved file) - present, medium
- Editing/SongSaver.BytesFor (~305, Guitar Pro branch only: EmptySpaceFile.Write(score, () => GuitarProWriter.ToBytes(score))): give each staff with chords a new map of used entries, restore in finally. Not in ToBytes (backups run on another thread).
- Building/ScoreBuilder.CreateEmptyStaff (~122) copies all chords: drop that loop; CarryChords (~62) adds them. Shared "used by a beat of the staff" method with Sheets/SheetRenderer.RemoveUnusedChordBoxes (~541). Editing/SongSaver: check which lane owns it. Tests SongSaverTests, NewPartTests, ScoreBuilderTests.

## SS-QB12-C07-C04 (turned stems lost on save) - present, medium
- No InvertBeamDirection anywhere in src. New Export/GpifInvertedStems.Write(scoreText, score) in the chain ScoreWriters.Finished (~44), like Gpif*.cs beside it (XProperty 1124204545, Int 1, Beat id = Beat.Id). Read the score only.
- StemTool (~20, Stem auto), CleanUpCommand (~44, ~49), MoveToVoiceCommand.TakeOffStems (~112, keeps (Beat, Stem): must also keep the flag for Undo), CopyVoiceCommand (~219). Those three command files may be another lane's (Editing). Tests Editing/Stage3/Stage3StemTests plus voice tests.

## SS-QB12-C01-C07 (chord names of transposed parts) - present, medium-large
- Loading/ConcertKeyFixer: MusicXML branch moves names of staves with DisplayTranspositionPitch % 12 != 0 (see ~45 and ~103) with Pitch/ChordNames.Transpose(name, semitones, useFlats).
- Editing/WrittenKeySignature.Show/Restore (~43-51): callers Editing/EditorPage ~368 and Sheets/SheetRenderer ~332; move chord names there (each Chord once) and restore. Both halves together. Explanation text of Chord name / Chord box is App or ChordCommands: ask. Guide: Written pitch.

## SS-QB9-C04-C01 (Hebrew order on sheets and page) - present, medium
- Sheets/SheetFonts.Runs (~35) is the one method (callers SheetText ~53, SheetPdfWriter, SheetRenderer ~228); it returns early when the font has all glyphs: reorder before that check, and see that MeasureInk/Outline/draw all go through Runs. Check the piano roll and page use SheetText. Caution: Runs also measures for wrapping and cutting (SheetPdfWriter ~130 cuts text[..n]): reorder per cut piece is wrong for long lines; decide from the code.
- Tests on a Core function for the visual order (one word, two words, "(Live 2024)", vowel sign, Latin unchanged).

## Leftovers of older groups
- SS-QB12-C01-C07 (chord names of transposed parts) NOT done: needs Editing/WrittenKeySignature.Show/Restore (or EditorPage, SheetRenderer) to draw the moved names, plus Loading/ConcertKeyFixer to keep sounding names; both halves together, else the page shows sounding names. Chord name/box explanation is App.
- App words NOT done (App was another lane's): SettingsPage.xaml hint of 'Shortest repeat (bars)' (~:394) "To give every one-bar riff its own number, set this and Longest repeat to 1." and of the file name (~:806) '{pattern} main repeat (P1, P2 …), empty for music that does not come back' (SS-QB6-C02-C02); '{title} song title (the file name when the song has none)' (SS-QB5-C02-C04).
- alphaTab quirk seen, not fixed: in a swung bar 'eighth, quarter' the quarter gets the second eighth's start and length (MidiFileGenerator._generateBeat keeps the pair open for whatever beat comes next).

## SS-QB8-C02-B01 (note in a track that is not saved stops the pitch change) - NEEDS THE OWNER for the rule
- Batch/SongProcessor.ChangePitch plans every track. Narrower rule needs the owner's yes (note R15-S25-003); with a no only the guide changes.

## SS-QB-C02-C16 (second run builds every part before it sees the files) - open, measure first
- Batch/PartWriter: ScoreBuilder.Build runs before FileNamer.NameOutputs says Skipped. Time it first (note R12-VN20-005).

- How to measure: a throwaway test (kept in <temp>, copied in for the run) that writes a band song of 200 bars and 5 tracks, runs BatchProcessor twice with "Every 4 bars" and Skip, and times each run with Stopwatch; split the second run by timing SongProcessor's plan, ScoreBuilder.Build, verify and FileNamer.NameOutputs. Build ahead of the name check is worth moving only if it is most of the second run.
## SS-QB-C12-C09 (Pickup bar window and the short first bar of a recording)
- Editing/PickupTool.CurrentSixteenths gives 0 without IsAnacrusis; Music/BarInfo.IsShortFirstBar is private. Make it shared; sentence "The first bar is a short bar of 1/4."; guide as the notes say.

## SS-QB-C16-C06 (tests that depend on PC speed) - test-only; search by name


## SS-QB-SUITE (keep until that task is done)
- Count repeated readings of ScoreReader.ReadUntilNotesAreNumberedOnce in the full test run with a temporary counter; expected 0 single-threaded.

# Traps
- Deleting scratch is not allowed: give each run a new stubs folder name.
- A test of a splitter repair can pass on the old code because KeepRepeatBlocksWhole re-joins parts: also assert the bar count.
- The pre-bash hook refuses shell writes into the repo, also through a shell variable path, recursive grep and wc: use Write/Edit, a node script or rg.
- Many repo files are CRLF on disk: a script edit must keep that.
- alphaTab behaviour can be tried without dotnet: a pwsh script with Add-Type on ~/.nuget/packages/alphatab/1.8.4/lib/netstandard2.0/AlphaTab.dll; its sources are in /tmp/claude/ss-atab/.
- alphaTex: a rest takes beat effects too (r{ch "Am"}); triplet feel is \tf t8 behind the ".".
- MusicXML bend steps as alphaTab 1.8.4 reads them: a release alone of n semitones comes out as n -> 0.
- Recording songs (single line) have 16th beats: found notes 0.05 to 0.1 s apart read as joined.
- CA1861 also hits a `new[] { "a", "b" }` returned by a lambda inside an Assert argument: use Enumerable.Range(...).Select(...).
- A MIDI test with one track: pass MidiFileFormat.SingleTrack (MidiTestFiles.BytesOf does).
- Bend places of a .gp save come back a hair off (9.999 for 10): round, do not cast. A test song of plain bars is no longer cut every 4 bars: give it double lines (\db) for sections.
- sed -i in Git Bash writes LF: keep CRLF with a python/node edit. TextTabResult exists in Core.Export and Core.Loading (a test using both needs an alias).
- TextTabReader now takes BarEighths and a pickup as arguments of AlphaTexOf, and reads lines through TextTabSpacing.
- alphaTex: bar marks (\db, \rc) stand before the first ":4"; behind it the text does not parse.
- alphaTab MusicXML: a trill-step in words leaves TrillValue as NaN (IsTrill false, (int) gives 0).

- alphaTab: GetValueOrDefault on the MIDI keys takes an int; OldSongBuilder TestTrack.Strings = 7 gives a seventh string tuned to 0.

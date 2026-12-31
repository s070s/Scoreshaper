# Next group (lane c after round 11, 2026-12-27)
Presence checked in ScoreShaper-fix-c (b67ccea9 + round 11). Big ones with older plans below: QB12-C05-C01, QB-C05-C11 (only R1-C05-019, no line in src creates the three commands), QB10-C05-C02, QB15-C01-C01, QB17-C09-C02, QB15-C13-C03.
## SS-QB15-C13-C09 (menu key opens the roll menu far away) - present, small
- ViewModels/PianoRollViewModel.Clipboard.cs ~174 MenuAnchor takes View.XOf/YOf unclamped. New RollViewport method (point in, visible point out): x KeyColumnWidth..grid right, y RulerHeight..grid bottom above the lane, upper limit never below lower. Tests: note left/right/above/below, grid height 0.
## SS-QB15-C14-C09 (held Erase stays on with a Shift key) - present, small
- PianoRollView.xaml.cs OnRollKeyUp looks the key up with shift false. Keep the key name that switched heldTool on (field beside heldTool, Mouse.cs:33; set in Keys.cs HoldErase ~233), end on key up of that name whatever Shift says. Rule in Core for a red test; pin wiring with AppSource.
## SS-QB12-C15-C02 (guide: MIDI never split into voices) - present, tiny, guide only
- docs/manual/guide.md ~806 "a MIDI or MusicXML file is never split by itself" -> "Opening a MIDI file already puts overlapping notes into up to four voices; opening a MusicXML file keeps the voices of the file." Add under MIDI to tab that Merge voices into chords brings them together.
## SS-QB6-C07-C02 (Lyrics window bar numbers) - present, medium
- ToolField.MultilineText (ToolField.cs ~129) gets an optional line-label function; ToolDialog shows a narrow scrolling column; LyricsTool (~26) answers from LyricsPlan.Make ('bar 5' / empty). ToolField/ToolDialog were lane e's: ask. Tests: words in bars 1,2,5,6; From bar changed; words left over.
## SS-QB-C15-C09 (four help sentences) - check each place, guide/RollHelp.cs only plus EditorGuideTests
- R2-B17-006 tie sentence (~guide 510-520), R2-B17-007 export window sentence (~guide 'Choose the parts'), R2-B17-008 eleven places, R2-B18-004 (lane paint needs Alt; Select tool; Stamp preview). Line numbers of the task are old: search by words. RollHelp.cs is lane c's.
- Round 10 did the arpeggio task, the ten roll tasks (QB18-C10/C11/C13, QB17-C11-C01, QB15-C11-C02, QB6-C11-C01).
- Confirm is now Func<string,string,bool,bool> (question, button, removes); Question/QuestionAbout return (Question, Button, Removes). A fake tool dialog must return null after a No, or the run loops.
- Stamp: build chord works beat by beat in RollChordStamp.ChordBeat (only missing notes are added).

## SS-QB15-C13-C03 (every drag scrolls at the edge) - present, big, a group of its own
- Only RollGestures asks for the timer (PianoRollViewModel.Mouse.cs ShowFeedback ~586, OnAutoScrollTick ~643 stops unless gestures active). Extras, Ruler, Lane drags never scroll. Core function: edge + direction per drag kind; RollLaneGestures pressX must become a time and stems rebuilt after scroll. Build with R4-E15-003. Depends QB-C13-B17, QB17-C13-B02 (done).

## Older blocks
Paths under src/GuitarProWizard.Core unless named. Search by symbol. Read every added note of a task: they win.

## SS-QB-C05-C11 (LEFT OPEN by lane c: only R1-C05-019) - a task of its own
- Done: R4-E07-007 (NoteEntry rhythm mode, TypeString, FillBar gone). SetNotationAtCapoCommand is gone already. Left: delete AddChordNoteCommand (NoteCommands), MoveToStringCommand, TransposeSelectionCommand (PitchCommands; MoveWords to TransposeNotesCommand). About 90 test lines in ~25 files (rg the three names in tests). TransposeNotesCommand SKIPS and names beats where the old one refused all, and treats ties otherwise: PitchCommandTests refusal table (~520-552) and tie tests need their expectations read from RemapNotesCommand. MoveToString's users go to RollStrings.ChangeString / SetPitchCommand with a string. Check afterwards that MovePlanner.CheckMovable and JoinedNotes.* still have a caller.

## SS-QB12-C05-C01 (note heads keep the old length's sign) - present, big
- Only NoteHeads.Copy exists (Editing/NoteHeads.cs). New helper there: set Duration+Dots and swap a head of a 4-sign table. The later note wins: eleven places (RhythmCommands Resize/InsertCopy/split/join, VoiceFlow.Write, QuantizeCommand, MapSubdivisionCommand, BeatSplitting, DisplaceCommand, Retrograde, LayoutWriter after notes are added). 'normal' head part is ScoreReader block D (Loading, lane b). Depends on SS-QB11-C01-C02 (check tasks/done). Tests: ghost, x, diamond quarter to half, Undo.


## SS-QB15-C01-C01 (chord over a stretch) - present, medium
- Midi/TabPlanner ChordSearch.Run: keep lowest/highest fretted fret, +50 per fret over four, at most 800. Core/Midi is lane b's folder: ask. Tests TabPlannerTests, ScoreMidiStepEntryTests. Depends on QB-C06-B25.

## SS-QB10-C05-C02 (bent note on an open string) - present, big
- No 'needs a finger' helper exists. MovePlanner.PlanBeat (PitchCommands), Pitch/StringPlacer.PlaceAll (lane e), Midi/TabPlanner (lane b). Notes R10-L02-004, R11-U06-001 (slides).

## SS-QB17-C09-C02 (roll quick tools leave the song stopped) - present, App only plus one property
- ViewModels/EditorViewModel.PianoRoll.cs: RunFromRoll around RunTool/RunToolAtBar/RunRollTool and a RunRollMenu in IPianoRollHost; Editing/ToolRunner: OpenedWindow. Guide ~1213. App EditorViewModel was lane d's: ask. Depends QB-C13-B20, QB6-C15-B01.

## SS-QB12-C07-C04 (turned stems lost on save) - present, medium, check tasks/done for SS-QB6-C06-B01
- No InvertBeamDirection anywhere in src. Writer step on score.gpif text in Export (GuitarProWriter is in ScoreWriters.cs; Gpif*.cs beside it: lane b's). StemTool.cs ~20 (Stem auto takes it off), CleanUpCommand.cs ~44/49, MoveToVoiceCommand ~114 and CopyVoiceCommand ~219 clear it (voice tools are lane e's). Tests Editing/Stage3/Stage3StemTests.

## SS-QB9-C07-C01 (delete unused parts) - present, big, wide; needs every lane idle
- List in the task. Touches App EditorViewModel (PageUp/PageDown/ScreenLines ~1554, ~3103), EditorTransport, EditorCursor, EditorKeys, EditorPage, EditorSheet, EditorSidePanel, Selection, SongOverview, BendGraph and many tests: split by file groups, only at a joint step.

## SS-QB17-C07-C01 (dead chord names stay in the saved file) - present, medium
- SongSaver.cs BytesFor ~305 (not GuitarProWriter.ToBytes: backups run on another thread): swap in a map with used chords only, restore in finally. Building/ScoreBuilder.cs CreateEmptyStaff ~122 stops copying chords (CarryChords ~62 adds them). One shared 'used by a beat of the staff' rule, also in Sheets/SheetRenderer.RemoveUnusedChordBoxes ~541. SongSaver, Building, Sheets are not lane c's: ask. Tests SongSaverTests, Editing/NewPartTests, Building/ScoreBuilderTests. New track now adds chords to the new staff (lane c, this group).

# Traps
- AppSource.File needs the folder: AppSource.File("ViewModels", "X.cs").
- Test files: rg --files before writing a new one. DrumPasteTests is in Editing/Stage2.
- Git Bash `sed -i` turns CRLF into LF: Edit tool or a node script (lane c keeps C:/Users/GS/AppData/Local/Temp/claude/ss-c-edit.js: exact replacements that keep CRLF).
- The pre-bash hook refuses shell writes into app-data (redirect into /tmp/claude with the full path, not `cd` + relative), `wc`, recursive grep, search paths with ".." and rg with a relative ".." folder (use full paths).
- node /tmp/claude/ss-c-show3.js <ids> prints objective, guidance, acceptance.
- StatusLine's "String 3, fret 2" field is `Position`.
- Tests with `using Melanchall.DryWetMidi.Interaction;` need `using Note = AlphaTab.Model.Note;`.
- Slur marks are Beat.IsLegatoOrigin; BarRules.BeatAfter/BeatBefore walk a voice over bar lines without a Finish.
- Never feed ss-queue.sh from a scratch file of an older group.
- Editing tests have no `using Melanchall.DryWetMidi.Core;` by default.
- TupletTime and RollCurves need `using GuitarProWizard.Core.Editing.PianoRoll;` in Core/Editing.
- alphaTex import does not link a slide over a whole bar of rests: set SlideOutType, SlideTarget and SlideOrigin in the test.
- To act in voice 2 in a test, call screen.Cursor.SetVoice(2) before MoveTo.
- A song with a double whole or longer note cannot be typed in alphaTex: set Beat.Duration and Finish the bar.
- ss-c-edit.js only writes when the old text is there once; a script name reused from an older group runs old edits: give new scripts new names.
- The pre-bash hook also refuses a whole command line that holds one refused part (nothing of it runs) and rg with "../" paths.
- TypeFret keeps the cursor on its beat (overwrite mode): call screen.Cursor.NextBeat() before the next fret in a test.
- alphaTab Staff.Chords has no Count property: use Chords!.Count().

# After brief c47 (lane c, 2027-01-01)
Written in c47 (done if landed): QB13-C09-C01, QB10-C06-C04, QB13-C06-C04, QB12-C01-C07, QB15-C09-C01 (box/wheel and Esc on the score), QB10-C04-C09 step 1 (section names).
## SS-QB15-C09-C01 rest: Esc on the overview strip (Core/Editing/SongOverview.Drag/Release, EditorView overview handlers) and on the notes strip (App/PartPreview.cs OnKeyDown, markDrag). Both files were not in the brief.
## SS-QB10-C04-C09 rest: step 2, chord names on beats with sharing marks given as Beat.Text (read both added notes). Needs Sheets/BeatTextWrap to count only the longest line and a redraw for the 25 mm rule.
## SS-QB12-C01-C07 rest: instrument change inside a MusicXML part (chord names use the staff's one shift; per-bar shifts sit in Loading/MusicXmlConcertKeys.KeysOfStaff); Chord box window explanation (WrittenKeySignature.BothKeys is ready).
## SS-QB13-C06-C04 edge: a joined voice with words but no note in the whole song is still no lane.

# After round 14 (lane c, 2027-01-01)
Done (if landed): QB18-C13-C01, QB6-C08-C01, QB16-C09-C06, QB13-C09-C04, QB15-C01-C03, QB9-C06-C02, QB12-C06-C04, QB13-C15-C02.
## SS-QB9-C08-C07 (rest of it)
- Done: RestCommand.Insert. ToolSearch.Find was gone already. Open: DragMidi.Collect (Export, lane b; tests DragMidiTests ~300-343 move to DragSelection.Collect), point 4 (Batch, Analysis, AudioAddon, App settings view model: other lanes; in Editing: FretRange.Contains, RollPlayOrder EndMilliseconds, ClipboardCommands BeatCount), point 5 (TrackRanges.Describe, HiHatStates.IndexOf to tests; ContrastColours.Over is lane f).
## Traps
- pre-bash hook also refuses: shell writes to a path in a variable, and rg/loops that could read tests' key files (give --glob '*.cs').

# Next group (lane c after round 13, 2027-01-01)
Done in round 13 (if landed): QB-C05-C11, QB10-C05-C02, QB15-C01-C01, QB18-C04-C01, QB11-C07-C01, QB15-C13-C03, QB16-C12-C01, QB16-C08-C03, QB7-C09-C04 (tests only), QB9-C14-C05 (R9-K08-004 and R13-U09-004 only), QB6-C14-C01.
Left of QB9-C14-C05, both in lane d's files: R9-K08-006 (EditorOverview.cs OnRender: track-colour rows at opacity 1, 0.6 only for rows in the note colour; test 8 colours >= 3:1 against the empty cell) and R9-U09-002 (EditorView.xaml.cs OnEditorPropertyChanged: nameof(EditorViewModel.Overview) while model.Overview is not null, instead of SongTitle; source test).

## SS-QB14-C14-C03 (lost mouse capture) - half present
- MusicArea already has LostMouseCapture="OnMusicLostCapture" (EditorView.xaml ~480, .xaml.cs ~1303). BendGraphControl has no OnLostMouseCapture: add (editor.Release(), InvalidateVisual()), OnMouseLeftButtonUp then only ReleaseMouseCapture. Core test: Press with box switch, Drag, Release twice, DragBox null. Check OnMusicRelease only releases the mouse.
## SS-QB6-C07-C02 (Lyrics window bar numbers) - see the block below, still present (ToolField.cs ~129, LyricsTool.cs ~26/90, Lyrics.cs LyricsPlan.Make ~200).
## SS-QB9-C07-C01 (unused parts) - see the block below, still present; needs every lane idle.
## SS-QB14-C12-C04 (tuner, high notes) - looks already built
- Core/Audio/TunerPitch.NormalisedDifference has no 'continue': the first clear valley ends the search and the line after the loop gives 0 below the shortest period. Only check the tests pin null for 1,319, 1,480, 1,760 and 2,500 Hz; add if missing.
## SS-QB15-C13-C08 (Loop off lets the music go on) - present, big
- No EndLoop in Core/Playback (PlaybackEngine.SetLoop ~465). SongPlayer, PlaybackEngine, EditorTransport, EditorViewModel.RestartIfPlaying ~3009 (callers ~2236, ~2880, BackingAudio ~146/167/279). Playback and EditorTransport are lane d's. Tests PlaybackEngineTests. Read the full objective; guide ~1215.

# Next group (lane c after round 12, 2027-01-01)
Done in round 12 (if landed): QB15-C13-C09, QB15-C14-C09, QB17-C09-C02, QB17-C13-C01, QB15-C15-C01, QB12-C05-C01, QB-C15-C09, QB11-C15-C01, QB17-C06-C01.
Looked up for the next group (symbols still there in 99e31189):
- QB-C09-C07: four small: EditorOverlay.EmptyStringHint says "then type a fret" (choose by track/staff), EditorBackups.RestoreQuestion(name) needs both times (App caller EditorViewModel.Backups.cs ~257), bar range in export names (EditorExport), Ctrl box only after drag distance (EditorMouse). Tests EditorOverlayTests, EditorBackupsTests.
- QB9-C12-C01: present (OutputMusic, RemovesDuplicates, NeedsAttention). Batch, Analysis, App: other lanes' folders. Deletion only; one joint step.
- QB6-C07-C02: present (ToolField.MultilineText has no line labels; ToolField and ToolDialog are lane e's).
- QB9-C07-C01: see the blocks below, still open.

# Next group (lane c after round 11, 2026-12-27)
## SS-QB12-C15-C02 (guide: MIDI never split into voices) - present, tiny, guide only
- docs/manual/guide.md ~806 "a MIDI or MusicXML file is never split by itself" -> "Opening a MIDI file already puts overlapping notes into up to four voices; opening a MusicXML file keeps the voices of the file." Add under MIDI to tab that Merge voices into chords brings them together.
## SS-QB6-C07-C02 (Lyrics window bar numbers) - present, medium
- ToolField.MultilineText (ToolField.cs ~129) gets an optional line-label function; ToolDialog shows a narrow scrolling column; LyricsTool (~26) answers from LyricsPlan.Make ('bar 5' / empty). ToolField/ToolDialog were lane e's: ask. Tests: words in bars 1,2,5,6; From bar changed; words left over.
## Notes of earlier rounds
- Round 10 did the arpeggio task, the ten roll tasks (QB18-C10/C11/C13, QB17-C11-C01, QB15-C11-C02, QB6-C11-C01).
- Confirm is now Func<string,string,bool,bool> (question, button, removes); Question/QuestionAbout return (Question, Button, Removes). A fake tool dialog must return null after a No, or the run loops.
- Stamp: build chord works beat by beat in RollChordStamp.ChordBeat (only missing notes are added).

## Older blocks
Paths under src/GuitarProWizard.Core unless named. Search by symbol. Read every added note of a task: they win.

## SS-QB12-C07-C04 (turned stems lost on save) - present, medium, check tasks/done for SS-QB6-C06-B01
- No InvertBeamDirection anywhere in src. Writer step on score.gpif text in Export (GuitarProWriter is in ScoreWriters.cs; Gpif*.cs beside it: lane b's). StemTool.cs ~20 (Stem auto takes it off), CleanUpCommand.cs ~44/49, MoveToVoiceCommand ~114 and CopyVoiceCommand ~219 clear it (voice tools are lane e's). Tests Editing/Stage3/Stage3StemTests.

## SS-QB9-C07-C01 (delete unused parts) - present, big, wide; needs every lane idle
- List in the task. Touches App EditorViewModel (PageUp/PageDown/ScreenLines ~1554, ~3103), EditorTransport, EditorCursor, EditorKeys, EditorPage, EditorSheet, EditorSidePanel, Selection, SongOverview, BendGraph and many tests: split by file groups, only at a joint step.

## SS-QB17-C07-C01 (dead chord names stay in the saved file) - present, medium
- SongSaver.cs BytesFor ~305 (not GuitarProWriter.ToBytes: backups run on another thread): swap in a map with used chords only, restore in finally. Building/ScoreBuilder.cs CreateEmptyStaff ~122 stops copying chords (CarryChords ~62 adds them). One shared 'used by a beat of the staff' rule, also in Sheets/SheetRenderer.RemoveUnusedChordBoxes ~541. SongSaver, Building, Sheets are not lane c's: ask. Tests SongSaverTests, Editing/NewPartTests, Building/ScoreBuilderTests. New track now adds chords to the new staff (lane c, this group).

# Traps
- In the group job filters, Name~ matched no test: use FullyQualifiedName~.
- .First() on an IReadOnlyList fails the build (CA1826): use [0].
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
- Refusal sentences list places as "bar 1, beat 1" (EditorToolbar.PlaceList).
- TabPlanner.ChordSearch: anything added to the memo key must stay constant when its price is 0, or PlaceVoice_ChordsOfEveryNoteOfTheNeck takes 19 s.
- A button with AutomationProperties.Name must have its Content words inside the name (WindowSmallFaultsTests).

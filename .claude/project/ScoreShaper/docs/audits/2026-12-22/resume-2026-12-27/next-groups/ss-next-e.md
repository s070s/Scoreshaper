# Added 2026-12-27 by group 46 (SS-QB-C14-C03 .. SS-QB16-C13-C06, lane e, on c008cde1 plus this group, not committed)
This group: ToolTrial.IsPictureBehind, App.xaml WindowFrame lets a window switch off the frame's scrolling (ScrollViewer.VerticalScrollBarVisibility),
SheetRenderer.ShortNames + SongParts.PrintNames, WrittenKeySignature.NoteShown, Editing/PngResolution.cs, EditorExport.SongsFolderLine, SongCompare.NamesOf.
Left open (other lanes): EditorView.xaml song title without trimming (C14-C03, lane d); DragMidi.Collect and its tests (lane b), RestCommand.Insert (lane c),
the other point 4/5 parts of QB9-C08-C07 (HiHatStates.IndexOf is used by the program now); MIDI selection export says no songs-folder sentence (EditorViewModel.cs);
R3-D12-004 was done before. EditorPrint.cs:108 also draws PNG bytes, only for the printer, so it gets no size mark.
Trap: the pre-bash hook refuses a heredoc into a relative path; write edit scripts with the Write tool.
No further group was prepared (the owner stopped the work here).

# Added 2026-12-27 by group 45 (SS-QB6-C08-C05 .. SS-QB5-C08-C04, lane e, on 923a13bd plus this group, not committed)
This group: RollEditTools.TickScale, EditorSidePanel.SettingsSource + EditorSettings.RecentTimeSignatures, Editing/LaterMusic.cs, ChordBox.OtherBarres,
ToolValues.WithDefaultsForHiddenFaults, ToolDialog.ShowsFirstFault, ChordFingering.Spoken, TemplateStore.PlainName, "Selection to new song".
Left open (lane c / d): RhythmCommand's "other tracks did not" sentence, BendCurve.cs:69 and ChangeDurationCommand.cs:27 "(960 = one beat)",
PasteCommand writes over a mark without a name and Undo loses it (ClipboardCommands ~:807-825), Go to line keeps its red line (EditorViewModel).
Traps: the launching session may correct your files while your job waits. New files written by Write are LF; the format step turns them to CRLF.

Next group, presence checked on 923a13bd plus this group (rg only; read each task file first):
## SS-QB14-C14-C03 - half done: MusicArea has LostMouseCapture (EditorView.xaml:480); BendGraphControl.cs has no OnLostMouseCapture. Core test: Release twice leaves DragBox null.
## SS-QB7-C03-B07, SS-QB13-C09-C05, SS-QB8-C09-C02, SS-QB12-C06-C04, SS-QB13-C07-C01: paragraphs below still stand.

# Added 2026-12-27 by group SS-QB7-C07-C04 .. SS-QB-C16-C06 (lane e, on 232b37d1 plus this group, not committed)
Seen, not mine: Stage3PickupTests.ALongerNoteTypedInAPickup (sixteenths 4, both rows) fails on 232b37d1 without this group (bar 1 is 3840 ticks, not 960); NoteEntry is lane c.
This group: EditorSidePanel.WrittenKeyText, EditorTool.Check (asked in ToolRunner.IsConfirmed), DeleteTrackCommand.Problem, PickupBarCommand.Problem,
ProblemOfSave (CustomScaleStore, KitStore), Editing/DeleteQuestions.cs, App/TypedList.cs (every list that can be typed in), KeySpelling.NameWithOctave,
DrumKit.PieceOfWords / ChoiceWordOf, ChordToken.RowName.
Left open: SS-QB15-C14-C01 part R15-S02-003 (the tuplet box judges at Enter/leave/pick: PianoRollViewModel.Mouse.cs GridTupletText, lane d; sentence from a
GridTuplet method beside CustomTuplet.Problem). SS-QB10-C09-C05 rest: SetPitchCommand texts in PitchCommands.cs ~:264-361 (lane c), PianoRoll places
(PianoRollViewModel PitchName, RollNotePainter ~:516, RollGestures ~:804, RollOutOfScale ~:13, LayoutPlanner Describe; lane d): use KeySpelling.NameWithOctave.
When SS-QB6-C09-C11 is built its time signature box uses TypedList (TypedListTests refuses "IsEditable" anywhere else).

Next group, checked on 232b37d1 plus this group (notes of B07, C09-C02, C06-C04 not reread):
## SS-QB7-C03-B07 build 1 - present: no TrackNames class in Core. New Core/Music/TrackNames.cs Shown(score), worked out once: "Name (track 2)" for equal names
(trim, ignore case), "Track 2" for an empty one, number = SongTrackNumbers.Of, a split copy with 0 uses Index+1; never "3: Name". Readers for build 1:
Pitch/Repitcher (~:40, :124, :130, :253), PitchVerifier (~:91, :115, :144), PitchPlanner (~:140), StringPlacer (name handed in), Batch/SongProcessor,
Library/SongFacts ~:65, Validation/OutputValidator ~:44, Tracks/OutputFileGroups ~:72, Export/TextTabWriter ~:92, Editing/VoiceFlow ~:348, TuningCommands,
Building/OptionalContentFilter ~:68 (several are lane b). Tests: three equal names, also after Keep tracks left the first out; SongFacts line; Tracks column;
different names give today's texts.
## SS-QB8-C09-C02 - present: EditorScreen partNotes ~:222, added ~:358, taken ~:244; not emptied on Undo / Withdraw / Redo; the key path (EditorViewModel
RunKeyRow ~:964) does not call ShowPartNotes (menu path does, ~:1138, :1346). EditorScreen and EditorViewModel are lane d. Tests Stage3PartsTests, ToolTrialTests.
## SS-QB12-C06-C04 rest - present: ClipboardCommands ~:1053 and CheckTracks say "Track N"; RollOperations.Tracks too. After B07 build 1 (TrackNames).
# Added 2026-12-27 by group QB16-C03-C01 .. QB10-C09-C08 (lane e, on e1d732ef plus this group, not committed)
This group: BarInfo pickup rule, NoteEvent.IsMuted (computed), TempoChangesWindowState.StartRow, DoneText style in App.xaml with ShowProblem/ShowDone per window,
SongTemplates.RememberedName, InstrumentNames = InstrumentFamilies.SoundNames. Left open: preset window done line and red line (lane f), SongCheckWindow heading announce,
counts with invariant culture (SongLookups, Midi files), OnDpiChanged in EditorView/PianoRollView (lane d), R17-W22-005 windows outside lane e (Export, AudioExport, preset name, Go to, DialogWindow).
Traps: sed -i in Git Bash turns CRLF into LF (use a node script); rg -h is help (use -I).

Next group, checked on e1d732ef (notes of each task not all reread):
## SS-QB13-C07-C01 - present: ConcertKeyFixer.Fix (Loading, lane b) copies no staff-0 DisplayTranspositionPitch to the other staves. Only .gp/.gpx. Block (K) of SS-QB11-C01-C02.
## SS-QB14-C04-C04 - present: no step tunes an unused 0 string (ScoreReader block G, before the capo below 0; CapoFixer.cs:32 shows the Tuning construction). Lane b.
## SS-QB18-C11-C03 - present: RollChordStamp.BuildChordOn ~:136-175 removes the selected note and adds all chord notes, without looking at the beat's other notes.
PianoRoll (lane d). Fill per beat: skip pitches that stand, move standing notes to the chord shape's string, StaffPitch.ChooseStrings for the rest; StampEdit uses it.
## SS-QB9-C08-C03 - present (not rechecked line by line): TrackColourStore.Load :66, TrackRangeStore.Load :60, PartStore.Load :126, BackingAudioStore.Load :131 check the outer list only;
TemplateStore.ReadTracks :129 uses ScoreReader.Load(File.ReadAllBytes) - use SongProcessor.ReadScore(ScoreReader.ReadSongFile(path), [], out _). One table test;
also PitchRangeTests, TrackColourTests, Stage3PartsTests, BackingAudioStoreTests.
# Added 2026-12-27 by group QB-C08-C05 .. QB9-C05-C03 (lane e, on 92085d09 plus this group, not committed)
This group: ToolField old-word table + saved keys in ToolLibrary (ISavedToolItems.LoadedSentence), TuningStore.IsBuiltIn(name, count), NoteFilter.TechniquesOfExactCurve,
TempoRepeats in TempoTool.cs (TempoCommand repeatedTempo), Duplicates/PrintedWords.cs (wired in SongPlanner), Counts.WithArticle reads numbers ("an 11:8").
Left for lane c files: EditorTools.cs comments (CopyTrack "never a new drum track", "Drum tracks ... refused", swing "0 to 66 percent" -> SwingMarks, bend kinds -> GuitarBendKind.All),
NewTrackCommand/ToolRunner comments, EditorView.xaml "Go to box: always a bar number" (-> "Bar number or section"), ReplaceTupletCommand:55 "for a {n} in {m} tuplet" (Counts.WithArticle).
Traps: hook also blocks ls -R (use eza -T), wc (rg -c ''), relative redirects; a blocked command runs none of its parts.

Next group, checked on 92085d09 (notes of each task not reread; read them first):
## SS-QB17-C02-C01 - present: Batch/SongProcessor.SheetHeadingFor ~:1010-1035 (lane b) takes MainSignature of the whole song. SS-QB16-C05-B04 (shared key rule) is done.

# Added 2026-12-27 by group QB14-C05-C04 .. QB10-C17-C01 (lane e, on e31c447a plus this group, not committed)
This group: OstinatoTool.BarMotif takes the whole first bar (Polymeter passes other voices to WritePatternCommand), Compare without repeats, SongCheck counts empty space,
ChordBoxWindowState.FillFromName returns EditResult, TuningWindowState.ListedName, IRollViewHost.MetronomeVolumePercent + RollViewTools.StartMetronomeVolume,
CustomScaleStore.UnsavedNotesSentence, PatternLibraryTool.MissingName, ISavedToolItems.ProblemOfChange, AddTrackChoices.IndexOfTuning, ready strums/arpeggios hold
every setting, Counts.WithArticle / DrumWithArticle (one line each in DrumHitCommands, PercussionPaneViewModel, RollOperationSupport).
Trap: the pre-bash hook refuses every shell redirection into a repo AND relative redirects in <temp>; a refused command writes none of its heredocs. Write scratch with the Write tool.

## SS-QB5-C17-C03 (names that differ in capitals) - present
- SettingsStore preset dictionary (Core/Settings, lane d) + MainViewModel.TrySavePreset :326 / RenameSavedPreset :359. TuningStore and CustomScaleStore already use OrdinalIgnoreCase (NoTunings / NoScales): check Save keeps the NEW spelling (dictionary indexer keeps the old key: remove first).
- Tests: 'my riffs' over 'My riffs' leaves one, new spelling; 'custom' refused; a file with both loads two.

# Added 2026-12-27 by group QB10-C06-B01 .. QB17-C05-C03 (lane e, on 8e942170 plus this group, not committed)
This group: sound check of a tuning change asks TieStart; SongCompare pairs cut names; DrumSounds.WholeSongPitchOf (MusicReader.Read countsDrumPairsAsOne);
Tunings.IsBass also 4/5 low strings, TargetFor/NamedFor take highestString; GeneratorSpan.OtherBeats/ReplacedBy/OtherVoicesSentence, WritePatternCommand(replaced);
PickupTool.Preview. Left open: PolymeterTool (lane c) does not pass ReplacedBy to WritePatternCommand (:72), nor say the sentence in Run/Preview.

# Added 2026-12-27 by group QB9-C03-C03 .. QB7-C16-C01 (lane e, on 656b3bf9 plus this group, not committed)
This group: StringPlacer.NaturalAgain (+ node 31/fret 3), ChordShapes counts fingers, new Pitch/ChordReach.cs (chords out of reach),
SongCheckProblem.BeatIndex/BeatNumber/NoteString, KeyFinder.PercentOf, InstrumentFamilies.OfNameAndSound.

# Added 2026-12-27 by group SS-QB7-C03-C02 .. SS-QB-C09-C03 (lane e, on 753c45d6 plus this group, not committed)
This group: StringPlacer keeps natural harmonics natural (ArtificialHarmonicsSentence), ChordShapes.FindEasiest (keeps only the 30 shown), ChordNames.CannotMove/NotMovedSentence,
Tunings.HighestStringNumber (12) and BassTunings, ScaleText.StepChoices, ChordLabel drops the inversion slash on Drop 2/3.
Left open: PianoRoll WrongBars still uses screen.LengthProblems (red on allowed short bars in the roll, lane d).

## SS-QB8-C02-B01 (note in a removed track fails the song) - present; needs the owner's yes
- SongProcessor.ChangePitch ~:455 works on the whole song before ApplyBeforeSplitOperations ~:592. Set of not-needed tracks in PitchPlan, read by PitchPlanner.PlanRetune ~:120, Repitcher.Apply, PitchVerifier, OtherWay. Its note R15-S25-003: "This narrows an owner rule and needs the yes of the owner"; without it only the guide changes. After SS-QB7-C03-B08.

# Added 2026-12-27 by group QB6-C07-C04 .. QB13-C06-C01 (lane e, on fbe54fa1 plus this group, not committed)
This group: SongCompare matches bars (BarDifference.FirstBar/SecondBar/Words, SongComparison.Links), SetTuningCommand refuses without a question when Keep the frets
cannot work, TuningWindowState keeps taken strings, Merge as voices has Keep / Add as voices, sync marks move (BarRebuild.SetSyncPoints, MovedMarks, PickupTool).
Left open: names instead of numbers in ClipboardCommands.CheckTracks and RollOperations.Tracks (~:69, ~:128), part of SS-QB12-C06-C04 (other lanes' files).
Trap: the pre-bash hook refuses the whole command when a search path holds ".."; a heredoc in that command is then not written either.

## SS-QB11-C09-C04 (MusicXML bar rules) - present: nothing clears Bar.BarNumberDisplay (rg: only song level). ScoreReader block K (lane b). Test in LoadFixTests.

# Added 2026-12-27 by group SS-QB7-C06-C03 .. SS-QB10-C06-C05 (lane e, on 9aacdf8a plus this group, not committed)
This group: new Editing/ShiftedChordNames.cs (moves chord names, undo; Tracks/MovedChordNames.cs is another class), ChordNames.RootClass, StringPlacer.FindStuckNotes, staffIndex on SetTuningCommand / SetCapoCommand /
TuningWindowState, RefretCommand knows Let ring (strings list is the same for every moment; a taken string has an unreachable open pitch).
Trap: alphaTex `{ch "Am"}` without a `\chord` line gives no chord; name a beat with ChordNaming.IdFor in the test.

# Added 2026-12-27 by the group QB16-C06-B01 .. QB-C06-C03 (lane e, on c1efd8bb plus this group, not committed)
This group: PickupBarCommand (stand-in voices, tuplet refusal, rests in front), new Editing/SharedStrings.cs (two voices on one string), Tracks/MovedPedals.cs,
TrackLayout.ShiftUnder, ChordBoxTuning.IsDrawnForOtherStrings, InstrumentSetup.WrittenShift. HeldRunMarks.IsKept is internal now.
SS-QB5-C06-C02 is done in this group too: TrackLayout.ShowsShapes is the one rule for "staff shows the hand's shapes"; SetNotationAtCapoCommand is deleted.
Trap: a new Beat has DisplayDuration 0 until the bar is finished; call UpdateDurations() before anything measures the voice.

# Added 2026-12-27 by the group QB13-C05-C02 .. QB15-C06-C02 (lane e, on 1b57982e plus this group, not committed)
Older paragraph to take along: SS-QB-C05-C07 (below, still valid). This group added: TrackLayout.RenameTunings, Stage3Mark.TipWords,
JumpTool.FollowBar (connected as `Following` of the "jump" tool in EditorTools.cs), StaffNamesCommand(null = keep names).

# Added 2026-12-27 by the group QB13-C06-B02 .. QB14-C06-C02 (on 5a2e1c98 plus this group, not committed)
This group: KeptLinks (Editing/GuitarProLinks.cs: take before, TakeOffParted after finishing), HeldRunMarks.TakeStandIns/PlaceIn, SlurCommand.OverHeldBeats,
DuplicateTrackCommand.CopyShownStaves/CopyClef, DrumVariantCommand.IsAddedPiece, RepeatSnapshot compares (kind, bar), PickupBarCommand takes rests off the front.

# Added 2026-12-27 by group QB13-C06-B01 (on bb6b9d57 plus this group, not committed)
This group: new Editing/HeldRunMarks.cs (marks of rests over a run of bars: Take / Place / PlaceInPickup / Undo), used by TimeSignatureCommand, ArrangeIntoBarsCommand, RepeatSelectedCommand, PickupBarCommand; WritePatternCommand.NoNotes; SetStavesCommand puts bass clefs of a new upper staff to treble. Trap: the pre-bash hook refuses recursive grep and any search path with "..": use rg with a path inside the lane.

# Added 2026-12-27 by group QB18-C05-B01 (on d35b6792 plus this group, not committed)
This group: PatternStep.EntryAt(index), StepNote.StringFromHighest/OpenPitch; SplitBarCommand now reads beat places with TupletTime.WrittenSpan; BarRebuild.MovePedal undo keeps the order. SongCheck tuplet rule was repaired before (tests only).

## For SS-QB7-C01-C01 (texts switch, R7-H02-003): QB-C01-C05's note asked to build it in the same step; NOT built.

## SS-QB-C17-C09 (leftover card texts, Failed view stays, large-run key, gone watch songs)
- All still there. ShowEmptySession (Watch.cs ~:106) does not clear RunSizeNotice; StopWatching leaves "Starting…"; PrepareForRun (Run.cs ~:1022) keeps ChosenChip/ResultSearch; SettingsKey (RunSize.cs ~:94) serialises everything; Watch.cs ProcessWaitingSongsAsync ~:180 does not drop missing files; BatchProcessor.AddNotices gives "No songs found" also with onlyFiles.
- Read ALL guidance notes of the task: one method that empties the page (R8-J08-002: PrepareForRun calls it only for user runs; watch batches keep table, chips, selection), ShowEmptySession resets chip and search (R10-L26-004), MoveChosenSongsAsync skips picked files that are gone with a notice and does not record them in movedKeyChoices (R10-L26-007), EmptyTableText choice into Core beside ResultFilter (R12-U09-003), card text rule into RunInfoTexts; OnIsWatchingChanged calls ShowExpectedTime (FrontPage.cs ~:422).
- Tests: RunInfoTextsTests cases; settings-key method next to PersonalSettings (SeenTips/Look/Sound/MidiInput/RecentSongs keep it, BarsPerPart changes it); BatchProcessorTests onlyFiles that is gone has no notice; EmptyTableText four cases. Large; do it first of the big ones.
Checked again: names hold (ShowEmptySession Watch.cs:106, ProcessWaitingSongsAsync :180, SettingsKey RunSize.cs:95, PrepareForRun Run.cs:1037).

## SS-QB-C02-C11 (accents in search/order; drag from a Preview; concert-pitch sentence; catalogue sort values)
- All four still there: ResultFilter.FitsSearch ~:83 and EditorFiles ~:41 OrdinalIgnoreCase; CatalogWriter :120 data-sort only for Length, page script :178 toLowerCase; no IgnoreNonSpace anywhere.
- Note R15-S28-006: each finding its own commit, R1-U10-010 is two (very large; comparer + Demo order alone is one job). Do the three small ones first: B16-002 (data-sort for Key fit and Tempo), B09-004 (ResultSentences.Notation gets a concert flag, SettingsTexts.ResultNotation, guide), VC17-001 (flag on Export.DragJob = lane b folder Core/Export: DragSelection; check it is free; test in DragSelectionTests).
- Search helper users also in Core/Editing (EditorGoTo.FindSection, PatternLibraryStore.Search, ScaleText.Matching, AddTrackChoices) = lanes c/d: check.
- Trap: C17-C12 wants its word search inside this helper: build the helper first.

## SS-QB-C02-C16 (second run with Skip builds every part)
- Still there: PartWriter.Write builds before WriteFiles asks ResolveConflicts.
- Note R12-VN20-005 wants a MEASURE first: command line, each way twice (second time counts), build only when Skip run > 1.25 x Preview, else write both times into the task and close. A helper must not write in the .claude/project folder: report the times. Needs a Release/Debug CLI run over a folder in a job of its own. Large if built.

## SS-QB-C17-C15 (count in background, memory clean-up, watch seed)
- R1-C17-019 looks DONE already: MainViewModel.Run.cs CountResultsAsync runs OutputCleaner.Plan in Task.Run with "Counting the results…" and Stop (from C04-A02). Compare with task text only.
- Still there: ReleaseRunMemory in the finally of every run (Run.cs ~:950); Seed on the window thread (Watch.cs ~:84).
- Repair: Core rule (songs made, from watching, sound playing) >= 200; wait while the Editor or results page plays (R14-U05-001; Editor side is EditorViewModel, check the lane). Seed: take savedFiles into a local before ShowEmptySession, Task.Run, await in ProcessWaitingSongsAsync after waitingSongs.UnionWith, re-check watching/session/IsRunning (R10-VL26-001). Keep File.Exists.
- Tests: WatchTests + WatchBatchTests; clean-up rule including "asks once after the stop".

## SS-QB-C16-C02 (README names, "does not save, export or print", support address)
- Part R1-C16-006 says "Ask the owner" (address everywhere or comments only): an open owner question, so that part cannot be decided by a helper; report it. The rest is words plus ProductInfo.DemoLimitsLine (~:24), EditorSaving.DemoLine (~:40), EditorMenuBar.DemoDoesNotSaveReason; ProductInfoTests.
- Test: every preset name stands in README.md; each Demo text contains "export" and "print".
- Trap: EditorViewModel tests may pin the lines (rg).

## SS-QB-C16-B01
SS-QB-C16-B01 goes back: WPF's THIRD-PARTY-NOTICES.TXT is not on this PC (windowsdesktop runtime and ref packs hold only LICENSE; the one in sdk\*\Sdks\Microsoft.NET.Sdk.WindowsDesktop is the build task's, only zlib and Json.NET). .NET's and SkiaSharp's are in the NuGet folder. It needs the dotnet/wpf file downloaded once.

## SS-QB-C15-C16 (error endings, help heading)
- ErrorText.Describe/Reason (Core/Help/ErrorText.cs ~:29) default TryAgainOrChooseFolder: make the next step required, two named choices; eleven callers in the finding get support ending, folder writers keep folder. Many callers in several lanes: rg "ErrorText\.(Describe|Reason)\(" first; a required argument touches every lane's files, so probably wait until the others are done.
- HelpPage.cs: count lines of the pending block (StartPending 1, AddToPending +1), heading only when 1. Test Help/HelpPageTests.

Trap from this group: alphaTab saves the groups IN FORCE wherever they differ from the bar before (so a deleted bar loses nothing), and new rules get their id only from MasterBar.Finish(map); Editing/BeamGroups.cs does that, use it for any new bar or time signature.

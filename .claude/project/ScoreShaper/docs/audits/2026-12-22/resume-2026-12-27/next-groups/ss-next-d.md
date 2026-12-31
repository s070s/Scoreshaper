## SS-d51 (stopped by the owner): not begun, with what was learned. Done in d51: C12-C06, C12-C16, C09-C01, QB8-C09-C02, QB10-C14-C05, QB13-C13-C04, QB16-C14-C04 (Follow only)
- Ready-made edits, NOT applied, in ss-d51-3.js (entries [file, old, new] for ss-d-edit.js): QB11-C12-C01 (MidiDeviceNames + midiInMessage 0x080D/0x080C; tests in MidiInputTests still to write), QB14-C12-C09, QB14-C12-C06 (BackingWaveform.Heights), QB15-C14-C04 (EditorKeys.PassesWhileOpening, since Core/Help is lane f's), QB5-C08-C05 (ShownChange, BackupTick, EditorCloseGuard.AgreeLeaving). Its songs-list entries are applied already: take only the others, and read each against the code. ShownChange record and the BackupTick enum: declare the enum too (the spec forgot it).
- QB14-C12-C09: the MIDI sentences and the guide's page names are right already; left: SampledSynth.cs:25, AudioContract.cs:97, "front page" in guide:31, QUICK-START x2, itch-install, STORE-LISTING 209 and 334.
- QB16-C14-C04 rest (R16-T14-007): ToolDialog.xaml.cs MakeNumber buttons Focusable=false, WithRollButton focus the seed box after a click.
- QB13-C13-C04 rest: Export selection MIDI (RollMidiExportTool) does not read the list again.
- QB16-C14-C05 rest: partial void OnGoToTextChanged(string value) => GoToMessage = ""; in EditorViewModel.cs.
- QB16-C09-C03: not looked at.

## Next group, prepared during SS-d50 (read only; "present" = seen with rg in code of a8492b8d; read each task file whole, notes too)

Older blocks below already hold: SS-QB5-C08-C05, SS-QB-C09-C01, SS-QB-C12-C06, SS-QB15-C13-C03, SS-QB15-C13-C09, SS-QB15-C14-C09, SS-QB11-C12-C01, SS-QB14-C12-C09.
- SS-QB-C09-C01 (add to the old line), present: EditorScreen.cs:116 saves TrackColours at once (SongSaver.cs:179 saves on a save). Note R10-L24-001 wins: keep the Track list as at opening/save, save at once only when equal; a restored backup counts as not equal. Test in the colour store tests.
- SS-QB17-C09-C02 (roll tools stop the music), present: no RunFromRoll / RunRollMenu / OpenedWindow anywhere. EditorViewModel.PianoRoll.cs one method (play state + History.SongRevision, PlayAgainIfWasPlaying when changed and no window), RunTool/RunToolAtBar/RunRollTool, IPianoRollHost.RunRollMenu; ToolRunner.OpenedWindow. Pin with AppSource; SongRevision rule in Core if possible.
- SS-QB11-C12-C02 (.m4a), present: App/Sound/BackingAudioFile.cs:59 Endings wav/mp3/flac. Make AudioChoice's list public and use it; guide; after SS-QB-C12-C06. Tests BackingAudioFileTests (needs Media Foundation).
- SS-QB14-C09-C05 (multi-bar rests shorten the page), EditorPage.DrawWindow/ProbeLines + MultiBarRestRuns.Runs, EditorScreen.EnsureWindow/CountCollapsedBars/OpenRunOfCursor; drawing test with a long rest. Big: take alone.
- SS-QB14-C12-C06 (quiet recording flat), present: App/EditorWaveform.cs:31 QuietLevel 0.01 absolute. New method in BackingWaveform (99th percentile of bins >= 0.0001, unchanged when that is >= 0.5), tests with 200 bins; with SS-QB-C12-B17.
- SS-QB8-C09-C02 (part sentence after undo/redo), present: EditorScreen partNotes (:222, taken :244, added :358). Clear in Undo/Redo/Withdraw, ShowPartNotes after PressKey and appended to the message. Stage3PartsTests, ToolTrialTests.
- SS-QB16-C09-C03 (tempo marks not clickable), EditorPage.cs FieldRegions (:744, call :555). Read the whole objective (width from the drawing font, mark inside a bar opens Tools > Tempo changes). Big.
- SS-QB16-C14-C04 (Follow jumps the row), present: EditorView.xaml:321 Visibility on Follow; use IsEnabled + ShowOnDisabled; ToolDialog.xaml.cs MakeNumber :175 buttons Focusable=false, WithRollButton :141 focus the box. XAML text test; rg the Follow element in tests first.
- SS-QB10-C14-C05 (music plays on while another song is read), present: EditorViewModel.OpenPath sets IsOpening at :1410 with no pause; PauseWhenHidden :2760 (rename to fit both). AppSource test for the order question, pause, reading.
- SS-QB6-C13-C04 (Print/Export with a part shown): note says SS-QB-C18-C11 has the first-ticks choice already (EditorViewModel.Export.cs:43 passes onScreen); only compare, add the hidden-tracks line, guide, tests.
- SS-QB10-C13-C02 (audio export name), present: EditorViewModel.Export.cs:190 SuggestedName(songName) (songName = title). Note R13-P25-005: method in Core EditorAudioExport (path, title, bars); ExportAudioStartTests, AudioExportTests, Stage3ExportTests. TakenQuestion changed in d50.
- SS-QB15-C14-C04 (keys under the opening cover), present: EditorView.xaml.cs:1751 takes every key while IsOpening. Core function beside AppKeys (group Everywhere + ShortcutsSecondKey, Alt+F4, Alt+Space pass); F6 to the song search box.

## Next group, prepared during SS-d49 (read only; "present" = seen in code; read each task file whole, its notes too)

- SS-QB5-C08-C05, SS-QB6-C07-C02, SS-QB18-C13-C04, SS-QB15-C13-C03, SS-QB13-C12-C04, SS-QB13-C13-C05: plans in the older sections below (their code was not touched by d49, except that lines in EditorViewModel.cs moved).
- SS-QB15-C13-C09 (roll menu by key opens outside the grid), present: PianoRollViewModel.Clipboard.cs:164 OpenMenuByKey. Core function in RollViewport (point in, visible point out), x in KeyColumnWidth..grid right, y in RulerHeight..grid bottom, Math.Max for a tiny area. Tests: left, right, above, below, height 0.
- SS-QB15-C14-C09 (held tool stays on when Shift goes first), present: PianoRollView.xaml.cs:223 OnRollKeyUp looks the row up with shift:false. Keep the key name beside heldTool (PianoRollViewModel.Mouse.cs:33, set near Keys.cs:233), end in ReleaseHeldTool (Keys.cs:160). Put the rule into Core or pin by AppSource.
- SS-QB-C12-C06 (held audio file says damaged), present: App/Sound/BackingAudioFile.cs Open :105 catches COMException only. The test project cannot reference the App: put "try File.OpenRead, which sentence" into Core.
- SS-QB-C12-C16 (loading sentence stays; wrong microphone sentence), present: SoundViewModel.cs:119 ignores "". MicrophoneListener.cs:77 gives NoMicrophone for every code; TunerWindow.xaml.cs:72/94 "No microphone" big text. Small Core functions.
- SS-QB-C09-C01 (track colour saved before the track order): find the save calls of TrackColourStore / TrackRangeStore / PartStore.
- SS-QB11-C12-C01 (two equal MIDI keyboards): App/Sound/WindowsMidiInput.ListDevices :60, Core/Playback/MidiInputDeviceList, MidiInputHub :93 and :148. Tests MidiInputTests.
- SS-QB14-C12-C09 (wrong page names in sentences): six messages, guide, release texts, MainViewModel.FrontPage.cs (lane f). After SS-QB-C13-C02 (MIDI sentences).

## Traps (d49)
- Trap (d50): ISaveSteps.PickSavePath and IFileQuestions.OpenSongHasChanges have test fakes; a red run after an interface change needs stubs (ss-d-stubs.js shows how: old file from git show HEAD plus the new names).
- PianoRollPlaybackTests pins "atCursor: again.AtCursor, startsAgain: true);": keep these two last in the Play call of PlayAgain.
- EditorTransportTests counts "PlayFromNewPlace();" in EditorViewModel.cs (6).
- ss-d-edit.js goes on after a FAIL and has already written the other items: a second run of the same items adds text twice where the old text is part of the new one.
- The pre-bash hook also blocks shell writes into Temp\claude by heredoc: use the Write tool.

## Next group, prepared during SS-d48 (read only; "present" = seen in the code; read each task file whole)

- SS-QB5-C08-C05 (shown change at shutdown/backup), present: MainWindow.xaml.cs:1147 OnSessionEnding remembers nothing (lane f's file). ToolTrial.TakeBackShown() :72 exists; EditorScreen has no hook (set by ToolTrial and KitMapWindowState, cleared on Keep/Commit/Cancel; ConfirmLeave calls it first). Rule "copy / none / remove this session's copies" beside EditorBackups.IsDue (:105), used in EditorViewModel.Backups.cs:77; "leaving agreed" rule in Core, then public method around ForgetBackups. Tests: Core only (hook, Keep, the rule).
- SS-QB12-C15-C01 (roll keeps no touched loudness), present: PlanAddition copies the note before (Core/Editing/PianoRoll/RollChangeCommand.cs, check ownership). Second field on RollNoteChange; tests are listed in the objective.
- SS-QB18-C13-C04 (roll jumps on faint note/name; empty track zoom), present: PianoRollViewModel.CenterOnCursor :557 FitTo when the track has no notes; ActivateTrackFromRoll = GoToTrack(scrollsRoll:false) (PianoRoll.cs:504). Rows rule beside RollFollow.

## Next group, prepared during the lane-d group of 27 December night (read only; read each task file whole)

### SS-QB9-C10-C06 (chop triplets, Alt drag of drum hits, point drag jumps; big) - all three still there
- Chop: RollOperations.Rhythm.cs:20 Chop passes only (stepTicks, tripletGrid) from TripletPartsOf (:55, looks at all notes together). LayoutPlanner.FindTupletCells :687, GridTupletIsWritable :755, GridCells :759.
  Plan: groups per cut note (3 parts: one group of three from the note's start; 6: two; 12: four), only for a plain undotted value written as long as it sounds (note R10-L25-009; group place value plain). RollChangeCommand hands them to LayoutPlanner; add after the kept cells when inside one bar, no overlap, NotesFillExactly.
  Tests (PianoRollRhythmGraceTests style): quarter on 2nd eighth /3, on 2nd 1/16 /6, 2nd 1/32 /12, half on beat 2 /3, half on 2nd eighth /6, 7/8 bar, two notes with different starts, chord, dotted quarter /3 and dotted half /6 (no tuplet), quarter + dotted quarter together; every new beat 3:2, bar full, one undo same bytes.
- Alt drag: RollGestures.cs:583 SnappedMoveTicks returns raw on Alt before SnapsNow. Raw only when Alt and pressedRows is null (SnapsNow is RollGestureResults.cs:7).
- Point drag: RollGestures.Point.cs:66 UpdateCurveDrag takes the mouse height, :87 DraggedTick snaps the mouse place. Keep press x and y; tick unchanged until moved sideways (the lock of SnappedMoveTicks in one helper), height = old value + rows moved, then snap.
- RollFeedback.HeardTick is newer than the task: do not drop it. Gesture test traps below.

### SS-QB6-C07-C02 (verse boxes show no bar numbers) - still there
- LyricsTool.cs:26 plain ToolField.MultilineText; ToolDialog.xaml.cs:150 builds the box. Optional Func on the field giving one label per line (bar of the first syllable from LyricsPlan.Make for the typed text, "" when no note); ToolDialog shows a narrow column left of the box that scrolls with it; numbers never become words. ToolField.cs and ToolDialog* were lane e's: check.
- Tests (Core): words in bars 1, 2, 5, 6; after a change of From bar; words left over.

### SS-QB-C02-C11 (rest only; see the last note in the task) - still there
- Plain Contains/Equals: EditorGoTo.cs:54-56 (FindSection; do with R6-U09-005 and R7-U09-003), PatternLibraryStore.cs:85, Settings/PresetSearch, ScaleText.cs:69. Use Core/Library/ShownText.Contains; tests ρεφρεν/Ρεφρέν, cafe/Café.
- Also: order of the results table, choice of songs of a Demo run (R15-S28-006, three places), results marked out of date when Concert pitch changes (R2-B09-004). Several files are other lanes': check.

### SS-QB10-C18-C02 (notices push the table away) - still there
- MainWindow.xaml:474 RunArea: notices StackPanel without a ScrollViewer; MainWindow.xaml.cs:238 and :357 CompactCardMinHeight (rename; used at :381 too). Name the StackPanel (ArrangeBars goes through panels). Note R11-VM21-007: wheel handed to ContentScroll while ScrollableHeight is 0. MainWindow is another lane's.

## Older, still open
### SS-QB-C17-C15 (Delete results plan, memory clean-up, Seed off the window thread)
- R1-C17-019: MainViewModel.Run.cs already runs OutputCleaner.Plan in Task.Run (note R15-S28-004: compare only). ReleaseRunMemory runs after every run; rule into Core, wait while sound plays (R14-U05-001). Watch.cs watchSession.Seed still on the window thread; notes R10-VL26-001. Run WatchTests, WatchBatchTests.
### SS-QB7-C03-B07 (same track names): when done, TrackChoice.SpokenName and RollTrackItem.SpokenName (TrackStripWords.SpokenName) must get the shown name, as must the pan and mute names.
### SS-QB15-C13-C03 (edge scrolling for all drags; big; after SS-QB-C13-B17)
Left for others: SS-QB13-C12-C04 and SS-QB13-C13-C05 (todo) must call NoticeNames.WithName(sentence, fileName) in the functions that put a file name in front.

## Traps
- A new parameter name must not be one that a local or foreach variable in the method already uses (PreviewRunMidi has `var (tick, ...)`: CS0136 cost a run).
- A removed or renamed method: rg it in tests/ too (BarStartSeconds is gone, BarTimes replaces it; BackingAudioAdoptTests used it: cost a run).
- ss-queue.sh: give both filters inline; a failed $(cat ...) queues an empty job.
- A test namespace GuitarProWizard.Tests.Settings breaks the build (older tests use a member called Settings): use SettingsChecks. A new view-model property: rg all partials.
- PitchSelect sorts by bar and start in the bar (earliest in time), Selection.ItemsInMusicOrder by track first: do not swap one for the other.
- Gesture tests: the rig is 400 high, pitches under about 46 are below the grid (use 3.5, not 3.6).
- Gesture tests behind the song end: set View.ScrollTick (for example to the last bar's start), or the click is outside the view.
- alphaTex refuses {tu 13}: write the pair, {tu (13 8)}.
- A gesture move under a few pixels is a click: set View.BeatWidth wide (384) for drags of a few ticks.
- alphaTex: a global \tuning goes before the " . "; per track it follows \track "A".
- Never run rg with a relative ".." path, and never rg/grep a whole tree with "../": the pre-bash hook blocks it (also "grep -r"). The hook also blocks wc, heredocs that write into a repo, shell variables in redirect targets (write the /tmp/claude path out) and cd into the temp folder with a redirect.
- The light-tidying reach is RollTake.TidyReachTicks (not on RecordedNote); RollTakeBars.Move carries it over.
- alphaTex and MusicXML drum tracks have a SHORT drum list; a test that needs the app's list appends KitMapWindowTests.OpenNewDrums().Score.Tracks[1].PercussionArticulations.
- Never "python -" with an empty heredoc. sed -i on a CRLF file may change line ends.
- Exact replacements in repo files: node C:/Users/GS/AppData/Local/Temp/claude/ss-d-edit.js <full path of spec.js> (keeps CRLF); append into a class: ss-d-append.js <spec.js>.
- A test cannot see App code: pin it with AppSource.File/Method. EditorMenuState is a positional record: add new members last with a default.
- CursorPlace has the active voice (last member, Voice). RollGrid counts behind the song end in bars of the last bar's length.
- App windows: a new XAML attribute breaks older tests that pin the whole element: rg the tests for the element first. A button's fixed name must hold its words (WindowSmallFaultsTests.TheNameOfAButton_HoldsItsWords); a window with a field must set a first focus (same class).
- The App handles a button's Enter/Space in the button itself: AddHandler(KeyDownEvent, ..., handledEventsToo: true) hears it after the command.

- Trap: a test with [Collection(AlphaTabCollection.Name)] needs `using GuitarProWizard.Tests.Tracks;`; `.First()` on an IReadOnlyList is a build error (CA1826).

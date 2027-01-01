## Left over by SS-d54
- SS-QB-C14-C06 rest (R1-U09-010): View menu lines Snap to grid, Scale lock, Degrees, Chord preview (EditorMenuBar View menu, lane c then), Scale lock in the roll right-click menu (PianoRollViewModel.Mouse.cs by "Snap to grid"), test "every Focusable=False button has a tool list command". Ticks, eye, WhenTicked and Space are done.
- Facts: UIA Toggle on a checkable MenuItem or ToggleButton sets the tick without Click (probe pwsh, no window); react to Checked/Unchecked, or keep Icon + ItemStatus. XAML timing lists were not checked for this.

## Traps (SS-d54)
- A new test that counts menu lines: MenuBarMenu.Lines includes submenu lines (Play has 24 top-level lines). BarLayout is internal.
- Never start ss-queue.sh with & : use the background option.
- MenuBarItem now has Choice and ListName (lines of the four lists of the Play menu).

## Left over by SS-d53

## Next group, prepared during SS-d53 (code of fedd4741 plus lane d's SS-d53 edits; read each task file whole)
- SS-QB6-C08-C01 (no Text in right-click menu): present. EditorMenu.cs:143 ChordNameItem: put EditorAction.BeatText first; add to the right-click test; guide list. Small; EditorMenu.cs may be another lane's.
- Not checked: SS-QB7-C03-B07, SS-QB-C02-C11, SS-QB-C15-C16 (see older blocks).

## Left over by SS-d52 (second run)
- SS-QB14-C09-C05 (multi-bar rests shorten the page), not begun: EditorScreen.cs WindowBars = BarsPerStep / Zoom, no count of joined rests. Big, alone: EditorPage.DrawWindow/ProbeLines + MultiBarRestRuns.Runs + EditorScreen.EnsureWindow/CountCollapsedBars/OpenRunOfCursor.
- SS-QB14-C12-C07 rest: AudioAddon/AudioAddonJob.cs StepRunner still uses Stopwatch (use Core/Batch/AwakeClock, clock as a parameter, the tests of the task). The Audio page is done.
- SS-QB16-C14-C04, C09-C03 and others of the group: see the report; live look open (SS-QB-LIVE).
- SS-QB14-C12-C09 rest: Core/Audio/AudioContract.cs "Settings > System > Optional features" -> "Windows Settings > ...".

## Prepared during SS-d52 second run ("present" = seen in code of 7bb4ebd1; read each task file whole)
- SS-QB7-C09-C04: done already (EditorGoTo.FindSection trims SignsAroundAName); only add the missing SectionGoToTests cases (green at once).
- SS-QB-C15-C16: ErrorText.Describe/Reason next step becomes a required argument (many callers, several lanes: check who owns each); HelpPage.TurnSingleLineIntoHeading counts lines. Tests ErrorTextTests, HelpPageTests.
- Still open from older blocks below: SS-QB6-C07-C02, SS-QB-C02-C11, SS-QB10-C18-C02.

## Older, still open
- SS-QB12-C15-C01 (roll keeps no touched loudness): second field on RollNoteChange (Core/Editing/PianoRoll/RollChangeCommand.cs).
- SS-QB18-C13-C04: PianoRollViewModel.CenterOnCursor FitTo when the track has no notes; rows rule beside RollFollow.
- SS-QB9-C10-C06 (chop triplets, Alt drag of drum hits, point drag jumps; big): Chop: RollOperations.Rhythm.cs Chop passes only (stepTicks, tripletGrid); groups per cut note (3 parts: one group of three; 6: two; 12: four), only for a plain undotted value written as long as it sounds (note R10-L25-009); LayoutPlanner adds them after kept cells. Alt drag: RollGestures.SnappedMoveTicks returns raw before SnapsNow; raw only when Alt and pressedRows is null. Point drag: RollGestures.Point.cs UpdateCurveDrag keep press x/y, tick unchanged until moved sideways. RollFeedback.HeardTick is newer than the task: keep it.
- SS-QB-C02-C11 (rest; last note): plain Contains/Equals in EditorGoTo, PatternLibraryStore, Settings/PresetSearch, ScaleText; use Core/Library/ShownText.
- SS-QB10-C18-C02 (notices push the table away): MainWindow.xaml RunArea, another lane's.
- SS-QB-C17-C15: ReleaseRunMemory rule into Core; Watch.cs watchSession.Seed still on the window thread.
- SS-QB7-C03-B07: when done, TrackChoice.SpokenName and RollTrackItem.SpokenName must get the shown name, also pan and mute names.
- SS-QB15-C13-C03 (edge scrolling for all drags; big).
- Left for others: SS-QB13-C12-C04 and SS-QB13-C13-C05 must call NoticeNames.WithName(sentence, fileName).

## Traps
- The pre-bash hook times out or refuses an rg over "." together with "../tests": search one folder, or use the Grep tool. It also blocks wc and ls -R.
- A new parameter name must not be one that a local or foreach variable in the method already uses.
- A removed or renamed method: rg it in tests/ too.
- ss-queue.sh: give both filters inline; a failed $(cat ...) queues an empty job.
- A test namespace GuitarProWizard.Tests.Settings breaks the build: use SettingsChecks. A new view-model property: rg all partials.
- RepositoryFile is in GuitarProWizard.Tests.Playback (SampledEngineTests.cs); AppSource in Tests.Editing.
- PianoRollPlaybackTests pins "atCursor: again.AtCursor, startsAgain: true);". EditorTransportTests counts "PlayFromNewPlace();" in EditorViewModel.cs (6).
- PitchSelect sorts by bar and start, Selection.ItemsInMusicOrder by track first.
- Gesture tests: the rig is 400 high, use 3.5 not 3.6; behind the song end set View.ScrollTick; a move under a few pixels is a click (set View.BeatWidth 384).
- alphaTex refuses {tu 13}: {tu (13 8)}. A global \tuning goes before " . ". Drum tracks have a SHORT drum list (KitMapWindowTests.OpenNewDrums() for the app's).
- A test cannot see App code: pin it with AppSource. EditorMenuState is a positional record: new members last with a default. CursorPlace has the active voice last.
- App windows: a new XAML attribute breaks older tests that pin the whole element: rg first. A button's fixed name must hold its words; a window with a field must set a first focus. A button's Enter/Space: AddHandler(..., handledEventsToo: true).
- A test with [Collection(AlphaTabCollection.Name)] needs using GuitarProWizard.Tests.Tracks; .First() on an IReadOnlyList is CA1826.
- Exact replacements: node C:/Users/GS/AppData/Local/Temp/claude/ss-d-edit.js <spec.js> (keeps CRLF); append: ss-d-append.js. ss-d-edit.js goes on after a FAIL and has written the other items. Write scripts with the Write tool (heredocs into Temp\claude are blocked at times). ISaveSteps/IFileQuestions have test fakes: an interface change needs stubs.

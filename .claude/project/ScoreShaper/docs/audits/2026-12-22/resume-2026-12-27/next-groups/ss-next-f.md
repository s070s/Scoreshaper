## Next group (prepared during the second lane-f group of 2026-12-27; read only; read each task file whole, the added notes win)
App = src/GuitarProWizard.App, Core = src/GuitarProWizard.Core. "Present" = checked by symbol search only unless said; no app run.
Left open from the last group (needs files of other lanes):
- SS-QB14-C17-C02: only the time line is done (RunInfoTexts.TimeLine/SummaryTime). Still open: Core/Batch/SecondPass.Merge must recount the sentences about sheets, no new music, unclear keys and stopped songs; the sentences are built inside BatchProcessor (AddNotices, AddResultNotices). Plan: move them to internal static methods over BatchResult and call them from SecondPass.
- SS-QB14-C18-C04: still open: Core/Editing/KeyswitchTool.cs (3 texts "check"), App/MyScalesWindow.xaml:32, tests KeyswitchTests and SavedToolItemsTests.
- SS-QB7-C17-C03: ShowResult builds the rows off the window's thread but does not reuse the rows of RowBuildingProgress (reports change at the end: DragJob, SameMusicAs, merged runs).

- SS-QB-C17-C01: present (no SettingsReplaced). MainViewModel.SettingsFile.cs ResetAllSettings + LoadGetStartedRows, ShowGetStarted, tips, MidiInputViewModel.ShowChoice; needs EditorViewModel.SettingsReplaced (lane d's file). Test: Core check of EditorSettings view choices; AppSource.
- SS-QB14-C18-C05: present (no PanningMode). App.xaml keyless ScrollViewer style VerticalFirst, None on ContentScroll (MainWindow.xaml); EditorView.xaml and BendGraphControl.cs are lane d's. AppSource test.
- SS-QB10-C17-C02: present. Core/Midi/NotePreview.cs BeatTicks (~135) takes the lower number only; MeterGrid.BeatTicks(MasterBar) knows dotted beats: add an overload with two numbers. Test NotePreviewTests. Core/Midi and Sheets not lane f's.
- SS-QB16-C18-C02: present. One Window class handler registered in App.xaml.cs, rule in a new Core/Help class; Audio and Editor parts are other lanes'.
- SS-QB15-C17-C03: present. MainViewModel.RunSize.cs:43 and :61 call Dialogs.Ask (Dialogs.cs is lane d's). Core rule (time since shown, key already down).
- SS-QB15-C18-C01: present for the key table (MainWindow.xaml "Songs with an unclear key": no CanUserDeleteRows, MaxWidth 360 on Song). Test: every XAML DataGrid has CanUserDeleteRows=False or IsReadOnly=True (AppSource.XamlFiles).
- SS-QB15-C18-C07: present (PartPreview.cs: no own notification). Core text function beside BarRange; ItemStatus in MainWindow.xaml (preview strip ~1150) needs bar + time.
- SS-QB16-C17-C02: present. Core/Watching WatchSession + PartReport (lane b's BatchTypes) + WaitingSongs; new: WaitingSongs.RunGroupsAsync runs the groups. Tests WatchBatchTests.
- SS-QB16-C02-C01: present. WatchSession + BatchProcessor (lane b), one guide sentence.
- SS-QB15-C02-C04: present (no TryAgain in FolderWatcher). FileReport flag + SongProcessor.LoadSong (lane b), FolderWatcher.TryAgain (lane f), MainViewModel.Watch.cs.
- SS-QB17-C18-C01: present (no HelpText binding for Description/Meaning). SettingsPageStyles.xaml RadioRow, MainWindow.xaml PresetList, AudioView.xaml cards (lane d's). AppSource test. Pattern: the cell style's HelpText of the results table.
- SS-QB9-C18-C03: present. App/PartPreview.cs LitBrush/ShowLitNotes, Core/Settings/ContrastColours.cs (lane f), track colour maker. ContrastTests.
- SS-QB14-C12-C11: present. MainViewModel.FrontPage.cs OnIsSettingsOpenChanged (~236): use the area rule with ShowStartArea, one method shared with OnSelectedAreaChanged. StopPlaying now also goes through FollowControlsRow.
- SS-QB7-C17-C04: present. FrontPage.cs OpenSongInEditorArea(string) takes no action; RowMenu.cs:95. EditorViewModel.OpenPath / ShowRead are lane d's.
- SS-QB14-C17-C04: present. Dialogs.AskName callers: NewSongWindow, EditorViewModel.Export, ToolDialog.Saved, PresetNameWindow: nearly all other lanes' files.

## Traps
- ss-queue.sh: give both filters inline.
- The pre-bash hook blocks "cat >" or redirects into a repo and "rg" with a ".." path (it would read a secret file): edit with the Edit tool or node C:/Users/GS/AppData/Local/Temp/claude/ss-f-edit.js <spec.js> (exact replacements, keeps CRLF). No "grep -r", no "wc".
- A test namespace GuitarProWizard.Tests.Settings breaks the build: use SettingsChecks.
- SettingsStore stamps AppVersion: a test that compares saved settings text must set it too (SettingsJsonFormatTests).
- ResultRowMergeTests pins "if (!isWatchBatch)\n        {\n            Results = [];" in PrepareForRun.
- WaitingSongsTests and ResultsPageLinesTests pin words inside ProcessWaitingSongsAsync.
- A WizardSettings property also goes into PersonalSettings.CarryIntoPreset when a preset must not change it, and into RunKey when a run reads it (ResultsKey follows RunKey).
- Buttons ask RunInfoTexts.NotReadyReason; firstProblemMessage is set before HasProblems (keep that order).
- Test songs: alphaTex refuses {tu 13} (write {tu (13 8)}); drum tracks have a short drum list.
- AppSource.Method ends at the first "\n    }\n": an expression-bodied member gives the text up to a later brace.
- Reuse, do not build twice: KeepOneChosen.cs, RunKeyboard.cs, ResultsClick.PressOf, LogFollow, PracticeLoopStart, PersonalSettings.SpeedKey / ResultsKey, ReportWriter.NewestReportFolder, SoundBankFile.ExportSentence, SpokenLines.Join, PracticeRow.Of, SettingRules reasons.

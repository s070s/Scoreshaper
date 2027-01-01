## Left by lane-f group nine (1 January)
- Go to box without accents (EditorGoTo.FindSection, part of SS-QB-C02-C11): Core/Editing of another lane. Scale and pattern searches are in SS-QB6-C09-C08.
- SS-QB-C16-B01: WPF's THIRD-PARTY-NOTICES.TXT is not on this PC (dotnet/wpf repository); save it once into release/ and copy it in make-release.ps1. The web link stays meanwhile.
- SS-QB-C16-C05: the Demo exe check (VersionInfo.Comments) was never run on a published exe.
- From group eight, still not checked: the Notation page's Result line is not announced again by the Concert pitch tick itself.
- Traps: stubs for ss-queue go into a folder with the time in its name; the Stage 2/3 writer probes now pin their verdicts (a writer change must update the lists); make-release.ps1 is pinned by ReleaseScriptTests and ThirdPartyNoticesTests.

## Next group (prepared during the seventh lane-f group; read each task file whole, the added notes win)
- SS-QB-C15-C09 (guide; depends on SS-QB7-C05-B03, check tasks/done): R12-N22-006 note adds two places and goes first. Part 3 of R2-B18-004 changes PianoRollViewModel.Scale.cs (not lane f).
- SS-QB-C15-C14 (larger Windows text, small texts): not checked; touches EditorOverview.cs and EditorView.xaml (other lane).

## Left open from lane-f group seven
- SS-QB6-C15-C01: the comment above ToFoundNotes in AudioAddon/BasicPitchNotes.cs (lane b) and .claude/project/ScoreShaper/docs/PIANO-ROLL-SPEC.md are unchanged.
- SettingsPage.xaml: the descriptions of Lowest/Highest level still say "busiest track"; the level is worked out from the fastest track.

## Left open from lane-f group six
- Dialogs.cs ~563 (lane d) still says only "write a comment on the ScoreShaper page": add the address (R1-C16-006).
- site/*.html name "Windows 10 or 11" without the ARM sentence (not in any task's file list).
- Comments in GuitarProWizard.AudioAddon.csproj:4 and Directory.Build.props:30 are outdated (R1-C16-007).

## Left open (needs files of other lanes)
- SS-QB14-C17-C02: only the time line is done. Core/Batch/SecondPass.Merge must recount the sentences about sheets, no new music, unclear keys and stopped songs; move BatchProcessor's AddNotices/AddResultNotices parts to internal static methods over BatchResult.
- SS-QB7-C17-C03: ShowResult does not reuse the rows of RowBuildingProgress.

## Traps
- ss-queue.sh: give both filters inline.
- The pre-bash hook blocks "cat >" or redirects into a repo, "rg" with a ".." path, "find" and "wc": edit with Edit/Write or node C:/Users/GS/AppData/Local/Temp/claude/ss-f-edit.js <spec.js> (exact replacements, keeps CRLF). New files from Write are LF: turn them into CRLF.
- A test fake that answers a name and declines "Replace?" must give null the second time, or Rename asks for ever.
- A test namespace GuitarProWizard.Tests.Settings breaks the build: use SettingsChecks.
- SettingsStore stamps AppVersion: a test that compares saved settings text must set it too (SettingsJsonFormatTests).
- ResultRowMergeTests pins "if (!isWatchBatch)\n        {\n            Results = [];" in PrepareForRun.
- WaitingSongsTests and ResultsPageLinesTests pin words inside ProcessWaitingSongsAsync.
- A WizardSettings property also goes into PersonalSettings.CarryIntoPreset when a preset must not change it, and into RunKey when a run reads it.
- Buttons ask RunInfoTexts.NotReadyReason; firstProblemMessage is set before HasProblems.
- Test songs: alphaTex refuses {tu 13} (write {tu (13 8)}); drum tracks have a short drum list.
- AppSource.Method ends at the first "\n    }\n": an expression-bodied member gives the text up to a later brace.
- AppResourceTests: every x:Key of App.xaml must be used.
- Reuse: KeepOneChosen.cs, RunKeyboard.cs, ResultsClick.PressOf, LogFollow, PracticeLoopStart, PersonalSettings.SpeedKey / ResultsKey, ReportWriter.NewestReportFolder, SoundBankFile.ExportSentence, SpokenLines.Join, PracticeRow.Of, SettingRules reasons, SecondPressGuard, StripWords, QuestionKeys, FirstReadableSong, ShownText.
- A test of an "as today" case must not hold a note that rings over a bar line: the part-end rule (Core/Midi/PartEnd) counts it one bar shorter.

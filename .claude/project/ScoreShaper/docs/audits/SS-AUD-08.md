# SS-AUD-08 - Consumer audit: Output tab, file names and reports

Written 2026-11-20. Audit only: no code, text, store page or setting file of the app or the repo was changed. Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say so.

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 0 |
| Medium | 5 |
| Low | 5 |
| Info | 5 |
| **Total** | **15** |

The three that would lose a sale first:
1. **SS-AUD-08-02 (Medium)** - a save folder that cannot be used (missing drive, a file, a typo with invalid characters) passes the checks; Process then fails every song with a raw system message ("Unexpected problem: Could not find a part of the path ...") and cannot even save its report.
2. **SS-AUD-08-05 (Medium)** - a song that cannot be read fails with "Could not read this file: Unexpected end of data within reader" and no advice; `log.txt` in Notepad shows C# stack traces with the developer's source paths.
3. **SS-AUD-08-01 (Medium)** - the default "If file exists = Skip": pressing Process again (for example after trying another preset) writes nothing for every file with the same name and mixes old and new files for the rest; the yellow note explains it, but the buyer has to find a setting on another tab.

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | The 1.2.1 zips buyers get today, copied from `release\out` (SHA-256 equal to the `.sha256.txt` files: Demo `7AEE9EC6...`, Full `E84E0E5D...`). UI work in the Demo (PIDs 16264, 18004, 23468); Full build PID 22436 for the Demo-against-Full comparison and a 12-song run. Bulk checks of file names and reports with the command-line tool built from the worktree at main `1b7a9ee` (`dotnet build -c Release`: 0 warnings, 0 errors); source line numbers are from the same commit. |
| Songs | Only original songs I generated as alphaTex (guitar, bass, drums, piano, band; 12 demo songs of 80 bars with 8 sections; names with accents and `: / ? " < >`), the `.gp` and `.mid` files the app wrote from them (used as Guitar Pro and MIDI input), and three deliberately damaged files (an empty `.gp`, a cut-off `.gp`, text in a `.mid`). Nothing from `input/`. The repo has no song files, so real songs of several formats were not available (section 6). |
| Display | Same PC as the other audits: 1 screen, 1920x1200 at 100 % (app window 1280x860 pixels 1:1), Windows 11 build 26300, light theme, normal contrast, English (US). I changed no Windows setting. |
| Output | Only inside my temp folder (`ss-aud4\out\...`). Run with the default preset "Split + match + remove duplicates", "Printable practice sheets per instrument", "Library catalog only" and custom settings files (Guitar Pro / MIDI / both / catalog only; Skip, Overwrite and Add number; practice speeds 70, 85, 100 with the speed-up file; a read-only existing file; templates with typos, a slash and dots). |
| UI | Windows UI Automation only (Invoke, Value, ExpandCollapse, SelectionItem; the message box answered by posting to its own window handle); no mouse and no key presses into any window. |
| Settings | `%AppData%\ScoreShaper` copied first; the file is shared by every agent's window, see section 7. |

Pictures are in `docs/audits/SS-AUD-08/`.

## 2. Findings

### Medium

**SS-AUD-08-01 - Medium - Default "If file exists = Skip": a second Process writes nothing for files with the same name**
- Place: `MainWindow.xaml:543-547` ("If file exists", default Skip, tooltip "What to do when a file with the same name is already there."), `PartWriter.cs:30` ("Output files already exist."), `FileNamer.cs:172-205` (`ResolveConflicts`).
- Measured (`03-second-run-skipped.png`): Process twice with the same settings: first "Done 9", second "Done 0, Skipped 9", yellow note "9 songs were skipped because the output files already exist. To make them again, choose "Overwrite" under "If file exists", or clean the output folder first." (a good note; the "New files" column lists each file with "(exists, skipped)"). With a changed preset the names partly match: the run then writes only the files whose names are new and leaves the old ones, so the folder holds a mix of two plans (command line: Skip leaves the first run's `...- 01 - Intro.gp`; Add number gives `Intro (2).gp`; Overwrite replaces).
- Why: the most natural second step of a trial is "try another preset on the same songs"; the buyer sees "Skipped" and may think the app is broken or that the preset did nothing.
- Fix: put a button into the yellow note ("Overwrite and run again") and mention the setting's tab by name ("Output tab"); or, better, make the default "Add number" when the save folder already holds results of an earlier run, and say so in the Log.

**SS-AUD-08-02 - Medium - A save folder that cannot be used passes the checks, then every song fails with a raw message**
- Place: `SettingsValidator.cs:38-58` (only "empty" and "songs inside save folder" are checked), `MainViewModel.Run.cs:176` and `BatchProcessor.cs` (message "Unexpected problem: ..."), `DiskSpace.cs:12-26`.
- Measured in the UI (`06-save-folder-on-missing-drive.png`): save folder `Z:\nowhere\out` (a drive that does not exist): no red message on the Start tab; Process shows "Failed 4" and per part "Unexpected problem: Could not find a part of the path 'Z:\nowhere\out\Good'.", and the yellow note "Could not save the report: Could not find a part of the path ...". Command line, same result for an existing file used as the save folder ("Cannot create '...' because a file or directory with the same name already exists.") and for invalid characters ("The filename, directory name, or volume label syntax is incorrect."). A read-only existing file with "Overwrite" fails the part with "Unexpected problem: Access to the path is denied." and no file name.
- Why: the buyer typed or pasted a path; the app answers with system English instead of "this folder does not exist, create it? / choose another". No file is damaged (checked) but the result is "Failed N".
- Fix: check the save folder before Preview/Process: a missing folder on an existing drive is created without asking; a missing drive, an existing file or invalid characters show the red line "The save folder cannot be used: <plain reason>. Choose another folder." (Start tab step 3). Name the file in "Access is denied" messages.

**SS-AUD-08-03 - Medium - A misspelled or unknown file name variable is accepted and written into the file names**
- Place: `MainWindow.xaml:536-542` (File name box, 60-word list of variables), `FileNamer.cs:164` (`_ => match.Value`: an unknown `{name}` stays as text), `SettingsValidator.cs:177-183` (only "empty" is checked).
- Measured (command line): template `{sng} - {part:00} {sectoin}` writes `{sng} - 01 {sectoin}.gp`; `{artist}/{song} - {part:00}` writes `Demo Band_Sheet 01 guitar chords - 01.gp` (the slash becomes an underscore, no folder); `..{section}..` writes `Intro.gp` (dots and spaces tidied, good). The box shows no example of the result.
- Why: the tab gives the buyer a power tool with no preview; one wrong letter gives hundreds of files named with braces, and "If file exists = Skip" (-01) then keeps them.
- Fix: red message under the box for unknown names ("{sng} is not a name I know. Did you mean {song}?"), and one grey example line built from the first song: "Example: Demo Song 01 - 01 - Intro.gp".

**SS-AUD-08-04 - Medium - `report.csv`: absolute paths, headers that differ from the app, and Excel will turn some cells into dates (predicted)**
- Place: `ReportWriter.cs:15-17` (header), `:55-70` (rows), `ReportRows.cs`.
- Measured by reading the file: header "source","outputs","status","original bars","section","boundary","Patterns","removed duplicates","same as","tracks","key","level","pitch changes","warnings","reason","time taken (s)". "outputs" holds the full path of every file of the part joined with " | " (two paths of 100+ characters per row). Words differ from the app's table ("boundary" against "Cut at", "original bars" against "Bars", "Patterns" capitalised while every other header is lower case), the status says "Success" where the app says "Done". The file is UTF-8 with a byte-order mark (Excel opens it right).
- Predicted, not measured (Excel is not installed on this PC): "original bars" values such as `1-4` or `5-8` are read by Excel as dates (4 Jan, 8 May) because Excel converts on opening whatever it can; the catalog's "Length" (`3:12`) becomes a time of day (3:12 AM). Quoting does not prevent this.
- Fix: write "outputs" as paths relative to the save folder; use the app's column words; write "Bars" as `bars 1-4` or `1 to 4` (text Excel does not convert), "Length" as `3 min 12 s` or seconds.

**SS-AUD-08-05 - Medium - Failure texts name no action, and `log.txt` contains stack traces**
- Place: `SongProcessor.cs:332-357`, `ScoreReader.cs:59-103` (the text), `RunLog.cs`, `ReportWriter.cs:30-31` (`log.txt`), `MainWindow.xaml:748-755` (Notes column).
- Measured: an empty file, a cut-off `.gp` and a `.mid` with text in it all fail with "Could not read this file: Unexpected end of data within reader" (the text file named `.mid` is read by the Guitar Pro reader, so the text mentions the wrong format). In `log.txt` each failure is followed by a block "Details for Empty.gp: AlphaTab.Io.EndOfReaderError ... at GuitarProWizard.Core.Loading.ScoreReader.Import(Byte[] bytes) in /_/src/GuitarProWizard.Core/Loading/ScoreReader.cs:line 103 ..." (8 to 10 lines per failed file). Opened in Notepad that is what the buyer, or a support mail, sees.
- Why: a failed song is the moment the buyer needs one sentence of help ("This file is empty or damaged. Open it in Guitar Pro; if it opens there, send me the file"). The stack trace looks like a crash report and makes the tool look unfinished.
- Fix: map the common reader errors to plain sentences with one action ("The file is empty." / "The file ends too early: it may be a damaged download." / "This is not a Guitar Pro or MIDI file."), name the format found by its first bytes, and keep the stack trace in `%LocalAppData%\ScoreShaper\logs` instead of `log.txt`.

### Low

**SS-AUD-08-06 - Low - "Delete results..." is permanent, names two file types but deletes three, and leaves the old counts on screen**
- Place: `MainViewModel.cs:331-335` (question), `OutputCleaner.cs:16, 50-70` (`File.Delete`, `Directory.Delete(reports, recursive: true)`), `MainWindow.xaml:650-651` (tooltip).
- Measured (`04-delete-question.png`, `05-after-delete-stale-counts.png`): the question says "Delete 124 Guitar Pro and MIDI files and the reports from <folder>?"; the 124 are 62 `.gp` and 62 `.pdf` files. "Other files in that folder are kept. Deleted files cannot be restored." is true and the default button is No (checked: No keeps every file). After Yes the results table is empty and the log says "Deleted the results: 124 files and the reports.", but the card above still shows the previous run's "9 / 9, Done 0, Failed 0, Skipped 9" and its chips. (Also cross-checked: SS-AUD-01-18. With the Log tab open, answering Yes once ended in the window failure described in SS-AUD-09-01.)
- Fix: "Delete 124 files (Guitar Pro, MIDI, PDF) and the reports..."; consider the Recycle Bin for the output files as for exact copies (the results can be made again, so this is a taste decision); reset the counters and chips to "No run yet" after a delete.

**SS-AUD-08-07 - Low - File names and folders: song name twice, full-speed file sorts last, up to four files per part**
- Place: `WizardSettings.cs` (template `{song} - {part:00} - {section}`), `MainWindow.xaml:529-535, 550-557`, `PartWriter.cs:22-27` (`NameSuffix`).
- Measured: default tree `<save>\<Song>\<Song> - 01 - Intro.gp / .mid`; with the per-instrument preset `<save>\<Song>\Guitars\<Song> - 01 - Intro.gp`; with speeds 70, 85, 100 and the speed-up file each part gives `Intro (70%)`, `Intro (85%)`, `Intro (speed-up)` and `Intro` (+ `.mid`, `.pdf`). In Explorer the plain `Intro.gp` sorts after its `(70%)` siblings (a space sorts before a dot), so the full-speed file is the last of its group; `_reports` sorts first (underscore before letters; predicted, not photographed).
- Fix: default template without the song name when "Folder per song" is on (`01 - Intro`), or keep it but sort speeds in the other direction (`Intro (100%)` first); name the full-speed file explicitly when other speeds exist.

**SS-AUD-08-08 - Low - One report folder per run, one per watched file**
- Place: `ReportWriter.cs:23-27` (`_reports\<yyyy-MM-dd_HH-mm-ss>`), `MainViewModel.Watch.cs:97-103`.
- Measured: every Process writes `_reports\<time>\report.csv, log.txt, catalog.csv, catalog.html`; every Watch batch does too (two new songs = two folders, and in Watch mode the report is written for one song at a time). "Open results" opens the save folder, not the newest report; the buyer must open `_reports`, then pick the right time stamp.
- Fix: a second button or menu entry "Open last report", and the Log line "Report saved in <folder>" as a link.

**SS-AUD-08-09 - Low - Wording and defaults on the tab**
- Place: `MainWindow.xaml:522, 534, 560, 562`, `Choices.cs:73-86`.
- "Folder per instrument first" (what is "first"?), "Multi-core" (jargon for a speed-up that is on by default), "Verify files" (good) and "Save as: Guitar Pro + MIDI" as the default: every part becomes two files (and three with sheets), so the folder is twice as long as a Guitar Pro user expects. Fix: "Instrument folders (Guitars, Bass...)" and "Use all processor cores"; keep the default, but the preset description should say "Guitar Pro and MIDI".

**SS-AUD-08-10 - Low - Controls of the tab have no accessible name; the tooltips are on the row, not on the control**
- Place: `MainWindow.xaml:522-547, 550-554` (Save as, File name, If file exists, Speeds).
- UI Automation: the two drop-downs and the two text boxes have Name "" and no help text; the drop-down entries read as `Choice { Value = Midi, Label = MIDI }`. The check boxes are named and carry their tooltip. Same fix as SS-AUD-01-12 and SS-AUD-07-05.

### Info

**SS-AUD-08-11 - Info - A save folder inside the songs folder works** - `out-inside` run: the files went to `<songs>\out\`, the next scan of the same songs folder ignored them. The only red message the app has for this is the opposite case (songs folder inside the save folder). Nothing to change; a buyer may find the results mixed into their library.

**SS-AUD-08-12 - Info - Full disk** - A full disk could not be produced here. Read from code: `DiskSpace.cs:12-26` stops Process before it starts when the drive has less than 100 MB free, with a plain sentence ("The drive of the save folder is nearly full (N MB free). Free up at least 100 MB or choose another save folder, then press Process again."); network drives are not checked. A run that fills the disk later fails the affected parts with the system message of -02.

**SS-AUD-08-13 - Info - Nothing is written on failure (owner rule)** - Checked: the damaged songs left no folder, no `.partial` and no `.saving` file; a part that failed on a read-only file left the old file untouched; the failed run with the missing drive created nothing. Files are written under a temporary name and renamed after the check.

**SS-AUD-08-14 - Info - Demo against Full** - The Output tab has the same 18 controls, texts and tooltips in both builds (UI Automation lists compared); file names and folders are the same; the Demo's limit shows only as "Skipped" rows (SS-AUD-01-05).

**SS-AUD-08-15 - Info - What works** - "Add number" gives `Intro (2).gp` (the `.gp`, `.mid` and `.pdf` of one part keep the same number), "Overwrite" replaces cleanly, "Folder per track" is greyed with an explaining tooltip (`ToolTipService.ShowOnDisabled`), reserved Windows names (`CON`, `NUL`...), trailing dots and over-long paths are handled in code (`FileNamer.cs:107-165`), accents and `: / ? " < >` in titles never break a file name, the layout of the tab fits the default window without scrolling, and the "Output files already exist" note on screen is plain English.

## 3. Coverage table

"ok" = tried in the running builds and nothing to report. Source lines are from the worktree at main `1b7a9ee`.

### 3.1 Output tab controls and texts

| Item (label / control) | Source | Tried in | Verdict |
|---|---|---|---|
| Tab "Output" | `MainWindow.xaml:517` | Both | ok |
| Hint "File type, file names and practice speeds of the new files." | `:520` | Both | ok |
| Heading "Files" | `:521` | Both | ok |
| "Save as": Guitar Pro + MIDI / Guitar Pro / MIDI / Catalog only + tooltip | `:522-526`, `Choices.cs:73-79` | Both; all four run (command line) | -09, -10 |
| "PDF sheets" + tooltip | `:527-528` | Both | ok (see SS-AUD-07-07) |
| "Folder per song" + tooltip | `:529-530` | Both; on and off | -07 |
| "Folder per track" (disabled unless "File per track/family") + tooltip | `:531-533` | Both (disabled state and tooltip) | ok |
| "Folder per instrument first" + tooltip | `:534-535` | Both; run with the per-instrument preset | -09 |
| "File name" box + tooltip | `:536-539` | Both; typo, slash, dots, empty, accents | -03, -10 |
| Red message under "File name" ("Enter a file name template.") | `:540`, `SettingsValidator.cs:177-183` | Command line | ok |
| Variable list "You can use: {song} ... {part:00} ..." | `:541-542` | Both | -03 |
| "If file exists": Skip / Overwrite / Add number + tooltip | `:543-547`, `Choices.cs:81-86` | Both; all three run twice | -01, -10 |
| Heading "Practice speeds" | `:549` | Both | ok |
| "Speeds (%)" box + tooltip + red message | `:550-555` | Both; "70, 85, 100" run | -07, -10 |
| "Speed-up file" + tooltip | `:556-557` | Both; run (`(speed-up)` file, no PDF) | -07 |
| Heading "Processing" | `:559` | Both | ok |
| "Multi-core" + tooltip | `:560-561` | Both | -09 |
| "Verify files" + tooltip | `:562-563` | Both (on); off not run | ok |

### 3.2 The folders, files and reports a run leaves

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Save folder on the Start tab, its red messages | `MainWindow.xaml:118-124`, `SettingsValidator.cs:38-58` | Demo; missing drive, file, invalid characters | -02 |
| Folder tree and file names (default and per-instrument) | `FileNamer.cs:72-100`, `SongProcessor.cs:596-620` | Both | -07 |
| Names with accents, `: / ? " < >`, very long title | `FileNamer.cs:107-165` | Command line | ok |
| Existing files: Skip / Overwrite / Add number | `FileNamer.cs:172-205`, `PartWriter.cs:30` | Demo and command line | -01 |
| Read-only existing file | `PartWriter.cs:185-201` | Command line | -02 |
| Save folder inside the songs folder | `SettingsValidator.cs:54` | Command line | Info -11 |
| Full disk | `DiskSpace.cs:12-26` | read from code | Info -12 |
| `_reports\<time>\` folder | `ReportWriter.cs:23-27` | Both | -08 |
| `report.csv` (columns, wording, encoding) | `ReportWriter.cs:15-17, 55-70`, `ReportRows.cs` | Command line, file read | -04 |
| `log.txt` (lines, failure details) | `ReportWriter.cs:30-31`, `RunLog.cs` | Command line, file read | -05 |
| Failure lines on screen and in the report | `ScoreReader.cs:59-103`, `MainWindow.xaml:748-755` | Demo, command line | -05, -02 |
| "Open results" button | `MainWindow.xaml:652-653` | Demo (opens Explorer; not pressed) | -08 |
| "Delete results..." button, question, result | `MainWindow.xaml:650-651`, `MainViewModel.cs:303-343`, `OutputCleaner.cs` | Demo (No and Yes) | -06 |
| Counts and chips, yellow note after a run | `MainWindow.xaml:657-704` | Demo | -06 (stale after delete); ok |
| Nothing written on failure | `PartWriter.cs:185-219`, `SafeFile.cs` | Command line | Info -13 |
| Demo against Full | `MainWindow.xaml:517-566` | Both | Info -14 |

## 4. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish; (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish (alignment, spacing, sizes, wording, states) | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Output tab (`01-output-tab.png`) | Yes for Save as and the check boxes; no for the template: braces and a 60-word list | Clean: labels on one column, 32 px controls on a 4 px grid, no scrolling; the grey variable paragraph is heavy; no example result | Fluent look; a Windows 11 settings page would show a live preview of the result | -03, -09 |
| The folder a run leaves (Explorer) | Mostly: one folder per song; `_reports` first | Names are long (song name twice); speeds sort wrongly | A new folder with an "Open results" button is expected; the report is two clicks deeper | -07, -08 |
| report.csv in Excel | Partly: the columns are clear, the "outputs" column is not | Wide paths; header wording differs from the app; dates and times risk | Not like a modern export (relative paths, real columns) | -04 |
| log.txt in Notepad | No for failures: stack traces | Timestamped lines, one per song; blocks of code | Below: Windows apps show a plain sentence and a link | -05 |
| Run result after a second Process | Yes: yellow note says what to change | Good chips and note | InfoBar with an action button would match | -01 |
| Failed run (bad save folder) | No: raw system text | Red chips right; note and table in system English | Below | -02 |
| "Delete results..." question | Yes; default No | Old-style message box; counts stale after | Same as other classic apps; a ContentDialog would match | -06 |
| Accessibility | No: unnamed boxes | n/a | Below | -10 |

## 5. Proposed changes that alter the layout (for the SS-AUD-SUM yes or no)

1. **File name box** (-03): before = box plus a 60-word grey paragraph; after = box, one red line for unknown names, one grey example line ("Example: Demo Song 01 - 01 - Intro.gp"), the variable list in a "Names you can use" expander.
2. **Run note** (-01, -02): before = yellow text only; after = an InfoBar-style note with one button ("Overwrite and run again", "Choose another folder").
3. **After a run** (-08): before = "Open results" only; after = "Open results" and "Open last report" in the results card header.

## 6. Not covered and why

- Real songs of several formats (none in the repo, `input/` not allowed): the failure texts of -05 are for my damaged test files only; real damaged Guitar Pro files may give other reader messages.
- Excel: not installed; the date and time conversions in -04 are predicted from how Excel opens CSV files, not measured.
- A full disk and a read-only or permission-denied folder (needs an ACL change or a full drive; the one case with a read-only existing file is in -02).
- A network drive, a USB stick, paths longer than 260 characters (the code handles them; not run).
- 125 % and 150 % display scaling, high contrast, dark theme (display settings may not be changed).
- The Open results button (it starts Explorer in the owner's session) and the browser.

## 7. Cleanup and state

- Processes started by me: Demo PIDs 16264, 18004, 23468; Full PID 22436; the Demo windows opened with whatever the shared settings file held, so every run set its own folders first. Closed by exact PID at the end (SS-AUD-09 section 7).
- Settings: shared file, see SS-AUD-09 section 7.
- The repo and the app were not changed. All songs, outputs and pictures were produced in my temp folder; the pictures kept for the report are in `docs/audits/SS-AUD-08/`.

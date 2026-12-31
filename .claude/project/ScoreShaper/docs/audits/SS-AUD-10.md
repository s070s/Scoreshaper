# SS-AUD-10 - Consumer audit: results area, progress, dialogs and error messages (incl. Play and the Preview strip)

Written 2026-11-20. Audit only: no code, text, store page or setting file was changed in the app or the repo (the settings file was copied first and put back byte for byte, see section 6). Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say "needs real users". Findings already written in SS-AUD-01..03 are not repeated; they are named where they show up here again.

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 1 |
| Medium | 8 |
| Low | 9 |
| Info | 4 |
| **Total** | **22** |

The three that would lose a sale first:
1. **SS-AUD-10-01 (High)** - a run with unreadable songs shows only a red chip "Failed 5": no sentence, no next step, the reasons are library jargon ("No compatible importer found for file") and the failed rows sit between good ones, so some are below the fold.
2. **SS-AUD-10-02 (Medium, but it is the first table every buyer sees)** - the Song column shows the folder path and cuts the song name off: songs kept in folders (most libraries) cannot be told apart.
3. **SS-AUD-10-07 (Medium, it is the new feature)** - Play, the Preview strip, the time and the "Playing:" line wrap into two or three loose rows above the table and move when the window width changes; the new feature looks unfinished in the first video frame.

Also read first by whoever fixes things: **SS-AUD-10-09** (a burst of "window" problem logs from the Log list during my cancel run; not reproduced in two tries, so rated Medium, High if it is real).

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | Detached worktree at main `07a2003` (has Play and Preview): `dotnet build -c Release` (Full, 0 warnings, 0 errors) and `dotnet build -c Release -p:Edition=Demo` (Demo, 0 warnings), each output copied to my temp folder and run from there (title "ScoreShaper 1.2.1" and "ScoreShaper Demo 1.2.1"). The 1.2.1 zips buyers get today were not used because they do not have Play and Preview. Source line numbers are from that worktree. |
| Songs | Generated alphaTex only (nothing from `input/`): 12 songs "Demo Song 001..012" (guitar, bass, drums, 40 bars, 6 marked sections); an error set (2 good songs, a damaged `.gp`, a cut-off `.gp5`, an empty `.mid`, a text file named `.mid`, and a song held open exclusively by a helper process = locked); a names set (Greek, Japanese, German with "&", Spanish with accents, emoji, a 177-character name, double spaces and dots, apostrophe, "%" and "#"); a song inside 6 nested folders (302-character path); 40 copies for a long, cancelled run; 2 songs built to have no clear key. The repo's `tests/` has no song files and `input/` is not allowed, so **no real songs in several formats were available** (the `.gp` and `.mid` the app wrote were read back and played). |
| Display | 1 screen 1920x1200, 100 % scaling, Windows 11 build 26300, light theme, normal contrast, English (US). I did not change any Windows setting. Window 1280x860 unless stated; also 1000x660, 1366x728 and maximised (1936x1168). |
| Tools | Windows UI Automation (control tree, patterns, tooltips as help text, key presses only after checking my window was in front), PrintWindow screenshots, my own pixel contrast measurement. Other agents' windows were running at the same time; I touched only the processes I started (PIDs 19344 Demo, 5876, 13092 and 9836 Full, 3680 file lock). |
| Error paths | Provoked with my own temp files only: damaged, empty, wrong content, locked, output file removed, same output folder twice (exists), folder that does not exist, an output path of 334 characters, an input path of 302 characters. Disk full and a read-only output folder were not provoked (see section 8). |

Screenshots are in `docs/audits/SS-AUD-10/`.

## 2. Findings

### High

**SS-AUD-10-01 - High - Unreadable songs: a red number, no sentence, no next step, failures scattered in the table**
- Place: counts chips `MainWindow.xaml:674-679`, table `MainWindow.xaml:755-787`, reasons `SongProcessor.cs:425` and the loader's own text, notice texts `BatchProcessor.cs:314-351` (no notice exists for failed songs).
- What the buyer sees (measured, `10-failed-run-5-of-7.png`, `11-failed-row-selected.png`): 7 songs, 5 of them broken. The card says "7 / 7", "Done 2", "Failed 5", "Skipped 0". There is no yellow or red sentence anywhere (notices exist for Demo limit, existing files, no songs, unclear keys, but not for failures). The table is in name order, so 3 failed rows are on top and 2 ("Locked song", "Not really midi") are below the good songs, one screen down. The Notes text is: "Could not read this file: No compatible importer found for file", "... Unexpected end of data within reader", and for the locked song "...The process cannot access the file '<full path>' because it is being used by another process." The words "importer" and "reader" mean nothing to a musician; nothing says "your song was not changed" or "open it in Guitar Pro to check it" or "close the other program and press Process again".
- Why it costs a sale: a buyer's own library always has a few odd files. The first time one fails, this screen decides whether the tool feels safe. A red "5" with no explanation reads as "the tool broke my songs", and the status colour is only on the small chip (the row's Status word is plain black text).
- Fix: after a run with failures show one red notice above the table: "5 of 7 songs could not be made. Your original songs were not changed." with a button "Show the 5" (ticks "Show only failed"). Sort failed rows first. Replace the loader texts by a fixed plain sentence per cause (damaged or not a song; empty; another program is using it; no permission) and keep the raw text only in the report and in the row tooltip. Add a red cross icon in the Status cell. (Wording of the jargon itself: SS-AUD-02-13.) See the mock-up `SS-AUD-12/04-mock-failed-run.png`.
- Needs real users: whether they would also want a "Retry failed" button.

### Medium

**SS-AUD-10-02 - Medium - The Song column cuts off the song name**
- Place: `MainWindow.xaml:760` (`MaxWidth="260"`, no trimming mark, no tooltip), `ResultRow.cs:85-93` (the column shows the path relative to the songs folder).
- Measured (`20-long-folder-path-song-column.png`, `21-long-song-name-playing.png`): a song in `a folder ...\a folder ...\Song in deep folder.atex` shows only the first 30 characters of the folders and never the song name; the Playing line shows the whole path too. A name of 177 characters is cut at 30 characters without "...". With "Include subfolders" ticked by default and most libraries sorted as Artist\Album\Song, every row of such a library looks the same.
- Why: in a batch tool the first thing a buyer checks is "is this my song X?". They cannot tell, and no tooltip helps. The Notes column does have a tooltip, so the gap is plain to see.
- Fix: show the song name first and the folder in a lighter second line or a "Folder" column; trim with an ellipsis in the middle (`TextTrimming="CharacterEllipsis"`) and put the full path in a tooltip; keep the column user-sizable.

**SS-AUD-10-03 - Medium - The useful columns are off screen; "More columns" adds nothing visible**
- Place: `MainWindow.xaml:760-785`, `More columns` `:732-733`.
- Measured (`01-demo-preview-ready-12.png`, `08-more-columns-ticked.png`): the order is Song, Part, Status, Notes, Key, Level, Bars, Section, New files. Notes is almost always empty but can be 420 px wide, so at 1280x860 Bars and Section are cut off at the right edge and "New files" shows only "Demo Song..." (the file name column is the one a buyer needs to find the files). Ticking "More columns" adds 5 more columns to the right of those; at this width the table does not change at all, so the check box looks dead until the buyer scrolls sideways. Rows are 32 px high, 11 rows fit.
- Fix: order Song, Part, Bars, Section, Status, Key, Level, then Notes only when some row has a note (otherwise hide the column), and let the details (Cut at, Patterns, left-out repeats, same as, tracks) open in a panel under the table for the selected row instead of five more columns. Row height 28 px. Layout change, see section 5.

**SS-AUD-10-04 - Medium - During a run the table is empty, then everything appears at the end**
- Place: `MainViewModel.Run.cs:204` (`Results = []` at the start), `:266` (all rows set in `ShowResult`), `MainWindow.xaml:789-792` (empty text only before the first run).
- Measured (`16-running-empty-table.png`, 40 songs x 160 parts, 21 s): header row and white space for the whole run; Preview, Process, Watch folder and Delete results go grey (correct), Cancel turns on, "Open results" stays on. The card shows "15 / 40", the file name, "Elapsed 15 s . about 20 s left" and the three chips. In a Demo run of 12 songs (1 s) nobody notices; on a real library of 300 songs and 2 minutes the right half of the window is a blank white table.
- Why: a blank table next to a moving bar looks like the app is not producing anything; the buyer cannot check the first results (or press Play on a finished part) until the end.
- Fix: add finished songs to the table while the run goes on (batches every half second), or at least show a line in the empty table: "Working... the parts appear here when the run is done." Layout change, see section 5.

**SS-AUD-10-05 - Medium - The Log tab opens at the top, cuts lines off and uses other words than the rest of the window**
- Place: `MainWindow.xaml.cs:68` (`ScrollIntoView` of the newest line, which does nothing while the Log tab is not shown), `MainWindow.xaml:819-829`, `MainViewModel.Run.cs:298-303`, `BatchProcessor.cs:224`.
- Measured (`04-log-tab-after-run.png`, `18-log-after-cancel.png`): after a Demo run the lines read "Processing started. / Success: Demo Song 006.atex / Success: ...005 / ...003 ..." (completion order, not alphabetical), then "Finished in 1 s." and "Finished: 10 successful, 0 failed, 2 skipped, 0 cancelled, in 1 s." (two summary lines), the Demo note and "Report saved in C:\...\_reports\2026-" cut off at the right edge (no wrapping, no way to select or click the path). After the 40-song run the Log tab opened at "Processing started." and the summary, the notices and the report path were below the visible lines. The words differ from the screen: log "Success" and "successful", chips and table "Done". The two Demo-skipped songs are not in the log. Failed songs are logged as "Failed: <name> - <jargon reason>".
- Why: the Log tab is where a buyer looks when something looks wrong; the answer (last lines) is hidden and the words do not match what they just saw.
- Fix: scroll to the end when the tab is opened (and after each run); wrap long lines; one summary line; use "Done" as everywhere; put the report folder as a link "Open report folder" on the last line; list skipped songs with the reason; add "Copy log" (also helps support).

**SS-AUD-10-06 - Medium - After "Delete results" the numbers stay and the first-run text appears**
- Place: `MainViewModel.cs:341-343` (`Results = []`, `RunNotice = ""` only), `MainViewModel.Run.cs:76` (`ShowGettingStarted`).
- Measured (`15-after-delete-stale-counts.png`): after deleting the results of a run the card still says "7 / 7", "Done 1  Failed 5  Skipped 1", "Total time 0 s", and the empty table says "Nothing here yet. On the Start tab: choose your songs folder, pick what to do and choose where to save." (the text for a first run). Failed 5 now describes files that no longer exist, and the buyer is told to start over although the settings are all filled in. The same happens if the results are removed in Explorer and the window is not touched.
- Fix: after a delete go back to the "No run yet" state (card, chips, notice), and use a second empty text: "The results were deleted. Press Preview or Process to make them again."

**SS-AUD-10-07 - Medium - Play, the strip, the time and the status are four loose controls in a wrapping row**
- Place: `MainWindow.xaml:729-752` (one `WrapPanel` with two check boxes, Play, a 300x40 strip, the time, the "Playing:" text), `MainViewModel.Play.cs:66`.
- Measured (`01-demo-preview-ready-12.png`, `05-play-part-3-playing.png`, `window-1366x728` in SS-AUD-12): at 1280 px the check boxes and Play are on the first row, the strip (indented 12 px, so it does not line up with anything) and the time on the second row, "Playing: Demo Song 001.atex, part 3" on a third row; at 1366 px the strip joins the first row and the time drops to the second; at 1000 px (`SS-AUD-12/real-2-...`) Play is alone on a row with the strip under it. The block costs 90 to 110 px of the table's height (4 rows at the minimum window size) and the control moves when the status text changes length (with a short name the strip and "Playing:" shared one row, `21-long-song-name-playing.png`). Play has no icon and no accent although it is the new feature; it sits above the table, far from the row it plays. "Space" works only in the table, and its mention is in a tooltip.
- Why: the new Play feature is the best thing to show in a video or a screenshot and today it looks assembled from leftovers. First-time users must find a text button above a list.
- Fix (layout change): one "Now playing" bar fixed at the bottom of the results card (Play/Stop icon button, part name, wide strip, time) so it never wraps; in the table a small play icon at the start of each row (appears on hover and on the selected row). See `SS-AUD-12/02-mock-results-after-run.png`.
- Needs real users: whether they find the play icon in the row without help.

**SS-AUD-10-08 - Medium - Same word for two things: "Preview" is the plan button and also the strip; "Cancel", "Stop" and "Stopped" mix**
- Place: `MainWindow.xaml:643-644` (Preview button: "See what would happen. Nothing is written."), `:744` (strip named "Preview of the selected part"), `MainViewModel.Preview.cs` (`PreviewToolTip`, `PreviewHint`), `PartPlayback.cs:61` ("Preview only shows the plan. Press Process, then play a part."), `MainWindow.xaml:647-648` (Cancel: "Stop after the current song."), `:687` ("Stopping after the current file..."), `MainViewModel.Play.cs:14,16` (Play button text "Stop": "Stop the sound.").
- Seen: after a Preview the Play tooltip says "Preview only shows the plan" while the strip next to it is also "Preview"; the run's Cancel and the sound's Stop are different buttons with the same verb; "song" and "file" are used for the same thing in neighbouring texts.
- Why: a buyer reads "Preview" in the strip's hint and thinks of the button, and "Stop" can mean the run or the sound.
- Fix: call the strip "Notes" or "Part picture" (hint "Select a part to see its notes"); keep "Preview" only for the plan; Cancel -> "Stop run" or keep Cancel and never use Stop for the run; use "song" everywhere ("Stopping after this song...").

**SS-AUD-10-09 - Medium (High if it is real) - 20 "window" problem logs in 1.3 seconds from the Log list during my cancel run; not reproduced**
- Place: `MainWindow.xaml.cs:23, 61-69` (`LogLines.CollectionChanged` handler calls `LogList.ScrollIntoView` while the list is still processing the same change), `App.xaml.cs:39` (shows "Something went wrong, but the app is still running." as a message box for each).
- Seen: `%LocalAppData%\ScoreShaper\logs` holds 20 files `problem-2026-11-20_06-38-43-940.txt` to `...-45-164.txt` (the app keeps the newest 20, so there were more), all "Where: window", "System.InvalidOperationException: An ItemsControl is inconsistent with its items source ... ListBox Items.Count:4 with name 'LogList' ... Accumulated count 2 is different from actual count 4". The time is the start of my 40-song run (its report folder is named 06-38-41) after I had visited the Log tab once and switched back; other agents' windows were running at the same time, so the logs may be theirs. I saw no message box and the window kept working; I repeated the run twice (with and without visiting the Log tab first) and got no new log.
- Why: if it is real, a buyer with a long run sees a stack of "Something went wrong" boxes with developer text (the box shows the exception message).
- Fix: do not call `ScrollIntoView` inside the collection-changed handler; do it in `Dispatcher.BeginInvoke` and only when the Log tab is selected (and scroll when the tab is opened, see -05); add a test that adds 200 lines quickly while the tab is hidden and shown.

### Low

**SS-AUD-10-10 - Low - The Play status and problem line is plain text and clips**
- Place: `MainWindow.xaml:751`, `MainViewModel.Play.cs:66`, `PartPlayer.cs:24`.
- Measured: a missing file (I deleted the part's files after the run, `12-play-file-removed.png`) leaves Play on; the strip's hint ("The file Good song A - 01 - Intro.gp is not there any more.") is cut with "..." and the same sentence appears again below in black as the status; the sound problem (`This part cannot be played: <system text>`) would look the same. A long song name makes "Playing: ..." run past the window edge without trimming (`21-long-song-name-playing.png`).
- Fix: show problems in one place in the "Now playing" bar with a warning icon and trimmed text, grey Play when the file is missing (check when the row is selected), name the missing file once.

**SS-AUD-10-11 - Low - Selecting another part while one plays: the strip and the line show one part, the sound is another**
- Place: `MainViewModel.Play.cs:42-44, 66`, `MainViewModel.Preview.cs:176-180`.
- Measured (`06-other-row-selected-while-playing.png`): part 3 plays, the buyer clicks part 4: the strip shows part 4 at 0:00, the button says "Play", the status still says "Playing: ..., part 3", the sound goes on. Pressing Play switches. Also, Stop keeps the line where it stopped and the next Play starts from there (the button never says "Resume").
- Fix: when another part is selected during playback either switch the sound at once (a click on a row is a clear request) or mark the strip "Not playing (this is part 4)"; after Stop put the line back to 0:00 unless the buyer moved it.

**SS-AUD-10-12 - Low - Preview and Process results look the same**
- Place: `MainViewModel.Run.cs:221` (`DoneLabel`), `MainWindow.xaml:668-673`.
- Measured (`01-demo-preview-ready-12.png` vs `03-demo-process-10-of-12.png`): after a Preview the card shows the same "12 / 12", the same green chip ("Ready 12" instead of "Done 12") and "Total time 1 s". Only the word on the chip tells a plan from a result, and the rows say "Ready" in black. A buyer who previews and then looks at the folder finds nothing and has no banner that says "nothing was written".
- Fix: a neutral blue notice after a Preview: "This is the plan. Nothing was written. Press Process to make the files." with the Process button inside it; blue chip for "Ready".

**SS-AUD-10-13 - Low - The progress card: no units, a hairline bar, songs and parts mixed**
- Place: `MainWindow.xaml:660-691`.
- Measured: "12 / 12" with no word (songs), the progress bar is a 2 px line (it looks like a divider and stays a full blue line after the run), the chips count songs while the table below counts parts (12 songs but 60 rows), the file name line is 12 px grey. "Total time 1 s" is in the grey 12 px style (3.1:1, SS-AUD-01-15). While running, "Elapsed 15 s . about 20 s left" is correct within a few seconds (it said 20 s left at 15 s elapsed; the run took 21 s from the cancel point).
- Fix: "Song 15 of 40" in the sentence, a 6 px bar with the standard Fluent ProgressBar look, "60 parts from 12 songs" after a run; unit words in the chips.

**SS-AUD-10-14 - Low - "Show only failed" with nothing failed shows a blank table**
- Place: `MainWindow.xaml:730`, `MainViewModel.Run.cs:89-100`.
- Measured (`09-show-only-failed-none.png`): ticking it after a clean run empties the table, no message. The buyer may think the results were lost.
- Fix: show "No failed parts." in the empty table when the filter hides everything; give the check box a count ("Show only failed (0)") and grey it when 0.

**SS-AUD-10-15 - Low - The Preview strip is small, unlabelled and does not say it can be dragged**
- Place: `MainWindow.xaml:738-749`, `PartPreview.cs`.
- Seen (`05-play-part-3-playing.png`): 300x40 px, notes as 2 px lines in three colours (blue, violet, magenta) with no legend (which colour is which track), no bar lines, a thin black line for the position. The only hint that it can be clicked or dragged is a three-sentence tooltip. When it has focus it gets a heavy black rounded frame. The empty-state hint inside it ("Select a part in the list to see its notes here.", 12 px grey on white) measures 3.17:1. The lightest note colour (#5D9FD7) measures 2.8:1 against the white strip (below 3:1 for graphics). What works: it follows the sound, clicking and the Left/Right keys move by one beat (two presses moved 1.28 s), it has a UI Automation name and its time as status ("0:00 / 0:22"), it shows the picture within a fraction of a second for .mid and for .gp-only parts.
- Fix: wider (fill the bar), track names as tooltip per colour, a hover cursor and a small grip on the line, a one-line hint "Click to jump", hint text in the normal secondary colour at 4.5:1.

**SS-AUD-10-16 - Low - Keyboard use of the results area**
- Place: `MainWindow.xaml.cs:46-57` (Space only on the table), `MainWindow.xaml:732` and others (no access keys anywhere: no `_` in any label).
- Seen: Space on a selected row plays (shown by the tooltip); Space with focus on the strip does nothing; no Home/End on the strip; Tab order is SS-AUD-01-11; no shortcut for Preview or Process. (Whole-window keyboard: SS-AUD-12.)
- Fix: Space on the strip too; Ctrl+Enter = Process, F5 = Preview; access keys on the buttons.

**SS-AUD-10-17 - Low - Message boxes and the Support window look like another era**
- Place: `Dialogs.cs:46-62`, `MainWindow.xaml.cs:86`, `MainViewModel.cs:332-334`, `TextWindow.xaml:13-14`.
- Measured (`13-delete-results-question.png`, `19-close-during-run-question.png`, `23-support-window.png`): the three questions are the old Windows message box (yellow triangle, "Yes" and "No", the close button greyed) beside the Fluent main window. Texts are clear: "Delete 18 Guitar Pro and MIDI files and the reports from <path>? Other files in that folder are kept. Deleted files cannot be restored." (default No; it does not name the PDFs it also deletes, SS-AUD-01-18); "A run is in progress. Stop it and close when the current songs are finished? Finished files and the report are kept."; on a destructive question the buttons say Yes and No instead of "Delete 18 files" and "Cancel". UI Automation shows the Yes and No as unnamed panes of the dialog in this Windows build, so a screen reader may not offer them as buttons (needs confirming with a screen reader). The Support window is plain monospace text: the two store links cannot be clicked, "log.txt in the _reports folder" has no button (only "Open problem logs"), and the sentence still says "where you bought" (SS-AUD-01-07).
- Fix: use one `ContentDialog`-style window for all questions (title, text, a verb button, Cancel), see `SS-AUD-12/07-mock-dialogs.png`; make the Support window a formatted page with working links and buttons "Copy details" and "Open report folder".

**SS-AUD-10-18 - Low - Table density and repeating song names**
- Place: `MainWindow.xaml:755-758` (default row height 32 px from the theme's touch size), `ResultRow.cs`.
- Measured: 11 rows per screen at 860 px; "Demo Song 001.atex" is repeated on every one of its 5 rows, so a 12-song run is 60 lines of mostly repeated text. Windows 11 lists (File Explorer, Settings lists) use 24 to 28 px rows and group repeating names.
- Fix: group rows by song with an expand arrow (song row shows count of parts, key, level), 28 px rows. Layout change, section 5.

### Info

**SS-AUD-10-19 - Info - What works well in this area (measured)**
- Play works for parts that have a `.mid` (copied to a temp folder), for parts that have only a `.gp` (made into a temporary MIDI), for a song in a 302-character folder path, for names in Greek, Japanese and emoji (`SS-AUD-12/real-5-unusual-names-playing.png`), and while a later run overwrites the files (the player uses a copy); `%TEMP%\ScoreShaper-play` was empty again after I stopped.
- Every row that cannot be played says why in plain words, in the Play tooltip and in the strip: "Preview only shows the plan. Press Process, then play a part." / "This part failed, so there is no file to play." / "This part was skipped, so there is no new file to play." / "This part has no MIDI or Guitar Pro file to play." (`PartPlayback.cs:52, 61-66`); the first ones I saw verbatim.
- Output paths of 334 characters and input paths of 302 characters worked; file names over 60 characters are shortened silently (`FileNamer.cs:33`), the part number and section stay.
- Open results opened Explorer on the output folder in 0.43 s. The close-during-run question and the Delete question default to the safe answer. The "drive nearly full" text (`DiskSpace.cs:19-20`, "Free up at least 100 MB or choose another save folder, then press Process again.") is clear (read from code, not triggered).
- Demo: the two songs over the limit are listed as "Skipped" with the note "Demo version: only 10 songs are saved per run." in the Notes column (good); the yellow note and its dead link are SS-AUD-01-05/-06.

**SS-AUD-10-20 - Info - Owner rules seen from the buyer's side (no change proposed)**
- Start tab at 3 steps: the results area adds no step; the redesign (SS-AUD-12) keeps three. Key naming: rows show "G/Em" and "C/Am" as the rule says. Settings labels of 1 to 3 words are not touched here.

**SS-AUD-10-21 - Info - Same-wording and state findings that belong to other audits and showed up again here**
- Cancel leaves finished-looking "Done" rows for songs cut off after part 106 of 160 and no word "Stopped" (SS-AUD-02-04, seen again in `17-after-cancel.png`, the log line reads "Success: Long run 10.atex - Stopped after 106 of 160 parts."). A second run into a used folder is partly "Skipped" while the song counts as "Done" (SS-AUD-02-06, `14-second-run-skipped.png`: Done 1, Skipped 1, with 4 of 5 parts skipped). The red problems panel stays above old results when a folder is typed wrong, and Open results and Delete results stay on (`22-problems-panel-old-results.png`, SS-AUD-01-02). The clipped "Open resu" button is SS-AUD-01-09.

**SS-AUD-10-22 - Info - Not seen**
- Dark mode, high contrast and other display scales were not tested (no Windows setting may be changed); the strip uses theme brushes and has a high-contrast branch (`PartPreview.cs:266, 396`), so a problem is not expected but is unproven. The Keys tab ("Move chosen songs") could not be triggered: my two songs built to have no clear key were still given C/Am. Watch folder is SS-AUD-02-05.

## 3. Coverage table - controls, labels, messages and outputs of the results area

"ok" = tried in the running builds and nothing to report. Demo = tried in Demo, Both = Demo and Full (Play and Preview strip: Full and Demo behave the same).

### 3.1 Action row, progress and notices

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Buttons Preview, Process, Cancel, Watch folder, Open results, Delete results... and tooltips | `MainWindow.xaml:642-654` | Both | -08 (wording), SS-AUD-01-09, -13 |
| "No run yet" first card state | `MainViewModel.Run.cs:39` | Both | ok |
| Card: count "n / m", current file, "Elapsed .. . about .. left", "Estimating...", "Total time" | `MainWindow.xaml:660-664`, `MainViewModel.Run.cs:212-217, 229-235, 275`, `TimeEstimator.cs:10, 115` | Full (running, 21 s) and Demo | -13 |
| Progress bar | `MainWindow.xaml:665-666` | Both | -13 |
| Chips Done / Ready, Failed, Skipped and their colours | `MainWindow.xaml:667-686`, `MainViewModel.Run.cs:72-73, 221` | Both | -12, -06 |
| "Stopping after the current file..." | `MainWindow.xaml:687-689` | not seen (the stop was too quick for my sampling) | read from code, -08 |
| Yellow notice panel (Demo limit, exists, no songs, unclear keys, stuck saves, unreadable folders, report not saved) | `MainWindow.xaml:693-705`, `BatchProcessor.cs:277, 314-351, 309` | Demo, Full (exists, no songs from SS-AUD-02) | SS-AUD-01-06, SS-AUD-02-06; no notice for failures: -01 |
| Red problems panel and the "tick Show all settings" line | `MainWindow.xaml:706-722` | Full | Info -21 |
| Window close during a run (question) | `MainWindow.xaml.cs:86-87` | Full | ok (-17 look) |

### 3.2 Parts tab

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Tab headers "Parts", "Keys", "Log" | `MainWindow.xaml:727, 796, 819` | Both | Keys not triggered (-22) |
| "Show only failed" and tooltip | `MainWindow.xaml:730-731` | Both | -14 |
| "More columns" and tooltip | `MainWindow.xaml:732-733` | Both | -03 |
| Columns Song | `MainWindow.xaml:760` | Both | -02 |
| Columns Part, Status, Key, Level, Bars, Section | `:761-762, 771-774` | Both | -03, ResultRow status words ok |
| Column Notes (tooltip, ellipsis) | `:763-770` | Both | -03 |
| Column New files | `:775` | Both | -03 |
| Columns Cut at, Patterns, Left-out repeats, Same as, Tracks | `:776-785` | Both (ticked) | -03 |
| Sorting by a header | DataGrid default | Both | ok (header arrow shows) |
| Empty text "Nothing here yet..." | `MainWindow.xaml:789-792` | Both | SS-AUD-01-15, -06 |
| Row status words Ready, Working, Done, Failed, Skipped, Stopped | `ResultRow.cs:76-83` | Both (Working and Stopped not seen on screen) | -21 |
| Row notes: reasons for Failed, Skipped, Demo, exists, same music | `SongProcessor.cs:395-442, 686-720`, `PartWriter.cs:30` | Full | -01 |
| Selected-row look (blue bar, white text) | theme | Both | ok (white on blue 5.6:1) |
| Long names, folders, unusual names | `ResultRow.cs:85-93` | Full (8 names + deep folder) | -02; Greek, Japanese, emoji shown correctly |

### 3.3 Play and the Preview strip

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Play button (text, tooltip, off state with reason) | `MainWindow.xaml:735-736`, `MainViewModel.Play.cs:13-17, 44-68` | Both | -07, -19 |
| Play / Stop of one part, Stop button text | `MainViewModel.Play.cs:72-120` | Both | -08, -11 |
| Play from a `.mid`, from a `.gp` only | `PartPlayback.cs:80-190` | Full | ok |
| Part with no file (catalog only), failed, skipped, preview-only, missing file | `PartPlayback.cs:52-66, 137` | Both | ok (-10 for missing) |
| Sound end: line back to 0, next Play from start | `MainViewModel.Preview.cs:291-300` | Full (22 s part) | not waited to the end (22 s), read from code |
| "Playing: <name>, part n" line | `MainWindow.xaml:751`, `MainViewModel.Play.cs:66` | Both | -10 |
| Strip: picture, hint "Select a part in the list...", "Reading the notes...", "This part has no notes to show.", "This part cannot be shown: ..." | `MainWindow.xaml:738-749`, `MainViewModel.Preview.cs:16-17, 137`, `PartPlayback.cs:118` | Both (the last three: read from code; the picture appeared too fast to see "Reading...") | -15 |
| Strip tooltip, name "Preview of the selected part", status time | `MainWindow.xaml:744-746` | Both | -08, -15 |
| Click or drag to move the line | `PartPreview.cs:172-260` | Full (by UI Automation range value 12 s and by the Right key) | ok (mouse drag not tried: I do not use real mouse input) |
| Time text "0:12 / 0:22" | `MainViewModel.Preview.cs:172-174, 302-318` | Both | ok |
| Light and dark mode, high contrast | `MainWindow.xaml:740-743`, `PartPreview.cs:266` | light only | -22 |
| Space key on the table | `MainWindow.xaml.cs:48-57` | not confirmed (UI Automation focus did not reach the row) | read from code, -16 |

### 3.4 Log tab, dialogs, messages

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Log list and its lines (start, per song, finished, summary, notices, report path) | `MainWindow.xaml:819-829`, `MainViewModel.Run.cs:224, 241-243, 295-305`, `BatchProcessor.cs:224, 282` | Both | -05, -09 |
| Log lines "The run stopped because of a problem..." and "The details are saved in ..." | `MainViewModel.Run.cs:176-180` | not triggered | read from code, -09 |
| Log lines for folders: "The save folder does not exist yet: press Process first.", "There are no results to delete...", "Could not clean everything...", "Deleted the results: n files and the reports." | `MainViewModel.cs:292, 312, 327, 343` | Full (the last) | SS-AUD-01-13 |
| Delete results question | `MainViewModel.cs:332-334`, `Dialogs.cs:57-62` | Full | -17 |
| Close during run question | `MainWindow.xaml.cs:86-87` | Full | -17 |
| "Something went wrong, but the app is still running." / "The app could not start." | `App.xaml.cs:39, 43` | not triggered on purpose | -09, SS-AUD-01-21 |
| Disk nearly full | `DiskSpace.cs:19-20`, `MainViewModel.Run.cs:134-139`, `MainViewModel.Watch.cs:47-52` | not provoked | read from code, ok |
| "The songs folder cannot be watched: ..." | `MainViewModel.Watch.cs:60` | not provoked | read from code |
| "Could not open the output folder: ...", "Could not open <target>: ..." | `Dialogs.cs:74`, `HelpTexts.cs:65` | not provoked | read from code |
| Preset messages ("A saved preset named ... already exists. Replace it?", "Could not save the preset: ...") | `MainViewModel.cs:145-161` | SS-AUD-02 | see SS-AUD-02 |
| Support window and its "Open problem logs" button | `MainViewModel.Help.cs:9-16, 35`, `TextWindow.xaml` | Full | -17 |
| Problem log files | `CrashLog.cs:19-65` | files read | -09 (20 files kept, newest first) |
| Report files (log.txt, report.csv) from a run | `ReportWriter` | folder listed | ok (content: SS-AUD-02/-03) |
| Folder picker titles | `MainViewModel.cs:269, 279` | SS-AUD-01 | ok |

## 4. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish (alignment, spacing, text sizes, icons, wording and capitals, and the empty, busy, success and error states); (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Action row | Yes for Preview and Process; "Watch folder" and "Delete results..." need the tooltip | One row of six equal buttons, two clipped at 1280 (SS-AUD-01-09) | Windows 11 uses a command bar with icons and a "..." menu | SS-AUD-01-09, -08 |
| Progress card (idle, running, done) | Mostly: "No run yet", then count and time | Hairline bar, units missing, grey 12 px caption | Fluent ProgressBar and InfoBar-style summary would match | -13, -12 |
| Count chips | Yes | Good: dot, soft colour; songs against parts mix | Matches | -13 |
| Notice panel (yellow) | Yes; no button | Good colours, no icon, no close | An InfoBar has icon, title, button | SS-AUD-01-06, -01 |
| Parts table, empty state | Yes (tells the three steps) | Grey 14 px text, 3.2:1 | Icon plus one line is common | SS-AUD-01-15 |
| Parts table while running | No: blank | Header only | Lists fill as items arrive | -04 |
| Parts table after a run | Partly: which song? which file? | Cut names, Notes first, 32 px rows, repeated names | Grouped, compact rows | -02, -03, -18 |
| Failed run | No: no sentence and no next step | Red chip only | InfoBar with action | -01 |
| Show only failed / More columns | Yes / No (does nothing visible) | Check boxes in a wrapping row | A filter chip or toggle with count | -14, -03 |
| Play | Partly: a text button above a list; reason tooltips are good | Wrapping row, no icon, no accent | Media control with icon at the row or in a bar | -07, -10, -11 |
| Preview strip | Partly: the picture is clear; "click to move" only in a tooltip | Small, unlabelled, 2.8-3.2:1 parts, heavy focus frame | A scrubber bar with a thumb | -15 |
| Log tab | Partly: opens at the top | Monospace 12 px, cut lines | Plain list with copy | -05 |
| Delete / close questions | Yes; default No | Old message box, Yes / No | ContentDialog with verb buttons | -17 |
| Support / Quick start window | Readable | Monospace, links dead | Formatted page | -17 |
| Empty, busy, success, error states together | Success yes; error no; busy blank | Four states, three styles | One notice and one empty state style | -01, -04, -06, -12 |

## 5. Proposed changes that alter the layout (for the SS-AUD-SUM yes or no)

1. **"Now playing" bar and a play icon per row** (-07, -10, -11, -15): before = Play, strip, time and status wrap in a row above the table; after = a bar fixed at the bottom of the results card with the Play/Stop icon button (36 px), the part name ("Demo Song 001 - part 3 - Section B"), the strip over the remaining width and the time at the right; in the table a play icon in the first column of every row (visible on hover and on the selected row). Mock-up: `SS-AUD-12/02-mock-results-after-run.png`.
2. **Grouped, compact table with a details pane** (-02, -03, -18): before = 9 to 14 columns, 32 px rows, song name repeated; after = song rows with an expander (name, parts, key, level) and part rows with Part, Bars, Section, Status (icon plus word); "Cut at / Patterns / Left-out repeats / Same as / Tracks / New files" move to a details strip under the table for the selected row. Same mock-up.
3. **Live results while running** (-04): before = blank table; after = rows appear as songs finish, the card says "Making files... song 15 of 40". Mock-up `SS-AUD-12/03-mock-running.png`.
4. **Notices as one InfoBar component** (-01, -12, SS-AUD-01-06): before = coloured text panels without icon or action; after = icon, one sentence, optional button (Buy, Show the 5, Open the folder, Run again). Mock-ups `02` and `04`.
5. **Dialogs** (-17): one dialog style with verb buttons. Mock-up `SS-AUD-12/07-mock-dialogs.png`.

## 6. Cleanup and state

- Processes started (all stopped, checked afterwards): PID 19344 (Demo), 5876, 13092 and 9836 (Full), 3680 (the helper that held one song open). Explorer windows opened by "Open results" were closed by me. The other agents' ScoreShaper windows (PIDs 22436, 23468) were not touched.
- Settings: `%AppData%\ScoreShaper` was copied to my temp folder before the first start; `settings.json` was changed by my runs and put back from the copy (SHA-256 `6e2dc16a...c5d1`, equal to the copy). The `settings-backup` subfolder was not touched. `%LocalAppData%\ScoreShaper\logs` contains the 20 problem logs named in -09 (written by the app; left in place as evidence).
- The worktree `SS-wt-audit4` shows no change (`git status -sb`: clean); build output stays in its git-ignored `bin` and `obj`.
- Generated songs, results and screenshots were in `C:\Users\GS\AppData\Local\Temp\claude\ss-aud5`, deleted at the end.

## 7. Evidence for the numbers

- Contrast (my measurement from screenshots, text colour against its background): hint under step titles 3.13:1, tagline 3.11:1, "Total time" 3.13:1, strip hint 3.17:1, lightest strip note 2.8:1 and 3.3:1, first strip colour 4.0:1, violet 7.9:1; buttons 12.0:1; white on the blue Process button 5.67:1; chips 11.0 to 11.2:1.
- Timing: Demo Process of 12 songs 1.1 s, Preview 1.5 s; the 40-song "Every beat" run (6,400 parts) 21 s when stopped at 25 songs.

## 8. Not covered and why

- Real songs in several formats: none available (see section 1); damaged-file messages are from my generated damaged, empty and locked files.
- Dark mode, high contrast, display scaling 125/150/200 %, 4K, two monitors: no Windows setting may be changed while other agents' windows run (SS-AUD-12 predicts the layout effects).
- Disk full, read-only output folder, network or OneDrive folders, the Keys tab ("Move chosen songs"), Watch folder: not provoked or not available; Watch folder is SS-AUD-02.
- Mouse dragging of the strip line (I used UI Automation and keys, no real mouse input); Space on the table (the UI Automation focus did not reach the row).
- "Something went wrong" box and "The app could not start": not triggered on purpose (-09 is the only sign of one).

# SS-AUD-09 - Consumer audit: Library tab, catalog and Watch folder

Written 2026-11-20. Audit only: no code, text, store page or setting file of the app or the repo was changed. Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say so.

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 1 |
| Medium | 6 |
| Low | 7 |
| Info | 5 |
| **Total** | **19** |

The three that would lose a sale first:
1. **SS-AUD-09-01 (High)** - with the Log tab open, a new log line (a run, a Watch folder batch, "Stopped watching", "Delete results") can throw "An ItemsControl is inconsistent with its items source": a stack of "Something went wrong" boxes and the window is gone. It happened in 2 of my 6 tries with the Log tab open; the Log tab is the only place where the Watch folder shows what it is doing (see -03).
2. **SS-AUD-09-02 (Medium)** - Watch folder promises "new or changed songs", but with the default "If file exists = Skip" a changed song is skipped ("Output files already exist"): the edited tab never reaches the results.
3. **SS-AUD-09-05 (Medium)** - "Exact copies = Recycle Bin" keeps the first file in path order, so `Alpha copy.atex` stays and the file the buyer calls the original, `Alpha.atex`, goes to the Recycle Bin, with no question before Process.

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | The 1.2.1 zips buyers get today, copied from `release\out` (SHA-256 equal to the `.sha256.txt` files: Demo `7AEE9EC6...`, Full `E84E0E5D...`). UI work in the Demo (PIDs 16264, 3720, 18004, 23468); the Full build (PID 22436) for the Demo-against-Full comparison. Bulk checks of the catalog, copies and filters with the command-line tool built from the worktree at main `1b7a9ee` (`dotnet build -c Release`: 0 warnings, 0 errors); source line numbers are from the same commit. |
| Songs | Only original songs I generated as alphaTex plus the `.gp` and `.mid` files the app wrote from them. The library set (11 files): `Alpha.atex`, `Alpha copy.atex` and `sub\Alpha (1).atex` (byte-identical), `Alpha again (same music other file).atex` (same notes, other title), `Beta`, `Gamma` (other tempos), `Delta` (guitar in Drop D), `Epsilon` (Eb standard), `Eta.mid`, `Theta.gp`, `Zeta.gp`. Watch folder: two generated songs copied in by hand. The Recycle Bin option was run only on a copy in my temp folder (`songs\lib3`). Nothing from `input/`; the repo has no song files, so real songs of several formats were not available (section 6). |
| Display | Same PC as the other audits: 1 screen, 1920x1200 at 100 % (app window 1280x860 pixels 1:1), Windows 11 build 26300, light theme, normal contrast, English (US). I changed no Windows setting. |
| Watch folder | Pointed only at `ss-aud4\watch` (inside my temp folder), output `ss-aud4\out\watchout`; stopped with the "Stop watching" button in every session; watching was also ended by closing the window. |
| UI | Windows UI Automation only (Invoke, Value, ExpandCollapse, SelectionItem; message boxes answered by posting to their own window handle); no mouse, no key presses into any window. This matters for -01 (see there). |
| Settings | `%AppData%\ScoreShaper` copied first; the file is shared by every agent's window, see section 7. |

Pictures are in `docs/audits/SS-AUD-09/`.

## 2. Findings

### High

**SS-AUD-09-01 - High - A new log line with the Log tab open can make the window fail with "ItemsControl is inconsistent with its items source" (reproduced 2 of 6 times with UI Automation; needs a real-mouse check)**
- Place: `src/GuitarProWizard.App/MainWindow.xaml.cs:23` (the window subscribes to `LogLines.CollectionChanged` before the list does), `:59-66` (`OnLogLinesChanged` calls `LogList.ScrollIntoView(...)` inside the event), `MainWindow.xaml:804-815` (the Log tab's `ListBox`), `App.xaml.cs:30-43` (the handler that shows "Something went wrong, but the app is still running.").
- What happened: with the Log tab selected, (1) answering Yes to "Delete results..." (14 lines in the log, adding the 15th) and (2) pressing Process (count 0 to 4) each produced 20 problem files within one second in `%LocalAppData%\ScoreShaper\logs` ("ListBox Items.Count:15 ... named 'LogList' has received sequence of CollectionChanged events that do not agree with the current state"; second time "Items.Count:4"), and the window and the process were gone a moment later. Four other additions with the Log tab open (Process again, Delete results Yes, Watch start, new song, Stop watching in other sessions) did not fail, so it is a race, not every time.
- Why it costs a sale: the Log tab is where a buyer goes to see what is happening (the Watch folder shows nothing else, see -03); a window that dies with error boxes while the buyer watches it is a refund trigger, and an unrepeatable one for the buyer ("it crashed once").
- Cause (read from code): the window's handler runs first and asks the list to scroll to an item the list has not yet counted; when the Log tab is on screen the list measures at that moment and throws.
- Fix: scroll after the list has taken the change (`Dispatcher.BeginInvoke` at `DispatcherPriority.Background`, or scroll in the list's own `Loaded` / `CollectionChanged` after binding), and bound the log (keep the last 2,000 lines). Retest with 500 lines added in a loop while the Log tab is open.
- Evidence kept: the problem files of the second burst (06:38:43 to 06:38:45) are still in `%LocalAppData%\ScoreShaper\logs`; the first burst (06:35:39, "Items.Count:15") was overwritten by the app's own limit of 20 files, but its text is quoted above. I did not delete anything.
- Needs a real-mouse check: my tab selection and button presses used UI Automation, which can change the timing; the exception text and the code path do not depend on how the tab was selected.

### Medium

**SS-AUD-09-02 - Medium - Watch folder: a changed song is skipped under the default "Skip"**
- Place: `MainViewModel.Watch.cs:10-13` ("new or changed songs ... are processed"), `MainWindow.xaml:648-649` (tooltip "Process new or changed songs as soon as they are complete..."), `PartWriter.cs:30` and `MainWindow.xaml:543-547` (If file exists = Skip).
- Measured (`09-watch-changed-song-skipped.png`): `New download.atex` was processed, then I changed its tempo and saved it again; the Watch folder noticed it within the 8 s I waited ("New or changed song: New download.atex") and ran it, and the log says "Skipped: New download.atex - Output files already exist." The edited song produced nothing.
- Why: the typical Watch use is "I edit a tab and the sheets update"; with the default it never does. The yellow note repeats the Skip text of the Output tab, which is locked while watching.
- Fix: while watching, treat "Skip" as "Overwrite" for songs that changed (and say so in the Log: "Replaced the files of ..."), or add the third choice "Replace when the song changed" and make it the Watch default.

**SS-AUD-09-03 - Medium - Watch folder: nothing on screen says that watching is on**
- Place: `MainWindow.xaml:648` (`WatchButtonText`), `MainViewModel.Watch.cs:64-66` (`HasRun = true`; the only explanation is a Log line), `MainWindow.xaml:770-780` (empty-state text).
- Seen (`06-watch-started.png`): after "Watch folder" the Start tab greys out (settings locked, correct), Preview, Process and Delete results grey out, the button reads "Stop watching" - and the results card still shows the previous run ("9 / 9, Done 0, Skipped 9") and the empty table still says "On the Start tab: choose your songs folder, pick what to do and choose where to save. Then press Preview to see the plan, or Process to make the files." The sentence "Watching the songs folder: new or changed songs are processed as soon as they are complete. Settings are locked until you stop watching." exists only as the first Log line.
- Why: a buyer who walks away does not know whether the program is working, and a buyer who comes back sees a screen that tells them to press Preview.
- Fix: while watching, replace the card title with "Watching <folder name> ..." and a pulsing dot (accent colour), put the Log sentence in the yellow note, and replace the empty-table text with "Waiting for new songs. Songs you add or save in <folder> appear here."

**SS-AUD-09-04 - Medium - Watch folder: the numbers mix in the earlier run**
- Place: `MainViewModel.Run.cs:205-300` (counters kept from the last run), `MainViewModel.Watch.cs:97-103` (each batch is a new run that does not reset the table).
- Measured (`07-watch-new-song.png`, `08-watch-log.png`, `09-watch-changed-song-skipped.png`): after a normal Process of 9 songs, one new song in the Watch folder gives "10 / 10, Done 1, Skipped 9", the old 9 rows stay above the new rows, the log says "Finished: 1 successful, 0 failed, 9 skipped"; in the later session a changed song gave "5 / 5, Done 0, Failed 4, Skipped 1" and "Finished: 0 successful, 4 failed, 1 skipped" with four failures that belong to an earlier run of another folder.
- Why: wrong totals on the screen the buyer trusts.
- Fix: start Watch with a clean table and counters ("Watching: 0 songs processed"), and count only the batch just run plus a running total of this session.

**SS-AUD-09-05 - Medium - Exact copies: the first file by path is kept, so the "original" may be the one that goes to the Recycle Bin, without a question**
- Place: `LibraryChecks.cs:9, 17-61` (first in path order = original), `ExactCopies.cs:8-9, 79-120` (`RecycleBin.Move`), `MainWindow.xaml:574-579` (tooltip: "...Skip: process only the first (by path). Recycle Bin: Process moves the others to the Windows Recycle Bin (Preview only lists them). The first file always stays.").
- Measured (UI Preview and Process, then `songs\lib3` listing; `05-recycle-bin-preview.png`): `Alpha.atex`, `Alpha copy.atex` and `sub\Alpha (1).atex` are identical. "Alpha copy.atex" sorts before "Alpha.atex" (a space sorts before a dot), so the copy stays and the Preview row for `Alpha.atex` reads "Skipped - Exact copy of Alpha copy.atex; Process moves it to the Recycle Bin."; Process did exactly that with no confirmation box, and `sub\Alpha (1).atex` followed. The empty folder `sub` stayed behind. Windows and browsers name copies "(1)", "- Copy", "(2)": the same ordering keeps the copy and bins the original every time the copy's name sorts first.
- Why: the Recycle Bin option is the only place the app touches the buyer's own files; recoverable, but the buyer's first reaction is that the tool binned the right-named file. (Owner rule kept: only the Recycle Bin, never a permanent delete.)
- Fix: keep the file with the shortest name, then the oldest by date, then the first by path; name the rule in the tooltip; show a confirmation with the list before Process ("Move 2 identical copies to the Recycle Bin? Kept: Alpha.atex"); remove folders left empty.

**SS-AUD-09-06 - Medium - The Library tab has a "Duplicates" heading while the tab "Duplicates" means something else**
- Place: `MainWindow.xaml:233` (tab "Duplicates": repeated bars and parts), `:573-581` (heading "Duplicates" on the Library tab: "Exact copies" and "Skip same music").
- Seen (`01-library-tab.png`): a buyer looking for "how do I remove duplicates" meets two places with the same word, one for repeated music inside songs, one for identical files and songs; "Skip same music" and "Exact copies" differ by a subtle rule (the same bytes against the same notes in another file type).
- Fix: rename the Library heading "Identical files" and the check boxes "Skip files that are exact copies" / "Skip songs with the same notes"; add one line under the heading: "Files and songs that repeat, not bars inside a song (that is the Duplicates tab)".

**SS-AUD-09-07 - Medium - `catalog.csv` and `catalog.html`: Excel will convert some cells (predicted), "Exact copy of" is empty in Keep mode, and the page is a plain table**
- Place: `CatalogWriter.cs:18-23` (17 columns), `:25-30, 80-103` (writing), `:105-126` (page style and script), `LibraryChecks.cs:20-23` (copies only marked when the mode is not Keep).
- Measured (files read): header `File, Title, Artist, Album, Key, Key fit, Tunings, Tempo (BPM), Length, Bars, Tracks, Notes per second, Techniques, Level, Same music as, Exact copy of, Status`; values such as Length `3:12`, Key fit `98%`, Tempo `130 (100-140)`, Key `D/Bm | G/Em` for two keys; with "Exact copies = Keep" the column "Exact copy of" is empty for byte-identical files while "Same music as" names the first by path (`Alpha again ...` for `Alpha.atex` and `Alpha copy.atex`), so the catalog does not show that two files are the same file.
- Predicted, not measured (Excel is not installed here; the HTML page was not opened because the browser may not be started): Excel shows `3:12` as a time of day, so the sort by length is wrong; `Tempo (BPM)` as text sorts wrongly; the HTML page is a 13 px table with a sticky header, click-to-sort and nothing else: no search box, no filter by key or level, no row highlight, no sort arrow, no link to the file, a column "File" with relative paths such as `sub\Alpha (1).atex`.
- Why: the catalog is the second big promise of the product ("a list of all your songs"); a buyer opens it right after the first run.
- Fix: write Length as seconds (`192`) with the text in another column or as `3 min 12 s`; make "Exact copy of" always filled; add a search box and a dropdown filter above the table in the HTML page (a few lines of the same script), a sort arrow in the heading, and make the title a link to the file.

### Low

**SS-AUD-09-08 - Low - A tuning typed wrong matches nothing and says nothing about the typo**
- Place: `MainWindow.xaml:589-593` ("Tunings", tooltip "For example: Standard, Drop D, Eb standard. ..."), `SongFilter.cs`.
- Measured (`03-filter-tuning-typo.png`): "Dorp D" gives "Ready 0, Skipped 11" and each row says "Left out by the tuning filter (tuning: Standard)." (the row text is good: it shows what the song has). No line says that "Dorp D" is not a tuning the app knows, no list of what is in the songs. Keys and numbers are validated and give a red line ("C-Am" is not a key. Write keys like C/Am, G/Em or Bb/Gm.).
- Fix: when no song matches, one yellow line: "No song has the tuning "Dorp D". Tunings found in your songs: Standard, Drop D, Eb standard." Offer them as a drop-down.

**SS-AUD-09-09 - Low - "Empty or 0 = any" is true for tempo only; the level boxes reject 0; the key box rejects the dash form the app writes in file names**
- Place: `MainWindow.xaml:588` (hint), `:609-620` (levels), `SettingsValidator.cs:159-176`, `FileNamer.cs` (`{key}` writes `C-Am`).
- Measured (`04-filter-level-zero.png`): Lowest level 0 gives the red line "Lowest level must be between 1 and 10." under the box and the pink panel "Please fix these settings before Preview or Process:"; the defaults show "1" and "10". Keys: `G/Em` works (6 of 11 songs ready), `C-Am` and `X/Y` are rejected with a helpful line. The tooltip for levels ("Level = notes per second ÷ 2 + kinds of playing techniques ÷ 2, counted from the busiest track") is a formula for a number the buyer cannot see until the catalog exists.
- Fix: accept 0 and empty as "any" in the level boxes (the hint promises it), accept `C-Am` as `C/Am`, and shorten the level tooltip to "1 = easy, 10 = hard. The catalog shows every song's level."

**SS-AUD-09-10 - Low - With filters on, the catalog lists every song and marks the left-out ones "Skipped" without saying why**
- Place: `CatalogWriter.cs:25-30` (all songs), column "Status" only.
- Measured (command line, filter "Drop D"): `catalog.csv` has 11 rows, "Delta" `Success` and ten `Skipped` rows with no reason column; the reason ("Left out by the tuning filter") is in `report.csv` and on screen only. A buyer who filters to build a list of Drop D songs gets all songs.
- Fix: add the reason to the catalog's Status ("Skipped - tuning filter") or write only the matching songs when any filter is set (and say so in the tooltip of "Write catalog").

**SS-AUD-09-11 - Low - "Skip same music" writes and then deletes**
- Place: `MainWindow.xaml:580-581` (tooltip "...writes nothing..."), `LibraryChecks.cs:97-110` (`File.Delete` of the files this run wrote).
- Measured: the song was processed, its files made, then removed in the same run ("Skipped: Alpha copy.atex - Same music as Alpha again (same music other file).atex."); the files are only the run's own (never the buyer's), so no data is lost. It takes the time of a full song and the file system sees a created and deleted file.
- Fix: decide "same music" before writing (the fingerprint is known after loading); wording stays.

**SS-AUD-09-12 - Low - Closing the window while watching ends watching silently**
- Place: `MainViewModel.Watch.cs:106-113` (`Dispose` stops the watcher), `:12-13` (documented "it is always off when the app starts").
- Measured: a song copied in 1 s before the window was closed was never processed; no question appeared; after the next start Watch is off and the song is not processed unless "Process" is pressed. A buyer expecting a background tool is not told.
- Fix: a question when closing while watching ("Watching is on. Closing stops it. Close?") and, on the Start tab, one line near the button: "Watching works while this window is open."

**SS-AUD-09-13 - Low - Fields have no accessible names; the drop-down entries read as code**
- Place: `MainWindow.xaml:577-578, 592, 596, 601, 606, 612, 618`.
- UI Automation: Tunings, Keys, the four number boxes and "Exact copies" have Name "" and no help text (the tooltip is on the row); the "Exact copies" entries read `Choice { Value = RecycleBin, Label = Recycle Bin }`. Check boxes are fine. Same fix as SS-AUD-01-12 and SS-AUD-07-05.

**SS-AUD-09-14 - Low - Each Watch batch writes its own `_reports` folder**
- Place: `MainViewModel.Watch.cs:97-103`, `ReportWriter.cs:23-27`.
- Measured: two songs copied in two minutes gave two time-stamped report folders (a third batch, a third folder); a day of downloads makes dozens. See SS-AUD-08-08.
- Fix: one report folder per Watch session, appended.

### Info

**SS-AUD-09-15 - Info - What the Watch folder does right** - It starts only after the songs folder, save folder and settings pass the checks; locks the settings and greys the run buttons (no run while watching); ignores `.crdownload`, `.tmp`, `.part`, `.partial`, `.download` and `~$` files (a half-downloaded song was ignored, and processed within the 7 s I waited after it was renamed to `.atex`; the code waits 2 s of quiet plus a 1 s look); processes a copied-in song within the same 7 s; never reads its own output; "Stop watching" works at once and a song added after it is not processed (checked); the one-run-at-a-time queue is in the code (`MainViewModel.Watch.cs:84-104`; a long run was not made while songs arrived).

**SS-AUD-09-16 - Info - What the filters do right** - "Left out by the tuning filter (tuning: Eb standard, Standard)." and "Left out by the tempo filter (tempo: 140 BPM)." tell the buyer what each song has; `G/Em` kept 6 of 11 songs; a tempo range of 105-125 kept the songs at 110 and 120; the red lines for wrong numbers ("Highest tempo must be at least the lowest tempo.") are plain and sit under the box and in the pink panel; the Preview shows the Recycle Bin plan before anything is moved.

**SS-AUD-09-17 - Info - Demo against Full, and owner rules** - The Library tab has the same 17 controls, texts and tooltips in both builds (UI Automation lists compared). The Demo's 10-song limit counts only songs written; "Library catalog only" is not limited. The Recycle Bin is the only place the app touches the buyer's own files and nothing is deleted for good there; "Skip" leaves files in place (checked). The tab labels follow "1 to 3 plain musician words".

**SS-AUD-09-18 - Info - Not seen in a browser** - `catalog.html` was read as source and as rows; the browser may not be started in this audit, so its look and the click-to-sort were not seen (the sort script is in `CatalogWriter.cs:112-126`: numbers sorted as numbers, text without case, second click reverses).

**SS-AUD-09-19 - Info - "Library catalog only" in Preview** - The row status reads "Done" with the note "Described in the catalog (no song files are written)" while the chip above counts it as "Ready"; harmless wording difference (`02-catalog-only-preview.png`).

## 3. Coverage table

"ok" = tried in the running builds and nothing to report. Source lines are from the worktree at main `1b7a9ee`.

### 3.1 Library tab controls and texts

| Item (label / control) | Source | Tried in | Verdict |
|---|---|---|---|
| Tab "Library" | `MainWindow.xaml:569` | Both | ok |
| Hint "Find copies, make a list of all songs (catalog), and choose which songs are processed." | `:572` | Both | ok |
| Heading "Duplicates" | `:573` | Both | -06 |
| "Exact copies": Keep / Skip / Recycle Bin + tooltip | `:574-579`, `Choices.cs:138-143` | Both; all three run | -05, -13 |
| "Skip same music" + tooltip | `:580-581` | Demo and command line | -11, -06 |
| Heading "Catalog" and "Write catalog" + tooltip (mentions "Catalog only" under Output) | `:583-585` | Both; on, off | -07, -10 |
| Heading "Filters" and hint "Only songs that match are processed. Empty or 0 = any." | `:587-588` | Both | -09 |
| "Tunings" box + tooltip | `:589-593` | Both; "Drop D", "Dorp D" | -08, -13 |
| "Keys" box + tooltip + red message | `:594-598` | Both; G/Em, C-Am, X/Y | -09, -13 |
| "Lowest tempo" / "Highest tempo" + tooltips + red messages | `:599-608` | Both; 105-125 and 130/100 | ok; -13 |
| "Lowest level" / "Highest level" + tooltips + red messages | `:609-620` | Both; 0 | -09, -13 |
| Pink "Please fix these settings..." panel | `MainWindow.xaml:706-721` | Demo | ok |
| "Left out by the ... filter" notes | `SongFilter.cs`, `MainWindow.xaml:748-755` | Demo | Info -16 |
| Messages from "Exact copy of ...; Process moves it to the Recycle Bin." / "moved to the Recycle Bin." | `LibraryChecks.cs:40-61` | Demo and command line | -05 |
| Keyboard focus and accessible names of the tab | `:577-618` | Both (UI Automation) | -13 |

### 3.2 Catalog and Watch folder

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| `catalog.csv` columns, values, encoding | `CatalogWriter.cs:18-23, 25-60` | Command line, file read | -07, -10 |
| `catalog.html` page | `CatalogWriter.cs:66-126` | read as source only | -07; Info -18 |
| Catalog when "Catalog only" and "Write catalog" is off | `ScoreWriters.cs:38-52` | Command line | ok (written) |
| Catalog with filters | `CatalogWriter.cs:25-30` | Command line | -10 |
| "Same music as" and "Exact copy of" columns | `LibraryChecks.cs:17-95` | Command line | -07 |
| Recycle Bin move, empty folders left | `ExactCopies.cs:79-120` | Demo (on a temp copy) | -05 |
| Button "Watch folder" / "Stop watching" + tooltip | `MainWindow.xaml:648-649`, `MainViewModel.Watch.cs:16-28` | Demo | -03 |
| Starting (checks, disk space, locked settings, Log line) | `MainViewModel.Watch.cs:44-67` | Demo | -03 |
| What the buyer sees while it waits | `MainWindow.xaml:657-690, 770-780` | Demo | -03, -04 |
| A new download arriving, temporary file endings | `FolderWatcher.cs:13-16, 56-93`, `WatchedFiles.cs` | Demo | Info -15 |
| A changed song | `MainViewModel.Watch.cs:84-104`, `PartWriter.cs:30` | Demo | -02 |
| Counts after a Watch batch | `MainViewModel.Run.cs:205-300` | Demo | -04 |
| Report folder per batch | `ReportWriter.cs:23-27` | Demo | -14 |
| Stopping | `MainViewModel.Watch.cs:69-77` | Demo | Info -15 |
| Closing the app while watching | `MainViewModel.Watch.cs:106-113` | Demo | -12 |
| The Log tab while lines are added | `MainWindow.xaml.cs:23, 59-66`, `MainWindow.xaml:804-815` | Demo | -01 |
| Demo against Full | `MainWindow.xaml:569-623` | Both | Info -17 |

## 4. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish; (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish (alignment, spacing, sizes, wording, states) | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Library tab (`01-library-tab.png`) | Mostly: headings and defaults are safe (Keep, catalog on, no filters); "Duplicates" is ambiguous | Clean: aligned labels, 32 px boxes on a 4 px grid, hint line per section; red line under a bad number is clear; the number boxes shift the layout when the red line appears | Fluent look; a drop-down of the tunings and keys found in the songs would match a modern filter | -06, -08, -09 |
| Exact copies and the Recycle Bin | Yes for the choice; no for which file stays | The Preview row is clear | Windows asks before moving files | -05 |
| catalog.csv in Excel | Partly | Header words fine; times and dates risk | Below: no table style, no formats | -07 |
| catalog.html (source only) | Yes: "Click a column heading to sort" | Plain grid, small text, no search, no sort arrow | Below a modern data table | -07, Info -18 |
| Watch folder button and the waiting screen | No: the screen does not say it is watching | Locked, greyed controls are right; the results card and the empty text are wrong for the state | A Windows 11 app would show a status bar or InfoBar with a live dot | -03, -04 |
| Watch result of a new or changed song | Partly: new songs yes, changed songs no | Rows appended below the old ones, counts mixed | n/a | -02, -04 |
| Log tab | n/a | Compact log lines; can crash the window while lines arrive | Below | -01 |
| Accessibility | No: unnamed boxes, code-like entries | n/a | Below | -13 |

## 5. Proposed changes that alter the layout (for the SS-AUD-SUM yes or no)

1. **Watching state** (-03, -04): before = the previous run's card and the "press Preview" empty text; after = card title "Watching <folder>" with an accent dot, counters starting at 0 for the session, empty-table text "Waiting for new songs", the Log sentence in the yellow note.
2. **Filters** (-08, -09): before = free-text boxes; after = the same boxes with a suggestion list of the tunings, keys and tempo range found in the songs (filled after the first Preview).
3. **catalog.html** (-07): before = a plain table; after = a search box and filter row above the table, sort arrows, the title as a link to the file.

## 6. Not covered and why

- Real songs of several formats (none in the repo, `input/` not allowed): the "Techniques" column and the level formula were checked on songs without techniques; tunings, keys and tempi only on my songs.
- The look of `catalog.html` in a browser, and Excel (not installed): see -07 and Info -18.
- A long Watch session, many songs arriving at once, a network folder or a USB stick as the Watch folder (not run).
- The Log-tab failure with a real mouse (-01), and how often it happens at normal speed.
- 125 % and 150 % display scaling, high contrast, dark theme (display settings may not be changed).
- A Recycle Bin on a second drive or a network drive (the code leaves such files in place and says so; not run).

## 7. Cleanup and state

- Processes started by me: Demo PIDs 16264 and 3720 (both ended by the window failure of -01, not by me), 18004, 23468; Full PID 22436. At the end 23468 and 22436 were closed with `CloseMainWindow` by exact PID, 18004 was already gone; a check of the process list showed none of mine left. Command-line runs ended by themselves.
- Watch folder: turned off ("Stop watching") at the end of each session and by closing the window; it only ever pointed at `ss-aud4\watch`.
- Settings: `%AppData%\ScoreShaper\settings.json` was copied to `ss-aud4\settings-backup` (SHA-256 starts `4f00d7642c5a`) before my first run. The file is shared by every agent's window and my windows rewrote it on close (other agents' windows did too); at the end I copied my backup back (the hash matches again). `presets.json` did not exist and was not created; the old folder `settings-backup` inside `%AppData%\ScoreShaper` was not touched. `%TEMP%\.net\ScoreShaper` was not touched. The problem files in `%LocalAppData%\ScoreShaper\logs` (the app keeps the newest 20; two bursts of them are the failures of -01) were left for the fix task.
- The Recycle Bin received only copies from my temp folder (`Alpha.atex`, `Alpha (1).atex`); the Recycle Bin was not emptied.
- The repo and the app were not changed. Songs, outputs, scripts and screenshots were in `C:\Users\GS\AppData\Local\Temp\claude\ss-aud4`, deleted at the end after the pictures for the three reports were copied to `docs/audits/SS-AUD-07`, `-08` and `-09`.

# SS-AUD-04 - Consumer audit: Duplicates tab, Patterns and the riff library

Written 2026-11-20. Audit only: no code, text, store page or setting file was changed (the settings file was copied before the first start and put back byte for byte, see section 7). Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say so ("needs real users").

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 2 |
| Medium | 7 |
| Low | 8 |
| Info | 6 |
| **Total** | **23** |

No result was wrong: every left-out bar, every kept riff and every file count was checked against an independent count (section 1). The trouble is in what the buyer is told.

The three that would lose a sale first:
1. **SS-AUD-04-01 (High)** - the default job leaves out most of a song (24 of 32 bars in my test) and the results table never says so: the columns that explain it ("Patterns", "Left-out repeats", "Same as") sit far to the right, behind "More columns" and a horizontal scroll. A buyer sees "Ready" and a part with fewer bars than the song and thinks music was lost.
2. **SS-AUD-04-02 (High)** - the run summary disagrees with itself and with the files: the riff library on 20 songs says "Done 17 / Skipped 3" while only 8 songs saved a file (Preview said "Ready 16 / Skipped 4"); a song that is an exact copy is "Skipped" in Preview and "Done" after Process.
3. **SS-AUD-04-03 (Medium, but it is the promise of the preset)** - "so you practise each riff once" is not literally true: one-bar repeats stay inside a part (bar 1 and bar 3 of the kept part are the same riff), and the same music written as .mid keeps twice as many bars as written as .gp.

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | Main session worktree at main `1b7a9ee`, built in Release (Full edition, `ScoreShaper 1.2.1`, has the Play button). The Demo build a buyer gets today: `ScoreShaper-Demo-1.2.1-win-x64.zip` copied from `release\out`, SHA-256 checked (`7AEE9EC6...7FD0`, matches the `.sha256.txt`); the Full 1.2.1 zip was checked the same way (`E84E0E5D...E2E6`). The Duplicates, Tracks and Pitch tabs were dumped in both builds (every visible text, check box, button and field): identical in controls, labels and wording; the only differences are the "Buy the full version" button (Demo only) and the Play button (only the worktree build has it; the 1.2.1 zips do not). Line numbers below are from the worktree. |
| Songs | Only songs I generated (invented music, no real artist; nothing from `input/`): 8 duplicate-test songs `D01..D10` (4-bar riff blocks repeated 6 times; transposed and octave copies; palm-muted copies; one note different; guitar and bass playing the same notes; silent bars; two bars only), 3 "across songs" songs `X01..X03` (X03 is an exact copy of X01), 20 riff-library songs `L01..L20` (guitar + bass, 8 one-bar riffs each, drawn from 24 invented riffs, some shifted by +2 semitones or +12), and the same `D01..D03` converted to Guitar Pro (.gp) and MIDI (.mid) with the app's own presets to compare formats. The repo's `tests/` folders hold no song files (the tests build songs in code), so "real songs of several formats" means these converted files; see section 6. |
| Independent count | `tools/expect-riffs.mjs` (my script) read the 20 alphaTex files and counted distinct bars per instrument, treating a shifted or octave copy as the same riff: 24 for guitar, 24 for bass. The app wrote exactly 24 files in `Guitars` and 24 in `Bass`. |
| Display | 1 screen 1920x1200, 100 % scale, Windows 11 build 26300, light theme, no high contrast, English (US). I did not change any Windows display setting. Window 1280x860 (default size). |
| Tools | Windows UI Automation (control tree, values, tab order), PrintWindow screenshots, mouse hover for tooltips, my own pixel-contrast measurement (`tools/contrast.ps1`), `report.csv` and `part-index.tsv` of each run. Three other agents were driving ScoreShaper at the same time; windows were found by process id only. |

Screenshots are in `docs/audits/SS-AUD-04/`.

## 2. Findings

### High

**SS-AUD-04-01 - High - What was left out is not visible: the explaining columns are off-screen and the Notes column is empty**
- Place: Parts grid `MainWindow.xaml:740-771` (columns "Patterns", "Left-out repeats", "Same as", "Tracks" are inside "More columns", `:731-732`, and come after Song, Part, Status, Notes, Key, Level, Bars, Section, New files, Cut at); `ResultRow.cs:60-61`; empty first-run text `:774-777`.
- What the buyer sees (measured, `01-preview-columns-off-screen.png`): default preset, 1280x860 window, "More columns" ticked: the visible columns are Song, Part, Status, Notes (empty) and half of Key. "Left-out repeats" is the 12th of 14 columns and starts far outside the 610-px-wide grid (the grid needs a horizontal scroll bar; the thumb in the picture is about a third of the track). For `D01` (32 bars) the row says "Part 1, Ready, bars 1-4, 25-28"; the text "bars 5-8 left out: repeat of bars 1-4; ... bars 29-32 left out: repeat of P2" exists only far to the right. Without "More columns" the buyer sees no sign at all that 24 bars were taken out.
- Why it costs a sale: the default preset ("Split + match + remove duplicates", `PresetGuide.cs:24-25`) removes music. A buyer who compares the new file with the song finds bars missing and nothing on screen that says "this was on purpose". That reads as data loss, the one thing a song-library tool must not do.
- Fix: put one plain sentence in the Notes column of every part that had music left out ("5 repeated blocks (20 bars) left out - same as bars 1-4"); keep the details columns where they are. Also show Notes before Key/Level/Bars. Before / after: before = blank Notes, details off-screen; after = the sentence is the first thing in the row and the Patterns/Left-out columns remain for people who want the bar numbers.

**SS-AUD-04-02 - High - The run summary does not match Preview, the table or the files**
- Place: chips `MainWindow.xaml:679-690` (counts), `MainViewModel.Run.cs:224-244` (`ShowResult`), `BatchProcessor.cs` (song status), part status text `ResultRow.cs:76-83`.
- Measured, riff library preset on `L01..L20` (`03-riff-library-done-17.png`): Preview "Ready 16 · Skipped 4". Process: "Done 17 · Failed 0 · Skipped 3". Files written: 48, all from 8 songs (L01-L07, L09); 12 songs wrote nothing and the log lists "Skipped" for their parts. Second example, `X01..X03` with "Also across songs" (`02-duplicates-tab-across-songs.png`): Preview "Ready 2 · Skipped 1"; Process "Done 3 · Failed 0 · Skipped 0" although both parts of `X03` are shown as "Skipped" in the table and no `X03` file exists. In the Demo the same riff run says "Done 10 · Skipped 10" (`04-demo-riff-library-10-of-20.png`), which is correct because of the 10-song limit.
- Why it costs a sale: the summary is the first thing read after a run. "Done 17" followed by 8 folders makes the buyer wonder where 9 songs went; Preview promised something else. This is the same kind of mismatch as AUD-01-05 (Demo) but it happens in the Full build.
- Fix: count a song as "Skipped (same music as ...)" when none of its parts was written, in Process as well as in Preview; make Preview and Process use one rule; add a chip text or note under the counts: "12 songs added no new riffs (all their riffs were already saved)".

### Medium

**SS-AUD-04-03 - Medium - "each riff once" is approximate, and the same music gives different results as .mid and .gp**
- Place: `PresetGuide.cs:24-25` ("so you practise each riff once"), `WizardSettings.cs:133-134` (shortest Pattern 2 bars), `MainWindow.xaml:257-266`.
- Measured: `D01` (blocks A B A C repeated, then D D B C) with the default preset keeps `bars 1-4, 25-28`: the kept part holds riff A at bar 1 and again at bar 3 and D at bars 25 and 26, because a repeat has to be at least 2 bars long ("Shortest Pattern (bars)" = 2). The 1-bar riff preset is the only one that removes 1-bar repeats. Second, `D03` (A B with palm muting, repeated 4 times): `.atex` and `.gp` keep 2 bars ("bars 3-8 left out: repeat of bars 1-2"); the same music as `.mid` (no palm-mute marks, so the bars are identical) keeps 4 bars ("bars 5-8 left out: repeat of P1"): the repeat inside the kept 4 bars is not removed. D01 and D02 give identical results in .atex, .gp and .mid.
- Why: a buyer who tests the promise with a riff he knows finds it twice in the output; the same song as MIDI and as Guitar Pro behaves differently without a reason he can see.
- Fix: change the sentence to "leaves out music that repeats (blocks of 2 bars or more)" and make the Pattern finder prefer the shortest repeating block (so MIDI and GP agree); or add the "Shortest Pattern" default 1 to the riff presets only. Needs the owner's say before the matching rule changes.

**SS-AUD-04-04 - Medium - One idea, six words: Pattern, repeat, duplicate, copy, same music, exact copy**
- Place: tab and section names `MainWindow.xaml:233, 268`; hint `:236` ("Music that repeats is called a Pattern (P1, P2 ... in the results)"); column "Left-out repeats" `:765`; "Same as" `:767`; notes "Same music as X01 song one.atex · Part 1." (`SongProcessor.cs:395, 405`, `LibraryChecks.cs:111, 169`); csv header "removed duplicates" and "same as" (`ReportWriter.cs:15`); preset group "Leave out repeated music" (`PresetGuide.cs:14`); Library tab: section "Duplicates", "Exact copies", "Skip same music" (`MainWindow.xaml:573, 576, 580`); Tracks tab: the track change "Duplicate" (`Choices.cs:92`).
- What the buyer sees: the tab "Duplicates" contains a section "Duplicates" and a drop-down "Remove"; the same word "Duplicate" is a track change that copies a track; the Library tab has another "Duplicates" section about whole files. The table says "Left-out repeats", the report says "removed duplicates", a skipped row says "Same music as". "Pattern" (capital P, in the middle of a sentence) is the app's own word.
- Fix: choose two words and use them everywhere: "repeat" for music that comes again inside a song ("Repeats" tab or section, "Left-out repeats", csv "left-out repeats") and "copy" for whole songs/files ("Exact copies", "Same music as"); rename the track change "Duplicate" to "Copy track"; write "pattern" in lower case or drop the capital; keep "P1, P2" only as labels in the table. Needs real users to pick the words; the owner's rule that setting labels have 1-3 plain words still holds.

**SS-AUD-04-05 - Medium - "Remove" has five choices that need a 330-character tooltip**
- Place: `MainWindow.xaml:268-273` (tooltip `:269`), `Choices.cs:18-25` ("Off", "Whole song", "After split", "Both", "Repeated parts").
- What the buyer sees: a drop-down "Remove" under a heading "Duplicates". "After split" and "Repeated parts" both end in "Skipped" parts, "Whole song" and "Both" end in "bars left out" text (measured, `D01` with Every 4 bars: Whole song and Both give 2 parts, After split and Repeated parts give 8 rows of which 6 "Skipped"). The tooltip explains it in four sentences; the words alone do not.
- Fix: rename to what the buyer gets: "Leave out repeated bars" (= Whole song), "Leave out repeated parts" (= Repeated parts), "Both" and "After split" as one entry "Bars, then parts"; show the one-line meaning under the box (like the preset description). Check the five-to-three reduction with the owner.

**SS-AUD-04-06 - Medium - The riff library table cannot be read: guitar and bass rows look the same, and most rows are "Skipped"**
- Place: grid `MainWindow.xaml:745-770` (the "Tracks" column is in "More columns"), `ResultRow.cs:57-62`.
- Measured (`03-riff-library-done-17.png`): `L01` shows parts 1-8 for the guitar and then parts 1-8 again for the bass with the same Song and Part values; the only difference is the file name and the hidden Tracks column. The run has 320 rows (20 songs x 2 tracks x 8 bars), 48 "Done" and 272 "Skipped / Same music as ..." (`report.csv`), and there is no filter for "written" parts (only "Show only failed").
- Why: this is the preset the store text sells ("every riff once in all your songs"); the buyer's first look at the result is a wall of repeated rows.
- Fix: put the instrument in the Part column of this preset ("Guitar 3", "Bass 3") or show the Tracks column by default; add a "Hide skipped" check box next to "Show only failed"; and show one summary line above the grid: "48 riffs saved (24 Guitars, 24 Bass) from 20 songs".

**SS-AUD-04-07 - Medium - The Duplicates tab fields have no accessible names and the lists read as records**
- Place: `MainWindow.xaml:240, 251, 259, 264, 271, 276, 281` (no `AutomationProperties.Name`), items from `Choices.cs`.
- Measured (UI Automation): the three combo boxes and the three number boxes have Name ""; the items of "Compare" and "Remove" are named "Choice { Value = AfterSplitting, Label = After split }"; the slider has a nameless child. Same cause as AUD-01-12 and AUD-02-12; listed here because every control of this tab is affected.
- Fix: `AutomationProperties.Name` or `LabeledBy` on the six fields; give `Choice<T>` a `ToString()` that returns the label (one change fixes every drop-down of the window).

**SS-AUD-04-08 - Medium - "Also across songs": the tooltip says files are deleted, the run only skips them, and a Demo user cannot tell what is compared**
- Place: `MainWindow.xaml:284-285` (tooltip: "...is left out and its files are deleted. Uses Compare, Match transposed and Match octave copies; Similarity is not used."), `PartRegister.cs:8-17`, `BatchProcessor.cs:119-128`.
- Measured (`X01..X03`): the exact copy `X03` wrote no files at all (no folder; `part-index.tsv` in `_reports` remembers the kept parts). So nothing was "deleted"; the tooltip says it is. The tooltip also says "Match octave copies" for the box called "Match octaves". A buyer who reads "its files are deleted" next to a button that works on a save folder full of his songs will not tick it.
- Fix: "A part that has the same music as a part in another song is not written (the first one is kept)." Use the label wording ("Match octaves") in the tooltip.

**SS-AUD-04-09 - Medium - Greyed "Copies to keep" and "Which copies" explain nothing**
- Place: `MainWindow.xaml:274-283` (`IsEnabled` follows "Remove"; tooltips set without `ToolTipService.ShowOnDisabled`).
- Measured: with "Remove" = Off the two rows are grey (label contrast 1.7:1) and hovering for 1.8 s shows no tooltip (`Copies to keep` and `Which copies` probes). Other rows of the app set `ShowOnDisabled` (`:212`, `:443`), so the behaviour is inconsistent.
- Fix: add `ToolTipService.ShowOnDisabled="True"` and "Used when Remove is not Off", or hide the two rows while Remove is Off.

### Low

**SS-AUD-04-10 - Low - The two-bar default makes "Longest Pattern (bars)" 16 and "Shortest" 2 look like facts about the song**
- Place: `MainWindow.xaml:257-266`. The labels are "Shortest Pattern (bars)" / "Longest Pattern (bars)" and the check message is "Shortest Pattern must be between 1 and 64." (`SettingsValidator.cs:89-93`). Fine as settings; the hint on top does not say what a Pattern length of 2 means for 1-bar riffs (see -03). Fix: add "2 = repeats of 2 bars or more count; use 1 for one-bar riffs" to the tooltip of "Shortest Pattern".

**SS-AUD-04-11 - Low - "Match across tracks": the Patterns column does not show what the tooltip promises**
- Place: `MainWindow.xaml:255-256`. Measured: guitar and bass playing exactly the same notes (`D05b`): the Patterns column says "P1" with the box off and with it on. Guitar and bass playing different rhythms (`D05`): "P1" with it off, "P1, P2" with it on. With it off the ID "P1" is used again for different music on each track and the column does not name the track. Fix: show "Guitar P1, Bass P1" (or one ID per track) or drop the toggle from the main view; confirm the rule with the owner.

**SS-AUD-04-12 - Low - "Folder per instrument first" together with the default "Folder per track" repeats the instrument in the path**
- Place: `MainWindow.xaml:529-535`. Measured with "Split guitar, bass and drums separately" plus the check box: `Bass\P01 band ...\Bass\P01 band ... - 01 - Section A.gp`. Fix: when "Folder per instrument first" is on, leave out the second instrument folder.

**SS-AUD-04-13 - Low - Left-out text is long and the numbers are bars, not parts**
- Place: `ResultRow.cs:60`; text such as "bars 5-8 left out: repeat of bars 1-4; bars 9-12 left out: repeat of bars 1-4; ..." (six clauses for `D01`). Fix: merge equal clauses: "bars 5-24 left out (5 copies of bars 1-4)".

**SS-AUD-04-14 - Low - "Skipped" rows say "Same music as X01 song one.atex · Part 1." but not where the kept music is**
- Place: `SongProcessor.cs:395, 405`. The skipped part names the other song and part, not its output file. Fix: name the file ("saved as X01 song one - 01 - Section A.gp").

**SS-AUD-04-15 - Low - Secondary text is light, disabled text barely readable (measured)**
- Place: `App.xaml:63-73` (`Hint` style). Measured from the screenshots: the hint at the top of the tab 3.13:1 (`#8F8F8F` on `#FBFBFB`), the empty-table text 3.17:1, disabled labels ("Copies to keep", "Custom tracks", "Retune tracks", "Move chosen songs") 1.7:1. WCAG 2.2 AA asks 4.5:1 for text this size; disabled controls are exempt but 1.7:1 is below what reads comfortably. Primary text 12.03:1 and the red error text 5.33:1 pass. Same as AUD-01-15. Fix: hints in the primary text colour at 13 px; disabled text one step darker.

**SS-AUD-04-16 - Low - Slider without marks, two names for the same row**
- Place: `MainWindow.xaml:247-254`. The "Similarity" row is a bare slider between 50 and 100 with "100 %" beside it; no tick marks, no end labels. The Duplicates tab also has a heading "Matching" and a row "Compare" that both mean "what counts as the same". Fix: tick marks at 50, 75, 100; the tooltip text as a grey line under the slider ("100 % = exactly the same notes").

**SS-AUD-04-17 - Low - Errors appear twice**
- Place: `MainWindow.xaml:254, 261, 266, 278` and the pink panel `:706-721`. A Pattern value of 0 shows "Shortest Pattern must be between 1 and 64." under the field and again in "Please fix these settings before Preview or Process:" (measured, `Preview` stays greyed). Same cause as AUD-01-02; here it is a correct error, only shown twice.

### Info

**SS-AUD-04-18 - Info - What was checked and is correct (note by note and file by file)**
- Default job on `D01..D10`: the bars left out are exactly the repeated blocks (bars 5-24 and 29-32 of `D01`); the kept part holds the first copy; "Copies to keep" 2 with "Which copies" First keeps the first two copies (bars 1-8) and with Last the last two (bars 17-24), as the tooltips say; "Compare" Exact keeps the palm-muted copy that "Notes and rhythm" removes; "Match transposed" removes the +2 and +12 copies, "Match octaves" only the +12 copy; Similarity 85 % and 90 % treat the one-note-different 2-bar pattern as the same (15 of 16 notes = 94 %); "Remove" Off / Whole song / After split / Both / Repeated parts give the results the tooltip describes; "Leave out silent parts" writes no file for the silent bar and writes `D06 ... bar 002.gp` when it is off.
- Riff library: 24 Guitars + 24 Bass files, equal to my independent count; a second run into the same folder writes nothing new ("Skipped 20, Output files already exist", `report.csv`), the 48 files are unchanged.
- Exact copy `X03` is not written with "Also across songs"; Preview shows it as "Skipped", Process (see -02) as "Done".
- Invalid values: 0 and 100 for the pattern lengths and "Longest 1 < Shortest 2" are refused with plain text ("Longest Pattern must be at least the shortest Pattern.").

**SS-AUD-04-19 - Info - Demo against Full**
- The Duplicates, Tracks and Pitch tabs are identical (control dump of both builds). The riff preset on 20 songs in the Demo: Preview "Ready 16 · Skipped 4", Process "Done 10 · Skipped 10", yellow note "Demo version: 10 of 20 songs were processed (at most 10 per run)..." and 24 + 24 riff files (the first ten songs already contained all 24 riffs). On a real library the Demo would give only the riffs of its first ten songs; the note says why. Compare AUD-01-05/-06.

**SS-AUD-04-20 - Info - Keyboard use of the tab**
- Tab order (measured): Compare, Match transposed, Match octaves, Similarity slider, Match across tracks, Shortest, Longest, Remove, Also across songs, the splitter, then the buttons; disabled rows are skipped. Order follows the picture. The splitter is a Tab stop (AUD-01-11).

**SS-AUD-04-21 - Info - Owner rules seen from the buyer's side (no change proposed)**
- "Exact copies go to the Recycle Bin, never permanent delete" (Library tab `:576-579`) was not part of this tab; the Duplicates tab never deletes a song. "Same-music songs only skipped" matches "Also across songs" (-08 is about the tooltip only). Setting labels are 1-3 words ("Copies to keep", "Which copies"), as agreed.

**SS-AUD-04-22 - Info - Formats**
- The same three songs as `.atex`, `.gp` and `.mid`: key, bar numbers, Patterns and left-out text are identical for `D01` and `D02`; `D03` differs (-03). MIDI rows name the track "Guitars (track 1)", `.gp` and `.atex` "Guitar".

**SS-AUD-04-23 - Info - What is good**
- The first-run hint under the tab title explains the word Pattern in one sentence; the tooltips are specific (they quote the other settings that matter); the preview shows the left-out bars before anything is written; every changed run is reproducible from `report.csv` (columns "Patterns", "removed duplicates", "same as"); the re-run protection (`part-index.tsv`) keeps a library from filling with copies.

## 3. Coverage table

"ok" = tried in the running build and nothing to report. Source lines from the worktree at main `1b7a9ee`. "Both" = Demo and Full.

### 3.1 Duplicates tab

| Item (label / text) | Source | Tried in | Verdict |
|---|---|---|---|
| Tab header "Duplicates" (shown only with "Show all settings") | `MainWindow.xaml:233` | Both | -04 |
| Hint "Music that repeats is called a Pattern (P1, P2 ... in the results). Here you choose when bars count as the same and whether repeats are left out." | `:236` | Both | -15 (contrast), -04 |
| Section title "Matching" | `:237` | Both | -16 |
| "Compare" drop-down: "Notes and rhythm", "Exact"; tooltip "Notes and rhythm: pitch and timing only. Exact: also playing techniques and dynamics." | `:238-242`, `Choices.cs:12-16` | Both | -07 (names); ok otherwise (-18) |
| "Match transposed" + tooltip "The same music moved up or down by any number of semitones." | `:243-244` | Both | ok (-18) |
| "Match octaves" + tooltip "The same music moved up or down by whole octaves only." | `:245-246` | Both | ok (-18) |
| "Similarity" slider 50-100, label "100 %", tooltip "How many of the notes must match. Below 100 % means "nearly the same"." | `:247-254`, `SettingEnums.cs:70-71` | Both | -16, -07 |
| "Match across tracks" + tooltip | `:255-256` | Both | -11 |
| "Shortest Pattern (bars)" 1-64, tooltip, error text | `:257-261`, `SettingsValidator.cs:89-93` | Both | -10, -17 |
| "Longest Pattern (bars)" 1-64, tooltip, error text | `:262-266`, `SettingsValidator.cs:90-93` | Both | -17 |
| Section title "Duplicates" | `:268` | Both | -04 |
| "Remove" drop-down (Off, Whole song, After split, Both, Repeated parts) + 330-character tooltip | `:269-273`, `Choices.cs:18-25` | Both | -05, -07 |
| "Copies to keep" 1-99 + tooltip "How many copies of each Pattern stay in." + error text | `:274-278`, `SettingsValidator.cs:97-100` | Both | -09, ok (-18) |
| "Which copies": First, Last + tooltip | `:279-283`, `Choices.cs:27-31` | Both | -09, ok (-18) |
| "Also across songs" + tooltip | `:284-285`, `PartRegister.cs` | Both | -08 |
| Pink "Please fix these settings..." panel for this tab's errors | `:706-721` | Both | -17 |
| Tab order, accessible names | measured | Both | -07, Info -20 |

### 3.2 Results about repeats (Parts grid, report, notes)

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Columns Song, Part, Status, Notes, Key, Level, Bars, Section, New files | `MainWindow.xaml:745-760` | Both | -01 |
| "More columns" check box + tooltip "Also show where each part was cut, its Patterns, left-out repeats and tracks." | `:731-732` | Both | -01 |
| Columns Cut at, Patterns, Left-out repeats, Same as, Tracks | `:761-770` | Both | -01, -06, -13 |
| Status words Ready / Done / Skipped / Failed | `ResultRow.cs:76-83` | Both | -02 |
| Text "bars 5-8 left out: repeat of bars 1-4" / "repeat of P2" | `DuplicateRemover.cs:14` | Both | -13 |
| Text "Same music as X01 song one.atex · Part 1." | `SongProcessor.cs:395, 405`, `LibraryChecks.cs:111, 169` | Both | -14, -04 |
| Chips Ready / Done, Failed, Skipped; "3 / 3"; "Total time" | `MainWindow.xaml:657-690` | Both | -02 |
| Log lines ("Skipped: L10.atex · Bass Part 7 — Same music as ...") | `MainViewModel.Run.cs`, `log.txt` | Both | ok |
| `report.csv` columns "Patterns", "removed duplicates", "same as", "boundary" | `ReportWriter.cs:15` | Both | -04 |
| `part-index.tsv` (riff register) | `PartRegister.cs:14-28` | Both | ok (-18) |
| Empty-table text before the first run | `MainWindow.xaml:774-777` | Both | -15 |

### 3.3 Patterns, riff library presets and related settings

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Preset "Split + match + remove duplicates" and its sentence "...so you practise each riff once." | `BuiltInPresets.cs:6`, `PresetGuide.cs:24-25` | Both | -03 |
| Presets "Practice loops: 4 bars, each once", "Each section once", "Remove duplicate Patterns", "... in any key" | `BuiltInPresets.cs:24-66`, `PresetGuide.cs:30, 35, 45-47` | Both (D01 run) | ok |
| Preset "1-bar riffs, each once in all songs" | `BuiltInPresets.cs:192-211`, `PresetGuide.cs:43-44` | Both (20 songs) | -02, -06 |
| "Leave out silent parts" (Split tab) + tooltip | `MainWindow.xaml:224-225` | Both | ok (-18) |
| "Folder per instrument first" + tooltip (Output tab) | `:534-535` | Both | -12 |
| "Folder per song", "Folder per track" (greyed unless File per track) | `:529-533` | Both | -12 |
| Library tab "Duplicates", "Exact copies", "Skip same music" (vocabulary only) | `:573-581` | seen | -04 |
| Words Pattern, repeat, duplicate, same music, exact copy | see -04 | Both | -04 |
| Demo limit note on a riff run | `BatchProcessor.cs:275-279` | Demo | Info -19 |
| Real songs of several formats | converted `.gp`, `.mid` of D01-D03 | Both | Info -22 |

## 4. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish; (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish (alignment, spacing, sizes, wording, states) | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Duplicates tab, matching block | Partly: the defaults are right and the hint explains "Pattern", but nobody must change anything; the words (Compare, Exact, Similarity) need the tooltip | Clean: labels left, controls right on the same 4-px rows, 316-px fields; hint contrast 3.13:1; heading "Matching" and row "Compare" overlap in meaning | Fluent controls, slider with accent colour; Windows 11 settings pages group with a description line under each row, here the description is a tooltip | -04, -15, -16 |
| Duplicates tab, "Remove" block | No: five choices and a 330-character tooltip; two of them look the same | Disabled rows 1.7:1 and silent | Windows 11 hides or explains unavailable rows | -05, -09 |
| "Also across songs" | No: "files are deleted" frightens, effect shown only after a run | Check box, aligned | A check box with a helper line is the Windows 11 pattern | -08 |
| Results about repeats (Parts grid) | No: the reason for "fewer bars" is off-screen to the right; Notes empty | Good type and row spacing; text of the details is long; 14 columns in 610 px | Windows 11 apps show an InfoBar or a short line; a 14-column data grid is closer to a spreadsheet | -01, -06, -13 |
| Chips and counts after a run | Yes at first look, but the numbers disagree | Chips with dots clear | Matches; the wrong count is the problem | -02 |
| Riff library run (20 songs) | Partly: first success needs the preset name "1-bar riffs..." and then 320 rows | 320 rows, 272 "Skipped" | A summary card plus a list would match; a raw list does not | -02, -06 |
| Empty / busy / error / success states of the tab | Empty: fine (hint). Error: red text under the field and again in the pink panel. Busy: not applicable (runs are seconds). Success: see -02 | Error text 5.33:1, good | Windows 11 shows one error, not two | -17 |
| Keyboard and screen reader | Order logical; names missing; items read as "Choice { ... }" | n/a | Below Windows 11 apps | -07, Info -20 |

## 5. Proposed changes that alter the layout (for the SS-AUD-SUM yes or no)

1. **Say what was left out** (-01): before = Notes column empty, details behind "More columns" and a scroll; after = Notes starts with "20 bars left out (5 repeats of bars 1-4)" for every part that had repeats; Key/Level move behind "More columns".
2. **One summary line and honest chips** (-02, -06): before = "Done 17 / Skipped 3" over 320 rows; after = "48 riffs saved from 20 songs" above the grid, chips "Saved 8 · No new riffs 12", a "Hide skipped" check box.
3. **Remove drop-down** (-05): before = Off / Whole song / After split / Both / Repeated parts; after = Off / Repeated bars / Repeated parts / Both, each with a one-line description under the box.

## 6. Not covered and why

- "Real songs of several formats": `tests/` holds no song files and `input/` is not allowed; only my generated songs and their .gp/.mid conversions were used. MusicXML, Capella and old .gp3-.gp5 inputs were not tried.
- A 1,162-song run (41 minutes) was not repeated; 20 songs were used (task guidance).
- How the speed or repeat files open in Guitar Pro or another player: not installed here; the MIDI/GP contents were read back instead (AUD-06).
- Tooltip display was confirmed by hovering for 4 of the 9 Duplicates controls (Compare, Match transposed, Copies to keep, Which copies); the rest are read from `MainWindow.xaml`. The mouse hover test needs the window in front, which other agents' windows made unreliable.
- Display scales above 100 %, high contrast and the dark theme: the task did not allow changing display settings.

## 7. Cleanup and state

- Processes started: every ScoreShaper window I started (about a dozen worktree-build windows, the last PID 21024, and one Demo window, PID 16068) was closed by its recorded PID; the ScoreShaper windows still open at the end (PIDs 5876, 13380, 18004) belong to other agents and were not touched.
- Settings: `%AppData%\ScoreShaper\settings.json` was copied to my temp folder before the first start; my runs rewrote it each time the window closed; at the end the copy was put back and the SHA-256 compared (`D86FC69D...C5AD`, equal to the value before the audit). `%LocalAppData%\ScoreShaper` does not exist and was not created.
- Songs, results, scripts and screenshots stayed in my temp folder (`...\Temp\claude\ss-aud2`), deleted after the three reports were written; the repo worktree `SS-wt-audit2` shows no change in `git status`.

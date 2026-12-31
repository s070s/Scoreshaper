# SS-AUD-02 - Consumer audit: Start tab and the 42 presets

Written 2026-11-20. Audit only: no code, text, store page or setting file was changed in the app or the repo. Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say "needs real users". Findings about the very first window (red errors on arrival, Preview locked until a save folder is chosen, keyboard order, missing accessible names, the cut-off "Open resu" label) are in SS-AUD-01 (-02, -03, -09, -11, -12 there) and are not repeated; this report adds what the Start tab does after that.

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 1 |
| Medium | 12 |
| Low | 7 |
| Info | 3 |
| **Total** | **23** |

The three that would lose a sale first:
1. **SS-AUD-02-01 (High)** - "Every 4 bars", "Every 8 bars" and "Practice loops: 4 bars, each once" do not give parts of 4 or 8 bars: 4,6,6,4 and 10,4,10,6,10 bars on the demo songs, because a hidden "Snap range" setting (default 2) moves the cuts. The practice loop is the product's main promise.
2. **SS-AUD-02-06 (Medium)** - trying a second preset into the same save folder silently skips every part whose file name already exists ("Skipped 5 - Output files already exist"), or mixes two presets' parts in one folder; the hint points to a setting on a tab that is hidden.
3. **SS-AUD-02-08 (Medium)** - finding a job in a list of 42 presets with no search: "Drop D" is item 40 of 42, "print sheets" sits under "Practice parts", and there is no preset or word for "MIDI to tab".

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | Demo 1.2.1 (zip copy with the Mark of the Web, extracted) for everything; the Full 1.2.1 zip was started and checked for differences on the Start tab (only the Buy button, the title and the song limit differ; the 42 presets and the Start tab are the same). Source lines are from the worktree at main `1b7a9ee` (it adds a Play button next to "Show only failed", not in the 1.2.1 zips). |
| Songs | 5 generated alphaTex demo songs for the presets (`Demo Song 01 plain`, `04 meter`, `05 gaps` (4 empty bars), `06 repeats` (repeat signs), `07 pickup` (pickup bar)): guitar + bass, 80 bars, 8 sections of 10 bars with markers, each section with 8 different riff bars and bars 9 and 10 repeating bars 1 and 2. 12 generated songs for the Demo limit; test folders: empty, only `.txt`/`.jpg`, 3 damaged files (random bytes `.gp`, random `.mid`, cut-off `.atex`, zero-byte `.gp`) + 2 good songs, a nested folder. Nothing from `input/`; the repo's `tests/` holds no song files. No real songs: see section 8. |
| Display | 1920x1200, 100 % scale (96 dpi), Windows 11 build 26300, light theme, normal contrast, English (US). No Windows setting changed. Window 1280x860. |
| How | Every one of the 42 presets was chosen with the keyboard (Home, Down), then Preview and Process were pressed with UI Automation, once per preset, into its own output folder; the run counts were read from the window and the reports (`report.csv`) of every run were analysed afterwards. All 42 ran without a failed song. Process was used as well as Preview because its report lists every part with bars, section and cut reason (the same plan Preview shows). |
| Timing | The 5-song runs took 0.7 to 7.7 s per preset ("Every beat" the slowest). |

Screenshots are in `docs/audits/SS-AUD-02/`.

## 2. Findings

### High

**SS-AUD-02-01 - High - "Every N bars" and the practice-loop presets do not cut every N bars**
- Place: `BuiltInPresets.cs:20-24` (`SetEveryNBars` leaves the Split tab defaults), `WizardSettings.cs` default `SnapWithinBars = 2`, `MainWindow.xaml:207-217` (tooltip: "Move a cut to a nearby section or repeat start, up to this many bars away"), `PresetGuide.cs:26-30` ("Cuts each song into parts of 4 bars.").
- What the buyer sees (measured, `03-every-4-bars-result.png`): preset "Every 4 bars" on an 80-bar song gives parts of 4, 6, 6, 4, 4, 6, 6, 4 ... bars (bars 1-4, 5-10, 11-14...); "Every 8 bars": 10, 4, 10, 6, 10, 10, 4 ...; "Every 16 bars": 14, 16, 20, 14, 16; "Every 32 bars": 30, 30, 4, 16; "Practice loops: 4 bars, each once" and "Practice loops at 70, 85 and 100%": 4, 6, 6, 4 ...; the two printable-sheet presets 4, 6, 4, 6. The description says "parts of 4 bars". With the Snap range set to 0 on the Split tab the same preset gives 4, 4, 4, 4 ... (measured, 20 parts of 4 bars).
- Why it costs a sale: "practice loops" is what the store pages sell. A guitarist who picks "4 bars" and gets 6-bar loops (and 4-bar loops that start in the middle of a phrase) concludes the tool does not do what it says. Cause: the generated songs have 10-bar sections and the cut moves to the nearest section start within 2 bars; any song with an uneven intro or a 6-, 10- or 12-bar section does the same. With real songs of 8-bar sections the effect is smaller; real songs could not be tested here (section 8), so how often this happens is not measured.
- Fix: in the presets named "Every N bars" and "Practice loops: N bars" set `SnapWithinBars = 0` so the name is true; if the snapping is wanted, add it as a separate preset "Every 4 bars, cut at section starts" and say so in its description. Also show the part length in the Preview table (Bars column already shows it: 5-10), and give parts that start mid-section a name like "Intro (2)" instead of the invented "Section A" (see SS-AUD-03).

### Medium

**SS-AUD-02-02 - Medium - "Every beat" and "Every 2 beats" create thousands of files with no warning**
- Place: `BuiltInPresets.cs:29-35`, `PresetGuide.cs:31-33`, output format default "Guitar Pro and MIDI" (`OutputFormat.GuitarProAndMidi`).
- Measured: "Every beat" on 5 songs of 80 bars: 1,590 parts and 3,180 files (1,590 .gp + 1,590 .mid) in 7.7 s; "Every 2 beats": 800 parts, 1,600 files. The description says only "Very short loops of one beat each, for the hardest spots." Preview shows the rows but never the number of files that Process will write.
- Why: a buyer with 200 songs would get about 130,000 files in one folder from a single click (Process is the next click after Preview); the Demo stops at 10 songs, the Full version does not.
- Fix: Preview shows one line above the table: "Process will write N files (M songs, P parts)"; above 2,000 files Process asks first ("This will write 3,180 files into <folder>. Continue?"); the two beat presets write only Guitar Pro (or only MIDI) by default; the description says "one part per beat - many small files".

**SS-AUD-02-03 - Medium - "By repeats" and "By empty bars" on songs that have no repeats or empty bars cut by a length limit, silently**
- Place: `BuiltInPresets.cs:42-43`, `PresetGuide.cs:36-37` ("One part per repeated block (between repeat signs)." / "Cuts where the music stops for a few bars."), `Splitter.cs` (the "Longest part" rule of 32 bars cuts long parts at the best place).
- Measured: on the three demo songs without repeat signs, "By repeats" gave 3 parts of 30, 30 and 20 bars; "By empty bars" gave the same 30, 30, 20 on songs without empty bars (cut reason "Section marker", only visible under "More columns"); the Notes column is empty, the status is "Done". The song with repeat signs gave 4 parts (cuts at the repeat signs, then "Bar count") and the song with four empty bars left those four bars (53-56) out as named, but its other cuts come from the same 32-bar "Longest part" limit.
- Why: the part names ("Intro", "Chorus", "Solo") and a green "Done" make a cut that comes from a length limit look like the song's structure; the buyer who picked "By repeats" for a song with no repeat signs is not told that nothing was found.
- Fix: when the chosen method finds nothing to cut at in a song, say so in Notes ("No repeat signs in this song: cut by the 32-bar limit instead") and show the "Cut at" column by default for these two presets.

**SS-AUD-02-04 - Medium - Cancel keeps half-finished songs as "Done" and the screen does not say "Stopped"**
- Place: `MainViewModel.Run.cs:124-129` and `:264-279`, `MainWindow.xaml:646-647` (tooltip "Stop after the current song. Finished files stay."), the notice and chips `MainWindow.xaml:657-704`.
- Measured (`09-after-cancel.png`): "Every beat" on 12 songs, Cancel pressed after about 3 s: the run stopped at once (total time 4 s); five songs were each stopped about half way ("Stopped after 155 of 320 parts", log lines only) and are counted "Success" in the log and "Done 5" on the screen, their rows are "Done" with an empty Notes column. The screen shows "7 / 12", a half-full progress bar and the demo note "10 of 12 songs were processed", but nowhere "Stopped". The log says "Stopped early: 5 successful, 0 failed, 2 skipped, 5 cancelled". The tooltip promises it stops after the current song and keeps finished files; in fact it stops inside the current songs.
- Why: a buyer who cancels a long run believes five songs are complete; they are not.
- Fix: a song stopped part-way gets status "Stopped" (yellow, "155 of 320 parts written") in the table and a "Stopped" chip; the notice reads "Stopped by you: 5 songs are only partly written"; change the tooltip to "Stop now. Parts already written stay; the song being worked on stays partly written."

**SS-AUD-02-05 - Medium - Watch folder gives no sign that it is on, and shows the old run's numbers**
- Place: `MainViewModel.Watch.cs:16-80`, `MainViewModel.Run.cs:247-262` (`MergeWithLastRun`), `MainWindow.xaml:648-649`.
- Measured (`10-watching.png`): after pressing "Watch folder" the only change is the button text "Stop watching" and the greyed Start tab; the progress card still shows the previous run ("7 / 12", "Done 5", "Skipped 2" and the Demo note) and the table the previous rows. After one new song was copied into the watched folder the log said "Finished: 5 successful, 0 failed, 2 skipped, 5 cancelled" - the numbers of the earlier cancelled run merged with the one new song. The log line "Watching the songs folder..." is only in the Log tab.
- Why: nobody can tell from the main screen that songs are being watched, and the counts are wrong.
- Fix: while watching show a green strip "Watching <folder>: new songs are processed automatically" with the number of songs done since watching started; clear the table and the counts when watching starts; count only the batch's own songs.

**SS-AUD-02-06 - Medium - A second run into the same save folder skips parts, or mixes two runs; the hint points to a hidden tab**
- Place: `MainViewModel.Run.cs:216-224` (statuses), message "5 songs were skipped because the output files already exist. To make them again, choose "Overwrite" under "If file exists", or clean the output folder first." (in `BatchProcessor`), `MainWindow.xaml:543-547` (the setting is on the Output tab, shown only after "Show all settings").
- Measured: (a) the same preset twice into one folder: "Done 0, Skipped 5, Notes: Output files already exist." for every row (`11-second-run-skipped.png`); (b) "Every 4 bars" and then "Every 8 bars" into one folder: parts whose name matched an existing file ("01 - Intro") were skipped, the others written, so the folder holds a mixture of both plans, and only the status column says so.
- Why: the normal way to explore presets is to try several into one folder. The buyer sees "Skipped" and no files and thinks the preset failed. The cure ("Overwrite") is on a tab they have never opened.
- Fix: put the choice where the problem shows: the yellow note gets two buttons, "Run again and replace the files" and "Open the folder". Better: when the save folder already holds results of an earlier run, Process asks once ("This folder already has results. Replace them, add to them, or make a new folder?") and "make a new folder" (`<save folder> (2)`) is the default.

**SS-AUD-02-07 - Medium - Pasted folder paths fail in ways the buyer cannot guess**
- Place: `SettingsValidator.cs:42-45` (`Directory.Exists(input)` on the raw text), `MainWindow.xaml:75`.
- Measured: with a real folder: the plain path, a trailing backslash, forward slashes and a trailing space work; a path in quotes (what Explorer's "Copy as path" puts on the clipboard) fails, a path with a leading space fails, a `%TEMP%` variable fails, a relative path fails. A path that points at a song file instead of a folder gives the same message, "Choose your songs folder (step 1 on the Start tab); it must exist.", although it does exist.
- Why: "Copy as path" is the standard way to give a path in Windows 11; the buyer pastes a path that is right and is told it does not exist.
- Fix: trim spaces and strip one pair of quotes before checking; expand `%VARIABLES%`; when the path is a file, use its folder or say "That is a song file; choose the folder that holds it."

**SS-AUD-02-08 - Medium - 42 presets in one list are hard to search**
- Place: `MainWindow.xaml:100-113` (grouped `ComboBox`, no search, no filter), `PresetGuide.cs:13-20, 24-74` (names and 8 groups).
- Measured (`01-preset-list-top.png`, `02-preset-list-bottom.png`): the list shows about 10 rows at once (row height ~38 px) of 42 + "Custom", so about 5 screens of scrolling. Position of what a buyer looks for: "Practice loops" 6 and 41; "Printable practice sheets" 15 and 16 (inside the group "Practice parts"); "Retune to Drop D" 40 (group "Key, tuning and speed"); there is no preset that says "MIDI to tab": the nearest, "Whole song → Guitar Pro" (21), says only "for example to update old .gp3-.gp5 files" and never names MIDI; "Move every song to C/Am" 38. Typing selects by the first letters only: "Retune to D" finds "Retune to Drop D", but "Drop D", "MIDI" or "print" find nothing; the first group heading "Practice parts" is not visible when the list opens. A typed letter applies the preset at once.
- Why: with no search the buyer who wants one thing scrolls through everything; the owner measured 0 conversions, and "I could not find the job" is the quiet reason people leave a tool.
- Fix: put a search box above the list (type "drop", "midi", "print", "loop": the list filters to matching names and descriptions, with the words highlighted); add "tab" and "MIDI" to the description of "Whole song → Guitar Pro" ("Turns MIDI, MusicXML and old Guitar Pro files into Guitar Pro 7 tab") or add a preset "MIDI → Guitar Pro tab"; move the two printable-sheet presets to their own group "Print sheets"; show the group headings as small tabs or chips above the list.

**SS-AUD-02-09 - Medium - Preset names that need explaining, and near-duplicate presets**
- Place: `BuiltInPresets.cs:6` and `PresetGuide.cs:24, 45-47, 54-57`.
- "Split + match + remove duplicates" (the default, the first thing the buyer reads): "match" and "duplicates" mean nothing until the Duplicates tab is read; the guide calls it Patterns. "Remove duplicate Patterns" and "... in any key" use a capital-P term the buyer has never met (explained only in a hint on a hidden tab). "Split guitar, bass and drums separately", "Split every track separately" and "Split every instrument separately" gave identical output on my two-track songs (31 rows, the same part lengths 16,16,16,16,9,5); the buyer cannot tell the difference between "track" and "instrument". "Every 2 beats, each once" and "Practice loops: 4 bars, each once" use "each once" in a way only the description explains. Names mix styles: sentences, arrows ("Whole song → MIDI"), colons ("Practice loops: 4 bars, each once"), a percent sign.
- Fix: name by the result the player wants: "Practice parts of about 16 bars (repeats left out)", "Whole song bars, repeats left out", "Separate files for guitar, bass and drums"; merge the "track" and "instrument" presets or describe the difference in one concrete example ("a song with two guitar tracks: ... gives one file / two files"); one naming pattern ("Verb + what").

**SS-AUD-02-10 - Medium - Choosing a preset silently throws away the buyer's own changes**
- Place: `MainViewModel.cs:97-116` (`ApplyPreset` replaces every setting except folders and "Show all settings").
- Measured: after any change on a tab the list shows "Custom"; choosing any preset (or a typed letter in the list, see -08) replaces all settings at once with no question and no way back. The only hint is the tooltip "Ready-made jobs. Choosing one keeps your folders."
- Why: a buyer who tuned five settings and then picks a preset to "see what it does" loses them.
- Fix: when the current preset is "Custom" and has changes, ask once "Replace your current settings with <preset>? [Save yours as a preset first] [Replace] [Cancel]"; or keep the last custom settings as "Custom (previous)" so the choice can be undone.

**SS-AUD-02-11 - Medium - Saved presets cannot be deleted or renamed, and saving gives no confirmation**
- Place: `MainViewModel.cs:133-167` (`SavePreset`), `SettingsStore.cs:94-101`; no delete or rename command exists in the code (searched), `PresetGuide.cs:10` (description "A preset you saved with "Save as preset".").
- Measured (`13-long-preset-name.png`): a saved preset appears under "My presets" and is selected; there is no message that it was saved; the same name asks "Replace it?" (good); an empty or built-in name gives a clear message ("Please enter a name for the preset." / "That name belongs to a built-in preset. Please choose another name."); odd characters and a 150-character name are accepted (the list shows the name cut off); every saved preset has the same description, so two of them cannot be told apart; a mis-saved preset stays for ever (the only cure is to edit `%AppData%\ScoreShaper\presets.json` by hand).
- Fix: a small "..." menu beside "Save as preset..." with Rename, Delete (to the Recycle Bin of presets: undo for 10 s) and "Show what it does"; a one-line confirmation "Saved as <name>"; the description of a saved preset lists its main choices ("Every 8 bars, PDF sheets, Drop D").

**SS-AUD-02-12 - Medium - A screen reader reads the preset list as a record dump**
- Place: `MainWindow.xaml:100-102` (`DisplayMemberPath="Name"` shows the name, but the automation name of each list item is the object's text), `PresetGuide.cs:4` (`PresetInfo` is a `record`).
- Measured (UI Automation): the Name of every list item and of the selected item is "PresetInfo { Name = Every 4 bars, Group = Practice parts, Description = Cuts each song into parts of 4 bars. }". A screen reader says "PresetInfo open brace Name equals ..." for every entry (WCAG 4.1.2).
- Fix: set `AutomationProperties.Name="{Binding Name}"` (and the description as `HelpText`) on the list item template, or override `ToString()` of `PresetInfo` to return the name.

**SS-AUD-02-13 - Medium - Messages about unreadable songs are library jargon**
- Place: result notes built from the loader's exception text ("Could not read this file: ..."), shown in `MainWindow.xaml:748` (Notes column).
- Measured (`05-damaged-files.png`): random bytes in a `.gp` and a `.mid`: "Could not read this file: No compatible importer found for file"; a cut-off alphaTex and a zero-byte `.gp`: "Could not read this file: Unexpected end of data within reader". The rest of the run carries on and the good songs are Ready (good). The reason is the library's sentence, not the buyer's.
- Fix: map the common causes: "This is not a Guitar Pro, MIDI, MusicXML, Capella or alphaTex song (or it is damaged)." and "The file ends too early: it is probably a damaged or incomplete download." and keep the original text in the log.

### Low

**SS-AUD-02-14 - Low - Old results stay on screen after the settings change.** Measured (`13-long-preset-name.png`): after Preview of a nested folder the buyer changed folder and preset; the table still shows the old songs. Fix: grey the table with "These results are from the earlier settings" as soon as a setting changes.

**SS-AUD-02-15 - Low - "Skipped" means four different things.** Place: `MainWindow.xaml:679-684`, `BatchProcessor.cs:277` and the notes: over the Demo limit, "Same music as Part 9" (a dropped duplicate part, 479 of 792 rows in "1-bar riffs"), "Output files already exist", "No track matches the Keep tracks rule". The chips count songs while the table lists parts ("Done 5" above 628 rows). Fix: separate chips "Left out as a repeat", "Already there", "Over the Demo limit"; label the chips "songs".

**SS-AUD-02-16 - Low - File type labels use three styles.** `MainWindow.xaml:82-94` (`06-file-types-open.png`): ".gp, .gpx, .gp5, .gp4, .gp3" (extensions only), "MIDI (.mid)", "MusicXML", "Capella", "alphaTex" (names only), ".xml". A buyer does not know that ".gpx" is Guitar Pro 6. Fix: "Guitar Pro 7/8 (.gp)", "Guitar Pro 6 (.gpx)", "Guitar Pro 5 (.gp5)", ..., "MIDI (.mid)", "MusicXML (.musicxml, .mxl)", "Other XML (.xml)"; the group stays collapsed by default (good). The "none ticked" message "Choose at least one file type." is correct (`07-file-types-none.png`) but is shown only when a save folder has been chosen (`SettingsValidator.cs:46-60`, the check comes after an early return).

**SS-AUD-02-17 - Low - The empty-folder result contradicts itself.** `04-empty-folder.png`: the yellow note says "No song files were found. Check the songs folder and, under File types, which kinds of files to read." (good), but the table still says "Nothing here yet. On the Start tab: choose your songs folder..." and the counts read "0 / 0, Ready 0". Fix: show the note's text as the table's empty message and hide the chips when 0 songs were found.

**SS-AUD-02-18 - Low - Spelling and terms.** `PresetGuide.cs:25` "so you practise each riff once" (British verb) beside "practice" everywhere else and "Customize"-style US words; the store pages and the guide are US English. "Patterns" with a capital P is used as a term in presets, Duplicates tab and columns without a definition on the Start tab. Fix: "practice" as verb and noun; explain Pattern once in the description of the default preset ("repeated bars").

**SS-AUD-02-19 - Low - "Library catalog only" does not say where the catalog is.** `PresetGuide.cs:73-74`; measured: the run reports "Done 5" with the note "Described in the catalog (no song files are written)" in every row and an empty Part column; the catalog is in `<save folder>\_reports\<date and time>\catalog.html` and `.csv`, reached through "Open results" and two folders. Fix: after a catalog run the notice gets a button "Open the catalog" that opens `catalog.html` in the browser.

**SS-AUD-02-20 - Low - Runs that changed nothing still say "Done".** `BuiltInPresets.cs:111-113, 126-130`; measured: "Backing track without drums" on songs without drums: Success, with the note "Remove: no tracks match "Drums", so nothing changed." and a MIDI copy of the whole song; "Merge tracks" on one guitar: "Merge: only one track matches "Guitars", so nothing was merged.". The honest message is there; the status colour is green. Fix: status "Done (nothing changed)" in yellow.

### Info

**SS-AUD-02-21 - Info - Seen in SS-AUD-01, unchanged here.** The first window opens with two red messages and a pink panel (AUD-01-02), Preview waits for the save folder (AUD-01-03), the keyboard order and missing accessible names (AUD-01-11, -12), "Open resu" (AUD-01-09), "Open results"/"Delete results..." silent on a first start (AUD-01-13); the same checks were repeated with the 1.2.1 Demo and Full builds and gave the same result.

**SS-AUD-02-22 - Info - Owner rules seen from the buyer's side.** Start tab "stays at 3 steps": the tab has four numbered headings (the fourth is the "Go" hint); "Move every song to C/Am" is clear and the key rule works as stated (the 5 demo songs all found G/Em and moved); no change proposed. The demo and Full builds list the same 42 presets (the Demo limit applies to Process only, in both Preview and Process notes: AUD-01-05).

**SS-AUD-02-23 - Info - What works well.** All 42 presets ran on 5 songs without a failed song; every description is one plain sentence; "Include subfolders" and the default file types are sensible; the same-folder message ("The save folder must be different from the songs folder and must not contain it.") and the empty-folder note are clear; damaged files are listed with a reason and the run carries on; the re-run protection never overwrites silently; the delete question defaults to No; Process of 5 songs takes 1 to 8 s; settings are locked while a run or Watch is active (`08-running-locked.png`), with greyed controls.

## 3. Coverage table - the 42 presets

Every preset was run once in Process (and Preview) on the 5 demo songs. "Verdict" is a finding ID of this report (written as `-NN` = SS-AUD-02-NN) or "ok". The columns "What it did" are measured; whether a plan is what a player would expect is my judgment, from the preset's name and description. Pitch, key and tuning results are only checked here as "Done"; the app's own note-by-note check passed for all of them, and the music itself is for the pitch audits.

| # | Preset (name, `PresetGuide.cs` line) | Group | Description shown | What it did on the 5 demo songs (Process, Demo build) | Verdict |
|---|---|---|---|---|---|
| 1 | Split + match + remove duplicates (`:24`) | Practice parts | Cuts each song into parts of about 16 bars and leaves out music that repeats, so you practise each riff once. | 21 rows (Success 21); parts per song 4/4/4/4/5; 21 .gp, 21 .mid; song 1 part lengths (bars): 16,16,16,16 | -09 (jargon name) |
| 2 | Every 4 bars (`:26`) | Practice parts | Cuts each song into parts of 4 bars. | 80 rows (Success 80); parts per song 16/16/16/16/16; 80 .gp, 80 .mid; song 1 part lengths (bars): 4,6,6,4,4,6,6,4... | -01 |
| 3 | Every 8 bars (`:27`) | Practice parts | Cuts each song into parts of 8 bars. | 50 rows (Success 50); parts per song 10/10/10/10/10; 50 .gp, 50 .mid; song 1 part lengths (bars): 10,4,10,6,10,10,4,10... | -01 |
| 4 | Every 16 bars (`:28`) | Practice parts | Cuts each song into parts of 16 bars. | 25 rows (Success 25); parts per song 5/5/5/5/5; 25 .gp, 25 .mid; song 1 part lengths (bars): 14,16,20,14,16 | -01 |
| 5 | Every 32 bars (`:29`) | Practice parts | Cuts each song into parts of 32 bars. | 20 rows (Success 20); parts per song 4/4/4/4/4; 20 .gp, 20 .mid; song 1 part lengths (bars): 30,30,4,16 | -01 |
| 6 | Practice loops: 4 bars, each once (`:30`) | Practice parts | 4-bar loops; a loop that sounds like an earlier one is left out. | 80 rows (Success 79, Skipped 1); parts per song 16/16/16/16/16; 79 .gp, 79 .mid; song 1 part lengths (bars): 4,6,6,4,4,6,6,4... | -01 |
| 7 | Every beat (`:31`) | Practice parts | Very short loops of one beat each, for the hardest spots. | 1590 rows (Success 1590); parts per song 320/310/320/320/320; 1590 .gp, 1590 .mid | -02 |
| 8 | Every 2 beats (`:32`) | Practice parts | Short loops of 2 beats each. | 800 rows (Success 800); parts per song 160/160/160/160/160; 800 .gp, 800 .mid | -02 |
| 9 | Every 2 beats, each once (`:33`) | Practice parts | 2-beat loops; a loop that sounds like an earlier one is left out. | 800 rows (Success 628, Skipped 172); parts per song 160/160/160/160/160; 628 .gp, 628 .mid | -02 |
| 10 | By sections (`:34`) | Practice parts | One part per section (intro, verse, chorus …), from the song's markers or found from the music. | 80 rows (Success 80); parts per song 16/16/16/16/16; 80 .gp, 80 .mid; song 1 part lengths (bars): 4,6,4,6,4,6,4,6... | SS-AUD-03 (16 parts, not 8) |
| 11 | Each section once (`:35`) | Practice parts | One part per section; a section that sounds like an earlier one is left out. | 80 rows (Success 79, Skipped 1); parts per song 16/16/16/16/16; 79 .gp, 79 .mid; song 1 part lengths (bars): 4,6,4,6,4,6,4,6... | SS-AUD-03 |
| 12 | By repeats (`:36`) | Practice parts | One part per repeated block (between repeat signs). | 16 rows (Success 16); parts per song 3/3/3/4/3; 16 .gp, 16 .mid; song 1 part lengths (bars): 30,30,20 | -03 |
| 13 | By empty bars (`:37`) | Practice parts | Cuts where the music stops for a few bars. | 15 rows (Success 15); parts per song 3/3/3/3/3; 15 .gp, 15 .mid; song 1 part lengths (bars): 30,30,20 | -03 |
| 14 | Equal parts (`:38`) | Practice parts | Cuts each song into 4 parts of about the same length. | 20 rows (Success 20); parts per song 4/4/4/4/4; 20 .gp, 20 .mid; song 1 part lengths (bars): 20,20,20,20 | ok |
| 15 | Printable practice sheets per instrument (`:39`) | Practice parts | One part per section, each once, as a Guitar Pro file plus a printable PDF sheet for each kind of instrument (guitars, bass, drums …). | 160 rows (Success 156, Skipped 4); parts per song 32/32/32/32/32; 156 .gp, 156 .pdf; song 1 part lengths (bars): 4,6,4,6,4,6,4,6... | -01 (4/6-bar parts) |
| 16 | Printable practice sheets (`:41`) | Practice parts | Like the one above, with the whole band on one sheet (longer: every line is spaced by its busiest instrument). | 80 rows (Success 79, Skipped 1); parts per song 16/16/16/16/16; 79 .gp, 79 .pdf; song 1 part lengths (bars): 4,6,4,6,4,6,4,6... | -01 |
| 17 | 1-bar riffs, each once in all songs (`:43`) | Practice parts | Every 1-bar riff of each instrument once in all your songs; the same riff in another key or octave counts once. | 792 rows (Success 313, Skipped 479); parts per song 160/160/152/160/160; 313 .gp; song 1 part lengths (bars): 1,1,1,1,1,1,1,1... | ok (313 of 792 bars kept) |
| 18 | Remove duplicate Patterns (`:45`) | Leave out repeated music | Keeps whole songs, but leaves out bars that repeat earlier music. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 64 | -09 |
| 19 | Remove duplicate Patterns in any key (`:46`) | Leave out repeated music | Like the one above, and music repeated higher or lower also counts as a repeat. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 64 | -09 |
| 20 | Whole song → MIDI (`:48`) | Whole songs | Turns every song into a MIDI file. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .mid; song 1 part lengths (bars): 80 | ok |
| 21 | Whole song → Guitar Pro (`:49`) | Whole songs | Saves every song as a Guitar Pro 7 file (.gp), for example to update old .gp3-.gp5 files. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp; song 1 part lengths (bars): 80 | ok |
| 22 | Whole song, repeats written out (`:50`) | Whole songs | Writes repeat signs out as plain bars, so the song plays straight through. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 80 | ok |
| 23 | Plain notes only (`:51`) | Whole songs | Takes out lyrics, chord names, markers, dynamics and playing techniques: just the notes. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp; song 1 part lengths (bars): 80 | ok |
| 24 | One file per instrument (`:52`) | Instruments | One file for each kind of instrument (guitars, bass, drums …). | 10 rows (Success 10); parts per song 2/2/2/2/2; 10 .gp, 10 .mid; song 1 part lengths (bars): 80,80 | ok |
| 25 | One file per track (`:53`) | Instruments | One file for each track. | 10 rows (Success 10); parts per song 2/2/2/2/2; 10 .gp, 10 .mid; song 1 part lengths (bars): 80,80 | ok |
| 26 | Split guitar, bass and drums separately (`:54`) | Instruments | Practice parts of about 16 bars, with separate files for guitars, bass and drums. | 31 rows (Success 31); parts per song 6/6/6/6/7; 31 .gp, 31 .mid; song 1 part lengths (bars): 16,16,16,16,9,5 | -09 |
| 27 | Split every track separately (`:56`) | Instruments | Practice parts for every track on its own. | 31 rows (Success 31); parts per song 6/6/6/6/7; 31 .gp, 31 .mid; song 1 part lengths (bars): 16,16,16,16,9,5 | -09 |
| 28 | Split every instrument separately (`:57`) | Instruments | Practice parts for every kind of instrument on its own. | 31 rows (Success 31); parts per song 6/6/6/6/7; 31 .gp, 31 .mid; song 1 part lengths (bars): 16,16,16,16,9,5 | -09 |
| 29 | Guitars only (`:58`) | Instruments | Keeps only the guitar tracks. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 80 | ok |
| 30 | Bass only (`:59`) | Instruments | Keeps only the bass tracks. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 80 | ok |
| 31 | Drums only (`:60`) | Instruments | Keeps only the drum tracks. | 5 rows (Skipped 5); parts per song 1/1/1/1/1; no song files | ok (songs without drums: Skipped with reason) |
| 32 | Backing track without guitars → MIDI (`:61`) | Play-along backing tracks | A MIDI file of the song without the guitars, to play along with. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .mid; song 1 part lengths (bars): 80 | ok |
| 33 | Backing track without bass → MIDI (`:62`) | Play-along backing tracks | A MIDI file of the song without the bass, to play along with. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .mid; song 1 part lengths (bars): 80 | ok |
| 34 | Backing track without drums → MIDI (`:63`) | Play-along backing tracks | A MIDI file of the song without the drums, to play along with. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .mid; song 1 part lengths (bars): 80 | -20 |
| 35 | Split track by pitch (`:64`) | Track changes | Splits guitar and keyboard tracks into a low and a high track at middle C. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 80 | ok |
| 36 | Merge tracks (`:65`) | Track changes | Joins all guitar tracks into one track. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 80 | -20 |
| 37 | Standard track order (`:66`) | Track changes | Puts the tracks in the order vocals, guitars, keys, bass, drums. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 80 | ok |
| 38 | Move every song to C/Am (`:67`) | Key, tuning and speed | Moves every song to C major / A minor. The key is found from the notes; songs that fit several keys wait for you to pick one. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 80 | ok |
| 39 | Retune to standard (`:69`) | Key, tuning and speed | Rewrites guitar and bass parts for standard tuning; every note sounds the same. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 80 | ok |
| 40 | Retune to Drop D (`:70`) | Key, tuning and speed | Rewrites guitar and bass parts for Drop D; every note sounds the same. | 5 rows (Success 5); parts per song 1/1/1/1/1; 5 .gp, 5 .mid; song 1 part lengths (bars): 80 | ok |
| 41 | Practice loops at 70, 85 and 100% (`:71`) | Key, tuning and speed | 4-bar loops at 70%, 85% and full speed, plus a file per loop that gets faster each time round. | 80 rows (Success 79, Skipped 1); parts per song 16/16/16/16/16; 316 .gp, 316 .mid; song 1 part lengths (bars): 4,6,6,4,4,6,6,4... | -01 (4/6-bar loops) |
| 42 | Library catalog only (`:73`) | Song library | Makes a list of all your songs (key, tuning, tempo, length, level …) without making new song files. | 5 rows (Success 5); parts per song 1/1/1/1/1; no song files | -19 |

## 4. Coverage table - controls, labels, messages and outputs of the Start tab

"Both" = tried in the Demo and the Full build.

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Tab "Start" (the other tabs only after "Show all settings") | `MainWindow.xaml:64-68, 131-132` | Both | AUD-01-17 |
| "1. Your songs", its hint, the folder box, "Browse...", the folder dialog "Choose the folder with your songs" | `MainWindow.xaml:71-76`, `MainViewModel.cs:266-274`, `Dialogs.cs:15-25` | Both | -07; AUD-01-11, -12 |
| Red message "Choose your songs folder (step 1 on the Start tab); it must exist." | `SettingsValidator.cs:44` | Demo | -07; AUD-01-02 |
| "Include subfolders" and its tooltip | `MainWindow.xaml:78-79` | Both | ok (a nested folder gave 2 songs, `inner\...` shown in the song name) |
| "File types" expander and 10 check boxes with tooltips (.gp, .gpx, .gp5, .gp4, .gp3, MIDI, MusicXML, .xml, Capella, alphaTex) | `MainWindow.xaml:80-97` | Demo | -16 |
| "Choose at least one file type." | `SettingsValidator.cs:58-60` | Demo | -16 |
| "2. What to do": the list (42 presets + Custom + saved presets, 8 group headings), the description under it, tooltip "Ready-made jobs. Choosing one keeps your folders." | `MainWindow.xaml:99-114`, `PresetGuide.cs`, `MainViewModel.cs:58-64, 97-116, 185-202` | Both | -08, -09, -10, -12, -18 |
| "Custom" entry and its description "Your own settings, changed under "Show all settings"." | `PresetGuide.cs:11, 85` | Demo | -10 |
| "Save as preset..." button, tooltip, window "Save as preset" (label, name box, example tooltip, Save, Cancel) | `MainWindow.xaml:115-116`, `PresetNameWindow.xaml`, `.cs:14-19` | Demo | -11 |
| Messages "Please enter a name for the preset.", "That name belongs to a built-in preset. Please choose another name.", "A saved preset named "..." already exists. Replace it?", "Could not save the preset: ..." | `MainViewModel.cs:142-163, 171-179` | Demo (the last one not triggered) | -11 |
| "3. Where to save", hint, box, "Browse...", dialog "Choose where the new files go" | `MainWindow.xaml:118-124`, `MainViewModel.cs:276-284` | Both | AUD-01-03; -07 |
| Messages "Choose where to save the new files (step 3 on the Start tab)." and "The save folder must be different from the songs folder and must not contain it." | `SettingsValidator.cs:49, 56` | Demo | ok |
| "4. Go" hint | `MainWindow.xaml:126-128` | Both | ok; Info -22 |
| "Show all settings" check box | `MainWindow.xaml:131-132` | Both | ok |
| Drag handle between settings and results | `MainWindow.xaml:627-628` | Both | AUD-01-11 |
| Button Preview (tooltip "See what would happen. Nothing is written.") | `MainWindow.xaml:642-643`, `MainViewModel.Run.cs:102-103` | Both | ok; enabled states below |
| Button Process (accent; "Make the new files.") | `MainWindow.xaml:644-645` | Both | -02, -06 |
| Button Cancel ("Stop after the current song. Finished files stay.") | `MainWindow.xaml:646-647` | Demo | -04 |
| Button "Watch folder" / "Stop watching" | `MainWindow.xaml:648-649`, `MainViewModel.Watch.cs` | Demo | -05 |
| Buttons "Open results" / "Delete results..." | `MainWindow.xaml:650-653` | Both | AUD-01-09, -13, -18 |
| Progress card: count "0 / 0", file name, elapsed and "Estimating...", progress bar, chips Ready/Done, Failed, Skipped, "Stopping after the current file..." | `MainWindow.xaml:657-690`, `MainViewModel.Run.cs:227-245` | Demo | -04, -15; "Stopping after the current file..." was not seen (the run stopped within 0.4 s of Cancel) |
| Yellow notice panel (Demo limit, "No song files were found...", "N songs were skipped because the output files already exist...") | `MainWindow.xaml:693-704` | Demo | -06, -17; AUD-01-06 |
| Pink "Please fix these settings before Preview or Process:" panel and "tick Show all settings" line | `MainWindow.xaml:706-721` | Demo | AUD-01-02 |
| Results tabs Parts / Log, "Show only failed", "More columns", columns Song, Part, Status, Notes, Key, Level, Bars, Section, New files (+ Cut at, Patterns, Left-out repeats, Same as, Tracks) | `MainWindow.xaml:724-817` | Demo | -03, -13, -14; the table itself belongs to SS-AUD-04 |
| Empty table text "Nothing here yet..." | `MainWindow.xaml:774-777` | Both | -17 |
| Folder checks: empty folder, only `.txt`/`.jpg`, damaged files, nested folder, missing folder, same folder, file instead of folder, quoted/leading-space/forward-slash/env/relative paths | `SettingsValidator.cs:38-61`, `BatchProcessor.cs` | Demo | -07, -13, -17 |
| Run states: idle, running (settings locked), stopping, watching | `MainViewModel.Run.cs:87`, `MainViewModel.Watch.cs:29` | Demo | -04, -05 |

Enabled states of the buttons (measured, UI Automation):

| State | Preview | Process | Cancel | Watch folder | Open results | Delete results... |
|---|---|---|---|---|---|---|
| Idle, folders valid | on | on | off | on | on | on |
| Idle, a setting has a problem | off | off | off | off | on | on |
| Running | off | off | on | off | on | off |
| Watching ("Stop watching") | off | off | off | on | on | off |

## 5. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish; (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Step 1 (songs folder) | Yes: title, hint, box and button in one row; paste of quoted paths fails | Clear; hint contrast low (AUD-01-15); red text under the box | Matches a Settings page; no drag-and-drop of a folder onto the box (not tested) | -07 |
| File types expander | Not needed by most; closed is right | Looks like a second combo box; three label styles | Fluent expander: matches | -16 |
| Step 2 (preset list) | Partly: a name must be found in 42 entries without search | Group headings in accent blue are good; 10 rows at a time; "Custom" listed as a choice; long names are cut | Windows 11 lists with this many items offer search | -08, -09, -10, -12 |
| Save as preset | Yes | Small, clear; example only as tooltip; no feedback after Save | Matches | -11 |
| Step 3 (save folder) | Yes once step 1 is done; a default would remove it | Same as step 1 | Same | AUD-01-03 |
| Preview / Process buttons | Yes ("Press Preview ... then Process") | Process blue and Preview plain: right; both labels are short | Good | -02, -06 |
| Cancel | Yes | Looks like the others; no "Stopped" state | Windows 11 shows a Stopped banner | -04 |
| Watch folder | Needs the tooltip | Button text changes; no status strip | A toggle with a visible state would match | -05 |
| Progress card and chips | Yes: count, bar, three chips | Clean, readable; counts mix songs and parts | Fluent chips: good | -15 |
| Notice panel (yellow) | Yes; text only, no button | Good colours; URL not clickable (AUD-01-06) | An InfoBar with a button would match | -06, -17 |
| Problems panel (pink) | Yes but alarming (AUD-01-02) | Redundant with the red lines | - | AUD-01-02 |
| Results table (empty, running, done, failed, stopped) | Yes after a first run | Rows appear only at the end of a run (the table is empty while running, `08-running-locked.png`); no stopped state | Data grid matches | -04, -13, -14 |
| Keyboard, screen reader | Order and names: see AUD-01-11, -12; the preset list reads as a record dump | - | Below Windows 11 apps | -12 |

## 6. Proposed layout changes (for the SS-AUD-SUM yes or no)

1. **Preset chooser** (-08, -09, -12): before = one dropdown of 42 entries; after = a search box above a two-column list (name on the left, one-line description on the right, group as a small heading), opened in place of the dropdown, with a "Recently used" row at the top.
2. **Notice with actions** (-06, -04, -19): before = yellow plain text; after = the same panel with up to two buttons ("Run again and replace", "Open the folder", "Open the catalog", "Buy the full version").
3. **Watching strip** (-05): before = nothing; after = a green strip above the progress card for as long as watching is on.

## 7. Cleanup and state

- Processes started: PID 21224 (the Demo window used for all runs) and the earlier starts listed in SS-AUD-01; all closed at the end of AUD-03.
- The settings folder is touched by every run (last settings, saved presets `presets.json` created by the preset test): it is restored to its original state at the end of AUD-03; the generated songs and results stay in my temp folder until then.
- `git status` in the worktree is clean (no build was made).

## 8. Not covered and why

- Real songs of several formats: no song files exist in the repo's `tests/` folders and `input/` is not allowed, so every plan above is on generated alphaTex songs (and my findings -01, -03 depend on how the generated songs are built: 10-bar sections). Behaviour on messy real songs (tempo changes, pickup bars in real files, MIDI input) is for the owner's real-song check.
- The presets were run for plan and file counts; opening the written files in Guitar Pro 7/8 was not possible here (SS-AUD-03 re-reads parts with the app).
- 125 % and 150 % scaling, high contrast: display settings were not changed (SS-AUD-01 lists the same limit).
- "Stopping after the current file..." text, the `Could not save the preset` message and the disk-full message (`DiskSpace.ProblemFor`): not triggered.

# SS-AUD-01 - Consumer audit: first run, from download to first window

Written 2026-11-20. Audit only: no code, text, store page or setting file was changed (the settings folder was moved aside for the true first run and put back byte for byte, see section 7). Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say so ("needs real users").

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 2 |
| Medium | 11 |
| Low | 9 |
| Info | 6 |
| **Total** | **28** |

The three that would lose a sale first:
1. **SS-AUD-01-01 (High)** - the first double-click ends in a Windows "Security Warning - publisher could not be verified" box whose default button is Cancel, and it does not look like the dialog QUICK-START.txt describes.
2. **SS-AUD-01-02 (High)** - the first window opens in an error state: four red lines, two greyed buttons and an empty table, before the buyer has done anything; the next click is a folder picker with no sample to try.
3. **SS-AUD-01-05 (Medium, but it is the moment of purchase)** - in the Demo, Preview shows all 12 songs as "Ready", Process saves 10 and says "Skipped 2", and the only buy link in the message cannot be clicked.

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | The 1.2.1 zips buyers get today, copied from `release\out` (SHA-256 checked: Demo `7AEE9EC6...7FD0`, Full `E84E0E5D...E2E6`, both match the `.sha256.txt` files). Source line numbers below are from the worktree at main `1b7a9ee`; that source also has the new Play button (`MainWindow.xaml:734`), which the 1.2.1 zips do not have. |
| Demo first run | Demo zip copy with a Mark of the Web added (Zone.Identifier `ZoneId=3`, `ReferrerUrl=https://s070s.itch.io/`), extracted, every extracted file marked the way Explorer does, started with ShellExecute (what a double-click does). Settings folder moved aside first = a true first run. |
| Full build | Full zip extracted without a mark; first start of a never-run copy measured, then 2 more starts. Used for the Demo-against-Full comparison. |
| Songs | 12 original alphaTex songs I generated (`Demo Song 01..12`, guitar + bass, 80 bars, 8 sections; variants plain, 3/4 + tempo change, empty bars, repeat signs, pickup bar). Nothing from `input/`. `tests/` holds no song files (the tests build songs in code), so "real songs of several formats" were not available: see section 8. |
| Display | 1 screen, 1920x1200, 100 % scale (96 dpi), Windows 11 build 26300, light theme, no high contrast (HighContrast flags 126 = off), English (US). I did **not** change any Windows display setting. |
| Window | 1280x860 default; resized to the minimum 1000x660 once; maximised once. |
| Tools | Windows UI Automation (control tree, tab order, tooltips), PrintWindow screenshots, my own pixel-contrast measurement. |
| Timing | Measured 3 starts per build on this PC while two other agents were also working (so numbers are, if anything, pessimistic). |

Screenshots are in `docs/audits/SS-AUD-01/`.

## 2. Findings

### High

**SS-AUD-01-01 - High - The first start shows a Windows "Security Warning" with Cancel as default, not the dialog the Quick start describes**
- Place: the double-click on `ScoreShaper.exe` after unzipping; `release/QUICK-START.txt:15-17`; the exe is unsigned (`Get-AuthenticodeSignature` = NotSigned; `ScoreShaper.exe` is 150.1 MiB).
- What the buyer sees (measured, screenshot `01-security-warning.png`): "Open File - Security Warning. The publisher could not be verified. Are you sure you want to run this software?" with Publisher "Unknown Publisher", a red shield, buttons Run and Cancel, Cancel highlighted. QUICK-START.txt promises "Windows protected your PC ... click More info, then Run anyway". That blue SmartScreen box could not be reproduced here (it needs a real browser download and an online reputation check; see SS-AUD-14); with the zip mark I tested, Windows showed the older box instead, which has no "More info".
- Why it costs a sale: this is the first thing every buyer meets, before the app has shown anything; a text that describes a different box makes the warning look worse ("the author does not know what this does"). Nobody reads QUICK-START.txt before the first double-click anyway: it is a loose file in the zip.
- Fix: (1) Put one sentence about both boxes on the store pages and as the first line of QUICK-START.txt: "Windows shows 'Windows protected your PC' (blue) or 'Security Warning: publisher could not be verified' (grey): click More info, then Run anyway - or Run. This is because the file is new and unsigned, not because anything is wrong." (2) Show the same note on a `START-HERE.txt` named so it sorts first. (3) The free ways to soften the warning are the job of SS-AUD-14.
- Needs real users: how many stop at the box.

**SS-AUD-01-02 - High - The first window opens in an error state**
- Place: Start tab and run area before any input: `MainWindow.xaml:77` and `:124` (red `ErrorText`), `:706-721` (red "Please fix these settings before Preview or Process:" panel), `:642-649` (Preview, Process, Cancel, Watch folder greyed), `SettingsValidator.cs:44` and `:49` (the two messages).
- What the buyer sees (screenshot `02-first-window-demo.png`): "1. Your songs" with a red line, "3. Where to save" with a red line, and a big pink panel on the right repeating both lines. Four lines of red for two missing folders, Preview and Process greyed, an empty table that says "Nothing here yet". The buyer has done nothing wrong and is already being told to "fix" things.
- Why it costs a sale: a first impression of "errors" and "locked" on a tool whose promise is that it checks every note; it adds friction exactly where the owner measured 0 conversions. Red is the app's colour for "failed" later.
- Fix: before the first run (or while a field has never been touched) show neutral hints, not errors: no red text, no pink panel; show the Preview and Process buttons enabled and, when pressed with a missing folder, scroll to the field and say what is missing once ("Choose your songs folder first"). Keep the red panel for real settings problems (a typed folder that does not exist, section 2 of AUD-02). Before / after: before = 2 red lines + pink panel + 2 greyed buttons; after = the same Start tab in normal text colour, the buttons look normal, the empty-table message becomes the single guide ("1. Choose your songs folder").
- Needs real users: whether they read it as an error or as a to-do list (it uses the word "fix").

### Medium

**SS-AUD-01-03 - Medium - Preview is locked until a save folder is chosen, although Preview writes nothing**
- Place: `SettingsValidator.cs:49`, `MainViewModel.Run.cs:87` (`CanRun` needs no problem at all), `MainWindow.xaml:119` ("A folder for the new files. It must not be the songs folder.").
- Seen (measured, `13-output-empty-preview-locked.png`): songs folder valid, save folder empty: Preview and Process both greyed.
- Why: the safest, most convincing first action (Preview) needs a decision about where files would go. A buyer wants to see the plan first.
- Fix: Preview needs only the songs folder. For the save folder, offer a default when the songs folder is chosen: a new folder next to it named `<songs folder name> - ScoreShaper` (never inside it), shown in the box and changeable. One decision fewer on the Start tab.

**SS-AUD-01-04 - Medium - Nothing to try without a song folder (no sample songs, no first success within a minute)**
- Place: Start tab step 1 (`MainWindow.xaml:71-76`), zip contents (section 4).
- Seen: the box is empty and the Browse picker opens in Documents (`03` browse screenshot not kept: it showed the owner's folder list). A buyer who downloaded the demo from a store page but keeps tabs elsewhere (or has none yet) cannot see the product work.
- Fix: ship a small `Sample songs` folder (6 generated alphaTex or .gp demo songs, a few KB each) next to the exe, and on first run put it into step 1 with the line "No songs yet? Use these samples" and a button "Use the sample songs". With the save-folder default of -03 the first success is two clicks (Preview, Process). Ties in with SS-SALE-01 (free sample pack).
- Needs real users: how many demo downloaders have no ready folder.

**SS-AUD-01-05 - Medium - Demo: Preview promises "Ready 12", Process saves 10 and calls the other 2 "Skipped"**
- Place: `ProductInfo.cs:12` (limit 10, Preview unlimited), `BatchProcessor.cs:275-279`, `MainWindow.xaml:679-684` ("Skipped" chip).
- Seen (measured, `09-demo-preview-12-ready.png`, `10-demo-process-10-of-12.png`): Preview of 12 songs: "Ready 12 / Failed 0 / Skipped 0". Process: "Done 10 / Failed 0 / Skipped 2" and the yellow note "Demo version: 10 of 12 songs were processed (at most 10 per run)...". In `report.csv` the two rows say "Skipped ... Demo version: only 10 songs are saved per run." (good), but the screen's grey "Skipped" reads like the app chose to skip them.
- Why: Preview is the plan; the plan is wrong for a Demo user, who learns about the limit only after the run (in the Full build nothing differs). Honest but surprising.
- Fix: in the Demo, Preview marks songs 11 and later "Demo limit: not saved in the Demo" (status "Over limit", orange chip "Over demo limit 2") and shows the yellow note before the run starts: "The Demo saves 10 songs per Process. Preview shows all."; the Process note says "2 songs were left out by the Demo limit".

**SS-AUD-01-06 - Medium - The Demo limit note has a link that cannot be clicked; the Buy button tooltip is vague**
- Place: `BatchProcessor.cs:277-278` (URL inside the text), `MainWindow.xaml:693-704` (plain `TextBlock`), tooltip `MainWindow.xaml:40` ("The demo saves a few songs per run").
- Seen: the note ends with `https://s070s.gumroad.com/l/scoreshaper` as plain text; the buyer has to select and copy it (a TextBlock cannot be selected either). The Buy button at the top is the working path, but the eye is on the note.
- Fix: put a button "Buy the full version - USD 17" inside the yellow note (same command as `BuyFullVersionCommand`), and change the tooltip to "The Demo saves up to 10 songs per run; the full version has no limit." Keep the plain URL only in the log/report.
- Link check made today: `https://s070s.gumroad.com/l/scoreshaper` answers HTTP 200; the itch.io page answered 429 (rate limit) to my request, so not checked.

**SS-AUD-01-07 - Medium - Nothing in the zip, the Quick start, the guide or the licence says the Demo is limited, and they speak to buyers only**
- Place: `release/QUICK-START.txt:67-69` ("Write through the store page where you bought ScoreShaper"), `EULA.txt:6-10, 31, 56` ("buy", "refund", "bought"), `ScoreShaper-Guide.html` (no word "demo" anywhere; searched), the Demo zip is byte-identical to the Full zip in all text files (same sizes).
- Seen: a person who downloaded the free Demo reads "where you bought" and "ask the store for a refund" and finds no mention of the 10-song limit or of what the Full version adds. EULA 2a still says "license key" although the license key was removed (HANDOFF: removed from Gumroad).
- Fix: build the Demo zip with its own QUICK-START.txt: first lines "This is the free Demo: Preview is unlimited, Process saves 10 songs per run. The full version (USD 17) removes the limit: <link>", "Questions: write via the page where you downloaded it". Edit the EULA to "license" without "license key", and "buy/refund" -> "obtain / refund where one applies". Add one "Demo and Full" paragraph to the guide's "First start".

**SS-AUD-01-08 - Medium - The zip has no folder and 7 loose files, one of them for the itch.io app**
- Place: `release/make-release.ps1:38-44` (`Compress-Archive -Path "$packageFolder\*"`), measured zip listing: `.itch.toml` (340 B), `CHANGELOG.txt`, `EULA.txt`, `QUICK-START.txt`, `ScoreShaper-Guide.html` (260 KiB), `ScoreShaper.exe` (150.1 MiB), `THIRD-PARTY-NOTICES.txt` (39 KB).
- Seen: unpacking onto the Desktop or into Downloads (drag out of the zip, or "extract here" in 7-Zip) scatters 7 files; sorted by name `.itch.toml` is first and the program sits in the middle between the guide and the notices; the buyer does not know which file to open. `.itch.toml` is only meant for the itch app (the Gumroad zip carries it too).
- Fix: put everything in one folder `ScoreShaper-1.2.1\` (or `ScoreShaper-Demo-1.2.1\`) inside the zip, name the Quick start `START-HERE.txt`, drop `.itch.toml` from the Gumroad zip (butler already uploads a folder; keep it only for the itch.io channel), keep `ScoreShaper.exe` the only program file. Both editions use the same file name `ScoreShaper.exe`: unzipping both into one folder overwrites one with the other; name the Demo exe `ScoreShaper-Demo.exe`.

**SS-AUD-01-09 - Medium - A button label is cut off in the first window: "Open resu"**
- Place: `MainWindow.xaml:641-654` (DockPanel with 4 left buttons and 2 right buttons, no wrapping).
- Seen (measured, `02-first-window-demo.png`, same in Full): at the default 1280x860 the button reads "Open resu"; at the smallest allowed window 1000x660 (`11-smallest-window-1000x660.png`) "Watch folder" is cut in half and "Open results" and "Delete results..." are not visible at all, and the right card runs past the window edge. At the maximised 1920 width it is fine.
- Why: a cropped label on the very first screen reads as unfinished, and at the allowed minimum size two buttons cannot be reached except by enlarging the window.
- Fix: put the six buttons in a `WrapPanel` (or give "Open results" `MinWidth` and move "Open results" and "Delete results..." into the results card header); set the window `MinWidth` to what the right column needs (about 1180) or make the layout stack when narrow.

**SS-AUD-01-10 - Medium - The default window (1280x860) is taller than many laptop screens (predicted)**
- Place: `MainWindow.xaml:7` (`Height="860"`, `MinHeight="660"`), `:8` (`CenterScreen`, no clamp to the work area).
- Predicted (not measured, I did not change the display scale): a 1920x1080 laptop at 125 % has 864 DIPs of height, about 824 usable above the taskbar, so the bottom ~40 px (the "Show all settings" check box and the bottom of the results) sit under the taskbar; at 150 % (720 DIPs) about 150 px are off-screen; 1366x768 screens lose ~130 px.
- Fix: in `OnSourceInitialized` clamp `Height` and `Width` to `SystemParameters.WorkArea` (keeping `MinHeight` 660), so the window always fits. Confirm on a 125 % / 150 % machine.

**SS-AUD-01-11 - Medium - Keyboard order is wrong in four places**
- Place: `MainWindow.xaml:21-41` (Help declared before Buy, both `Dock=Right`), `:74-75` and `:121-122` (Browse button declared before its text box), `:650-653` (Delete results before Open results), `:627` (the splitter is a Tab stop).
- Measured Tab order from the window (UI Automation focus): Help, Buy the full version, Start tab, Browse (songs), songs box, Include subfolders, File types, preset list, Save as preset, Browse (save), save box, Show all settings, splitter, Delete results, Open results, the problem list, Parts tab, Show only failed, More columns, then Help again. Visually the order is Buy then Help, box then Browse, Open results then Delete results.
- Why: a keyboard or screen-reader user (WCAG 2.4.3 Focus Order) lands on the button before the field it belongs to; focus on a splitter and on a read-only message list is noise.
- Fix: declare controls in reading order (use `DockPanel` with the box last in the XAML but `TabIndex`, or put field and button in a `Grid` with two columns), set `IsTabStop="False"` on the `GridSplitter` and the error `ItemsControl`.

**SS-AUD-01-12 - Medium - Fields have no accessible names; both Browse buttons are called "Browse..."**
- Place: `MainWindow.xaml:75, 122` (`TextBox`, no `AutomationProperties.Name`), `:100` (`ComboBox`), `:74, :121` (`Browse...`), tab controls `:64, :725` (unnamed).
- Measured (UI Automation tree): the two folder boxes and the preset list have Name "" (`Edit ""`, `ComboBox ""`), the two Browse buttons have the same name. A screen reader says "edit" and "Browse button" twice. WCAG 4.1.2 (Name, Role, Value).
- Fix: `AutomationProperties.LabeledBy` to the step title or `AutomationProperties.Name="Songs folder"`, "Save folder", "Preset"; Browse buttons "Browse for songs folder" and "Browse for save folder"; name both tab controls ("Settings", "Results").

**SS-AUD-01-13 - Medium - "Open results" and "Delete results..." do nothing visible on a first start**
- Place: `MainViewModel.cs:292` and `OutputCleaner.cs:77` (messages), `MainViewModel.Run.cs:307-310` (`AddLog` writes to the Log tab, which is not the visible tab).
- Measured (`07-silent-buttons-log-tab.png`): both buttons are enabled on the first window, a click does not change anything on screen; the messages "The save folder does not exist yet: press Process first." and "The output folder does not exist, so there is nothing to clean." only appear if the buyer opens the Log tab. The first message is also wrong in one detail: with nothing chosen the buyer cannot press Process.
- Fix: grey both buttons until the save folder exists (tooltip says why), or show the message in a yellow note above the results; one wording ("save folder") everywhere.

### Low

**SS-AUD-01-14 - Low - The Quick start window is a hard-wrapped text file in a monospace box**
- Place: `HelpTexts.cs:13`, `MainViewModel.Help.cs:22`, `TextWindow.xaml:13-14`, `release/QUICK-START.txt` (lines wrapped at ~100 characters).
- Seen (`04-help-quick-start.png`): in the 760-px window the 100-character lines wrap again, leaving single words alone on a line ("repeated", "versions,", "read,", "any MIDI"); the layout is a text file, not a page. The same box is used for What's new, Licence, Notices and Support.
- Fix: the Quick start and What's new as the guide's HTML (or a `FlowDocument` with headings and a proportional font); keep the monospace box only for notices and the log.

**SS-AUD-01-15 - Low - Secondary text is light (measured 3.1 to 3.3:1)**
- Place: `App.xaml:63-73` (`Hint` and `Caption` styles: `TextFillColorSecondaryBrush`, 12-13 px).
- Measured from the screenshot (darkest pixel of the text against its background): step hints 3.13:1, tagline 3.11:1, "Nothing here yet" 3.17:1, "4. Go" hint 3.29:1, "Total time" 3.13:1. WCAG 2.2 AA asks 4.5:1 for text this size. Anti-aliasing makes thin text read lighter than its real colour (the primary text measures `#343434` instead of the theme's `#1B1B1B`), so the true values are probably a little better; confirm with a colour picker. Primary text 12.0:1, red error 5.5:1, white on blue button 5.7:1, notice 11.5:1 all pass.
- Fix: use `TextFillColorPrimaryBrush` at 13 px for the hints under the three steps (they are instructions, not decoration) and keep the secondary colour for captions only.

**SS-AUD-01-16 - Low - Two accent (blue) buttons in the Demo**
- Place: `MainWindow.xaml:38-41` (Buy) and `:644` (Process). Fluent guidance: one accent button per screen for the main action.
- Seen (`10-demo-process-10-of-12.png`): "Buy the full version" and "Process" are both solid blue. On the first window Process is grey so only Buy is blue: the first thing that draws the eye on a first-run screen is the purchase button, not the first step.
- Fix: make Buy a normal (outlined) button until a run has hit the limit, or place it in the results card as part of the limit note (see -06).

**SS-AUD-01-17 - Low - A tab bar with one tab**
- Place: `MainWindow.xaml:64-68`. Seen: a single tab "Start" above the steps on the first window (`02-first-window-demo.png`); the other seven tabs appear only after "Show all settings". A lone tab looks like an unfinished control.
- Fix: hide the tab strip while "Show all settings" is off (the content is the same page).

**SS-AUD-01-18 - Low - "Delete results..." names Guitar Pro and MIDI only, but it also deletes PDF sheets**
- Place: `MainWindow.xaml:651` (tooltip), `MainViewModel.cs:332` (question), `OutputCleaner.cs:16` (".gp, .mid and .pdf"), `QUICK-START.txt:51` (names PDFs).
- Measured: the question reads "Delete 82 Guitar Pro and MIDI files and the reports from <folder>? Other files in that folder are kept. Deleted files cannot be restored." (`12-delete-results-confirm.png`). It is correct about the default answer (No) and about permanence, but a user with PDF sheets is not told PDFs go too.
- Fix: "Delete 82 files (Guitar Pro, MIDI, PDF) and the reports ..." and the matching tooltip; singular/plural ("1 files" is possible for one result).

**SS-AUD-01-19 - Low - EULA wording**
- Place: `release/EULA.txt:6-7, 10, 15-16, 31, 56`. "license key" (2a) although there is none; the whole text speaks of buying. Covered in -07; listed here for the Full buyer: no change to legal substance is proposed.

**SS-AUD-01-20 - Low - "ScoreShaper.Cli is available on request"**
- Place: `release/QUICK-START.txt:64-65`. A sentence that offers something not in the zip makes a buyer ask "what else is missing?". Either ship it in the Full zip (it is built anyway) or delete the sentence.

**SS-AUD-01-21 - Low - The first-run "Something went wrong" box shows a raw system message**
- Place: `App.xaml.cs:39, 43`. Text: "Something went wrong, but the app is still running." followed by the exception text of the system. Not triggered in this audit (no crash on demand): read from the code. The details-folder line is good; the raw text may be English-only and technical.
- Fix: show a fixed sentence, "ScoreShaper hit a problem. Nothing in your songs was changed. The details are in <path>" and keep the raw text only in the log.

**SS-AUD-01-22 - Low - Plain system message boxes**
- Place: `Dialogs.cs:46-62`. The Delete question (`12-delete-results-confirm.png`) is the old-style Windows message box beside Fluent windows (Save as preset, About use the new look). Harmless; only worth doing with the next design batch.

### Info

**SS-AUD-01-23 - Info - Start time is fast: median 1.88 s (Full, never-run copy), 1.88 s (Demo)**
- Measured with a stopwatch from process start to the Start tab being on screen: Full (first ever start of that copy) 2.06 s, 1.78 s, 1.88 s; Demo 1.88 s, 1.79 s, 1.95 s; window frame appears at about 1.5 to 1.7 s; memory about 118 MB. The 150 MB single file does not cause a blank wait on this PC (NVMe, ESET Security running). The first ever start of a version unpacks its native libraries into `%TEMP%\.net\ScoreShaper\<hash>`; the first start of a Full copy was only 0.2 s slower. A slower disk or antivirus could take longer: not measured.

**SS-AUD-01-24 - Info - Nothing is installed and almost nothing stays behind**
- Measured after closing: `%AppData%\ScoreShaper\settings.json` (about 2.9 KB, written when the window closes) and nothing else; `%LocalAppData%\ScoreShaper` (logs, help copy) is created only after a crash or F1. The single-file program leaves 6 native DLLs per version in `%TEMP%\.net\ScoreShaper` (about 13 MB each; 53 MB for the versions I have run here); Windows cleanup removes them eventually. Positive for trust: the quick start says so in plain words.

**SS-AUD-01-25 - Info - Identity is consistent**
- Window title "ScoreShaper Demo 1.2.1" / "ScoreShaper 1.2.1" (`MainWindow.xaml.cs:21`), About "ScoreShaper Demo", "Version 1.2.1" (`AboutWindow.xaml.cs:12-13`), the file properties say product "ScoreShaper", company "s070s", copyright "Copyright (c) 2026 s070s", version 1.2.1 (identical in Demo and Full: the Demo is not marked in the file properties, harmless). Taskbar shows the blue note icon with the title. Antivirus (ESET) did not flag the file.

**SS-AUD-01-26 - Info - Owner rules seen from the buyer's side (no change proposed)**
- "Start tab stays at 3 steps": the tab shows four numbered headings ("1. Your songs", "2. What to do", "3. Where to save", "4. Go", `MainWindow.xaml:71, 99, 118, 126`); the fourth is a one-line hint, not a step, but the buyer counts four. "No code signing" is what produces -01. "C/Am": first window shows "G/Em" keys in results (`09`), readable. "No license check": the Demo is a separate build; a Full buyer can pass the exe on (EULA forbids it); nothing for this audit.

**SS-AUD-01-27 - Info - What is good on the first window**
- Plain step titles, a one-line hint under each, "Include subfolders" on by default, `.xml` off by default with a reason, a Preview that finishes 12 songs in 1.4 s, a Process of 12 songs in 1.9 s, a message box that defaults to No on delete, the Help menu and About look current (Fluent, rounded corners, light/dark follows Windows). The preset text under the list is short and clear ("Cuts each song into parts of about 16 bars and leaves out music that repeats, so you practise each riff once.").

**SS-AUD-01-28 - Info - "Save as preset" box**
- `PresetNameWindow.xaml`: label, one field, example only as a tooltip ("A name you will recognise later, for example "Bass lessons, 8 bars""), Save (accent) and Cancel; Enter saves, Esc cancels. Works; the example could be grey hint text under the field instead of a tooltip (Low, folded into -14's design batch). Details of its messages are in SS-AUD-02.

## 3. Coverage table

"ok" = tried in the running builds and nothing to report. Source lines are from the worktree at main `1b7a9ee`; "Demo" = tried in the Demo build, "Both" = Demo and Full.

### 3.1 The zip and the first double-click

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Zip file names `ScoreShaper-Demo-1.2.1-win-x64.zip`, `ScoreShaper-1.2.1-win-x64.zip` and `.sha256.txt` | `release/make-release.ps1:46` | Both (listed) | -08 (same exe name), otherwise ok |
| Zip size 68.4 MB, unpacked 150.5 MB | measured | Both | ok |
| Zip contents and order | `make-release.ps1:38-44` | Both | -08 |
| `.itch.toml` | `release/.itch.toml` | Both | -08 |
| `CHANGELOG.txt` (what's new; first entry 1.2.1) | `release/CHANGELOG.txt:1-5` | Both | ok |
| `EULA.txt` | `release/EULA.txt` | Both | -07, -19 |
| `QUICK-START.txt` text and its "Windows protected your PC" line | `release/QUICK-START.txt:15-17` | Both | -01, -07, -20 |
| `THIRD-PARTY-NOTICES.txt` | `release/THIRD-PARTY-NOTICES.txt:1-20` | Both | ok (MPL text and source link present) |
| `ScoreShaper-Guide.html` (first start, three steps, tutorials, results, settings, presets, safety, questions, support) | `release/ScoreShaper-Guide.html` | read, not opened in a browser | -07 (no Demo text) |
| Mark of the Web / Windows warning | zone 3 on the zip copy | Demo | -01 |
| Antivirus (ESET) | - | Both | ok (no detection) |
| `ScoreShaper.exe` properties, signature | exe | Both | -01 (unsigned); Info -25 |
| Start time (3 starts per build) | measured | Both | Info -23 |

### 3.2 First window (Start tab, run area)

| Item (label / control) | Source | Tried in | Verdict |
|---|---|---|---|
| Window title, size 1280x860, min 1000x660, centred | `MainWindow.xaml:6-8`, `MainWindow.xaml.cs:21` | Both | -10; Info -25 |
| Window icon / taskbar icon / app tile `♫` | `MainWindow.xaml:43-47`, `app.ico` | Both | ok |
| "ScoreShaper" title, tagline "Cut, transpose and convert many Guitar Pro and MIDI songs at once" | `MainWindow.xaml:49-50` | Both | -15 |
| "Buy the full version" button and tooltip | `MainWindow.xaml:38-41`, `MainViewModel.Help.cs:42` | Demo (hidden in Full) | -06, -16 |
| "Help" button, tooltip "User guide (F1), quick start, what's new, license, support and About." | `MainWindow.xaml:21-23` | Both | -11 (tab order) |
| Help menu: User guide (F1), Quick start, What's new, Support, License agreement, Third-party notices, About ScoreShaper | `MainWindow.xaml:26-34`, `MainViewModel.Help.cs:18-38` | Both (all except User guide opened) | ok except User guide not opened (browser) |
| Quick start / What's new / License / Notices windows | `TextWindow.xaml:1-16` | Demo | -14 |
| Support window: text, "Open problem logs" button, support details | `MainViewModel.Help.cs:9-16, 35`, `HelpTexts.cs:70-77` | Demo (text read; button not pressed: it opens Explorer) | ok; text "where you bought" -> -07 |
| About window: name, version, description, copyright, Arobas notice, built-with line, "Copy support details", "Close" | `AboutWindow.xaml:10-33`, `.cs:12-13, 53-54` | Demo | ok |
| Tab "Start" (only tab) | `MainWindow.xaml:68` | Both | -17 |
| "1. Your songs" heading + hint "The folder with your song files. They are only read, never changed." | `MainWindow.xaml:71-72` | Both | -15 |
| Songs folder box (tooltip "The folder with your Guitar Pro, MIDI or MusicXML files...") | `MainWindow.xaml:73, 75` | Both | -11, -12 |
| "Browse..." (songs) and its folder dialog "Choose the folder with your songs" | `MainWindow.xaml:74`, `MainViewModel.cs:269` | Demo | -04, -12 (dialog opens in Documents; ok) |
| Red message under the box "Choose your songs folder (step 1 on the Start tab); it must exist." | `MainWindow.xaml:77`, `SettingsValidator.cs:44` | Demo | -02 |
| "Include subfolders" (tooltip) | `MainWindow.xaml:78-79` | Both | ok |
| "File types" expander + 9 check boxes (.gp, .gpx, .gp5, .gp4, .gp3, MIDI, MusicXML, .xml, Capella, alphaTex) and tooltips | `MainWindow.xaml:80-97` | Demo (closed state; the list is covered in SS-AUD-02) | ok (a lone grey bar that looks like a combo box: see -17's design batch) |
| "2. What to do" heading, preset list (default "Split + match + remove duplicates"), description under it | `MainWindow.xaml:99-114`, `PresetGuide.cs:24-25` | Both | ok (the 42 presets: SS-AUD-02) |
| "Save as preset..." button and window | `MainWindow.xaml:115-116`, `PresetNameWindow.xaml` | Demo | ok; Info -28 |
| "3. Where to save" heading, hint "A folder for the new files. It must not be the songs folder." | `MainWindow.xaml:118-119` | Both | -15 |
| Save folder box, "Browse...", red messages | `MainWindow.xaml:120-124`, `SettingsValidator.cs:49, 56` | Demo | -02, -03, -12 |
| Messages "The save folder must be different from the songs folder and must not contain it." | `SettingsValidator.cs:56` | Demo (`08-same-folder-error.png`) | ok (clear) |
| "4. Go" heading and hint | `MainWindow.xaml:126-128` | Both | -15; Info -26 |
| "Show all settings" check box + tooltip | `MainWindow.xaml:131-132` | Both | ok (the other tabs are other audits) |
| Splitter "Drag to give the settings or the results more room." | `MainWindow.xaml:627-628` | Both | -11 |
| Buttons Preview, Process, Cancel, Watch folder + tooltips | `MainWindow.xaml:642-649` | Both | -02, -09, -16 |
| Buttons Open results, Delete results... + tooltips | `MainWindow.xaml:650-653` | Both | -09, -13, -18 |
| "No run yet" progress card, counts chips Ready/Done, Failed, Skipped, elapsed text | `MainWindow.xaml:657-690`, `MainViewModel.Run.cs:39, 224-244` | Both | -05; ok |
| Yellow Demo note | `MainWindow.xaml:693-704`, `BatchProcessor.cs:277-278` | Demo | -05, -06 |
| Pink "Please fix these settings..." panel and "tick Show all settings" line | `MainWindow.xaml:706-721` | Demo | -02 |
| Results tabs Parts / Log, "Show only failed", "More columns", table columns, empty text "Nothing here yet..." | `MainWindow.xaml:724-817` | Both | -15 (empty text); columns: SS-AUD-04 |
| "Delete results" question box | `MainViewModel.cs:331-335`, `Dialogs.cs:57-62` | Demo | -18, -22 |
| Close the window during a run question | `MainWindow.xaml.cs:84-85` | not run (needs a long run) | not verified |
| "Something went wrong" / "The app could not start" boxes | `App.xaml.cs:39, 43` | not triggered | -21 (read from code) |
| Settings file written on close, logs on a crash | `MainViewModel.cs:73-83`, `CrashLog.cs:19-39` | Demo | Info -24 |

### 3.3 Demo against Full

| Difference | Source | Tried in | Verdict |
|---|---|---|---|
| Title / About name "ScoreShaper Demo" vs "ScoreShaper" | `ProductInfo.cs:23` | Both | ok |
| "Buy the full version" button only in the Demo | `MainWindow.xaml:41` | Both | -06, -16 |
| Process limit 10 songs per run, Preview unlimited, report text | `ProductInfo.cs:12, 26`, `BatchProcessor.cs:27, 275-279` | Demo (12 songs) | -05, -06 |
| Store link `https://s070s.gumroad.com/l/scoreshaper` (HTTP 200 today); itch link `https://s070s.itch.io/scoreshaper` (HTTP 429 today) | `ProductInfo.cs:9`, `HelpTexts.cs:20-21` | link check | ok / not checked |
| Texts in the zip identical between editions | zip listing | Both | -07 |

## 4. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish; (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish (alignment, spacing, sizes, wording, states) | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Zip in Explorer | No: seven loose files, the program is not first, no "start here" | n/a; names mix upper case and dot-file | Worse: Windows 11 users expect an installer or a single folder | -08, -01 |
| Windows security box | No: the Quick start does not match the box | native | native, but the unsigned look is a red shield | -01 |
| First window, Start tab | Mostly: numbered steps and hints guide; stops at "no folder yet" | Good type scale (20/15/14/12) and 8-px spacing; red errors on arrival; hint contrast low; one lone tab; clipped button | Fluent look, Segoe UI, rounded cards, light/dark: close to a Windows 11 app; the stacked red messages and the lone tab are not | -02, -03, -04, -15, -17 |
| Run area (buttons, progress card) | Yes once folders are set; empty state is the instruction text | Clipped "Open results", 4 + 2 buttons on one line, two accent buttons in the Demo | Windows 11 apps put the one main action as the accent and secondary actions in a command bar or menu | -09, -16, -13 |
| Results pane, empty state | Yes: "Nothing here yet" tells the three steps | Text is grey and small (3.2:1); wording repeats the Start tab | Plain empty-state text; Windows 11 uses an icon plus one line | -15 |
| Results pane after Preview / Process (Demo) | Partly: "Ready 12" then "Done 10 / Skipped 2" confuses | Chips with dots are clear; yellow note good; link dead | Notice banner like Windows InfoBar: yes, but without its button | -05, -06 |
| Help menu | Yes | Clear, F1 shown | Matches Windows 11 context menus | ok |
| Quick start / What's new / License windows | Readable but heavy | Hard-wrapped monospace, orphan words | Looks like Notepad, not a Windows 11 page | -14 |
| About window | Yes | Good: icon, version, copy button | Matches | ok |
| Save as preset window | Yes | Example hidden in a tooltip | Matches | Info -28 |
| Delete results question | Yes; default No | Old-style message box | Windows 11 uses the same box for classic apps; a ContentDialog would match the rest | -18, -22 |
| Keyboard and screen reader | No: order and names | n/a | Below Windows 11 apps | -11, -12 |
| Small screens, 125 / 150 % scaling | Predicted: window taller than the screen | n/a | Windows 11 apps fit the work area | -09, -10 (not measured at 125 / 150 %) |

## 5. Proposed changes that alter the layout (for the SS-AUD-SUM yes or no)

1. **Start tab first state** (-02, -03, -04, -17): before = red errors, greyed buttons, one tab; after = neutral hints, Preview/Process enabled, the save folder pre-filled from the songs folder (`<songs> - ScoreShaper`), a "Use the sample songs" link under step 1, no tab strip until "Show all settings".
2. **Action row** (-09, -13, -16): before = six buttons in one DockPanel; after = Preview, Process, Cancel on the left (Process the only blue button), "Open results" in the results card header after a run, "Watch folder" and "Delete results..." in a "..." menu.
3. **Demo notice** (-05, -06): before = yellow plain text with a URL; after = an InfoBar with the sentence and a "Buy the full version - USD 17" button, "Over demo limit" shown in Preview.

## 6. Not covered and why

- 125 % and 150 % display scaling and high-contrast themes: the task did not allow changing display settings; -10 is a prediction.
- The real SmartScreen "Windows protected your PC" box (needs a browser download and an online reputation check, SS-AUD-14); the User guide (F1) opening in the browser (it starts the owner's default browser; the file ships and its headings were read); the Support "Open problem logs" button (opens Explorer); the Gumroad Buy click (opens the browser; the link was checked with a request only).
- "Real songs of several formats": the repo's `tests/` folders contain no song files and `input/` is not allowed; only my generated alphaTex songs (and the .gp and .mid files the app wrote from them, which AUD-02 and AUD-03 read back) were used. Messages for damaged or unusual real files are covered in SS-AUD-02 and later audits.
- Closing during a run, and "Something went wrong": not triggered (-21 from code).
- A cold start after a Windows restart, and on a slow disk or with another antivirus.

## 7. Cleanup and state

- Processes started: PIDs 7116 (first run), 17768, 6776, 12732, 19592, 21872, 21632 (timed starts), 14804, 22048: all closed (checked, none left).
- Settings: `%AppData%\ScoreShaper` moved aside before the first start, my run's copy kept in my temp folder, the original moved back and compared by hash with the copy taken before (`settings.json` equal); it is touched again in AUD-02 and AUD-03 and restored at the end of AUD-03.
- Songs and results stayed in my temp folder; the repo and the app were not changed (`git status` in the worktree is clean).

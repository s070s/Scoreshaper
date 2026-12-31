# SS-AUD-12 - Consumer audit: the window as a whole, polish and modern look (ends with one redesign proposal)

Written 2026-11-20. Audit only: no code, text, store page or setting file was changed in the app or the repo (the settings file was copied first and put back byte for byte, see section 8). Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say "needs real users". This audit builds on SS-AUD-01 (first run), -02 (Start tab), -03 (Split tab) and -10 (results area); what they found is named, not repeated.

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 0 |
| Medium | 7 |
| Low | 7 |
| Info | 3 |
| **Total** | **17** |

The three that would lose a sale first (the window as a whole has no High: the Highs of the first run are in SS-AUD-01):
1. **SS-AUD-12-05 (Medium)** - the window looks like a 2021 form, not a Windows 11 app: text-only buttons, no icons, two classic tab strips, 14 to 20 loose controls per page, one blue button that is not the first thing the eye meets. The store screenshots are the first impression and this window is the product.
2. **SS-AUD-12-07 (Medium)** - from the first window to the first result a buyer must make three folder-and-list decisions and about eleven clicks; at least three of them can be decided by the app (SS-AUD-01-02, -03, -04 name the pieces).
3. **SS-AUD-12-01 (Medium)** - the window is two fixed columns: at the allowed minimum 1000x660 buttons are cut off and unreachable, at 1366 wide the Play row re-wraps, maximised leaves the left column half empty.

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | Detached worktree at main `07a2003` (has Play and Preview). Full: `dotnet build -c Release` (0 warnings); Demo: `dotnet build -c Release -p:Edition=Demo` (0 warnings); each output copied to my temp folder and run from there. Source line numbers are from that worktree. |
| Songs | Generated alphaTex only, nothing from `input/` (12 demo songs, an error set, a names set, a 302-character folder, 40 songs for a long run, 2 key songs; details in SS-AUD-10 section 1). The repo has no song files and `input/` is not allowed, so no real songs in several formats were available. |
| Display | 1 screen 1920x1200, **100 % scaling only**, Windows 11 build 26300, light theme, normal contrast, English (US). I did **not** change any Windows display setting: other agents' windows were running at the same time and a scaling or theme change would have moved them. Scales 125, 150 and 200 %, 4K, a second monitor, dark mode and the high-contrast theme are therefore predicted from the code, not measured (marked "predicted"). |
| Window sizes tried | 1280x860 (default), 1000x660 (minimum), 1366x728 (a 1366x768 laptop minus the taskbar), maximised 1936x1168. |
| Tools | Windows UI Automation (control tree, patterns, tooltips as help text), key presses only after checking that my window was in front, PrintWindow screenshots, my own pixel contrast measurement, headless Edge only for the mock-ups (profile in `browser-profiles`, closed by the script). |
| Processes | PIDs 19344 (Demo), 5876, 13092, 9836 and 15772 (Full), 3680 (a helper that held a file). All stopped. |

Screenshots of the real window: `docs/audits/SS-AUD-12/real-*.png`. Mock-ups: `docs/audits/SS-AUD-12/01-...07-mock-*.png` (drawn as HTML and rendered to PNG; the app was not edited).

## 2. Findings

### Medium

**SS-AUD-12-01 - Medium - Two fixed columns: cut off at the minimum size, wasted space when large, re-wrapping rows in between**
- Place: `MainWindow.xaml:8` (1280x860, min 1000x660), `:56-61` (column widths 580 / 16 / * with minimums 420 and 380), `:642-655` (one `DockPanel` of six buttons), `:729-752` (a `WrapPanel`).
- Measured:
  - 1000x660 (`real-2-window-1000x660.png`): "Watch folder" is cut in half ("Wat"), "Open results" and "Delete results..." are not on screen at all, the progress card runs past the window edge ("Total time 1" cut), the Play row takes 3 lines and the table shows 4 rows. There is no scroll bar for the right column.
  - 1366x728 (`real-3-window-1366x728.png`): all six buttons fit; Play is on the first row, the strip joins it and the time wraps; the table shows 8 rows; the left column cuts "4. Go" and "Show all settings" under the fold (it scrolls). The 728-px height is what a 1366x768 laptop leaves above the taskbar (the default 860 px does not fit; SS-AUD-01-10).
  - 1280x860: "Open resu" cut (SS-AUD-01-09), Play row wraps in 2 or 3 lines depending on the length of the "Playing:" text.
  - Maximised 1936x1168 (`real-4-window-maximised.png`): the left column stays 580 px, so a third of the window is empty under "Show all settings"; the right column stretches and the Notes column becomes 400 px of white; "Preview" is at the left and "Open results" at the far right, 700 px apart.
- Why: laptops with small screens and buyers who maximise meet one of these three states; two of them look broken.
- Fix: a layout that adapts (see section 7): steps collapse to three lines under 1100 px, the action bar has an overflow "..." menu, the results card is the only thing that grows, the minimum window is 900x600 and nothing is clipped at it; clamp the opening size to the work area (SS-AUD-01-10).

**SS-AUD-12-02 - Medium - Screen readers get no names: 36 unnamed boxes across all tabs, no live updates**
- Place: whole window; the only `AutomationProperties` in the app are on the Preview strip (`MainWindow.xaml:744-745`); `rg LiveSetting` finds none.
- Measured (UI Automation, per tab, `Edit` and `ComboBox` with an empty name): Start 2 + 1, Split 3 + 0, Duplicates 3 + 3, Tracks 2 + 2, Pitch 2 + 2, Notation 1 + 4, Output 2 + 2, Library 6 + 1 = 21 edit boxes and 15 drop-downs, **all** unnamed; both tab controls, the results table, the Log list and the progress bar are unnamed too. The label is a separate text block, so a screen reader says "edit" and "combo box". Nothing announces "Done 10, Failed 0" at the end of a run or "Playing ..." when it starts. (Start tab and Split tab were already named in SS-AUD-01-12 and SS-AUD-03-14; here it is every tab.)
- Why: WCAG 4.1.2 (Name, Role, Value) and 4.1.3 (Status Messages). A blind or low-vision musician cannot use the product, and Windows accessibility is part of "a modern Windows app".
- Fix: set `AutomationProperties.LabeledBy` from each label to its field (one style in `App.xaml` that does it for the `FieldLabel`/`Field` pairs); name the tab controls, the table ("Results") and the Log; make the card's count text and the notice a live region (`AutomationProperties.LiveSetting="Polite"`).

**SS-AUD-12-03 - Medium - Keyboard: no access keys, no shortcuts, the order is wrong, message boxes have no Esc**
- Place: `MainWindow.xaml` (no `_` access key in any label; `rg` finds none), `:11-13` (only F1), `MainWindow.xaml.cs:46-57` (Space on the table only), `Dialogs.cs:46-62` (Yes/No boxes).
- Seen: Tab order is the one measured in SS-AUD-01-11 (Help before Buy, Browse before its box, the splitter and the read-only message list are stops). New here: no Alt+letter for Preview, Process, Cancel, Browse or the tabs; no Ctrl+O (songs folder), F5 (Preview) or Ctrl+Enter (Process); the two Yes/No boxes have no Cancel button and a greyed close button (Esc not tried); Enter and Esc are wired in About, Save as preset and the text windows (`IsDefault`/`IsCancel` set, not pressed by me; `AboutWindow.xaml:32`, `PresetNameWindow.xaml:15-16`, `TextWindow.xaml:11`). Left and Right move the Preview line one beat; Space on the strip does nothing. Focus marks are the theme's (a thin dark frame; on the strip a heavy black rounded frame), visible everywhere I looked.
- Fix: access keys on all buttons and tab headers (`_Preview`, `_Process`, `_Cancel` ...), F5 and Ctrl+Enter, correct tab order (SS-AUD-01-11), Esc and a Cancel button in every question, Space on the strip.

**SS-AUD-12-04 - Medium - One thing, several words (table of terms below)**
- Place: all tabs, messages and tooltips (sources in the table of section 4).
- Seen: the folder for the results is called "save folder", "output folder", "Where to save" and "where the new files go" and the tab that sets how files are written is "Output". The written files are "new files", "results", "parts", "output files" and "files". "Preview" is the plan button and the part strip (SS-AUD-10-08). "Done", "Success" and "successful" mean the same. "Cancel", "Stop", "Stopped" and "cancelled" mix. "Duplicates" is a tab (repeated music in a song) and a group in Library (exact copies of files). "Custom" is a preset, a track rule and a tuning. "Keys" is a results tab, a filter, and a column ("Key"). "song" and "file" alternate in one sentence. Ellipsis is the single character "..." in "Browse..." and three dots in "Reading the notes...".
- Why: a buyer cannot tell if two words mean one thing; every doubt costs trust, and the support mail will be about it.
- Fix: one glossary (section 4's right column) applied by one text pass; the fix task changes the strings only, no layout.

**SS-AUD-12-05 - Medium - The look is dated next to Windows 11 apps**
- Place: `App.xaml:21-106` (styles), `MainWindow.xaml` (all pages).
- Measured (every screenshot): 
  - Icons: none except the blue tile with a text note "♫" (`MainWindow.xaml:44-47`, font Segoe UI Symbol); no Segoe Fluent Icons; the Help menu uses a text triangle "Help ▾"; every action is a text button.
  - Structure: two classic tab strips (8 settings tabs and Parts/Keys/Log), not a navigation list or a command bar; every settings page is one long form of 14 to 20 controls in the same weight (`Tracks`, `Notation`, `Output`, `Library`: `real-6-notation-tab.png`, `real-7-tracks-tab.png`, `real-8-library-tab.png`), label column fixed at 230 px (`App.xaml:42`), field widths unlike each other (drop-downs stretch to the edge, number boxes 96 px, the "Keep tracks" text box stretches).
  - Type and spacing: sizes 12 (hints), 13 (`MainWindow.xaml:128`), 14 (body), 15 (section titles `App.xaml:35`) and 20 (title, count) while the Windows 11 ramp is 12 / 14 / 14 semibold / 20 / 28; gaps of 2, 4, 6, 8, 10, 12, 16, 24 px (`App.xaml:38, 67, 94`; the Fluent grid is 4 px steps).
  - Colour: one accent button per screen is right, but in the Demo "Buy the full version" is a second one (SS-AUD-01-16); the accent colour is also the preset group headings, check boxes and the selected tab, so nothing is special.
  - Density: 32 px table rows (touch size), 31 px buttons, 18 px line gaps.
  - What is current: Fluent theme from `PresentationFramework.Fluent` (rounded corners, light/dark by system, accent colour), cards with 8 px radius, soft chips, Segoe UI.
- Why: the owner's brief is "a modern interface anyone understands"; the first look decides whether a buyer trusts a USD 17 tool from one person.
- Fix: the redesign of section 7 (icons from Segoe Fluent Icons, one settings-page style, one notice style, 4-px grid, the type ramp, compact density, one accent action).
- Needs real users: whether the current look puts buyers off, or only the owner.

**SS-AUD-12-06 - Medium (predicted) - Display scaling, 4K and two monitors were not tested; the app has no DPI setting of its own**
- Place: `GuitarProWizard.App.csproj` and the app (no `app.manifest`, no `dpiAwareness` entry; `rg dpi|manifest` finds nothing), `MainWindow.xaml:8` (fixed pixel size).
- Predicted: a WPF app without a per-monitor DPI declaration is "system DPI aware": on a second monitor with another scale the window is scaled by Windows and looks soft, and text may be blurry. At 125/150 % the 1280x860 default is 1600x1075 / 1920x1290 physical pixels: taller than a 1080p screen (SS-AUD-01-10). At 200 % on a 4K screen the layout is the same 1280x860 DIPs, so nothing is lost, but the minimum window 1000x660 DIPs is 2000x1320 pixels.
- Fix: declare per-monitor DPI v2 in an application manifest, clamp the opening size to the work area, then test 100, 125, 150, 200 % on one machine and a two-monitor set-up. Needs a machine with those settings; I did not change this PC's.

**SS-AUD-12-07 - Medium - The path from the first window to the first result: three decisions and about eleven clicks, at least three can go**
- Place: Start tab steps 1 to 4 (`MainWindow.xaml:71-129`), the Browse dialogs, `Preview`/`Process`, the new Play button.
- Walked as a stranger who reads nothing (Demo, generated songs; times are measured for the app, not for a human):

| # | Step | Clicks | Decision |
|---|---|---|---|
| 1 | Double-click the exe, answer the Windows warning (SS-AUD-01-01) | 2 to 3 | - |
| 2 | App opens (1.9 s) in an error state (SS-AUD-01-02) | 0 | "is something wrong?" |
| 3 | 1. Your songs: Browse, find the folder in the picker, Select | 3 to 5 | **which folder** |
| 4 | 2. What to do: the default "Split + match + remove duplicates" is already chosen; reading 43 names to pick another costs time | 0 (or 3) | preset |
| 5 | 3. Where to save: Browse, create or find a folder, Select | 4 to 6 | **which folder, new or existing** |
| 6 | 4. Go: the text says "Press Preview ... then Process" | 2 | Preview or Process? |
| 7 | Find the first result: select a part, press Play (a text button above the list) | 2 | where is the sound? |
| | **Total** | **about 13 to 21** (11 in the shortest case) | 3 real decisions + 2 doubts |

- Measured parts: start to a usable window 1.9 s, Preview 1.5 s and Process 1.1 s for 12 songs, Play sound within a second. A literate stranger plausibly finishes in about 1.5 to 2 minutes, mostly in the two folder pickers (predicted; needs real users).
- What can go (all follow SS-AUD-01): the save folder default `<songs folder> - ScoreShaper` (saves 4 to 6 clicks and one decision); Process without Preview for a first run (Preview is optional and writes nothing, so show "Process" as the one blue button and Preview as a link under it); a "Use the sample songs" link when the songs folder is empty (SS-AUD-01-04); a neutral first state instead of red text. The preset stays as it is. The Start tab keeps its 3 steps (owner rule).
- Fix: the first window of section 7 (`01-mock-first-window.png`).

### Low

**SS-AUD-12-08 - Low - The window always opens at 1280x860 in the middle; size, position and state are never remembered**
- Place: `MainWindow.xaml:8-9` (fixed size, `CenterScreen`); no window fields in the settings (`rg WindowState|RestoreBounds` finds only the minimise hook, `MainWindow.xaml.cs:26`).
- Seen: I resized, maximised and closed; the next start opened at 1280x860 centred. On two monitors it always opens on the primary one; a window left on the second monitor is not found again.
- Fix: save `Left`, `Top`, `Width`, `Height` and maximised in the settings file; on start check that the rectangle is on a visible screen, else centre it; clamp to the work area (SS-AUD-01-10).

**SS-AUD-12-09 - Low - Contrast of secondary text and of the strip colours**
- Place: `App.xaml:63-73` (`Hint`, `Caption`), `MainWindow.xaml:128`, `PartPreview.cs:388-400`.
- Measured again on the Full build: hints under the step titles 3.13:1, tagline 3.11:1, "Total time" 3.13:1, empty-table text 3.2:1, strip hint 3.17:1 (WCAG 2.2 AA asks 4.5:1 for text under 24 px); lightest Preview-strip note colour 2.8:1 (graphics ask 3:1). Passing: body text 12.0:1, white on the blue button 5.67:1, chips 11.0 to 11.2:1, selected row white on blue 5.6:1, red notice text 5.5:1 (SS-AUD-01-15). Disabled text is exempt. Dark mode and high contrast: predicted (theme brushes everywhere except the strip's own track colours, which have a high-contrast branch).
- Fix: secondary text one step darker (the Fluent "TextFillColorSecondary" is meant for 14 px; use `Primary` for instructions and a 4.5:1 secondary for captions), strip colours darkened or outlined.

**SS-AUD-12-10 - Low - Tab strips: a lone tab, eight tabs that fill the column, small headers**
- Place: `MainWindow.xaml:65-69` (the settings `TabControl`), `:58` (left column `MinWidth="420"`), `:726`.
- Seen: before "Show all settings" the tab strip has one tab, "Start" (SS-AUD-01-17); after it, eight headers take 441 of the column's 566 px, so at the splitter's minimum width of 420 px they would not fit and WPF wraps them into a second row (predicted; I did not drag the splitter). The results tabs "Parts / Log" are tiny next to the table.
- Fix: a navigation list (section 7) instead of the eight tab headers; hide the strip while only one page exists.

**SS-AUD-12-11 - Low - Settings forms: unequal fields, long unlabelled blocks, greyed-out controls without a reason**
- Place: all tab pages, `App.xaml:41-61` (label 230 px wide, number box 96 px).
- Seen (`real-6`, `real-7`, `real-8`): drop-downs stretch to the right edge, number boxes stop at 96 px, text boxes stretch, one check box row of five and a column of six differ; the greyed "Paper / Staves / Note size / Bars per line" under "PDF sheets" have a hint above them ("Used when "PDF sheets" is ticked on the Output tab") but the box that controls them is on the other tab, and the same check box "PDF sheets" appears on Notation and on Output (`MainWindow.xaml:474, 528`), so it is one setting in two places. Hints are 12 px grey (3.1:1). Whether a setting applies to the chosen split method is shown by greying only (SS-AUD-03-12/-13).
- Fix: Fluent "settings card" rows (title and one-line description left, control right, equal widths), a live "Result" sentence on top of each page (SS-AUD-03 section 6), a reason line under each greyed control, one place for each setting.

**SS-AUD-12-12 - Low - The Help control is a button with a context menu and a text arrow**
- Place: `MainWindow.xaml:21-38`.
- Seen: "Help ▾" (a character, not an icon) opens a menu of seven items with F1 shown next to "User guide". It is consistent and works with the keyboard (F1 and the button); Windows 11 apps use a "?" icon button or a menu bar. In the Demo the "Buy the full version" button sits next to it, so the header has two buttons of different weight (SS-AUD-01-16).
- Fix: icon buttons for Help and All settings with tooltips; Buy as an outlined button, or inside the Demo InfoBar (SS-AUD-01-06).

**SS-AUD-12-13 - Low - Notices are three different looks**
- Place: `App.xaml:76-102` (`ErrorText`, `ProblemPanel`, `NoticePanel`), red text under fields (`ErrorText`), message boxes (`Dialogs.cs`).
- Seen: red text under a field, a pink panel, a yellow panel, and old message boxes all say "something needs attention" in four ways; none has an icon, a close button or an action. (Repeats SS-AUD-01-06, -22, SS-AUD-10-01/-17.)
- Fix: one InfoBar style (icon, bold sentence, optional button, Info/Warning/Error colours) and one dialog style (section 7).

**SS-AUD-12-14 - Low - Long song names are shortened to 60 characters without a note**
- Place: `FileNamer.cs:33` (`MaxSongNameLength = 60`), `FileNamer.cs:111-133`.
- Measured: a 177-character song name gave the folder and files `a very long song name a very long song name a very long song - 01 - Intro.gp` (60 characters of the name, then part number and section). No row note, no log line. Names in Greek, Japanese, German (ö, ß, "&"), Spanish (ñ, accents), emoji, double spaces, dots, apostrophes and "%" or "#" all worked in the table, the folders, the files and Play (`real-5-unusual-names-playing.png`).
- Fix: add the note "File name shortened to fit" to the row, or keep 100 characters when the path allows (a 334-character save path worked).

### Info

**SS-AUD-12-15 - Info - What works well in the window as a whole (measured)**
- The window starts in 1.9 s, follows the Windows light/dark setting and accent colour through the Fluent theme, has cards, soft chips and a clear 20-px title; a paste of a 334-character save path and a 302-character songs path worked end to end (the app handles paths over 260 characters); all eight unusual file names worked; Enter and Esc are wired in About, Save as preset and the text windows (read from the XAML); F1 is bound to the guide; the minimum window 1000x660 is enforced; the window title carries the version, which helps support. The 4-step Start tab text is clear. A run of 40 songs (6,400 parts) kept the window responsive and stopped on Cancel.

**SS-AUD-12-16 - Info - Owner rules seen from the buyer's side (no change proposed)**
- Start tab stays at 3 steps: the first window shows four headings ("4. Go" is a hint line); the redesign keeps 3 steps and turns the fourth into the action bar. Settings labels of 1 to 3 plain words: kept, and the term table above only unifies them. C/Am key naming: rows show "G/Em"; fine. No code signing, no license check: unchanged (SS-AUD-01-01 and -07 show their cost).

**SS-AUD-12-17 - Info - Not measured**
- 125 / 150 / 200 % scaling, 4K, two monitors, dark mode, high contrast, a screen reader's real speech, network and OneDrive folders (none available or no Windows setting may be changed): see sections 3 and 8.

## 3. Coverage table - the window as a whole

"ok" = tried in the running builds and nothing to report. "predicted" = from the code only.

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Window title (edition and version), icon, taskbar | `MainWindow.xaml.cs:21`, `MainWindow.xaml:44-47`, `app.ico` | Both | ok; Info -15 |
| Size 1280x860, minimum 1000x660, centred | `MainWindow.xaml:8-9` | Both (4 sizes) | -01, -08, -06 |
| Header: tile, "ScoreShaper", tagline | `MainWindow.xaml:43-52` | Both | -05; contrast -09 |
| Help button, menu of 7, F1 | `MainWindow.xaml:11-38` | Both | -12 |
| Buy button (Demo only) | `MainWindow.xaml:39-42` | Demo | -12 (SS-AUD-01-06, -16) |
| Left and right columns, splitter | `MainWindow.xaml:56-61, 628-629` | Both | -01 |
| Settings tabs: Start, Split, Duplicates, Tracks, Pitch, Notation, Output, Library (headers) | `MainWindow.xaml:69, 139, 234, 292, 397, 457, 518, 570` | Full (each tab shot) | -10, -11 |
| Each tab's fields and labels: names for screen readers | all tab pages | Full (UI Automation per tab) | -02 |
| "Show all settings" check box | `MainWindow.xaml:132-133` | Both | SS-AUD-01-17 |
| Run area and results card (buttons, progress, notices, tabs) | `MainWindow.xaml:632-833` | Both | SS-AUD-10 |
| Styles: Card, AppTitle, SectionTitle, FieldLabel, Field, NumberBox, Hint, Caption, ErrorText, ProblemPanel, NoticePanel, CountChip | `App.xaml:21-106` | read and seen in all shots | -05, -09, -11, -13 |
| Drop-down texts (`Choices.cs`) | `Choices.cs:12-110` | read | term table (-04) |
| Keyboard: tab order, access keys, shortcuts, Enter, Esc, F1, focus marks | `MainWindow.xaml`, `MainWindow.xaml.cs:46-57`, dialog windows | Full (UI Automation and checked key presses) | -03 |
| Screen-reader names and live regions | whole app | Full | -02 |
| Contrast (text and strip) | `App.xaml:63-73`, `PartPreview.cs` | Full (measured) | -09 |
| High contrast, dark mode | theme brushes, `PartPreview.cs:266` | not tried | predicted, Info -17 |
| Scaling 100 % | - | Both | ok (measured) |
| Scaling 125 / 150 / 200 %, 4K, two monitors | `MainWindow.xaml:8` | not tried | -06 predicted |
| Resizing and remembered size/position | `MainWindow.xaml:8-9` | Full | -01, -08 |
| Unusual names: Greek, German, Spanish, Japanese, emoji, long, dots, symbols | `FileNamer.cs:33` | Full | ok; -14 |
| Paths over 260 characters (302 in, 334 out) | Core file handling | Full | ok |
| Network and OneDrive folders | - | not available | not covered |
| Consistency of words, capitals, punctuation, units | all strings | read (`rg` over `MainWindow.xaml`, `*.cs`) | -04, term table |
| First-time path (clicks and decisions) | Start tab, Browse, Preview, Process, Play | Demo | -07 |
| Message boxes and text windows | `Dialogs.cs`, `TextWindow.xaml` | Full | SS-AUD-10-17 |
| About and Save as preset windows | `AboutWindow.xaml`, `PresetNameWindow.xaml` | SS-AUD-01, -02 | ok |

## 4. Table of terms (one word for one thing)

Source lines are `file:line` in `src/GuitarProWizard.App` (App) or `src/GuitarProWizard.Core` (Core). The right column is the proposed single word.

| Thing | Words used today and where | One word |
|---|---|---|
| Folder the new files go to | "save folder" (`SettingsValidator.cs:56` Core, `MainViewModel.cs:292, 327`, `DiskSpace.cs:19` Core), "output folder" (`MainWindow.xaml:652, 654`, `Dialogs.cs:74`, `OutputCleaner.cs:77` Core, `BatchProcessor.cs:330` Core, `MainViewModel.Help.cs:15`), "Where to save" (`MainWindow.xaml:119`), "where the new files go" (`MainViewModel.cs:279`), tab "Output" | **Save folder** everywhere; the tab "Files" |
| What the run writes | "new files" (`MainWindow.xaml:120, 775`), "results" (`MainWindow.xaml:651, 653`), "parts" (Parts tab), "Output files" (`MainWindow.xaml:315`), "output files" (`BatchProcessor.cs:329` Core) | **Parts** (cut pieces) and **files** (on disk) |
| Start of the plan (no writing) | button "Preview" (`MainWindow.xaml:643`), strip "Preview of the selected part" (`:744`), "Ready" status | **Preview** only for the plan; the strip is "Notes" |
| Run the job | "Process" (`:645`), "Processing" (`:560`, `MainViewModel.Run.cs:224` "Processing started."), "make" (`:646`) | **Process** |
| Finished fine | "Done" (chips, rows), "Success:" and "successful" (`BatchProcessor.cs:224, 282` Core, `MainViewModel.Run.cs:298`), "Finished" | **Done** |
| Stop | "Cancel" button (`:647`), "Stop" (Play, `MainViewModel.Play.cs:14`), "Stopped" status (`ResultRow.cs:81`), "Stopping after the current file..." (`:687`) vs tooltip "current song" (`:648`), "cancelled" (`BatchProcessor.cs:283` Core) | **Stop run** / **Stop** for sound; "song" not "file" |
| Piece of a song | "part" (Parts tab, Split tab), "Pattern" (Duplicates tab and "Patterns" column, `MainWindow.xaml:237, 778`), "riff" (preset "1-bar riffs"), "loop" ("Practice loops"), "section" | **Part** for a piece written to a file; **Pattern** only for repeated music; "loop" only in preset names |
| Repeated material | tab "Duplicates" (`:234`), group "Duplicates" in Library (`:574`, exact copies), "Remove duplicate Patterns" (preset), "Also across songs" (`:285`), column "Left-out repeats" (`:780`), "Same as" (`:782`) | **Repeats** for music inside a song; **Copies** for identical files; rename the tab "Repeats" |
| Keys | results tab "Keys" (`:796`), Library filter "Keys" (`:596`), column "Key" (`:771`), "Target key" (`:417`) | tab **Choose keys**; filter "Key" |
| Custom | preset "Custom" (list), "Custom" track rule (`Choices.cs:37`), "Custom tuning" (`:439`) | **My settings** for the preset; others stay |
| Whole song | Split method (`:144`), duplicate mode (`Choices.cs:21`), preset names | keep, but "Before cutting" for the duplicate mode |
| Song or file | "song" and "file" in neighbouring texts (`:648` vs `:687`; "Skipped: file" log lines; column "Song" with property `File`) | **song** for what the buyer has; **file** for what is on disk |
| Units | "Shortest part (bars)" (`:204`), "Bars per part" (`:163`), "Semitones" (`:410`), "Speeds (%)" (`:553`), "Lowest tempo" (BPM only in the tooltip, `:600`) | the unit in brackets in every label |
| Ellipsis | "Browse..." with the single character (`:75`), "Delete results..." (`:651`), "Estimating..." (`TimeEstimator.cs:10`), but "Reading the notes..." with three dots (`MainViewModel.Preview.cs:17`) | the single character everywhere |
| Spelling | "practise" (`PresetGuide.cs:25`, SS-AUD-02-18) next to "practice"; "catalog" (US) | US English |
| Capitals | Sentence case almost everywhere (good); title case in "Third-party notices", "License agreement" (menu) | sentence case |

## 5. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish (alignment, spacing, text sizes, icons, wording and capitals, and the empty, busy, success and error states); (c) next to current Windows 11 apps. The screens that other audits judged are summarised and linked.

| Screen or part | (a) next step without help | (b) visual polish | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Window frame and header | Yes | Clean; tagline 3.1:1; two buttons of different weight in the Demo | Title bar and tile fine; icon-less "Help ▾" | -12, -09 |
| Start tab, first state | Mostly (steps and hints); stops at "no folder yet" | Red errors on arrival, one lone tab, clipped button | Close, but errors and tab are not | SS-AUD-01-02, -17; -10 |
| Start tab, filled | Yes | Good type scale, 8-px rhythm; preset list of 43 | Settings-page style cards would match | SS-AUD-02-08..-12; -05 |
| Split tab | Partly: "N" and hidden rules | Tidy radios and equal boxes | A number box in the row, descriptions under items | SS-AUD-03-01, -10; -11 |
| Duplicates tab | No: needs the paragraph and tooltips to know what "Compare", "Remove" and "Copies to keep" do | Long form; 9 controls and two sentences of explanation | Fluent settings cards with descriptions | -11, -04 (not covered by a numbered audit before; read from `MainWindow.xaml:234-290`) |
| Tracks tab | No: tracks are typed as text ("All", `#2-4`, `"Lead"`); the change list needs "Add track change" | Empty lower half | A tag input or a list | -11 (read from `MainWindow.xaml:292-395`, `real-7`) |
| Pitch tab | Yes: "Transpose" / "Retune" with a result sentence | Tidy | Matches a settings page | -11 (read from `MainWindow.xaml:397-455`) |
| Notation tab | Partly: sheets settings are off while "PDF sheets" is off, the switch is on another tab | Greyed controls; 17 controls | Settings cards | -11 (`real-6`) |
| Output tab | Partly: file name pattern needs the braces list | Long form, 17 controls | Settings cards | -04, -11 |
| Library tab | No: "Exact copies", "Skip same music", "Catalog", filters with "Empty or 0 = any" | 6 boxes with no names for readers | Settings cards, a filter row | -02, -11 (`real-8`) |
| Run area and results | See SS-AUD-10 section 4 | Wrapping Play row, cut column, blank while running | Command bar, grouped list, media bar | SS-AUD-10-01..-18 |
| Help menu, Quick start, Support, About | Yes | Monospace text pages; About is good | Formatted page | SS-AUD-01-14, SS-AUD-10-17; -12 |
| Message boxes | Yes | Classic style, Yes/No, no Esc | Content dialog | SS-AUD-10-17; -03, -13 |
| Keyboard | No: order, no access keys | Focus mark visible | Below Windows 11 apps | -03, SS-AUD-01-11 |
| Screen reader | No names | n/a | Below Windows 11 apps | -02, SS-AUD-01-12 |
| Small screens / large screens / scaling | Predicted: cut off at 1000x660 | Empty space when maximised | Windows 11 apps adapt | -01, -06 |
| Empty, busy, success, error states (as a family) | Success yes; error and busy no | Four notice styles | One InfoBar style | -13, SS-AUD-10-01, -04 |

## 6. Cleanup and state

- Processes started (all stopped; checked): PIDs 19344, 5876, 13092, 9836, 15772 (ScoreShaper windows) and 3680 (a helper that held a song open). Explorer windows opened by "Open results" were closed. Other agents' ScoreShaper windows (PIDs 22436 and 23468) were not touched. The headless Edge of the mock-ups ran once per picture and exited by itself (checked: no `msedge` process of mine left).
- Settings: `%AppData%\ScoreShaper\settings.json` was copied before the first start, changed by my runs and put back from the copy (SHA-256 `6e2dc16a...c5d1`, equal to the copy after each session). The `settings-backup` subfolder was not touched. No Windows setting was changed.
- `git status -sb` in `SS-wt-audit4`: no changes (outputs are in git-ignored `bin` and `obj`); the ScoreShaper repo was not touched.
- My temp folder `C:\Users\GS\AppData\Local\Temp\claude\ss-aud5` (songs, results, copies of the builds, scripts) was deleted at the end.

## 7. Redesign proposal for the whole window (one proposal; needs the owner's yes before anything is built)

### 7.1 Goal and rules it follows

One window that looks like a current Windows 11 app and where a stranger gets from the first screen to a first sound in two clicks. It keeps every owner rule: the Start tab (now "the front page") has **3 steps**, labels stay 1 to 3 plain words, the key rule C/Am is untouched, no new package (the icons are the Segoe Fluent Icons font that ships with Windows 11; on Windows 10 the font falls back to Segoe MDL2 Assets, which has the same codes), nothing changes the output of the processing.

### 7.2 One visual system (all tabs and windows)

- **Grid and sizes**: 4-px steps only (4, 8, 12, 16, 24); 8-px corner radius for cards, 4 px for controls; control height 32 px (36 px for the main field), table rows 28 px.
- **Type ramp**: Caption 12 (only for help text, at 4.5:1), Body 14, Body Strong 14 semibold (labels, headings of cards), Subtitle 20 (window title, big counts); the 13 px and 15 px sizes go.
- **Colour**: one accent colour for the one main action of a screen (Process; "Done" in a settings page); everything else neutral; green/amber/red/blue only in InfoBars and status icons; secondary text darkened to 4.5:1.
- **Icons**: Segoe Fluent Icons next to the text of commands (Open folder, Play/Stop, Help, All settings, More, Delete) and in status cells (check, warning, error cross); buttons that have only an icon get a tooltip and an accessible name.
- **One notice component (InfoBar)**: icon, one bold sentence plus one short sentence, optional button; four colours (info, success, warning, error). Replaces the pink panel, the yellow panel, red text under fields (those stay for a typed wrong value) and most message boxes.
- **One dialog style (ContentDialog look)**: title, text, a verb button (red for deleting) and Cancel; Esc closes.
- **Accessibility built in**: every field named by its label, tab order = reading order, access keys, live region for the run and the notices.
- **Density and states**: every list or table has an empty, a busy and a failure state in the same style (icon, one headline, one sentence, one button).

### 7.3 Screen by screen

**A. Window frame and header** (mock-up `01-mock-first-window.png` shows it). Title bar as now. Header (56 px): tile and "ScoreShaper", the tagline in Caption; at the right a "Buy the full version" outlined button (Demo only), a "?" icon button (Help menu, F1) and a gear icon button ("All settings"). The gear replaces the "Show all settings" check box and the lone tab. Before: text "Help ▾", check box at the bottom of the Start tab; after: two icon buttons.

**B. Front page = the 3 steps** (`01-mock-first-window.png`, `05-mock-smallest-window.png`). Left column (440 px) holds three cards, each with a numbered circle that turns into a green check when done: "Your songs" (a drop zone "Choose a folder, or drop one here", a link "Try the sample songs", a one-line summary of the file types, then "12 songs found"), "What to do" (a searchable drop-down with the description and four quick-choice chips for the preset groups; "Save as preset" moves to the "..." menu of the action bar), "Where to save" (pre-filled `<songs folder> - ScoreShaper`, "Change..."). No red text and no tab strip on the first screen; **Preview and Process are enabled the moment a songs folder exists** (the save folder has a default); the buttons live in an action bar fixed at the bottom of the left column: Preview (outlined) and **Process (the only blue button)**, with "More" for Watch folder and Delete results. Before: tab strip, hints under every box, six buttons in a row; after: three cards, one action bar. At under 1100 px wide the cards collapse to one line each (`05-mock-smallest-window.png`), so 1000x660 fits without clipping.

**C. Results** (`02-mock-results-after-run.png`, `03-mock-running.png`, `04-mock-failed-run.png`). Right column: a notice (InfoBar) at the top when something needs attention (Demo limit with its Buy button, failures with "Show the 5", "This is the plan, nothing was written" after a Preview); under it a card with count chips and "Open folder"; the table grouped by song with expanders (song row: name, parts, key, level), part rows with a play icon, Part, Bars, Section, Status (icon plus word); failed songs first with a plain reason; the extra columns move to a details strip for the selected row (no "More columns"); while running, finished songs appear at once and the card says "Making files... song 15 of 40" with a normal progress bar and one "Stop after this song" button; **the "Now playing" bar** at the bottom of the card holds the Play/Stop icon, the part name, a wide strip and the time. The Log becomes a "Details" link at the bottom of the card (opens the log in a page with Copy and Open report folder) instead of a tab; the Keys tab appears only when needed, as an InfoBar button "Choose keys (3)". Before: Parts/Keys/Log tabs, 9 to 14 columns, Play row that wraps; after: one list, one bar.

**D. All settings** (`06-mock-all-settings.png`). The gear opens a page (back arrow, "Done" button): a left navigation list with the seven setting groups and "Songs and files" at the top, and on the right Fluent settings cards (name and one-line description left, control right, equal widths); every page starts with a live "Result:" sentence (what these settings will do to a song), controls that do not apply grey out with the reason underneath, and each setting lives in one place ("PDF sheets" only on Output). The pages keep their content and wording (with the terms of section 4); only the form changes. Before: eight tab headers over long forms; after: navigation list plus cards.

**E. Dialogs and text windows** (`07-mock-dialogs.png`). Questions: "Delete 20 results?" with "Delete 20 files" and Cancel; "ScoreShaper hit a problem" with fixed text, Copy details, Open log folder, Close (the raw system text only in the log); Quick start, What's new, Support and notices become formatted pages (headings, working links, proportional font) with Esc to close; Save as preset and About keep their look.

**F. Behaviour of the window**: size and position remembered; opening size clamped to the work area; minimum 900x600; per-monitor DPI v2 declared; light, dark and high contrast follow Windows (strip colours get an outline in high contrast).

### 7.4 What can be removed, merged, hidden or decided by the app

- Removed: the "Show all settings" check box and the lone tab; the red first-run text and the pink panel; the "More columns" check box and five columns; the Parts/Keys/Log tab strip; the splitter between the columns (a fixed 440-px column that collapses by width instead); the separate "4. Go" hint (its text becomes the action bar caption).
- Merged: Open results into the results card header; Play, strip, time and status into one bar; four notice styles into one.
- Hidden until needed: Watch folder and Delete results (behind "More"); the Keys tab; the Log; the extra columns (details strip); "Fine tuning" rules on the Split page.
- Decided by the app: the save folder (`<songs folder> - ScoreShaper`, never inside the songs folder), Preview optional (Process directly is safe because the songs are only read), the sample songs when there are none, the preset (stays "Split + match + remove duplicates"), file name shortening note.

### 7.5 Mock-ups (saved next to this report in `docs/audits/SS-AUD-12/`)

| File | Shows | Layout change it explains |
|---|---|---|
| `01-mock-first-window.png` | First window: header, 3 step cards, action bar, empty results with sample songs | B, A |
| `02-mock-results-after-run.png` | Results of a Demo run: InfoBar with Buy, chips, grouped table, play icon in the row, "Now playing" bar | C (SS-AUD-10-07, -02, -03, -18) |
| `03-mock-running.png` | While running: live rows, progress sentence, one Stop, settings dimmed, the note shown after Stop | C (SS-AUD-10-04) |
| `04-mock-failed-run.png` | A run with failures: red InfoBar with a count and "Show the 5", plain reasons, failed first | C (SS-AUD-10-01) |
| `05-mock-smallest-window.png` | The same page at 1000x660 | B, SS-AUD-12-01 |
| `06-mock-all-settings.png` | The Split page as a settings page with the "Result:" sentence | D (SS-AUD-12-10, -11, SS-AUD-03 section 6) |
| `07-mock-dialogs.png` | Delete question, problem dialog, formatted Quick start | E |

The pictures are drawn as HTML (`mock-source.html` in the same folder, open it with `#p1` to `#p7` on the address) and rendered to PNG with headless Edge; they are design sketches, not screenshots of a build, and the exact pixel values are for the builder to refine.

### 7.6 Order to build it (each step is shippable on its own; owner says yes or no to each)

1. **No layout change, do first (SS-AUD-REL batch)**: the term table of section 4; names for all fields and the live region (SS-AUD-12-02); access keys, shortcuts, tab order, Esc in questions (-03); contrast (-09); failure notice, Log scroll, column order and tooltip for the song name (SS-AUD-10-01, -02, -03, -05); remember and clamp the window (-08); manifest for per-monitor DPI (-06).
2. **Design tokens in `App.xaml`** (type ramp, 4-px spacing, icon font, InfoBar, dialog and card styles, compact table rows) and replace the three notice looks; no screen moves yet.
3. **Front page** (header icons, three step cards, defaults for the save folder, sample songs, action bar, empty state; hides the tab strip until the gear is pressed) - the biggest sales effect.
4. **Results card** (grouped table, details strip, live rows, "Now playing" bar, InfoBar notices, Details page for the log).
5. **All settings page** (navigation list, settings cards, live "Result" sentence, one place per setting).
6. **Dialogs and text pages** (one dialog style, formatted Quick start and Support).
7. **Check pass**: 100, 125, 150 and 200 % scaling, 1366x768, 4K, two monitors, light, dark and high contrast, a screen reader, keyboard only, the walk of section 2 (-07), re-measure contrast and clicks.

### 7.7 Questions for the owner (yes or no, one line each)

1. Build the front page with the three step cards, no tab strip on the first screen and the gear for all settings (B and D)? Yes lets the first screen be neutral; no keeps the tabs.
2. Allow the app to choose the save folder by default (`<songs folder> - ScoreShaper`) and enable Preview and Process as soon as a songs folder exists (B)? This is a behaviour decision, not only a look.
3. Move Play into a bottom "Now playing" bar with a play icon per row, and group the table by song (C)?
4. Move the Log out of the tab strip into a "Details" page (C)?

## 8. Not covered and why

- Display scaling 125 / 150 / 200 %, 4K, a second monitor, dark mode, the high-contrast theme: I may not change Windows settings while other agents' windows run, so they are predicted (-06, -09, Info -17) and step 7 of the build order re-checks them on a machine that can.
- A screen reader's real speech and the keyboard path through every tab: I measured names and focus with UI Automation only, and key presses only when my window was in front (another agent's window took the foreground once, so a longer tab-order walk was stopped; the order itself is SS-AUD-01-11).
- Network and OneDrive folders: none available.
- Real songs in several formats and real users (all "needs real users" notes); the two Duplicates, Tracks, Pitch, Notation, Output and Library tab verdicts in section 5 come from the XAML and one screenshot each, not from a run of every setting (those tabs belong to other numbered audits).
- Mouse dragging (no real mouse input was used); the mock-ups are sketches, not a build.

# SS-AUD-11 - Consumer audit: Help menu, user guide and tooltips

Written 2026-11-20. Audit only: no code, text, store page or setting file was changed in the app or the repo (the settings folder was copied first and restored at the end, see section 7). Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say so ("needs real users"). Findings already written in SS-AUD-01 are quoted by their ID and not repeated.

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 0 |
| Medium | 5 |
| Low | 10 |
| Info | 5 |
| **Total** | **20** |

The three that would lose a sale first (none of them is a blocker; this component is in better shape than the first-run screens of SS-AUD-01):
1. **SS-AUD-11-01 (Medium)** - Help -> Support is a dead end: two web addresses as plain text that cannot be clicked, wording for people who "bought" ScoreShaper (a Demo user did not), no e-mail and no "copy details" button in the window the buyer is in. A buyer who is stuck is one step from a refund.
2. **SS-AUD-11-02 (Medium)** - the only picture in the user guide shows version 1.2.0, is shrunk so far that its text cannot be read, and contains misspelled section names ("Chrous"); the ten tutorials have no pictures.
3. **SS-AUD-11-03 (Medium)** - an answer cannot be found in under a minute: the contents list leaves out the ten tutorials, there is no search, and the five questions at the end skip the three things a buyer asks first (why a song Failed, why Preview shows more songs than the Demo saves, why `.xml` files are ignored).

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | The 1.2.1 zips buyers get today, copied from `release\out` into my temp folder (SHA-256 checked against the `.sha256.txt` files: Demo `7AEE9EC6...7FD0`, Full `E84E0E5D...E2E6`, both match). Help texts, guide and Quick start are byte-identical in both zips (`cmp`). Source lines are from the worktree at main `1b7a9ee`; that source also has the new Play button and a `1.2.2 (unreleased)` entry in `release/CHANGELOG.txt` which the 1.2.1 zips do not have (the shipped guide has no Play text; checked). |
| Demo | Started from the extracted Demo zip and driven through Windows UI Automation (Invoke, Value, Selection, ExpandCollapse patterns; the window was activated only for the moments the Help menu needed it; one real mouse move per tooltip measurement). Every Help entry opened, screenshotted and its text read: Quick start, What's new, Support, License agreement, Third-party notices, About. A Preview of 12 generated songs for the Demo texts. |
| Full | Started from the extracted Full zip: first window, Support and About compared with the Demo (section 3.7). |
| User guide | `ScoreShaper-Guide.html` from the Demo zip, rendered in headless Microsoft Edge (screenshot `09-guide-top.png`) because F1 starts the owner's default browser and writes `%LocalAppData%\ScoreShaper\help`, which this audit must not touch. The guide text was read in full (`docs/manual/guide.md`) and every button, tab and setting name in it was checked against `MainWindow.xaml`. |
| Songs | 12 original alphaTex songs I generated (`Demo Song 01..12`, guitar + bass, 80 bars, 8 sections; plain, 3/4 + tempo change, empty bars, repeat signs, pickup bar). Nothing from `input/`. The repo has no song fixtures, so "real songs of several formats" were not available for this component (see SS-AUD-13 for the format tests). |
| Display | 1 screen, 1920x1200, 100 % scale (96 dpi), Windows 11 build 26300, light theme, no high contrast (flags 126 = off), English (US). I did **not** change any Windows setting. Window 1280x860 (default). |
| Tooltips | Every `ToolTip` in `MainWindow.xaml` (125) was extracted by a script and judged from its text; a sample was also shown on screen with the mouse (Help, Buy, Preview, Process) and one was timed (see -17). |
| Screenshots | `docs/audits/SS-AUD-11/` (11 small PNGs). |

## 2. Findings

### Medium

**SS-AUD-11-01 - Medium - Help -> Support cannot be used from the window: plain-text web addresses, "where you bought", nothing to click or copy**
- Place: `MainViewModel.Help.cs:9-16` (the text), `:34-35` (the window), `TextWindow.xaml:13-14` (a read-only `TextBox`), `HelpTexts.cs:20-21` (the two addresses), `AboutWindow.xaml.cs:16-20`.
- What the buyer sees (screenshot `06-support.png`): "Questions or problems? Write through the store page where you bought ScoreShaper:" then `Gumroad: https://s070s.gumroad.com/l/scoreshaper` and `itch.io: https://s070s.itch.io/scoreshaper` as text, a list of three things to attach, four lines of support details, and then about 60 % of the window empty. The two buttons are "Open problem logs" and "Close". The addresses are not links (a `TextBox` cannot open them); the buyer must select, copy and paste them into a browser. There is no e-mail address, no form, and no "Copy details" button here (that is in the About window, and the text says so).
- Why it costs a sale: the moment a buyer needs support is the moment they decide between asking and refunding. The Demo user "did not buy" anything, and nobody told them where to write; a first-time user may not guess that `itch.io` and `Gumroad` are two different pages for the same product.
- Fix: (1) replace the box with a small page: heading "Need help?", two buttons "Open the Gumroad page" and "Open the itch.io page" (the existing `OpenWithWindows`), the three "please include" lines as a list, and a button "Copy support details" under the details; (2) wording "Write to me through the page where you got ScoreShaper (Gumroad or itch.io)"; (3) say what to attach in one line: "the newest folder inside `_reports` of your save folder, file `log.txt`". Before: a text box with a lot of white space. After: heading, two link buttons, three bullets, one grey box with the details and a "Copy" button. Needs the owner's decision whether to add a support e-mail address.
- Needs real users: whether a Demo user writes to the store page at all.

**SS-AUD-11-02 - Medium - The user guide has one picture, it shows version 1.2.0, its text cannot be read, and it has a typo**
- Place: `docs/manual/guide.md:7` (the one image), `release/images/screenshot-1-results.png`, `release/make-manual.ps1` (the picture is embedded at 100 % width, max 860 px), `release/ScoreShaper-Guide.html`.
- Measured (screenshots `09-guide-top.png` and the picture itself): the picture's title bar reads "ScoreShaper 1.2.0" while the guide's first line says "Version 1.2.1" (the guide is for 1.2.1). The picture is 1936 px wide and is shown at 860 px (44 %), so its 12-px text is about 5 px high and cannot be read; it cannot be clicked to enlarge. In the table, song 1 has parts called "Chrous" (rows 4 and 6: `Song 01 - Rock Riffs - 04 - Chrous.gp`); the left side shows only the "Start" tab of the older layout and a path `T:\Guitar Tabs`. The ten tutorials (`guide.md:36-151`) have no picture at all; the guide never shows the Help menu, the Preview result, the Keys tab, the Watch folder or a printed sheet. The same file is store screenshot 1 (`release/STORE-LISTING.md:185`), so the typo is also on the store pages (SS-SALE-01).
- Why it costs a sale: a guide that shows an older version and a misspelled word makes the buyer ask whether the program is maintained; a picture that cannot be read does not help anyone find a button.
- Fix: re-take the screenshots from 1.2.2 with `release/make-images.ps1` (fix the "Chrous" spelling in the generated demo song, use generated demo songs only), crop to the part that matters (about 700x400 px at 1:1 instead of the whole window): Start tab with the three steps, results after Process, the Delete results question, the Help menu, the Watch folder button, one sheet; one picture per tutorial step that names a button; give each `alt` text; make each picture a link that opens it at full size. Add a version check to `make-manual.ps1` (read the version in the picture's name or fail when `Directory.Build.props` is newer).

**SS-AUD-11-03 - Medium - An answer cannot be found in under a minute**
- Place: `release/make-manual.ps1` (contents built from `<h2>` only), `docs/manual/guide.md:219-237` (the five questions), `release/ScoreShaper-Guide.html`.
- Measured: the contents box lists 9 chapters; the 10 tutorials are `<h3>` and are not listed (`First start`, `The three steps`, `Tutorials`, `The results`, `Settings reference`, `Presets`, `How your files stay safe and correct`, `Questions and problems`, `Support`). The page is one long scroll (about 250 source lines, 1 picture). There is no search box (the browser's Ctrl+F is the only way), no "back to contents" link, and the question list is 5 entries: Windows protected your PC; Some files failed; A PDF sheet is missing; The catalog opens in one column in Excel; Where are my settings; Teaching or paid work. A buyer's first questions are not there: "Why does it say Failed?" (the answer to "Some files failed" is one sentence and lists no message), "Why did Preview show 12 songs and Process save 10?" (Demo, SS-AUD-01-05), "Why are my `.xml` files ignored?" (SS-AUD-13-07), "Why does Retune or Move to C/Am refuse so many songs?" (the library check shows 723 of 1,162 songs refused for C/Am, 383 for Drop D: `MAINTAINING.md`), "What does 'Same music as Part 9' mean?".
- Why: the owner's goal is a buyer who needs no help; the guide is the help.
- Fix: add the ten tutorials as a second level in the contents (the script already has the ids: `practice-loops-each-riff-once`, ...); add a "Contents" link at every chapter heading; add the five missing questions with one plain answer each, in this form: question as a heading, answer in 2 sentences, link to the chapter; add a one-line "Which song files can I use?" table (format, extension, read by default yes/no). Keep it one page.

**SS-AUD-11-04 - Medium - Third-party notices leave out components that ship in the exe**
- Place: `release/THIRD-PARTY-NOTICES.txt:8, 391, 490, 517, 545` (the five entries it has), `src/GuitarProWizard.App/GuitarProWizard.App.csproj:18` (`CommunityToolkit.Mvvm`), `src/GuitarProWizard.App/packages.lock.json` (`AlphaSkia`), the .NET runtime inside the self-contained single file (150 MB `ScoreShaper.exe`).
- Measured: the file names alphaTab, the Bravura font, DryWetMIDI, SkiaSharp and Skia (BSD), but `rg -i "toolkit|alphaskia|\.NET|wpf"` finds nothing. The packages in `packages.lock.json` also contain `CommunityToolkit.Mvvm` 8.4.2 (direct; MIT) and `AlphaSkia` 3.4.135 (alphaTab's drawing library with its own native build; license to be looked up), and the single-file exe contains the .NET runtime and WPF (MIT). The MIT license asks that its copyright notice and permission text travel with every copy.
- Why: not a sales problem for the buyer, but a complaint from an author or a store review can pull a product page; the About window promises "see Help -> Third-party notices".
- Fix: add entries for `CommunityToolkit.Mvvm`, `AlphaSkia` and the .NET runtime/WPF (MIT text and the runtime's own notices file); generate the file from the `packages.lock.json` files with a check in `make-release.ps1` that every package name appears in it.

**SS-AUD-11-05 - Medium - Tooltips use the program's own words and many are too long to read at a glance**
- Place: the flagged rows of the tooltip table (section 3.6): `MainWindow.xaml:148, 169` (quarter beats), `:152, 219` (repeat block), `:182, 256, 257, 262, 274, 279, 285, 303, 332, 732` (Pattern, Pattern ID, Patterns), `:256, 269, 285, 431, 575` (longer than 200 characters, up to 267); the labels `Snap range (bars)` (`:213`) and `Similarity` (`:247`) are program terms too.
- Measured: of 125 tooltips, 5 are longer than 200 characters (longest 267) and 20 longer than 120; 14 use a program term as if the buyer knew it: "Pattern" / "Pattern ID" / "Patterns" (the only explanation is the tooltip of the minimum length, `:257`), "quarter beats" (a musician says "beats"), "repeat block"; the labels add "Snap range", "Match octave copies" and "Similarity". Examples (exact text): `:256` "The same music on different tracks gets the same Pattern ID, for example a bass line that doubles the guitar. Only the Pattern IDs change: removing duplicates always compares all tracks of a part together." (212 characters); `:431` (254 characters) "...Same frets: the strings move with a transposed song (down 2 = every string down 2), so every fret stays and every song fits." (the first sentence says every note keeps sounding the same, the last says the frets stay; a buyer reads two opposite promises). Tooltips stay on screen at least 10 seconds when the mouse rests (measured, -17), so length is not cut off, but a 250-character tooltip is read by almost nobody.
- Why: the owner's rule is "1-3 plain musician words"; the settings screens are where a buyer decides whether this tool is for a musician or an engineer.
- Fix (examples; wording is the owner's to approve): "Pattern" -> "repeated phrase" (one tooltip once: "A phrase of a few bars that comes back"); "quarter beats" -> "beats"; "repeat block" -> "repeated section"; "Snap range" -> "Move cuts to a section start" with the tooltip "A cut may move up to this many bars to start at a section"; "Similarity" -> "How alike (50-100 %)"; cut the 20 tooltips over 120 characters to one sentence of at most 120 characters and put the rest in the guide's settings reference (which exists: `guide.md:169-201`). Retune tooltip: "Changes the strings and frets, not the sound. With 'Same frets' the strings follow a transposed song, so the fret numbers stay the same."

### Low

**SS-AUD-11-06 - Low - About window has no web address, no seller line and no edition line**
- Place: `AboutWindow.xaml:18-28` (labels), `AboutWindow.xaml.cs:12-13`.
- Seen (`08-about.png`): tile with the note symbol, "ScoreShaper Demo" (name), "Version 1.2.1" (12-px grey), the one-sentence description, "Copyright (c) 2026 s070s. All rights reserved.", the Arobas Music notice, the built-with line, buttons "Copy support details" and "Close" (default and Escape). Nothing in it is clickable and there is no store address, no support address and the word "Demo" is only in the name.
- Fix: add two link buttons "Product page" (the store address) and "Support", and for the Demo a line "Free Demo: saves 10 songs per run. Buy the full version" with the same command as `BuyFullVersionCommand`; make the version text 13 px and the primary text colour.

**SS-AUD-11-07 - Low - Support details name Windows 11 as "Microsoft Windows NT 10.0.26300.0" and the Support window has no copy button**
- Place: `HelpTexts.cs:73-76` (`Environment.OSVersion.VersionString`), `MainViewModel.Help.cs:34-35`.
- Measured (`06-support.png`): lines are `ScoreShaper Demo 1.2.1`, `Windows: Microsoft Windows NT 10.0.26300.0 (64-bit)`, `Language: en-US`, `Problem logs: C:\Users\GS\AppData\Local\ScoreShaper\logs`. A support reader has to know that build 26300 is Windows 11; "NT 10.0" says Windows 10. The text can be selected in the window (it is a read-only text box) but there is no button.
- Fix: write "Windows 11 (build 26300)" (build number >= 22000 = 11) and add a "Copy" button in the Support window.

**SS-AUD-11-08 - Low - Two small error texts are wrong or missing**
- Place: `Dialogs.cs:74` and `MainViewModel.Help.cs:44-49`; `AboutWindow.xaml.cs:18`.
- (a) "Open problem logs" opens the logs folder with `Dialogs.OpenFolder`, whose error message is "Could not open the output folder: ..." - wrong folder named (not triggered; read from code). (b) `Clipboard.SetText` throws when another program holds the clipboard (a known WPF case); the click then ends in the generic "Something went wrong" box instead of "Could not copy; select the text in Support instead". (c) "Open problem logs" creates `%LocalAppData%\ScoreShaper\logs` when it does not exist (`MainViewModel.Help.cs:47`), so a first press opens an empty folder: say "No problems have been logged" instead.
- Fix: pass the folder name into the message, catch the clipboard error, check the folder content before opening.

**SS-AUD-11-09 - Low - The Help menu has no entry for the web page, the Buy page, "Open results folder" or a way to write a message**
- Place: `MainWindow.xaml:26-34`.
- Seen (`02-help-menu.png`): User guide (F1), Quick start, What's new | Support, License agreement, Third-party notices | About ScoreShaper; eight entries, text only, no icons, no accelerator letters. The Fluent menu look is right. A buyer cannot get from Help to the store page or to a "Send feedback" action; the Demo's Buy button is the only link, and it disappears in the Full build.
- Fix: add "Product page" and (Demo only) "Buy the full version" to the menu; add Segoe Fluent icons for the guide and support entries (optional); no change to the three owner-fixed things.

**SS-AUD-11-10 - Low - Some tooltips repeat each other or use another word for the same thing**
- Place: `MainWindow.xaml:80/81` (same text on the header and the panel of File types), `:599/604` (lowest and highest tempo have the same tooltip), `:610/616` (lowest and highest level), `:102` ("Ready-made jobs" while the buttons and the guide say "preset").
- Fix: write "Lowest tempo to process (BPM)" / "Highest ..." and "Lowest level ..."; use "preset" in the tooltip; keep one tooltip per file-type panel. Also the level tooltip prints the formula "notes per second / 2 + kinds of playing techniques / 2" which a musician cannot use: "1 = easy ... 10 = hard, from how fast and how varied the busiest track is" (the real rule takes the speed 90 % of the busy bars stay under: `SongLevel.cs:64-68`).

**SS-AUD-11-11 - Low - Greyed buttons show no tooltip, so they never say why they are off**
- Place: `MainWindow.xaml:641-654` (Preview, Process, Cancel, Watch folder, Open results, Delete results have `ToolTip` but not `ToolTipService.ShowOnDisabled`; only five places set it: `:153, 212, 443, 532, 735`).
- Seen: on the first window Preview and Process are grey (SS-AUD-01-02) and hovering them shows nothing; only the Play button (`:735`) explains why it is off. Windows 11 apps show the reason.
- Fix: set `ToolTipService.ShowOnDisabled="True"` on the six buttons and bind the tooltip to the first problem of the settings check (the text the pink panel already shows).

**SS-AUD-11-12 - Low - The Help windows and the Help button have no accessible names**
- Place: `TextWindow.xaml:13-14` (the `TextBox` has no `AutomationProperties.Name`), `MainWindow.xaml:21` (`Content="Help ▾"`), no `AutomationProperties` anywhere in the three files.
- Measured (UI Automation tree): the text box reads as `Edit ""`; the Help button's name is "Help ▾" (a screen reader reads the triangle). Same family as SS-AUD-01-12 (fields).
- Fix: `AutomationProperties.Name="{Binding Title, RelativeSource=...}"` on the text box (the window title), `AutomationProperties.Name="Help menu"` on the button, and set the glyph in a separate `TextBlock` with `AutomationProperties.AccessibilityView="Raw"`.

**SS-AUD-11-13 - Low - Small mismatches between the guide, the Quick start and the program**
- Place: `release/QUICK-START.txt:25` ("Whole song -> MIDI" with an ASCII arrow while the preset is named "Whole song → MIDI", `BuiltInPresets.cs:69`, so a search for the name finds nothing), `docs/manual/guide.md:67-68` ("1,162 songs" and a few lines later `:225` "1,163 real songs, one file could not be read" while `MAINTAINING.md` says the damaged file was removed from the baseline), `guide.md:68` and `QUICK-START.txt:65` (the command-line tool "Ctrl+C" and "available on request" although the zip has no command-line tool: SS-AUD-01-20), `guide.md:13-14` ("This appears only once": SS-AUD-01-01 shows the box can also be the older Security Warning).
- Fix: use the arrow the preset uses (the Windows font shows it); one number for the library; delete the command-line sentences or ship the tool; reword "appears only once" to "usually appears only the first time".

**SS-AUD-11-14 - Low - What's new and Quick start are text files: ragged wraps; the next release would say "(unreleased)"**
- Place: `release/CHANGELOG.txt:3` (`1.2.2 (unreleased)` in the worktree), `TextWindow.xaml:13-14` (`Cascadia Mono` 13 px, wrapped), screenshots `03-quick-start.png` and `04-whats-new.png`.
- Seen: lines hard-wrapped at about 100 characters are wrapped again in the 760-px window ("repeated", "with a", "any MIDI" alone on lines); headings are capitals with no space. (SS-AUD-01-14 has the same finding for Quick start; this adds What's new and the word.) If `make-release.ps1` is run without editing line 3 the buyer reads "1.2.2 (unreleased)" in a shipped program.
- Fix: as SS-AUD-01-14 (guide-style page); add a release check that fails when the changelog contains "(unreleased)".

**SS-AUD-11-15 - Low - Support asks for "the log.txt from the _reports folder of the run" without saying which**
- Place: `MainViewModel.Help.cs:15`, `QUICK-START.txt:37, 69`, `guide.md:242`.
- Measured: each run writes `_reports\<date_time>\log.txt` (checked in my runs, for example `_reports\2026-11-20_06-29-01\log.txt`); a save folder that has had ten runs has ten folders. The newest one is the right one, the text does not say so.
- Fix: "the newest folder inside `_reports` (its name is the date and time); file `log.txt`", and a button "Open the newest report folder" in the Support window.

### Info

**SS-AUD-11-16 - Info - The Help menu works as described**
- All eight items opened in the Demo and the Full build (screenshots `02` to `08`): Quick start, What's new, License agreement, Third-party notices and Support open a 760x620 window that is centred on the main window, can be resized (min 480x320), closes with Escape and with Close (`IsCancel`/`IsDefault`); About opens a fixed 484x351 window; the menu opens under the Help button, shows F1 next to "User guide" and the F1 binding exists (`MainWindow.xaml:11`). F1 itself and "Open problem logs" were not pressed (they start the owner's browser and Explorer and create `%LocalAppData%\ScoreShaper`): see section 6. The menu and the windows look like Windows 11 (rounded corners, Segoe UI, accent Close button, light/dark follows Windows).

**SS-AUD-11-17 - Info - Tooltips are true where they could be checked, and they behave well**
- Claims checked against the code: semitones "from -24 to 24" and not 0 (`SettingsValidator.cs:120-127`); MIDI timing "rounded to 32nd notes" (`RhythmGrid.cs:14, 25-30`); the level formula "notes per second / 2 + kinds of techniques / 2" (`SongLevel.cs:64-80`); ".xml off by default" (`WizardSettings.cs:77, 80`; screenshot `docs/audits/SS-AUD-13/06-file-types-open.png`); Capella ".capx", alphaTex ".atex and .alphatex" (`WizardSettings.cs:71-73`); exact copies to the Recycle Bin and only listed in Preview (tested, SS-AUD-13-15).
- Behaviour (Demo, measured with screenshots of the pixels under the button): the tooltip appears about one second after the mouse rests and stays at least 10 seconds (the screenshots at 2 s and 10 s are identical); long texts wrap inside the tooltip; a tooltip also appears on the Help, Buy, Preview and Process buttons (read back through UI Automation) - `10-tooltip-help.png`. The tooltips of the file-type boxes name the Guitar Pro version ("Guitar Pro 6" for `.gpx`), which is the only place a buyer learns it (see SS-AUD-13-12).

**SS-AUD-11-18 - Info - Every name in the guide matches the screen**
- Checked in `MainWindow.xaml` and `MainViewModel`: Start, Show all settings, Include subfolders, File types, Preview, Process, Cancel, Watch folder / Stop watching, Open results, Delete results..., Show only failed, More columns, Parts, Log, Keys, Move chosen songs, the column names (Part, Status, Notes, Key, Level, Bars, Section, New files, Same as), the Split, Duplicates, Tracks, Pitch, Notation, Output and Library tab names, the sheet settings (Fit at least 2 bars per line, Tidy rests, Hide empty voices, Multi-bar rests, Hide empty staves, Close small gaps), Folder per instrument first, Speed-up file, Skip same music, Write catalog, and the preset names used in the tutorials (`BuiltInPresets.cs`). The guide's "42 presets" is counted in SS-AUD-02. No label named in the guide is missing from the program.

**SS-AUD-11-19 - Info - Demo against Full in this component**
- Different: window title and About name ("ScoreShaper Demo 1.2.1" / "ScoreShaper 1.2.1"), the first line of the Support details (`ScoreShaper Demo 1.2.1` / `ScoreShaper 1.2.1`), the Buy button and its tooltip (`MainWindow.xaml:38-41`, Demo only). Identical: all text files, the guide, the menu, the About description. Neither the guide nor the Quick start says that the Demo exists (SS-AUD-01-07).

**SS-AUD-11-20 - Info - Owner rules seen from the buyer's side (no change proposed)**
- The Quick start and the guide say "three steps" while the Start tab shows four numbered headings (SS-AUD-01-26); the keys are written "C/Am", "G/Em" (tooltips `MainWindow.xaml:415, 594` and the guide); no code signing is why the guide and Quick start start with the Windows warning paragraph; no license check is why the EULA wording about a "license key" is stale (SS-AUD-01-19); the name is "ScoreShaper" everywhere in this component (title, About, texts).

## 3. Coverage table

"ok" = tried in the running builds (or, for text, read in full) and nothing to report. Source lines are from the worktree at main `1b7a9ee`.

### 3.1 Help button and menu

| Item (label / control) | Source | Tried in | Verdict |
|---|---|---|---|
| "Help ▾" button | `MainWindow.xaml:21-23`, `MainWindow.xaml.cs:30-41` | Both | -12 (name), -09 |
| Tooltip "User guide (F1), quick start, what's new, license, support and About." | `MainWindow.xaml:22` | Demo (shown) | ok |
| F1 key | `MainWindow.xaml:11-12` | not pressed (starts the browser) | not verified; code read |
| Menu "User guide" with "F1" | `MainWindow.xaml:26`, `MainViewModel.Help.cs:18-19`, `HelpTexts.cs:39-53` | menu shown; command not run | ok (code), -16 |
| Menu "Quick start" | `MainWindow.xaml:27`, `MainViewModel.Help.cs:21-22` | Both | -14 |
| Menu "What's new" | `MainWindow.xaml:28`, `MainViewModel.Help.cs:24-25` | Both | -14 |
| Menu "Support" | `MainWindow.xaml:30`, `MainViewModel.Help.cs:33-35` | Both | -01, -07, -15 |
| Menu "License agreement" | `MainWindow.xaml:31`, `MainViewModel.Help.cs:27-28` | Demo | -13 (EULA wording: SS-AUD-01-19) |
| Menu "Third-party notices" | `MainWindow.xaml:32`, `MainViewModel.Help.cs:30-31` | Demo | -04 |
| Menu "About ScoreShaper" | `MainWindow.xaml:34`, `MainViewModel.Help.cs:37-38` | Both | -06 |
| Two separators, popup placement, Fluent look | `MainWindow.xaml:29, 33`, `MainWindow.xaml.cs:37-40` | Demo (`02-help-menu.png`) | ok; -09 (content) |
| "Buy the full version" button (Demo only) and its command | `MainWindow.xaml:38-41`, `MainViewModel.Help.cs:40-42` | Demo (shown, not pressed: opens the browser) | tooltip: AUD-01-06 |

### 3.2 Text windows (Quick start, What's new, License agreement, Third-party notices, Support)

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Window frame: title, 760x620, min 480x320, centred, no taskbar button | `TextWindow.xaml:5-8`, `Dialogs.cs:34-38` | Demo | ok |
| Read-only text box, Cascadia Mono 13 px, wrapped | `TextWindow.xaml:13-14` | Demo (`03`, `04`, `05`, `07`, `06`) | -14, -12 |
| "Close" (accent, default, Escape) | `TextWindow.xaml:10` | Demo | ok |
| Extra button "Open problem logs" (Support only) | `TextWindow.xaml:9`, `MainViewModel.Help.cs:35, 44-49` | Demo (shown; not pressed: opens Explorer and creates the logs folder) | -08 |
| Quick start text (4,654 characters) | `release/QUICK-START.txt`, `HelpTexts.cs:13` | Demo | -13, -14; -15 |
| What's new text (5,621 characters) | `release/CHANGELOG.txt`, `HelpTexts.cs:14` | Demo | -14 |
| License text (2,845 characters) | `release/EULA.txt`, `HelpTexts.cs:15` | Demo | SS-AUD-01-19 |
| Third-party notices (39,201 characters) | `release/THIRD-PARTY-NOTICES.txt`, `HelpTexts.cs:16` | Demo | -04 |
| Support text (575 characters, from code) | `MainViewModel.Help.cs:9-16` | Both (`06-support.png`) | -01, -15 |
| Support details block | `HelpTexts.cs:70-77` | Both | -07 |
| Message "This text (...) is missing from the program." | `HelpTexts.cs:28` | not triggered | ok (code) |

### 3.3 About window

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Icon tile (accent, note symbol) | `AboutWindow.xaml:11-16` | Both (`08-about.png`) | ok |
| Name "ScoreShaper" / "ScoreShaper Demo" | `AboutWindow.xaml:18`, `.cs:12` | Both | ok; -06 |
| "Version 1.2.1" | `AboutWindow.xaml:19`, `.cs:13` | Both | -06 (small, grey) |
| Description sentence | `AboutWindow.xaml:22-23` | Both | ok |
| "Copyright (c) 2026 s070s. All rights reserved." | `AboutWindow.xaml:24` | Both | -06 |
| Arobas Music trademark notice | `AboutWindow.xaml:25-26` | Both | ok |
| "Built with alphaTab (MPL 2.0), DryWetMIDI, SkiaSharp and the Bravura music font; see Help -> Third-party notices." | `AboutWindow.xaml:27-28` | Both | -04 |
| "Copy support details" button and tooltip | `AboutWindow.xaml:30-31`, `.cs:16-20` | Demo (shown; not pressed to leave the clipboard alone) | -08 (code) |
| Confirmation "The support details are copied. Paste them into your message to the store page." | `AboutWindow.xaml.cs:19` | not triggered | -01 (store page wording) |
| "Close" (accent, default, Escape) | `AboutWindow.xaml:32` | Both | ok |

### 3.4 User guide (the page behind F1 and `ScoreShaper-Guide.html`)

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| How it opens: file written to `%LocalAppData%\ScoreShaper\help\ScoreShaper-Guide.html`, opened with the default program; error "Could not open the user guide: ..." | `HelpTexts.cs:39-53, 56-67` | code read; page rendered in headless Edge | ok (see section 6) |
| Page frame: title, version line "Version 1.2.1", contents box, light/dark (`prefers-color-scheme`), print style, 860 px column | `release/make-manual.ps1`, `release/ScoreShaper-Guide.html` | Edge (`09-guide-top.png`) | ok; -03 (contents) |
| Picture "The ScoreShaper window after a run" | `guide.md:7` | Edge | -02 |
| First start (3 steps, system needs) | `guide.md:9-16` | read, compared with `QUICK-START.txt` | -13; SS-AUD-01-01 |
| The three steps | `guide.md:18-32` | compared with the window | ok |
| Tutorial: Practice loops | `guide.md:36-41` | read; output names checked on my run (`Demo Song 01 (plain) - 01 - Intro.gp`) | ok; -02 |
| Tutorial: A library of 1-bar riffs | `guide.md:43-69` | read | -13 (numbers, command line) |
| Tutorial: Printable practice sheets | `guide.md:71-100` | read; labels checked | ok |
| Tutorial: Backing track without guitar | `guide.md:102-105` | read; preset name checked | ok |
| Tutorial: Move every song to one key | `guide.md:107-116` | read | ok |
| Tutorial: Retune | `guide.md:118-121` | read | ok (see -03: refusals) |
| Tutorial: MIDI to tab | `guide.md:123-127` | read; behaviour in SS-AUD-13 | ok |
| Tutorial: Library: duplicates and catalog | `guide.md:129-135` | read | ok |
| Tutorial: Practice speeds | `guide.md:137-140` | read | ok |
| Tutorial: Watch folder | `guide.md:142-151` | read ("Stop watching" exists: `MainViewModel.Watch.cs:17`) | ok |
| The results (Parts, Log, Keys, Delete results; Play only in the worktree guide) | `guide.md:153-167` | read | ok |
| Settings reference (7 tabs) | `guide.md:169-201` | read | ok |
| Presets (42, 8 groups) | `guide.md:203-207` | read | ok (count: SS-AUD-02) |
| How your files stay safe and correct | `guide.md:209-217` | read | ok |
| Questions and problems (5 questions) | `guide.md:219-237` | read | -03, -13 |
| Support | `guide.md:239-246` | read | -01, -15 |
| Trademark line | `guide.md:245-246` | read | ok |

### 3.5 Messages and outputs of this component

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| "Could not open the user guide: {error}" | `HelpTexts.cs:51` | not triggered | ok (code) |
| "Could not open {target}: {error}" | `HelpTexts.cs:65` | not triggered | ok (code) |
| "Could not open the output folder: {error}" (also used for the logs folder) | `Dialogs.cs:74` | not triggered | -08 |
| Message box title "ScoreShaper", info/error icons | `Dialogs.cs:46-55` | Demo (seen for About copy: code) | ok (SS-AUD-01-22 for the style) |
| Help file `ScoreShaper-Guide.html` in `%LocalAppData%` | `HelpTexts.cs:43-46` | not created (see section 6) | not verified |
| `.itch.toml` entries "Quick start guide" and "User guide" | `release/.itch.toml` | read | SS-AUD-01-08 |

### 3.6 Every tooltip of the main window (125) and the other tooltips

Generated from `MainWindow.xaml` by a script (line, tab, control label, exact text up to 130 characters, length). The verdict "ok" means: true where checked (-17), one idea, plain words. Flags: -05 terms or length, -10 repeats, -11 no tooltip when the control is grey, AUD-01-06 and AUD-01-18 as written there.

| Source | Tab | Control | Tooltip text | Verdict |
|---|---|---|---|---|
| `MainWindow.xaml:22` | Window | Help ▾ | User guide (F1), quick start, what's new, license, support and About. (69 chars) | ok |
| `MainWindow.xaml:40` | Window | Buy the full version | The demo saves a few songs per run; the full version processes every song at once. (82 chars) | AUD-01-06 (says "a few", limit is 10) |
| `MainWindow.xaml:73` | Start | Songs folder box (step 1) | The folder with your Guitar Pro, MIDI or MusicXML files. These files are only read, never changed. (98 chars) | ok |
| `MainWindow.xaml:79` | Start | Include subfolders | Also look for songs in the folders inside this folder. (54 chars) | ok |
| `MainWindow.xaml:80` | Start | File types (header) | Which kinds of song files to read. (34 chars) | SS-AUD-11-10 (same text twice) |
| `MainWindow.xaml:81` | Start | File types (panel) | Which kinds of song files to read. (34 chars) | SS-AUD-11-10 (same text twice) |
| `MainWindow.xaml:82` | Start | .gp | Guitar Pro 7 and 8 (18 chars) | ok |
| `MainWindow.xaml:83` | Start | .gpx | Guitar Pro 6 (12 chars) | ok |
| `MainWindow.xaml:84` | Start | .gp5 | Guitar Pro 5 (12 chars) | ok |
| `MainWindow.xaml:85` | Start | .gp4 | Guitar Pro 4 (12 chars) | ok |
| `MainWindow.xaml:86` | Start | .gp3 | Guitar Pro 3 (12 chars) | ok |
| `MainWindow.xaml:88` | Start | MIDI (.mid) | MIDI files (.mid and .midi). Strings and frets are chosen by the app, and timing is rounded to 32nd notes. (106 chars) | ok |
| `MainWindow.xaml:90` | Start | MusicXML | MusicXML files (.musicxml and the compressed .mxl), for example from MuseScore, Sibelius or Finale. (99 chars) | ok |
| `MainWindow.xaml:92` | Start | .xml | MusicXML saved as plain .xml. Off by default, because many other programs use .xml files too. (93 chars) | ok |
| `MainWindow.xaml:93` | Start | Capella | Capella files (.capx). (22 chars) | ok |
| `MainWindow.xaml:94` | Start | alphaTex | alphaTex text files (.atex and .alphatex). (42 chars) | ok |
| `MainWindow.xaml:102` | Start | Preset list (step 2) | Ready-made jobs. Choosing one keeps your folders. (49 chars) | SS-AUD-11-10 ("jobs" vs preset) |
| `MainWindow.xaml:116` | Start | Save as preset… | Keep the current settings under a name of your choice; it then appears under "My presets". (90 chars) | ok |
| `MainWindow.xaml:120` | Start | Save folder box (step 3) | Where the new files go. Must be different from the songs folder. (64 chars) | ok |
| `MainWindow.xaml:132` | Start | Show all settings | Show the tabs with every setting: how songs are cut, duplicates, tracks, key and tuning, notation, file names and the song libr... (131 chars) | ok |
| `MainWindow.xaml:144` | Split | Whole song | One part per song: plain conversion, track changes and duplicate removal. (73 chars) | ok |
| `MainWindow.xaml:146` | Split | Every N bars | Cut every few bars. (19 chars) | ok |
| `MainWindow.xaml:148` | Split | Every N beats | Cut every bar into pieces of a few quarter beats, for short practice loops. (75 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:150` | Split | By sections | One part per section (verse, chorus…). (38 chars) | ok |
| `MainWindow.xaml:152` | Split | By repeats | Each repeat block is a part; bars between repeat blocks form parts. Not available while "Write out repeats" is on. (114 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:155` | Split | Equal parts | Cut each song into a number of parts of about the same length. (62 chars) | ok |
| `MainWindow.xaml:157` | Split | By empty bars | Cut where a few empty bars follow each other. The empty bars themselves are left out. (85 chars) | ok |
| `MainWindow.xaml:161` | Split | Bars per part | How many bars go into each part. (32 chars) | ok |
| `MainWindow.xaml:169` | Split | Beats per part | How many quarter beats go into each part (at least 1). (54 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:180` | Split | Use section markers | Section markers written in Guitar Pro always start a new part and give it its name. (83 chars) | ok |
| `MainWindow.xaml:182` | Split | Detect sections | Where there are no markers, look for repeats, key or time changes, double bar lines and repeated Patterns. (106 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:186` | Split | Number of parts | How many parts each song is cut into. (37 chars) | ok |
| `MainWindow.xaml:194` | Split | Empty bars | How many empty bars in a row make a cut. (40 chars) | ok |
| `MainWindow.xaml:202` | Split | Shortest part (bars) | A shorter part joins the part before it (the first part joins the next one). (76 chars) | ok |
| `MainWindow.xaml:207` | Split | Longest part (bars) | A longer part is cut at the best place inside it. (49 chars) | ok |
| `MainWindow.xaml:213` | Split | Snap range (bars) | Move a cut to a nearby section or repeat start, up to this many bars away. 0 = off. Used by Every N bars and Equal parts. (121 chars) | ok |
| `MainWindow.xaml:219` | Split | Keep repeats whole | Never cut inside a repeat block, unless it is longer than the maximum. (70 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:221` | Split | Short last part | Allow a last part shorter than the others. When off, it joins the part before it. (81 chars) | ok |
| `MainWindow.xaml:223` | Split | Trim empty bars | Empty bars before the first note and after the last note are left out. Silent bars in the middle stay, so the timing is kept. (125 chars) | ok |
| `MainWindow.xaml:225` | Split | Leave out silent parts | A part in which the saved tracks play no note at all is not written (useful for short parts such as 1-bar riffs). (113 chars) | ok |
| `MainWindow.xaml:227` | Split | Write out repeats | Turn repeat signs and alternate endings into plain bars first. D.C., D.S. and Coda jumps are not written out. (109 chars) | ok |
| `MainWindow.xaml:238` | Duplicates | Compare | Notes and rhythm: pitch and timing only. Exact: also playing techniques and dynamics. (85 chars) | ok |
| `MainWindow.xaml:244` | Duplicates | Match transposed | The same music moved up or down by any number of semitones. (59 chars) | ok |
| `MainWindow.xaml:246` | Duplicates | Match octaves | The same music moved up or down by whole octaves only. (54 chars) | ok |
| `MainWindow.xaml:247` | Duplicates | Match octaves | How many of the notes must match. Below 100 % means "nearly the same". (70 chars) | ok |
| `MainWindow.xaml:256` | Duplicates | Match across tracks | The same music on different tracks gets the same Pattern ID, for example a bass line that doubles the guitar. Only the Pattern ... (205 chars) | SS-AUD-11-05 (long); SS-AUD-11-05 (term) |
| `MainWindow.xaml:257` | Duplicates | Match across tracks | The shortest repeated block of bars that counts as a Pattern. (61 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:262` | Duplicates | Longest Pattern (bars) | The longest repeated block of bars that counts as a Pattern. (60 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:269` | Duplicates | Remove | Which repeated music to take out. Whole song: before cutting. After split: inside each part, then whole parts that sound like a... (267 chars) | SS-AUD-11-05 (long) |
| `MainWindow.xaml:274` | Duplicates | Copies to keep | How many copies of each Pattern stay in. (40 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:279` | Duplicates | Which copies | Keep the first copies or the last copies of each Pattern. (57 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:285` | Duplicates | Also across songs | After the run, a part with exactly the same music as a part of another song (or another track of the same instrument) is left o... (236 chars) | SS-AUD-11-05 (long); SS-AUD-11-05 (term) |
| `MainWindow.xaml:298` | Tracks | Keep tracks | The tracks written to the new files. (36 chars) | ok |
| `MainWindow.xaml:303` | Tracks | Analyze tracks | The tracks used to find sections, empty bars, Patterns and duplicates. (70 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:308` | Tracks | Custom tracks | Used when "Custom" is chosen above. (35 chars) | ok |
| `MainWindow.xaml:313` | Tracks | Output files | Put all output tracks in one file, or make a file for each track or instrument family. (86 chars) | ok |
| `MainWindow.xaml:319` | Tracks | Track changes | Changes are done from top to bottom. (36 chars) | ok |
| `MainWindow.xaml:329` | Tracks | Track change: action list | What to do with the tracks. (27 chars) | ok |
| `MainWindow.xaml:332` | Tracks | Track change: when (before/after split) | Before split: cutting and Pattern finding see the changed tracks. After split: each finished part is changed. (109 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:333` | Tracks | Up | Do this change earlier. (23 chars) | ok |
| `MainWindow.xaml:336` | Tracks | Down | Do this change later. (21 chars) | ok |
| `MainWindow.xaml:339` | Tracks | Delete | Delete this change from the list. (33 chars) | ok |
| `MainWindow.xaml:344` | Tracks | Tracks | Which tracks this change applies to. (36 chars) | ok |
| `MainWindow.xaml:349` | Tracks | Copies | How many copies of each track to add. (37 chars) | ok |
| `MainWindow.xaml:354` | Tracks | Replace | Text in the track name to replace. (34 chars) | ok |
| `MainWindow.xaml:358` | Tracks | With | The new text. (13 chars) | ok |
| `MainWindow.xaml:364` | Tracks | Family order | Families in the order you want, for example: Vocals, Guitars, Keys, Bass, Drums. Other tracks keep their order. (111 chars) | ok |
| `MainWindow.xaml:369` | Tracks | New name | Name of the merged track. Empty = the first track's name. (57 chars) | ok |
| `MainWindow.xaml:374` | Tracks | Split point | Notes from this note up go to the high track, the rest to the low track. C4 = middle C; C#4 and Db4 also work. (110 chars) | ok |
| `MainWindow.xaml:378` | Tracks | Note ranges | Optional, for more than two tracks, for example: E1-B2, C3-B4, C5-. Used instead of the split point when filled in. (115 chars) | ok |
| `MainWindow.xaml:390` | Tracks | Add track change | Add a row: remove, keep only, duplicate, rename, reorder, merge or split tracks by pitch. (89 chars) | ok |
| `MainWindow.xaml:402` | Pitch | Transpose | Move every pitched note (drums stay). By semitones: the same amount for every song. To key: each song moves from its own key to... (143 chars) | ok |
| `MainWindow.xaml:408` | Pitch | Semitones | Semitones to move, from -24 to 24 (12 = one octave). Minus moves down. (70 chars) | ok |
| `MainWindow.xaml:415` | Pitch | Target key | The key every song moves to. A major key and its relative minor are one key (C/Am). (83 chars) | ok |
| `MainWindow.xaml:420` | Pitch | Direction | Nearest: the shorter way (at most 6 semitones); when a note does not fit that way, the other way. Up or Down: always that way. (126 chars) | ok |
| `MainWindow.xaml:431` | Pitch | New tuning | Give guitar and bass tracks a new tuning. Every note keeps sounding the same; only strings and frets change. Same frets: the st... (233 chars) | SS-AUD-11-05 (long) |
| `MainWindow.xaml:437` | Pitch | Custom tuning | Notes with octave numbers, lowest string first, for example D2 A2 D3 G3 B3 E4. Only tracks with this many strings are retuned. (126 chars) | ok |
| `MainWindow.xaml:444` | Pitch | Retune tracks | Which tracks get the new tuning, written like Keep tracks on the Tracks tab. Same frets does not use it: it moves the strings o... (145 chars) | ok |
| `MainWindow.xaml:463` | Notation | Lyrics | Keep the lyrics. (16 chars) | ok |
| `MainWindow.xaml:464` | Notation | Chords | Keep chord names and chord diagrams. (36 chars) | ok |
| `MainWindow.xaml:465` | Notation | Section markers | Keep section markers such as Verse or Chorus. (45 chars) | ok |
| `MainWindow.xaml:466` | Notation | Dynamics | Keep loudness marks such as p, mf and ff. (41 chars) | ok |
| `MainWindow.xaml:468` | Notation | Playing techniques | Keep bends, slides, hammer-ons, palm mute, harmonics and similar marks. (71 chars) | ok |
| `MainWindow.xaml:473` | Notation | PDF sheets | Make a printable PDF for every part. (36 chars) | ok |
| `MainWindow.xaml:475` | Notation | PDF sheets | Paper size of the sheets. (25 chars) | ok |
| `MainWindow.xaml:480` | Notation | Staves | What guitar and bass tracks show. Keyboards, vocals and drums always show notes. (80 chars) | ok |
| `MainWindow.xaml:485` | Notation | Note size | Normal fits more bars on a page; Large is easier to read from a music stand. (76 chars) | ok |
| `MainWindow.xaml:490` | Notation | Bars per line | 0 = as many bars as fit nicely; 1 to 8 = always this many bars on a line. (73 chars) | ok |
| `MainWindow.xaml:496` | Notation | Fit at least 2 bars per line | When bars per line is 0 and a line would hold only one bar, the sheet's music is drawn smaller (down to a size still easy to re... (161 chars) | ok |
| `MainWindow.xaml:498` | Notation | Tidy rests | Write rests as the fewest rests the beat allows (two 16th rests on a beat become one 8th rest; an empty bar gets one whole-bar ... (133 chars) | ok |
| `MainWindow.xaml:500` | Notation | Hide empty voices | Do not draw a second voice that has only rests in a bar. (56 chars) | ok |
| `MainWindow.xaml:502` | Notation | Multi-bar rests | Draw several empty bars in a row as one bar with the number of bars. (68 chars) | ok |
| `MainWindow.xaml:504` | Notation | Hide empty staves | A track with nothing to play on a line leaves that line (the first line always shows every track). (98 chars) | ok |
| `MainWindow.xaml:506` | Notation | Hide empty staves | A rest this short right after a note is added to the note, when that gives a normal note value (helps MIDI files whose notes en... (166 chars) | ok |
| `MainWindow.xaml:522` | Output | Save as | Guitar Pro files open in Guitar Pro 7 and 8. MIDI files play in any music program. (82 chars) | ok |
| `MainWindow.xaml:528` | Output | PDF sheets | Also a printable PDF with notes and tab for every part and practice speed (settings on the Notation tab). (105 chars) | ok |
| `MainWindow.xaml:530` | Output | Folder per song | Put the parts of each song in their own folder, keeping the input subfolders. (77 chars) | ok |
| `MainWindow.xaml:533` | Output | Folder per track | A folder for each track or instrument family. Only used with "File per track" or "File per family" (Tracks tab). (112 chars) | ok |
| `MainWindow.xaml:535` | Output | Folder per instrument first | The first folder is the instrument (Guitars, Bass, Drums …), so for example all guitar riffs of all songs are together. (119 chars) | ok |
| `MainWindow.xaml:536` | Output | Folder per instrument first | How the new files are named. Use the names in braces below. (59 chars) | ok |
| `MainWindow.xaml:543` | Output | If file exists | What to do when a file with the same name is already there. (59 chars) | ok |
| `MainWindow.xaml:551` | Output | Speeds (%) | Percent of the song's tempo, for example 70, 85, 100. Each speed gets its own files, named like "Song - 01 (70%)". 100 alone = ... (140 chars) | ok |
| `MainWindow.xaml:557` | Output | Speed-up file | Also one file per part that plays the part once at each speed, slowest first. Needs at least two speeds. (104 chars) | ok |
| `MainWindow.xaml:561` | Output | Multi-core | Work on several songs at once. Faster on computers with several processor cores. (80 chars) | ok |
| `MainWindow.xaml:563` | Output | Verify files | Re-open and count bars, tracks and notes of each new file. A file that fails the check is deleted and reported. (111 chars) | ok |
| `MainWindow.xaml:575` | Library | Exact copies | Files whose every byte is the same. Keep: process all. Skip: process only the first (by path). Recycle Bin: Process moves the o... (215 chars) | SS-AUD-11-05 (long) |
| `MainWindow.xaml:581` | Library | Skip same music | A song whose notes, rhythm and techniques equal an earlier song's (by path), even in another file type, writes nothing. The cat... (156 chars) | ok |
| `MainWindow.xaml:585` | Library | Write catalog | catalog.csv and catalog.html in the run's _reports folder: title, artist, key, tunings, tempo, length, techniques and level of ... (191 chars) | ok |
| `MainWindow.xaml:590` | Library | Tunings | For example: Standard, Drop D, Eb standard. A song matches when one of its guitar or bass tracks has one of these tunings. (122 chars) | ok |
| `MainWindow.xaml:594` | Library | Keys | For example: C/Am, G/Em. Songs whose key is unclear never match. (64 chars) | ok |
| `MainWindow.xaml:599` | Library | Lowest tempo | In BPM. The song's main tempo counts: the one it plays the longest. (67 chars) | SS-AUD-11-10 (same text twice) |
| `MainWindow.xaml:604` | Library | Highest tempo | In BPM. The song's main tempo counts: the one it plays the longest. (67 chars) | SS-AUD-11-10 (same text twice) |
| `MainWindow.xaml:610` | Library | Lowest level | 1 (easy) to 10 (hard). Level = notes per second ÷ 2 + kinds of playing techniques ÷ 2, counted from the busiest track. (118 chars) | SS-AUD-11-10 (same text twice) |
| `MainWindow.xaml:616` | Library | Highest level | 1 (easy) to 10 (hard). Level = notes per second ÷ 2 + kinds of playing techniques ÷ 2, counted from the busiest track. (118 chars) | SS-AUD-11-10 (same text twice) |
| `MainWindow.xaml:628` | Library | Splitter | Drag to give the settings or the results more room. (51 chars) | ok |
| `MainWindow.xaml:643` | Library | Preview | See what would happen. Nothing is written. (42 chars) | SS-AUD-11-11 (none when greyed) |
| `MainWindow.xaml:645` | Library | Process | Make the new files. (19 chars) | SS-AUD-11-11 (none when greyed) |
| `MainWindow.xaml:647` | Library | Cancel | Stop after the current song. Finished files stay. (49 chars) | SS-AUD-11-11 (none when greyed) |
| `MainWindow.xaml:649` | Library | Watch folder | Process new or changed songs as soon as they are complete in the songs folder (for example downloads). Settings are locked whil... (138 chars) | SS-AUD-11-11 (none when greyed) |
| `MainWindow.xaml:651` | Library | Delete results... | Delete the Guitar Pro and MIDI files and reports this app made in the output folder. Asks first; other files are kept. (118 chars) | AUD-01-18 (PDF not named); SS-AUD-11-11 (none when greyed) |
| `MainWindow.xaml:653` | Library | Open results | Open the output folder in Explorer. (35 chars) | SS-AUD-11-11 (none when greyed) |
| `MainWindow.xaml:730` | Parts | Show only failed | Hide the parts that worked, so problems are easy to find. (57 chars) | ok |
| `MainWindow.xaml:732` | Parts | More columns | Also show where each part was cut, its Patterns, left-out repeats and tracks. (77 chars) | SS-AUD-11-05 (term) |
| `MainWindow.xaml:735` | Parts | Play button | {Binding PlayToolTip} (21 chars) | ok |
| `MainWindow.xaml:787` | Keys | Move chosen songs | Process only the songs with a picked key, moving each from that key to the target key. (86 chars) | ok |

Other tooltips: `AboutWindow.xaml:30-31` "Copies the version and Windows details, to paste into a support message." (ok); `PresetNameWindow.xaml:13` "A name you will recognise later, for example "Bass lessons, 8 bars"." (ok; SS-AUD-01-28 suggests hint text instead); the Play tooltip is built in code (`MainViewModel.Play.cs:45-60`: "pick a part", the reason a part cannot play, or what Play does; ok); the Notes column shows the full note as a tooltip (`MainWindow.xaml:751`, ok but see SS-AUD-13-04); tab headers, the three results tab headers and table column headers have no tooltips (ok).

### 3.7 Demo against Full

| Difference | Source | Tried in | Verdict |
|---|---|---|---|
| Title bar and About name | `ProductInfo.cs:23`, `MainWindow.xaml.cs:21` | Both | ok |
| First line of the support details | `HelpTexts.cs:73` | Both (`06-support.png`, `13-Support.txt`) | ok |
| Buy button + tooltip | `MainWindow.xaml:38-41` | Demo | AUD-01-06 |
| All texts, guide, menu | zip contents | `cmp` of both zips | identical (-19) |

## 4. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish; (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish (alignment, spacing, sizes, wording, states) | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Help button and menu | Yes: the word "Help" is where a Windows user looks; the menu lists plain names | Good: 8 entries, grouped by separators, F1 shown; no icons; the triangle is in the button text | Matches a Windows 11 menu (rounded, Segoe UI); Windows 11 apps often add icons | -09, -12 |
| Quick start window | Partly: reads like a README; "START" comes after "NEEDS" and the three steps are inside paragraph 1 | Monospace 13 px with double wraps and orphan words; capital headings; no links | Looks like Notepad in a Windows 11 frame | -14 (and SS-AUD-01-14) |
| What's new window | Yes (newest first) | Same wrap problem; dates "2026-11" are partial | Windows 11 apps show a page with headings | -14 |
| License agreement / Third-party notices | Yes | 39 KB of text in one box: acceptable for notices; fine for a license | Same as other apps (a text window) | -04 |
| Support window | No: the buyer must copy two addresses by hand | Large empty area, plain text, details in the same box | Windows 11 apps show buttons and links | -01, -07, -15 |
| About window | Yes | Good: tile, name, version, copy button; version text small and grey | Close to the Windows 11 look; no link, no store | -06 |
| User guide (HTML) | Partly: the contents box helps, but 10 tutorials are not in it | Clean: Segoe UI 16 px, 860 px column, 1.6 line height, light and dark; one unreadable picture; big grey separators | Better than most help pages (offline, printable); no search | -02, -03 |
| Tooltips as a whole | Yes for names, no for settings terms | Consistent sentence style ending with a full stop; some are 330 characters | Windows 11 tooltips are one short line | -05, -10, -11 |
| Language and capitals | n/a | "License agreement" (US spelling) in the menu and "licence" nowhere; "Third-party notices" sentence case; "What's new" sentence case; all consistent | Matches | ok |
| Keyboard and screen reader | F1 works; Escape closes windows; Tab order inside windows is natural (one control) | Text boxes have no names | Below Windows 11 apps | -12 |

## 5. Proposed changes that alter the layout (for the SS-AUD-SUM yes or no)

1. **Support window** (-01, -07, -15): before = one read-only text box with two plain addresses and a lot of empty space; after = heading "Need help?", two link buttons (Gumroad, itch.io), three bullets of what to attach, a grey box with the details and a "Copy" button, and "Open problem logs" / "Open newest report folder" at the bottom.
2. **Guide pictures** (-02): before = one 1936-px picture shrunk to 44 %; after = six cropped pictures at 1:1 (Start tab, results, Delete results question, Help menu, Watch folder, one sheet) placed next to the steps that name them, each clickable to full size.
3. **Guide contents** (-03): before = nine chapter links; after = nine chapters with the ten tutorials indented under "Tutorials" and a "Contents" link at every heading; five more questions in "Questions and problems".
4. **Help windows** (-14, SS-AUD-01-14): before = monospace text boxes; after = the Quick start and What's new as guide-style pages in the same HTML (opened in the browser or in a WebView-free `FlowDocument`), Notices and License stay as text.

## 6. Not covered and why

- F1 / "User guide": starting the owner's default browser would steal focus from the other audit windows and writes `%LocalAppData%\ScoreShaper\help`, which the task lists as restricted. I rendered the same HTML in headless Edge instead.
- "Open problem logs", "Copy support details" and "Buy the full version": not pressed (Explorer, clipboard and browser). Their code was read (`MainViewModel.Help.cs:40-49`, `AboutWindow.xaml.cs:16-20`).
- The links' targets: the Gumroad and itch.io pages were not requested again (SS-AUD-01 checked them).
- Real songs of several formats: the repo has no fixtures and `input/` is not allowed; this component needs none.
- Display scaling of 125 % and 150 %, high contrast, dark theme and other languages: the task did not allow changing Windows settings.
- A real first-time reader: every verdict is an expert's; see "needs real users" above.
- Incidental defects found while running the app for this audit (a crash while the Log tab is open; wrong checksums inside the `.gp` files the app writes) are in SS-AUD-13 (-02 and -08) because they appeared first in the file tests.

## 7. Cleanup and state

- Processes started: Demo PID 3136 (closed), Full PID 15844 (closed), and the headless Edge screenshot runs (exited by themselves). Every window was closed with the window's own close request; no process left (checked with `tasklist`).
- Settings: `%AppData%\ScoreShaper` was copied to my temp folder before the first start (`settings.json` 2,852 bytes SHA-256 `c88149a3...`, `presets.json` 9,709 bytes `262aa50e...`). The apps wrote `settings.json` when they closed; it was put back from the copy at the end of SS-AUD-13 (byte-identical again; see its section 7, which also says that `presets.json` has been missing from the folder since about 06:36 through no action of mine).
- Songs, results, screenshots and tools stayed in my temp folder, which was deleted at the end of SS-AUD-13; the repo and the worktree were not changed (`git status` there is clean).

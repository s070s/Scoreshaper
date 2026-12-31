# SS-AUD-07 - Consumer audit: Notation tab and the printed PDF sheets

Written 2026-11-20. Audit only: no code, text, store page or setting file of the app or the repo was changed. Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user or a real song can confirm say so.

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 0 |
| Medium | 6 |
| Low | 7 |
| Info | 5 |
| **Total** | **18** |

The three that would lose a sale first:
1. **SS-AUD-07-01 (Medium)** - a sheet that cannot be made is only a warning: the part still counts as "Done", so a buyer who relies on the PDFs can find one missing without any red mark (read from `PartWriter.cs`, could not be triggered).
2. **SS-AUD-07-02 (Medium)** - on busy music (16th-note runs) the default sheet has one bar per line: 24 bars take 5 pages; the setting that fixes it ("Fit at least 2 bars per line") is off by default and sits on a hidden tab.
3. **SS-AUD-07-04 (Medium)** - the product only makes one loose PDF per part (12 songs of 80 bars = 377 PDFs next to 377 Guitar Pro files); a teacher who wants one sheet book per song cannot get it.

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Builds | The 1.2.1 zips buyers get today, copied from `release\out` (SHA-256 equal to the `.sha256.txt` files: Demo `7AEE9EC6...`, Full `E84E0E5D...`). UI work in the Demo (PIDs 16264, 18004, 23468, all stopped); the Full build (PID 22436) was started to compare the three tabs and to run 12 songs. Bulk sheet runs used the command-line tool built from the worktree at main `1b7a9ee` (`dotnet build -c Release`, 0 warnings, 0 errors); source line numbers are from the same commit. |
| Songs | Only original songs I generated as alphaTex (`tools\gen-sheets.mjs`, `gen-songs.mjs` in my temp folder): guitar with chord names and dynamics, bass, drums, piano, a 4-instrument band (48 bars, 6 sections), dense 16th-note runs (24 bars), 9 empty bars in the middle, very long title, title with `: / ? " < >` and accents, 12 demo songs of 80 bars. From these the app wrote `.gp` and `.mid` files, which I fed back as Guitar Pro and MIDI input. Nothing from `input/`. The repo has no song files (the tests build songs in code), so "real songs of several formats" were not available: see section 6. |
| Display | Same PC as the other audits: 1 screen, 1920x1200 at 100 % (the app window measured 1280x860 pixels in UI Automation, 1:1), Windows 11 build 26300, light theme, normal contrast, English (US). I changed no Windows setting. |
| PDFs | Read as pictures: `pdftoppm` to PNG (60-70 dpi) and `pdfinfo` for page size and page count. Nothing was printed. |
| UI | Windows UI Automation only (Invoke, Value, ExpandCollapse, SelectionItem, WindowPattern, PostMessage to a dialog's own handle); no mouse, no key presses into other windows. |
| Settings | `%AppData%\ScoreShaper` copied to my temp folder first. The settings file is shared by every agent's window and was rewritten by others while I worked (one of my windows opened with another audit's folders and a leftover "Drop D" retune), so every UI run set its own folders and preset first. See section 7. |

Screenshots and PDF pictures are in `docs/audits/SS-AUD-07/`.

## 2. Findings

### Medium

**SS-AUD-07-01 - Medium - A sheet that cannot be made is a warning, the part still says "Done" (read from code; could not be triggered)**
- Place: `src/GuitarProWizard.Core/Batch/PartWriter.cs:163-182` (`WriteSheet`: catches `InvalidDataException`, `InvalidOperationException`, `ArgumentException`, adds "PDF sheet not made: ..." to the part's warnings, returns false), `PartWriter.cs:84-88` (status Success when anything else was written).
- What the buyer sees: the table shows "Done", the counter "Done N"; the only sign is a line in the Notes column and `report.csv` ("warnings"). The `.gp` file is there, the `.pdf` is not. The "Verify files" tooltip says "A file that fails the check is deleted and reported", which is true for `.gp` and `.mid`, but a failed sheet does not turn the part red.
- Why it costs a sale: the preset "Printable practice sheets" exists to make the PDFs; one missing page found at the printer is a "the tool does not do what it says" moment. I made 40+ sheets of different layouts and none failed, so the rate is low; the trust cost is high.
- Fix: when the run was started with "PDF sheets" on and a sheet is missing, show the part as "Done - sheet missing" (amber chip "Sheets missing N") and add one line to the yellow note: "3 PDF sheets could not be made; the Guitar Pro files are fine. See the Notes column."

**SS-AUD-07-02 - Medium - Dense music gets one bar per line and 5 pages; the fix is off by default and two tabs away**
- Place: `MainWindow.xaml:490-496` ("Bars per line" 0, "Fit at least 2 bars per line"), `WizardSettings.cs:258-260` (`BarsPerLine = 0`, `FitTwoBarsPerLine` false).
- Measured (`05-dense-one-bar-per-line.png`, `07-dense-fit-2-bars.png`): 24 bars of 16th notes, whole song, A4: default = 5 lines per page, 1 bar per line, 5 pages; with "Fit at least 2 bars per line" = 2 pages, tab numbers still readable. In the 8-bar band sheet from the preset, 2 bars per line at 4 bars per page.
- Why: guitar teachers print riffs and solos; a page with one bar per line looks like the tool does not know how to lay out music, and 5 sheets of paper per 24 bars is a real cost.
- Fix: turn "Fit at least 2 bars per line" on by default (the code already keeps the music above a readable size), or switch it on automatically for a part whose bars are wider than half a line, and say so in the hint: "Dense bars are drawn a little smaller so two fit on a line."

**SS-AUD-07-03 - Medium - A long song title is cut off on both sides of the page**
- Place: `src/GuitarProWizard.Core/Sheets/SheetPdfWriter.cs:27` (`TitleSize = 16`), `:110-117` (`DrawFirstHeading`: one centred line, no wrapping or shrinking).
- Measured (`10-long-title-cut-off.png`): a 130-character title prints "...at goes on and on to see how the sheet heading and the file names cope with i" - both ends are lost outside the page edge. A normal title with `: / ? " < >` and accents ("Café: Ñandú / Test? "quoted" <x>") prints correctly.
- Why: real titles from tab sites and from live albums are long ("Song Name - Live at ... (Remastered 2011) [Guitar Pro tab by ...]"); a cut title on a teacher's handout looks broken.
- Fix: wrap the title to two lines and shrink it (16 pt down to 11 pt) before cutting; keep the part line below.

**SS-AUD-07-04 - Medium - The product makes one PDF per part and never one sheet book per song (needs real users)**
- Place: `BuiltInPresets.cs:46-51, 214-221` (presets), `PresetGuide.cs:39-42` (their descriptions), `SongProcessor.cs:596-620` (one `.pdf` per part path).
- Measured: the preset "Printable practice sheets per instrument" on 12 demo songs (80 bars, 8 sections) wrote 377 `.pdf` and 377 `.gp` files into 24 MB in 9 s (command line). "Printable practice sheets" (whole band on one sheet): 190 PDFs. Parts of 4 to 6 bars fill a quarter of an A4 page (`02-sheet-guitar-4-bar-part.png`).
- Why: a teacher hands out one song, a student wants one file to print; 16 to 31 one-page files per song is a sorting job. It is also what the store promises ("a PDF for every part"), so this is a question of expectation more than a defect.
- Fix: add one option "One PDF per song (all parts, one after the other)" next to "PDF sheets", default off, for the two printable presets on. Keep the per-part files.

**SS-AUD-07-05 - Medium - Drop-downs and number boxes on the tab have no accessible name; drop-down entries are read as code**
- Place: `MainWindow.xaml:477, 482, 487, 492, 508` (Paper, Staves, Note size, Bars per line, Close small gaps), `Choices.cs:47-71`.
- Measured with UI Automation: the five controls have Name "" and an empty help text (the tooltip is on the surrounding `DockPanel`, so a screen reader never gets it); the entries of a drop-down read as `Choice { Value = A4, Label = A4 }` (same on the Output and Library drop-downs and, with `PresetInfo { Name = ... }`, on the preset list). The check boxes are fine (named, with help text).
- Why: WCAG 4.1.2 (Name, Role, Value); a blind or low-vision musician, or any screen-reader test, finds an unnamed control.
- Fix: `AutomationProperties.LabeledBy` to the label `TextBlock` (or `AutomationProperties.Name`) and the tooltip on the control itself; a `ToString()` that returns the label on `Choice<T>` and `PresetInfo`. Same fix as SS-AUD-01-12.

**SS-AUD-07-06 - Medium - "Bars per line" 8 is offered, and at 8 tab numbers run into each other**
- Place: `MainWindow.xaml:490-494`, `WizardSettings.cs:275` (`MostBarsPerLine = 8`), `SettingsValidator.cs:34` (range 0-8).
- Measured (`06-dense-8-bars-per-line.png`): 24 bars of 16th notes at 8 per line fit on one page but the tab numbers overlap and the notes are crushed; with 2 or 4 per line the same song is clean. No message.
- Why: the number box accepts the choice with no hint that it can make the sheet unreadable; the buyer finds out on paper.
- Fix: keep 8 but show a hint under the box when the value is above 4 ("Many bars on a line make small notes. Check the Preview sheet or use 0.") or cap the music's smallest size and spill to the next line; add "Bars per line: 0 is best for most songs" to the tooltip.

### Low

**SS-AUD-07-07 - Low - The ten sheet controls are greyed with no reason, and "PDF sheets" is on two tabs**
- Place: `MainWindow.xaml:473-474` (`IsEnabled="{Binding Settings.UsesSheets}"`), `:471-472` (hint "Used when "PDF sheets" is ticked on the Output tab"), `:527` (the same check box on Output).
- Seen (`01-notation-tab.png`): with PDF sheets off, Paper, Staves, Note size, Bars per line and the five check boxes are grey and cannot be used; disabled controls show no tooltip. The hint sends the buyer to the Output tab although the same check box is right above the greyed block.
- Fix: put one line above the greyed block: "Tick PDF sheets to change these." (and drop the reference to the Output tab); the hint becomes "How printed sheets look."

**SS-AUD-07-08 - Low - Engraver words on the tab: "Staves", "Tidy rests", "Hide empty voices", "Close small gaps"**
- Place: `MainWindow.xaml:481, 497, 499, 507`, tooltips `:480, 498, 500, 506`.
- A guitarist knows "tab" and "notes", not "staves" or "voices". The tooltip of "Close small gaps" needs three sentences ("A rest this short right after a note is added to the note, when that gives a normal note value (helps MIDI files whose notes end early). The note's start never moves.").
- Fix (wording only, owner rule 1-3 plain words stays): "Show" for "Staves" (Notes and tab / Tab only / Notes only), "Simplify rests", "Hide extra voice", "Join tiny rests (MIDI files)"; shorten the tooltips to one sentence.

**SS-AUD-07-09 - Low - "Keep in files" also removes chord names, section names and dynamics from the printed sheet, and the tab does not say so**
- Place: `MainWindow.xaml:459-468` (the five "Keep" boxes), `:471-472`.
- Measured: the same guitar song with Chords, Section markers and Dynamics off: the PDF has no chord names, no section box, no "f" (`pdfpng\keepoff`, 3 pages instead of 4). Correct as a design (the sheet is made from the part), but the tab reads as if "Keep in files" is about files only.
- Fix: add "(also on the printed sheets)" to the hint line.

**SS-AUD-07-10 - Low - The drum staff shows a treble clef in sheets made from my generated songs (needs real drum files)**
- Place: `SheetRenderer.cs` (clef comes from the part), picture `03-sheet-drums.png`; the written `.gp` has `<Clef>G2</Clef>` for the drum track.
- Seen: the drum staff has a 5-line staff with a G clef, hi-hat crosses on the top line and the kick on the bottom space; a drummer expects a neutral (percussion) clef. My drums came from alphaTex, so the missing neutral clef may be a property of my songs; a real Guitar Pro drum track may differ. Only a real drum file can confirm.
- Fix (if it shows with a real file): force the neutral clef for percussion staves in the sheet.

**SS-AUD-07-11 - Low - The printed "Key" line is the app's guess and can differ from the file's key signature (needs real songs)**
- Place: `SongProcessor.cs:512-538` (`SheetHeadingFor`).
- Seen: my songs declare `\ks C`; the sheets print "Key F/Dm", "Key D/Bm", "Key G/Em" because the key is found from the notes (random riffs here, so the guess is poor by design). On real songs the guess is probably good, but a printed key that is wrong costs trust with a teacher.
- Fix: print the file's own key signature when it has one, and mark a guess ("Key G/Em (found from the notes)") or leave the key out when the fit is below about 90 %.

**SS-AUD-07-12 - Low - Short parts leave most of the page empty; the last settings are below the fold**
- Place: `PagePlanner.cs` (last page "stays packed at the top"), `MainWindow.xaml:456-514` (a scroll viewer, 10 controls plus two paragraphs).
- Seen: a 4-bar guitar part uses about a quarter of an A4 sheet (`02-sheet-guitar-4-bar-part.png`); at the default window height the Notation tab cuts "Hide empty staves" and hides "Close small gaps" under a thin scroll bar (`01-notation-tab.png`).
- Fix: none needed for the page (it is a proper engraver layout); for the tab, group the rarely used five ("Tidy rests" ... "Close small gaps") under an "Advanced" expander, the same pattern as "File types".

**SS-AUD-07-13 - Low - Wording of the hint lines**
- Place: `MainWindow.xaml:459, 461-462, 471-472`.
- "Always kept: instrument sounds, tuning, capo, tempo, time and key signatures, clefs, track settings, song info and triplet feel." is a 25-word grey paragraph before the first control; "every note keeps its place, and the files keep their rests" is reassuring but reads as internal. Fix: two short lines, e.g. "Notes, tuning and tempo are always kept." and "Sheets are tidied for reading; your files and every note stay as they are."

### Info

**SS-AUD-07-14 - Info - What works (checked on pictures)** - A4 pages are 595x842 pt and Letter 612x792 pt; Large notes give about 2 bars per line on a dense part and a readable page; multi-bar rests print as one bar with the number ("9", `08-multi-bar-rest.png`); the tuning box ("Guitar Standard Tuning", "Drop D" with the string list), chord names, dynamics, tempo mark, rehearsal box, bar numbers, repeat bars and "Page 1 of N" are all drawn correctly; guitar and bass get notes and tab, keys and drums notes only; a title with accents and `: / ? " < >` prints correctly; MIDI-only input gives the same quality of sheet. The heading is clear: title, "Part 1 of 12 · Intro · bars 1-4 · Guitars", "Key ...".

**SS-AUD-07-15 - Info - Demo against Full** - The Notation tab has the same 22 controls, names and tooltips in both builds (UI Automation lists compared); PDF sheets are not limited by the Demo (the limit counts songs: 9 songs gave "Done 9" with all PDFs; the Full build did 12 of 12).

**SS-AUD-07-16 - Info - The store sample against the app** - `release/images/sample-sheet.pdf` ("Sample Riff", band of guitar and bass, 8 bars, triplets, chords, one rehearsal "Chorus" box) is what the preset "Printable practice sheets" delivers; the app's own sheets from my songs look the same. The sample's heading says "Verse" for bars 1-8 although a "Chorus" box appears at bar 5: the same cause as SS-AUD-03-04 (the part is named after its first bar). The sample promises nothing the app does not do.

**SS-AUD-07-17 - Info - Time** - Process of 9 songs with the preset "Printable practice sheets per instrument" in the Demo: "Total time 3 s"; 12 songs of 80 bars: 9 s without the user interface; the same 12 songs with the default preset and no sheets: 2 s. Sheets make a run about four times longer; the run card shows "Elapsed ... · time left" while it runs (`MainViewModel.Run.cs:217, 235`), which was too fast to capture on these sizes.

**SS-AUD-07-18 - Info - Owner rules seen from the buyer's side** - Labels of 1 to 3 plain words ("Paper", "Staves", "Note size", "Bars per line") are kept; "Letter" and "A4" are the only paper sizes (a buyer needing A5 or Legal has none: not a finding, a data point).

## 3. Coverage table

"ok" = tried in the running builds and nothing to report. Source lines are from the worktree at main `1b7a9ee`.

### 3.1 Notation tab controls and texts

| Item (label / control) | Source | Tried in | Verdict |
|---|---|---|---|
| Tab "Notation" (visible only with "Show all settings") | `MainWindow.xaml:456` | Both | ok |
| Hint "Which extras are kept in the new files, and how printed sheets look." | `:459` | Both | -13 |
| Heading "Keep in files" and the "Always kept: ..." paragraph | `:460-462` | Both | -13 |
| Check box "Lyrics" + tooltip "Keep the lyrics." | `:463` | Both (display); effect not checked on a song with lyrics | ok (no lyric song available) |
| Check box "Chords" + tooltip | `:464` | Both; effect on the sheet checked | -09 |
| Check box "Section markers" + tooltip | `:465` | Both; effect on the sheet checked | -09 |
| Check box "Dynamics" + tooltip | `:466` | Both; effect on the sheet checked | -09 |
| Check box "Playing techniques" + tooltip | `:467-468` | Both (display only: my songs have no techniques) | ok |
| Heading "Printed sheets" and its hint | `:470-472` | Both | -07, -13 |
| Check box "PDF sheets" (Notation copy) + tooltip "Make a printable PDF for every part." | `:473` | Both | -07 |
| Disabled state of the sheet block | `:474` | Both | -07 |
| "Paper" A4 / Letter + tooltip | `:475-479` | Both; both sizes printed to PDF | ok; -05 (name) |
| "Staves" Notes and tab / Tab only / Notes only + tooltip | `:480-484` | Both; all three run | -05, -08 |
| "Note size" Normal / Large + tooltip | `:485-489` | Both; Large run | ok; -05 |
| "Bars per line" number (0-8) + tooltip + red message | `:490-494` | Both; 0, 1, 2, 8 run | -06, -05 |
| "Fit at least 2 bars per line" + tooltip | `:495-496` | Both; on and off run | -02 |
| "Tidy rests" + tooltip | `:497-498` | Both (on); off not run | -08 |
| "Hide empty voices" + tooltip | `:499-500` | Both (on) | -08 |
| "Multi-bar rests" + tooltip | `:501-502` | Both; on and off run (`rests-a`, `rests-b`) | ok |
| "Hide empty staves" + tooltip | `:503-504` | Both; on and off run | ok |
| "Close small gaps" Off / Up to 1/32 / Up to 1/16 + tooltip | `:505-510` | Both (display; MIDI input run with Off) | -08, -05 |
| Scroll bar of the tab | `:457` | Both | -12 |
| Keyboard focus / accessible names of the tab's controls | `:463-510` | Both (UI Automation) | -05 |

### 3.2 The sheets, the presets and the run

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Preset "Printable practice sheets per instrument" + description | `BuiltInPresets.cs:46-49, 214-221`, `PresetGuide.cs:39-40` | Both (UI Preview and Process, Demo) | -04 |
| Preset "Printable practice sheets" + description | `BuiltInPresets.cs:51`, `PresetGuide.cs:41-42` | Command line | -04 |
| Output tab "PDF sheets" with Guitar Pro / MIDI / MIDI+Guitar Pro / Catalog only | `MainWindow.xaml:527-528`, `ScoreWriters.cs:38-52` | Command line (all four formats) | ok (catalog only writes no sheet) |
| Sheet file names `<song> - NN - <section>.pdf` next to the `.gp` | `SongProcessor.cs:596-620` | Both | ok |
| Sheet heading: title, "Part 1 of 12 · Intro · bars 1-4 · Guitars", "Key ..." | `SongProcessor.cs:512-538`, `SheetPdfWriter.cs:110-123` | Command line | -03, -11 |
| Long and special-character titles | `SheetPdfWriter.cs:27, 110-117` | Command line | -03 |
| Page break and spreading of lines | `PagePlanner.cs:16-45` | Command line (1, 2, 3 and 5 pages) | -12 |
| Tuning box, chord names, tempo, dynamics, rehearsal boxes | `SheetRenderer.cs` | Command line | ok |
| Guitar, bass, drums, keys sheets; whole band on one sheet | `SheetRenderer.cs:159-161` | Command line | -10; ok |
| Letter against A4 and Large notes | `SheetWriter.cs:15-17, 38-41` | Command line | ok |
| Multi-bar rests | `SheetCleaner.cs`, `SheetRenderer.cs` | Command line | ok |
| One bar per line / 8 per line | `SheetRenderer.cs`, `SheetWriter.cs:119-170` | Command line | -02, -06 |
| Sheet from MIDI-only input | `SheetWriter.cs` | Command line (9 MIDI files) | ok |
| Failed sheet: "PDF sheet not made: ..." | `PartWriter.cs:163-182` | read from code only | -01 |
| Time to make sheets (Preview "Total time", Process) | `MainViewModel.Run.cs:217-275` | Demo | Info -17 |
| Store sample sheet against the app | `release/images/sample-sheet.pdf` | read, rendered | Info -16 |
| Demo against Full | `MainWindow.xaml:456-514` | Both | Info -15 |

## 4. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish; (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish (alignment, spacing, sizes, wording, states) | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Notation tab, "Keep in files" block | Yes: five plain check boxes, all ticked | Good: 32 px rows on a 4 px grid, aligned; the grey 25-word paragraph above is heavy | Matches: Fluent check boxes and section titles | -09, -13 |
| Notation tab, "Printed sheets" block | Partly: the buyer must find "PDF sheets" and tick it before anything is enabled; the hint sends to another tab | Greyed block of ten controls with no reason; last rows below the fold; engraver words | Below: Windows 11 settings pages group advanced options behind an expander and say why a section is off | -07, -08, -12 |
| Printed sheet, teacher's view | Yes once printed: heading, part line, key, page number | Clean engraving, right sizes; long titles cut; dense parts one bar per line; 4-bar parts quarter-filled | Good (looks like a published tab); not a "document" feature like a sheet book | -02, -03, -04, -06, -12 |
| Sheet settings, accessibility | No: unnamed drop-downs, code-like entries | n/a | Below: a Windows 11 app exposes names and help | -05 |
| "Printable practice sheets" presets on the Start tab | Yes: two names, one-line descriptions | The two names differ only by "per instrument" | Fine | -04 |
| Result of a run with sheets | Partly: nothing tells the buyer where the PDFs are or that one is missing | Chips correct, Notes column shows the file names | InfoBar with an "Open folder" action would match | -01 |

## 5. Proposed changes that alter the layout (for the SS-AUD-SUM yes or no)

1. **Printed-sheets block** (-07, -08, -12): before = ten controls always listed, greyed until "PDF sheets" is ticked; after = "PDF sheets" ticked first with the line "Tick PDF sheets to change these." when off; the five everyday controls (Paper, Show, Note size, Bars per line, Fit 2 bars) in view, the five rarely used inside an "Advanced" expander.
2. **One PDF per song** (-04): before = one file per part; after = an extra check box under "PDF sheets": "One PDF per song (all parts)".
3. **Run note** (-01): before = "Done 12"; after = "Done 12, sheets missing 1" amber chip and a yellow note line.

## 6. Not covered and why

- Real songs: the repo has no song files and `input/` is not allowed; only my generated songs and the files the app wrote from them were used. Messy real files (odd time signatures, tuplets, grace notes, lyrics, techniques, real drum maps, damaged tracks) may expose sheet failures I could not produce (-01, -10, -11 need real files).
- Chord diagrams (grids): my songs define chord names only; I did not define diagram grids, so their printing is not verified.
- 125 % and 150 % display scaling, high contrast and dark theme (display settings may not be changed); keyboard Tab order was read from the XAML and the UI Automation tree, not walked with key presses (key presses would have gone to the foreground window, which could have been another agent's).
- Printing to a paper printer and PDF viewers other than the renderer I used (poppler); sheets were judged as pictures.
- A failed sheet could not be forced (-01 from code).
- Excel and Guitar Pro are not installed here; Guitar Pro 7/8 re-reading of the written `.gp` is covered in SS-AUD-03.

## 7. Cleanup and state

- Processes started by me: Demo PIDs 16264 (closed by something other than me during the Delete test; no problem log of mine), 18004, 23468; Full PID 22436; command-line runs finished by themselves. All stopped by exact PID at the end of SS-AUD-09's work (see there).
- Settings: `%AppData%\ScoreShaper` copied to `ss-aud4\settings-backup` before the first run; the settings file is shared and was rewritten by other windows during my work, so the restore is described in SS-AUD-09 section 7.
- The repo and the app were not changed (`git status` in the worktree is clean apart from git-ignored build output). All songs, outputs and pictures were produced in my temp folder; the pictures kept for the report are in `docs/audits/SS-AUD-07/`.

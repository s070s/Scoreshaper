# SS-AUD-03 - Consumer audit: Split tab and split results

Written 2026-11-20. Audit only: no code, text, store page or setting file was changed in the app or the repo. Severity scale as in the task: Critical = no or wrong result, data loss or no way through the first run; High = likely refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed. This is an expert inspection, not a test with real users: findings that only a real first-time user can confirm say "needs real users".

## 0. Counts and the three findings that would lose a sale first

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 2 |
| Medium | 8 |
| Low | 4 |
| Info | 3 |
| **Total** | **17** |

The three that would lose a sale first:
1. **SS-AUD-03-01 (High)** - "Every N bars" with N below 4 (every 1, 2 or 3 bars) does not give N-bar parts: the hidden "Shortest part" setting (default 4) joins them, and "Every 2 bars" gives one 32-bar part. No message.
2. **SS-AUD-03-02 (High)** - "By sections", with its two default ticks, cuts a section that the song's own markers name into two parts with invented names: 16 parts for 8 marked sections ("Intro" bars 1-10 becomes "Intro 1-4" and "Section A 5-10"). With "Detect sections" off the same songs give exactly the 8 marked sections.
3. **SS-AUD-03-05 (Medium)** - "Whole song" on the Split tab still removes repeated bars when the default duplicate setting is on: an 80-bar song comes out with 64 bars, while the tab says "keeps songs in one piece".

## 1. How this was tested (so every finding can be reproduced)

| Item | Value |
|---|---|
| Build | Demo 1.2.1 (the zip buyers get today, with the Mark of the Web, extracted); the Full 1.2.1 build was started once and had the same Split tab controls, the same 46 preset entries and the same "By sections" result on the 5 songs (16 parts each). Source lines are from the worktree at main `1b7a9ee`. |
| Songs | Two sets of generated alphaTex songs (guitar + bass, original, nothing from `input/`). Set A (5 songs): `Demo Song 01 plain`, `04 meter` (3/4 bars with a tempo change from 130 to 140 and back to 100), `05 gaps` (4 empty bars 53-56), `06 repeats` (repeat signs on bars 31 and 34), `07 pickup` (bar 1 has one beat only): 80 bars, 8 marked sections of 10 bars (Intro, Verse, Pre-chorus, Chorus, Bridge, Interlude, Solo, Outro); each section has 8 different riff bars and its bars 9 and 10 repeat its bars 1 and 2. Set S (6 songs): `Special A` (40 bars, no markers), `B` (16 bars of whole and half notes), `C` (6 bars), `D` (1 bar), `E` (7/8, 6/8, 5/4 with a marker at each meter), `F` (a 1-beat pickup bar, then 3/4). The repo's `tests/` has no song files and `input/` is not allowed (owner rule), so real songs were not used: see section 8. |
| Display | 1920x1200, 100 % scale (96 dpi), Windows 11 build 26300, light theme, normal contrast, English (US); no Windows setting changed. Window 1280x860. |
| How | About 50 Split-tab runs through UI Automation: for each case the preset was chosen (checked by name), the method radio and fields were set, Process was pressed and the run's `report.csv` was read (original bars, section name, cut reason, notes of every part). Several early cases were disturbed by a lost key press (the wrong preset was active); those runs were repeated with a check that the right preset was selected, and only the repeated runs are used below. |
| Re-reading written parts | No Guitar Pro 7/8 is installed here and the CLI was not built (the heavy-job slots stayed busy). Instead the `score.gpif` inside about 290 written `.gp` parts of 6 runs was extracted and 26 of them were read in detail: bars, time signatures, tempo changes, section markers, track names, note counts (script `gpinfo.mjs` in my temp folder; the 26 are the 8-bar parts and the section parts of `Demo Song 04`). The app's own "Verify files" check, which re-opens every file, passed for every run. |

Screenshots are in `docs/audits/SS-AUD-03/`.

## 2. Findings

### High

**SS-AUD-03-01 - High - "Every N bars" with N below the "Shortest part" does not make N-bar parts**
- Place: `MainWindow.xaml:145-146` (radio "Every N bars"), `:161-165` ("Bars per part"), `:202-206` ("Shortest part (bars)", tooltip "A shorter part joins the part before it"), `WizardSettings.cs:113-114` (defaults 4 and 32), `SplitRules.cs` (`JoinShortParts`).
- What the buyer sees (measured, `01-every-3-bars-shortest-4.png`): "Every N bars" with 3 on a 40-bar song gives 3 parts: bars 1-32, 33-39, 40. With 2: 1-32, 33-38, 39-40. With 1: one part per bar only after "Shortest part" is also lowered to 1 (then 40 parts of 1 bar). The same happens for "Every N bars" on a 16-bar song: N=2 gives 1-14 and 15-16. There is no message, no red text, and the table says "Done".
- Why it costs a sale: 1-, 2- and 3-bar loops are what players ask for first when they practise a hard lick. The control accepts the number and silently does something else; the buyer cannot know that "Shortest part" is what undoes it, because it is under a different heading ("All methods") and its tooltip talks about joining, not about N.
- Fix: when "Bars per part" is smaller than "Shortest part", lower the shortest part automatically (the rule exists to remove accidental crumbs, not to override what was asked) or show a message under the field: "Parts of 2 bars are shorter than the 'Shortest part' of 4 bars and will be joined. Set 'Shortest part' to 2?" with a button. Both with the preset of AUD-02-01.

**SS-AUD-03-02 - High - "By sections" splits sections that the song's own markers define, and invents names**
- Place: `MainWindow.xaml:149-150, 178-183` (radio "By sections", ticks "Use section markers" and "Detect sections", both on by default), tooltips "Section markers written in Guitar Pro always start a new part and give it its name." and "Where there are no markers, look for repeats, key or time changes, double bar lines and repeated Patterns.", `SectionFinder.cs:199-234` (names "Section A", "Section A 2").
- What the buyer sees (measured, `02-by-sections-result.png`, `03-split-tab-by-sections.png`): the 5 songs have 8 markers (Intro at bar 1, Verse at 11, ... Outro at 71). Default By sections gives 16 parts per song: `1-4 Intro`, `5-10 Section A`, `11-14 Verse`, `15-20 Section B`, `21-24 Pre-chorus`, ... With "Detect sections" off the result is exactly 8 parts: `1-10 Intro`, `11-20 Verse`, `21-30 Pre-chorus` ... `71-80 Outro` (all five songs). With "Use section markers" off and detection on: 7 to 10 parts named "Section A" to "Section J" of 4 to 32 bars (plausible, but they ignore the markers). With both off: only the 32-bar limit cuts (`1-32`, `33-40`).
- Why it costs a sale: a guitarist who marked "Chorus" in Guitar Pro expects one chorus file. The tooltip says detection works "where there are no markers" and the default does the opposite: detection also cuts inside a marked section. The cause is probably my songs' structure (each marked section holds a 2-bar repeated Pattern); real songs may behave differently, which I could not test (section 8), but the tooltip and the result disagree.
- Fix: detection must not cut inside a section that has a marker (apply it only to bars before the first marker or between songs without markers), or the two ticks become one choice "Sections from: Markers in the file / Music analysis / Both (markers first)". Show the reason of every cut in the table by default for this method.

### Medium

**SS-AUD-03-03 - Medium - "Equal parts" makes unequal parts under the default snap range**
- Place: `MainWindow.xaml:154-155, 185-191, 207-217`, `WizardSettings.cs:116` (`SnapWithinBars = 2`).
- Measured: 40-bar song, 4 parts: 10, 10, 8, 12 bars (bars 1-10, 11-20, 21-28, 29-40); 3 parts: 13, 15, 12; with "Snap range" 0: 10, 10, 10, 10. A 6-bar song with 4 parts gives bars 1-5 and 6 (a 1-bar part, because "Short last part" is on). Together with AUD-02-01 the name "Equal" is not true unless snapping is off.
- Fix: "Equal parts" and "Every N bars" ignore the snap range unless a tick "Move cuts to the nearest section start" is on (off by default); explain it in the radio's tooltip.

**SS-AUD-03-04 - Medium - Part names: "Section A" file names for parts that hold other, named sections**
- Place: `Splitter.cs:114` (`SectionNameOf(part.Bars[0])`: the name of the part's first bar), `WizardSettings.cs:244` (file name `{song} - {part:00} - {section}`), `SectionFinder.cs:199-234`.
- Measured (re-read `.gp`, 8-bar parts of `Demo Song 04`): file `02 - Section A.gp` has bars 9-16; inside the file the markers are "Intro" (bar 1 = song bar 9) and "Verse" (bar 3 = song bar 11); `03 - Section B.gp` holds "Verse" then "Pre-chorus"; `04 - Section C.gp` holds "Pre-chorus" then "Chorus". The default preset's 16-bar parts are named `01 - Intro`, `02 - Pre-chorus`, `03 - Bridge`, `04 - Solo` although each part spans two marked sections. The name comes from the first bar only and, where that bar's section has no marker, is an invented "Section A" even though the file's own marker says "Intro".
- Why: the buyer opens `02 - Section A.gp` and sees "Intro" then "Verse" in the score; file names and markers disagree, and "A" does not mean the song's section A.
- Fix: take the name from the marker active at the part's first bar (never invent a name while a marker is active); name a part that crosses sections "Intro + Verse" or "Verse (from bar 11)"; use "Part 02" when no marker exists.

**SS-AUD-03-05 - Medium - "Whole song" on the Split tab removes repeated bars when the default duplicate setting is on**
- Place: `MainWindow.xaml:141, 143-144` (hint "Whole song keeps songs in one piece." / tooltip "One part per song: plain conversion, track changes and duplicate removal."), `MainWindow.xaml:269-273` (Duplicates > Remove: default "Both"), `SettingsStore`/`BuiltInPresets.cs:6` (default preset).
- Measured: from the default preset "Split + match + remove duplicates", choosing "Whole song" gives 1 part per song with bars `1-8, 11-18, 21-28, 31-38, 41-48, 51-58, 61-68, 71-78` (64 of 80 bars; "bars 9-10 left out: repeat of P1" in the "Left-out repeats" column, hidden by default). With the preset "Every 4 bars" (duplicates off) and "Whole song" the whole 1-80 is kept.
- Why: a buyer who wants to convert a song untouched and picks "Whole song" gets a shortened song, while the hint says the opposite. The tooltip mentions duplicate removal, but only in the middle of a sentence that starts with "plain conversion".
- Fix: while "Whole song" is chosen show a line under the radio list: "Repeated bars are left out (Duplicates tab: Remove = Both). Switch it off to keep every bar." with a one-click "Keep every bar"; or let "Whole song" switch duplicate removal off (the preset "Whole song -> Guitar Pro" already does).

**SS-AUD-03-06 - Medium - A pickup bar counts as a whole bar (measured with an incomplete first bar; needs real songs)**
- Place: `EveryNBarsSplit.cs`, `MainWindow.xaml:161-165`.
- Measured: `Demo Song 07` has a one-beat first bar. "Every 8 bars" gives parts `1-8`, `9-16` ... so the first part holds the pickup plus 7 full bars and every later part starts one bar before the musical phrase (the phrase starts at bar 2). For `Special F` (a 1/4 pickup bar, then 3/4 bars) "Every N beats" makes a part for the pickup beat alone, then parts that line up with the 3/4 bars (right).
- Why: pickup bars are common in real songs; loops that begin one bar early are not loops a player wants.
- Fix: a bar that is shorter than the time signature and is the first bar is joined to the next bar for counting ("Count a pickup bar with the next bar", on by default), shown as "1-9 (pickup + 8)" in the table.

**SS-AUD-03-07 - Medium - "Every N beats": leftovers, uncut held notes and "the rules below are not used"**
- Place: `MainWindow.xaml:147-148, 168-176`, `BeatChunker.cs:90` (warning text), `Splitter.cs:36-41`.
- Measured: 3 beats in 4/4 alternates parts of 3 beats and 1 beat (`1 (beats 1-3)`, `1 (beat 4)`); 2 beats in 3/4 gives `(beats 1-2)` and `(beat 3)`. On the held-note song, a part that would cut a whole note is left out: "48 cuts were left out so held notes stay whole; those parts are longer." (1 beat), "16 cuts were left out ..." (2, 3 beats): so "Every beat" gives full bars there; the message exists only in the Notes column of the table. The hint under the field says "the rules below are not used" while "Shortest part", "Longest part", "Keep repeats whole", "Short last part", "Trim empty bars" stay editable and look active (only "Snap range" is greyed): `04-split-tab-every-n-beats.png`.
- Why: part sizes the buyer did not ask for, and edits that do nothing.
- Fix: grey out the rules that are not used (like "Snap range" is) and say why in one line; offer "N beats, the last part of a bar joins the part before it" as the default (3 + 1 becomes one 4-beat part); show the held-note warning in the yellow note above the table.

**SS-AUD-03-08 - Medium - When a method finds nothing to cut at, it says nothing**
- Place: `MainWindow.xaml:149-157` (By sections, By repeats, By empty bars), `SplitRules.cs` (`CutLongParts`), AUD-02-03 has the same observation for the presets.
- Measured: "By sections" with both ticks off: `1-32`, `33-40` ("Section A" twice); "By repeats" on a song without repeat signs: 3 parts of 30, 30, 20 with cut reasons "Section marker"/"Bar count" (only under "More columns"); "By empty bars" with 5 empty bars wanted and only 4 present: no cut at the gap; "Equal parts" with more parts than the song has room for (4 parts of a 6-bar song): parts `1-5` and `6`, or a 1-bar song: one part. All "Done", empty Notes.
- Fix: one note per song: "No repeat signs found: cut by the 32-bar limit." / "This song is too short for 4 parts of at least 4 bars: 2 parts made."; show the "Cut at" column by default for these methods.

**SS-AUD-03-09 - Medium - A number that cannot be read is silently ignored**
- Place: `MainWindow.xaml:163, 171, 188, 196, 204, 209, 215` (`TextBox` bound to numbers with `UpdateSourceTrigger=PropertyChanged`), `SettingsValidator.cs:190-198` (range messages).
- Measured (`06-invalid-number.png`): in "Bars per part" the text `abc`, `4.5`, an empty box or an Arabic-Indic digit gives no message at all; the field gets a thin red outline, Preview and Process stay enabled and the run uses the last valid value (4), not what the box shows. `-3` and `1000` give the clear message "Bars per part must be between 1 and 999." and lock Preview and Process (good). Spaces around a number (` 8 `) are accepted.
- Why: the buyer reads "4.5" in the box and gets 4-bar parts.
- Fix: show the message "Please type a whole number from 1 to 999." for text that is not a number, and lock Preview/Process until it is fixed, exactly like the range errors; use a number box with up/down arrows (Fluent NumberBox) so text cannot be typed.

**SS-AUD-03-10 - Medium - "Every N bars", "Beats per part": the number is not in the radio row and "N" is a maths term**
- Place: `MainWindow.xaml:143-157` (seven radios, no number), `:160-199` (the number box appears under the whole radio list: "Bars per part", "Beats per part", "Number of parts", "Empty bars"), the labels "Every N bars", "Every N beats".
- Seen (`03-split-tab-by-sections.png`, `07-split-tab-equal-parts.png`): to say "every 8 bars" the buyer clicks the radio, then must find a box 160 px lower, between the radios and "All methods", which is not in the same row and has a different name ("Bars per part"). The extra choices of "By sections" are two ticks in the same place, "Equal parts" a number again.
- Fix: put the number inside the radio's own row: `(o) Every [ 8 ] bars`, `(o) Every [ 2 ] beats`, `(o) Into [ 4 ] equal parts`, `(o) At [ 2 ] or more empty bars`; the method's ticks sit directly under their radio and are indented. Before: 7 radios, then one field area; after: each radio carries its own number.

### Low

**SS-AUD-03-11 - Low - Part numbers have gaps when repeats are dropped.** `report.csv` of "Practice loops: 4 bars, each once": part 10 of `Demo Song 04` is "Skipped: Same music as Part 9" and no file is written, so the files run 09, 11 ... A player may think a file is missing. Fix: number only the files that are written, and keep the original bars in the name or the table ("bars 46-50").

**SS-AUD-03-12 - Low - "By repeats" is greyed out while it is selected.** `MainWindow.xaml:151-153`, `05-by-repeats-conflict.png`: ticking "Write out repeats" with "By repeats" chosen greys that radio (the choice is no longer visibly selected) and shows the red line "\"By repeats\" cannot be used while \"Write out repeats\" is on." The message is clear but the radio list now shows no choice. Fix: when the conflicting tick is changed, switch the method to the nearest valid one ("Every N bars") with a note.

**SS-AUD-03-13 - Low - Setting words from the code.** "Snap range (bars)", "Short last part", "Trim empty bars", "Keep repeats whole", "Leave out silent parts" (`MainWindow.xaml:202-227`): the tooltips explain each, but "Snap" and "Short last part" are not words a musician uses. Suggested: "Move cuts to section starts within [2] bars", "Allow a shorter last part", "Leave out silent bars at the start and end", "Never cut inside a repeat". Owner rule "1-3 plain musician words" is kept for the rest.

**SS-AUD-03-14 - Low - Split-tab fields have no accessible names; hint text is light.** The number boxes show as `Edit ""` in UI Automation (their labels are separate text blocks), `MainWindow.xaml:163, 171, 188, 196, 204, 209, 215`; the hint "How each song is cut into parts..." and the muted lines use the secondary text colour (3.1:1, AUD-01-15). Fix: `AutomationProperties.LabeledBy` on each box.

### Info

**SS-AUD-03-15 - Info - What the written parts are like (re-read)**
- 26 written `.gp` parts were read in detail (and about 290 extracted): every part has the right bar count for its plan; time signatures and tempos are carried into each part (`Demo Song 04`: the 3/4 bridge at 140 starts as a 3/4 part with tempo 140; a part that contains the change from 3/4 to 4/4 and from 140 to 100 keeps both changes at bar 3); section markers of the original are written into the parts (`Intro`, `Verse` ...); both tracks (Guitar, Bass) with their names are present in every part; no part is empty; "Every beat" on a 4/4 song writes one-beat parts with a 1/4 bar. Written parts read as usable practice material in structure; how they sound or look in Guitar Pro 7/8 was not checked (no Guitar Pro here).
- About 50 runs, no failed song; invalid ranges give clear messages ("Bars per part must be between 1 and 999.", "Longest part must be at least the shortest part.", "\"By repeats\" cannot be used while \"Write out repeats\" is on.", "Number of parts must be between 1 and 999.", "Beats per part must be between 1 and 64.").

**SS-AUD-03-16 - Info - Owner rules seen from the buyer's side.** Split tab labels are 1 to 3 words as agreed ("Shortest part (bars)", "Keep repeats whole"); the key rule and the Start-tab rule are not touched by this tab. The tab only appears after "Show all settings", which keeps the Start tab at three steps; a buyer who looks for "every 2 bars" on the Start tab finds only presets (AUD-02-01, -08).

**SS-AUD-03-17 - Info - Demo against Full.** The Split tab is the same in both builds; the Demo only limits Process to 10 songs per run (AUD-01-05).

## 3. Coverage table - controls, labels, messages and outputs

"Both" = tried in the Demo and the Full build. Tooltip texts were read from the XAML (lines given) and 9 of them (the seven radios, "Bars per part", "Shortest part (bars)") were confirmed on screen by hovering; the others did not show a tooltip in my hover attempts (probably a timing problem of my script), so those are read from the source only.

| Item | Source | Tried in | Verdict |
|---|---|---|---|
| Tab "Split" (only after "Show all settings") | `MainWindow.xaml:138` | Both | ok |
| Hint "How each song is cut into parts. "Whole song" keeps songs in one piece." | `MainWindow.xaml:141` | Demo | -05, -14 |
| Heading "Split method" | `:142` | Demo | ok |
| Radio "Whole song" + tooltip | `:143-144`, `SettingsViewModel.cs:127` | Demo | -05 |
| Radio "Every N bars" + tooltip "Cut every few bars." | `:145-146` | Demo | -01, -10 |
| Radio "Every N beats" + tooltip | `:147-148` | Demo | -07, -10 |
| Radio "By sections" + tooltip | `:149-150` | Demo | -02 |
| Radio "By repeats" + tooltip (also shown while disabled) | `:151-153` | Demo | -08, -12 |
| Radio "Equal parts" + tooltip | `:154-155` | Demo | -03, -08 |
| Radio "By empty bars" + tooltip | `:156-157` | Demo | -08 |
| Message under the radios (Split.Method) | `:158`, `SettingsValidator.cs:79-80` | Demo | ok (clear) |
| "Bars per part" + tooltip, message | `:160-166`, `SettingsValidator.cs:63` | Demo | -01, -09, -10 |
| "Beats per part" + tooltip "(at least 1)", message, hint "Parts never cross a bar line, and the rules below are not used. A held note is never cut: that cut is left out, so the part is longer." | `:168-176`, `SettingsValidator.cs:64` | Demo | -07, -09 |
| Tick "Use section markers" + tooltip | `:179-180` | Demo | -02 |
| Tick "Detect sections" + tooltip | `:181-182` | Demo | -02 |
| "Number of parts" + tooltip, message | `:185-191`, `SettingsValidator.cs:65` | Demo | -03, -08 |
| "Empty bars" + tooltip, message | `:193-199`, `SettingsValidator.cs:66` | Demo | -08 |
| Heading "All methods" | `:201` | Demo | ok |
| "Shortest part (bars)" + tooltip, message | `:202-206`, `SettingsValidator.cs:70` | Demo | -01 |
| "Longest part (bars)" + tooltip, message "Longest part must be at least the shortest part." | `:207-211`, `SettingsValidator.cs:72-76` | Demo | ok |
| "Snap range (bars)" + tooltip (greyed for Whole song, By sections, By repeats, By empty bars, Every N beats; shown even when disabled) | `:212-217`, `SettingsViewModel.cs:136` | Demo | -03, -13 |
| Tick "Keep repeats whole" + tooltip | `:218-219` | Demo | -13 |
| Tick "Short last part" + tooltip | `:220-221` | Demo | -03, -13 |
| Tick "Trim empty bars" + tooltip | `:222-223` | Demo | ok (no visible effect on my songs: no empty bars at the ends) |
| Tick "Leave out silent parts" + tooltip | `:224-225` | Demo | ok (no change on the 5 songs: no silent parts) |
| Tick "Write out repeats" + tooltip; conflict message | `:226-227`, `SettingsValidator.cs:79-80` | Demo | -12 |
| Output: part files `{song} - {part:00} - {section}.gp/.mid`, `_reports\<time>\report.csv`, `log.txt` | `WizardSettings.cs:244`, `Splitter.cs:114` | Demo | -04, -11 |
| Output: part numbering, names, "Section A", "Section A 2" | `SectionFinder.cs:199-234` | Demo | -04 |
| Output: parts of one bar (Every N bars = 1, Shortest part 1) | `EveryNBarsSplit.cs` | Demo | -01 (works only with "Shortest part" 1) |
| Output: parts of one beat / part of a pickup bar | `EveryNBeatsSplit.cs`, `BeatChunker.cs` | Demo | -06, -07 |
| Output: tempo and time-signature changes inside and at the start of a part | `Building/` | Demo (re-read) | Info -15 (ok) |
| Output: section markers copied into parts | `Keep.SectionMarkers` default | Demo (re-read) | ok |

## 4. The 7 ways of splitting, run once each

Songs of set A unless named; "bars" are song bars; cut letters in my notes: S song start, N bar count, M marker, R repeat sign, E empty bars, C change in the music.

| Method (settings) | What came out | Would a player call these sections or loops? |
|---|---|---|
| Whole song (duplicates Off) | 1 part per song, bars 1-80 | Yes |
| Whole song (default duplicates "Both") | 1 part, 64 of 80 bars | No: bars missing (-05) |
| Every N bars, N=8, snap 0 | 10 parts of 8 bars; the song with repeat signs: parts 25-30 and 31-40 (the repeat block kept whole) | Yes (keep repeats whole explains the odd one) |
| Every N bars, N=4 (preset) | 4, 6, 6, 4 ... (snap range 2) | Not 4-bar loops (AUD-02-01) |
| Every N bars, N=2 or 3 | one 32-bar part | No (-01) |
| Every N beats, 1 / 2 / 4 | 1 part per beat / two beats / bar; held notes: whole bars + a warning | Yes for beats that divide the bar; 3 beats in 4/4 leaves 1-beat parts (-07) |
| By sections (default) | 16 parts per song | No: 8 expected (-02) |
| By sections, Detect off | exactly the 8 marked sections | Yes |
| By sections, markers off | 7-10 detected sections of 8-12 bars | Plausible |
| By repeats | song with repeat signs: 4 parts (1-30, 31-34, 35-64, 65-80); others 30/30/20 by the length limit | Only where repeat signs exist (-08) |
| Equal parts, 4 | 10, 10, 8, 12 on 40 bars (snap 2); 10,10,10,10 with snap 0 | Not equal (-03) |
| By empty bars, 2 | gaps song: 1-30, 31-52, 57-80 (bars 53-56 left out); others 30/30/20 | Yes where bars are empty |

## 5. Polish and ease of use (three verdicts per screen or part)

(a) can a first-time user tell what to do next without reading help; (b) visual polish; (c) next to current Windows 11 apps.

| Screen or part | (a) next step without help | (b) visual polish | (c) next to Windows 11 apps | Findings |
|---|---|---|---|---|
| Split tab, method list | Partly: seven plain choices, but "N" and the number far below | Tidy: aligned radios, 4/8-px spacing, clear headings "Split method" / "All methods" | Radio list in a settings page: matches; a number box inside the row would match better | -10 |
| Method fields (bars, beats, parts, empty bars) | No: appear below the list; wrong values give no answer | Same width and alignment for all number boxes (good); red outline only for text errors | Windows 11 NumberBox with arrows would be expected | -09, -10 |
| "All methods" rules and ticks | No: effects are not shown (a rule silently undoes the chosen N) | Aligned; the greyed Snap range is good; Every N beats leaves unused rules editable | Fluent settings group with descriptions under each item would match | -01, -07, -13 |
| Messages and error states | Yes for ranges and conflicts (clear texts) | Red text under the field plus pink panel: consistent | Matches; text errors are missing | -09, -12 |
| Results table for split runs | Yes: Song, Part, Status, Bars, Section; cut reason hidden under "More columns" | "Part" for beat parts reads "1 (beats 1-2)" (good) | Data grid: matches | -04, -08 |
| Written parts (files) | Names follow `{song} - {part} - {section}`: readable; some names invented | n/a | n/a | -04, -11 |
| Empty / busy / success / error states of the tab | Settings lock while a run is active (greyed, `AUD-02` `08-running-locked.png`); success is "Done"; empty = defaults | Consistent | Matches | -08 |

## 6. Proposed layout changes (for the SS-AUD-SUM yes or no)

1. **Method list with numbers in the rows** (-10): before = 7 radios and a separate field area; after = `Every [8] bars`, `Every [2] beats`, `Into [4] equal parts`, `At [2] or more empty bars`, `By sections` with its choice ("Markers / Music / Both") beside it, `By repeats`, `Whole song`.
2. **Rules group** (-01, -03, -07, -13): before = "All methods" with seven loose rules; after = a collapsible group "Fine tuning" whose fields grey out with a reason when the chosen method does not use them, and a live sentence under the group: "Parts of 8 bars; parts shorter than 4 bars join the part before (not used with N = 8)".

## 7. Cleanup and state

- Processes started: PID 21224 (the Demo window used for the Split runs) and the earlier PIDs listed in AUD-01 and AUD-02; all closed at the end of this audit (see the final report).
- The app's settings folder was changed by these runs and is restored from the copy made before the first start; generated songs, results and screenshots are in my temp folder, deleted at the end.
- `git status` in the worktree is clean (no build was made).

## 8. Not covered and why

- Real songs: none exist in the repo's `tests/` and `input/` is not allowed, so all split findings are on generated songs with a regular structure (8 marked sections of 10 bars, a 2-bar repeat inside each). How often -02 and -06 show up on real songs is not measured.
- Opening parts in Guitar Pro 7/8 and playing them: not possible here; the parts were re-read from their XML (section 1) and by the app's own check.
- The CLI re-read (it was not built because the heavy-job slots stayed busy for 10 minutes), the Full build's Split-tab run for every method (one run compared), 125 % / 150 % scaling and high contrast (display settings not changed), and the tooltips of 7 controls on screen (read from the source).

# ScoreShaper audits: summary and fix plan

> 2026-12-06 (owner): the screenshots of these audits were removed; they showed versions 1.2.0 to 1.2.2 (including
> the old Gumroad link). Picture names in the reports are kept as history; the files are in Git history before
> that date. The current look is in `docs/research/UX-PROPOSAL.md` and the store pictures in the app repo's
> `release/images`.

Task SS-AUD-SUM, 2026-11-20. This page merges the 17 audit reports in this folder (SS-AUD-01 to SS-AUD-16 and the store page check SS-SALE-01)
into one list. Every finding of every report is here once; findings that describe the same problem are merged and keep all their IDs.
Each finding says where it goes: a fix batch (a task SS-FIX-AUD-..), an owner question (section 7) or the owner's store checklist
(`docs/OWNER-STEPS.md`, section "Store page changes for 1.2.2"). Nothing was dropped and nothing was rated lower than in its report.

## 1. How to read this page

- **Severity** (the rule of this task): **Critical** = no result, a wrong result, lost data, or no way through the first run.
  **High** = likely to cause a refund or an abandoned demo. **Medium** = friction. **Low** = polish. **Info** = no change needed.
- **Stage** = where a buyer meets the problem: store page, download, first start, first run, results, later use. Within a severity the list follows these stages.
- **Goes to** = the task that fixes it, the owner question that has to be answered first, or the owner checklist for store pages.
- IDs are shortened: AUD-06-01 is SS-AUD-06-01 in report SS-AUD-06.md; SALE-H1 is finding H1 of SS-SALE-01.md.

## 2. Counts

| | Critical | High | Medium | Low | Info | Total |
|---|---|---|---|---|---|---|
| Report IDs as the reports rated them | 1 | 21 | 119 | 107 | 81 | 329 |
| Report IDs after the re-rating | 6 | 30 | 123 | 89 | 81 | 329 |
| Findings after merging duplicates | 5 | 19 | 86 | 77 | 81 | 268 |

Per component (each report ID counted once, with the rating it has after the re-rating):

| Report | Component | Critical | High | Medium | Low | Info | Total |
|---|---|---|---|---|---|---|---|
| SS-AUD-01 | First start and the Demo | 0 | 2 | 13 | 7 | 6 | 28 |
| SS-AUD-02 | Start tab and presets | 1 | 1 | 13 | 5 | 3 | 23 |
| SS-AUD-03 | Split tab | 2 | 2 | 8 | 2 | 3 | 17 |
| SS-AUD-04 | Repeats (Duplicates tab) | 0 | 3 | 7 | 7 | 6 | 23 |
| SS-AUD-05 | Tracks tab | 0 | 1 | 6 | 8 | 6 | 21 |
| SS-AUD-06 | Pitch, keys and tunings | 1 | 0 | 6 | 8 | 7 | 22 |
| SS-AUD-07 | Notation and PDF sheets | 0 | 1 | 5 | 7 | 5 | 18 |
| SS-AUD-08 | Output tab and save folder | 0 | 0 | 7 | 3 | 5 | 15 |
| SS-AUD-09 | Library tab and Watch folder | 0 | 1 | 7 | 6 | 5 | 19 |
| SS-AUD-10 | Results, Play, Preview, dialogs | 0 | 2 | 8 | 8 | 4 | 22 |
| SS-AUD-11 | Help, guide and tooltips | 0 | 0 | 7 | 8 | 5 | 20 |
| SS-AUD-12 | The whole window and the redesign | 0 | 0 | 8 | 6 | 3 | 17 |
| SS-AUD-13 | Damaged and unusual files | 1 | 3 | 6 | 3 | 6 | 19 |
| SS-AUD-14 | The Windows warning | 1 | 5 | 4 | 0 | 2 | 12 |
| SS-AUD-15 | Demo against Full | 0 | 2 | 3 | 1 | 2 | 8 |
| SS-AUD-16 | Proof, guarantees, value, sample pack | 0 | 4 | 5 | 0 | 1 | 10 |
| SS-SALE-01 | The live store pages | 0 | 3 | 10 | 10 | 12 | 35 |

Where the 187 findings that need a change go: 135 to the 21 fix batches, 33 to owner questions, 19 to the owner's store checklist.

## 3. The 10 findings most likely to lose a sale

| # | Finding | Severity | Why it loses the sale | Goes to |
|---|---|---|---|---|
| 1 | AUD-14-02, SALE-H1, SALE-M6 | High | Buyers meet the Windows warning before any explanation, on every store page. | Owner checklist |
| 2 | AUD-14-01 | Critical | On PCs with Smart App Control the program cannot start at all, and nothing says so. | SS-FIX-AUD-04 |
| 3 | AUD-16-08, AUD-16-09 | High | A visitor cannot see one result without installing an unsigned program. | Owner question Q18 |
| 4 | AUD-01-02, AUD-04-17, AUD-05-02 | High | The very first window looks broken: red errors before the buyer did anything. | SS-FIX-AUD-07 |
| 5 | AUD-02-01, AUD-03-03 | Critical | The sold feature, practice parts of N bars, gives other lengths. | SS-FIX-AUD-03 |
| 6 | AUD-03-01 | Critical | Asking for 2-bar parts gives one 32-bar part marked Done. | SS-FIX-AUD-03 |
| 7 | AUD-06-01 | Critical | Songs are moved to a guessed key, against the owner's rule. | SS-FIX-AUD-01 |
| 8 | AUD-13-01 | Critical | A cut-short MIDI file is saved as Done with half the music missing. | SS-FIX-AUD-02 |
| 9 | AUD-09-01, AUD-10-09, AUD-13-02 | High | The program can crash while the Log tab is open. | SS-FIX-AUD-05 |
| 10 | AUD-10-01 | High | A failed run shows only a red number, with no reason and no next step. | SS-FIX-AUD-05 |

Next in line: the Demo stuck on the same 10 songs (AUD-15-01) and damaged files using up the Demo limit (AUD-13-05), both in SS-FIX-AUD-06.

## 4. Re-ratings

Where this page's rating differs from a report's rating, the reason is below. No finding was rated lower than in its report.

| Finding | Reports said | Now | Reason |
|---|---|---|---|
| AUD-02-01, AUD-03-03 | High, Medium | Critical | Reports: High and Medium. Raised to Critical: the buyer asks for parts of N bars and gets other lengths with no message, a wrong result by BR-001. |
| AUD-03-01 | High | Critical | Report: High. Raised to Critical: asked-for 2-bar parts come out as one 32-bar part marked "Done", a wrong result by BR-001. |
| AUD-06-01 | High | Critical | Report: High. Raised to Critical: it breaks the owner rule, and a song moved to a guessed key is a wrong result by BR-001. |
| AUD-13-01 | High | Critical | Report: High. Raised to Critical: a song saved as "Done" with part of its music silently missing is a wrong result by BR-001. |
| AUD-14-02, SALE-H1, SALE-M6 | High, Medium | High | The reports rated the merged IDs AUD-14-02 High, SALE-H1 High, SALE-M6 Medium; a merged finding keeps the highest rating. |
| AUD-16-08, AUD-16-09 | High, Low | High | The reports rated the merged IDs AUD-16-08 High, AUD-16-09 Low; a merged finding keeps the highest rating. |
| AUD-01-01, AUD-14-03, AUD-14-05, AUD-14-06, AUD-14-10 | High, Medium, Low | High | The reports rated the merged IDs AUD-01-01 High, AUD-14-03 High, AUD-14-05 Medium, AUD-14-06 Medium, AUD-14-10 Low; a merged finding keeps the highest rating. |
| AUD-01-02, AUD-04-17, AUD-05-02 | High, Low, Medium | High | The reports rated the merged IDs AUD-01-02 High, AUD-04-17 Low, AUD-05-02 Medium; a merged finding keeps the highest rating. |
| AUD-02-04 | Medium | High | Report: Medium. Raised to High: "Done" for a half-written song is a wrong status the buyer relies on (likely refund). Not Critical: the buyer stopped the run and every written file is correct. |
| AUD-03-05 | Medium | High | Report: Medium. Raised to High: 16 bars missing from a "whole song" reads as lost music (likely refund). Not Critical: it follows a setting that is shown on the Duplicates tab. |
| AUD-07-01 | Medium | High | Report: Medium. Raised to High: a missing file reported as "Done" is a likely refund for the sheets presets. Not Critical: Notes and report.csv say it. |
| AUD-09-01, AUD-10-09, AUD-13-02 | High, Medium | High | The reports rated the merged IDs AUD-09-01 High, AUD-10-09 Medium, AUD-13-02 High; a merged finding keeps the highest rating. |
| AUD-13-05 | Medium | High | Report: Medium. Raised to High: a Demo that shows almost nothing working is an abandoned demo by BR-001. |
| AUD-13-06 | Medium | High | Report: Medium. Raised to High: an incomplete song with a green "Done" is a likely refund. Not Critical: the Notes column says it. |
| SALE-M3, SALE-L4 | Medium, Low | Medium | The reports rated the merged IDs SALE-M3 Medium, SALE-L4 Low; a merged finding keeps the highest rating. |
| AUD-01-07, AUD-01-19, AUD-15-04 | Medium, Low | Medium | The reports rated the merged IDs AUD-01-07 Medium, AUD-01-19 Low, AUD-15-04 Medium; a merged finding keeps the highest rating. |
| AUD-01-10, AUD-12-08 | Medium, Low | Medium | The reports rated the merged IDs AUD-01-10 Medium, AUD-12-08 Low; a merged finding keeps the highest rating. |
| AUD-12-02, AUD-01-12, AUD-02-12, AUD-03-14, AUD-04-07, AUD-05-07, AUD-06-06, AUD-07-05, AUD-08-10, AUD-09-13, AUD-11-12 | Medium, Low | Medium | The reports rated the merged IDs AUD-12-02 Medium, AUD-01-12 Medium, AUD-02-12 Medium, AUD-03-14 Low, AUD-04-07 Medium, AUD-05-07 Medium, AUD-06-06 Medium, AUD-07-05 Medium, AUD-08-10 Low, AUD-09-13 Low, AUD-11-12 Low; a merged finding keeps the highest rating. |
| AUD-12-03, AUD-01-11, AUD-10-16 | Medium, Low | Medium | The reports rated the merged IDs AUD-12-03 Medium, AUD-01-11 Medium, AUD-10-16 Low; a merged finding keeps the highest rating. |
| AUD-02-13, AUD-08-05, AUD-13-03, AUD-13-11 | Medium, Low | Medium | The reports rated the merged IDs AUD-02-13 Medium, AUD-08-05 Medium, AUD-13-03 Medium, AUD-13-11 Low; a merged finding keeps the highest rating. |
| AUD-02-20, AUD-05-06, AUD-06-07 | Low, Medium | Medium | The reports rated the merged IDs AUD-02-20 Low, AUD-05-06 Medium, AUD-06-07 Medium; a merged finding keeps the highest rating. |
| AUD-10-06, AUD-08-06, AUD-01-18 | Medium, Low | Medium | The reports rated the merged IDs AUD-10-06 Medium, AUD-08-06 Low, AUD-01-18 Low; a merged finding keeps the highest rating. |
| AUD-04-04, AUD-09-06, AUD-12-04, AUD-10-08, AUD-02-18 | Medium, Low | Medium | The reports rated the merged IDs AUD-04-04 Medium, AUD-09-06 Medium, AUD-12-04 Medium, AUD-10-08 Medium, AUD-02-18 Low; a merged finding keeps the highest rating. |
| AUD-04-09, AUD-11-11 | Medium, Low | Medium | The reports rated the merged IDs AUD-04-09 Medium, AUD-11-11 Low; a merged finding keeps the highest rating. |
| AUD-11-05, AUD-03-13 | Medium, Low | Medium | The reports rated the merged IDs AUD-11-05 Medium, AUD-03-13 Low; a merged finding keeps the highest rating. |

## 5. Every finding

Status as of 2026-11-20 (release 1.2.2): Fixed in 1.2.2 162, Owner step 23, Dropped 2, Later 1, No change needed (Info) 80 (total 268).
Each finding has one status, counted by its first word; a finding whose fix has an owner part names both (for example "Fixed in 1.2.2 (...); Owner step (...)").

Sorted by severity, then by the stage where a buyer meets it. "Also" names a second place that holds a related step (a question or the checklist); the finding itself is fixed in "Goes to".

### Critical (5)

| IDs | Stage | Place | Problem | Proposed fix | Goes to | Status |
|---|---|---|---|---|---|---|
| AUD-14-01 | First start | First start on Windows 11 PCs with Smart App Control on; store texts, QUICK-START.txt, guide | Smart App Control blocks the unsigned program and offers no "Run anyway". Nothing tells the buyer, and the refund text does not mention it. | Say it before the download, in the Quick start and in the guide: on such PCs ScoreShaper cannot run; write within 14 days for a full refund; do not switch Windows security off (AUD-14 texts 6.2 to 6.5). Removing the block itself needs the Microsoft Store (owner question Q22). | SS-FIX-AUD-04 (also Q22, checklist) | Fixed in 1.2.2 (SS-FIX-AUD-04); Owner step (OWNER-STEPS item 3) |
| AUD-02-01, AUD-03-03 | Results | Presets "Every N bars" and "Practice loops"; Split tab "Every N bars" and "Equal parts" (BuiltInPresets.cs, WizardSettings.cs SnapWithinBars, SplitRules.cs) | "Every 4 bars" gives parts of 4, 6, 6, 4 bars and "Equal parts" gives 10, 10, 8, 12 bars, because a hidden "Snap range" of 2 bars moves the cuts. Practice loops are what the stores sell. | "Every N bars" and "Equal parts" no longer move cuts (the Snap range is greyed for them, as it already is for "Every N beats"), so the presets do what their names say. | SS-FIX-AUD-03 | Fixed in 1.2.2 (SS-FIX-AUD-03) |
| AUD-03-01 | Results | Split tab "Bars per part" against "Shortest part" (SplitRules.cs JoinShortParts) | "Every 2 bars" gives one part of 32 bars: the "Shortest part" rule (4 bars) joins the short parts, silently, and the table says "Done". | When bars per part is below "Shortest part", the shortest part follows it (the rule is only there to remove accidental crumbs), and one line on the Split tab says so. | SS-FIX-AUD-03 | Fixed in 1.2.2 (SS-FIX-AUD-03) |
| AUD-06-01 | Results | Key detection (KeyFinder.cs ChooseKey and MainSignature, PitchPlanner.cs) | When several keys fit equally, the file's key signature settles the tie without a word, even when the file has none (every MIDI file counts as C). A C-pentatonic riff or a 12-note song shows a plain "C/Am", and "Move to C/Am" moves it on that guess. | Owner rule restored ("tied keys listed, never guessed"): a tie is always listed and the song waits on the Keys tab; the file's key signature, when the file really has one, only pre-selects the choice there and is named in the Notes ("the file's key signature says C/Am; C/Am, F/Dm and G/Em fit equally"). | SS-FIX-AUD-01 | Fixed in 1.2.2 (SS-FIX-AUD-01) |
| AUD-13-01 | Results | MIDI reading (Midi/MidiFileReader.cs Ignore policies, Batch/SongProcessor.cs ReadSong) | A MIDI file that was cut short (half download, full disk) is read leniently and saved as "Done" with no warning. In the test half of the bass and the whole piano track were missing. | Keep the lenient reading but compare each track's stated length with the bytes really there, and add the warning "This MIDI file ends early (1,832 of about 3,000 bytes): the end of the song may be missing." so Notes and report.csv show it; the amber "Done, check" status comes from SS-FIX-AUD-05. Whether such files should fail is owner question Q24. | SS-FIX-AUD-02 (also Q24) | Fixed in 1.2.2 (SS-FIX-AUD-02) |

### High (19)

| IDs | Stage | Place | Problem | Proposed fix | Goes to | Status |
|---|---|---|---|---|---|---|
| AUD-14-02, SALE-H1, SALE-M6 | Store page | itch.io page and both Gumroad pages | The Windows warning is explained far from the download button (Gumroad: first FAQ line at the bottom; itch.io: nowhere) and with no picture, so the buyer meets the warning first. | The owner pastes the short box (AUD-14 text 6.1, kept in STORE-LISTING.md by SS-FIX-AUD-04) right above the download button on both stores and adds the two-clicks picture. | Owner checklist | Owner step (OWNER-STEPS item 2) |
| AUD-15-07 | Store page | Store pages, Demo build | For libraries under about 30 songs the Demo is the whole product, and the reason to pay for bigger libraries (one run, one catalog, one riff library) is stated nowhere. | Recommended option A: keep 10 songs per run and state the difference in a Demo-or-Full table on both stores and in the Demo quick start. | Owner question Q17 | Owner step (OWNER-STEPS item 7) |
| AUD-16-01 | Store page | itch.io and Gumroad pages | No page shows any proof from another person: 0 ratings, no quotes, no counts. | Earn real quotes (free-copy creators, replies to the demo email, first buyers) with permission, never invented or bought; leave the quote slot out until they exist. | Owner question Q19 | Owner step (OWNER-STEPS item 13 and 19) |
| AUD-16-03 | Store page | itch.io page; STORE-LISTING.md 9a | itch.io states no refund while Gumroad promises 14 days. | Add the 14-day refund line to the itch.io texts in STORE-LISTING.md 9a; the owner first checks itch.io's refund rules, then pastes it. | SS-FIX-AUD-04 (also checklist) | Fixed in 1.2.2 (SS-FIX-AUD-04); Owner step (OWNER-STEPS item 5) |
| AUD-16-08, AUD-16-09 | Store page | itch.io and Gumroad pages | A visitor cannot see one result of the program without installing an unsigned file; the only sample (one PDF page) is not on itch.io yet. The .gp files of a pack would need Guitar Pro. | A free sample pack of about 0.5 MB made from generated demo songs (loops at three speeds, a retuned song, six sheets, a catalog, a README that says which files need Guitar Pro), offered free on both stores. | Owner question Q18 | Dropped (owner Q18) |
| SALE-H2 | Store page | itch.io page | The free demo cannot be reached by a click from the top: "Try it free" is plain text and the demo button sits below the whole description. | Make "Try it free" a link to the demo (already OWNER-STEPS.md SS-0-ITCH step 4). | Owner checklist | Owner step (OWNER-STEPS item 1) |
| AUD-01-01, AUD-14-03, AUD-14-05, AUD-14-06, AUD-14-10 | First start | QUICK-START.txt 15-17, guide.md 13-14 and 214-215, STORE-LISTING.md 18-20, 150, 208, 298-299 | The Windows-warning texts promise what is not true ("goes away as more people use it", "appears only once"), give four different reasons, never say the plain one (not signed, so "Unknown publisher"), and do not know the older grey "Security Warning" box (Run / Cancel) that some starts show. | One wording everywhere, from AUD-14 texts 6.2 to 6.5: not signed with a paid certificate, so Windows shows "Unknown publisher"; click More info, then Run anyway; Windows asks once per downloaded copy and again for a new version; the grey box: click Run. | SS-FIX-AUD-04 | Fixed in 1.2.2 (SS-FIX-AUD-04) |
| AUD-01-02, AUD-04-17, AUD-05-02 | First start | Start tab and run area before any input (MainWindow.xaml red ErrorText and pink panel, SettingsValidator.cs 44 and 49); Tracks tab "Add track change" | The first window opens in an error state: four red lines, a pink "Please fix these settings" panel and greyed Preview and Process, before the buyer did anything. One click on "Add track change" does the same, and real errors are shown twice. | A field the buyer has not touched shows its normal grey hint, not red text; the red line and the pink panel appear only after the buyer changed that field, and each error once. A new track change starts without an error. Enabling Preview and Process with a default save folder is owner question Q02. | SS-FIX-AUD-07 (also Q02) | Fixed in 1.2.2 (SS-FIX-AUD-07) |
| AUD-02-04 | Results | Cancel during a run (MainViewModel.Run.cs, SongProcessor.cs "Stopped after" text, ResultRow.cs) | Cancel stops inside songs; songs that were only half written show "Done" and the screen never says "Stopped". | A song stopped part-way gets the status "Stopped" ("155 of 320 parts written") and its own chip; the notice says "Stopped by you: 5 songs are only partly written"; the Cancel tooltip says what really happens. | SS-FIX-AUD-05 | Fixed in 1.2.2 (SS-FIX-AUD-05) |
| AUD-03-02 | Results | Split method "By sections" (Analysis/SectionFinder.cs) | "By sections" with its default ticks cuts sections that the song's own markers define and invents names: 16 parts for 8 marked sections ("Intro 1-4", "Section A 5-10"). | Music analysis never cuts inside a section that has a marker; it only works where there are no markers, as the tooltip promises. | SS-FIX-AUD-03 | Fixed in 1.2.2 (SS-FIX-AUD-03) |
| AUD-03-05 | Results | Split method "Whole song" with Duplicates "Remove = Both" (MainWindow.xaml Split tab hint) | "Whole song" still removes repeated bars under the default duplicate setting: 80 bars come out as 64, while the hint says "keeps songs in one piece". | While "Whole song" is chosen and repeats are removed, the line under the methods says "Repeated bars are left out (Duplicates tab). Keep every bar?" with a link that switches removal off; the hint stops promising one piece. | SS-FIX-AUD-03 | Fixed in 1.2.2 (SS-FIX-AUD-03) |
| AUD-04-01 | Results | Parts table, Notes column (ResultRow.cs, Duplicates/DuplicateRemover.cs) | The default job leaves out repeated music (24 of 32 bars in the test) and the table never says so: Notes is empty and the explaining columns sit behind "More columns" and a sideways scroll. It reads as lost music. | Every part that had music left out starts its Notes with one plain sentence ("20 bars left out: 5 repeats of bars 1-4"); the detail columns stay where they are. | SS-FIX-AUD-08 | Fixed in 1.2.2 (SS-FIX-AUD-08) |
| AUD-04-02 | Results | Count chips and song status (BatchProcessor.cs, MainViewModel.Run.cs ShowResult) | The run summary disagrees with Preview and with the files: the riff library on 20 songs says "Done 17 / Skipped 3" while only 8 songs saved a file; an exact copy is "Skipped" in Preview and "Done" after Process. | A song none of whose parts was written counts as Skipped (with its reason) in Preview and in Process, by one rule; a note under the counts says "12 songs added no new riffs". | SS-FIX-AUD-05 | Fixed in 1.2.2 (SS-FIX-AUD-05) |
| AUD-07-01 | Results | PDF sheets (Batch/PartWriter.cs WriteSheet) | A PDF sheet that cannot be made is only a warning: the part still says "Done" and only Notes mentions it. | When PDF sheets were asked for and one is missing, the part shows "Done, sheet missing" with an amber chip "Sheets missing N" and one line in the notice. | SS-FIX-AUD-05 | Fixed in 1.2.2 (SS-FIX-AUD-05) |
| AUD-09-01, AUD-10-09, AUD-13-02 | Results | Log tab (MainWindow.xaml.cs OnLogLinesChanged calls LogList.ScrollIntoView inside the change event) | With the Log tab open, a new log line can end the program with "An ItemsControl is inconsistent with its items source" and a stack of "Something went wrong" boxes. Seen in three audits. | Scroll the Log list only after it has taken the change (Dispatcher.BeginInvoke at Background priority) and keep at most the last 2,000 lines. | SS-FIX-AUD-05 | Fixed in 1.2.2 (SS-FIX-AUD-05) |
| AUD-10-01 | Results | Results after a run with unreadable songs (MainWindow.xaml chips and table, BatchProcessor.cs notices) | A run with unreadable songs shows only a red "Failed 5": no sentence, no next step, and the failed rows are scattered among the good ones, some below the fold. | One red notice after such a run: "5 of 7 songs could not be made. Your original songs were not changed."; failed rows first; a red cross in the Status cell; plain reasons from SS-FIX-AUD-02. A "Show the 5" button waits for Q05. | SS-FIX-AUD-05 (also Q05) | Fixed in 1.2.2 (SS-FIX-AUD-05, SS-FIX-AUD-27) |
| AUD-13-05 | Results | Demo limit (BatchProcessor.cs LeaveOutSongsBeyondLimit) | In the Demo, unreadable and empty files use up the 10 songs; the other files are marked "Skipped" without being opened, so a folder with a few damaged files at the top shows almost nothing working. | The limit counts songs saved, not tries: failed songs do not use it up; the note says "1 song saved; 8 could not be read; 53 not tried because of the Demo limit". | SS-FIX-AUD-06 | Fixed in 1.2.2 (SS-FIX-AUD-06) |
| AUD-13-06 | Results | MIDI to tab (Midi/MidiToAlphaTex.cs warning; song status) | MIDI notes outside the guitar's range are left out (12 of 20 in the test) and the song still shows a green "Done"; the warning is only in Notes. | Every song with warnings shows an amber "Done, check" status and chip with the count; the MIDI warning names the bars. Whether many left-out notes should fail the song is owner question Q24. | SS-FIX-AUD-05 (also Q24) | Fixed in 1.2.2 (SS-FIX-AUD-05) |
| AUD-15-01 | Results | Demo, second run on the same folder (BatchProcessor.cs notice) | A second Demo run on the same folder redoes the same 10 songs (they are skipped as existing), still says "10 of 300 songs were processed", and nothing says how to go on. | Option A, which keeps the owner's limit: the note says what was really saved ("0 new songs saved") and how to continue ("move the finished songs out of the songs folder, then press Process again"). Counting only new songs (option B) is owner question Q17. | SS-FIX-AUD-06 (also Q17) | Fixed in 1.2.2 (SS-FIX-AUD-06) |

### Medium (86)

| IDs | Stage | Place | Problem | Proposed fix | Goes to | Status |
|---|---|---|---|---|---|---|
| AUD-14-07 | Store page | STORE-LISTING.md section 7 | It says the Microsoft Store needs a one-time fee; registration is free for individuals since September 2025. | Correct the line (the Store itself stays on hold: owner question Q22). | SS-FIX-AUD-04 | Fixed in 1.2.2 (SS-FIX-AUD-04) |
| AUD-16-02, AUD-16-06 | Store page | STORE-LISTING.md, gumroad-description.html | The claims on the pages (10,000 files, 0.8 s per song, every note checked) have no number, PC or method a visitor can check. | Use the three measured sentences of AUD-16 3.3 with their conditions ("6-core PC, 300 generated 40-bar songs") and drop claims that were not measured. | SS-FIX-AUD-04 (also checklist) | Fixed in 1.2.2 (SS-FIX-AUD-04); Owner step (OWNER-STEPS item 6) |
| AUD-16-04 | Store page | STORE-LISTING.md, gumroad-description.html | One-time price, free 1.x updates, offline and no account are spread over the page, not beside the Buy button. | Paste-ready summary and first line from AUD-16 2.2 in both files. | SS-FIX-AUD-04 (also checklist) | Fixed in 1.2.2 (SS-FIX-AUD-04); Owner step (OWNER-STEPS item 6) |
| AUD-16-05 | Store page | Store pages, Help > Support | The support promise has no reply time. | The owner picks a reply time he can keep (AUD-16 uses 2 working days as a placeholder). | Owner question Q20 | Fixed in 1.2.2 (SS-FIX-AUD-22); Owner step (OWNER-STEPS item 17) |
| AUD-16-07 | Store page | STORE-LISTING.md section 3 | "Saves hours of manual cutting" has no measurement behind it. | The owner times the manual job once in Guitar Pro 8 (about 10 minutes, AUD-16 3.2); until then the sentence is removed (done with AUD-16-02 in SS-FIX-AUD-04). | Owner question Q21 | Owner step (OWNER-STEPS item 18) |
| SALE-M1 | Store page | itch.io page | The top section of STORE-LISTING 9a is missing; the page opens with a generic heading. | OWNER-STEPS.md SS-0-ITCH step 4. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| SALE-M10 | Store page | Gumroad demo page | No summary line and no details block (platform, version, size). | OWNER-STEPS.md SS-SALE-02 step 6. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| SALE-M2 | Store page | itch.io page | The banner is the old image with window title "ScoreShaper 1.1.0". | OWNER-STEPS.md SS-SALE-02 step 2. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| SALE-M3, SALE-L4 | Store page | itch.io and Gumroad screenshots | Screenshots show 1.1.0 and 1.2.0 window titles; the sheet screenshot is missing on itch.io. | Add the sheet screenshot now (SS-0-ITCH steps 1-2) and replace all with the 1.2.2 screenshots that SS-AUD-REL makes. | Owner checklist | Owner step (OWNER-STEPS item 9) |
| SALE-M4 | Store page | itch.io page | No free sample sheet is offered. | OWNER-STEPS.md SS-0-ITCH step 3. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| SALE-M5 | Store page | Gumroad paid page | No video in the cover gallery. | OWNER-STEPS.md SS-0-VIDEO-LINKS step 1. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| SALE-M7 | Store page | Both Gumroad pages | The checksum line links to http://ScoreShaper-1.2.1-win-x64.zip, an internet address, not the file. | OWNER-STEPS.md SS-SALE-02 step 5, and check again after pasting the 1.2.2 line. | Owner checklist | Owner step (OWNER-STEPS item 10) |
| SALE-M8 | Store page | YouTube page | Title "ScoreShaper demo" is not a search phrase and the description says nothing about what it does. | OWNER-STEPS.md SS-1-VIDEO step 3. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| SALE-M9 | Store page | YouTube page | The live video looks like the first one, not the remade one. | OWNER-STEPS.md SS-1-VIDEO step 1. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| AUD-01-07, AUD-01-19, AUD-15-04 | Download | Demo zip texts: QUICK-START.txt, EULA.txt (also shown in Help); GuitarProWizard.App.csproj embeds them | The Demo's quick start, changelog and licence never mention the Demo or its limit, speak only to buyers ("where you bought", "refund"), and the licence still names a "license key" that no longer exists. | A Demo quick start (new file release/QUICK-START-Demo.txt, used by the Demo build and zip) that states the limit and the full version; EULA: "license" without "license key", "obtain" and "refund where one applies" (no change of legal substance). | SS-FIX-AUD-19 | Fixed in 1.2.2 (SS-FIX-AUD-19) |
| AUD-01-08 | Download | Zip contents (release/make-release.ps1 38-44) | The zip has no folder: 7 loose files, one of them only for the itch.io app, so unzipping into Downloads scatters them and the program sits in the middle. | Everything inside one folder (ScoreShaper-<version>\ or ScoreShaper-Demo-<version>\) in the zip; .itch.toml stays for the itch.io app. The exe name stays (butler channels and Help texts use it). | SS-FIX-AUD-19 | Fixed in 1.2.2 (SS-FIX-AUD-19) |
| AUD-14-04 | Download | Install texts (STORE-LISTING.md 9a, guide.md) | The browser's own warning on the zip (2 to 4 clicks, before Windows) is mentioned nowhere. | Add the browser step (Edge "Keep anyway", Firefox "Allow download") to the install texts (AUD-14 6.1, 6.2). | SS-FIX-AUD-04 | Fixed in 1.2.2 (SS-FIX-AUD-04); Owner step (OWNER-STEPS item 4) |
| AUD-14-08 | Download | Install texts | Only the SHA-256 is given, with no sentence on how to compare it; no scan result a buyer can open. | Add the one-line compare instruction (AUD-14 6.2); a public virus-scan upload is owner question Q23. | SS-FIX-AUD-04 (also Q23) | Fixed in 1.2.2 (SS-FIX-AUD-04); Owner step (OWNER-STEPS item 4) |
| AUD-01-09, AUD-12-01 | First start | Action row and results card (MainWindow.xaml 641-654) | Buttons are cut off: "Open resu" at the default size; at the allowed minimum 1000x660 "Watch folder" is cut and two buttons and part of the progress card are off screen. | Nothing is clipped at the default or the minimum size, without moving controls (for example a larger minimum width or tighter spacing). The adaptive layout of AUD-12 is part of owner question Q01. | SS-FIX-AUD-16 (also Q01) | Fixed in 1.2.2 (SS-FIX-AUD-16, SS-FIX-AUD-26) |
| AUD-01-10, AUD-12-08 | First start | Window size (MainWindow.xaml 7-9, MainWindow.xaml.cs) | The window always opens at 1280x860 in the middle: taller than many laptop screens at 125-150 % scaling; size, position and maximised state are never remembered. | Clamp the opening size to the screen's work area; remember size, position and maximised; a saved place that is off every screen falls back to the centre. | SS-FIX-AUD-16 | Fixed in 1.2.2 (SS-FIX-AUD-16) |
| AUD-12-02, AUD-01-12, AUD-02-12, AUD-03-14, AUD-04-07, AUD-05-07, AUD-06-06, AUD-07-05, AUD-08-10, AUD-09-13, AUD-11-12 | First start | Every tab, the Help windows (MainWindow.xaml, TextWindow.xaml, ViewModels/Choices.cs, Settings/PresetGuide.cs PresetInfo) | Screen readers get no names: 36 fields across all tabs, both tab controls, the table and the Log are unnamed; drop-down items read as "Choice { Value = ... }" or "PresetInfo { Name = ... }"; nothing announces the end of a run. | Each label names its field (one style in App.xaml for the label and field pairs), Choice and PresetInfo give their label as text, the tab controls, table, Log and Help button get names, and the count text and the notice are announced (polite live region). | SS-FIX-AUD-21 | Fixed in 1.2.2 (SS-FIX-AUD-21) (hover tooltips and spoken announcements not verified live) |
| AUD-12-03, AUD-01-11, AUD-10-16 | First start | Keyboard (MainWindow.xaml order, MainWindow.xaml.cs 46-57) | The Tab order is wrong in four places, the splitter and a read-only list are Tab stops, there are no access keys or shortcuts, and Space works only in the table. | Tab order follows reading order, no Tab stop on the splitter and read-only lists, access keys on buttons and tabs, F5 = Preview, Ctrl+Enter = Process, Space also on the strip. Esc in questions comes with the dialog style of Q06. | SS-FIX-AUD-21 (also Q06) | Fixed in 1.2.2 (SS-FIX-AUD-21, SS-FIX-AUD-29) |
| AUD-12-05 | First start | The whole window (App.xaml styles, MainWindow.xaml) | The window looks like a 2021 form next to Windows 11 apps: no icons, two classic tab strips, long forms of 14-20 controls, uneven sizes and spacing. | The redesign of AUD-12 section 7 (one visual system, front page, results card, settings pages, dialogs), built step by step after the owner's yes. | Owner question Q01 | Fixed in 1.2.2 (SS-FIX-AUD-25 to SS-FIX-AUD-30) |
| AUD-12-06 | First start | App manifest (none today: GuitarProWizard.App.csproj) | The app declares no per-monitor DPI awareness, so on a second monitor or at 125-200 % the window may look soft (predicted). | Declare per-monitor DPI v2 in an application manifest (new file app.manifest) and check the window at 100 %; 125/150 % and two monitors are an owner hand check (an agent may not change display settings). | SS-FIX-AUD-16 | Fixed in 1.2.2 (SS-FIX-AUD-16) (owner hand check at 125/150 % and on two monitors) |
| AUD-01-03 | First run | Start tab (SettingsValidator.cs 49, MainViewModel.Run.cs CanRun) | Preview stays locked until a save folder is chosen, although Preview writes nothing. | Preview needs only the songs folder; the save folder is filled in as "<songs folder> - ScoreShaper" next to it and can be changed. | Owner question Q02 | Fixed in 1.2.2 (SS-FIX-AUD-26) |
| AUD-01-04 | First run | Start tab step 1, zip contents | There is nothing to try without a song folder: no sample songs, no first success within a minute. | Ship a few generated sample songs and offer "Use the sample songs" under step 1 (adds a link to the Start tab, so it waits for Q02 and Q18). | Owner question Q18 | Dropped (owner Q18) |
| AUD-01-13 | First run | "Open results" and "Delete results..." (MainViewModel.cs 292, OutputCleaner.cs 77) | On a first start both buttons are enabled but a click changes nothing on screen; the message only reaches the hidden Log tab. | Grey both buttons until the save folder exists (their tooltip says why) and use one word, "save folder", in their messages. | SS-FIX-AUD-07 | Fixed in 1.2.2 (SS-FIX-AUD-07) |
| AUD-02-02 | First run | Presets "Every beat" and "Every 2 beats" (BuiltInPresets.cs 29-35, PresetGuide.cs) | They write thousands of files with no warning (3,180 files for 5 songs). | Preview says "Process will write N files"; above 2,000 files Process asks first; the two beat presets write Guitar Pro only by default and their description says "many small files". | SS-FIX-AUD-09 | Fixed in 1.2.2 (SS-FIX-AUD-09) (above 2,000 files the question comes in the run when there was no Preview) |
| AUD-02-07 | First run | Songs and save folder boxes (SettingsValidator.cs 42-45) | Pasted folder paths fail in ways nobody can guess: the quotes from Explorer's "Copy as path", a leading space, %TEMP%, or a song file instead of a folder. | Trim spaces, strip one pair of quotes, expand %VARIABLES%; a file path uses its folder or says "That is a song file; choose the folder that holds it." | SS-FIX-AUD-07 | Fixed in 1.2.2 (SS-FIX-AUD-07) |
| AUD-02-08 | First run | Preset list (MainWindow.xaml 100-113, PresetGuide.cs) | 42 presets in one list with no search: "Drop D" is item 40, "print sheets" sits under "Practice parts", and no preset says "MIDI to tab". | A search box above the list that filters names and descriptions, a "Print sheets" group, and "tab" and "MIDI" in the description of "Whole song → Guitar Pro". | Owner question Q07 | Fixed in 1.2.2 (SS-FIX-AUD-26) |
| AUD-02-09 | First run | Preset names (BuiltInPresets.cs, PresetGuide.cs) | Preset names need explaining ("Split + match + remove duplicates"), mix styles, and three "Split ... separately" presets gave identical output. | Name presets by the result a player wants ("Practice parts of about 16 bars, repeats left out") and merge or explain the near-duplicates. | Owner question Q08 | Fixed in 1.2.2 (SS-FIX-AUD-24) |
| AUD-02-10 | First run | Preset list (MainViewModel.cs ApplyPreset) | Choosing a preset silently throws away the buyer's own changes (a typed letter in the list is enough). | When the current settings are "Custom" with changes, ask once: "Replace your settings with <preset>?" with Save mine first / Replace / Cancel. | SS-FIX-AUD-07 | Fixed in 1.2.2 (SS-FIX-AUD-07) |
| AUD-08-02 | First run | Save folder check (SettingsValidator.cs 38-58, DiskSpace.cs) | A save folder that cannot be used (missing drive, an existing file, invalid characters) passes the checks; Process then fails every song with a raw system message. | Check before Preview and Process: a missing folder on an existing drive is created; a missing drive, a file or invalid characters give "The save folder cannot be used: <reason>. Choose another folder."; "Access is denied" messages name the file. | SS-FIX-AUD-07 | Fixed in 1.2.2 (SS-FIX-AUD-07) |
| AUD-12-07 | First run | Start tab steps 1-4, Browse dialogs, Preview/Process | From the first window to the first result a buyer makes three folder and list decisions and about 11 clicks; at least three can be decided by the app. | Save folder chosen by default, Process as the one main button with Preview optional, sample songs when there are none (AUD-12 7.7 question 2). | Owner question Q02 | Fixed in 1.2.2 (SS-FIX-AUD-26) |
| AUD-13-07 | First run | Songs folder scan (Loading/SourceScanner.cs 56-69, BatchProcessor.cs 335) | Files that are not read are never mentioned (.xml is off by default, hidden files, ~$ files, other types). | Say once in the log and the notice: "Found 13 song files. Not read: 2 .xml files (tick .xml under File types to read them), 1 hidden file, 5 files of other types."; the "No song files were found" text lists the kinds that can be read. | SS-FIX-AUD-02 | Fixed in 1.2.2 (SS-FIX-AUD-02) |
| AUD-01-05 | Results | Demo Preview and Process (ProductInfo.cs 12, BatchProcessor.cs 275-279) | In the Demo, Preview shows all 12 songs "Ready"; Process saves 10 and calls the other 2 "Skipped", as if the app chose to skip them. | In the Demo, Preview marks songs past the limit "Over the Demo limit" and shows the note before the run ("The Demo saves 10 songs per Process. Preview shows all."). | SS-FIX-AUD-06 | Fixed in 1.2.2 (SS-FIX-AUD-06) |
| AUD-01-06, AUD-15-03 | Results | Demo note and Buy button tooltip (BatchProcessor.cs 277-278, MainWindow.xaml 38-41 and 693-704) | The Demo note's web address cannot be clicked and names no price, refund or next step; the Buy tooltip says "a few songs" instead of 10. | The address in the note becomes a clickable link inside the sentence; the note and the tooltip say "10 songs per run" and "USD 17 once, free 1.x updates, 14-day refund" (AUD-15 6.1). A Buy button inside the note waits for Q05. | SS-FIX-AUD-06 (also Q05) | Fixed in 1.2.2 (SS-FIX-AUD-06, SS-FIX-AUD-27) |
| AUD-02-03, AUD-03-08 | Results | Split methods "By repeats", "By empty bars", "By sections", "Equal parts" (SplitRules.cs CutLongParts) | When a method finds nothing to cut at (no repeat signs, no empty bars, too short for N parts) it cuts by the 32-bar limit and says nothing; the result looks like the song's structure. | One note per song: "No repeat signs found: cut by the 32-bar limit." / "This song is too short for 4 parts of at least 4 bars: 2 parts made." | SS-FIX-AUD-03 | Fixed in 1.2.2 (SS-FIX-AUD-03) |
| AUD-02-13, AUD-08-05, AUD-13-03, AUD-13-11 | Results | Failure texts (SongProcessor.cs 78 and 166, Loading/ScoreReader.cs, Midi/MidiFileReader.cs, Loading/NestingGuard.cs, Batch/RunLog.cs) | Failure texts are the file library's sentences ("No compatible importer found for file", "Index was out of range"), some give a wrong reason, none says what to do, and log.txt holds stack traces with developer paths. | One mapping to about eight plain sentences with a next step (empty, not a song file, cut short, damaged, password-protected, unsupported kind of MIDI, in use by another program, too big), one capitalised style without the repeated prefix; the raw text and stack trace go to the problem-logs folder and a "details" column, not into log.txt. | SS-FIX-AUD-02 | Fixed in 1.2.2 (SS-FIX-AUD-02) |
| AUD-02-20, AUD-05-06, AUD-06-07 | Results | Song status (ResultRow.cs, Tracks/TrackListEditor.cs 24, MergeOperation.cs 29, Pitch/PitchPlanner.cs 122-128) | Runs that changed nothing still say a green "Done": no drums to remove, one track to merge, a ukulele the tuning cannot fit ("no 4-string guitar form"). | Status "Done, unchanged" with a grey chip when the only notes say nothing changed; the retune note in plain words ("Ukulele left as it is: Drop D is for 6-string guitars and 4-5-string basses"). | SS-FIX-AUD-05 | Fixed in 1.2.2 (SS-FIX-AUD-05) |
| AUD-03-04 | Results | Part and file names (Splitting/Splitter.cs 114, SectionFinder.cs 199-234) | Part names come from the first bar only: "02 - Section A.gp" holds the markers "Intro" and "Verse", and "A" is not the song's own section A. | Take the name from the marker active at the part's first bar, never invent "Section A" while a marker is active, name a part across sections "Intro + Verse", and use "Part 02" when the song has no markers. | SS-FIX-AUD-03 | Fixed in 1.2.2 (SS-FIX-AUD-03) |
| AUD-03-06 | Results | Split method "Every N bars" (Splitting/EveryNBarsSplit.cs) | A pickup bar counts as a whole bar, so every 8-bar loop starts one bar before the phrase. | A short first bar is counted together with the next bar, shown as "1-9 (pickup + 8)". | SS-FIX-AUD-03 | Fixed in 1.2.2 (SS-FIX-AUD-03) |
| AUD-04-03 | Results | Default preset description and Pattern matching (PresetGuide.cs 24-25, WizardSettings.cs shortest Pattern 2) | "So you practise each riff once" is not literally true: 1-bar repeats stay inside a part, and the same music as .mid keeps twice as many bars as .gp. | Recommended: change only the sentence ("leaves out music that repeats, blocks of 2 bars or more"); changing the matching rule needs the owner's yes. | Owner question Q15 | Fixed in 1.2.2 (SS-FIX-AUD-24) |
| AUD-04-06 | Results | Riff library results (ResultRow.cs 57-62) | The riff library table cannot be read: guitar and bass rows look the same, and 272 of 320 rows are "Skipped". | Put the instrument in the Part column when output is per instrument ("Guitars 3", "Bass 3"). A summary line and a "Hide skipped" box wait for Q03. | SS-FIX-AUD-08 (also Q03) | Fixed in 1.2.2 (SS-FIX-AUD-08, SS-FIX-AUD-27) |
| AUD-05-05 | Results | Track change "Split by pitch" (Tracks/SplitByPitchOperation.cs) | "Split by pitch" writes empty Low or High tracks into the Guitar Pro file. | Do not write a Low or High track without notes, and say so in Notes. | SS-FIX-AUD-13 | Fixed in 1.2.2 (SS-FIX-AUD-13) |
| AUD-06-02 | Results | Unplayable note message (Pitch/StringPlacer.cs 409-411, SongProcessor.cs 245-246) | The message for a note that cannot be played is hard to read ("a string its tied or slid notes cannot share" even for a plain high note) and gives no way out. | Keep the owner rule (the song fails and nothing is written) with a plain sentence and a next step: "Bar 1, Guitar: F6 would be higher than fret 24, the highest the guitar can play. Nothing was written for this song. Try a smaller move or the other direction."; for Nearest say which ways were tried. | SS-FIX-AUD-01 | Fixed in 1.2.2 (SS-FIX-AUD-01) |
| AUD-06-03, AUD-13-04 | Results | Notes column and Log lines (MainWindow.xaml Notes MaxWidth 420, the Log list) | The reason a song failed is cut off in the table (only a hover tooltip shows it) and Log lines run out at the window edge. | Notes wrap to two lines (failed rows in full), Log lines wrap, and the Part cell of a failed song says "(song)". | SS-FIX-AUD-05 | Fixed in 1.2.2 (SS-FIX-AUD-05) |
| AUD-06-04 | Results | Keys tab of the results (MainWindow.xaml 781-803, ViewModels/KeyChoiceRow.cs) | The tied keys are not shown in the row, the drop-down is empty until opened, and "Move chosen songs" is greyed without a reason. | The row says "fits C/Am, F/Dm and G/Em equally"; the choice has the placeholder "Choose the key" (pre-selected from the file's key signature, see AUD-06-01); the greyed button explains itself; the tab stays visible after the move. | SS-FIX-AUD-01 | Fixed in 1.2.2 (SS-FIX-AUD-01) |
| AUD-07-02 | Results | Notation setting "Fit at least 2 bars per line" (WizardSettings.cs 258-260) | On busy music the default sheet has one bar per line (24 bars of 16th notes take 5 pages); the setting that fixes it is off by default, which is an owner decision. | Recommended: switch it on by default (2 pages instead of 5, tab numbers still readable). | Owner question Q14 | Fixed in 1.2.2 (SS-FIX-AUD-23) |
| AUD-07-03 | Results | Sheet heading (Sheets/SheetPdfWriter.cs 27, 110-117) | A long song title is cut off on both sides of the page. | Wrap the title to two lines and shrink it from 16 pt to 11 pt before cutting. | SS-FIX-AUD-14 | Fixed in 1.2.2 (SS-FIX-AUD-14) |
| AUD-08-01, AUD-02-06 | Results | Second Process into the same save folder (PartWriter.cs 30 "Output files already exist", BatchProcessor.cs notice) | A second Process with the default "If file exists = Skip" writes nothing for files with the same name or mixes two presets in one folder; the hint points to a setting on a hidden tab. | The note says where the setting is ("Output tab > If file exists") and the skipped files get their own chip "Already there". A "Run again and replace" button or a question before the run wait for Q05. | SS-FIX-AUD-10 (also Q05) | Fixed in 1.2.2 (SS-FIX-AUD-10, SS-FIX-AUD-27) |
| AUD-10-02 | Results | Song column (MainWindow.xaml 760 MaxWidth 260, ResultRow.cs 85-93) | The Song column shows the folder path first and cuts the song name off, with no "..." and no tooltip; songs in Artist\Album folders all look the same. | Song name first, the full path in a tooltip, an ellipsis in the middle when it is too long. | SS-FIX-AUD-17 | Fixed in 1.2.2 (SS-FIX-AUD-17) |
| AUD-10-03 | Results | Parts table columns (MainWindow.xaml 760-785) | The useful columns are off screen, Notes is mostly empty but wide, and ticking "More columns" adds nothing visible. | New column order and a details strip under the table for the selected row (AUD-12 7.3 C). | Owner question Q03 | Fixed in 1.2.2 (SS-FIX-AUD-27) |
| AUD-10-04 | Results | Table during a run (MainViewModel.Run.cs 204, 266) | During a run the table stays empty and everything appears at the end; on a 2-minute run half the window is blank. | Finished songs are added to the table while the run goes on (in batches about every half second). | SS-FIX-AUD-10 | Fixed in 1.2.2 (SS-FIX-AUD-10) |
| AUD-10-05 | Results | Log tab (MainWindow.xaml.cs 68, MainViewModel.Run.cs 298-303) | The Log tab opens at the top, cuts long lines, has two summary lines, says "Success" where the screen says "Done", and leaves out the songs skipped by the Demo limit. | Scroll to the end when the tab opens and after each run, wrap lines, one summary line, skipped songs with their reason, the report folder as the last line. | SS-FIX-AUD-05 (also Q04) | Fixed in 1.2.2 (SS-FIX-AUD-05, SS-FIX-AUD-27) |
| AUD-10-06, AUD-08-06, AUD-01-18 | Results | "Delete results..." (MainViewModel.cs 331-343, Export/OutputCleaner.cs 16, 50-70) | The question names Guitar Pro and MIDI files but the PDFs go too; after deleting, the old counts stay on screen and the first-run text appears. | "Delete 124 files (Guitar Pro, MIDI, PDF) and the reports ...?" with correct singular and plural; afterwards the card goes back to "No run yet" and the table says "The results were deleted. Press Preview or Process to make them again." Using the Recycle Bin instead is owner question Q25. | SS-FIX-AUD-10 (also Q25) | Fixed in 1.2.2 (SS-FIX-AUD-10) |
| AUD-10-07 | Results | Play row above the table (MainWindow.xaml 729-752) | Play, the strip, the time and the "Playing:" line wrap into two or three loose rows that move when the window width changes; Play has no icon. | A "Now playing" bar fixed at the bottom of the results card and a play icon in each row (AUD-12 7.7 question 3). | Owner question Q03 | Fixed in 1.2.2 (SS-FIX-AUD-27) |
| AUD-13-08 | Results | Written .gp files (Export/ScoreWriters.cs, Loading/ScoreReader.cs RepackUncompressed) | Every .gp the app writes has wrong checksums inside its zip container; 7-Zip and unzip report "bad CRC" on the file the buyer paid for (Guitar Pro itself not tested). | Repack the entries with the .NET zip classes after alphaTab has written them, so every stored checksum is right; the note-by-note check stays as it is. | SS-FIX-AUD-02 | Fixed in 1.2.2 (SS-FIX-AUD-02) |
| AUD-13-09 | Results | MIDI track names (Midi/MidiFileReader.cs AddParts, MidiToAlphaTex.cs) | MIDI tracks come out with identical names ("Keys (track 1)" four times), so the Tracks tab cannot pick one by name. | Use the MIDI track name, else the General MIDI instrument name and the channel ("Electric Bass (finger), channel 3"); the family word stays for the rules. | SS-FIX-AUD-02 | Fixed in 1.2.2 (SS-FIX-AUD-02) |
| AUD-15-02 | Results | Demo note (BatchProcessor.cs 276) | "N of M songs were processed" counts copies, same-music songs and failures as processed. | Count only songs saved. | SS-FIX-AUD-06 | Fixed in 1.2.2 (SS-FIX-AUD-06) |
| AUD-02-05, AUD-09-03, AUD-09-04 | Later use | Watch folder (ViewModels/MainViewModel.Watch.cs, MainViewModel.Run.cs MergeWithLastRun) | Nothing on screen says watching is on: the card shows the previous run, the empty table still says "press Preview", and the counts mix in earlier runs. | While watching: the card title "Watching <folder>", the notice holds the sentence that is now only in the Log, the empty table says "Waiting for new songs ...", table and counts start at 0 and count only this session. A green watching strip waits for Q05. | SS-FIX-AUD-11 (also Q05) | Fixed in 1.2.2 (SS-FIX-AUD-11, SS-FIX-AUD-25) |
| AUD-02-11 | Later use | Saved presets (MainViewModel.cs SavePreset, SettingsStore.cs 94-101, PresetNameWindow.xaml) | Saved presets cannot be renamed or deleted, saving gives no confirmation, and all saved presets share one description. | Rename and Delete for saved presets inside the "Save as preset" window, a "Saved as <name>" line, and a description that lists the main choices ("Every 8 bars, PDF sheets, Drop D"). | SS-FIX-AUD-07 | Fixed in 1.2.2 (SS-FIX-AUD-07) |
| AUD-03-07 | Later use | Split method "Every N beats" (Building/BeatChunker.cs, MainWindow.xaml Split tab) | 3 beats in 4/4 leaves 1-beat parts, held notes silently stop cuts, and the rules the method does not use still look active. | Grey the rules that are not used, with one line why; the last part of a bar joins the part before it by default; the held-note warning goes into the notice. | SS-FIX-AUD-09 | Fixed in 1.2.2 (SS-FIX-AUD-09) |
| AUD-03-09 | Later use | Number boxes on the Split tab and others (MainWindow.xaml 163-215, FieldErrors.cs) | A number that cannot be read (abc, 4.5, empty) is silently ignored: the box shows it, the run uses the last valid value. | Show "Please type a whole number from 1 to 999." and lock Preview and Process until it is fixed, like the range errors. | SS-FIX-AUD-09 | Fixed in 1.2.2 (SS-FIX-AUD-09) |
| AUD-03-10 | Later use | Split tab method list (MainWindow.xaml 143-199) | The number for "Every N bars" sits in a box far below the radio, under another name; "N" is a maths word. | Put the number inside each method's row: "Every [8] bars", "Every [2] beats", "Into [4] equal parts". | Owner question Q10 | Fixed in 1.2.2 (SS-FIX-AUD-28) |
| AUD-04-04, AUD-09-06, AUD-12-04, AUD-10-08, AUD-02-18 | Later use | Words across the window, messages, log and report headers (AUD-12 section 4 lists every place) | One thing, several words: Pattern, repeat, duplicate, copy, same music; save folder and output folder; "Preview" for the plan button and for the strip; Done and Success; Cancel and Stop; a "Duplicates" tab and a "Duplicates" group on the Library tab; practise and practice. | Apply the term table of AUD-12 section 4 in one text pass: "save folder", "repeats" for music inside a song, "copies" for identical files (Library heading "Identical files"), "Done" everywhere, the strip called "Notes", the track change "Copy track", US spelling "practice". | SS-FIX-AUD-20 | Fixed in 1.2.2 (SS-FIX-AUD-20) |
| AUD-04-05 | Later use | Duplicates tab "Remove" (Choices.cs 18-25) | "Remove" has five choices (Off, Whole song, After split, Both, Repeated parts) that need a 330-character tooltip. | Recommended: Off / Repeated bars / Repeated parts / Both, each with a one-line meaning; merging five choices into four needs the owner's yes. | Owner question Q15 | Fixed in 1.2.2 (SS-FIX-AUD-28) |
| AUD-04-08 | Later use | Duplicates tab "Also across songs" tooltip (MainWindow.xaml 284-285) | The tooltip says the other song's files are deleted; the run only does not write them. | "A part that has the same music as a part in another song is not written (the first one is kept)." and the label's own word "Match octaves". | SS-FIX-AUD-20 | Fixed in 1.2.2 (SS-FIX-AUD-20) |
| AUD-04-09, AUD-11-11 | Later use | Greyed controls and buttons (MainWindow.xaml; only five places set ToolTipService.ShowOnDisabled) | Greyed rows and buttons ("Copies to keep", Preview, Process ...) show no tooltip, so they never say why they are off. | Every control that can be greyed shows its tooltip when greyed, with the reason ("Used when Remove is not Off"; Preview and Process: the first settings problem). | SS-FIX-AUD-21 | Fixed in 1.2.2 (SS-FIX-AUD-21) (hover tooltips not verified live) |
| AUD-05-01 | Later use | Tracks tab "Keep tracks" (TrackRule.cs, MainWindow.xaml 296-302) | The tab asks for a track rule in a small language (Guitars, #2-4, "Lead") and never shows the song's tracks; the natural guess "Guitar" is refused. | A list of the first song's tracks as check boxes that fill the rule (owner's yes needed); accepting "guitar", "bass" in any case is done now in SS-FIX-AUD-13. | Owner question Q09 (also SS-FIX-AUD-13) | Fixed in 1.2.2 (SS-FIX-AUD-28, SS-FIX-AUD-13) |
| AUD-05-03 | Later use | Track change card (MainWindow.xaml 322-385) | A track change is two unlabelled drop-downs and a text box; it does not read as a sentence and "Before split / After split" is jargon. | Write the card as a numbered sentence ("1. [Remove] the tracks [Drums]") and show "When" only when the song is cut. | Owner question Q09 | Fixed in 1.2.2 (SS-FIX-AUD-28) |
| AUD-05-04 | Later use | Track families (Music/InstrumentFamilies.cs, Tracks tab hint) | Families come from the instrument sound, not the name, and the tab never says so: a "Bass Guitar" track with a guitar sound counts as a guitar. | Show "Bass Guitar (guitar sound)" in the Tracks column and Notes when name and sound disagree; one hint line "Families come from the instrument sound; the name only decides vocals." | SS-FIX-AUD-13 | Fixed in 1.2.2 (SS-FIX-AUD-13) |
| AUD-06-05 | Later use | Practice speeds on the Output tab (MainWindow.xaml 549-557) | Practice speeds live on the Output tab, not with key and tuning, although the preset group is called "Key, tuning and speed". | A "Speed" section on the Pitch tab (or inside the settings pages of Q01). | Owner question Q11 | Fixed in 1.2.2 (SS-FIX-AUD-28) |
| AUD-07-04 | Later use | PDF sheets presets (SongProcessor.cs 596-620) | The product makes one PDF per part (377 PDFs for 12 songs) and never one sheet book per song. | A new option "One PDF per song (all parts)" next to "PDF sheets", off by default. | Owner question Q13 | Later (SS-FEAT-ONE-PDF) |
| AUD-07-06 | Later use | Notation "Bars per line" (MainWindow.xaml 490-494) | 8 bars per line is accepted and makes tab numbers run into each other, with no hint. | A hint under the box above 4 ("Many bars on a line make small notes. Check one sheet or use 0.") and "0 is best for most songs" in the tooltip. | SS-FIX-AUD-14 | Fixed in 1.2.2 (SS-FIX-AUD-14) |
| AUD-08-03 | Later use | Output tab "File name" (Export/FileNamer.cs 164, SettingsValidator.cs 177-183) | A misspelled file-name variable ({sng}) is accepted and written into hundreds of file names; the box shows no example. | A red line for unknown names ("{sng} is not a name I know. Did you mean {song}?") and one grey example line built from the first song. | SS-FIX-AUD-15 | Fixed in 1.2.2 (SS-FIX-AUD-15) |
| AUD-08-04 | Later use | report.csv (Batch/ReportWriter.cs 15-17, 55-70) | report.csv holds absolute paths, uses other words than the app, and Excel will turn bar ranges like 1-4 into dates (predicted). | Paths relative to the save folder, the app's column words, bars written as "bars 1-4". | SS-FIX-AUD-12 | Fixed in 1.2.2 (SS-FIX-AUD-12) |
| AUD-09-02 | Later use | Watch folder and "If file exists = Skip" (MainViewModel.Watch.cs 10-13, PartWriter.cs 30) | The Watch folder promises "new or changed songs", but a changed song is skipped as "Output files already exist", so an edited tab never updates. | While watching, a song that changed replaces its own earlier files, and the log says "Replaced the files of ...". | SS-FIX-AUD-11 | Fixed in 1.2.2 (SS-FIX-AUD-11) |
| AUD-09-05 | Later use | Exact copies to the Recycle Bin (Batch/LibraryChecks.cs 17-61, Library/ExactCopies.cs) | The first file by path is kept, so "Alpha copy.atex" stays and "Alpha.atex" goes to the Recycle Bin, with no question before Process. | Keep the file with the shortest name, then the oldest, then the first by path; say the rule in the tooltip; ask before moving ("Move 2 identical copies to the Recycle Bin? Kept: Alpha.atex"). Folders left empty stay (nothing of the buyer's is removed beyond the Recycle Bin rule). | SS-FIX-AUD-12 | Fixed in 1.2.2 (SS-FIX-AUD-12) |
| AUD-09-07 | Later use | catalog.csv and catalog.html (Library/CatalogWriter.cs) | Excel will show Length 3:12 as a time of day (predicted), "Exact copy of" is empty in Keep mode, and the HTML page is a plain table with no search. | Length in seconds next to the text, "Exact copy of" always filled, a search box and sort arrows in catalog.html (a report file, not the app window). | SS-FIX-AUD-12 | Fixed in 1.2.2 (SS-FIX-AUD-12) |
| AUD-11-01 | Later use | Help > Support (MainViewModel.Help.cs 9-16, TextWindow.xaml) | Support is a dead end: two web addresses as text that cannot be clicked, wording for people who "bought", no copy button. | A small Support page with two link buttons, three bullets of what to send, the details with a Copy button, and "Write to me through the page where you got ScoreShaper" (AUD-12 7.3 E). A support e-mail is part of Q20. | Owner question Q06 (also Q20) | Fixed in 1.2.2 (SS-FIX-AUD-29, SS-FIX-AUD-22) |
| AUD-11-02 | Later use | User guide pictures (docs/manual/guide.md 7, release/make-manual.ps1) | The guide's only picture shows version 1.2.0, is shrunk until its text cannot be read, has a typo ("Chrous"), and the ten tutorials have none. | Cropped pictures at full size next to the steps that name them, each with alt text and a link to the full picture, and a make-manual.ps1 check that fails when a picture is older than the version. The pictures are taken from 1.2.2 in SS-AUD-REL (generated demo songs only). | SS-FIX-AUD-04 | Fixed in 1.2.2 (SS-FIX-AUD-04) |
| AUD-11-03 | Later use | User guide contents and questions (make-manual.ps1, guide.md 219-237) | An answer cannot be found in a minute: the tutorials are not in the contents, there is no way back to the contents, and the questions buyers ask first are missing. | Tutorials as a second contents level, a "Contents" link at each chapter, five more questions (why Failed, Demo 12 against 10, why .xml is ignored, why Retune or C/Am refuses songs, "Same music as Part 9"), one "Which song files can I use?" table and a "Demo and Full" paragraph. | SS-FIX-AUD-04 | Fixed in 1.2.2 (SS-FIX-AUD-04) |
| AUD-11-04 | Later use | Third-party notices (release/THIRD-PARTY-NOTICES.txt) | The notices leave out parts that ship in the exe: CommunityToolkit.Mvvm, AlphaSkia and the .NET runtime with WPF. | Add their entries (licence texts from the packages) and a make-release.ps1 check that every package in packages.lock.json is named. | SS-FIX-AUD-19 | Fixed in 1.2.2 (SS-FIX-AUD-19) |
| AUD-11-05, AUD-03-13 | Later use | Tooltips and setting labels (MainWindow.xaml, rows listed in AUD-11 section 3.6) | Tooltips and labels use program words (Pattern, quarter beats, repeat block, Snap range, Similarity, Short last part) and 20 tooltips are longer than 120 characters. | Plain words (examples in AUD-11-05 and AUD-03-13), every tooltip one sentence of at most 120 characters with the rest in the guide's settings reference; labels stay 1 to 3 words. | SS-FIX-AUD-20 | Fixed in 1.2.2 (SS-FIX-AUD-20) |
| AUD-14-09 | Later use | Release habit (MAINTAINING.md, make-release.ps1 31-44) | Every new exe build restarts Windows' trust count for the file, so changing the exe for text-only fixes costs trust. | One rule in MAINTAINING.md: change the exe only when needed and bundle fixes into one release. (Help texts are built into the exe, so 1.2.2 changes it anyway.) | SS-FIX-AUD-19 | Fixed in 1.2.2 (SS-FIX-AUD-19) |

### Low (77)

| IDs | Stage | Place | Problem | Proposed fix | Goes to | Status |
|---|---|---|---|---|---|---|
| AUD-15-05, SALE-L7, SALE-L9 | Store page | Gumroad demo page | The link text to the full product is split ("…/l/scoreshape" plus a loose "r") and the demo is priced in EUR with a suggested EUR 2 while the full version is in USD. | OWNER-STEPS.md SS-SALE-02 step 7 (USD, no suggested price) and retype the link text. | Owner checklist | Owner step (OWNER-STEPS item 8) |
| SALE-L1 | Store page | itch.io page | No GIF under the top section. | OWNER-STEPS.md SS-0-ITCH step 5. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| SALE-L10 | Store page | YouTube page | No tags, chapters or captions. | Tags in SS-1-VIDEO step 3.5; chapters and captions optional. | Owner checklist | Owner step (OWNER-STEPS item 15) |
| SALE-L11 | Store page | YouTube page | No direct link to the free demo in the description. | Add the demo page link in SS-1-VIDEO step 3. | Owner checklist | Owner step (OWNER-STEPS item 15) |
| SALE-L2, SALE-L5 | Store page | itch.io and Gumroad paid page | No line says that one developer made it and answers every comment. | OWNER-STEPS.md SS-SALE-02 step 3. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| SALE-L3 | Store page | itch.io page | The SHA-256 of the zip is not on the page. | Comes with the install text (SS-0-ITCH step 7), with the 1.2.2 value after the upload. | Owner checklist | Owner step (OWNER-STEPS item 4) |
| SALE-L6 | Store page | Gumroad paid page | The search snippet starts with a web address ("Try the free demo first: https://..."). | Optional: move the demo line below the first heading. | Owner checklist | Owner step (OWNER-STEPS item 14) |
| SALE-L8 | Store page | Gumroad demo page | The first cover is the old one without the sheet. | OWNER-STEPS.md SS-SALE-02 step 8. | Owner checklist | Owner step (OWNER-STEPS item 1) |
| AUD-01-15, AUD-04-15, AUD-05-13, AUD-06-15, AUD-12-09 | First start | Hint and caption text (App.xaml 63-73 Hint and Caption styles) | Hints and captions are light grey (3.1 to 3.3:1; WCAG AA asks 4.5:1), disabled labels 1.7:1. | Hints and captions in a darker colour of the current theme that measures at least 4.5:1, disabled text one step darker. The strip's note colours are fixed with AUD-10-15. | SS-FIX-AUD-21 | Fixed in 1.2.2 (SS-FIX-AUD-21) |
| AUD-01-16 | First start | Header Buy button (MainWindow.xaml 38-41) | In the Demo two buttons are blue; on the first window the Buy button is the only blue one, so it draws the eye before the first step. | Buy becomes a normal (outlined) button; Process stays the one blue button. | SS-FIX-AUD-06 | Fixed in 1.2.2 (SS-FIX-AUD-06) |
| AUD-01-17, AUD-12-10 | First start | Settings tab strip (MainWindow.xaml 64-69) | A tab strip with one tab before "Show all settings"; eight headers fill the column after it. | Hide the strip while only one page exists, or the navigation list of the redesign. | Owner question Q01 | Fixed in 1.2.2 (SS-FIX-AUD-28) |
| AUD-12-12 | First start | Header (MainWindow.xaml 21-38) | Help is a text button with a typed arrow ("Help ▾"). | Icon buttons for Help and All settings (AUD-12 7.3 A). | Owner question Q01 | Fixed in 1.2.2 (SS-FIX-AUD-26) |
| AUD-02-16, AUD-13-12 | First run | File types (MainWindow.xaml 82-94) | The labels mix extensions and names; ".gp5" never says "Guitar Pro 5"; the "none ticked" message appears only once a save folder is chosen. | "Guitar Pro 7-8 (.gp)", "Guitar Pro 6 (.gpx)" ... "MIDI (.mid, .midi)", "MusicXML (.musicxml, .mxl)", "MusicXML as .xml", "Capella (.capx)", "alphaTex (.atex)" in the current boxes; the none-ticked check runs without a save folder. | SS-FIX-AUD-20 | Fixed in 1.2.2 (SS-FIX-AUD-20) |
| AUD-13-13 | First run | Formats that cannot be read (WizardSettings.cs 66-77) | .cap, .rmi, .ptb, .tg and .mscz get no answer. | Name the kinds that can be read in the "No song files were found" text (with AUD-13-07) and read RIFF-wrapped MIDI (.rmi) by skipping its 20-byte header. | SS-FIX-AUD-02 | Fixed in 1.2.2 (SS-FIX-AUD-02) |
| AUD-02-14 | Results | Results after a settings change (MainViewModel.Run.cs) | Old results stay on screen after the folder or preset changes. | Grey the table with "These results are from the earlier settings" as soon as a setting changes. | SS-FIX-AUD-10 | Fixed in 1.2.2 (SS-FIX-AUD-10) |
| AUD-02-15 | Results | Count chips (MainWindow.xaml 679-684) | "Skipped" means four things (Demo limit, same music, already there, no matching track), and the chips count songs while the table lists parts. | Separate chip words for the reasons and "songs" on the chips. | SS-FIX-AUD-10 | Fixed in 1.2.2 (SS-FIX-AUD-10) |
| AUD-02-17 | Results | Empty-folder result | The notice says no songs were found while the table says "Nothing here yet ... choose your songs folder" and the chips show 0. | The table's empty text repeats the notice and the chips hide when no song was found. | SS-FIX-AUD-10 | Fixed in 1.2.2 (SS-FIX-AUD-10) |
| AUD-02-19 | Results | "Library catalog only" result (PresetGuide.cs 73-74) | The run does not say where the catalog is (two folders down inside _reports). | An "Open the catalog" button in the notice (needs the notice style of Q05). | Owner question Q05 | Fixed in 1.2.2 (SS-FIX-AUD-27) |
| AUD-03-11 | Results | Part numbers (Splitter.cs, FileNamer.cs) | Part numbers have gaps when repeats are dropped (files 09, 11 ...). | Number only the files that are written and keep the original bars in the table. | SS-FIX-AUD-09 | Fixed in 1.2.2 (SS-FIX-AUD-09) |
| AUD-04-13 | Results | Left-out text (DuplicateRemover.cs) | The left-out text is long: six clauses for one part. | Merge equal clauses: "bars 5-24 left out (5 copies of bars 1-4)". | SS-FIX-AUD-08 | Fixed in 1.2.2 (SS-FIX-AUD-08) |
| AUD-04-14 | Results | Skipped part text (SongProcessor.cs 395, 405; LibraryChecks.cs 111, 169) | "Same music as X01 song one.atex · Part 1" does not say where the kept music is. | Name the kept file ("saved as X01 song one - 01 - Section A.gp"). | SS-FIX-AUD-08 | Fixed in 1.2.2 (SS-FIX-AUD-08) |
| AUD-05-09 | Results | Track names after Split by pitch and Duplicate (NoteRefretter.cs, SplitByPitchOperation.cs, DuplicateOperation.cs) | Different tracks get the same names ("Guitar (copy)" four times). | Number repeated names ("Guitar 1 (Low)", "Guitar 2 (Low)"). | SS-FIX-AUD-13 | Fixed in 1.2.2 (SS-FIX-AUD-13) |
| AUD-05-10 | Results | File names with "File per track" and no track folder (FileNamer.cs) | The files are numbered (2), (3), (4) and do not name the track. | Add the track name to the file name when files are per track or family and no track folder is used. | SS-FIX-AUD-15 | Fixed in 1.2.2 (SS-FIX-AUD-15) |
| AUD-06-08 | Results | Key column after "Move chosen songs" (ResultRow.cs) | The cell keeps the old tie in front of the arrow ("C/Am \| F/Dm \| G/Em -> A/F#m"). | Show the chosen key before the arrow; a tied song moved by semitones shows "(key unclear)". | SS-FIX-AUD-01 | Fixed in 1.2.2 (SS-FIX-AUD-01) |
| AUD-06-09 | Results | Change note (SongProcessor.cs 285) | "Moved +1 semitones". | "Moved up 1 semitone" / "Moved down 5 semitones". | SS-FIX-AUD-01 | Fixed in 1.2.2 (SS-FIX-AUD-01) |
| AUD-06-10 | Results | Songs already in the target key or tuning (PitchPlanner.cs 45-60) | They say nothing, so the buyer cannot tell whether they were looked at. | "Already in C/Am" / "Already in standard tuning" in Notes. | SS-FIX-AUD-01 | Fixed in 1.2.2 (SS-FIX-AUD-01) |
| AUD-06-11 | Results | Tuning names for 7- and 8-string guitars (Pitch/Tunings.cs 61-100) | "Drop D" on a 7-string is reported as "Drop A", "Drop C" on an 8-string as "Drop D". | Keep the buyer's wording and add the low string ("Drop C (8-string: low D)"). | SS-FIX-AUD-01 | Fixed in 1.2.2 (SS-FIX-AUD-01) |
| AUD-06-14 | Results | Speed files in the results (ResultRow.cs) | The results never show the tempo of a speed file. | Show the BPM in "New files" ("(70%) = 70 BPM"). | SS-FIX-AUD-10 | Fixed in 1.2.2 (SS-FIX-AUD-10) |
| AUD-07-10 | Results | Drum staff on sheets (Sheets/SheetRenderer.cs) | The drum staff shows a treble clef (seen with generated songs). | Use the neutral clef for drum staves on sheets. | SS-FIX-AUD-14 | Fixed in 1.2.2 (SS-FIX-AUD-14) |
| AUD-07-11 | Results | Printed key line (SongProcessor.cs 512-538 SheetHeadingFor) | The printed "Key" is the app's guess and can differ from the file's key signature. | Print the found key, mark it "(found from the notes)" when it differs from the signature, and leave it out for a tie (rule of AUD-06-01). | SS-FIX-AUD-01 | Fixed in 1.2.2 (SS-FIX-AUD-01) |
| AUD-10-10 | Results | Play messages (MainViewModel.Play.cs 66, PartPlayer.cs 24) | A Play problem shows twice and is cut off; Play stays on for a missing file. | One message place with trimmed text; Play greyed when the part's file is missing. | SS-FIX-AUD-17 | Fixed in 1.2.2 (SS-FIX-AUD-17) |
| AUD-10-11 | Results | Play while selecting another part (MainViewModel.Play.cs 42-44, MainViewModel.Preview.cs 176-180) | The strip shows one part while another one sounds; after Stop the next Play starts where it stopped. | Selecting another row switches the sound; after Stop the line goes back to 0:00 unless the buyer moved it. | SS-FIX-AUD-17 | Fixed in 1.2.2 (SS-FIX-AUD-17) |
| AUD-10-12 | Results | After a Preview (MainViewModel.Run.cs 221) | Preview and Process results look the same; nothing says nothing was written. | After a Preview the notice says "This is the plan. Nothing was written. Press Process to make the files." A Process button inside it waits for Q05. | SS-FIX-AUD-10 (also Q05) | Fixed in 1.2.2 (SS-FIX-AUD-10, SS-FIX-AUD-27) |
| AUD-10-13 | Results | Progress card (MainWindow.xaml 660-691) | "12 / 12" has no unit, the bar is a 2-px line, chips count songs while the table counts parts. | "Song 15 of 40", the normal progress bar height of the theme, "60 parts from 12 songs" after a run, unit words on the chips. | SS-FIX-AUD-10 | Fixed in 1.2.2 (SS-FIX-AUD-10) |
| AUD-10-14 | Results | "Show only failed" with nothing failed | The table goes blank with no message. | "No failed parts." in the empty table and a count on the box. | SS-FIX-AUD-10 | Fixed in 1.2.2 (SS-FIX-AUD-10) |
| AUD-10-15 | Results | Preview strip (MainWindow.xaml 738-749, PartPreview.cs) | The strip is small, has no legend, does not say it can be dragged; the lightest note colour is 2.8:1. | Track names per colour in the tooltip, a hand cursor, the hint "Click to jump" at 4.5:1, darker note colours. A wider strip comes with Q03. | SS-FIX-AUD-17 (also Q03) | Fixed in 1.2.2 (SS-FIX-AUD-17, SS-FIX-AUD-27) |
| AUD-10-18 | Results | Table density (MainWindow.xaml 755-758) | 32-px rows and the song name repeated on every part row: 60 lines for 12 songs. | Rows grouped by song with an expander, 28-px rows (AUD-12 7.3 C). | Owner question Q03 | Fixed in 1.2.2 (SS-FIX-AUD-27) |
| AUD-12-13 | Results | Notices (App.xaml 76-102: ErrorText, ProblemPanel, NoticePanel) | Notices come in four looks (red text, pink panel, yellow panel, old message boxes), none with an icon or an action. | One notice style with icon, sentence and an optional button (AUD-12 7.2). | Owner question Q05 | Fixed in 1.2.2 (SS-FIX-AUD-25) |
| AUD-12-14 | Results | File names (Export/FileNamer.cs 33) | Long song names are shortened to 60 characters without a note. | Add the row note "File name shortened to fit". | SS-FIX-AUD-15 | Fixed in 1.2.2 (SS-FIX-AUD-15) |
| AUD-13-10 | Results | Impossible notes in a readable file (Loading/ScoreReader.cs, Validation/OutputValidator.cs) | Fret 99 on a 6-string guitar is written to the .gp without a word. | Warn when a fret is above the track's fret count or a pitch is outside 0-127. | SS-FIX-AUD-02 | Fixed in 1.2.2 (SS-FIX-AUD-02) |
| AUD-01-14 | Later use | Quick start and What's new windows (TextWindow.xaml, HelpTexts.cs) | Hard-wrapped monospace text with single words alone on a line. | Formatted pages with headings and a normal font (AUD-12 7.3 E). | Owner question Q06 | Fixed in 1.2.2 (SS-FIX-AUD-29) |
| AUD-01-21 | Later use | "Something went wrong" box (App.xaml.cs 39, 43) | It shows the raw system message. | A fixed sentence: "ScoreShaper hit a problem. Nothing in your songs was changed. The details are in <folder>."; the raw text only in the log. | SS-FIX-AUD-18 | Fixed in 1.2.2 (SS-FIX-AUD-18) |
| AUD-01-22, AUD-10-17 | Later use | Questions (Dialogs.cs 46-62) | The Delete and close-during-run questions are old message boxes with Yes and No, beside the new-look windows. | One dialog style with a verb button ("Delete 18 files") and Cancel, Esc closes (AUD-12 7.3 E). | Owner question Q06 | Fixed in 1.2.2 (SS-FIX-AUD-29) |
| AUD-03-12 | Later use | Split tab "By repeats" with "Write out repeats" | Ticking "Write out repeats" greys the chosen "By repeats", so no method looks selected. | Switch to "Every N bars" with a short note when the conflicting tick is set. | SS-FIX-AUD-09 | Fixed in 1.2.2 (SS-FIX-AUD-09) |
| AUD-04-10 | Later use | Duplicates tab "Shortest Pattern" tooltip | The tooltip does not say what 2 means for one-bar riffs. | Add "2 = repeats of 2 bars or more count; use 1 for one-bar riffs". | SS-FIX-AUD-20 | Fixed in 1.2.2 (SS-FIX-AUD-20) |
| AUD-04-11 | Later use | Duplicates tab "Match across tracks" (Patterns column) | The Patterns column does not show what the tooltip promises; the same ID means different music on each track. | Show one ID per track or drop the toggle from view; the rule needs the owner's confirmation. | Owner question Q15 | Fixed in 1.2.2 (SS-FIX-AUD-28) |
| AUD-04-12 | Later use | Output folders ("Folder per instrument first" with "Folder per track") | The instrument appears twice in the path (Bass\...\Bass\...). | Leave out the second instrument folder. | SS-FIX-AUD-15 | Fixed in 1.2.2 (SS-FIX-AUD-15) |
| AUD-04-16 | Later use | Duplicates tab Similarity slider (MainWindow.xaml 247-254) | The slider has no marks, and "Matching" and "Compare" both mean "what counts as the same". | Tick marks at 50, 75 and 100, one grey line "100 % = exactly the same notes", one name. | SS-FIX-AUD-20 | Fixed in 1.2.2 (SS-FIX-AUD-20) |
| AUD-05-08 | Later use | Tracks tab "Analyze tracks" (MainWindow.xaml 303-312) | "Analyze tracks" is jargon and "Custom tracks" is greyed without a reason. | "Look for repeats in" with "The saved tracks / All tracks / These tracks"; the tooltip shows on the greyed row. | SS-FIX-AUD-20 | Fixed in 1.2.2 (SS-FIX-AUD-20) |
| AUD-05-11 | Later use | Tracks tab "Track changes" empty state | The empty area explains nothing. | A grey line: "None yet. Examples: take out the drums, merge two guitar tracks, put vocals first." | SS-FIX-AUD-13 | Fixed in 1.2.2 (SS-FIX-AUD-13) |
| AUD-05-12 | Later use | Track change card buttons (MainWindow.xaml 333-341) | Up, Down and Delete are words, and Delete has no undo. | Icon buttons (Segoe Fluent Icons) in the same place, with the existing tooltips and names. | SS-FIX-AUD-13 | Fixed in 1.2.2 (SS-FIX-AUD-13) |
| AUD-05-14 | Later use | Track change card at the minimum window size | The card's buttons wrap to a second line at 1000x660 (predicted). | Check at the minimum size together with the clipping fix. | SS-FIX-AUD-16 | Fixed in 1.2.2 (SS-FIX-AUD-16) |
| AUD-05-15 | Later use | Tracks tab "Keep tracks" tooltip | The tooltip does not say that an empty box means every track. | Tooltip: "Empty or All = every track." | SS-FIX-AUD-13 | Fixed in 1.2.2 (SS-FIX-AUD-13) |
| AUD-06-12 | Later use | Pitch tab labels (MainWindow.xaml 400-448) | Heading "Transpose" and row "Transpose"; greyed "Retune tracks" shows a value and no reason. | Rename the row "Mode"; the tooltip shows on the greyed row. | SS-FIX-AUD-20 | Fixed in 1.2.2 (SS-FIX-AUD-20) |
| AUD-06-13 | Later use | Keys chosen on the Keys tab (SettingsViewModel.Library.cs 145-158) | A chosen key is saved and applied silently to the same song in later runs, also after the file changed (from code). | Notes say "key chosen earlier: G/Em", and the choice is forgotten when the song file changes. | SS-FIX-AUD-01 | Fixed in 1.2.2 (SS-FIX-AUD-01) |
| AUD-07-07 | Later use | Notation tab greyed block (MainWindow.xaml 471-474) | Ten sheet controls are greyed without a reason and the hint points to the Output tab. | One line above the block: "Tick PDF sheets to change these."; one place per setting is part of Q12. | SS-FIX-AUD-14 (also Q12) | Fixed in 1.2.2 (SS-FIX-AUD-14, SS-FIX-AUD-28) |
| AUD-07-08 | Later use | Notation tab words (MainWindow.xaml 481-507) | "Staves", "Tidy rests", "Hide empty voices", "Close small gaps" are engraver words. | "Show", "Simplify rests", "Hide extra voice", "Join tiny rests (MIDI files)", one-sentence tooltips. | SS-FIX-AUD-14 | Fixed in 1.2.2 (SS-FIX-AUD-14) |
| AUD-07-09 | Later use | Notation tab "Keep in files" hint | Turning off chords, sections or dynamics also removes them from the printed sheet; the tab does not say so. | Add "(also on the printed sheets)" to the hint. | SS-FIX-AUD-14 | Fixed in 1.2.2 (SS-FIX-AUD-14) |
| AUD-07-12 | Later use | Notation tab layout (MainWindow.xaml 456-514) | The last settings are below the fold; five rarely used controls take room. | Put the five rarely used ones in an "Advanced" group and keep "PDF sheets" in one place. | Owner question Q12 | Fixed in 1.2.2 (SS-FIX-AUD-28) |
| AUD-07-13 | Later use | Notation tab hint lines (MainWindow.xaml 459-472) | A 25-word grey paragraph before the first control, worded like an internal note. | Two short lines: "Notes, tuning and tempo are always kept." / "Sheets are tidied for reading; your files and every note stay as they are." | SS-FIX-AUD-14 | Fixed in 1.2.2 (SS-FIX-AUD-14) |
| AUD-08-07 | Later use | Speed file names (PartWriter.cs 22-27 NameSuffix) | The full-speed file sorts after its (70%) sibling in Explorer. | Name the full-speed file "(100%)" when other speeds exist. The default name pattern stays (a file taken out of its folder keeps the song name). | SS-FIX-AUD-15 | Fixed in 1.2.2 (SS-FIX-AUD-15) |
| AUD-08-08, AUD-09-14 | Later use | Report folders (Batch/ReportWriter.cs 23-27, MainViewModel.Watch.cs 97-103) | Every run and every Watch batch makes its own report folder; "Open results" never opens the newest report. | One report folder per Watch session (appended); the last Log line "Report saved in <folder>" opens it. An "Open last report" button waits for Q05. | SS-FIX-AUD-11 (also Q05) | Fixed in 1.2.2 (SS-FIX-AUD-11, SS-FIX-AUD-25) |
| AUD-08-09 | Later use | Output tab words (MainWindow.xaml 522-562) | "Folder per instrument first", "Multi-core"; the default "Guitar Pro + MIDI" makes two files per part and no description says so. | "Instrument folders (Guitars, Bass...)", "Use all processor cores", and the preset descriptions say "Guitar Pro and MIDI". | SS-FIX-AUD-15 | Fixed in 1.2.2 (SS-FIX-AUD-15) |
| AUD-09-08 | Later use | Library filter "Tunings" (Library/SongFilter.cs) | A tuning typed wrong ("Dorp D") matches nothing and nothing says it is not a known tuning. | One notice line: "No song has the tuning "Dorp D". Tunings found in your songs: Standard, Drop D, Eb standard." A suggestion list is part of Q16. | SS-FIX-AUD-12 (also Q16) | Fixed in 1.2.2 (SS-FIX-AUD-12, SS-FIX-AUD-28) |
| AUD-09-09 | Later use | Library level and key filters (SettingsValidator.cs 159-176) | "Empty or 0 = any" works for tempo only, levels reject 0, the key box rejects "C-Am" (the form file names use), and the level tooltip is a formula. | Accept 0 and empty for levels and "C-Am" as "C/Am"; tooltip "1 = easy, 10 = hard. The catalog shows every song's level." | SS-FIX-AUD-12 | Fixed in 1.2.2 (SS-FIX-AUD-12) |
| AUD-09-10 | Later use | Catalog with filters (CatalogWriter.cs 25-30) | With filters on, the catalog lists every song and marks left-out ones "Skipped" without why. | Status with the reason ("Skipped - tuning filter"). | SS-FIX-AUD-12 | Fixed in 1.2.2 (SS-FIX-AUD-12) |
| AUD-09-11 | Later use | "Skip same music" (LibraryChecks.cs 97-110) | The song's files are written and then deleted in the same run. | Decide "same music" before writing. | SS-FIX-AUD-12 | Fixed in 1.2.2 (SS-FIX-AUD-12) |
| AUD-09-12 | Later use | Closing while watching (MainViewModel.Watch.cs 106-113) | Closing the window ends watching silently. | A question when closing while watching ("Watching is on. Closing stops it. Close?") and the Watch button tooltip says it works while the window is open. | SS-FIX-AUD-11 | Fixed in 1.2.2 (SS-FIX-AUD-11) |
| AUD-11-06 | Later use | About window (AboutWindow.xaml) | No product page, no support link, no Demo line. | Two link buttons and, in the Demo, a line with a Buy link (AUD-11 5.1 style). | Owner question Q06 | Fixed in 1.2.2 (SS-FIX-AUD-29) |
| AUD-11-07 | Later use | Support details (HelpTexts.cs 73-76) | The details say "Microsoft Windows NT 10.0.26300.0" for Windows 11. | Write "Windows 11 (build 26300)" (build 22000 or higher = 11). A Copy button comes with Q06. | SS-FIX-AUD-18 (also Q06) | Fixed in 1.2.2 (SS-FIX-AUD-18, SS-FIX-AUD-29) |
| AUD-11-08 | Later use | Help error texts (Dialogs.cs 74, MainViewModel.Help.cs 44-49, AboutWindow.xaml.cs 18) | "Open problem logs" names the output folder in its error, a busy clipboard ends in "Something went wrong", and an empty logs folder opens without a word. | Name the right folder, catch the clipboard error ("Could not copy; select the text instead"), say "No problems have been logged" when the folder is empty. | SS-FIX-AUD-18 | Fixed in 1.2.2 (SS-FIX-AUD-18) |
| AUD-11-09 | Later use | Help menu (MainWindow.xaml 26-34) | No menu entry for the product page or (in the Demo) for buying. | Add "Product page" and, in the Demo, "Buy the full version". | SS-FIX-AUD-18 | Fixed in 1.2.2 (SS-FIX-AUD-18) |
| AUD-11-10 | Later use | Repeated tooltips (MainWindow.xaml 80/81, 599/604, 610/616, 102) | Lowest and highest boxes share one tooltip, the level tooltip is a formula, "Ready-made jobs" instead of "preset". | One tooltip per box ("Lowest tempo to process (BPM)" ...), the level tooltip in words, "preset" everywhere. | SS-FIX-AUD-20 | Fixed in 1.2.2 (SS-FIX-AUD-20) |
| AUD-11-13, AUD-01-20 | Later use | QUICK-START.txt 25 and 64-65, guide.md 13-14, 67-68, 225 | The texts disagree with the program: an ASCII arrow in "Whole song -> MIDI", 1,162 against 1,163 songs, a command-line tool "available on request" that is not in the zip. | Use the preset's own arrow, one number, and delete the command-line sentences (the tool is not shipped). | SS-FIX-AUD-04 | Fixed in 1.2.2 (SS-FIX-AUD-04) |
| AUD-11-14 | Later use | release/CHANGELOG.txt 3, make-release.ps1 | If the changelog still says "(unreleased)", the shipped app shows it under What's new. | make-release.ps1 stops when CHANGELOG.txt contains "(unreleased)". The text-window look is part of Q06. | SS-FIX-AUD-19 (also Q06) | Fixed in 1.2.2 (SS-FIX-AUD-19, SS-FIX-AUD-29) |
| AUD-11-15 | Later use | Support text (MainViewModel.Help.cs 15, QUICK-START.txt 37 and 69, guide.md 242) | Support asks for "the log.txt from the _reports folder" without saying which one. | "the newest folder inside _reports (its name is the date and time), file log.txt" in the app's Support text. | SS-FIX-AUD-18 | Fixed in 1.2.2 (SS-FIX-AUD-18) |
| AUD-12-11 | Later use | Settings forms (App.xaml 41-61, all tabs) | Fields of unequal widths, long unlabelled blocks, and "PDF sheets" in two places. | Settings-card rows with a live "Result" sentence per page (AUD-12 7.3 D). | Owner question Q01 | Fixed in 1.2.2 (SS-FIX-AUD-28) |

### Info (81): no change needed

These record what works, what was not tested, or owner rules that were kept. One of them needs an owner test and is in the checklist.

- **SALE-I1**: itch.io cover is the new one. Status: No change needed (Info).
- **SALE-I10**: Gumroad demo page name states the limit. Status: No change needed (Info).
- **SALE-I11**: Gumroad demo download is one zip of 65 MB. Status: No change needed (Info).
- **SALE-I12**: YouTube: 59 s, 8 views on 2026-11-20. Status: No change needed (Info).
- **SALE-I2**: itch.io title is searchable; price shows USD 17 or more. Status: No change needed (Info).
- **SALE-I3**: The YouTube demo is on the itch.io page. Status: No change needed (Info).
- **SALE-I4**: itch.io tags, category, platform and AI disclosure are right. Status: No change needed (Info).
- **SALE-I5**: itch.io files: full and demo, both 1.2.1. Status: No change needed (Info).
- **SALE-I6**: No itch.io comments yet. Status: No change needed (Info).
- **SALE-I7**: The itch.io checkout page could not be read (429). Status: No change needed (Info).
- **SALE-I8**: Gumroad paid page: price, refund label, details, SHA-256, FAQ present. Status: No change needed (Info).
- **SALE-I9**: Gumroad: 0 ratings, sales count hidden. Status: No change needed (Info).
- **AUD-14-12**: The itch.io app may start the program without the Windows box (not measured). Owner test of 10 minutes in the checklist; if it works, one sentence on the itch.io page. (Owner checklist.) Status: Owner step (OWNER-STEPS item 12).
- **AUD-01-23**: Start time is fast: median 1.88 s for Demo and Full. Status: No change needed (Info).
- **AUD-01-24**: Nothing is installed; only settings.json and native libraries in %TEMP% stay behind. Status: No change needed (Info).
- **AUD-01-25**: Name, version and file properties are consistent. Status: No change needed (Info).
- **AUD-01-26**: Owner rules seen by a buyer: the Start tab shows four numbered headings ("4. Go" is a hint); see Q01. Status: No change needed (Info).
- **AUD-01-27**: What is good on the first window (step titles, defaults, fast Preview and Process, Fluent look). Status: No change needed (Info).
- **AUD-01-28**: "Save as preset" box works; its example could be grey hint text (part of Q06's style). Status: No change needed (Info).
- **AUD-02-21**: First-window findings of AUD-01 seen again (no new problem). Status: No change needed (Info).
- **AUD-02-22**: Owner rules seen by a buyer: "Move every song to C/Am" is clear; the Demo lists the same 42 presets. Status: No change needed (Info).
- **AUD-02-23**: All 42 presets ran without a failed song; descriptions are plain. Status: No change needed (Info).
- **AUD-03-15**: Written parts read back are right in bars, meters, tempos, markers and tracks. Status: No change needed (Info).
- **AUD-03-16**: Split tab labels keep the 1-3 word rule. Status: No change needed (Info).
- **AUD-03-17**: Split tab is the same in Demo and Full. Status: No change needed (Info).
- **AUD-04-18**: Every left-out bar and kept riff matched an independent count. Status: No change needed (Info).
- **AUD-04-19**: Duplicates, Tracks and Pitch tabs are identical in Demo and Full. Status: No change needed (Info).
- **AUD-04-20**: Keyboard order of the Duplicates tab follows the picture. Status: No change needed (Info).
- **AUD-04-21**: Owner rules kept: the Duplicates tab never deletes a song. Status: No change needed (Info).
- **AUD-04-22**: Same results from .atex, .gp and .mid except AUD-04-03. Status: No change needed (Info).
- **AUD-04-23**: What is good: specific tooltips, re-run protection. Status: No change needed (Info).
- **AUD-05-16**: Every track operation and the six track presets work. Status: No change needed (Info).
- **AUD-05-17**: Invalid and empty track rules give plain messages; accents and Greek names are kept. Status: No change needed (Info).
- **AUD-05-18**: Tracks tab tooltips and Tab order are fine. Status: No change needed (Info).
- **AUD-05-19**: Tracks tab is the same in Demo and Full. Status: No change needed (Info).
- **AUD-05-20**: Owner rules kept (vocals rule, families by sound). Status: No change needed (Info).
- **AUD-05-21**: What is good: plain Skipped messages; merged and split tracks keep every note. Status: No change needed (Info).
- **AUD-06-16**: Every transpose, move and retune was exact note by note. Status: No change needed (Info).
- **AUD-06-17**: Owner rules kept: C/Am naming, unplayable note fails the song (ties: AUD-06-01). Status: No change needed (Info).
- **AUD-06-18**: Direction "Nearest" behaves as described. Status: No change needed (Info).
- **AUD-06-19**: Pitch and Keys tabs are the same in Demo and Full. Status: No change needed (Info).
- **AUD-06-20**: Same keys from .atex, .gp and .mid except the ties. Status: No change needed (Info).
- **AUD-06-21**: Pitch tab tooltips and keyboard are fine. Status: No change needed (Info).
- **AUD-06-22**: What is good: every changed song is checked note by note, and the claim is true. Status: No change needed (Info).
- **AUD-07-14**: Sheets are drawn correctly (sizes, tuning box, chords, rests, page numbers). Status: No change needed (Info).
- **AUD-07-15**: Notation tab is the same in Demo and Full; sheets are not limited. Status: No change needed (Info).
- **AUD-07-16**: The store sample sheet matches what the app makes. Status: No change needed (Info).
- **AUD-07-17**: Sheets make a run about four times longer; the time-left text works. Status: No change needed (Info).
- **AUD-07-18**: Only Letter and A4 paper sizes exist (a data point). Status: No change needed (Info).
- **AUD-08-11**: A save folder inside the songs folder works. Status: No change needed (Info).
- **AUD-08-12**: Full disk: Process stops before starting below 100 MB free (from code). Status: No change needed (Info).
- **AUD-08-13**: Nothing is written on failure (owner rule kept). Status: No change needed (Info).
- **AUD-08-14**: Output tab is the same in Demo and Full. Status: No change needed (Info).
- **AUD-08-15**: What works: Add number, Overwrite, reserved names, long paths. Status: No change needed (Info).
- **AUD-09-15**: What the Watch folder does right (ignores half downloads, locks settings). Status: No change needed (Info).
- **AUD-09-16**: What the filters do right (each row says what the song has). Status: No change needed (Info).
- **AUD-09-17**: Library tab is the same in Demo and Full; the Recycle Bin is the only place the app touches the buyer's files. Status: No change needed (Info).
- **AUD-09-18**: catalog.html was not seen in a browser (read as source). Status: No change needed (Info).
- **AUD-09-19**: "Library catalog only" Preview wording differs slightly from the chip (harmless). Status: No change needed (Info).
- **AUD-10-19**: Play works for .mid and .gp-only parts, long paths and unusual names; Open results is fast. Status: No change needed (Info).
- **AUD-10-20**: Owner rules kept (3 steps, C/Am naming). Status: No change needed (Info).
- **AUD-10-21**: Findings of other audits seen again (AUD-02-04, -06, AUD-01-02, -09). Status: No change needed (Info).
- **AUD-10-22**: Dark mode, high contrast and other scales were not tested. Status: No change needed (Info).
- **AUD-11-16**: The Help menu works as described. Status: No change needed (Info).
- **AUD-11-17**: Tooltips are true where they could be checked and behave well. Status: No change needed (Info).
- **AUD-11-18**: Every name in the guide matches the screen. Status: No change needed (Info).
- **AUD-11-19**: Help differs between Demo and Full only in the name and Buy button. Status: No change needed (Info).
- **AUD-11-20**: Owner rules seen in Help (three steps, C/Am, no signing, name). Status: No change needed (Info).
- **AUD-12-15**: What works in the window as a whole (start time, light/dark, long paths). Status: No change needed (Info).
- **AUD-12-16**: Owner rules kept by the redesign (3 steps, 1-3 word labels, C/Am). Status: No change needed (Info).
- **AUD-12-17**: Not measured: scaling, 4K, two monitors, dark mode, a real screen reader. Status: No change needed (Info).
- **AUD-13-14**: Files are read by their content, so wrong extensions are no problem. Status: No change needed (Info).
- **AUD-13-15**: Nothing the buyer owns was changed or deleted in any test. Status: No change needed (Info).
- **AUD-13-16**: Odd names, long paths and locked files are handled. Status: No change needed (Info).
- **AUD-13-17**: 1,000 files at once: Preview 19-22 s, Process 3 min 16 s. Status: No change needed (Info).
- **AUD-13-18**: Preview already lists damaged files before anything is written. Status: No change needed (Info).
- **AUD-13-19**: All valid formats went through four presets without a failure. Status: No change needed (Info).
- **AUD-14-11**: Trust signs present (no install, offline, no account, no data, SHA-256); "no administrator rights" is added by the AUD-14 texts in SS-FIX-AUD-04. Status: No change needed (Info).
- **AUD-15-06**: The always-visible Buy button is not a nag screen. Status: No change needed (Info).
- **AUD-15-08**: Preview, exact copies, settings, presets and Play are unrestricted in the Demo. Status: No change needed (Info).
- **AUD-16-10**: USD 17 sits where a buyer expects it; keep it (owner rule). Status: No change needed (Info).

## 6. Fix batches

Each batch is one task in `tasks/` and fits one session (at most about 10 findings). Critical and High come first. Every batch writes a failing test
first where the code can be tested (the tests cover the Core library), and checks window changes live on a Debug build. The version number,
CHANGELOG and the zips stay in SS-AUD-REL, which waits for every batch.

| Task | Title | Findings | Highest | Main files | Waits for |
|---|---|---|---|---|---|
| SS-FIX-AUD-01 | Keys and pitch: tied keys listed, plain pitch notes | 9: AUD-06-01; AUD-06-02; AUD-06-04; AUD-06-08; AUD-06-09; AUD-06-10; AUD-06-11; AUD-07-11; AUD-06-13 | Critical | KeyFinder.cs, PitchPlanner.cs, StringPlacer.cs, Tunings.cs, SongProcessor.cs, KeyChoiceRow.cs, ResultRow.cs, SettingsViewModel.Library.cs, MainWindow.xaml | - |
| SS-FIX-AUD-02 | Reading songs: cut-short MIDI, plain failure reasons, correct .gp zips | 7: AUD-13-01; AUD-13-07; AUD-02-13, AUD-08-05, AUD-13-03, AUD-13-11; AUD-13-08; AUD-13-09; AUD-13-13; AUD-13-10 | Critical | MidiFileReader.cs, MidiToAlphaTex.cs, ScoreReader.cs, NestingGuard.cs, SourceScanner.cs, SongProcessor.cs, RunLog.cs, BatchProcessor.cs, OutputValidator.cs, ScoreWriters.cs | - |
| SS-FIX-AUD-03 | Split methods do what their names say | 7: AUD-02-01, AUD-03-03; AUD-03-01; AUD-03-02; AUD-03-05; AUD-02-03, AUD-03-08; AUD-03-04; AUD-03-06 | Critical | SplitRules.cs, EveryNBarsSplit.cs, EqualPartsSplit.cs, Splitter.cs, SectionFinder.cs, BuiltInPresets.cs, WizardSettings.cs, SettingsViewModel.cs, MainWindow.xaml | - |
| SS-FIX-AUD-04 | Release texts: Windows warning, Smart App Control, store texts, guide | 11: AUD-14-01; AUD-16-03; AUD-01-01, AUD-14-03, AUD-14-05, AUD-14-06, AUD-14-10; AUD-14-07; AUD-16-02, AUD-16-06; AUD-16-04; AUD-14-04; AUD-14-08; AUD-11-02; AUD-11-03; AUD-11-13, AUD-01-20 | Critical | QUICK-START.txt, guide.md, make-manual.ps1, ScoreShaper-Guide.html, STORE-LISTING.md, gumroad-description.html | - |
| SS-FIX-AUD-05 | Results tell the truth: status words, failed-run notice, Log tab crash | 9: AUD-02-04; AUD-04-02; AUD-07-01; AUD-09-01, AUD-10-09, AUD-13-02; AUD-10-01; AUD-13-06; AUD-02-20, AUD-05-06, AUD-06-07; AUD-06-03, AUD-13-04; AUD-10-05 | High | MainWindow.xaml.cs, MainWindow.xaml, ResultRow.cs, MainViewModel.Run.cs, BatchProcessor.cs, BatchTypes.cs, PartWriter.cs, SongProcessor.cs, TrackListEditor.cs, MergeOperation.cs, PitchPlanner.cs | - |
| SS-FIX-AUD-06 | Demo: limit counts saved songs, honest note, clickable link | 6: AUD-13-05; AUD-15-01; AUD-01-05; AUD-01-06, AUD-15-03; AUD-15-02; AUD-01-16 | High | BatchProcessor.cs, ProductInfo.cs, MainWindow.xaml, MainViewModel.Run.cs | - |
| SS-FIX-AUD-07 | First window calm, folder boxes forgiving, presets safe | 6: AUD-01-02, AUD-04-17, AUD-05-02; AUD-01-13; AUD-02-07; AUD-02-10; AUD-08-02; AUD-02-11 | High | SettingsValidator.cs, SettingsStore.cs, DiskSpace.cs, OutputCleaner.cs, MainViewModel.cs, FieldErrors.cs, SettingsViewModel.cs, TrackOperationViewModel.cs, MainWindow.xaml, Dialogs.cs, PresetNameWindow.xaml, PresetNameWindow.xaml.cs | - |
| SS-FIX-AUD-08 | Repeats: say what was left out and where it is kept | 4: AUD-04-01; AUD-04-06; AUD-04-13; AUD-04-14 | High | DuplicateRemover.cs, SongProcessor.cs, LibraryChecks.cs, ResultRow.cs | - |
| SS-FIX-AUD-09 | Split tab small fixes: beat parts, number boxes, file count | 5: AUD-02-02; AUD-03-07; AUD-03-09; AUD-03-11; AUD-03-12 | Medium | BeatChunker.cs, Splitter.cs, FileNamer.cs, BuiltInPresets.cs, PresetGuide.cs, SettingsViewModel.cs, FieldErrors.cs, MainWindow.xaml, MainViewModel.Run.cs | - |
| SS-FIX-AUD-10 | Second run, Delete results and run feedback | 10: AUD-08-01, AUD-02-06; AUD-10-04; AUD-10-06, AUD-08-06, AUD-01-18; AUD-02-14; AUD-02-15; AUD-02-17; AUD-06-14; AUD-10-12; AUD-10-13; AUD-10-14 | Medium | MainViewModel.Run.cs, MainViewModel.cs, ResultRow.cs, MainWindow.xaml, OutputCleaner.cs, BatchProcessor.cs, PartWriter.cs | - |
| SS-FIX-AUD-11 | Watch folder: visible, counts this session, updates changed songs | 4: AUD-02-05, AUD-09-03, AUD-09-04; AUD-09-02; AUD-08-08, AUD-09-14; AUD-09-12 | Medium | MainViewModel.Watch.cs, MainViewModel.Run.cs, MainWindow.xaml, MainWindow.xaml.cs, Dialogs.cs, ReportWriter.cs, PartWriter.cs | - |
| SS-FIX-AUD-12 | Library: kept copy, catalog, filters, report.csv | 7: AUD-08-04; AUD-09-05; AUD-09-07; AUD-09-08; AUD-09-09; AUD-09-10; AUD-09-11 | Medium | LibraryChecks.cs, ExactCopies.cs, CatalogWriter.cs, SongFilter.cs, ReportWriter.cs, ReportRows.cs, SettingsValidator.cs, Dialogs.cs, MainViewModel.Run.cs | SS-FIX-AUD-07 |
| SS-FIX-AUD-13 | Tracks: no empty tracks, distinct names, plain hints | 6: AUD-05-05; AUD-05-04; AUD-05-09; AUD-05-11; AUD-05-12; AUD-05-15 | Medium | SplitByPitchOperation.cs, NoteRefretter.cs, DuplicateOperation.cs, TrackRule.cs, InstrumentFamilies.cs, TrackOperationViewModel.cs, ResultRow.cs, MainWindow.xaml | - |
| SS-FIX-AUD-14 | PDF sheets: titles, drum clef, plain Notation tab | 7: AUD-07-03; AUD-07-06; AUD-07-10; AUD-07-07; AUD-07-08; AUD-07-09; AUD-07-13 | Medium | SheetPdfWriter.cs, SheetRenderer.cs, MainWindow.xaml | - |
| SS-FIX-AUD-15 | Output tab and file names | 6: AUD-08-03; AUD-05-10; AUD-12-14; AUD-04-12; AUD-08-07; AUD-08-09 | Medium | FileNamer.cs, SettingsValidator.cs, PartWriter.cs, OutputFileGroups.cs, PresetGuide.cs, MainWindow.xaml, ResultRow.cs | SS-FIX-AUD-07 |
| SS-FIX-AUD-16 | Window size, clipping and sharp display | 4: AUD-01-09, AUD-12-01; AUD-01-10, AUD-12-08; AUD-12-06; AUD-05-14 | Medium | MainWindow.xaml, MainWindow.xaml.cs, app.manifest, GuitarProWizard.App.csproj, SettingsStore.cs | - |
| SS-FIX-AUD-17 | Play and Preview strip details | 4: AUD-10-02; AUD-10-10; AUD-10-11; AUD-10-15 | Medium | MainViewModel.Play.cs, MainViewModel.Preview.cs, PartPreview.cs, PartPlayer.cs, ResultRow.cs, MainWindow.xaml | - |
| SS-FIX-AUD-18 | Help menu and messages | 5: AUD-01-21; AUD-11-07; AUD-11-08; AUD-11-09; AUD-11-15 | Low | HelpTexts.cs, MainViewModel.Help.cs, Dialogs.cs, App.xaml.cs, AboutWindow.xaml.cs, MainWindow.xaml, QUICK-START.txt, guide.md | SS-FIX-AUD-04 |
| SS-FIX-AUD-19 | Release package: Demo texts, one folder in the zip, notices | 5: AUD-01-07, AUD-01-19, AUD-15-04; AUD-01-08; AUD-11-04; AUD-14-09; AUD-11-14 | Medium | make-release.ps1, .itch.toml, THIRD-PARTY-NOTICES.txt, EULA.txt, QUICK-START-Demo.txt, GuitarProWizard.App.csproj, HelpTexts.cs, MAINTAINING.md | SS-FIX-AUD-04 |
| SS-FIX-AUD-20 | One word for one thing, plain tooltips and labels | 9: AUD-04-04, AUD-09-06, AUD-12-04, AUD-10-08, AUD-02-18; AUD-04-08; AUD-11-05, AUD-03-13; AUD-02-16, AUD-13-12; AUD-04-10; AUD-04-16; AUD-05-08; AUD-06-12; AUD-11-10 | Medium | MainWindow.xaml, Choices.cs, PresetGuide.cs, BatchProcessor.cs, SongProcessor.cs, RunLog.cs, ReportWriter.cs, SettingsValidator.cs | SS-FIX-AUD-07 |
| SS-FIX-AUD-21 | Screen readers, keyboard, contrast and greyed controls | 4: AUD-12-02, AUD-01-12, AUD-02-12, AUD-03-14, AUD-04-07, AUD-05-07, AUD-06-06, AUD-07-05, AUD-08-10, AUD-09-13, AUD-11-12; AUD-12-03, AUD-01-11, AUD-10-16; AUD-04-09, AUD-11-11; AUD-01-15, AUD-04-15, AUD-05-13, AUD-06-15, AUD-12-09 | Medium | MainWindow.xaml, App.xaml, Choices.cs, PresetGuide.cs, TextWindow.xaml, MainWindow.xaml.cs | SS-FIX-AUD-20 |

**Files shared by several batches.** The brief asked for batches that never change the same file. That is not possible without one batch of about
60 findings, because the window (MainWindow.xaml), the run (SongProcessor.cs, BatchProcessor.cs, MainViewModel.Run.cs) and the result rows (ResultRow.cs)
are touched by almost every fix. So each batch names the part of a shared file it changes ("Keys tab only", "Start tab only"), and the batches run one
after another in their order, never two at once. "Waits for" lists the cases where a batch builds on what an earlier one adds.

| Shared file | Batches |
|---|---|
| src/GuitarProWizard.App/MainWindow.xaml | SS-FIX-AUD-01, SS-FIX-AUD-03, SS-FIX-AUD-05, SS-FIX-AUD-06, SS-FIX-AUD-07, SS-FIX-AUD-09, SS-FIX-AUD-10, SS-FIX-AUD-11, SS-FIX-AUD-13, SS-FIX-AUD-14, SS-FIX-AUD-15, SS-FIX-AUD-16, SS-FIX-AUD-17, SS-FIX-AUD-18, SS-FIX-AUD-20, SS-FIX-AUD-21 |
| src/GuitarProWizard.App/ViewModels/ResultRow.cs | SS-FIX-AUD-01, SS-FIX-AUD-05, SS-FIX-AUD-08, SS-FIX-AUD-10, SS-FIX-AUD-13, SS-FIX-AUD-15, SS-FIX-AUD-17 |
| src/GuitarProWizard.App/ViewModels/MainViewModel.Run.cs | SS-FIX-AUD-05, SS-FIX-AUD-06, SS-FIX-AUD-09, SS-FIX-AUD-10, SS-FIX-AUD-11, SS-FIX-AUD-12 |
| src/GuitarProWizard.Core/Batch/SongProcessor.cs | SS-FIX-AUD-01, SS-FIX-AUD-02, SS-FIX-AUD-05, SS-FIX-AUD-08, SS-FIX-AUD-20 |
| src/GuitarProWizard.Core/Batch/BatchProcessor.cs | SS-FIX-AUD-02, SS-FIX-AUD-05, SS-FIX-AUD-06, SS-FIX-AUD-10, SS-FIX-AUD-20 |
| src/GuitarProWizard.App/MainWindow.xaml.cs | SS-FIX-AUD-05, SS-FIX-AUD-11, SS-FIX-AUD-16, SS-FIX-AUD-21 |
| src/GuitarProWizard.Core/Batch/PartWriter.cs | SS-FIX-AUD-05, SS-FIX-AUD-10, SS-FIX-AUD-11, SS-FIX-AUD-15 |
| src/GuitarProWizard.Core/Settings/SettingsValidator.cs | SS-FIX-AUD-07, SS-FIX-AUD-12, SS-FIX-AUD-15, SS-FIX-AUD-20 |
| src/GuitarProWizard.App/Dialogs.cs | SS-FIX-AUD-07, SS-FIX-AUD-11, SS-FIX-AUD-12, SS-FIX-AUD-18 |
| src/GuitarProWizard.Core/Settings/PresetGuide.cs | SS-FIX-AUD-09, SS-FIX-AUD-15, SS-FIX-AUD-20, SS-FIX-AUD-21 |
| src/GuitarProWizard.App/ViewModels/SettingsViewModel.cs | SS-FIX-AUD-03, SS-FIX-AUD-07, SS-FIX-AUD-09 |
| src/GuitarProWizard.Core/Batch/ReportWriter.cs | SS-FIX-AUD-11, SS-FIX-AUD-12, SS-FIX-AUD-20 |
| src/GuitarProWizard.Core/Pitch/PitchPlanner.cs | SS-FIX-AUD-01, SS-FIX-AUD-05 |
| src/GuitarProWizard.Core/Batch/RunLog.cs | SS-FIX-AUD-02, SS-FIX-AUD-20 |
| src/GuitarProWizard.Core/Splitting/Splitter.cs | SS-FIX-AUD-03, SS-FIX-AUD-09 |
| src/GuitarProWizard.Core/Settings/BuiltInPresets.cs | SS-FIX-AUD-03, SS-FIX-AUD-09 |
| release/QUICK-START.txt | SS-FIX-AUD-04, SS-FIX-AUD-18 |
| docs/manual/guide.md | SS-FIX-AUD-04, SS-FIX-AUD-18 |
| src/GuitarProWizard.Core/Settings/SettingsStore.cs | SS-FIX-AUD-07, SS-FIX-AUD-16 |
| src/GuitarProWizard.Core/Export/OutputCleaner.cs | SS-FIX-AUD-07, SS-FIX-AUD-10 |
| src/GuitarProWizard.App/ViewModels/MainViewModel.cs | SS-FIX-AUD-07, SS-FIX-AUD-10 |
| src/GuitarProWizard.App/ViewModels/FieldErrors.cs | SS-FIX-AUD-07, SS-FIX-AUD-09 |
| src/GuitarProWizard.App/ViewModels/TrackOperationViewModel.cs | SS-FIX-AUD-07, SS-FIX-AUD-13 |
| src/GuitarProWizard.Core/Batch/LibraryChecks.cs | SS-FIX-AUD-08, SS-FIX-AUD-12 |
| src/GuitarProWizard.Core/Export/FileNamer.cs | SS-FIX-AUD-09, SS-FIX-AUD-15 |
| src/GuitarProWizard.App/GuitarProWizard.App.csproj | SS-FIX-AUD-16, SS-FIX-AUD-19 |
| src/GuitarProWizard.App/HelpTexts.cs | SS-FIX-AUD-18, SS-FIX-AUD-19 |
| src/GuitarProWizard.App/ViewModels/Choices.cs | SS-FIX-AUD-20, SS-FIX-AUD-21 |

## 7. Questions for the owner

Answer these in the task SS-OWN-AUD-QUESTIONS (say "Q01 yes, Q02 no ..."). Each one touches an owner rule or needs a decision, so nothing of it is built
before the answer. Every change that moves, adds or removes a part of the window is here (the owner's rule: layout changes need a yes).
Small polish that changes no layout (words, tooltips, colours inside the theme, icons in place of word buttons, screen-reader names) is in the batches.
A yes adds a new batch before SS-AUD-REL; a no closes the finding with that reason.
The owner answered every question on 2026-11-20; section 7a shows where each answer is built.

### Q01 A modern window: the AUD-12 redesign

- **Owner rule touched:** Layout changes need your yes; the Start tab stays at 3 steps (the redesign keeps exactly 3 steps).
- **Question:** May the window be rebuilt as in the AUD-12 mock-ups: a front page with the 3 steps, a results card, settings pages behind one button, icon buttons, and a layout that fits small screens?
- **Recommendation:** Yes, step by step after the fixes (AUD-12 section 7, steps 2 to 7), each step checked against the pictures before the next; nothing of the 3-step Start changes in meaning.
- **Findings:** AUD-12-05 (Medium); AUD-01-17, AUD-12-10 (Low); AUD-12-12 (Low); AUD-12-11 (Low); related: AUD-01-09, AUD-12-01 (fixed in SS-FIX-AUD-16)
- **Before:** real-1-first-window-full.png, real-2-window-1000x660.png
- **After:** 01-mock-first-window.png, 05-mock-smallest-window.png, 06-mock-all-settings.png
- **Owner answer (2026-11-20):** Yes, step by step after the fix batches: AUD-12 section 7 steps 2 to 7 (step 1 is already inside the batches), and each step is checked against the mock-up pictures before the next one starts.

### Q02 Fewer clicks to the first result

- **Owner rule touched:** Layout changes need your yes; the Start tab stays at 3 steps.
- **Question:** May the app fill in the save folder by itself ("<songs folder> - ScoreShaper", changeable) and allow Preview as soon as a songs folder is chosen, with sample songs offered when there are none?
- **Recommendation:** Yes: it removes about 4 of 11 clicks and the locked Preview; the steps stay 3.
- **Findings:** AUD-01-03 (Medium); AUD-12-07 (Medium); related: AUD-01-02, AUD-04-17, AUD-05-02 (fixed in SS-FIX-AUD-07)
- **Before:** 13-output-empty-preview-locked.png, 02-first-window-demo.png
- **After:** 01-mock-first-window.png
- **Owner answer (2026-11-20):** Yes: the save folder is filled in by itself ("<songs folder> - ScoreShaper", changeable) and Preview works as soon as a songs folder is chosen. The sample-songs part is dropped (see Q18): an empty songs folder gets one plain "no songs found" sentence that names the file types read.

### Q03 Results table: now-playing bar, grouped rows, details strip

- **Owner rule touched:** Layout changes need your yes.
- **Question:** May the results table get a fixed "Now playing" bar, a play icon per row, rows grouped by song, a new column order with a details strip, a summary line and a "Hide skipped" box?
- **Recommendation:** Yes: the useful columns are off screen today and Play moves around; this is the biggest everyday gain after the fixes.
- **Findings:** AUD-10-03 (Medium); AUD-10-07 (Medium); AUD-10-18 (Low); related: AUD-04-06 (fixed in SS-FIX-AUD-08); AUD-10-15 (fixed in SS-FIX-AUD-17)
- **Before:** 05-play-part-3-playing.png, 08-more-columns-ticked.png, 01-preview-columns-off-screen.png
- **After:** 02-mock-results-after-run.png
- **Owner answer (2026-11-20):** Yes: a "Now playing" bar, a play icon in each row, rows grouped by song, a details strip for the selected row, a summary line and a "Hide skipped" box.

### Q04 The Log as a details page

- **Owner rule touched:** Layout changes need your yes.
- **Question:** May the Log tab become a "Details" page reached from the results card, instead of a tab next to the results?
- **Recommendation:** Yes, together with Q03; the fixes of SS-FIX-AUD-05 make the Log readable in either place.
- **Findings:** none of its own; related: AUD-10-05 (fixed in SS-FIX-AUD-05)
- **Before:** 04-log-tab-after-run.png
- **After:** 02-mock-results-after-run.png
- **Owner answer (2026-11-20):** Yes: the Log becomes a "Details" page opened from the results card.

### Q05 One notice style with buttons

- **Owner rule touched:** Layout changes need your yes.
- **Question:** May every notice get one look (icon, sentence, an optional button such as "Show the 5", "Run again and replace", "Open the catalog", "Buy", "Process"), and the Watch folder a green strip?
- **Recommendation:** Yes: the batches already fix every sentence; the buttons save the buyer a search.
- **Findings:** AUD-02-19 (Low); AUD-12-13 (Low); related: AUD-10-01 (fixed in SS-FIX-AUD-05); AUD-01-06, AUD-15-03 (fixed in SS-FIX-AUD-06); AUD-08-01, AUD-02-06 (fixed in SS-FIX-AUD-10); AUD-02-05, AUD-09-03, AUD-09-04 (fixed in SS-FIX-AUD-11); AUD-10-12 (fixed in SS-FIX-AUD-10); AUD-08-08, AUD-09-14 (fixed in SS-FIX-AUD-11)
- **Before:** 10-demo-process-10-of-12.png, 10-failed-run-5-of-7.png, 10-watching.png
- **After:** 04-mock-failed-run.png, 03-mock-running.png
- **Owner answer (2026-11-20):** Yes: one notice style with action buttons, and a green strip while the Watch folder runs.

### Q06 New-look dialogs, Help pages and About

- **Owner rule touched:** Layout changes need your yes.
- **Question:** May the questions, the Quick start and What's new windows, Support and About get the new look (verb buttons, formatted pages, link buttons, a Copy button)?
- **Recommendation:** Yes: it replaces the last old-style message boxes.
- **Findings:** AUD-11-01 (Medium); AUD-01-14 (Low); AUD-01-22, AUD-10-17 (Low); AUD-11-06 (Low); related: AUD-12-03, AUD-01-11, AUD-10-16 (fixed in SS-FIX-AUD-21); AUD-11-07 (fixed in SS-FIX-AUD-18); AUD-11-14 (fixed in SS-FIX-AUD-19)
- **Before:** 13-delete-results-question.png, 03-quick-start.png, 06-support.png, 08-about.png
- **After:** 07-mock-dialogs.png
- **Owner answer (2026-11-20):** Yes: new-look questions, formatted Help pages (Quick start, What's new, Support) and a new About window.

### Q07 A search box for the 42 presets

- **Owner rule touched:** Layout change (a new box on the Start tab): needs your yes.
- **Question:** May the preset list get a search box above it and a "Print sheets" group?
- **Recommendation:** Yes: "Drop D" is item 40 of 42 today.
- **Findings:** AUD-02-08 (Medium)
- **Before:** 01-preset-list-top.png, 02-preset-list-bottom.png
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Yes: a search box above the preset list and a "Print sheets" group.

### Q08 Preset names by result

- **Owner rule touched:** Changes the names buyers see in the store texts and videos.
- **Question:** May the presets be renamed by the result a player wants (for example "Practice parts of about 16 bars, repeats left out") and the three near-identical "Split ... separately" presets merged?
- **Recommendation:** Yes, in the same release as new screenshots (SS-AUD-REL), so store texts and pictures match.
- **Findings:** AUD-02-09 (Medium)
- **Before:** 01-preset-list-top.png
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Yes, in 1.2.2: the presets are renamed by the result a player wants and the three "Split ... separately" presets become one, with new screenshots and store texts in the same release.

### Q09 Track picker and track changes as sentences

- **Owner rule touched:** Layout changes need your yes.
- **Question:** May the Tracks tab show the first song's tracks as check boxes that fill the rule, and each track change read as a numbered sentence?
- **Recommendation:** Yes: the rule language is the main reason the Tracks tab is hard.
- **Findings:** AUD-05-01 (Medium); AUD-05-03 (Medium)
- **Before:** 01-new-row-error-on-arrival.png, 02-merge-row.png, real-7-tracks-tab.png
- **After:** 06-mock-all-settings.png
- **Owner answer (2026-11-20):** Yes: the first song's tracks as check boxes, and each track change written as a numbered sentence.

### Q10 Numbers inside the Split method rows

- **Owner rule touched:** Layout changes need your yes.
- **Question:** May each split method carry its own number box in its row ("Every [8] bars") and the rarely used rules move into a "Fine tuning" group?
- **Recommendation:** Yes.
- **Findings:** AUD-03-10 (Medium)
- **Before:** 03-split-tab-by-sections.png, 07-split-tab-equal-parts.png
- **After:** 06-mock-all-settings.png
- **Owner answer (2026-11-20):** Yes: a number box inside each split method's row, and the rarely used rules in a "Fine tuning" group.

### Q11 Practice speeds next to key and tuning

- **Owner rule touched:** Layout changes need your yes.
- **Question:** May the practice speeds move from the Output tab to a "Speed" section on the Pitch tab?
- **Recommendation:** Yes.
- **Findings:** AUD-06-05 (Medium)
- **Before:** 04-practice-speeds.png, 01-pitch-tab-to-key.png
- **After:** 06-mock-all-settings.png
- **Owner answer (2026-11-20):** Yes: the practice speeds move to a "Speed" section on the Pitch page.

### Q12 An "Advanced" group on the Notation tab

- **Owner rule touched:** Layout changes need your yes.
- **Question:** May five rarely used Notation settings move into an "Advanced" group, with "PDF sheets" in one place only?
- **Recommendation:** Yes.
- **Findings:** AUD-07-12 (Low); related: AUD-07-07 (fixed in SS-FIX-AUD-14)
- **Before:** 01-notation-tab.png, real-6-notation-tab.png
- **After:** 06-mock-all-settings.png
- **Owner answer (2026-11-20):** Yes: an "Advanced" group on the Notation page, and "PDF sheets" in one place only.

### Q13 One PDF per song

- **Owner rule touched:** A new option (new feature).
- **Question:** Should there be a new option "One PDF per song (all parts)" next to "PDF sheets", off by default?
- **Recommendation:** Yes, but after 1.2.2: it is a new feature, not a fix.
- **Findings:** AUD-07-04 (Medium)
- **Before:** 02-sheet-guitar-4-bar-part.png
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Yes, but after 1.2.2: "One PDF per song" is a new feature for the next version.

### Q14 "Fit at least 2 bars per line" on by default

- **Owner rule touched:** Conflicts with your earlier decision to keep it off by default.
- **Question:** May "Fit at least 2 bars per line" be switched on by default?
- **Recommendation:** Yes: busy songs need 2 pages instead of 5 and the tab numbers stay readable.
- **Findings:** AUD-07-02 (Medium)
- **Before:** 05-dense-one-bar-per-line.png
- **After:** 07-dense-fit-2-bars.png
- **Owner answer (2026-11-20):** Yes: "Fit at least 2 bars per line" is on by default. This replaces the earlier decision to keep it off.

### Q15 How repeats are matched and the Remove choices

- **Owner rule touched:** Changes what the default job leaves out.
- **Question:** May the Remove choices become four (Off, Repeated bars, Repeated parts, Both) and "Match across tracks" be hidden, keeping the matching rule as it is?
- **Recommendation:** Yes to the four choices and to fixing the description sentence; keep the matching rule (blocks of 2 bars or more).
- **Findings:** AUD-04-03 (Medium); AUD-04-05 (Medium); AUD-04-11 (Low)
- **Before:** 02-duplicates-tab-across-songs.png, 03-riff-library-done-17.png
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Yes: Remove offers Off, Repeated bars, Repeated parts and Both; "Match across tracks" is hidden; the matching rule stays as it is (blocks of 2 bars or more) and the description sentence is corrected.

### Q16 Suggestion lists in the Library filters

- **Owner rule touched:** Layout change (drop-downs instead of text boxes).
- **Question:** Should the Library filter boxes offer the tunings and keys found in the songs as a drop-down?
- **Recommendation:** Not now: SS-FIX-AUD-12 already names the found tunings when a filter matches nothing.
- **Findings:** none of its own; related: AUD-09-08 (fixed in SS-FIX-AUD-12)
- **Before:** 03-filter-tuning-typo.png
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Yes, in 1.2.2 (against the "not now" recommendation): the Library tuning and key filters become drop-downs of the values found in the songs.

### Q17 What the Demo allows

- **Owner rule touched:** The Demo limit (10 saved songs per run) is your rule; the Demo stays a separate build.
- **Question:** Keep the Demo as it is (option A: 10 songs per run, with honest notes and a Demo-or-Full table on the store pages), or count only new songs so a second run goes on (option B)?
- **Recommendation:** Option A: it keeps your rule; SS-FIX-AUD-06 makes the note honest, and the table explains why the Full version pays off for libraries over 30 songs.
- **Findings:** AUD-15-07 (High); related: AUD-15-01 (fixed in SS-FIX-AUD-06)
- **Before:** 03-demo-process-10-of-12.png, 04-demo-riff-library-10-of-20.png
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Option A: the Demo stays at 10 saved songs per run, with honest notes and a Demo-or-Full table on the store pages.

### Q18 A free sample pack and sample songs

- **Owner rule touched:** Hosting must cost nothing (the stores' free file slots are used).
- **Question:** May a free sample pack of about 0.5 MB (generated demo songs only: loops at three speeds, a retuned song, six sheets, a catalog) go on both store pages, and the same songs into the zip as "sample songs"?
- **Recommendation:** Yes: it is the only way a visitor sees a result without installing an unsigned program.
- **Findings:** AUD-16-08, AUD-16-09 (High); AUD-01-04 (Medium)
- **Before:** 11-store-sample-sheet.png
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** No: no sample pack on the store pages and no sample songs in the zip or anywhere else. The findings close without a change.

### Q19 Quotes from real users

- **Owner rule touched:** Honest marketing: never invented or bought.
- **Question:** May the creators who get a free copy, demo users who reply and first buyers be asked for a short quote that may be shown with their name?
- **Recommendation:** Yes, asked in the existing free-copy and reply messages; the pages show no quote until a real one exists.
- **Findings:** AUD-16-01 (High)
- **Before:** none (not about the window)
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Yes: creators with a free copy, demo users who reply and first buyers are asked for a short quote with their name; no quote is shown until a real one exists.

### Q20 Support reply time and address

- **Question:** Which reply time can you keep (for example 2 working days), and should support also have an e-mail address?
- **Recommendation:** 2 working days through the store's message page; an e-mail address only if you want one.
- **Findings:** AUD-16-05 (Medium); related: AUD-11-01 (fixed in Owner question Q06)
- **Before:** 06-support.png
- **After:** 07-mock-dialogs.png
- **Owner answer (2026-11-20):** A reply within 1 week, through the store page; no e-mail address.

### Q21 Time the manual job once

- **Question:** Will you time cutting one song into practice parts by hand in Guitar Pro 8 once (about 10 minutes), so the store can say how much time ScoreShaper saves?
- **Recommendation:** Yes; until then the "saves hours" sentence is removed (SS-FIX-AUD-04).
- **Findings:** AUD-16-07 (Medium)
- **Before:** none (not about the window)
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Yes: the owner times one manual split in Guitar Pro 8 and sends the minutes.

### Q22 The Microsoft Store as a free way past Smart App Control

- **Owner rule touched:** The Microsoft Store is on hold and paid signing is refused.
- **Question:** Should the Microsoft Store be reopened, at least for the free Demo, since registration is now free for individuals and Store apps are not blocked by Smart App Control?
- **Recommendation:** Not for 1.2.2: keep the hold; the texts of SS-FIX-AUD-04 warn buyers honestly. Look again when the first refund for Smart App Control comes in.
- **Findings:** none of its own; related: AUD-14-01 (fixed in SS-FIX-AUD-04)
- **Before:** explorer-1-dialog.png, explorer-2-more-info.png
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Keep the Microsoft Store on hold.

### Q23 A public virus scan of the zip

- **Owner rule touched:** Publishing (an owner step).
- **Question:** Should each zip be uploaded to a free public virus scan and the result linked on the store pages?
- **Recommendation:** Yes, if you are comfortable with the file being public there; it costs nothing.
- **Findings:** none of its own; related: AUD-14-08 (fixed in SS-FIX-AUD-04)
- **Before:** none (not about the window)
- **After:** no mock-up; the change is described in the question
- **Owner answer (2026-11-20):** Yes, for the Demo zip only: the owner uploads it to a free public virus scan and links the result on the store pages. The Full zip is never uploaded, because the scan site (VirusTotal) shares uploaded files with its paying subscribers.

### Q24 Should cut-short MIDI or out-of-range notes fail the song?

- **Owner rule touched:** Your rule: a note that cannot be played fails the song.
- **Question:** Should a MIDI file that ends early, or a MIDI song that loses many notes outside the guitar's range, fail instead of being saved with an amber "Done, check"?
- **Recommendation:** Keep saving with the amber status and the plain warning (SS-FIX-AUD-02 and -05): the buyer gets everything that could be read and is told what is missing.
- **Findings:** none of its own; related: AUD-13-01 (fixed in SS-FIX-AUD-02); AUD-13-06 (fixed in SS-FIX-AUD-05)
- **Before:** 01-demo-damaged-folder.png
- **After:** 04-mock-failed-run.png
- **Owner answer (2026-11-20):** Keep saving: what could be read is saved with the amber "Done, check" status and a plain warning; the song does not fail.

### Q25 Delete results to the Recycle Bin

- **Owner rule touched:** Exact copies go to the Recycle Bin, never permanent delete (results are the app's own files).
- **Question:** Should "Delete results..." move the app's own result files to the Recycle Bin instead of deleting them?
- **Recommendation:** Yes: it matches how exact copies are handled and makes a wrong click undoable.
- **Findings:** none of its own; related: AUD-10-06, AUD-08-06, AUD-01-18 (fixed in SS-FIX-AUD-10)
- **Before:** 04-delete-question.png, 13-delete-results-question.png
- **After:** 07-mock-dialogs.png
- **Owner answer (2026-11-20):** Yes: "Delete results..." moves the result files to the Recycle Bin.

## 7a. Owner answers and where they are built

The owner answered all 25 questions on 2026-11-20 (each answer is under its question above). The new tasks SS-FIX-AUD-22 to SS-FIX-AUD-30
run after SS-FIX-AUD-21 and before SS-AUD-REL, one after another. The redesign steps (SS-FIX-AUD-25 to -30) start only when every batch that
changes the window is finished, and each step is checked against its mock-up pictures before the next one starts.

| Question | Answer | Where it is built |
|---|---|---|
| Q01 Redesign | Yes, step by step after the fixes | SS-FIX-AUD-25 (step 2), -26 (step 3), -27 (step 4), -28 (step 5), -29 (step 6), -30 (step 7); step 1 is inside the batches |
| Q02 Fewer clicks | Yes, without sample songs | SS-FIX-AUD-26 (save folder filled in, Preview early); the "no songs found" sentence in SS-FIX-AUD-07 |
| Q03 Results table | Yes | SS-FIX-AUD-27 |
| Q04 Log as Details page | Yes | SS-FIX-AUD-27 |
| Q05 One notice style | Yes | SS-FIX-AUD-25 (notice style, green Watch strip); the buttons inside the notices in SS-FIX-AUD-27 |
| Q06 Dialogs, Help pages, About | Yes | SS-FIX-AUD-29 |
| Q07 Preset search | Yes | SS-FIX-AUD-26 |
| Q08 Preset names | Yes, in 1.2.2 | SS-FIX-AUD-24; new screenshots and store texts in SS-AUD-REL |
| Q09 Track picker | Yes | SS-FIX-AUD-28 |
| Q10 Numbers in the Split rows | Yes | SS-FIX-AUD-28 |
| Q11 Speed on the Pitch page | Yes | SS-FIX-AUD-28 |
| Q12 Advanced group on Notation | Yes | SS-FIX-AUD-28 |
| Q13 One PDF per song | Yes, after 1.2.2 | after 1.2.2: SS-FEAT-ONE-PDF |
| Q14 Fit 2 bars per line on | Yes | SS-FIX-AUD-23 |
| Q15 Remove choices | Yes | SS-FIX-AUD-28 (four choices, "Match across tracks" hidden); the corrected description sentence in SS-FIX-AUD-24 |
| Q16 Library filter drop-downs | Yes, in 1.2.2 | SS-FIX-AUD-28 |
| Q17 Demo limit | Option A | closed: no change to the Demo (SS-FIX-AUD-06 makes the note honest); the Demo-or-Full table text in SS-AUD-REL; owner checklist item 7 |
| Q18 Sample pack and sample songs | No | closed: no change (AUD-16-08, AUD-16-09, AUD-01-04); owner checklist item 11 dropped |
| Q19 Real quotes | Yes | owner checklist items 13 and 19 |
| Q20 Support reply time | 1 week, store page, no e-mail | SS-FIX-AUD-22; owner checklist item 17 |
| Q21 Time the manual job | Yes | owner checklist item 18 |
| Q22 Microsoft Store | Keep on hold | closed: no change; owner checklist item 20 |
| Q23 Public virus scan | Demo zip only | owner checklist item 16 |
| Q24 Cut-short MIDI | Save with amber "Done, check" | closed: no change (matches what SS-FIX-AUD-02 and SS-FIX-AUD-05 build) |
| Q25 Delete results to the Recycle Bin | Yes | SS-FIX-AUD-10 |

**New tasks:**

| Task | Title | Answers | Waits for |
|---|---|---|---|
| SS-FIX-AUD-22 | Support: reply within 1 week through the store page | Q20 | SS-FIX-AUD-04, SS-FIX-AUD-18 |
| SS-FIX-AUD-23 | "Fit at least 2 bars per line" on by default | Q14 | SS-FIX-AUD-14 |
| SS-FIX-AUD-24 | Presets named by the result, three "Split ... separately" presets merged | Q08, Q15 sentence | SS-FIX-AUD-03, -07, -09, -15, -20, -21 |
| SS-FIX-AUD-25 | Redesign step 2: design tokens and one notice style | Q01, Q05 | every batch that changes the window, SS-FIX-AUD-12, -22, -23, -24 |
| SS-FIX-AUD-26 | Redesign step 3: front page with the three step cards | Q01, Q02, Q07 | SS-FIX-AUD-25 |
| SS-FIX-AUD-27 | Redesign step 4: results card, Now playing bar, Details page | Q01, Q03, Q04, Q05 buttons | SS-FIX-AUD-26 |
| SS-FIX-AUD-28 | Redesign step 5: All settings page | Q01, Q09, Q10, Q11, Q12, Q15, Q16 | SS-FIX-AUD-27 |
| SS-FIX-AUD-29 | Redesign step 6: dialogs, Help pages and About | Q01, Q06 | SS-FIX-AUD-28 |
| SS-FIX-AUD-30 | Redesign step 7: check pass on every size, theme and input | Q01 | SS-FIX-AUD-29 |
| SS-FEAT-ONE-PDF | One PDF per song (after 1.2.2) | Q13 | SS-AUD-REL |

## 8. Polish and modern look

**One direction:** a calm Windows 11 app. The window keeps its Fluent theme and adds what Windows 11 apps have: one accent colour used only for the one
main button (Process), icons from the built-in Segoe Fluent Icons font, cards with even spacing, readable grey text (at least 4.5:1), one notice style
with an icon and a short sentence, and plain words that mean one thing each (AUD-12 sections 4 and 7).

**Done now in the batches (no layout change):**

- One term per thing and short tooltips: SS-FIX-AUD-20.
- Readable hint colours, screen-reader names, keyboard order and shortcuts, greyed controls that say why: SS-FIX-AUD-21.
- Only Process is blue; Buy becomes an outlined button: SS-FIX-AUD-06.
- Icon buttons in place of Up, Down and Delete on track changes: SS-FIX-AUD-13.
- Normal-height progress bar, unit words on the count chips, plain empty-table texts: SS-FIX-AUD-10.
- Status words with colour (Done, Done check, Done unchanged, Stopped, Failed with a cross), wrapped Notes and Log lines: SS-FIX-AUD-05.
- No clipped buttons, a window that fits the screen and stays sharp: SS-FIX-AUD-16.
- Formatted, readable guide with pictures and contents: SS-FIX-AUD-04.

**The owner said yes on 2026-11-20 (built in SS-FIX-AUD-25 to SS-FIX-AUD-30, section 7a):** the redesign of the whole window (Q01), fewer first-run clicks (Q02), the results table and Now playing bar (Q03), the Log as
a details page (Q04), notices with buttons (Q05), new-look dialogs and Help pages (Q06), the preset search (Q07), the Tracks picker (Q09), the Split,
Pitch and Notation regrouping (Q10 to Q12).

## 9. Store page changes

Every store page change from AUD-14, AUD-15, AUD-16 and SS-SALE-01 is an owner step: `docs/OWNER-STEPS.md`, section "Store page changes for 1.2.2"
(20 items after the owner answers of 2026-11-20, task SS-OWN-STORE-122, after SS-AUD-REL). The paste-ready texts themselves are written by SS-FIX-AUD-04 into `release/STORE-LISTING.md`
and `release/gumroad-description.html` in the app folder.

## 10. Self-check

- Report IDs found in the 17 reports: 329; on this page: 329; missing: 0.
- Findings after merging: 268 (187 need a change, 81 Info).
- Each finding that needs a change has exactly one home: 135 batch, 33 question, 19 checklist.
- Findings rated lower than in their report: 0. Raised or merged with a written reason: 25.

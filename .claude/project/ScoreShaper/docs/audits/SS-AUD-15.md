# SS-AUD-15 - What the paid version gives that the free Demo does not

Written 2026-11-20. Audit only: no code, text, setting or store page was changed (BR-002). The 10-songs-per-run limit is the owner's choice of 2026-10-28; every change below is a proposal (BR-003).
Severity scale as in the task. Every number says **measured** (command and PC), **read from code** (file and line), **read from a public page** (URL and date) or **estimate** (with its method).

Measurement set-up: PC = 6-core i5-9600K, 32 GB, NVMe. A copy of the repository source was built in a temp folder as a Full command-line tool and as a Demo command-line tool (`-p:Edition=Demo`, the same switch the release script uses). The Demo build of the command-line tool runs exactly the same `BatchProcessor` as the Demo window (the window creates it with no override: `MainViewModel.Run.cs:156`). Songs: 300 generated demo songs (3 tracks guitar/bass/drums, 40 bars, 6 sections, original music from a seeded random generator, saved as .gp, about 20 KB each). The repository's `input/` folder was not touched.

## 0. Short answer

- **A patient user gets a lot for free.** Preview is unlimited. Exact copies are found over the whole folder. Every setting works. Only "Process" is capped: the first 10 songs by name per run.
- **But the Demo does not walk through a library.** Run it twice on the same folder and the second run handles the same 10 songs again (it skips them as "already exists") and still says "10 of 300 songs were processed". To continue, the user must move the finished songs out of the songs folder by hand. That is the real cost of the Demo, and nothing in the app, the quick start or the store pages tells the user (SS-AUD-15-01).
- **Time and effort for a 300-song library in the Demo** (30 runs): about 3.3 minutes (median of 3; runs 3.1 to 4.8 minutes) of computer time (measured) plus about 200 mouse and keyboard actions of hand work (estimate, method in 3.3). The full version: one run, 4.3 minutes for the same preset (median of 3; runs 2.8 to 4.5 minutes). The PC was shared with other jobs during the first repetitions, so Demo and Full times are equal within the noise (measured).
- **Who still has a reason to pay:** anyone with more than about 50 songs who wants one catalog of the whole library, one riff library across all songs, or one folder retuned in a single run; teachers who prepare sheets for many songs at once. A player with fewer than 30 songs can finish the whole job in the Demo in 3 runs and has no reason to pay; that is honest and fine (task guidance).
- **Recommendation (section 8):** keep the limit of 10, fix how the Demo talks about it, and put the "Demo or Full" difference in a table on both store pages. No code change to what the Demo can do.

## 1. What the Demo limits and what it does not (FR-001)

### 1.1 The limit itself (read from code, confirmed by running)

- `ProductInfo.DemoSongsPerRun = 10` (`ProductInfo.cs:12`); `IsDemo` is true only when built with the `DEMO` constant (`Directory.Build.props:18-19`, `make-release.ps1`).
- `BatchProcessor.RunAsync` passes the limit only to **Process**, never to **Preview** (`BatchProcessor.cs:44`: `int? limit = previewOnly ? null : songLimit`).
- `LeaveOutSongsBeyondLimit` (`BatchProcessor.cs:146-170`): after exact copies are marked, the songs are sorted by relative path (case-insensitive) and everything after the first 10 is set to **Skipped** with the reason "Demo version: only 10 songs are saved per run." Left-out songs are not read at all, so they have no key, tuning or tempo.
- Limited by the cap: songs saved per Process run (every output type: parts, speeds, retuned or transposed songs, sheets, MIDI), the catalog (only processed songs have data), "same music" detection and the riff/duplicate checks across songs of that run.
- **Not** limited: Preview, every preset and setting, every file type read, the number of runs, the size of a song, exact-copy detection (runs before the cap, over the whole input folder), printing of sheets for the songs that are processed, the Play button, the Watch folder as a feature (see 2.5).

### 1.2 Every place the limit shows (and every place it does not)

| Where | Text | Read from |
|---|---|---|
| Window title and About | "ScoreShaper Demo 1.2.1" | `ProductInfo.EditionName`, `MainWindow.xaml.cs:21`, `AboutWindow.xaml.cs:12` |
| Header, always visible from the first second | Accent button "Buy the full version"; tooltip "The demo saves a few songs per run; the full version processes every song at once." (says "a few", not 10) | `MainWindow.xaml:38-41` |
| After a Process run that left songs out | Yellow notice above the results table: "Demo version: N of M songs were processed (at most 10 per run). The full version processes every song at once: https://s070s.gumroad.com/l/scoreshaper" - plain text, **not a clickable link** | `BatchProcessor.cs:277-278`, `MainViewModel.Run.cs:270`, `MainWindow.xaml:703` |
| Results table | Each left-out song is a row with status Skipped and the reason "Demo version: only 10 songs are saved per run." | `BatchProcessor.cs:159` |
| Run log and `log.txt` / `report.csv` in `_reports` | "Demo version: N songs left out (at most 10 per run)." and the same notice | `BatchProcessor.cs:168, 280` |
| Command-line tool | Same notice printed after the totals | measured, see 1.3 |
| Quick start, user guide (F1), version history, EULA in the Demo zip | **Nothing.** The words "demo" and "limit" do not occur in any of the four files (searched in `release/out/ScoreShaper-Demo-1.2.1-win-x64`) | measured by text search 2026-11-20 |
| Gumroad demo page | Only in the product title: "ScoreShaper-demo (limit 10 songs per run)"; the description never says 10 | public page read 2026-11-20 |
| Gumroad paid page | "Try the free demo first" link; no mention of the limit | public page read 2026-11-20 |
| itch.io | STORE-LISTING 9a says "saves 10 songs per run" in the proposed top section; the live page lacks that section (owner notes 2026-11-16); itch.io page not readable today (429) | not verified live |

Where the buyer is sent: the header button opens `https://s070s.gumroad.com/l/scoreshaper` in the default browser (`MainViewModel.Help.cs:41-42`, `ProductInfo.StoreLink`); the notice names the same address as text. itch.io is never offered from the app.

### 1.3 Message when the limit is reached (measured)

Command (Demo build, 300 songs, preset "Practice loops at 70, 85 and 100%"):
`ScoreShaper.Cli.exe --input lib300 --output d1 --preset "Practice loops at 70, 85 and 100%"`

First run: `Successful 10 · Failed 0 · Skipped 290`, then "Demo version: 10 of 300 songs were processed (at most 10 per run). The full version processes every song at once: https://s070s.gumroad.com/l/scoreshaper", 13 s.
**Second run, same folders:** `Successful 0 · Failed 0 · Skipped 300`, "10 songs were skipped because the output files already exist. To make them again, choose "Overwrite" under "If file exists", or clean the output folder first." and, again, "Demo version: 10 of 300 songs were processed", 6 s. Nothing new was made.

SS-AUD-15-01 (High): the Demo cannot continue through a folder without hand work, and says the opposite of what happened ("10 of 300 were processed" when 0 were). A patient user will read "skipped because the output files already exist ... choose Overwrite" and either overwrite the same 10 songs or conclude the demo is broken. Likely outcome: an abandoned demo or an unfair "it doesn't work" refund request later. The way out (move the first 10 finished songs out of the songs folder, or put 10 songs per folder) is not written anywhere.

SS-AUD-15-02 (Medium): the "N of M songs were processed" count is wrong whenever other songs are skipped. Measured: a folder of 22 songs with 3 exact copies and the 10-song limit said "13 of 22 songs were processed" while 10 were saved (`saved = Files.Count - leftOutByLimit`, `BatchProcessor.cs:276`; copies, same-music songs and failures are counted as processed).

## 2. What a patient user gets for free (FR-002)

### 2.1 Measured: a 30-song and a 300-song folder in runs of 10

Preset "Practice loops at 70, 85 and 100%", PC as above, three repetitions each, median. A "run" is one command-line start on a folder of 10 songs (the same files the app would process if the user had moved the finished songs away or put 10 songs in a folder), all runs into the same output folder.

| Job (loops preset) | Edition | Songs | Runs | Median time | Individual runs |
|---|---|---|---|---|---|
| Practice loops at 70, 85, 100% | Full | 30 | 1 | 18.7 s | 21.2, 17.0, 18.7 s |
| same | Demo | 30 | 3 runs of 10 | 22.1 s | 22.1, 28.8, 13.5 s |
| same | Full | 300 | 1 | 259.6 s (4.3 min) | 269.7, 259.6, 170.8 s |
| same | Demo | 300 | 30 runs of 10 | 195.9 s (3.3 min) | 285.4, 187.1, 195.9 s |

Commands: `ScoreShaper.Cli.exe --input <folder> --output <out> --preset "Practice loops at 70, 85 and 100%"` (Full build for the Full rows; Demo build once per batch folder for the Demo rows), run through the heavy-job wrapper; scripts and raw numbers are in `docs/audits/SS-AUD-15-16-measurements/`. The spread between repetitions is large because the PC also ran other agents' jobs; the quietest repetition (run 3) is the best guide: Full 300 songs 170.8 s, Demo 300 songs in 30 runs 195.9 s. **Conclusion measured: the Demo costs almost no extra computer time; its cost is the 30 starts and the file moving between them.** For one run the Demo with 290 songs left out still needs about 6 s to scan the folder (measured, second run in 1.3), so never run the Demo over the whole folder repeatedly.

Clicks and hand work (3.3) are an **estimate**, not a stopwatch measurement.

### 2.2 Verdict per feature (does the limit really hurt?)

| Feature | Demo behaviour (evidence) | Does the limit hurt? |
|---|---|---|
| Practice loops, speeds, retune, transpose, sheets for **a few songs** | Fully works for the first 10 per run; same code as Full | **No.** A player with 10 to 30 songs loses a few minutes of file moving |
| Same job for **a whole library** | 30 runs for 300 songs (measured 2.1) plus moving files between runs | **Yes, in effort**, not in result: the result is identical, it is the hand work that costs |
| **Riff library across songs** (preset "1-bar riffs, each once in all songs") | Measured: 30 Demo runs of 10 songs into the **same** output folder gave **1147 riff files, exactly the same number as one Full run over all 300 songs** (preset "1-bar riffs, each once in all songs"). The riff register is kept in the output folder, so each run knows the riffs of the earlier runs (CHANGELOG 1.2.0: "an earlier run into the same folder"). | **No, in result; yes, in effort.** The riff library across all songs is fully possible in the Demo, in 30 runs. This is the feature most people would assume is Full-only, and it is not. |
| **Catalog** (sortable list of key, tuning, tempo, level) | The catalog covers only songs processed in that run: in a 300-song run the file has 300 rows but 290 are empty with status "Skipped" (measured). Each demo run writes its **own** catalog in its own `_reports` folder; they are not merged. | **Yes, clearly.** A catalog of the whole library in one file is only possible with the full version (or by merging 30 CSV files by hand). Measured: one Full run over 300 songs: 300 catalog rows with key and fit; 30 Demo runs: 30 separate catalog files (10 filled rows each). |
| **Duplicates across a library** | Exact copies: found over the **whole** folder before the cap and, in Skip mode, marked correctly (measured: 3 copies in 22 songs found, `LibraryChecks.MarkExactCopies` runs before `LeaveOutSongsBeyondLimit`, `BatchProcessor.cs:108-117`). Same-music songs: only among the songs of that run's first 10 (measured: a renamed copy that sorted last was left out by the cap and not detected). | Exact copies: **no**. Same music across a big library: **yes** |
| **Watch folder** | Works in the Demo. Each batch of waiting songs is one run with the same cap (`MainViewModel.Watch.cs:97`, `MainViewModel.Run.cs:156`), so songs that arrive one by one (a download) are all processed; if more than 10 land at once, the rest are marked Skipped and are **not** retried (read from code, not run: the watcher needs the window). | **Rarely.** A player who drops one song at a time never meets the cap |
| **Printed sheets** | A PDF per part for the first 10 songs per run, no mark, no cap on pages | **No** for a few songs; a teacher with 100 songs feels the cap like any other job |
| Preview | Unlimited: 300 songs planned in 19 s, nothing written (measured, dry run, Demo build) | **No**, and it is a strong demo: the user sees what the full version would do for the whole library |
| Play button (1.2.2) | Works in the Demo (CHANGELOG 1.2.2) | No |

### 2.3 Which kind of buyer still has a reason to pay

- Hobby players with fewer than about 30 songs: none, and they are happy; they may still buy to support the tool (itch.io lets them pay more).
- Players with 50 to 300 songs: **time** (about 200 hand actions instead of 2) and **one catalog / one riff library**. This is a convenience reason, a real one but not unmistakable.
- Teachers, band leaders, transcribers with hundreds of songs: **very strong** reason; one run replaces an afternoon.
- Anyone who wants the Watch folder to cope with a dump of many songs at once.

## 3. How much work the Demo costs on a real library (FR-002, measured and estimated)

### 3.1 Computer time (measured)

See 2.1: Demo (30 runs of 10) about 3.3 minutes against Full (one run) about 4.3 minutes, same order, noise included. Other presets, Full build, median of 3, from SS-AUD-16 section 3 (generated 40-bar songs): retune to Drop D 100 songs 36 s, 300 songs 83 s; printed sheets 100 songs 56 s, 300 songs 126 s. Real songs are longer than these; the owner's earlier notes give about 0.8 s per song on a 4-core PC for real libraries (not re-measured).

### 3.2 Large libraries: the 10-song steps get the hand work, not the CPU

The computer time is similar in Demo and Full (3.1); what the Demo adds is the **waiting for 30 starts** and the hand work between them.

### 3.3 Hand work per run (estimate; method stated)

Cheapest path for a patient user, counted from the screen flow (Start tab, 3 steps; the app remembers its settings between runs): in Explorer select the first 10 files (click the first, Shift-click the tenth = 2), cut (Ctrl+X = 1), open a "done" folder (about 2), paste (Ctrl+V = 1), return to the songs folder (about 1) = **about 7 actions**, plus **1 click** on Process in the app, plus a wait of the measured run time. That is **about 8 actions per run, 24 for 30 songs, about 240 for 300 songs**; at roughly 2 seconds per action that is about 8 minutes of hand work for 300 songs on top of the computer time. This is an estimate from counting steps, not a stopwatch test; a user who does not know the "move the finished songs away" trick takes much longer or gives up (SS-AUD-15-01).

## 4. The moment of upgrade (FR-003)

**What the user sees** when the cap bites (1.2): a yellow notice with the sentence and a plain-text address. The notice does **not** say: the price (USD 17), that it is a one-time purchase with free 1.x updates, the 14-day refund, or what to do to continue. The header button "Buy the full version" is the only clickable route, with a tooltip that says "a few songs".

**Clicks to the store:** 1 (the header button, visible all the time) opens the paid Gumroad page in the default browser. There the price (USD 17) and the "14-day money back guarantee" label are shown (public page data, 2026-11-20). The checkout is the next click; so **2 clicks to the payment form** (the 2nd is Gumroad's, estimate). From the plain-text link in the notice it is 4 or more (select, copy, open browser, paste, Enter).

**What happens to settings and results after buying (read from code):**
- Settings, presets and last-used choices live in `%AppData%\ScoreShaper` (`SettingsStore.cs:35`, name `ProductInfo.Name`); the Demo and the Full version use the **same folder**, so a user who starts the full program finds everything as it was. (Not run in the window; read from code.)
- Results: the output folder is plain files, nothing is tied to the edition. The riff-library register is stored inside the output folder (`PartRegister.Load(settings.Output.OutputFolder)`, `BatchProcessor.cs:119`), so a library started in the Demo continues in the full version.
- The full zip is a separate folder; there is no installer and no key. The user unzips and starts it; the Demo folder can be deleted. The first start shows the Windows warning again (new file).
- Songs the Demo already finished are skipped as "already exist" by the full version too, so nothing is done twice (default "If file exists: Skip").

SS-AUD-15-03 (Medium): the upgrade moment is too weak. The notice is text only, does not name the price, one-time purchase, free updates or refund, offers no next step for the cap itself, and the tooltip hides the number 10. Proposal text: see 6.1.

SS-AUD-15-04 (Medium): the Demo zip's quick start, guide and version history never mention the Demo or its limit, and the Gumroad paid page does not state it either (BR-004: "no limit that the store page does not state"). The demo product's title and the proposed itch.io top section do state it, so the rule is kept in spirit, but a user who opens only the paid page or only the quick start is surprised.

SS-AUD-15-05 (Low): on the Gumroad demo page the link text reads "https://s070s.gumroad.com/l/scoreshape" with a stray "r" after it (the link target itself is correct). Also the demo product is priced in EUR with a suggested pay-what-you-want of 2, while the paid product is in USD (public page data 2026-11-20).

SS-AUD-15-06 (Info): the always-visible "Buy the full version" button is not a nag screen (no pop-up, no delay, no repeat); it stays within BR-004.

## 5. How respected paid music tools split trial and full version (sources, 2026-11-20)

| Tool | Free side | Paid side | Source |
|---|---|---|---|
| Guitar Pro 8 | 7-day free demo with all features | EUR 69.95; refund only if not yet activated, up to 30 days | https://www.guitar-pro.com/download-guitar-pro (FAQ on the page) |
| Transcribe! | Free evaluation period, all features | USD 39 one-time | https://www.seventhstring.com/xscribe/buy.html |
| AnthemScore 6 | Trial: first 30 seconds of each song, 100 transcriptions in total | Lite EUR 31.42 to Studio EUR 107.27 one-time, activation key | https://www.lunaverus.com/ |
| Capo | Free edition without time limit | Pro USD 39.99 a year (Mac) | https://supermegaultragroovy.com/products/capo/pricing/ |
| Soundslice | Free plan | Plus USD 5 a month | https://www.soundslice.com/plans/ |

Range of normal practice: a **time limit** with every feature (Guitar Pro, Transcribe!), a **per-item cap** (AnthemScore 30 seconds per song and 100 in total), or a **free tier with fewer features** (Capo, Soundslice). ScoreShaper's "every feature, 10 songs per run, no time limit" is the **most generous** of these, and the only one a patient user can complete by repetition. That is a deliberate owner choice (honest, no time bomb); the price is that the reason to pay must be explained, because the product does not enforce it.

## 6. Options that make the paid difference clear (FR-004)

Rows are ordered from least to most change. "Honesty" = whether today's store texts ("every feature", "10 songs per run", "no nag screens") stay true.

| # | Option | Effect on how convincing the Demo stays | Honesty of today's texts | Code work | Texts to change |
|---|---|---|---|---|---|
| A | **Leave the Demo as it is; explain the difference better** (a Demo-vs-Full table on both pages; clearer message in the app) | Unchanged: users still try everything | Stays true | Small: wording of the notice and tooltip, the "processed" count fix (SS-AUD-15-02), clickable link | Both store pages, quick start, guide, demo zip docs |
| B | **A: plus "10 new songs per run"** (the cap counts only songs not yet made; finished songs are skipped without using up the 10) | **More** generous: a patient user needs 30 clicks and no file moving for 300 songs. Fixes the "stuck" problem (01) but weakens the reason to pay | Stays true if "10 new songs per run" replaces "10 songs per run" | Small to medium: `LeaveOutSongsBeyondLimit` must know which songs already have output | Limit wording everywhere; changes the owner's limit semantics (BR-003: owner's yes) |
| C | **Whole-library catalog only in Full** (Demo catalog covers 10 songs: already true) | Unchanged | Already true; say it | None | Say it in the table |
| D | **Riff library across songs / Watch folder full-only** | Lowers the Demo's convincing power for the two features most people have never seen | **"Every feature" becomes false**; the text must change | Medium (switch on `IsDemo` in three places) | Every store text that says "every feature" |
| E | **A mark on demo PDF sheets** (small footer "Made with the ScoreShaper Demo") | Sheets are the most visual feature; a mark limits their use as free practice material and shows the sheet came from the Demo | Needs one new sentence in the store pages; no longer "no limit the page does not state" if unstated | Small in `SheetPdfWriter` | Store pages, guide |
| F | **A different cap** (5, 25 or 50 songs per run) | 5 weakens the test of "my own songs come out right"; 25 or 50 lets small libraries finish in one go | "10" appears in about 30 places; each must change | Trivial constant, many texts | Every text with "10 songs" |

Not proposed: a total cap of songs, a time limit, a nag screen or an unlock by key (all excluded by BR-004 or the owner's earlier decisions).

### 6.1 Texts for option A (paste-ready; owner approves before they go anywhere)

**Notice after a Process run (replaces the current sentence; needs the two code fixes of SS-AUD-15-01/-02 to be true):**

> Demo version: 10 of 300 songs were saved in this run (the demo saves at most 10 songs per run). To continue with the next 10, move the finished songs out of your songs folder and press Process again. The full version (USD 17 once, free 1.x updates, 14-day refund) processes all of them in one run: Buy the full version (button, top right).

**Tooltip of the header button:** "The demo saves 10 songs per run. The full version processes your whole library in one run. USD 17 once, 14-day refund."

**Gumroad paid page and demo page and itch.io, one table (in the description, below "How it works"):**

| | Free Demo | Full version (USD 17 once) |
|---|---|---|
| Presets and settings, sheets, Preview, Play | all | all |
| Process | the first 10 songs per run | every song in one run |
| Catalog of a whole library in one file | 10 songs per run | whole library |
| Riff library across all your songs | within the runs you make | one run for the whole library |
| Updates | - | free for every 1.x version |
| Refund | - | 14 days |

(Riff-library row: confirmed by the measurement in 2.2; the Demo gives the same result in more runs.)

**Line in the Demo's quick start and guide:** "The free demo saves at most 10 songs per Process run. Preview, all presets and all settings work fully. To do the next 10 songs, move the finished ones out of the songs folder."

## 7. Findings summary

| ID | Severity | Finding |
|---|---|---|
| SS-AUD-15-01 | High | The Demo repeats the same 10 songs on a second run, says "10 of 300 processed" when 0 were, and never explains how to continue |
| SS-AUD-15-02 | Medium | "N of M songs were processed" counts exact copies and other skips as processed |
| SS-AUD-15-03 | Medium | The upgrade notice is a plain-text link without price, one-time purchase, refund or next step; tooltip hides the number |
| SS-AUD-15-04 | Medium | Demo zip documents never mention the limit; Gumroad paid page does not state it |
| SS-AUD-15-05 | Low | Gumroad demo page: broken link text, EUR price with a pay-what-you-want suggestion |
| SS-AUD-15-06 | Info | The always-visible Buy button is not a nag screen |
| SS-AUD-15-07 | High | The product does not enforce a reason to pay (most generous demo of its field): for libraries under about 30 songs the Demo is the whole product. The reason for larger libraries (effort, one catalog) exists but is nowhere stated |
| SS-AUD-15-08 | Info | Preview, exact-copy detection, settings, presets and Play are unrestricted in the Demo; this is a strength for trust |

## 8. Recommendation (a question for the owner)

Do you want me to keep the limit at 10 songs per run and the Demo as complete as it is, and ask a build task for: (1) the corrected count and the "how to continue" message, (2) the clearer upgrade notice and tooltip with price, one-time purchase and refund, (3) the Demo-vs-Full table on the paid Gumroad page, the demo page, itch.io and in the Demo's quick start - all in plain text, with no feature taken out and no new limit? Reasons: the data show that the Demo is generous and honest, that its real weakness is not the limit but that nobody is told what the full version saves (SS-AUD-15-01, -03, -04, -07), and that option A is the only one that needs no change of what the stores already promise. Option B (count only new songs) is the next step if you decide the stuck second run is too hard on patient users, at the cost of a weaker reason to pay.

Not verified: the itch.io page and its refund rules (429 today); the Demo window itself was not driven by hand (the command-line Demo runs the same processor, but the notice display, the Buy button opening the browser and shared settings after the upgrade are read from code); the Watch-folder cap in the live window; the exact position of the refund label on the rendered Gumroad page.

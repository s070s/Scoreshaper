# SS-AUD-16 - Proof, guarantees, value in numbers and a free sample pack

Written 2026-11-20. Audit only: no code, store page or setting was changed. Severity scale as in the task (Critical = no or wrong result ... Info = noted).
Every number below says whether it was **measured** (with the command), **read from a public page** (URL and date) or is an **estimate** (with its method).

## 0. Short answer

- A visitor today finds **no proof from other people at all** on the Gumroad pages (0 ratings, no quotes, no sales or download counts shown) and **no price-side promise except the 14-day refund** on the paid Gumroad page. The itch.io page could not be read today (itch.io answered "429 Too Many Requests" to my page requests), so its state is taken from the owner's own notes.
- The 14-day refund can be kept on Gumroad (its own rules allow the seller to set it and Gumroad itself can refund up to 90 days); on itch.io the page does not state any refund, and I could not read itch.io's refund rules today (see 2.3).
- True numbers exist and are good: see section 3 (retune, practice loops, printed sheets, measured on generated demo songs).
- A free sample pack of about 0.5 MB built from generated demo songs is proposed in section 4.
- USD 17 sits in the middle of what comparable tools cost (section 5).

## 1. Proof from other people

### 1.1 What each public page shows today (read 2026-11-20)

| Page | Ratings / reviews | Quotes | Counts (sales, downloads, views) | Other trust items |
|---|---|---|---|---|
| Gumroad paid, s070s.gumroad.com/l/scoreshaper | 0 ratings, average 0 (page data `ratings.count` = 0) | none | none shown (`sales_count` empty) | 14-day refund label, SHA-256 line, FAQ, 7 pictures, no video yet (the YouTube link is still an owner step) |
| Gumroad demo, s070s.gumroad.com/l/scoreshaper-demo | 0 ratings | none | none shown | demo video present (8 covers incl. 1 video), no refund label, no summary or details (Platform, Version) |
| itch.io, s070s.itch.io/scoreshaper | **not read** (429 from itch.io today) | unknown, none expected | owner's notes 2026-11-16: 13 views since 2026-10-01, 2 collections, 0 downloads since the 2026-11-08 re-upload | AI disclosure "Yes", comments on |

SS-AUD-16-01 (High): No page shows any proof from a person other than the owner. For an unsigned program from an unknown seller this, together with the Windows warning, is the main reason to stay on the demo or leave. Nothing can be done about it with text alone; it needs real users (1.2).

SS-AUD-16-02 (Medium): The only "proof" the pages offer that does not depend on other people is a long list of claims (tested on 10,000 files, every file checked note by note, 498 tests). None is backed by a link or number a visitor can check, except the SHA-256 line. Section 3 gives measured numbers that can replace "fast". The "10,000 files, 0.8 s per song" statement comes from earlier owner notes and was **not re-measured** here; on this PC with 3-track, 40-bar generated songs the figures are in section 3.

### 1.2 Plan to earn the first honest quotes (never invented, never bought)

Rules: a quote is used only when the person wrote it and said yes to its use with their name or first name and role; the owner never writes, edits meaning or pays for a quote; a quote from someone who got a free copy says so ("received a free copy").

| Source | How | When | What to ask |
|---|---|---|---|
| Creators and teachers of SS-SALE-05 (free full copy, commission) | In the first mail, the free copy comes with one sentence: "If it saves you time, I would be glad to quote one line from you; if not, tell me what broke." | 7 to 10 days after they received it | One question: "What did you use it for, and what did it save you or not?" plus "May I quote you? How should I name you?" |
| Demo users who reply to the Gumroad demo email (STORE-LISTING 9f) | Already asks for replies; add one line: "If it worked for you, one sentence I may quote would help me a lot." | In the same email | Same two questions |
| itch.io comments and devlog replies | Answer every comment; when someone says it worked, ask for permission to quote it, or for a rating | As they come | Permission, wording stays theirs |
| First buyers | Personal thank-you with the same question; Gumroad's "Review request after 3 days" workflow is only allowed after USD 100 earned and the first payout (SS-1B) | After the first sale | A rating on the store page |

Target: 3 real quotes before the community posts of SS-1-POSTS; until then the pages show the honest line "New and made by one developer; every question is answered personally" instead of an empty quote slot.

### 1.3 Where two or three quotes go (exact places)

- **Gumroad paid page** (`release/gumroad-description.html`): directly after the three numbered uses and the "How it works" paragraph, before the heading "What can ScoreShaper do?". Format: one heading `<h3>What people say</h3>`, then up to three lines `"quote" - First name, role (received a free copy)`.
- **Gumroad demo page**: same place (after "How it works"), one quote only, preferably about the demo ("tried it on my own songs").
- **itch.io**: in the top section of STORE-LISTING 9a, between the "How it works" line and "Try it free"; a second copy of the best quote in the "Download & install instructions" is not needed.
- **Covers/screenshots**: later one quote card as screenshot 8 (made like the other covers); not before quotes exist.
- Until quotes exist: leave the slot out entirely. An empty "What people say" heading would be worse than none.

## 2. Guarantees next to the price

### 2.1 What stands where today

| Promise | Gumroad paid page | itch.io page | In the app / zip |
|---|---|---|---|
| 14-day refund | Yes: Gumroad's own refund label "14-day money back guarantee" is set (page data `refund_policy.title`, updated 2026-11-08). Its exact position on the rendered page was not checked (no browser run). | **No** (STORE-LISTING section 5 lists "-" for itch.io) | not mentioned |
| One-time purchase, free 1.x updates | In the summary line under the title ("One-time purchase, free 1.x updates.") and in the text ("One purchase. No subscription.") | In the long description (STORE-LISTING), not next to the price | Demo notice says "the full version", no price |
| Works offline, no account | In the details block ("No internet connection required; works offline; no account required") but far from the price | same | Quick start |
| Support promise | Only the generic "Questions" heading; no promise of a reply time | not stated | Help > Support lists both store pages |
| Price | USD 17 (page data `price_cents` 1700) | USD 17 minimum | not shown in the app |

SS-AUD-16-03 (High): itch.io states no refund while Gumroad does. A buyer who compares the two pages sees a guarantee only on one. The owner can refund from the itch.io dashboard (the payments documentation lists refunds as adjustments to payouts, 2026-11-20), so the promise can be kept; it must be written on the page.

SS-AUD-16-04 (Medium): "One-time, free updates, offline, no account" are spread over summary, details and FAQ. None stands beside the Buy button as one line.

SS-AUD-16-05 (Medium): The support promise has no reply time. A visitor cannot judge "one developer" support. Only the owner can decide which time he can keep.

### 2.2 Lines to put beside the price (paste-ready; owner publishes)

**Gumroad paid page, summary field (shown under the title; replaces the current summary):**

> A Windows program (zip, 65 MB). USD 17 one-time, free 1.x updates, 14-day money-back guarantee. Works offline, no account.

**Gumroad paid page, first line of the description (above "Try the free demo first"):**

> **USD 17 once. Free updates for every 1.x version. 14-day money-back guarantee: if it does not work with your songs, write to me and you get all your money back. Works offline, no account, no subscription.**

**Gumroad refund policy field (Product tab > Settings > "Specify a refund policy"; the title already exists; add this as fine print, which makes the policy clickable):**

> If ScoreShaper does not work on your PC or with your files, write to me within 14 days of the purchase and you get a full refund. I do not ask for a reason.

**itch.io, first line of the description and the "Download & install instructions" field (add a last paragraph):**

> USD 17 once, free updates for every 1.x version. 14-day refund: if it does not work for you, message me on this page within 14 days and I refund the purchase. Works offline, no account.

**Support promise (owner decides the time; the text below uses 2 working days as a placeholder):**

> Questions or problems? Message me on this page. I answer within 2 working days (I am one developer in Greece) and fix reported problems first.

### 2.3 Can the 14-day promise be kept under each store's own rules?

| Store | Source and date | What it says | Verdict |
|---|---|---|---|
| Gumroad | https://gumroad.com/help/article/51-what-is-gumroads-refund-policy and https://gumroad.com/help/article/335-custom-refund-policy , read 2026-11-20 | The seller sets the policy per product ("a 30-day money-back guarantee or a firm no-refunds policy"), shown on the product page; Gumroad reserves the right to refund within 90 days to prevent chargebacks; EU consumers have a 14-day withdrawal right that Gumroad honours even for "no refunds" products; Brazilian consumers 7 days. | **Yes, can be kept.** A 14-day promise matches the EU 14-day right and is shorter than Gumroad's 90-day discretion, so the promise is the minimum the buyer gets anyway. |
| itch.io | https://itch.io/docs/creators/payments , read 2026-11-20 (refund passages only); itch.io's own buyer refund page was **not readable today (429)** | Payments docs: "itch.io will refund payments on your behalf when necessary"; refunds after a payout are deducted from a later payout. | **Probably can be kept**, because refunds exist and are charged to the seller; **not verified** against itch.io's refund rules. Check once more (owner or a later run) before writing the line on the page. |

Not verified: that Gumroad shows the refund label next to the Buy button (page data says it is set; rendering not seen); that itch.io lets the owner refund after the 30-day payout window (unread).

## 3. Value in numbers

### 3.1 Timed runs of the real program (measured)

PC: 6-core Intel i5-9600K, 32 GB RAM, NVMe SSD, Windows 11. Program: command-line tool built from the repository source (HEAD 1ffad3d, Full edition; same processing as the window) in a temp folder. Songs: 100 and 300 generated demo songs (3 tracks guitar, bass, drums; 40 bars; 6 sections; about 20 KB each; made by a seeded script, original music, never `input/`). Command, one per row, each started fresh with an empty output folder, three repetitions, median reported, run through `heavy.mjs`:

`ScoreShaper.Cli.exe --input <songs folder> --output <empty folder> --preset "<preset>"`

| Job | Preset | Songs | Median | The 3 runs (s) | Median per song |
|---|---|---|---|---|---|
| Retune a folder to Drop D | Retune to Drop D | 100 | 36.4 s | 40.0, 36.4, 22.8 | 0.36 s |
| same | same | 300 | 82.7 s (1.4 min) | 82.7, 85.7, 59.4 | 0.28 s |
| Practice loops with speeds 70/85/100 % and a speed-up file | Practice loops at 70, 85 and 100% | 100 | 87.0 s | 87.0, 112.5, 58.4 | 0.87 s |
| same | same | 300 | 259.6 s (4.3 min) | 269.7, 259.6, 170.8 | 0.87 s |
| Printed sheets (PDF per part and instrument, plus Guitar Pro file) | Printable practice sheets per instrument | 100 | 56.2 s | 56.2, 51.5, 67.4 | 0.56 s |
| same | same | 300 | 125.6 s (2.1 min) | 186.8, 125.6, 89.1 | 0.42 s |

How far to trust the numbers: the PC also ran other agents' jobs during the first repetitions, so the repetitions spread widely; the fastest repetition (run 3, quietest) is given in the sentences as the best case. The songs are shorter and simpler than a real library (the owner's earlier notes give about 0.8 s per real song on a 4-core PC over 10,000 real files; **not re-measured**), so the sentences say "generated songs". All 18 runs exited with code 0 and no song failed. Raw numbers and scripts: `docs/audits/SS-AUD-15-16-measurements/`.

Output size (measured from 3 songs of the loops run): 98 files, 348 KB, about 33 files per song; the sheets run: 24 PDFs of about 48 KB for 2 songs.

### 3.2 Manual time (not measured)

An honestly timed manual version needs a person and Guitar Pro (not installed here, and an agent cannot click through its menus with a stopwatch). **It is therefore not measured.** Owner step of about 10 minutes: open one generated demo song in Guitar Pro 8 (made with the script in the measurements folder), start a stopwatch, change every track to Drop D keeping the sounding pitch, save, stop; repeat for the practice-loop job (cut four sections, three speeds each, save the files) and for one printed sheet; write the three times down. Until then **no sentence may say "saves hours" or compare with manual work**. If a number is wanted before that, it can only be shown as an estimate: 1 to 3 minutes per song for the retune by hand (an assumption, not a measurement), which would make 300 songs 5 to 15 hours.

### 3.3 Three true sentences (paste-ready; each is backed by 3.1)

1. **"300 songs retuned to Drop D in about 1.4 minutes"** (82.7 s median, 59 s in the quietest run; 6-core PC, generated 40-bar songs, every note checked).
2. **"300 songs cut into practice loops at 70, 85 and 100 % speed, with a speed-up file, in about 4 minutes"** (259.6 s median, 171 s quietest; about 33 files per song).
3. **"300 songs turned into printable notes-and-tab sheets in about 2 minutes"** (125.6 s median, 89 s quietest).

Suggested wording on the pages: "Measured on a 6-core PC with 300 generated songs of 40 bars; longer real songs take longer."

SS-AUD-16-06 (Medium): today's store text says "Tested on 10,000 files: about 0.8 seconds per song on an ordinary 4-core PC". It is the right kind of statement but has no date, PC or method on the page, and could not be reproduced here (the 10,000 files are not part of this audit). Replace it by sentences 1 to 3 with their conditions, or add the method.

SS-AUD-16-07 (Medium): no manual-time comparison exists. The text "saves them hours of manual cutting" (STORE-LISTING section 3, long description) has no measurement behind it (BR-003: no claim without a measurement). Do the owner step in 3.2 first, then add one sentence.

## 4. Free sample pack proposal

Goal: something a visitor can open **without running the app** and without the Windows warning, built only from generated demo songs (never `input/`, never real artists' music). Sizes are measured from real runs of the program on generated songs 001 to 006, and 10 songs for the catalog.

| File | What it shows | Made with | Measured size |
|---|---|---|---|
| `loops/` - 4 sections of one song, each as .gp and .mid at 100 %, 85 %, 70 % and a speed-up file (32 files) | Practice loops at practice speeds | preset "Practice loops at 70, 85 and 100%" on Demo Song 001 | about 116 KB (98 files, 348 KB for 3 songs) |
| `retuned/` - Demo Song 004 as .gp and .mid in Drop D, with the original next to it | A song retuned, every note keeping its pitch | preset "Retune to Drop D" | the .gp about 5 KB; 28 KB with report and catalog |
| `sheets/` - 6 PDF sheets of one song (Guitars, Bass, Drums, two sections each) | Printable notes-and-tab sheets | preset "Printable practice sheets per instrument" on Demo Song 005 | 6 PDFs of about 48 to 52 KB = about 300 KB |
| `catalog/catalog.html` and `catalog.csv` | A catalog page: key, tuning, tempo, length, level for 10 songs | preset "Library catalog only" | 6 KB for both |
| `README.txt` | What every file is, how to open it (Guitar Pro 7 or 8 for .gp; any MIDI player for .mid; any PDF viewer), that the songs are generated and the sheets came from ScoreShaper, the trademark note, the two store links | written by hand | 2 KB |

**Total about 0.5 to 0.6 MB, about 0.5 MB as a zip (estimate: the sum of the measured files; the zip itself was not built).** All songs are generated and original, so there is no rights issue. The existing `release/images/sample-sheet.pdf` stays as the one-page quick look.

Where it goes:
- **itch.io:** a second free download next to the Demo, named "Sample pack (free, no program needed)", ticked "This file is a demo and can be downloaded for free" (same step as the planned sample sheet). Mention it in the top section: "A free sample pack shows the results without installing anything."
- **Gumroad:** a free (price 0) product "ScoreShaper sample pack", linked from the paid and the demo page, or an extra file on the demo product.
- **Website of SS-SALE-09** (free host): the same zip, and the PDF pages as images, so a search visitor sees results before any download.
- **Posts and videos:** the link goes in the first comment where the group's rules allow.

Honesty: the README says in its first line that the songs are generated demo songs, not a real artist's music; nothing in the pack comes from `input/`. The sales plan's "no free copies for the public" concerns the program, not sample outputs.

Out of scope here: building the pack into the release (a fix task after the owner's yes). The generator and the four commands used for the sizes are in `docs/audits/SS-AUD-15-16-measurements/` (`gen.mjs`, `pack.sh`).

SS-AUD-16-08 (High): a visitor cannot see a single result of the program without installing an unsigned file (only one sample PDF page exists, and it is not yet on itch.io: an owner open step). The pack removes the install step before the first proof.
SS-AUD-16-09 (Low): the pack's .gp files need Guitar Pro; the .mid and PDF files do not. The README must say so.

## 5. Price check (read 2026-11-20, public pages, GET only)

| Tool | What it is | Price found | Source |
|---|---|---|---|
| Guitar Pro 8 | The editor ScoreShaper works with | EUR 69.95 (regular; EUR 48.97 in the Black Friday 2026 sale); upgrade from older versions EUR 34.95; 7-day free full demo | https://www.guitar-pro.com/blog/p/60864-black-friday-2026-enjoy-exclusive-deals-on-guitar-pro-and-mysongbook ; demo terms https://www.guitar-pro.com/download-guitar-pro |
| mySongBook (Guitar Pro) | Tab subscription | EUR 40 per year regular (EUR 20 in the sale) | same blog post |
| Transcribe! | Slow-down and transcribe audio, one-time | USD 39 (1 copy), USD 31 each for 2-4, free evaluation period first | https://www.seventhstring.com/xscribe/buy.html |
| Soundslice | Online tab/notation player | Free; Plus USD 5/month or USD 50/year; Teacher USD 20/month or USD 200/year | https://www.soundslice.com/plans/ |
| Capo (Mac, iPhone, iPad) | Learn songs from audio | Free edition; Pro USD 39.99/year (Mac), USD 19.99/year (iPhone/iPad); Capo Pro 4 sold once for USD 99 at music retailers | https://supermegaultragroovy.com/products/capo/pricing/ |
| AnthemScore 6 | Audio to sheet music, one-time | Lite EUR 31.42, Professional EUR 42.26, Studio EUR 107.27; trial limited to the first 30 seconds of each song and 100 transcriptions in total | https://www.lunaverus.com/ |
| MuseScore Studio | Notation editor | Free (open source) | https://musescore.org/en/download |
| Songsterr Plus | Tab site subscription | Price not readable from the static page; the page lists plan features only | https://www.songsterr.com/plus |
| Moises, Anytune, Ultimate Guitar Pro, Amazing Slow Downer, TuxGuitar | practice / tab tools | **Price not retrievable** (pages render prices with scripts, or answered 403/404 to a plain page request) | - |

Counted: 7 tools with a verified price; 5 more named, price not retrievable. This is fewer than "about ten" and is stated plainly instead of filled from memory.

**Verdict.** USD 17 sits where a buyer expects it. It is below every one-time desktop tool in the table that does a comparable amount of work (Transcribe! USD 39, AnthemScore Lite EUR 31, Guitar Pro EUR 69.95) and above the free editors. Tools in this group that are cheaper than USD 17 are subscriptions by the month (Soundslice Plus USD 5/month), which a one-time buyer compares by year (USD 50/year, so USD 17 is under one third of one year). Two things matter more than the number: the other one-time tools in the table all offer a try-first period, and ScoreShaper's demo is such a period; and the table shows how common the "free tier plus paid" split is, so the demo is not unusual.
SS-AUD-16-10 (Info): Keep USD 17 (BR-004). The sales plan's "no price cut below USD 14" stays consistent with the table.

## 6. Findings summary

| ID | Severity | Finding |
|---|---|---|
| SS-AUD-16-01 | High | No page shows any proof from another person (0 ratings, no quotes, no counts) |
| SS-AUD-16-02 | Medium | Claims on the pages (10,000 files, note-by-note checks) have no checkable number or method |
| SS-AUD-16-03 | High | itch.io states no refund, Gumroad does |
| SS-AUD-16-04 | Medium | One-time, free updates, offline and no account are not next to the Buy button |
| SS-AUD-16-05 | Medium | The support promise has no reply time |
| SS-AUD-16-06 | Medium | "0.8 seconds per song" has no PC or method on the page; replace with the measured sentences |
| SS-AUD-16-07 | Medium | "Saves hours" has no manual-time measurement behind it (owner step needed) |
| SS-AUD-16-08 | High | A visitor cannot see any result without installing an unsigned file; the sample pack fixes this |
| SS-AUD-16-09 | Low | Sample pack: the .gp files need Guitar Pro |
| SS-AUD-16-10 | Info | USD 17 sits where a buyer expects it; keep it |

## 7. Questions for the owner

1. **One decision (recommendation):** Do you want a fix task that adds the free sample pack (section 4), the guarantee lines beside the price (2.2), the three measured sentences (3.3) and the refund line on itch.io, and that waits to add quotes until real ones exist (1.2)? Reasons: the audit found no proof from other people today (SS-AUD-16-01), the strongest honest substitutes are things a visitor can open without installing (SS-AUD-16-08) and numbers with their conditions (3.3), and none of them costs money or needs anything invented.
2. Which support reply time can you keep (2.2 uses 2 working days as a placeholder)?
3. Will you do the 10-minute manual timing of 3.2 in Guitar Pro 8, so that one honest comparison sentence can be added?

Steps only the owner can do: publish every page text (store logins); time the manual job; ask creators, teachers and demo users for quotes (SS-SALE-05); check itch.io's refund rules page and that the dashboard can refund after payout (itch.io blocked this audit's page requests with 429).

Not verified: the itch.io page and its refund rules (429 today); where Gumroad renders the refund label; the zip size of the sample pack (summed, not built); manual timings (none); prices of Moises, Anytune, Ultimate Guitar Pro, Amazing Slow Downer, Songsterr Plus and TuxGuitar (not readable by a plain page request).

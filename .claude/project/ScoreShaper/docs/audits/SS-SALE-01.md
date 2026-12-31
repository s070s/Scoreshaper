# SS-SALE-01 – Audit of the four public pages as a buyer

Read on 2026-11-20 with plain GET requests only (no login, no click on buy, download, follow, comment or form). Page
data was read from the page source, covers and screenshots were looked at as images. The built-in browser tools were
not used, so nothing was opened in a tab.

Pages: itch.io `https://s070s.itch.io/scoreshaper`, Gumroad paid `https://s070s.gumroad.com/l/scoreshaper`, Gumroad demo
`https://s070s.gumroad.com/l/scoreshaper-demo`, YouTube `https://www.youtube.com/watch?v=T64GUHOSEKM`.

Severity scale (task BR-001): Critical = no or wrong result, data loss, cannot get through the first run; High = likely
refund or abandoned demo; Medium = confusion or friction; Low = polish; Info = noted, no change needed.

## Counts

| Severity | Count |
|---|---|
| Critical | 0 |
| High | 2 |
| Medium | 10 (M1 to M10; M7 counted once, it is on both Gumroad pages) |
| Low | 11 (L1 to L11) |
| Info | 12 |

## 5-second test (what it does, that a free demo exists, where to click)

| Page | Knows what it does? | Knows a free demo exists? | Knows where to click? |
|---|---|---|---|
| itch.io | Partly. The cover says it; the first text line is "Try it free", the first heading is "Process Your Entire Guitar & Music Library at Once" (generic). | Yes (cover badge and first line). | No. "Try it free" is plain text, the "Download demo" button sits below the whole description. |
| Gumroad paid | Yes. Cover bullets plus the three uses at the top of the description. | Yes. First line "Try the free demo first" with the demo address. | Yes (the address is a link; the buy button is the default one). |
| Gumroad demo | Yes (cover bullets, "THIS IS A DEMO!"). | Yes. | Yes (the free-download button). |
| YouTube | Yes, from the video itself (59 s); the description says nothing about what it does. | Yes ("Free demo + full version at"). | Partly: two links to the store pages, no direct demo link. |

## Compared with STORE-LISTING.md section 9a (itch.io)

| 9a item | Live on 2026-11-20 |
|---|---|
| Top section (three uses, how it works, "Try it free") | Missing. A one-line "Try it free" is there, not a link |
| `demo-loop.gif` below the top section | Missing |
| FAQ above "Technical information" (Windows warning first) | Missing |
| "Download & install instructions" with SHA-256 | Missing (no text in that field, page shows none) |
| `sample-sheet.pdf` as free demo file "Sample practice sheet (free)" | Missing (two files only: ScoreShaper, ScoreShaper Demo) |
| `screenshot-7-sheet.png`, moved to first place | Missing (6 screenshots, first is the Split tab) |
| Cover `itch-cover-630x500.png` | Done (shows the sheet and "Free demo available") |
| New YouTube demo (9c) | The old video is embedded (see M8, M9) |
| Banner (`banner-1920x1080.png`, listing section 4) | Old banner on the page (see M2) |

## Findings

### itch.io

**High**
- **H1 – No Windows-warning text anywhere on the page.** No "More info, Run anyway", no FAQ, no install text. A buyer
  meets "Windows protected your PC" after the download with no warning from the page. Likely abandoned run or refund
  request. Fix: FAQ and install text (OWNER-STEPS.md SS-0-ITCH steps 6 and 7). Decision of 2026-11-16: the warning is
  explained before the download.
- **H2 – The demo cannot be reached by a click from the top of the page.** The first text line says "Try it free:
  download the demo" but it is bold text, not a link. The "Download demo" heading and button are under the Buy button
  area, below the full description. A guitarist who is not used to itch.io will look for a button and not find one.
  Fix: make "Try it free" a link to the "Download demo" heading on the same page (SS-SALE-02 step 1).

**Medium**
- **M1 – Top section 9a missing.** The page opens with "Process Your Entire Guitar & Music Library at Once" and
  "powerful Windows batch-processing tool", not the three headline uses with the three-step "How it works" (SS-0-ITCH step 4).
- **M2 – Old banner.** The banner behind the title is the old image: window title "ScoreShaper 1.1.0", no sheet, no "Free demo
  available". The new `banner-1920x1080.png` is not on the page (SS-SALE-02 step 2).
- **M3 – Screenshots.** Six screenshots; the first is the Split tab of a 1.1.0 build; the printed sheet
  (`screenshot-7-sheet.png`) is missing (SS-0-ITCH step 1). Redo all screenshots after 1.2.2.
- **M4 – No free sample sheet.** The file that proves the output without installing anything is not offered
  (SS-0-ITCH step 3).

**Low**
- **L1 – No GIF** under the top section (SS-0-ITCH step 5).
- **L2 – No "I made this" line.** The author name "George (s070s)" is shown and the AI disclosure is honest, but no sentence
  says that one developer made it and answers every comment (SS-SALE-02 step 3).
- **L3 – SHA-256 of the zip is not on the page** (comes with the install text, SS-0-ITCH step 7).

**Info**
- I1 – Cover is the new one (sheet plus "Free demo available").
- I2 – Title "ScoreShaper – Batch Guitar Pro, MIDI & MusicXML Processor" is searchable; price shows "Buy Now $17.00 USD or more".
  Both are fine for a tool; the "or more" is what itch.io always shows.
- I3 – The YouTube demo is embedded on the page (the itch.io part of SS-0-VIDEO-LINKS is done).
- I4 – Ten tags (batch, guitar, guitar-pro, MIDI, midi-to-tab, musicxml, practice, retune, tablature, transpose),
  category Tool, platform Windows, AI disclosure "AI Assisted, Code, Graphics, Text", trademark note present.
- I5 – Files: ScoreShaper (65 MB, version 1.2.1) and ScoreShaper Demo – free, 10 songs per run (65 MB, version 1.2.1). Updated
  2026-11-09.
- I6 – No comments yet; commenting needs an itch.io login (so nothing to read or answer).
- I7 – The checkout page (`/purchase`) was not read: itch.io answered "429 Too Many Requests" to the request. How a stranger
  without an itch.io account gets through checkout is not verified (see Not verified).

### Gumroad paid page

**Medium**
- **M5 – No video in the cover gallery.** Seven images, no YouTube link (SS-0-VIDEO-LINKS, paid part). The demo page has an
  uploaded video, the paid page does not.
- **M6 – The Windows warning is only in the FAQ at the bottom.** The summary line ("A Windows program (zip, 65 MB) with a
  quick start guide. One-time purchase, free 1.x updates.") does not mention it. Add a sentence before the buy button
  (SS-SALE-02 step 4).
- **M7 – A link to a ".zip" address in the "Download check" line.** The text `ScoreShaper-1.2.1-win-x64.zip` was turned into a link to
  `http://ScoreShaper-1.2.1-win-x64.zip`, which is an internet address (.zip is a real domain ending), not the file. A buyer
  who clicks it leaves the store, and anyone could register that address. Same on the demo page with
  `http://Demo-1.2.1-win-x64.zip`. Fix: remove the link from the text (SS-SALE-02 step 5).

**Low**
- **L4 – Screenshots show "ScoreShaper 1.2.0"** in the window title while the product is 1.2.1. Redo after 1.2.2.
- **L5 – No "I made this" line** in the description (seller "George (s070s)" is shown) (SS-SALE-02 step 3).
- **L6 – Search snippet starts with a web address.** The page description Google and Gumroad show begins "Try the free demo first:
  https://s070s…". Harmless; fixed if the demo line is moved after the first heading (optional).

**Info**
- I8 – Price USD 17 (not "name your price"), 14-day money back guarantee shown, details Platform / Version 1.2.1 / Reads Formats,
  SHA-256 line, trademark note, FAQ (Windows warning, files, Guitar Pro, key, offline) all present; first cover has the sheet and
  "Free demo available".
- I9 – 0 ratings, sales count hidden; seller "George (s070s)" not verified; profile page lists both products.

### Gumroad demo page

**Medium**
- **M7** (above) also applies: link to `http://Demo-1.2.1-win-x64.zip`.
- **M10 – No summary line and no details block.** The paid page tells a buyer Platform, Version, size and "One-time purchase";
  the demo page shows nothing of this above the long text (SS-SALE-02 step 6).

**Low**
- **L7 – Price in euro, pay-what-you-want.** Free demo is "EUR 0+" with a suggested EUR 2, the paid product is USD 17.
  It reads as two shops. Switch the demo to USD (SS-SALE-02 step 7).
- **L8 – Old first cover.** The first image is the old cover (no sheet), the paid page has the new one. Use `cover-1280x720.png` (SS-SALE-02 step 8).
- **L9 – The link text to the full product is split** ("…/l/scoreshape" linked, "r" not). The link target is correct
  (`https://s070s.gumroad.com/l/scoreshaper`); only the look is off.

**Info**
- I10 – Name "ScoreShaper-demo (limit 10 songs per run)" tells the limit at once; description starts with "THIS IS A DEMO!" and the
  link to the paid page; there is an uploaded video as the second cover.
- I11 – Download is one zip of 65 MB; description and FAQ are the same as the paid page.

### YouTube page

**Medium**
- **M8 – Title and description.** Title "ScoreShaper demo" is not a search phrase. The description is only "Free demo + full version at" and
  two links: no three lines on what it does, no trademark note, no "made by one developer" line (SS-1-VIDEO has the texts).
- **M9 – It looks like the first video, not the remade one.** Published 2026-10-07; the automatic thumbnail shows the app window
  cut off at the left edge and the line "Every part with key, difficulty level and original bars". The remade 60 s video
  (2026-11-06) may not be the one uploaded. Not verifiable from outside; the owner compares the file with the live video (SS-1-VIDEO step 1).

**Low**
- **L10 – No tags, chapters or captions**, the video has no music (the file is silent by design, see STORE-LISTING 6b).
- **L11 – No direct link to the free demo** in the description (only the two store pages).

**Info**
- I12 – 59 seconds, public, category Music, 8 views, 0 likes on 2026-11-20 (not a defect, it just shows how few have seen it).

## Not verified

- Checkout flow on itch.io (the `/purchase` page returned 429); how an itch.io visitor without an account buys or downloads.
- Mobile layout of the four pages.
- Comments on YouTube and itch.io (none readable without login on itch.io; YouTube comments load by script).
- Whether the video attached to the Gumroad demo cover is the remade or the old video (a 33 MB file; not played).
- The owner's dashboards: field names in OWNER-STEPS.md come from the store help pages and the pages' structure, not from a
  look at the logged-in dashboards.

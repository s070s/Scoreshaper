# ScoreShaper – store listing kit

Everything needed to put ScoreShaper on Gumroad, itch.io and similar small-creator stores.
Build the files with `pwsh release/make-release.ps1` (zip) and `pwsh release/make-images.ps1` (covers).

> **1.2.2 texts.** The Play button, the notes strip, the front page with three steps and the Demo-or-Full table
> are in the texts below. Check Play and the notes strip once in the built Full and Demo zips before the pages go live;
> checksums are filled in at release.

## 1. Before the first sale

1. **Product name (done).** The product is called **ScoreShaper** (chosen 2026-10-07; it was TabWizard
   before the first sale). "Score" fits tabs, MIDI and MusicXML alike, so MIDI-only users feel addressed
   too, and "Shaper" says the app reshapes songs in many ways. ScoreForge was dropped because a
   different ScoreForge is already sold on itch.io. The name has no "Guitar Pro" trademark in it; the
   texts only say it *works with* Guitar Pro files and carry the trademark note. The code folders keep
   the old internal name GuitarProWizard; buyers never see it.
2. **Seller name (done).** The license texts and the program say "s070s". On each store, use your
   store user name; the store shows the buyer who sells.
3. **License keys (decided: none).** The app does not check keys, so the license key was removed from the
   paid Gumroad Content tab (owner, 2026-11-08); a later version could check keys (for example through Lemon Squeezy).
4. **Signing (decided: none, no paid code signing ever).** The exe is not signed, so Windows shows
   "Windows protected your PC" and "Unknown publisher" the first time a downloaded copy starts, and again for
   a new version; it does not go away with use. The pages, the quick start guide and the user guide say so
   before and after the download: click "More info", then "Run anyway". On Windows 11 PCs with Smart App Control
   switched on there is no "Run anyway" and ScoreShaper cannot run; the texts say so, name the 14-day refund
   and point to the free Demo as the way to test a PC before paying.
5. **Taxes.** Gumroad, itch.io (when "collect taxes" is on), Payhip, Lemon Squeezy and Paddle handle
   EU VAT for you. Income tax in your own country stays your job.
6. **Legal check.** The EULA is a plain-language starting point, not legal advice; have it read once
   by a lawyer if sales grow.

## 2. Price

**Recommended: USD 19, one-time purchase, free updates for version 1.x.**

Both stores **USD 17** since 2026-11-08 (Gumroad was EUR 15 from 2026-10-28; itch.io USD 17 minimum since
2026-11-06).

- **Launch price:** USD 14 for the first two weeks (Gumroad "offer code" or itch.io "sale"). Early
  reviews matter more than the extra 5 dollars.
- **Teacher / school license (optional):** USD 49 for use on up to 5 PCs of one teacher or school.
- **itch.io:** set USD 17 as the minimum price and leave "Let people pay more" on.

Why this price:

- **Niche desktop tools** for musicians on these stores mostly sell between USD 9 and 29 one-time.
  Above about USD 30, buyers start comparing with full programs such as Guitar Pro itself, which costs
  several times more (check the current price before quoting it).
- **The buyer already owns Guitar Pro files** and often Guitar Pro. ScoreShaper is an add-on, not a
  replacement, so it should cost a fraction of Guitar Pro.
- **No subscription:** the app works offline and has no running costs; a one-time price fits what
  buyers of desktop tools expect and avoids refund requests.
- **Check after 50 sales:** if many buyers pay more than the minimum on itch.io, or almost nobody asks
  for a refund, try USD 24.

## 3. Texts

**Name:** ScoreShaper

**Store title (use it as the product name on every store, so searches find every task):**
ScoreShaper – Split, Transpose, Retune, Convert & Catalog Guitar Pro, MIDI & MusicXML Songs

**Tagline (short, about 80 characters):**
Split, transpose, retune and convert hundreds of Guitar Pro and MIDI songs at once.

**Short description (for cards and search, under 160 characters):**
Windows batch tool for Guitar Pro, MIDI and MusicXML: practice loops, transpose, retune, practice
speeds, MIDI to tab, track edits and a song catalog.

**First line of every description (lists all tasks once):**
Split into practice loops · Find repeated riffs · Edit tracks · Transpose or move to one key · Retune ·
Practice speeds · Convert MIDI to tab · Catalog and find duplicates

**Long description:**

> **USD 17 once. Free updates for every 1.x version. 14-day money-back guarantee: if it does not work with your
> songs, write to me and you get all your money back. Works offline, no account, no subscription.**
>
> **Before you download: Windows will ask you once.** ScoreShaper is made by one person and is not signed with a
> paid publisher certificate. So Windows shows "Windows protected your PC" and "Unknown publisher" the first time
> you open each downloaded copy, and again for a new version. Click **More info**, then **Run anyway**. Your browser
> may also say the zip "isn't commonly downloaded": choose Keep / Keep anyway (Edge) or Allow download (Firefox).
> Some Windows 11 PCs use Smart App Control, which blocks every unsigned program with no "Run anyway": ScoreShaper
> cannot run there (write to me within 14 days for a full refund). The free Demo lets you test your PC before you
> pay. No installer, no administrator rights, works offline, collects nothing.
>
> Practising songs means cutting them into small parts – intro, verse riff, solo, the tricky four
> bars – and often changing their key, tuning or speed. Doing that by hand in Guitar Pro or a MIDI
> editor takes minutes per song. ScoreShaper does it for your whole library at once, for guitarists,
> bassists, drummers and keyboard players alike.
>
> **What it does**
> - Cuts songs into parts by sections, every N bars, every N beats (down to one beat), by repeats, by
>   silent bars or into equal parts – or keeps whole songs.
> - Finds repeated riffs and leaves them out, so you practice each riff once.
> - Changes tracks: keep only guitars, remove drums for a backing track, merge or split tracks,
>   rename and reorder.
> - Writes out repeats and alternate endings as plain bars.
> - Transposes, or moves every song to one key (C/Am, G/Em …) – the key is found from the notes played.
>   Retunes guitars and basses (Drop D, Eb standard, your own tuning) while every note keeps its pitch.
> - Practice speeds: each part at 70 %, 85 %, 100 % … plus a speed-up file that gets faster each round.
> - Library tools: finds exact copies and songs with the same music, writes a sortable catalog
>   (key, tuning, tempo, techniques, difficulty level) and filters songs by tuning, key, tempo or level.
> - Saves Guitar Pro 7 (.gp) files and standard MIDI (.mid) files.
> - Prints practice sheets: a PDF with notes and tab for every part, engraved cleanly – rests tidied
>   by the beat, empty bars as multi-bar rests, chord boxes for the chords played – and checked note
>   by note against the part. A4 or Letter, normal or large notes.
> - Watch folder: new songs (for example downloads) are processed as soon as they arrive.
> - Listen to any part inside the app: select it and press Play. It uses the simple sound built into Windows, a
>   quick preview (not Guitar Pro's sound); no extra program needed.
> - See the whole part at a glance: a small strip next to Play shows every note, each track in its own colour, with
>   a line you can drag or click to move through the part while it plays.
> - Reads Guitar Pro 3 to 8 (.gp3, .gp4, .gp5, .gpx, .gp), MIDI, MusicXML, Capella and alphaTex files –
>   it even turns MIDI files into tablature.
> - Builds a riff library: every 1-bar riff of each instrument once across all your songs, even when a
>   riff comes back in another key or octave.
> - 40 ready-made presets, from "Practice loops of 4 bars, repeats left out" to "Printable practice sheets, one per instrument".
> - A full illustrated user guide (F1) and a Help menu with support details.
>
> **Safe and transparent**
> - Your original files are never changed.
> - Every saved file is opened again and checked before it counts as done; every transposed or retuned
>   song is compared note by note, and a note that cannot be played stops that song instead of changing it.
> - A report lists every part, its original bars and anything unusual; unexpected problems are saved
>   with their details, so they can be fixed quickly.
> - Preview shows the plan before anything is written.
>
> **Fast**
> Measured on a 6-core PC with 300 generated songs of 40 bars (longer real songs take longer):
> - 300 songs retuned to Drop D in about 1.4 minutes (every note checked).
> - 300 songs cut into practice loops at 70, 85 and 100 % speed, with a speed-up file, in about 4 minutes.
> - 300 songs turned into printable notes-and-tab sheets in about 2 minutes.
>
> **Demo or Full?**
>
> | | Free Demo | Full version (USD 17) |
> |---|---|---|
> | Songs saved per Process run | 10 | No limit |
> | All 40 presets and every setting | Yes | Yes |
> | Preview (the plan, before anything is written) | Yes, every song | Yes, every song |
> | Play and the notes strip | Yes | Yes |
> | Printable practice sheets | Yes | Yes |
> | Exact copies (moved to the Recycle Bin) | Yes | Yes |
> | One run, one catalog and one riff library for a whole library | No: 10 songs per run | Yes |
>
> **Requirements:** Windows 10 or 11 (64-bit). No installation, no account, no internet needed.
> To open the .gp results you need Guitar Pro 7 or 8 or another program that reads Guitar Pro 7
> files; any MIDI player opens the .mid results. Or listen to a part right in ScoreShaper with its Play button
> (Windows' simple built-in sound).
>
> *Guitar Pro is a trademark of Arobas Music. ScoreShaper is an independent product and is not
> made, endorsed or supported by Arobas Music.*

**Feature list (for stores with bullet fields):**
- Batch processing of whole folders
- Split by sections, bars, beats, repeats, silence or equal parts
- Repeated riff detection and duplicate removal
- Track changes: keep, remove, merge, split, rename, reorder
- Guitar Pro and MIDI output, every file verified
- Printable PDF practice sheets (notes and tab), checked note by note
- Watch folder for new songs
- Play any part inside the app (simple built-in Windows sound, a preview)
- MIDI to tablature conversion
- Transpose, move to one key, retune with exact pitches
- Practice speeds and speed-up files
- Song catalog, exact copies, same-music finder, filters by tuning, key, tempo and level
- Reads MusicXML, Capella and alphaTex too
- 40 presets plus your own
- Illustrated user guide and Help menu

**System requirements:** Windows 10/11 64-bit, 4 GB RAM (8 GB recommended for very large libraries),
200 MB free disk space plus room for the results.

**Tags / keywords:** guitar, guitar pro, tabs, tablature, midi, musicxml, practice, music, musician,
guitar teacher, batch, converter, splitter, transpose, retune, drop d, loops, riffs, catalog, windows,
tool, utility, midi splitter, midi transpose, midi practice, piano, keyboard, drums, bass.
For stores with a tag limit (itch.io allows 10): guitar pro, midi, tablature, practice, transpose,
retune, midi to tab, batch, musicxml, windows.

**FAQ:**
- *Why does Windows warn me when I start it?* The program is not signed with a paid publisher certificate (they
  cost money every year), so Windows cannot tell who made it and shows "Windows protected your PC" with "Unknown
  publisher". Click **More info**, then **Run anyway**. Windows asks once per downloaded copy; a new version asks
  again. If you see the older grey box "Open File - Security Warning", click **Run**. The program needs no installer
  or administrator rights, works offline and collects nothing. To check that your file is the one I published, run
  `Get-FileHash <zip file> -Algorithm SHA256` in PowerShell and compare it with the SHA-256 on this page.
- *Windows gives me no "Run anyway" button.* Your PC has Smart App Control switched on (Windows Security > App &
  browser control > Smart App Control settings). It blocks all unsigned programs and Windows offers no way around
  it for one program, so ScoreShaper cannot run on that PC. Write to me within 14 days for a full refund, and
  please do not turn Windows security off for it. The free Demo shows whether it starts on your PC before you pay.
- *Why did my browser warn about the zip?* Edge and Firefox warn about files that few people download. In Edge
  choose Keep, then Show more, then Keep anyway; in Firefox choose Allow download.
- *Does it change my files?* No, it only reads them. The one exception is optional: exact copies can be
  moved to the Windows Recycle Bin, from where they can be restored.
- *How sure is the key?* The key comes from the notes played. When several keys fit equally well (common
  in pentatonic riffs), the app lists them and lets you pick instead of guessing.
- *Do I need Guitar Pro?* Only to open the .gp results; the app itself does not need it.
- *Mac or Linux?* Windows only for now.
- *Does it work offline?* Yes, completely. It collects no data.
- *Some files failed – why?* A few damaged or unusual files cannot be read; the report gives the
  reason for each, and the rest of the run carries on.

**Refund policy text:**
If ScoreShaper does not work on your PC or with your files, write within 14 days and you get a full
refund.

**Support text:**
Questions or problems? Message me through this page; I reply within 1 week. Please mention the version number from the window
title and, if possible, attach the log.txt and report.csv files from the output folder's _reports folder. After a
"ScoreShaper hit a problem" message, please also attach the newest file from %LocalAppData%\ScoreShaper\logs.

## 4. Files to upload

| File | Use |
|---|---|
| `release/out/ScoreShaper-1.2.2-win-x64.zip` | The download (program, quick start, EULA, notices, version history) |
| `release/out/ScoreShaper-Demo-1.2.2-win-x64.zip` | The free demo (every feature; Process saves 10 songs per run): itch.io upload ticked "This file is a demo and can be downloaded for free"; Gumroad as a separate free product "ScoreShaper Demo" (price 0+) that links to the paid one |
| `release/images/cover-1280x720.png` | Gumroad cover, Payhip, Ko-fi, Lemon Squeezy product image |
| `release/images/thumbnail-600x600.png` | Gumroad thumbnail (square) |
| `release/images/itch-cover-630x500.png` | itch.io cover image |
| `release/images/banner-1920x1080.png` | itch.io page banner (Edit theme), social posts |
| `release/images/avatar-512.png` | Profile picture on Gumroad and itch.io |
| `release/images/screenshot-1-results.png` … `-6-library.png` | Screenshots (all stores): results, split, tracks, duplicates, pitch, library |
| `release/images/screenshot-7-sheet.png`, `release/images/sample-sheet.pdf` | A printed sheet page (original riff, no artists' music): add as a store image; the PDF can be a free sample download |
| `release/video/ScoreShaper-demo-16x9.mp4` | 59-second demo: YouTube, itch.io "Gameplay video or trailer" (not in Git; see section 6b) |
| `release/video/ScoreShaper-demo-9x16.mp4` | Same demo, vertical: YouTube Shorts, TikTok, Reels |
| `release/video/short-retune-drop-d-*.mp4`, `short-practice-loops-*.mp4`, `short-printable-sheets-*.mp4` | One short video per task (16x9 for YouTube, 9x16 for Shorts, TikTok, Reels); texts in section 9c |
| `release/images/demo-loop.gif`, `release/video/demo-loop.mp4` | 6–10 s loop (folder in → Preview → Process → sheet): itch.io description, Reddit posts |

## 5. Live stores (set up 2026-10-07)

Both pages went live on 2026-10-07. What was set, so a later update keeps it the same:

| Setting | Gumroad – s070s.gumroad.com/l/scoreshaper | itch.io – s070s.itch.io/scoreshaper |
|---|---|---|
| Name | Full store title (section 3) | `ScoreShaper`; tagline as short description |
| Price | USD 17 since 2026-11-08 (product recreated that day to drop a stuck "Video link provided after purchase" line; was EUR 15, before that USD 19); the free demo is still in EUR | Paid, minimum USD 17 (was USD 19; seen 2026-11-06), buyers may pay more |
| Launch price | Code **LAUNCH**, USD 5 off, until 2026-10-21; every code removed 2026-10-28 (a USD code no longer matches the EUR price) | Sale "Launch sale", 26 % off, until 2026-10-21, ScoreShaper only |
| Owner test | A 100 % code limited to 1 use | A download key (works only when the page is Public; delete it after the test) |
| License keys | None: removed from the Content tab 2026-11-08, the app does not check keys | – |
| Refund | 14 days, text from section 3 | 14 days: add the line of section 9a after you have checked itch.io's refund rules (the owner can refund from the itch.io dashboard) |
| Taxes | Gumroad handles VAT | Payout mode "Collected by itch.io, paid later" (itch.io handles VAT); W-8BEN tax form on file: 0 % US withholding under the US–Greece treaty |
| Payouts | Bank account, weekly, USD 100 minimum | Chosen when requesting the first payout |
| Discovery | Discover category Music & Sound Design > Instruments > Guitar; tags (set 2026-10-28, chosen by how many Gumroad products use them): guitar pro, midi, tablature, guitar, guitar tabs, practice, guitar lessons, transpose, midi to tab, musicxml; shown only after the first real sale and Gumroad's review | Tags: guitar pro, midi, tablature, guitar, practice, transpose, retune, midi to tab, musicxml, batch; new pages appear in search after itch.io's review (can take days) |
| Other | Follow-up email workflow "Review request after 3 days" saved as draft: Gumroad allows publishing only after USD 100 earned and a first payout | AI disclosure: **Yes** (Graphics, Text & Dialog, Code; the app was built with Claude). Comments on. Theme: banner image, links and buttons #0067C0 |
| Profile | Name "George (s070s)", bio, avatar, Inter font, highlight #0067C0, Products page | Display name "George (s070s)", account type "Developing and uploading games" |

**Free demo (live since 2026-10-28):** itch.io: the demo zip is a second upload on the ScoreShaper page, marked "This
file is a demo and can be downloaded for free" ("Download demo" button). Since 2026-11-08 both itch.io zips are
pushed with butler (channels `windows` and `windows-demo`), so the download counters carry over to new versions. Gumroad: a separate free product,
s070s.gumroad.com/l/scoreshaper-demo (old address /l/xtgmtj redirects there; "ScoreShaper-demo (limit 10 songs per run)", pay what you want from 0), with the same
cover gallery and texts; its description must link to the public page s070s.gumroad.com/l/scoreshaper (never the
gumroad.com/products/…/edit address, which only the owner can open).

**Download & install instructions (itch.io field):** the text of section 9a (browser step, unzip, double-click
ScoreShaper.exe, "More info" → "Run anyway", the Smart App Control case, the SHA-256 compare line);
QUICK-START.txt explains the three steps of the front page. Requirements: Windows 10 or 11 (64-bit), no account or internet.

**Rules to keep:** never buy your own product to unlock Gumroad Discover or fake reviews (both stores treat it as
fraud); keep the AI disclosure honest; one-time test purchases with the 100 % code or a download key are fine.

## 6. Updating the stores with a new version

1. Gumroad: product → **Content** → replace the zip; update the checksum line and the version detail.
2. itch.io: always with **butler** (`C:/Users/GS/butler/butler.exe`, logged in as s070s), never by hand: a push
   updates the same upload, so its download counter and the itch.io app updates carry over:
   `butler push release/out/ScoreShaper-<version>-win-x64.zip s070s/scoreshaper:windows --userversion <version>`
   `butler push release/out/ScoreShaper-Demo-<version>-win-x64.zip s070s/scoreshaper:windows-demo --userversion <version>`
   Then update the SHA-256 in the "Download & install instructions" field.
3. Gumroad **Emails → New email** to tell buyers about the update; post an itch.io **Devlog**.

### 6b. Demo video – how it was made (redo after big UI changes)

Made 2026-10-07 with FFmpeg (free, open source; installed with `winget install Gyan.FFmpeg`). Steps:
1. **Demo songs, no real artists' music:** 40 original songs written as alphaTex (guitar, bass, drums), 80 bars
   each with sections Intro, Verse, Pre-chorus, Chorus, Bridge, Interlude, Solo, Outro and 8 different riff bars per
   section, then converted with the CLI presets "Whole songs as Guitar Pro files" (songs 1–30) and "Whole songs as MIDI
   files" (31–40; called "Whole song → Guitar Pro" and "Whole song → MIDI" in 1.2.1). Short or repetitive songs collapse into a single part after duplicates are removed, which makes the
   splitting look weak; with 80 varied bars every song gives 4 parts.
2. The folder was mapped to a drive letter (`subst T: <folder>`) so the app shows `T:\Guitar Tabs` and
   `T:\Practice Parts`; the app settings were backed up first and restored afterwards (`subst T: /d` at the end).
3. A PowerShell script drove the app with Windows UI Automation (choose the preset, Process, Show all settings, open
   the tabs and the tuning list) and saved frames of the window with PrintWindow at 8 frames per second,
   including the open drop-down lists.
4. FFmpeg put the frames on captioned blue backgrounds with a slow zoom, added a title and an end card, cross-faded
   the scenes and wrote 16:9 and 9:16 MP4 files with a silent sound track (add music on YouTube or TikTok).

**Redone for 1.2.2 (how-to videos and the TikTok/Reels set, with sound).** Same steps 1 to 3, with these changes:
- The window is saved as single frames (the front page, the open preset list, the run, the results) together with the
  box of every clicked element, which UI Automation reports; FFmpeg then cuts one scene per click: the window picture
  zoomed to the click, a yellow box on the clicked element, a large caption (top of the picture; in 9:16 nothing in
  the bottom fifth or the right edge), a soft tick on every click, and a two-second end card ("Free demo, link in
  description" on YouTube, "link in profile" on TikTok and Instagram). The result is shown in the first seconds.
- **Sound, no third-party music:** the demo songs' own MIDI files (the files ScoreShaper wrote) are played by
  FluidSynth 2.6.2 (free, LGPL-2.1+, from github.com/FluidSynth/fluidsynth/releases) with the MuseScore General
  sound bank (MIT licence, from ftp.osuosl.org/pub/musescore/soundfont/MuseScore_General/). Both were put in a
  temporary folder, nothing installed. FFmpeg's `loudnorm` sets every video to -14 LUFS (two passes, peak -1.5 dB).
- The sheet picture of the print video is page 1 of a PDF that ScoreShaper wrote, turned into a picture with
  `pdftoppm` (Poppler).
- Thumbnails (1280×720) and `.srt` files are made from the same scenes; the drive letter is removed with
  `subst T: /d` and the app settings are restored byte for byte after the last frame.

## 7. Other small-creator stores

| Store | Good for | Notes |
|---|---|---|
| **Payhip** | Simple shop, low fees, handles EU VAT | Same zip and texts; supports license keys and coupons. |
| **Ko-fi Shop** | If you already have Ko-fi followers | 0% fee on the paid plan; upload the zip as a digital product. |
| **Lemon Squeezy** | Software sellers, license keys with an API, VAT handled | Good choice if a later version should check license keys. |
| **Paddle** | Larger sales volume | Needs a business review; handles all taxes as merchant of record. |
| **Microsoft Store** | Most trusted for Windows users, no SmartScreen warning, also works on PCs with Smart App Control | On hold. Needs an MSIX package and a developer account; registration is free for individuals (since September 2025); more work, but solves the unsigned-app warning. |

Start with **Gumroad + itch.io** (fast, no review), add **Lemon Squeezy** or **Microsoft Store** later.

## 8. Release checklist

- [ ] Version number raised in `Directory.Build.props` and `release/CHANGELOG.txt` updated
- [ ] `pwsh release/make-release.ps1` – all tests pass, zip made (or download the zip from the green
      GitHub build of that commit: Actions → Build → ScoreShaper-win-x64)
- [ ] Zip tested on a second PC (unzip, start, Preview, Process on a few songs)
- [ ] Screenshots and covers up to date (`pwsh release/make-images.ps1` after new screenshots)
- [ ] Store pages filled in, prices and launch code set
- [ ] Test purchase made on each store
- [ ] Demo video still matches the app (section 6b)
- [ ] SHA-256 checksum (`.sha256.txt` next to the zip) added to the page, so buyers can check the file

## 9. Paste-ready texts (written 2026-11-06)

For the strangers-only push in the sales plan (kept in the project's handoffs notes: handoffs/ScoreShaper/docs/SALES-PLAN.md). Every number here matches 1.2.2: 40 presets, the demo saves
10 songs per run, USD 17 on itch.io and Gumroad. Discount: Gumroad code WELCOME25 (USD 12.75) and an
itch.io sale of 25 % (USD 12.75), both for 14 days from the first post; replace `<END DATE>` with that day + 14.

### 9a. itch.io page

**Gumroad summary field (shown under the title; paid page):** A Windows program (zip, 65 MB). USD 17 one-time,
free 1.x updates, 14-day money-back guarantee. Works offline, no account.

**Top of the description (paste above "Process Your Entire Guitar & Music Library at Once"; bold as shown):**

> **USD 17 once, free updates for every 1.x version. 14-day refund: if it does not work for you, message me on
> this page within 14 days and I refund the purchase. Works offline, no account.**
>
> **Before you download: Windows will ask you once.** ScoreShaper is made by one person and is not signed with a
> paid publisher certificate. So Windows shows "Windows protected your PC" and "Unknown publisher" the first time
> you open each downloaded copy, and again for a new version. That is Windows being careful about an unsigned
> program, not a virus report. **Two clicks:** click **More info**, then **Run anyway**. Your browser may also say
> the zip "isn't commonly downloaded": choose Keep / Keep anyway (Edge) or Allow download (Firefox). Only do this
> for the file from this page. Some Windows 11 PCs use Smart App Control, which blocks every unsigned program with
> no "Run anyway": ScoreShaper cannot run there, and you get a full refund within 14 days. The free demo below lets
> you test your PC before you pay. No installer, no administrator rights, works offline, collects nothing, never
> changes your song files.
>
> **Practise smarter with the Guitar Pro files you already have.**
>
> **1. Practice loops in one click** – every song cut into its sections or 4-bar loops, each riff once, at 70, 85
> and 100 % speed, with printable notes-and-tab sheets.
>
> **2. Your whole folder in your tuning** – retune or transpose hundreds of songs to Drop D, Eb standard or any key;
> every note is checked, so nothing comes out unplayable.
>
> **3. MIDI to tab and a clean library** – MIDI files become tablature, duplicates are found, and you get a
> sortable catalog by key, tuning, tempo and difficulty.
>
> **How it works:** 1. pick your songs folder · 2. pick what to do (40 ready-made presets) · 3. press Preview, then
> Process. Your original files are never changed.
>
> **Try it free:** the demo below has every feature and saves 10 songs per run. A sample practice sheet (PDF) is a
> free download too.
>
> **Demo or Full?**
>
> | | Free Demo | Full version (USD 17) |
> |---|---|---|
> | Songs saved per Process run | 10 | No limit |
> | All 40 presets and every setting | Yes | Yes |
> | Preview (the plan, before anything is written) | Yes, every song | Yes, every song |
> | Play and the notes strip | Yes | Yes |
> | Printable practice sheets | Yes | Yes |
> | Exact copies (moved to the Recycle Bin) | Yes | Yes |
> | One run, one catalog and one riff library for a whole library | No: 10 songs per run | Yes |

Then insert `release/images/demo-loop.gif` as an image right below this block (Edit → description → image button).

**Above "Technical information", add the FAQ heading and the questions from section 3** (the three Windows and browser questions first). Before you paste the 14-day refund lines, check itch.io's own refund rules once (its buyer refund page was not readable on 2026-11-20); the payments documentation says itch.io refunds payments on the seller's behalf and charges them against later payouts.

**"Download & install instructions" field (Edit → Uploads, below the files):**

> 1. Download the zip. If your browser says it is not commonly downloaded, choose **Keep** (Edge: "..." > Keep >
>    Show more > Keep anyway; Firefox: Allow download).
> 2. Right-click the zip, **Extract All**.
> 3. Double-click **ScoreShaper.exe**. No installation, no administrator rights.
> 4. Windows shows "Windows protected your PC" the first time: click **More info**, then **Run anyway**. This is
>    because the program is not signed with a paid certificate, so Windows shows "Unknown publisher". Windows asks
>    once per downloaded copy and again for a new version. If a grey box "Open File - Security Warning" shows
>    instead, click **Run**.
> 5. If Windows blocks it and shows **no** "Run anyway" button, your PC uses Smart App Control, which blocks every
>    unsigned program. ScoreShaper cannot run there; write to me within 14 days for a full refund. Please do not
>    turn Windows security off for it. The free demo lets you test your PC before you pay.
> 6. QUICK-START.txt explains the three steps on the front page; F1 opens the full guide.
>
> Check the file (optional): in PowerShell run `Get-FileHash <zip file> -Algorithm SHA256` and compare the result
> with this SHA-256 of ScoreShaper-1.2.2-win-x64.zip:
> SHA-256: (filled in at release)
>
> Needs Windows 10 or 11 (64-bit). No account, no internet.
>
> USD 17 once, free updates for every 1.x version. 14-day refund: if it does not work for you, message me on this
> page within 14 days and I refund the purchase. Works offline, no account.

**Uploads:** add `release/images/sample-sheet.pdf`, name it "Sample practice sheet (free)", tick "This file is a demo
and can be downloaded for free". **Screenshots:** add `screenshot-7-sheet.png` and move it to first place.
**Cover:** the new `itch-cover-630x500.png`. **Video:** the new YouTube demo (9c).

### 9b. itch.io devlogs (Edit → Devlog → Create new post; type "Update" for the first, "Release" for the second)

**Devlog 1 – title:** ScoreShaper 1.2.0: printable practice sheets, riff library, watch folder

> Version 1.2.0 is out. What is new:
> - **Printable practice sheets:** every part as a PDF with notes and tab, checked note by note against the part.
>   The preset "Printable practice sheets per instrument" gives one compact sheet per instrument.
> - **Riff library:** the preset "1-bar riffs, each once in all songs" keeps every riff once across your whole
>   folder, even when it comes back in another key or octave.
> - **Watch folder:** new songs (for example downloads) are processed as soon as they arrive.
> - Help menu and a full illustrated guide (F1); vocals are recognised by name, voice sound or lyrics.
>
> Buyers get it free (every 1.x update is free). Not sure yet? The free demo has every feature and saves 10 songs
> per run. I made ScoreShaper myself and answer every comment here.

**Devlog 2 – title:** Free demo: try ScoreShaper on your own songs

> There is now a free demo. Every preset and setting works, Preview is unlimited, and Process saves 10 songs per
> run, enough to see your own songs come out as practice loops, retuned files or printed sheets. No time limit, no
> account, no nag screens. Download it from the ScoreShaper page with the "Download demo" button. If something
> does not come out right, tell me in the comments: I fix reported problems first.

### 9c. YouTube texts (YouTube Studio → Upload; Shorts use the 9x16 files, the same title and the first line)

Description footer for every video (paste under the 3 lines):

> Free demo (10 songs per run) and full version:
> itch.io: https://s070s.itch.io/scoreshaper
> Gumroad: https://s070s.gumroad.com/l/scoreshaper
> Made by one developer (me). Demo songs are original, written for this video.
> Guitar Pro is a trademark of Arobas Music. ScoreShaper is an independent product and is not made, endorsed or
> supported by Arobas Music.

| Video | Title | 3-line description | Tags |
|---|---|---|---|
| `ScoreShaper-demo-16x9.mp4` | Turn a folder of Guitar Pro songs into practice loops, retuned files and printable tab sheets | Pick a folder of Guitar Pro, MIDI or MusicXML songs and one of 40 presets. ScoreShaper cuts every song into practice loops, retunes or transposes it, and prints notes-and-tab sheets. Your original files are never changed; every result is checked note by note. | guitar pro, guitar practice, tablature, practice loops, retune, drop d, midi to tab, guitar tabs, batch |
| `short-retune-drop-d-*.mp4` | Retune a whole Guitar Pro folder to Drop D in one click | Hundreds of tabs in E standard, you play in Drop D: one preset retunes them all. Every note keeps its pitch, and a note that cannot be played stops that song instead of changing it. Works for Eb standard, Drop C and your own tunings too. | drop d, retune guitar pro, guitar pro tuning, drop d tabs, eb standard, metal guitar, guitar pro |
| `short-practice-loops-*.mp4` | Every song cut into practice loops at 70, 85 and 100% speed | Each song is cut into its sections or 4-bar loops, each riff only once, saved at 70, 85 and 100 % speed plus a speed-up file. Open the loops in Guitar Pro or any MIDI player and practise slow to fast. | guitar practice, practice loops, slow down tabs, speed trainer, guitar pro, learn riffs |
| `short-printable-sheets-*.mp4` | Printable tab sheets for every riff, made from your Guitar Pro files | Every practice part becomes a PDF with standard notation and tab, one sheet per instrument, A4 or Letter. Rests are tidied, chords get chord boxes, and every sheet is checked note by note. | printable tabs, guitar tab pdf, sheet music, guitar pro to pdf, guitar teacher, practice sheets |

#### How-to videos for 1.2.2 (30–60 s each; the result shows in the first 5 seconds, then three clicks)

Each title starts with the phrase guitarists type into a search box. The 3-line description is pasted as three lines
(the `<br>` marks the line breaks), then the footer above. Files per video in `release/video` (not in Git): the two
formats `howto-<name>-16x9.mp4` and `howto-<name>-9x16.mp4`, the thumbnail `howto-<name>-thumb.png` and the subtitles
`howto-<name>.srt` (upload the .srt in YouTube Studio → Subtitles; the 9x16 file is the Short, same title).
The preset names are the 1.2.2 names; if a name changes, change it in the description and re-record that video.

| Name | Title | 3-line description | Tags |
|---|---|---|---|
| `howto-transpose` | How to transpose a Guitar Pro file (or a whole folder) | Wrong key for your voice or your band? ScoreShaper moves one song or a whole folder to C/Am, or up and down by any number of semitones.<br>Pick your folder, pick the preset "Songs moved to C/Am", press Process.<br>Every note is checked after the move, and your original files are never changed. | transpose guitar pro, guitar pro transpose, change key guitar tab, transpose tab, guitar pro, guitar tabs, batch transpose |
| `howto-midi-to-tab` | Convert MIDI to guitar tab (a whole folder at once) | You have MIDI files and want guitar tabs: ScoreShaper turns every MIDI file in a folder into a Guitar Pro file with notes and tab.<br>Pick your folder, pick the preset "Whole songs as Guitar Pro files", press Process.<br>Strings and frets are chosen for you, and your MIDI files are never changed. | midi to guitar tab, midi to guitar pro, convert midi to tab, midi to tablature, guitar pro, guitar tabs |
| `howto-retune` | Change the tuning of a Guitar Pro tab without changing the notes | Your tab is in E standard but you play in Drop D: ScoreShaper rewrites the frets so every note keeps its pitch.<br>Pick your folder, pick the preset "Songs retuned to Drop D", press Process; Eb standard, Drop C and your own tuning work the same way.<br>A note that cannot be played in the new tuning stops that song instead of being changed. | change tuning guitar pro, retune guitar pro, drop d tab, guitar pro tuning, eb standard, drop c, guitar tabs |
| `howto-slow-down` | Slow down a Guitar Pro tab for practice (70, 85 and 100% speed) | Learn a hard riff slowly: ScoreShaper cuts every song into 4-bar loops and saves each at 70, 85 and 100 % speed, plus one file that plays the loop at all three speeds.<br>Pick your folder, pick the preset "Practice loops of 4 bars at 70, 85 and 100 percent speed", press Process.<br>Open the files in Guitar Pro or any MIDI player and practise slow to fast. | slow down guitar pro, slow down tab, guitar practice, practice loops, speed trainer, learn riffs, guitar pro |
| `howto-print-tab` | Print a Guitar Pro tab as a PDF sheet | Print the riff you are stuck on: ScoreShaper makes a PDF with notes and tab for every practice part of your Guitar Pro songs.<br>Pick your folder, pick the preset "Printable practice sheets, one per instrument", press Process.<br>A4 or Letter; rests are tidied, chords get chord boxes, and every sheet is checked note by note. | guitar pro to pdf, print guitar tab, printable tabs, guitar tab pdf, sheet music, practice sheets, guitar teacher |

Thumbnails (1280×720, the result plus three or four words) and the voice-over text the owner may record (two
sentences, about 15 seconds; every video also works without it, the captions say the same):

| Name | Thumbnail words | Voice-over text (optional) |
|---|---|---|
| `howto-transpose` | Whole folder: C/Am | Your tabs are in the wrong key? Pick the folder, pick "Songs moved to C/Am" and press Process: every song is moved and every note is checked. |
| `howto-midi-to-tab` | MIDI → guitar tab | Got MIDI files and want tabs? Pick the folder, pick "Whole songs as Guitar Pro files" and press Process: you get a Guitar Pro tab for every song. |
| `howto-retune` | E standard → Drop D | Playing in Drop D but the tab is in E standard? Pick the folder, pick "Songs retuned to Drop D" and press Process: the frets change, the notes stay the same. |
| `howto-slow-down` | Practice at 70% speed | Want to learn a fast riff? Pick the folder, pick the 70, 85 and 100 percent preset and press Process: every loop comes at three speeds, slow to fast. |
| `howto-print-tab` | Print the riff as PDF | Need the riff on paper? Pick the folder, pick "Printable practice sheets" and press Process: you get a PDF with notes and tab for every part. |

### 9d. Promotion posts (owner posts; one group every 2–3 days)

**Before each post:** read the group's rules and sidebar; if it has a self-promotion thread or flair, use that; spend
a few days answering other people's questions first (about 9 helpful comments per own post); say plainly that you
made the tool; answer every comment; post the GIF or a video, not only a link; put the store link in the post body
or a first comment, as the group's rules allow. Replace any sentence that does not match your own experience with
one that does: posts must stay true.

**r/GuitarPro – title:** I made a tool that batch-splits Guitar Pro files into practice loops (free demo, feedback welcome)

> Cutting songs into small practice parts by hand in Guitar Pro takes ages, so I wrote a Windows program that does it
> for a whole folder: sections or 4-bar loops, each riff once, at 70/85/100 % speed, plus printable notes-and-tab
> PDFs. It also retunes or transposes whole folders (every note keeps its pitch) and turns MIDI into tab.
> Originals are never changed. There is a free demo that saves 10 songs per run: [link]. I'd really like to hear
> what breaks or what you'd want it to do.

**r/guitarlessons – title:** How I practise riffs: every song cut into 4-bar loops at 70/85/100 % speed

> A routine that works well: instead of playing a song top to bottom, cut it into 4-bar loops, drop the loops
> that repeat, and practise each one at 70 %, then 85 %, then 100 % before joining them. A loop counts as done
> when it is clean 3 times in a row at 100 %. Doing the cutting by hand takes ages, so I wrote a small Windows tool
> for it (ScoreShaper, free demo; full disclosure: I'm the developer). Happy to share the routine in more detail.

**r/LearnGuitar – title:** Slow-to-fast practice: what speeds and loop lengths work for you?

> One way to learn a new riff: a short loop at 70, 85 and 100 % speed, plus one file that speeds up a little each
> round. What speeds and loop lengths do you use? (I built a tool that makes these files from Guitar Pro tabs –
> free demo, I'm the developer – but I'm mostly curious how others do it.)

**r/metalguitar – title:** Retune a whole tab folder to Drop C in one go (every note keeps its pitch)

> Tabs come in every tuning, and you play in one. I wrote a Windows tool that retunes a whole
> folder of Guitar Pro files: every note keeps its pitch and gets a playable fret, and a song with a note that
> cannot be played is skipped and reported instead of being mangled. Works for Drop D, Eb, Drop C or your own
> tuning, and can also cut songs into riff loops. I'm the developer; free demo (10 songs per run) here: [link].

**r/Bass – title:** Bass-only practice files from a folder of Guitar Pro songs

> I made a Windows tool that takes a folder of Guitar Pro (or MIDI) songs and gives you just the bass, cut into
> sections or loops, at practice speeds, as Guitar Pro files and printable tab sheets. It can also retune to drop
> or your own tunings and remove the bass for play-along backing tracks. Free demo, I'm the developer, and
> I'd value feedback from bassists: [link].

**r/WeAreTheMusicMakers** (only in the self-promotion or feedback thread if the sub has one) **and r/midi – title:**
Split MIDI files by section and turn them into guitar tab, in batch

> I built a Windows tool that reads MIDI (and Guitar Pro / MusicXML) and splits each song by sections, bars or
> repeats, keeps or removes tracks, transposes or moves everything to one key, and writes MIDI or guitar tab. Built
> for practice material. I'm the developer; free demo: [link].

**Guitar Pro forum (tools / software board) and MuseScore forum (MusicXML board) – title:** ScoreShaper: batch split,
transpose and retune for GP / MIDI / MusicXML files (free demo)

> I made a Windows tool for batch work that Guitar Pro does one file at a time: split songs into practice
> parts, transpose or move to one key, retune with exact pitches, practice speeds, MIDI to tab, duplicate finder,
> catalog and printable PDF sheets. It reads GP3–8, MIDI, MusicXML, Capella and alphaTex and never changes the
> originals. Free demo (10 songs per run): [link]. Questions and bug reports welcome here.

**Discount announcement (store pages, end of each post, devlog comment):**

> Launch offer until `<END DATE>`: 25 % off – code **WELCOME25** on Gumroad (USD 12.75), or the itch.io sale
> (USD 12.75). The free demo stays free.

### 9e. Directory listings (owner submits; use the demo zip where the site wants a free download)

**AlternativeTo** (add as alternative to Guitar Pro, TuxGuitar and MuseScore; license "Commercial", platform Windows;
tags: guitar, midi, tablature, batch-processing, music-practice, transpose):

> ScoreShaper batch-processes folders of Guitar Pro, MIDI and MusicXML songs: splits them into practice loops,
> transposes or retunes them with exact pitches, makes practice-speed copies, converts MIDI to tab, finds
> duplicates, writes a song catalog and prints notes-and-tab PDF sheets. Originals are never changed. Free demo
> (10 songs per run); full version USD 17 one-time.

**KVR Audio product database** (category: Utility / Music software; format: Standalone, Windows): same text as
AlternativeTo, plus "Not a plug-in; runs as a standalone Windows program."

**Softpedia and MajorGeeks** (submit the demo zip; license "Demo"/"Shareware"):

> Short: Batch split, transpose, retune and print Guitar Pro, MIDI and MusicXML songs.
> Long: the AlternativeTo text, then "Demo limit: Process saves 10 songs per run; Preview and every setting
> work fully. No installation, no account, works offline."

### 9f. Gumroad email to demo takers (Emails → New email → audience: customers of "ScoreShaper-demo")

Send on the first post day. Gumroad may only allow emails after USD 100 earned and a first payout (as for the
review workflow); if the button is greyed out, skip this.

> **Subject:** 25 % off ScoreShaper until `<END DATE>`
>
> Hi, thanks for trying the ScoreShaper demo.
>
> If it worked on your songs, the full version processes every song in one run, with every 1.x update free. Until
> `<END DATE>` it is 25 % off with the code **WELCOME25**: https://s070s.gumroad.com/l/scoreshaper
>
> If something did not come out right, just reply to this email: I read every reply and fix reported problems
> first.
>
> George (s070s)

# ScoreShaper – store listing kit

Everything needed to put ScoreShaper on Gumroad, itch.io and similar small-creator stores.
Build the files with `pwsh release/make-release.ps1` (zip) and `pwsh release/make-images.ps1` (covers).

## 1. Before the first sale

1. **Product name (done).** The product is called **ScoreShaper** (chosen 2026-10-07; it was TabWizard
   before the first sale). "Score" fits tabs, MIDI and MusicXML alike, so MIDI-only users feel addressed
   too, and "Shaper" says the app reshapes songs in many ways. ScoreForge was dropped because a
   different ScoreForge is already sold on itch.io. The name has no "Guitar Pro" trademark in it; the
   texts only say it *works with* Guitar Pro files and carry the trademark note. The code folders keep
   the old internal name GuitarProWizard; buyers never see it.
2. **Seller name (done).** The license texts and the program say "s070s". On each store, use your
   store user name; the store shows the buyer who sells.
3. **License keys (decided: not checked by the app).** Gumroad creates a key per sale (done), so you can
   recognise buyers for support; a later version could check keys (for example through Lemon Squeezy).
4. **Signing (decided: none).** The exe is not signed. Windows shows "Windows protected your PC"
   until enough people have downloaded it; the quick start guide and the FAQ tell buyers to click
   "More info", then "Run anyway".
5. **Taxes.** Gumroad, itch.io (when "collect taxes" is on), Payhip, Lemon Squeezy and Paddle handle
   EU VAT for you. Income tax in your own country stays your job.
6. **Legal check.** The EULA is a plain-language starting point, not legal advice; have it read once
   by a lawyer if sales grow.

## 2. Price

**Recommended: USD 19, one-time purchase, free updates for version 1.x.**

Gumroad since 2026-10-28: **EUR 15** (about USD 17.50; the owner's choice), itch.io still USD 19.

- **Launch price:** USD 14 for the first two weeks (Gumroad "offer code" or itch.io "sale"). Early
  reviews matter more than the extra 5 dollars.
- **Teacher / school license (optional):** USD 49 for use on up to 5 PCs of one teacher or school.
- **itch.io:** set USD 19 as the minimum price and leave "Let people pay more" on.

Why this price:

- **Niche desktop tools** for musicians on these stores mostly sell between USD 9 and 29 one-time.
  Above about USD 30, buyers start comparing with full programs such as Guitar Pro itself, which costs
  several times more (check the current price before quoting it).
- **The buyer already owns Guitar Pro files** and often Guitar Pro. ScoreShaper saves them hours of
  manual cutting, but it is an add-on, not a replacement, so it should cost a fraction of Guitar Pro.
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

> Practising songs means cutting them into small parts – intro, verse riff, solo, the tricky four
> bars – and often changing their key, tuning or speed. Doing that by hand in Guitar Pro or a MIDI
> editor takes minutes per song. ScoreShaper does it for your whole library at once, for guitarists,
> bassists, drummers and keyboard players alike.
>
> **What it does**
> - Cuts songs into parts by sections, every N bars, every N beats (down to one beat), by repeats, by
>   silent bars or into equal parts – or keeps whole songs.
> - Finds repeated riffs (Patterns) and leaves out duplicates, so you practise each riff once.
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
> - Reads Guitar Pro 3 to 8 (.gp3, .gp4, .gp5, .gpx, .gp), MIDI, MusicXML, Capella and alphaTex files –
>   it even turns MIDI files into tablature.
> - Builds a riff library: every 1-bar riff of each instrument once across all your songs, even when a
>   riff comes back in another key or octave.
> - 42 ready-made presets, from "Practice loops: 4 bars, each once" to "Printable practice sheets".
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
> Tested on 10,000 files: about 0.8 seconds per song on an ordinary 4-core PC.
>
> **Requirements:** Windows 10 or 11 (64-bit). No installation, no account, no internet needed.
> To open the .gp results you need Guitar Pro 7 or 8 or another program that reads Guitar Pro 7
> files; any MIDI player opens the .mid results.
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
- MIDI to tablature conversion
- Transpose, move to one key, retune with exact pitches
- Practice speeds and speed-up files
- Song catalog, exact copies, same-music finder, filters by tuning, key, tempo and level
- Reads MusicXML, Capella and alphaTex too
- 42 presets plus your own
- Illustrated user guide and Help menu

**System requirements:** Windows 10/11 64-bit, 4 GB RAM (8 GB recommended for very large libraries),
200 MB free disk space plus room for the results.

**Tags / keywords:** guitar, guitar pro, tabs, tablature, midi, musicxml, practice, music, musician,
guitar teacher, batch, converter, splitter, transpose, retune, drop d, loops, riffs, catalog, windows,
tool, utility, midi splitter, midi transpose, midi practice, piano, keyboard, drums, bass.
For stores with a tag limit (itch.io allows 10): guitar pro, midi, tablature, practice, transpose,
retune, midi to tab, batch, musicxml, windows.

**FAQ:**
- *Does it change my files?* No, it only reads them. The one exception is optional: exact copies can be
  moved to the Windows Recycle Bin, from where they can be restored.
- *How sure is the key?* The key comes from the notes played. When several keys fit equally well (common
  in pentatonic riffs), the app lists them and lets you pick instead of guessing.
- *Do I need Guitar Pro?* Only to open the .gp results; the app itself does not need it.
- *Mac or Linux?* Windows only for now.
- *Why does Windows warn when I start it?* Windows warns about every program that few people have
  downloaded yet. Click "More info", then "Run anyway"; the warning goes away as more people use it.
- *Does it work offline?* Yes, completely. It collects no data.
- *Some files failed – why?* A few damaged or unusual files cannot be read; the report gives the
  reason for each, and the rest of the run carries on.

**Refund policy text:**
If ScoreShaper does not work on your PC or with your files, write within 14 days and you get a full
refund.

**Support text:**
Questions or problems? Message me through this page. Please mention the version number from the window
title and, if possible, attach the log.txt file from the output folder's _reports folder. After a
"Something went wrong" message, please also attach the newest file from %LocalAppData%\ScoreShaper\logs.

## 4. Files to upload

| File | Use |
|---|---|
| `release/out/ScoreShaper-1.2.0-win-x64.zip` | The download (program, quick start, EULA, notices, version history) |
| `release/out/ScoreShaper-Demo-1.2.0-win-x64.zip` | The free demo (every feature; Process saves 10 songs per run): itch.io upload ticked "This file is a demo and can be downloaded for free"; Gumroad as a separate free product "ScoreShaper Demo" (price 0+) that links to the paid one |
| `release/images/cover-1280x720.png` | Gumroad cover, Payhip, Ko-fi, Lemon Squeezy product image |
| `release/images/thumbnail-600x600.png` | Gumroad thumbnail (square) |
| `release/images/itch-cover-630x500.png` | itch.io cover image |
| `release/images/banner-1920x1080.png` | itch.io page banner (Edit theme), social posts |
| `release/images/avatar-512.png` | Profile picture on Gumroad and itch.io |
| `release/images/screenshot-1-results.png` … `-6-library.png` | Screenshots (all stores): results, split, tracks, duplicates, pitch, library |
| `release/images/screenshot-7-sheet.png`, `release/images/sample-sheet.pdf` | A printed sheet page (original riff, no artists' music): add as a store image; the PDF can be a free sample download |
| `release/video/ScoreShaper-demo-16x9.mp4` | 59-second demo: YouTube, itch.io "Gameplay video or trailer" (not in Git; see section 6b) |
| `release/video/ScoreShaper-demo-9x16.mp4` | Same demo, vertical: YouTube Shorts, TikTok, Reels |

## 5. Live stores (set up 2026-10-07)

Both pages went live on 2026-10-07. What was set, so a later update keeps it the same:

| Setting | Gumroad – s070s.gumroad.com/l/scoreshaper | itch.io – s070s.itch.io/scoreshaper |
|---|---|---|
| Name | Full store title (section 3) | `ScoreShaper`; tagline as short description |
| Price | EUR 15 since 2026-10-28 (was USD 19); the free demo is in EUR too | Paid, minimum USD 19, buyers may pay more |
| Launch price | Code **LAUNCH**, USD 5 off, until 2026-10-21; every code removed 2026-10-28 (a USD code no longer matches the EUR price) | Sale "Launch sale", 26 % off, until 2026-10-21, ScoreShaper only |
| Owner test | A 100 % code limited to 1 use | A download key (works only when the page is Public; delete it after the test) |
| License keys | Inserted on the Content tab (Insert → License key); one per sale | – |
| Refund | 14 days, text from section 3 | – |
| Taxes | Gumroad handles VAT | Payout mode "Collected by itch.io, paid later" (itch.io handles VAT); W-8BEN tax form on file: 0 % US withholding under the US–Greece treaty |
| Payouts | Bank account, weekly, USD 100 minimum | Chosen when requesting the first payout |
| Discovery | Discover category Music & Sound Design > Instruments > Guitar; tags (set 2026-10-28, chosen by how many Gumroad products use them): guitar pro, midi, tablature, guitar, guitar tabs, practice, guitar lessons, transpose, midi to tab, musicxml; shown only after the first real sale and Gumroad's review | Tags: guitar pro, midi, tablature, guitar, practice, transpose, retune, midi to tab, musicxml, batch; new pages appear in search after itch.io's review (can take days) |
| Other | Follow-up email workflow "Review request after 3 days" saved as draft: Gumroad allows publishing only after USD 100 earned and a first payout | AI disclosure: **Yes** (Graphics, Text & Dialog, Code; the app was built with Claude). Comments on. Theme: banner image, links and buttons #0067C0 |
| Profile | Name "George (s070s)", bio, avatar, Inter font, highlight #0067C0, Products page | Display name "George (s070s)", account type "Developing and uploading games" |

**Free demo (live since 2026-10-28):** itch.io: the demo zip is a second upload on the ScoreShaper page, marked "This
file is a demo and can be downloaded for free" ("Download demo" button). Gumroad: a separate free product,
s070s.gumroad.com/l/xtgmtj ("ScoreShaper-demo (limit 10 songs per run)", pay what you want from 0), with the same
cover gallery and texts; its description must link to the public page s070s.gumroad.com/l/scoreshaper (never the
gumroad.com/products/…/edit address, which only the owner can open).

**Download & install instructions (itch.io field):** unzip (right-click → Extract All), double-click
ScoreShaper.exe, on "Windows protected your PC" click "More info" → "Run anyway"; QUICK-START.txt explains the Start
tab. Requirements: Windows 10 or 11 (64-bit), no account or internet.

**Rules to keep:** never buy your own product to unlock Gumroad Discover or fake reviews (both stores treat it as
fraud); keep the AI disclosure honest; one-time test purchases with the 100 % code or a download key are fine.

## 6. Updating the stores with a new version

1. Gumroad: product → **Content** → replace the zip; update the checksum line and the version detail.
2. itch.io: **Edit tool** → upload the new zip, tick **Windows**, hide or delete the old file. Or with **butler**,
   so buyers get updates in the itch.io app:
   `butler push release/out/ScoreShaper-<version>-win-x64 s070s/scoreshaper:windows --userversion <version>`
3. Gumroad **Emails → New email** to tell buyers about the update; post an itch.io **Devlog**.

### 6b. Demo video – how it was made (redo after big UI changes)

Made 2026-10-07 with FFmpeg (free, open source; installed with `winget install Gyan.FFmpeg`). Steps:
1. **Demo songs, no real artists' music:** 40 original songs written as alphaTex (guitar, bass, drums), 80 bars
   each with sections Intro, Verse, Pre-chorus, Chorus, Bridge, Interlude, Solo, Outro and 8 different riff bars per
   section, then converted with the CLI presets "Whole song → Guitar Pro" (songs 1–30) and "Whole song → MIDI"
   (31–40). Short or repetitive songs collapse into a single part after duplicates are removed, which makes the
   splitting look weak; with 80 varied bars every song gives 4 parts.
2. The folder was mapped to a drive letter (`subst T: <folder>`) so the app shows `T:\Guitar Tabs` and
   `T:\Practice Parts`; the app settings were backed up first and restored afterwards (`subst T: /d` at the end).
3. A PowerShell script drove the app with Windows UI Automation (choose the preset, Process, Show all settings, open
   the tabs and the tuning list) and saved frames of the window with PrintWindow at 8 frames per second,
   including the open drop-down lists.
4. FFmpeg put the frames on captioned blue backgrounds with a slow zoom, added a title and an end card, cross-faded
   the scenes and wrote 16:9 and 9:16 MP4 files with a silent sound track (add music on YouTube or TikTok).
## 7. Other small-creator stores

| Store | Good for | Notes |
|---|---|---|
| **Payhip** | Simple shop, low fees, handles EU VAT | Same zip and texts; supports license keys and coupons. |
| **Ko-fi Shop** | If you already have Ko-fi followers | 0% fee on the paid plan; upload the zip as a digital product. |
| **Lemon Squeezy** | Software sellers, license keys with an API, VAT handled | Good choice if a later version should check license keys. |
| **Paddle** | Larger sales volume | Needs a business review; handles all taxes as merchant of record. |
| **Microsoft Store** | Most trusted for Windows users, no SmartScreen warning | Needs an MSIX package and a developer account (one-time fee); more work, but solves the unsigned-app warning. |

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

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
3. **License keys (decided: none for now).** The app does not check keys. Gumroad can still create a
   key per sale, so you can recognise buyers for support.
4. **Signing (decided: none).** The exe is not signed. Windows shows "Windows protected your PC"
   until enough people have downloaded it; the quick start guide and the FAQ tell buyers to click
   "More info", then "Run anyway".
5. **Taxes.** Gumroad, itch.io (when "collect taxes" is on), Payhip, Lemon Squeezy and Paddle handle
   EU VAT for you. Income tax in your own country stays your job.
6. **Legal check.** The EULA is a plain-language starting point, not legal advice; have it read once
   by a lawyer if sales grow.

## 2. Price

**Recommended: USD 19, one-time purchase, free updates for version 1.x.**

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
> - Reads Guitar Pro 3 to 8 (.gp3, .gp4, .gp5, .gpx, .gp), MIDI, MusicXML, Capella and alphaTex files –
>   it even turns MIDI files into tablature.
> - 39 ready-made presets, from "Practice loops: 4 bars, each once" to "Backing track without guitars".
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
- MIDI to tablature conversion
- Transpose, move to one key, retune with exact pitches
- Practice speeds and speed-up files
- Song catalog, exact copies, same-music finder, filters by tuning, key, tempo and level
- Reads MusicXML, Capella and alphaTex too
- 39 presets plus your own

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
| `release/out/ScoreShaper-1.1.0-win-x64.zip` | The download (program, quick start, EULA, notices, version history) |
| `release/images/cover-1280x720.png` | Gumroad cover, Payhip, Ko-fi, Lemon Squeezy product image |
| `release/images/thumbnail-600x600.png` | Gumroad thumbnail (square) |
| `release/images/itch-cover-630x500.png` | itch.io cover image |
| `release/images/banner-1920x1080.png` | itch.io page banner, social posts |
| `release/images/screenshot-1-results.png` … `-6-library.png` | Screenshots (all stores): results, split, tracks, duplicates, pitch, library |

## 5. Gumroad – step by step

1. gumroad.com → **New product** → type **Digital product**.
2. Name, price USD 19, description (section 3), cover 1280x720 and thumbnail 600x600.
3. **Content:** upload the zip. Optionally add the quick start text as a page.
4. **Settings:** turn on **"Generate a unique license key per sale"** – keys are not checked by the app
   yet, but they let you identify buyers for support and a later version can check them.
5. **Checkout:** add the refund policy text; leave "Allow customers to pay what they want" off or set
   the minimum to 19.
6. Add an **offer code** (for example LAUNCH, USD 5 off, 2 weeks).
7. Publish, buy it once yourself with a 100% offer code, and test the download on another PC.

## 6. itch.io – step by step

1. itch.io → **Upload new project**. Kind of project: **Downloadable**. Classification: **Tools**.
2. Pricing: **Paid**, USD 19 minimum, "Let people pay more" on. Turn on tax collection.
3. Upload the zip and tick **Windows** as its platform. The `.itch.toml` inside lets the itch.io app
   start the program with one click.
4. Cover image 630x500, screenshots, banner 1920x1080, description, tags (section 3).
5. Optional: upload new versions with itch.io's **butler** tool, so buyers get updates in the itch.io
   app:
   `butler push release/out/ScoreShaper-1.1.0-win-x64 <your-itch-name>/scoreshaper:windows --userversion 1.1.0`
6. Visibility: **Draft** → test the download → **Public**.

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
- [ ] SHA-256 checksum (`.sha256.txt` next to the zip) added to the page, so buyers can check the file

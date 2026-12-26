# ScoreShaper – store listing kit

Everything needed to put ScoreShaper on itch.io and similar small-creator stores. The Gumroad pages (paid and demo)
were deleted by the owner on 2026-11-22 (Gumroad shows a product in its search only after a first sale); Gumroad
lines below are history.
Build the files with `pwsh release/make-release.ps1` (zip) and `pwsh release/make-images.ps1` (covers).

> **1.2.3 texts.** The Play button, the notes strip, the front page with three steps, the Demo-or-Full table and One
> PDF per song are in the texts below; every store link (also the app's buy, Product page and Support links) is itch.io. Check Play and the notes strip once in the built Full and Demo zips before the pages go live;
> checksums are filled in at release.

> **2.0.1 and 2.0.2 texts (2026-12-08).** The long description, the feature list, the FAQ and devlog 3 (section 9b) name the
> Editor's menu bar, its one right-click menu, a key for every action, typing chords like Guitar Pro and dragging a
> whole song or joined parts with a gap setting. The itch.io pictures add `screenshot-8-editor-menu-bar.png` and
> `screenshot-9-editor-right-click.png` (section 4). The itch.io texts carry no price line.

> **2.1.0 texts (2026-12).** The long description, the feature list, the FAQ and devlog 4 (section 9b) name the 58
> score tools of the Editor's new Tools menu (also in the right-click menu), the Fretboard and Percussion panes, the
> maximized main window and the Guitar Pro rounding of MIDI-only values. The itch.io pictures add
> `screenshot-10-tools-menu.png` and `screenshot-11-fretboard.png` (section 4). The itch.io texts carry no price line.

> **2.1.1 texts (2026-12-10).** A bug-fix release: the long description gets a "2.1.1 fixes" line (Editor Play, menus,
> the selection and typing switches, lengths on rests), the files and checksums name 2.1.1, and devlog 5 (section 9b)
> tells the fixes. No new pictures.

> **2.7.0 texts (2026-12).** ScoreShaper is now described as an editor for guitar techniques, drums, song structure and
> text: the first line and the "Editor" feature list of `release/itch-description.html`, a "New in 2.7" list there (the
> 2.6 list is one line), the feature list and "New in 2.7.0" block below, and devlog 7 (section 9b). The itch.io texts
> carry no price line. The checksums in sections 9a still name 2.6.0 until the 2.7.0 zips are built.

> **2.9.0 texts (2026-12).** A "New in 2.9" list in `release/itch-description.html`, the feature list and the "New in 2.9.0" block below.
> No new store picture. The itch.io texts carry no price line.

> **2.8.0 texts (2026-12).** One new line for Editor stage 3 in the "New in 2.8" list of `release/itch-description.html`,
> in the feature list and in the "New in 2.8.0" block below, and one new store picture,
> `release/images/screenshot-12-voices-dynamics.png` (a song with two voices, dynamics and a title frame; add it after
> `screenshot-11-fretboard.png`). The itch.io texts carry no price line.

> **2.10.0 pictures (2026-12-20).** Screenshots 1 to 12 were retaken on 2.10.0 from real Metal tabs, and five new ones are added:
> `screenshot-13-piano-roll.png`, `screenshot-14-sound.png`, `screenshot-15-export-audio.png`, `screenshot-16-tuner.png` and
> `screenshot-17-audio-addon.png` (section 4). The covers, banner and thumbnail were made again from the new sheet picture.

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

**USD 10.99, one-time purchase, free updates, 14-day refund.**

itch.io **USD 10.99** minimum since 2026-12-11 (owner; USD 17 from 2026-11-06; Gumroad was USD 17 from 2026-11-08 until its pages were deleted on
2026-11-22).

- **Teacher / school license (optional):** USD 49 for use on up to 5 PCs of one teacher or school.
- **itch.io:** set USD 10.99 as the minimum price and leave "Let people pay more" on.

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

> **USD 10.99 once. Free updates. 14-day money-back guarantee: if it does not work with your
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
> - Transposes, or moves every song to one key (C Major, G Major …) – the key is found from the notes played.
>   Retunes guitars and basses (Drop D, Eb standard, your own tuning) while every note keeps its pitch.
> - Practice speeds: each part at 70 %, 85 %, 100 % … plus a speed-up file that gets faster each round.
> - Library tools: finds exact copies and songs with the same music, writes a sortable catalog
>   (key, tuning, tempo, techniques, difficulty level) and filters songs by tuning, key, tempo or level.
> - Saves Guitar Pro 7 (.gp) files and standard MIDI (.mid) files.
> - Prints practice sheets: a PDF with notes and tab for every part, engraved cleanly – rests tidied
>   by the beat, empty bars as multi-bar rests, chord boxes for the chords played – and checked note
>   by note against the part. A4 or Letter, normal or large notes. New in 1.2.3: one PDF per song with every part in
>   order, each part on a new page with a bookmark.
> - Watch folder: new songs (for example downloads) are processed as soon as they arrive.
> - Listen to any part inside the app: select it and press Play. It plays with ScoreShaper's own instrument
>   sounds, a quick preview (not Guitar Pro's sound); no extra program needed.
> - See the whole part at a glance: a small strip next to Play shows every note, each track in its own colour, with
>   a line you can drag or click to move through the part while it plays.
> - Reads Guitar Pro 3 to 8 (.gp3, .gp4, .gp5, .gpx, .gp), MIDI, MusicXML and alphaTex files –
>   it even turns MIDI files into tablature.
> - Builds a riff library: every 1-bar riff of each instrument once across all your songs, even when a
>   riff comes back in another key or octave.
> - 41 ready-made presets, from "Practice parts of 4 bars, repeats left out" to "Printable practice sheets, one per family".
> - A full illustrated user guide (F1) and a Help menu with support details.
>
> **Safe and transparent**
> - A run only reads your files. A song is changed only when you say so, for example with Save in the Editor.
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
> **New in 2.9.0: Guitar Pro keys, bend graphs, a mixer, practice tools and a song check**
>
> - Guitar Pro keys in the score, and your own keys for any action in All settings.
> - Bend and whammy bar curve graphs, a mixer with volume and pan, tempo changes at any bar, a loop with a speed trainer, and a song check for bar lengths.
> - Export a song as a text tab or MusicXML, and open a text tab.
>
> **New in 2.8.0: voices, marks, bars, rhythm, tracks, text, layout and printing**
>
> - Up to four voices, dynamics, slurs, clefs, a pickup bar, custom tuplets, parts, a title frame, and Export and Print in the File menu.
>
> **New in 2.7.0: an editor for guitar techniques, drums, song structure and text**
>
> - **Guitar techniques:** bends, whammy bar, slides, hammer-ons and pull-offs, harmonics, grace notes, touch marks,
>   accents and fingering, from a Technique menu.
> - **Drums:** a standard kit of 18 pieces, rim shots, drum rolls and hi-hat states, entered on the staff, with a Kit map
>   window and saved kits.
> - **Song structure:** section markers, jumps and repeats checked on every save, Go to a section, Duplicate section.
> - **Text:** free text on a beat, chord names and chord boxes, and lyrics with several verses.
> - **Song information** window.
> - These marks are kept when you save and open the song again; the guide lists the few that a Guitar Pro file cannot hold.
>
> **New in 2.1.0: 58 score tools in the Editor**
>
> The Editor (second item on the left) opens one song so you can correct it, play it and save it. Version 2.1.0 adds a
> new **Tools** menu, also in the right-click menu: 58 tools that change many notes at once. Every tool is one undo
> step, remembers your settings and says in a sentence what it will do.
> - **Selection:** select by pitch, velocity or length, odd or even beats, every other note, with an offset, or invert
>   the selection.
> - **Pitch:** remap to another scale, remap single pitches, transpose in the key, by octaves or by
>   semitones.
> - **Melodic:** invert, reverse, retrograde, retrograde inversion, rotate.
> - **Harmony:** chord builder with inversions, voicings and chord names or Roman numerals; harmonize a melody.
> - **Techniques:** chord to arpeggio, strum patterns, trill, tremolo, slides.
> - **Pitch bend:** bend and vibrato presets, pitch bend ramp.
> - **Velocity and humanize:** change, set, ramp or compress the loudness; humanize or randomize length, loudness,
>   timing and pitch.
> - **Timing:** quantize, swing, displace, half or double time, map to a subdivision.
> - **Note length:** change durations, remove overlap, lengthen into gaps, close gaps, soloize, split notes.
> - **Bars, repeat and tracks:** arrange into bars, fill with rests, repeat a selection n times or repeat the last
>   tool, send a selection to a new track or a new song file.
> - **Generate:** random pattern, Euclidean pattern, ostinato, polymeter, polyrhythm, chord progression, and a pattern
>   library with ready-made patterns that you can add to.
> - **Instrument:** tuning, pitch range (notes outside it turn red) and keyswitches for sample-library (VST)
>   instruments.
>
> **Enter notes by clicking:** a Fretboard pane (strings and frets, plus a piano keyboard) and a Percussion pane (one
> button per drum) show the notes at the cursor, mark the tones of a scale or chord, and put a note in, or take it
> away, with a click. The main window now also opens maximized.
>
> Values only MIDI can hold (exact loudness, timing, sound length, pitch wheel) are kept in MIDI files. The free Demo's
> Editor never saves. An optional free Audio Add-on (a separate download on this page) turns a recording into a song
> you can check in the Editor.
>
> **2.1.1 fixes:** Play in the Editor works again (Windows refused the sound), the menus stay open when clicked, the
> New/Add/Subtract and Tab/Staff switches take clicks, and a length button on a rest changes the rest (eight eighth
> rests become one whole rest with one click).
>
> **Demo or Full?**
>
> | | Free Demo | Full version (USD 10.99) |
> |---|---|---|
> | Songs saved per Process run | 10 | No limit |
> | All 41 presets and every setting | Yes | Yes |
> | Preview (the plan, before anything is written) | Yes, every song | Yes, every song |
> | Play and the notes strip | Yes | Yes |
> | Printable practice sheets | Yes | Yes |
> | Exact copies (moved to the Recycle Bin) | Yes | Yes |
> | One run, one catalog and one riff library for a whole library | No: 10 songs per run | Yes |
>
> **Requirements:** Windows 10 or 11 (64-bit). No installation, no account, no internet needed.
> To open the .gp results you need Guitar Pro 7 or 8 or another program that reads Guitar Pro 7
> files; any MIDI player opens the .mid results. Or listen to a part right in ScoreShaper with its Play button
> (ScoreShaper's own sound at first, or Windows' simple sound).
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
- Play any part inside the app (ScoreShaper's own sound, a preview)
- MIDI to tablature conversion
- Transpose, move to one key, retune with exact pitches
- Practice speeds and speed-up files
- Song catalog, exact copies, same-music finder, filters by tuning, key, tempo and level
- Reads MusicXML and alphaTex too
- 41 presets plus your own
- Illustrated user guide and Help menu
- Editor for one song: menu bar, one right-click menu, typing chords like Guitar Pro. Most actions have a key, and you can set your own
- An editor for guitar techniques, drums, song structure and text (new in 2.7.0)
- Up to four voices, dynamics, clefs, parts, a title frame, Export and Print in the Editor (new in 2.8.0)
- Guitar Pro keys, bend and whammy graphs, a mixer, tempo and practice tools, a song check, text tab and MusicXML export (new in 2.9.0)
- More than 100 tools in the Editor's Tools menu: select, transpose, remap scales, chords and harmonies, arpeggios and
  strums, pitch bends, velocity, humanize, quantize and swing, note lengths, generators and a pattern library
- Fretboard and Percussion panes: enter notes by clicking
- Drag a whole song, or joined parts with a gap you set, into your music program as MIDI

**System requirements:** Windows 10/11 64-bit, 4 GB RAM (8 GB recommended for very large libraries),
400 MB free disk space plus room for the results.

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
- *Can I correct a song in ScoreShaper?* Yes, in the Editor (second item on the left): open a song, type frets or
  notes, change lengths, ties and rests, play it and save it. Every action is in the menu bar and in the right-click
  menu. Most actions have a key, and you can set your own. The Demo's Editor never saves.
- *Does the Editor keep every value when I save as Guitar Pro?* A Guitar Pro file has no place for exact MIDI values,
  so a Guitar Pro save rounds them: loudness to the nearest dynamic, timing shifts and keyswitches are dropped, and a
  pitch wheel becomes the nearest bend or vibrato. One warning tells you what was rounded. Save a MIDI file to keep
  every value. A file made in Guitar Pro also holds things a save cannot keep: Guitar Pro's own sounds and effects,
  volume and pan changes, a switched-off audio track, page and style settings, a partial capo, and slides or hammer-ons
  to a note far ahead. Before ScoreShaper saves over such a file, it names them and suggests saving as a new song.
- *How do I get a song into my music program?* Select a song row (or one or several parts) and drag it into a track or
  a folder of your music program. You get MIDI files: one for a whole song, or the selected parts joined one after
  another. In All settings, Output page, "Gap between dragged parts" sets no gap or 1 to 4 bars between them.
- *Does it change my files?* No, a run only reads them. The Editor changes a song only when you press Save. The one
  other exception is optional: exact copies can be moved to the Windows Recycle Bin, from where they can be restored.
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
Questions or problems? Write a comment on this page; I reply within 1 week. Please say what you did and what happened,
and paste the support details (in ScoreShaper: Help > Support > Copy support details). Comments are public, so please do
not paste log files or folder names: if I need files, I reply with how to send them.

## 4. Files to upload

| File | Use |
|---|---|
| `release/out/ScoreShaper-2.1.1-win-x64.zip` | The download (program, quick start, EULA, notices, version history) |
| `release/out/ScoreShaper-Demo-2.1.1-win-x64.zip` | The free demo (every setting; Process saves 10 songs per run; its Editor never saves, renames or deletes): itch.io upload ticked "This file is a demo and can be downloaded for free" |
| `release/itch-description.html` | The whole itch.io description: open it in a browser, Ctrl+A, Ctrl+C, paste into the description (built from sections 3 and 9a) |
| `release/images/cover-1280x720.png` | Payhip, Ko-fi, Lemon Squeezy product image |
| `release/images/thumbnail-600x600.png` | Square thumbnail (other stores) |
| `release/images/itch-cover-630x500.png` | itch.io cover image |
| `release/images/banner-1920x1080.png` | itch.io page banner (Edit theme), social posts |
| `release/images/avatar-512.png` | Profile picture on itch.io |
| `release/images/screenshot-1-results.png` … `-6-library.png` | Screenshots (all stores), made on 2.10.0 (1936x1168) from 12 Metal tabs (Dio "Holy Diver" and 11 more, names shown as they are): results, split, tracks, duplicates, pitch, library |
| `release/images/screenshot-8-editor-menu-bar.png`, `release/images/screenshot-9-editor-right-click.png` | The Editor, made on 2.10.0 (1936x1168, the Editor menus are longer now), song Killswitch Engage "Holy Diver" from the Metal tabs: the Note menu open, and the right-click menu of a note with its Bar submenu. Add them after `screenshot-6-library.png` |
| `release/images/screenshot-10-tools-menu.png`, `release/images/screenshot-11-fretboard.png` | The Editor, made on 2.10.0 (1920x1080), Killswitch Engage "Holy Diver": the Tools menu open, and the Fretboard pane with C minor pentatonic. Add them after `screenshot-9-editor-right-click.png`. `screenshot-12-voices-dynamics.png` (2.10.0, Savatage "Beyond The Doors Of The Dark": two voices, dynamics, title frame) follows |
| `release/images/screenshot-13-piano-roll.png`, `release/images/screenshot-14-sound.png`, `release/images/screenshot-15-export-audio.png`, `release/images/screenshot-16-tuner.png`, `release/images/screenshot-17-audio-addon.png` | New in 2.10.0 (1920x1080): the piano roll with a real song (Killswitch Engage "Holy Diver"); the Sound page of the settings; the Export as audio dialog (Killswitch Engage "Holy Diver"); the tuner as it opens ("Play a string", no reading shown); the Audio page with the add-on's result, read from a WAV the app itself exported from Led Zeppelin "Immigrant Song" (2107 notes found). Add them after `screenshot-12-voices-dynamics.png`. The `.png` files are made by `handoffs/ScoreShaper/media-pipeline/capture-store-2100.ps1` |
| `release/images/screenshot-7-sheet.png`, `release/images/sample-sheet.pdf` | A printed sheet page made by the app on 2.10.0 from a real tab (Killswitch Engage "Holy Diver", part 2, Guitars): add as a store image; no free sample download (owner, 2026-11-20). It shows a real band's tab (owner rule 2026-12-17: real tabs, no "Test Track" songs) |
| `release/video/ScoreShaper-demo-16x9.mp4` | 60-second demo: YouTube, itch.io "Gameplay video or trailer" (not in Git; see section 6b) |
| `release/video/ScoreShaper-demo-9x16.mp4` | Same demo, vertical: YouTube Shorts, TikTok, Reels |
| `release/video/howto-*-16x9.mp4`, `howto-*-9x16.mp4` | One how-to video per task (16x9 for YouTube, 9x16 for Shorts); texts in section 9c |
| `release/video/tiktok-01.mp4` … `tiktok-10.mp4` | TikTok and Instagram Reels set; texts in handoffs/ScoreShaper/docs/SHORT-VIDEO.md |
| `release/images/demo-loop.gif`, `release/video/demo-loop.mp4` | 6–10 s loop (folder in → Preview → Process → sheet): itch.io description, Reddit posts |

## 5. Live stores (set up 2026-10-07)

The itch.io page went live on 2026-10-07 (a Gumroad page ran from 2026-10-07 until the owner deleted it on 2026-11-22). What was set, so a later update keeps it the same:

| Setting | itch.io – s070s.itch.io/scoreshaper |
|---|---|
| Name | `ScoreShaper`; tagline as short description |
| Price | Paid, minimum USD 10.99 (owner 2026-12-11; was USD 17, before that USD 19), buyers may pay more |
| Launch price | Sale "Launch sale", 26 % off, until 2026-10-21, ScoreShaper only |
| Owner test | A download key (works only when the page is Public; delete it after the test) |
| License keys | – |
| Refund | 14 days: add the line of section 9a after you have checked itch.io's refund rules (the owner can refund from the itch.io dashboard) |
| Taxes | Payout mode "Collected by itch.io, paid later" (itch.io handles VAT); W-8BEN tax form on file: 0 % US withholding under the US–Greece treaty |
| Payouts | Chosen when requesting the first payout |
| Discovery | Tags: guitar pro, midi, tablature, guitar, practice, transpose, retune, midi to tab, musicxml, batch; new pages appear in search after itch.io's review (can take days) |
| Other | AI disclosure: **Yes** (Graphics, Text & Dialog, Code; the app was built with Claude). Comments on. Theme: banner image, links and buttons #0067C0 |
| Profile | Display name "George (s070s)", account type "Developing and uploading games" |

**Free demo (live since 2026-10-28):** itch.io: the demo zip is a second upload on the ScoreShaper page, marked "This
file is a demo and can be downloaded for free" ("Download demo" button). Since 2026-11-08 both itch.io zips are
pushed with butler (channels `windows` and `windows-demo`), so the download counters carry over to new versions.

**Download & install instructions (itch.io field):** the text of section 9a (browser step, unzip, double-click
ScoreShaper.exe, "More info" → "Run anyway", the Smart App Control case, the SHA-256 compare line);
QUICK-START.txt explains the three steps of the front page. Requirements: Windows 10 or 11 (64-bit), no account or internet.

**Rules to keep:** never buy your own product to unlock Gumroad Discover or fake reviews (both stores treat it as
fraud); keep the AI disclosure honest; one-time test purchases with the 100 % code or a download key are fine.

## 6. Updating the stores with a new version

1. itch.io: always with **butler** (`C:/Users/GS/butler/butler.exe`, logged in as s070s), never by hand: a push
   updates the same upload, so its download counter and the itch.io app updates carry over:
   `butler push release/out/ScoreShaper-<version>-win-x64.zip s070s/scoreshaper:windows --userversion <version>`
   `butler push release/out/ScoreShaper-Demo-<version>-win-x64.zip s070s/scoreshaper:windows-demo --userversion <version>`
   Then update the SHA-256 in the "Download & install instructions" field.
   The Audio Add-on (built by `pwsh release/make-addon.ps1`, about 15 MB) is its own upload on the same page, in the butler
   channel `windows-audio-addon`; it is free for buyers and Demo users (no extra price):
   `butler push release/out/ScoreShaper-Audio-Addon-<version>-win-x64.zip s070s/scoreshaper:windows-audio-addon --userversion <version>`
   (the push itself is part of SS-V2-REL). Its install steps are in `release/itch-install.txt`.
2. Post an itch.io **Devlog** to tell buyers and followers about the update.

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

**Redone for 1.2.4 (every picture and video, 2026-11-23).** The scripts are kept this time, in the project's
handoffs notes (`handoffs/ScoreShaper/media-pipeline/`, its README lists the order). Changes from 1.2.2:
- 12 original demo songs (80 bars, 8 sections, guitar, bass and drums) are written as alphaTex and turned into
  Guitar Pro files with the app's own code; the MIDI folder is the CLI's "Whole songs as MIDI files" output. Since
  2026-11-24 they are named "Test Track 01" … "Test Track 12" (owner: invented titles such as "Blue Furnace" looked
  like leftovers of an older run), and every picture and video was made again with these names.
- The released 1.2.4 program (not a new build) runs on a separate, hidden Windows desktop, so it never takes the
  keyboard, mouse or screen of the PC it runs on; every story (folder, preset list, Process, result) starts from a
  fresh app with the owner's settings backed up and restored byte for byte.
- The sheet pictures (E standard and Drop D) are page 1 of PDFs the CLI wrote; the sound is the demo songs' MIDI
  (original, retuned, moved to C/Am, backing track, bass only, speed-up loop) played by FluidSynth.
- The three old `short-*` videos are gone; the how-to videos and `tiktok-01` … `tiktok-10` replace them.

**Demo video redone on a real run (2026-11-24).** `ScoreShaper-demo-16x9.mp4` and `-9x16.mp4` now show the owner's
own library: 1,234 Guitar Pro songs (real artists' songs, shown as they are; owner's choice) cut by "Practice parts
by section" into 17,377 parts in 9 min 54 s (the app's own Total time, on the i5-9600K at normal priority, PC
otherwise idle), 0 failed.
- The step that chooses a ready-made job (its caption still says 40) scrolls through the whole preset list.
- A timer box counts the processing time live for the first 7 s, the video then jumps to the last 4 s of the run
  (the timer keeps counting there) and shows the total on the result.
- One part (3 Doors Down - Kryptonite, part 1, Intro) is played in the app from start to end; its sound is the MIDI
  the app played, rendered with Windows' own sound bank (`gm.dls`) by FluidSynth, timed to the moving play cursor.
- Background music: the owner's loop (`2.Scoreshaper Loop.mid`, 165 BPM), rendered with the MuseScore General
  sound bank and repeated; it only fades out under the part's sound and comes back after it.
- Scripts: `capture-real-run.ps1`, `capture-playback.ps1`, `make-run-demo.ps1` in the handoffs media-pipeline folder.

## 7. Other small-creator stores

| Store | Good for | Notes |
|---|---|---|
| **Payhip** | Simple shop, low fees, handles EU VAT | Same zip and texts; supports license keys and coupons. |
| **Ko-fi Shop** | If you already have Ko-fi followers | 0% fee on the paid plan; upload the zip as a digital product. |
| **Lemon Squeezy** | Software sellers, license keys with an API, VAT handled | Good choice if a later version should check license keys. |
| **Paddle** | Larger sales volume | Needs a business review; handles all taxes as merchant of record. |
| **Microsoft Store** | Most trusted for Windows users, no SmartScreen warning, also works on PCs with Smart App Control | On hold. Needs an MSIX package and a developer account; registration is free for individuals (since September 2025); more work, but solves the unsigned-app warning. |

Sold on **itch.io** (Gumroad tried 2026-10-07 to 2026-11-22, then deleted); add **Lemon Squeezy** or **Microsoft Store** later.

## 8. Release checklist

- [ ] Version number raised in `Directory.Build.props` and `release/CHANGELOG.txt` updated
- [ ] `pwsh release/make-release.ps1` – all tests pass, zip made (there is no GitHub build; every check runs on this PC)
- [ ] Zip tested on a second PC (unzip, start, Preview, Process on a few songs)
- [ ] Screenshots and covers up to date (`pwsh release/make-images.ps1` after new screenshots)
- [ ] Store pages filled in, prices and launch code set
- [ ] Test purchase made on each store
- [ ] Demo video still matches the app (section 6b)
- [ ] SHA-256 checksum (`.sha256.txt` next to the zip) added to the page, so buyers can check the file

## 9. Paste-ready texts (written 2026-11-06)

For the strangers-only push in the sales plan (kept in the project's handoffs notes: handoffs/ScoreShaper/docs/SALES-PLAN.md). Every number here matches 1.2.3, but for the 41 presets of today: the demo saves
10 songs per run, USD 10.99 on itch.io. Discount: an itch.io sale of 25 % (USD 8.24) for 14 days from the first post; replace `<END DATE>` with that day + 14.

### 9a. itch.io page

**The whole description, ready to paste, is `release/itch-description.html`** (open it in a browser, Ctrl+A, Ctrl+C,
paste over the old description). The blocks below are its source; change both together.

**Top of the description** (no price line: the price and any sale show on the buy button; owner 2026-11-22):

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
> **How it works:** 1. pick your songs folder · 2. pick what to do (41 ready-made presets) · 3. press Preview, then
> Process. A run only reads your files; the Editor changes a song only when you press Save.
>
> **Try it free:** the demo below has every setting and saves 10 songs per run; its Editor never saves, renames or deletes.
>
> **Demo or Full?**
>
> | | Free Demo | Full version |
> |---|---|---|
> | Songs saved per Process run | 10 | No limit |
> | All 41 presets and every setting | Yes | Yes |
> | Preview (the plan, before anything is written) | Yes, every song | Yes, every song |
> | Play and the notes strip | Yes | Yes |
> | Printable practice sheets | Yes | Yes |
> | Exact copies (moved to the Recycle Bin) | Yes | Yes |
> | One run, one catalog and one riff library for a whole library | No: 10 songs per run | Yes |

After pasting, insert `release/images/demo-loop.gif` as an image right below the "Try it free" paragraph (Edit → description → image button).

**Then the FAQ heading and the questions from section 3** (the three Windows and browser questions first; the HTML file already has them). Before you paste the 14-day refund lines, check itch.io's own refund rules once (its buyer refund page was not readable on 2026-11-20); the payments documentation says itch.io refunds payments on the seller's behalf and charges them against later payouts.

**"Download & install instructions" field (Edit → Uploads, below the files; plain text to copy: `release/itch-install.txt`):**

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
> with the SHA-256 of your zip:
> ScoreShaper-2.10.0-win-x64.zip: 938092D5ECAC93AE13159556A12E8FBF964B143719B840D8FBDBF42D4659EDE4
> ScoreShaper-Demo-2.10.0-win-x64.zip: B66BD526C7027F638185AEB4242B2D53C814F3B422E341173F8590C7EE42F3DB
> ScoreShaper-Audio-Addon-2.10.0-win-x64.zip: 5CDD2875FA0724676777B9591E4421621FB6EAF6FCD8A66F1A1A40CE98085C37
>
> Needs Windows 10 or 11 (64-bit). No account, no internet.

**Screenshots:** `screenshot-1-results.png` … `-6-library.png`, then `screenshot-8-editor-menu-bar.png` and
`screenshot-9-editor-right-click.png` (2.6.0), then `screenshot-10-tools-menu.png` and `screenshot-11-fretboard.png`
(2.1.0), `screenshot-12-voices-dynamics.png`, then the 2.10.0 pictures `screenshot-13-piano-roll.png`, `-14-sound.png`, `-15-export-audio.png`, `-16-tuner.png` and `-17-audio-addon.png`; not the sheet (`screenshot-7-sheet.png`; owner, 2026-11-24). All pictures were retaken on 2.10.0 on 2026-12-20.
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
> Buyers get it free (every update is free). Not sure yet? The free demo has every setting and saves 10 songs
> per run; its Editor never saves, renames or deletes. I made ScoreShaper myself and answer every comment here.

**Devlog 2 – title:** Free demo: try ScoreShaper on your own songs

> There is now a free demo. Every preset and setting works, Preview is unlimited, and Process saves 10 songs per
> run, enough to see your own songs come out as practice loops, retuned files or printed sheets. No time limit, no
> account, no nag screens. Download it from the ScoreShaper page with the "Download demo" button. If something
> does not come out right, tell me in the comments: I fix reported problems first.

**Devlog 3 – title:** ScoreShaper 2.0.2: a menu bar and one right-click menu in the Editor

> Version 2.0.2 is out. It brings everything new in 2.0.1 and fixes the menu bar menus, which did not open in 2.0.1:
> - **Menu bar in the Editor:** File, Edit, Note, Bar, Track, View, Play and Check list every action with its key.
> - **One right-click menu** for a note, a rest or an empty spot, with the same words and keys.
> - **A key for every action,** all listed in the guide and in the shortcuts window.
> - **Typing chords like in Guitar Pro:** a number sets or adds only the note on the cursor's string.
> - **Dragging into your music program:** a whole song arrives as one MIDI file; several parts arrive joined, with a
>   gap you set (none, or 1 to 4 bars) in All settings, Output page.
> - Many small Editor fixes: Insert mode, Save, clicks, Undo and the messages.
>
> Buyers get it free (every update is free). The free demo has every setting; its Editor never saves. I made
> ScoreShaper myself and answer every comment here.

**Devlog 4 – title:** ScoreShaper 2.1.0: 58 score tools in the Editor

> Version 2.1.0 is out. The Editor has a new Tools menu (also in the right-click menu) with 58 tools that change many
> notes at once:
> - **Select and transpose:** select by pitch, velocity or beat, remap to another scale, transpose in the key.
> - **Melody and harmony:** invert, reverse, retrograde; chord builder with chord names or Roman numerals; harmonize.
> - **Feel:** arpeggios, strums, trills, pitch bends, velocity, humanize, quantize, swing and note lengths.
> - **Generate:** random and Euclidean patterns, ostinato, polymeter, polyrhythm, chord progressions and a pattern
>   library.
> - **Instrument:** tuning, pitch range and keyswitches for sample-library instruments.
> - **Fretboard and Percussion panes** to enter notes by clicking. The main window now opens maximized.
>
> Every tool is one undo step. A Guitar Pro save rounds values only MIDI can hold and tells you once; a MIDI file
> keeps them all. Buyers get it free (every update is free). The free demo has every setting; its Editor never saves.
> I made ScoreShaper myself and answer every comment here.

**Devlog 5 – title:** ScoreShaper 2.1.1: Editor fixes

> Version 2.1.1 fixes four things in the Editor:
> - **Play works again.** Windows refused the sound and said "Windows could not play the sound". MIDI files that
>   ScoreShaper saves are also fixed; files saved by an earlier 2.x version play again once you make them again.
> - **The menus stay open** when you click File, Edit, Note and the others, and the "..." menu shows its check marks.
> - **New, Add, Subtract, Tab and Staff** switch with a click (before, only F7 and Tab did).
> - **A length button on a rest changes the rest:** click 1 on the first of eight eighth rests and the bar holds one
>   whole rest.
>
> Buyers get it free (every update is free). The free demo has every setting; its Editor never saves. I made
> ScoreShaper myself and answer every comment here.

**Devlog 6 – title:** ScoreShaper 2.6.0: tidier menus, cleaner playback, a faster start (type "Release")

> Version 2.6.0 is out. I went through every screen, tool and menu and fixed what felt rough:
> - **One transport:** the Start area and the Editor share Play, Pause, Stop, Loop, Count-in and one speed list.
> - **Cleaner playback:** Stop ends every held note, a loop starts on its first note, and bends sound as deep as written.
> - **Notes kept right in more tools:** tied notes stay whole in Randomize and Quantize, and Tie to next ties only the
>   selected notes.
> - **Tidier menus:** one name for each tool, a tick on every on/off line, and the piano roll's tools in one submenu.
> - **Faster:** a quicker start, and a big song opens without freezing the window.
>
> Your settings, presets and song keys from earlier versions are kept. Buyers get it free (every update is free).
> The free demo has every setting; its Editor never saves. I made ScoreShaper myself and answer every comment here.

**Devlog 7 – title:** ScoreShaper 2.7.0: an editor for guitar techniques, drums, song structure and text (type "Release")

> Version 2.7.0 is out. The Editor now covers much more of a song:
> - **Guitar techniques:** bends, whammy bar, slides, hammer-ons and pull-offs, harmonics, grace notes, touch marks,
>   accents and fingering, from a Technique menu.
> - **Drums:** a standard kit of 18 pieces, rim shots, drum rolls and hi-hat states, entered on the staff, with a Kit map
>   window and saved kits.
> - **Song structure:** section markers, jumps and repeats checked on every save, Go to a section, and Duplicate section.
> - **Text:** free text on a beat, chord names and chord boxes, and lyrics with several verses.
> - **Marks stay:** These marks are kept when you save and open the song again; the guide lists the few that a Guitar Pro file cannot hold.
>
> Your settings, presets and song keys from earlier versions are kept. Buyers get it free (every update is free).
> The free demo has every setting; its Editor never saves. I made ScoreShaper myself and answer every comment here.

### 9c. YouTube texts (YouTube Studio → Upload; Shorts use the 9x16 files, the same title and the first line)

Description footer for every video (paste under the 3 lines). Of the two "Made by one developer" lines, the demo
video uses the first, every other video the second.

> Free demo (10 songs per run) and full version:
> itch.io: https://s070s.itch.io/scoreshaper
> Made by one developer (me). The run and its timer are real (the video skips the middle), on a library of 1,234 Guitar Pro songs; background music written for this video.
> Made by one developer (me). Demo songs are original, written for this video.
> Guitar Pro is a trademark of Arobas Music. ScoreShaper is an independent product and is not made, endorsed or
> supported by Arobas Music.

| Video | Title | 3-line description | Tags |
|---|---|---|---|
| `ScoreShaper-demo-16x9.mp4` | Turn a folder of Guitar Pro songs into practice loops, retuned files and printable tab sheets | 1,234 Guitar Pro songs cut into 17,377 practice parts in 9 min 54 s on an ordinary PC, with the timer on screen, then one part played from start to end. Pick a folder of Guitar Pro, MIDI or MusicXML songs and one of 41 presets: ScoreShaper cuts every song into practice loops, retunes or transposes it, and prints notes-and-tab sheets. Your original files are never changed; every result is checked note by note. | guitar pro, guitar practice, tablature, practice loops, retune, drop d, midi to tab, guitar tabs, batch |

#### How-to videos for 1.2.4 (30–60 s each; the result shows in the first 5 seconds, then three clicks)

Each title starts with the phrase guitarists type into a search box. The 3-line description is pasted as three lines
(the `<br>` marks the line breaks), then the footer above. Files per video in `release/video` (not in Git): the two
formats `howto-<name>-16x9.mp4` and `howto-<name>-9x16.mp4`, the thumbnail `howto-<name>-thumb.png` and the subtitles
`howto-<name>.srt` (upload the .srt in YouTube Studio → Subtitles; the 9x16 file is the Short, same title).
The preset names are the 1.2.4 names; if a name changes, change it in the description and re-record that video.
`catalog-16x9.mp4` (preset "Catalog of all songs, no new song files") is made for the website only (`site/media/catalog.mp4`), not for YouTube.

| Name | Title | 3-line description | Tags |
|---|---|---|---|
| `howto-transpose` | How to transpose a Guitar Pro file (or a whole folder) | Wrong key for your voice or your band? ScoreShaper moves one song or a whole folder to C Major, or up and down by any number of semitones.<br>Pick your folder, pick the preset "Songs moved to C Major", press Process.<br>Every note is checked after the move, and your original files are never changed. | transpose guitar pro, guitar pro transpose, change key guitar tab, transpose tab, guitar pro, guitar tabs, batch transpose |
| `howto-midi-to-tab` | Convert MIDI to guitar tab (a whole folder at once) | You have MIDI files and want guitar tabs: ScoreShaper turns every MIDI file in a folder into a Guitar Pro file with notes and tab.<br>Pick your folder, pick the preset "Whole songs as Guitar Pro files", press Process.<br>Strings and frets are chosen for you, and your MIDI files are never changed. | midi to guitar tab, midi to guitar pro, convert midi to tab, midi to tablature, guitar pro, guitar tabs |
| `howto-retune` | Change the tuning of a Guitar Pro tab without changing the notes | Your tab is in E standard but you play in Drop D: ScoreShaper rewrites the frets so every note keeps its pitch.<br>Pick your folder, pick the preset "Songs retuned to Drop D", press Process; Eb standard, Drop C and your own tuning work the same way.<br>A note that cannot be played in the new tuning stops that song instead of being changed. | change tuning guitar pro, retune guitar pro, drop d tab, guitar pro tuning, eb standard, drop c, guitar tabs |
| `howto-slow-down` | Slow down a Guitar Pro tab for practice (70, 85 and 100% speed) | Learn a hard riff slowly: ScoreShaper cuts every song into 4-bar loops and saves each at 70, 85 and 100 % speed, plus one file that plays the loop at all three speeds.<br>Pick your folder, pick the preset "Practice loops of 4 bars at 70, 85 and 100 percent speed", press Process.<br>Open the files in Guitar Pro or any MIDI player and practise slow to fast. | slow down guitar pro, slow down tab, guitar practice, practice loops, speed trainer, learn riffs, guitar pro |
| `howto-print-tab` | Print a Guitar Pro tab as a PDF sheet | Print the riff you are stuck on: ScoreShaper makes a PDF with notes and tab for every practice part of your Guitar Pro songs.<br>Pick your folder, pick the preset "Printable practice sheets, one per instrument", press Process.<br>A4 or Letter; rests are tidied, chords get chord boxes, and every sheet is checked note by note. | guitar pro to pdf, print guitar tab, printable tabs, guitar tab pdf, sheet music, practice sheets, guitar teacher |

Thumbnails (1280×720, the result plus three or four words) and the voice-over text the owner may record (two
sentences, about 15 seconds; every video also works without it, the captions say the same):

| Name | Thumbnail words | Voice-over text (optional) |
|---|---|---|
| `howto-transpose` | Whole folder: C Major | Your tabs are in the wrong key? Pick the folder, pick "Songs moved to C Major" and press Process: every song is moved and every note is checked. |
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
> PDFs. It also retunes or transposes whole folders (every note is checked) and turns MIDI into tab.
> A run never changes your originals (only the Editor's Save does). There is a free demo that saves 10 songs per run: [link]. I'd really like to hear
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
> catalog and printable PDF sheets. It reads GP3–8, MIDI, MusicXML and alphaTex; a run only reads the
> originals (the Editor changes a song only when you save it). Free demo (10 songs per run): [link]. Questions and bug reports welcome here.

**Discount announcement (store pages, end of each post, devlog comment):**

> Launch offer until `<END DATE>`: 25 % off with the itch.io sale (USD 12.75). The free demo stays free.

### 9e. Directory listings (owner submits; use the demo zip where the site wants a free download)

**AlternativeTo** (add as alternative to Guitar Pro, TuxGuitar and MuseScore; license "Commercial", platform Windows;
tags: guitar, midi, tablature, batch-processing, music-practice, transpose):

> ScoreShaper batch-processes folders of Guitar Pro, MIDI and MusicXML songs: splits them into practice loops,
> transposes or retunes them with exact pitches, makes practice-speed copies, converts MIDI to tab, finds
> duplicates, writes a song catalog and prints notes-and-tab PDF sheets. A run only reads the originals. Free demo
> (10 songs per run); full version USD 10.99 one-time.

**KVR Audio product database** (category: Utility / Music software; format: Standalone, Windows): same text as
AlternativeTo, plus "Not a plug-in; runs as a standalone Windows program."

**Softpedia and MajorGeeks** (submit the demo zip; license "Demo"/"Shareware"):

> Short: Batch split, transpose, retune and print Guitar Pro, MIDI and MusicXML songs.
> Long: the AlternativeTo text, then "Demo limit: Process saves 10 songs per run; Preview and every setting
> work fully. No installation, no account, works offline."

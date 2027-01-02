# ScoreShaper user guide

ScoreShaper works on many songs at once. It cuts Guitar Pro, MIDI and MusicXML songs into practice parts, leaves out
music that repeats, changes key, tuning, tracks and speed, prints practice sheets with notes and tab, and keeps a
catalogue of your library. An **Editor** opens a song to correct, play and save it, in the score or in a **Piano roll**,
and **Audio** turns a recording of one instrument into a song. Your song files are only read by
the three steps; nothing in your songs folder is changed unless you save a song in the Editor or choose to have exact copies
moved to the Recycle Bin.

## First start

1. If your browser says the zip "isn't commonly downloaded", keep the file: in Edge choose **Keep**, then **Show
   more**, then **Keep anyway**; in Firefox choose **Allow download**. Only do this for the file from the page where
   you bought or downloaded ScoreShaper. Then unzip it (right-click the zip, then **Extract All**) and keep the folder
   anywhere you like.
2. Double-click **ScoreShaper.exe**. There is no installer, no administrator rights and no account.
3. The first time, Windows may show **"Windows protected your PC"**. ScoreShaper is not signed with a paid publisher
   certificate, so Windows shows "Unknown publisher". Click **More info**, then **Run anyway**. Windows asks once for
   this copy of the program; a new version asks again.

ScoreShaper needs Windows 10 or 11, 64-bit, on a PC with an Intel or AMD processor. Not tested on ARM laptops: Windows 10 on ARM cannot run it; on Windows 11 on ARM try the free Demo first.
It works completely offline and collects no data.

To check that your zip is the file that was published, open PowerShell in the folder of the zip and run
`Get-FileHash <name of the zip> -Algorithm SHA256`. The result must match the SHA-256 on the store page.

If Windows blocks the program and shows no **Run anyway** button, see "Windows blocks it and offers no Run anyway"
under [Questions and problems](#questions-and-problems).

## The three steps

The Start page holds everything a normal run needs, in three cards. The number of a card turns into a green check when
that step is done.

1. **Your songs** – press **Choose a folder, or drop one here**, or drag a folder from Explorer onto the card. The card then
   says how many songs it found, for example "12 songs found", or, when the folder holds none, which kinds of files are read.
   It also says when a folder could not be opened.
   The line under it (for example "Reads Guitar Pro, MIDI and MusicXML") opens **Include subfolders** (on by default) and
   **File types**, which chooses which kinds of files are read (Guitar Pro 3–8, MIDI, MusicXML and alphaTex are all
   ticked by default). **Change…** picks another folder.
2. **What to do** – pick a preset, for example **Practice parts of about 16 bars, repeats left out** (parts of about 16 bars;
   music that repeats is left out) or **Printable practice sheets, one per family**. The line below the list says what the
   preset does. Open the list and type in its search box to find a preset ("drop d", "midi", "bass pdf"; the words may stand in any order); the buttons under
   the list (**Practice parts**, **Whole songs**, **Instruments**, **Key and tuning**) open the list with only that kind.
3. **Where to save** – filled in by itself as a new folder next to your songs, named like the songs folder followed by
   " - ScoreShaper" (for a whole drive such as `E:\`, the folder `E:\ScoreShaper results`). **Change…** picks another folder,
   and a folder you picked stays when you choose other songs. It must not be the songs folder. When your songs lie on a
   shared drive, choose both folders in the same way: two names of one server (its name and its number) count as two places.

Then press **Preview** to see every part and file name without writing anything, or **Process** to make the files; both
work as soon as a songs folder is chosen. The results appear on the right (below the cards in a narrow window), one row per
part. **Open folder** opens the save folder. The three-dot button next to Process holds **Watch folder**, **Delete results…** and
**Save as preset…**. The gear at the top right opens **All settings**, a page with a list of setting groups at the left and the settings of the chosen
group as cards (described under [Settings reference](#settings-reference)); **Done** or the arrow (**Back**) in its corner closes **All settings** and shows the page you were on.

The question mark at the top right opens the **Help** menu: **User guide** (this guide), **Editor guide**, **Quick start** (a short
page on the first run), **Show the Get started list** (brings back the checklist in the empty results area after its cross closed it),
**Keyboard shortcuts**, **What's new**, **Product page**, **Support**, **Licence agreement**, **Third-party notices** and **About ScoreShaper**.

> Tip: try a preset on a small folder first. Preview is fast and shows exactly what Process will do.

A save folder of an earlier run inside the songs folder is recognised by its reports: the files ScoreShaper made there are not
read as songs, and the line under step 1 says how many were left out. Your own songs in it are read, and so is everything when
you choose that folder itself as the songs folder.

### Which song files can I use?

| Format | File endings | Read by default |
|---|---|---|
| Guitar Pro 7 and 8 | `.gp` | Yes |
| Guitar Pro 3 to 6 | `.gp3`, `.gp4`, `.gp5`, `.gpx` | Yes |
| MIDI | `.mid`, `.midi`, `.rmi`, `.kar` | Yes |
| MusicXML (compressed or named .musicxml) | `.mxl`, `.musicxml` | Yes |
| MusicXML saved as plain `.xml` | `.xml` | No: tick **MusicXML as .xml** under **File types** |
| alphaTex | `.atex`, `.alphatex` | Yes |

ScoreShaper cannot read Capella (`.cap`, `.capx`), Power Tab (`.ptb`), TuxGuitar (`.tg`) or MuseScore (`.mscz`) files: in that program, export the song as MusicXML and open that file. A run says how many such files it did not read. A MusicXML file that was not copied completely can still open, with bars or whole instruments missing; ScoreShaper then says that the file ends early.

Guitar Pro 3 to 5 files do not say which alphabet their texts use. Accented, Greek and other such letters are read in the
alphabet of this Windows PC, as Guitar Pro 5 did (Western when that would mix two alphabets inside words).

Words of a `.gp4` or `.gp5` song that belong to no track do not stand under the notes. They are kept at the end of the
song's **Notice** (**File > Song information…**) under **Words of the song:**, and a notice says so. With the lyrics switched
off, a run leaves them out.

A MusicXML part that names its instrument in words only (a sound name, or a part title with guitar or bass) gets that
sound. A notice names the parts that stay a piano.

Other files (documents, pictures, hidden files and folders, Office temporary files starting with `~$`, and the small companion files
starting with `._` that a Mac puts into a zip) are not songs and are ignored. So is what a phone, a Mac or Linux has deleted but still keeps (files starting with `.trashed-` or `.pending-`, and folders such as `.Trash-1000`, `.Trashes` or `#recycle`).

## The results

- One card holds the results. While a run goes on it says "Making files: song 15 of 40" with a progress bar and the time left (before the first run with these settings, the action bar says "First guess for 40 songs: at least about 2 minutes.", a guess from the size of the songs; after a Process run of the whole songs folder that made most of its songs it says "Process takes about 2 minutes for 40 songs on this PC" with the speed measured for the same settings, without the time the PC slept; Preview is faster than Process; the Demo also shows how many of its 5 songs are used), and **Stop run** (next to Process) stops it. During a run the PC does not go to sleep by itself (the screen may still go dark). When the disk gets full or the save folder's drive goes away, the run stops by itself and one notice says so and how many songs were not started. A PDF that is read-only or open in another program is only left out, and the row says so. After a run it gives one line, for example "60 parts from 12 songs, 3 skipped",
  and the plain labels below it count the songs by reason (they are not buttons). A notice above the card says what needs attention and has the button that fixes it:
  **Show the 5** (the songs that could not be made), **Run again and replace** (makes again only the songs that were skipped because their files are already in the save folder, and replaces those files),
  **Buy the full version** (Demo limit), **Choose keys** (songs whose key is unclear) and **Open the catalogue** (after the preset "Catalogue of all songs, no new song files").
  The labels count songs: one for each reason songs were skipped (Demo limit, Exact copies,
  Same music, Already there, Key unclear, Nothing to save, Needs checking, Left out by a filter), and Check, Unchanged, Sheets missing and Stopped when a run has such songs; the numbers of
  all and failed songs are in the **All** and **Failed** chips next to the search box. Songs are added at the bottom of the table as they finish, so the rows you are looking at do not move; when the run ends, the songs that failed move to the top. After **Preview**
  the card says "This is the plan. Nothing was written." with a **Process** button next to it. A second **Process** into the same save folder skips songs whose files are
  already there (the chip **Already there**); to make them again choose **Overwrite** under **Output** > **If file
  exists** (press the gear, **All settings**, to see the Output page). When you change a setting, the table
  is greyed and says the results are from the earlier settings. Put the setting back and the grey goes away.
- The table has one row for each song, with its number of parts, key and level; press the arrow at its left (or the Right and Left arrow keys) to show or hide its parts.
  **Key** shows the major key and its relative minor, for example C/Am (C major / A minor, the same notes).
  A part row has a play icon, the part, its bars, section and status (an icon and a word). Songs that could not be made come first, with the plain reason.
  Select a row and the strip under the table shows the rest: notes, the new files (a practice-speed file also shows its tempo, for example "(70%) = 70 BPM"),
  where the part was cut, repeats, what was left out, the same music in other songs, and the tracks. A double-click on a part row opens the part in the Editor, as **Enter** does. The three chips above the table, **All**, **Failed** and **Skipped**, show every song, only
  the songs that failed, or only the songs that were left out.
- **Play** lets you listen to a part without Guitar Pro: press the play icon in a part's row, or select the part and press Space (or the
  button in the **Now playing** bar at the bottom of the card). While it sounds the icon becomes a pause icon (press it again and **Play** goes on from the same place), the stop icon next to it goes back to the start, and the bar names the part; press the play icon of another part to switch. The part is played from its `.mid` file or, when you saved only Guitar Pro
  files, from a copy made in memory. A Guitar Pro file that you changed after its `.mid` file was written (in the Editor or
  in Guitar Pro) is played instead of the `.mid` file, and dragging and **Copy as MIDI** use it too. **Save** changes only the file you opened, and the files of the practice speeds keep the old music until the part is made again. Nothing is written
  to your save folder, and a **Process** or watch run can overwrite the part while it plays. Play is off, with a tooltip that says why, when no part is selected, after **Preview** (no
  files exist yet) and for parts that failed or were skipped. It plays with the sound chosen under **All settings > Sound** (ScoreShaper's own sound at first),
  a quick preview and not Guitar Pro's sound; it needs no extra program or internet. The free Demo plays too.
- The **notes strip** in the **Now playing** bar draws every note of the selected part: time runs from left to right over the
  whole part (a 1-bar riff and a 300-bar song both fill the strip), low notes are at the bottom, each track has its own
  colour and drums sit in a band along the bottom. The vertical line shows where the sound is, and the time next to
  the strip counts up (for example `0:12 / 1:45`). **Click anywhere in the strip** to move the line and the
  sound there at once (a drag across the strip does not move the line, it marks bars: see **Practise a part**); the **Left** and **Right** arrow keys (click the strip first) move one beat. This also works
  while nothing plays: **Play** then starts from the line. Choosing another part replaces the picture and puts the line
  at the start. With no part chosen, after **Preview**, or for a part that failed or was skipped, the strip shows a short
  hint instead. The strip only looks at the part (also for parts saved only as Guitar Pro, which are read in memory):
  it never changes a file. Its colours come from the app's theme and were checked in Windows' light and dark setting at start-up.
- **Practise a part.** The bar shown while a part plays is the bar as it is written, as in the Editor and on the sheet, with the time through for a bar that is played more than once; a part saved only as MIDI counts the repeats as bars of their own, and so do the marked bars and the loop. Mark bars by dragging across the notes strip, or press **Shift+Left** or **Shift+Right** to mark bars from the
  line; **Esc** (or a click in the strip) clears the mark, and **Esc** while you still drag brings back the mark from before. **Loop** repeats the marked bars. **Speed** (the same list as the Editor: 50 to 150% in tens, and 85%) is heard at once: a part that
  plays starts again at the same place. **Count-in** (one or two bars of clicks before every **Play**, from the place where it starts, also after **Pause** and once before a loop; a
  new speed starts the part again without them) applies from the next **Play**; its clicks are the Editor's metronome clicks, as loud as **Metronome volume** says, in the sound and for the length that the Editor's **Metronome sound** and **Count-in length** (under **More**) say. A part that starts with a very short bar
  (half a bar or less, and shorter than three quarter notes) is counted in with a full bar of the bar after it.
- **Find a song or part.** Press **Ctrl+F** in the results area, or click the search box above the table, and type a song or part name (a part that
  matches shows even when its song is closed; clearing the search brings back the open and closed songs); the chips
  **All**, **Failed** and **Skipped** next to it narrow the table the same way. Right-click a row for **Play**, **Open in the Editor** (or press
  **Enter**), **Copy as MIDI**, **Show in folder** and **Open with your default program**. On a song row **Open in the Editor** and **Open with your
  default program** open the new file when the song has exactly one that was written. When it has several, or none was written, they open the
  original song file; with several the two lines say **original song**. **Show in folder** shows the folder of its parts.
- **The Get started list.** While the results table is empty it shows a checklist of the first steps; each step ticks itself when you do it. The cross
  closes the list, and **Help** > **Show the Get started list** brings it back.
- **Drag parts into your music program.** Select one or several rows (hold Ctrl or Shift to select more), then drag them into a track of your music program or into a folder. A **song row** gives one MIDI file of the whole original song, with the changes of the run (for example the new key), not the parts. **Several parts** of a song arrive as one MIDI file with the parts one after another, in table order, never on top of each other; one part alone stays its own file. **Several song rows** give one file for each song, and parts you selected in addition are joined into one more file. The empty space between joined parts is set in **All settings** (the gear), on the Output page, under **Gap between dragged parts**: **No gap** (the default) or 1 to 4 bars. The files are made in the folder **MIDI for dragging** inside your save folder (a part saved only as Guitar Pro gets its MIDI there too); they stay there, so your music program project keeps finding them. A file joined from several parts is written only when you drag or copy; one of several songs is named after its first part, how many more there are and a short code, for example `Song A part 3 and 9 more (a1b2c3)`. Files that no music project needs can be deleted there. A row that cannot be dragged (it was only planned, failed or was skipped, or its file is gone) is left out, and a line above the table says how many and why. **Ctrl+C**, or right-click and **Copy as MIDI**, then paste into a folder or your music program gives exactly the same files as a drag. A music program started "as administrator" cannot take a drop from a normal program: start both normally, or use **Copy as MIDI** and paste into a folder. With more than 20 rows selected the files are not made ahead: a drag only starts making them, and the line above the table says when they are ready, so drag again then; **Copy as MIDI** shows **Preparing the MIDI files…** and fills the clipboard when they are made. LMMS takes no files dropped from other programs (not even from Explorer): drag or paste the parts into a folder, then use **File > Import** in LMMS. If bends sound too small there, set the pitch bend range of the instrument to 16 semitones, up and down.
- **Log** (the link at the bottom of the card) opens the log on its own page: what happened, with times. **Copy** copies it and **Open report folder** opens the folder of the newest report. The same log is saved as `log.txt` in the run's `_reports` folder.
- **Choose keys** appears in a notice when a song's key was unclear; it opens the songs with their fitting keys in place of the table. Pick a key for each song, then press **Move chosen songs** (greyed, like **Run again and replace**, after you choose another songs folder); **Back to the results** goes back.
- **Delete results…** (under the three-dot button next to Process) moves what ScoreShaper wrote into the save folder (`.gp`, `.mid`, `.pdf`, `.musicxml`,
  `.txt`, unfinished files and `_reports`) to the Windows Recycle Bin and keeps every other file. ScoreShaper knows its own
  files from the reports: a file that no report names, or one you saved again since, stays, and the box says how many are
  kept. Each report folder also holds `written-files.tsv`, a list of the files that ScoreShaper wrote. Keep it: without it
  ScoreShaper cannot be sure which of these files are its own, and leaves them alone. It always asks first, in a box that
  names the kinds of files and how many; the red button says what it does (for example **Move 20 files**), **Cancel** or Esc closes the box and nothing moves. Use **Restore** in the Recycle Bin to bring them back. Windows needs a few hundredths of a second per file, so thousands of files take minutes: the card
  counts the files and **Stop run** stops the deleting (with a Recycle Bin after the group of up to 200 files it is on). Afterwards the card says "No run yet".
  A file that cannot be moved (it is open in another program) stays and is named. On a drive that has no Recycle Bin
  (a network drive, a USB stick, a memory card) the question says so, and the button then deletes the files for good.

## Tutorials

### Practice parts: each riff once

1. Preset **Practice parts of 4 bars, repeats left out** (or **Practice parts of about 16 bars, repeats left out** for longer parts).
2. Process. Each song becomes numbered parts (`Song - 01 - Intro.gp`, `Song - 02 - Verse.gp` …); a part that
   sounds like an earlier one is left out, so you practice each riff once.
3. The **Bars** column tells you where each part comes from in the original song.

### A library of 1-bar riffs, each once in all your songs

1. **Your songs**: the folder with all the songs you want to break down (subfolders count).
2. **What to do**: preset **1-bar riffs from all songs, repeats left out**.
3. **Where to save**: filled in by itself; pick an empty folder with **Change…** if you want another.
4. Press **Preview** first: every bar of every track is listed; rows marked **Skipped** with "Same music as …"
   are repeats that will not be written. Then press **Process**.
5. You get one Guitar Pro file per unique riff, in a folder per family holding the riffs of all songs
   (`Guitars/Song - Guitar 1 - bar 012.gp`, `Bass/…`, `Drums/…`). The **Bars** column says where the riff is in the
   song; select a skipped row: **Same as** in its details says which riff it repeats (in the same song, another song or an
   earlier run).
6. Later runs into the same save folder remember the riffs already saved (the list is kept in
   `_reports/part-index.tsv`), so adding new songs later only adds their new riffs. This also works with the watch
   folder. Leave the riff files in their folders and keep their names. A riff whose file was moved, renamed or deleted
   is saved again when it comes up. To sort riffs you have learned, copy them to another folder.
   A riff whose file was written over with other music no longer counts as saved, so it is written again.
   Riffs saved by another version of ScoreShaper may be compared in another way: they can be saved once more, and no
   existing file is changed while **If file exists** is Skip.
   A song you corrected does not lose to its own old self: after a track got another name, or after you saved a
   `.gp3`, `.gp4`, `.gp5` or `.gpx` song as `.gp` and removed the old file, its riffs are written again (with the same
   file names they are skipped as existing until you choose Overwrite). For a song file you renamed in Windows,
   delete its riff files and press **Process**.
   **Delete results…** (under the three-dot button next to Process) clears the list too.

What counts as the same riff: the same notes, rhythm, playing techniques, dynamics and time signature, also when
it is played in another key or octave. A held (tied) note is not a struck one (two notes tied inside a bar are the one
long note they sound like), a swung bar is not a straight one, the
height of a bend, the note of a trill, a strum, a fade or a half-open hi-hat make another riff, and a silent track
makes none. Riffs are compared within one kind of instrument (guitar riffs with guitar
riffs, bass with bass); drum grooves count as the same only with the same drums and rhythm. Bars in which the track
is silent are left out. The first song in folder order keeps a riff (**Which repeats** = Last keeps the last one).

To change the recipe, open **All settings** (the gear): on **Repeats** choose Match by = Notes and rhythm to ignore
techniques, or untick **Match transposed** to keep the same riff in another key; on **Split** choose **Every [N] bars** and set the number to
2 for 2-bar riffs; on **Tracks** keep only **Guitars**. When **Match by**, **Match transposed** or **Match octaves** differ from those of an earlier run into the same save folder, a note says that the riffs saved before were compared with other settings, so they can be saved again.

A large folder takes time and space: a test library of 1,162 songs took 41 minutes on an ordinary PC and gave
215,530 riff files (1 GB). Try a few songs with **Preview** first. **Stop run** stops cleanly and
still writes the report and the riff list for the songs already done. A restart or sign-out of Windows stops the run in the same way,
and ScoreShaper waits a few seconds for them to be written.

### Printable practice sheets (PDF)

1. Preset **Printable practice sheets, one per family** (a separate, shorter sheet for guitars, bass, drums …) or
   **Printable practice sheets, whole band on one sheet**, or switch **PDF sheets** on under
   **All settings** → **Output** with any other preset.
2. Process. Next to every part's `.gp` file you get a `.pdf` with notes and tab, a heading (song, part, section,
   bars, key), section names above the lines and page numbers, ready to print for pupils or the music stand.
3. The look is set under **All settings** → **Notation** → **Printed sheets** (**Paper** and **Note size** also count for **Print…** and **Export…** in the Editor):
   - **Paper**: A4 or Letter. **Note size**: Normal (more bars per page) or Large (easier to read from a stand). With Large the
     music is never drawn smaller than Normal, a busy bar may stand alone on a line and the sheets have more pages.
   - **Show**: Notes and tab, Tab only, or Notes only for guitar, bass and banjo (keyboards, vocals and drums always show
     notes). With tab only, the rhythm is drawn under the tab.
     Some marks are drawn on one of the two staves only. **Palm mute** (P.M.) and the letters that name a harmonic (N.H., A.H.) need the tab; finger
     numbers, **Accent**, **Heavy accent**, **Staccato** and **Tenuto** need the standard staff. On the other staff alone they are not drawn, but they stay in the file.
   - **Bars per line**: 0 lets the layout choose and is best for most songs; 1 to 8 fixes the number (a busy line is drawn smaller, and when that is not enough it gets fewer bars).
   - **Fit at least 2 bars per line** (on by default): with Note size Normal and bars per line 0, a busy part that would get only one bar on a
     line is drawn smaller, so lines hold at least 2 bars (busy songs: 2 bars per line instead of 1, fewer pages). The notes never get smaller than about two thirds of the
     Normal size; a very busy bar may still stand alone. The tuning list and chord boxes keep their normal size. The sheet of a very large band can get smaller than two
     thirds so that a line fits the page; a sheet for each instrument is the better choice then.
   - **Simplify rests** (on): rests are written as the fewest rests the beat allows – two 1/16 rests on a beat become
     one 1/8 rest, a dotted rest that hides the beat is split to show it, and an empty bar gets one centred
     whole-bar rest. Rests that carry a fermata, a triplet or a grace note are left as written.
   - **Hide extra voice** (on): a second voice that only holds rests in a bar is not drawn.
   - **Multi-bar rests** (on): several empty bars in a row become one bar with the number of bars. A bar that shows something
     of its own stays apart: a text, chord name, lyrics or swell on a rest, a new time signature, a tempo mark or a swing sign.
   - **Hide empty staves** (on): a track with nothing to play on a line leaves that line; the marks of the song (tempo, endings, jump words, swing) stay, written above the line.
   - **Join tiny rests (MIDI files)** (off): a rest of up to a 1/32 or a 1/16 right after a note joins the note, when that gives a
     normal note value. This helps MIDI files whose notes end a little early. A note's start never moves.

Every sheet is checked before it is saved: the tidied copy must hold exactly the part's notes – same start,
string, fret and pitch – and only "Join tiny rests" may make a note longer. A sheet that fails the check is left
out with a warning in the results; the part's other files stay. Only the sheet is tidied; the `.gp` and `.mid`
files keep their rests exactly as written.

**One PDF per song (all parts).** Under **All settings** → **Output**, next to **PDF sheets**, this option (off by
default; greyed while PDF sheets is off) also writes one PDF for each song, named `Song name - sheets.pdf`, in the
song's folder (or in the save folder when there is no folder per song). It holds every part in order; each part starts
on a new page with its own heading and has a bookmark, so a teacher can print one file per song and a viewer can jump
from part to part. The per-part PDFs are still written next to it. When practice speeds are set, the song PDF shows each
part at full speed (the first speed when 100% is not one of them). A part whose sheet could not be made is left out
of the song PDF and named on its first page; the results show the usual "PDF sheet not made" warning for it. A song with
a part that failed gets no song PDF. The results and `report.csv` list the song PDF on a row of its own below the parts.
Parts that ScoreShaper leaves out before it writes them are not in the song PDF. With **Also across songs** it can still show some parts that have no file of their own, because it is made before all songs are compared; a note in the results says how many. A song PDF that is already there is kept when **If file exists** is Skip. A song whose only new file is its song PDF counts as done; its parts show as skipped.

Chord boxes are shown only for chords the part plays, and alphaTab's tuning box shows the strings above the music. A long text above the notes that would run into the next one or off
the line is broken into shorter lines. A tempo mark that only repeats the tempo, or has no room beside the other marks of its
bar, is left off the sheet; it still plays.

### Backing track without guitar

Preset **MIDI backing track without guitars** writes each song without its guitar tracks, ready to play along.
Similar presets remove the bass or the drums.

### Move every song to one key

1. **All settings** (the gear) → **Pitch** → **Transpose: To key**, choose the key as its root note and **Major** or **Minor** (for example G and Major) and the
   direction (**Nearest**, **Up** or **Down**).
2. Process. The key is found from the notes played. When several keys fit equally or almost equally well (common in pentatonic
   riffs), the song is not moved but listed with all fitting keys. A notice above the results says so; press its button **Choose keys**, pick each song's key and press **Move chosen songs**.

A song where any note of the saved tracks cannot be played after the move (below the lowest string or above fret 24) fails with the
bar and note named; nothing half-changed is ever written. A track that **Keep tracks**, **Remove** or **Keep only** (**Before split**) leaves out
does not stop the song, unless a **Merge** takes it in or another track change stands before it in the list. Two voices of a track never get the same string at the same time,
unless the song already had them there.

### Retune to Drop D, Eb or your own tuning

**All settings** → **Pitch** → **New tuning**. Every note keeps its pitch; only strings and frets change. **Same frets** moves the
strings together with a transpose, so every note keeps its string and fret. A custom tuning changes only tracks with that many strings;
when another track changed, the song is marked **Done, check**. On a guitar or bass with more strings than usual the results name both
words, such as "Drop D (7-string: Drop A)"; the library's tuning list says Drop A.

### MIDI to tab

MIDI files are read like Guitar Pro files: strings and frets are chosen for you (standard tuning; for a guitar six strings
tuned lower, or a seventh and eighth string when the music goes below C; for a bass a fifth string or a lower tuning), the timing is rounded to clean note values, and channel 10 becomes drums.
When the file sets no instrument for a track, its name decides: drums, a bass or a guitar. Other such tracks are
written as piano notes without a tab, and a warning names them.
The volume and pan of each track are read in 17 steps; a change of them later in the song is not taken over, and a warning says so.
The key signatures, later changes of instrument and the pitch wheel (bends, with the bend range the file sets) are
kept. Markers become the sections of the song, each at the start of the nearest bar. A MIDI file that ScoreShaper writes holds the sections as markers and
the scales and chords of the song as texts, and opening it brings them back. A Guitar Pro file that a run on the Process page writes holds no pitch-wheel curves; open the MIDI file in the
**Editor** and save it there to have them as bends. A warning names what is not taken over when the file has it: the
pedal, lyrics, volume or pan changes along the song, expression and sound variations. A drum kit other than the
standard one (brush, jazz and so on) is named too: the **Editor** keeps it for **Play** and MIDI files, but a Guitar Pro
file and a run cannot keep it. Track names and titles
keep their letters in any alphabet. Hits or notes that are too close to be written one after the other are named too: of
the same drum or key (a flam, a very fast roll) the loudest one stays, and different notes that then stand on top of each
other are listed with their bars.
Opening a MIDI file already puts overlapping notes into up to four voices; in the **Editor**, **Merge voices into chords** (**Voice** menu) brings them together again.
Use **Whole songs as Guitar Pro files** to turn a folder of MIDI files into tab. A Guitar Pro file has no place for the exact loudness of a
MIDI note, so a run gives each beat the nearest loudness mark and says so once for each song; a MIDI file of the run keeps the exact
values, and PDF sheets show no such marks.
**Convert only** (group **Whole songs**) changes nothing in the music: no cutting, no track or pitch change, nothing left out, every Notation extra kept. It only converts each song to the file type chosen under **Save as** on the **Output** page: Guitar Pro + MIDI (the preset's start), Guitar Pro, MIDI, **MusicXML** (one **.musicxml** file per song, written as described under **Export as MusicXML…**) or **Text tab** (one **.txt** file per song holding the text tab of every track with strings, each under a line with the track's name; a song without such a track fails with a sentence saying so; with one file for each track or family, a part without strings, such as the drums, gets no text tab and is listed as skipped with that reason, while its PDF sheet is still made and the song is done; its bars are numbered as **Export as text tab…** says for a run). Every note of the new file is the note of the song (the pitch is checked note by note); what a MusicXML file or a text tab cannot carry is listed under the two export sections and named in a notice after the run. A file name that is already taken follows the same rule as for every other file (skip, overwrite or add a number such as "(2)").

### Library: duplicates and catalogue

**Write catalogue** and **Also across songs** work only in the full version; the Demo shows them switched off.

**All settings** → **Library**: **Exact copies** (identical files) can be kept, skipped, or moved to the Windows Recycle Bin, from
where they can be restored. Of identical files a song that is already saved stays; else the one with the shortest name stays (then the oldest, then the first by path). Process asks before it moves anything. The parts, track colours, pitch ranges, backing audio and picked key of a moved file go over to the file that stays; where that file has its own, they stay and its row says so. A folder reached through links is read once, and one file seen under two names is no
copy of itself. **Skip same music** leaves out songs whose music equals an earlier song, even in another
file type. The music is the notes, how they are played, the time signatures, tempos, repeat signs and endings; the order
of the tracks and empty tracks do not matter. A song is only left out for a song whose files are saved: when that one fails, is filtered out or saves nothing,
the next one is written. A song that is already saved stays: it comes before all others. Then songs come in the order of their names, with exact copies and files named like a copy (`Song (1)`,
`Song - Copy`, `Song copy` next to `Song`) after the others; **Also across songs** takes the songs in this order of names. **Write catalogue** makes `catalog.html` and `catalog.csv` with key, tuning, tempo, length, techniques and
difficulty level (1–10) for every song; the HTML page has a search box and sorts by a click on a column heading, or with the keyboard (Tab to a heading, then Enter or Space); a line says how many songs a search leaves.
**Filters** process only songs with the chosen tunings, keys, tempo or level; empty or 0 means any. A key is
written like C/Am (a major key and its relative minor share the notes, so both match the same songs); C major, A minor and C-Am still work. A tuning that no song has is named in a notice, with the tunings your songs do have.

### Practice speeds

**All settings** → **Pitch** → **Speed** → **Speeds (%)**, for example `70, 85, 100`, writes one set of files per speed (`Song - 01 (70%).gp`); the full-speed file is named `Song - 01 (100%).gp`, so it sorts with the others.
**Speed-up file** also writes one file that plays the part once at each speed, slowest first. It is greyed until at least two speeds are listed.
A text tab holds no tempo, so it is written once for each part, with no speed in its name.

### Watch folder: new songs are processed by themselves

This works only in the full version; in the Demo the button says so.

1. Set up the three steps as usual (for example your downloads folder as **Your songs** and the preset
   **Printable practice sheets, one per family**).
2. Press the three-dot button next to Process, then **Watch folder**. From now on every new or changed song in the folder is processed as soon
   as it is complete (copying or downloading has finished), with the settings of that moment. The results table and
   the log keep growing; a row you opened or chose stays as it is. The report on disk is brought up to date at most every half minute, and when watching stops. A green notice above the results names the watched folder and has the buttons **Open last report** (the folder with the newest report and log) and **Stop**.
   Songs that arrive later in a linked folder (a folder that only points to another place) are not noticed while
   watching; press **Process** for them.
   When the songs folder cannot be reached (a drive pulled out, the folder renamed), the green notice says so, and watching
   goes on when the folder is back.
   When you rename or move a song while watching, it is made again under its new name; the files under the old name stay.
3. Press **Stop watching** (or **Stop** in the green notice) to end. The run settings are locked while watching (the page list, Look and MIDI input stay usable), and watching is always off when ScoreShaper
   starts. **Stop run** while watching stops the run after the part being written and stops the watching too. Files in the save folder and unfinished downloads are never processed, and exact copies are never moved
   while watching. A new song is checked against every song in the folder for exact copies, and against the songs processed before it (the run before watching and this watch session) for **Skip same music**. The run before watching counts only for the songs of the watched folder that have files in the present save folder, so a song of another folder with the same name never has its files written over.
   A changed song replaces its own files, also those made on an earlier day, as long as they are as ScoreShaper wrote
   them (it reads this from the reports in the save folder). Every other file, one you saved again since or one no report
   names, is never written over, also with **Overwrite**, and the song's row names it. Files that an older version of
   ScoreShaper made are never counted as a changed song's own: with **Skip** they stay, and with **Overwrite** they are
   replaced only when the report of a single run shows that they are unchanged.

### Old files after other settings

When a song was made before with other settings (other part lengths, another tuning, other file types), files of the
earlier run can stay beside the new ones. ScoreShaper does not remove them: a notice after the run says of how many songs
such files are left, and the song's row in the report names them. A song that you rename or move to another folder counts as a new song.
The files made under its old name or place stay until you delete them.

## Editor

The **Editor** (the second item on the left rail, **Ctrl+2**) is an editor: you open a song or start a new one, change
notes, bars and tracks, listen to it and save it. It is made for quick corrections and short ideas. It does not yet have
everything a full notation program has, and it is not meant to replace one. **F1** in the Editor opens this chapter.
Nothing changes in a song file until you save.

### Open a song or start a new one

- **Open song…** (**Ctrl+O**) opens a song file of any kind ScoreShaper reads, and a **.txt**, **.tab**, **.btab** or **.crd** file that holds a text tab (see
  **Open a text tab**). You can also drag a song file onto the Editor. When something of the file could not be read (notes left out, a file that ends
  early), a notice says so as the song opens; after a MIDI file it also says to save under another name to keep the original.
- The songs list is read again when you come back to ScoreShaper.
- The **files panel** at the left lists **Recent** songs, **Your songs** (the songs folder, with **From audio** inside it)
  and **Made by ScoreShaper** (the save folder). Songs of one group with the same file name show their folder under the name. Type in **Find a song** to narrow the list. Double-click a song, or select
  it and press Enter, to open it. Right-click a song for **Open**, **Open in piano roll**, **Compare…**, **Pin to top** (or **Unpin**), **Rename file…**, **Delete song…**
  and **Show in folder** (from the keyboard: the **Menu key** or **Shift+F10** on the song). Pinned songs stay at the top; **Clear recent** forgets the recent songs but keeps the pinned ones.
- When you move your songs to another folder or drive and choose it as the songs folder (pick it, drop it, or leave its box),
  the parts, track colours, pitch ranges, added audio files and remembered views of the songs follow them to the songs that
  are at the same place in the new folder. The old entries stay while the old song file or its drive is there, so a copy you keep loses nothing. A pinned or recent song
  changes to the new place when the old file is no longer there. Parts, track colours, pitch ranges and the recording also follow a
  song that you move in Windows under the same name: they are taken over when you open it. For a new name, use **Rename file…** in the files panel.
  **Files** (above the music) shows or hides the panel.
- **Compare…** (right-click a song in the files panel) asks for a second song, then lists the bars that differ, for every track name both songs
  have: **pitch differs**, **length or place differs**, or both. A copy that was transposed counts as different. Bars with the same notes are matched first, so an inserted or deleted bar gives one line such as **Bar 3 is only in the second song.** and does not make the bars behind it differ. A link beside each line opens the
  first or the second song in the piano roll at that bar; the list stays open beside the Editor. Neither song is changed. The songs are read as their files are saved: when the open song has unsaved changes, the list says on top that they are not in it. Tracks that only one song has are named, not compared. Of several tracks with the same name, those with the most equal bars are compared with each other.
  Only the notes are compared: pitch, place and length. Strings, playing marks, the loudness of the notes, fingerings, texts, chord names, lyrics,
  sections, tempo, key and time signatures, repeats, endings, jumps, tuning, sounds and volume are not compared.
- **Reopen last song** (**All settings** > **Songs and files**, under **Editor start**; off at first) opens the song you had open last when ScoreShaper starts,
  if its file is still there; if the file is gone, nothing opens. A song restored from a backup copy comes first.
- The plus icon next to **Find a song** starts a **New song…**. Choose a **Title**, **Start from** (a template: **Guitar and bass**,
  **Band**, **Piano** or **Drums**, then the templates you saved), a **Key** (its root note and **Major** or **Minor**), a **Time** and a **Tempo**,
  then press **Create**. A new song has no file yet: you choose its name and place when you save it.
  - A template holds **tracks only**, each with its sound and tuning, and the line under the list names them. **Guitar and bass** is an
    acoustic guitar and an electric bass, both in standard tuning; **Band** is an electric guitar, an electric bass, a piano and drums;
    **Piano** and **Drums** are one track each. The key, time and tempo always come from the boxes of the window. The list starts on
    the template you used last time (**Guitar and bass** the first time).
  - **Save as template…** (**File** menu; off in the Demo; no key) asks a name and keeps the tracks of the open song, with their names, sounds,
    tunings, capos and second staves but none of the music, as a **.gp** file in the **templates** folder next to the settings file (the folder of
    **settings.json**). The templates are listed in **Start from** after the four ready ones. A name that a ready template has, or that
    another saved template has, is refused with a sentence.
    Right-click a saved template in the list for **Rename** or **Delete**; **Delete** moves the file to the Recycle Bin, so you can get it back from there.

### The screen

![The Editor with a song open: the files button, the toolbar, the overview strip, the music on its sheet, the Details panel and the track strip under the music](images/guide-2.10.0-editor.png)

- The main window always opens maximized, on the screen it was last on. The size you had is kept for when you make it smaller.
- The name of the open file stands in the title of the window. Hold the mouse on the place beside the song's title (**Your songs**, **Other folder** and so on) to see the whole path.
- The **menu bar** above the toolbars has **File**, **Edit**, **Note**, **Bar**, **Voice**, **Track**, **View**, **Play** and **Check**, and
  **Tools** for the score tools (see **Score tools** below).
  Every action of the score is in one of them; the piano roll's own drawing tools, grid and scale are on its toolbar. Each line is there with its key beside it; a line that cannot work now is greyed, and its tooltip says why (keys skip such a line; **Find a tool**, **Ctrl+Q**, says the reason). **Play** also
  holds the four switches that are under **More** (a tick shows what is on), and **Check** has the Song check (below) and the lines for songs made from audio.
  After a menu closes the keys go back to the music.
- **Song check** (the **Check** menu) finds the faults of the open song and only reads it until you press **Fix all**. **Check bar lengths** (**F4**, Guitar Pro's key) puts a **+** (too long) or a **-**
  (too short) above the number of every bar that does not fill its time signature and opens the list; **F4** again takes the marks away. **Check song…** (no key) opens the same list with more kinds,
  each line naming its kind: **Bar length**, **Tuplet** (a tuplet that is not complete), **Hammer-on** (the next note is on another string or on the same fret; a lower fret is a pull-off and is fine, and so is a note on another string that the left hand taps), **Fret too high** (above the
  track's highest fret, less the capo; only for guitars, basses and other plucked instruments), **Overlapping notes** (the same pitch starting while it still sounds in one staff; two strings struck together on one pitch are no fault), **Out of range** (the red notes), **Two frets on one string** (two voices hold different frets of one string at the same time) and **Empty track** (a track without a note beside tracks with notes). After them come places that are only unusual and may be meant that way: **Unusual: loudness** (the loudness changes from soft to very loud, or back, from one note to the next and stays there; not at a section or after a long rest) and **Unusual: far note** (up to three notes in a row an octave or more away from what the track usually plays). The line above the list counts them apart. Each line shows the kind, track, bar and voice; a click
  on it puts the cursor on that note (for a bar length on the first beat of the bar). The list shows at most 500 lines and then says "Showing the first 500". A short first bar counts as a pickup, but in a bar made a pickup with **Pickup bar…** every track must be as long as the pickup; a short bar that ends a repeat is allowed, and a bar with empty space is
  fine when its time is complete. A red box on a bar in the music marks the same wrong bar lengths. **Fix all** adds rests to the bars that are too short and takes the rests at the end off the bars that are too long, as one undo step (**Ctrl+Z**); it never removes a note, and a long bar that
  ends with a note, or whose end is not whole rests, stays as it is with the reason in its line. Saving does not run the check.

![The Song check window: a list with Kind, Track, Bar, Voice and What is wrong, one Bar length line for bar 6 of the Guitar track, and the Fix all and Close buttons](images/guide-2.10.0-song-check.png)

- The music is drawn as a page (**Page**) or as one long line (**Line**). In the page view the line breaks stay where they
  are while you type, and are set anew from the window's start after Undo, zoom or a change of the window size. Use **−** and **+** (or **Ctrl** and the mouse
  wheel) to zoom, the mouse wheel or **Page up** and **Page down** to scroll, and **Go to** (**Ctrl+G**) to jump to a bar.
  When one line with all its tracks is higher than the music area, the wheel and **Page down** first scroll inside the line, so the lower tracks are seen, and then
  go to the next line (**Page up** and the wheel go back the same way). In the line view an upright scroll bar appears for such a line. When the cursor goes to a
  track that is above or below the area, the music scrolls to it.
  **Fit width** (page view only) makes the page fill the width of the music area and follow the window's size; zooming ends it.
- The **overview strip** above the music has one row for each track and one small block for each bar that holds notes, with
  marks where the key, the time signature or the tempo changes. Click it to move there; drag it to select bars. A click on a section name, above the rows, keeps the track you are on.
- **Tracks** in the toolbar holds **Hide empty staves** and **+ Add track…**; which tracks are shown and which one edits go to is chosen in the track strip (below).
  **Hide empty staves** leaves a track out of a line where all its bars are empty; the marks of the song stay, written above the line (the Editor remembers it for the next song, apart from the sheets' setting of the same name; it is also a line of the **View** menu). The keyboard moves into the box when it opens, and **Esc** closes it. **+ Add track…** opens **Add track**
  (also in the **Track** menu, **Ctrl+Shift+Insert**): choose the **Sound** (any of the 128 General MIDI sounds, listed in their 16 families, or **Drums**; type in
  **Find a sound** to narrow the list, and click a line, or press Space on it, to hear a short chord with that sound), the
  **Name** and, for a guitar or bass, the **Tuning** (6, 7 or 8 guitar strings, 4, 5 or 6 bass strings). The new track comes
  last and gets the cursor. **Sound…** in a track's menu (or the **Track** menu) opens the same list for that one track, without **Drums**: a pitched track never
  becomes a drum track or back, and a drum track has no **Sound…** line. **Change** sets only the sound, as one undo step; the notes, strings, tuning and staff stay. Later bars that only repeat the track's old sound change with it; from the first other sound, or one set with **Sound change…**, they stay. The chord
  you hear is on the middle note of the track's notes. A track's sound is also in the tooltip of its name in the track strip and in the **Sound** box of the **Details panel**.
  A .gp and a .mid file keep the sound. The **Track** menu also has **Duplicate track** (a full copy right after the track, with a name of its own such as "Lead copy 2", with both staves of a piano track) and
  **Mute track** and **Solo track**: a muted track is silent, and while any track is soloed only soloed tracks are heard.
  Mute and Solo last until the song is closed; they are not saved. A mute or solo that the song file holds is on when you open the song, and stays in the file as it was.

![The Sound window of a track: "nylon" typed in the Sound box, the list narrowed to Acoustic guitar (nylon) under Guitar, and the Change and Cancel buttons](images/guide-2.10.0-sound.png)

- Each track has a **volume** and a **pan** in the track strip, between **S** and **…**. The volume slider is in percent,
  where 100 is the volume the track has in the song, with its number beside it. It goes on above 100 up to the loudest level Guitar Pro has (for a track
  written at 13 of 16 levels that is 123), so a track that was saved quieter can be turned up again after you open the song. A track that is silent
  in the song shows 0, and there 100 is the loudest level. A track that only starts at 0 and is turned up by a volume change before anything is heard opens with the level of that change. The pan slider goes from
  **Left 100** over **Centre** (0) to **Right 100**. Both are narrow; while the mouse is over them or the keyboard is in them, full-size sliders also stand in a small box just above the track, where the pan says
  **C**, **L** or **R** with its number. Click and drag, or click a slider and use the arrow keys (a click on the music gives the arrow keys back to it); they move in the steps Guitar Pro has (16 levels), so what you hear is what is saved.
  The sound changes at once, also while the song plays, and the play line and a recording go on. One drag is one undo step. **Mute** only silences the track: its slider keeps its value.
  **Reset mixer** in the track's menu (or the **Track** menu) gives back the volume and pan the song had when you opened it. A volume or pan change later in the song follows the sliders: it is scaled with the volume and moved with the pan, in what you hear and in an exported .mid, while the change in the song stays as it is. The volume and pan changes of a Guitar Pro 6, 7 or 8 song (a fade-out, too) are played in this way and written into MIDI and audio files; a **.gp** save cannot keep them, and over a .gp file the save question names them. In a Guitar Pro 3, 4 or 5 song a volume or pan change that takes some time moves beat by beat, and one meant for all tracks reaches every track. Each drum track has its own volume; drum tracks which play together share one pan, that of the last one you hear. The volume and pan are saved in
  the song: a .gp file keeps them, and a .mid file gets them as controller 7 (volume) and 10 (pan) at the start of the track's channel. The **Mixer**
  line of the **View** menu (**Ctrl+Shift+B**) shows or hides the two sliders in every track. The Demo has them too; it only does not save.

![The track strip under the music with the mixer shown: each track has its name, the show tick, M and S, then a volume slider at 100 and a pan slider, and the … button](images/guide-2.10.0-mixer.png)

- **Colour** in the track's menu gives a track one of eight colours (or **No colour**). The colour shows in the track's name box, in its row of the overview and in its notes in the piano roll. It is kept on this PC for the song's file, not inside the song, so a Guitar Pro or MIDI file does not carry it and **Undo** does not take it back. When another program changed the song's file, colours, parts and pitch ranges follow a track by its name; where it cannot be told which track is meant, they are left out.
- The **track strip** under the music is the one place for the tracks: a click on a name makes it the active track (the cursor goes
  into it, to the same moment of the bar, and edits go to it; the track with the cursor has a coloured border), the check box shows or hides it (a new, duplicated or restored track is shown and the hidden ones stay hidden, and at least one track always stays shown), **M** mutes it, **S** solos
  it and **…** opens its track menu. When two tracks have the same name, lists and messages add the number, **Lead (track 2)**; a track without a name is **Track 2**. The **Tracks** button in the toolbar only holds **Hide empty staves** and **Add track**. In the piano roll's
  track list the eye does the same as the check box of the track in the track strip: it shows or hides the track in the score and its **faint notes** in the roll; a click on the name makes it the active track, as in the strip.
- A note outside the pitch range of its track is drawn **red** (see **Pitch range** under **Score tools**).
- **Details** shows or hides the panel at the right with the note, the track and the bar under the cursor. On a narrow
  window (1366 pixels) the panel floats over the music instead of taking room from it.
- **Full screen** (**View** menu, **Alt+Enter**) makes the window cover the whole screen without its frame; the same line or key ends it, and so does leaving the Editor. Guitar Pro's key for it, **F11**, is **Count-in** here, so it is not used. Full screen is not saved: ScoreShaper starts maximized, with its frame. On a small screen it gives the music the room of the frame and the taskbar. In a low window (a small laptop with large text) the strip above the music is left out, and while the Editor shows, the header is too: **Help** and **All settings** are then at the foot of the rail.
- **Fretboard** (**Ctrl+F6**) and **Percussion** (**Ctrl+0**) show or hide a pane under the music. Both are in the **View**
  menu and have a button in the toolbar beside **Files** and **Details**. Each pane has **Previous beat** and **Next beat**
  buttons, the same as the **Left** and **Right** cursor keys. A click in a pane is one undo step, like typing. A click in the
  **Fretboard** pane does not play the note; a click on a drum button of the **Percussion** pane plays the drum first (see **Drums**).
  - The **Fretboard** pane draws the strings and frets of the active track and, under them, a piano keyboard. It shows the
    notes at the cursor. In a low window the keyboard, the strip above the music and then the track strip make room for the music, and after
    that the pane scrolls. A track with notes above fret 24 shows those frets too. **Scale** and its root drop-down mark the tones of a scale; the line under them gives its intervals
    ("1 b2 b3 4 5 b6 b7") and its note names for that root. The **Find** box narrows the **Scale** list by what you type, and **Hear**
    plays the scale up from its root with the sound of the track (a note the track's strings cannot play is refused with a sentence, and
    nothing plays). **Copy picture** puts the fretboard as it is drawn (without the keyboard) on the clipboard, to paste into another program. **Frets** (two boxes, 0 to 24; they start at 0 and 24) limit the drawing to those frets: a mark outside them is not drawn.
    In the **Find** box and the two **Frets** boxes **Enter** or **Esc** gives the keyboard back to the music.
    **Selected notes** (a choice in **Scale**, after **Song key**) marks the scale found from the notes that are selected,
    built on the lowest of them. **Chord** and its root drop-down mark
    the tones of a chord; a chord tone shows over a scale tone. **Song key** (the first choice in **Scale**) marks the scale
    of the key the notes suggest (natural minor when the song is written in that minor key). **My scales…** makes scales of your
    own: a name and the notes above the root, ticked or typed as steps ("2 2 1 2 2 2 1" is major; the steps add up to 12). **Copy** starts from any scale
    of the list under a free name, such as "Lydian (2)", and **Hear** plays the scale up and down (press it again to stop). Your scales are listed after the built-in
    scales here and in every tool. The last line of every scale list is **My scales…** too: a scale you save there is chosen at once. Click a fret or a key to put that note at the cursor; click it again to take it away. A
    track without strings (piano, strings, flute) has no fretboard and says so, but its keyboard still puts notes in; a
    drum track takes its hits from the **Percussion** pane.
  - The **Percussion** pane has a button for each drum of the active drum track (the 18 pieces of the standard kit, and any piece
    the **Kit map…** adds). A button
    is on while the beat at the cursor has that hit. Click a button to put the hit at the cursor, or to take it away. In any
    other track the pane says "The cursor is not in a drum track." With the keyboard, **Up** and **Down** choose the drum (also a drum of the beat at the cursor that the pane has no button for)
    (the cursor sits on its line of the drum staff) and any number key puts its hit at the cursor or takes it away. The **Drums**
    part below says more about the kit, the hits and the drum marks.
- The **status line** under the music shows the bar and beat, the track, the string and fret, where typing goes (tab or
  staff), insert or overwrite mode, the voice and how many steps can be undone. A dot next to the song title means it has changes
  that are not saved. Five of its items open a short list when you click them, or press **Enter** or **Space** on them: the **bar**
  (the **Go to** box), the **track**, **where typing goes** (tab or staff), **insert or overwrite mode** and the **voice** (1 to 4).
  **Esc** closes the list.
  A screen reader speaks the cursor's place as you move it, for example "Bar 3, beat 2, string 4, fret 5, quarter note, C sharp". How the note is played comes last, only when there is something to say: the marks of the Technique menu, the fingers, a barre line, the text on the beat and the chord name ("Bar 13, beat 2, string 5, fret 7, eighth note, C sharp, bend, text: slowly"). What begins there is said after the bar number (a section name, a sign such as Segno or Coda, a new time signature, key or tempo, a repeat start, an ending; a repeat end and a jump such as D.S. al Coda on the last beat), for example "Bar 19, 7/4, beat 1, ..."; empty space is read as
  "quarter of empty space", not as a rest. The string is named on rests too; a staff says the pitch with its octave ("C sharp 4") and a drum track the drum. Where the
  staff or drum line of the cursor has no note, the notes of the beat are named ("C 4, no note here, the beat has D 4, quarter note"). When
  only the string, pitch or drum changes, it is said first. Notes that share a beat are counted ("beat 1, 2 of 4"), the voice is named when it is not voice 1 or
  the bar holds more voices, a tied note is "held", a dead note is called so, and a chord gives its size, for example "Bar 1, beat 2, string 6, fret 3, held half
  note, G, chord of 3". When the cursor comes into another track, the track is said first ("Track 2, Bass"). While the song plays the place is not said; it comes at pause
  or stop.
  Keys that change something say so: "Insert mode" or "Overwrite mode", "Staff" or "Tab", "Voice 2", how much is selected ("12 notes selected, bars 3 to 4"),
  "Copied 12 notes", "Undone: …" and "Redone: …", and for the playback keys the new speed or "Loop on", "Metronome off", "Count-in on". These are said while the song
  plays too.

### Enter notes

Click a note or a place in a bar to put the cursor there (the faint note over an empty string only shows where; type a fret, or press Enter on the staff, to write it). **Tab** switches where typing goes: to the tab or to the
staff. Both write into the same song, so you can use either. The cursor is a box on its string (tab) or its note line (staff),
also where there is no note yet, and a column after the last bar at the end of the song. Typing goes to the track of the
cursor: click the track's name in the track strip (the cursor goes there, to the same moment of the same bar), click its staff, or press
**Ctrl+Down** for the next track and **Ctrl+Up** for the previous one. A piano track with two staves has one stop for each: click the lower staff for the left hand, or step to it with **Ctrl+Down** (see
**Double staff for keyboard tracks**).

- On the tab, type the fret: a digit **0** to **9** sets or adds the note on the cursor's string. The other notes of the
  beat and the beat's length stay, and the cursor stays on the beat, so you can type a chord with **Up** and **Down**
  between the digits. **Right** goes to the next beat. A second digit within a second makes a two-digit fret on the same
  note, for example 1 then 2 is fret 12. **Up** and **Down** change the string.
- On the staff, a digit **0** to **9** writes that fret on the string where it sounds nearest the cursor's line or space.
- On the staff, a letter or **Enter** replaces the notes of the beat; to add a note to a chord, click its key in the **Fretboard** pane or play the chord on a MIDI keyboard.
- On the staff, **Up** and **Down** move the cursor to the next higher or lower line or space of the key, and
  **Ctrl+Shift+Up** and **Ctrl+Shift+Down** go an octave (on the standard staff of a pitched track; the tab and a drum track have none). **Enter** writes the note at the cursor's line or space, with the chosen length. Clicking on the staff only puts the cursor on
  that line or space (also in Insert mode); it never adds a note.
- On a track without strings the letters **A** to **G** write the note nearest the note before it in the same voice, in the
  key of the bar: in B major **F** gives F sharp. On a track with **Written pitch** the letter is the note the staff shows.
- Enter on the staff goes on to the next beat. At the end of the song the next entry adds a bar in every track. When the note you
  wrote (with a letter, **Enter** or a MIDI keyboard) is held over the bar line, the cursor goes past the held part, so the next
  note does not cut it off. A note in a new bar or voice that is longer than the bar is held into the next bar too; a rest fills the bar.
- Typing over a note keeps that note's length, dots and tuplet; typing over a grace note changes the grace note. The **R**
  key makes a tuplet note or a note shorter than the chosen length a rest of its own length, and takes a grace note out.
  A note typed on a rest, or as a new beat at the end of the song, gets the
  length you chose: the lit length button on a rest shows it. A shorter note leaves the rest of the time as a rest, and a
  longer one takes the rests after it and pushes the later music on. Typing also ends the selection.
  **Dot** and **Double dot** on a rest with nothing selected choose the dots of the next note in the same way, until you press a length button.
- The length buttons (**1**, **1/2**, **1/4**, **1/8**, **1/16**, **1/32**) set the length of the note or rest, and **+** and **-**
  make it shorter or longer. A longer or dotted note takes its extra time from the rests right after it in the bar (a rest
  that is only needed in part is cut short); when a note is in the way, the later music of that track and voice moves on, up
  to the next empty bar, and a note that no longer fits its bar is tied over the bar line. The text, chord name and lyrics of a rest that is used up go to the longer note, and the status line says so. Several selected rests in a row
  are divided again: four 1/4 rests made **1/8** are eight 1/8 rests. A note keeps its ties when you change its length or its
  dots; only a note that gets shorter lets go of the note after it. A triplet, **Rest** and **Split** take the ties of the note off
  first, in the same undo step. When several notes are selected, a tuplet note, and for halving, doubling and **Split** a note already at the shortest or longest
  length, is left as it is while the others change, and the status line names it with bar and beat. **3** also takes unequal notes that add up to
  the group, such as a quarter and an eighth (the shuffle rhythm). **Join** joins notes of one triplet when their time is one note value, keeps the ties
  it need not cut, and keeps the text, chord name, lyrics and sound changes of the later notes (where they were when a tied piece starts there, else
  on the joined note); the status line names what had no place. A grace note takes no time in the bar, so no change of length (these buttons, the dots, halving and doubling,
  **Shorten by**, **Lengthen by** and **Split**) touches it: with other notes selected it stays as it is, and with only
  grace notes selected the status line says so.
  **•** makes it dotted, **••** double dotted, **3** makes a triplet, **⁀** ties it to the note before (the note
  takes that note's string and fret; on a chord only the note you chose, by a click or with the cursor, is tied or untied, and a chord selected as a whole
  takes all its notes; on a track without strings, such as piano, strings, choir or flute, the note before must have the same pitch, and a single note
  after a single note takes its pitch; drum hits do not tie) and **Rest** puts a rest
  there; with a selection, every selected beat becomes a rest of its own length. **Split** makes two notes of half the
  length with the same pitches, and **Join** makes the selected notes in a row (or the cursor's note and the next one)
  one note; a grace note takes no time, so it adds nothing to the joined note, and one between two joined notes goes with
  its note. Tied notes that are joined keep their bend and whammy bar as one curve over the new length, vibrato of any joined note stays, and the
  status line names a bend that could not be kept. The Note menu also halves or doubles every selected length, makes quintuplets, sextuplets and septuplets, and
  **Other tuplet…** makes any ratio from 3:2 to 13:8 and the duplet 2:3, two notes in the time of three, which takes its extra time
  from the rests behind it (type a ratio as 5:3 for five notes in the time of three; a ratio that cannot
  be written keeps OK off and says why; a series of tuplets is copy and paste, and a tuplet inside a tuplet is not offered,
  because a Guitar Pro file cannot keep it). The look of the tuplet number and bracket is not offered either, for the same
  reason. The Bar menu clears a bar. The button of the note under the cursor is lit.
- **Delete** takes out the selected single notes of a chord, turns whole beats into rests of the same length, and turns a
  rest into empty space (the later notes of the bar keep their start). **Backspace** does not delete. When a beat loses its last
  note (**Delete**, **Cut**, **Rest**, or note by note), the marks of its notes go with it (tapping, slap, pop, slash, tremolo
  picking, pick stroke, strum, wah-wah, barre line and the like); text, chord name, lyrics and loudness stay.
- **Insert** (the button, or the **Insert** key) switches between overwrite mode (a new note replaces the beat) and insert
  mode (a new note pushes the later music on; one that no longer fits its bar is tied over the bar line). Insert mode moves a triplet as a whole group, keeps ties next to their
  partners, also across a bar line, keeps grace notes with their note (a note or rest typed on a note with grace notes, or on one of them, goes in front of them all), and leaves a second voice where it is. It is refused, with a plain sentence, on a
  note inside a triplet or a tie, when a tied pair cannot fit in a bar, or when a note is longer than the bar it would be pushed into. A new rest takes the loudness of the last note before it, also in a new bar, a new voice or a cleared bar, so a note typed there is as loud as the music around it.
- Right-click a note, then **Accidental**, to write it with **Spell sharp**, **Spell flat** or **Spell natural**, or back to
  **Spell automatic**. The sound stays the same.
- A note that cannot be played is refused with a plain sentence and nothing changes; a click on the music clears the
  sentence. The status line says the beat by the time signature (in 6/8 two beats to a bar), and the Undo and Redo
  tooltips and messages use plain words, for example "Rename track".

#### Marks on notes

A **mark** is a playing sign on a note or a beat: a bend, a slide, a palm mute, an accent and the like. Select the notes (or
leave the cursor on one; the marks of a whole beat, such as **Dynamics…** and **Fermata…**, also take a rest under the cursor), then choose the mark in **Note**, **Technique**, or right-click and choose **Technique**. The same lines
are in **Find a tool** (**Ctrl+Q**) and the **Tools** menu. The submenu has groups, and a group that does not suit the track is greyed.

- A line that says on or off is a switch: it turns the mark on, and takes it off again when every selected note has it already. In the menus such a line then says so: **Palm mute** reads **Remove palm mute**.
  A line with a dialog ends in "…"; the dialog opens with the choice you made last time, and its **None** (or **No bend**, **No slide**) takes the mark off.
- Every line is **one undo step** for the whole selection. A beat that cannot take the mark is skipped and named in the message
  under the music; the other beats still get it. A mark that makes no sense on the track is refused with a plain sentence and
  nothing changes. Marks that cannot be on together replace each other (a slide and a bend on one note, a hammer-on or pull-off and a slide out of the note, or an accent and a tenuto).
- On a **drum track** only the **Accents**, **Grace notes**, **Loudness**, **Marks** and **Drums** groups work, and **Ghost note** in the **Touch** group; on any other track the **Drums** group is greyed.
- The **Technique** drop-down in the **Details** panel (under **This note**) lists every mark with a tick on the ones the note under the cursor
  has; a click on a line turns that mark on or off (a mark with a choice, like a bend or a harmonic, opens its window). Accents, staccato and the circled string number are only in the **Technique** menu; a fade from a file shows in the list and can only be taken off there. **Clear techniques** (**Edit** menu) takes every playing mark off the selected notes
  in one step; the notes, dead notes (x), texts, lyrics, loudness, slurs, fermatas and fingerings stay. A mark of the whole beat (tapping, pick stroke, strum, whammy bar, fade and the like) goes when all notes of the beat are selected. **Select by criteria** can select notes by a technique (see **Score tools**).
- The marks that most players use most have keys: **P** (**Palm mute**), **Ctrl+U** (**Let ring**), **Ctrl+H** (**Dead note**) and
  **Ctrl+Shift+F1** (**Ghost note**). **Bend** has **B** and **Chord to strum** **Ctrl+Shift+F3**; a line with a key shows it in the menu. For the others use the menu or **Find a tool**. Typing a fret on a dead note makes it a sounding note again; the arrow keys keep the x.

![The Note menu with its Technique submenu open: the groups Pitch, Slides, Right hand, Touch, Accents, Grace notes, Loudness, Marks and Fingering](images/guide-2.10.0-technique-menu.png)

The groups of the **Technique** submenu:

- **Pitch**: **Bend…** (key **B**) gives the selected notes a Guitar Pro bend. Choose the **Type** (**Bend**, **Bend and release**, **Pre-bend**,
  **Pre-bend and release**, **Release**, **Hold**, **Unison bend** or **No bend**) and the **Height**, from 1/4 tone (a slight bend) to 3 tones; a
  pre-bend is offered at 1/2, 1 and 1 1/2 tones. A **Release** or **Hold** goes on a note that is tied after a bent note and takes its height from
  where that bend ended. A **Bend**, **Bend and release** or drawn curve can also go on a held note, when it starts at the height the note before it ends with; a pre-bend cannot, because a held note is not struck again. **No bend** takes the bend off the selected notes only; when a bent note loses its bend, a **Release** or **Hold** tied after it goes too, and the status line says so. A new bend or a slide also changes the bend of the held notes tied after it: a **Release** or **Hold** starts at the new height, or the bend goes. After a **Release** the note is back at its pitch, so a **Release** or **Hold** further on in the same held note goes. A **Unison bend** needs two selected notes of one chord on neighbouring strings: the lower one bends up to
  the pitch of the other. A bend higher than the track's bend limit (see **Pitch curves** in the roll chapter) and a
  drum track or a track without strings are refused. Notes shorter than 1/16 are skipped and named; when all selected notes are too short, nothing is changed. A new bend is played once so you hear it (when **Hear notes while entering them** is on). **Shape in piano roll** opens the roll on the note with the **Point** tool, so you
  can drag the points of its bend. The top of the **Bend** window is a **bend graph**: the time across the note, the height up. Drag a point to move it (it snaps to a quarter tone), click the line to add a point, right-click a point to delete it, or pick a curve from the preset list (**Bend**, **Bend and release**, **Release**, **Pre-bend**, **Pre-bend and release**, **Pre-bend and bend**); the boxes under the graph follow it. The list shows the name of the curve on the graph, and nothing for a curve of your own; on such a curve the arrow keys open the list instead of choosing from it, and the mouse wheel over the closed list changes nothing. The graph also works with the keyboard: Tab to it, then **Left** and **Right** choose a point, **Up** and **Down** move it by a quarter tone, **Ctrl+Left** and **Ctrl+Right** move it in time, **Space** adds a point after it and **Delete** removes it. A line under the graph says which point is chosen. A Guitar Pro file keeps at most four points of a bend, so the graph allows four. A bend that arrives early and is then held (**Bend**), and a pre-bend that is held before it moves, keep that shape; a bend with another kink in its way up or down becomes a straight move. A **.gpx** song also loses the early arrival: there such a bend moves over the whole note. **Bend and vibrato** and **Pitch bend ramp** are the score tools of the same names (exact pitch-wheel curves, see **Pitch bend**); both leave drum hits alone. **Hammer-on/pull-off**,
  **Slide** (the **Slides** lines below), **Vibrato** (slight, then wide, then none, one press after another) and **Vibrato settings** work as in the roll.
  **Whammy bar…** gives the beat a **Type** (**Dive**, **Dip**, **Rise**, **Scoop**, **Slack**, **Continue** or **None**) and a **Height**, from 3 tones down to 1 tone up, over the whole beat. A move from a song that is larger than this, or that starts late or ends early, is shown as it is and kept. The same kind of graph sits at the top of its window, with the same keys, with dips below the middle line and the presets **Dive**, **Dip**, **Release (up)**, **Inverted dip**, **Return** and **Release (down)**; it also keeps at most four points, and a middle point that lies between the first and last heights is refused, because ScoreShaper plays and saves such a curve as a straight line. A song whose .gp file holds bends or whammy bar moves of that shape says so once when you open it in the **Editor**: they are played and saved without their middle points.
- **Slides**: **Shift slide** (to the next note on the string, played again), **Legato slide** (to the next note on the string, not played again),
  **Slide in from below**, **Slide in from above**, **Slide out down** (a fall), **Slide out up** (a doit) and **No slide**. A shift or legato slide and a hammer-on or pull-off need a note after it on the
  same string, in the same bar or on the first beat of the next bar; a beat without one is skipped and named, and **Insert bar** takes off a mark whose note it moves farther on. In playback and MIDI files the second note of a legato slide is played again where the slide alone cannot give it: when it
  has a bend, a whammy bar or a vibrato of its beat, another note is picked with it, the first note is muted, dead, staccato, bent, tremolo picked, trilled or has an exact length,
  or the two are more than 16 semitones apart.
- **Right hand**: **Tapping**, **Tremolo picking, last speed** (the speed the **Tremolo picking** dialog of the **Tools** menu had last: 1/8, 1/16 or 1/32; taking it off there with **No tremolo picking** does not change it),
  **Slap and pop**, **Pick stroke** (down or up), **Chord to strum** (the score tool, **Ctrl+Shift+F3**; see **Strum and trill**), **Golpe…**
  (a tap on the body of the guitar, with the **Thumb** or a **Finger**) and **Rasgueado…** (a pattern of the flamenco strum, named by the right-hand fingers: p thumb, i index, m middle, a ring, e little finger). Golpe and Rasgueado mark the whole beat of the selected notes.
- **Touch**: **Palm mute**, **Let ring**, **Dead note** (written as an x), **Ghost note** (in brackets), **Natural harmonic**, **Other harmonics**,
  **Harmonic…** and **Wah-wah…**. **Harmonic…** chooses **Natural**, **Artificial**, **Pinch**, **Tapped**, **Semi**, **Feedback** or **None**; for the kinds
  **Artificial** and **Tapped** there is a **Fret** above the note (3 to 24; 12 is the octave). **Wah-wah…** marks the beat as played with the pedal **Open** or **Closed**, or **None**.
  Palm mute and the names of harmonics are drawn on the tab only (see **Show** under [Printable practice sheets](#printable-practice-sheets-pdf)).
- **Accents**: **Accent**, **Heavy accent**, **Staccato** and **Tenuto**. They also work on a track without strings and on drum hits. Accent, heavy accent and tenuto replace each other; staccato can go with any of them. On a track with strings these signs are drawn on the standard staff only (see **Show** under [Printable practice sheets](#printable-practice-sheets-pdf)).
  A ghost note is written in brackets and plays softer; an accent plays louder. A note with an exact velocity (from a MIDI file, a recording or a velocity you set) keeps its loudness: change its velocity to make it softer.
- **Loudness**: **Dynamics…** puts a mark from **ppp** to **fff** on the beat of each selected note or rest (**None** takes it off), on **This voice** or on **All voices of the staff**;
  the mark sets the velocity of its notes until the next mark, and a note with an exact velocity keeps it (a Guitar Pro save replaces its mark with the nearest one of that velocity; **Clear exact playback** on these notes keeps your mark). **Crescendo** and **Diminuendo** draw a hairpin from the first to the last
  selected note (two or more are needed; the line again takes it off) and play it getting louder or softer, from the mark at its start to the mark at its end or on the note right after it (two dynamic steps when there is no such mark), also over one long tied note; that one stays as loud as it starts while another voice of the track sounds under the line. A part that a run or **Export selection MIDI…** cuts out of a hairpin goes on where the line stands in the song; a Guitar Pro file (also **New part**) has no room for that, so a MIDI file made later from it counts its line for itself. A note or rest that comes into the middle of a hairpin or an octave line (after a shorter note, Insert mode, a grace note, a flam, **Move to voice** or a change in the piano roll) belongs to the line. **Show dynamics** in the **View** menu shows or hides dynamics and hairpins, in print too.
- **Grace notes…**: gives each selected note up to four grace notes, in order. Choose the **Kind** (**Acciaccatura**, before the beat, or **Appoggiatura**, on
  the beat) and for each grace note its **Semitones from the note**; one grace note is written as 1/8, two as 1/16, three or four as 1/32. A drum hit gets grace hits on the same drum. **Delete** takes a grace note away with its place in the bar; a text, chord name or sound change on it moves to the note behind it. When a note is deleted, cut or replaced by a rest, its grace notes (and a drum hit's flam) go with it.
- **Marks**: **Slur** draws a slur from the first to the last selected note of each voice (two or more notes are needed; the line again takes it off). A slur over a tied note goes on to the end of the tie, and when you delete a note at the end of a slur the slur ends on the nearest note that is left. No other change leaves a slur that leads to a rest or past the last bar: such a slur is shortened or taken off. It has no key, because **S** splits a note. **Fermata…** puts a **Short**, **Medium** or **Long** fermata on the beat of each selected note or rest (**None** takes it off); it shows on every track at that moment, and playing holds the time (half a beat more for short, one beat for medium, two for long). A drum roll, tremolo picking and a trill under it keep their speed and go on for the longer time. A Guitar Pro file cannot keep a fermata at some places inside unusual tuplets (for example right after seven notes in the time of four); such a beat gets none and the status line names its bar. **8va** and **15ma** draw an octave line from the first to the last selected note of each voice, over barlines too; the notes are written an octave (or two) lower, and the sound does not change (the same line again takes it off). **Show accidental…** makes the selected notes show no sign (**No sign**; a Guitar Pro file brings it back as a natural sign, and the save warning says so) or follow the key (**As the key says**). Showing a sign always is not offered, because the page never draws a sign the key and the bar do not already give. Brackets around an accidental are not offered, because a Guitar Pro file cannot keep them. **Stem up** and **Stem down** draw the stems of the selected notes up or down (the same line again, or **Stem auto**, lets the page choose again); a Guitar Pro file keeps both. Flipping a stem and hiding stems are not offered, because a Guitar Pro file loses them. **Break beam here** ends the beam after each selected note shorter than a quarter note (when they are broken already, the line reads **Join beam here** and joins them to the next note again); **Reset beams** goes back to the beams of the time signature. A Guitar Pro file keeps both, and a song you open keeps its beams as they are. Straight beams are not offered, because the page cannot draw them.
- **Fingering**: **Fingering…** types the finger of each selected note, one character each, in time order (a chord from low to high): **1** to **4** and **T** for
  the left hand, **p**, **i**, **m**, **a** and **c** for the right hand, and **-** for none (it takes off only the hand the other characters are for: with **p i m a c** in the line the right hand, with numbers or **T** the left hand; a line of only **-**, or with characters for both hands, takes off both). The number you type is the number printed. On a track with a piano or organ sound the fingers are **1** (thumb) to **5**, and **p i m a c** are printed as **1** to **5** too; a later change of the track's sound changes how the same fingers are numbered. There must be as many characters as selected notes; a drum track has no fingering. **Barre line…**
  draws a **Full** or **Half** barre line with its **Fret** over the beat (it moves with the notes under it when you transpose, retune or move them, and is taken off, with a sentence saying so, when they no longer lie on one fret); **Circled string number** shows the string of the note in a circle. Left-hand finger numbers belong to a hand shape: when a note goes to another string or to an open string, or an open string of its chord becomes fretted, they are taken off. Finger numbers are shown on the standard staff only: with tab only they stay in the file but are not drawn.
- **Drums** (drum tracks only): **Flam**, **Drum roll**, **Hi-hat state** and **Rim shot**, as in **Drums** below.

Most marks are kept by a Guitar Pro save and read back; see **What a Guitar Pro save keeps** under **Score tools** for the few that are rounded and for the one
check that refuses a save which would lose a mark. The piano roll's menu and the roll chapter describe the marks of the roll (**Guitar and bass**, **Pitch curves**).

### Drums

A drum track draws its hits on a drum staff, one line or space for each drum of the kit. The standard kit has **18 pieces** (Kick, Snare, Closed hi-hat,
Open hi-hat, Pedal hi-hat, Crash, Ride, the toms, Cowbell, Tambourine and more). Add a drum track with **Add track…** (**Sound**: **Drums**), or start a **New song…**
with **Drums** under **Start from**. A track of a song file that lies on MIDI channel 10 without being marked as drums (some
old Guitar Pro songs) is opened as a drum track. A part of a MusicXML or alphaTex file with both a drum staff and a normal staff
is opened as two tracks, because a Guitar Pro file cannot hold both in one: the part keeps its normal notes, and its drums get
their own track right after it, named after the part with "drums" added. A drum that a file gives no note head (as MusicXML files often do) gets the
usual head of that drum.

- **Enter hits**: with the cursor on a drum track, a click on a drum button of the **Percussion** pane (**Ctrl+0**) puts that hit at the cursor, and
  a second click takes it away (each button shows, small beside its name, the General MIDI key that plays the drum, for example **Kick 36 C2**); you hear the drum first (when **Hear notes while entering them** is on). **Up** and **Down** choose the drum on the staff (the
  cursor sits on its line) and a number key puts its hit in or takes it out. Hold the pointer
  over the staff to see the drum and its MIDI number, for example "Snare, MIDI 38". A beat holds up to **6 hits** (one for each drum), and a drum hit cannot be tied.
- **Kit map…** (**Track** menu and the track's menu, on a drum track) shows the drums of the kit in a list. **OK** and **Save as my kit** wait while a number cell holds something that is no whole number, and say which number is needed. Edit a cell to change a drum's **Name**, **MIDI number**,
  **Staff line** (0 to 12) or **Head**; **Used** says how many hits of the song play it. **Add piece** adds a General MIDI drum to the end, **Delete piece** takes the picked drum out
  (a drum that has hits stays), and **Standard kit** sets the 18 drums with their usual numbers, lines and heads. Two drums cannot be given the same MIDI number;
  only playing styles of one drum (open and half-open hi-hat, snare and rim shot, and the styles a drum list already holds with one number) share it. **Save as my kit** keeps the list under a name and
  **Load kit** puts a saved kit in the list: the hits of the song follow their drums by name (of several drums with one name, the plain one takes it, such as the open hi-hat rather than the half-open one), and a drum the saved kit does not have stays as it is. A drum keeps the name you see when you give it another MIDI number. **Delete kit** asks first.
  **OK** is one undo step; **Cancel** leaves the song as it was, and the staff shows the change while the window is open.

![The Kit map window of a drum track: a list of the drums with Name, MIDI number, Staff line, Head and Used, the Add piece, Delete piece and Standard kit buttons, the boxes to save and load a kit, and OK and Cancel](images/guide-2.10.0-kit-map.png)
- **Hi-hat state** (**Technique**, **Drums**) changes the selected hi-hat hits to the next state: closed, half open, open. **Rim shot** turns the
  selected snare hits into rim shots, or back. **Flam** adds or removes a flam, **Drum roll** a roll. **Ghost note** and **Grace notes…** work on drum hits too, and so do the **Accents**.
  Each is one undo step. They are described under **Drums** in the roll chapter as well.
- **Two snares and two kicks**: General MIDI has the snare on 38 and on 40, and the kick on 36 and on 35. The buttons **Snare** and **Kick** use the one the track plays (38 and 36 when it plays both or none), and a track that plays both shows the second one as a button of its own. **Rim shot** works on either snare.
- **Paste** keeps the rhythm between drum and other tracks. Melodic music pasted into a drum track asks **Piece**: the rhythm becomes hits of the drum you choose (a chord
  is one hit, rests stay rests, and a held note is one hit). Drum music pasted into a track with strings or keys becomes rests of the same lengths; drums copied together with other tracks are not pasted there at all. Drum music pasted into another drum track keeps its
  drums: each is found in the new kit by its number, then by its name, and the paste is refused, naming the drums the kit lacks. For a drum that the **Add** list does not have (a MIDI number below 35 or above 81), open the **Kit map**, give a drum that you do not use the missing number, and paste again.
- A Guitar Pro save keeps the kit, the heads, flams, rim shots and hi-hat states; a roll in the buzz style comes back as a normal roll (see **What a Guitar Pro save keeps** under **Score tools**).

### MIDI keyboard in the score

A MIDI keyboard enters notes into the score and records what you play, the way it does in the piano roll. Connect the keyboard and switch it on first (**Settings**, **MIDI input**; see **MIDI keyboard** in the piano roll chapter).
The notes you play sound through the instrument of the active track (the drum kit on a drum track), also while the song plays. While the piano roll is on screen it takes the keyboard itself, and the
score takes it again when the roll is hidden.

**Step entry.** Choose **Note**, **MIDI keyboard** (a check mark shows it is on; it is remembered, and has no key). With it on, the keys you play while the song plays are written at the play line; switch it off to only play along. It is the same switch as **Keyboard entry** in the piano roll. Keys enter notes only while the **Editor** is shown and no window is open over it; behind **Settings** or a tool's window they only sound. Then:

- Keys you hold together become one chord in the beat under the cursor. The beat is entered when every key is up, however far apart the keys went down; on a track that is not drums there is no time limit. On a drum track the hits that fall within 40 milliseconds make one beat, and it is entered when that time is over, also while a pad is still held. The note or chord
  gets the length of the length buttons, as a typed note does, and the cursor moves on. Typing over a note keeps that note's length, as typing does. At the end of the song the next chord adds a bar in every track.
- **R**, the **Rest** button and **Rest** in the **Note** menu enter a rest, as in the score. If keys are still held, the chord played so far is entered first.
- Each note keeps the loudness you played it with (kept exactly in a **MIDI** save, and in a Guitar Pro save as the dynamic nearest to the loudest key of the beat), and the sustain pedal does nothing here.
- On a guitar or bass track ScoreShaper chooses the strings together, so the notes sound exactly the keys you played and the hand stays near where it was. If one key cannot be played on a free string of the track,
  the whole chord is refused with a plain sentence that names the key, and the song stays as it was.
- A piano or strings part that a Guitar Pro file keeps on guitar strings refuses, here and in the piano roll, a note its strings cannot play: add a track with the same sound and paste its bars there, or for a keyboard use **Double staff**.
- On a drum track the keys are General MIDI drum numbers: key 36 is the kick, 38 the snare, 42 the closed hi-hat. The **Percussion** pane (**Ctrl+0**) shows the key of each drum next to its button, for example **Kick 36 C2**. A pad adds its drum to the beat; the other drums stay. To put another drum in its place, delete the hit first.
  A key that is not a drum of the track refuses the chord and says which key it is. Keys 22 and 26, which many electronic kits send for a hit on the edge of the hi-hat, play the closed and the open hi-hat when the track has no drum of that number.
- Each chord is one undo step.
- If the keyboard is unplugged while keys are held, every held note is let go and the message line says the keyboard stopped.

**Record.** Choose **Play**, **Record** (no key). Recording needs **Loop** off. The song plays on from the cursor with the count-in and the metronome when they are on, and the line shows a check mark. Play on the keyboard after the count-in and press **Stop**, or
choose **Record** again. The recording goes on past the last bar until you stop it, and the take adds the bars it needs. When **Record** is the first sound since ScoreShaper started, the message line says "Loading sounds…" and the song and the take start when the sounds are there. The notes appear after you stop; the score is not redrawn while the song plays. The take is rounded to the step of the length buttons, counted from the start of each bar (a 1/8 note rounds to eighths; when you hit the same key twice within one step, these hits are written finer, down to 1/64), replaces the notes of the active track
in the time you recorded (other tracks are not touched), and is one undo step. **Tidy takes** and **Timing offset** (**Settings**, **MIDI input**, **Recording**) work as in the piano roll, and the exact timing and loudness are kept for playback
and for a **MIDI** save. While a take runs, step entry is paused. Opening a tool window that shows its change in the music (for example **Transpose**), or the **Kit map** window, ends the take first, as its own undo step. A take that cannot be written (a note no string can play) is not written at all, as in the roll, but it is kept until the next take starts, and you can write it again, for example to another track: choose **Note**, **Write last take**. With the piano roll on screen, **Record** is the roll's own **Record**, which rounds to the roll's grid.
While you hold keys, the message line names the chord they make. A drum track shows no chord name.

### Select, copy and delete

- Click a note to select it. Click it again to select the whole chord (**Delete** then takes all its notes). **Ctrl** and a click add a
  beat to the selection or take it out. **Shift** and a click select from the cursor to the end of the clicked beat, in all voices and all tracks between them, like **Shift+Left** and **Shift+Right**; with a selection,
  also one made by a drag or a box, they make it longer or shorter. Drag
  to select a range, or hold **Ctrl** (or **Alt**) and drag a box to select the notes inside it; **Ctrl** and a drag draws the same box in the piano roll. The box stays on the music when the score scrolls under it, and what it has taken stays selected; **Esc** while you still drag on the score or on the song overview brings back the selection from before. **Ctrl+A** selects the whole song and **Esc** clears the selection.
  A drag, **Shift** and a click and **Invert selection** take only the tracks that are shown, never a hidden track between them.
- **Copy** takes whole selected bars as they are, empty ones too, and **Paste** empties the bars they go to; a bar that repeats the bar before is copied with its notes. **Paste**
  with the cursor after the last bar adds the bars it needs. A track that comes in later than the others may be pasted over a rest, never into a note that is still sounding.
  When part of a tuplet is pasted, rests of the tuplet fill the group up, or the paste is refused.
- The selection stays on its notes and beats when a change moves them: to another string or place (**Transpose**, **Refret**, a new tuning, **Half/double
  time**), or when a track or a bar is moved, added or deleted. A beat cut at a bar line stays selected with its tied part, and what is deleted leaves the
  selection. The cursor stays with its track when the track moves in the list. **Undo** gives back the selection from before the change, unless you have
  selected something else since; an undo that adds or removes bars keeps what is selected now on its notes (an undo of
  a change made in the piano roll still gives the selection back). After an edit, the cursor stays at the same moment of
  its bar.
- The **Select** switch in the toolbar (**New**, **Add**, **Subtract**; **F7** goes to the next one) says whether a click, a drag or a select
  tool replaces the selection, joins it or takes from it. See **Score tools** below.
- **Ctrl+C** copies, **Ctrl+X** cuts and **Ctrl+V** pastes at the cursor, or at the start of the marked passage the cursor stands in. The copy buffer is ScoreShaper's own: it is not the
  Windows clipboard, so it does not exchange music with other programs, and it keeps its music while you open another song, also after you close this one. A single note cut or copied out of a chord leaves the chord name, text and lyric syllable with the chord.
  A pasted note keeps its sound; on a track with other strings it goes on a string that plays the same note, and when that
  is not possible the paste is refused; notes joined by a hammer-on, pull-off or slide stay together on one string, and the message names the bar where no string holds both. On a track without strings (a piano, strings or a flute) it keeps its pitch, but not its harmonic, slide or hammer-on, and the message names what was left out. A harmonic that has no place on the other strings becomes a plain note at the same pitch, and the message after the paste names its bar. Music copied from one voice goes into the voice you have chosen; music copied from several voices keeps its voices. Copied bars with more than one voice can go into bars that have fewer, also past the end of the song: the paste adds the missing voices, and one Undo takes all of it back.
  Notes keep their time: where you left out notes or rests between them, the paste writes rests. A passage keeps its rhythm at any beat: from the start of a bar to the start of a bar it goes bar by bar; everywhere else it goes by time from the cursor, and a note over a bar line is written as tied notes. Section names, tempo marks and time signatures do not go along by time, and a triplet or other tuplet that would lie over a bar line is refused. A held (tied) note stays
  held when you copy both of its parts; a copy that starts on the second part writes a new note. A tie that reaches into or out of the music you paste over is taken off, so a held note after it becomes a new note. The sound changes of a
  track are not copied, and the ones under the pasted music stay where they are. A bar copied whole brings its time signature to a bar the paste adds, and its tempo mark to a bar that has none; the key is not taken over, and the tempo only when its mark stands in the copied bars. Bars that are there already keep their time signature: the message says it when the copied bars are shorter, and a paste of longer bars is refused. A swing sign goes along in the same way to bars the paste adds (the message says it when bars that are there have another one), but repeat signs and endings are not pasted, so a repeated part plays once.
- Tools that work from the first to the last selected bar (**Delete bar**, **Join bars**, **Add voice**, **Remove voice**, **Copy voice to**, **Arrange into bars** and the pattern generators) refuse when a bar between them is not selected, and name it.
- **Delete** turns the selected beats into rests and takes selected notes out of their chord.
- **Ctrl+Z** undoes and **Ctrl+Y** or **Ctrl+Shift+Z** repeats the last change. The two arrows in the toolbar do the same, and their tooltip says
  what the step is. The cursor goes to the place of the change; the music scrolls to it only when it is out of view.

### Tracks, bars and repeats

The **Details** panel has three groups. Change a value and press Enter, or choose from the list (a list applies when it
closes, so going down it with the arrow keys and pressing Enter is one change and one Undo; Esc leaves it as it was). A
value you typed but did not confirm is taken by **Save**. **Sound** lists all 128 General MIDI sounds, the common
ones first; a very long track name ends in "...". On a track without notes a new sound also brings its staff:
a guitar or bass gets its usual strings and the tab (a guitar that stays a guitar keeps its tuning), bass reads the bass
clef, any other instrument a standard staff without strings. A low tuned guitar of a Guitar Pro 3 to 5 song, which the file puts in the bass clef, opens in the treble clef when its notes need fewer extra lines there. On a track with notes ScoreShaper asks first, and only the
sound changes.

- **This note**: **String**, **Fret**, **Pitch**, **Octave**, **Length** and **Velocity**. **Pitch** shows the note name as the key
  spells it (Bb in F major, A# in E major); **Octave** counts from middle C, which is C4 (the low E string is E2). A held (tied) note
  whose parts are all selected stays held under a new pitch or octave; where only a part is selected, its tie is taken off.
  Choosing a name keeps the octave, choosing an octave keeps the name; every selected note changes and moves to a string
  where it can be played. A box is empty when the selected notes differ. A new **Fret** on a natural harmonic (typed, clicked or chosen here) moves the harmonic to that fret, or makes a plain note where the
  string has no harmonic. On a drum track **Pitch** shows the drum, and choosing another drum changes the hit.
- **Track**: **Name**, **Sound**, **Tuning** and **Capo**. **Change** next to **Tuning** opens the tuning window: pick a
  named tuning or set each string (**Hear** next to a string plays that one note, with the capo, in the track's own sound), choose 3 to 10 strings and whether a string is added or removed (**Add/remove at low end** or **Add/remove at high end**), then choose **Keep the sound** (frets and strings move, every note sounds the same; a natural harmonic moves to another string that still has it, else it becomes an artificial one, and the message counts these) or **Keep the frets**
  (every note stays on its string and fret and sounds different; when every string moves by the same interval and the chord names fit the notes that sound, the names move along), and press **Apply**. On a track with two tab staves the window and the capo change only the staff of the cursor, and the window says **upper staff** or **lower staff**. Type a name and press **Save as my tuning** to keep the strings
  among the named tunings. A capo goes on fret 1 to 12, or **None**. For a track with notes ScoreShaper
  first asks **Keep the sound** or **Keep the frets**. When the sound of every note cannot be kept, it asks whether to keep the frets instead, but only when keeping the frets can work; otherwise it says which notes stand in the way and what to do. The **Tuning** score tool does the same.
  Strings added or taken off at the low end do not move the notes to other strings: each note stays on its own string. A note that has to move takes the
  other notes of its chord along when that keeps the chord within reach of the hand, and a trill's second note moves with its note; a change that would leave
  that second note no fret is refused.
- **Bar**: **Time signature** (for example 3/4 or 6/8), **Key** (the root note) and **Major or minor**, **Repeat** (**None**, **Starts here**, **Ends here** or
  **Starts and ends here**), **Plays** (how often the repeat that ends on the bar plays, 2 to 99; a larger count in a file becomes 99 when the song is opened, with a warning) and **Tempo**. **Starts here** repeats that bar alone until you choose **Ends here** on a later bar. The **Time signature** box lists the last five signatures set in it, newest first, and any other one can be typed. On the bar that holds the last repeat end of the song, **Starts here** keeps that end for you to move in the same way; when that end closes a repeat of several bars, take the repeat off first. **None** takes off the whole repeat of the bar, both signs in one step; a repeat with several ends loses only the end you are on, and a repeat with endings asks you to take these off first. A new time signature also works on a bar that has notes: the music of that bar and of the bars after it with the same signature is laid out again in the new bars. Notes keep their order, a note across a new bar line is cut and tied, and bars are added after them when the music is longer now (the same as **Arrange into bars**, see **Score tools**). Every track and voice with music starts each new bar together with the others, also when it is silent in some of these bars: a bar that is too short gets rests at its end first, and repeat-the-bar signs are written out. A bar with more notes than it can hold refuses the change, and the status line names it. A tuplet, and a grace note with its note, move as one piece; when a new bar line would fall inside one, or a tuplet is not complete, the time signature stays as it was and the status line names the track and the bar. A note held over the first or last bar line of these bars stays held where the music still allows it; else it is struck again and the status line says how many, and in which tracks. When the music gets shorter, the bars that became empty through the change are taken out again; a bar with something of its own (a marker, a repeat, a jump, a tempo, a fermata, a double line, a text, a sound change and the like) stays, with the bars before it, and the status line names it. A pickup bar is never filled up, and a time signature whose bar is not longer than the pickup is refused. Choosing again right away at the same bar (a time signature, key or clef, or a loudness for the same selected notes and voices) starts from the song as it was before your first try, so setting a value back leaves the later changes where they were. A click on a tempo, time,
  key, capo, tuning or repeat mark in the music opens its box. A tempo mark inside a bar opens **Tempo changes…** on that mark.

Right-click for the menu. One menu opens on a note, a rest or an empty spot in a beat, and it uses the same words and
shows the same keys as the menu bar, in this order: **Cut**, **Copy**, **Paste**, **Delete**, **Move to track…**, **Select all**,
**Shorter note**, **Longer note**, **Rest**, **Tie**, **Dot**, **Triplet** (**Remove triplet** on a triplet; on a tuplet of another
kind it makes the triplet instead, in a full bar too), the submenu **Lengths** (**Split note**, **Join notes**, **Halve lengths**,
**Double lengths**, **Double dot**, **Quintuplet**, **Sextuplet**, **Septuplet**), **Insert mode**, the submenu **Accidental**
(**Spell sharp**, **Spell flat**, **Spell natural** or **Spell automatic**), **Text…**, **Chord name…**, **Chord box…**, **Lyrics…**, the
submenus **Technique** and **Tools** (the same groups as in the menu bar), **Loop these bars**, **Clear the loop** and the
submenus **Bar** and **Track**. A right-click inside the selection keeps
the selection. Selecting a whole bar (or a range, a track or the whole song) leaves out voices that have nothing at all in a bar, so tools such as the
lengths, **Clear bar** and **Chord builder** work on the voices that have music. The **Bar** submenu has **Select bar**, **Insert bar before**, **Insert bar after…**, **Delete bar**, **Clear bar**, **Ending…** (a window with the ticks
**1.** to **8.** for the selected bars, see below), **Time signature…**, **Key signature…**,
**Tempo…** and **Repeat…**. The **Track** submenu has **Rename track…**, **Sound…** (**Kit map…** on a drum track), **Tuning…**, **Capo**, **Show** (**Staff only**,
**Tab only** or **Staff and tab**), **Colour** (eight colours and **No colour**), **Previous track**, **Next track**, **Move up**, **Move down**, **Delete track…**, which
asks once first, **Duplicate track**, **Reset mixer**, and **Mute track** and **Solo track** (**Unmute** and **Unsolo** when on); a song always keeps at least one track. Right-click empty space on a staff, or press the menu key at the
end of the song, for the track menu alone. The menu key (or **Shift+F10**) opens the same menu for the selected item. The song's
file is renamed with **Rename file…** (**F2**) in the **File** menu.

#### Double staff for keyboard tracks

A piano, organ or synth-keys track can have **two staves**, as piano music is written: the notes from a **split pitch** up in an upper staff with a treble clef, the notes below it in a lower staff with a bass clef, joined by a brace. Such a track from a Guitar Pro file loses its tab: strings and frets go, the pitches stay, and **Undo** brings them back. Harmonics (the note stays at the height it sounded), hammer-ons, pull-offs, slides to a next note and circled string numbers only work along a string: they come off, and the status line names them.

1. Put the cursor in the keyboard track and open **Tools** > **Drums and tracks** > **Double staff…** (or find it with **Find a tool…**).
2. Choose **Two staves** and the pitch to **Split at**. The default is **C4**, middle C; the notes from that pitch up stay in the upper staff.
3. Press **OK**. Both staves keep the same beats, with a rest where the other staff has the notes, and every note keeps its time and pitch. Chord names, texts and lyrics stay with the upper staff. One undo step.
4. To go back, choose **One staff**: the notes of the lower staff move into the upper one. This works while both staves still have the same beats; if you changed one of them apart, ScoreShaper names the first bar that differs and changes nothing (a high and a low grace note that followed each other before the split come back as one grace chord, because the two staves do not say which came first). Texts, chord names, lyrics, pedal marks and playing marks of the lower staff move up too; where the upper staff has its own, it keeps them and the status line names the bars. Choosing **Two staves** again on a track that already has two re-splits it at the new pitch.

**Writing in the left hand.** Click the lower staff, or press **Ctrl+Down** from the upper staff (**Ctrl+Up** goes back). Typing, the panel at the side, **Paste**, recording and entry from a MIDI keyboard, playing from the cursor, the piano roll and **Copy voice to…** with nothing selected then work on that staff, and a screen reader says **lower staff** or **upper staff** when you change. Music copied from one staff is pasted into the staff of the cursor; music copied from both staves fills both again. Choosing another track starts at its upper staff. Lyrics stay with the upper staff.

Only keyboard tracks can have two staves, and never more than two. A Guitar Pro file keeps both staves and their notes, but not the split pitch; the sheets print both staves joined by a brace.

#### Parts

A **part** is a named choice of whole tracks of a song, such as "Guitar and bass" or "Piano only". Every song has the part **All tracks**: it is every track, it is always there, and it cannot be renamed or deleted.

1. Open **File** > **Parts…**.
2. Type a name and press **New**. The new part starts with every track; **untick** the tracks it does not need (a part keeps at least one track).
3. **Rename** gives the picked part the name in the box, **Duplicate** copies it (type a new name first, or the copy is named after it with "copy"), and **Delete** removes it after asking; the tracks stay in the song.
4. Close the window, then choose the part in **View** > **Part**. The Editor shows only its tracks; choose **All tracks** to see every track again. One part is open at a time.

If the last track of a part is deleted from the song, the part is deleted too, and the status line says so. A Guitar Pro file has no place for parts, so ScoreShaper keeps them **on this PC for the song's file**, not inside or beside it, when you save it (and at once when you close the **Parts…** window on a song that is already saved), and reads them again when you open the same file. Parts, track colours, pitch ranges and the recording follow a song that you move in Windows under the same name; for a new name, use **Rename file…** in the files panel. Printing a part draws only its tracks, with the part's name on the first page under the song's title; **Print…** and **Export…** in the File menu let you choose the parts, and open with only the part on the screen ticked.

#### Song structure and information

- **Song information…** (**File** menu) opens one window for the words about the song: **Title**, **Subtitle**, **Artist**, **Album**, **Words**, **Music**,
  **Copyright**, **Transcriber**, and the boxes **Notice** and **Instructions**, which may have several lines. A Guitar Pro file keeps all of them. The page in the Editor shows
  title, subtitle, artist, album, words and music at the top. A print, a PDF and a PNG from the Editor show only the title and under it the name of the part; a sheet
  made by **Process** also shows the bars and the key. Subtitle, artist, album, words, music, copyright, notice, instructions and transcriber are not printed. **OK** is one undo step. A field has a longest length, and a longer text is refused with a sentence. There is no **Arranger** box (the arranger a MusicXML file names is put into **Notice** as "Arranged by …"): ScoreShaper cannot keep one
  in a Guitar Pro file. In **All settings** > **Songs and files**, **Transcriber** and **Copyright** are written into every new song you start in the Editor (songs you
  open keep their own). After you set a tuning in the **Tuning** window or with **Retune**, its name is printed above the tab. A song you have not retuned keeps the name from its file, or the usual name of its strings, such as Guitar Dropped D Tuning; some tunings show only their strings. The strings are always written with flats (Db for C#).
- **Section…** (**Bar** menu) opens the window of the **section marker** of a bar: the **Bar** (another number moves the marker there; when that bar already has a marker, nothing is changed and the message says so), the **Letter** (the rehearsal mark, up
  to 4 characters), the **Name** (such as Verse; **By sections** and the preset **Practice parts by section, repeats left out** read the names) and the signs **Segno**, **Coda**, **Fine** and **Double Coda** (one of each
  kind on a bar). **Delete marker** takes the marker off. A bar has one marker. Using a letter twice only gives a warning on a save. The marker of the bar under the cursor
  is shown in the **Details** panel, under **Bar**. A marker with a letter and a name is called by both (**A Verse**) on the sheet and in the parts.
- The **overview strip** shows each marker's letter and name in a band under its marks. A double-click on the strip opens **Section…** for that bar.
  **Previous section** and **Next section** (**View** menu, **Ctrl+Alt+Left** and **Ctrl+Alt+Right**) move the cursor from marker to marker, and **Go to** (**Ctrl+G**)
  takes a bar number, a marker's letter or its name; when several markers fit, it goes to the next one after the cursor, so the same text again goes on to the next **Chorus**.
- **Duplicate section** (**Bar** menu) copies the section of the cursor's bar (from its marker to the bar before the next marker, or to the end of the song) in every
  track right after it, with its time signatures, keys, tempos, fermatas, pedal marks and repeat signs (a repeat that goes past the section is not copied, and the status line says so; the copy of a pickup bar gets the time signature of its length). The copy starts with the tempo, instrument, volume and pan that the section starts with. The copy gets the next free letter and the name with " 2" added, or the next free number, and no signs or jumps
  of its own. A note held into the section is struck again at the start of the copy, and the status line says so; a note held out of the section is held from the copy. **Renumber markers** gives the letters A, B, C and on (then AA, AB) in the order of the bars; names and signs stay. Both are one undo step.
- A note held over the edge of bars you delete, or over the place where **Insert bar** puts new ones, is no reason to refuse: its tie is cut, the later part is struck
  again and the status line says how many held notes were cut, and in which tracks. No repeat is left in half: when you delete the bar a repeat starts on, the next bar
  gets the start sign, and deleting only the end of a repeat, or a start where the next bar cannot take the sign, is refused. An ending left without its repeat goes (also in a **Selection to new song**). **Selection to new song** also leaves out a jump (D.C., D.S.) whose way back or target is not in the selected bars, and says so.
- A bar with the percent sign keeps what it plays: when **Insert bar**, **Delete bars**, **Join bars**, **Split bar** or **Duplicate section** would make it repeat another bar, its notes are written out in it.
- Typing, pasting or a piano roll edit into a bar with the percent sign first writes its notes out in it (and in the bars behind it that repeat it), so what you write is heard.
- A marker stays with its music: when bars are added, deleted or laid out again (a new time signature, **Arrange into bars**), each marker goes to the bar that
  holds the start of its old bar, and a deleted bar takes its marker with it. When a new time signature or **Arrange into bars** lays the music out again, tempo changes go with their notes, and repeats, endings, jumps, key changes and double lines move to the new bar lines; one that would fall inside a bar stays on its bar number, and the status line names it.
- **Jump…** (**Bar** menu) gives a bar a **jump** (**Instruction**: **D.C.**, **D.S.**, **D.S.S.**, each also **al Coda**, **al Double Coda** or **al Fine**, **To Coda** or **To Double Coda**) and
  sets the **Target** sign of the bar (**Segno**, **Segno Segno**, **Coda**, **Double Coda** or **Fine**). **Keep as it is** leaves a choice alone and **None** takes it off. A bar has
  one jump, and the jump is always taken once, even without a repeat. A jump needs its places: a **D.S.** needs its **Segno** in an earlier bar, a **To Coda** its **Coda** in a later
  bar, an **al** jump its **Fine** or **Coda** somewhere, and a **D.C.** in bar 1 would never end. A jump that cannot be played is named in plain words, and a **save refuses it until it is fixed**. A song that
  already had such a jump when you opened it only warns on a save, and a batch run never refuses a song for its jumps. Playback and a **.mid** save play the
  jumps out in order: a repeat on the bar of the jump is played first; after a **D.C.** or **D.S.** a repeat before the jump is played once, with its last ending, and behind the bar of the jump repeats count again. Where each ending of a repeat has its own repeat sign, the endings play in turn. A bar that is played again starts with its own tempo, sound, volume and pan. A **.gp** save keeps the jumps as marks. An **al Coda** jump also needs a **To Coda** (**al Double Coda**: a **To Double Coda**) on the bar where the music leaves for the Coda; when it is missing, the **Jump** window says so, but a save is not refused. The **Coda** that an **al Coda** jump reaches through its **To Coda** must stand after the bar with the jump, else
  the song would never end: playback and every MIDI file (also in a batch run) are then refused with a sentence that names the bar.

#### Voices

A staff can hold up to **four voices**: voice 1 has its stems up when the bar has more than one voice, voices 2 to 4 have them down (**Stem up** turns the selected notes over), and all of them play together. Each bar has the voices it needs. Every voice action is in the **Voice** menu (Alt+O); some are also in the **Tools** menu, and **Split into tracks** is in the **Edit** menu.

- **Add voice** (**Voice** menu) puts a new voice of whole-bar rests into the selected bars of the track; **Remove voice…** asks which voice (2, 3 or 4) and takes it out of the selected bars (one undo brings it back; voice 1 stays). A fifth voice is refused with a sentence. **Delete empty rests** (**Voice** menu) takes the whole-bar rests of voices 2 to 4 out of the selected bars of every selected track. A voice whose rests hold a text, a chord name, lyrics or a sound change, or a voice with a dead slap, stays, and the status line names it. The voices behind a removed one move up one number; where that would cut a note that is held over a bar line, the empty place stays (it is not drawn or played) and the voice keeps its number.
- In **Tools** these voice tools (**Add voice**, **Remove voice**, **Move to voice**, **Delete empty rests** and **Copy voice to**) are in their own **Voices** group, so **Bars and repeats** stays short.
- **Voice 1** to **Voice 4** at the top of the **Voice** menu choose the voice you type in (the one that is on has a tick), with the keys **Ctrl+Alt+1** to **Ctrl+Alt+4**. The toolbar's voice buttons **1** to **4** show the voice and set it, and so does a click on the voice in the status line under the music; the cursor takes the voice's colour. A voice the bar does not have yet is made with rests, then the note goes in (until then the length keys set only the length of your next entry, and the other commands say that the bar has no such voice yet) at the time of the cursor (inside a triplet of voice 1, at the start of the triplet). The piano roll follows the choice.
- **Move to voice** (**Voice** menu, then **Voice 1** to **Voice 4**) moves the selected notes to that voice and leaves a rest of the same length; of a chord only the selected notes move, and the others stay; a tied note moves with its whole tie, and a note's grace notes move with it. It is refused, with a sentence, when the voice already has notes at that time, or when the selected notes sound at the same time in two voices. A hammer-on, pull-off or slide whose two notes are parted (by this, **Soloize** or **Split chord by pitch**) is taken off, and a sentence says how many.
- **Copy voice to…** (**Voice** menu) copies one voice over another, or swaps the two, in the selected bars (the whole song when nothing is selected); the notes the target held are replaced, in one undo step. Texts, chord names, lyrics and tempo marks stay with the voice they were copied from. The window opens with 0 in both bar boxes (the selected bars) and says which voice changes in which bars.
- **Split into voices** (**Voice** menu) puts the notes of the selection that overlap but do not start together into a new voice. Opening a MIDI file already puts overlapping notes into up to four voices; opening a MusicXML file keeps the voices of the file. **Merge voices into chords** (**Voice** menu) does the opposite: notes at the same time become chords, the text, chord name, lyrics and playing techniques of the joined beat go along, a joined note takes the loudness of voice 1 when that has notes there (the message says so), and a note that cannot be joined (also because voice 1 has another text or mark there) is named in a warning.
- **Merge tracks as voices…** (**Voice** menu) asks which track to **Keep** and which to **Add as voices**: the kept track takes the ticked ones, in the order of the song, as voices of its staff, and they leave the song as tracks. In playback and MIDI files a slide or bend then also moves the notes of the other voices that sound at the same moment. A kept track without a note, text, chord name or lyrics takes no voice of its own, so the first added track becomes voice 1. Every note sounds as before (a percent sign that not every merged track has is written out as its notes), the merged track keeps the first track's sound, volume and pan, and chord names go along (a chord box only when the strings are the same), and tied, slid and hammered notes stay on one string; when that cannot be done, the message names the bar and nothing is merged. A staff has one sustain pedal: when the first track has none, it takes that of the first joined track that has one, and the message names each track whose pedal was left out. The message also says when two voices now share a string (**Song check** lists these places) or play the same note. On a track without strings (piano, strings) harmonics become plain notes at the height they sounded, and hammer-ons, pull-offs, slides to a next note and circled string numbers are taken off; the message says how many. **Split into tracks…** (**Edit** menu) gives voices 2 to 4 a new track each (**Voices**) or the notes from a pitch up a new track (**Chord by pitch**). On a piano track with two staves both work on the two staves, and each new track has two staves too.
- In the **View** menu **Colour voices** draws voices 2 to 4 in their own colours in the score and the piano roll, **Edit one voice** fades the other voices and keeps clicks and selections on the active one, and **Hide empty rests** hides the whole-bar rests of voices 2 to 4 on the screen (the rests stay in the song). The sheets keep their own **Hide extra voice** setting. A Guitar Pro file with more than four voices opens as it is read.

#### Clefs, pickup bar, barlines and bar numbers

- **Track clef…** (**Bar** menu) sets the clef the track starts with (treble, with an octave shift as guitar music writes it, bass, alto or tenor); **Change clef at this bar…** starts another clef at the cursor's bar (**Same as before** takes the change away). The notes keep their sound; only the staff is drawn differently. On a piano track with two staves only one staff changes: that of the selected beat, else the cursor's. A drum track has no clef to change.
- **Pickup bar…** (**Bar** menu) makes the first bar shorter than the time signature, in sixteenths (4 is one beat of 4/4; 0 makes it a full bar again). Rests in front of a lead-in are taken off first; notes of the first bar that come after the end of the pickup or reach over it are cut off after a question, and Undo brings them back. A tie to a cut note goes with it; a note held into bar 2 from the cut part refuses the change. A cut inside a triplet or another tuplet is refused, and the message names the next length that works. A pickup bar is the end of a bar, so **0**, and a longer pickup, put the new rests in front of the notes, which keep their place before bar 2. For the same reason **Apply swing**, **Groove and swing** and **Quantize** count its beats from its end. A Guitar Pro save puts no swing sign on a pickup bar whose first note would be the second of a swung pair. A pickup counts as the end of its bar, also for the beat and grid lines of the piano roll and for the beat numbers. A new song always starts with a full first bar; make it a pickup bar here. Only this window changes the length of a pickup: a longer note goes on into bar 2 as in any other bar, and a paste that is too long is refused.
- **Barline…** (**Bar** menu) makes the line at the end of the cursor's bar **Normal** or **Double**.
- **Bar numbers…** (**View** menu) shows the numbers **Every bar**, on the **First bar of each line**, or never, on the sheet and in print, also when only some bars are printed; a pickup bar counts as bar 1.
- **Ending…** (**Bar** menu, **Ctrl+E**) ticks the times through the repeat that play the selected bars, and no tick takes the ending off. The window shows the ticks the bars have; on a bar right after a repeat end the next free number is ticked already. An ending that starts there belongs to that repeat. When a ticked number is higher than the repeat plays, its repeat ends are raised to it. For three endings, give the first and the second ending a repeat end each.
- **Repeat…** may nest repeats inside each other, but a repeat start inside an ending crosses the repeats and is refused with a sentence. A time or key signature that cannot be written is refused with a sentence too.

#### Tempo

- **Tempo…** (**Bar** menu, the right-click menu and **Ctrl+M**) opens a small window for the cursor's bar: type the tempo, 20 to 400 beats per minute (quarter notes), or tick **Same as the bar before** to take the bar's tempo off so it plays the tempo of the bar before. Any bar can have a tempo, the first bar too; the first bar always has one, so it can be changed but not taken off. The tempo is drawn above the bar as the tempo mark, kept by a Guitar Pro and a MIDI save, and the same tempo command is used by the side panel's **Tempo** box, the piano roll's tap tempo and the lists below. Many songs write the same tempo again in every bar: when two or more later bars only repeat the old tempo, **Tempo…** takes those marks off, so the bars follow the new one. It stops at another tempo, a word at a tempo mark, a repeat start, an ending, and a Segno or Coda, and the window says before **OK** which bars follow, or in which bar the old tempo is set again. The **Tempo** box and the tap tempo change their one bar only and say where the old tempo comes back. One undo step. A tempo in the middle of a bar (from a Guitar Pro song or a MIDI file) is left alone here: change it or take it off under **Tools** > **Tempo changes…**. The speed list scales every tempo of the song, and a repeated bar plays its tempo as written on every pass.
- **Tempo ramp…** (**Tools** menu, **Song** group; no key) slows down or speeds up gradually: type the **Start tempo** and the **End tempo** (20 to 400), the number of **Bars** (2 to 64, counted from the cursor's bar) and the **Direction**, **Slow down (rit.)** or **Speed up (accel.)**. The window opens with the tempo of the cursor's bar. Each bar gets one tempo in equal steps, the last bar gets the end tempo exactly, and the music goes on at the end tempo after it (no "a tempo" text is written). Later bars that only repeat the tempo of before the ramp lose those marks in the same way as with **Tempo…**, and the window says so. Tempo changes inside these bars are taken out, and the status line says how many. The words **rit.** or **accel.** are written above the first bar, on the first beat of the active track; a text of your own on that beat stays, and a Guitar Pro file keeps no text on a beat that has no note. The piano roll's tempo line shows the same bar tempos. One undo step.
- **Tempo changes…** (**Tools** menu, **Song** group; no key) lists the first bar and every tempo mark, as bar, beat and tempo, with a scroll bar; the line above the list counts the marks. The list starts on the tempo at the cursor. Pick a row, type a tempo and press **Change**, or press **Remove** to take the tempo off (the first bar cannot be taken off). A tempo inside a bar (a Guitar Pro song or a MIDI file can have one) is listed with its beat, and **Change** and **Remove** work on it in the same way; a new one cannot be put there. Each change is one undo step. The list shows at most 400 rows and says "showing the first 400" when the song has more.

![The Tempo changes window: "The song has 6 tempo changes." over a list of bars and their tempos, a box to type a tempo with Change, then Remove and Close](images/guide-2.10.0-tempo-changes.png)

#### Rhythm and notation

- **Make slashes** and **Back to notes** (**Bar** menu) draw the selected beats as slashes and back as notes; the notes stay in the song and still play, and a Guitar Pro file keeps the slash. A slash draws no accidental, on the screen or in print. Slashes are drawn on the standard staff only: a track that shows only the tab keeps showing its fret numbers.
- **Spell sharp** and **Spell flat** (**Note** menu) respell the selected notes, on tracks with and without strings; the sound does not change. In a selection only the black keys change and the natural notes stay; on one single note you can also write E sharp, B sharp, F flat or C flat.
- **Clean up** (**Bar** menu) sends the beams, stems and spelling of the selected bars of every selected track back to what the page works out by itself, in one undo step; the notes, the timing, the voices and the marks stay. It is meant for a song whose stems or beams look wrong.
- **Multi-bar rests** (**View** menu) draws two or more empty bars in a row as one number over a thick bar. The bars under the cursor open, and clicking one puts the cursor in it. While the song plays, rests stay closed. A rest bar that shows something of its own stays apart, as on the sheets. Only the screen changes; the sheets keep their own setting.
- **Stem up**, **Stem down**, **Stem auto**, **Break beam here** and **Reset beams** are described under **Marks on notes**.

#### Instrument, written pitch and double staff

- **Change instrument** (**Tools** > **Strings and tuning**) turns the cursor's track into a guitar, bass, ukulele, banjo or mandolin: the strings and tuning follow (on both staves of a track with two tab staves) and every note keeps its pitch. A note that cannot be played on the new strings refuses the change. The staff takes the written octave of the instrument (guitar, bass and banjo an octave above they sound, ukulele and mandolin as they sound), and between bass and the others the usual clef changes too; a bar with a special clef keeps it. Guitar and bass lie an octave apart, so a part for the one is often outside the range of the other; the refusal then names the way that works: **Tuning…** with every string an octave higher (for a bass that becomes a guitar) or lower, **Keep the frets** and **Apply**, then the new instrument with **Sound…**. When the part still has the usual clef of its old kind, set **Track clef…** (**Bar** menu) to **Treble** or **Bass** as the last step; it sets the clef up to the first clef change in the part. Choose **Keep the capo** or **Reset to the instrument's defaults**.
- **Written pitch** (**Tools** > **Strings and tuning**) reads a track higher or lower than it sounds, in semitones (B flat +2, alto saxophone +9, F horn +7), as a transposing instrument is written. The notes and the sound never change, and a drum track has none. A letter typed on such a track means the note as the staff shows it (with **Concert pitch** on, the sounding note). The staff then shows its own key and chord names; the **Key** box and **Chord name** always mean what sounds. Pitch, Octave and Key in Details mean what sounds; a screen reader says the note of the staff first and then what sounds. **Concert pitch** (**View** menu) draws every staff at the sounding pitch instead, on the screen, in print and on the PDF sheets of a run; guitar, bass and other instruments that are only written an octave away from their sound keep that octave.
- **Double staff…** and **Parts…** are described above.

#### Title frame, track names, bars per line and export

- The Editor draws the **title frame** at the top of the first page: the title, subtitle, artist, album, words and music of **Song information…**. A click on a line opens that window with its box active.
- **Bars per line…** (**View** menu) fixes how many bars each line of the sheet and the print holds (**Auto** fits as many as look good; on the sheet and in print a busy line is drawn smaller, and when that is not enough it gets fewer bars). A Guitar Pro file keeps the number; because Guitar Pro also writes 4 into songs where nobody chose it, ScoreShaper remembers a chosen 3 or 4 (and a chosen **Every bar** for bar numbers) for the song on this PC. In the Guitar Pro files of a run a chosen 3 or 4 is **Auto**.
- **Track names…** (**View** menu) chooses the names at the start of each line (full names, short names or none; **Keep as it is** leaves the names as the song has them) and whether the tuning of a track with an unusual tuning is written above the first line.
- **Export…** (**File** menu; off in the Demo, like **Save**) opens one window for **Guitar Pro**, **MIDI**, **PDF** and **PNG**. Tick what to write: **All tracks** (ticked at first) is one file with the whole song, and each part you tick gets a file of its own (for PDF you can also choose **One PDF with all the parts** in place of **One PDF per part**). For PDF and PNG also choose the bars (**All bars**, a **Bar range** or **The selection**); Guitar Pro and MIDI files always hold all the bars. For PNG choose the **Resolution** too (one file per page, numbered). PDF and PNG pages use the **Paper** and **Note size** of **Printed sheets** (also while PDF sheets is off), show notes and tab as each track is set under **Track** → **Show**, and join empty bars and hide empty staves as the **View** menu says. The files go to the folder you choose (the song's folder at first) and a file name that exists gets a number in brackets, such as (2). The name of a PDF or PNG that holds only some bars says which, such as "Song - All tracks - bars 5-8". When a Guitar Pro or MIDI file would land in your songs folder, a line under the folder box says so: Process reads these files as songs too. If bends of the MIDI file sound too small in your music program, set the pitch bend range of the instrument to 16 semitones, up and down. When a PDF or PNG holds letters that no installed font has, or Arabic or Indian letters (printed one by one, not joined), a notice says so. While the files are made, a small window shows the progress; its **Cancel** stops the export, and no file is left.
- **Export as text tab…** (**File** menu; off in the Demo, like **Save**, and on a track without strings) writes the track under the cursor as a **.txt** file named "Song - Track", with the number of the track when two tracks have the same name (UTF-8 without a byte order mark, CRLF line ends); the window starts in the song's folder and asks before it replaces a file. **Copy as text tab** puts the same text on the clipboard. Neither has a key. The text has rows of at most 80 characters (a bar wider than that has a row of its own). Above each row stand the **bar numbers** and, over the bars that have them, the **chord names**; then comes one line of dashes for each string, the highest string first, each starting with its letter (**e B G D A E**), with the fret numbers and the bar lines (**|**). Three columns are an eighth, so the notes stand where they fall in the bar and the spacing shows the time only roughly; in a fast run the bar grows wider, so that every note has a place of its own. Marks follow a fret: **h** hammer-on, **p** pull-off, **b** bend, **r** bend and release, **~** vibrato, **/** slide up and **\\** slide down (in front of a fret: a slide in); **x** is a dead note and **(5)** a ghost note. A beat of empty space is written as blanks. A track with two staves with strings, such as a keyboard part written as tab for each hand, has one tab for each staff that holds notes, under a line with the track's name and **staff 1** or **staff 2**. A track without strings (drums, keyboard) has no text tab. A text tab that a run writes numbers its bars like the PDF sheet, with the song's own bar numbers, when they follow each other without a gap (part 2 of a song cut every 16 bars starts at 17); otherwise it counts on from 1 and a first line names the bars of the song, such as **Bars of the song: 1-10, 7-10, 7-22**.
- **What a text tab cannot carry**: the length of a note (only the spacing shows it, and a rest is only dashes), tuplets, the time signature, the tempo, repeats and jumps, dynamics, the height of a bend, trills, the capo, the other marks of a note, lyrics, texts, chord diagrams and the other tracks. A note tied from the note before it has no text of its own (the note before it lasts until the next note; a slide, hammer-on, pull-off, bend or vibrato of the tied part stands where the note starts), the voices of a track are written together, and a dead note keeps no fret. When two voices have different frets on one string at the same time, only the first voice's note is written, and the notice says how many notes are missing and in which bar the first one is. A bar with the percent sign is written with the notes it plays. Grace notes stand in the text like ordinary notes. After saving or copying (and after a run), a notice counts the tuplets, repeats and jumps and lyrics that the song had and says when there are grace notes; a run also names the tracks without strings. Everything else stands exactly: every fret on every string (but for those of a second voice named above, and for a fret below the open string, which a tab cannot show and the notice counts), the order of the notes and the tuning letters. A fret above 24 is written too, but ScoreShaper cannot open such a text tab again, and the notice says so.
- **Export as MusicXML…** (**File** menu; off in the Demo, like **Save**; no key) writes the whole song, every track, as a MusicXML 4.0 file that other score programs open. The window offers **.musicxml** (plain text) and **.mxl** (compressed, one file); the name starts as "Song - All tracks", the window starts in the song's folder and asks before it replaces a file. It writes the notes with their exact pitch, string and fret, rests, lengths and dots, tuplets, ties, chords, empty space, two or more voices, a bar with the percent sign as the notes it plays, the bars with their key and time signature, the tempo (also a tempo change inside a bar), repeats with their endings, the track names, the tuning and capo of a guitar or bass track (opened again, a guitar or bass is written an octave above it sounds, as usual; a height that **Written pitch** gave a guitar is not kept in the file), the clef and transposition of a pitched track (also of a piano or singer that has strings in its Guitar Pro file; a transposing part, such as a B flat clarinet, is written with its own key, as other score programs expect), and drums as drum notes (each drum sound named by its General MIDI key). Every bar of the file lasts as long as its time signature (a pickup bar as long as its content): rests at the end of a bar that go past it are left out and an unfinished bar is filled with empty time, while a bar with more notes than that stays longer and a notice names it. The marks it keeps are **hammer-on**, **pull-off**, a **slide** between two notes (legato or shift; a legato slide is written with a slur over its two notes), a **bend** (its steps, a pre-bend and a release) and a **natural or artificial harmonic**, and the words of a tempo mark that shows. It also keeps double bar lines, the volume and pan each track has in the mixer, swing signs and the C and cut time signs. A song with a note below C0 or above B9 is not written; the sentence says so.
- A MusicXML file numbers its **voices** through a whole part (the left hand of a piano is often voice 5). On opening, a voice of a staff that is empty in every bar is left out and the others move up in the list, so the left hand is in voice 1 of its staff. Every note and pause gets a written length of the same time (a note without a note type may become tied notes), and the notes of a part with two instruments (flute and piccolo) keep their pitches.
- A tempo change of a Guitar Pro 3 to 5 song is a jump to the new tempo, also in the saved **.gp** file. Only a Guitar Pro 6 to 8 file keeps its gradual tempo marks; they are played as a gradual change, one step every beat, up to the next tempo mark. A Guitar Pro 3 to 5 song can change the tempo several times in one bar, also back to a tempo the bar already had: every change plays from its beat. A note of such a song that has a sounding length of its own, longer or shorter than written, sounds that long, as an exact value of the note.
- **The song map in a MusicXML file**: sections are written as rehearsal marks, chord names as chord symbols, scales as words above the notes, and the key signature, tempo and time signature as usual. **Open song…** reads them all back.
- **What a MusicXML file does not carry**: the other marks of a note (palm mute, let ring, staccato, accent, vibrato, ghost and dead notes, trills and other ornaments, left-hand taps, slurs, a slide into or out of a note, slap, pop and tap, whammy bar, brush strokes, tremolo picking, fade in, pick strokes, fingerings, barre lines, golpe, rasgueado, wah, fade out, volume swell), sustain pedal marks, the difference of pinch, tapped, semi and feedback harmonics (they are written as artificial), notes in a fifth or higher voice of a staff, grace notes, lyrics, chord boxes, names above the notes that are no chord, dynamics, crescendo and diminuendo, fermatas, octave signs, slashes, sound changes inside the song, gradual tempo marks (the tempos themselves are kept), texts and jumps (without the jumps the song plays straight through), line and page breaks, the style and the song information other than the title. A drum hit keeps the shape of its note head, but the half-open hi-hat and the rim shot have the sound numbers of the open hi-hat and the snare, so another program plays those. After saving, a notice names each of these that the song had, with how many (line and page breaks and the style are not counted). The file has no exact place for a bend inside the note (only its steps), and a tempo inside a bar is written at its place. Notes that are tied keep the pitch of the note they are tied from. Programs that read the file differ in what they show: a text tab, a drum staff or a harmonic may look different there. ScoreShaper's own **Open song…** reads the file back with the same notes and with the hammer-on and pull-off marks.
- **Export as audio…** (**File** menu; off in the Demo, like **Save**; no key) makes the song a **.wav** sound file (CD quality: 44.1 kHz, 16 bit, stereo) that any player opens. The window offers **Whole song** or **Selected bars** (from the first selected bar to the end of the last one; off while nothing is selected) and **Each track in its own file** (named "Song - Track", one file for every track you hear; a track that is muted or soloed away has no file). A track with no notes in what is exported has no file either: the line after the export names it, and names older files of this song name that are still in the folder. The sound is what you hear at full speed with the mixer's volume and pan, the repeats as written (turn **Play repeats** off to play straight through), and the metronome and the count-in only while they are on. The sound is made by ScoreShaper's own sound and bank (**All settings** > **Sound**) even when Windows' sound plays; if the bank is missing, a sentence says so and nothing is made. The file ends two seconds after the last note so the sound can die away, and it is never louder than the loudest level a file can hold: a mix that would be too loud is made quieter as a whole, never cut. With **Each track in its own file**, all files are made quieter by the same amount, so the tracks together give the song's mix. The last half second of the file fades to silence. With every track muted and the metronome on, the file holds the click alone. An audio file added with **Add audio file…** is not in it, and while one is added the window says: The added audio file is not in the sound file. **Export…** asks where to save: the name starts as the name of the open file (the song's title for a song without a file), with the bars when only selected bars are exported, in the **Made by ScoreShaper** folder. If a file with the name exists, you choose **Replace** (the old file is replaced for good) or **Keep both** (the new file gets a number after the song's name). The sound is made in the background with a progress line, so the window never freezes; **Stop** (also Escape) ends it and leaves no file, and a file that is replaced is not touched until every file is made. A four-minute song takes well under twenty seconds. The same song gives the same file every time.
- **What is not taken over from a MusicXML file**: a fall or doit after a note, a scoop or plop into it, and the signs for very short notes are taken over (as slides and staccato). Other marks, such as breath marks, snap pizzicatos, quarter tones (played as the nearest plain note) and cue notes (not played), are named with their numbers in one sentence when the song is opened and in the report of a run. A tremolo between two notes is written out as short notes in turn, and a part that changes to an instrument in another pitch is shown in the written pitch of most of its notes; both are said too.
- **Open a text tab**: **Open song…** and a dropped **.txt**, **.tab**, **.btab** or **.crd** file read a text tab strictly (saving a text tab always writes **.txt**). A tab is three to ten lines in a row (three, nine or ten lines only when every line has a string letter), each with an optional string letter (**H** is the German **B**) and then a bar line **|**, holding only dashes, fret numbers, spaces, bar lines and the marks above; the bar lines must stand in the same columns on every line. A line that is clearly meant as a string but has a fault is not passed over: nothing is opened, and the sentence names the line and what is wrong with it, such as an unknown sign (**s**, **X**, **<12>**), a repeat sign such as **x4**, a line a dash longer than the others, or two rows with no empty line between them. Words, chord names and a line of dashes alone are only ignored. Notes that stand under each other are a chord (also a 9 under the 0 of a 10). A **b** followed by a fret (**7b9** or **7b(9)**) bends the note up to the sound of that fret, 1 to 6 frets higher, and **7b9r7** lets it down again. A **/** or **\\** behind a fret slides to the next note of the tab when that note is on the same line, stands in the same bar or at the start of the next one and is higher or the same (**/**) or lower (**\\**); otherwise the note slides out up or down. The text has no rhythm, so three columns are an eighth, a note lasts until the next note (rounded to the nearest eighth, so a gap of five eighths is a half note and an eighth rest; a bar with more notes than eighths is read in sixteenths) and the song has the bar length most bars have. A shorter first bar is read as a pickup when it is as short in every track and at least half of the other bars have that length, and the notice says so. Long dashes, no-break spaces and the box lines that word processors make count as the plain signs. When no two string lines stand together, the single empty lines between them are passed over (two empty lines still separate two rows). One to three lettered lines whose letters stand next to each other at exactly one place of a longer row are read as that row with the other strings empty; any other group of one or two tab lines with frets is left out, and the notice names the first. A notice says to **check the rhythm**, how many other lines of the text were ignored (a comment, a chord line; the bar numbers above a tab are not counted) and how many problems the **Song check** (**Check song…**, **Check** menu) found. A line that names a tuning or a capo the song does not have is quoted in the notice: nothing is set by itself, so set it in the **Track** menu with **Keep the frets**. A long row without bar lines can give a bar too long to open; put bar lines into it. The tracks are **Tab 1**, **Tab 2** and so on, unless the rows are named. A row whose bar numbers (the line above it: numbers that rise by one, not more of them than the row has bars) go on from an earlier tab with as many lines is more of that track. A row without bar numbers goes on in a track with as many lines and the same string letters (a row without letters takes those of the row before it that had some), and the notice says how many rows were read as how many tracks; bar numbers that start again at 1 keep two guitars apart. A short line right above a row (or above its bar numbers) that names an instrument or player (**Gtr 1**, **Rhythm Guitar**, **Bass**) keeps rows with different names apart, when the text has two different names or one numbered 2 or higher; section names such as **[Verse]** or **Guitar Solo** do not. The string letters give the tuning: a letter is read as a string that is lower than the one on the line above it, so an **A** on the lowest line of a six-string tab is a low A (Drop A); six lines **C G D A E B**, from the top line down, are a bass of six strings, and five lines **B G D A E** or **E B G D A** are a guitar with one string less; a tab with the letters of a mandolin (**E A D G**), ukulele (**A E C G**) or banjo (**D B G D G**), from the top line down, is read as that instrument, with its sound and its usual tuning (a ukulele with the high G). A line without a letter keeps its standard string, so a single **D** in front of the lowest line gives Drop D. Without any letter it is the standard tuning of 4 or 5 lines (bass) or 6, 7 or 8 lines (guitar). A fret above 24 cannot be played: nothing is opened and the sentence names the bar and line. A text with no tab says **There is no tab in this file.** and opens nothing. The song is not a .txt file afterwards: **Save as…** makes a Guitar Pro or MIDI file.
- **Print…** (**File** menu; off in the Demo) asks for the parts and the bars, then opens the Windows print dialog for the printer, the pages and the copies. **Microsoft Print to PDF** there makes a PDF file. A page range typed there counts the pages of all the ticked parts, one after the other. While the pages are made, a small window says which page it is at; its **Cancel** stops the work. Cancel prints nothing, and when the printer does not take the pages a sentence says so. A page that is larger than the chosen paper is made smaller so that it fits. Its key is **Ctrl+P**. The pages look like those of **Export…**: **Paper** and **Note size** from **Printed sheets**, notes and tab as each track is set, empty bars and staves as in the **View** menu.

### Lyrics, chord names and texts

- **Text…** (**Note** menu) writes a line of free text on the beat under the cursor, or on the first selected beat (up to 100 characters, one line). An empty text deletes it. The status line
  shows the first 30 characters. The text is a Guitar Pro beat text.
- **Chord name…** (**Note** menu) writes the name of a chord above each selected note or rest, for example **Am7**, **F#m7b5** or **C/G**. **-** or **N.C.** means no chord. A first letter
  from a to g becomes a capital, and a chord typed with a Greek or Cyrillic keyboard whose letters look the same (A, B, E …) is read too. **Names in this song** lists the names written already. **Then go to the next beat with notes** opens the window again on the next beat, so you can
  name a whole song in turn; a beat you leave with the name it has (or with none) is passed over. A name the chord tools do not read as a chord is still kept as typed, and they ignore it. An empty name takes it off, and the chord box with it. **Name from notes** (**Note** menu) writes the name that fits
  the notes of the selected beats, spelled with the key's sharps or flats; muted (**x**) notes do not count, and a beat with fewer than three different notes, or notes that fit no chord, is left as it is; in a run of beats a name stands only where the chord changes. **Transpose** leaves the key signature as it is; **Bar key signature** (or **Key signature…** in the **Bar** menu) changes it. Chord names move with **Transpose**. The other pitch tools (**Transpose diatonically**, **Remap to scale**, **Remap pitches**, **Mirror pitches**, **Reverse pitch only**, **Rotate pitches**, **Retrograde inversion** and **Randomize** with **Pitch**) write a new name where the old one said exactly the notes of the beat and every one of them was moved; any other name stays. After changes by hand, **Name from notes** writes new ones.
  **Copy**, **Paste** and **Selection to new song** carry them, with the texts, boxes and lyrics. A name that looks like a chord but cannot be read (such as **Hm**) stays as it is, and the message names it.
- **Chord box…** (**Note** menu) draws a chord diagram: the chord's name stands above the beat, the diagram in the row above the first line of the music. Give it a **Chord name**, then click a cell of the grid to set a dot on a string, and again to remove it; click above the
  nut for an open or a muted string; the arrow keys move and **Space** clicks. A line under the grid says the string, the fret and whether there is a dot, and a screen reader reads it. **First fret** (1 to 24, or higher for a box of the song that already goes higher; **OK** waits until it is such a number) is the top row of the grid, and a **barre** is one finger across the strings on a fret shown; it needs a dot on that fret on at least two strings.
  **From notes** fills the dots from the strings and frets of the beat's notes (a muted **x** note shows the string as muted), **From name** fills them with a common shape of the typed name on this track's tuning, and **Hear** plays the shape.
  When the tuning changes after a box was drawn, the window says the box was drawn for other strings; it stays a drawing until you edit it. A box needs a name.

![The Chord box window: the chord name Am, First fret and Barre, the grid of strings and frets with the dots of the shape, and the From notes, From name and Hear buttons](images/guide-2.10.0-chord-box.png)

- **Lyrics…** (**Note** menu) writes the words of a song under the notes of the track under the cursor. Choose the bar to start from (**From bar**) and type the words in one **Verse** box; there is one box for each of up
  to **five verses**, and each verse keeps its own words. A space or a line break ends a word. A hyphen ends a syllable inside a word ("hel-lo" is "hel-" and "lo"), an underscore is an extension line,
  and a lone **-** skips one note. Several hyphens stay with their syllable ("sha---"), a note that carries only a hyphen shows as a **-** and keeps it, and a **+** puts two words on one note ("te+a"). Each syllable goes on the next beat with notes of the first voice (rests, held notes and grace notes are skipped); syllables that find no note are left out and the window says so, and words that would change nothing are refused. Words that an opened song already has under a held note, a grace note
  or a rest are shown in the box and take their place like the others. The words of an old Guitar Pro song (.gp3, .gp4, .gp5) are laid the same way when it is opened, so no held note or grace note takes a syllable. The verse is
  replaced from that bar to the end of the song, an empty box clears it, and the other verses stay. When you change **From bar**, each **Verse** box you have not typed in shows the words from the new bar, and a verse you leave as it is stays as it is.

![The Lyrics window: the From bar box, a Verse box with words typed, the empty boxes of the other verses and a line that says how many syllables it writes](images/guide-2.10.0-lyrics.png)
- **A Guitar Pro save** keeps texts, chord names, chord boxes and lyrics on beats with notes or a written rest. A text or chord name on an empty beat, and a chord name on a box with no fret, are left out and the
  warning names the bars (see **What a Guitar Pro save keeps** under **Score tools**).

### Score tools

The **score tools** change many notes at once: move them to another scale, make them softer, swing them, turn chords into
arpeggios, fill bars with a pattern and more. They are in the **Tools** menu of the menu bar (after **Check**) and in the
right-click menu under **Tools**. Both list the tools in the same groups, with the key beside each tool; the groups hold score tools only,
and the tools of the piano roll are together in one submenu, **Tools** → **Piano roll**, with their own groups inside. Where a score tool and a
roll tool do nearly the same job (**Mirror pitches** and **Flip upside down**, **Retrograde** and **Reverse order**, **Chord builder** and
**Stamp: build chord**, **To trill** and **Trill**, **Convert to tremolo** and **Tremolo picking**, **Apply swing** and **Groove and swing**,
**Bend and vibrato** and **Vibrato settings**, **Pitch bend ramp** and **Ramp note**), the key list names the twin in its words. A tool that has
settings ends in "…" and opens a dialog. A tool is greyed when it cannot work now: it needs an open song and, for most
tools, selected music (the marks of the **Technique** menu need only the cursor on a note). The tools that only need a song are the ones that select, **Pattern library**, **Tuning**, **Pitch
Range** and **Keyswitch** (which then says so when **Add keyswitches** or **Remove keyswitches** has no selected note).
A tool's window opens at the right edge of the Editor, on the same screen, and moves up when it grows, so its **OK** stays in sight.

**Find a tool** (**Ctrl+Q**, the first line of **Tools**) lists every tool and every other line of the menu bar (**Undo**, **Paste**,
**Zoom in**, **Mute track** and the rest), each with its key, also one you chose yourself in **All settings**, **Editor keys**; the column beside the name says the
tool group or the menu. A tool that is also a menu line shows once. Type words of the name: a line with exactly the typed name comes first, then names that start with them,
then names that hold them, then lines found by their group, key words or other everyday words, such as PDF; among equal matches the ones you ran lately from the box come
first. **Up** and **Down** choose, **Enter** or a double click does what the menu line does. A line that cannot work now is greyed, and
the sentence under the list says why when you choose it ("Nothing to undo.", "Select some music first."). A screen reader says the
chosen line, why it cannot run and its place in the list.

![The Tools menu open in the Editor: Find a tool first, then one submenu for each group of tools](images/guide-2.10.0-tools-menu.png)

Every saved item (a preset, a scale in **My scales…**, a tool's saved settings, a saved pattern, a part) follows one rule: **Delete** asks first ("Delete the scale Name?", with a red **Delete** button, and says it cannot be undone), and saving over a name that already exists asks "Replace …?" first, and says that replacing cannot be undone. Nothing is changed until you answer.

**How a tool works**

- Select the music, then choose the tool (or press its key). A tool works on the selected notes; the generators work on the
  selected bars.
- The **tool dialog** has one row for each setting and a sentence under them that says what will happen with the settings as
  they are now. **Tab** goes from row to row, **Enter** is OK and **Esc** cancels. A setting that does not suit its row is
  named and the tool does not run.
- While the dialog is open the music shows what OK would do, a quarter of a second after each change of a setting. **Cancel**
  puts the music back as it was. Turn this off with **Show the change in the music** in the dialog. The **Load**, **Save**, **Rename…** and **Delete**
  buttons of a saved list act at once, also when you then press **Cancel**; in **Pattern library** these actions happen on OK. Numbers have **-** and **+** buttons, notes are chosen as a
  note and an octave, and the dialog opens at the right side of the Editor with **OK** and **Cancel** always in view.
- The dialog opens with the settings you used last time. They are kept in `tool-settings.json` (see below). What belongs to the song is read from it each time: the bar,
  the tempo, the section, the clef, a text or the lyrics stand as they are at the cursor or in the selection. **Bend…** and **Whammy bar…** show the curve of the selected
  note when it has one.
- **Follow the maps** has a tick for each part of the song map that a tool can use: **Scale** and **Chords** (the chord names above the notes). With a tick each note uses the
  scale or the chord at its own place in the song, also where it changes inside a bar; a held note keeps the one it starts with. Where the map says nothing, the settings of the window count.
  The ticks are set at first in **Ostinato**, **Random pattern**, **Euclidean pattern**, **Polymeter**, **Polyrhythm** and **Chord progression**, so chords you type there count only where
  the song has no chord name yet; take the **Chords** tick off to use your own everywhere. In every other tool no tick is set at first. Settings and patterns that you saved in an older
  version have no tick and work as before.
- Where a tool uses chance (**Humanize**, **Randomize**, **Random pattern**, **Polymeter**, random **Chord to arpeggio**), the
  row **Random pattern number** has a **New random** button. **New random** puts a new number in the box. The same number on the same notes always gives the
  same result, so you can come back to a result you liked.
- **Repeat last tool** (**Ctrl+6**) runs the last tool that changed the song or the selection again, with the same settings, on the notes selected now;
  a tool that works on a bar takes the bar of the cursor. A tool that asks a question asks it again, else there is no dialog. It is off, with a tooltip, until
  a tool has run. Showing or hiding something, playing and saving do not count, and neither does a tool you cancelled or that was refused. After **Move to track** the repeat finds the track by its name, and is refused when the song has no such track.
- Every tool is **one undo step**: **Ctrl+Z** takes the whole change back. The tools that only select have no undo step.
- The pitch tools (**Transpose**, **Remap to scale**, **Remap pitches**, **Transpose diatonically**, **Mirror pitches**, **Reverse pitch only**,
  **Rotate pitches**, **Harmonize** and **Randomize** pitch) work on tracks with and without strings, such as a piano. Without strings a chord has each pitch
  once: a beat where two different notes would become one is skipped and named. Drum hits are skipped. The sentence in the dialog counts what OK changes.
- A tool that cannot play a note it made (no string and fret for it, a length that cannot be written) skips that beat,
  does the rest, and the message under the music names the skipped beats. A tool that cannot do its job says why, in a plain
  sentence, and changes nothing.

![The Transpose dialog: a box for each setting with - and + beside the numbers, "Show the change in the music", a sentence that says what will happen, and the OK and Cancel buttons](images/guide-2.10.0-tool-dialog.png)

**Select mode: New, Add or Subtract**

The **Select** switch in the toolbar (also **Edit**, **Selection mode**, which names the mode that is on, or **F7** to go to the next one) says what a click, a
drag and every select tool do with the selection you have:

- **New** replaces it. This is how selecting always worked.
- **Add** joins the new notes to it.
- **Subtract** takes the new notes out of it.

So you can select every note above C5 with **Select by pitch**, switch to **Subtract**, and take out the notes of bar 3 by
dragging over them.

#### Selection

These tools change the selection, not the song.

| Tool | Key | What it does |
|---|---|---|
| Invert selection | **Ctrl+I** | Selects the notes that are not selected and unselects the others. |
| Select by pitch… | **Ctrl+Shift+P** | Selects the notes above, below or between pitches. |
| Select by criteria… | **Ctrl+Shift+H** | Selects notes that match all the criteria you set. |
| Select odd/even beats… | **Ctrl+Shift+O** | Selects the notes on odd or even beats. |
| Select with offset… | **Ctrl+Shift+K** | Selects odd, even or every Nth beat after an offset. **Ctrl+Shift+L** opens it set to **Every Nth** with **Offset** 0, to select every second, third ... beat. |

**Invert selection** works inside the selected range, or the active track when nothing is selected. Doing it twice gives back
the first selection. When every note of the range is selected already, the selection stays and a sentence says there is nothing to invert.

**Select by pitch** has **Select notes** (**Above**, **Below** or **Between**), **Reference pitch** (a note name such as C4;
middle C is C4), **Take the reference from the selected note** (the earliest selected note in time; a chord gives its highest note; then **Reference pitch** is hidden), **Second pitch** (for **Between** only), **Include the reference pitches**
and **Look in** (**Active track** or **Selection**).

**Select by criteria** has one row for each thing to test, and a row left on "Any", "Not used" or its full range tests nothing, so
the defaults select all. Notes must match every row you changed. **Select** (**Notes** or **Rests**), **Note name** (without an
octave: every octave), **Octave**, **Lowest pitch** and **Highest pitch**, **Lowest velocity** and **Highest velocity**,
**Step from the note before** with **Smallest step** and **Largest step in semitones**, **Shortest length** and **Longest length**
(lengths, **1/64** to **Whole**), **Technique** (one at a time), **Keyswitch** (**Has one**, **Has none** or **This note** with **Keyswitch note**)
and **Look in**. For **Rests** only the lengths and **Look in** count, so the other rows are hidden.

**Select odd/even beats** and **Select with offset** pick points of a grid. **Grid** is **Beat**,
**1/8**, **1/16**, **1/8 triplet** or **1/16 triplet**, and **Select** is **Notes** or **Rests**. A beat means the time
signature's note: a quarter in 4/4, an eighth in 6/8. In **Select odd/even beats** (**Pick**: **Odd** or **Even**) the grid is
counted from each bar start; a note that is off the grid is never picked. In **Select with offset** with **Pick** on **Every Nth** you choose **Every** (every
2nd, 3rd ...) and with **Offset** 0 the count starts at the first selected point; the grid points are counted by time, so a long note or a rest
takes its points too (with a quarter, a half and a quarter note, every 2nd beat picks only the first note, as the 3rd beat lies inside the half note); a chord counts as one point. **Select with offset** has **Pick**
(**Odd**, **Even** or **Every Nth**, with **Every**), **Offset** and **Offset in** (grid steps, beats, 1/8, 1/16 or
triplets), counted from the start of the selection. An offset longer than the selection is refused. With nothing selected these
tools look at the active track.

#### Pitch

| Tool | Key | What it does |
|---|---|---|
| Remap to scale… | **Ctrl+Shift+M** | Moves the notes from one scale to another, step by step. |
| Remap pitches… | **Ctrl+Shift+R** | Changes pitches by a table of rules. |
| Transpose diatonically… | **Ctrl+Shift+T** | Moves the notes up or down the steps of a scale. |
| Transpose… | **Ctrl+Shift+J** | Moves the notes by octaves and semitones. |

Several tools ask for a **Scale** (42 scales: the major and minor modes, the modes of harmonic and melodic minor, pentatonic,
blues, bebop, symmetric and other scales) and a **Root note** (a black key is one entry under both spellings, such as **A#/Bb**). **Song key** as the scale (the first choice, and the start of
every **Scale** row) is the scale of the key the notes suggest: major, or natural minor when the song is written in that minor
key. In a song that changes key, **Song key** is the key of the selected passage (of the cursor's bar when nothing is selected). In a song with no notes yet, **Song key** is the key signature of the first bar. When several keys fit the notes equally well, the one the notes centre on is taken; choose the root note yourself when it is another. **Song key** as root uses the key's first note, starting on its minor note in such a song. **Custom** as scale uses
**Custom notes**: twelve buttons, the steps above the root (**1** is the root, **b2** the next semitone, up to **7**); press the
notes you want. They start as the major scale. The row shows only while **Custom** is the scale.

A dialog shows only the rows its other settings use: for example **Envelope attack** and **release** only for the shape
**Envelope**, **Fret** only for **Chosen fret**, and the amounts of **Randomize** only when their check box is on.

- **Remap to scale**: **From scale**, **From root note** (and **From custom notes**), **To scale**, **To root note** (and **To
  custom notes**), **Notes outside the scale** (**Nearest** moves them to the nearest scale note, **Keep** leaves them) and
  **Match notes by**. **Step by step**: the fourth note of the old scale becomes the fourth note of the new one. Example: major to
  natural minor lowers the third, sixth and seventh. **Nearest note**: each note moves to the closest note of the new scale (a tie
  goes down). **Automatic** (the first choice) goes step by step when both scales have as many notes, else to the nearest note. A bend between notes of the old scale gets the height that reaches the matching note of the new one.
- **Remap pitches**: the dialog lists each note found in the selection once, under **Notes** (`D2 becomes`, then a note and an octave);
  change the ones that should change. Every row reads the original pitches, so two notes can be swapped. Drums have rows of
  their own (**Snare becomes**, then a drum of the kit), also when a note of the selection has the same number; a drum the
  track's kit lacks is named and left as it was, and a hit also stays when its new drum is in the beat already. With pitched notes and drum hits selected together, OK changes both in one
  undo step. **Saved tables** keeps a table for next time: pick or type a name, then **Load** (puts the table's notes in the
  rows), **Save**, **Rename…** or **Delete**. The buttons act at once, before OK. Rules for every octave or for intervals come
  only from tables saved with 2.1; they are named under the rows and kept. A table saved before drums had rows of their own
  changes drums only when drums alone are selected. A note that lands on a note of the same pitch goes to another string, or
  to voice 2.
- **Transpose diatonically**: **Scale steps** (a negative number moves down), **Scale**, **Root note**, **Custom notes** and **Notes outside
  the scale first go** (**Up** or **Down**). Two steps up in C major is a third: C becomes E. A bend between notes of the scale moves with them, so its height can change.
- **Transpose**: **Octaves** and **Semitones** (each negative = down). A note keeps its string when the new fret fits,
  otherwise it takes a free string. A chord that would become too wide for one hand is put on other strings. A beat that no string can play keeps its old notes and then sounds in the old key. To play a whole track lower or higher, change its tuning in Details and choose Keep the frets.

#### Melodic

These tools turn a melody round. A chord moves as one unit.

| Tool | Key | What it does |
|---|---|---|
| Mirror pitches… | **Ctrl+Shift+I** | Mirrors the notes around a pitch. |
| Reverse pitch only | **Ctrl+Shift+Y** | Plays the pitches backwards, rhythm kept. |
| Retrograde | **Ctrl+Shift+G** | Plays the music backwards. |
| Retrograde inversion… | **Ctrl+Shift+U** | Mirrors the notes and plays them backwards. |
| Rotate pitches… | **Ctrl+Shift+Q** | Turns the pitches round over the rhythm. |

- **Mirror pitches** and **Retrograde inversion** (the same settings): **Mirror around** (**First selected note**, the earliest in time, a chord giving its highest note, or **Typed
  pitch**, with **Typed pitch**), **Mirror by** (**Chromatic**, in semitones, or **Diatonic**, in scale steps, with **Scale**,
  **Root note**, **Custom notes** and **Notes outside the scale first go**). The rhythm stays; a chord is mirrored note by note.
- **Reverse pitch only** and **Retrograde** have no dialog. **Reverse pitch only** writes the same pitches in reverse order
  on the same rhythm: C D E F with the rhythm long-short-short-long becomes F E D C on that same rhythm. A held note counts as one note. **Retrograde** reverses time:
  notes, lengths and rests, from the first to the last selected beat of each voice. Ties turn round. A beat that would cross a
  bar line is cut into tied pieces. **Slides, hammer-ons, pull-offs and bends do not work backwards and are dropped**; the
  message says so. When a note would have to be cut into a length that cannot be written (bars with groups of seven notes can
  do this), nothing is changed and the message says so.
- **Rotate pitches**: **Places** (a negative number turns the other way). Places 1 moves the last pitch to the front; the rhythm stays. A held note counts as one note.

#### Harmony

| Tool | Key | What it does |
|---|---|---|
| Chord builder… | **Ctrl+Shift+W** | Rebuilds the selected beats as one chord. |
| Harmonize… | **Ctrl+Shift+X** | Adds a harmony note or chord to each note. |
| Find scale of selection… | no key | Lists the 5 scales that fit the selected notes best. |
| Chord library… | no key | Shows the fingerings of a chord on the track's strings. |

- **Find scale of selection…** (**Tools** menu, **Harmony** group; no key) needs selected notes. It tries every scale of the list (with **My scales…**) on all 12
  roots and lists the **5 best**: first the share of the selected notes that are in the scale ("100% of the notes"; a scale with more than seven tones stands lower, because it holds more notes by itself, so a line with a smaller number can stand above one with a larger number), then the scale whose root is the note
  used most, then the scale with fewer tones. A click on a line (or **Enter** on it) closes the window and sets the **Fretboard** pane's **Scale** and root (the pane opens);
  nothing in the song changes and there is no undo step.
- **Chord library…** (**Tools** menu, **Harmony** group; no key) opens a window that stays open for the next chord: **Root**, **Chord** (the kinds of **Chord builder**) and
  **Inversion** (which tone is the lowest). Under them are the fingerings of that chord on the strings of the track under the cursor, found from the track's
  tuning and capo (not from a stored table) within a hand span of 4 frets and for at most four fingers (more only when a chord has no other shape), the easiest first (the smallest span, then the lowest fret), at most 30. A line reads like
  "x32010   frets 1 to 3" (the lowest string first, **x** not played). **Hear** on a line strums it with the track's sound, and the **Hear** button under the list strums the chosen line (the first one when the list is new); if the song is playing, it pauses. A click on a line writes the chord at the cursor
  as one undo step, with its name above (as **Chord builder** names it) and the notes of the beat replaced; while the piano roll is on screen the same click writes the chord's pitches at the roll's play line instead.
  Every note's pitch is the string's pitch plus its fret, so a fingering is right on guitar, drop D, bass and 7 strings. A chord the strings cannot play within 4 frets says so under the list;
  a track without strings is refused with a sentence.
  On a ukulele or banjo, whose strings do not go up one after the other, the usual open shapes are found (C on a ukulele is 0003), and an inversion still sounds its tone lowest.

- **Chord builder** writes the same chord on every selected beat, rests included, on the track's tuning: **Root note**, **Chord**
  (the kind), **Leave out the root**, **third** or **fifth**, **Add interval**, **Bass note** (**Chord root** or another note, for a slash
  chord), **Inversion**, **Voicing** (**Guitar shape**, **Close**, **Open**, **Drop 2**, **Drop 3**), **Root octave** (hidden for **Guitar shape**) and **Write
  above the beat** (**Chord name**, **Roman numeral** in the song key (counted from the first note of a minor key in a minor song, so Am is i in A minor), or **No label**). A beat that is tied, a track without strings and a
  beat that cannot play the chord are skipped. With the **Chords** tick of **Follow the maps** each beat gets the chord of the song at its place, in the chosen **Voicing** and **Root octave**. When the chosen **Voicing** cannot be played, the next one is written, and the sentence under the settings and the result say so (for example "(as Guitar shape: Drop 3 cannot be played here)"). A **Drop 2** or **Drop 3** chord has an inner tone at the bottom, so its name gets no slash note from the **Inversion**.
- **Harmonize**: **Add** (**Third**, **Fourth**, **Fifth**, **Sixth**, **Octave**, **Triad**, **Seventh chord**), **Interval goes** (**Above** or
  **Below**; hidden for **Triad** and **Seventh chord**), **Beats that are chords already** (**Leave** them or **Rebuild** from the highest note), **Scale**, **Root note**,
  **Custom notes** and **Notes outside the scale first go**. The notes are in the scale, so a third above E in C major is G. When one hand cannot hold the chord with the note where it is, the note may change its string, but not its pitch (not a tied, bent, slid, hammered or harmonic note), and the status line says so. A bent note gets the same bend; where the added note would need another height, the beat is skipped, because it needs a track of its own.
  In a scale that does not have seven notes (pentatonic, blues, chromatic ...) **Third**, **Fourth**, **Fifth** and **Sixth** are intervals of
  their real size: a minor or major third, a fourth, a fifth, a minor or major sixth. Where the scale has no such note, the nearest scale note is
  taken (the wider one on a tie): C major pentatonic has no fourth above C, so E is added. Triads and seventh chords stack these thirds.
  Muted hits (x) have no pitch and get no harmony; a chord that is rebuilt is harmonized from its highest note that is not muted.

#### Strum and trill

In the **Tools** menu these five tools are in the **Timing** group (so the menu stays short).

| Tool | Key | What it does |
|---|---|---|
| Chord to arpeggio… | **Ctrl+Shift+F2** | Plays the chord's notes one after the other. |
| Chord to strum… | **Ctrl+Shift+F3** | Strums the chord: brush, rhythm, string order. |
| To trill… | **Ctrl+Shift+F4** | Turns notes into trills. |
| Convert to tremolo… | **Ctrl+Shift+F5** | Turns notes into tremolo picking, for the whole chord. |
| Slides… | **Ctrl+F11** | Adds or removes slides. |

- **Chord to arpeggio**: **Pattern** (**Up**, **Down**, **Up-Down**, **Down-Up**, **Random** from the **Random pattern number**, or **Custom** with
  **Custom order**: one drop-down per note, numbers with 1 the lowest; **+** adds a note, **-** takes the last one off), **Note length** (1/8 to 1/32, also triplets; 1/8 at first), **Gate (%)** (how much of its time each note sounds, 80 at first; the notes stay written as they are, and below 100 a Guitar Pro save says that lengths were rounded), **Octaves** (1 to 4, 1 at first; more than 1 plays the chord's notes again an octave higher, and a note the strings cannot play is left out and named), **Velocity** (**From the source notes**, **Fixed**, or **Accented**, where the first note of each round of the pattern gets the value and the others are softer; a round is the chord's notes for **Up** and **Down**, one note fewer than twice that for **Up-Down** and **Down-Up**, and the typed numbers for **Custom**). **Swing amount** (50 = straight, up to 75, as in **Apply swing**) starts the second note of each pair later. With 1/8 and 1/16 notes the pairs are counted from the start of the bar and the delay is swing, as after **Apply swing** (it can be changed or taken off there, and a Guitar Pro save keeps the triplet feel). Triplets and 1/32 notes are paired from the start of the chord; their delay is a plain timing shift, which a Guitar Pro save does not keep as swing. The pattern repeats to fill exactly the chord's length. A chord too short to play all its notes (not counted with **Custom**) is said under the settings and in the result: choose a shorter note length. A beat that is not a chord is left alone.
- **Chord to strum**: **Direction** (used when no strum rhythm is typed) (**Downstroke**, **Upstroke**, **No brush** or **Keep the brush**), **Speed**
  (**Fast** to **Very slow**; shown with a rhythm or a downstroke or upstroke), **Let ring**, **Strum rhythm** (one drop-down per stroke: **D** down, **U** up, **-** a hold (the strum before rings on, no rest is written), **D>** and **U>**
  accented; **+** adds a stroke and **-** takes the last off. The chord is written again for each stroke and fills the chord's
  length) and **String order** (one drop-down per string, 1 is the highest, for example 6 5 4 3 2 1). Without a rhythm the chord gets one
  Guitar Pro brush. The swing or other small delay the chord has stays (with a rhythm, on the first stroke only), and a held note of the chord is not struck again. **No brush** without a rhythm is not remembered, so **G** and **Strum** go on with the last stroke.
- **To trill**: **Second note** (**Scale step up** or **down**, **Semitone up** or **down**, **Chosen fret** with **Fret**), **Speed**
  (1/16, 1/32 or 1/64) and **Scale**, **Root note** and **Custom notes** for the scale steps. The second note is on the
  note's string; a beat without a playable fret is skipped.
- **Convert to tremolo**: **Speed** (**1/8**, **1/16** or **1/32**). The speed is fixed, as in Guitar Pro: a whole note in 1/16 is struck sixteen times, a quarter four times. A note a little longer than one stroke is struck twice; a beat no longer than one stroke is skipped, and so is a grace note. Tremolo never splits notes. The mark belongs to the whole chord: one selected note makes every note of its chord repeat, and the status line says how many more repeat.
- **Slides**: **Slide** (**Shift slide**, **Legato slide**, **Slide in from below**, **Slide in from above**, **Slide out down**,
  **Slide out up** or **Remove slides**). A shift or legato slide needs a note after it on the string.

**Chord to arpeggio** and **Chord to strum** also have **Saved patterns** (see **Generate**) to save their settings and use them again.

#### Pitch bend

| Tool | Key | What it does |
|---|---|---|
| Bend and vibrato… | **Ctrl+Shift+F7** | Gives notes a bend or vibrato curve. |
| Pitch bend ramp… | **Ctrl+Shift+F8** | Fades the bend from one amount to another. |

- **Bend and vibrato**: **Direction** (**Up**, **Down**, **Up and down**), **Depth (cents)** (100 cents are one semitone) (up to 1600; the MIDI file sets a bend range of 16 semitones, which some instruments have to be set to by hand), **Shape** (**Sine**, **Triangle**, **Square**, **Saw**, **Envelope** with
  **Envelope attack** and **release**), **Cycle length** (**Whole** to **1/32**), **Repeats** (0 repeats to the end of the note) and
  **Delay (%)**. **Saved presets** keeps the settings under a name: **Load** puts a preset's settings in the
  rows (change the depth after it if you like), **Save**, **Rename…** and **Delete** act at once, before OK. A deep bend with a slow cycle is a bend; a small one with a fast cycle is vibrato. Every cycle ends on the note's own pitch; a cycle that is longer than what is left of the note stops at the note's end, at the height the shape has there.
- **Pitch bend ramp**: **Start bend (cents)**, **End bend (cents)**, **Curve** (**Straight**, **Slow start**, **Fast start**) and **Influence (%)** (0 leaves the notes as they are, 100 is the pure ramp, between blends). A note that already bends keeps its shape at the new amount.

The pitch and the written rhythm stay as they are. The pitch glides along the line between the points of the curve; it jumps only where
the shape does (**Square**, and the turn of an **Up and down** **Saw**). The bend plays in a **MIDI** file and when you drag; see the
limits below for a Guitar Pro save.

#### Velocity

Velocity is how hard a note is struck, 1 to 127. Guitar Pro has only eight dynamics, so see the limits below.

| Tool | Key | What it does |
|---|---|---|
| Change velocity… | **Ctrl+Shift+4** | Makes the notes louder or softer. |
| Set velocity… | **Ctrl+Shift+5** | Gives every note one velocity. |
| Increase velocity | **Shift+Up** | Makes the notes louder by the velocity step, with no window. |
| Decrease velocity | **Shift+Down** | Makes the notes softer by the velocity step, with no window. |
| Velocity by… | | Opens the window of **Change velocity** for a typed amount. |
| Velocity ramp… | **Ctrl+Shift+6** | Fades from one velocity to another. |
| Compress/expand velocity… | **Ctrl+Shift+7** | Squeezes or widens the differences. |
| Humanize… | **Ctrl+Shift+8** | Makes velocity, note starts and note ends slightly random (the quick version of Randomize). |
| Randomize… | **Ctrl+Shift+9** | Randomizes length, velocity, timing or pitch. |

- **Change velocity**: **Change by** (**Add or subtract points** or **Scale by percent**) with one amount row for the mode: **Points** (-126 to 126, negative = softer) or **Percent** (1 to 400, 100 = the same). The result stays within 1-127.
- **Increase velocity** and **Decrease velocity** have no window: the selected notes get louder or softer by the **Velocity step** (10 at first; change it in **All settings** > **Songs and files** under **Editor velocity**, 1 to 126). The result stays within 1-127, and one undo takes it back. They work in the score and in the piano roll (also from the roll's right-click menu); **Velocity by…** is the window of **Change velocity** in a line of its own.
- **Set velocity**: **Velocity**, 1-127. **Details** also has a **Velocity** row under **This note** for the note under the cursor.
  The held part of a tied note has the velocity and the keyswitch of the note it holds on from, in **Details** and in **Select by criteria**.
- **Velocity ramp**: **Start velocity**, **End velocity**, **Curve** and **Influence (%)**, as in **Pitch bend ramp**, by the notes' time.
- **Compress/expand velocity**: **Centre** (**Average of the notes** or a **Chosen velocity**, with its own **Chosen velocity** row) and **Ratio (%)**.
  Below 100 pulls the notes toward the centre (compress), above 100 pushes them away.

- **Humanize**: the quick version of **Randomize** for velocity, note starts and note ends: **Velocity changes by up to** (steps, 0 to 127), **Note starts move by up to (ms)**, **Note ends move by up to (ms)** (each can be 0) and
  **Random pattern number** (**New random** picks another). The notation stays on the grid; only the sound is moved. With nothing selected it says **Select notes first.** It is also in the piano roll's right-click menu, on the roll's selected notes.
- **Randomize**: each property has an on/off box and its own amount: **Randomize length** (**Length changes by up to (%)**),
  **Randomize velocity** (**Velocity changes by up to**, in points), **Randomize note starts** and **Randomize note ends** (**Starts move by up to (ticks)** (960 ticks = a quarter note), **Ends
  move by up to (ticks)**), and **Randomize pitch** (**Pitch range in** **Semitones** or **Scale steps**, **Pitch moves by up to**, and **Scale**
  and **Root note** for the scale steps), with the **Random pattern number**. A pitch stays playable; a beat that cannot be is skipped.
  **Humanize** and **Randomize** leave the length of a palm-muted, dead, staccato or let-ring note, of a grace note, and of a note that slides on legato, as it sounds, and change only its start and velocity.

#### Timing

| Tool | Key | What it does |
|---|---|---|
| Quantize… | **Ctrl+Shift+0** | Moves the notes onto a grid. |
| Apply swing… | **Ctrl+Shift+1** | Swings the off-beat notes. |
| Rhythmic displacement… | **Ctrl+Shift+2** | Shifts the music inside the selection. |
| Half/double time… | **Ctrl+Shift+V** | Doubles or halves the lengths. |
| Map to subdivision… | **Shift+F2** | Writes each note as one short note and rests. |
| Clear exact playback | no key | Puts the selected notes back on the written timing and velocity. |

- **Quantize**: **Grid** (1/4 to 1/64, also triplets), **Strength (%)** (100 puts the note exactly on the grid, less moves it part of the
  way), **Snap note ends too** and **Also move written notes onto the grid** (also changes the notation of notes that were written off the
  grid; the bar length stays and a beat that cannot be written is left and named). Normally only the sound moves and the written notes stay.
  A grace note moves with its note.
- **Clear exact playback** has no dialog. The selected notes lose the exact values that move their sound off the written grid (the start shift that Humanize, Strum, Swing and
  dragging in the roll write, the sound length and the exact velocity), so they start where they are written and play at the velocity of their dynamic. A note's pitch-wheel curve and keyswitch stay.
  A note with no such values is left alone, and a run that changes no note is refused with a sentence. One undo step brings every value back. A Guitar Pro save keeps no exact values (it rounds them,
  see **What a Guitar Pro save keeps**); a MIDI save keeps them, so this is the way back to the grid before a save.
- **Apply swing**: **Swing the off-beat** (**1/8** or **1/16**) and **Amount (%)** (50 is straight) up to 75 (about 67 is a
  triplet feel, 75 is the hardest). Bars whose beat holds no whole pairs (1/8 in 6/8, 9/8 and 12/8) are left as they are. The notation stays; the sound is moved. Swinging notes that were swung before replaces their swing (the amount you
  set is the amount you hear), so 50 takes the swing away. Other notes of the same bar, also of another track, simply get the amount you set.
  Notes shorter than the swung value (tied notes count together) and notes in a triplet or another tuplet stay straight, as with a swing sign.
  A grace note moves with its note.
  Swing stays with its place in the bar: after notes are typed, pasted, moved or made longer or shorter, the notes between the beats of a swung bar
  swing and the ones on the beats do not. A straight bar stays straight, and a note you move by hand in the piano roll keeps its delay.
- **Rhythmic displacement**: **Move the music** (**Later** or **Earlier**), **By this many steps**, **Step length** (1/4 to 1/64) and **What
  passes the edge** (**Wrap round** to the other side of the selection, or **Cut off**, with rests filling the gap). Music outside the selection is not touched. A tuplet
  moves as one piece and a grace note goes with the start of its note; when a bar line or the edge lies exactly in the middle of a tuplet, it is written as two tuplets of
  half the note value (at a bar line the note in the middle is tied over it). A bar line or edge anywhere else in a tuplet, a selection with only part of a tuplet, a tuplet
  that is not complete and a tie out of the range are refused. A first selected note with a grace note before it is refused.
- **Half/double time**: **Change the selected lengths to** (**Half time (twice as long)** or **Double time (half as long)**). The swing delay of a note whose length changes grows or shrinks with it. The music after the selection is moved,
  the bars are laid out again on the same bar lines. Only the selected tracks move: to keep the band together, select the same bars in all tracks. After **Double time** on one track, **Repeat selected** plays the quick bars again and brings the later music back. **Half time** first uses the empty bars behind the selection as room, so the music behind them keeps its place when they are enough. Pushed music may only leave the end of the song as rests, otherwise the change is refused: add empty bars at the end of the song. A second voice that rests in the selected bars moves along. With every track selected, tempo changes, section names, repeat signs and time signatures behind the selection stay on their bars, and the message says so. Selected tuplets are
  refused. After the selection a tuplet, and a grace note with its note, move as one piece; a bar line inside one and a tuplet that is not complete are refused.
- **Map to subdivision**: **Subdivision**. Each note keeps its pitch and start and gets this length; the rest of its old length
  becomes rests, so later music stays put. Example: a 1/4 note with 1/16 becomes a 1/16 note and three 1/16 rests. A tied note is untied first. A beat the grid does not fit is left and named.

#### Note length

These tools change how long a note sounds or is written.

| Tool | Key | What it does |
|---|---|---|
| Change durations… | **Shift+F3** | Sets or scales how long the notes sound. |
| Remove overlap | **Shift+F4** | Stops notes from ringing past the next note. |
| Lengthen into gaps | **Shift+F5** | Makes each note last until the next note. |
| Shorten by… | | Makes each selected note shorter by an amount. |
| Lengthen by… | | Makes each selected note longer by an amount. |
| Close gaps | **Ctrl+F12** | Deletes the rests and pulls the music earlier. |
| Soloize… | **Shift+F7** | Keeps one note where notes sound together. |
| Split notes… | **Shift+F11** | Cuts notes into shorter notes. |

- **Change durations**: **Change by** (**Set to a length** with **Length**, 1/1 to 1/64, or **Scale by percent** with **Percent**) and **Let
  the sound overlap the next note**. This changes how long the note *sounds*; the written note stays. Without the overlap box
  the sound stops at the next note.
- **Shorten by** and **Lengthen by**: **Change by** (**Note value** with **Note value**, 1/1 to 1/64 and the dotted 1/2 to 1/32; **Milliseconds** at the tempo of the bar; or **Percent** of each note's own length, up to 100 for **Shorten by**). The *written* note value changes, to the closest valid note value (a dot when that is closer, so 150 ms off a quarter at 120 bpm becomes a dotted eighth); a result that keeps the written value is refused. Time moves as for the length keys: a longer note pushes the music on and ties at bar lines, a shorter note keeps its start and leaves rests. One undo step. In the piano roll the twins are **Shorten by (piano roll)** and **Lengthen by (piano roll)** (**Roll rhythm** in the note menu), with **Grid steps** (of the roll's grid) instead of the note value; they set the exact new length of each note as **Set length** does, never below a 1/64 note. A note that is shorter than a 1/64 already stays as it is.
- **Remove overlap** has no dialog. A sound that rings longer than the next note is cut at it, and Let ring goes off. The same pitch in
  two voices at once is left and named.
- **Lengthen into gaps** has no dialog. Each selected note or chord is written as long as it takes to reach the next note of its voice, over bar lines too, and the
  rests after it disappear. When no note follows, or a repeat sign, an ending or a jump comes first, the note is held to the end of its own bar only, and the status line names the bar. A rest with a text, chord name or lyrics keeps them in place: the note is written as tied pieces there. A length that is no single note value is written as tied pieces. Tuplets and grace notes are refused. A voice with
  no rest to fill is left as it is.
- **Close gaps** has no dialog. The rests from the first to the last selected beat are deleted and the music after them comes
  earlier (up to the next empty bar), so the passage gets shorter and the end of it gets rests. It pulls music across bar lines. The text, chord name and lyrics of a deleted rest go to the beat that followed it, and the message says so.
  A tuplet moves as one piece and its rests stay; a bar line exactly in its middle writes it as two tuplets of half the note value, a bar line anywhere else in it is refused, and so are a selection with only part of a tuplet and a tuplet that is not complete. Each selected voice closes its own rests, so voices with different rests move by different amounts; the message then says how far each one moved ("Lead Guitar moved 1 beat earlier, Bass moved 2 beats earlier"); a voice with no rest stays where it is and is named too. A second voice that rests in the selected bars moves along. With every track selected, tempo changes, section names, repeat signs and time signatures behind the selection stay on their bars, and the message says so. One undo takes it back.
- When a tool cuts one note into several (at a bar line or into shorter notes), the chord name, text and lyrics stay on the first
  piece, a slide out or hammer-on goes to the last, and a tied piece is not struck or bent again.
- **Soloize**: **Note to keep** (**Highest note**, **Lowest note**, **Loudest note**, **First started note**). Where notes sound together one stays and
  the others are taken out; a beat that loses all notes becomes a rest, and a muted hit (x) stays only where nothing else sounds. A tied note is never taken out.
- **Split notes**: **Split at** (**At every beat**, **At every subdivision** with **Subdivision**, or **At the cursor (over another voice)**, which cuts at the start of the beat under the cursor, so it needs a note of another voice, staff or track there) and **Pieces** (**Played
  again** or **Tied**). At every beat, a beat is a dotted quarter in 6/8, 9/8 and 12/8; for eighths choose At every subdivision. A tied note, a tuplet, a grace note and a drum note are skipped and named.

#### Bars and repeats

| Tool | Key | What it does |
|---|---|---|
| Arrange into bars | **Shift+F12** | Lays the music out in the bars again. |
| Fill with rests | **Ctrl+4** | Fills the empty end of the bars with rests. |
| Repeat selected… | **Ctrl+5** | Puts copies of the selection straight after it. |
| Repeat last tool | **Ctrl+6** | Runs the last tool again on the selection. |
| Bar time signature… | no key | Sets a time signature from a bar on, until the next change. |
| Bar key signature… | no key | Sets a key signature from a bar on, until the next change. |
| Insert bars… | no key | Puts empty bars in every track before a bar. |
| Delete bars… | no key | Takes bars out of every track; the window starts with the selected bars, else the cursor's bar. The bar that follows keeps the tempo, instrument, volume and pan that were in force. |
| Join bars | no key | Makes the selected bars one bar, in every track. |
| Split bar | no key | Cuts the cursor's bar in two, in front of the cursor's beat, in every track. |

**Arrange into bars**, **Fill with rests**, **Repeat last tool**, **Join bars** and **Split bar** have no dialog. **Bar time signature**, **Bar key signature**, **Insert bars** and **Delete bars** are the piano roll's ruler tools:
see **The play line, the ruler and loops** in the roll chapter.

- **Arrange into bars** lays the music of the selected bars out again in the bars as they are now, so bar lines fall where the time
  signatures say. A note across a new bar line is cut and tied; the order, lengths and rests stay; bars are added after the last
  selected one when the music is longer. Use it after you change the time signature of a bar by hand, or after a tool left a bar too long. A tuplet, and a grace note with its note, move as one piece; a bar line inside one and a tuplet that is not complete are refused. A note held over an edge of the selected bars stays held, or is struck again and the status line says so. Over several tracks or voices a short bar gets rests at its end first, so they stay together.
- **Fill with rests** fills the empty end of every selected bar that is shorter than its time signature with rests grouped by the time
  signature (beats end on beats). Full bars and bars that are too long are left. A note held into the next bar is struck again when the new rests stand before it, and the status line says so (also for **Fix bar lengths** and **Pickup bar…**). A tuplet left open at the end is completed with tuplet rests; a bar that cannot be filled is left as it is and named.
- **Repeat selected** has **Copies** (1 to 64). The copies go straight after the selection, the later music moves on by their
  length and bars are added at the end of the song when needed. Only the selected tracks move. Notes keep their strings and frets
  and all exact values, and the copies keep their texts, chord names, lyrics, bends and sound changes. A bar that does not use a voice counts as rests in it. A tuplet, and a grace note with its note, move as one piece; a bar line inside one, a selection with only part of one and a tuplet that is not complete are refused. A note held into the selection stays held in the first copy only, and a second voice that rests in the selected bars moves along. With **Repeat selected**, **Half time**, **Double time** and **Close gaps** it stays, and the status line names it, when a tuplet of it lies across the end of the selection or when it has notes in the empty bar that Half time uses.
  When you select whole bars in every track, the copies are new bars behind them instead, as **Duplicate section** puts them in: the tempo changes, section names, repeat signs and time signatures behind the selection move on with their music, and of the marks of the copied bars only the tempo changes are copied. For a part of a bar in every track those marks stay on their bars, and the message says so. **Repeat last tool** is
  explained above.
- **Join bars** makes the bars you selected (two or more) one longer bar in every track; the time signatures are added up (4/4 and 4/4 give 8/4) and every
  note, rest and empty space keeps its place and length. It is refused, with a sentence, when the bars have different time signatures, when a repeat start or end, a different
  repeat ending sits at a bar line inside the joined bars, when a bar after the first one has a section marker, **Segno** or **Coda**, when one of the bars is a pickup bar, when the key signatures, clefs or number of voices, the swing feel or free time differ, when a bar before the last one ends with a jump or **Fine**, when a bar is longer than its time signature (or shorter by a length no rest can fill), or when the new bar would be longer than 16 beats.
  A short bar gets empty space, so the music after it keeps its place. The joined bar ends with the double line of its last bar.
  Tempo marks and fermatas move with their music. It has **no key**: use **Tools**, **Bars and repeats**, or **Find a tool** (**Ctrl+Q**). One undo step.
- **Split bar** cuts the cursor's bar into two bars in front of the cursor's beat, in every track (the cursor must not be on the first beat). Both bars keep the key signature and the other bar marks; a repeat end,
  a double line, a jump or a tempo mark that came later in the bar moves to the second bar, and each bar gets the time signature that fits its length (3/4 cut after one beat gives 1/4 and 2/4). A rest or empty space that crosses the
  cut is cut in two; a note that crosses the cut, a cut inside a tuplet, a bar with a pickup and a split that no time signature can hold are refused with a sentence. A note held into the next bar stays held, unless its voice ends before the cut: that is refused too. It has **no key**
  (**Tools**, **Bars and repeats**, or **Find a tool**). One undo step.

#### Drums and tracks

| Tool | Key | What it does |
|---|---|---|
| New track | **Ctrl+Shift+N** | Copies the selection into a new track. |
| Selection to new song | **Ctrl+Shift+3** | Saves the selection as a new song (a part of this one). |
| Sound change… | no key | Changes the track's sound from the cursor's bar on, or goes back to the track's sound. |
| Fill drum row… | no key | Puts a hit on a drum row every N grid steps. |
| Flam | no key | Adds or removes a flam on the selected drum hits. |
| Drum roll… | no key | Adds or removes a roll on the selected drum hits, for the whole beat. |
| Hi-hat state | no key | Changes the selected hi-hat hits to the next state: closed, half open, open. |
| Rim shot | no key | Turns the selected snare hits into rim shots, or back into plain snare hits. |
| Ghost note | **Ctrl+Shift+F1** | Marks the selected notes as ghost notes, or takes the mark away. |
| Move to track… | no key | Moves or copies the selected notes to another track, same time and pitch. |

**New track**, **Selection to new song**, **Flam** and **Ghost note** have no dialog; **Sound change…** has one setting, the sound. The tools without a key are the piano roll's: see **Drums** and
**Several tracks** in the roll chapter, or use **Find a tool** (**Ctrl+Q**).

- **New track** copies the selected notes into a new track at the end of the song (one for each selected track) with the same
  sound, strings and bars. In the selected bars every other beat is a rest of the same length; other bars are rests. A tie is kept when both of its notes are copied (with the piano roll open, a held note is always copied whole); a note held from a note that is not copied starts a new sound. Texts and lyrics of the selected beats go along, and so do chord names and chord boxes where all notes of a beat are copied. A second voice and a
  second staff are refused; a drum track gives a new drum track with the same kit.
- **Move to track…** (also in the **Edit** menu and the right-click menu on notes; no key) takes the selected notes to the track you pick, at the same time and pitch: the notes keep their voice, every note keeps its sounding pitch and goes
  to a string and fret that play it in the other track's tuning. Tick **Copy instead of move** to leave the notes where they are; the **Copy to tracks** list then has a tick box for each other track, so one run can copy to several tracks (the window opens with no track ticked). A note
  that no string of a target track can play refuses the whole copy (the sentence names the track and the note) and nothing is written; a drum track (to or from a pitched track) and the track the notes are already in are refused. The move and the copy are one undo step.
- **Sound change…** puts a change of sound at the start of the cursor's bar in the cursor's track: choose one of the 128 sounds and the track plays it from that bar until
  the next change to another sound; later marks that only repeat the old sound change with it, and the window says where the new sound ends. The sound's name is written above the bar (it is the text of the bar's first beat; a text you wrote there stays, and then the name is not shown). Choose
  **Back to the track's sound** on a bar with a change to take off every change of that bar, on whatever beat it stands, and the later marks that only repeat the last one. The first bar has the track's own sound (use **Sound…** in the track's menu; changes on later beats of it can be taken off here), and a drum track has none.
  One undo step. Both a .gp and a .mid file keep the change.
- **Selection to new song** saves the selected music (the selected tracks, from the first to the last selected bar, only the selected notes) as a
  new Guitar Pro song in the songs folder, called after the song's file with its bars (after its title while it has no file), for example "Song - bars 5-8.gp", and opens it in the Editor. The swing, the trill speeds, the keyswitch map, the pitch range and the colour of each track go along. A song that is already
  there is never replaced. The song you were working on does not change. The Demo does not save, so **Selection to new song** is refused there. A held (tied) note stays one note; when its first part is not
  selected, the selected part starts a new note. A repeat sign whose partner stays behind is taken off; a MIDI export of a selection does the same.

#### Generate

The generators write notes into the **selected bars** (they replace what is there in the selected voices); all but **Pattern library** and **Chord progression** can also write into a **New track** (**Write into**). A new
track copies the sound and the tuning of the selected guitar or bass track; from a drum track it is a new drum track. In a drum track a hit
is a drum sound (**Drum sound** (used in a drum track)). In a string track a hit is a note of the **Pitch of a hit**.

| Tool | Key | What it does |
|---|---|---|
| Pattern library… | **Ctrl+Shift+F9** | Inserts or saves a pattern. |
| Random pattern… | **Ctrl+Shift+F10** | Fills the bars with a random pattern. |
| Euclidean pattern… | **Ctrl+Shift+F11** | Fills the bars with a Euclidean rhythm. |
| Ostinato… | **Ctrl+Shift+F12** | Repeats a motif, moved to each chord. |
| Polymeter… | **Ctrl+F2** | Repeats a cycle of steps against the bar lines. |
| Polyrhythm… | **Ctrl+F3** | Writes two lines against each other with tuplets. |
| Chord progression… | **Ctrl+F5** | Writes a chord progression from Roman numerals. |

All of them (except the **Pattern library** itself) have **Saved patterns**: pick or type a name, then **Load**, **Save**,
**Rename…** or **Delete**. This keeps your settings under a name in the library; the buttons act at once, before OK.

- **Pattern library**: A melodic pattern needs a track with strings, a drum pattern a drum track. **Action** (**Insert the pattern**, **Save the selection as the pattern**, **Rename the pattern**, **Move the pattern to the folder** or **Delete the pattern**), **Pattern name** (a list of the saved
  patterns; type a new name to save), **Folder** (for a save or a move), **New name** (for a rename), **Search the library** (the sentence under the settings lists the patterns that match) and **Root note**
  (with **Scale**: a melodic pattern is moved into the song's key, or a key you choose, step by step; a drum
  pattern stays as it is). **Scale** starts on **Song key**; with **Song key** in both rows, a pattern saved as the relative major of a minor song goes in unchanged. **Insert the pattern** writes the pattern at the selection, note by note. **Save the selection as the pattern** keeps the selected notes of one track and voice, over one bar or several, with their loudness marks, exact velocities, ghost notes, accents, muted notes, palm mute, let ring, staccato and drum sounds; the pattern also keeps strings and frets where the track has the same strings; the sentence after saving names what it left out (bends, slides, hammer-ons, harmonics, trills and vibrato). A pattern can last as long as 16 bars of 4/4. Triplets and other tuplets are kept when all their notes and rests are selected. The patterns that come
  with ScoreShaper can be inserted but not changed. Only an insert changes the song. The dialog always opens on **Insert the pattern**, **Delete the pattern** asks first (a delete cannot be undone), and **Repeat last tool** never repeats a save, rename, move or delete.
- **Random pattern**: **Step length** (1/4 to 1/32), **Density (%)**, **Longest note (steps)**, **Lowest
  note**, **Highest note**, **Notes allowed** (scale notes, chord tones of each bar's chord, or any note), **Scale**, **Root note**, **Custom notes**, **Chords for chord tones**
  (such as `Am F C G`; empty uses the song's chord names, and a name holds until the next one; a bar still without a chord takes notes of the scale) and the **Random pattern number**. Without the **Chords** tick of **Follow the maps** a bar with several chord names follows the first one. It works on string tracks only. A pitch the track cannot play is never chosen. With chord tones the sentence under the settings names the chords, and Roman numerals count from the song's scale.
- **Euclidean pattern**: **Hits**, **Steps**, **Rotation** (steps later; negative = earlier) and **Step length**. The hits are spread as evenly as
  possible over the steps, for example 3 hits in 8 steps is x..x..x., and the pattern starts again at every bar (a bar shorter than the steps ends it early, a longer one repeats it). Each hit is a note of one step, each miss a rest. For a pattern that runs on across the bar lines, use **Polymeter**. With **Follow the maps** each hit goes to the nearest note of the chord at its place, or of the scale there; **Polymeter** and **Polyrhythm** do the same.
- **Ostinato**: **Motif** (**First selected bar** or **Pattern from the library**, with **Motif pattern**), **Scale**, **Root note**, **Custom
  notes** and **Chords** (names such as `Am F C G` or Roman numerals such as `I V vi IV`; empty = the chord names of the song). The whole first bar is the motif, also when you selected only some of its notes; for a shorter motif, save it with **Save the selection as the pattern** and take it from the library. The motif repeats over the bars and in each bar moves up or down the scale to the root of that bar's chord. A bar without a chord takes the one before. Without the **Chords** tick of **Follow the maps** a bar with several chord names follows the first one. Roman numerals that you add count from the chosen **Scale** and **Root note**.
- **Polymeter**: **Cycle length (steps)**, **Step length**, **Cycle comes from** (**Euclidean rhythm** with **Hits** and **Rotation**, **Random rhythm** with
  **Density** and the **Random pattern number**, or the **First selected bar**, which brings its own notes, so **Pitch of a hit** and **Drum sound** are shown only for the other two) and **Write into** (**One track**, or **Two tracks** with the cycle on a new track and the old bars kept). The cycle
  repeats without regard to the bar lines, so it shifts against the bar: a cycle of 5 steps in 4/4 comes back to the bar's start only after five bars.
- **Polyrhythm**: **Line A notes in the span**, **Line B notes in the span** and **Span** (**One beat** or **One bar**; a beat is a dotted quarter in 6/8, 9/8 and 12/8), so 3 against 2 is a triplet over two
  notes. **Write into** (**Line A only**, **Line B only**, **Both lines: two voices of the track** or **Both lines: line B on a new track**) and the pitches or drum sounds of each line. A line that is not a written note value is written as tuplets
  (3 in 2, 2 in 3, 5, 6 or 7 in 4, 9 in 8, else a ratio of **Other tuplet…**, such as 5 in 3); a ratio no tuplet can write is refused.
- **Chord progression**: **Chords** (Roman numerals such as `I-vi-IV-V`, or chord names; chord names work in every scale, numerals need a scale of seven notes), **Scale**, **Root note**, **Custom notes**, **Chords per
  bar** (they must divide the bar), **Rhythm of each chord** (**Held**, **Each beat** or **Each half beat**), **Voicing**, **Root octave** and **Write above the chord** (as in **Chord builder**).
  The list repeats as the bars need. It needs a track with strings; a piano track is refused. The names are written with flats when a chosen chord has a flat in its name, with sharps when one has a sharp, else as the chosen scale (or, with **Song key** as root, the song) spells them. A held chord that is longer than one written note value (a bar of 5/4) is written as tied notes. A beat is a dotted quarter in 6/8, 9/8 and 12/8. With **Follow the maps** the numerals count in the scale of the song at the place of each chord.

The **Chords** of these tools are rows, one per chord: the root (a note name, or a Roman numeral such as **IV** or **bVII**
in the key), the kind (Major, Minor 7 ...), an added note (such as 9), the inversion and a slash bass. A numeral counts from the scale, so in a minor
key **VI**, **III** and **VII** need no **b** (in A minor they are F, C and G); a **b** takes one semitone off the scale's own note (**bVI** is E there, and
the sentence under the settings of **Ostinato** and **Random pattern** says so). A scale without seven notes counts as major, or as natural minor in a minor
song. Numerals that stand above the beats are read by these two tools in the key of the song: for a progression written in another key or scale, add the
chords there or write chord names. **+ Chord** adds
a row, **x** takes one off, and **Chords that fit…** lists the chords whose notes are all in the chosen scale; pick
one to add it. Where a bar may have no chord, the root list starts with **-**.

#### Strings and tuning

These tools change the track under the cursor and need only an open song; **Refret selected notes…** needs selected notes.

| Tool | Key | What it does |
|---|---|---|
| Tuning… | **Ctrl+F7** | Changes the strings and tuning. |
| Pitch range… | **Ctrl+F8** | Sets the lowest and highest note of the track. |
| Keyswitch… | **Ctrl+F10** | Adds keyswitch notes from a technique map. |
| Refret selected notes… | no key | Moves the selected notes to other strings and frets, same pitch. |
| Apply technique over range… | no key | Turns let ring or palm mute on or off for chosen strings and bars. |
| Tuner… | no key | Shows the note and cents the microphone hears, and plays each string's note. |

- **Tuning**: **Strings** (**As now**, or 3 to 10), **Add or remove strings at** (**Low end** or **High end**), **Tuning** (a note and an octave per string,
  lowest string first; **+** adds a string a fourth higher, **-** takes the last off; none = as now) and **Existing notes** (**Keep the sound** or **Keep the frets**, as in the tuning window under **Details**). **Saved tunings** keeps your own tunings next to the built-in ones:
  **Load** puts a tuning's notes in **Tuning**, **Save** keeps the notes chosen there, **Rename…** and **Delete** act at once. If a note would fit no string, the notes that do not fit are listed and nothing changes.
  The window always opens with **As now** and no notes, and the sentence under the settings names the tuning of the track you are in; the end and **Existing notes** stay as you last had them.
- **Pitch range**: **Range** (**Set the range** with **Lowest note** and **Highest note**, opening with the range the cursor's track has now, which the sentence under the settings also names after **Now:**, or **Use the instrument's default**). Notes
  **outside the range are drawn red**, and an edit that leaves notes outside it shows a warning that lists them. The song is not changed by the range; the
  red only tells you that an instrument cannot play the note. A harmonic is judged by the fretted note, not by its higher sound (a range you type yourself judges the sound). A drum track has no range.
- **Refret selected notes**: **Highest string to use** and **Lowest string to use** (string 1 is the highest, as Guitar Pro numbers them) and **Lowest fret** and **Highest fret**. The selected notes keep their
  sounding pitch and get a new string and fret inside that range and area, picked as ScoreShaper picks them for a chord (the notes of a beat on different strings, near one hand position). A beat moves only when all its
  selected notes fit; otherwise its notes stay where they are, as do tied notes, harmonics and notes of a track without strings, and the message says how many notes stayed. A chord with a held note or a harmonic moves only when it stays playable. When no note can move, nothing changes and a sentence says so. Notes that ring on (**Let ring**) keep their own strings where that is possible; a sentence says how many now stop earlier. Every moved
  note is checked to sound exactly as before. One undo step. Notes joined by a hammer-on, pull-off or slide get one string; where no string holds them, Refret leaves them, and a move by semitones says how many joins were lost.
- **Apply technique over range**: **Technique** (**Palm mute** or **Let ring**), **Turn it** (**On** or **Off**, nothing in between: palm mute has no strength), **From bar** and **To bar** (the window opens on the selected bars, else the cursor's bar to the end of the song) and
  **Highest string to use** and **Lowest string to use**. It sets or clears the technique on every note of the cursor's track on those strings in those bars, in all voices; a beat that cannot take it is skipped and named, and a range with no notes, or a track without strings, is refused. It is the same
  mark as the piano roll's **Palm mute** and **Let ring** and one undo step.
- **Tuner…** (**Tools** menu, **Strings and tuning** group; no key) opens a window that stays open while you tune. It listens to the recording device chosen in Windows (on an audio interface with several inputs it starts with input 1 and moves to another one that is clearly louder) and shows the **note** it hears, the **cents** (a hundredth of a semitone) and a **needle bar** from -50 to +50. The needle and the note turn **green within 5 cents**, and the words beside the cents say "in tune", "too low, tighten the string" or "too high, loosen the string". The needle stops at its ends; the words hold the whole distance. **Strings of this track** compares the sound with the nearest string of the track under the cursor (from its tuning, without the capo) and names it with its number ("E2, string 6"). More than half a semitone off it, the window names the note it heard and the nearest string, with no advice to turn a peg: click the button of the string you are tuning, and the distance in semitones and the direction are measured from that string (click it again, or choose a mode, to go back); **Free tuning** compares it with the nearest note, whatever it is (a track without strings starts in Free tuning). The row **Hear a string** has a button for each string, lowest first: it plays that note with the track's sound at A4 = 440 Hz (the pitch is fixed), aims the tuner at that string and stays marked. No reading is shown while the note sounds. A song that plays is paused when the window opens; while you record, stop the recording first. The tuner finds steady notes from 20 to 1200 Hz, so play one string at a time; a string tuned lower than that is named under the buttons as one it cannot hear. A screen reader says the note and whether it is too low, too high or in tune, once the reading has held for about a second and has changed; wear headphones, because the microphone also hears the speech. If there is no microphone, or Windows does not let ScoreShaper use it, the window says **No microphone** and tells you the Windows setting to change (**Settings**, **Privacy & security**, **Microphone**); for a microphone that is missing or cannot be opened it does not try again by itself, and the string buttons still work. If the microphone sends only silence for two seconds from the start, for example because it is muted, a line says to check that and the Windows setting, and the tuner goes on listening. Nothing in the song changes and there is no undo step.
- **Keyswitch**: **Action** (**Add keyswitches**, **Remove keyswitches** or **Only set the track's map**), **Map** (a row per technique: tick it and pick its keyswitch note and octave; none ticked = the track's map; a track with a map of its own opens with it and its lead time, another one with the last map used; tick **Normal** too, so that a note without any of the techniques takes the instrument back to its usual sound), **Lead time (ticks)** (before
  the note; 960 ticks = a quarter note) and **Saved maps** (a map is saved under its **Saved map name**; **Load** puts a map and its lead time in the rows; **Save**, **Rename…** and **Delete** act at once). A keyswitch is a MIDI note played just before a note to pick a sound of a sample library. On the very first note of the song there is no time before it, so the keyswitch starts together with the note; an empty bar in front gives it time. It plays in a MIDI file and when you drag.

#### What a Guitar Pro save keeps

Many tools write **exact MIDI values** for a note: its velocity, a small timing shift, how long it sounds, a pitch-wheel curve, a
keyswitch. A **MIDI** file (**.mid**) keeps every one of them exactly, and so does a drag into your music program. They also stay in the
Editor while the song is open. A MIDI file you open keeps the velocity, the timing shift, how long a note sounds and the
pitch-wheel curve; a keyswitch in it is read as an ordinary low note, because a MIDI file does not mark it. **Guitar Pro** has no place for them, so a Guitar Pro save
(**.gp**) rounds them to the nearest notation and shows **one warning** that says what was rounded and how many notes:

- **Velocity** becomes the nearest dynamic (ppp to fff). A beat has one dynamic for all its notes, and the loudest note of the beat
  decides it; when fewer than half of the notes have a velocity of their own, the written dynamic stays. Held notes and rests
  behind such a beat get the same dynamic. A dynamic you put on notes with an exact velocity is replaced in the **.gp** file,
  and the warning names the bars; **Clear exact playback** on these notes keeps your mark.
- **Timing shifts** (Humanize, Quantize, Randomize, Swing) are dropped.
- A **sound length** longer than the written note becomes Let ring; a shorter one is dropped.
- A **pitch-wheel curve** becomes the nearest bend, or a vibrato when it swings both ways (a vibrato on a bent note keeps the bend too). A bend keeps its start, its highest point and its end, so a curve with more points becomes simpler. **A curve that only goes down (below the note) is dropped.**
- A **keyswitch** is dropped. (A technique mark such as palm mute stays.)
- **Swing** becomes the nearest triplet-feel mark of the bar (straight, triplet or dotted).
- A **bend in the fast style** comes back as a normal bend, and a **drum roll in the buzz style** as a normal roll.
- A **loudness** softer than ppp or louder than fff becomes ppp or fff; an accent mark such as sf, sfz or fp counts for its own note, which becomes f (sfp: p). A **tremolo** or roll with other than 1, 2 or 3 strokes gets 3. This also holds for a run and for the copies made inside the app.
- **Text on an empty beat**, and a **chord name on an empty beat or on a chord box with no fret**, are left out (the warning names the bars). Text and chord names on a beat with notes or a written rest are kept.
- A **jump** that cannot be played (see **Song structure and information** under **Tracks, bars and repeats**) refuses the save; a broken jump the song already had when you opened it only adds a line to the warning.
- **Volume and pan changes** inside a song (a solo that gets louder, a fade-in) are left out, and the warning says on how many tracks. A change on the very first beat is kept as the track's own volume or pan.

A **trill** keeps its mark, its second note and its speed (1/8, 1/16, 1/32 or 1/64).

A file **made in Guitar Pro** can hold things the Editor does not show, and a save cannot keep them: Guitar Pro's own realistic
**sounds** and **effects** (the tracks then play with MIDI sounds), **volume and pan changes** along the song, an **audio track** that
is switched off or is not stored in the file (and the pitch change and volume of one that is stored), **page and style settings** (such as paper direction, staff size, margins and fonts), a **partial capo**, **tapping on only some notes of a chord** (a save taps the whole chord), and
**slides, hammer-ons and pull-offs** to a note after the first beat of the next bar. **Slides, hammer-ons and pull-offs** go only to a note in the same bar or on the first beat of the next bar; others in a song you open are left out. Before it saves over such a file, ScoreShaper
names what is in it and suggests **Save as a new song**, which leaves your file as it is. A save under a new name says the same
behind the saved line.

Every Guitar Pro save is also opened again and compared with the song for every mark the Editor shows (bends, harmonics, slides, drum sounds, song info,
section markers, chords, lyrics and the rest). If the file would lose a mark, nothing is saved and one sentence names the mark and the bar.

**Clear exact playback** (**Tools**, **Timing**) takes the exact start shift, sound length and velocity off the selected notes again, so they play on the written grid.

Your open song keeps the exact values after a Guitar Pro save, so you can still save a MIDI file with them. Two more limits of
the MIDI file: a pitch wheel works on a whole channel, so notes that sound together on a track bend together; and the notes
that continue a tie carry no values of their own. A negative timing shift on the very first note of a song starts it at zero.

### Play

While the song plays, a right-click menu, a box of **Details** you type in, and a tool's window work on the place they were opened for: the cursor waits there until they are closed, and the music goes on following the sound.

While a song plays in the Editor and you can see it, the screen stays on.
**Play** (**Space**) plays from the cursor and pauses again; **Shift+Space** or **Stop** stops and goes back to where playing
began; when you paused and then moved the cursor to another place, the cursor stays there. After a pause the keys work at the place where the music stopped: a single clicked note or rest elsewhere in the score is no longer selected, a marked passage stays marked. The play row has icons like the Now playing bar of the Start area: **Play** or **Pause**, **Stop**, **Previous bar** and **Next bar**, then **Loop**, **Metronome**, **Count-in** and the speed list (50 to 150% in tens, and 85%). **Start of song**, **Previous beat**, **Next beat** and **End of song** are in the **View** menu and on their keys; **Ctrl+Page
up** and **Ctrl+Page down** go a bar back or forward. **End of song** and **Ctrl+End** both go to the last beat of the song. It plays with the sound chosen under **All settings > Sound** (ScoreShaper's own sound at first), a quick
preview. **Follow** scrolls with the play line again after you scrolled away; while nothing plays, it shows the cursor again. Under **More actions** (the three-dot button, and in the **Play** menu) four switches are **Play line as a bar**, **Hear notes while entering them**,
**Mute hidden tracks** (silence the tracks you hide) and **Play repeats**. **Play repeats** is on at first and is remembered: the song plays its repeats and endings as written. Switch it off and the song plays straight through, each bar once, with no repeats and no jumps; the sound starts again from the play line at once if it was playing. It changes what you hear and what Export as audio makes; the song itself and a saved or exported Guitar Pro, MIDI or MusicXML file keep their repeats. A change to the song stops the sound.

**Loop these bars** (the **Play** menu and the right-click menu of the score, no key) loops the selected bars, or the bar of the cursor when nothing is selected, and switches **Loop** on; **Clear the loop** switches it off. There is one loop for the score and the piano roll: the roll's ruler flags, **Loop selection** and the loop here are the same loop, and it lasts until you close the song. **Loop** (**F9**) plays it again and again. The loop, **Play selection** and an export of selected bars play only the chosen bars; where endings or jumps mean the song never plays them one after the other, a sentence says so (choose other bars, or switch **Play repeats** off). a repeat inside the loop is played as written, so a loop over bars that repeat plays each time round, and rests at its end are played out before it goes round. A thin band in the accent colour over the bar numbers shows the loop from its first bar to its last (the tip of the band names them). Click the band and press **Esc** right away (any other key lets the band go), or choose **Clear the loop** in the **Play** menu or the right-click menu, to take it away. The count-in only comes before the first time round. Switching **Loop** off while the music plays lets it go on after the last bar of the loop; a marked passage or a stretch of the piano roll's ruler stops at its end. A change made while the song plays starts the sound again without a count-in. When bars are inserted, deleted or get another length, the loop stays on the same music; it ends only when all its bars are deleted.

**Speed trainer…** (the **Play** menu, no key) opens a small window for the top speed (100 at first, 50 to 150, remembered). **Start** then loops the loop (or the selection of more than one beat, in the piano roll also the time selection, or the whole song) from its start at the speed shown in the speed list, and each time round is 5% faster, up to the top speed, where the loop goes on. The top speed must be above the speed in the speed list. The status line says each new speed. The count-in comes only before the first time round. Choosing a speed by hand, or any other play, ends the trainer.

Right of the play row a small text reads the place of the play line, for example **Bar 12 beat 3  1:42**: the bar, the beat and the time that has gone at the speed you chose (at 50% the time runs twice as long as the song's own time). While nothing plays it shows the cursor's bar and beat. In the score the tempo of that bar (**120 BPM**) shows next to it. The time follows the speed list; the tempo is the song's own, as written, also when you play slower or faster.

**Record** (the **Play** menu, no key) plays from the cursor and records what you play on a MIDI keyboard into the active track; the notes appear after **Stop** (see **MIDI keyboard in the score**).

**Add audio file…** (the **Play** menu, no key; also a WAV, MP3, FLAC or M4A file dropped on the Editor) lets a song play along with a recording, for example the band you practise with. A small window asks **Audio start**: the seconds after the start of bar 1 at which the file begins. Type 0 when the recording starts together with the song; a minus number leaves out the first seconds of the recording (-2 when it has two seconds of talk before the music), and a plus number makes it start later (from -10800, three hours into the recording, to 600). A comma or a point both work for the decimals (1.5 or 1,5). A recording that is already inside a Guitar Pro 8 song (its audio track) is not played, and split parts do not hold it: to play along with it, add the recording's own file with **Add audio file…**. One start time counts for the whole song: bars inserted or deleted in the middle of the song cannot be matched, and the recording does not move with them. ScoreShaper never puts the added audio into the song file: it remembers the file and the start for the song's file in the settings, so the song plays with it again the next time you open it. A song that is not saved yet does not remember it. If the audio file has moved or was deleted, the song opens and plays without it, and the status line says the audio file was not found; choose **Add audio file…** to pick it again. A file that cannot be read gives a sentence and the song plays without it; a recording added before stays. Of a file with more than two channels, channel 1 plays on the left, channel 2 on the right and all others on both sides. While an audio file is added, a thin waveform strip shows under the overview strip, with the same bar columns (a repeated bar shows its first round), and an **Audio** card shows at the end of the track strip: the file's name (a click opens **Audio start** again), **M** (mute), its volume slider (shown with the mixer, **View**, **Mixer**) and **Remove**, which takes the audio away from the song and leaves the file where it is. The same file added again while the song stays open is offered the start it had. Mute and the volume last until the song is closed. The strip and the card show only while an audio file is added. The audio starts after the count-in, together with the first note, and plays at 100% only: the speed list is off (its tooltip says so, and so do **Slower**, **Faster** and **Speed trainer…**) until you remove the audio. With **Loop**, the audio plays the loop's time range, going round with the notes. The audio follows the time of the song as it plays, so with repeats on (**Play repeats**) it runs on through them; switch **Play repeats** off for a recording that has no repeats. The audio plays on its own output beside the song's sound, so **Stop**, **Pause**, closing the song and **Stop all sound** stop it too. Each play adds a line about the audio to sound.log (the delay of each sound and how much of the audio's very start its own delay cut off, a few milliseconds at most), which shows whether the two stay together. The Demo plays along with audio too. A very long file takes memory (about 10 MB for each minute), and a recording may be as long as fits in a quarter of the memory of the PC. The added audio file is not in the sound file that **Export as audio…** makes. If the PC goes to sleep while a song plays or records, playing stops at the place it had reached, and a recording ends there.

**Play selection** (**Ctrl+Space**) plays only the selected notes. **Loop** (**F9**) plays again and again: the selection
when you play it, else the whole song. A note that is held into the start of the loop, or of the bars you export as audio, is struck there, in every round; a note held for less than a sixteenth, a note that only rings on and a drum are not. **Metronome** (**F12**) clicks every beat, **Count-in** (**F11**) clicks one bar
(or two, see **Count-in length** below) before the music, on the song's own beats even when you start in the middle of a bar; a song that starts with a pickup bar counts in one full bar of the pickup's own time signature; a first bar that is not marked as a pickup, is half as long as the second or less and is shorter than three quarter notes is counted in with bars of the second bar's time signature (not when the song comes back to the first bar's time signature later). A pickup counts as the end of its bar, so the high click comes on beat 1 behind it. The metronome follows a tempo change or a fermata inside a bar; the count-in is even, with the tempo and time signature of the bar where playing starts. In 6/8, 9/8 and 12/8 the metronome clicks every eighth note, while the counter counts dotted quarters. A small dot next to **Count-in** lights on every beat of the metronome and the count-in, brighter on the first beat of a bar. It shows while **Metronome** or **Count-in** is on (it has no switch of its own), it keeps going when **Metronome volume** is **Off**, and it changes colour without fading. The speed list plays at 50 to 150% of the song's tempo (**Ctrl+Shift+Page Down** slower,
**Ctrl+Shift+Page Up** faster). The Play menu has the same lines; the Editor remembers them. When the play line runs ahead
of the sound you hear (wireless headphones, some sound cards), choose a delay under **More**, **Play line later** (**No delay**, **25 ms later**, and so on). The **Play** menu has this list and the three that follow too. Under **More**, **Metronome volume** (**Off**, **25%** to **100%**) sets how loud the metronome and the count-in click. **Metronome sound** (**Click** or **Claves**) sets what the clicks sound like, and **Count-in length** (**1 bar** or **2 bars**) how long the count-in is; a change of the sound is heard at once, a change of the length from the next **Play**. Neither is written into a saved song, and neither has a key. Each play
adds a line to sound.log in the logs folder: how many notes were played and how many came too late on a busy PC.

### Save, rename and delete

- **Save** (**Ctrl+S**) writes the song to its file as Guitar Pro (`.gp`) or MIDI (`.mid`). It changes only the file you opened: after you correct a part, **Play** and dragging on the Start page use your corrected `.gp` file, but the files of the practice speeds keep the old music until the part is made again. If the file is already there,
  ScoreShaper asks first and the old version goes to the Recycle Bin. If another program or computer saved the file after you opened it, the question says so and suggests **Save as a new song**; a file that is gone from its folder is asked about too. A new song, or a song of another kind, asks for a name, and the message then names the folder. The old file of another kind stays and counts as a song until you delete it.
  **More** has **Save as…** (go on with the new file) and **Save a copy…** (keep working on this song). A MIDI file
  always has its repeats written out, so every pass is in the file. Some score tools write exact MIDI values (velocity, timing, sound
  length, bends, keyswitches) that a Guitar Pro file cannot hold: a Guitar Pro save rounds them and warns once (see **What a Guitar Pro save keeps**). Every saved file is opened again and checked before it
  replaces the old one.
  A MIDI file keeps no section names, chord names or diagrams, lyrics, texts, fingerings, marks that are only written (palm mute,
  let ring, dead and ghost notes, hammer-ons and pull-offs, slap, pop and tapping) and no string and fret choices. A save as MIDI
  names which of these the song has, with how many (string and fret choices are not counted).
- **Rename file…** (**F2**) changes the name of the song's file and keeps its ending. If a song already has that name, ScoreShaper
  asks before it replaces it. **Delete song…** moves the song's file to the Recycle Bin. Both ask first, and both work on the open
  song and on a song picked in the files panel. A drive that has no Recycle Bin (a network drive, a USB stick) says so in the
  question, and the button then reads **Delete for good**. The song's parts, track colours, pitch ranges and added audio file
  follow a rename made here and are forgotten after a delete.
- Leaving a song with unsaved changes (another song, **New**, closing ScoreShaper) asks whether to save them. Going to **Start** or **Audio** asks nothing: the song stays open.
- A song opened straight from a phone or out of a zip program is a **Temporary copy** (the line above the music says so). **Save** asks for a folder to keep it in, and it joins **Recent** only once it is saved.
- **Backups**: a song with unsaved changes is copied every 5 minutes (**All settings** > **Songs and files** > **Minutes between backups**,
  1 to 30). The last 3 copies of each song are kept in `%LocalAppData%\ScoreShaper\Backups`. If ScoreShaper closes without
  saving, it offers to **Restore** the changes the next time it starts, or to **Discard** the copy. **Cancel** keeps the copy: closing that song
  again without saving removes only the copies made or restored since ScoreShaper started, so the kept one is offered at the next start. A song
  that is saved or deleted loses its copies, and a renamed song keeps them under its new name. When a copy cannot be written, the message line
  says so once.
- **Demo**: the Demo Editor opens, edits and plays songs, but it does not save, export or print, never renames or deletes a song, and it keeps no
  backups. Closing a song there says that the changes are lost. The full version saves.

### All the keys

These keys work in ScoreShaper; the Editor's keys follow. Mouse and menu entries that have a key show it too. This list comes
from the same table the program uses.

**Score keys follow Guitar Pro 8.** The keys for moving, note lengths, files, copy and paste, zoom and Play follow Guitar Pro 8, so a Guitar Pro player finds them where they expect them. The ones you most need to know:

- **+** makes the note shorter and **-** makes it longer (the other way round than before), **Ctrl+.** is a double dot, and **Ctrl+Up** and **Ctrl+Down** go to the previous and next track (the octave keys are now **Ctrl+Shift+Up** and **Ctrl+Shift+Down**).
- The letters **A** to **G** write notes only on a track without strings, such as a piano. On a guitar or bass track press **Tab** to go to the staff, move the cursor with **Up** and **Down**, then press **Enter**; or stay on the tab and press a number to write that fret.
- **F4** runs **Check bar lengths** and **Ctrl+F4** is **Keep note**; **F9** is **Loop**; **Ctrl+M** opens **Tempo**; **Alt+Enter** is full screen; **Ctrl+Shift+B** shows the mixer; **Shift+Up** and **Shift+Down** change the velocity; **B** opens the **Bend** window; **Delete** deletes and **Backspace** does nothing.
- A few keys stay as they were because they would clash: the voices on **Ctrl+Alt+1** to **Ctrl+Alt+4**, **P** for palm mute, **Ctrl+P** for print, **Alt+Insert** for **Insert bars after**.

**Different from Guitar Pro.** These keys do something else here than in Guitar Pro 8:

- **H** halves and **Shift+H** doubles the length of the selected notes, **S** splits a note and **T** makes a triplet. Guitar Pro's hammer-on, legato slide and text are **Hammer-on/pull-off**, **Legato slide** and **Text** in the **Note** menu.
- **Insert** switches Insert mode; **Insert bar** is **Ctrl+Insert**.
- **Shift+Delete** clears the bar, **End** goes to the end of the bar, **Ctrl+R** is the repeat of the bar and **Ctrl+Space** plays the selection.
- **F2** renames the song, **F3** switches between score and piano roll, **F6** moves to the next part of the Editor, **F7** is the selection mode, **F8** the next unsure note, **F11** the count-in and **Ctrl+F9** accepts all unsure notes.
- **Ctrl+Shift+C** saves a copy and **Ctrl+Shift+D** shows the details panel.
- **Ctrl+1**, **Ctrl+2** and **Ctrl+3** are **Start**, **Editor** and **Audio**, and **Ctrl+4** is **Fill with rests** (Guitar Pro's voices are here on **Ctrl+Alt+1** to **Ctrl+Alt+4**).
- **Ctrl+M** opens **Tempo**, **Shift+Up** and **Shift+Down** change the velocity, **Ctrl+Shift+U** is **Retrograde inversion**, **Ctrl+Shift+V** **Half/double time**, **Ctrl+Shift+W** **Chord builder** and **Ctrl+Shift+X** **Harmonize**.

To have **H** and **S** as in Guitar Pro, open **All settings**, **Editor keys**: first give the action that has the letter another key.

You can also choose your own key for any score action: open **All settings** (**Ctrl+,**), **Editor keys**, find the action, press **Change**, then the key you want (**Esc** cancels). A key another action has is refused with its name, and **Reset** or **Reset all** gives the standard keys back. When a key does nothing, Windows may use it itself, most often **Ctrl+Shift+0** (**Quantize**) on a PC with two keyboard languages; choose another key for the tool there, or run it from the **Tools** menu.

A key that could never work is refused too, with the reason: **A** to **G** (with or without **Shift**), which write notes; **F6** and **Shift+F6**, which move between the parts of the Editor; **Alt** with the letter of a menu; **Alt** without **Ctrl** for an action that works in the music; and for an action of the piano roll anything but a plain key or **Shift** and a key. An action's own standard key can always be typed again.

<!-- keys:start -->
**Everywhere**

| Key | What it does |
|---|---|
| `F1` | Help |
| `Ctrl+,` | All settings |
| `Ctrl+1` | Start |
| `Ctrl+2` | Editor |
| `Ctrl+3` | Audio |
| `Ctrl+F1` | This list (Ctrl+/ works too) |

**Start and results**

| Key | What it does |
|---|---|
| `F5` | Preview |
| `Ctrl+Enter` | Process |
| `Space` | Play or pause a part; open or close a song |
| `Enter` | Open in the Editor |
| `Ctrl+C` | Copy as MIDI |
| `Ctrl+F` | Find a song or part |
| `Right` | Show the parts of a song (a song row of the results table) |
| `Left` | Hide the parts of a song; on a part, go back to its song row |
| `Left / Right` | Move the play line one beat (click the notes strip first) |
| `Shift+Left / Shift+Right` | Mark bars from the play line (click the notes strip first) |
| `Esc` | Clear the marked bars (click the notes strip first) |

#### In the Editor

**Notes**

| Key | What it does |
|---|---|
| `0-9` | Fret on the string |
| `Ctrl+Alt+1-4` | Choose the voice typing goes to (voice 1 to 4) |
| `Enter` | Note at the cursor's line or space on the staff |
| `+` | Shorter note |
| `-` | Longer note |
| `R` | Rest |
| `.` | Dot |
| `T` | Triplet |
| `L` | Tie |
| `S` | Split the note into two of half the length |
| `J` | Join the notes in a row into one; the piano roll's twin is Join notes |
| `H` | Halve the length of every selected note |
| `Shift+H` | Double the length of every selected note |
| `Ctrl+.` | Double dot |
| `Shift+5` | Quintuplet: five in the time of four |
| `Shift+6` | Sextuplet: six in the time of four |
| `Shift+7` | Septuplet: seven in the time of four |
| `Insert` | Insert mode on or off |
| `Ctrl+9` | Write the note with a sharp |
| `Ctrl+7` | Write the note with a flat |
| `Ctrl+8` | Write the note with a natural |
| `Ctrl+Shift+A` | Write the note as the key says |
| `A-G` | Note on the staff, as the staff shows it, on a track without strings such as piano |

**Move**

| Key | What it does |
|---|---|
| `Left` | Previous beat |
| `Right` | Next beat |
| `Up` | String up, or higher note on the staff |
| `Down` | String down, or lower note on the staff |
| `Ctrl+Shift+Up` | An octave higher on the staff |
| `Ctrl+Shift+Down` | An octave lower on the staff |
| `Tab` | Typing goes to the tab or the staff |
| `Shift+Tab` | Typing goes to the tab or the staff |
| `Home` | Start of the bar |
| `End` | End of the bar |
| `Ctrl+Home` | Start of song |
| `Ctrl+End` | End of song |
| `Page Up` | Page up |
| `Page Down` | Page down |
| `Ctrl+G` | Go to a bar, or to a section by its letter or name |
| `Ctrl+Alt+Left` | Go to the previous section marker |
| `Ctrl+Alt+Right` | Go to the next section marker |
| `F6` | To the next part: files, toolbar, notices and check bar, music, piano roll, song overview, fretboard, percussion, track strip, status line, details panel |
| `Shift+F6` | To the part before |

**Track**

| Key | What it does |
|---|---|
| `Ctrl+Up` | Previous track |
| `Ctrl+Down` | Next track |
| `Ctrl+Shift+Insert` | Add a track |

**Select**

| Key | What it does |
|---|---|
| `Shift+Left` | Select more to the left |
| `Shift+Right` | Select more to the right |
| `Ctrl+A` | Select the whole song |
| `Esc` | Clear the selection and close the hint |
| `F7` | Selection mode: New, Add or Subtract |

**Edit**

| Key | What it does |
|---|---|
| `Ctrl+Z` | Undo |
| `Ctrl+Y` | Redo |
| `Ctrl+Shift+Z` | Redo, as Ctrl+Y does |
| `Ctrl+C` | Copy |
| `Ctrl+X` | Cut |
| `Ctrl+V` | Paste |
| `Delete` | Delete the note or the selection |
| `Menu key` | Menu of the selected item |
| `Shift+F10` | Menu of the selected item |

**File**

| Key | What it does |
|---|---|
| `Ctrl+O` | Open a song |
| `Ctrl+S` | Save the song |
| `Ctrl+N` | New song |
| `Ctrl+Shift+S` | Save as a new file |
| `Ctrl+Shift+C` | Save a copy |
| `F2` | Rename the open song, or the song picked in the files panel |
| `Ctrl+Shift+Delete` | Delete the open song (asks first) |
| `Ctrl+Shift+E` | Show the song in its folder |
| `Ctrl+P` | Print the song |
| `Ctrl+W` | Close the song |

**Bar**

| Key | What it does |
|---|---|
| `Ctrl+B` | Select the bar |
| `Ctrl+Insert` | Insert a bar before this one |
| `Alt+Insert` | Insert bars after this one (asks how many) |
| `Ctrl+Delete` | Delete the bar or the selected bars |
| `Shift+Delete` | Clear the bar: one whole-bar rest |
| `Ctrl+E` | Ending of the bar (1. to 8.) |
| `Ctrl+T` | Time signature of the bar |
| `Ctrl+K` | Key of the bar |
| `Ctrl+R` | Repeat of the bar |
| `Ctrl+M` | Tempo: set the tempo of the bar in beats per minute (BPM), or take it off with Same as the bar before |

**View**

| Key | What it does |
|---|---|
| `Ctrl+Plus` | Zoom in |
| `Ctrl+Minus` | Zoom out |
| `Ctrl+L` | Page view or line view |
| `Ctrl+Shift+F` | Show or hide the files panel |
| `Ctrl+Shift+D` | Show or hide the details panel |
| `Alt+Enter` | Full screen on or off |
| `Ctrl+F6` | Show or hide the fretboard and keyboard |
| `Ctrl+0` | Show or hide the percussion pane |
| `Ctrl+Shift+B` | Show or hide the volume and pan sliders in the track strip |
| `F3` | Switch between the score and the piano roll |

**Play**

| Key | What it does |
|---|---|
| `Ctrl+J` | Follow the play line again |
| `Space` | Play from the cursor, or pause |
| `Shift+Space` | Stop playing |
| `Ctrl+Space` | Play the selection |
| `F9` | Loop on or off |
| `F12` | Metronome on or off |
| `F11` | Count-in on or off |
| `Ctrl+Shift+Page Down` | Play slower: the next lower speed of the speed list |
| `Ctrl+Shift+Page Up` | Play faster: the next higher speed of the speed list |
| `Ctrl+Page Up` | Previous bar |
| `Ctrl+Page Down` | Next bar |

**Check**

| Key | What it does |
|---|---|
| `F8` | Next unsure note |
| `Shift+F8` | Previous unsure note |
| `Ctrl+F4` | Keep note |
| `F4` | Check bar lengths: mark the bars that do not fill their time signature with a + or a - and list them, or switch the marks off |
| `Shift+F9` | Delete note |
| `Ctrl+F9` | Accept all unsure notes |

**Tools**

| Key | What it does |
|---|---|
| `Ctrl+Q` | Find a tool or a menu line by its name |
| `Ctrl+Shift+L` | Select with offset: select every Nth beat (opens set to Every Nth, Offset 0) |
| `Ctrl+I` | Invert selection: select the notes that are not selected |
| `Ctrl+Shift+P` | Select by pitch: select the notes above, below or between pitches |
| `Ctrl+Shift+H` | Select by criteria: select the notes that match your criteria |
| `Ctrl+Shift+O` | Select odd/even beats: select the notes on odd or even beats |
| `Ctrl+Shift+K` | Select with offset: select odd, even or every Nth beat after an offset |
| `Ctrl+Shift+M` | Remap to scale: remap the notes to another scale |
| `Ctrl+Shift+R` | Remap pitches: remap the notes' pitches by a table of rules |
| `Ctrl+Shift+T` | Transpose diatonically: move the notes up or down the scale |
| `Ctrl+Shift+J` | Transpose: move the notes up or down, higher or lower, by semitones and octaves |
| `Ctrl+Shift+I` | Mirror pitches: mirror the notes around a pitch; the piano roll's twin is Flip upside down |
| `Ctrl+Shift+Y` | Reverse pitch only: play the selected pitches backwards, rhythm kept |
| `Ctrl+Shift+G` | Retrograde: play the selected music backwards; the piano roll's twin is Reverse order |
| `Ctrl+Shift+U` | Retrograde inversion: mirror the notes around a pitch and play them backwards |
| `Ctrl+Shift+Q` | Rotate pitches: rotate the pitches over the rhythm |
| `Ctrl+Shift+W` | Chord builder: build chords on the selected beats; the piano roll's twin is Stamp: build chord |
| `Ctrl+Shift+X` | Harmonize: add harmony notes or chords to the selected notes |
| `Ctrl+Shift+4` | Change velocity: make the notes louder or softer |
| `Ctrl+Shift+5` | Set velocity: give the notes one velocity |
| `Shift+Up` | Increase velocity: make the notes louder by the Velocity step of All settings |
| `Shift+Down` | Decrease velocity: make the notes softer by the Velocity step of All settings |
| `Ctrl+Shift+6` | Velocity ramp: fade the notes from one velocity to another |
| `Ctrl+Shift+7` | Compress/expand velocity: squeeze or widen the range of the velocities |
| `Ctrl+Shift+8` | Humanize: make velocity, note starts and note ends slightly random (the quick version of Randomize) |
| `Ctrl+Shift+9` | Randomize: randomize length, velocity, timing or pitch |
| `Ctrl+Shift+F2` | Chord to arpeggio: turn the selected chords into arpeggios |
| `Ctrl+Shift+F3` | Chord to strum: strum the selected chords: brush, rhythm, string order |
| `Ctrl+Shift+F4` | To trill: turn the selected notes into trills; the piano roll's twin is Trill |
| `Ctrl+Shift+F5` | Convert to tremolo: turn the selected notes into tremolo picking, for the whole chord; the piano roll's twin is Tremolo picking |
| `Ctrl+F11` | Slides: add or remove slides on the selected notes |
| `Ctrl+Shift+0` | Quantize: move the notes onto a grid |
| `Ctrl+Shift+1` | Apply swing: swing the off-beat notes; the piano roll's twin is Groove and swing |
| `Ctrl+Shift+2` | Rhythmic displacement: shift the music inside the selection |
| `Ctrl+Shift+F7` | Bend and vibrato: bend or vibrato the notes with a pitch-wheel curve; the piano roll's twin is Vibrato settings |
| `Ctrl+Shift+F8` | Pitch bend ramp: fade the bend from one amount to another; the piano roll's twin is Ramp note |
| `Ctrl+Shift+V` | Half/double time: double or halve the lengths of the selection |
| `Shift+F2` | Map to subdivision: rewrite each note as one short note followed by rests |
| `Ctrl+Shift+F9` | Pattern library: insert or save a pattern from the library |
| `Ctrl+Shift+F10` | Random pattern: fill the selected bars with a random pattern |
| `Ctrl+Shift+F11` | Euclidean pattern: fill the selected bars with a Euclidean rhythm |
| `Ctrl+Shift+F12` | Ostinato: repeat a motif over the bars, moved to each chord |
| `Ctrl+F2` | Polymeter: repeat a cycle of steps against the bar lines |
| `Ctrl+F3` | Polyrhythm: write two lines against each other with tuplets |
| `Ctrl+F5` | Chord progression: write a chord progression from Roman numerals |
| `Ctrl+F7` | Tuning: change the strings and tuning of the track |
| `Ctrl+F8` | Pitch range: set the lowest and highest note of the track |
| `Ctrl+F10` | Keyswitch: add keyswitch notes from a technique map |
| `Shift+F3` | Change durations: set or scale how long the notes sound; the piano roll's twin is Fixed length percent |
| `Shift+F4` | Remove overlap: stop the notes from ringing past the next note; the piano roll's twin is Shorten overlaps |
| `Shift+F5` | Lengthen into gaps: make each note last until the next note; the piano roll's twin is Legato |
| `Ctrl+F12` | Close gaps: delete the rests and pull the music earlier |
| `Shift+F7` | Soloize: keep one note where notes sound together |
| `Shift+F11` | Split notes: cut the notes into shorter notes; the piano roll's twin is Split at grid |
| `Shift+F12` | Arrange into bars: lay the music out in the bars again |
| `Ctrl+4` | Fill with rests: fill the empty end of the bars with rests |
| `Ctrl+5` | Repeat selected: put copies of the selection straight after it; the piano roll's twin is Duplicate after |
| `Ctrl+6` | Repeat last tool: run the last tool again on the selection |
| `Ctrl+Shift+N` | New track: copy the selection into a new track |
| `Ctrl+Shift+3` | Selection to new song: save the selection as a new song (a part of this one) |
| `Ctrl+D` | Duplicate after: copy the selected notes right after themselves; the score's twin is Repeat selected |
| `P` | Palm mute: turn palm mute on or off for the selected notes |
| `Ctrl+U` | Let ring: turn let ring on or off for the selected notes |
| `Ctrl+H` | Dead note: turn the selected notes into dead (muted) notes, or back |
| `B` | Bend: give the selected notes a Guitar Pro bend: its kind and its height in tones, or a curve drawn on the bend graph (Guitar Pro's key; in the piano roll B stays the Brush tool) |
| `Ctrl+Shift+F1` | Ghost note: mark the selected notes as ghost notes (in brackets), or take the mark away |

#### In the piano roll (click the roll first)

**Piano roll**

| Key | What it does |
|---|---|
| `V` | Pencil tool |
| `E` | Select tool |
| `S` | Stamp tool: click to place a whole chord |
| `Enter` | Stamp tool: place the chord at the mouse (Esc cancels); any other tool: select the note at the cursor |
| `X` | Erase tool while the key is held; the tool you had comes back when you let go |
| `C` | Cut tool: click a note to split it, drag across notes to slice them (Ctrl on release deletes the part after the cut, Shift the part before) |
| `B` | Brush tool: drag across rows to paint notes of the grid step |
| `P` | Point tool: drag a point of a note's pitch curve (Shift snaps to semitones); double-click or Alt+click a note to add a point; right-click or double-click a point to delete it |
| `Z` | Zoom to fit: the selected notes, else all the notes of the voice you edit |
| `Up` | Selected notes a semitone higher (Ctrl+Up: an octave); with none selected, the cursor up |
| `Down` | Selected notes a semitone lower (Ctrl+Down: an octave); with none selected, the cursor down |
| `Left` | Selected notes one grid step earlier; with none selected, the cursor one beat back |
| `Right` | Selected notes one grid step later; with none selected, the cursor one beat on |
| `Shift+Left` | Selected notes one beat earlier; with none selected, scroll one bar back |
| `Shift+Right` | Selected notes one beat later; with none selected, scroll one bar on |
| `Page Up` | Scroll back by the width the roll shows |
| `Page Down` | Scroll on by the width the roll shows |
| `Delete` | Delete the selected notes |
| `Esc` | Cancel the drag, else clear the selection |
| `Insert` | Add a note of the current length at the cursor (on a tab: the open string) |
| `Q` | Quantize the selected notes with the Quantize settings |
| `Shift+Q` | Quantize settings: open the Quantize tool with its settings |
| `G` | Strum the selected chords with the Strum settings |
| `Shift+G` | Strum settings: open the Chord to strum tool with its settings |
| `-` | Keyboard piano: play an octave lower (Minus; the number pad minus too) |
| `=` | Keyboard piano: play an octave higher (Equals; the number pad plus too) |
| `J` | Join notes: join the selected notes of one pitch into one longer note; the score's twin is Join |
| `Shift+A` | Exact timing nudge: move the selected notes by an exact time |
| `K` | Chop notes: slice the selected notes into even parts; the score's twin is Split notes |
| `T` | Tap tempo: tap to the beat to set the tempo of the cursor's bar |
| `Shift+P` | Curve points: show or hide the points of the pitch curves |
| `R` | Ramp note: add a pitch glide at the start or end of the selected notes; the score's twin is Pitch bend ramp |
| `L` | Vibrato quick key: add vibrato to the selected notes with the last vibrato settings |
| `Shift+L` | Vibrato settings: choose the shape, depth, speed and fade of a vibrato; the score's twin is Bend and vibrato |
| `Ctrl+A` | Select all the notes of the voice you edit |
| `Ctrl+C` | Copy the selected notes |
| `Ctrl+X` | Cut the selected notes |
| `Ctrl+V` | Paste the copied notes at the cursor |
| `Ctrl+Up` | Move the selected notes up an octave |
| `Ctrl+Down` | Move the selected notes down an octave |
| `Ctrl+Plus` | Zoom in time |
| `Ctrl+Minus` | Zoom out in time |

**Piano roll: mouse**

| Key | What it does |
|---|---|
| `Click an empty place` | Pencil: put a note there, as long as the grid step |
| `Drag a note` | Move it up, down, earlier or later |
| `Drag the start or end of a note` | Change its length |
| `Alt + drag a note` | Put it at the exact spot of the mouse, off the grid |
| `Shift + drag a note` | Move a copy and leave the first note where it was |
| `Drag a box` | Select the notes in it (Select tool, or Ctrl + drag with any tool but Cut; Ctrl + drag draws the same box in the score) |
| `Drag a handle of the selection box` | Stretch the selected notes inside the box (from 2 notes on, not on drums) |
| `Drag the repeat button` | Repeat the selected notes to the right: a click makes one copy, a drag to the right makes more (not on drums) |
| `Ctrl + click a note` | Add the note to the selection, or take it away |
| `Right-drag` | Erase the notes dragged over, with any tool |
| `Middle-drag` | Move the view |
| `Double-click an empty place` | Add a note |
| `Double-click a note` | Select every note of that pitch in the bar |
| `Esc, or a right-click, while dragging` | Put the notes back as they were |
| `Click a faint note` | Make its track the active track, or change to its staff (Select tool) |
| `Click a key of the keyboard` | Hear its note, whatever Hear notes while entering them says |
| `Double-click a key of the keyboard` | Select every note of that pitch |
| `Ctrl + click a key of the keyboard` | Select every note of that pitch and hear it |
| `Click the ruler` | Put the cursor there |
| `Double-click the ruler` | Select the notes that start in that bar |
| `Drag along the ruler` | Make a time selection |
| `Right-click the ruler` | Loop, time signature, key and bar menu for the bar under the mouse |
| `Alt + right-drag` | Hear the notes the mouse passes over |
| `Drop a .mid file` | Add the notes of the file where you drop it |
| `Ctrl + mouse wheel` | Zoom in time |
| `Mouse wheel over the ruler` | Zoom in time |
| `Alt + mouse wheel` | Zoom the rows |
| `Shift + mouse wheel` | Scroll sideways |
| `Mouse wheel with the Stamp` | Stamp tool: change the chord type, with Shift its inversion, with Ctrl its family (nothing is written) |
<!-- keys:end -->

**F1** opens this chapter from the Editor, and **Ctrl+1**, **Ctrl+2** and **Ctrl+3** switch between **Start**, the **Editor** and **Audio**.

## Piano roll

The **piano roll** shows the notes of the active track (on a piano with two staves, of one staff at a time) as bars on a grid: time runs from left to right and pitch from
bottom to top, with a piano keyboard at the left. It is a second view of the same song. The score, the roll, the
selection, Undo, Play and the score tools all work on the one song, so a change in the roll shows at once in the music, and
the other way round. Nothing changes in a song file until you save.
A bar that repeats the bar before shows its notes faintly.

### Open the roll

- **F3** (or the **Piano roll** button in the toolbar) switches the music area between the score and the roll. **Split
  view** in the **View** menu shows the roll under the score; **F3** then goes to the roll alone, and a second **F3** brings the score back. The line between the two
  can be dragged to give one of them more room.
- **F6** and **Shift+F6** move the keyboard from one part of the Editor to the next or the one before (files, toolbar, notices and check bar, music, piano roll, song overview, fretboard, percussion, track strip, status line, details panel), and in the split view **Tab** in the roll goes back to the score and **Shift+Tab** goes to the lists above the notes; a list gives the keyboard back to the notes when it closes.
- **F1** opens this chapter while the roll has the keyboard, and the chapter of the Editor otherwise.
- The roll opens on the active track (see **Tracks** under **The screen**). Choose another track there and the roll follows.
  The roll remembers its view, tool, grid step and sizes for the next start.
- Every song reopens in the view it was last edited in: the score, the roll or the split view. In the files panel, right-click a song
  and choose **Open in piano roll** to open it with the roll alone; **Open in piano roll** (**Tools**, **Piano roll**, **Piano roll view**, or the roll's
  menu) asks for a song file and does the same; it works with no song open too.

![The piano roll with a song open: the tool bar, the ruler, the notes on their grid, the keyboard at the left, the velocity lane and the status line](images/guide-2.10.0-roll.png)

- The **tool bar** above the grid has the tools (**Pencil**, **Select**, **Erase**, **Stamp**, **Point**, **Cut** and **Brush**), **Snap**, the
  **grid step**, **Scale lock**, the scale choices and **Velocity lane**. The choices of the chosen tool (**Bend up** and **down** of **Point**, the chord, inversion, voicing and bass note of the **Stamp**) are at the end of the bar, so the rest keeps its place. On a drum track **Point**, **Stamp**, **Cut** and **Brush** are off and the **Pencil** is used.
- The **ruler** along the top shows the section names, the bar numbers, the beats, where the tempo, the time signature or a repeat
  changes, and the chord names of the song (see **The ruler**).
- The **status line** under the roll says where the mouse is (bar and beat, and the note name; C4 is middle C) and what
  the last edit did or why it did not work.
- Thin slanting lines mark the time that two notes of one pitch share, where one bar hides the other; the status line says 'two notes here'.
- The letters **PS** with an arrow above a note mark a pick scrape, up or down.
- The **keyboard** at the left names every C. Click a key to hear its note (it sounds even when **Hear notes while entering them** is off).
- **Ctrl** and the mouse wheel zoom in time, **Alt** and the mouse wheel zoom the rows, the mouse wheel scrolls up and down,
  **Shift** and the mouse wheel scrolls sideways, and **Z** zooms so that the selected notes, else all the notes of the voice you edit, fit. Drag with the
  middle mouse button to move the view. On a touchpad, swipe with two fingers to move the view and pinch to zoom.
  **Taller rows** and **Lower rows** (**Tools**, **Piano roll**, **Piano roll view**) zoom the rows without the wheel.
- The roll scrolls a little past the last bar, so there is room to draw after the end of the song (see **Draw, move, resize and erase notes**).

![The piano roll in the split view: the score on top and the roll under it](images/guide-2.10.0-roll-split.png)

Drag the line between the two views to share the height. The roll always keeps a few rows of notes: on a low window the overview strip,
and then the track strip under the music, are hidden in the split view to make room, and come back in the other views.

### Draw, move, resize and erase notes

The tool bar has seven tools. The key of each is in its tooltip: rest the mouse on the button.

- **Pencil** (**V**): click an empty place to put a note there, with the length of the grid step. Drag to the right to make
  it longer. Drag a note to move it up, down, earlier or later; drag the start or the end of a note to change its length.
  Hold **Shift** while dragging to move a copy and leave the first note where it is. A muted note (**x**) has no pitch:
  it moves in time with the others, but not up or down.
- **Select** (**E**): click a note to select it and drag a box round notes to select them. Drag a selected note to move it.
- **Erase** (hold **X**): drag over notes to remove them. You can also right-drag with any tool. Let go of **X** and the
  tool you had comes back.
- **Stamp** (**S**): click to place a whole chord (see **Chords and chord names**).
- **Point** (**P**): drag the points of a note's pitch curve (see **Pitch curves**).
- **Cut** (**C**): click a note to split it where you click (on the nearest grid line when **Snap** is on). Drag across notes to
  slice every note the line crosses. Hold **Ctrl** when you let go to delete the part after the cut, or **Shift** to delete the part
  before it. Both halves keep the loudness, bends and techniques of the note. It is one undo step and it does not work on a drum track.
  A note of a tuplet, and a note with no grid line inside it, cannot be cut there; the status line says why.
- **Brush** (**B**): drag across the grid to paint notes freehand, one of the grid step's length in every cell the mouse crosses. A
  stroke that turns back in time starts new notes, so the way back does not join the way there. It does not work on a drum track.

More ways to work:

- **Double-click** an empty place to add a note; double-click a note to select every note of that pitch in the bar.
- **Alt** while dragging puts a note anywhere, not only on a grid line (see **Snap and the grid step**).
- Hold **Alt** and drag with the right mouse button across the grid to hear the notes under the mouse at each moment (scrub).
  The song does not change.
- The **side tool bar** at the right edge of the roll has one-click buttons for **Strum**, **Join**, **Arpeggio**, **Quantize**
  and **Velocity…**. Each runs its tool on the selected notes with the settings the tool last had, as one undo step; **Velocity…** and **Length…** (a button that can be added) open their window instead, because a new value is nearly always wanted. The
  **Arpeggio** button is also in the right-click menu and the **Tools** menu as **Arpeggiate a chord**; the right-click menu line **Arpeggio settings…** opens the window of **Chord to arpeggio**, like **Strum settings…** for **Strum a chord**. **Side buttons** (**Tools**, **Piano roll**, **Piano roll view**, or **Find a tool**) has a check box for each
  button the strip can show (also **Legato**, **Split**, **Length…** and **Remove duplicate notes**); the choice is kept.
- **Esc** while dragging, or a right-click, puts the notes back as they were. A whole drag is one undo step.
- Draw a note after the last bar, and empty bars are added to the song to hold it. The roll scrolls two bars past the end for this; one
  undo takes the note and the bars away together.
- **Delete** removes the selected notes; **Insert** adds a note of the current length at the cursor.
- A note drawn on a guitar or bass track is put on the string and fret that the player's hand reaches most easily. A note
  that no string can play is refused and the status line says why. A chord never puts two notes on one string.
  A moved or pasted note goes to another string when its own is taken.
- A change that does not fit (a bar that would become too full, a note outside the 0 to 127 range, a bar with a tuplet that is not whole groups) is
  refused and the song is left as it was; the status line names the reason.
- A bar that holds more music than its time signature cannot be changed in the piano roll, so that nothing past its end is
  lost; the bars beside it can. Give the bar a longer time signature, or take the extra notes out in the score first.

### Select notes

- Click one note; **Ctrl+click** adds or takes away one note.
- Drag a box (with the **Select** tool, or **Ctrl** and a drag with any tool but **Cut**).
- **Ctrl+A** selects all the notes of the voice you edit (on a piano with two staves, of the staff you are editing).
- The status line says how many notes are selected.
- Double-click or **Ctrl+click** a key of the keyboard to select every note of that pitch; double-click the ruler on a bar to select the notes of that bar.
- **Enter** selects the note at the cursor, for example one note of a chord (while the **Stamp** tool is chosen it places the chord instead).
- **Select note underneath** (in the **Tools** menu, **Piano roll**, **Selection**) picks the hidden note under the selected one, when two
  notes sit on top of each other.
- With two or more notes selected, a **selection box** with eight handles shows round them (with notes of one pitch only the two at its sides). Drag a handle to stretch the notes together in
  time and in pitch; the box never gets smaller than a quarter of a beat by one semitone; a box that is already smaller keeps its size. A note on a guitar track keeps its string when the
  new pitch plays there, and drum hits cannot be stretched. The box goes round the notes as they are written, so a note that sounds a little
  early or late can stick out of it. A handle goes as far as you move the mouse, so a click on it changes nothing; the
arrows of the time selection do the same.
- The **repeat button** beside the selected notes (not on a drum track) copies them: click it for one copy right after the selection, or drag it to the right
  for more copies. It is one undo step.
- **Duplicate after**, **Duplicate before** and the repeat button put a copy as far from the notes as they are long, rounded up to the grid. When the selected notes start on a bar line, the copy goes to a bar line too, also where the time signature changes: **Duplicate after** starts it where the bar with the last selected note ends, the repeat button does the same for every further copy, and **Duplicate before** goes back whole bars until the notes fit in front of themselves.
- The selection is the same as in the score: select notes in the roll and use any score tool on them.

### Snap and the grid step

- **Snap** makes new and moved notes land on the grid lines. Hold **Alt** while dragging to place a note off the grid.
- **Alt** while you drag the start or the end of a note gives it the exact length you drag to, and **Alt** while you move a
  note puts it on the exact spot of the mouse. The exact length or start is a MIDI value: a **.mid** file keeps it, and a
  Guitar Pro file rounds it with one warning when you save. Undo takes it back exactly.
- The **grid step** list sets the distance between lines: **1/1**, **1/2**, **1/4**, **1/8**, **1/16**, **1/32** and
  **1/64**, and the dotted steps **1/4 dotted**, **1/8 dotted** and **1/16 dotted**.
- The **tuplet** box next to it makes the step a tuplet of that note value: **none**, **3:2** (triplet), **5:4**, **6:4**, **7:4**, or any
  ratio you type, such as **9:8** (3 to 13 notes in the time of 2 to 8). **1/8** with **5:4** is five eighths in the time of four.
  A typed ratio is taken at **Enter** or when you leave the box; for one the grid cannot use, the status line says why.
  A tuplet needs a plain note value, so a dotted value takes its plain value when you choose a tuplet.
- Notes drawn, moved and resized on a tuplet step are written as that tuplet in the score. A single note of a tuplet length is written
  inside a tuplet group whose other places are rests, so one triplet eighth alone is a triplet eighth with two triplet rests after it.
- A note that is a tuplet follows the grid it is moved or resized on: a triplet note moved on a straight grid becomes a straight note.
  The other notes of its tuplet stay as they were, with a tuplet rest where it was. Changing only the pitch keeps the tuplet: **Set pitch**,
  **Flip upside down**, moves within a scale, **Snap to scale** and **Delete notes off the scale** take tuplet notes too.
- Texts, chord names, lyrics and sound changes stay at their time when notes move. A dead slap (a beat that sounds without notes) stays
  too, until a note covers it.
- When you move or copy **all** notes of a tuplet group by whole beats (drag, arrow keys, **Duplicate after** or **before**, the repeat
  button), the group moves with them and stays the same tuplet. **Move to track** and **Copy to tracks** take whole groups too.
  A copy tool still leaves a single tuplet note out and names it.
- A held note keeps its length when you only change its pitch, string or fret, and when you move or paste it together with the notes
  above it. A note you draw, or move onto another one, still shortens the earlier note.
- A grace note, or a tuplet that is not whole groups, only stops the changes that would write its own bar again (time and length).
  Pitch, string and fret can still change there, and the bars beside it stay free.
- Editing another note leaves a tuplet as it is, also when a note is tied into it or out of it, or is held under its notes.
- Editing another note leaves a tied note as it is written: every tied part keeps its value and dots, its bend or release, its vibrato,
  its slides and its effects. A tied note that you move or copy slides out (fall, rise, pick scrape) from its last part.
- Editing a note in a bar with empty space leaves the other notes where they are; the empty space of the edited bar becomes rests.
- A note that does not start on a written position keeps a small timing shift; see **What a Guitar Pro save keeps** under
  **The roll and your Guitar Pro file**.

### Change notes with the keyboard

With the roll in front, these keys work on the selected notes (the full list is under **Piano roll** in **All the keys**):

- **Up** and **Down** move the notes a semitone; with **Ctrl** an octave.
- **Left** and **Right** move them one grid step; **Shift+Left** and **Shift+Right** one beat. While you go on moving the same notes, only where
  they end up counts: a note they pass on the way keeps its length, as with a drag. Each press is still one **Undo** step.
  With **Up**, **Down**, **Left** and **Right** a place that is taken is passed over.
- With nothing selected, the arrow keys move the cursor, and **Shift+Left** and **Shift+Right** scroll a bar.
- **J** joins the selected notes of one pitch into one longer note. **Ctrl+D** copies the notes right after themselves.

### The velocity lane

**Velocity lane** (in the tool bar and in the **View** menu) shows a bar under each note: the higher the bar, the louder the
note. Drag a bar to change it, draw a line across several bars to give them a ramp, or drag across bars with **Alt** held to give them all
one value. Drag the upper edge of the lane to change its height, or use **Taller velocity lane** and **Lower velocity lane** (**Tools**, **Piano roll**, **Piano roll view**). The height of the lane is kept. A new note takes the loudness of the last note you touched.

- **Lane shows** (**Tools**, **Piano roll**, **Piano roll view**, or the roll's menu, **Lane shows**) switches the lane between the velocities and
  the **Dynamics** the score writes (ppp to fff): a bar for every beat at the height of its dynamics, with the letters where the dynamics change.
  The dynamics lane only shows; change the dynamics in the score. The choice is kept.
- **Copy lane values** and **Paste lane values** (right-click menu or **Tools**, **Piano roll**, **Edit**) have no window. **Copy lane values** keeps the velocities of the
  selected notes. **Paste lane values** is greyed out until something was copied; it puts them onto the selected notes in time order (when
  there are more notes than values, the values start again) as one undo step. The velocities are
  exact, so a Guitar Pro file rounds them to the nearest dynamics mark with one warning (the loudest note of a beat decides); a MIDI file keeps them.
- **Colour notes by** (**Tools**, **Piano roll**, **Piano roll view**, or the roll's menu, **Colour notes by**) chooses what decides the colour of the
  notes: **Velocity** (the usual: the louder, the darker), **Pitch** (each note name has its own colour), **String** (each string of a guitar or
  bass has its own colour) or **Pitch bend** (the more a note bends, the more it takes the marker colour). Nothing is saved in the song;
  the choice is kept.
- **Ghost note** (right-click menu or **Tools**, **Drums and tracks**) marks the selected notes as Guitar Pro ghost notes;
  run it again on notes that are all ghost notes to take the mark away. It is one undo step, and a Guitar Pro file keeps it.
  A ghost note is written in brackets and plays softer; an accent plays louder. A note with an exact velocity (from a MIDI file, a recording or a velocity you set) keeps its loudness: change its velocity to make it softer.
- While a tool's window shows its change in the music, the notes as they were before the change that the tool moved, resized or removed stay
  as faint outlined bars, so you can compare; they go when the window closes.

### Scales and Scale lock

- The **scale** list lights the rows of a scale: **Off** (none), **Song key**, or one scale of the list (it holds the scales you made
  in **My scales…**). **My scales…** is a line of the roll's right-click menu, and a button of the **Fretboard** pane.
- **Scale lock** makes new and moved notes snap to the lit scale; a drag sideways, in time only, changes no pitch. Hold **Ctrl** while you drag to place a note off the scale (Ctrl at the first click starts a box selection).
- When you open a song in the roll, the roll guesses the scale from the notes and lights it, as long as the lit scale came from a guess. In a new song the guess comes after you have written a few different notes; until then no guessed scale is lit. A scale you choose yourself in the **Scale** box (or from **Likeliest keys**) stays for every song. **Fold to scale** turns off when another song opens.
- The **Keys** button (**Likeliest keys** in the right-click menu and in **Tools**) shows the three likeliest keys of the time chosen on the ruler, else of the whole track, with how sure each is. Click one to light its scale. F# major and Gb major count as one key.
- **Degrees** numbers the rows of the lit scale in the key column, 1 for its first note.
- **Snap to grid**, **Scale lock**, **Scale degrees** and **Stamp chord preview** are also lines with a tick in the **View** menu and in **Find a tool**; **Snap to grid** and **Scale lock** are in the right-click menu of an empty place too.
- The **Off scale** button (**Off scale notes** in the right-click menu and in **Tools**) lists the notes outside the lit scale. **Snap** moves a note to the nearest scale note, **Delete** removes it, and **Snap all into the scale** and **Delete all** do the whole list; each is one undo step.
- The **Fold** button (**Fold to scale** in the right-click menu and in **Tools**) hides the rows outside the lit scale. It changes only what you see: notes outside the scale are hidden while it is on (a note you move off the scale is hidden until you move it back or switch **Fold** off; **Scale lock** keeps moved notes on the shown rows), and the **Point** tool is off, so **Select** is used. While the scale is **Song key** and the song changes key, **Fold** is off (its tooltip says why), because one scale cannot fit every bar; choose a scale in the **Scale** list to use it.

### Chords and chord names

- The **Stamp** tool places a whole chord with one click. Choose the **chord family** (for example triads, sevenths or
  power chords), the chord, which **inversion** is used and, on a guitar or bass track, the shape. On a track with strings the
  chord is laid out in the nearest shape the strings can play. **Enter** places the chord at the mouse; **Esc** cancels.
- With the **Stamp** tool the mouse wheel over the grid changes the chord instead of scrolling: the wheel steps through the
  chords, the wheel with **Shift** held changes the inversion and with **Ctrl** held the chord family. The song does not change.
- The **bass note** list of the Stamp places the whole chord, only its bass note (the lowest), or the chord with a second bass
  note an octave below it. The **speaker** button next to it turns the chord preview on or off: on, a chord is played when it
  is placed. **Hear stamp chord** (right-click menu, **Tools**, **Piano roll**, **Piano roll view**, or **Find a tool**) plays the
  chord at the mouse before you place it, whatever the speaker button says.
- **Stamp: build chord** (in the **Tools** menu, **Piano roll**, **Pitch**) turns each selected note into a chord with that note as its root. Notes its beat already holds are not added again.
- The status line names the chord that the notes under the cursor make. A drum track shows no chord name.

### The play line, the ruler and loops

- **Space** plays from the cursor. While it plays the **play line** runs across the roll, notes light up as they sound
  and the view scrolls with it (**Follow** brings it back after you scrolled away).
- Click the ruler to put the cursor there. Drag along the ruler to make a **time selection**; the **Play** submenu of the roll's right-click menu can play just that stretch.
  The selection has an arrow at each end: drag an arrow to change the stretch, and click the **x** after it to clear it.
  Without dragging, **Time selection starts here** and **Time selection ends here** (**Tools**, **Piano roll**, **Piano roll view**) set it from the beat of the cursor; with only one of them, the stretch is that beat.
- A change or Undo while a stretch or selected notes play starts that stretch again, from the play line when it is inside it and else from its start.
- **Loop selection** loops the time selection, and **Clear the loop** takes it away. **F9** loops the selection or the whole
  song, as in the score.
- The tempo button in the tool bar shows the tempo at the play line; click it to change the tempo of that bar.

- The **section names** of the song (Intro, Verse and so on) are written in a strip along the top of the ruler, at the bar where each section starts.
- The **bar numbers** and a tick for each beat come next, with the tempo and the time signature where they change and the repeat signs.
  An **ending** of a repeat is a thin line over its bars, with its numbers beside the bar number.
  When the tempo changes in the song, a **tempo line** runs behind the numbers: it goes up where the music gets faster and down where it gets slower.
- The **chord names** the song has above its beats are written in the strip under the bar numbers, at the beat of each chord. A section or chord
  name without room is shortened with an ellipsis, or left out; point at the ruler and the status line names the section and the chord there.
- Right-click the ruler for the loop lines and for the bar under the mouse: **Bar time signature** (choose one, or **Same as the bar
  before**; **Other time signature…** opens the tool below), **Bar key signature** (choose a major or minor key, or **Same as the bar
  before**), **Insert bars before bar** and **Insert bars after bar**, and **Delete bars**. A time signature or a key holds from that bar
  until the next change. Each is one undo step, for every track. After a new key the notes are written by it: a sharp or flat that only said
  what the old key says goes, and a spelling that differs from the old key stays.
- The same four things are tools, with the bar number in their window: **Bar time signature**, **Bar key signature**,
  **Insert bars** and **Delete bars** (**Tools**, **Bars and repeats**, or **Find a tool**).
- **Stop all sound** stops every note that is still ringing. It is also in the **Tools** menu, **Piano roll**, **Piano roll playback**.

### Hear notes

With **Hear notes while entering them** on (under **More**, and in the **Play** menu), a note is heard when you draw it, drag it or move it with the keys. Notes that were changed while the song plays are heard on the next pass. A chord
sounds as one. A click on a key of the keyboard always sounds, because it asks to hear.

### Play notes with the computer keyboard

**Keyboard piano** (right-click menu, **Computer keyboard**, **Keyboard piano**; or **Tools**, **Piano roll**, **Piano roll playback**) turns the letter keys into two octaves of a piano
while the roll has the keyboard. The row **Z X C V B N M** (with **S D G H J** between them as the black keys) is the lower octave, and the row
**Q W E R T Y U** (with **2 3 5 6 7**) the octave above it. The lower octave starts at C3. **Minus** and **Equals** move the keyboard an octave down
or up, and the status line names the notes it covers. While it is on, these letters play notes and the roll's own letter keys wait.
Keys held together sound as a chord, and each note rings as long as its key is held. The notes use the sound of the active track, like a MIDI keyboard, and also sound while the song plays.
**Computer keyboard velocity** (right-click menu, **Computer keyboard**; or **Tools**, **Piano roll**, **Piano roll playback**) sets how hard they are played, from 1 to 127 (100 to begin with).

**Keyboard entry** (right-click menu, **Computer keyboard**, or **Tools**, **Piano roll**, **Piano roll playback**) makes each played key a note of the grid step at the cursor, and the cursor moves one step on. Keys held
together enter one chord, and each key or chord is one undo step. It does not enter notes on a drum track. The letter keys play only while **Keyboard piano** is on; **Keyboard entry** never turns it on or off, because a MIDI keyboard needs no letter keys.

### MIDI keyboard

A MIDI keyboard plays notes in the roll, enters them, and records what you play. Every connected keyboard can be used. The
notes sound through the instrument of the active track, also while the song plays. With **Keyboard entry** on, they are written at the play line then, so switch it off to only play along.

To connect a keyboard:

1. Plug the keyboard in (and switch it on).
2. Open **Settings** and choose **MIDI input**. The keyboard is listed there by name.
3. Switch the keyboard on. ScoreShaper remembers the choice by name, so it is on the next time too.
4. Play. The notes sound through the instrument of the active track. A small light in the roll shows when a key arrives, and its tip names the keyboard.

If another program is using the keyboard, its line in **MIDI input** says **In use by another program**; close that program and the keyboard works. If you
unplug a keyboard, the list says so and the roll goes on working. Plug it back in and it is listed again.

On a drum track, keys 22 and 26 (the edge of the hi-hat on many electronic kits) play and record the closed and the open hi-hat when the track has no
drum of that number. A drum hit counts however short the key is held, and two hits of one drum less than 20 milliseconds apart are one.

**Step entry from the keyboard** uses the same **Keyboard entry** switch as the computer keyboard (**Tools**, **Piano roll**, **Piano roll playback**), and as the **MIDI keyboard** line of the **Note** menu in the score (see **MIDI keyboard in the score**). While the song plays the keys are written at the play line; switch it off to only play along. With it on, each key you play
becomes a note of the grid step at the cursor, and the cursor moves one step on. Keys pressed together become one chord. On a drum track the keys are the General MIDI drum numbers, and a hit that is there already is left out. The **R** key enters a rest, with **Keyboard piano** on or off. The sustain pedal is ignored here. Each note or chord is one undo step.

While you hold keys, the status line names the chord they make. This works with a MIDI keyboard and with the computer keyboard. A drum track shows no chord name.

#### Record while playing

1. Open a song and show the roll (**F3**). Choose the track to record into; it is the active track.
2. Press **Record** in the tool bar of the roll (or choose **Record while playing**). Recording needs **Loop** off. The song plays on from the cursor with the Editor's count-in and metronome when they are on, and the button reads **Stop**.
3. After the count-in, play. The notes grow in the roll while you play. You can play on past the last bar: the take adds the bars it needs.
4. Press **Stop**. The take is in the track.

Good to know:

- The whole take is one undo step: **Undo** removes all of it.
- The take replaces the notes of the active track that are written in the time you recorded, also those that sound a little early or late.
  On a keyboard track it replaces the sustain pedal of that time too; a take without a pedal press keeps the old pedal where another voice has notes.
  A pedal pressed in the count-in and still held when the music starts counts from the start of the take.
  Other tracks are not touched. The take is rounded to the grid you see, counted from the start of each bar.
- On a guitar or bass track, the strings and frets are chosen for you. If one note of the take cannot be played on any string of the track, the whole take is refused and the song stays as it was; the status line names the note. The take is kept until the next one starts: choose the track it should go into and then **Note**, **Write last take**. The same holds for a take that reaches a bar with a grace note or an incomplete tuplet; when one of the first four bars is like that, the message line says so as soon as the recording starts.
  On a drum track, the keys are the General MIDI drum numbers.
- The exact timing and loudness of your playing are kept for playback, while the score shows the rounded values on the grid. When you hit the same key twice within one step, these hits are written finer, down to 1/64.
- A note you hold on under the next ones, for more than a sixteenth, stays held.
- In **Settings**, **MIDI input**, **Recording**: **Timing offset** (from -150 to 150 ms) makes up for the delay of your keyboard and sound: if your recorded notes land late, move it below 0; if they land early, above 0.
  **Tidy takes** is **Off** (timing as you played it) or **Light** (a note played close to a beat also sounds exactly on it).
- A **MIDI** save (**.mid**) keeps the exact timing. A **Guitar Pro** save (**.gp**) rounds it to the grid, like the other exact values (see **The roll and your Guitar Pro file**).
- The Demo records too; only saving is off.

### MIDI files in the roll

Drag a **.mid** file onto the roll and its first track's notes are added with the first note at the drop point (on the nearest grid line).
**Merge MIDI** (right-click menu or **Tools**, **Piano roll**, **Edit**) asks for a MIDI file and adds the notes of its tracks to the active track at the
time the file gives them. On a song with repeats or jumps it reads the file with the repeats written out, as the song plays and as every MIDI file
made from it has them. A clip made along the written bars is dropped on the roll at its place instead. The notes keep their
pitch and loudness, their starts and lengths go on the grid, and the file's tempo is not used.
A drum track takes the drum notes of the file (those on the drum channel, 10); a file with one part and no drum channel, as music programs
write a drum clip, is read as drum numbers. Any other track takes the other notes. Either way it is one undo step.

**Export selection MIDI** (right-click menu or **Tools**, **Piano roll**, **Piano roll view**) writes part of the song as a **.mid** file; the song itself does not change.
Its window has three choices, and it keeps them for the next time:

- **Write**: **The selected notes**, or **The time selection** (the notes that start inside the stretch chosen on the ruler; a note that sounds a little early counts from its written place).
- **Tracks**: **The active track** (to begin with), **The tracks of the selection** (the tracks with a selected note or beat; with **The time selection** all their notes in that time, so something has to be selected then too), or **All tracks** (every track's notes in the time of the selection).
- **Leave out bends**: leaves out bends, whammy bars, vibrato, slides and pitch curves, and writes only the notes.

**The time selection** and **All tracks** take the notes of every staff and voice, also those the roll shows faintly. A tied note is written as one
sound of its full length, also where it goes past the chosen time.

With **The selected notes** the file starts at the first bar that holds a chosen note and ends with the last one; with **The time selection** it holds the whole bars of the chosen stretch, silent ones too, so files of several tracks fit under each other. The other notes of those bars are left out, so the music stays in time.
The exact velocities, timing offsets, sound lengths and pitch curves of the notes are written as they are. The Demo does not save, so it refuses before it asks for a file.

### Drums

On a drum track the rows are the drums of the kit, in the order of the **Percussion** pane, with a name for each row, and a hit
is a small diamond.

- Click an empty place with the **Pencil** to add a hit. Drag across a row to paint a line of hits. Click a hit with the
  **Erase** tool to remove it.
- **Hide empty rows** hides the drums that have no hit in any voice, and shows them again (in the **Tools** menu, **Piano roll**, **Piano roll view**). A row that is shown stays when you take its last hit off, until you use the switch again or show another track or song.
- **Fill drum row** (right-click menu or **Tools**, **Drums and tracks**) puts a hit on one drum on every N-th grid step of each bar, in the
  time selection or else in the whole song; **Every** starts at 2 steps, and the window keeps it. The steps are counted from the start of each
  bar, so the hits stay on the beat. Choose the **Drum** in the window, or leave it on **The row of the selected hit**. A step that has a hit
  already (also one that sounds a little early or late) is left alone, and the new hits are selected afterwards. It is one undo step.
- **Flam** (**Tools**, **Drums and tracks**) puts a short grace hit of the same drum just before each selected hit, as Guitar Pro writes a flam; it is drawn
  as a smaller diamond before the hit. Run it again on the same hits (or on the grace hits) to take the flams away.
- A beat may hold the same drum twice, as many Guitar Pro songs do to make a hit louder: such hits stay as they are while you edit around
  them. **Remove duplicate notes** keeps the loudest of them.
- **Drum roll** (**Tools**, **Drums and tracks**) gives each selected hit a roll at the **Speed** you choose (the same choice as **Convert to
  Tremolo**): one, two or three short strokes are drawn above the hit. Run it again at the same speed to take the roll away; at another speed the roll changes to that speed. The roll belongs to the whole beat: a drum struck together with a selected one rolls too, and the window and the status line name it. The grace hit of a flam gets no roll, and a hit no longer than one stroke is skipped
  and named. Flams and rolls are saved in a Guitar Pro file.
- **Hi-hat state** (**Tools**, **Drums and tracks**) moves each selected hi-hat hit one step on: closed, half open, open, closed again. Half open is drawn as a circle with a half circle over the x. The pedal hi-hat has no state.
- **Rim shot** (**Tools**, **Drums and tracks**) turns the selected snare hits into rim shots, or back into plain snare hits when every one is a rim shot. A rim shot still plays the snare.

### Piano and organ tracks

On a keyboard track (a piano, an organ or another keys sound) the roll shows more of the song.

- **Hands**: the notes below middle C (the left hand) have their own colour, an orange; the notes from middle C up (the right hand) keep the
  note colour. Nothing is saved: it only helps you read the two hands.
- **Sustain pedal**: a bar along the bottom of the roll, under the notes, shows every stretch with the pedal down, with a short upright line
  where the pedal goes down and where it comes up. **Sustain pedal down** (**Tools**, **Piano roll**, **Edit**) puts the pedal down over the time selection, or
  over the selected notes from the first one to the end of the last one; a stretch that touches a pedal that is down already joins it.
  **Remove sustain pedal** takes away every pedal stretch that overlaps the time selection or the selected notes. Each is one undo step, and
  Guitar Pro keeps the pedal. The pedal is heard when the song plays, and it is written into MIDI and audio files.
- **Written pitch rows** (**Tools**, **Piano roll**, **Piano roll view**, or the roll's menu) switches the names of the keys and the notes between the sounding pitch
  (the usual) and the pitch as the staff of the track writes it, for a transposing instrument. Only the names move; the notes stay where they
  sound.

### Several tracks

- The **track list** at the right of the roll has a line for every track: its colour in the roll, an **eye** that does the same as the check box of the track in the track strip: it shows or hides the track in the score and its faint notes in the roll
  (the active track stays shown; with **Mute hidden tracks** on, a hidden track is not heard), and its name. Click a name to edit that track. A low roll scrolls
  the list, and the side buttons beside it; a long name ends in dots and its tooltip has all of it.
- The notes of the other tracks you show are drawn faintly behind the notes of the active track, each track in a colour of its own (the same
  colour as its mark in the track list), so you can play against them. They cannot be edited. Click a faint note to make its track the
  active track. After that click, or a click on a name in the list, the roll stays at the same time and zoom.
- **Move to track** (**Tools**, **Drums and tracks**, the **Edit** menu, or the right-click menu) takes the selected notes to the track you pick from the list of the other tracks (number and name), at the same time and pitch; a
  note keeps its string when the pitch plays there, else the nearest fret is chosen. The notes in their new track are selected. It is one undo
  step, and it is not for drum tracks. Tuplets and grace notes stay behind, and the status line names them. The notes keep their voice. With **Copy instead of move** ticked the notes stay and are copied to every track ticked under **Copy to tracks**.
- **New track** (**Tools**, **Drums and tracks**) with the piano roll open copies the notes selected in the roll into a new track (as it does in the score) and
  selects the copies.

### Two staves

- On a track with two staves the roll shows and edits **one staff**: the staff of the cursor. **Ctrl+Down** and **Ctrl+Up** (with no note selected) or a
  click in the lower staff of the score switch it, as everywhere in the Editor. The other staff is drawn faintly behind it; a click on one of its notes with
  the **Select** tool changes over to that staff. A track with one staff shows that staff.
- A note you draw on a piano with two staves goes to the staff of its hand, split at middle C: from middle C up to the upper staff, below it to the lower one
  (**Pencil**, double click, **Brush**, **Stamp**). The roll changes to that staff first; a **Brush** stroke stays in the staff where it began, and a stamped
  chord goes as a whole by the pitch you click. Moving, stretching, pasting, the note tools and recording stay in the staff you are editing.
- The **sustain pedal** belongs to the whole track, so its bar shows in both staves.

### Guitar and bass

On a track with strings, each note shows its fret, and the rows the strings can play are marked.

- The strings of the track, its open strings and its capo are shown, and a note out of the range of the guitar is red.
- Click the roll to put a note on the string that suits it; **Change string up**, **Change string down** and **Move to string**
  move notes to another string, keeping the pitch. **Change string up** moves a note to the next higher string, the one drawn above it in the
  tab (a thinner string, at a lower fret); **Change string down** moves it to the next lower string. **Set fret** types an exact fret.
- The **Guitar** submenu of the roll's right-click menu (it shows only on a track with strings) holds **Change string up**, **Change string down**,
  **Move to string**, **Set fret**, **Hammer-on/pull-off**, **Palm mute**, **Let ring**, **Dead note**, **Natural harmonic**, **Other harmonics**,
  **Tapping**, **Tremolo picking**, **Trill**, **Pick stroke**, **Slap and pop**, **Slide**, **Tie to next** and **Untie**. On a track without strings **Tie to next** and **Untie** are lines of the menu itself. **Accent** and **Staccato**
  stay lines of the roll's right-click menu, because they work on any track. The score's **Technique** submenu has them too, in its **Accents** group with **Heavy
  accent** and **Tenuto**, and has more marks (bends, slides, harmonics, grace notes, fingering and others) that the roll does not: see **Marks on notes** under **Enter notes**. The other note tools of the right-click menu are in submenus named like the
  groups of **Tools**, **Piano roll**: **Roll rhythm**, **Pitch** and **Pitch bend**. A note with such a mark shows it in the roll; a let-ring note has a tail.
- A hammer-on that no longer fits (for example after you moved a note) is dropped, and the status line names it.
- **Hammer-on/pull-off** on several selected notes in a row on one string links them to each other (like 5h7p5): the last note of the row gets no mark. One selected note links to the next note on its string. A note whose next note on the string is on the same fret gets no mark, and the status line names it.
  On a tied note the mark goes on the last tied part, and so do a shift and a legato slide.
- **Natural harmonic** turns the selected notes into natural harmonics, or back to plain notes. When another fret of the string rings the same pitch as a
  harmonic (the 12th, 7th, 5th or 4th fret), the note moves there and keeps its pitch. Otherwise the harmonic is set on the fret where the note is, as in
  Guitar Pro, and it sounds higher. A fret where nothing rings is skipped and named. To take a harmonic off, choose **Natural harmonic** again, **No harmonic**
  or **None** in **Harmonic…**; the note stays on its fret.
  **Other harmonics** does the same with an octave-above harmonic of that kind, and **No harmonic** makes the notes plain.
  **Tapping**, **Pick stroke** (a down or up stroke) and **Slap and pop** mark the beat of the selected note, so a whole chord takes them together;
  such marks go along when you move the note, and a barre line goes along when the whole beat moves or the note lands where no other note is.
  slap, pop and tapping replace each other. **Tremolo picking** repeats the notes of the whole chord at a 1/8, 1/16 or 1/32 speed, and **Trill**
  gives a note a second note a semitone up or down, or at a fret you type, at a speed; both have a choice that takes the mark off. In playback and MIDI
  files a tremolo-picked or trilled note plays its strokes without its bend, whammy bar or slide, and a vibrato of the note alone is not heard either; a
  note that has both tremolo picking and a trill plays only the trill. The harmonics,
  tapping, pick strokes, slap, pop and trills need a track with strings, and every one of these tools is refused on a drum track.
- **Accent** (a normal or a heavy one) and **Staccato** also work on a track without strings. Each mark is written over the note as small letters:
  **NH**, **AH**, **PH**, **TH**, **SH** and **FH** (natural, artificial, pinch, tapped, semi and feedback harmonic), **Tap**, **Trem**, **tr**, **>** and **^** (accent and heavy
  accent), **St**, **Dn** and **Up** (pick stroke), **Slap** and **Pop**; they are kept in a Guitar Pro file. A note of a beat with rhythm slashes shows **/**, and a note with a keyswitch shows **KS** under it. A chord whose fretted notes lie more
  than 5 frets apart shows **wide** (open strings do not count).
- **Show technique only** (right-click menu or **Tools**, **Piano roll**, **Piano roll view**) lights the notes that carry the technique you choose (or any
  technique) and dims the others; choose **Nothing** to show every note again. The song does not change, so it is no undo step.

### Pitch curves

- A note with a bend, a release, a pre-bend, a vibrato mark or a whammy-bar dip shows its curve on the note: a line that rises or falls
  from the middle of the note's row, one row for each semitone. The kind of bend is written above the note (**Bend**, **Bend and
  release**, **Pre-bend**, **Release**); a Guitar Pro vibrato mark shows as a wave, a wide one bigger than a slight one.
- Each point of a curve is a dot with a label that gives the pitch it reaches and how far it bends in the steps of a guitar: **+1/2**
  is a semitone, **+full** a whole tone, **+1 1/2** three semitones.
- **Curve points** (**Shift+P**, in the right-click menu and in the **Tools** menu, **Piano roll**, **Piano roll view**) hides the dots and their labels so
  you can read the curves alone. It changes only what you see.
- The **Point** tool (**P**) edits the points; choosing it shows hidden points again, and it is off while **Fold** is on. Drag a point to move it: it snaps to a quarter tone, as Guitar Pro bends do, or to a semitone
  while you hold **Shift**, and it plays the pitch it reaches. A bend goes at most as far as the track's bend limit: **Bend up** and
  **down**, at the end of the tool bar while the Point tool is chosen, 0 to 12 semitones each (2 up and 1 down until you change them, as a guitar
  string bends). Each track keeps its own limit, remembered by the track's name; **Ramp note** and **Tension curve** keep inside it too. A dive or a bend that
  goes further than the limit already keeps its depth when you add a vibrato or a ramp. **Double-click** or
  **Alt+click** a note to add a point; it lies on the curve as it is, also beyond the bend limit, so nothing sounds different until you drag it. **Right-click** or **double-click** a point to delete it; the first and the last point stay. Each
  change is one undo step. On a drum track the tool does nothing (the pointer shows a stop sign). A Guitar Pro vibrato mark is a wave with no points to edit.
- A note that you make shorter keeps the start of its curve, up to its new end. Each part of a cut note keeps its own part of the curve.
- **Remove bends** makes the selected notes straight again (a vibrato stays, also one on a bent note); **Make note plain** drops every curve
  of the notes, a vibrato too. **Copy curve** copies the curve of one note and pastes it, stretched to each note's length, onto the
  selected notes. **Ramp note** (**R**) adds a semitone glide at the start or the end of the notes (the settings **Where** and
  **Shape** are kept). **Bend preset** gives the notes a preset saved with the Bend and vibrato tool; you pick its name from a list of the saved ones. **Tension curve**
  turns two neighbouring notes into one note that slides from the first pitch to the second. They are in the right-click menu, the **Tools** menu
  (**Pitch bend**) and **Find a tool**, one undo step each, and greyed out on a drum track. A curve that only goes below the note (a ramp, a slide down) is kept by a **.mid** save; a **.gp** save drops it (**Ramp note** and **Tension curve** make such curves).
- **Vibrato**: select a note and pull the amber line above it up with the **Select** tool (**Draw vibrato by pulling up**): the higher you pull, the
  deeper the vibrato. **L** (**Vibrato quick key**) adds vibrato with the last settings; **Shift+L** (**Vibrato settings**) chooses the shape (a sine
  at first), the depth (a quarter tone), the speed (4 swings in a beat) and the fade, and keeps them. **Delete vibrato** takes it off the notes; a bend under it stays. While
  the roll has the keyboard, **R** and **L** are these tools, not **Rest** and **Tie**. A curve that goes up, down and up and then stays there
  is a bend, not a vibrato.
- A Guitar Pro save keeps a curve as a bend or a vibrato and rounds it to what Guitar Pro can hold; it warns once, as for the other exact values.
- A note keeps one pitch shape: a curve that bends (not a vibrato) takes the place of a slide on the note, and the status line says so; a new slide or **Bend**
  takes a drawn curve off, a vibrato too.

### The note tools

**Find a tool** (**Ctrl+Q**) and the **Tools** menu list the roll's own tools next to the score tools. They work on the selected
notes, and each is one undo step. With no notes selected they say **Select notes first.** (The marks of the **Technique** menu say it only in the piano roll; in the score they work on the note under the cursor.)

- **Roll rhythm**: **Duplicate after** (copies the notes after themselves), **Duplicate before** (copies them right
  before), **Duplicate into time** (repeats them until the time chosen on the ruler is full; a phrase that starts on a bar line and fills its bars is
  repeated on the bar lines),
  **Reverse order** (reverses their order in time), **Stretch to tempo** (re-times them from a source tempo
  you type to the song's tempo), **Exact timing nudge** (**Shift+A**: moves them by milliseconds (a time shorter than half a sixteenth changes only the sound, not the page), ticks, grid steps or to an exact
  bar.beat.tick; 960 ticks = a quarter note; a Guitar Pro save rounds it and warns), **Fixed length percent** (the sound lasts a percentage of
  the written length, from staccato to legato; above 100 a note rings on into the next ones, but no further than the next note of the same pitch or on the same string, and the tool says so when no selected note has room), **Split at grid** (cuts a note into pieces
  of the grid step), **Legato** (stretches each note to the start of the next, but never past the end of the bar of the last selected note), **Shorten overlaps** (cuts a note that runs
  into the next one of the same pitch), **Set length** (one exact length), **Shorten by (piano roll)** and **Lengthen by (piano roll)** (each note gets its own length less or more an amount in grid steps, milliseconds or percent), **Join notes** (a note that two chords share is held under the other notes; refused when another note on its string stands in between), **Tie to next** (with two or more notes of one string and pitch selected, only these are tied to each other), **Untie** and **Record while playing** (play along on a MIDI keyboard; the whole take is one undo step).
  **Chop notes** (**K**) slices each note into 2 to 256 even parts; parts shorter than a 1/64 note are refused.
  Some of these have a twin among the score tools, with its own rules; each one names the other in its tooltip: **Legato** and **Lengthen into gaps**,
  **Shorten overlaps** and **Remove overlap**, **Fixed length percent** and **Change durations**, **Split at grid** or **Chop notes** and **Split notes**,
  **Duplicate after** and **Repeat selected**, **Join notes** and **Join** (**J** in the score). The roll's tool works on the notes selected in the roll.
  **Groove and swing** gives the part a swing (50 to 75%; the off-beat 1/8 or 1/16 notes start later; 50 leaves the timing as it is, while **Apply swing** at 50 takes a swing away), an accent
  on the beat and a laid-back or pushing feel; it works on the selected notes, or on the whole track when none is selected.
  It is kept exactly in a MIDI save; a Guitar Pro save rounds it and warns once. The **Chord to arpeggio** tool has the same
  swing setting.
- **Pitch**: **Set pitch** (an exact pitch), **Flip upside down** (mirrors the pitches around their middle), **Stamp: build chord**,
  **Set fret**, **Add grace note** (a short note a semitone below goes before each selected note, written as a Guitar Pro
  grace note; not on a drum track) and **Off scale notes** (lists the notes outside the lit scale, to snap them into it or
  delete them; not on a drum track). Grace notes show in the roll as short, slim notes just before their main note; they cannot be
  dragged.
- **Pitch bend**: the curve tools of **Pitch curves** (**Remove bends**, **Make note plain**, **Copy curve**, **Ramp note**,
  **Bend preset**, **Tension curve**, **Vibrato quick key**, **Vibrato settings** and **Delete vibrato**).
- **Guitar techniques**: **Change string up**, **Change string down**, **Move to string**, **Hammer-on/pull-off**,
  **Palm mute**, **Let ring**, **Dead note**, **Slide**, **Natural harmonic**, **Other harmonics**, **Tapping**, **Pick stroke**,
  **Slap and pop**, **Tremolo picking**, **Trill**, **Accent** and **Staccato**.
- **Drums and tracks**: **Fill drum row**, **Flam**, **Drum roll**, **Hi-hat state**, **Rim shot**, **Ghost note**, **Move to track**, **New track** and **Sound change**. The kit, the
  drum staff and the other drum marks are described under **Drums** in the Editor chapter.
- **Bars and repeats**: **Bar time signature**, **Bar key signature**, **Insert bars**, **Delete bars** (see **The ruler**), **Join bars** and **Split bar**.
- **Edit**: **Remove duplicate notes** (on the selected notes, or on the whole track when none is selected), **Merge MIDI**, **Sustain pedal down**, **Remove sustain pedal**, **Copy lane values** and **Paste lane values**.
- **Selection**: **Select note underneath**.
- **Piano roll playback**: **Loop selection**, **Clear the loop**, **Stop all sound**, **Play from bar** (type a bar number and the sound
  starts at its first beat; with a loop on, a bar behind the loop plays to the end of the song without it), **Metronome volume** (0 to 100% of the usual click, for
  the metronome and the count-in; a change while playing is heard at once), **Tap tempo** (key **T**, also the **Tap** button next to the tempo: tap
  the beat you feel, a dotted quarter in 6/8, 9/8 and 12/8, a half note in 2/2 and the lower number of the time signature in all others; the notice names
  a beat that is not a quarter; when you stop for a moment the tempo of the bar where you began to tap is set from your taps, as one undo step), **Keyboard piano**,
  **Keyboard entry** and **Computer keyboard velocity**.
- **Piano roll view**: **Piano roll help**, **Open in piano roll**, **Hide empty rows**, **Likeliest keys**, **Fold to scale**, **Curve points**,
  **Show technique only**, **Written pitch rows**, **Colour notes by**, **Lane shows**, **Export selection MIDI**, **Hear stamp chord**,
  **Side buttons**, **Time selection starts here**, **Time selection ends here**, **Taller rows**, **Lower rows**, **Taller velocity lane** and **Lower velocity lane**. The **Piano roll view** and **Piano roll playback** tools change what the roll shows or plays, never the song, except that Tap tempo
  sets a tempo. In the roll, **Play** starts at the first note you can hear when the cursor is before it,
  and **Loop** (**F9**) on a song without notes loops its first 4 bars.
  While the score shows, the tools that change how the roll looks or need its keyboard say **Show the piano roll first (F3).** (**Colour notes by**, **Lane shows**, **Written pitch rows** and **Side buttons** are kept and apply when the roll is shown); the playback tools work in the score too.

The score tools (**Transpose**, **Humanize**, **Randomize**, **Quantize**, the velocity tools **Set velocity**, **Change velocity**, **Velocity ramp**
and **Compress/expand velocity**, and the others under **Score tools**) work on the same selection. The roll's right-click menu has a **Tools** submenu with them.

### Copy and paste

**Ctrl+C**, **Ctrl+X** and **Ctrl+V** copy, cut and paste the selected notes with ScoreShaper's own copy buffer. Notes keep their
techniques and exact values, also the marks of their beat (tapping, tremolo picking, slap, pop, pick strokes, the whammy bar and so on) and
the bends of their tied parts, and you can paste into another song. Pasted notes go where the cursor is, in time. Grace notes are not copied, and the status line says so.

Pasted into a track of another kind, a note is written anew for it. Guitar and bass notes keep their sounding pitch on a piano. On a drum track a
note becomes the drum with the same number, and the paste is refused, naming the number, when the kit has no such drum. Drum hits keep their drums
in another kit, and cannot be pasted into a track that is not a drum track. On a track without strings the same note can sound only once at a time:
a note that is there already is not written twice, and the one that stands there gets the longer length and the louder velocity. **Move to track**
and **Copy to tracks** follow the same rules, and so do **Duplicate after**, **Duplicate before**, **Duplicate into time** and the repeat button; the
status line says how many notes were not written twice.

### Find a key: the roll's help

**Piano roll help** (the roll's right-click menu, **Tools**, **Piano roll**, **Piano roll view**, or **Find a tool**) opens the **Keyboard shortcuts** window
with **Piano roll** already typed, so it lists the keys of the roll and the things the mouse does in it (under **Piano roll: mouse**).
It is the same window as **Ctrl+F1** (**Ctrl+/** opens it too). Type in the box at the top to narrow the list: every word you type must be in the line, so
**double click** finds the double-click lines and **pencil** finds the key of the Pencil. Press **Esc** to close the window.
Tools that have no key are found with **Find a tool** (**Ctrl+Q**).

### The roll and your Guitar Pro file

The roll writes the song as notes of the score: a note that crosses a bar line is written as tied notes, gaps become rests,
and lengths become the nearest written values. A **MIDI** save (**.mid**) keeps every value of the roll exactly. A **Guitar
Pro** save (**.gp**) has no place for some of them, so it rounds them and shows **one warning** (see **What a Guitar Pro
save keeps** under **Score tools**). Example: you draw two notes on one beat, one at velocity 90 and one at velocity 100, with a
note placed a little late using **Alt**. The **.mid** file keeps 90, 100 and the late start. The **.gp** file gives the beat
one loudness mark, the one nearest to the two, and puts the late note on its grid line. The open song in the Editor still
holds the exact values, so you can save a **.mid** afterwards.

What the roll cannot do:

- It edits one voice at a time: the active voice of the **Voice** menu. Notes of the other voices are drawn faintly and are not edited.
- It edits one staff at a time. The notes of the other staff of a piano are drawn faintly and are not edited, and **Ctrl+A** does not select them.
- **Move to track** puts the notes in the upper staff of the track you pick.
- A change in a bar that holds a grace note, or a tuplet that is not whole groups of its ratio, is refused for time edits (pitch and loudness can still change).
  So is a change that would write a bar again that holds notes shorter than a 64th (128ths) which you did not change.
- A note cannot go outside the MIDI range 0 to 127, or onto a string and fret the track cannot play.
- A guitar technique that cannot stay with a moved note is dropped, and the status line says which.
- A swing sign is heard but not drawn: the notes stand at their written place.
- A **.gp** save rounds the exact values as described above.
- The roll plays with the sound chosen under **All settings > Sound** (ScoreShaper's own sound at first), a quick preview.
- Repeats are shown once, as in the score; a **.mid** file writes them out.

## Audio input

**Audio** (the third item on the left rail, **Ctrl+3**) turns a recording of one instrument into a song you can open in the
Editor. You choose a sound file, say what is in it, ScoreShaper finds the notes, and you check them before the song can go
into a run. It works offline and sends nothing anywhere.

The result is a draft to correct, not a finished score. Read **What it cannot do** below before you rely on it. **F1** in the
Audio area opens this chapter.

> **Accuracy.** In our tests with generated music, 93-100% of the notes marked sure on a single line were right; on guitar
> and bass many notes are left for you to check. These tests used generated music only, not recordings of real players.
> Real recordings score lower. Drums: in the same tests about half of the hits found were right, and about three quarters of
> the real kick, snare and hi-hat hits were found.

### Get the Audio Add-on

Audio input needs the free **Audio Add-on**. It is a separate download of about 15 MB, free for the full version and for the
Demo, and it is not part of the ScoreShaper zip. It holds two finders made by others, Basic Pitch (Spotify) for the notes and
Beat This! (JKU Linz) for the beat, each used under its own licence; the add-on's **THIRD-PARTY-NOTICES.txt** lists them. They
were made from music whose licences we cannot vouch for, and ScoreShaper makes no claim about it.

1. Open the **Audio** area. Without the add-on it says "Audio input needs the free Audio Add-on". Press **Open the download
   page** to reach the ScoreShaper page on itch.io, and download **ScoreShaper-Audio-Addon-(version)-win-x64.zip**.
2. Right-click the zip, choose **Extract All**, and pick the folder that holds **ScoreShaper.exe**. The new folder
   **Audio Add-on** must sit right beside **ScoreShaper.exe**. If it ended up one folder too deep, ScoreShaper says which
   folder it is in and what to move.
3. Back in ScoreShaper, press **Check again**. The Audio area now shows the steps.

To update the add-on: close ScoreShaper, delete the old Audio Add-on folder, extract the new zip, start ScoreShaper again.

If the Audio area asks for the Microsoft Visual C++ 2015-2022 Redistributable (x64), install it from Microsoft (free), then press Check again; most PCs have it already.

If Windows or your security program holds back a file of the add-on, ScoreShaper says so: allow the file in its Properties
or in that program, then press **Check again**.

The add-on comes with a list of its files (**files.sha256**) and ScoreShaper checks every file against it the first time and when you press **Check again**; at later starts it looks that each file is there. If a file is
damaged or missing, ScoreShaper names it and says "Download the add-on again". A file it cannot read just then, for example while the add-on is still being unzipped or your virus scanner is checking it, is not called damaged: wait a moment, then press **Check again**. An add-on made for a newer or older
ScoreShaper says so too: download the matching one. The add-on of this version needs ScoreShaper 2.10.0 or later.

### The four stages

The Audio area shows four stages: **Sound file**, **What is in it**, **Find the notes** and **Check the notes**.

![The Audio area with a sound file chosen, "One instrument" selected and the Find the notes button](images/guide-2.10.0-audio.png)

1. **Sound file.** Press **Choose** (**Change** once a file is chosen) or drop a file onto the page. WAV, MP3, FLAC and M4A are read. The page
   shows the name and the length of the file.
2. **What is in it.** Choose one of three:
   - **One instrument**: guitar, bass or voice playing single notes only. Pick which one under **Instrument**.
   - **Chords**: guitar or piano playing chords. Pick **Guitar** or **Piano** under **Instrument**. The notes are found together
     and you check them in the Editor, the same way as single notes. Clean guitar works best; distorted chords find only about a
     third. Guitar chords get strings and frets and have at most six notes; a note with no place on the strings is left out and
     counted on the result page. Piano is one track in standard notation. No chord names are written. Each chord gets the
     loudness it was played with, as a dynamic mark (**p**, **f** and so on).
   - **Drums**: kick, snare and hi-hat. Toms and cymbals are not found.

   The page also says where the song will be saved: **Your songs \ From audio**. Under the choices a line reminds you that
   you check the notes in the Editor before the song can go into a run (not with **Drums**: there a line says to expect extra and missing hits and to listen to the song in the Editor first).
3. **Find the notes.** Press **Find the notes**. Finding takes about 30 seconds for each minute of sound; a progress bar
   and the time left are shown, and **Stop** ends it. When it is done, the page shows how many notes were found, how many are
   **sure** (all checks agree) and how many are **to check in the Editor**; a caution line names notes that were left out because
   the instrument cannot play them. With **Drums** it shows only the number of drum hits found; they are not checked. It also shows the **tempo**, the **time signature** and the **key**:
   - If the tempo sounds twice as fast or twice as slow, press **Half** or **Double** before you go on. Without drums this
     happens often.
   - The time signature is found from where the strong beats fall: **4/4**, **3/4** or **6/8** (a beat is an eighth note in 6/8;
     the tempo counts quarter notes, as the Editor does). The **Time signature** list marks the one found with "(found)"; pick another and the song is built
     again with it, and the bars keep their length (two bars of 6/8 make one of 4/4). What comes before the first strong beat
     becomes a short first bar (a pickup bar). When the bars of the recording are not all alike, a line says so until you pick a
     time signature. A single shorter bar moves all bar lines after it: the line then names the bar around which that happens, so
     that you can give it its own time signature in the Editor. When most bars seem to have five or seven beats, the line says
     that and none is marked "(found)".
   - The song follows the speed of the recording: a steady one gets one tempo, and where the playing speeds up or slows down
     a new tempo starts on a bar line.
   - A stretch with no clear beat (a free intro, a pause or a quiet passage) is counted at the speed around it, and a line
     by the tempo says that part of the song had no clear beat.
   - The key is suggested from the notes. Change it here or later in the Editor.

   **Later** and **Check the notes** save the song in **Your songs \ From audio**, named after the sound file (a number is added when that name is
   taken). Its file name carries no mark. The same line gives the number to type as **Audio start** when you add the recording to the song with
   **Add audio file…**: the song starts with whole beats, so its first bar can begin a little before the recording does.

   ![The Audio area when the notes are found: the number of notes, how many are sure and how many are to check, the tempo with a line that says ScoreShaper is not sure of it, the time signature and the key](images/guide-2.10.0-audio-result.png)
4. **Check the notes.** Press **Check the notes** to open the song in the Editor, or **Later** to leave it for another time.
   When there is nothing to check (drums, or no unsure note), the button is called **Open in the Editor**.
   **Start over** goes back to the first stage and saves nothing.
   Closing ScoreShaper asks first: while the notes are being found whether to stop, and on the result page whether to
   **Save** the song (as **Later** does), **Don't save** or **Cancel**.

   When the strong beats stand on the wrong beat of the bars, move the bar lines in the Editor: put one empty bar after the last bar, press **Ctrl+A** and
   choose **Rhythmic displacement**: **Later**, step length **1/4**, **Cut off**. The number of steps is the beats of a bar, minus the beat on which the strong
   beat stands now, plus 1 (strong beat on beat 2 of 4: 3 steps). Then delete bar 1 when it is silent. When a bar line would cut a group at a place that cannot
   be written, nothing is changed and the message names the track and the bar. **Undo** takes it back in one step.

### Checking the notes

A song made from audio opens in the Editor with a **check bar** at the top. It says how many notes are left to check, for
example "12 notes to check", and the song shows "12 to check" in the files panel.
Notes that are not sure are shown in a second colour with a dotted outline.

![A song made from audio in the Editor: the check bar with Previous unsure note, Next unsure note and Accept all unsure notes, and the unsure notes with a dotted outline](images/guide-2.10.0-audio-check.png)

- **Next unsure note** (**F8**) jumps to the next note to check; **Previous unsure note** (**Shift+F8**) goes back.
  Both go on from where the cursor is.
- **Keep note** and **Delete note** work on the unsure note under the cursor. With the cursor anywhere else they are off.
- **Keep note** (**Ctrl+F4**) makes the note sure as it is; **Delete note** (**Shift+F9**) removes it (the buttons of the same names are in
  **Details**). The **Check** menu in the menu bar has the same lines and **Accept all unsure notes** (**Ctrl+F9**).
- A note says why it is unsure, for example "Heard as …, but not all checks heard it at this moment". Keep it, move it, change it
  or delete it: any of these makes the note sure. With one instrument, a note that follows a slow bend or a slide is always unsure; a very quick one can look like a hammer-on. With chords ScoreShaper does not notice bends and slides, so check the notes around them yourself.
- Changing means a new string, fret, pitch or length, by typing, by a key or in the piano roll, and **Undo** brings the note back
  to the list. What only carries the music along leaves a note unsure, wherever it lands: a new time signature, the bar
  tools, moving, copying or deleting a track, a new tuning with **Keep the sound** (also by **Change instrument**), and the
  tools that change every selected note by one rule: **Half/double time**, **Quantize**, **Close gaps**, **Lengthen into gaps**,
  **Remove overlapping notes**, **Fix bar lengths**, **Arrange into bars**, **Rhythmic displacement**, **Transpose**, **Transpose
  diatonically**, **Refret**, and **Halve lengths** (**H**),
  **Double lengths** (**Shift+H**), **Shorten by** and **Lengthen by** on more than one note.
- **Accept all unsure notes** makes every note sure at once, without checking it. That is your choice: ScoreShaper has not
  checked them for you. **Undo** (**Ctrl+Z**) takes it back.
- **Move to track**, **Split chord by pitch**, **Split voices into tracks** and **Merge tracks as voices** take an unsure note
  along to its new track, still unsure.
- The copies the Editor keeps while you work (see **Save, rename and delete**) keep the list of notes to check, so a crash
  does not lose your place.
- When the last note is checked, the bar says "All notes are checked. Save the song and runs can use it." Press **Ctrl+S**
  to save. The bar then goes away; **Undo** of the last check brings it back.

### The run rule

A song with notes still to check does **not** enter a run. **Preview** lists it as "needs checking" with the number of
notes, and **Process** skips it. Once every note is checked and the song is saved, it is normal input.

A Guitar Pro file made from such a song by **Save**, **Export** or **Selection to new song** keeps the list of the notes it holds. A MIDI or
MusicXML file cannot keep it, and neither can notes you copy and paste: ScoreShaper then says how many of them are still
unchecked, and a run uses them.

Strings, frets and playing marks of a song made from audio are ScoreShaper's choice, not the player's.

### What it cannot do

- The channels of a sound file with more than two are mixed into one; for one instrument alone, export its channel as a file of its own.

- **Full band mixes** are not supported. Use one instrument at a time.
- **Hum** in the pauses (the mains hum of an electric guitar or a cheap cable) can become low notes. Very soft hum is left out.
- **Chords** are found less well than single notes, and ScoreShaper makes no claim about how many are right. A recording of
  chords can be refused with a sentence when a bar would hold too many notes; try it again with half of the recording.
- **Very low notes:** with **Bass**, notes are found down to the low B string of a five-string bass; with **Guitar** and **Voice**, down
  to the low E string of a bass. A lower note is missed or can come out an octave too high.
- **Bends, slides and vibrato** become extra notes; in chords they are not noticed. Playing marks (palm mutes, hammer-ons, pull-offs, let ring, harmonics)
  are not found.
- **Very short notes** such as ornaments, with **One instrument**, are written one after the other. A note that has no room
  beside its neighbour is left out and counted on the result page.
- **Fast runs:** notes shorter than about 0.06 seconds (32nds from about tempo 130) are left out, and in quick sixteenths some
  notes are missing or need checking. Play the passage slower for the recording if you can.
- **Short gaps** between the notes of **One instrument** are not written as rests: a note lasts until the next one when the gap is
  shorter than 0.08 seconds (at a slow tempo, than a 32nd note), and a beat is written no finer than 16th notes unless the notes
  heard need it. A longer pause stays a rest.
- **Strings, frets and tuning** are ScoreShaper's choice: it picks one playable way, and the lowest note decides between
  standard tuning and a lower one (for a guitar six strings tuned lower, or a seventh and eighth string when the music goes
  below C). A few unsure notes below the normal lowest string do not decide: they are left out and counted on the result page.
  The player may have played it differently.
- **Drums** give only kick, snare and hi-hat. Toms and cymbals are missed. About half of the hits found in our tests were
  right, and about three quarters of the real kick, snare and hi-hat hits were found.
- **Tempo** can come out at half or double speed, and very fast runs can give a wrong tempo. Use **Half** or **Double**.
- **Time signatures** other than 4/4, 3/4 and 6/8 are not found; a song that changes its time signature gets one for the whole song, and a single shorter bar moves all bar lines after it.
- **Long files:** a sound file longer than 10 minutes is refused with a sentence that says to cut it into parts, and a file too big for the
  PC's memory gets its own sentence. A file recorded at a low sample rate (under 16 kHz) is read, with a note on the result page that high notes may be missing.
  Other files that cannot be read (damaged, empty or of a kind ScoreShaper does not know) say so in plain words and nothing is saved.
- **Recordings out of tune:** the notes are measured against A = 440. When a tape runs too slow or too fast, or the instrument is tuned between two notes, correct the speed or pitch in an audio program first.
- **Real recordings score lower** than the generated music we tested with. Expect more notes to check and more mistakes
  among the notes marked sure.

### Audio in the Demo

The Demo makes songs from audio like the full version, one sound file at a time. Each sound file made into a song uses one
of the Demo's 5 songs; the same sound file can be used again. In the Demo Editor,
checking the notes and playing the song work, but your checks cannot be saved (see **Demo and Full**). To keep your checked
notes, you need the full version.

## Settings reference

Press the gear at the top right (**All settings**) to see every group of settings. Changing any setting turns the preset into
**Custom** (**Reset to the preset** at the top of the window puts the settings back to the preset), except the save folder, **Reopen last song**, the texts for new songs, **Velocity step**, the **Look** page, the songs folder, **Include subfolders**, the file types, **Minutes between backups**, **Gap between dragged parts**, **Use all processor cores** and **Verify files**: they belong to you and your PC, so choosing a preset never changes them and changing them does not make the preset **Custom**; **Save as preset…** (under the three-dot button next to Process) keeps your own mix under **My presets**. The ready presets also leave **Paper** as it is; a preset of your own brings the paper you saved with it. The same window lists your saved presets: pick one to rename it (type the new name and press **Rename**) or **Delete** it.

Every page that changes the result starts with a **Result:** sentence that says in plain words what its settings do to a song; it changes as you change a setting.
A setting that does not apply is greyed, with the reason under it.

**Songs and files** – the songs folder, whether folders inside it are read, the file types that are read, the save folder, how often the Editor keeps backup copies, **Transcriber** and **Copyright** (written into every new song in the Editor), **Reopen last song** (off at first), **Velocity step** (how many points **Shift+Up** and **Shift+Down** change the selected notes by), **Stored results** of the Analyzer (how much it keeps on this PC, and **Empty the store**; your songs are not changed, and the next analysis reads them again), and at the end **Reset all settings** and **Show settings folder**. **Reset all settings** asks first, then puts every setting back to what a new install has, also the values typed last in the tool windows; your songs, the songs and save folders, the key chosen for each song, the recent songs, your saved presets, patterns, tunings, bends, tables, kits and maps, track colours, templates and backup copies stay. **Show settings folder** opens the folder where ScoreShaper keeps its settings and saved presets. Close ScoreShaper before you copy or change files there.

**Split** – how songs are cut. Each method is a row and the number sits in the row: Whole song, Every [N] bars, Every [N] beats,
By sections (markers in the file or found from the music), Between repeat signs, Into [N] equal parts, At [N] empty bars in a row.
Also on this page: trim empty bars at the start and end, leave out silent parts (a part in which the saved tracks play
no note, or a single bar in which a note only rings on, is not written), and write out repeats as plain bars, in the order in which the song plays them (a song that would get longer than 10,000 bars this way fails and says so). A pickup bar that comes again this way, or in a speed-up file, stays as short as it is: it is written as a bar with its own time signature (for example 1/4). When no time signature can show its length, it plays as a full bar and the part says so. The closed group **Fine tuning** holds the rules for the length of parts:
**Shortest part (bars)**, **Longest part (bars)**, keep repeats whole and allow a shorter last part.
A part shorter than the shortest part joins the part before it (the first part joins the next one); with Every N bars the
shortest part is never more than the number in **Every [N] bars**. With At empty bars a phrase between two silences stays a part of its own. A part longer than the longest part is cut at the best place inside it; a 4-bar place is passed over when the rest after it could no longer be cut into parts within both limits.
The preset **Practice parts between repeat signs** sets the shortest part to 1 bar, so every repeated block gets its own part.
Keep repeats whole never cuts between repeat signs unless that stretch is longer than the longest part. A part keeps every repeat it holds completely, also a repeat inside a repeat, and gets a start sign where a repeat without one begins in it. Where a part is cut inside a repeat, or bars inside it are left out, the sign is taken off and the part says so; this alone is not something to check. A **D.C.**, **D.S.** or **To Coda** stays in a part only when the part holds the places it needs as the song has them (a D.C. needs the song's first bar); otherwise the jump and its signs are taken off and the part says so, which alone is not something to check either. A speed-up file keeps no jump, because a jump would go back to the slowest round. Every N beats writes out a bar with the percent sign as the notes it plays. Every N beats counts beats, not bars (a beat is a quarter note, and a dotted quarter in 6/8, 9/8 and 12/8); parts never
cross a bar line. **Use section markers** and **Detect sections** (group **Sections**) work for every method except Whole song
and Every N beats: markers written in Guitar Pro name the parts (with By sections they also start a new part; a section shorter than Shortest part joins its neighbour), and sections
found from the music are used by By sections and to choose where a long part is cut.

**Repeats** – music that comes back inside a song is a repeat (P1, P2 … in the results). Words do not count, except when PDF sheets are made: then a verse with other words stays. **Match by** compares notes
and rhythm (pitch and timing only; a muted hit (x) has no pitch and matches only another muted hit) or exact (also playing techniques and dynamics); **Match transposed** and
**Match octaves** also count the same music moved up or down; **How alike** (50–100%) is how many of the notes of each bar must
match, and 100% means exactly the same notes. Leaving out repeats always compares all tracks of a part together. **Shortest repeat (bars)** and **Longest repeat (bars)** set how many bars in a row count as a
repeat: 2 means repeats of 2 bars or more count, and to give every one-bar riff its own number, set this and Longest repeat to 1. **Remove** chooses what is left out:
**Off**, **Repeated bars** (repeated bars in the whole song, before cutting), **Repeated parts** (whole parts that sound like
an earlier part; nothing is cut out of a part) or **Both**; each choice has a line that says what it does. A setting saved by an
earlier version as "After split" still works as before and shows as a fifth choice, **After cutting (older setting)**, only while it is the saved choice; choosing another choice hides it again. **Repeats to keep** and **Which repeats** say how many times each repeat stays and whether the first or
the last stays. **Also across songs** does not write a part whose music is the same as a part of another song (or
another track of the same kind of instrument); **Which repeats** says whether the first or the last is kept. With **Off**, a part that comes back in the same song and track is written again. It works in this run or in an earlier run into
the same save folder, uses Match by, Match transposed and Match octaves, and does not use How alike.

**Tracks** – which tracks are kept: tick the tracks of the first song, or type a rule under **Keep tracks** (All, families such as Guitars, Bass,
Drums, Keys, Vocals, track numbers like `#1, #2-4`, or names in quotes); the boxes and the typed rule always match. Ticking
writes the rule with the track names in quotes, so it applies by name to every song (with track numbers when the names cannot say exactly the ticked tracks). A name in quotes takes every track whose name contains it: "Guitar" also takes Rhythm Guitar. A number is never cut in two ("Guitar 1" does not take Guitar 10). When your songs name their tracks differently, type the families instead, for example Bass, Drums. A song in which a quoted name finds no track, while tracks are left out, gets a note that names what was saved and what was left out. Without a songs folder the page says
"Choose a songs folder to see its tracks" and the rule applies by track name or number to every song. A name in quotes that version 2.10.0 or older saved with broken
letters still picks its track. Also: which tracks decide
the cuts, one file for all tracks or per track or family, and track changes (remove, keep only, copy track, rename, reorder,
merge, split by pitch). A merge keeps every note at its height, with its harmonics, ties, slides and hammer-ons; when a note cannot stay like that on the first track’s strings, the message names its bar and nothing is merged. A voice that plays the same as an earlier one is written once, and a note says in how many bars. In playback and MIDI files a slide or bend of one guitar then also moves the notes of the other guitars that sound at the same moment, because a track has one pitch control. The Guitar Pro file and the sheet are right. Split by pitch takes the slide or hammer-on off a note whose next note went to the other track, and says how many. The merged track plays the first track’s sound, volume and pan, a percent sign (repeat the bar before) that not every merged track has is written out as its notes, and a text, chord name or lyrics on a rest stay while the bar has a free voice. The drop-down names are Remove, Keep only, Copy, Rename, Reorder, Merge and Split by pitch. Each track change reads as a numbered sentence ("1. Remove tracks Drums"); **When** (before or after
splitting) shows only when songs are cut, and with Whole song while a change is saved as After split; the changes before the split are done first.
**Look for repeats in** chooses the tracks that are searched for sections, empty bars and repeats: the saved tracks,
all tracks, or the tracks you type in **These tracks**. Bars that repeat in the searched tracks are left out of all files, also where another track plays something new. With the saved tracks and one set of files per track or family, all of them share the song's sections, so Section B is the same music on every sheet.
A track's family comes from its sound (a "Choir Aahs" sound is a synth pad, and a track named choir on a voice sound
is one too), but a track counts as Vocals when its name says so (Vocals, Voice, Vox, Voc.),
or when its name names no instrument and it plays one note at a time with lyrics under most notes or uses the "voice"
synth sound.

**Pitch** – **Mode** moves every pitched note (drums stay) by semitones, or each song from its own key to the chosen key (**Target key**);
**Direction** Nearest takes the shorter way (up to 6 semitones) and the other way when a note does not fit, Up and Down
always go that way. **New tuning** changes strings and frets, not the sound (**Custom tuning** takes the notes you type); with Same frets the strings follow a
transposed song, so the fret numbers stay. **Retune tracks** says which tracks are retuned (not used with Same frets).
The **Speed** group holds the practice speeds (**Speeds (%)**). See also the tutorials.

**Notation** – which extras stay in the new files (lyrics, chords, section markers, texts above the notes, dynamics, playing techniques)
and the **Printed sheets** settings (paper, what to show, note size, bars per line, **Fit at least 2 bars per line**); five rarely used sheet settings are in the
closed group **Advanced**: **Simplify rests**, **Hide extra voice**, **Multi-bar rests**, **Hide empty staves** and **Join tiny rests (MIDI files)**. Whether PDF sheets are made is set on the **Output** page. Without playing techniques a natural harmonic
is written as the plain note of the same pitch; where the strings have no place for it, it stays a harmonic and the results say how many did.

**Output** – Save as (Guitar Pro + MIDI, Guitar Pro, MIDI, MusicXML, Text tab, Catalogue only), PDF sheets, One PDF per song (all parts), folder per song and
**Folder per track**, family folders (Guitars, Bass…), the file name pattern (`{song}`, `{part}`, `{section}`, `{start}`, `{end}`, `{key}`, `{tuning}`, `{bpm}`,
`{level}` …, where `{key}` is the key of the song, `{bpm}` the tempo of the part and `{level}` the level of the song; a misspelled name is marked in red and a grey line shows an example), and **If file exists**, what to do then (skip, overwrite, add a number; parts or songs that get the same name in one run are told apart by a number such as "(2)", given in the order of the songs, and the choice applies to that numbered name, so without {song} and without a folder per song the songs of one folder are made one after another; Skip makes a file again that is empty or holds only zeros, as a power cut can leave one; a save folder so deep that a path would be longer than 259 characters fails the song with that reason), and under **Dragging** and **Processing**: **Gap between dragged parts** (see The results); **Use all processor cores** works on several songs at once; with more than two cores it leaves one free for Windows. On a PC with two cores both are used: switch it off when you want to do something else during a run; **Verify files** opens every new file again (also each PDF) and checks it: bars, tracks and notes in Guitar Pro files, readable and complete in the others; a file that fails is deleted and named in the results. Switch it off only to save time on a very large run. With **Catalogue only** no song files are written, so the sheet, folder, file name, file exists and verify settings are greyed, and **Write catalogue** is greyed and on: the catalogue is always written. The practice speeds are on the **Pitch** page.

**Library** – **Identical files**, **Exact copies** (files with exactly the same content: Keep, Skip, or Recycle Bin, where Process asks first and
one file always stays: a song that is already saved, else the shortest name, then the oldest, then the first by path), **Skip same music**, catalogue and filters.
The **Tunings** and **Keys** filters are drop-downs of the values found in your songs, read in the background when the page opens
("Reading songs…", with a **Stop** button); a typed value still works, and keys are written like C/Am. **Lowest tempo (BPM)** and **Highest tempo (BPM)** use the tempo a song plays the longest; **Lowest level** and **Highest level** use the level from 1 (easy) to 10 (hard), worked
out from the speed of the fastest track and the number of playing techniques (bends, slides, harmonics and so on) in the whole song; drums do not count, and a short solo on a track of its own counts too.

**Look** – the **Theme** (light or dark window, or as Windows has it), the **Main colour** (of Process, the play line and selected notes) and **Motion** (whether notices fade in).

**MIDI input** – the MIDI keyboards that are connected, each with a switch to use it in the piano roll and the score, and **Recording**
(**Timing offset** and **Tidy takes**).

**Editor keys** – your own key for any action of the Editor: find the action, press **Change**, then the key; **Reset** and **Reset all** give the standard keys back.

**Sound** – which sound plays: **Windows (simple)**, the sound that comes with Windows, or **ScoreShaper (fuller)**, fuller instruments that ScoreShaper plays itself. ScoreShaper's sound is the one used until you choose otherwise; it loads at the first **Play** (a short note says "Loading sounds…"), so the Editor opens as fast as before. It plays through your speakers like any other program, so nothing else loses its sound. **Sound bank in use** names the instruments that are played: ScoreShaper's own bank comes with the program (the **Sounds** folder next to ScoreShaper.exe; keep it there). **Choose a sound bank…** lets you pick another bank file (a file that ends in .sf2); a file that is not a sound bank, or is damaged, is refused with a sentence and the bank in use stays. **Use the built-in bank** puts ScoreShaper's own bank back. If the bank is missing or your speakers cannot be used, Windows' sound plays instead and a sentence says so. Speakers that failed (pulled out, or busy) are tried again at the next **Play**, and a **Play** also follows the speakers or headphones you have chosen in Windows meanwhile. The bank is also the one of **Export as audio…**, with either sound. The choice belongs to you, not to a preset, and is the same for the Editor, the piano roll, a MIDI keyboard and the other players; **Stop all sound** stops it as well. The play line follows the delay of the sound by itself, so **Play line later** keeps its meaning. Each line of sound.log ends with the sound that played (Windows or ScoreShaper).

## Presets

ScoreShaper comes with 41 presets in groups: **Practice parts**, **Print sheets**, **Leave out repeated music**, **Whole songs**,
**Instruments**, **Play-along backing tracks**, **Track changes**, **Key, tuning and speed** and **Song library**.
Each preset shows one plain sentence about what it does. Presets are named by the result you get.

For a song with two guitar tracks, **Practice parts of about 16 bars, repeats left out, one set of files per family** gives one
guitar file; set **Files** on the **Tracks** page to "File per track" to get two.

### Old preset names

| Old name | New name |
|---|---|
| Split + match + remove duplicates | Practice parts of about 16 bars, repeats left out |
| Every 4 bars | Practice parts of 4 bars |
| Every 8 bars | Practice parts of 8 bars |
| Every 16 bars | Practice parts of 16 bars |
| Every 32 bars | Practice parts of 32 bars |
| Practice loops: 4 bars, each once | Practice parts of 4 bars, repeats left out |
| Every beat | Practice parts of 1 beat |
| Every 2 beats | Practice parts of 2 beats |
| Every 2 beats, each once | Practice parts of 2 beats, repeats left out |
| Practice loops of 4 bars, repeats left out | Practice parts of 4 bars, repeats left out |
| Practice loops of 1 beat | Practice parts of 1 beat |
| Practice loops of 2 beats | Practice parts of 2 beats |
| Practice loops of 2 beats, repeats left out | Practice parts of 2 beats, repeats left out |
| By sections | Practice parts by section |
| Each section once | Practice parts by section, repeats left out |
| By repeats | Practice parts between repeat signs |
| By empty bars | Practice parts cut at empty bars |
| Equal parts | Practice parts of equal length, 4 per song |
| Printable practice sheets, one per instrument | Printable practice sheets, one per family |
| Printable practice sheets per instrument | Printable practice sheets, one per family |
| Printable practice sheets | Printable practice sheets, whole band on one sheet |
| 1-bar riffs, each once in all songs | 1-bar riffs from all songs, repeats left out |
| Remove duplicate Patterns | Whole songs, repeats left out |
| Remove duplicate Patterns in any key | Whole songs, repeats left out in any key |
| Whole song → MIDI | Whole songs as MIDI files |
| Whole song → Guitar Pro | Whole songs as Guitar Pro files |
| Whole song, repeats written out | Whole songs, repeat signs written out |
| Plain notes only | Whole songs, plain notes only |
| Whole songs, one file per instrument | Whole songs, one file per family |
| One file per instrument | Whole songs, one file per family |
| One file per track | Whole songs, one file per track |
| Split guitar, bass and drums separately | Practice parts of about 16 bars, repeats left out, one set of files per family |
| Split every track separately | Practice parts of about 16 bars, repeats left out, one set of files per family |
| Split every instrument separately | Practice parts of about 16 bars, repeats left out, one set of files per family |
| Practice parts of about 16 bars, one set of files per instrument | Practice parts of about 16 bars, repeats left out, one set of files per family |
| Practice parts of about 16 bars, repeats left out, one set of files per instrument | Practice parts of about 16 bars, repeats left out, one set of files per family |
| Guitars only | Whole songs, guitars only |
| Bass only | Whole songs, bass only |
| Drums only | Whole songs, drums only |
| Backing track without guitars → MIDI | MIDI backing track without guitars |
| Backing track without bass → MIDI | MIDI backing track without bass |
| Backing track without drums → MIDI | MIDI backing track without drums |
| Split track by pitch | Tracks split into low and high at middle C |
| Merge tracks | Guitar tracks merged into one track |
| Standard track order | Tracks in standard order |
| Move every song to C/Am | Songs moved to C Major |
| Songs moved to C/Am | Songs moved to C Major |
| Retune to standard | Songs retuned to standard tuning |
| Retune to Drop D | Songs retuned to Drop D |
| Practice loops at 70, 85 and 100% | Practice parts of 4 bars at 70, 85 and 100 percent speed |
| Practice loops of 4 bars at 70, 85 and 100 percent speed | Practice parts of 4 bars at 70, 85 and 100 percent speed |
| Library catalog only | Catalogue of all songs, no new song files |
| Catalog of all songs, no new song files | Catalogue of all songs, no new song files |

Before version 1.2.2 the presets had the old names. A saved setup (the settings the app remembers, or a settings file)
still works with them and gives the same files as before. The three old "Split ... separately" presets became the one preset
**Practice parts of about 16 bars, repeats left out, one set of files per family**; the old
names "Split guitar, bass and drums separately" and "Split every track separately" still set the matching
choices (only guitars, bass and drums; one file per track). A saved setup with one of these two old names opens
as **Custom**, because its values differ from the new preset.

## How your files stay safe and correct

- Song files are only read by the three steps. The Editor writes a song only when you save, asks before it replaces a file, and moves the old file to the Recycle Bin. Exact copies are only ever moved to the Recycle Bin, never deleted.
- Every new file is written to a temporary file, opened again and checked (bars, tracks and notes; MIDI with a
  strict reader; PDF sheets for completeness and page count) before it counts as done (while **Verify files** is on, as it is to begin with; **All settings** > **Output**).
- Every transposed or retuned song is compared note by note with the plan; a song that would change any note
  wrongly fails instead.
- Every printed sheet is compared note by note with its part.
- A report lists every part, its original bars and anything unusual.
- MIDI has 16 sound channels, one of them for the drums. When a song's tracks have channel numbers that do not fit, so that
  one track would take over the sound of another in Play, WAV and MIDI files, ScoreShaper numbers them again as it opens
  the song. Only a song with more tracks than channels has tracks that share one; when different instruments must share,
  a warning says so.

## Demo and Full

The free **Demo** is for trying ScoreShaper on a few songs of your own. It has these limits:

- **Process** saves 5 songs in total on a PC, over all runs. Songs made from sound files count too. Damaged songs and songs that a
  filter, **Skip same music** or "nothing to save" left out use none of the 5.
- You can process the songs you used again as often as you like, also with other settings or after you renamed or moved them. A song whose
  file you changed in another program counts as a new song.
- The Start page says how many are used, for example "Demo: 3 of 5 songs used". With 7 songs, Process saves 5 and lists the
  other 2 as skipped with the reason "Over the Demo limit".
- **Preview** covers the first 10 songs of the songs folder, by name, and marks the songs past the limit.
- Every page of a PDF sheet carries a small line under the page number: "ScoreShaper Demo" and the address of the ScoreShaper page.
- The catalogue, each riff once in all songs (**Also across songs**) and **Watch folder** are shown, but work only in the full
  version. The two presets that need them carry the mark "Full version". Settings saved by the full version keep these choices; the
  Demo runs without them and says so, and it does not run **Save as: Catalogue only**.
- The Editor does not save, export or print, and it never renames or deletes a song (see below).

Use the Demo to see your own songs come out right, and to test that ScoreShaper starts on your PC, before you
buy the full version. The full version has none of these limits (one payment, free updates, 14-day refund).

When you have the full version: unzip it into its own folder and start **ScoreShaper.exe** there. Your settings,
presets and finished files stay. Move the **Audio Add-on** folder over if you use it, then delete the Demo folder and
its shortcut.

The **Editor** is in the Demo too: it opens, edits and plays songs, but it does not save, export or print, it never renames or
deletes a song, and it keeps no backups. See [Editor](#editor).

## Questions and problems

**Windows says "Windows protected your PC".** Click **More info**, then **Run anyway**. The program is not signed
with a paid certificate, so Windows shows "Unknown publisher"; it needs no installer and no administrator rights, and
works offline. Windows asks once for each downloaded copy, and again for a new version.

**Windows shows an older box "Open File - Security Warning" with Run and Cancel.** Click **Run**. It appears when
another program, not Explorer, starts the file.

**Windows blocks it and offers no "Run anyway".** Your PC uses Smart App Control, which blocks every unsigned program;
Windows offers no way around it for one program, so ScoreShaper cannot run on that PC. To see whether it is on, open
Windows Security, then **App & browser control**, then **Smart App Control settings**. Please do not switch Windows
security off for ScoreShaper. Write to scoreshaper@gmail.com or leave a comment on the ScoreShaper page on itch.io within 14 days of your purchase for a full refund. The free Demo shows
whether it starts on your PC before you pay.

**Why does a song say Failed?** The results give the reason in the row: a damaged or unusual file that cannot be
read, or a song in which a note of a saved track cannot be played after a change (see the next question). The rest of the run carries
on. When the song itself cannot be read or changed, nothing is written for it. When only one part goes wrong, the other
parts are saved, and the row names the part that failed. See [Which song files can I use?](#which-song-files-can-i-use).

**Process saved only 5 songs, or says that the songs of the Demo are used.** You are using the Demo, which saves 5 songs
in total. You can process those songs again; for other songs you need the full version. See [Demo and Full](#demo-and-full).

**How do I change to a new version?** Close ScoreShaper. Unzip the new version into its own folder and start
**ScoreShaper.exe** there. Your settings, presets and files stay. If you use the **Audio Add-on**, move its folder over
(when the new version says it is too old, download the new one). Then delete the old folder and its shortcut.

**How do I remove ScoreShaper?** Close ScoreShaper and delete its files: the folder `ScoreShaper-<version>` from the zip, or,
when you put **ScoreShaper.exe** into a folder with other things, only the files that came with it. Delete its shortcut too.
To remove your settings, presets, templates, logs and backup copies as well, press Windows+R, type `%AppData%`, press Enter
and delete the folder `ScoreShaper` there; then do the same with `%LocalAppData%`. ScoreShaper also unpacks about 20 MB of
its own files for each version into the folder of temporary files. To delete them, close ScoreShaper, press Windows+R, type
`%TEMP%\.net`, press Enter and delete the folder `ScoreShaper` there. You can do this at any time, also after a change of
the version: ScoreShaper makes what it needs again at the next start. Your songs and results are in your own folders and
stay. The Demo and the full version share these three folders.

**Why are my .xml files ignored?** Plain `.xml` is off by default because many other programs use that ending too.
Tick **MusicXML as .xml** under **File types** (the line under the songs folder on the **Your songs** card) to read MusicXML saved with that ending.

**Why does Retune or To key refuse so many songs?** Every note of a saved guitar or bass must still be playable after the change: on
the lowest string, and not above fret 24. A song with such a note that cannot be placed fails with the bar and note named,
and nothing is written for it. Songs in low tunings with high solos fail most often. A chord that one hand could reach before and cannot after the change does not fail the song: the song is written, and its row names the track, the number of such chords and the first bar. For a move to another key try
**Same frets** under **Retune**, or another key; for a retune choose a tuning that is not higher than the song's own. See [Move every song to one key](#move-every-song-to-one-key).

**What does "Same music as Part 9" mean?** The part has exactly the same music as Part 9, so it is left out and you
practice that riff once. The part is shown as skipped, not as an error. The file named after "saved as" holds that music.

**My songs are in OneDrive.** A song that is only in the cloud needs the internet the first time; the Library page does not download it for its tuning and key lists and says how many it left out. To have the songs on your PC, right-click the songs folder in Explorer and choose **Always keep on this device**.

**Some files failed.** A few damaged or unusual files cannot be read; the results give the reason for each and the
rest of the run carries on.

**A save, backup or open fails with a short sentence.** ScoreShaper says in plain words what went wrong and what to do, and names the file. "It is read-only or open in another program" means: close the file in the other program (or clear its read-only mark), then try again. "The disk is full" means free up some space. "The folder or drive is not there any more" means check that it is connected, or choose another folder. "The path is too long" means choose a folder with a shorter path. Anything else says "an unexpected problem": try again, and if it happens again write to me through **Help → Support** and say what you did; the technical text of the error is only in `log.txt`.

**A PDF sheet is missing.** The results show "PDF sheet not made" with the reason; the part's other files are
complete. Write to me through **Help → Support** and say which song it was.

**catalog.csv or report.csv opens in one column in Excel.** Open `catalog.html` in your browser instead, or import the
file: in Excel choose Data, Get Data, Query Options, Regional Settings and set the language to English (United States), then
Data, From Text/CSV with comma as delimiter. Without the first step an Excel that writes 3,5 can turn 3.5 into a date or into 35.

**Where are my settings and logs?** Settings and presets: `%AppData%\ScoreShaper`. Next to `settings.json` the Editor's score tools keep a few small files of their own, made when you first use the feature: `demo-songs.json` (the songs the Demo saved; only the Demo makes it), `tool-settings.json` (the settings each tool had when you last used it), `remap-tables.json` (saved pitch tables), `bend-presets.json` (saved bends), `pattern-library.json` (your patterns), `tunings.json` (your tunings), `track-ranges.json` (the pitch ranges you set, by song file) and `keyswitch-maps.json` (saved keyswitch maps). There are also `custom-scales.json` (your scales), `kits.json` (your drum kits), `song-parts.json` (the parts of songs), `track-colours.json`, `backing-audio.json` (the audio file added to a song), `window.json`, `chord-box-window.json` and `kit-map-window.json` (where windows were) and the folder `templates` (your song templates). Delete one to start that part again from nothing. To move everything to another PC, close ScoreShaper on both computers first. Then copy the whole folder `%AppData%\ScoreShaper` to the same place on the new PC and start ScoreShaper there. If ScoreShaper is open while you copy, it writes its own settings over yours when it closes. After a crash, start the old ScoreShaper once and save the restored song before you copy, because backup copies are in another folder (`%LocalAppData%\ScoreShaper`). Only one ScoreShaper window runs at a time: starting it again brings the open window to the front. A file that another program holds so that it cannot be read is left as it is, and a damaged file, or one of a newer version, is kept as a dated copy before a new one is written. The same goes for `settings.json` and `presets.json`: the copies are named like `settings.damaged-2026-01-31_18-00-00.json` or `presets.from-newer-version-…json`, a notice at the start says when one was made (with **Show settings folder**), and content that is kept already is not copied again. Problem logs:
`%LocalAppData%\ScoreShaper\logs` (Help → Support → Open problem logs).

**Can I use it for teaching or paid work?** Yes. The licence allows private and commercial work, for example
preparing practice material for your pupils. See Help → Licence agreement.

### In the Editor

**I press Play and hear no sound.** In the track strip look whether **M** is on, or **S** on another track, whether the volume is 0, and whether the track is hidden while **Mute hidden tracks** is on; when no track with notes can be heard, the Editor says "Every track with notes is muted, so you hear no notes. Press M or S in the track strip to hear them again." Then check that Windows does not send the sound to other speakers, and look under **All settings**, **Sound**. See [The screen](#the-screen) and [Settings reference](#settings-reference).

**The line on the page runs ahead of the sound.** Choose a delay under **More** (the button with the three dots), **Play line later**. See [Play](#play).

**Why is a note red?** It is outside the range of the instrument of its track; **Tools**, **Strings and tuning**, **Pitch range** sets that range. See [Strings and tuning](#strings-and-tuning).

**What do + and - over a bar mean?** The bar is too long (**+**) or too short (**-**). **Fix all** in the list corrects the bars it can and names the others; **F4** only takes the signs away. See [The screen](#the-screen).

**Notes from a MIDI file are on strings I would not use.** Select them, then **Tools**, **Refret selected notes…**, or use **String** in **Details** for one note. See [Strings and tuning](#strings-and-tuning).

**A track is gone from the page.** Tick it in the track strip, or choose **All tracks** in the **View** menu under **Part**. When it is missing only on some lines, switch off **Hide empty staves**. See [The screen](#the-screen).

**My MIDI keyboard does nothing.** Open **All settings**, **MIDI input**, and switch the keyboard on; when its line says **In use by another program**, close that program. To write notes with it, switch on **MIDI keyboard** in the **Note** menu. See [MIDI keyboard in the score](#midi-keyboard-in-the-score).

**A song made from a recording is left out of a run, or counts twice as fast.** Check the notes in the Editor first (**F8** goes to the next one) and save the song; on the result page of the Audio area press **Half** or **Double**. See [The run rule](#the-run-rule) and [Checking the notes](#checking-the-notes).

## Support

Write to scoreshaper@gmail.com or leave a comment on the ScoreShaper page on itch.io (Help → Support has the link). I reply within 1 week. Please say what you did
and what happened, and paste the support details (the **Copy support details** button on that page copies the version and Windows
details, nothing personal). Comments there are public, so please do not paste log files or folder names: if I need the `log.txt` and
`report.csv` files of the run (in the newest folder inside `_reports`) or the newest file whose name starts with problem- in the problem logs folder, I reply with how to send them.

**Help → About** shows the version, the copyright and two links: the product page and Support. It also names the open-source parts ScoreShaper is built with (alphaTab, DryWetMIDI, SkiaSharp, MeltySynth, NAudio, the GeneralUser GS sound bank and the Bravura music font); **Help → Third-party notices** has their licences. In the Demo it also has one line with a link to buy the full version.

**"ScoreShaper hit a problem".** If the program meets an error it did not expect, it shows this box, saves the details in the problem logs folder and stays open; your song files are not changed. With a song open in the Editor, look at it before you save it: your last step may be done or not.
**Copy details** copies the version, Windows and the details of the error for when I ask for them (do not paste them into a public comment), **Open problem logs** opens the problem logs folder, and **Close** closes the box. In the copied details your Windows profile folder is shown as `%UserProfile%`. If a problem in background work ever has to close the program, it cannot show this box; the next start then says "ScoreShaper closed because of a problem last time" and offers **Support** and **Open problem logs**.

## Keyboard and screen readers

- **F5** runs **Preview**, **Ctrl+Enter** runs **Process**, and **F1** opens this guide.
- **Keyboard shortcuts** in the Help menu, and in the Editor's **View** menu, lists every key and lets you search it. **Up**, **Down**, **Page up** and **Page down** scroll the list, also while you type in the search box. Menu lines
  show their key at the right, and buttons show it in their tooltip.
- **Tab** and **Shift+Tab** move through the boxes and buttons in the order you read them: each box comes before its **Change…** button.
- **Space** plays the selected part, also when the notes strip has the keyboard focus.
- In **All settings** a screen reader also reads what a setting does, why it is greyed and what is wrong with its value.
- Every box, list and table has a name for screen readers, and a greyed box or button still shows a tooltip that says why it is off.
  The notice above the results and the count at the end of a run are announced.
- Every key of the main window and of the Editor is listed under [All the keys](#all-the-keys).
- To make everything in ScoreShaper larger, raise the display scale in Windows: **Settings**, **System**, **Display**, **Scale**.
- **Insert** is the command key of Narrator and NVDA, so a screen reader takes it before the Editor does. In NVDA press **Insert** twice quickly, or
  **NVDA+F2** and then the key. In Narrator press **Narrator+3** (standard layout) and then the key, or let only **Caps Lock** be the Narrator key in the
  Windows settings. You can also give the actions other keys in **All settings**, **Editor keys**. **Insert mode**, **Insert bar**, **Add track** and, in
  the piano roll, **Add a note at the cursor** are in the menus too.

*Guitar Pro is a trademark of Arobas Music. ScoreShaper is an independent product and is not made, endorsed or
supported by Arobas Music.*

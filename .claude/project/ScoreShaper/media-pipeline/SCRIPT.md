# ScoreShaper videos: the script

Written 2026-12-25, from scratch. It replaces `../archive/SCRIPT-2026-12.md`.

One presentation, 12 how-tos and 20 shorts. The owner approved the tone on 2026-12-25. Nothing is captured yet; capture waits for the bug-fix release (SS-QB-RELEASE).

The presentation shows the complete application. It is not an update video: no "new in", no version number on screen, no
comparison with an older version.

## Caption rules

- The presentation keeps to one folder and one song. A how-to or a short has one song and one job.
- A caption says something the picture does not already show. If the picture is enough, there is no caption.
- A line that could be about any app is cut. Real song names, real numbers. A number in `{braces}` comes from the captured run and is
  never typed in by hand.
- No made-up story ("our singer", "my band"). Only what is true and on screen.
- Banned: question hooks, slogans, lists of three, "not just X but Y", colon reveals, dashes and arrows, and the words every,
  effortless, powerful, seamless, simply, easily, new.
- Up to 60 characters, on screen at least 2.5 s. Uneven lengths.
- At least 60 s of the presentation has no caption.
- Two limits are said on screen: notes found in a recording need checking, and what the Demo does not do.

`node media-pipeline/check-script.mjs` checks the lengths, times, banned words, song files and feature coverage.

## Who watches

Ten made-up viewers. They stand for the people the app is for; they are not customer research. A script is read once as each of
them before it is captured. The second column is what that viewer must have got from the presentation.

| Viewer | Must learn |
|---|---|
| 1. Metal guitarist at home, 500 tabs, stuck on solos | It loops and slows down the hard bars (chapter 3) |
| 2. Guitar teacher with 20 pupils | It prints a whole folder (3:58) |
| 3. Bassist in a cover band, 30 songs to learn by Friday | It can keep only the bass (1:22) |
| 4. Drummer who gets sent guitar tabs | Drums are a real part of it (2:38) |
| 5. Producer in REAPER, reads no tab | Parts go out as MIDI (4:10), and there is a piano roll |
| 6. Owner of Guitar Pro 8 | It does a whole folder at once, which is why to have both (0:18) |
| 7. Beginner, six months in, uses Songsterr | What the app is, and that it plays the tabs by itself (0:18, 0:48) |
| 8. Collector with 10,000 tabs in a mess | It sorts, finds doubles and does not touch the files (0:25, 1:11, 1:15) |
| 9. Pianist who writes in MuseScore | Piano staves exist, and MusicXML goes out (2:47, 4:06) |
| 10. Careful buyer on a phone, sound off, English as a second language | Each caption makes sense without the sound; Windows only (4:33) |

## Folder and song

- Folder: `Desktop\Metal`, 1,163 real tabs (201 .gp, 112 .gp3, 186 .gp4, 582 .gp5, 82 .gpx). File names are shown as they are.
- Song: `Megadeth-Tornado of Souls-05-15-2026.gp`. 259 bars, 196 BPM, so 4 bars last 4.9 s. Its tracks carry the players' names
  (Marty Friedman, Dave Mustaine, David Ellefson, Nick Menza) and its sections are marked in the file.

| Bars | What is there | Used for |
|---|---|---|
| 1 to 8 | Intro A, natural harmonics | Techniques |
| 17 to 20 | Main riff, both guitars | Typing, Drop D, mixer |
| 107 to 114 | Break, rhythm guitar alone, single notes | From a recording |
| 159 to 162 | A slower line of the solo on the low and middle strings | Harmony |
| 155 to 202 | Solo, Marty Friedman's track | Everything else |
| 187 to 195 | The long run in sixteenths, ending in a bend on fret 17 | Opening, practising, piano roll |
| 257 to 258 | The last bars | End card |

## Sound

- **song** = the app's own sound of what is on screen, made with its Export as audio (at 70 % and so on from the practice-speed files).
- **bed** = one of the owner's three MIDI tracks in `music\`, low. It stops dead when the song starts and comes back after it. It never
  runs under the song.

## The presentation (16:9, 4:42)

### 1. Opening

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:07 | The sheet fills the screen, dark, play line running through bars 187 to 191 | - | song |
| 0:07 | 0:10 | Same shot, the run ends in the bend | Tornado Of Souls, bar 194 | song |
| 0:10 | 0:14 | Hard cut to Explorer, the Metal folder scrolling fast | It came out of this folder | bed starts |
| 0:14 | 0:18 | Scrolling slows; "(ver 3 by jessew)" and names like it can be read, 1,163 items in the status bar | 1,163 tabs, named by whoever uploaded them | bed |
| 0:18 | 0:21 | The folder is dropped on ScoreShaper, "1163 songs found" | ScoreShaper takes the whole folder at once | bed |

### 2. The folder

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:21 | 0:25 | Preset list opens, "section" is typed, Practice parts by section is clicked | - | bed |
| 0:25 | 0:29 | Preview: the plan fills the table | Preview shows the parts and changes nothing | bed |
| 0:29 | 0:32 | Process is pressed, the count and the time start moving | - | bed |
| 0:32 | 0:38 | The run, sped up, rows coming in | Sped up. The clock is the app's own | bed |
| 0:38 | 0:42 | The finished line of the run | {parts} practice parts in {time} | bed |
| 0:42 | 0:48 | "tornado" typed in the search box, the song's row opens: Intro A, Main Riff, Verse 1 ... Solo | The section names were already in the tab | bed |
| 0:48 | 0:51 | Main Riff part played in the results, the line crosses the notes strip | The app opens and plays .gp files by itself | song: bars 17 to 20 |
| 0:51 | 0:53 | The riff goes on to its end | - | song |
| 0:53 | 0:58 | Preset 1-bar riffs from all songs, repeats left out; rows marked Skipped, "Same music as" | Same riff again, so it was left out | bed |
| 0:58 | 1:02 | The main riff before and after Drop D, one above the other | In Drop D the notes stay and the frets move | bed |
| 1:02 | 1:06 | Preset Songs moved to C Major, the Key column reads C/Am all the way down | All in C major or A minor, so one scale fits them | bed |
| 1:06 | 1:11 | A .mid file in the list, then the tab made from it | This was a MIDI file. ScoreShaper picked the frets | bed |
| 1:11 | 1:15 | The catalogue page; a click on Tuning sorts it | Sorted by tuning, so the Drop C songs sit together | bed |
| 1:15 | 1:18 | Results with the labels Exact copies and Same music, two rows naming the same song | It also finds the tabs you have twice | bed |
| 1:18 | 1:22 | Watch folder is on; a tab is saved into the folder and its row appears | The app saw the tab arrive and processed it | bed |
| 1:22 | 1:25 | Tracks page: the song's tracks, all unticked but David Ellefson's bass | Or keep only the bass | bed |

### 3. Practising it

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 1:25 | 1:28 | The solo part with bars 189 to 192, play line moving | That run again, at 70 % | song: bars 189 to 192 at 70 % |
| 1:28 | 1:32 | Same, until the four bars are over | - | song |
| 1:32 | 1:36 | The part's files in the results: 70 %, 85 %, 100 % and the speed-up file | The last file goes through all three speeds in turn | bed |
| 1:36 | 1:40 | Bars 189 and 190 looped in the Editor, status line naming the speed | Speed trainer, 5 % faster each time round | song: the two bars at 70, 75 and 80 % |
| 1:40 | 1:46 | The loop goes round twice more, the speed climbs | - | song |
| 1:46 | 1:50 | Track strip: M is pressed on "Marty Friedman" | Marty Friedman, muted | song: bars 155 to 160 without the lead |
| 1:50 | 1:54 | The band goes on without the solo | - | song |
| 1:54 | 1:58 | An audio file is dropped on the tab, 0 is typed in the Audio start box, its waveform lies above the bars | A recording can run along with the tab | song: tab and recording |
| 1:58 | 2:02 | Same, the play line crosses both | This one is a WAV exported from the same tab | song |
| 2:02 | 2:07 | Tuner window, the low E string's button is pressed | The tuner can play the string for you | song: the low E |

### 4. Changing it

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 2:07 | 2:13 | The first bar of the main riff typed into an empty bar, one fret after the other | - | each note as it is typed |
| 2:13 | 2:18 | Fretboard pane with the key's scale marked, a fret is clicked and the note appears | A click on the neck writes the note | bed |
| 2:18 | 2:22 | Bar 194, the bend window with its curve, the last point is dragged up | The bend at the end of that run | bed |
| 2:22 | 2:25 | Bars 193 to 195 played | - | song |
| 2:25 | 2:28 | The Technique menu over the intro's harmonics | - | bed |
| 2:28 | 2:32 | Find a tool, "harm" typed, Harmonize chosen, Third above | This tool writes a third above the solo | bed |
| 2:32 | 2:38 | Bars 159 to 162 with both lines | Marty Friedman did not play it like this | song |
| 2:38 | 2:43 | Percussion pane, a hit added on Nick Menza's track | Click a drum and the hit lands in the tab | the drum, then bed |
| 2:43 | 2:47 | Euclidean pattern: 5 hits, 8 steps, written into the bars | The app spread five kicks over eight steps | song: the pattern |
| 2:47 | 2:53 | Three quick shots: a piano part on two staves, the lyrics under Verse 1, a D.S. al Coda | - | bed |
| 2:53 | 2:58 | Mixer: one guitar panned left, the other right | One guitar on the left, the other on the right | song: bars 17 to 20 |
| 2:58 | 3:03 | Undo pressed until the song is as it was; the count of steps runs down | - | bed |
| 3:03 | 3:07 | Song check on another tab from the folder, a plus above the number of one bar | The plus marks a bar with too many beats | bed |

### 5. Piano roll

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 3:07 | 3:10 | F3: the tab turns into the roll, bars 187 to 194 | - | song |
| 3:10 | 3:14 | The run as two rows of blocks with a line climbing over them | Same notes, with pitch going up and time going right | song |
| 3:14 | 3:17 | The rest of the run | - | song |
| 3:17 | 3:21 | Zoom in on the blocks: fret numbers on the notes, Change string up is pressed on one | On another string the same note has another fret | bed |
| 3:21 | 3:26 | The pencil draws notes, then the velocity lane is pulled down | - | bed |
| 3:26 | 3:31 | Scale lock on; a dragged note jumps past the rows outside the scale | With Scale lock on, it skips notes outside the key | bed |
| 3:31 | 3:36 | The stamp places a chord, then the drum track as rows of diamonds | - | bed |

### 6. From a recording

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 3:36 | 3:41 | A WAV is dropped on the Audio page, One instrument, Guitar | One guitar on its own, as a WAV | the recording |
| 3:41 | 3:44 | Find the notes, the bar moves | This part needs the free Audio Add-on | the recording |
| 3:44 | 3:49 | The result: notes, sure, to check, tempo, key | It is unsure about {check} of the {notes} notes | bed |
| 3:49 | 3:54 | The Editor, F8 from one dotted note to the next, one is kept, one is moved | You step through the dotted ones and decide | bed |
| 3:54 | 3:58 | The checked tab plays | It cannot pull a guitar out of a full mix | song: the tab made from it |

### 7. Taking it out

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 3:58 | 4:02 | The solo as a PDF sheet, page after page | The whole folder can be printed like this | bed |
| 4:02 | 4:06 | The same bars as a plain text tab in Notepad | Or as a text tab, for a forum post | bed |
| 4:06 | 4:10 | The File menu: Export as MusicXML is chosen, then Export as audio | MusicXML goes out too, for MuseScore | bed |
| 4:10 | 4:14 | The part is dragged from the results into a REAPER track | Dragged into REAPER as MIDI | bed |
| 4:14 | 4:18 | REAPER plays the part | - | song: from REAPER |

### 8. End

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 4:18 | 4:23 | Explorer, the Metal folder beside the results folder; the tabs still have their old dates | The tabs themselves were not touched | bed |
| 4:23 | 4:27 | The app's folder: one .exe, double-clicked | Nothing to install, and it works without internet | bed |
| 4:27 | 4:33 | The Demo's window | The Demo saves 10 songs a run, but no Editor changes | bed |
| 4:33 | 4:42 | Name and icon on black; the band's last chord rings out | Free demo for Windows on itch.io | song: bars 257 and 258 |

## The how-tos (16:9 and 9:16)

One job each, from the first click to the finished result. Each has its own song, so the set does not look like one video cut in twelve.
**song** is the app's own sound of the song named under the heading. The last row is the end card: name, icon and one line on what the free
Demo does with this job. That line may repeat from video to video.

### H 1. Retune to Drop D (35 s)

Song: `AC_DC-Back In Black-04-07-2026.gp`, bars 3 and 4, Malcolm Young's track, 95 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | Bars 3 and 4 in standard tuning, play line moving | Back In Black, the way the tab came | song |
| 0:05 | 0:09 | Preset list, "drop" typed, Songs retuned to Drop D clicked | - | bed |
| 0:09 | 0:13 | Process, rows coming in, the finished line | {songs} songs retuned in {time} | bed |
| 0:13 | 0:18 | The same bar before and after, one above the other, the first chord lit | The E chord is one finger on fret 2 now | bed |
| 0:18 | 0:23 | The retuned bars play | - | song |
| 0:23 | 0:27 | Both tabs again, only the low string differs | Only the low string has other numbers | bed |
| 0:27 | 0:31 | A failed row, its reason in the strip under the table | A song that does not fit is left out, and it says why | bed |
| 0:31 | 0:35 | End card | The free Demo does this for 10 songs a run | bed |

### H 2. Move songs to one key (38 s)

Song: `Deep Purple - Smoke On The Water.gp4`, the riff.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | The riff in the tab's own key | Smoke On The Water, as the tab has it | song |
| 0:05 | 0:09 | All settings, Pitch, Transpose to key, C and Major, Nearest | - | bed |
| 0:09 | 0:13 | Preview, the Key column fills | ScoreShaper works out the key from the notes | bed |
| 0:13 | 0:16 | Process | - | bed |
| 0:16 | 0:20 | The song's row, old key and C/Am | It was in {key} and the copy is in C/Am | bed |
| 0:20 | 0:25 | The riff in the copy | - | song |
| 0:25 | 0:30 | The notice, Choose keys, a song with two keys that fit | Some songs fit two keys, and then you pick one | bed |
| 0:30 | 0:34 | A key is picked, Move chosen songs, the row is done | - | bed |
| 0:34 | 0:38 | End card | The free Demo does this for 10 songs a run | bed |

### H 3. Practice speeds (44 s)

Song: `Ozzy Osbourne-Mr. Crowley-06-08-2026.gp`, bars 53 to 56, Randy Rhoads' lead track, 108 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | Bars 53 and 54 at full speed | Mr. Crowley, the first solo | song at 100 % |
| 0:05 | 0:08 | Preset Practice parts of 4 bars at 70, 85 and 100 percent speed | - | bed |
| 0:08 | 0:12 | Process, the song's rows open | Four bars to a file, and each file at three speeds | bed |
| 0:12 | 0:19 | The part with bars 53 to 56, the (70%) file | 70 %, which is {tempo} BPM | song at 70 % |
| 0:19 | 0:25 | The (85%) file | - | song at 85 % |
| 0:25 | 0:29 | The speed-up file in the list | This one plays all three, slowest first | bed |
| 0:29 | 0:33 | The Editor, bar 53, Loop these bars | Four bars can be too many, so loop one | bed |
| 0:33 | 0:40 | Speed trainer, the status line names 70, 75 %, the bar goes round | - | song: bar 53 at 70 and 75 % |
| 0:40 | 0:44 | End card | The free Demo does this for 10 songs a run | bed |

### H 4. Practice parts (39 s)

Song: `Dream Theater-Pull Me Under-05-25-2026.gp`, 210 bars, 16 sections, 102 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | Bars 1 and 2, John Petrucci's main guitar | Pull Me Under, 210 bars | song |
| 0:05 | 0:09 | Preset Practice parts by section, Process | - | bed |
| 0:09 | 0:13 | The song's row opens, its parts carry the section names | Cut at the 16 sections marked in the tab | bed |
| 0:13 | 0:18 | The part Guitar Solo plays, bars 156 and 157 | - | song |
| 0:18 | 0:22 | The Intro rows, one after the other | The intro has 51 bars and a part holds 32 at most | bed |
| 0:22 | 0:26 | Preset Practice parts of 4 bars, repeats left out | In parts of four bars, with the repeats left out | bed |
| 0:26 | 0:31 | Rows marked Skipped, "Same music as" | {skipped} parts repeat an earlier one | bed |
| 0:31 | 0:35 | The save folder in Explorer, numbered files | - | bed |
| 0:35 | 0:39 | End card | The free Demo does this for 10 songs a run | bed |

### H 5. Printed sheets (37 s)

Song: `Megadeth-A Tout Le Monde-04-17-2026.gp`, bars 1 and 2, the acoustic guitar, 101 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | Bars 1 and 2 in the Editor | A Tout Le Monde, from tab to printed sheet | song |
| 0:05 | 0:08 | Preset Printable practice sheets, one per family | - | bed |
| 0:08 | 0:12 | All settings, Printed sheets, Note size Large; on Output, One PDF per song on and If file exists Overwrite | Large notes are for a music stand | bed |
| 0:12 | 0:16 | Process | - | bed |
| 0:16 | 0:21 | The guitar sheet, its heading, notes and tab | Song, section and bar numbers are in the heading | bed |
| 0:21 | 0:25 | Show set to Tab only, Process again, the same sheet | Tab only, for players who skip the notes anyway | bed |
| 0:25 | 0:29 | One PDF per song, its bookmarks opened in the PDF reader | One PDF for the song, with a bookmark for each part | bed |
| 0:29 | 0:33 | The save folder, a PDF per song | - | bed |
| 0:33 | 0:37 | End card | The free Demo makes sheets for 10 songs a run | bed |

### H 6. MIDI to tab (39 s)

Song: `Metallica-Master of Puppets-06-09-2026.gp`, bars 20 to 23, James Hetfield's rhythm guitar, 212 BPM. The .mid files are made from the tabs first.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | Explorer with .mid files, one is played | Master Of Puppets as a MIDI file | song |
| 0:05 | 0:08 | The folder is dropped, preset Whole songs as Guitar Pro files | - | bed |
| 0:08 | 0:12 | Process, the finished line | {songs} MIDI files became tabs in {time} | bed |
| 0:12 | 0:17 | The main riff as tab | A MIDI file has no strings. ScoreShaper chose them | bed |
| 0:17 | 0:22 | The original tab above, the one from MIDI below | The upper one is the tab the MIDI was made from | bed |
| 0:22 | 0:27 | Split view, a note on the A string, Change string down, the fret changes in the tab and the pitch does not | Where you want another string, you move the note | bed |
| 0:27 | 0:31 | The drum track | - | bed |
| 0:31 | 0:35 | The tab plays | - | song |
| 0:35 | 0:39 | End card | The free Demo does this for 10 songs a run | bed |

### H 7. Backing track (37 s)

Song: `Iron Maiden-The Trooper-06-05-2026.gp`, bars 9 to 12 and 25 to 28, 162 BPM. Four guitar tracks.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:06 | Bars 9 to 12, the track strip with four guitars | The Trooper has four guitar tracks | song |
| 0:06 | 0:10 | Preset MIDI backing track without guitars, Process | - | bed |
| 0:10 | 0:14 | The song's row, its tracks in the strip under the table | The copy has no guitar track left | bed |
| 0:14 | 0:20 | The backing track plays from Verse 1 | In this tab the vocal line is played by a saxophone | song: bars 25 to 28 without guitars |
| 0:20 | 0:24 | The Editor, M pressed on the four guitars | The Editor makes a WAV of what you still hear | bed |
| 0:24 | 0:28 | Export as audio, the progress line, the WAV appears | - | bed |
| 0:28 | 0:33 | The WAV plays in Windows' own player | A WAV plays on a phone too | song: the WAV |
| 0:33 | 0:37 | End card | The free Demo makes the MIDI file, not the WAV | bed |

### H 8. Typing a tab (40 s)

Song: `Metallica-Enter Sandman-06-08-2026.gp`, bars 2 to 6 of the clean guitar, 123 BPM. The five bars are the same.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:03 | New song, one guitar, the cursor in bar 1 | Typed with the number keys | bed |
| 0:03 | 0:12 | 0, 7, 5, 6, 5, 7, 0 typed on their strings | - | each note as it is typed |
| 0:12 | 0:17 | The fifth note, 1/4 pressed | The fifth note is a quarter, the others are eighths | bed |
| 0:17 | 0:21 | The bar plays once, its last note rings | Enter Sandman, bar 2 | song |
| 0:21 | 0:26 | Fretboard pane, a fret clicked and its note appears | You can also click it on the neck | bed |
| 0:26 | 0:31 | The bar is copied and pasted, the first 0 of each copy tied to the note before | Bars 3 to 6 are the same, copied and pasted | bed |
| 0:31 | 0:36 | The bars play | - | song |
| 0:36 | 0:40 | End card | The free Demo does this too, but cannot save it | bed |

### H 9. Editor tools (47 s)

Song: `Megadeth-A Tout Le Monde-04-17-2026.gp`, the solo, bars 59 to 62, Marty Friedman's track, 101 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:07 | Bars 59 to 61 as they are | The A Tout Le Monde solo, for one guitar | song |
| 0:07 | 0:11 | Find a tool, "harm", Harmonize, Third, Above, Song key | - | bed |
| 0:11 | 0:18 | The same bars with the second line | Harmonize wrote the upper line from the song's key | song |
| 0:18 | 0:23 | The upper notes of bar 60 selected, Move to voice 2, Colour voices | The second line is voice 2, with its own colour | bed |
| 0:23 | 0:28 | Bar 62, the bend window, the top point dragged | Drag the point to set how far it bends | bed |
| 0:28 | 0:32 | A crescendo drawn over the bar | - | bed |
| 0:32 | 0:36 | One upper note gets another fret | A third is not always right, so fix it by ear | bed |
| 0:36 | 0:43 | Bars 59 to 61 again, both lines | - | song |
| 0:43 | 0:47 | End card | The free Demo does this too, but cannot save it | bed |

### H 10. Piano roll (47 s)

Song: `AC_DC-Thunderstruck-03-28-2026.gp`, bars 2 and 3, Angus Young's track, 134 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | F3, the tab turns into the roll | Thunderstruck in the piano roll | song |
| 0:04 | 0:09 | The lowest row of blocks is lit | The row at the bottom is the open B string | bed |
| 0:09 | 0:15 | An empty guitar track, the pencil draws the pattern | - | each note as it is drawn |
| 0:15 | 0:20 | Scale B major chosen, Scale lock on, a dragged note jumps a row | Scale lock keeps the notes in B major | bed |
| 0:20 | 0:25 | The velocity lane, the high notes pulled up | The lane sets how hard each note is picked | bed |
| 0:25 | 0:29 | Zoom in until the numbers show | The number on a block is its fret | bed |
| 0:29 | 0:35 | Record in the empty bars after them, notes grow while a MIDI keyboard plays | Or play it in on a MIDI keyboard | the take |
| 0:35 | 0:39 | Change string down on the F# notes, then F3, the drawn bars as tab | The app picks the strings. Check them in the tab | bed |
| 0:39 | 0:43 | The tab plays | - | song |
| 0:43 | 0:47 | End card | The free Demo does this too, but cannot save it | bed |

### H 11. Playing along (44 s)

Song: `Motörhead-Ace Of Spades-06-11-2026.gp`, bars 1 to 8, Lemmy Kilmister's bass, tuned to Eb. The recording is a WAV the app made of the
same tab without the bass.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | Bars 1 to 3 | Ace Of Spades is tuned down to Eb | song |
| 0:05 | 0:10 | Tools, Tuner, Strings of this track | The tuner reads the strings, D# is the same as Eb | bed |
| 0:10 | 0:16 | The four string buttons pressed, low to high | - | song: the four strings |
| 0:16 | 0:21 | A WAV dropped on the Editor, 0 typed as Audio start | 0 means it starts together with bar 1 | bed |
| 0:21 | 0:25 | -2 typed, then 0 again, the waveform moves | A minus number skips talk before the music | bed |
| 0:25 | 0:31 | The cursor on bar 5, all tracks of the tab muted, count-in on | One bar of clicks, then the recording without bass | song: clicks, then the recording |
| 0:31 | 0:40 | The recording goes on, the play line crosses the bass tab | - | song: the recording |
| 0:40 | 0:44 | End card | The free Demo does all of this | bed |

### H 12. From a recording to notes (48 s)

Song: `Megadeth-Symphony Of Destruction-05-17-2026.gp`, bars 29 to 36, David Ellefson's bass, 140 BPM, exported by the app as a WAV.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | The WAV on the Audio page | The bass of Symphony Of Destruction, as a WAV | the recording |
| 0:05 | 0:09 | One instrument, Bass | One instrument only, it cannot take a band apart | the recording |
| 0:09 | 0:13 | Find the notes, the bar moves, sped up | A minute of sound takes about half a minute | bed |
| 0:13 | 0:18 | The result page | {notes} notes, and {check} of them are not sure | bed |
| 0:18 | 0:22 | The pointer on Half and Double beside the tempo | If the tempo is double what it should be, press Half | bed |
| 0:22 | 0:28 | The Editor, F8, F8, one note kept, one deleted | F8 goes to the next note that is not sure | bed |
| 0:28 | 0:32 | A note's reason in the panel | - | bed |
| 0:32 | 0:37 | F3, then Change string down on the C notes | Strings and frets are a guess. You can move them | bed |
| 0:37 | 0:43 | The checked tab plays | - | song: the tab made from it |
| 0:43 | 0:48 | End card | The add-on is free. The Demo cannot save your corrections | bed |

## The shorts (9:16)

Two captions at the most. The name and the icon stand small in a corner all the way through, so there is no end card.

### S 1. One string (14 s)

Song: `AC_DC-Thunderstruck-03-28-2026.gp`, bars 2 and 3, then 10 to 13, 134 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | The tab above, the fretboard below, one lit string | The Thunderstruck intro is all on the B string | song |
| 0:04 | 0:07 | Cut to bar 10, up at fret 12 | - | song |
| 0:07 | 0:11 | Down the neck again | The open B sounds between all the fretted notes | song |
| 0:11 | 0:14 | The rest of the line | - | song |

### S 2. Riff library (14 s)

Song: the 25 tabs; one riff of `Metallica-Sad But True-06-01-2026.gp` is played.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | Preset 1-bar riffs from all songs, repeats left out, Process | - | bed |
| 0:04 | 0:08 | The Guitars folder fills with one-bar files | {riffs} riffs out of {songs} songs | bed |
| 0:08 | 0:11 | A Skipped row, "Same music as" | A riff that comes back is saved once | bed |
| 0:11 | 0:14 | One riff plays | - | song |

### S 3. Twice in the folder (12 s)

Song: `AC_DC-Dirty Deeds Done Dirt Cheap-02-20-2026.gp` and `AC_DC-Dirty Deeds Done Dirt Cheap-02-20-2026 (1).gp`. Two different files with the same music.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | The two files next to each other in Explorer | Dirty Deeds was in here twice | bed |
| 0:04 | 0:08 | Library, Skip same music, Process | - | bed |
| 0:08 | 0:12 | The row marked Same music, naming the other file | The notes are compared, so a renamed copy is found too | bed |

### S 4. The hardest ones (13 s)

Song: none is played. The catalogue is made from the whole folder.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | The catalogue page, 1,163 rows, scrolled | - | bed |
| 0:04 | 0:08 | Two clicks on Level, the hardest come first | Sorted by how hard they are | bed |
| 0:08 | 0:13 | The top rows, pointer on the first | The app rates {count} of them 10 out of 10 | bed |

### S 5. Watch folder (14 s)

Song: `Pantera-Floods-06-10-2026.gp`.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | The green notice of the watched folder, beside an Explorer window | ScoreShaper is watching this folder | bed |
| 0:04 | 0:08 | The tab is copied into it | - | bed |
| 0:08 | 0:11 | The row appears and is done | Nobody pressed Process | bed |
| 0:11 | 0:14 | The folder with the song's parts | - | bed |

### S 6. Drum intro (13 s)

Song: `Judas Priest-Painkiller-06-04-2026.gp`, bars 1 to 5, Scott Travis' track, 120 BPM up to bar 4.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | The drum rows of the roll, diamonds coming past | Painkiller, seven bars before the first guitar | song |
| 0:04 | 0:08 | The kick rows run on | - | song |
| 0:08 | 0:13 | The same bars on the drum staff, Percussion pane below | The same bars as drum notation | song |

### S 7. Three over eight (14 s)

Song: none. A drum track in an empty song, 120 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | Euclidean pattern, 3 hits, 8 steps, OK | Three kicks, spread over eight steps | bed |
| 0:04 | 0:08 | The bar plays twice | - | the pattern |
| 0:08 | 0:11 | Rotation set to 1, OK | Rotation 1 moves it one step later | bed |
| 0:11 | 0:14 | The bar plays | - | the pattern |

### S 8. Chords from numerals (14 s)

Song: none. An empty song with one guitar, 140 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | Chord progression, the rows I, V, vi, IV | - | bed |
| 0:04 | 0:07 | OK, four bars of chords appear | I V vi IV, written out for guitar | bed |
| 0:07 | 0:14 | The four bars play, the names stand above them | - | the chords |

### S 9. Five against four (15 s)

Song: none. A drum track in an empty song, 130 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | Polymeter, cycle length 5, step 1/16, OK | A cycle of five steps in 4/4 | bed |
| 0:04 | 0:08 | The pattern plays, its start slides through the bar | - | the pattern |
| 0:08 | 0:15 | The play line comes to bar 6, both start together | After five bars it starts on beat 1 again | the pattern |

### S 10. Bass only (13 s)

Song: `Iron Maiden-The Trooper-06-05-2026.gp`, bars 9 to 12, 162 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | Bars 9 to 11 with the whole band | - | song |
| 0:04 | 0:07 | Preset Whole songs, bass only, Process | Eight tracks go in | bed |
| 0:07 | 0:13 | The bass track alone | One is left, Steve Harris on bass | song: the bass |

### S 11. One finger (12 s)

Song: `AC_DC-Back In Black-04-07-2026.gp`, bar 3, 95 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:03 | The first chord, 0 2 2 | - | song |
| 0:03 | 0:07 | The strings and frets change to 2 2 2 | Back In Black after Retune to Drop D | bed |
| 0:07 | 0:12 | Bar 3 and 4 play in Drop D | The same chord with one finger | song |

### S 12. Lyrics (12 s)

Song: `System of a Down-Toxicity-05-22-2026.gp`, verse 1 from bar 33, 114 BPM in 6/8.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | The vocal line with its words, play line moving | Toxicity, with the words under the notes | song |
| 0:04 | 0:08 | The Lyrics window, one syllable retyped, OK, Undo | - | bed |
| 0:08 | 0:12 | The printed sheet of the same bars | The words are printed too | bed |

### S 13. A jump in tempo (16 s)

Song: `Pantera-Cemetery Gates-05-18-2026.gp`, bars 42 to 47. The guitars hold a note over the jump, so it is seen and not heard; the ramp is heard.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:03 | Bar 44, 120 BPM | - | song |
| 0:03 | 0:06 | Bar 46, the tempo mark is lit | Cemetery Gates, 157 BPM while a note rings | song |
| 0:06 | 0:09 | Tempo ramp on bar 42, 120 to 157, 4 bars, Speed up | With a ramp it speeds up over four bars | bed |
| 0:09 | 0:16 | Bars 42 to 45 with the ramp | - | song |

### S 14. Half speed (14 s)

Song: `Dragonforce - Through the Fire and Flames.gp`, bars 245 to 248, Herman Li's track, 200 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | Bars 245 and 246, the speed list on 50% | Through the Fire and Flames at half speed | song at 50 % |
| 0:05 | 0:07 | The speed list goes to 100% | - | bed |
| 0:07 | 0:12 | Bars 245 to 248 | Full speed is 200 BPM | song at 100 % |
| 0:12 | 0:14 | The last note stands | - | song |

### S 15. Tab from Notepad (14 s)

Song: `Black Sabbath - Paranoid.gp5`, the first bars of the guitar, exported by the app as a text tab.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | Notepad, six lines of dashes and numbers | - | bed |
| 0:04 | 0:07 | The .txt file is dropped on the Editor and becomes a tab | This is Paranoid, read from a text file | bed |
| 0:07 | 0:10 | The notice "check the rhythm", one length is changed | Note lengths are not in the text. Set them | bed |
| 0:10 | 0:14 | The tab plays | - | song |

### S 16. Old files (13 s)

Song: none is played. The folder's .gp3 files.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | Explorer sorted by type, the .gp3 files; File types with only .gp3 ticked | 112 of these tabs are .gp3 files | bed |
| 0:04 | 0:08 | Convert only, Save as Guitar Pro, Process | - | bed |
| 0:08 | 0:13 | The .gp files in the save folder | The copies are .gp files with the same notes | bed |

### S 17. Low Bb (13 s)

Song: `Megadeth-A Tout Le Monde-04-17-2026.gp`, David Ellefson's bass, five strings, low string Bb.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | The tuner beside the bass track, five string buttons | - | bed |
| 0:04 | 0:08 | The lowest button is pressed, the note is shown | A#0 on the button is the low Bb of this bass | song: the string |
| 0:08 | 0:13 | The other four, one after the other | The tuner has it from the tab | song: the strings |

### S 18. The bend on fret 20 (12 s)

Song: `Ozzy Osbourne-Mr. Crowley-06-08-2026.gp`, bars 55 and 56, 108 BPM.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:05 | Bars 55 and 56, the run up to fret 20 | Mr. Crowley, up to the bend on fret 20 | song |
| 0:05 | 0:08 | The bend window, the curve pulled flatter | - | bed |
| 0:08 | 0:12 | Bar 56 again with the smaller bend | A smaller bend, and it sounds wrong at once | song |

### S 19. Two hands (13 s)

Song: `Faith No More-Epic-01-01-2026.gp`, Roddy Bottum's piano, bars 84 to 87. Exported as MIDI first, and the .mid is opened.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | The piano on one staff | The piano of Epic, all on one staff | song |
| 0:04 | 0:08 | Double staff, Two staves, split at C4 | - | bed |
| 0:08 | 0:13 | The same bars on two staves | Split at middle C, for two hands | song |

### S 20. 418 bars (13 s)

Song: `Metallica-Master of Puppets-06-09-2026.gp`, 418 bars, 24 sections.

| From | To | Screen | Caption | Sound |
|---|---|---|---|---|
| 0:00 | 0:04 | The whole tab scrolled from top to bottom | Master Of Puppets is 418 bars long | bed |
| 0:04 | 0:07 | Preset Practice parts by section, Process | - | bed |
| 0:07 | 0:10 | The parts, named Intro, Main Riff, Verse Riff | {parts} parts, each named after its section | bed |
| 0:10 | 0:13 | The part Main Riff plays | - | song |

## Where each feature is shown

P = presentation (chapter), H = how-to, S = short.

| Nr | Feature | Shown in |
|---|---|---|
| 1 | Reads Guitar Pro, MIDI, MusicXML, alphaTex | P 1, P 2, H 6 |
| 2 | Cuts songs into parts | P 2, H 4, S 20 |
| 3 | Leaves repeated riffs out | P 2, H 4 |
| 4 | Riff library across all songs | P 2, S 2 |
| 5 | Transpose, one key | P 2, H 2 |
| 6 | Retune | P 2, H 1, S 11 |
| 7 | Practice speeds and speed-up file | P 3, H 3 |
| 8 | Backing tracks, one instrument only | P 2, P 3 (mute), H 7, S 10 |
| 9 | Track changes | P 2, H 7, S 10 |
| 10 | MIDI to tab | P 2, H 6 |
| 11 | Converting between formats | P 2 (MIDI), S 16 |
| 12 | Printed sheets | P 7, H 5 |
| 13 | Catalogue | P 2, S 4 |
| 14 | Copies, same music, filters | P 2, S 3 |
| 15 | Watch folder | P 2, S 5 |
| 16 | Presets and Preview | P 2, H 2 |
| 17 | Results: play, loop, drag MIDI | P 2, P 7 |
| 18 | Writing notes | P 4, H 8 |
| 19 | Recording from a MIDI keyboard | H 10 |
| 20 | Techniques, bend curve | P 4, H 9, S 18 |
| 21 | Drums | P 4, S 6 |
| 22 | Voices, dynamics, notation | P 4, H 9, S 19 |
| 23 | Sections, jumps, tempo | P 4, S 13 |
| 24 | Lyrics, chords, text | P 4, S 12 |
| 25 | Score tools | P 4, H 9 |
| 26 | Generators | P 4, S 7, S 8, S 9 |
| 27 | Fretboard | P 4, H 8, S 1 |
| 28 | Mixer, mute, solo, sounds | P 3, P 4 |
| 29 | Song check, Find a tool, undo | P 4, H 9 |
| 30 | Exports | P 7, H 7, S 15 |
| 31 | Drawing notes, velocity | P 5, H 10 |
| 32 | Scale lock, keys | P 5, H 10 |
| 33 | Frets on notes, drum rows, curves | P 5, H 10, S 6 |
| 34 | Loop, speed trainer | P 3, H 3, S 14 |
| 35 | Playing along with a recording | P 3, H 11 |
| 36 | Tuner | P 3, H 11, S 17 |
| 37 | Recording to notes | P 6, H 12 |
| 38 | Checking unsure notes | P 6, H 12 |
| 39 | Originals untouched | P 8 |
| 40 | Offline, Demo limits | P 8 |

## Notes for capture

- **The big run** (0:29 to 0:42) is one real run of the whole folder at normal priority, as in `capture-real-run.ps1`. The other folder scenes use
  a copy of about 25 tabs: a retune of all 1,163 was far too slow to capture (2026-12-20). Their captions name no size.
- **C major** (1:02): not all songs can be moved (Back In Black, Enter Sandman and The Trooper were refused on 2026-12-20). Pick the 25 from songs that can.
- **MIDI to tab** (1:06): the folder has no MIDI file, so the app makes one from a tab first (Whole songs as MIDI files).
- **Piano staves** (2:47): Tornado Of Souls has no piano, so this shot uses the Acoustic Piano track (two staves) of
  `Dream Theater - Take The Time (ver 5 by Khashoggi).gp`.
- **Harmony** (2:32): the third needs a free string above the note, so bars 159 to 162 are used (strings 2 to 6, frets 6 to 10). The run from bar 187 has no
  string left for it.
- **Song check** (3:03): find a tab in the folder that really has a bar that is too long; do not make one.
- **Playing along** (1:54): audio plays at 100 % only, so the speed is set back to 100 % after the speed trainer.
- **Recording** (3:36): best is a real recording of a guitar, played by the owner (about 10 s, single notes, clean). Without one, bars 107 to
  114 of the rhythm guitar are exported by the app, and the caption at 3:36 becomes "The break, exported as a WAV first".
- **Tuner** (2:02): the string button is enough; no microphone is needed.
- **REAPER** is installed on this PC. If the drop cannot be captured, the part is dropped into an Explorer folder and the two rows are cut to one.
- Export, Print and Save exist in the full version only. The Demo row at 4:27 covers that.
- **How-tos and shorts, folder scenes**: the same copy of about 25 tabs. It must hold the songs named under the headings, the two Dirty Deeds files, a
  song that Drop D refuses (H 1) and a song with two keys that fit (H 2). S 4 and S 16 use the whole folder.
- **H 6**: the two tabs may turn out alike. Then the caption at 0:17 becomes "Same frets as the tab the MIDI was made from".
- **H 9**: bars 59 and 61 have grace notes, which cannot be moved to another voice, so only bar 60 is moved. Check by ear which third to change; if all of them sound right, the row at 0:32 is cut.
- **H 10**: recording needs a MIDI keyboard. Without one the row at 0:29 shows Keyboard piano, and its caption becomes "Or play it on the computer keyboard".
- **H 12**: a real recording of a bass is better, as in the presentation. The caption stays true for both.
- **S 19**: in the .gp file the piano has six strings, and Double staff takes keyboard tracks without strings only. The same track opened from MIDI has none.
- **S 6**: seven bars, because the guitars rest until bar 8 in this tab.
- Content ID: the song's own notes are heard for about 1:40. YouTube may claim or mute the video; the owner accepted this risk on 2026-12-17.

# ScoreShaper editor: proposal (SS-EDITOR-RESEARCH)

Done 2026-12-06. The feature checklist and its stages are in `EDITOR-FEATURES.md` (taken from the MuseScore Studio
handbook and the Guitar Pro 8 user guide, every page, own words). This file is the technical proposal: how the editor
is built inside ScoreShaper, measured speed on this PC, the stage 1 build tasks, risks, and the owner's questions.
No app code was changed (the app repo is unchanged).

**Owner answers 2026-12-06 (SS-EDITOR-OK):** build stage 1 now; 4 stages instead of 8 with a small first stage; all
tracks or chosen ones on screen, smooth on an office laptop; input and output songs can be edited, saved over,
renamed and deleted, each after a confirmation dialog; tab and staff entry as equals. Details in section 8; the
sections below already follow them.

## 1. Short version

- **Stage 1 is a basic tab and notation editor** inside ScoreShaper: open any song ScoreShaper reads (input or
  output) or start an empty one, tracks with instrument, tuning and capo, all tracks or chosen ones on screen, notes on
  the tab and the staff as equals with lengths, rests, ties, dots and triplets, chords, bars, time and key signatures,
  tempo, repeats, select, copy, paste, delete, undo and redo without limit, play from the cursor, save as Guitar Pro
  and MIDI (over the file after a confirmation, or as a new one), rename and delete song files after a confirmation.
  It also shows the unsure notes from audio input in another colour so they can be fixed one by one (the owner chose
  stage 1 of audio input on 2026-12-06).
- **The checklist** has 572 features from all 303 pages of both manuals (171 are in both programs): stage 1 holds 106
  of them, later stages 419, and 47 are not planned.
- **Later stages** (2 to 4): 2 guitar techniques, drums, song structure and texts; 3 more notation, layout and print;
  4 sound, practice and tools. Some things are not planned at all (online stores and accounts, plugins, video,
  braille, early music). Each stage is usable on its own.
- **It can be built on what ScoreShaper already has.** The app already keeps every song in alphaTab's song model,
  reads all its formats into it, writes Guitar Pro 7 and MIDI from it with a reopen check, draws it with alphaTab's
  page layout on its own drawing surface (the PDF sheets), and plays MIDI with Windows' own sound. alphaTab draws
  music but is not an editor: the editing commands, undo, cursor, click handling and keyboard entry are new code.
- **Speed (measured on this PC):** redrawing a whole 400-bar song after one changed note takes 0.2-0.3 s, which feels
  slow. Redrawing only the 40 bars around the change and turning them into screen pixels takes 25-50 ms, well under
  the 100 ms target. Finding the clicked note takes a few millionths of a second and was right for all 12,300 note
  heads tested, with ScoreShaper's own lookup (alphaTab's built-in one picks the wrong track in songs with several
  tracks).
- **Size:** stage 1 is about 15 build tasks of up to 300 changed lines each, roughly 3,000-4,500 lines with tests.

## 2. What ScoreShaper already has to build on

| Part | Today (app repo) | Use in the editor |
|---|---|---|
| Song model | alphaTab 1.8.4 `Score` everywhere in Core (tracks, bars, voices, beats, notes, effects) | The editor changes this model directly; no second model |
| Reading | `ScoreReader.LoadFile` (Guitar Pro 3-8, MIDI, MusicXML, Capella, alphaTex) | Open any song; empty song from a small alphaTex text |
| Writing | `GuitarProWriter.ToBytes` (GP7), `MidiWriter.ToBytes`, `SafeFile.WriteAllBytes` (no half files) | Save |
| Checks | `OutputValidator.CheckGuitarPro` (reopen and compare), `CheckMidi`, `CheckRepeats`, `NoteRangeWarnings` | Every save is reopened and compared before it replaces the file |
| Drawing | `SheetRenderer` + `SheetCanvas`: alphaTab page layout onto SkiaSharp vector pictures (PDF sheets) | The editor page, drawn the same way, turned into a bitmap for the window |
| Playback | `PartPlayer` / `PlayableMidi` (Windows' built-in MIDI sound, play from a position) | Play from the cursor |
| Preview strip | `PartPreview` (coloured note picture, position line) | Overview and navigation of a long song |

alphaTab facts checked in its own files (version 1.8.4 from the lockfile, `AlphaTab.xml` and the decompiled types):
the model can be changed in place (`Beat.AddNote`, `Beat.RemoveNote`, `Voice.AddBeat`, `Note.Fret`, `Note.String`)
and made consistent again with `Voice.Finish` / `Score.Finish`; beats can be copied (`Beat.Clone`), which undo uses;
`Note.Style` gives single notes their own colour; `ScoreRenderer` can draw a range of bars (`Display.StartBar`,
`Display.BarCount`) and records where every bar, beat and note head is drawn (`BoundsLookup` with
`Core.IncludeNoteBounds`).

## 3. How it would be built

1. **Edit commands in Core** (new folder `Core/Editing`): each user action (set a fret, change a length, add a rest,
   tie, dot, triplet, chord note, add or delete a bar, change time or key, tempo, repeat, track, tuning, capo) is one
   small command that changes the `Score` and remembers how to go back (the changed beats are copied with
   `Beat.Clone` before the change). Undo and redo are two lists of commands, without a limit (a command keeps only
   the beats it changed, a few kilobytes).
2. **After every command** the changed bar's voices are finished again (under 0.1 ms; finishing the whole song takes
   1-2 ms, worst 32 ms) and the bar is checked with the rules ScoreShaper already applies (bar length full, note
   playable on its string, fret and pitch in range). A command that would break a rule is refused with a plain
   sentence; the song never holds an invalid bar.
3. **Drawing**: the window shows a page with standard notation and tab for all tracks or the ones the user picks
   (owner, 2026-12-06). Only the bars in view are laid out and drawn with alphaTab onto ScoreShaper's own drawing
   surface, then painted into a WPF bitmap (SkiaSharp is already used; no new package). Scrolling draws the next bars
   ahead of time. The cursor, selection and unsure-note marks are drawn by ScoreShaper on top. With many tracks the
   number of bars drawn per step shrinks so a change still shows within the target on an office laptop (section 4).
4. **Clicks**: ScoreShaper's own lookup finds the line by height, the bar by width, then the closest note head in
   all staves of that bar. A click on an empty tab line becomes "this string at this beat" from the line positions
   (part of task ED-CLICK, with tests).
5. **Keyboard**: tab and staff entry are equals (owner, 2026-12-06): the cursor sits on whichever the user clicked,
   typing fret numbers on the tab and note names on the staff, arrow keys to move, and keys for
   lengths, rests, dots, ties and triplets. The key choice is ScoreShaper's own and listed in the Help; it does not
   copy either program's map (BR-001).
6. **Play from the cursor**: the edited song is turned into MIDI with the existing writer and played with
   `PartPlayer` from the cursor's time.
7. **Saving**: Guitar Pro (.gp) and MIDI with the existing writers. The file is written to a temporary name, reopened
   and compared note by note (`CheckGuitarPro`), and only then replaces the target. Input and output songs can both
   be saved over, renamed and deleted (owner, 2026-12-06); each of these asks first in a confirmation dialog that
   names the file, and a replaced or deleted file goes to the Windows Recycle Bin (ScoreShaper's rule: never a
   permanent delete).
8. **Where it lives in the window** is decided in the overhaul proposal (SS-UX-PROPOSAL); the Start tab keeps its
   three steps (BR-004).

## 4. Measured speed (FR-005)

Probe: `research/editor/redraw-probe` (C# console that uses the app's Core without changing it; build output in the
temp folder). Two generated songs: a guitar track of 400 bars (3,600 notes with chords, 129 lines on the page) and a
band of 150 bars with guitar, bass and drums (3,150 notes, 46 lines). 20 random one-note edits per song, page width
1,200, Release build. The PC was shared with another busy session during the run, so the numbers are under load.

| Step (ms, median / worst) | Guitar, 400 bars | Band, 150 bars, 3 tracks |
|---|---|---|
| Open: lay out and draw the whole song | 363 / 543 | 162 / 172 |
| After one edit: finish the changed bar | 0.0 / 0.1 | 0.0 / 0.0 |
| After one edit: finish the whole song | 1.9 / 21 | 1.2 / 26 |
| Redraw the whole song | 231 / 290 | 170 / 181 |
| alphaTab's "redraw from the changed bar" | 236 / 286 | 171 / 201 |
| **Redraw only 40 bars around the change** | **15 / 24** | **35 / 62** |
| **Turn those 40 bars into screen pixels** | **10 / 12** | **17 / 21** |
| Find the clicked note, ScoreShaper's own lookup | 0.005, right 7,200 of 7,200 heads | 0.007, right 5,100 of 5,100 |
| Find the clicked note, alphaTab's built-in lookup | 0.002, right 7,200 of 7,200 | 0.004, right 2,700 of 5,100 |

- **Target:** a typed or clicked change shows within 100 ms (median), 150 ms at worst, on this PC. Since the owner's
  answer (2026-12-06) the same target holds for an office laptop (4 cores, 8 GB memory, built-in graphics) with all
  tracks on screen; it is checked by running the app limited to 4 cores of this PC on a large band song.
- **Result:** redrawing the whole song misses it on long songs (170-360 ms); redrawing the bars in view meets it
  (about 25-55 ms from edit to pixels, worst about 110 ms when every step is at its worst at once).
- **alphaTab's own partial redraw** (`RenderHints.FirstChangedMasterBar`) is not faster in page layout and left the
  note-position list doubled (258 lines instead of 129), so it is not used.
- **alphaTab's own click lookup** chooses the beat by width only, across all tracks (it is made for the play
  cursor), so in the band song it returned the guitar note for every bass and drum click. ScoreShaper's own lookup
  was right for every note head.
- **If the target is missed on a slower PC:** draw fewer bars (only the lines in view, about 12-20 bars), draw the
  changed line first and the rest right after, and keep the pictures of unchanged lines.

Running it again (AC-002): a second run gave the same counts (lines, note heads, right notes) and times within the
noise of a shared PC: window redraw 12 / 18 and 28 / 61 ms, pixels 9 / 10 and 17 / 19 ms, whole-song redraw 223 / 253
and 161 / 205 ms. Both runs are kept (section 9).

## 5. Correctness (FR-006)

- Every edit command gets a unit test: change, save as Guitar Pro, reopen, compare note by note with the expected
  song (the existing `CheckGuitarPro` comparison), and the same for MIDI with `CheckMidi`.
- Undo test per command: the Guitar Pro bytes after "change, then undo" equal the bytes before the change.
- Round trip per feature: each stage's build tasks list one save-and-reopen test per feature in that stage, so a
  feature counts as done only when Guitar Pro keeps it. alphaTab's Guitar Pro writer is the same one the app's runs
  use today; a feature it cannot write is reported to the owner before that stage is built.
- Every edited bar passes the existing checks (bar length, playable notes, pitch range) before it is accepted.

## 6. Stage 1 build tasks (draft for SS-V2-PLAN)

Each task: at most about 300 changed lines, own tests, build with warnings as errors, scoped tests.

| Task | What it does | Done when |
|---|---|---|
| ED-MODEL | Edit commands for notes: set fret and string, pitch on the staff, remove, chord note | Tests: each command saved, reopened, same notes |
| ED-RHYTHM | Lengths, rests, dots, ties, triplets and other tuplets, bar fill check | Tests per command incl. refused overfull bar |
| ED-UNDO | Unlimited undo and redo over all commands | Change + undo gives the same bytes; redo gives the change |
| ED-BARS | Add and delete bars, time signature, key signature, tempo, repeat signs and endings | Tests incl. `CheckRepeats` |
| ED-TRACKS | Add, remove, rename tracks; instrument, tuning, capo | Tests: tuning change keeps the sounding notes or asks |
| ED-NEW | Empty song (title, one guitar track, 4/4, 120 bpm) and open any readable song for editing | Opens all formats the app reads |
| ED-VIEW | Page view of the bars in view, bitmap in the window, scroll, zoom, standard + tab, all tracks or chosen ones | 100 ms target met in the app with all tracks of a 6-track, 300-bar song, app limited to 4 cores |
| ED-CLICK | Click to note, click on an empty tab line to string and beat, cursor and selection drawing | Hit tests on generated songs, 100 % right |
| ED-KEYS | Keyboard entry on tab and staff, arrow movement, length and rest keys; own key list in Help | Tests on the command layer; key list in the guide |
| ED-CLIP | Select a range, copy, cut, paste, delete, across bars and tracks | Tests: paste keeps notes and lengths |
| ED-PLAY | Play from the cursor with the existing player; cursor follows | Time of the cursor matches the MIDI time |
| ED-SAVE | Save as .gp and .mid with reopen check; save over an input or output song after a confirmation dialog, old file to the Recycle Bin | Damaged or locked target gives a plain message; no half files; "No" in the dialog changes nothing |
| ED-FILES | Rename and delete song files (input or output) from the editor, each after a confirmation dialog; delete goes to the Recycle Bin | Tests: rename clash, locked file, read-only folder give plain messages; "No" changes nothing |
| ED-REVIEW | Unsure notes from audio input in another colour, next/previous unsure note, accept or fix | Works with the audio stage 1 output format |
| ED-DOCS | User guide, in-app help, changelog | Guide covers every stage 1 action |

The window placement (a tab, a window, or part of the overhauled main window) comes from SS-UX-PROPOSAL and adds one
task (ED-UI) once the owner has chosen.

## 7. Risks

- **alphaTab is a viewer, not an editor.** Partial redraw and click lookup were measured as unreliable or slow for
  editing (section 4) and are replaced by ScoreShaper's own code. Other gaps may show up per feature; each stage's
  round-trip tests catch them before the stage is called done.
- **Guitar Pro writing:** whatever alphaTab's writer cannot store cannot be saved; checked per feature (section 5).
- **Expectations:** users know MuseScore and Guitar Pro. Stage 1 is deliberately small; the store text must say
  "basic editor" until later stages exist.
- **Size:** about 15 tasks for stage 1; each later stage is 2-3 times that, since the owner merged 8 stages into 4.
  The owner chose to build stage 1 now although sales are still 0 (question 5).
- **Low-spec speed:** all tracks on screen costs about 2-3 times the drawing time of one track; an office laptop is
  slower than this PC. ED-VIEW must prove the target with the app limited to 4 cores; if it misses, fewer bars are
  drawn per step (section 4).
- **Licences:** nothing new. alphaTab (MPL-2.0) and SkiaSharp (MIT) are already shipped with their notices.
  MuseScore's code (GPL) was not read and is never used; neither program's look, wording, icons or shortcut map is
  copied.
- **Shared PC:** the measurements ran beside another busy session; a quiet PC should be faster, not slower.

## 8. Questions for the owner

1. **Stage order.** Is the order in `EDITOR-FEATURES.md` right: 1 basic editor, 2 guitar techniques, 3 drums,
   4 song structure and texts, 5 more notation, 6 layout and print, 7 sound and practice, 8 tools? Yes = build in this
   order (recommended: guitar techniques come right after the basics because ScoreShaper is a guitarist's tool).
2. **Tracks in view.** Should stage 1 show one track at a time (standard notation and tab, switch tracks in a list)?
   Yes = simpler and faster (recommended); No = all tracks at once on the page from the start (slower on big songs,
   about 2-3 times the drawing time measured above).
3. **Saving over songs.** Should the editor ever overwrite a song from the songs folder? No = it always saves a new
   file next to it or in the save folder (recommended: your input files stay untouched, as in every run today);
   Yes = "Save" replaces the original after the reopen check.
4. **Main way to enter notes.** Tab first (type fret numbers on strings; recommended for guitarists), with note names
   on the staff as the second way? Or staff first?
5. **Build now?** Build stage 1 now (yes), or wait until the store page sells (not now)?

**Owner answers 2026-12-06 (SS-EDITOR-OK):**
1. Keep the order, but in at most 4 stages; the owner chose a small first stage: 1 basic editor; 2 guitar
   techniques, drums, song structure and texts; 3 more notation, layout and print; 4 sound, practice and tools.
2. All tracks or chosen ones on screen (not one at a time), and it must run smoothly on a low-spec PC with all tracks
   being worked on; the test PC is an office laptop (4 cores, 8 GB memory, built-in graphics).
3. Input and output songs can be edited, saved over, renamed and deleted, and new songs created; every save-over,
   rename and delete asks first in a confirmation dialog. A replaced or deleted file goes to the Recycle Bin
   (ScoreShaper's existing rule; the owner did not ask for permanent deletes).
4. Tab and staff entry both, as equals, the way Guitar Pro works.
5. Build stage 1 now.

## 9. Running the measurements again (AC-002) and files

Kept in `research/editor/`:
- `redraw-probe/` (`RedrawProbe.csproj`, `Program.cs`): the speed and click probe. Build and run outside the repo:
  `dotnet build -c Release --artifacts-path <temp>/ss-editor/artifacts` in `redraw-probe`, then
  `<temp>/ss-editor/artifacts/bin/RedrawProbe/release/RedrawProbe.exe 20`. It prints one JSON line per song.
- `results/probe-run-1.jsonl` and `results/probe-run-2.jsonl`: the two runs behind section 4.
- `make-features.mjs`: builds `EDITOR-FEATURES.md` from the reading notes in `notes/` (every page's notes, the page
  lists and the merged checklist): `node make-features.mjs notes features-intro.md ../../docs/research/EDITOR-FEATURES.md`.
  It refuses to build if a note is missing from the checklist or listed twice. `notes/verdict-changes.json` holds the
  18 verdicts moved by hand after the merge.

## 10. Sample check (AC-003)

20 checklist features drawn at random were compared with every manual page they link (2026-12-06):
- **Own words:** all 20 pass. No feature shares more than 5 words in a row with its page, and none names a shortcut key.
- **Content and verdict:** 15 passed first time. Five were fixed:
  - EXP-012 now includes centring dynamics between two staves.
  - FIL-028 now links MuseScore's export page ("both").
  - EDT-008 now lists its items as examples.
  - VIE-011 is split: show and hide stay in stage 1, and moving and resizing panels became VIE-028 in stage 8 (stage
    4 since the owner merged the stages).
  - RHY-022 was a double of PLY-020 and was merged into it.
- The checklist still has 572 features after the fixes (one split, one merge).

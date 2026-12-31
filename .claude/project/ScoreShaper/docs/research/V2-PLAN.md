# ScoreShaper V2 build plan (SS-V2-PLAN)

Done 2026-12-06. The three approved proposals (`EDITOR-PROPOSAL.md` with `EDITOR-FEATURES.md`, `AUDIO-RESEARCH.md`,
`UX-PROPOSAL.md`) and the owner's answers of 2026-12-06 (SPEC.md section 6) turned into one ordered list of build tasks,
imported into `tasks/` with `node tools/tasks.mjs import`. No app code was changed.

- **78 tasks**: Shared 3, Editor stage 1 34, Audio stage 1 21, Overhaul 12, Check pass 3, Release 1, Waiting for the owner 4.
- **Size**: every build task is at most about 300 changed lines with its tests (about 16,660 lines in all, estimated); each has its own tests or live check and leaves the app working.
- **Order** (execution_order 1226.01 onward, before SS-V2-SALES): shared parts first (editor base in Core, design-system growth in
  `App.xaml`), then editor stage 1 (Core commands, then the window), then audio input stage 1 (its review step needs the editor),
  then the remaining overhaul steps, the check pass (SS-AUD-12 7.6 step 7 with the editor speed on 4 cores), one release task
  (version number and price asked there; butler push) and the four later stages waiting for the owner's go.
- **New packages**: only NAudio (in the add-on project, SS-AU-READ, ask-first in its task) and two downloads for the generated test
  audio (FluidSynth and the GeneralUser GS sound bank, SS-AU-TESTSET, approved by the owner 2026-12-06); ONNX Runtime only in the
  waiting audio stage 2.
- **SS-V2-SALES** now also depends on SS-V2-REL.

## 1. Ordered tasks

| # | Task | Title | Depends on | Size | Sources |
|---:|---|---|---|---:|---|
| 1 | SS-V2-EDIT-BASE | Editor base in Core: edit command, undo snapshot, bar check and test helper | SS-V2-PLAN | ~220 | EP-3.1, EP-3.2, EP-5, TOL-001 |
| 2 | SS-ED-SELECT | Selection model for the editor: notes, chords, ranges, whole track or song | SS-V2-EDIT-BASE | ~200 | ED-CLIP, EDT-001, EDT-002, EDT-004, EDT-005 |
| 3 | SS-V2-DESIGN-A | Design system growth 1: rail item, toggle, segmented control, status pill, key caps, large numbers, score colours | SS-V2-PLAN | ~200 | UX-5a, UX-5b, F28, F09, F47 |
| 4 | SS-V2-DESIGN-B | Design system growth 2: teaching tip, toast with Undo, right-click menu, file tree, stage list | SS-V2-DESIGN-A | ~260 | UX-5c, UX-5d, F11, F14, F27, F29, F40, F41, F46 |
| 5 | SS-ED-MODEL-A | Editor commands for tab notes: set fret and string, remove a note, add a chord note | SS-V2-EDIT-BASE | ~230 | ED-MODEL, EDT-034, NOT-014, NOT-004 |
| 6 | SS-ED-MODEL-B | Editor commands for staff pitch: set a pitch, accidentals, semitone and octave moves, neighbouring string | SS-ED-MODEL-A, SS-ED-SELECT | ~260 | ED-MODEL, NOT-005, NOT-006, NOT-007, NOT-009, NOT-015, EDT-010, EDT-035 |
| 7 | SS-ED-RHYTHM-A | Editor commands for note lengths, dots and rests with the bar fill check | SS-V2-EDIT-BASE, SS-ED-SELECT | ~220 | ED-RHYTHM, RHY-001, RHY-002, RHY-003, RHY-004 |
| 8 | SS-ED-RHYTHM-B | Editor commands for ties, triplets and other tuplets, clearing bars and deleting notes | SS-ED-RHYTHM-A, SS-ED-SELECT | ~270 | ED-RHYTHM, RHY-005, RHY-006, RHY-019, EDT-012 |
| 9 | SS-ED-BARS-A | Editor commands to insert and delete bars in all tracks and to set time signatures | SS-V2-EDIT-BASE, SS-ED-SELECT | ~240 | ED-BARS, BAR-001, BAR-002, BAR-003, BAR-009, TOL-005 |
| 10 | SS-ED-BARS-B | Editor commands for key signature, tempo, repeats and alternate endings | SS-ED-BARS-A | ~250 | ED-BARS, BAR-004, BAR-015, REP-001, REP-005 |
| 11 | SS-ED-TRACKS-A | Editor commands to add, remove, rename and reorder tracks and set instrument and staves | SS-V2-EDIT-BASE | ~260 | ED-TRACKS, TRK-001, TRK-002, TRK-003, TRK-004, TRK-005, TRK-008, TRK-010, SET-003, SET-011 |
| 12 | SS-ED-TRACKS-B | Editor commands for strings, tuning and capo | SS-ED-TRACKS-A | ~270 | ED-TRACKS, TRK-019, TRK-020, TRK-021, TRK-026, TRK-027, LAY-065, TOL-017 |
| 13 | SS-ED-UNDO | Unlimited undo and redo over every editor command | SS-ED-MODEL-B, SS-ED-RHYTHM-B, SS-ED-BARS-B, SS-ED-TRACKS-B | ~200 | ED-UNDO, EDT-011, EP-5, F19 |
| 14 | SS-ED-NEW | Start an empty song or open any song ScoreShaper reads for editing | SS-ED-TRACKS-A, SS-ED-UNDO | ~230 | ED-NEW, FIL-001, FIL-015, FIL-018, SET-002, SET-004 |
| 15 | SS-ED-CLIP | Copy, cut, paste and delete a selection across bars and tracks | SS-ED-SELECT, SS-ED-UNDO | ~240 | ED-CLIP, EDT-014, EDT-012 |
| 16 | SS-ED-CURSOR | Editor cursor and its movement in Core | SS-ED-SELECT, SS-ED-MODEL-B | ~200 | ED-KEYS, VIE-005, NOT-001, NOT-003, NOT-009, NOT-021 |
| 17 | SS-ED-ENTRY-A | Note entry on tab and staff as equals: frets, letters, string numbers, length and overwrite | SS-ED-CURSOR, SS-ED-MODEL-B, SS-ED-RHYTHM-A, SS-ED-UNDO | ~270 | ED-KEYS, EP-3.5, EP-OA4, NOT-001, NOT-002, NOT-003, NOT-005, NOT-007, NOT-008, NOT-016, NOT-019 |
| 18 | SS-ED-ENTRY-B | Note entry extras: rhythm first, insert mode and filling a short bar | SS-ED-ENTRY-A, SS-ED-BARS-A | ~200 | ED-KEYS, NOT-016, NOT-017, NOT-018 |
| 19 | SS-ED-SAVE-A | Save an edited song as Guitar Pro or MIDI with the reopen check (Core) | SS-ED-NEW | ~260 | ED-SAVE, EP-3.7, EP-OA3, FIL-009, MID-020 |
| 20 | SS-ED-FILES | Rename and delete song files in Core with plain messages | SS-ED-SAVE-A | ~180 | ED-FILES, EP-OA3, FIL-007 |
| 21 | SS-ED-VIEW-A | Draw the bars in view for the editor in Core, with note positions and a line cache | SS-V2-EDIT-BASE | ~290 | ED-VIEW, EP-3.3, EP-4, EP-4b, VIE-001, TRK-015 |
| 22 | SS-ED-CLICK | Find the clicked note, string, beat or staff pitch in Core | SS-ED-VIEW-A | ~200 | ED-CLICK, EP-3.4, NOT-004, NOT-006, VIE-006 |
| 23 | SS-ED-PLAY | Play the edited song from the cursor in Core: MIDI, time map and note preview | SS-ED-CURSOR | ~200 | ED-PLAY, EP-3.6, PLY-001, NOT-020 |
| 24 | SS-ED-UI-A | Left rail with Start and Editor; the Start page in its own area | SS-V2-DESIGN-B | ~230 | ED-UI, EP-3.8, UX-OA1, UX-2a, UX-2b, UX-7.3, UX-S01, UX-S05, VIE-017, F40, F47 |
| 25 | SS-ED-VIEW-B | Show the music in the Editor area: scroll, zoom, page or line, all or chosen tracks | SS-ED-UI-A, SS-ED-VIEW-A, SS-ED-NEW | ~280 | ED-VIEW, EP-OA2, EP-4, VIE-001, VIE-002, VIE-004, VIE-010, TRK-015, LAY-046, F27 |
| 26 | SS-ED-OVERLAY | Cursor, selection, bar errors and mouse clicks on the editor music | SS-ED-VIEW-B, SS-ED-CLICK, SS-ED-CURSOR | ~260 | ED-CLICK, NOT-004, NOT-006, NOT-021, EDT-001, EDT-002, EDT-004, TOL-001, VIE-006 |
| 27 | SS-ED-UI-B | Editor files panel: your songs, songs from audio, ScoreShaper's results, new song and open | SS-ED-OVERLAY | ~270 | ED-UI, ED-NEW, UX-S05, UX-OA6, FIL-001, FIL-002, FIL-003, SET-002, SET-004 |
| 28 | SS-ED-UI-C | Editor toolbars and status line | SS-ED-UI-B, SS-ED-ENTRY-B, SS-ED-CLIP | ~270 | ED-UI, UX-S05, EP-OA4, NOT-022, VIE-012, VIE-013, VIE-016, FIL-008, F19 |
| 29 | SS-ED-KEYS | Editor keyboard: ScoreShaper's own key list and keyboard-only use | SS-ED-UI-C | ~250 | ED-KEYS, EP-3.5, EP-7b, F18, VIE-005, CUS-005, ACC-001 |
| 30 | SS-ED-UI-D1 | Editor side panel and clicks on marks in the music | SS-ED-KEYS, SS-ED-TRACKS-B, SS-ED-BARS-B | ~180 | ED-UI, UX-S05, TRK-005, TRK-007, BAR-027, EDT-008, VIE-011, VIE-014 |
| 31 | SS-ED-UI-D2 | Editor tuning window and right-click menus | SS-ED-UI-D1, SS-ED-PLAY | ~180 | ED-UI, TOL-017, VIE-012, VIE-018, NOT-023, ACC-002 |
| 32 | SS-ED-OVERVIEW | Editor overview strip and go to bar | SS-ED-UI-D2 | ~200 | ED-UI, VIE-007, VIE-008, EDT-006 |
| 33 | SS-ED-PLAY-UI | Play from the cursor in the editor with a following play line | SS-ED-OVERVIEW | ~230 | ED-PLAY, PLY-001, PLY-002, VIE-006, VIE-020, VIE-022, NOT-020, LAY-046 |
| 34 | SS-ED-SAVE-B | Save in the editor: Save, Save as, save over with a question, unsaved changes, and the Demo rule | SS-ED-PLAY-UI, SS-ED-SAVE-A | ~260 | ED-SAVE, EP-OA3, UX-S12, UX-OA7, UX-6, FIL-008, FIL-009, F12 |
| 35 | SS-ED-FILES-UI | Rename, delete and show in folder from the editor, each after a question | SS-ED-SAVE-B, SS-ED-FILES | ~200 | ED-FILES, EP-OA3, UX-S05, UX-S12, FIL-007, F12 |
| 36 | SS-ED-RECOVER | Editor backup copies and restore after a crash | SS-ED-FILES-UI | ~220 | INS-006, CUS-021 |
| 37 | SS-ED-DOCS | Editor user guide, in-app help, quick start and changelog | SS-ED-RECOVER | ~250 | ED-DOCS, EP-7a, EP-7b, EP-OA5, INS-001, INS-002, INS-003 |
| 38 | SS-AU-READ | Audio add-on project, its contract in Core, and reading WAV, MP3, FLAC and M4A | SS-V2-PLAN | ~290 | AU-READ, AR-7.1, AR-10b, AR-OA3, AR-OA4 |
| 39 | SS-AU-TESTSET | Generated audio test set and the accuracy evaluator | SS-AU-READ | ~280 | AU-ACCURACY, AR-4, AR-5, AR-OA1 |
| 40 | SS-AU-PYIN-A | pYIN step 1 in C#: pitch candidates and their chances per frame | SS-AU-TESTSET | ~240 | AU-PYIN, AR-7.2 |
| 41 | SS-AU-PYIN-B | pYIN step 2 in C#: voiced path and cutting the pitch track into notes | SS-AU-PYIN-A | ~250 | AU-PYIN, AR-7.2 |
| 42 | SS-AU-SPECTRUM | The second way for the cross-check: the plain spectrum method in C# | SS-AU-TESTSET | ~200 | AU-CROSS, AR-7.4 |
| 43 | SS-AU-DRUMS | Drum hits in C#: band onsets for kick, snare and hi-hat | SS-AU-TESTSET | ~200 | AU-DRUMS-BEATS, AR-7.2 |
| 44 | SS-AU-BEATS | Beat tracker in C# with half and double tempo choices | SS-AU-TESTSET | ~250 | AU-DRUMS-BEATS, AR-7.3 |
| 45 | SS-AU-CROSS | Cross-check: mark each note sure or unsure | SS-AU-PYIN-B, SS-AU-SPECTRUM | ~200 | AU-CROSS, AR-7.4, AR-9 |
| 46 | SS-AU-JOB | The add-on's job: steps, progress and Stop | SS-AU-CROSS, SS-AU-DRUMS, SS-AU-BEATS | ~220 | AU-UI, AR-2a, AR-7.1 |
| 47 | SS-AU-MIDI | Found notes to a ScoreShaper song: MIDI, import, strings and frets, key suggestion | SS-AU-READ | ~260 | AU-MIDI, AU-DRUMS-BEATS, AR-7.3, AR-7.5, AR-8 |
| 48 | SS-AU-RUNRULE | Unsure marks stored in the song file, and no unchecked song in a run | SS-AU-MIDI | ~230 | AU-REVIEW, AR-9 |
| 49 | SS-AU-SAVE | Save songs made from audio in the songs folder under 'From audio', with the Demo limit | SS-AU-RUNRULE | ~180 | AU-UI, UX-OA6, UX-OA7, AR-10e |
| 50 | SS-AU-FIND | Find, check and load the Audio Add-on | SS-AU-JOB | ~230 | AU-PACK, AR-10c, AR-10d |
| 51 | SS-AU-PACK | Build the Audio Add-on zip with its file list, notices and install text | SS-AU-FIND, SS-AU-SAVE | ~220 | AU-PACK, AR-2a, AR-10a, AR-10b, AR-10f |
| 52 | SS-AU-ACCURACY | Accuracy gate on every add-on build | SS-AU-PACK | ~150 | AU-ACCURACY, AR-5 |
| 53 | SS-AU-UI-A | Audio area in the rail with its stage list and the add-on missing screen | SS-AU-ACCURACY, SS-ED-UI-A | ~230 | AU-UI, UX-S07, UX-2b, UX-OA1, UX-7.4, AR-10c, AR-10f, F46, F40 |
| 54 | SS-AU-UI-B | Audio screens: choose the sound file and what is in it, then the working screen with Stop | SS-AU-UI-A | ~260 | AU-UI, UX-S08, UX-S09, AR-7.1, AR-OA4, UX-OA6 |
| 55 | SS-AU-UI-C | Audio result screen: large numbers, tempo fix, key to confirm, check now or later | SS-AU-UI-B, SS-ED-UI-B | ~220 | AU-UI, UX-S10, AR-7.3, F08 |
| 56 | SS-AU-REVIEW-A | Checking unsure notes in Core: next, keep, delete, accept all, counter | SS-AU-UI-C, SS-ED-UNDO, SS-ED-SAVE-A | ~230 | AU-REVIEW, ED-REVIEW, AR-9, AR-OA2 |
| 57 | SS-AU-REVIEW-B | Check bar in the editor for songs made from audio | SS-AU-REVIEW-A, SS-ED-SAVE-B, SS-ED-UI-D1 | ~260 | AU-REVIEW, ED-REVIEW, UX-S06, UX-7.4, AR-8, AR-9, AR-OA2, UX-OA7, F21 |
| 58 | SS-AU-DOCS | Audio input user guide, help, quick start and changelog | SS-AU-REVIEW-B | ~200 | AU-UI, AR-6, AR-11, AR-10f, AR-OA1 |
| 59 | SS-UX-RESULTS-A | Results: search box, count chips and status pills | SS-V2-DESIGN-A, SS-DND, SS-ED-UI-A | ~220 | UX-S02, UX-7.1, F09, F10 |
| 60 | SS-UX-RESULTS-B | Results: right-click menu with Open in the editor, drag handle and drag hint | SS-UX-RESULTS-A, SS-ED-SAVE-B | ~230 | UX-S02, UX-S04, UX-7.1, F39, F40, F41, F14 |
| 61 | SS-UX-UNDO-DELETE | Undo after Delete results | SS-V2-DESIGN-B, SS-ED-UI-A | ~220 | UX-S13, UX-OA8, UX-7.1, F11, F12 |
| 62 | SS-UX-RUN-INFO | Run information: expected time, song N of M, time left, Demo bar and limit | SS-V2-DESIGN-A, SS-ED-UI-A | ~200 | UX-S01, UX-S03, UX-7.1, F05, F07, F23 |
| 63 | SS-UX-FIRST-RUN | First start and first run: example row, Get started list, first-run notice | SS-UX-RESULTS-B | ~240 | UX-S01, UX-S04, UX-OA2, UX-OA3, UX-7.1, F01, F03, F37 |
| 64 | SS-UX-PRACTICE-A | Now playing: bar and beat counter and notes that light up | SS-V2-DESIGN-A, SS-ED-UI-A | ~200 | UX-S02, UX-OA4, UX-7.1, F15, F17 |
| 65 | SS-UX-PRACTICE-B | Practice playback in Core: speed, count-in and a loop of marked bars | SS-UX-PRACTICE-A | ~230 | UX-OA4, UX-7.1, F15, F16 |
| 66 | SS-UX-PRACTICE-C | Now playing practice controls: mark bars, loop, speed and count-in | SS-UX-PRACTICE-B | ~220 | UX-S02, UX-OA4, UX-7.1, F15, F16 |
| 67 | SS-UX-LOOK | Look page in All settings: theme, main colour and motion | SS-V2-DESIGN-B, SS-ED-UI-A | ~230 | UX-S11, UX-OA5, UX-7.2, F26, F29, F32, CUS-021 |
| 68 | SS-UX-HELP-A | Keyboard shortcuts window and Help menu entry | SS-AU-REVIEW-B, SS-UX-RESULTS-A, SS-UX-RESULTS-B | ~230 | UX-S14, UX-S15, UX-7.5, F14, F18, CUS-005 |
| 69 | SS-UX-HELP-B | Shortcut shown in every tooltip and menu item | SS-UX-HELP-A, SS-UX-RESULTS-B, SS-UX-PRACTICE-C, SS-UX-LOOK | ~220 | UX-7.5, F14, CUS-005 |
| 70 | SS-UX-SMALL | Small windows: 1366 wide, under 800 high, and the 900x600 minimum | SS-UX-HELP-B, SS-UX-FIRST-RUN, SS-UX-UNDO-DELETE, SS-UX-RUN-INFO | ~220 | UX-2c, UX-7.6 |
| 71 | SS-V2-CHECK-DISPLAY | Check pass 1: scaling, screens, monitors, themes and contrast | SS-UX-SMALL, SS-AU-DOCS, SS-ED-DOCS | ~150 | UX-7.6, UX-5d, UX-7.2, F27, F31 |
| 72 | SS-V2-CHECK-ACCESS | Check pass 2: screen reader, keyboard only and the walks | SS-V2-CHECK-DISPLAY | ~150 | UX-7.6, UX-4, ACC-001 |
| 73 | SS-V2-CHECK-SPEED | Check pass 3: editor speed on 4 cores and audio time and memory | SS-V2-CHECK-ACCESS | ~120 | UX-7.6, EP-4, EP-OA2, AR-2a |
| 74 | SS-V2-REL | Release the new version with the editor, audio input and the overhaul | SS-V2-CHECK-SPEED | ~150 | OWN-REL, AR-10a, AU-PACK |
| 75 | SS-ED-STAGE2 | Editor stage 2: guitar techniques, drums, song structure and texts | SS-V2-REL | waits | EF-STAGE2, EP-OA1 |
| 76 | SS-ED-STAGE3 | Editor stage 3: more notation, layout and print | SS-V2-REL | waits | EF-STAGE3, EP-OA1 |
| 77 | SS-ED-STAGE4 | Editor stage 4: sound, practice and tools | SS-V2-REL | waits | EF-STAGE4, EP-OA1 |
| 78 | SS-AU-STAGE2 | Audio input stage 2: chords with Basic Pitch and better tempo with beat_this | SS-V2-REL | waits | AU-STAGE2, AR-2b, AR-OA3 |

## 2. Coverage: every approved point and its task(s)

Built by the same script that wrote the rows; it refuses to write when a point has no task or a task has no point.

### 2.1 Editor proposal (draft tasks, design, speed, correctness, risks, owner answers)

| Point | Source | What | Task(s) |
|---|---|---|---|
| ED-MODEL | EDITOR-PROPOSAL 6 | Edit commands for notes: fret and string, staff pitch, remove, chord note | SS-ED-MODEL-A, SS-ED-MODEL-B |
| ED-RHYTHM | EDITOR-PROPOSAL 6 | Lengths, rests, dots, ties, triplets and other tuplets, bar fill check | SS-ED-RHYTHM-A, SS-ED-RHYTHM-B |
| ED-UNDO | EDITOR-PROPOSAL 6 | Unlimited undo and redo over all commands | SS-ED-UNDO |
| ED-BARS | EDITOR-PROPOSAL 6 | Add and delete bars, time and key signature, tempo, repeats and endings | SS-ED-BARS-A, SS-ED-BARS-B |
| ED-TRACKS | EDITOR-PROPOSAL 6 | Add, remove, rename tracks; instrument, tuning, capo | SS-ED-TRACKS-A, SS-ED-TRACKS-B |
| ED-NEW | EDITOR-PROPOSAL 6 | Empty song and open any readable song for editing | SS-ED-NEW, SS-ED-UI-B |
| ED-VIEW | EDITOR-PROPOSAL 6 | Page view of the bars in view, scroll, zoom, standard + tab, all or chosen tracks; 100 ms on 4 cores | SS-ED-VIEW-A, SS-ED-VIEW-B |
| ED-CLICK | EDITOR-PROPOSAL 6 | Click to note, empty tab line to string and beat, cursor and selection drawing | SS-ED-CLICK, SS-ED-OVERLAY |
| ED-KEYS | EDITOR-PROPOSAL 6 | Keyboard entry on tab and staff, arrows, length and rest keys; own key list in Help | SS-ED-CURSOR, SS-ED-ENTRY-A, SS-ED-ENTRY-B, SS-ED-KEYS |
| ED-CLIP | EDITOR-PROPOSAL 6 | Select a range, copy, cut, paste, delete across bars and tracks | SS-ED-SELECT, SS-ED-CLIP |
| ED-PLAY | EDITOR-PROPOSAL 6 | Play from the cursor with the existing player; cursor follows | SS-ED-PLAY, SS-ED-PLAY-UI |
| ED-SAVE | EDITOR-PROPOSAL 6 | Save .gp and .mid with reopen check; save over after a confirmation, old file to the Recycle Bin | SS-ED-SAVE-A, SS-ED-SAVE-B |
| ED-FILES | EDITOR-PROPOSAL 6 | Rename and delete song files after a confirmation; delete to the Recycle Bin | SS-ED-FILES, SS-ED-FILES-UI |
| ED-REVIEW | EDITOR-PROPOSAL 6 | Unsure notes from audio in another colour, next/previous, accept or fix | SS-AU-REVIEW-A, SS-AU-REVIEW-B |
| ED-DOCS | EDITOR-PROPOSAL 6 | User guide, in-app help, changelog | SS-ED-DOCS |
| ED-UI | EDITOR-PROPOSAL 6 | Window placement of the editor (from SS-UX-PROPOSAL) | SS-ED-UI-A, SS-ED-UI-B, SS-ED-UI-C, SS-ED-UI-D1, SS-ED-UI-D2, SS-ED-OVERVIEW |
| EP-3.1 | EDITOR-PROPOSAL 3.1 | Edit commands in Core/Editing, undo by Beat.Clone copies, no undo limit | SS-V2-EDIT-BASE |
| EP-3.2 | EDITOR-PROPOSAL 3.2 | After every command: finish the changed bar and check it; refuse with a plain sentence | SS-V2-EDIT-BASE |
| EP-3.3 | EDITOR-PROPOSAL 3.3 | Draw only the bars in view with alphaTab onto ScoreShaper's surface; overlay drawn on top | SS-ED-VIEW-A |
| EP-3.4 | EDITOR-PROPOSAL 3.4 | Own click lookup: line by height, bar by width, closest note head in all staves | SS-ED-CLICK |
| EP-3.5 | EDITOR-PROPOSAL 3.5 | Tab and staff entry as equals; own key choice listed in Help | SS-ED-ENTRY-A, SS-ED-KEYS |
| EP-3.6 | EDITOR-PROPOSAL 3.6 | Play from the cursor: MIDI from the existing writer, PartPlayer | SS-ED-PLAY |
| EP-3.7 | EDITOR-PROPOSAL 3.7 | Save to a temporary name, reopen and compare, then replace; Recycle Bin | SS-ED-SAVE-A |
| EP-3.8 | EDITOR-PROPOSAL 3.8 | Placement from the overhaul; Start keeps 3 steps | SS-ED-UI-A |
| EP-4 | EDITOR-PROPOSAL 4 | Speed target 100 ms median / 150 ms worst, office laptop, checked on 4 cores | SS-ED-VIEW-A, SS-ED-VIEW-B, SS-V2-CHECK-SPEED |
| EP-4b | EDITOR-PROPOSAL 4 | No whole-song redraw, no alphaTab partial redraw or click lookup; fallback: fewer bars, changed line first, keep pictures | SS-ED-VIEW-A |
| EP-5 | EDITOR-PROPOSAL 5 | Correctness: per-command save-reopen-compare, undo bytes test, round trip per feature, alphaTab writer gaps reported | SS-V2-EDIT-BASE, SS-ED-UNDO |
| EP-7a | EDITOR-PROPOSAL 7 | Expectations: 'basic editor' wording until later stages exist | SS-ED-DOCS |
| EP-7b | EDITOR-PROPOSAL 7 | Licences: alphaTab and SkiaSharp notices; MuseScore code never used; no copied look, words, icons or key map | SS-ED-KEYS, SS-ED-DOCS |
| EP-OA1 | EDITOR-PROPOSAL 8 answer 1 | 4 stages, small first stage | SS-ED-STAGE2, SS-ED-STAGE3, SS-ED-STAGE4 |
| EP-OA2 | EDITOR-PROPOSAL 8 answer 2 | All or chosen tracks on screen; smooth on an office laptop (4 cores, 8 GB, built-in graphics) | SS-ED-VIEW-B, SS-V2-CHECK-SPEED |
| EP-OA3 | EDITOR-PROPOSAL 8 answer 3 | Input and output songs edited, saved over, renamed, deleted, created; confirmation first; Recycle Bin | SS-ED-SAVE-A, SS-ED-FILES, SS-ED-SAVE-B, SS-ED-FILES-UI |
| EP-OA4 | EDITOR-PROPOSAL 8 answer 4 | Tab and staff entry as equals | SS-ED-ENTRY-A, SS-ED-UI-C |
| EP-OA5 | EDITOR-PROPOSAL 8 answer 5 | Build stage 1 now | SS-ED-DOCS |
| EF-STAGE2 | EDITOR-FEATURES 2 | Stage 2: guitar techniques, drums, song structure and texts (97 features) | SS-ED-STAGE2 |
| EF-STAGE3 | EDITOR-FEATURES 2 | Stage 3: more notation, layout and print (183 features) | SS-ED-STAGE3 |
| EF-STAGE4 | EDITOR-FEATURES 2 | Stage 4: sound, practice and tools (139 features) | SS-ED-STAGE4 |

### 2.2 Audio research (draft tasks, pipeline, delivery, limits, owner answers)

| Point | Source | What | Task(s) |
|---|---|---|---|
| AU-READ | AUDIO-RESEARCH 12.1 | Read WAV, MP3, FLAC, M4A (NAudio, Media Foundation), mono, resampled | SS-AU-READ |
| AU-PYIN | AUDIO-RESEARCH 12.2 | pYIN in C#, research numbers within 2 points | SS-AU-PYIN-A, SS-AU-PYIN-B |
| AU-DRUMS-BEATS | AUDIO-RESEARCH 12.3 | Band-onset drums, beat tracker and key in C# | SS-AU-DRUMS, SS-AU-BEATS, SS-AU-MIDI |
| AU-CROSS | AUDIO-RESEARCH 12.4 | Cross-check and the sure/unsure mark with each note | SS-AU-SPECTRUM, SS-AU-CROSS |
| AU-MIDI | AUDIO-RESEARCH 12.5 | Notes, tempo, bars to MIDI, MidiImporter; track names '(from audio)' | SS-AU-MIDI |
| AU-UI | AUDIO-RESEARCH 12.6 | Audio button, file choice, what-is-it choice, progress with Stop, results marked From audio | SS-AU-JOB, SS-AU-SAVE, SS-AU-UI-A, SS-AU-UI-B, SS-AU-UI-C, SS-AU-DOCS |
| AU-REVIEW | AUDIO-RESEARCH 12.7 | Unsure notes in the editor; no unchecked notes in a run | SS-AU-RUNRULE, SS-AU-REVIEW-A, SS-AU-REVIEW-B |
| AU-PACK | AUDIO-RESEARCH 12.8 | Add-on zip, SHA-256 list, notices, app finds and checks it, butler channel, itch.io texts | SS-AU-FIND, SS-AU-PACK, SS-V2-REL |
| AU-ACCURACY | AUDIO-RESEARCH 12.9 | Test set on every add-on build, fail on a drop of more than 2 points | SS-AU-TESTSET, SS-AU-ACCURACY |
| AU-STAGE2 | AUDIO-RESEARCH 12.10 | Stage 2 only: AU-ONNX, AU-CHORDS; AU-STEMS only with a sellable stem splitter | SS-AU-STAGE2 |
| AR-2a | AUDIO-RESEARCH 2 | Stage 1 limits: add-on under 10 MB; a 38-second take in 20-31 s and under 0.4 GB | SS-AU-JOB, SS-AU-PACK, SS-V2-CHECK-SPEED |
| AR-2b | AUDIO-RESEARCH 2 | Final limits for later stages: download at most 150 MB, memory at most 2 GB, 3-minute mix at most 6 minutes | SS-AU-STAGE2 |
| AR-4 | AUDIO-RESEARCH 4 | Generated test set only, with right answers per note | SS-AU-TESTSET |
| AR-5 | AUDIO-RESEARCH 5 | Scoring rule: same pitch, start within 50 ms; drums by hit and piece; tempo within 4 % | SS-AU-TESTSET, SS-AU-ACCURACY |
| AR-6 | AUDIO-RESEARCH 6 | What the app may state (BR-002): 94-100 % of sure single-line notes right, on generated music | SS-AU-DOCS |
| AR-7.1 | AUDIO-RESEARCH 7 | Pick a sound file and say single notes or drums | SS-AU-READ, SS-AU-JOB, SS-AU-UI-B |
| AR-7.2 | AUDIO-RESEARCH 7 | pYIN notes; band onsets for kick, snare, hi-hat | SS-AU-PYIN-A, SS-AU-PYIN-B, SS-AU-DRUMS |
| AR-7.3 | AUDIO-RESEARCH 7 | Beat tracker with Half/Double fix; key as a suggestion the user confirms | SS-AU-BEATS, SS-AU-MIDI, SS-AU-UI-C |
| AR-7.4 | AUDIO-RESEARCH 7 | Cross-check pYIN and spectrum method; agreed notes sure | SS-AU-SPECTRUM, SS-AU-CROSS |
| AR-7.5 | AUDIO-RESEARCH 7 | Notes become MIDI and go through ScoreShaper's MIDI import | SS-AU-MIDI |
| AR-8 | AUDIO-RESEARCH 8 | Tempo and bars, track names and sounds, strings and frets by TabPlanner, 'made from audio' sentence | SS-AU-MIDI, SS-AU-REVIEW-B |
| AR-9 | AUDIO-RESEARCH 9 | Review: marked From audio, next unsure key, any change makes sure, bent notes unsure, counter, run rule | SS-AU-CROSS, SS-AU-RUNRULE, SS-AU-REVIEW-A, SS-AU-REVIEW-B |
| AR-10a | AUDIO-RESEARCH 10 | Separate free download, butler channel windows-audio-addon, main zip unchanged | SS-AU-PACK, SS-V2-REL |
| AR-10b | AUDIO-RESEARCH 10 | Add-on contents: .NET code, NAudio, third-party notices (librosa ISC, NAudio MIT) | SS-AU-READ, SS-AU-PACK |
| AR-10c | AUDIO-RESEARCH 10 | Unzipped into 'Audio Add-on'; without it the app says how to get it | SS-AU-FIND, SS-AU-UI-A |
| AR-10d | AUDIO-RESEARCH 10 | SHA-256 list checked before first use after an update; names a damaged or missing file | SS-AU-FIND |
| AR-10e | AUDIO-RESEARCH 10 | Audio works in the Demo with its 10-songs-per-run limit | SS-AU-SAVE |
| AR-10f | AUDIO-RESEARCH 10 | Windows warning text for the unsigned add-on | SS-AU-PACK, SS-AU-UI-A, SS-AU-DOCS |
| AR-11 | AUDIO-RESEARCH 11 | What it cannot do, told plainly to the user | SS-AU-DOCS |
| AR-OA1 | AUDIO-RESEARCH 13 answer 1 | No own recordings: numbers stay 'on generated music only' | SS-AU-TESTSET, SS-AU-DOCS |
| AR-OA2 | AUDIO-RESEARCH 13 answer 2 | 'Accept all unsure notes' always shown; no setting | SS-AU-REVIEW-A, SS-AU-REVIEW-B |
| AR-OA3 | AUDIO-RESEARCH 13 answer 3 | Stage 1 now; stage 2 after written permission, a lawyer's opinion or the owner accepting the doubt | SS-AU-READ, SS-AU-STAGE2 |
| AR-OA4 | AUDIO-RESEARCH 13 answer 4 | One instrument at a time is useful enough | SS-AU-READ, SS-AU-UI-B |

### 2.3 Overhaul proposal (screens, window, walks, design system, rules, build order, owner answers)

| Point | Source | What | Task(s) |
|---|---|---|---|
| UX-S01 | UX-PROPOSAL 3.1 | 01 First start: step 1 line, Demo limit under the drop zone, example row, Get started list | SS-ED-UI-A, SS-UX-RUN-INFO, SS-UX-FIRST-RUN |
| UX-S02 | UX-PROPOSAL 3.1 | 02 Results: search, chips, pills, drag handle and hint, right-click menu, Now playing practice tools | SS-UX-RESULTS-A, SS-UX-RESULTS-B, SS-UX-PRACTICE-A, SS-UX-PRACTICE-C |
| UX-S03 | UX-PROPOSAL 3.1 | 03 While running: song N of M, time left, Demo bar, estimate before a run | SS-UX-RUN-INFO |
| UX-S04 | UX-PROPOSAL 3.1 | 04 First run finished: green notice once, drag teaching tip once | SS-UX-RESULTS-B, SS-UX-FIRST-RUN |
| UX-S05 | UX-PROPOSAL 3.2 | 05 Editor: files panel, two toolbar rows, music, side panel, status line | SS-ED-UI-A, SS-ED-UI-B, SS-ED-UI-C, SS-ED-UI-D1, SS-ED-FILES-UI |
| UX-S06 | UX-PROPOSAL 3.2 | 06 Checking a song made from audio: check bar, amber marks, heard-as, Keep/Delete | SS-AU-REVIEW-B |
| UX-S07 | UX-PROPOSAL 3.3 | 07 Audio add-on missing | SS-AU-UI-A |
| UX-S08 | UX-PROPOSAL 3.3 | 08 Audio choose | SS-AU-UI-B |
| UX-S09 | UX-PROPOSAL 3.3 | 09 Audio working | SS-AU-UI-B |
| UX-S10 | UX-PROPOSAL 3.3 | 10 Audio ready | SS-AU-UI-C |
| UX-S11 | UX-PROPOSAL 3.4 | 11 Look page | SS-UX-LOOK |
| UX-S12 | UX-PROPOSAL 3.2 | 12 Save over, rename, delete and leave-unsaved dialogs | SS-ED-SAVE-B, SS-ED-FILES-UI |
| UX-S13 | UX-PROPOSAL 3.1 | 13 Undo toast after Delete results | SS-UX-UNDO-DELETE |
| UX-S14 | UX-PROPOSAL 3.5 | 14 Help menu with Keyboard shortcuts (Ctrl+/) | SS-UX-HELP-A |
| UX-S15 | UX-PROPOSAL 3.5 | 15 Keyboard shortcuts window | SS-UX-HELP-A |
| UX-2a | UX-PROPOSAL 2 | Header tagline 'Cut, transpose, convert and edit Guitar Pro and MIDI songs' | SS-ED-UI-A |
| UX-2b | UX-PROPOSAL 2 | Rail 76 px: Start, Editor, Audio; Help and All settings stay | SS-ED-UI-A, SS-AU-UI-A |
| UX-2c | UX-PROPOSAL 2 | 1366 wide, below 800 high and 900x600 layouts | SS-UX-SMALL |
| UX-4 | UX-PROPOSAL 4 | Walks W1-W9 with click counts | SS-V2-CHECK-ACCESS |
| UX-5a | UX-PROPOSAL 5 | Kept design system (font, type ramp, grid, corners, sizes, icons, one accent, InfoBar) | SS-V2-DESIGN-A |
| UX-5b | UX-PROPOSAL 5 | New parts: rail, toggle, segmented control, status pill, key caps, large numbers, score colours | SS-V2-DESIGN-A |
| UX-5c | UX-PROPOSAL 5 | New parts: teaching tip, toast, right-click menu, file tree, stage list | SS-V2-DESIGN-B |
| UX-5d | UX-PROPOSAL 5 | 65-character lines, Windows motion times, contrast measured again | SS-V2-DESIGN-B, SS-V2-CHECK-DISPLAY |
| UX-6 | UX-PROPOSAL 6 | Owner rules kept (table of section 6) | SS-ED-SAVE-B |
| UX-7.1 | UX-PROPOSAL 7 | Step 1: results and Now playing | SS-UX-RESULTS-A, SS-UX-RESULTS-B, SS-UX-UNDO-DELETE, SS-UX-RUN-INFO, SS-UX-FIRST-RUN, SS-UX-PRACTICE-A, SS-UX-PRACTICE-B, SS-UX-PRACTICE-C |
| UX-7.2 | UX-PROPOSAL 7 | Step 2: Look page and contrast re-measure | SS-UX-LOOK, SS-V2-CHECK-DISPLAY |
| UX-7.3 | UX-PROPOSAL 7 | Step 3: rail and editor with its tip | SS-ED-UI-A |
| UX-7.4 | UX-PROPOSAL 7 | Step 4: Audio area and check bar | SS-AU-UI-A, SS-AU-REVIEW-B |
| UX-7.5 | UX-PROPOSAL 7 | Step 5: Keyboard shortcuts window and shortcut hints | SS-UX-HELP-A, SS-UX-HELP-B |
| UX-7.6 | UX-PROPOSAL 7 | Step 6: check pass (SS-AUD-12 7.6 step 7) incl. the editor speed on 4 cores | SS-UX-SMALL, SS-V2-CHECK-DISPLAY, SS-V2-CHECK-ACCESS, SS-V2-CHECK-SPEED |
| UX-OA1 | UX-PROPOSAL 8 answer 1 | Rail with Start, Editor, Audio; Start keeps 3 steps | SS-ED-UI-A, SS-AU-UI-A |
| UX-OA2 | UX-PROPOSAL 8 answer 2 | No sample songs anywhere | SS-UX-FIRST-RUN |
| UX-OA3 | UX-PROPOSAL 8 answer 3 | Get started list | SS-UX-FIRST-RUN |
| UX-OA4 | UX-PROPOSAL 8 answer 4 | Loop, speed 70/85/100 %, count-in, bar and beat counter | SS-UX-PRACTICE-A, SS-UX-PRACTICE-B, SS-UX-PRACTICE-C |
| UX-OA5 | UX-PROPOSAL 8 answer 5 | ScoreShaper blue by default, Windows colour on the Look page | SS-UX-LOOK |
| UX-OA6 | UX-PROPOSAL 8 answer 6 | Songs from audio in the songs folder under 'From audio' | SS-ED-UI-B, SS-AU-SAVE, SS-AU-UI-B |
| UX-OA7 | UX-PROPOSAL 8 answer 7 | Demo editor never saves, songs from audio included; Demo audio keeps the 10-songs limit | SS-ED-SAVE-B, SS-AU-SAVE, SS-AU-REVIEW-B |
| UX-OA8 | UX-PROPOSAL 8 answer 8 | Undo after Delete results | SS-UX-UNDO-DELETE |

### 2.4 LOOK findings used by the overhaul

| Point | Source | What | Task(s) |
|---|---|---|---|
| F01 | LOOK-RESEARCH via UX-PROPOSAL 10 | Get started list | SS-UX-FIRST-RUN |
| F03 | LOOK-RESEARCH via UX-PROPOSAL 10 | Empty results area with example row | SS-UX-FIRST-RUN |
| F05 | LOOK-RESEARCH via UX-PROPOSAL 10 | Demo limit under the drop zone | SS-UX-RUN-INFO |
| F07 | LOOK-RESEARCH via UX-PROPOSAL 10 | Song N of M, time left, Demo bar | SS-UX-RUN-INFO |
| F08 | LOOK-RESEARCH via UX-PROPOSAL 10 | Large numbers for finished work | SS-AU-UI-C |
| F09 | LOOK-RESEARCH via UX-PROPOSAL 10 | Status pills | SS-V2-DESIGN-A, SS-UX-RESULTS-A |
| F10 | LOOK-RESEARCH via UX-PROPOSAL 10 | Search box and count chips | SS-UX-RESULTS-A |
| F11 | LOOK-RESEARCH via UX-PROPOSAL 10 | Toast with Undo | SS-V2-DESIGN-B, SS-UX-UNDO-DELETE |
| F12 | LOOK-RESEARCH via UX-PROPOSAL 10 | Destructive confirm names what happens | SS-ED-SAVE-B, SS-ED-FILES-UI, SS-UX-UNDO-DELETE |
| F14 | LOOK-RESEARCH via UX-PROPOSAL 10 | Shortcut next to every action | SS-V2-DESIGN-B, SS-UX-RESULTS-B, SS-UX-HELP-A, SS-UX-HELP-B |
| F15 | LOOK-RESEARCH via UX-PROPOSAL 10 | Bar and beat counter, loop | SS-UX-PRACTICE-A, SS-UX-PRACTICE-B, SS-UX-PRACTICE-C |
| F16 | LOOK-RESEARCH via UX-PROPOSAL 10 | Speed and count-in | SS-UX-PRACTICE-B, SS-UX-PRACTICE-C |
| F17 | LOOK-RESEARCH via UX-PROPOSAL 10 | Notes light up under the play line | SS-UX-PRACTICE-A |
| F18 | LOOK-RESEARCH via UX-PROPOSAL 10 | Fast keyboard entry idea, own key map | SS-ED-KEYS, SS-UX-HELP-A |
| F19 | LOOK-RESEARCH via UX-PROPOSAL 10 | Undo count only | SS-ED-UNDO, SS-ED-UI-C |
| F21 | LOOK-RESEARCH via UX-PROPOSAL 10 | Audio review (adapted into the editor) | SS-AU-REVIEW-B |
| F23 | LOOK-RESEARCH via UX-PROPOSAL 10 | Expected time before a run | SS-UX-RUN-INFO |
| F26 | LOOK-RESEARCH via UX-PROPOSAL 10 | Look page | SS-UX-LOOK |
| F27 | LOOK-RESEARCH via UX-PROPOSAL 10 | Type rules: 12 px minimum, 65-character lines | SS-V2-DESIGN-B, SS-ED-VIEW-B, SS-V2-CHECK-DISPLAY |
| F28 | LOOK-RESEARCH via UX-PROPOSAL 10 | Corners and spacing | SS-V2-DESIGN-A |
| F29 | LOOK-RESEARCH via UX-PROPOSAL 10 | Windows motion | SS-V2-DESIGN-B, SS-UX-LOOK |
| F31 | LOOK-RESEARCH via UX-PROPOSAL 10 | Contrast targets | SS-V2-CHECK-DISPLAY |
| F32 | LOOK-RESEARCH via UX-PROPOSAL 10 | Accent colour choice | SS-UX-LOOK |
| F37 | LOOK-RESEARCH via UX-PROPOSAL 10 | First-run success notice | SS-UX-FIRST-RUN |
| F39 | LOOK-RESEARCH via UX-PROPOSAL 10 | Drag handle and hint | SS-UX-RESULTS-B |
| F40 | LOOK-RESEARCH via UX-PROPOSAL 10 | Teaching tips once | SS-V2-DESIGN-B, SS-ED-UI-A, SS-AU-UI-A, SS-UX-RESULTS-B |
| F41 | LOOK-RESEARCH via UX-PROPOSAL 10 | Row context menu | SS-V2-DESIGN-B, SS-UX-RESULTS-B |
| F46 | LOOK-RESEARCH via UX-PROPOSAL 10 | Stage list | SS-V2-DESIGN-B, SS-AU-UI-A |
| F47 | LOOK-RESEARCH via UX-PROPOSAL 10 | Left rail | SS-V2-DESIGN-A, SS-ED-UI-A |

### 2.5 Other owner decisions

| Point | Source | What | Task(s) |
|---|---|---|---|
| OWN-REL | SS-V2-PLAN brief | One release task: version number and price asked from the owner; push with butler | SS-V2-REL |

### 2.6 Editor stage 1 features (EDITOR-FEATURES.md, 106)

TRK-010 is met by its 'keep staff and tab linked' half: alphaTab draws both staves from the same notes, so unlinking is not offered in stage 1. LAY-065 and the 'hide empty bars' half of TRK-015 depend on alphaTab settings that the task checks first; if alphaTab has none, that feature is reported to the owner.

| Point | Source | What | Task(s) |
|---|---|---|---|
| FIL-001 | EDITOR-FEATURES stage 1 | Open a song from disk by file dialog, double-click or drag into the window, or pick it from the recent list. | SS-ED-NEW, SS-ED-UI-B |
| FIL-002 | EDITOR-FEATURES stage 1 | Show recently opened songs, pin favourites at the top and clear the list. | SS-ED-UI-B |
| FIL-003 | EDITOR-FEATURES stage 1 | List the songs of a chosen folder and search them by part of the file name. | SS-ED-UI-B |
| FIL-007 | EDITOR-FEATURES stage 1 | Reveal the open song's file in the system file explorer. | SS-ED-FILES, SS-ED-FILES-UI |
| FIL-008 | EDITOR-FEATURES stage 1 | Mark open songs that have unsaved changes. | SS-ED-UI-C, SS-ED-SAVE-B |
| FIL-009 | EDITOR-FEATURES stage 1 | Save a song, save it under a new name or place, or save a copy and keep working on the original. | SS-ED-SAVE-A, SS-ED-SAVE-B |
| FIL-015 | EDITOR-FEATURES stage 1 | Open songs from other programs' formats: MusicXML (plain or compressed), MIDI and Guitar Pro files. | SS-ED-NEW |
| FIL-018 | EDITOR-FEATURES stage 1 | Import a standard MIDI file as a new song or add it to the song that is open. | SS-ED-NEW |
| SET-002 | EDITOR-FEATURES stage 1 | Start a blank song with no tracks and be asked to add the first one, also from a tab for a quick extra song. | SS-ED-NEW, SS-ED-UI-B |
| SET-003 | EDITOR-FEATURES stage 1 | Create a guitar track that shows a standard staff and a tab staff together. | SS-ED-TRACKS-A |
| SET-004 | EDITOR-FEATURES stage 1 | Choose the starting key, time signature and tempo when creating a song. | SS-ED-NEW, SS-ED-UI-B |
| SET-011 | EDITOR-FEATURES stage 1 | Edit the long and short instrument names of a track, or show automatic names. | SS-ED-TRACKS-A |
| TRK-001 | EDITOR-FEATURES stage 1 | Add a track by picking an instrument family and a specific instrument, from a list or a creation wizard, mixin | SS-ED-TRACKS-A |
| TRK-002 | EDITOR-FEATURES stage 1 | Delete a track together with its music. | SS-ED-TRACKS-A |
| TRK-003 | EDITOR-FEATURES stage 1 | Reorder tracks by moving them up or down or by dragging. | SS-ED-TRACKS-A |
| TRK-004 | EDITOR-FEATURES stage 1 | Swap a track's instrument for another one and see its names. | SS-ED-TRACKS-A |
| TRK-005 | EDITOR-FEATURES stage 1 | Give a track a full name and a short name shown at the start of its staff. | SS-ED-TRACKS-A, SS-ED-UI-D1 |
| TRK-007 | EDITOR-FEATURES stage 1 | Open one settings panel per track with its information, notation, sound and interpretation, and move between t | SS-ED-UI-D1 |
| TRK-008 | EDITOR-FEATURES stage 1 | Show a track as standard staff, tab or both together, pick one staff for it, and add the missing one to an exi | SS-ED-TRACKS-A |
| TRK-010 | EDITOR-FEATURES stage 1 | Keep staff and tab of a track linked so edits show in both, or unlink them and bring them back in line. | SS-ED-TRACKS-A |
| TRK-015 | EDITOR-FEATURES stage 1 | Hide a track or single staves, and hide empty bars so only played bars show. | SS-ED-VIEW-A, SS-ED-VIEW-B |
| TRK-019 | EDITOR-FEATURES stage 1 | Set a track's number of strings from 3 to 10 and see or edit its tuning. | SS-ED-TRACKS-B |
| TRK-020 | EDITOR-FEATURES stage 1 | Choose a named tuning from a library for guitar, bass, banjo, ukulele and other instruments, including at trac | SS-ED-TRACKS-B |
| TRK-021 | EDITOR-FEATURES stage 1 | Build a custom tuning by raising or lowering each string, in a tuning dialog opened from the score. | SS-ED-TRACKS-B |
| TRK-026 | EDITOR-FEATURES stage 1 | Keep the written fret positions or keep the sounding pitches when tuning or capo changes. | SS-ED-TRACKS-B |
| TRK-027 | EDITOR-FEATURES stage 1 | Set a capo on a chosen fret for a track and switch it on or off. | SS-ED-TRACKS-B |
| NOT-001 | EDITOR-FEATURES stage 1 | Start note entry at a spot chosen by click or keyboard and keep the chosen input method until changed. | SS-ED-CURSOR, SS-ED-ENTRY-A |
| NOT-002 | EDITOR-FEATURES stage 1 | Enter tab notes by typing fret numbers on the active string, including two-digit frets. | SS-ED-ENTRY-A |
| NOT-003 | EDITOR-FEATURES stage 1 | Move the entry cursor between strings and along the song from the keyboard, set length and insert rests. | SS-ED-CURSOR, SS-ED-ENTRY-A |
| NOT-004 | EDITOR-FEATURES stage 1 | Click a string with the mouse to place an open-string note, then type a number to replace it. | SS-ED-MODEL-A, SS-ED-CLICK, SS-ED-OVERLAY |
| NOT-005 | EDITOR-FEATURES stage 1 | Enter notes on the staff by typing a string number, or zero to let the program choose the string. | SS-ED-MODEL-B, SS-ED-ENTRY-A |
| NOT-006 | EDITOR-FEATURES stage 1 | Enter pitches by clicking on the staff, with a preview of the next note. | SS-ED-MODEL-B, SS-ED-CLICK, SS-ED-OVERLAY |
| NOT-007 | EDITOR-FEATURES stage 1 | Enter pitches by typing note letters. | SS-ED-MODEL-B, SS-ED-ENTRY-A |
| NOT-008 | EDITOR-FEATURES stage 1 | Choose the length first and then the pitch, or the pitch first and then the length. | SS-ED-ENTRY-A |
| NOT-009 | EDITOR-FEATURES stage 1 | Move the pitch cursor up or down by step or octave. | SS-ED-MODEL-B, SS-ED-CURSOR |
| NOT-014 | EDITOR-FEATURES stage 1 | Build chords by adding notes to the current one, with a modifier or by interval. | SS-ED-MODEL-A |
| NOT-015 | EDITOR-FEATURES stage 1 | Set sharps, flats, naturals and double accidentals on notes, before entering or on existing notes. | SS-ED-MODEL-B |
| NOT-016 | EDITOR-FEATURES stage 1 | Move to the next bar automatically when a bar is full and fill incomplete bars with the previous length. | SS-ED-ENTRY-A, SS-ED-ENTRY-B |
| NOT-017 | EDITOR-FEATURES stage 1 | Insert notes, rests or whole beats that push the following music later. | SS-ED-ENTRY-B |
| NOT-018 | EDITOR-FEATURES stage 1 | Enter the rhythm first with duration keys, then give the notes their pitches. | SS-ED-ENTRY-B |
| NOT-019 | EDITOR-FEATURES stage 1 | Replace notes by entering new ones over them and change length or pitch during entry. | SS-ED-ENTRY-A |
| NOT-020 | EDITOR-FEATURES stage 1 | Hear notes while entering or editing, and step through entered notes one at a time. | SS-ED-PLAY, SS-ED-PLAY-UI |
| NOT-021 | EDITOR-FEATURES stage 1 | Enter and see notes in standard notation and tab at once, switch between the staves and see the matching note  | SS-ED-CURSOR, SS-ED-OVERLAY |
| NOT-022 | EDITOR-FEATURES stage 1 | Use a toolbar or side palette during entry for length, accidentals, tuplets and voices. | SS-ED-UI-C |
| NOT-023 | EDITOR-FEATURES stage 1 | Add items from an add menu or palette groups for bar, note, effect, annotation and automation symbols. | SS-ED-UI-D2 |
| EDT-001 | EDITOR-FEATURES stage 1 | Select one element by click or keyboard, a whole chord, or cycle through overlapping elements. | SS-ED-SELECT, SS-ED-OVERLAY |
| EDT-002 | EDITOR-FEATURES stage 1 | Pick several separate elements with a modifier or draw a selection box. | SS-ED-SELECT, SS-ED-OVERLAY |
| EDT-004 | EDITOR-FEATURES stage 1 | Select a range of beats or bars by dragging or keyboard, in the score or in an overview, and resize it. | SS-ED-SELECT, SS-ED-OVERLAY |
| EDT-005 | EDITOR-FEATURES stage 1 | Select the whole song, the current section or a whole track. | SS-ED-SELECT |
| EDT-006 | EDITOR-FEATURES stage 1 | Select bars or key, tempo and marker entries from an overview strip. | SS-ED-OVERVIEW |
| EDT-008 | EDITOR-FEATURES stage 1 | Click highlighted items in the score to edit them, such as song info, tempo, tuning, capo, sections, signature | SS-ED-UI-D1 |
| EDT-010 | EDITOR-FEATURES stage 1 | Raise or lower selected notes by a semitone or an octave, up to a whole track. | SS-ED-MODEL-B |
| EDT-011 | EDITOR-FEATURES stage 1 | Undo entry and edit mistakes through an undo history. | SS-ED-UNDO |
| EDT-012 | EDITOR-FEATURES stage 1 | Delete notes and rests, either leaving rests in the gap or shortening the bar. | SS-ED-RHYTHM-B, SS-ED-CLIP |
| EDT-014 | EDITOR-FEATURES stage 1 | Cut, copy and paste notes or bars, within a track or across tracks, adding bars when needed. | SS-ED-CLIP |
| EDT-034 | EDITOR-FEATURES stage 1 | Change a placed note's fret, staying on the string or switching, and raise or lower it with the keyboard. | SS-ED-MODEL-A |
| EDT-035 | EDITOR-FEATURES stage 1 | Move a fret mark to the neighbouring string keeping its pitch, by keys or dragging. | SS-ED-MODEL-B |
| RHY-001 | EDITOR-FEATURES stage 1 | Choose note and rest lengths from whole to 64th by shortcut, toolbar or stepping shorter and longer. | SS-ED-RHYTHM-A |
| RHY-002 | EDITOR-FEATURES stage 1 | Add single or double dots to lengthen notes. | SS-ED-RHYTHM-A |
| RHY-003 | EDITOR-FEATURES stage 1 | Set selected notes to a chosen length, lengthen or shorten a note, or double or halve a range. | SS-ED-RHYTHM-A |
| RHY-004 | EDITOR-FEATURES stage 1 | Enter rests at the selected length, from keyboard, toolbar or right-click. | SS-ED-RHYTHM-A |
| RHY-005 | EDITOR-FEATURES stage 1 | Tie notes, including chords, voices and staves, or tie a whole beat to the previous beat. | SS-ED-RHYTHM-B |
| RHY-006 | EDITOR-FEATURES stage 1 | Make triplets and tuplets with a simple count, for selected notes or before entering. | SS-ED-RHYTHM-B |
| RHY-019 | EDITOR-FEATURES stage 1 | Turn selected bars into whole-bar rests by clearing their content. | SS-ED-RHYTHM-B |
| BAR-001 | EDITOR-FEATURES stage 1 | Insert bars before the selection or add them at the end of the song. | SS-ED-BARS-A |
| BAR-002 | EDITOR-FEATURES stage 1 | Delete selected bars or remove empty bars at the end in one step. | SS-ED-BARS-A |
| BAR-003 | EDITOR-FEATURES stage 1 | Insert or delete bars in all tracks at once and share time signature, key and repeats across tracks. | SS-ED-BARS-A |
| BAR-004 | EDITOR-FEATURES stage 1 | Set the tempo in beats per minute, including decimals and very slow values. | SS-ED-BARS-B |
| BAR-009 | EDITOR-FEATURES stage 1 | Add, replace or delete a time signature at any bar, from presets or custom with beat unit and beat count. | SS-ED-BARS-A |
| BAR-015 | EDITOR-FEATURES stage 1 | Add, replace or delete a key signature at any bar, major or minor, shared by all tracks. | SS-ED-BARS-B |
| BAR-027 | EDITOR-FEATURES stage 1 | Open a bar properties panel and step through bars. | SS-ED-UI-D1 |
| REP-001 | EDITOR-FEATURES stage 1 | Add repeat start and end signs and set how many times the section plays. | SS-ED-BARS-B |
| REP-005 | EDITOR-FEATURES stage 1 | Add alternate endings over bars, set their span and which passes play them. | SS-ED-BARS-B |
| LAY-046 | EDITOR-FEATURES stage 1 | Hide or show instruments, tracks and single staves in the score, with an option to mute them as well | SS-ED-VIEW-B, SS-ED-PLAY-UI |
| LAY-065 | EDITOR-FEATURES stage 1 | Choose whether capo and altered tunings change the staff notation, with one key for all tracks or a track-frie | SS-ED-TRACKS-B |
| PLY-001 | EDITOR-FEATURES stage 1 | Start, pause and stop playback from the toolbar, menu or a chosen note, always from the cursor | SS-ED-PLAY, SS-ED-PLAY-UI |
| PLY-002 | EDITOR-FEATURES stage 1 | Jump to the first, previous, next or last bar, rewind, fast forward and step one beat at a time | SS-ED-PLAY-UI |
| MID-020 | EDITOR-FEATURES stage 1 | Save the song as a multi-track MIDI file, optionally with repeats written out, leaving muted tracks out or usi | SS-ED-SAVE-A |
| TOL-001 | EDITOR-FEATURES stage 1 | Mark bars that are too short or too long in red, and show actual against expected length with the voice named | SS-V2-EDIT-BASE, SS-ED-OVERLAY |
| TOL-005 | EDITOR-FEATURES stage 1 | Keep barlines synchronised and tracks aligned automatically, with bar errors highlighted | SS-ED-BARS-A |
| TOL-017 | EDITOR-FEATURES stage 1 | Open a tuning window to set, edit and hear instrument tunings | SS-ED-TRACKS-B, SS-ED-UI-D2 |
| VIE-001 | EDITOR-FEATURES stage 1 | Switch between a printed-page view and continuous views, vertical or horizontal, including grid and side-by-si | SS-ED-VIEW-A, SS-ED-VIEW-B |
| VIE-002 | EDITOR-FEATURES stage 1 | Zoom the score with presets, a custom level, wheel, trackpad or menu steps | SS-ED-VIEW-B |
| VIE-004 | EDITOR-FEATURES stage 1 | Scroll the score and overview with wheel, trackpad, scrollbars or page keys without moving the cursor | SS-ED-VIEW-B |
| VIE-005 | EDITOR-FEATURES stage 1 | Move the cursor by note, rest, bar, line, voice or staff from the keyboard, and jump to the first or last item | SS-ED-CURSOR, SS-ED-KEYS |
| VIE-006 | EDITOR-FEATURES stage 1 | Click in the score to place the cursor, also during playback to restart from that spot | SS-ED-CLICK, SS-ED-OVERLAY, SS-ED-PLAY-UI |
| VIE-007 | EDITOR-FEATURES stage 1 | Jump to a chosen bar, page or rehearsal mark from a find box | SS-ED-OVERVIEW |
| VIE-008 | EDITOR-FEATURES stage 1 | Show a whole-song overview of all tracks bar by bar, click a bar or section to jump, and select bars across tr | SS-ED-OVERVIEW |
| VIE-010 | EDITOR-FEATURES stage 1 | Switch the active track from a drop-down or by clicking its row | SS-ED-VIEW-B |
| VIE-011 | EDITOR-FEATURES stage 1 | Show or hide side panels such as palette, inspector, overview, mixer and instrument views to give the score mo | SS-ED-UI-D1 |
| VIE-012 | EDITOR-FEATURES stage 1 | Use a side palette of symbols and playing effects: expand, collapse, search, reveal hidden items, choose openi | SS-ED-UI-C, SS-ED-UI-D2 |
| VIE-013 | EDITOR-FEATURES stage 1 | Use a main toolbar with undo, redo, print, zoom, view mode, playback and speed controls, and show or hide bars | SS-ED-UI-C |
| VIE-014 | EDITOR-FEATURES stage 1 | Use a side inspector showing settings of the current selection, song properties and the track's tuning, notati | SS-ED-UI-D1 |
| VIE-016 | EDITOR-FEATURES stage 1 | Show a status bar with selection info, view mode, zoom and pitch display | SS-ED-UI-C |
| VIE-017 | EDITOR-FEATURES stage 1 | Use a start screen to create or open songs and a separate writing screen, with a way back to the start screen | SS-ED-UI-A |
| VIE-018 | EDITOR-FEATURES stage 1 | Open options of an item through right-click menus | SS-ED-UI-D2 |
| VIE-020 | EDITOR-FEATURES stage 1 | Follow playback automatically, pause following by scrolling and resume with a button | SS-ED-PLAY-UI |
| VIE-022 | EDITOR-FEATURES stage 1 | Pick the playback cursor style and highlight the bar being played | SS-ED-PLAY-UI |
| CUS-005 | EDITOR-FEATURES stage 1 | Use a built-in set of keyboard commands, shown next to menu items and tooltips and in a reference list | SS-ED-KEYS, SS-UX-HELP-A, SS-UX-HELP-B |
| CUS-021 | EDITOR-FEATURES stage 1 | Apply or discard changes in the settings window, or reset every setting to its default | SS-ED-RECOVER, SS-UX-LOOK |
| ACC-001 | EDITOR-FEATURES stage 1 | Operate every panel, control and symbol list using the keyboard alone | SS-ED-KEYS, SS-V2-CHECK-ACCESS |
| ACC-002 | EDITOR-FEATURES stage 1 | Edit the selected item and open its context menu using only the keyboard | SS-ED-UI-D2 |
| INS-001 | EDITOR-FEATURES stage 1 | Open the built-in help and user guide from the Help menu | SS-ED-DOCS |
| INS-002 | EDITOR-FEATURES stage 1 | Show an about window with version, build, licences and credits | SS-ED-DOCS |
| INS-003 | EDITOR-FEATURES stage 1 | Reach support, bug reporting, the user guide and community links from the start screen and Help menu | SS-ED-DOCS |
| INS-006 | EDITOR-FEATURES stage 1 | Recover work from automatic backup copies after a crash or damaged file, with a chosen save interval | SS-ED-RECOVER |

## 3. Not built (not approved points)

| Point | Why |
|---|---|
| F02 | Demo songs on first start: owner kept 'no sample songs anywhere' (SS-UX-OK 2) |
| F04, F06, F13, F20, F22, F24, F30, F36, F38, F42, F43 | UX-PROPOSAL 10 'Not used now' (F30 Mica and Smoke wait for a WPF check) |
| F33-F35 | Only how the proposal was shown (pictures in light and dark), nothing to build |
| EDITOR-FEATURES 'not planned' (47) | Online accounts, plugins, video, braille, early music and the rest of the not-planned list |
| Full band mixes, chords from audio | Not in audio stage 1 (SS-AUDIO-OK 3); waiting task SS-AU-STAGE2 or a sellable stem splitter |

## 4. Decisions made in the cut

Small, reversible choices the proposals left open; each is written into its task so no builder has to guess.

- Unsure marks of a song made from audio live inside its .gp file as an extra zip entry `ScoreShaper/audio-check.json` (SS-AU-RUNRULE): the file name stays clean, the marks travel with the file, alphaTab ignores the entry. Not checked in Guitar Pro 8 (not on this PC).
- The audio key suggestion uses the app's own KeyFinder on the imported song (same key rule as every song) instead of a second key method; it is never written without the user's confirmation.
- Stage 1 audio writes 4/4 (finding the first beat of each bar is stage 2).
- Toast with Undo stays until closed or replaced (no time-out), so keyboard and screen-reader users can reach Undo.
- Editor: a new song has one empty bar; two-digit frets within 1 second; tempo 10-400 bpm with two decimals; capo frets 1-12; tuplets 3:2, 2:3, 5, 6 or 7 in 4, 9 in 8; inside the music Tab switches tab or staff and F6 moves between panes (keyboard-only use); backups every 5 minutes (1-30), last 3 per song, none in the Demo.
- Named tunings gain 4-string ukulele and 5-string banjo open G (TRK-020); drum tracks of opened songs are shown and kept but not edited (drums are stage 2).
- The Look page switches theme by swapping the Fluent resource dictionaries (no experimental API, no suppressed diagnostic).

## 5. Owner answers to the questions this plan raised (2026-12-06)

- **Demo editor: rename and delete?** No: the Demo editor changes no files at all (open, edit and play only); SS-ED-FILES-UI keeps Rename and Delete off in the Demo.
- **Downloads for the generated test audio (SS-AU-TESTSET):** yes, FluidSynth and the GeneralUser GS sound bank may be downloaded into the temp folder when that task runs; they are not shipped and are deleted after the test audio is made.

## 6. How this file and the tasks were made

`gen.mjs` with `points.mjs` and the three task-spec files (kept in the temp folder of the session) check every dependency, file path, size and point, then write the import rows and this file; `node tools/tasks.mjs import ScoreShaper rows.json`, `build` and `check` follow.

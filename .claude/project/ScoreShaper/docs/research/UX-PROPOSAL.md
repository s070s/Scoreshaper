# ScoreShaper overhaul: one window for batch work, the editor and audio input (SS-UX-PROPOSAL)

Done 2026-12-06. A proposal with pictures; nothing is built before the owner's yes (BR-001, owner rule 2026-11-16).
Inputs: `LOOK-RESEARCH.md` (findings F01-F47, top 15), `AUDIO-RESEARCH.md` and `EDITOR-PROPOSAL.md` with the owner's
answers of 2026-12-06, the 1.2.2 design system (`docs/audits/SS-AUD-12.md` section 7.2, built in the app's
`App.xaml`), and the window as it is today (1.2.4 plus drag as MIDI). The app repo is unchanged.

## 1. Short version

- **One window, three areas.** A narrow rail on the left holds **Start** (today's window: the 3 steps and the
  results), **Editor** and **Audio**. Help and All settings stay where they are (the "?" and gear buttons). The
  Start page keeps its 3 steps exactly; Editor and Audio are areas of their own, not steps.
- **Start gets the finds that sell**: a Get started list in the empty results area, a search box above the results,
  status pills, a right-click menu (Play, Open in the editor, Copy as MIDI, Show in folder), a drag hint, time left
  and the Demo count during a run, a short "your first parts are ready" notice, Undo after Delete results, and practice
  tools in the Now playing bar (loop the marked bars, 70 / 85 / 100 % speed, count-in, bar and beat counter).
- **Editor** (stage 1): files on the left (your songs, songs from audio, ScoreShaper's results), the music in the
  middle with staff and tab for all or chosen tracks, a small panel on the right for the selected note, track and
  bar. Tab and staff entry are equals; every save-over, rename and delete asks first.
- **Audio**: four numbered stages (sound file, what is in it, find the notes, check the notes); without the free
  add-on the page says how to get it. Checking happens in the editor with a bar on top: "12 notes to check",
  Next to check (F8), Keep, Delete, Accept all unsure notes.
- **Design system**: kept (Segoe UI, 12/14/20 type, 4-px grid, Fluent icons, one blue main button, InfoBar). It
  grows by a rail, toolbar toggle buttons, a segmented control, status pills, a teaching tip, a toast with Undo, a
  right-click menu, a file tree, the score colours and key caps (section 5).
- **Pictures**: 15 screens, each in light and dark at 1366x768 and 1920x1080: 60 pictures in
  `docs/research/UX-PROPOSAL/` (section 9). They are own drawings in HTML, not screenshots of any program.
- **Owner questions**: 8 yes-or-no questions in section 8. The "Start tab stays at 3 steps" rule is kept.

## 2. The window

| Part | Today (1.2.4) | Proposed |
|---|---|---|
| Header | Tile, name, tagline, Buy (Demo), "?", gear | Same; tagline "Cut, transpose, convert and edit Guitar Pro and MIDI songs" |
| Left edge | Nothing | Rail, 76 px: Start, Editor, Audio (icon above a 12-px word; the active one has a blue bar, F47) |
| Start | 3 step cards, action bar, results card, Now playing | Same layout; additions in section 3.1 |
| Editor | None | Files panel, music, side panel (section 3.2) |
| Audio | None | Stage list and one panel per stage (section 3.3) |
| All settings | Gear opens a page with a nav list and cards | Same; one new page "Look" (section 3.4) |

At 1366 wide the Start column narrows from 440 to 400 px, the editor hides its files panel behind a folder button
in its toolbar, and the side panels narrow; below 800 px high the step cards drop their one-line descriptions. The
1366x768 pictures show this. The 900x600 minimum window of 1.2.2 stays; the editor then shows the music only, with
the side panel behind a button (built and checked in the check pass, step 6 of section 7).

## 3. Screen by screen

Each idea names the finding it came from (LOOK-RESEARCH section 3). "Kept" means as built in 1.2.2.

### 3.1 Start

**01 First start** (`01-first-start-*`)
- 3 step cards kept; step 1's line changes from "They are only read, never changed" to "Runs only read them. The
  editor changes a song only when you save it." (follows SS-EDITOR-OK). The Demo limit is stated under the drop zone
  before any run (F05).
- The empty results area shows one faint example row, so the user sees what a result looks like (F03), and
  "Each row is one part you can play, drag into your music program or open in the editor."
- **Get started** list (F01) inside the empty area: choose your songs folder, Preview, Process, play a part, drag a
  part into your music program, open a part in the editor. Items tick themselves; the list can be closed with its
  cross and comes back from Help. It adds no step: the 3 steps stay as they are.
- No sample songs (owner rule 2026-11-20), so F02 is not drawn (question 2).

**02 Results with drag, search and practice tools** (`02-results-drag-*`)
- Demo notice kept (InfoBar, Buy button; the link goes to itch.io only since Gumroad was dropped).
- Search box "Find a song or part" and count chips All / Failed / Skipped above the table (F10), replacing the two
  "Hide skipped" and "Show only failed" check boxes.
- Status as pills with a coloured dot and a word (F09).
- A drag handle shows on the hovered and the selected rows; the line "Drag parts into your music program" stays above
  the table until the user has dragged once (F39).
- Right-click menu on a row (F41): Play (Space), Open in the editor (Enter), Copy as MIDI (Ctrl+C), Show in folder,
  Open with your default program.
- **Now playing** bar (kept) gains a "Bar 12, beat 3" counter over the time (F15), a loop button that repeats the
  marked bars (drag across the strip to mark them, F15), speed 70 / 85 / 100 % and a one-bar count-in (F16), and
  the notes under the play line light up (F17).

**03 While running** (`03-running-*`)
- "Making files: song 7 of 10" with "About 40 seconds left" from the measured speed of this run (F07) and, in the
  Demo, "Demo: 6 of 10 songs saved" with its own small bar (F07).
- Before a run the action bar says the expected time, "About 2 minutes for 40 songs on this PC" (F23).
- Finished songs appear at once and can be played (kept from 1.2.2); "Stop after this song" kept.

**04 First run finished** (`04-first-run-done-*`)
- A green notice, shown once: "Your first practice parts are ready." with Open folder (F37).
- A teaching tip points at the drag handle of the first row, once: "New: drag parts out" with Got it (F40). The same
  kind of tip is used once for the Editor and once for Audio when they arrive.

**13 After Delete results** (`13-delete-undo-*`)
- The question "Move 96 files to the Recycle Bin?" is kept as built (F12). After it, a toast at the bottom:
  "96 files moved to the Recycle Bin." with **Undo**, which puts them back (F11); the Recycle Bin rule stays. On a
  drive without a Recycle Bin (network drive, USB stick) the app already asks "Delete ... for good?"; there is no
  Undo and the toast says so.

### 3.2 Editor (stage 1 as the owner answered on 2026-12-06)

**05 Editor** (`05-editor-*`)
- **Files panel** (left): search, a New song button, two groups: Your songs (the songs folder, with a "From audio"
  subfolder), Made by ScoreShaper (the save folder). Rename and Delete icons show on the hovered file; both ask
  first (owner answer 3). A song with unchecked audio notes shows "12 to check".
- **Toolbar**, first row: file name with a blue dot while not saved, where it lives ("Your songs"), Undo, Redo,
  Play from here, Save (the one blue button of the page), "..." (Save as, Rename, Delete, Close).
- **Toolbar**, second row: note lengths (whole to 32nd), dot, triplet, tie, rest as toggle buttons; a Tab / Staff
  switch that shows where typing goes (both are equals, as in Guitar Pro; clicking a note on the staff switches to
  Staff); "Tracks: all 3" to show all or chosen tracks; Page view or one long line; zoom.
- **Music**: staff and tab for every shown track, names at the left, the cursor as a light blue column with the
  selected fret boxed in blue. Fret numbers are 12 px at 100 % zoom (Windows' minimum for text, F27).
- On a drive without a Recycle Bin, the save-over, rename and delete questions say "for good", as Delete results does.
- **Side panel** (right): This note (string, fret, length), Track (name, instrument, tuning, capo), Bar (time, key
  shown as "G/Em" by the key rule, tempo). Labels are 1 to 3 words.
- **Status line**: bar and beat, track, string and fret, where typing goes, how many undo steps exist (F19 in its
  smallest form; a full undo list is later).
- Keys follow F18's idea in ScoreShaper's own map (section 3.5); MuseScore's and Guitar Pro's maps are not copied.

**06 Checking a song made from audio** (`06-editor-audio-check-*`, F21 adapted)
- The same editor with a bar above the music: "12 notes to check. Made from audio: strings, frets and playing marks
  are ScoreShaper's choice. Until all are checked the song stays out of runs." with Previous, **Next to check (F8)**
  and **Accept all unsure notes** (always shown, owner answer 2 of SS-AUDIO-OK).
- Unsure notes are amber with a dotted ring on the staff and a dotted box in the tab. The side panel says what the
  two checks heard ("Heard as D, but the second check heard E") with Keep and Delete; changing the fret also makes
  the note sure.
- F21 suggested Melodyne's pitch grid; ScoreShaper shows the notes in its own score instead, because the owner put
  the review into the editor (AUDIO-RESEARCH section 9) and a second note view would double the work.

**12 Save over a song** (`12-save-over-dialog-*`)
- "Save over Test Track 03.gp?" "This song is in your songs folder. The old version goes to the Recycle Bin, so you
  can get it back from there." Buttons: **Save over it**, Save as a new song, Cancel (F12). The same dialog style
  asks before Rename ("Rename Test Track 04.gp?" with the new name field) and Delete ("Move Test Track 04.gp to the
  Recycle Bin?"), and when leaving an unsaved song ("Save changes to Test Track 03.gp?": Save, Don't save, Cancel).

### 3.3 Audio (stage 1 as the owner answered on 2026-12-06)

The page has the stage list on the left (F46): 1 Sound file, 2 What is in it, 3 Find the notes, 4 Check the notes;
done stages turn green, the current one is highlighted. Under it: "Works offline and sends nothing anywhere. Full
band recordings are not supported yet."

- **07 Add-on missing** (`07-audio-addon-*`): "Audio input needs the free Audio Add-on", what it is (under 10 MB,
  itch.io, free for full and Demo), Open the download page, **Check again**, and the Windows warning line from
  AUDIO-RESEARCH section 10. No dead end: Check again finds the unzipped add-on without a restart.
- **08 Choose** (`08-audio-choose-*`): the sound file (drop or Choose; WAV, MP3, FLAC, M4A) with its length, two
  choice cards "One instrument" (guitar, bass or voice, single notes) and "Drums" (kick, snare, hi-hat), the
  instrument, where the song is saved (Your songs \ From audio, question 6), a note that checking comes before any
  run and that the Demo limit applies. **Find the notes** is the blue button.
- **09 Working** (`09-audio-progress-*`): the steps of the job with a tick, a time and a result each (read the file,
  beat and bars "96 bpm, 4/4", find the notes "142 so far", cross-check, strings and frets), one progress bar with
  time left, Stop.
- **10 Ready** (`10-audio-result-*`): three large numbers (F08): 142 notes found, 130 sure, 12 to check; the tempo
  with Half / Double (the common beat-tracker mistake), the suggested key; where it was saved; **Check the notes**
  opens screen 06; Later leaves it in the songs folder, out of runs, marked "12 to check" in the files panel and in
  Preview.

### 3.4 All settings

**11 Look** (`11-settings-look-*`): the All settings page is kept as built; one new page at the end of its list,
**Look** (F26): Theme (Windows / Light / Dark), Main colour (ScoreShaper blue / Windows colour, F32, question 5),
Motion (follows Windows' animation setting, F29). Like every settings page it starts with a live "Result:"
sentence. F26 suggested a choice apart from All settings; it is put inside because 1.2.2 keeps each setting in one
place, and a change shows at once.

### 3.5 Help

- **14 Help menu** (`14-help-menu-*`): User guide (F1), Quick start, **Keyboard shortcuts (Ctrl+/)**, What's new,
  Support, About. Every menu item and tooltip shows its shortcut (F14).
- **15 Keyboard shortcuts** (`15-keyboard-shortcuts-*`): a text window in the 1.2.2 style with a search box and key
  caps, in three groups: Everywhere (F1, Ctrl+, for settings, Ctrl+1/2/3 for the areas), Start and results (F5,
  Ctrl+Enter, Space, Enter to open in the editor, Ctrl+C, Ctrl+F), Editor (0-9 fret on the string, arrows for beat
  and string, - and + for length, R rest, . dot, T triplet, L tie, Tab for tab or staff, F8 next note to check,
  Ctrl+Z, Ctrl+S). The final key list is set in task ED-KEYS.

## 4. Walks with click counts (FR-002)

Counting: a click, a shortcut key or a drag is 1; a Windows folder or file dialog is 2 (pick, then Select or Save);
typing a name or fret numbers is not counted. Every area is always one click away in the rail, so no screen is a
dead end; leaving the editor with unsaved changes asks first.

| # | Walk | Steps | Clicks |
|---|---|---|---|
| W1 | First start to the first sound | 1 Choose a folder (1) 2 folder dialog (2) 3 Process (1; save folder and job are filled in) 4 play icon on a row (1) | 5 |
| W2 | Drag parts into a music program | 1 select a row, Ctrl+click more (1 each) 2 drag them into the program (1) | 2 for one part |
| W3 | Fix a note in a made part, keep the old file | 1 right-click the row (1) 2 Open in the editor (1) 3 click the note (1) 4 type the fret 5 Save (1) 6 Save as a new song (1) 7 file dialog (2) 8 Start in the rail (1) | 8 |
| W4 | Edit one of your songs and run it again | 1 Editor (1) 2 double-click the song (1) 3 click the note (1) 4 type 5 Save (1) 6 Save over it (1) 7 Start (1) 8 Process (1) | 7 |
| W5 | New song from nothing | 1 Editor (1) 2 New song (1) 3 type notes 4 Save (1) 5 file dialog (2) | 5 |
| W6 | Audio to a checked song in a run | 1 Audio (1) 2 Choose a sound file (1) + dialog (2) 3 Find the notes (1) 4 Check the notes (1) 5 per unsure note: Next to check and Keep (2), or Accept all unsure notes once (1) 6 Save (1) 7 Start (1) 8 Process (1) | 10 with Accept all; 9 + 2 per note |
| W7 | Audio for the first time, add-on missing | 1 Audio (1) 2 Open the download page (1) 3 download and unzip outside the app 4 Check again (1) | 3 in the app |
| W8 | Practise a hard passage slower | 1 play icon (1) 2 drag across the strip to mark bars (1) 3 loop (1) 4 70 % (1) | 4 |
| W9 | Switch to dark | 1 gear (1) 2 Look (1) 3 Dark (1) 4 Done (1) | 4 |

Today W1 is also 5 clicks (1.2.2); W2 is 2 (SS-DND). W3 to W6 do not exist today.

## 5. Design system: kept and where it grows (FR-003)

Kept from 1.2.2 (`App.xaml`): Segoe UI Variable, type ramp 12 / 14 / 14 semibold / 20, 4-px grid (4, 8, 12, 16,
24), corners 8 px for cards and dialogs and 4 px for controls (F28), controls 32 px, main field 36 px, rows 28-30 px,
Segoe Fluent Icons, one accent colour for the one main action per screen, InfoBar in four colours, one dialog style,
Fluent light and dark following Windows.

New parts (each built once in `App.xaml` and reused):

| Part | Where | Rule |
|---|---|---|
| Rail | Window | 76 px, item 64x56, icon 18 px over a 12-px word, active item with a 3-px accent bar |
| Toggle button | Editor toolbar | 32x32, on = accent tint with a 1-px accent outline; tooltip with the shortcut |
| Segmented control | Tab / Staff, speed, Look | 28 px high, one choice on |
| Status pill | Results, side panel | 22 px, dot and word; green Done, red Failed, amber Check, grey Working or Skipped (F09) |
| Teaching tip | New features | 300 px card with an arrow, one bold line, two lines, Got it; once per feature (F40) |
| Toast | After Delete results | Bottom centre, icon, one sentence, Undo, close (F11) |
| Right-click menu | Results rows, files panel | Icons and shortcuts on the right (F41, F14) |
| File tree | Editor files panel | Groups with chevrons, 30-px rows, hover icons for Rename and Delete |
| Stage list | Audio | Numbered circles that turn into green ticks, the current stage highlighted (F46) |
| Large numbers | Audio result | 28 px semibold number over a 12-px line (F08) |
| Key caps | Shortcuts window, buttons | 22 px, 2-px lower border |
| Score colours | Editor | Notes and lines in the text colour (lines in the secondary grey), cursor = accent at 14 % plus a 1.5-px accent box, unsure = amber (#9a5100 light: 5.9:1 on white, 5.3:1 on its tint; #ffb547 dark: 7.5:1 on its tint) with a dotted ring, playing notes = accent |

Text in notices and settings is held to about 65 characters a line (F27); motion uses Windows' short times and none
when Windows turns animations off (F29). Contrast (F31): secondary text #5d5d5d on white is 6.6:1 and #c8c8c8 on
#2b2b2b is 8.5:1; placeholders use the secondary colour; the check pass measures every pair again in the built app.
Mica and Smoke (F30) are left out until WPF on .NET 10 is checked to offer them.

## 6. Owner rules touched (FR-004, AC-002)

| Owner rule (SPEC.md section 6, HANDOFF.md) | Keep or change |
|---|---|
| Start tab stays at 3 steps | **Keep.** The Start page has exactly its 3 steps; Editor and Audio are separate areas in a rail, and the Get started list sits in the results area, not as a step. The rail itself is a layout change: question 1. |
| Layout changes need the owner's yes (2026-11-16) | **Keep.** Nothing here is built before the answers. |
| Settings labels 1 to 3 plain musician words; no access-key underscores; only real links underlined | **Keep.** New labels: Theme, Main colour, Motion, String, Fret, Length, Name, Instrument, Tuning, Capo, Time, Key, Tempo. |
| No sample pack and no sample songs anywhere (2026-11-20) | **Keep.** F02 (demo songs on first start) is left out; question 2 asks once whether to change it. |
| Key rule C/Am | **Keep.** The editor, the audio result and the results show keys as "G/Em". |
| Exact copies and deleted results go to the Recycle Bin, never a permanent delete | **Keep.** Editor save-over, rename-over and delete move the old file to the Recycle Bin; Undo after Delete results takes files back from it. |
| Songs are only read ("They are only read, never changed") | **Change, by the owner's SS-EDITOR-OK answer.** Runs still only read; the step 1 line says the editor changes a song only when it is saved. |
| Demo is a separate build, 10 songs saved per run | **Keep.** Audio follows the same limit (SS-AUDIO-OK). The Demo editor never saves (owner answer 7, 2026-12-06). |
| No installer, no code signing | **Keep.** The add-on is unzipped; the Windows warning line is shown on screen 07. |
| Audio: stage 1 only, "Accept all unsure notes" always shown, numbers "on generated music only" | **Keep.** Screens 06-10 show one instrument or drums, no chords, no mixes, and the button always. |
| Editor: 4 stages, all or chosen tracks, smooth on an office laptop, confirmations, tab and staff equals | **Keep.** Screens 05, 06, 12 and the check pass (section 7 step 6). |
| Honest marketing: generated demo songs only | **Keep.** The pictures use "Test Track" names and drawn music. |
| Gumroad dropped (2026-12-06) | **Keep.** The Demo notice and Buy go to itch.io only. |
| The app stays on WPF | **Keep.** Every part above exists in WPF or is drawn by ScoreShaper (the music). |

## 7. Order to build it (FR-006)

Each step is usable on its own and is a separate yes or no. The task lists themselves are written by SS-V2-PLAN.

1. **Results and Now playing** (no new area): search and count chips, status pills, right-click menu (Open in the
   editor added in step 3), drag hint and teaching tip, Undo toast, time left and the Demo bar, the time estimate
   before a run, the first-run notice, Get started list and example row, practice tools (bar and beat, loop, speed,
   count-in, lit notes). Questions 3, 4 and 8.
2. **Look page** in All settings (theme, main colour, motion) and the contrast re-measure. Question 5.
3. **Rail and Editor**: the rail with Start and Editor, the editor screens and dialogs (task ED-UI with the ED tasks
   of EDITOR-PROPOSAL section 6), the editor's teaching tip. Questions 1 and 7.
4. **Audio**: the Audio area and its four stages (AU-UI) and the check bar in the editor (AU-REVIEW); the rail gains
   Audio. Question 6.
5. **Help**: the Keyboard shortcuts window and shortcut hints in every tooltip and menu, once the editor keys exist.
6. **Check pass** (SS-AUD-12 section 7.6 step 7): scaling 100, 125, 150 and 200 %, a small screen (1366x768) and 4K,
   two monitors, light, dark and high contrast, a screen reader, keyboard only, the walks of section 4 counted again,
   contrast measured again, and the editor's speed target with the app limited to 4 cores (EDITOR-PROPOSAL section 4).

## 8. Questions for the owner (yes or no; recommendation first)

1. **Rail.** Add a narrow left rail with Start, Editor and Audio, with the Start page keeping its 3 steps exactly?
   Yes (recommended): each area has room and is one click away. No: the editor and audio open as separate windows.
2. **Sample songs.** Keep "no sample songs anywhere"? Yes (recommended, your answer of 2026-11-20): F02 stays out.
   No: the zip ships 3 generated demo songs and the first screen gets "Try it with 3 demo songs".
3. **Get started list.** Show the 6-item list in the empty results area until it is done or closed? Yes
   (recommended): it leads new users to play, drag and edit. No: the empty area keeps only its sentence.
4. **Practice tools.** Add loop, speed (70 / 85 / 100 %), count-in and the bar and beat counter to Now playing?
   Yes (recommended): the preview becomes a practice tool, what guitarists compare with Guitar Pro. No: Now playing
   stays as it is.
5. **Main colour.** Use ScoreShaper's own blue by default, with "Windows colour" as a choice on the Look page? Yes
   (recommended): the look and its contrast stay the same on every PC. No: follow the Windows colour always.
6. **Songs from audio.** Save them in your songs folder under "From audio", so they become normal input once
   checked? Yes (recommended). No: save them in the save folder; you move them yourself.
7. **Editor in the Demo.** Let the Demo editor open, edit and play freely, and save up to 10 songs each time the
   app is started (like the 10 songs per run)? Yes (recommended): people try the editor fully before buying. No: the
   Demo editor cannot save.
8. **Undo after Delete results.** Show "96 files moved to the Recycle Bin" with Undo? Yes (recommended): deleting
   becomes safe to try. No: keep today's message; files come back only through the Recycle Bin.

**Owner answers 2026-12-06 (SS-UX-OK):**
1. Yes: the rail with Start, Editor and Audio; the Start page keeps its 3 steps.
2. Keep the rule: no sample songs anywhere (F02 stays out).
3. Yes: the Get started list.
4. Yes: loop, speed 70 / 85 / 100 %, count-in and the bar and beat counter in Now playing.
5. Yes: ScoreShaper blue by default, "Windows colour" as a choice on the Look page.
6. Yes: songs from audio are saved in the songs folder under "From audio".
7. No: the Demo editor can open, edit and play but never save. Asked once more: no exception for songs made from
   audio either; in the Demo they can be checked and played, not saved, so they need the full version to enter a
   run. The Demo's audio step itself keeps the usual 10-songs limit.
8. Yes: Undo after Delete results.

## 9. Pictures and how to draw them again

- 15 screens x light and dark x 1366x768 and 1920x1080 = 60 pictures in `docs/research/UX-PROPOSAL/`, named
  `<NN>-<screen>-<width>-<theme>.png`: 01 first-start, 02 results-drag, 03 running, 04 first-run-done, 05 editor,
  06 editor-audio-check, 07 audio-addon, 08 audio-choose, 09 audio-progress, 10 audio-result, 11 settings-look,
  12 save-over-dialog, 13 delete-undo, 14 help-menu, 15 keyboard-shortcuts.
- Source: `docs/research/UX-PROPOSAL/mock-source.html` (open it with `?p=5&t=dark`; the window fills the browser).
  The music is drawn by its own script from random notes, not taken from any program.
- Draw again: `bash research/ux/render-mocks.sh [page numbers]` (headless Edge, no window; about 1 minute for all,
  run through heavy.mjs on a shared PC).
- They are design sketches: pixel values are for the builder to refine against `App.xaml`, as with SS-AUD-12.

## 10. Findings used (FR-003)

Top 15 of LOOK-RESEARCH: F02 not drawn (owner rule, question 2); F03 screen 01; F01 01; F16 02; F07 03; F15 02;
F10 02; F11 13; F39 02 and 04; F21 06 (adapted, section 3.2); F18 05 and 15; F31 section 5; F26 11; F14 14 and 15;
F37 04. Also used: F05, F08, F09, F12, F17, F19 (undo count only), F23, F27, F28, F29, F32, F40, F41, F46, F47, and
F33-F35 for how the proposal is shown (same screens in light and dark, every state that applies).

Not used now: F04 (fix buttons for "no songs found": a small later fix), F06 (the step numbers already turn into
ticks), F13 (Ctrl+K command menu: after editor stage 2, when the actions are many), F20 (rename a part in the
table), F22 (preset buttons: the four chips already do it), F24 (Explorer menu: owner rule "no installer"), F30
(Mica: WPF check first), F36 (grey placeholder rows), F38 (settings already show errors in place since 1.2.2), F42
(folder tree with counts), F43 ("What can I do?" link on failed rows).

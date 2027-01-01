# Piano roll: development spec (SS-PR-SPEC)

The piano roll is a second view of the song inside the Editor: a note grid with time across and pitch up and down, sharing
the Editor's song, active track, voice, selection, undo history, playback and tools. It brings MIDISketch-level note-grid
capabilities (https://eliotonic.com/docs/) shaped to ScoreShaper's look, words, keys and Guitar Pro limits.

- Requirements: `PIANO-ROLL-REQUIREMENTS.md` (generated; BR = general rules, D = defaults for every capability, FR = one
  line per capability). Where this spec and a requirement differ, the requirement wins; the spec only says how.
- Answers: the owner accepted every recommended answer on 2026-12-12. Out of scope: synth plug-in hosting, voice to MIDI,
  audio scanning, mixer and effects, video, trigger cues, linking several windows, audio rendering, MPE, microtonal tuning,
  patterns and playlists (BR-GK3 to BR-GK19).
- Order (BR-GJ1 to GJ4, GI4, GI34): Stage 1 → release 2.3.0 → Stage 2 → 2.4.0 → Stage 3 → 2.5.0 → SS-PERF.

## 1. Reading the requirements together

- A capability's "where" answer and the general rules both apply: a view command named in BR-GA2 (View menu, button, key)
  is offered there too, as well as where its FR line says.
- A roll key works only while the roll has keyboard focus and wins over an Editor key there (BR-GE1, GE4). Ctrl and F keys
  stay the Editor's unless an FR line names one. Shift + a tool key opens that tool's settings (BR-GE6).
- "Exact values" means ScoreShaper's NotePerformance side table (BR-GB18): timing offset, sound length, velocity,
  pitch-wheel curve, keyswitch. A .gp save rounds them with the one existing warning; a .mid save keeps them.
- The written score stays the truth for rhythm: a roll note is a written note (with ties across bar lines and filled
  rests) plus exact values only when the written value cannot express it (BR-GB1 to GB8, GB35).
- Every edit is one `IEditCommand` through `EditorScreen.Apply` (one undo step; a whole drag is one step), runs the bar
  checks and SkipRules, and names what it refused (BR-GB22, GB43, D-undo, D-skip).
- The Editor has no "current voice" today (the cursor, `PlayPosition` and `Hit` address staff 0, voice 0). "The voice being
  edited in the Editor" therefore means voice 1 (index 0) until the Editor gains a voice choice; notes of other voices are
  drawn faintly and are not edited (BR-GB10, GL33). The roll takes `BeatPosition.Voice` everywhere so that a later voice
  choice needs no roll change.

## 2. Architecture

All rules live in Core (`src/GuitarProWizard.Core/Editing/PianoRoll/`, namespace `GuitarProWizard.Core.Editing.PianoRoll`)
and are tested in `tests/GuitarProWizard.Tests/Editing/PianoRoll/`; the App only hosts the picture and routes input
(BR-GJ19). Names below are the planned public types.

### 2.1 Time axis

- One x axis: alphaTab written ticks (960 per quarter, `BeatChunker.TicksPerQuarter`), bars in written order
  (`MasterBar.Start`), repeats not written out (BR-GA9, FR-A31). Exact start offsets and sound lengths from
  `NotePerformance` shift and stretch the drawn note (BR-GB34).
- `RollTimeMap` (built from `score.MasterBars`): `BarAt(long tick)` (binary search over `MasterBar.Start`), `BarStart(bar)`,
  `BarEnd(bar)`, `BeatTicks(bar)` (`MeterGrid.BeatTicks`, compound time aware), `GridSteps(bar, stepTicks)`, `SongEnd`, and
  `BarBeatText(tick)` ("12.3") for the status line. Rebuilt only when bars or time signatures change.
- Playback position: `EditorPlayback` gains `WrittenTickAt(double milliseconds): long?`, mapping the heard position
  through its `PlayedMasterBar` list (repeat passes map back to the written bar) and its `TempoClock`.

### 2.2 Notes as the roll sees them

- `RollNote` (immutable record): `Position: BeatPosition` and `NoteKey` (the Editor's `SelectedItem` address, so the
  selection is shared, BR-GA26, FR-D09), `Pitch` (sounding, capo and tuning included, BR-GB40), `Start` (written start +
  exact offset), `WrittenTicks` (whole tie chain, `NoteLength.WrittenTicks`), `SoundTicks` (`NoteLength.SoundTicks`),
  `Velocity` (exact value, else the beat's dynamic), `StringNumber`/`Fret` (stringed staves), `Voice`, and flags
  (`IsTiedChain`, `InTuplet`, `IsGrace`, `IsDead`, `IsGhost`, `IsHarmonic`, `OutOfRange`, `IsUnsure`, `HasBend`, `HasVibrato`).
- A tie chain is one `RollNote` addressed by its first note (BR-GB32, D-ties).
- `RollModel.Build(Score, trackIndex, staffIndex)`: all notes of the track's staff, all voices (other voices flagged
  faint), kept per bar so an edit rebuilds only its changed bars (`EditResult.ChangedBars`, BR-GF27). Queries:
  `NotesIn(tickFrom, tickTo, pitchFrom, pitchTo)` (bar index + per-bar lists), `Find(SelectedItem)`.
- Drum staves: rows are drum sounds in the Percussion pane's order (BR-GC13, FR-R03); `Pitch` is the MIDI drum number.

### 2.3 View geometry and hit testing

- `RollViewport`: `TicksPerPixel` (time zoom, from the whole song to one beat across, FR-A11), `RowHeight` (6 to 60 px,
  14 at first, FR-A12, BR-GA11), `BeatWidth` 60 px at first (BR-GA12), `ScrollTick`, `TopPitch`, key column 48 px
  (BR-GA13), ruler and status line heights, display scale. Converts tick ↔ x and pitch ↔ y, gives the visible tick and
  pitch ranges, `FitTo(notes)` (FR-A18), `CenterOn(tick, pitch)` (FR-A22), `ZoomAt(x, factor)`.
- `RollHitTest.At(model, viewport, x, y)` → `RollHit` (`Kind`: `NoteBody`, `NoteStartEdge`, `NoteEndEdge`, `Empty`,
  `KeyColumn`, `Ruler`, `Lane`, `LaneSplitter`; plus `Tick`, `Pitch`, `Note`). Edge zones are 5 px or a quarter of the
  note, whichever is smaller; notes are at least 3 px wide (BR-GF23).

### 2.4 Drawing

- `RollPainter` (Core, SkiaSharp like `EditorPage`) draws into an `SKBitmap` of the roll's size: background with
  black-key rows, grid lines (bars stronger, beats fading when zoomed out, BR-GF28), notes of the visible range only
  (BR-GF7), labels when they fit, string/fret inside notes on stringed tracks (FR-Q01), faint notes (30 %, BR-GF33),
  out-of-range red (BR-GF34), the key column with C names (FR-A06, "C4" = middle C, FR-A07), the ruler (bar numbers,
  beats, tempo and time-signature marks, repeat signs, FR-A08, A32, S20), and the lane panel.
- Colours come in a `RollColours` record filled by the App from `AppLook` (`ScoreNoteBrush`, `ScoreStaffLineBrush`,
  `ScoreSheetBrush`, `ScoreCursorBoxBrush` for the selection, `ScorePlayingBrush`, high-contrast system colours,
  BR-GF8 to GF19), so tests can paint without WPF.
- The play line, drag ghost, box and hover marks are a cheap overlay (the `ScoreOverlay` pattern): moving them never
  repaints the notes (FR-M03, BR-GE26). Playing notes are lit through the overlay (FR-C24).
- The spike (task S1-01) measures `RollModel.Build` and one `RollPainter` frame on `long-1000-bars-6-tracks` from the
  Benchmarks project's `StressSongs`, software rendering; budgets: open < 300 ms (BR-GF4), a frame < 16 ms (BR-GF3).
  If a frame is slower, the painter caches the static grid per zoom level and repaints only notes; the result is written
  into section 5.

### 2.5 Hosting in the Editor

- The music row of `EditorView.xaml` (row 4's nested grid) gets a `RollArea` beside `MusicArea`. `EditorViewModel`
  gains `MusicView` (`Score`, `Roll`, `Split`), persisted in `EditorSettings.MusicView` with `RollSplitShare` (0.5 at
  first, BR-GA5/GA6), `RollBeatWidth`, `RollRowHeight` (FR-A34), `RollTool`, `RollGridStep`, `RollSnaps` and the other
  roll settings named by the FR lines (BR-GA27). F3 switches score ↔ roll (FR-A02); "Split view" is a View-menu item
  (BR-GA4); a toolbar button with the keyboard-and-bars icon (BR-GA39).
- The roll is a focusable `UserControl` showing the painter's bitmap (`WriteableBitmap`, Pbgra32, as `ShowFrame`
  does) plus its overlay, its tool bar above (BR-GA15) and its status line below (FR-A37). Tab moves focus between score
  and roll in split view (BR-GA29). Scroll bars both ways (BR-GA43).
- `PianoRollViewModel` (App) owns the `RollModel`, `RollViewport`, current tool and gesture state; it listens to
  `EditorScreen` changes (apply, undo, redo, track switch, song switch) and rebuilds changed bars only.

### 2.6 Editing

- Every roll edit is a Core `IEditCommand` run through `EditorScreen.Apply` (one undo step, shared history, BR-GA26,
  FR-E17, T07). A drag shows its ghost while moving and applies once on release (one step).
- In-place edits change notes without moving them in time (pitch, string, fret, velocity, techniques): they reuse the
  existing commands (`SetPitchCommand`, `MoveNoteCommand`, velocity commands, technique commands).
- Time edits (add, delete, move in time, resize, duplicate, paste, join, split, legato, set length) go through one
  command, `RollChangeCommand(trackIndex, staffIndex, voice, removals, additions)`, built on `VoiceLayout`:
  1. Read the voice's beats in the bars touched (plus one bar either side when a note crosses) into a list of placed
     notes (`start`, `written length`, `sound length`, `pitch`, `string`, a clone of the alphaTab `Note` with its
     techniques and its `NotePerformance`).
  2. Remove and add notes in that list. Same pitch overlapping: the earlier note is shortened (D-overlap). Different
     pitch overlapping without starting together: the earlier note is shortened, no voice is created (BR-GB9).
  3. Write the bars back: each distinct start becomes a beat; its written length runs to the next start or the note's
     end, cut at bar lines into tied notes (BR-GB8); gaps become rests grouped as the bar's meter needs
     (`MeterGrid.RestsFor`, BR-GB7); lengths are plain or dotted values down to a 64th (BR-GB4, GB6); a start off the
     written grid keeps a timing offset of at most half a grid step, else the written note moves to the nearer step
     (BR-GB35); a sound length no written value fits is kept as `LengthTicks` (BR-GB3, GB27). Triplet grids write
     triplets when a whole beat (or half beat) is filled on that grid (BR-GB5); otherwise offsets are used.
  4. Texts, chord names, tempo and section marks stay at their time: they are copied to the new beat starting at the same
     tick (BR-GB47). A dynamic stays only where a note stays; a beat the notes arrive on takes their loudness
     (SS-QB6-C11-A01). Lyrics move with a note that keeps its beat (BR-GB48).
  5. `BarRules.FinishAndCheck(snapshot)` finishes the bars, refuses a too-full bar and restores the snapshot; notes
     outside 0 to 127 are refused and named (BR-GB37). The snapshot is a `BeatSnapshot` of the bars touched, which also
     restores `NotePerformance` values on undo (BR-GB30).
  6. The result names the new `SelectedItem`s so the selection follows the notes (D-after).
- Refused: time edits in a bar range holding a tuplet or a grace note (pitch and velocity are still allowed), a note
  moved into or out of a tuplet (BR-GB31, GL30, GL31), using `SkipRules` reasons and sentences (BR-GB43, D-skip).
- Stringed tracks: a new or moved note takes the existing fret choice (`StaffPitch.ChooseStrings` with the hand position
  before it, BR-GC5, D-string); a chord never puts two notes on one string (BR-GC3); a note no string can play is
  refused and named (D-unplay, BR-GC4).
- New notes take the velocity of the last note touched (D-vel), a written dynamic nearest to it (BR-GG19), and get the
  next free note id (BR-GB28).

### 2.7 Gestures and keys

- `RollGestures` (Core state machine, like `EditorMouse`): `Press(hit, buttons, modifiers)`, `Move(x, y)`,
  `Release()`, `Cancel()` produce a `RollGesture` (ghost to show, status text, cursor shape) and finally a command or a
  selection change. Rules: 4 px drag threshold (BR-GE24), Alt = place freely (BR-GE7), Ctrl+drag = box select in any
  tool (BR-GE8, FR-D04), Shift+drag = copy (BR-GE9, FR-C03), right-drag = erase (FR-B05), middle-drag = pan (FR-A14),
  double-click on empty space adds a note (BR-GE12), double-click on a note selects that pitch in the bar (BR-GE13),
  Esc or right-click cancels a drag (BR-GE44), auto-scroll at the edges (BR-GE25).
- Tools: Pencil (V), Select (E), Erase (hold X), Chord stamp (S); the tooltip of each tool button above the roll gives its key letter
  (BR-GE21); the last tool is remembered (FR-B29).
- Roll keys are rows in `EditorKeys` with a new `Scope` (`Editor` or `Roll`); `KeyList_UsesNoKeyTwice` checks each
  scope on its own and the roll scope against the Editor's Ctrl and F keys it must not take (BR-GE5). The Shortcuts
  window and the guide's key block list roll keys under "Piano roll" (BR-GI32, FR-P12); the guide block is regenerated.
- Existing tools run from the roll's right-click Tools submenu on the shared selection with their own keys (BR-GD
  table); any roll command that is a tool is a registered `EditorTool`, so Repeat Last Tool, Find a tool and
  `AllToolsSweepTests` cover it (BR-GJ46).

### 2.8 Sound

- Hearing a note (key click, drawing, dragging, moving with keys) uses `EditorPlayback.PreviewPitchMidi` on the entry
  player, only when "Hear entered notes" is on (D-sound, FR-C09 to C13). Edits during playback call `MarkChanged` and
  `ChangeTimeline` so the change is heard on the next pass (BR-GL19, FR-M14).
- A ruler time selection (FR-D07) is a `RollTimeRange(startTick, endTick)` kept by the roll view model; "Play the time
  selection" and loops convert it to milliseconds through `EditorPlayback` (FR-M02, M05 to M07).

## 3. Tests (BR-GJ9, GJ20, GJ21, GJ67, D-tests)

- New classes in `tests/GuitarProWizard.Tests/Editing/PianoRoll/` named `PianoRoll…Tests`, songs from
  `TestSongs.FromAlphaTex`, screens as in `EditorKeysTests` (`new EditorScreen(...)`, `SetViewport(1100, 700, 1)`).
- Every note-changing command: rule tests checked note by note (pitch, start, written length, ties, rests), one exact
  undo check (`EditTestHelper.AssertUndoRestoresBytes`), redo (`AssertRedoRepeatsApply`) and a save-and-reopen check as
  .gp and .mid (`AssertSavedAs`, `AssertSavesAsMidi`, BR-GG16, GG27).
- Per task only the touched classes run (`dotnet test --filter`); the full suite runs once per stage (BR-GJ10).

## 4. Stages and tasks

- Stage 1 = the FR lines in section 3 of the requirements (200 capabilities), split into tasks SS-PR-S1-01 to
  SS-PR-S1-25 (handoffs `ScoreShaper/tasks`), built in that order with at most two Sonnet implementers at once; shared
  parts first (BR-GJ18): time map and model, geometry, painter, hosting, the layout writer and its command, then
  gestures, keys and the feature groups. Stage end: full suite, one Opus review of the stage diff, one hidden-desktop
  live walk, guide, changelog, release 2.3.0 (BR-GJ7, GJ10, GJ11, GI3, GI4).
- Stages 2 and 3 (SS-PR-S2, SS-PR-S3) are split into tasks at their start, from sections 4 and 5 of the requirements,
  when Stage 1's code exists.

## 5. Decisions recorded during the build

- 2026-12-12 spike (S1-01, `PianoRollBenchmarks`, ShortRun, this PC, Release): `RollModel.Build` on the first track of
  `long-1000-bars-6-tracks` 2.8 ms (1.9 MB allocated); one 1600x800 Skia frame of 8 bars x 48 rows with notes and beat
  lines 0.83 ms. Both far inside the budgets (300 ms open, 16 ms frame), so the painter repaints the visible region on
  every change with no grid cache; play line and drag marks still go on the overlay.
- 2026-12-12 drums: the Pencil, move and copy lines say "drums: Be greyed out" (FR-B01, C01, C03) while BR-GC14 says drum hits
  can be dragged up and down to change the drum and FR-R06/R07 add hits by clicking and painting. The drum-specific rules
  win on drum staves (S1-21); until then the general gestures are greyed out there.
- 2026-12-12 `RollChangeCommand` finishes and checks bars itself (`BarRules.Finish` + `Check`) and on refusal undoes through
  its own voice-size reset, as `PasteCommand` does, because `FinishAndCheck(snapshot)` needs an unchanged beat count.
- 2026-12-12 S1-04: Tab moves focus from the roll to the score only; in the score Tab keeps its "typing goes to tab or
  staff" meaning, so the score reaches the roll with F6 (BR-GA29 met one way). F3 toggles score ↔ roll, from split it goes
  to the score; the View menu's "Split view" toggles split ↔ score. Key rows without a key use the placeholder `NoKey`
  (shown as "No key"). Split share is kept between 0.2 and 0.8.
- 2026-12-12 ties on staves without strings are linked by pitch (fix in `BarRules.LinkTies`; stringed staves unchanged).
- 2026-12-12 owner (GJ36 question): a song restored from a .gp backup keeps the roll's exact note values. BR-GG11 wins over
  BR-GG28; the backup copy carries an extra `NotePerformanceEntry` zip entry that a normal .gp save never writes.
- 2026-12-13 Stage 2 menus: the Editor's audit rules (menu labels of 1 to 3 words; Tools menu and each group at most 20
  lines for a 1366x768 screen) win over longer requirement names. Roll tools named in more than 3 words get a 3-word name
  everywhere, and full Tools groups are split into more groups; the descriptions keep the requirement's wording.
- 2026-12-13 Stage 2 split: MIDI keyboard device input (FR-N04 on) stays in Stage 3; S2-12 builds the computer keyboard
  and MIDI files only. FR-C21 (velocity as note shade) was already the default note colouring from Stage 1.
- 2026-12-13 Stage 2 limits kept: a slanted Cut through a chord ends every cut note at the earliest cut (a voice is one
  sequence of beats); a curve is drawn true to the rows, so a bend rises above its note's box.

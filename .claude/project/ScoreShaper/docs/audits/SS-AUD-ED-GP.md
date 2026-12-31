# SS-AUD-ED-GP: the Editor audited as a Guitar Pro user (2.0.0, app eba078c)

2026-12-08. Two passes: code reading with a key/mouse parity matrix (A, 91 actions, 38 findings) and a live walk on the hidden desktop (B, 25 findings). Merged: 48 findings (High 8, Medium 13, Low 27). Owner rules: existing features only; keep ScoreShaper keys; every action by key and mouse (menu bar + right-click menu). Owner approval: artifact page https://claude.ai/artifact/Pnm6tSA8wvYeSa88Rkvkzk. **Owner decision 2026-12-08: all 48 findings ticked "Fix it", no notes.** Fix tasks SS-ED-UX-01 to SS-ED-UX-12, shipped in 2.0.1.

## Findings

### E1 High (Typing notes, size M): Chords cannot be typed: a fret typed on another string wipes the beat's other notes and jumps on
- Now: Up to string 5 and typing 7 on a beat with a note on string 6 leaves only the 7; the cursor moves to the next beat. Quick typing of 0 2 3 also joins 2 and 3 into fret 23.
- Fix: A typed fret sets or adds only the note on the cursor's string and keeps the beat's other notes and length. The cursor stays on the beat (Right moves on), as in Guitar Pro, so two digits always mean one fret on the same note.
- Sources: A6, B1, B18

### E2 High (Typing notes, size M): Typing over a note changes its length, or is refused as "bar full"
- Now: Typing a fret over a half note gives a quarter note plus a rest; typing on an eighth after quarters says "Bar 2 is full". The length used is hidden, not the lit length button.
- Fix: Typing over an existing note keeps that note's length. The chosen length applies only to new or empty beats.
- Sources: A5, B2

### E3 High (Keyboard focus, size S): Clicking a toolbar, side-panel or overview button takes the keyboard away from the music
- Now: After clicking 1/8, Next bar or the overview strip, frets, arrows and Ctrl+Z do nothing until the music is clicked again; Space presses the clicked button again.
- Fix: Editor buttons no longer take the keyboard; after any click outside a text box the keys keep working on the music.
- Sources: A2, A18, B4

### E4 High (Tracks, size S): "Active track" does not move the cursor, so edits still go to the old track; no key to change track
- Now: Choosing Bass in Active track changes nothing for typing. A keyboard user cannot reach track 2 at all.
- Fix: Choosing a track puts the cursor in that track (same bar). New keys and menu items: Next track, Previous track.
- Sources: A3

### E5 High (Cursor, size M): The cursor is invisible on an empty string and at the end of the song
- Now: Up/Down on a rest or empty string shows no change on screen; after the last note no cursor is drawn, and the menu key opens its menu in the corner.
- Fix: Draw the cursor box on its string (tab) or pitch (staff) even with no note there, and a cursor column after the last bar.
- Sources: A4, A36

### E6 High (Keys and mouse, size L): Editor menu bar (your request: every action by mouse, with its key shown)
- Now: The editor has no menu bar; 41 of 91 actions have no key and 3 have no mouse way.
- Fix: Add a menu bar above the music: File, Edit, Note, Bar, Track, View, Play. Every editor action is in it, each item shows its key.
- Sources: A1

### E7 High (Keys and mouse, size M): Right-click menu on notes, rests, beats and bars (your request)
- Now: A rest opens the bar menu (no Cut, Copy, Delete); right-clicking inside a selection off a note head clears it; the track menu only opens left of the first bar; the menu key and the mouse open different menus.
- Fix: One right-click menu for a note, rest or beat with every action that applies (incl. Select all, Insert mode), a Bar submenu and a Track submenu, keys shown; a right-click inside a selection keeps it; the menu key opens the same menu. Guide sentence about the track menu corrected.
- Sources: A8, A11, A16, B17

### E8 High (Keys and mouse, size M): Give every action without a key a ScoreShaper key (your request)
- Now: No key for: Insert/Delete/Select bar, Ending, Time signature, Key, Tempo, Repeat; New song, Save as, Save a copy, Close, Delete song, Show in folder; zoom, Page/Line view, Files and Details panels; Follow; note spelling; Previous/Keep/Delete/Accept all when checking notes.
- Fix: A key for each, picked from free keys (no Guitar Pro keys replace ScoreShaper's), shown in the menu bar, right-click menu, tooltips, shortcuts window and guide.
- Sources: A17, A19, A20, A21, A22, A23

### E9 Medium (Keys and mouse, size S): Insert mode has no mouse control
- Now: Only the Insert key switches it; the status line shows the mode as plain text.
- Fix: An Insert toggle button in the toolbar (tooltip with its key), plus the menu items.
- Sources: A15

### E10 Medium (Marks, size S): Clicking the tempo mark or the time signature does not open its field
- Now: The click puts the cursor on the staff and typed digits become notes; the click areas do not sit where the marks are drawn.
- Fix: Click areas taken from where the marks are drawn; a click opens the field with the keyboard in it. Live test clicks the drawn marks.
- Sources: B13

### E11 Medium (Moving, size S): Page Down and Ctrl+Page Down do nothing
- Now: Page Up and Ctrl+Page Up work; their Down partners are ignored (Windows names the key differently).
- Fix: Recognise the key under both names; test.
- Sources: B3

### E12 Medium (Lengths, size M): Making a note longer or dotting it is refused in a full bar, even when only rests follow
- Now: "-" then "+" on a quarter: the "+" is refused ("Bar 1 is full"); "." the same.
- Fix: A longer note or a dot uses up the rests after it; refuse only when real notes would be overwritten.
- Sources: B5

### E13 Medium (Bars, size M): A time signature cannot be changed on a bar that has notes
- Now: Changing 4/4 to 3/4 on bar 1 says "Bar 1 holds 4 beats: shorten it first."
- Fix: Allow it; bars that are now too long show the existing red mark; one undo step.
- Sources: B19

### E14 Medium (Insert mode, size L): Insert mode refuses in any song with a later triplet, tie or second voice
- Now: "Insert mode cannot push tuplets, tied notes or a second voice here" in most real songs.
- Fix: Insert mode moves triplet groups and ties along as whole groups.
- Sources: B7

### E15 Medium (Undo, size M): Edit and Undo can leave a change behind (an extra "f" dynamic appeared)
- Now: Rest, tie and length changes, each undone, left a forte mark in bar 2.
- Fix: Edits keep every beat property (dynamics etc.); test that edit + undo gives the identical file.
- Sources: B16

### E16 Medium (Selecting, size S): One click selects the whole chord, so Delete removes every note
- Now: Click a note, Delete: all notes of the beat go. Reaching it by keys, Delete removes one note.
- Fix: The first click selects the clicked note (a second click the whole beat), so Delete works the same both ways.
- Sources: A9

### E17 Medium (Selecting, size S): The selection stays after typing, so the next dot, tie or length changes the earlier beat
- Now: Click a note, type a fret (cursor moves on), press ".": the old beat gets the dot.
- Fix: Typing clears the selection, as moving with the arrows already does.
- Sources: A10

### E18 Medium (Selecting, size S): Shift+click does not extend the selection (the guide says it does)
- Now: Shift+click acts as a plain click.
- Fix: Shift+click selects from the cursor to the clicked beat.
- Sources: A7

### E19 Medium (Saving, size S): Ctrl+S misses a value still being typed in a side-panel box
- Now: A typed tempo or name is saved only after Enter or leaving the box; Ctrl+S saves without it.
- Fix: Save first takes the value in the box being typed in.
- Sources: A12

### E20 Medium (Side panel, size S): Arrowing through a side-panel list makes a change and an undo step per press
- Now: Down three times on Key makes three key changes and three undo steps (Repeat, Length, Instrument the same).
- Fix: A list choice counts when the list closes, on Enter or on leaving it.
- Sources: A13, B22

### E21 Medium (Mouse, size S): The faint preview note suggests a click places a note; it only moves the cursor
- Now: Hovering an empty string shows a ghost note; clicking places nothing and nothing says what to do next.
- Fix: The status line (and the ghost's tooltip) says: click puts the cursor here, then type a fret or a letter A-G.
- Sources: A14

### E22 Low (Ties, size S): Tie (L) is refused when the fret differs from the note before, and the cursor jumps
- Now: "A tied note needs the same string and fret as the note before it." and the cursor moves on.
- Fix: Tie copies the previous note's string and fret onto this note; the cursor stays.
- Sources: B6

### E23 Low (Moving, size S): Go to (Ctrl+G) asks for a page number in the page view
- Now: "Write a page number from 1 to 2."
- Fix: Go to always takes a bar number.
- Sources: B8

### E24 Low (Tracks, size S): The instrument shows "Sound 29" instead of its name
- Now: Songs with other sounds show a number; the list offers only a few instruments.
- Fix: All 128 General MIDI sound names, the short list on top.
- Sources: B9

### E25 Low (Screen reader, size S): Active track list items read as code words to a screen reader
- Now: Each item reads "GuitarProWizard.App.ViewModels.TrackChoice".
- Fix: Each item reads its track name.
- Sources: B10

### E26 Low (View, size M): The page view re-flows its lines while you move
- Now: After moving, line 1 started at bar 2 instead of bar 1.
- Fix: Line breaks stay fixed for the song; the view scrolls by lines.
- Sources: B11

### E27 Low (First visit, size S): Two tips in a row cover the files panel on the first Editor visit
- Now: After Got it, a second tip about sound files covers the song list.
- Fix: The sound-file tip shows on the Audio area when you go there.
- Sources: B12

### E28 Low (Typing notes, size S): Digits typed while typing goes to the staff still write tab frets
- Now: After clicking above the staff (staff typing), 1 4 0 became frets 14 and 0.
- Fix: On the staff, digits say: type A-G here, or press Tab for the tab.
- Sources: B14

### E29 Low (Tuning, size S): The tuning window's string box cuts its text ("Low enc")
- Now: The box is too narrow.
- Fix: Wider box.
- Sources: B15

### E30 Low (Window size, size S): At 1366 x 768 the side panel cuts texts and only one line of music shows
- Now: Tuning reads "Stan...", the bar buttons sit on the bottom edge, the toolbar takes three rows.
- Fix: Texts wrap or show in full on hover; at this width the side panel starts floating so the music gets the room.
- Sources: B20

### E31 Low (View, size S): The track name at the start of the line is cut ("Lead Guita")
- Now: Long names are cut without "...".
- Fix: Full name, or a deliberate "..." with the full name on hover.
- Sources: B21

### E32 Low (Tracks, size S): Delete track runs at once, with no question
- Now: The track is gone at once (Undo brings it back).
- Fix: Ask once: "Delete the track Bass? Undo also brings it back."
- Sources: B23

### E33 Low (Undo, size S): Undo and Redo do not bring the cursor to the change
- Now: After R and Ctrl+Z the note is back but the cursor stays elsewhere, maybe off screen.
- Fix: Undo and Redo put the cursor on the changed place and scroll it into view.
- Sources: B24

### E34 Low (Playback, size S): A playback failure shows a bare Windows code and stays
- Now: "This part cannot be played: 0xC00D11B1"; Stop does not clear it.
- Fix: A plain sentence ("Windows could not play the sound. Check the sound output and press Play again."), cleared on Stop.
- Sources: B25

### E35 Low (Tooltips, size S): Buttons for keyed actions do not show the key
- Now: First bar, Previous/Next beat, Last bar, side-panel Previous/Next bar, length buttons, Undo/Redo when empty.
- Fix: Every such tooltip ends with its key.
- Sources: A24

### E36 Low (Wording, size S): Key names shown as code words ("PageUp", "Apps")
- Now: Tooltips, the shortcuts window and the guide say PageUp, PageDown, Apps.
- Fix: "Page Up", "Page Down", "Menu key".
- Sources: A25

### E37 Low (Wording, size S): Right-click menu words do not match the rest of the editor
- Now: "Add" holds "Remove dot"; "Tuplet" vs "Triplet"; "Time" vs "Time signature"; "Insert bar" inserts before.
- Fix: "Triplet", "Time signature...", "Key signature...", "Tempo...", "Repeat...", "Insert bar before", and a clear submenu name.
- Sources: A26

### E38 Low (Wording, size S): Undo tooltips show code words
- Now: "Undo Spell note on string 3: ForceSharp", "Insert 1 bar(s)", "Make 3 in 2 tuplet".
- Fix: Plain words: "Write as sharp", "Insert 1 bar", "Make triplet".
- Sources: A27

### E39 Low (Wording, size S): The tempo box says "Type a whole number" but takes decimals
- Now: Refusal text is wrong.
- Fix: "Type a tempo in beats per minute, for example 120 or 92.5."
- Sources: A28

### E40 Low (Moving, size S): "End of the song" (Ctrl+End) and the "Last bar" button go to different places
- Now: One goes to the last note, the other to the start of the last bar.
- Fix: Both go to the same place and say so.
- Sources: A29

### E41 Low (Bars, size S): "Ending" cannot be removed from the bar menu
- Now: The menu always says Ending, even on a bar that has one.
- Fix: "Remove ending" on a bar that has one.
- Sources: A30

### E42 Low (Messages, size S): A refusal sentence stays after a click and is not read out
- Now: The red line stays on screen after you click elsewhere; screen readers miss it.
- Fix: A click clears it; screen readers announce it.
- Sources: A31

### E43 Low (Status line, size S): "Beat n" counts quarter notes in every time signature
- Now: 6/8 shows beats 1-3 for six eighths.
- Fix: Count by the time signature's beat.
- Sources: A32

### E44 Low (Messages, size S): Digits on a track without strings give an unhelpful sentence
- Now: "Notes can only be placed on a track with strings."
- Fix: "This track has no strings: type a letter A to G, or press Tab to type on the staff."
- Sources: A33

### E45 Low (Keyboard focus, size S): Enter and Esc in a side-panel box keep the keyboard there
- Now: Esc does nothing; after Enter the keys still go to the box.
- Fix: Esc (and Enter after a change) returns the keyboard to the music.
- Sources: A34

### E46 Low (Keyboard focus, size S): Shift+Tab leaves the music instead of switching tab/staff
- Now: Tab switches; Shift+Tab moves the keyboard out of the music.
- Fix: Shift+Tab switches like Tab inside the music.
- Sources: A35

### E47 Low (Wording, size S): Two different "Rename" (track and file)
- Now: The track menu's Rename renames the track; F2 renames the file.
- Fix: "Rename track..." and "Rename file... F2".
- Sources: A37

### E48 Low (Shortcuts list, size S): Keys sit in the wrong groups in the shortcuts list
- Now: Open, Save, F2 under Edit; F8 under Move.
- Fix: A File group; F8 under a Check group.
- Sources: A38

## Appendix A: code reading and parity matrix

# A - Editor parity audit for a Guitar Pro 8 user (code reading only)

App: C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper at eba078c (2.0.0), read-only. Paths below are relative to `src/`.
Core = `GuitarProWizard.Core/Editing/`, App = `GuitarProWizard.App/`. Owner rules applied: existing features only, ScoreShaper's
keys kept, every operation should work by keyboard AND mouse (fix = right-click menu and/or an editor menu bar showing the key).

## 1. Parity matrix

Columns: action | key | toolbar | side panel (Details) | right-click / More menu | mouse click / drag | gap.
"F6 only" = reachable by keyboard only by F6 into the side panel or toolbar and Tab (no direct key).
Sources: Core/EditorKeys.cs:65-109, Core/EditorMenu.cs:98-165, App/EditorView.xaml:143-376, Core/EditorMouse.cs:23-88,
App/EditorView.xaml.cs:351-554, Core/EditorSidePanel.cs:99-159, App/ViewModels/EditorViewModel*.cs.

### Note entry
| # | Action | Key | Toolbar | Side panel | Right-click / menu | Mouse | Gap |
|---|---|---|---|---|---|---|---|
| 1 | Type a fret on the cursor's string (overwrite) | 0-9 | - | Fret box (existing note only, typed) | - | - | mouse: none (value is typed; click only places cursor) |
| 2 | Two-digit fret (2nd digit within 1 s) | 0-9 twice | - | Fret box | - | - | as 1 |
| 3 | Type a note letter on the staff | A-G | - | - | - | - | mouse missing (click on staff only moves the cursor, A14) |
| 4 | Shorter length | - | length buttons 1..1/32 | Length list | - | click | none |
| 5 | Longer length | + | length buttons | Length list | - | click | none |
| 6 | Set an exact length (whole..32nd) | only stepwise -/+ | 1, 1/2, 1/4, 1/8, 1/16, 1/32 | Length list | - | click | none (key is stepwise) |
| 7 | Set 64th | - (from 32nd) | none | Length list | - | - | none |
| 8 | Rest at cursor | R | Rest | - | Note > Add > Rest (not in the menu of a rest, A8) | click | none |
| 9 | Dot on/off | . | dot button | - | Note > Add > Dot / Remove dot | click | none |
| 10 | Triplet on/off | T | 3 | - | Note > Add > Tuplet / Remove tuplet | click | none |
| 11 | Tie on/off | L | tie button | - | Note > Add > Tie / Untie | click | none |
| 12 | Insert / overwrite mode | Insert | - | - | - | - (status text only) | mouse missing (A15) |
| 13 | Accidental spelling: Sharp, Flat, Natural, Automatic | - | - | - | Note > Add > Accidental | - | key missing (A20) |
| 14 | Hear notes as I enter them (setting) | - | - | - | More > Hear notes... | click | key missing (A23) |

### Move the cursor
| # | Action | Key | Toolbar | Side panel | Right-click / menu | Mouse | Gap |
|---|---|---|---|---|---|---|---|
| 15 | Beat before | Left | Previous beat | - | - | click | none (tooltip lacks key, A24) |
| 16 | Next beat | Right | Next beat | - | - | click | none (A24) |
| 17 | String up / down (tab) | Up / Down | - | - | - | click on a string line | none (cursor string not drawn, A4) |
| 18 | Higher / lower note in key (staff) | Up / Down | - | - | - | click on staff | none (A4) |
| 19 | Octave up / down (staff) | Ctrl+Up / Ctrl+Down | - | - | - | click on staff | none |
| 20 | Typing goes to tab or staff | Tab | Tab / Staff switch | - | - | click on the other staff | none |
| 21 | Start of bar | Home | - | - | - | click | none |
| 22 | End of bar | End | - | - | - | click | none |
| 23 | Start of song | Ctrl+Home | First bar | - | - | overview click | none (A24) |
| 24 | End of song (last beat) | Ctrl+End | Last bar (start of last bar: not the same) | - | - | click | partial (A29) |
| 25 | Previous bar | Ctrl+PageUp | Previous bar | Previous bar | - | overview click | none (side panel tooltip lacks key) |
| 26 | Next bar | Ctrl+PageDown | Next bar | Next bar | - | overview click | none |
| 27 | Scroll a page up / down (cursor stays) | PageUp / PageDown | - | - | - | wheel, scroll bar | none |
| 28 | Go to bar (line view) or page (page view) | Ctrl+G | Go to | - | - | overview click | none |
| 29 | Next unsure note (song from audio) | F8 | Next to check | - | - | - | none |
| 30 | Previous unsure note | - | Previous (check bar) | - | - | - | key missing (A19) |
| 31 | Move the cursor to another track / active track | - | Tracks > Active track (does not move the cursor, A3) | - | - | click a staff of the track, overview row | key missing (A3) |
| 32 | Follow the play line again | - | Follow | - | - | - | key missing (A23) |

### Select
| # | Action | Key | Toolbar | Side panel | Right-click / menu | Mouse | Gap |
|---|---|---|---|---|---|---|---|
| 33 | Select a beat; click again steps through the chord's notes | - | - | - | right-click selects the clicked note | click, repeat click | key: n/a (keys act on the cursor note) |
| 34 | Add or remove a beat or note | - | - | - | - | Ctrl+click | key: n/a |
| 35 | Select a range of beats | Shift+Left / Shift+Right | - | - | - | drag (Shift+click: documented, missing, A7) | partial |
| 36 | Box-select notes | - | - | - | - | Alt+drag | key: n/a |
| 37 | Select bar(s) | - | - | - | Bar > Select bar | overview drag | key missing (A17) |
| 38 | Select the whole song | Ctrl+A | - | - | - | - | mouse missing (A16) |
| 39 | Clear the selection | any plain move key | - | - | - | click on an empty spot | none (no Esc) |

### Edit
| # | Action | Key | Toolbar | Side panel | Right-click / menu | Mouse | Gap |
|---|---|---|---|---|---|---|---|
| 40 | Undo | Ctrl+Z | Undo arrow | - | - | click | none |
| 41 | Redo | Ctrl+Y | Redo arrow | - | - | click | none |
| 42 | Copy | Ctrl+C | - | - | Note menu only | - | none (not from a rest or empty spot, A8) |
| 43 | Cut | Ctrl+X | - | - | Note menu only | - | as 42 |
| 44 | Paste at cursor | Ctrl+V | - | - | Note menu, Bar menu | - | none |
| 45 | Delete note / selection (beats become rests) | Delete | - | - | Note > Delete | - | none (A9) |
| 46 | Insert bar (before the cursor's bar) | - | - | - | Bar > Insert bar | - | key missing (A17) |
| 47 | Delete bar | - | - | - | Bar > Delete bar | - | key missing (A17) |
| 48 | Time signature | - | - | Time signature box | Bar > Add > Time | click the time mark | F6 only (A17) |
| 49 | Key signature | - | - | Key list | Bar > Add > Key | click the key mark | F6 only |
| 50 | Tempo | - | - | Tempo box | Bar > Add > Tempo | click the tempo mark | F6 only |
| 51 | Repeat start / end | - | - | Repeat list | Bar > Add > Repeat | click the repeat mark | F6 only |
| 52 | Alternate ending (always 1st) | - | - | - | Bar > Add > Ending | - | key missing (A17, A30) |
| 53 | Move the note to another string (same sound) | - | - | String box | - | - | F6 only |
| 54 | Change the fret of a note | digits (overwrite) | - | Fret box | - | - | none (A6) |
| 55 | Track name | - | - | Name box | Track > Rename | - | F6 only |
| 56 | Instrument | - | - | Instrument list | - | - | F6 only |
| 57 | Tuning (tuning window, keep sound or frets) | - | - | Change button | Track > Tuning | click the tuning mark | F6 only |
| 58 | Capo (asks to keep frets when needed) | - | - | Capo box | Track > Capo | click the capo mark | F6 only |
| 59 | Show staff only / tab only / both | - | - | - | Track > Show | - | key missing (A11) |
| 60 | Move track up / down | - | - | - | Track > Move up / Move down | - | key missing (A11) |
| 61 | Delete track | - | - | - | Track > Delete track | - | key missing (A11) |
| 62 | Show / hide tracks | - | Tracks popup check boxes | - | - | click | key: Tab in the popup only |
| 63 | Hide empty staves | - | Tracks popup | - | - | click | key: Tab in the popup only |
| 64 | Keep an unsure note | - | - | Keep | - | click | key missing (A19) |
| 65 | Delete an unsure note | - | - | Delete | - | click | key missing (A19) |
| 66 | Accept all unsure notes | - | check bar button | - | - | click | key missing (A19) |
| 67 | Open the menu of the selected item | Apps, Shift+F10 | - | - | - | right-click | none (A11: bar/track menu hard to reach by key) |

### Play
| # | Action | Key | Toolbar | Side panel | Right-click / menu | Mouse | Gap |
|---|---|---|---|---|---|---|---|
| 68 | Play from cursor / pause | Space | Play / Pause | - | - | click | none |
| 69 | Stop (back to where playing began) | Shift+Space | Stop | - | - | click | none |
| 70 | Play line as a bar (setting) | - | - | - | More > Play line as a bar | click | key missing (A23) |
| 71 | Mute tracks I hide (setting) | - | - | - | More > Mute tracks I hide | click | key missing (A23) |

### View
| # | Action | Key | Toolbar | Side panel | Right-click / menu | Mouse | Gap |
|---|---|---|---|---|---|---|---|
| 72 | Zoom in / out | - | - and + buttons | - | - | Ctrl+wheel | key missing (A22) |
| 73 | Page / Line layout | - | Page / Line | - | - | click | key missing (A22) |
| 74 | Files panel show / hide | - | Files (or folder icon) | - | - | click | key missing (A22) |
| 75 | Details panel show / hide | - | Details | - | - | click | key missing (A22) |
| 76 | Move between files panel, toolbar, music, overview, side panel | F6 / Shift+F6 | - | - | - | click | none |
| 77 | Shortcut list | Ctrl+/ | - | - | - | (header) | none |
| 78 | Help chapter | F1 | - | - | - | (header) | none |

### File
| # | Action | Key | Toolbar | Side panel | Right-click / menu | Mouse | Gap |
|---|---|---|---|---|---|---|---|
| 79 | Open song (file dialog) | Ctrl+O | Open song... | - | - | drop a file | none |
| 80 | Open from the files panel | Enter (tree) | - | - | tree > Open | double-click | none |
| 81 | New song | - | plus button | - | - | click | key missing (A21) |
| 82 | Save | Ctrl+S | Save | - | - | click | none (A12) |
| 83 | Save as | - | - | - | More > Save as... | click | key missing (A21) |
| 84 | Save a copy | - | - | - | More > Save a copy... | click | key missing (A21) |
| 85 | Rename song file | F2 | - | - | More > Rename..., tree > Rename... | click | none |
| 86 | Delete song file | Delete (tree only) | - | - | More > Delete..., tree > Delete... | click | key missing for the open song (A21) |
| 87 | Show in folder | - | - | - | More, tree menu | click | key missing (A21) |
| 88 | Close song | - | - | - | More > Close | click | key missing (A21) |
| 89 | Pin / unpin a song | - | - | - | tree menu | click | key missing (A21) |
| 90 | Clear recent | - | Clear recent button | - | - | click | key: Tab only |
| 91 | Find a song | - | Find a song box | - | - | click | key: no direct key (Ctrl+F is Start only) |

Count: 91 actions. Gaps: key missing 28 rows, F6-and-Tab only 9, Tab-in-popup or no direct key 4 (41 in all); mouse missing 3 (rows 3, 12, 38); row 1 (typed fret) has only the Fret box.

## 2. Findings

Format: severity | area | what a Guitar Pro user expects | what happens now (evidence) | fix | size.

### High

**A1. High | discoverability, key/mouse parity | no editor menu bar; about half the actions have one way only.**
GP user expects: every command in a menu bar (File, Edit, Track, Bar, Note, View, Sound) that shows its key, so nothing needs the guide.
Now: the Editor has no menu bar (App/EditorView.xaml:143-256 has only the two toolbar rows and a "More" menu). 41 of 91 actions
in the matrix have no key or only an F6-and-Tab route, 3 have no mouse way (Insert mode, Select all, note letters).
Right-click menus (Core/EditorMenu.cs:98-165) carry keys only for Cut, Copy, Paste, Delete, Rest, Tie, Dot, Tuplet.
Fix: add an editor menu bar (File, Edit, Note, Bar, Track, View, Play) built from EditorKeys and the EditorMenu entries, every item
with its key shown; actions with no key get one from ScoreShaper's own free keys. Size L.

**A2. High | focus | a click on a toolbar button kills the editor keys; Space then presses that button again.**
GP user expects: clicking a length or dot button keeps the keyboard on the score, so typing frets and Space go on working.
Now: editor keys are read only by the music area's PreviewKeyDown (App/EditorView.xaml:310, App/EditorView.xaml.cs:523-554).
The length, dot, triplet, tie and rest toggles (App/EditorView.xaml:27), Play, Stop, the transport buttons (215-222), Undo/Redo
(162-163), Tab/Staff (228) and zoom (253-255) are focusable and nothing gives the focus back (App/ViewModels/EditorViewModel.cs:672-689
`Run` does not refocus). After clicking 1/8, digits, arrows and Ctrl+Z do nothing, and Space toggles 1/8 again instead of playing.
Fix: make the editor's toolbar buttons non-focusable (Focusable=False) or return focus to the music area after every toolbar click. Size S.

**A3. High | tracks, keyboard | "Active track" does not move the cursor, and no key moves the cursor to another track.**
GP user expects: choosing the active track puts the cursor in that track; a key steps to the next / previous track.
Now: the drop-down's tooltip says "The track that edits go to" (App/EditorView.xaml:247-249), but it only sets
`screen.ActiveTrack` (App/ViewModels/EditorViewModel.cs:776-782), a property nothing reads (Core/EditorScreen.cs:72; edits use
`Cursor.Track`). Edits keep going to the old track. `EditorCursor.NextTrack`/`PreviousTrack` exist (Core/EditorCursor.cs:188-190)
but no key or button calls them, so a keyboard-only user cannot edit track 2 at all.
Fix: setting the active track moves the cursor to that track (same bar) and redraws; add keys "next track" / "previous track"
to EditorKeys calling NextTrack/PreviousTrack, and a Track menu item for each. Size S.

**A4. High | cursor | the cursor's string (tab) or pitch (staff) is not drawn when no note is there; at the song end no cursor shows at all.**
GP user expects: a small box on the cursor's string, even on a rest or empty string, and a cursor in the empty bar after the end.
Now: the overlay draws only a column through the beat and a box round a note that matches the cursor (Core/EditorOverlay.cs:194-221);
with no note on that string/pitch, Up/Down change nothing visible (only the status line text). At the end of the song
`Cursor.Position` is null and nothing is drawn (Core/EditorOverlay.cs:196-199, Core/EditorCursor.cs:57), which is where the cursor
goes after typing the last note (Core/NoteEntry.cs:508-517).
Fix: draw a cursor box on the cursor's string line / staff pitch inside the column, and draw a column after the last bar when the
cursor is at the end. Size M.

**A5. High | entry, length | typing a fret or R on an existing beat uses a hidden "next entry" length, not the length the toolbar shows.**
GP user expects: typing over a note keeps that beat's length; the lit length button is the length used.
Now: the lit button is the beat's own length (Core/EditorToolbar.cs:36), but an entry always turns the beat into a rest of
`Entry.Length` first (Core/NoteEntry.cs:490, default quarter at :327), then sets the fret. A half note overwritten with fret 5 becomes
a quarter note plus a quarter rest; on a quarter note in a full bar with Entry.Length = half it is refused with
"Bar 3 is full: shorten a note first." (Core/BarRules.cs:145), which names the wrong cause.
Fix: in overwrite mode on a beat that exists, keep the beat's length (use Entry.Length only at the song end, on an empty beat, or
after the user picks a length for this beat). Size M.

**A6. High | entry, chords | typing a fret on another string of a chord wipes the chord, and the cursor jumps to the next beat.**
GP user expects: a typed fret on an empty string of a beat adds it to the chord; the cursor stays so Up/Down + digit builds a chord.
Now: every entry starts with `RestCommand.ToRest` on the beat (Core/NoteEntry.cs:487-491), which removes all notes
(Core/RhythmCommands.cs:274, 149-155), then `MoveOn` steps to the next beat (Core/NoteEntry.cs:502, 508-517). A chord cannot be
typed, and a chord in an opened song is destroyed by one digit on a free string. `AddChordNoteCommand` exists (Core/NoteCommands.cs:248)
but nothing calls it.
Fix: a digit on a beat that already has notes sets or adds the note on the cursor's string (AddChordNoteCommand) without clearing the
others; owner decides whether the cursor then stays (as in GP) or moves on. Size M.

### Medium

**A7. Medium | selection, guide | Shift+click is documented but does nothing special.**
GP user expects: Shift+click extends the selection from the cursor to the clicked beat.
Now: the guide says "Shift and a click ... select a range" (docs/manual/guide.md:305-306) and `Selection.ExtendTo` is written for
it (Core/Selection.cs:135), but the click passes only Ctrl and Alt (App/EditorView.xaml.cs:356, Core/EditorMouse.cs:23-57); a
Shift+click acts as a plain click and drops the selection.
Fix: pass Shift and call `Selection.ExtendTo(pressed.Beat)` from the existing anchor. Size S.

**A8. Medium | right-click menu | right-click on a rest gives the bar menu; right-click inside a selection off a note head clears it.**
GP user expects: right-click on a rest offers the note/beat commands; right-click inside a selection keeps the selection.
Now: a hit without a note head (a rest, or an empty string spot) returns the Bar menu and clears the selection (Core/EditorMenu.cs:59-63,
Core/HitTest.cs:97-101). So a rest cannot be cut, copied, deleted, dotted or tied from its menu, and a dragged range is lost unless the
click lands exactly on a note head. The menu key treats a rest as a note (Core/EditorMenu.cs:74-89), so mouse and key differ.
Fix: on a rest, and on any spot inside the current selection, open the Note menu and keep the selection; add the bar items as a
"Bar" submenu there. Size S.

**A9. Medium | selection, delete | a click selects the whole chord, so Delete after a click deletes every note of the chord.**
GP user expects: click a note, press Delete, only that note goes.
Now: the first click selects the whole beat (Core/Selection.cs:63-76 starts with `null` = whole beat), and Delete then turns the beat
into a rest (Core/EditorKeyActions.cs:142-152, 186-190; Core/ClipboardCommands.cs:395-400). After moving there by keys (no
selection), Delete removes only the cursor's note. Same key, two results.
Fix: the first click on a note head selects that note (a second click the whole chord), or Delete with a whole-beat selection made by
one click removes only the clicked note. Size S.

**A10. Medium | selection, cursor | the selection stays after typing, so later toggles change the old beat.**
GP user expects: after typing a note, dot / tie / length act on the note at the cursor.
Now: a click on a note selects it; typing a fret then moves the cursor on (Core/NoteEntry.cs:502) but never clears the selection
(Core/EditorScreen.cs:218-229 only drops missing items). The toolbar and keys act on the selection first (Core/EditorToolbar.cs:26-33,
152-156), so the next "." dots (or un-dots) the earlier beat, and the lit length shows the old beat.
Fix: clear the selection when a typed entry moves the cursor (as plain move keys already do, Core/EditorKeyActions.cs:98-103). Size S.

**A11. Medium | track menu, guide | the track menu is hard to find by mouse and almost unreachable by key.**
GP user expects: right-click on the track name / staff header, or a Track menu.
Now: the track menu opens only for a right-click outside every bar box (the clef/tuning area at the line start) or on an overview row
(Core/EditorMenu.cs:40-52, Core/HitTest.cs:82-86); empty staff space inside a bar gives the Bar menu (HitTest.cs:97-101). The guide
says "right-click empty space on its staff" (docs/manual/guide.md:332), which is wrong. By key it opens only at the song end or from
the overview (Core/EditorMenu.cs:82-86); the Bar menu by key only when the cursor is on an empty string of a beat with notes (:88).
Fix: add a "Track" submenu to the Note and Bar menus (and the menu bar of A1); correct the guide sentence. Size S.

**A12. Medium | save, side panel | Ctrl+S saves without a value still typed in a side-panel box.**
GP user expects: Ctrl+S saves what is on screen.
Now: the boxes hand their text over only on Enter or losing focus (App/EditorView.xaml:34, App/EditorView.xaml.cs:168-176); Ctrl+S is a
window key binding that does not move focus (App/MainWindow.xaml:15, App/ViewModels/MainViewModel.FrontPage.cs:131-138). A typed tempo
or name is not in the saved file and is applied only after the save (the dot then shows unsaved).
Fix: before Save / Save as / Save a copy, push the focused box's pending text (UpdateSource) first. Size S.

**A13. Medium | undo | arrowing through a side-panel list makes one undo step per arrow press.**
GP user expects: one undo step per change the user meant.
Now: the Length, Instrument, Key and Repeat lists bind `SelectedItem` straight to the value (App/EditorView.xaml:36), and every change
runs the command (App/ViewModels/PanelFieldViewModel.cs `OnTextChanged`). Down-arrow on a closed Key list from C to E makes four key
changes and four undo steps, each one redrawn.
Fix: commit a list choice when the drop-down closes or on Enter / losing focus, not on each selection change. Size S.

**A14. Medium | mouse entry | the faint preview note suggests a click enters a note; the click only moves the cursor.**
GP user expects: no ghost unless a click places a note (or a hint says what the click does).
Now: hovering an empty string or staff spot draws a faint note "a click would type on" (Core/EditorOverlay.cs:79-100), but a click only
moves the cursor there (Core/EditorMouse.cs:35-38, 49-52). Nothing on screen says "now type a fret or letter".
Fix: show the hint in the status line or the ghost's tooltip ("Click puts the cursor here; type a fret or a letter A-G"). Size S.

**A15. Medium | key/mouse parity | Insert mode has no mouse control.**
Now: only the Insert key (Core/EditorKeys.cs:75); the status line shows "Insert mode"/"Overwrite mode" as plain text
(App/EditorView.xaml:336). Fix: make the mode a toggle button in the toolbar (tooltip with "(Insert)") and an item in the Edit/Note menu. Size S.

**A16. Medium | key/mouse parity | Select all (Ctrl+A) has no mouse way.**
Now: key only (Core/EditorKeys.cs:92); no menu item (Core/EditorMenu.cs:98-133). Fix: "Select all  Ctrl+A" in the Note and Bar
right-click menus and the Edit menu. Size S.

**A17. Medium | key/mouse parity | bar actions have no key: Insert bar, Delete bar, Select bar, Ending; Time / Key / Tempo / Repeat only by F6 into the side panel.**
Now: these live only in the Bar menu (Core/EditorMenu.cs:121-131) or the side panel; EditorKeys has no row for them
(Core/EditorKeys.cs:65-109). Fix: give each a ScoreShaper key in EditorKeys and show it in the Bar menu and the menu bar. Size M.

**A18. Medium | focus | the overview strip takes the keyboard after a click and ignores editing keys.**
GP user expects: click the overview to jump, then type.
Now: a press focuses the strip (App/EditorView.xaml.cs:384); its key handler knows only Ctrl+G and the menu key (419-435), so digits,
arrows, Space, Ctrl+Z do nothing until the music is clicked. Fix: after an overview click give focus back to the music area (or pass
the strip's other keys to `PressKey`). Size S.

**A19. Medium | key/mouse parity | unsure-note checking: Previous, Keep, Delete and Accept all have no key (only F8 Next does).**
Now: buttons only (App/EditorView.xaml:264, 272, 358-361); EditorKeys has only F8 (Core/EditorKeys.cs:105). Fix: keys for Previous
to check, Keep and Delete unsure note, Accept all, shown in their tooltips and the menu. Size S.

### Low

**A20. Low | key gap | Accidental spelling has no key** (menu only, Core/EditorMenu.cs:110). Fix: a key per spelling or one key that
cycles Sharp/Flat/Natural/Automatic. Size S.

**A21. Low | key gap | file actions without a key: New song, Save as, Save a copy, Close, Delete open song, Show in folder, Pin.**
(App/EditorView.xaml:78, 170-178, 119-123.) Fix: ScoreShaper keys for New, Save as, Close at least, shown in the More menu / File menu. Size S.

**A22. Low | key gap | view controls without a key: zoom, Page/Line, Files panel, Details panel** (App/EditorView.xaml:185-195, 253-255).
Fix: keys (zoom cannot use - and +, they are lengths) shown in tooltips and a View menu. Size S.

**A23. Low | key gap | Follow and the three More-menu switches have no key** (App/EditorView.xaml:175-177, 223). Fix: key for Follow;
switches go to the Play/View menu. Size S.

**A24. Low | tooltips | buttons that do a keyed action do not show the key.**
First bar, Previous beat, Next beat, Last bar (App/EditorView.xaml:217-222: "Go to the first bar.", "Go back one beat.", ...),
side panel Previous/Next bar (371-372, keys Ctrl+PageUp/Down exist), length buttons "Quarter note length." (App/ViewModels/EditorViewModel.cs:66,
no "-"/"+" hint), Undo/Redo when empty "Nothing to undo" (166-169). Fix: use `KeyText`/`WithKey` on each. Size S.

**A25. Low | wording | key captions use WPF key names: "PageUp", "PageDown", "Ctrl+PageUp", "Apps".**
(Core/EditorKeys.cs:87-88, 103-104, 107; Core/EditorKeys.cs:151 prints `row.Keys` as is; shown in tooltips, the shortcuts window and
guide.md:398-425.) Fix: show "Page Up", "Page Down", "Menu key" in captions. Size S.

**A26. Low | wording | right-click menu words do not match.**
"Add" holds "Remove dot", "Untie", "Remove tuplet" (Core/EditorMenu.cs:104-109); the menu says "Tuplet" while the key and toolbar say
"Triplet" (EditorKeys.cs:73, EditorViewModel.cs:71); "Add > Time" vs the panel's "Time signature"; "Add > Time/Key/Tempo/Repeat" only open
a box (EditorMenu.cs:126-129); "Insert bar" inserts before the cursor's bar (EditorMenu.cs:122). Fix: submenu "Note" (or "Change"), "Triplet",
"Time signature...", "Key signature...", "Tempo...", "Repeat...", "Insert bar before". Size S.

**A27. Low | wording | undo tooltips show code words.**
"Undo Spell note on string 3: ForceSharp" (Core/PitchCommands.cs:149 prints the enum), "Insert 1 bar(s)" (Core/BarCommands.cs:122),
"Set 1 dot(s)" (Core/RhythmCommands.cs:211), "Set length 1/4", "Make rest 1/4", "Insert beat 1/8" (RhythmCommands.cs:142, 197, 255;
Core/NoteEntry.cs:65), "Make 3 in 2 tuplet" (RhythmCommands.cs:481). Fix: plain words: "Write as sharp", "Insert 1 bar", "Add dot",
"Quarter note", "Quarter rest", "Insert quarter rest", "Make triplet". Size S.

**A28. Low | notice | tempo refusal says "Type a whole number." but tempos take decimals** (Core/EditorSidePanel.cs:41, 286-289 vs
Core/BarCommands.cs:584-587). Fix: "Type a tempo in beats per minute, for example 120 or 92.5." Size S.

**A29. Low | wording, consistency | "End of the song" (Ctrl+End) goes to the last beat; the toolbar's "Last bar" goes to the start of the last bar.**
(Core/EditorKeys.cs:86, Core/EditorCursor.cs:186, Core/EditorTransport.cs:182-184.) To add notes after the end the user needs Ctrl+End
then Right. Fix: words "Last note of the song"; make Last bar and Ctrl+End agree or name them differently. Size S.

**A30. Low | bar menu | "Add > Ending" always sets a 1st ending and is not a toggle.** Tie/Dot/Tuplet show "Untie"/"Remove ..." but
Ending stays "Ending" on a bar that has one (Core/EditorMenu.cs:130); `EndingCommand` with passes 0 removes it (Core/BarCommands.cs:751).
Fix: show "Remove ending" when the bar has one. Size S.

**A31. Low | notice | a refusal sentence stays on screen after a mouse click; it is not announced.** `ClickAt` never clears `Message`
(App/ViewModels/EditorViewModel.cs:260-288); the text has no live setting (App/EditorView.xaml:318, the save notice has one at 289).
Fix: clear Message on click; add `AutomationProperties.LiveSetting="Polite"`. Size S.

**A32. Low | status line | "Beat n" counts quarter notes in every time signature** (Core/EditorToolbar.cs:135), so 6/8 shows beats 1-3
for six eighths. Fix: count by the time signature's beat unit. Size S.

**A33. Low | notice | digits on a piano or other track without strings say "Notes can only be placed on a track with strings."**
(Core/NoteCommands.cs:30.) Fix: "This track has no strings: type a letter A to G, or press Tab to type on the staff." Size S.

**A34. Low | focus | Enter in a side-panel box keeps the keyboard there and Esc does nothing** (App/EditorView.xaml.cs:168-176; no Escape
handling in EditorView). Fix: Esc (and Enter after a change, optional) returns focus to the music area. Size S.

**A35. Low | keys | Shift+Tab is not an editor key, so in the music it moves focus out instead of switching staff** (Core/EditorKeys.cs:126
needs Shift to match for named keys; row :82 has no Shift). Fix: treat Shift+Tab like Tab inside the music area. Size S.

**A36. Low | menu key | at the song end the menu key opens the menu at the music area's top-left corner** (App/ViewModels/EditorViewModel.cs:513-514
falls back to 0,0 when no cursor shape exists, see A4). Fix: place it at the end-of-song cursor once A4 draws one. Size S.

**A37. Low | wording | two different "Rename": the track menu's Rename renames the track (Core/EditorMenu.cs:146), F2 renames the file**
(Core/EditorKeys.cs:106). Fix: "Rename track..." and "Rename file... F2". Size S.

**A38. Low | shortcuts list | key groups: Ctrl+O, Ctrl+S, F2 are under "Edit", F8 under "Move"** (Core/EditorKeys.cs:99-100, 105-106).
Fix: a "File" group for Open, Save, Rename; F8 under a "Check" group. Size S.

## 3. Not findings, noted (missing features, excluded by the owner rule)

Code exists in Core but no key, button or menu reaches it, so the user does not have the feature:
- Typing a string number for staff entry (NOT-005): `NoteEntry.TypeString` (Core/NoteEntry.cs:380) has no caller.
- Rhythm mode, length first then pitches (NOT-008): `NoteEntry.SetRhythmMode` (Core/NoteEntry.cs:414) has no caller.
- Fill a short bar with rests: `NoteEntry.FillBar` / `FillBarCommand` (Core/NoteEntry.cs:438, 247) has no caller; red bar marks only show a tooltip.
- Delete and close the gap (EDT-012): `DeleteBeatsCommand.CloseGap` (Core/RhythmCommands.cs:342) has no caller.
- Clear bars (whole-bar rest): `ClearBarsCommand` (Core/RhythmCommands.cs:289) has no caller.
- Double / halve lengths of a selection: `ScaleLengthsCommand` (Core/RhythmCommands.cs:223) has no caller.
- Transpose a selection by semitones / octave (EDT-010): `TransposeSelectionCommand` (Core/PitchCommands.cs:219) has no caller.
- Move a note one string up/down keeping the sound: `MoveToStringCommand` (Core/PitchCommands.cs:167) has no caller (the side panel String box does it by number).
- Raise / lower a note by frets: `MoveNoteCommand.ByFrets` (Core/NoteCommands.cs:196) has no caller.
- Add a note to a chord: `AddChordNoteCommand` (Core/NoteCommands.cs:248) has no caller (see A6 for the destructive side).
- Remove a time or key signature change: `TimeSignatureCommand.Remove`, `KeySignatureCommand.Remove` (Core/BarCommands.cs:336, 509) have no caller.
- Delete empty bars at the end: `TrimEmptyEndCommand` (Core/BarCommands.cs:273) has no caller.
- Staff written at the capo: `SetNotationAtCapoCommand` (Core/TuningCommands.cs:230) has no caller.
- Add a track to an open song: `AddTrackCommand` is used only when making a new song (Core/EditorSongs.cs:40).
- Select a whole track / box by rectangle: `Selection.SelectTrack`, `SelectRectangle` (Core/Selection.cs:152, 91) have no caller.
- Cursor by line: `EditorCursor.NextLine`/`PreviousLine` (Core/EditorCursor.cs:127, 137) have no caller (next/previous track: see A3, it is a finding because the track switch exists and is broken).
- Repeat count (always 2, Core/EditorSidePanel.cs:38), 2nd and later endings (always 1, Core/EditorMenu.cs:130), deleting several bars at once (Bar menu deletes one bar).
- Bends, slides, hammer-ons, palm mute and other techniques, dynamics, second voice entry, lyrics, chord names, sections, copy to the Windows clipboard, MIDI input, fretboard view: not in the Editor.

## 4. Summary

91 actions in the matrix. Findings: 38 (High 6, Medium 13, Low 19).


## Appendix B: live walk

# SS-AUD-ED walk B: ScoreShaper 2.0.0 Editor, live, as a Guitar Pro 8 user

Status: DONE (2026-12-08, about 12:45-13:55, two app sessions on the hidden desktop).

Setup: release build `release/out/ScoreShaper-2.0.0-win-x64/ScoreShaper-2.0.0/ScoreShaper.exe` (app commit eba078c) on the
hidden desktop (`run-on-desktop.ps1` + `scripts/walk-server.ps1`, which runs command files and keeps the app open).
Input only by posted key/mouse messages (Ctrl/Shift held through the app thread's own key state, AttachThreadInput +
SetKeyboardState, never SendInput) and UI Automation. Settings backed up and restored with a hash check (see "Run notes").
"Hear notes as I enter them" off for the whole walk (no sound). Frames in `frames\`, command results in `scripts\results\`.

Songs (copies in `ss-aud-ed\songs`): the owner's `Desktop\New folder\Input` was gone when the walk started (moved or
deleted at 12:44 the same day; a second copy under `Desktop\Apps\ScoreShaper-1.2.0-win-x64\input` vanished minutes later),
so the walk uses generated songs: `Walk Test.gp` (2 tracks, 16 bars: chords, 2-digit frets, dots, triplets, rests,
16ths, repeat, tempo change, 3/4, key change; bar 5 is short on purpose and shows red), `Tie Test.gp` (24 bars of ties),
`Silent Play.gp` (32 bars of rests, for playback), `Test Track 01-03.gp` (80 bars, guitar/bass/drums, the store demo
songs), `Multi.gp`; plus a new song made in the app (`saved\Audit New.gp`, `saved\Audit New copy.mid`).

Counts: High 1, Medium 9, Low 15 (25 findings).

## Findings

### B1 High: typing a fret replaces the whole beat (chord notes are lost) and jumps to the next beat
- Area: note entry (tab), keyboard.
- Steps: open Walk Test, cursor on bar 1 beat 1 (single note 3 on string 6), Up to string 5, type 7.
- Guitar Pro user expects: string 5 gets fret 7 and string 6 keeps its 3 (a two-note chord); the cursor stays on the beat. This is how every chord and double stop is typed and how one note of a chord is changed.
- Now: the 3 on string 6 is gone, the beat holds only 7 on string 5, and the cursor has moved to beat 2 (frame a06-chord-typed.png; status "String 5, fret 7"). Typing 5 / 12 / 2 / 5 on string 6 across bar 1 turned beats 3 and 4 (notes on string 5) into string-6 notes (a05-frets.png). So with the keyboard a chord cannot be built or edited, and a correction overwrites neighbours' notes in the same beat. `AddChordNoteCommand` exists in Core but nothing calls it.
- Fix: in overwrite mode a typed fret sets (or adds) only the note on the cursor's string and keeps the beat's other notes and its length; do not move the cursor after a fret (Guitar Pro moves only with the arrows). Keep the current "replace and move on" only for typing past the song end/in an empty beat if wanted.
- Size: M.

### B2 Medium: after typing through quarter notes, typing on an existing eighth note is refused ("Bar 2 is full: shorten a note first.")
- Area: note entry.
- Steps: bar 1 is quarters, bar 2 eighths. Type 5, 1+2, 2, 5 from bar 1 beat 1 (the cursor walks into bar 2 beat 1), then type 3 on the eighth note fret 0.
- Expects: the eighth note's fret changes to 3 (fret typing never touches the rhythm in Guitar Pro).
- Now: refused with "Bar 2 is full: shorten a note first." because the entry length is still the quarter from bar 1 (a05-frets.png, message in red over the music). Clicking the eighth note first makes the same typing work.
- Fix: a typed fret on an existing note keeps that note's length; the entry length applies only to empty beats/new beats.
- Size: S (part of the B1 fix).

### B3 Medium: PageDown and Ctrl+PageDown do nothing (key name mismatch)
- Area: keyboard navigation.
- Steps: cursor in bar 1, press Ctrl+PageDown (Forward one bar) or PageDown (Page down).
- Expects: next bar / next page (both are in the shortcuts list).
- Now: the cursor stays in bar 1 (status "Bar 1 of 16" after two presses, 011-ctrlpgdn result); Ctrl+PageUp and PageUp work. WPF reports Key.PageDown as the name "Next" (checked: `[System.Windows.Input.Key]::PageDown.ToString()` = "Next"), and `EditorKeys` looks up "PageDown", so the row never matches. The same lookup feeds the overview strip.
- Fix: in `EditorKeys.Normalize` map "Next" to "PageDown" (and "Prior" to "PageUp" for safety); add a test that feeds `Key.PageDown.ToString()`.
- Size: S.

### B4 Medium: clicking a toolbar or side-panel button takes the keyboard away from the music
- Area: keyboard/mouse mix.
- Steps: cursor in the music, click "Next bar" (toolbar or side panel) or a length button (1/8), then type a fret, an arrow or Ctrl+Z.
- Expects (Guitar Pro): the toolbar acts on the score and the keys keep working on the score.
- Now: after the button the keys did nothing (Ctrl+Z, Right, digits all ignored, 012-eighth result) until the music was clicked again; the WPF buttons (`ToolbarChoiceTemplate`, transport buttons, side-panel Previous/Next bar) are focusable, so a mouse click moves the keyboard focus to the button (then Space presses that button again, arrows walk the toolbar).
- Fix: make the editor toolbar/side-panel command buttons `Focusable="False"` (keyboard users still have the keys and F6), or return focus to `MusicArea` after each toolbar command.
- Size: S.

### B5 Medium: making a note longer, or dotting it, in a full bar is refused
- Area: durations.
- Steps: bar 1 beat 1 (quarter, full 4/4 bar): press "-" (becomes an eighth plus an eighth rest), then "+"; or press "." on a quarter in a full bar.
- Expects (Guitar Pro): the length changes; the bar may become too long and is flagged, or the following rest is used up. "-" then "+" gives the original note back.
- Now: "+" is refused with "Bar 1 is full: shorten a note first." even though the time comes from the rest "-" just made; "." is refused the same way (022-lengths result). The user must delete the next note/rest first, then dot. Undo works.
- Fix: a longer length (or a dot) may use up following rests in the bar; only refuse when real notes would be overwritten (or allow an overfull bar with the red mark that already exists).
- Size: M.

### B6 Low: Tie (L) on a note whose fret differs from the note before is refused and the cursor jumps
- Area: ties.
- Steps: bar 1 beat 1, press L.
- Expects (Guitar Pro): L ties the note to the previous one and copies the previous fret/string.
- Now: the cursor moves to beat 2 and the message says "A tied note needs the same string and fret as the note before it." (022-lengths result).
- Fix: when tying, set the tied note to the previous note's string and fret instead of refusing; do not move the cursor.
- Size: S.

### B7 Medium: Insert mode refuses in any song with a later triplet, tie or second voice
- Area: insert mode.
- Steps: Walk Test bar 2, press Insert (status "Insert mode"), type 5.
- Expects: the music after the cursor moves on, as in Guitar Pro.
- Now: "Insert mode cannot push tuplets, tied notes or a second voice here: switch it off." (015-eighth2 result). Walk Test has triplets in bar 6; most real songs have ties or triplets, so Insert mode is close to unusable.
- Fix: let the push carry tuplet groups and ties (move whole groups) or limit the push to the current bar plus following empty space.
- Size: L.

### B8 Low: "Go to" (Ctrl+G) asks a page number in the page view
- Area: navigation.
- Steps: page view, Ctrl+G.
- Expects: a bar number (Guitar Pro users think in bars).
- Now: "Page number", "Write a page number from 1 to 2." (007-goto result); bar numbers work only in the one-line view.
- Fix: accept a bar number in both views (or "p2" for a page).
- Size: S.

### B9 Low: instrument shows "Sound 29" instead of the instrument name
- Area: side panel, Track.
- Steps: open Walk Test (lead track is MIDI program 29, Overdriven Guitar).
- Expects: "Overdriven Guitar" (Guitar Pro shows the sound's name).
- Now: Instrument box reads "Sound 29" (a02-walk-opened.png); the list offers only the new-song instruments.
- Fix: name every General MIDI program in the list (128 names), keep the short list on top.
- Size: S.

### B10 Low: the Active track list items have no name for screen readers
- Area: accessibility, Tracks pop-up.
- Now: every item of "Active track" and every track row reads "GuitarProWizard.App.ViewModels.TrackChoice" in UI Automation (019-tracks2 result).
- Fix: `AutomationProperties.Name="{Binding Name}"` on the item container (or `ToString()` on TrackChoice).
- Size: S.

### B11 Low: the page view re-lays the lines while scrolling
- Area: view.
- Now: after the cursor moved, the first line started at bar 2 instead of bar 1 and the whole page reflowed (bars 2-6 on line 1 instead of 1-5; a10-now.png vs a02-walk-opened.png). A Guitar Pro user keeps their place by the line layout.
- Fix: keep line breaks fixed for the song (page layout) and scroll by line.
- Size: M.

### B12 Low: two first-run tips in a row cover the files panel
- Area: first visit to the Editor.
- Now: after "Got it" on the first tip, a second tip "Notes from a sound file" covers the song list (a01-editor-empty.png).
- Fix: show the second tip on the Audio rail item only when the user goes there, or one tip per visit.
- Size: S.

### B13 Medium: a click on the tempo mark or the time signature does not open its field
- Area: marks, mouse.
- Steps: Walk Test, click on the "♩ = 120" mark above bar 1 (the note glyph and the number), or on the 4/4 of bar 1, then type 140 Enter / 3/4 Enter.
- Expects: the tempo (time signature) box opens with the keyboard in it, as the Editor's own tooltip/guide promises ("a tempo, signature, capo or repeat mark opens its field"), like a double-click on a mark in Guitar Pro.
- Now: the click puts the cursor on the staff of bar 1 ("Typing goes to the staff") and the typed digits become notes (fret 14 and 0 on string 6, e04-tempo-crop.png). A grid of 30 clicks over and around the tempo mark with the side panel hidden never showed the panel (041-markgrid: only the corner point 120,4 of the music, far from the drawn mark). The marks' hit boxes do not sit where the marks are drawn.
- Fix: take the field boxes from the same coordinates the marks are drawn with (check the line offset/scale in `HitTest.FindField` vs `EditorScreen.FieldAt`), and add a live test that clicks the drawn tempo and 4/4 marks.
- Size: S-M.

### B14 Low: digits typed while "Typing goes to the staff" still enter tab frets
- Area: note entry, staff.
- Steps: click above the staff (typing switches to Staff), type 1 4 0.
- Now: fret 14 and fret 0 on string 6 (e04-tempo-crop.png). Letters A-G are the staff keys; digits silently write tab frets on the cursor's string.
- Expects: either the digits are refused on the staff with a sentence, or the status line says digits go to string N.
- Fix: in staff mode refuse digits ("Type A-G on the staff, or press Tab for the tab") or switch to Tab first.
- Size: S.

### B15 Low: tuning window "add or remove strings at" box cuts its text ("Low enc")
- Area: tuning window.
- Now: the drop-down shows "Low enc" (e07-tuning-window.png).
- Fix: widen the box (MinWidth ~110) or use "Low"/"High".
- Size: S.

### B16 Medium (needs code check): an extra "f" dynamic appears in bar 2 after edits and Undo
- Area: undo.
- Steps: in Walk Test bar 2 (lead), on the second eighth: R then Ctrl+Z, T then Ctrl+Z, "-" then Ctrl+Z (all undo counts back to 0, no unsaved dot).
- Expects: the song is exactly as opened.
- Now: a forte mark "f" shows under bar 2 beat 1 of the lead track (and earlier of the bass) and stays after a full redraw (zoom out/in) (c12-note-menu.png, c13-after-zoom-crop.png; not in a02-walk-opened.png). Nothing in `Core/Editing` copies `Dynamics`, so a beat rebuilt by a rest/length command probably gets alphaTab's default dynamic and Undo brings back a beat without the original value.
- Fix: keep `Beat.Dynamics` (and other beat properties) in the rest/length/undo snapshots; add a round-trip test (edit + undo = identical GP bytes).
- Size: M.

### B17 Low: the keyboard cannot reach Insert bar / Delete bar on a rest or an empty bar
- Area: bars, keyboard parity.
- Steps: cursor on a rest (or any beat of an empty bar), press the menu key (or Shift+F10).
- Expects: the bar commands (Guitar Pro: Ctrl+Insert / Ctrl+Delete, or the bar menu).
- Now: the menu key opens the note menu (Cut/Copy/Paste/Delete/Add) there; the bar menu (Insert bar, Delete bar, Select bar, Add Time/Key/Tempo/Repeat/Ending) opens only on an empty string of a beat that has notes (029-barmenu result; `EditorMenu.TargetAtCursor`). With the mouse a right-click on the rest opens the bar menu, so mouse and keyboard differ.
- Fix: put Insert bar / Delete bar (and Select bar) into the note menu too, or give them keys (Ctrl+Insert / Ctrl+Delete as in Guitar Pro).
- Size: S.

### B18 Medium: quick single-digit melody typing merges two frets into one
- Area: note entry, two-digit frets.
- Steps: new song (or any empty bar), type 0, 2, 3, 5, 7 one key about every 0.6 s (a normal pace for a melody).
- Expects (Guitar Pro): five notes 0 2 3 5 7. Guitar Pro also joins two digits, but only while the cursor is still on the note (it does not move on after a fret), so it never joins digits meant for two notes.
- Now: four notes "0 23 5 7" (frame g03-typed.png, then saved as `saved\Audit New.gp`, h01-after-save.png shows the 23). The app moves on after "2", and "3" within 1 s takes the move back and makes fret 23.
- Fix: comes with B1: stay on the beat after a fret (two digits join; Right moves on). If the move-on stays, join a second digit only while the first is under 3 (no fret above 24 exists) and the time since it is short, and show the waiting state in the status line.
- Size: S (M together with B1).

### B19 Medium: a time signature cannot be changed on a bar that has notes
- Area: bar marks, side panel and mark click.
- Steps: Walk Test bar 1 (four quarters, 4/4), side panel Time signature: type 3/4, Enter.
- Expects (Guitar Pro): the bar becomes 3/4; the bar that now has too much music is shown as wrong (red) for the user to fix, or the notes flow on.
- Now: refused: "Bar 1 holds 4 beats: shorten it first." (scripts\results\104-panel.txt). The user has to delete a beat in every bar first. The app already shows wrong-length bars in red (bar 5 of Walk Test), so it could allow it.
- Fix: allow the change and mark the over-long bars (the existing red mark), with one undo step for the whole change.
- Size: M.

### B20 Low: at 1366x768 the side panel cuts its texts and the music shows about one line
- Area: window size.
- Steps: window 1366x768 (light or dark), open Walk Test or Test Track 01.
- Now: Tuning reads "Stan..." (Standard), the side panel's Previous bar/Next bar buttons sit on the bottom edge, the toolbar takes three rows and only one system of music is visible (m02-light-1366-wheel.png, f03-dark-1366-walk.png). Guitar Pro at that size shows two to three systems.
- Fix: let the tuning text wrap or use a tooltip with the full name; at this width start with the side panel floating (as the files panel already does) so the music gets the width.
- Size: S.

### B21 Low: the track name on the left of the system is cut ("Lead Guita")
- Area: score view.
- Steps: open Walk Test or Test Track 01 at any size.
- Now: the vertical name at the start of the line reads "Lead Guita" (frames/a02-walk-opened-crop.png, m02-light-1366-wheel.png).
- Fix: give the name its full height, or shorten long names with "..." on purpose.
- Size: S.

### B22 Low: Key and Repeat lists save an undo step for every arrow press
- Area: side panel.
- Steps: side panel, focus Key, press Down three times to go from C/Am to A/F#m.
- Expects: one change (one undo step) when the choice is made.
- Now: every Down press commits a key change at once (one Down = one more undo step and a new key, scripts\results\105-capo.txt), so walking through the list leaves several undo steps and redraws; Repeat works the same way (f06-key-repeat.png).
- Fix: commit on drop-down close / Enter / focus leave, not on each selection change from the keyboard.
- Size: S.

### B23 Low: Delete track runs at once, with no question
- Area: tracks.
- Steps: Tracks overview, right-click the Bass row (or F6 then the menu key), Delete track.
- Now: the track is gone at once (scripts\results\108-rename.txt, f10-track-deleted.png). Undo brings it back.
- Expects (Guitar Pro): a short "Delete the track Bass?" question, because a whole track is a big loss.
- Fix: ask once ("Delete the track Bass? Undo also brings it back.") or show the undo hint in the notice line.
- Size: S.

### B24 Low: Undo and Redo do not bring the cursor to the changed place
- Area: undo.
- Steps: bar 2 beat 1, press R (rest; the cursor moves on), then Ctrl+Z.
- Expects (Guitar Pro): the cursor goes back to the restored beat, so the user sees what was undone.
- Now: the note comes back but the cursor stays on beat 2 (a15-after-R-undo.png); after undo in another bar or page the change is out of view.
- Fix: store the cursor position with each undo step and put the cursor there on Undo/Redo, scrolling it into view.
- Size: S.

### B25 Low: a playback failure shows a bare Windows code
- Area: playback.
- Steps: (hidden desktop) Silent Play.gp, Space.
- Now: "This part cannot be played: 0xC00D11B1" in red over the music (i05-play-3s.png). Space again, Shift+Space and the Stop button did not clear it.
- Expects: a plain sentence that says what to do ("Windows could not play the sound. Check the sound output and press Play again.").
- Fix: in `PartPlayer` map the MediaFailed error to the plain sentence (the code can go into the problem log), and clear the line on Stop.
- Size: S.

## Not findings, noted (missing features or design choices, owner rule: never a finding)

- No key for New song (Guitar Pro Ctrl+N); keyboard path is F6 to the files panel, Tab to "+", Enter.
- No keys for Save as / Save a copy (Guitar Pro Ctrl+Shift+S); only More (...) menu, reachable by Tab.
- No key to add a note to a chord without replacing the beat (Guitar Pro: type on another string, see B1); `AddChordNoteCommand` exists unused.
- No Ctrl+Insert / Ctrl+Delete for bars (bar menu only; see B17 for the keyboard gap that does exist).
- No Add track in the editor (tracks can be renamed, hidden, moved, re-tuned, deleted).
- No zoom keys (Ctrl+wheel and the -/+ buttons only).
- No count-in or metronome in the editor's Play.
- At 1366 wide the files panel starts hidden behind the folder button and closes after a song opens (by design, `EditorView.xaml.cs` KeepOrRestoreShown).
- Tracks pop-up does not let the last shown track be hidden (guard, fine).
- Opening another song with unsaved changes asks Save / Don't save / Cancel (as Guitar Pro).

## Keyboard and mouse: done only one way in the walk

| Operation | Keyboard | Mouse | Note |
|---|---|---|---|
| Next bar / page | Ctrl+PageDown, PageDown broken (B3); Right works | buttons, click | keyboard partly broken |
| Tempo / time signature / key / repeat | side panel by Tab | mark click broken (B13); side panel works | mouse partly broken |
| Insert / delete bar | menu key only where the bar menu appears (B17) | bar right-click menu | keyboard partly |
| Show / hide a track | F6, Tab to Tracks, Space, Tab, Space | Tracks pop-up check boxes | both |
| New song | F6, Tab to "+" (no direct key) | "+" button | both, keyboard long |
| Save as / save a copy (MIDI) | Tab to More, Enter, arrows | More menu | both |
| Rename song | F2 | More, Rename... | both |
| Tie | L | toolbar tie button | both |
| Insert mode | Insert | none seen (status line text only) | keyboard only |
| Zoom | none | Ctrl+wheel, -/+ buttons | mouse only (missing key, not a finding) |
| Wheel scroll | arrows, PageUp | wheel (not verifiable here, see Run notes) | |

## Walk log (keys/clicks per step vs Guitar Pro 8)

| Step | ScoreShaper 2.0.0 | Guitar Pro 8 | Result |
|---|---|---|---|
| Open a song from the files panel | double-click row (1 action); Ctrl+O opens the Windows dialog | same (browser / Ctrl+O) | fine; at 1366 one more click (folder button) |
| Move beats / strings / bars | arrows, Home/End, Ctrl+Home/End, Ctrl+PageUp work; PageDown, Ctrl+PageDown dead | same keys | B3 |
| Type frets, two-digit frets | 1 key per digit, 2-digit within 1 s works | same | B1, B2, B18 |
| Change a fret in a chord | impossible by keys (beat replaced) | 1 key | B1 |
| Durations - + . T R | 1 key each; + and . refused in full bars | 1 key each | B5, B6 |
| Select one / several beats, delete | Shift+arrows, drag, Ctrl+click, Ctrl+A, Delete: all fine | same | fine |
| Copy / paste | Ctrl+C / Ctrl+V fine | same | fine |
| Undo / redo | Ctrl+Z / Ctrl+Y fine (cursor stays) | same | B16, B24 |
| Add / remove bars | right-click, Insert bar / Delete bar (2 clicks) | Ctrl+Insert / Ctrl+Delete (1 key) | B17 |
| Tracks: show, choose, rename, delete | Tracks pop-up (2 clicks); track menu (right-click, 2 clicks); rename F2-like box + Enter | track panel | B10, B23 |
| Tempo | side panel: Tab to Tempo, type, Enter (works); mark click does not open it | double-click mark, dialog | B13 |
| Time signature | side panel works only on a bar that fits | Ctrl+T dialog | B13, B19 |
| Key | side panel list (works, one undo step per arrow) | dialog | B22 |
| Capo | side panel; asks "8 notes cannot keep their sound. Keep the frets instead?" | track dialog | fine |
| Tuning | Change... window, keyboard works, one undo step | tuning dialog | B15 |
| Repeat marks | side panel Repeat list (works) | toolbar buttons | B22 |
| New song | "+" then a dialog (Title, Instrument, Key, Time, Tempo, Create): 2 clicks + typing | Ctrl+N + wizard | fine |
| Save (new song) | Ctrl+S or Save opens Windows "Save as" in the songs folder; notice "Saved Audit New.gp." | same | fine |
| Save a copy as MIDI | More, Save a copy..., name ending .mid (or type list), Save: 3 clicks + name; valid MIDI (MThd, 189 bytes); notice "Saved a copy as Audit New copy.mid." | File, Export, MIDI | fine |
| Rename song | F2, type, Enter (renamed in folder, and back) | n/a | fine |
| Playback start/stop, follow | Space / Shift+Space / Play / Stop accepted; Windows refused to play on the hidden desktop | Space | B25; follow not verifiable |
| 1366x768 and 1920x1080, light and dark | all readable; 1366 cramped | | B20, B21 |

## Run notes

- Ctrl+S on the new song did open the Windows "Save as" dialog (found as a second dialog under the main window); the first try looked like nothing happened only because the dialog is not a separate top-level window in UI Automation.
- Playback could not be judged: on the hidden desktop Windows' player refused every MIDI, also one with a note (0xC00D11B1); the release pipeline's playback capture uses the same player, so it may be this session's audio state. The cursor follow and the Follow button are untested. No sound was made.
- Wheel scroll and Ctrl+wheel zoom did nothing with posted wheel messages (also after a fresh start with no menu open); WPF probably needs a real mouse position, so this is a harness limit, not a finding. The known tie crash (SS-ED-TIE-CRASH) was therefore not reached.
- Posted Escape and outside clicks do not close WPF menus on the hidden desktop, so menus stayed on screen in later frames; ignore them.
- Problem logs: none caused by this walk. The 8 logs `%LOCALAPPDATA%\ScoreShaper\logs\problem-2026-12-08_12-18-*.txt` (TieGlyph NullReference, the known tie crash) were there before the walk and were left alone.
- Settings: run 2 restored with matching hashes. Run 1 (12:51-13:20) did not: its restore reported "The restored ScoreShaper settings differ from the backup." `%APPDATA%\ScoreShaper` now holds settings.json/window.json that look like the owner's (Input `Desktop\New folder\Input`, recent Dick Dale Misirlou, theme Windows) and a nested `ScoreShaper\` folder created 13:20 that equals the run-1 backup (the 20 Nov ss-aud2 temp settings). Which of the two is the owner's real state needs a look by the main session; nothing there was deleted.
- No ScoreShaper.exe left running. Songs kept in `ss-aud-ed\songs`; saved files in `ss-aud-ed\saved`.

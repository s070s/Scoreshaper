# Score keys and Guitar Pro 8

The keys of the Editor's score follow Guitar Pro 8 wherever ScoreShaper has the same action. Source: [Guitar Pro 8, Appendix, Keyboard shortcuts](https://www.guitar-pro.com/docs/gp8/appendix/shortcuts) (Windows keys; Guitar Pro does not let you change them).

Rules that win over Guitar Pro (owner decisions):

- **Delete** deletes and **Backspace** does nothing.
- **Insert a bar before** stays **Ctrl+Insert** and **Insert bars after** stays **Alt+Insert**.
- The active voice stays on **Ctrl+Alt+1** to **Ctrl+Alt+4**. Guitar Pro's **Ctrl+1** to **Ctrl+4** is not added: Ctrl+1 to Ctrl+3 are the main window's Start, Editor and Audio keys, and Ctrl+4 is the Fill rests tool.
- **P** is palm mute, **Ctrl+P** prints, and the Voice menu opens on **Alt+O**.
- The piano roll's keys are not in this table: they stay and work only in the roll.

The letters A to G (the `Letter` action) write notes only on a track without strings, such as a piano; they are not a row of the table below. On a guitar or bass track press **Tab** to go to the staff, move the cursor with **Up** and **Down**, then press **Enter**; or stay on the tab and press a number to write that fret.

Keys that Guitar Pro writes with a symbol (`/`, `[`, `]`, `;`, `:`, `(`, `)`, `!`, `$`, `@`, `&`, `%`, `<`, `>`, `"`) are not bound: WPF reports them as another key on another keyboard layout (a `/` is Shift+7 on some layouts), so a key could mean two things. The two score actions that have such a Guitar Pro key keep their old key: Triplet (Guitar Pro `/`) stays **T**, Repeat of the bar (Guitar Pro `[` and `]`) stays **Ctrl+R**. The dot (Dotting), plus and minus are on every layout and are bound.

The table lists every score action of the Editor's key list (the tools with their own keys, such as Quantize or Palm mute, are not score actions of this list and keep their keys, except New track and Selection to new song, which gave up Ctrl+7 and Ctrl+8). The test `EditorKeysTests` reads the table between the marks and checks each row against the live key list.

One tool takes a Guitar Pro letter too: **B** opens the Bend window (Guitar Pro: Bend). It is a tool, so it is not a row of the table below. In the piano roll **B** stays the Brush tool.

Two tools take new keys: **Shift+Up** is Increase velocity and **Shift+Down** is Decrease velocity (they step by the Velocity step of the Settings page). They are tools, so they are not rows of the table below; they work in the score and in the piano roll.

The keys of tools that do something else in Guitar Pro 8:

<!-- toolkeys:start -->
| Key | ScoreShaper | Guitar Pro 8 |
|---|---|---|
| `Ctrl+4` | Fill with rests | Edit Voice 4 |
| `Ctrl+M` | Tempo | Multivoice edition |
| `Shift+Up` | Increase velocity | Select Beat |
| `Shift+Down` | Decrease velocity | Select Beat |
| `Ctrl+Shift+U` | Retrograde inversion | Arpeggio Up |
| `Ctrl+Shift+V` | Half/double time | Special Paste |
| `Ctrl+Shift+W` | Chord builder | Close All Files |
| `Ctrl+Shift+X` | Harmonize | All-Track Cut |
<!-- toolkeys:end -->

**Tempo** is a tool too: a small window with the tempo number and **Same as the bar before**. Guitar Pro 8 has no key for it (it sets the tempo in Edit Automations, F10, which Windows keeps for its menu), so it keeps its old free key **Ctrl+M**; it is not a row of the table below. **Tempo ramp** and **Tempo changes** have no key.

**MIDI keyboard** (Note menu, step entry from a MIDI keyboard) and **Record** (Play menu, records a take from it) are menu lines with no key: Guitar Pro 8's shortcut list has no key for either, so ScoreShaper binds none and no key conflicts with the table. They are not rows of the table below. The roll's **Keyboard entry** is the same switch as **MIDI keyboard**.

<!-- keys:start -->

| Action | Old key | New key | Guitar Pro 8 | Note |
|---|---|---|---|---|
| `Fret` | `0-9` | `0-9` | Fret numbers (digits) | Same |
| `ActiveVoice` | `Ctrl+Alt+1-4` | `Ctrl+Alt+1-4` | Edit Voice 1-4 (Ctrl+1 to Ctrl+4) | Owner decision wins |
| `EnterNote` | `Enter` | `Enter` | Type Note (Enter) | Same |
| `ShorterNote` | `-` | `+` | Decrease Note Duration (+ and =) | Swapped: Guitar Pro's plus makes the note shorter |
| `LongerNote` | `+` | `-` | Increase Note Duration (- and _) | Swapped: Guitar Pro's minus makes the note longer |
| `Rest` | `R` | `R` | Rest (R) | Same |
| `Dot` | `.` | `.` | Dotting (.) | Same; Shift+. dots too |
| `Triplet` | `T` | `T` | Triplet (/) | Symbol not bound, old key kept; Guitar Pro's T is Text, which ScoreShaper has no key for |
| `Tie` | `L` | `L` | Tie Note (L) | Same |
| `SplitNote` | `S` | `S` | No Guitar Pro equal | Guitar Pro's S is Legato Slide, a technique without a key here |
| `JoinNotes` | `J` | `J` | No Guitar Pro equal | |
| `HalveLengths` | `H` | `H` | No Guitar Pro equal | Guitar Pro's H is Hammer On, a technique without a key here |
| `DoubleLengths` | `Shift+H` | `Shift+H` | No Guitar Pro equal | Guitar Pro's Shift+H is Legato, a technique without a key here |
| `DoubleDot` | `Shift+.` | `Ctrl+.` | Double Dotting (Ctrl+.) | Guitar Pro's key |
| `Quintuplet` | `Shift+5` | `Shift+5` | No Guitar Pro equal | |
| `Sextuplet` | `Shift+6` | `Shift+6` | No Guitar Pro equal | |
| `Septuplet` | `Shift+7` | `Shift+7` | No Guitar Pro equal | |
| `InsertMode` | `Insert` | `Insert` | No Guitar Pro equal | Guitar Pro's Insert is Insert Bar; here Insert bar has the owner's keys |
| `PreviousBeat` | `Left` | `Left` | Previous beat (Left) | Same |
| `NextBeat` | `Right` | `Right` | Next beat (Right) | Same |
| `Up` | `Up` | `Up` | Previous line (Up) | Same |
| `Down` | `Down` | `Down` | Next line (Down) | Same |
| `OctaveUp` | `Ctrl+Up` | `Ctrl+Shift+Up` | No Guitar Pro equal | Lost Ctrl+Up to Previous track; new free key |
| `OctaveDown` | `Ctrl+Down` | `Ctrl+Shift+Down` | No Guitar Pro equal | Lost Ctrl+Down to Next track; new free key |
| `SwitchStaff` | `Tab` or `Shift+Tab` | `Tab` or `Shift+Tab` | Next / Previous staff (Tab / Shift+Tab) | Same |
| `PreviousTrack` | `Ctrl+Shift+Up` | `Ctrl+Up` | Previous Track (Ctrl+Up) | Guitar Pro's key |
| `NextTrack` | `Ctrl+Shift+Down` | `Ctrl+Down` | Next Track (Ctrl+Down) | Guitar Pro's key |
| `BarStart` | `Home` | `Home` | Beginning of bar (Home) | Same |
| `BarEnd` | `End` | `End` | No Guitar Pro equal | Guitar Pro's page lists End for the last bar; kept as end of the bar |
| `SongStart` | `Ctrl+Home` | `Ctrl+Home` | First bar (Ctrl+Home) | Same |
| `SongEnd` | `Ctrl+End` | `Ctrl+End` | Last Bar (Ctrl+End) | Same |
| `PageUp` | `Page Up` | `Page Up` | No Guitar Pro equal | |
| `PageDown` | `Page Down` | `Page Down` | No Guitar Pro equal | |
| `GoToBar` | `Ctrl+G` | `Ctrl+G` | Go To (Ctrl+G) | Same |
| `PreviousSection` | `Ctrl+Alt+Left` | `Ctrl+Alt+Left` | Previous Section (Ctrl+Alt+Left) | Same |
| `NextSection` | `Ctrl+Alt+Right` | `Ctrl+Alt+Right` | Next Section (Ctrl+Alt+Right) | Same |
| `ExtendLeft` | `Shift+Left` | `Shift+Left` | Selection to previous beat (Shift+Left) | Same |
| `ExtendRight` | `Shift+Right` | `Shift+Right` | Selection to next beat (Shift+Right) | Same |
| `SelectAll` | `Ctrl+A` | `Ctrl+A` | Select All (Ctrl+A) | Same |
| `ClearSelection` | `Esc` | `Esc` | No Guitar Pro equal | |
| `SelectionMode` | `F7` | `F7` | No Guitar Pro equal | Guitar Pro's F7 is Score Stylesheet |
| `Undo` | `Ctrl+Z` | `Ctrl+Z` | Undo (Ctrl+Z) | Same |
| `Redo` | `Ctrl+Y` or `Ctrl+Shift+Z` | `Ctrl+Y` or `Ctrl+Shift+Z` | Redo (Ctrl+Y) | Same; Ctrl+Shift+Z is an extra |
| `Copy` | `Ctrl+C` | `Ctrl+C` | Copy (Ctrl+C) | Same |
| `Cut` | `Ctrl+X` | `Ctrl+X` | Cut (Ctrl+X) | Same |
| `Paste` | `Ctrl+V` | `Ctrl+V` | Paste (Ctrl+V) | Same |
| `Delete` | `Delete` | `Delete` | Delete Note (Backspace), Delete the Beats (Shift+Del) | Owner decision wins: Delete deletes, Backspace does nothing |
| `OpenSong` | `Ctrl+O` | `Ctrl+O` | Open File (Ctrl+O) | Same |
| `Save` | `Ctrl+S` | `Ctrl+S` | Save (Ctrl+S) | Same |
| `NewSong` | `Ctrl+N` | `Ctrl+N` | New File (Ctrl+N) | Same |
| `SaveAs` | `Ctrl+Shift+S` | `Ctrl+Shift+S` | Save As (Ctrl+Shift+S) | Same |
| `SaveCopy` | `Ctrl+Shift+C` | `Ctrl+Shift+C` | No Guitar Pro equal | Guitar Pro's Ctrl+Shift+C is All-Track Copy, which ScoreShaper does not have |
| `RenameSong` | `F2` | `F2` | No Guitar Pro equal | Guitar Pro's F2 is Show/Hide Palette |
| `DeleteSong` | `Ctrl+Shift+Delete` | `Ctrl+Shift+Delete` | No Guitar Pro equal | Deletes a file, not music; kept because it asks first |
| `ShowInFolder` | `Ctrl+Shift+E` | `Ctrl+Shift+E` | No Guitar Pro equal | |
| `Print` | `Ctrl+P` | `Ctrl+P` | Print (Ctrl+P) | Same |
| `CloseSong` | `Ctrl+W` | `Ctrl+W` | Close File (Ctrl+W) | Same |
| `SelectBar` | `Ctrl+B` | `Ctrl+B` | No Guitar Pro equal | |
| `InsertBar` | `Ctrl+Insert` | `Ctrl+Insert` | Insert Bar (Ins) | Owner decision wins |
| `InsertBarAfter` | `Alt+Insert` | `Alt+Insert` | Insert Bar (Ins) | Owner decision wins |
| `AddTrack` | `Ctrl+Shift+Insert` | `Ctrl+Shift+Insert` | Add Track (Ctrl+Shift+Ins) | Same |
| `DeleteBar` | `Ctrl+Delete` | `Ctrl+Delete` | Delete Bar (Ctrl+Del) | Same |
| `ClearBar` | `Shift+Delete` | `Shift+Delete` | No Guitar Pro equal | Guitar Pro's Shift+Del is Delete the Beats; Delete deletes here (owner decision) |
| `Ending` | `Ctrl+E` | `Ctrl+E` | No Guitar Pro equal | |
| `TimeSignature` | `Ctrl+M` | `Ctrl+T` | Time Signature (Ctrl+T) | Guitar Pro's key |
| `KeySignature` | `Ctrl+K` | `Ctrl+K` | Key signature (Ctrl+K) | Same |
| `Repeat` | `Ctrl+R` | `Ctrl+R` | Repeat Open / Close ([ / ]) | Symbols not bound, old key kept; Guitar Pro's Ctrl+R is Multirest |
| `SpellSharp` | `Ctrl+Shift+3` | `Ctrl+9` | Sharp (Ctrl+9) | Guitar Pro's key |
| `SpellFlat` | `Ctrl+Shift+B` | `Ctrl+7` | Flat (Ctrl+7) | Guitar Pro's key |
| `SpellNatural` | `Ctrl+Shift+N` | `Ctrl+8` | Natural (Ctrl+8) | Guitar Pro's key |
| `SpellAutomatic` | `Ctrl+Shift+A` | `Ctrl+Shift+A` | No Guitar Pro equal | Guitar Pro's Change Accidental (Ctrl+Alt+8) cycles; this one resets to the key's own spelling |
| `ZoomIn` | `Ctrl+Plus` | `Ctrl+Plus` | Zoom In (Ctrl++) | Same |
| `ZoomOut` | `Ctrl+Minus` | `Ctrl+Minus` | Zoom Out (Ctrl+-) | Same |
| `ToggleLayout` | `Ctrl+L` | `Ctrl+L` | No Guitar Pro equal | |
| `ToggleFiles` | `Ctrl+Shift+F` | `Ctrl+Shift+F` | No Guitar Pro equal | |
| `ToggleDetails` | `Ctrl+Shift+D` | `Ctrl+Shift+D` | No Guitar Pro equal | Guitar Pro's Ctrl+Shift+D is Arpeggio Down, a tool here |
| `ToggleFullScreen` | New action | `Alt+Enter` | Full Screen (F11) | F11 is Count-in here (kept), so Full screen takes the key most Windows programs use for it |
| `Follow` | `Ctrl+J` | `Ctrl+J` | No Guitar Pro equal | |
| `PlayPause` | `Space` | `Space` | Play/Pause (Space) | Same |
| `StopPlay` | `Shift+Space` | `Shift+Space` | No Guitar Pro equal | |
| `PlaySelection` | `Ctrl+Space` | `Ctrl+Space` | No Guitar Pro equal | Guitar Pro's Ctrl+Space is Play From The Beginning, which ScoreShaper does not have |
| `ToggleLoop` | `F4` | `F9` | Toggle Loop (F9) | Guitar Pro's key |
| `ToggleMetronome` | `F12` | `F12` | No Guitar Pro equal | |
| `ToggleCountIn` | `F11` | `F11` | No Guitar Pro equal | Guitar Pro's F11 is Full Screen |
| `SlowerPlay` | `Ctrl+Shift+Page Down` | `Ctrl+Shift+Page Down` | No Guitar Pro equal | Guitar Pro's Relative Speed (Ctrl+F9) is a box, not a step |
| `FasterPlay` | `Ctrl+Shift+Page Up` | `Ctrl+Shift+Page Up` | No Guitar Pro equal | |
| `PreviousBar` | `Ctrl+Page Up` | `Ctrl+Page Up` | No Guitar Pro equal | |
| `NextBar` | `Ctrl+Page Down` | `Ctrl+Page Down` | No Guitar Pro equal | |
| `NextToCheck` | `F8` | `F8` | No Guitar Pro equal | Guitar Pro's F8 is Show/Hide Global View |
| `PreviousToCheck` | `Shift+F8` | `Shift+F8` | No Guitar Pro equal | |
| `KeepUnsure` | `F9` | `Ctrl+F4` | No Guitar Pro equal | Lost F9 to Toggle loop and then F4 to Check bar lengths; new free key |
| `CheckBarLengths` | New action | `F4` | Check bar duration (F4) | Guitar Pro's key: marks the bars that do not fill their time signature with a + or a - and lists them; **Check song…** (Check menu) has no key |
| `DeleteUnsure` | `Shift+F9` | `Shift+F9` | No Guitar Pro equal | |
| `AcceptAllUnsure` | `Ctrl+F9` | `Ctrl+F9` | No Guitar Pro equal | Guitar Pro's Ctrl+F9 is Relative Speed |
| `ContextMenu` | `Menu key` or `Shift+F10` | `Menu key` or `Shift+F10` | No Guitar Pro equal | Windows' own keys |
| `ToggleFretboard` | `Ctrl+9` | `Ctrl+F6` | Show/Hide Instrument View (Ctrl+F6) | Guitar Pro's key |
| `TogglePercussion` | `Ctrl+0` | `Ctrl+0` | No Guitar Pro equal | |
| `ToggleMixer` | New action | `Ctrl+Shift+B` | No Guitar Pro equal | Guitar Pro 8 has no key for its Mixer; the only free Ctrl+Shift letter, and not one of Guitar Pro's keys |
| `SwitchPianoRoll` | `F3` | `F3` | No Guitar Pro equal | Guitar Pro's F3 is Multitrack |
| `FindTool` | `Ctrl+Q` | `Ctrl+Q` | No Guitar Pro equal | |
| `SelectAlternating` | `Ctrl+Shift+L` | `Ctrl+Shift+L` | No Guitar Pro equal | |

<!-- keys:end -->

## Actions that lost their key

| Action | Lost key | Taken by | New free key |
|---|---|---|---|
| Octave up | Ctrl+Up | Previous track (Guitar Pro) | Ctrl+Shift+Up |
| Octave down | Ctrl+Down | Next track (Guitar Pro) | Ctrl+Shift+Down |
| Tempo of the bar | Ctrl+T | Time signature (Guitar Pro) | Ctrl+M |
| Keep note (check) | F9 | Toggle loop (Guitar Pro); then F4, Check bar duration (Guitar Pro) | Ctrl+F4 |
| New track (tool) | Ctrl+7 | Flat (Guitar Pro) | Ctrl+Shift+N |
| Selection to new song (tool) | Ctrl+8 | Natural (Guitar Pro) | Ctrl+Shift+3 |
| Fretboard pane | Ctrl+9 | Sharp (Guitar Pro; the pane is Guitar Pro's Instrument View) | Ctrl+F6 (Guitar Pro's key for it) |

Ctrl+Shift+3 and Ctrl+Shift+N were the old sharp and natural keys; they are free because Sharp and Natural moved to Guitar Pro's keys.

# Owner's Song Editor issues, 2026-12-17

Source: the owner's list `Scoreshaper Issues.txt` (19 items, found while using 2.8.0). Questions page: https://claude.ai/artifact/DmGxiwMpyfzDNuLYU3DVSZ (answers saved there too). Tasks: `SS-ISS` and its subtasks, ordered before Editor stage 4.

Each issue below gives the owner's words, then the settled answers. "Qn.m" is issue n, question m on the page. Answers marked "(my call)" settle a point the owner asked about or left open.

## 1 Loop ignores rests at the end
Owner: "When looping rest notes are not counted. Looping stops at the last written note ignoring rests after."
- Q1.1 Where: Score.
- Q1.2 Which loop: not sure.
- Q1.3 Loop end: at the end of the last selected bar, rests included. Note: with a selection, at the exact end of the selection, rests included.

## 2 Empty space instead of a rest
Owner: "New State apart from written notes,rest notes. The new state is deletion of rest leaving empty space for the bar to be filled"
- Q2.1 Look: nothing drawn in the empty part; the bar number turns red, like an unfinished bar in Guitar Pro.
- Q2.2 Made by: Delete on a rest removes it and leaves empty space (Backspace no longer deletes, see issue 4).
- Q2.3 Typing into empty space: the note goes there with the chosen length; the rest of the space stays empty.
- Q2.4 Save: always filled with rests when saving.
- Q2.5 Voices: all voices.

## 3 Insert bar after
Owner: "Top Bar Menu, no Insert Bar after exists"
- Q3.1 Bars menu, right-click menu and a key. Q3.2 Key: Alt+Insert. Q3.3 A small box asks how many, 1 filled in; Enter accepts.

## 4 Backspace and Delete change rest lengths
Owner: "Backspace,Delete should not change the subdivision of rest notes"
- Q4.1 Seen: deleting a rest changed its length or the rests near it.
- Q4.2 Delete on a note: the note becomes a rest of exactly the same length; nothing next to it changes.
- Q4.3 Other: use only Delete; drop Backspace as a delete key.
- Q4.4 Delete on a rest: removes the rest and leaves empty space (issue 2).

## 5 Changing lengths on a selection
Owner: "Audit and Fixing of bugs for Changing subdivisions on a selection (for example sixteenths to quarters)"
- Q5.1 Seen: not sure, it just looked wrong. Q5.2 Way: the length buttons on the toolbar.
- Q5.3 Longer: later notes move on into the next bars, and bars are added at the end when needed, as in Guitar Pro.
- Q5.4 Shorter: each note keeps its start; the freed time becomes rests.

## 6 Harmonics
Owner: "I cant do Harmonics (Artificial,Pinch,Natural) tried on fret 5 on the fifth string"
- Q6.1 Natural, artificial, pinch. Q6.2 Way: does not remember. Q6.3 A message said no; no mark shown, no harmonic sound.
- Owner 2026-12-17 18:36: fret 5 on string 5 was only an example; harmonics must work overall (every string and fret Guitar Pro allows, every type, every way).

## 7 Typed notes keep the chosen length
Owner: "Input of notes with numbers(tabs) or letters(pitches) keeps the selected subdivision"
- Q7.1 Shorter than the rest under the cursor: the note gets the chosen length; the leftover time stays as rests.
- Q7.2 Longer than the time left in the bar: the note fills the bar and is tied into the next bar.
- Q7.3 New fret on an existing note: its length stays.

## 8 Left arrow into a new bar
Owner: "left arrow on a "new" bar and input of a note glitches,does not show the new bar with the notes"
- Q8.1 How the bar appeared: does not remember. Q8.2 Seen: could not see the new bar with the typed notes. Q8.3 View: not sure.

## 9 Status bar
Owner: "On the display below the Tracks i want to be able to change things where applicable (for example Overwrite Mode or the selected Voice)"
- Q9.1 Changeable: Typing (tab or staff), Mode, Voice, Track, Bar (go to bar). Q9.2 A click opens a short list to pick from.

## 10 Voices
Owner: "Cant find dedicated operations functions for Voices or a way to change voice"
- Q10.1 Looked in: top menus, right-click menu, Tools window, status bar, guide.
- Q10.2 A top Voice menu with every voice action, plus voice buttons 1 to 4 on the toolbar. Q10.3 Keep Ctrl+Alt+1 to 4, shown in the menu.

## 11 Last bar
Owner: "Remove the a song needs at least one bar case.When doing delete bar in the last remaining bar you clear the first bar and keep it"
- Q11.1 Delete bar on the only bar, or on all bars: clears the first bar to one whole-bar rest in every track; time signature, key and tempo stay. Q11.2 No message.

## 12 Guitar Pro keys
Owner: "Ditch Note/Pitch input with Keyboard letters (ABCDEFG) and adjust all keyboard shortcuts for these keys so that they are like in Guitar Pro (example B for Pitch Bend)"
- Q12.1 Every score key that Guitar Pro 8 also has takes Guitar Pro's key; the rest stay where they do not clash.
- Q12.2 Staff entry: Up and Down move the cursor on the staff, Enter or a number writes the note; the on-screen fretboard and keyboard work too. Other: the cursor can also be placed by clicking on the staff. The owner asked whether a click should add a note in Insert mode: (my call) no; a click places the cursor at that line or space, as in Guitar Pro, and a note is written only by a key, so a stray click never adds a note.
- Q12.3 A Guitar Pro key taken by a ScoreShaper action: Guitar Pro's meaning wins; the old action moves to a free key shown in the shortcut list.
- Q12.4 Piano roll keys stay as they are. Q12.5 One key set for everyone.
- Note: key binding in the Editor settings, so users can assign keys themselves.

## 13 Bend graph
Owner: "Include an X/Y graph to be able to adjust the Pitch Bend Curve like in Guitar Pro 8"
- Q13.1 In the Bend window, opened by B, numbers kept under it. Q13.2 Presets: bend, bend and release, release, pre-bend, pre-bend and release, pre-bend and bend.
- Q13.3 Grid like Guitar Pro: up to 3 tones, quarter-tone steps, points snap. Q13.4 The same graph for the whammy bar. Q13.5 Not in the piano roll.
- Note: the curves follow the ones from the tab editor.

## 14 Humanize
Owner: "Humanize Velocity,Note Starts,Note Ends Operation missing especially from Piano Roll"
- Q14.1 One window with three amounts (velocity, starts, ends), each can be 0, in the score and the roll. Q14.2 Velocity in steps, starts and ends in milliseconds.
- Q14.3 Only how it plays; written notes stay on the grid. Q14.4 Nothing selected: a short message, select notes first.

## 15 Shorten or lengthen by
Owner: "Shorten,Lengthen Notes By Operations Missing"
- Q15.1 Two actions, Shorten by and Lengthen by, each with a small window. Q15.2 Grid steps in the roll, note values in the score; milliseconds and percent as extra units.
- Q15.3 The score changes the written note value, normalized to the closest valid note value. Q15.4 Score and piano roll.

## 16 Velocity by
Owner: "Increase,Decrease Velocity By Operation Missing"
- Q16.1 Two quick actions with keys that step without a window, plus the window for a typed amount. Q16.2 Step size configurable. Q16.3 Score and piano roll.

## 17 Piano roll tuplets
Owner: "Piano Roll Tuplets should not be locked to specific notes"
- Q17.1 All three: the grid allows any tuplet for any note value; a single note can have a tuplet length without a whole group; notes drawn on a triplet grid no longer stay stuck as triplets after the grid changes.
- Q17.2 Any n in the time of m.

## 18 Snap all into the scale
Owner: "Make the Off Scale->Snap All into The Scale Button Work"
- Q18.1 Nothing happened; an error came up. Q18.2 Guitar or bass track. Q18.3 Scale from the song's key.

## 19 Pickup in New song
Owner: "On New Song what is Pickup in 1/16 for? Its confusing"
- Q19.1 Remove it from New song; Bars > Pickup bar… stays the place for it.

## Order and release
- QG.1 Before Editor stage 4.
- QG.2 One release when all 19 are done. Other: "One release when everything is done". Asked again 2026-12-17: one release together with Editor stage 4 (2.9.0).
- QG.3 Nothing missing.

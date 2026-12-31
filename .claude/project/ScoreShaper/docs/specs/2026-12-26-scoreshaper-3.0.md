# ScoreShaper 3.0: dashboard, song maps, lanes, Analyzer, Generator, instrument views

Owner decisions of 2026-12-26 (planning session, 30 + 14 + 11 questions answered), 2026-12-27 (section 11, 39 questions answered) and 2026-12-29 (pedal points 7.10, Generate menu, ticks for the maps, shortcuts in section 12; 4 questions answered). Tasks: `SS-30-*` (117 tasks with 548 subtasks `-a`, `-b`, …), after all other work. Everything ships together as version 3.0.

Lines marked **(agent)** were not decided by the owner: they are defaults chosen while planning, and may change when the code or a measurement says so. Everything else is the owner's word.

## 1. Rules for every task

- No new NuGet package without asking. No AI model and no method that must be trained on existing music.
- Never guess in Process: a tied key stays a tie. In the Editor, the Analyzer and the maps a found value is a suggestion, marked unsure when it is.
- Same input and same settings (and seed) give the same result.
- Old songs, presets, settings and saved patterns keep opening. A Process run with an old preset gives the same files as before, except where a measured detection improvement changes them.
- A Guitar Pro or MIDI save that cannot hold something says so once and never drops it silently.
- Long work never blocks the window: progress, Stop, low priority.
- Words: plain, 1-3 musician words for labels, no underlined letters, a help text for every setting.
- The code changes a lot before 3.0 starts (audit fixes, performance reader, SS-3). SS-30-START checks this plan against the code first. Every task has subtasks; the task itself is the closing step that checks them together. A subtask that still turns out over about 300 changed lines is split again. (agent) Class names, file names and number limits in the subtasks are defaults, not the owner's words.

## 2. Dashboard and moving between features

- The side menu goes. The dashboard opens at every start: five tiles in the order Editor, Generator, Analyzer, Process, From Audio, plus the recent songs.
- Top bar: a Home button and a list of the features. Ctrl+1 to Ctrl+5 follow the tile order (agent: the numbers of today move, so the shortcut list and guide say it).
- Start is renamed Process; its Process button keeps its name and its three steps stay. Audio is renamed From Audio.
- Every feature has a **Send to** menu with the other features.
  - To Process: the song is copied into the songs (input) folder; a taken name gets a number; nothing is copied when it is already there.
  - Unsaved Editor changes: it always asks to save first. The Editor's Generate menu does not, because it works on the same open song.
  - From Audio to Process: only when the unsure notes are checked or all accepted.
  - Demo: Send to works only for files that are already saved.

## 3. Song maps

- Lanes for tempo, time signature, sections, scale and chords, on one straight, foldable timeline above the score and the piano roll. One map for the whole song. Changes are set like markers in a music workstation, also in a new song.
- Time signature and section start at a bar line. Tempo, chords and scale can change on any beat. Tempo jumps or slopes.
- Harmony has no octaves. Chord names and Roman numerals are both shown.
- Map chords and the chord names printed above the notes are one thing. A check finds and fixes differences between chord names and notes.
- Found scales and chords are suggestions until accepted, and are printed only then.
- The key signature is the one that fits the notes (E Lydian: five sharps). A scale change inside a bar puts the new key signature at the start of that same bar; with two changes in one bar the last one counts. The scale name is kept as text in the song ("E Lydian" above the bar), a custom scale with its notes, so it travels with the file.
- A scale changed over existing notes: ask each time; on yes, each note goes to the nearest note of the new scale without octave leaps.
- "Follow the maps" is a choice per tool: one tick for each map the tool can use (scale, chords, tempo, time signature, sections); all ticked at first in generators, none elsewhere. A ticked map is always followed fully; there are no degrees (owner 2026-12-29). (agent) A tool that cannot work without the song's own bars or tempo shows no tick for that map.
- Example that must work: E Lydian, 3/4, 140 for 12 bars, then E major, 4/4, 150.

### My scales

Add to today's window: enter a scale by its steps, start from a built-in scale, a listen button, and a My scales line in every scale list.

## 4. Pitch wheel and MIDI CC lanes

- Lanes under the piano roll with their own time grid (16ths, eighths and so on).
- Wheel height snaps to semitones; choices: quarter tones and the notes of the map's scale. Alt moves freely.
- CC values snap to a step of a chosen size.
- Pitch bend range is a setting of each track. Its value configures the synth: the app's own playback, the bend-range message of the MIDI file, and the height of the lane. (Before 3.0 every MIDI save wrote 16.)
- Vibrato: up only, or up and down, with its depth in semitones.

## 5. Analyzer

Every page works on a bar range, a track, a whole song or a folder of songs. **Nothing is analysed until Analyze is pressed.** Pages: Overview, Counts, Harmony, Structure, Similar, Reports.

### 5.1 Note table and store

- Each song is read once into a table with one line per note: pitch, note name without octave, octave, interval to the note before, scale step, chord, length, place in the bar, straight or triplet, loudness, string, fret, technique, track, bar, section, tempo, time signature.
- Built for folders of 100,000 songs or more: results are kept on disk per file. (agent) A changed file is known by size, date and checksum; only new and changed files are read again; a run can be paused, closed and continued; the store lives in the app's local data, shows its size and can be emptied.
- Process uses the same store for what its switched-on options need; that is part of its run, not an extra analysis.

### 5.2 Counts

- One to three rules together. A rule is a property of the note, or of the note before or after ("E2 followed by G2").
- Counted by number of notes or sounding time; shown as quantity, percentage, ratio, per second, per bar.
- Sort by any column, top or bottom N, "only where" filters. A click on a row selects those notes in the Editor.
- Charts: bars (one rule), coloured grid (two), histogram, line along the song.
- Light on the CPU: one pass over the table, only combinations that occur take memory. Target (agent, not measured): a new table within 0.1 s for one song.

### 5.3 Methods: 74 of 89

Statistics (19 of 25):
- Lowest, highest, average, midpoint, median, most common, spread, percentiles: mean, median, mode, variance, standard deviation, percentile
- Shape in words: skewness
- Variety of pitches, rhythms, chords: Shannon entropy
- What comes next and how predictable it is: Markov chain, conditional entropy
- Most frequent runs of 2 to 8 notes or chords: n-gram frequency
- "More often than by chance" column in two- and three-rule tables: mutual information
- Length after which a riff repeats: pitch and rhythm autocorrelation
- How tightly two tracks play together: cross-correlation
- Which properties go together across a folder: Spearman
- Unusual notes, bars, songs: anomaly detection
- Groups of similar songs and riffs: hierarchical clustering
- Inside chord and scale detection: Bayesian probability

Structure (22 of 25):
- Sections: segmentation; intro, verse, chorus, bridge, outro and repeated sections; musical form (A A B A)
- Grid of every bar against every other: section similarity
- Phrases and their lengths: phrase boundary, phrase length
- Each riff, every place it returns and how it changed: motif mapping, repetition with variation, transformation, symmetry, sequence length
- Riff families by melody, rhythm, harmony: three pattern clusterings
- New against repeated material: repetition density, novelty
- Energy curve with its peak: climax estimation

Comparison (20 of 25):
- Notes added, removed, changed: exact event and note-sequence comparison
- Separate scores: interval sequence, pitch class, rhythm, chord sequence, contour, dynamics, cosine similarity
- Quick search: fingerprint, n-gram similarity, Jaccard, nearest neighbour
- Note-by-note matching: local and global alignment, edit distance, Levenshtein
- Drum grids: Hamming
- Map of which songs resemble each other: similarity matrix, similarity-based classification

Reports (13 of 14): single file, batch, dataset statistics, similarity, PDF, CSV metrics, JSON, MIDI details, note-event CSV, chord progression, melody, rhythm patterns, problem list (instead of a quality score).

Left out (15): kurtosis, Pearson, covariance, principal components, k-means, DBSCAN, call-and-response detection, question-and-answer detection, structural coherence score, dynamic time warping, Euclidean, Manhattan, Mahalanobis, earth mover's distance, XML export.

### 5.4 Chords and scales

- ScoreShaper's own method, measured on songs that already carry chord names. A ready-trained model is considered only if the test shows that it is clearly better, and only after asking the owner.
- Found together over the whole song: cut at every beat where the sounding notes change; score every chord and scale for each stretch (longer notes, strong beats and the bass count more, passing notes less); tell scales with the same notes apart by the bass, first and last notes and phrase ends; choose the best path through the song.
- Every scale of the scale list counts, My scales too. Each result shows how sure it is and the next best choices.
- Power chords stay power chords. Drums are left out.
- Published yardstick: 86 % of roots and 70 % of full chord names on 51 rock songs, by a trained method (arXiv 1810.10002). Do not promise more to users than the own measurement shows.

### 5.5 Structure

- A section gets a name (Verse, Chorus) only when the app is sure, otherwise a letter. Every name can be changed.
- Published yardstick for section borders in MIDI: 0.78 for a trained network, 0.46 for an untrained method (arXiv 2509.16566).

### 5.6 Similarity

- Two steps: an index on disk of short runs of intervals and note lengths (rare runs count more) finds candidates; note-by-note alignment (local for riffs, global for songs) scores them. No chance in it.
- One total from melody, rhythm and chords, with each score shown; each part can be switched off or weighted. Contour and loudness are shown as extra scores.
- Another key or tempo is still the same riff; a switch counts them as differences.
- Compared: the whole song, or a group of selected tracks. (agent) In a folder search the group is compared with the tracks of the same kind in each song.
- (agent) Grouping compares only near neighbours from the index, never every pair of a large folder.

### 5.7 Reports

- The user ticks the parts: charts, tables, the most used riffs drawn as notes and tab.
- Print and PDF, CSV, JSON; chords as text, CSV or a chord track; melody and rhythm patterns as Guitar Pro or MIDI files or into the Pattern library.
- No quality number: a list of the problems found with their bars, and how many there are.

### 5.8 Demo

Everything on screen for one song; folders of up to 10 songs; no saved or printed reports.

## 6. What Process gains

- Parts can end at phrase and section borders.
- File names can say Verse or Chorus when the app is sure.
- Near copies are listed in the report. A setting leaves them out from a likeness the user chooses; it is off at first.
- Filters by scale, chord, notes per second, or "songs like this one".
- The key of each section; ties stay ties.
- A list of problems before a run: odd notes, wrong bar lengths, sudden loudness jumps.

## 7. Generator

Own page, on the song open in the Editor or on a new one. Every generator can also be used inside the Editor (owner 2026-12-29, in place of the single Generate entry decided on 12-26): a Generate menu lists them all, each opens in a window over the Editor with the same settings as on the page and writes into the selected bars. (agent) Whole song and Batch write more than the selected bars: their menu lines open the page.

### 7.1 Use

- What: melody, counter-melody, bassline, riff, solo or improvisation, chord progression, arpeggio, ostinato, pedal point, call and response, rhythm only, drum beat, drum fill, arrangement, song section, whole song. One voice or several, any instrument.
- Where: whole song, chosen tracks, bars, beats, selection.
- Main settings: how busy, how high and low, steps or leaps, inside or outside the scale, how much repeats, energy. Everything else is under More settings.
- **No built-in styles.** The user can save styles, from an analysis or from their own settings. Without a style only the settings and the maps decide.
- **Two modes: Single and Batch.** Variations of a MIDI or Guitar Pro file, a track or a selection are an option in both: choose what stays (rhythm, melody shape, chords, bass) and how close; a riff can be moved, stretched, mirrored, reversed.
- (agent) The result plays at once; Again makes another; earlier results stay in a list; bars, rhythm, pitches or single drums can be locked; each result remembers its settings and seed.
- Ostinato, Random pattern, Euclidean, Polymeter, Polyrhythm and Chord progression become choices on this page and in the Editor's Generate menu; patterns saved with them still open. The Pattern library is reachable from the Editor and the Generator. Arpeggio, strum, chord builder, harmonize and humanize stay in the Editor.

### 7.2 Settings and rules

- Most settings are one value, a lowest and highest value, or chances (60 % eighths, 30 % quarters, 10 % sixteenths).
- Amount: number of notes, notes per bar or second, notes at once, rests. Rhythm: lengths, subdivisions, triplets, off-beats, ties over the bar line, accents. Pitch: range, octaves, scale steps, share of chord notes and of chromatic notes. Movement: steps, leaps, largest leap, repeated notes, direction, shape. Repetition: length of the idea, how often it returns, how much it changes. Patterns from the Pattern library with chances. Playing: techniques, highest level 1 to 10, only what hands can play. Performance: all humanizing.
- A rule is a sentence built from lists ("no more than 2 leaps in a row"). **Must** is never broken; if two rules clash the Generator stops and names them. **Prefer** is kept where possible, and the result shows where it was not. A map counts as Must while its tick under Follow the maps is on. Settings and rules can be saved as a preset.

### 7.3 Steps of the engine

1. Read the frame (maps, instrument, other tracks). 2. Plan the shape (repeats, phrases, energy, tension). 3. Rhythm. 4. Pitches: chances for what follows what, under the Must rules. 5. Voice leading: the best path over the whole passage. 6. Improve against the Prefer rules. 7. Humanize. 8. Check every note before writing.

### 7.4 Methods: 117 of 131

- Algorithms (18 of 31): rule-based, constraint satisfaction; Markov, n-gram, Bayesian; stochastic, Poisson, Euclidean (Bjorklund) and hidden-Markov rhythms; L-system, cellular automata; genetic ("more like this one"); simulated annealing; voice-leading optimization; Gaussian and beta timing; Shannon entropy as the setting from predictable to surprising.
- Voice leading and counterpoint (50 of 50): minimum, parsimonious, common-tone and lowest-cost leading; parallel, contrary, oblique; crossing, overlap, range, parallel fifths and octaves; passing, neighbour, suspension, appoggiatura, anticipation, escape notes; tension, resolution, chord function; two, three and four voices; first to fifth species and free counterpoint; canon, imitation, fugue subject and answer, inversion, melodic response. A complete fugue is not promised.
- Form (25 of 25): intro, verse, pre-chorus, chorus, post-chorus, bridge, breakdown, build-up, drop, outro; AABA, ABAB, verse-chorus, twelve-bar blues, binary, ternary, rondo, theme and variation, full song; transitions; density, instrument layers, energy, tension, climax.
- Humanizing (24 of 25): random and Gaussian loudness, phrase shaping, dynamic curve, crescendo, decrescendo, accents; starts, ends, lengths, microtiming, controlled deviation, expressive timing; swing, groove templates; articulation, repeated notes, ghost notes, performance variation; presets by instrument and player; one amount setting.
- Left out (14): LSTM, GRU, LSTM rhythm, GRU rhythm, transformers, variational autoencoders, diffusion (need training); particle swarm; dynamic time warping, k-means, DBSCAN, principal components, mutual information (they analyse, they do not write); humanization quality optimization.

### 7.5 Drums

Each kit piece is generated separately: own method, density, loudness and lock. Hits stay playable by two hands and two feet unless switched off. Fills at section ends or where chosen. Ghost notes are a setting of the snare.

### 7.6 Whole songs

Two steps: first the maps (sections, tempo, scale, chords), which the user can change, then the tracks. A section that returns uses the same music with as much change as set. The energy curve decides how many instruments play and how busy they are.

### 7.7 Batch

- Hundreds or thousands of items. They differ by chance, by any setting with a range, or by every combination of chosen settings (12 keys with 5 tempos: 60 items).
- Files go into the output folder, in a new subfolder.
- Items that are too alike are replaced until the asked number is reached; the user sets how alike is too alike. (agent) If the settings leave too little room, the run stops and says how many it made.
- Target (agent, not measured): 1,000 eight-bar items in about a minute.

### 7.8 Humanizing everywhere

The Generator, the Editor's Humanize tool and Process share one set of settings. It changes how the music plays, not how it is written.

### 7.9 Demo

Single items up to 8 bars and batches of up to 10, all to listen to. Nothing can be saved, no whole songs. (agent) A Demo batch stays in the app and writes no files.

### 7.10 Pedal points

Owner 2026-12-29. Task: `SS-30-GEN-PEDAL`.

- The pedal note is the tonic. Pedal notes and moving notes take turns; each of the two has its own subdivision. (agent) One pedal note, then one moving note, beginning with the pedal note.
- Intervals can be stacked, by steps of the scale or by fixed semitones that may leave the scale (power chords). (agent) Pedal notes and moving notes each have their own stack.
- The result follows the song maps, or the user sets tonic and scale. (agent) The moving notes come from the scale; a setting takes them from the chord of the moment instead.
- The moving notes are set by a start pitch, an end pitch and a direction (ascending or descending). Only pitches that fit are offered: the selected bars and the subdivisions decide how many moving notes there is room for. Example: two bars of 4/4 with eighths for both have room for 8, so in C major from C3 upwards the highest end is C4.
- When the run is shorter than the selection a setting decides: start again (at first), turn around, or hold the last note.

## 8. Demo limits of the rest (agent proposal, the owner asked for a limit for every locked feature)

Process and From Audio: 10 per run. Editor, maps and lanes: usable, but no save or export. Custom scales: no limit.

## 9. Videos

The 33 videos planned for 2.10 are dropped (SS-MED210-SCENES, -RENDER, -UPLOAD deleted). Script and media are made again after 3.0. SS-MED210-OLD (the owner deletes the old videos) stays.

## 10. Sources

- Chord recognition in symbolic music: https://arxiv.org/abs/1810.10002
- Duplicate MIDI songs: https://arxiv.org/abs/2509.16662
- Section borders in symbolic music: https://arxiv.org/abs/2509.16566
- Finite-length Markov processes with constraints (summary read): https://ijcai.org/proceedings/2011/113
- Fux's counterpoint as constraints (summary read): https://jim2023.sciencesconf.org/data/pages/3_2_SPROCKEELS_ET_AL.pdf

## 11. Fretboard, keyboard and drum kit (instrument views)

Owner answers of 2026-12-27. Tasks: `SS-30-INST-*`, before the Demo limits, guide, tests, pictures and release of 3.0. The free Demo gets all of it; saving stays limited as before.

### 11.1 Turning the fretboard and the keyboard

- Quarter turns (0, 90, 180, 270 degrees) and flips: nut left or right, low string at the top or bottom, low keys left or right. Fretboard and keyboard each have their own.
- Each can be shown or hidden alone. Upright ones stand beside the music, left or right as chosen; flat ones stay under it.
- Note names and fret numbers always stand upright. Dragging the edge of the pane changes the size.
- Small buttons on the pane and lines in the View menu; no keys at first, but keys can be set. Everything is remembered once for the whole app.
- The piano roll's own keys stay as they are.

### 11.2 Left-handed players

- One switch for the whole app, in Settings and in the View menu: a mirror picture, for guitars strung for the left hand. Right-handed guitars turned over are not covered.
- Mirrored too: the chord drawings of the Chord box window and the Chord library, and those of sheet and print if the drawing engine allows it. The tab never changes.
- (agent) The switch puts the nut on the right; the flips of 11.1 work from there.

### 11.3 Strings and tunings

- 1 to 12 single strings (before: 3 to 10), everywhere: new songs and tracks, Tuning window, all Editor tools, Retune in Process, opened MIDI, MusicXML and text tab files. A 12-string guitar with pairs stays a 6-string track. Whole semitones only.
- Custom tunings work as before, with the new counts.
- Ready-made: a standard and a drop tuning for guitars of 9 and more and basses of 7 and more strings; common instruments with 1 to 3 strings (diddley bow, dulcimer, cigar box guitar, balalaika).
- What Guitar Pro files and the score drawing hold is not known yet: it is tested first (SS-30-INST-PROBE). When a file type cannot hold a count, the song can still be worked on; saving says so beforehand and offers a type that can.
- (agent) MIDI has no strings: today's choice stays first, more than 8 strings are used only where 8 cannot hold the notes.

### 11.4 Frets

- A number of frets per track, up to 36; 24 where nothing is set. (agent) At least 12. What files keep is tested first; if no file can hold the number, the owner is asked where it goes.
- All frets are drawn equally wide.

### 11.5 Drum kit

- The drum kit takes the place of the drum buttons of the Percussion pane. Seen from above, from the drummer's seat, hi-hat on the left; clean simple shapes in the app's colours, light and dark. Real and virtual drum kits are looked at first (owner); (agent) no picture is copied.
- Pieces: kick, second kick, snare, hi-hat, 6 toms, 2 crashes, ride, china, splash, cowbell.
- Each sound has its own spot on its piece; a right-click lists all sounds of the piece.
- A piece the track lacks is pale; a click adds its sound to the track and puts the hit in.
- Pieces can be hidden and the number of toms and cymbals chosen; places are fixed. The drum kit has its own left-handed switch.
- A click plays the drum and puts the hit in or takes it away, as before; the switch **Only listen** writes nothing.

### 11.6 Grid of other percussion

- Buttons in rows and columns for every other standard percussion sound and those the song adds, in the groups hand drums, metal, wood, shakers, others.
- Beside the kit, below it in a narrow window; it can be folded away.
- The Up and Down keys of a drum track and the rows of the piano roll get all these sounds too.

### 11.7 While the song plays

- Frets, keys, drums and grid buttons light up as their notes are heard, with a switch to turn it off.

## 12. Keyboard shortcuts by category

Owner 2026-12-29. Task: `SS-30-KEYS`, after everything that adds a tool or a menu line, before the Demo limits and the guide.

- Tools of one category get keys that belong together, and the Shortcuts window lists them under the same categories. Before, all tool keys stood under one heading, "Tools", with keys in no order.
- Basic keys that do the same in Guitar Pro stay exactly as they are. (agent) Every other key that is not a tool's key stays too (notes, moving, files, playing, view, piano roll).
- Keys the user has set are kept. (agent) Where a new default is the same as a user's own key, the own key wins.
- (agent) The categories are the groups of the tools in the menus. One press for each key, no two-step keys. No tool that had a key loses it. The guide lists old and new keys.

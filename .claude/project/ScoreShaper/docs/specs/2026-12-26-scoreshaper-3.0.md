# ScoreShaper 3.0: dashboard, song maps, lanes, Analyzer, Generator, instrument views, more features, command line

Owner decisions of 2026-12-26 (planning session, 30 + 14 + 11 questions answered), 2026-12-27 (section 11, 39 questions answered), 2026-12-29 (pedal points 7.10, Generate menu, ticks for the maps, shortcuts in section 12; 4 questions answered), 2026-12-31 (section 13, 21 feature notes, 3 questions answered) and 2027-01-01 (section 14, command line). Tasks: `SS-30-*` (139 tasks with 713 subtasks `-a`, `-b`, …), after all other work. Everything ships together as version 3.0.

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

Process and From Audio: 5 songs in total, together (owner 2027-01-01, `SS-DEMO2`, which comes out before 3.0; it also keeps the catalogue, the riff library across songs and the watch folder for the full version, marks printed sheets and limits Preview to 10 songs). Editor, maps and lanes: usable, but no save or export. Custom scales: no limit.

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

## 13. More features

Owner 2026-12-31: 21 notes, kept word for word in `2026-12-31-feature-notes.md`; 3 questions answered: all of them inside 3.0; the link to a music program is for any program; drills use the player's own rating, the app does not listen. 21 tasks with 142 subtasks, before the shortcuts (section 12), Demo limits and guide.

For all of them:

- What is found is a suggestion and is never called a mistake.
- Every change can be seen or heard before it is written and is one undo step.
- A mark is never told by colour alone.
- What a Guitar Pro or MIDI file cannot hold is kept beside the song, and a save says so (section 1).
- (agent) Each opens from the Tools menu of the Editor, the two generators from the Generate menu and page, the setlist planner from the feature list.

### 13.1 Own harmony rules

Task: `SS-30-GEN-HARMONY`. The user sets own rules for chord progressions in four layers (roots, chord kinds, how a chord is built, how chords follow each other); the Generator writes progressions by them and the map lanes show which chords break them.

Already there or planned: Typed and generated chord progressions, chord functions, Must and Prefer rules (SS-30-GEN-CHORDS, SS-30-GEN-RULES), own scales.

- Allowed roots: any set of scale steps, of intervals from the tonic, or of the 12 notes, also in equal steps (diminished, whole tone); each section can have its own set.
- Chord kinds by degree: every root has its own list of allowed kinds (major, minor, diminished, augmented, sus2, sus4, major 7, minor 7, dominant 7, half-diminished, fully diminished, and kinds the user builds).
- Chord kinds by position: a fixed sequence that repeats whatever the root is (minor, minor, major), a free or weighted chance among allowed kinds, by the chord before, or by the place in the progression.
- Both ways can be on together; the user sets which one wins when they clash.
- Harmony systems are presets the user can change and save: diatonic, chromatic, symmetric, diatonic-symmetric, custom, free.
- How a chord is built: number of notes, intervals, extensions, alterations, allowed inversions, bass note, voicing, octave range, whether chord notes must belong to the scale, whether extensions may leave it.
- How chords follow each other: what may or must follow what, no same root twice in a row, first and last chord, largest and smallest step between roots, parallel moves allowed or not, preferred moves, a chance for each move, how many chords before one returns.
- The four layers work alone and together, both when chords are written and when they are checked.
- Rules have an order of priority, exceptions for named chords, and conditions (the chord before, the section).
- Rules hold for the whole song; a section can replace single ones and inherits the rest.
- Several systems can be used in one song, by section or by group of tracks.
- A whole set of rules is saved, used again and shared as a file.
- When the check is on, chords that break the active rules are marked in the chord lane at once, each with its reason.
- Progressions are written by the active rules, as map chords or as notes.
- A grid shows roots against kinds, and roots against following roots with their chances; it can be edited.
- (agent) Octave range, voicing and inversions count only where chords are written as notes, because the maps hold no octaves.
- (agent) The chord lane keeps one harmony for the whole song; a group of tracks with its own system gets notes, not a second lane.
- (agent) Each layer's rules are Must or Prefer like every Generator rule; an impossible set stops and names the smallest group that clashes.
- (agent) The check marks, it never changes a chord and never calls it wrong.
- (agent) Demo: All rules usable; rule sets cannot be saved or shared.

### 13.2 Note sequence from a contour

Task: `SS-30-GEN-CONTOUR`. A generator that writes a sequence of notes along a chosen up and down shape (contour), free or held to scale and chords, with the rhythm chosen separately.

Already there or planned: Melody, riff and arpeggio kinds, pitch chances and rhythm methods of the Generator (SS-30-GEN-LINES, SS-30-GEN-PITCH, SS-30-GEN-RHYTHM), Mirror, Retrograde and Transpose in the Editor.

- Shapes: ascending, descending, up then down, down then up, arch, inverted arch, wave, repeating, random, and an own one typed as steps (+2, +3, -1) or drawn as a curve.
- Notes are chosen as exact notes, as scale steps, as semitones from the note before, as scale steps from the note before, or by chance inside a range.
- Five modes: free, in the scale, in the chord of the moment, scale and chord, own list of notes. With chords the notes change where the chord changes.
- Settings: number of notes, lowest and highest, first and last note, largest and smallest step, repeated notes, chromatic passing notes, how often it leaps, rhythm, note length.
- Generate makes a new sequence; Regenerate keeps the shape and changes the notes; Reverse, Transpose, Extend and Variation work on the sequence that is there.
- The result goes into the selected bars, a new track or a new song, for any kind of line: melody, bass line, arpeggio, transition, fill, run, counter-melody, exercise.
- A sequence can be harmonized.
- Shape and exact notes are two things: the shape of notes that are already there can be taken and used with another scale, chord or rhythm.
- Shape, choice of notes and rhythm are three separate parts; each can be changed without the others.
- (agent) Steps of a shape count in scale steps or semitones, as the user chooses; scale steps at first.
- (agent) 'Up then down' turns in the middle, an arch turns where the user sets it; the two inverted ones likewise.
- (agent) When the limits leave no note, the run stops and names the limits; it never leaves the range silently.
- (agent) Demo: Up to 8 bars, to listen to; nothing saved.

### 13.3 Tempo pivot

Task: `SS-30-FT-PIVOT`. Work out the new tempo when one note value becomes another (old triplet eighths become new eighths) and write it into the song.

Already there or planned: The Tempo window, tempo ramps and the tempo lane.

- The user picks the old note value and the new one, with dots and tuplets; the new tempo is shown at once.
- Either the pulse goes on (old and new note last equally long), or the music that follows keeps sounding the same and is written in the new values.
- The place is a bar line of the open song; old and new pulse can be heard before it is written.
- (agent) The equation is printed above the bar, for example 'triplet eighth = eighth'.
- (agent) Tempos are kept to the decimals the song file can hold; when it rounds, the window says so.
- (agent) Demo: Usable; not saved.

### 13.4 More Quantize

Task: `SS-30-FT-QUANTIZE`. Give the Quantize tool the grids and choices it lacks: whole and half notes, swing, start, end and length each on its own, keeping some of the timing, several passes, a groove, and notes from audio.

Already there or planned: Quantize with grids from 1/4 to 1/64 and their triplets, strength in percent, note ends, written notes; groove templates come with SS-30-HUM-FEEL.

- Grids 1/1 and 1/2 are added to today's 1/4, 1/8, 1/16, 1/32, 1/64 and triplets.
- Start, end and length can be put on the grid each on its own or together.
- Swing moves every second step of the grid.
- Strength from 0 to 100 percent: full strength puts notes on the grid, less moves them part of the way.
- Keep some timing: small deviations stay as played.
- Several passes: each run moves the notes part of the way again.
- A groove template gives the grid its own small shifts.
- Notes found in a sound file can be put on a grid with the same settings.
- (agent) Swing and groove are not on together.
- (agent) 'Keep some timing' is a distance in milliseconds under which a note stays where it is.
- (agent) The settings of 2.x give the same result as before.
- (agent) Demo: Usable; not saved.

### 13.5 Setlist planner

Task: `SS-30-FT-SETLIST`. Put chosen songs into an order with as little retuning between them as possible, from each song's tuning, capo and instruments.

Already there or planned: Tuning, capo and instruments of each song are read for the catalog.

- The user picks songs; tuning, capo and guitar and bass tracks are read from each and can be corrected.
- The order needs the least retuning over all players; capo moves count less than retuning a string.
- Between two songs the plan says what changes, string by string, and for whom.
- Songs can be fixed to a place (first, last, together), and the order can be changed by hand.
- (agent) Each player has one guitar at first; more guitars can be entered, and a change of guitar then costs as little as a capo.
- (agent) For up to 15 songs the best order is worked out exactly; above that a very good one is searched, and the window says which.
- (agent) Demo: Up to 5 songs, on screen only.

### 13.6 Coloured alignment markers

Task: `SS-30-FT-MARKERS`. Coloured vertical lines through all tracks of the piano roll and the sheet, set by hand or placed by rules, to line up notes, rhythms and sections.

Already there or planned: Section markers and the map lanes. They stay what they are; these lines are something else and are never printed as sections.

- Each marker has a colour the user picks and draws a line down through the whole piano roll and the whole sheet, across all tracks, whichever track is selected.
- Markers are set, moved, recoloured and deleted by hand.
- Markers by velocity: one value, a range, above or below a limit.
- Markers by beat: every beat, every bar, downbeats, upbeats, chosen subdivisions (eighths, sixteenths and so on), every n-th beat.
- Markers by note: every note start, chosen pitches, notes that meet chosen conditions.
- Rules can be combined (louder than 100 on downbeats; a velocity range on upbeats; certain velocities on certain beats).
- Rules work on the selected track or all tracks, on a time range, or on chosen sections.
- The user chooses whether placed markers follow when notes change.
- Every placed marker can be edited on its own; the whole group can be placed again from its rules.
- (agent) Markers are kept beside the song, because a Guitar Pro file cannot hold them; a MIDI save can write them as MIDI markers, off at first.
- (agent) Placing again keeps markers the user changed or deleted, and says how many.
- (agent) A marker can have a short name, so that colour is never the only difference.
- (agent) They print only when the user ticks it.
- (agent) Demo: Usable; not saved.

### 13.7 Difficulty heatmap

Task: `SS-30-FT-DIFFICULTY`. Colour notes and bars by how hard they are to play, from stretch, speed and position shifts, and help to make hard places easier.

Already there or planned: One level from 1 to 10 for a whole song (catalog, filters) and the Generator's highest level.

- Difficulty comes from stretch (notes together and one after the other, hand span), speed (notes per second at the tempo) and position shifts (how often, how far).
- Green is easy, yellow moderate, orange difficult, red very difficult, on notes in the roll and on bars in the sheet.
- Keyboard tracks show the left and the right hand separately.
- Values for each note and each bar.
- The weight of stretch, speed and shifts can be set.
- Hard passages and sudden jumps in difficulty are listed.
- Two arrangements of the same music can be compared.
- Easier fingerings, or another split between the hands, are suggested.
- (agent) Each colour also has a sign or number, so that nobody depends on colour.
- (agent) The level of the whole song keeps its formula; the heatmap says why a song has it.
- (agent) Fretted instruments and keyboards are rated; other instruments by speed and leaps only; drums belong to the Drummer check.
- (agent) A suggestion never changes a sounding pitch.
- (agent) Demo: Usable; suggestions can be heard, not saved.

### 13.8 Drummer check

Task: `SS-30-FT-DRUMMER`. Find drum patterns nobody can play, or hardly anybody, by giving each hit to a hand or a foot, and suggest what to change.

Already there or planned: Generated drums stay playable by two hands and two feet (section 7.5); kit pieces and their places come with SS-30-INST-KIT-MODEL.

- Hits that would need more than two hands at once are found.
- Foot clashes are found: kick, hi-hat pedal and other foot actions that cannot go together.
- Every hit gets left hand, right hand, left foot or right foot; the user can change it.
- Hits that are possible but not practical are found: too fast between two drums or cymbals.
- Clashes are marked on the notes in the roll and in the drum notation.
- Corrections are suggested: another hand or foot, another place for a hit, or another time.
- Drummer profiles: kit, which hand leads, double kick pedal, playing techniques, speed.
- (agent) Impossible and hard are kept apart, with words and signs.
- (agent) Ready profiles are beginner, skilled and double pedal; the numbers are ScoreShaper's own and can be changed.
- (agent) Rolls, flams and drags count as one hand action each.
- (agent) The check runs when asked and then follows changed bars until it is closed.
- (agent) Demo: Usable; corrections not saved.

### 13.9 Kick and bass lock

Task: `SS-30-FT-KICKBASS`. Show where kick drum and bass do not hit together, and move the bass onto the kick where the user wants it.

Already there or planned: Nothing of this; how tightly two tracks play together is a number in the Analyzer.

- Kick hits without a bass note and bass notes without a kick are found.
- Bass notes that are early, late or in another place of the rhythm are marked as such.
- Bass notes can be moved onto chosen kick hits.
- Pitch, length, velocity and phrasing of the bass stay.
- Matching: exact, within a number of milliseconds, by beat or subdivision, or only for chosen kick patterns.
- Kick and bass are shown together with their mismatches.
- Only chosen pairs are locked, so that wanted syncopation stays.
- Not every bass note has to follow a kick; the groove stays.
- (agent) A mismatch is shown, never called a mistake.
- (agent) Locked pairs stay together when the kick is moved later, as long as the lock is on.
- (agent) Moved notes keep their distance to the next note where there is room, else they are cut there and the count is shown.
- (agent) Demo: Usable; not saved.

### 13.10 Clash finder

Task: `SS-30-FT-CLASH`. Point out places where tracks may get in each other's way: the same register, semitones against each other, long notes that rub; with suggestions to hear and take.

Already there or planned: The note table of the Analyzer and the list of unusual places (SS-30-AN-PROBLEMS).

- Register overlap: instruments in the same pitch range at the same time.
- Semitone clashes: notes of two tracks one semitone apart.
- Masking: notes that compete for the same part of the sound.
- Voice overlap: melody lines in similar ranges.
- Long notes that sound over clashing notes of other tracks.
- The notes are marked in the piano roll and in the sheet, with tracks and bars.
- Suggestions: another octave, another note, another voicing.
- The place can be heard with and without the clash.
- Dissonance that is probably meant is kept apart from what is probably accidental.
- Clashes are possible issues, never mistakes.
- (agent) Masking is worked out from pitch, loudness and kind of instrument, not from real sound, and the window says so.
- (agent) Probably meant: it repeats, it is a chord note of the moment, it resolves by step, or both notes belong to the same doubled part.
- (agent) A place marked 'meant' by the user stays quiet from then on.
- (agent) Demo: Usable; suggestions not saved.

### 13.11 Complexity slider

Task: `SS-30-FT-COMPLEXITY`. One slider makes a selected part easier or richer and keeps its melody and character.

Already there or planned: Variations with 'what stays' and closeness (SS-30-GEN-VARY), the difficulty of notes and bars (SS-30-FT-DIFFICULTY).

- Low: basic rhythm, fewer notes, simpler techniques. Medium: moderate rhythm and technique. High: the original, or a richer version.
- Melody and its rise and fall, key and chords, phrases and the feel of the rhythm stay.
- Works on the selected notes, one track or several.
- (agent) The slider goes from 1 to 10 with the original at 7; left of it is easier, right of it richer.
- (agent) Every step to the left is never harder than the one before.
- (agent) The original is kept until OK; the result can also go into a new track.
- (agent) Demo: Usable; not saved.

### 13.12 Auto drills

Task: `SS-30-FT-DRILLS`. Take the hardest bars of a song and turn them into short looping exercises that get faster and harder as the player rates them clean.

Already there or planned: Speed trainer, practice loop, playing at 50 to 150 percent.

- The hardest passages are picked by the difficulty of their bars; the user can add and remove passages.
- Each becomes an exercise that loops, with a short way in and out.
- After each round the user presses Clean or Not yet (owner 2026-12-31: own rating only, the app does not listen).
- Clean rounds raise the tempo step by step, Not yet lowers it or offers an easier step.
- Simplified versions of a hard passage lead up to the real one.
- Exercises for one hand, one instrument, one track or several tracks.
- Progress is kept: share of clean rounds, tempo reached, change over time.
- The exercise's difficulty follows the ratings by itself.
- (agent) Three clean rounds in a row raise the tempo by 5 percent; two Not yet lower it by 10; both can be set.
- (agent) Rounds count only when they were played to the end.
- (agent) Progress stays on this PC and can be deleted.
- (agent) Clean and Not yet have keys, so that the hands stay near the instrument.
- (agent) Demo: One exercise for each song; progress is not kept.

### 13.13 Energy curve

Task: `SS-30-FT-ENERGY`. The user draws the wished energy along the song; ScoreShaper suggests changes of loudness, density, rhythm, register and layers that follow it.

Already there or planned: The Analyzer measures the energy of a song (SS-30-AN-CURVES); the Generator follows a curve when it writes a new one (SS-30-GEN-SONG).

- The wished curve is drawn over the measured one.
- Suggestions for note density: more or fewer notes.
- Suggestions for register: higher or lower.
- Suggestions for velocity: softer or harder.
- Suggestions for rhythmic movement: more or less.
- Suggestions for the arrangement: notes and layers added or taken away.
- Build-up, tension, climax and release are shaped without editing every note.
- (agent) Each of the five can be switched off; loudness alone is on at first.
- (agent) Suggestions are taken or left bar range by bar range.
- (agent) Tracks can be protected; the melody is protected at first.
- (agent) Demo: Usable; not saved.

### 13.14 Riff find and replace

Task: `SS-30-FT-RIFF-REPLACE`. Find every place of a riff in the song or in a folder of songs and put another riff there, moved to the key of each place.

Already there or planned: Finding a riff and its changed returns (SS-30-AN-RIFFS), search in a folder (SS-30-SIM-SEARCH).

- Every place of the riff is found, across the whole song and, if chosen, a folder.
- The other riff is moved to the key of each place.
- The user sees all places and picks which ones are replaced.
- (agent) Found are the same riff, also in another key or octave; varied places are listed and not ticked at first.
- (agent) A riff of another length is repeated or cut to fit, or the place is left out, as the user chooses.
- (agent) In a folder the originals never change: new files go into the output folder.
- (agent) Demo: In the open song; not saved.

### 13.15 Riff matchmaker

Task: `SS-30-FT-RIFF-MATCH`. Search the user's own songs for riffs that could follow a chosen riff well.

Already there or planned: The search index of a folder and the likeness of riffs (SS-30-SIM-INDEX, SS-30-SIM-SEARCH). This search looks for what goes well after, not for what is alike.

- The selected riff is the question; the user's own folder is searched, nothing online.
- Riffs are judged by key, scale, rhythm, tempo, groove, chords that lead on, and melodic shape.
- Results come in order, each with its reasons.
- (agent) Each of the seven parts can be weighted or switched off; key and tempo may be adapted, and the result says by how much.
- (agent) Near copies of the question are left out.
- (agent) Good followers are learned from nothing: the score is a set of plain rules.
- (agent) Demo: Folders of up to 10 songs.

### 13.16 One-page roadmap

Task: `SS-30-FT-ROADMAP`. One printable page that shows the whole song as named riffs in order with their repeats, to learn it by heart.

Already there or planned: Sections, form and riffs from the Analyzer (SS-30-AN-SECTIONS, SS-30-AN-RIFFS), printing and PDF.

- Every riff has a name that is easy to remember.
- The order of riffs through the song.
- How often each riff repeats.
- Riffs are grouped into intro, verse, chorus, bridge, solo and outro.
- Short cues tell similar riffs apart.
- Where each riff starts and what comes next is shown.
- It fits on one page.
- (agent) Names are made from what the riff does (Low gallop, Climbing thirds, Held E), by plain rules; the user can rename each.
- (agent) Sections the app is not sure about get a letter, as in the Analyzer.
- (agent) One track at a time, or one line for each chosen track.
- (agent) Very long songs use smaller type down to a readable limit, then a second page, and the window says so.
- (agent) Demo: On screen only.

### 13.17 Band to solo

Task: `SS-30-FT-BAND-SOLO`. Turn all tracks of a song into one part that one player can play, with the music that matters kept.

Already there or planned: Merge tracks as voices, Soloize (one note at a time), split by pitch. None of them arranges for one player.

- All or chosen instrument tracks become one playable part.
- The essential music stays: melody, bass, chords, the drive of the rhythm.
- Notes, rhythms and voicings are adapted to the chosen instrument.
- (agent) Targets: guitar, bass and keyboard, with the user's tuning.
- (agent) The user can say which track has the melody in which section; the app suggests it.
- (agent) Drums give accents, no notes.
- (agent) Difficulty from 1 to 10 is chosen; what was left out is listed.
- (agent) The result is a new track or a new song; the band stays.
- (agent) Demo: Up to 8 bars, not saved.

### 13.18 Solo to band

Task: `SS-30-FT-SOLO-BAND`. Split a piano part into instrument tracks, first of all bass and accompaniment, that a small band can play.

Already there or planned: Split by pitch and split into voices, which cut without arranging.

- A piano part becomes separate tracks, mainly bass and accompaniment.
- Each track can be played on its instrument and together they sound as a band.
- (agent) Melody gets its own track when there is one.
- (agent) Every note of the piano part is used or listed as left out.
- (agent) Also works from another chord instrument.
- (agent) Drums are not invented here; the Generator writes them, offered as a button.
- (agent) Repeated notes are made to fit the instrument, for example a pedal chord struck again.
- (agent) Demo: Up to 8 bars, not saved.

### 13.19 Reusable sections

Task: `SS-30-FT-REUSE`. A section is written once and used in several places; a change shows in all of them, and a single place can still differ.

Already there or planned: Duplicate section, which makes a copy with no connection.

- A section (Verse) is made the master; places in the song refer to it.
- Changing the master changes every place.
- All places share structure and content at first.
- A place can differ in single things: its lyrics, its notes in some bars, a property.
- A change to the content of one place stays there; a change to the shared structure goes to all.
- Reset gives a place, or one difference of it, back to the master.
- Three verses with one music and three texts work.
- (agent) While working in a place a visible switch says 'All places' or 'Only here'; it stands on All places at first.
- (agent) In the file every place holds real bars, so that any other program opens the song; the connection is kept beside the song.
- (agent) When another program changed a place, the user is asked: keep as a difference, take for all, or cut the connection.
- (agent) A difference is kept by bar, track and kind (notes, lyrics, chord names, loudness, tempo).
- (agent) Demo: Usable; not saved.

### 13.20 Compare and merge

Task: `SS-30-FT-DIFF`. Two versions of a song side by side with every difference marked, and each difference can be taken over from one side to the other.

Already there or planned: Compare in the Editor lists the bars that differ in plain words (SongCompare); the Analyzer lines up notes (SS-30-SIM-ALIGN). Side by side and merging are new.

- Two versions stand side by side; scrolling, zoom, play position and selection go together.
- Bars, tracks, instruments and sections are lined up.
- Found: notes added and removed, changed pitches, velocities and lengths, moved notes, changed rhythm and quantization, tracks added, removed or changed, tempo, time and key signature, automation and expression.
- Added is green, removed red, changed yellow, moved blue.
- Single changes are taken or refused, from A to B or from B to A.
- Whole tracks or bars can be taken over.
- Everything else stays as it is.
- Where both versions changed the same music the user decides.
- Four ways to compare: as played (pitch, time, length, velocity), as written (rests, ties, beams, articulations, accidentals), by structure (tracks, sections, bars, tempo, arrangement), and the raw data of MIDI or MusicXML.
- Works in sheet music and in the piano roll.
- (agent) Each colour also has a sign (+, -, a changed mark, an arrow).
- (agent) 'Both changed it' is known only when an older common version is chosen too; without one every difference is simply the user's choice.
- (agent) The raw view is for reading only.
- (agent) The result is saved as a new file unless the user says otherwise.
- (agent) Tools named in the note (MuseScore's comparison, musicdiff, Music Score Diff) may be looked at for ideas; no code is copied.
- (agent) Demo: Compare without limit; the merged song is not saved.

### 13.21 Link to a music program

Task: `SS-30-FT-DAW`. ScoreShaper and a music workstation run together: play, stop, tempo and position in step, and notes exchanged as far as it works with any program.

Already there or planned: Dragging parts out and Copy as MIDI, MIDI keyboards as input, a MIDI output of Windows.

- Works with any program that has standard MIDI sync (owner 2026-12-31: any program).
- Playhead, tempo and time signature stay in step.
- Play, pause, stop and loop work from both sides.
- Notes, tracks, velocities and automation go both ways.
- A change on one side shows on the other.
- Markers go along.
- Each ScoreShaper track stays tied to its track or channel in the other program.
- When both sides changed the same place, nothing is overwritten without asking.
- The delay is small, measured and shown.
- (agent) Tested first (subtask a): what goes live with every program without an add-in for each of them. What does not work goes to the owner as one question with a recommendation (an add-in for one program, or exchange by file); it is not dropped silently.
- (agent) Exchange by file (a MIDI file both sides read) is the way for notes, markers and time signatures where live does not work.
- (agent) Off at first; nothing is sent before the user turns it on. Only on this PC, no network.
- (agent) A driver or package the test finds necessary is a question to the owner before anything is installed.
- (agent) Demo: Play, stop and tempo; no exchange of notes.

## 14. Command line for everything

Owner 2027-01-01: "fills in all missing functionality for the command line part of Scoreshaper so that work with it can be completely done with the command line and an ai like Claude using the tool". Task: `SS-30-CLI` with 23 subtasks, after the features of section 13, before shortcuts, Demo limits and guide, so that it covers them too.

Already there: one batch run of a folder (--input, --output, --preset, --settings, --key, --only-chosen-keys, --dry-run, --move-copies). It is not part of the download. The Editor's tools are registered in the core with their fields, checks and previews and run without a window.

- Every function of the app has a command. One list names them all; a function without a command needs a reason (it only moves the view, the mouse or the window), and a test turns red when a new function is missing.
- Commands with words of their own (process, info, read, edit, write, run, sheet, sound, compare, audio, analyze, generate and so on), each with help and one example. The present calls keep working.
- An AI can find out by itself what there is: all commands, all tools with their fields, ranges and choices, all lists.
- An AI can look before and after: facts and problems of a song, the notes of chosen bars with an address for each, a picture of the page, a sound file, a comparison of two songs.
- Music is chosen by words (tracks, bars, voices, addresses, rules), every Editor tool runs on that choice, notes can be written, and several steps run as one: all of them or none.
- (agent) `--json`: one answer with fixed fields and error codes; messages for people go to the error output. Nothing ever waits for a key; a question is an error that names the option.
- (agent) The result is a new file. The song itself is changed only with `--in-place`, after a backup; copies move to the Recycle Bin only when the command says so; a song open in the app with unsaved changes is never overwritten.
- (agent) In the download of both editions. Demo: the same limits as the app in every command.
- (agent) `guide` prints a short instruction for an AI with ten whole examples; a file for use as a Claude skill goes with it.
- (agent) No AI, no network and no server inside ScoreShaper: the AI is the user's own program that calls the commands.

Feature notes of the owner, word for word, 2026-12-31 (three web picture links left out). What is built is section 13 of `2026-12-26-scoreshaper-3.0.md`: where a note and that section differ, the section counts.

<!-- note 1 -->
# NOTE: Plan Harmony Rules

Task `SS-30-GEN-HARMONY`, specification section 13.1.

# **Harmony Rule Customization System**

The goal is to create a harmony engine where users can define their own rules for generating, validating, and navigating chord progressions, without being restricted to traditional diatonic harmony or predefined scales.

I would divide the feature into several independent capabilities.

## **1. Tonal material selection**

Define which scale degrees are allowed to act as roots (tonics) of chords.

For example, using C major as the reference:

| Degree | Note | Allowed as root |
| ------ | ---- | --------------- |
| I      | C    | Yes             |
| II     | D    | Yes             |
| III    | E    | No              |
| IV     | F    | Yes             |
| V      | G    | Yes             |
| VI     | A    | No              |
| VII    | B    | Yes             |

This creates a pool of permitted chord roots.

Possible capabilities:

- Select individual degrees.
- Select multiple degrees simultaneously.
- Define degrees using intervals rather than scale names.
- Use chromatic degrees.
- Use symmetrical interval structures.
- Allow any of the 12 chromatic notes.
- Define different root pools for different sections.

## **2. Chord quality assignment**

Once the allowed roots are selected, define which chord qualities each root can have.

For example:

| Degree | Root | Allowed chord qualities |
| ------ | ---- | ----------------------- |
| I      | C    | Major                   |
| II     | D    | Minor                   |
| IV     | F    | Major, Minor            |
| V      | G    | Minor                   |
| VII    | B    | Major, Diminished       |

Possible chord qualities:

- Major
- Minor
- Diminished
- Augmented
- Sus2
- Sus4
- Major 7
- Minor 7
- Dominant 7
- Half-diminished
- Fully diminished
- User-defined chord structures

Importantly, chord qualities should be independently configurable for every degree.

## **3. Sequential harmony rules**

Instead of assigning chord qualities to specific degrees, allow users to define a sequence of qualities that applies regardless of the actual root.

Example:

**Quality sequence**

**Minor**

**Minor**

**Major**

The sequence repeats independently of the selected root notes.

Possible modes:

- Fixed sequence: Minor → Minor → Major → Minor.
- Random selection from permitted qualities.
- Weighted random selection.
- Quality determined by degree.
- Quality determined by the previous chord.
- Quality determined by position in a progression.

## **4. Harmony systems**

Support different ways of defining the underlying tonal system.

| System             | Description                                                 |
| ------------------ | ----------------------------------------------------------- |
| Diatonic           | Traditional seven-note scale harmony                        |
| Chromatic          | All 12 chromatic notes available                            |
| Symmetric          | Equal interval structures, such as diminished or whole-tone |
| Diatonic-symmetric | Combines diatonic and symmetrical structures                |
| Custom             | User-defined interval collection                            |
| Free               | No scale restrictions                                       |

These should be presets, not hardcoded limitations. Users should be able to modify any preset.

## **5. Chord construction rules**

Define how chords are constructed after selecting a root and quality.

Potential settings:

- Number of notes.
- Interval structure.
- Extensions.
- Alterations.
- Permitted inversions.
- Bass note restrictions.
- Voicing restrictions.
- Octave range.
- Whether chord tones must belong to the selected scale.
- Whether extensions can use chromatic notes.

For example, a C minor chord could be defined as:

`C - Eb - G`

Or with a custom structure:

`C - Eb - G - B`

## **6. Progression constraints**

Define what chord movements are permitted.

Examples:

- Certain degrees must follow other degrees.
- Prohibit consecutive identical roots.
- Require a particular chord at the beginning or end.
- Restrict intervals between consecutive roots.
- Allow or prohibit parallel chord movements.
- Define preferred chord transitions.
- Assign transition probabilities.
- Require a specific number of chords before repetition.

This is separate from the chord construction rules.

## **7. Rule combinations**

The most important architectural capability is allowing multiple rule systems to work together.

For example:

**Example custom harmony configuration**

1. **Root selection**

   Degrees I, II, IV, V, VII.
2. **Quality sequence**

   Minor → Minor → Major.
3. **Chord construction**

   Triads only, with optional seventh extensions.
4. **Movement restrictions**

   No consecutive identical roots.
5. **Transition preferences**

   Prefer root movements of a fourth or fifth.

## **8. Additional capabilities worth considering**

These could make the system considerably more powerful:

1. **Conditional rules:** Apply different harmony rules depending on the previous chord or current section.
2. **Rule priority:** Resolve conflicting rules using user-defined priorities.
3. **Rule exceptions:** Allow specific chords to bypass restrictions.
4. **Probability:** Give individual chords or transitions different selection probabilities.
5. **Rule inheritance:** Define global rules and override them in individual sections.
6. **Harmony templates:** Save, reuse and share complete rule configurations.
7. **Live validation:** Highlight chords that violate the active harmony rules.
8. **Harmony generation:** Generate progressions automatically using the active configuration.
9. **Rule visualization:** Display allowed roots, qualities and transitions in a visual matrix.
10. **Multiple simultaneous systems:** Combine independent harmony systems within the same composition.

## **9. Important architectural decision**

I suggest separating the system into four independent layers:

**1. Root rules**

Which notes can become chord roots?

**2. Quality rules**

Which chord qualities can each root have?

**3. Construction rules**

How are individual chords constructed?

**4. Progression rules**

How can chords follow one another?

Each layer should work independently, but the harmony engine should combine all four when generating or validating progressions.

## **10. First planning decision**

Before defining the interface, I would settle one fundamental question:

**Should the system support two independent ways of assigning chord qualities?**

- **A. Degree-based:** Each root degree has its own permitted chord qualities.
- **B. Position-based:** Chord qualities follow a sequence, regardless of the root degree.
- **C. Both:** Users can enable either system or combine them, with a defined priority when they conflict.

My recommendation is **C**, because it provides considerably more flexibility without requiring separate harmony engines.

<!-- note 2 -->
# NOTE: Note Sequence Generator

Task `SS-30-GEN-CONTOUR`, specification section 13.2.

## **Feature: Contour-Based Note Sequence Generator**

A tool for generating a sequence of notes based on a specified melodic contour, with optional harmonic and scale constraints.

The generator should allow both **musically constrained** and **completely independent** note generation.

### **1. Contour definition**

Define the overall direction and movement of the sequence.

- Ascending
- Descending
- Ascending then descending
- Descending then ascending
- Arch
- Inverted arch
- Wave / alternating
- Repeating contour
- Random contour
- Custom contour

Custom contour could be defined as relative movements:

`+2, +3, -1, -2, +4, -3`

Or graphically by drawing a curve.

### **2. Note selection**

Choose how individual notes are determined.

- Exact notes: C, D, Eb, F...
- Scale degrees: 1, 2, 3, 4...
- Intervals from previous note: +2 semitones, -3 semitones...
- Relative intervals within the current scale.
- Random notes within a defined range.

### **3. Musical constraints**

The generator should support several operating modes.

| Mode              | Behavior                                |
| ----------------- | --------------------------------------- |
| Unconstrained     | Ignores harmony and scales              |
| Scale-following   | Uses notes from the selected scale      |
| Harmony-following | Uses notes compatible with each chord   |
| Scale + harmony   | Respects both                           |
| Custom            | Uses manually defined note restrictions |

For harmony-following, notes should adapt whenever the underlying chord changes.

### **4. Sequence properties**

Control the generated sequence's characteristics:

- Number of notes
- Lowest and highest note
- Starting note
- Ending note
- Maximum interval size
- Minimum interval size
- Repeated notes allowed
- Chromatic passing notes allowed
- Leap frequency
- Rhythmic pattern
- Note duration

### **5. Generation behavior**

Useful options:

- **Generate:** Create a new sequence.
- **Regenerate:** Keep the same contour but change the notes.
- **Reverse:** Invert the sequence's direction.
- **Transpose:** Move the entire sequence.
- **Extend:** Continue the existing sequence.
- **Variation:** Preserve the general contour while changing individual movements.

### **6. Integration with the score**

The generated sequence should be insertable into an existing score or track.

Potential applications:

- Melodic lines
- Bass lines
- Arpeggios
- Musical transitions
- Fills
- Runs
- Countermelodies
- Practice exercises
- Harmonized melodic sequences

### **7. Important distinction: Contour vs. exact sequence**

These should be independent concepts.

For example:

Original:\
`C - D - F - G - E - D`

Contour:\
`+2, +3, +2, -3, -2`

Regenerated in another harmony:\
`A - B - D - E - C - B`

The contour remains similar, but the actual notes change.

## **Proposed feature structure**

I would separate the feature into three independent layers:

1. **Contour Engine:** Determines the direction and relative movement of notes.
2. **Note Selection Engine:** Determines the actual pitches using intervals, scales, harmony or custom restrictions.
3. **Rhythm Engine:** Determines when notes occur and how long they last.

This separation allows the same contour to generate completely different musical results depending on the selected constraints.

<!-- note 3 -->
# NOTE: Tempo Pivot

Task `SS-30-FT-PIVOT`, specification section 13.3.

**Tempo pivot:** calculates the new BPM when changing the rhythmic relationship between note values (e.g., old triplets become new eighth notes), preserving the intended playback duration or rhythmic feel.

<!-- note 4 -->
# NOTE: Quantize Midi

Task `SS-30-FT-QUANTIZE`, specification section 13.4.

**MIDI Quantization** is the process of aligning MIDI notes to a rhythmic grid by adjusting their start times (and optionally their end times).

### **1. Quantization grid**

| Grid  | Musical division        |
| ----- | ----------------------- |
| 1/1   | Whole notes             |
| 1/2   | Half notes              |
| 1/4   | Quarter notes           |
| 1/8   | Eighth notes            |
| 1/16  | Sixteenth notes         |
| 1/32  | Thirty-second notes     |
| 1/8T  | Eighth-note triplets    |
| 1/16T | Sixteenth-note triplets |

### **2. Quantization parameters**

- **Grid:** Rhythmic resolution.
- **Strength:** Percentage of movement toward the nearest grid position.
- **Swing:** Shifts alternating subdivisions to create a swung rhythm.
- **Start:** Quantizes note beginnings.
- **End:** Quantizes note endings.
- **Note Length:** Adjusts durations to match the grid.
- **Preserve Timing:** Retains some original timing deviations.

### **3. Quantization strength example**

Suppose a MIDI note starts at 100 ticks, and the nearest grid position is 120 ticks.

| Strength | Result |
| -------- | ------ |
| 0%       | 100    |
| 25%      | 105    |
| 50%      | 110    |
| 75%      | 115    |
| 100%     | 120    |

### **4. Types of quantization**

1. **Hard Quantize:** Moves notes directly onto the grid.
2. **Soft Quantize:** Moves notes partially toward the grid.
3. **Iterative Quantize:** Gradually corrects timing over multiple passes.
4. **Groove Quantize:** Applies timing deviations from a groove template.
5. **Audio-to-MIDI Quantize:** Converts detected audio timing into quantized MIDI events.

<!-- note 5 -->
# NOTE: Setlist Planner

Task `SS-30-FT-SETLIST`, specification section 13.5.

**Setlist planner:** Arranges songs in an optimal order to minimize instrument retunings, considering each song's tuning, capo position and instrument configuration.

<!-- note 6 -->
# NOTE: Colored Markers

Task `SS-30-FT-MARKERS`, specification section 13.6.

## **Colored Alignment Markers**

- Markers have customizable colors.
- Each marker displays a vertical line extending downwards through the entire piano roll / sheet music, crossing all tracks.
- Lines remain visible across tracks regardless of which track is selected.
- Markers act as visual alignment guides for synchronizing notes, rhythms, and musical sections.
- Markers can be manually placed, moved, recolored, and deleted.

## **Automatic Marker Placement**

Ability to automatically generate markers based on configurable rules:

1\. **Velocity-based**

- Place a marker at every note with a specific velocity.
- Place markers within a velocity range.
- Place markers above or below a velocity threshold.

2\. **Beat-based**

- One marker per beat.
- One marker per bar.
- Markers on downbeats.
- Markers on upbeats.
- Markers on selected subdivisions (eighth notes, sixteenth notes, etc.).

3\. **Note-based**

- Place markers at every note onset.
- Place markers at notes matching specific pitches.
- Place markers at notes matching selected conditions.

4\. **Combined conditions**

- Combine multiple rules, such as:
  - Notes with velocity above 100 on downbeats.
  - Every third beat.
  - Notes within a velocity range on upbeats.
  - Specific velocity values occurring on specific beats.

5\. **Scope and filtering**

- Apply to the selected track or all tracks.
- Apply to selected time ranges.
- Apply to selected musical sections.
- Choose whether generated markers update automatically when notes change.

**Important:** Generated markers should remain individually editable, with an option to regenerate them from their original rules.

<!-- note 7 -->
# NOTE: Difficulty Heatmap

Task `SS-30-FT-DIFFICULTY`, specification section 13.7.

**Difficulty Heatmap:** Color-code MIDI notes or score bars according to their performance difficulty.

Difficulty is calculated from:

- **Stretch:** Distance between simultaneous or consecutive notes, including hand span.
- **Speed:** Note density, tempo, and required execution speed.
- **Position shifts:** Frequency and distance of hand or finger position changes.

**Visual representation:**

- Green: Easy
- Yellow: Moderate
- Orange: Difficult
- Red: Very difficult

**Additional capabilities:**

- Per-hand difficulty heatmaps (left/right).
- Per-measure and per-note difficulty.
- Adjustable difficulty weighting.
- Identify difficult passages and sudden difficulty spikes.
- Compare difficulty between alternative arrangements.
- Automatically suggest easier fingering or redistribution between hands.

<!-- note 8 -->
# NOTE: Drummer Check

Task `SS-30-FT-DRUMMER`, specification section 13.8.

**Drummer Check:** Automatically detects physically unplayable drum patterns by analyzing limb availability and coordination.

- **Three-hand detection:** Flags simultaneous hits requiring more than two hands.
- **Foot conflict detection:** Identifies simultaneous kick, hi-hat pedal, and other foot actions that cannot be performed together.
- **Limb assignment:** Assigns each hit to left hand, right hand, left foot, or right foot.
- **Reachability checks:** Detects hits that are theoretically possible but impractical due to rapid movement between drums or cymbals.
- **Conflict visualization:** Highlights conflicting notes directly in the MIDI editor and drum notation.
- **Suggested corrections:** Recommends alternative limb assignments, note redistribution, or timing adjustments.
- **Drummer profiles:** Supports different setups, limb preferences, and playing techniques.

**Goal:** Identify physically impossible or impractical drum arrangements before a drummer attempts to play them.

<!-- note 9 -->
# NOTE: Kick Bass Lock

Task `SS-30-FT-KICKBASS`, specification section 13.9.

**Kick-bass lock:** Detects rhythmic misalignment between kick drum and bass notes, highlights mismatched hits, and offers automatic correction.

- **Detection:** Identifies kick hits without corresponding bass notes and bass notes without corresponding kick hits.
- **Alignment:** Highlights notes that are early, late, or rhythmically displaced.
- **Auto-fix:** Moves bass notes to align with selected kick hits.
- **Note preservation:** Preserves bass pitch, duration, velocity, and musical phrasing.
- **Matching modes:**
  - Exact onset matching.
  - Adjustable timing tolerance (milliseconds).
  - Beat/subdivision matching.
  - Selected kick patterns only.
- **Visual feedback:** Displays kick and bass notes together with mismatch indicators.
- **Selective locking:** Locks only selected kick-bass relationships, allowing intentional syncopation elsewhere.
- **Groove preservation:** Avoids forcing every bass note to follow every kick hit.

<!-- note 10 -->
# NOTE: Clash Finder

Task `SS-30-FT-CLASH`, specification section 13.10.

**Clash finder:** Detects potential conflicts between tracks by identifying:

- **Register overlap:** Instruments competing within the same frequency range.
- **Semitone clashes:** Notes separated by one semitone, potentially creating unwanted dissonance.
- **Harmonic masking:** Notes competing for the same spectral space.
- **Voice overlap:** Melodic lines occupying similar pitch ranges.
- **Sustained clashes:** Long notes overlapping with conflicting notes in other tracks.

**Suggested actions:**

- Highlight conflicting notes in the piano roll and score.
- Identify the conflicting tracks and measures.
- Suggest octave displacement, note transposition, or alternative voicings.
- Preview the affected section with and without the conflict.
- Distinguish intentional dissonance from potentially accidental clashes.

**Important:** Clashes should be flagged as potential issues, not automatically treated as mistakes.

<!-- note 11 -->
# NOTE: Musical Complexity Slider

Task `SS-30-FT-COMPLEXITY`, specification section 13.11.

**Easier version:** A complexity slider simplifies or complicates a selected musical part while preserving its original melody and musical identity.

- **Low:** Basic rhythm, fewer notes, simpler articulation.
- **Medium:** Moderate rhythmic and technical complexity.
- **High:** Original or more elaborate arrangement.

The slider should preserve:

- Melody and pitch contour.
- Key and harmonic compatibility.
- Musical phrasing.
- Overall rhythmic feel.

<!-- note 12 -->
# NOTE: Auto Drills

Task `SS-30-FT-DRILLS`, specification section 13.12.

7\. **Auto drills:** Automatically identifies the hardest bars in a composition and converts them into focused practice exercises.

- Isolates difficult passages.
- Creates looping exercises.
- Gradually increases tempo as accuracy improves.
- Supports hands, instruments, individual tracks, or multiple tracks.
- Generates simplified variations of difficult passages.
- Tracks accuracy, speed, and improvement.
- Automatically adjusts exercise difficulty.

<!-- note 13 -->
# NOTE: Energy Curve

Task `SS-30-FT-ENERGY`, specification section 13.13.

**Energy curve:** lets users draw the desired intensity over time. The system translates the curve into suggested MIDI changes across:

- **Note density:** More or fewer notes.
- **Register:** Higher or lower pitches.
- **Velocity:** Softer or harder playing.
- **Rhythmic activity:** More or less rhythmic movement.
- **Arrangement density:** Add or remove simultaneous notes and layers.

**Goal:** Shape the musical build-up, tension, climax and release without manually editing every note.

<!-- note 14 -->
# NOTE: Riff Find and Replace

Task `SS-30-FT-RIFF-REPLACE`, specification section 13.14.

**Riff find and replace:** finds every occurrence of a riff across the project and replaces it with another riff, automatically transposing it to match each occurrence's key.

<!-- note 15 -->
# NOTE: Riff Matchmaker

Task `SS-30-FT-RIFF-MATCH`, specification section 13.15.

**Riff matchmaker:** analyzes a selected riff and searches your local music library for riffs that could follow it naturally, matching key, scale, rhythm, tempo, groove, harmonic progression and melodic contour.

<!-- note 16 -->
# NOTE: Song Roadmap

Task `SS-30-FT-ROADMAP`, specification section 13.16.

**One-page roadmap:** Generates a compact, printable overview of the song showing riff names, section order, and repetition counts.

- **Riff names:** Assigns memorable names to each riff.
- **Section sequence:** Shows the order of riffs across the song.
- **Repeat counts:** Displays how many times each riff repeats.
- **Visual grouping:** Groups riffs into Intro, Verse, Chorus, Bridge, Solo and Outro.
- **Memory cues:** Adds short descriptions to distinguish similar riffs.
- **Navigation:** Shows where each riff starts and where it transitions to the next.

**Goal:** Memorize the entire song structure at a glance without reading the full sheet music.

<!-- note 17 -->
# NOTE: Band To Solo

Task `SS-30-FT-BAND-SOLO`, specification section 13.17.

**Band to solo:** Combines all instrument tracks into a single playable part, preserving the essential musical content while adapting notes, rhythms, and voicings to one instrument.

<!-- note 18 -->
# NOTE: Solo to Band

Task `SS-30-FT-SOLO-BAND`, specification section 13.18.

**Solo to band:** Automatically splits a piano part into separate instrument tracks, primarily accompaniment and bass, creating a playable ensemble arrangement.

<!-- note 19 -->
# NOTE: Reuseable Sections,Variations

Task `SS-30-FT-REUSE`, specification section 13.19.

Use **Reusable Sections (Instances)** with shared content and optional per-instance variations.

### **1. Reusable Section**

- Create a master section, e.g. `Verse`.
- Add multiple instances referencing the same master.
- Editing the master updates every instance.
- All instances share the same structure and content by default.

### **2. Section Variations**

Allow individual instances to override selected properties or content.

Example:

| Instance | Base section | Variation        |
| -------- | ------------ | ---------------- |
| Verse 1  | Verse        | Original lyrics  |
| Verse 2  | Verse        | Different lyrics |
| Verse 3  | Verse        | Different lyrics |

### **3. Editing Behavior**

- **Edit master:** Changes propagate to all instances.
- **Edit instance content:** Changes only that instance.
- **Edit shared structure:** Changes propagate to all instances.
- **Override instance property:** Only that instance changes.
- **Reset override:** Instance returns to the master's value.

### **4. Recommended Structure**

Think of it as:

- **Template:** Defines the reusable section.
- **Instance:** A reference to the template.
- **Override:** An individual variation from the template.

This provides consistency while allowing Verse 1, Verse 2, and other instances to have different content without losing their shared structure.

<!-- note 20 -->
# NOTE: Music Score Diff Tool

Task `SS-30-FT-DIFF`, specification section 13.20.

## **MusicScoreDiff - WinMerge for Music**

A visual comparison and merging tool for musical scores, similar to **WinMerge**, but designed for MIDI, piano rolls, and sheet music.

### **1. Side-by-side comparison**

- Display two versions of a score side by side.
- Synchronize scrolling, zoom, playback position, and selection.
- Align measures, tracks, instruments, and musical sections.
- Highlight differences visually.

### **2. Difference detection**

Detect and highlight:

- Added or removed notes.
- Changed pitches.
- Changed velocities and note durations.
- Shifted note positions.
- Changed rhythms and quantization.
- Added, removed, or modified tracks.
- Changes to tempo, time signature, and key signature.
- Changes in automation and expression.

### **3. Visual difference highlighting**

9

- Green: Added notes.
- Red: Removed notes.
- Yellow: Modified notes.
- Blue: Moved notes.

### **4. Merge changes**

- Accept or reject individual changes.
- Copy changes from A to B or B to A.
- Merge selected tracks or measures.
- Preserve unrelated edits.
- Resolve conflicts when both versions modify the same musical material.

### **5. Comparison modes**

- **Musical diff:** Compare what is played (pitch, timing, duration, velocity).
- **Notation diff:** Compare how the music is written (rests, ties, beams, articulations, accidentals).
- **Structural diff:** Compare tracks, sections, measures, tempo, and arrangement.
- **Raw diff:** Compare underlying MIDI/MusicXML data.

### **6. Existing references**

This concept already has partial implementations:

- [MuseScore Score Comparison](https://musescore.org/en/print/book/export/html/281267?utm_source=chatgpt.com) — side-by-side comparison and highlighted changes.
- [musicdiff](https://github.com/gregchapman-dev/musicdiff?utm_source=chatgpt.com) — detailed notation comparison.
- [Music Score Diff](https://foscadiff.gitlabpages.inria.fr/demoRameau/?utm_source=chatgpt.com) — melodic and notation-based comparison.

**Scoreshaper opportunity:** Combine visual diff, musical diff, and actual two-way merging into one integrated workflow. Existing tools demonstrate comparison, but the WinMerge-style merge experience is the important extension.

<!-- note 21 -->
# NOTE: Daw Link

Task `SS-30-FT-DAW`, specification section 13.21.

**DAW link:** Provides bidirectional, real-time synchronization between the application and a DAW (Digital Audio Workstation).

- **MIDI sync:** Synchronizes notes, tracks, velocities and automation.
- **Timeline sync:** Keeps tempo, time signature, playhead and markers aligned.
- **Transport sync:** Shares play, pause, stop and loop controls.
- **Live updates:** Changes in either application are reflected in the other.
- **Track mapping:** Maintains correspondence between tracks and instruments.
- **Conflict handling:** Detects simultaneous edits and prevents accidental overwrites.
- **Low latency:** Minimizes synchronization delay during playback and editing.

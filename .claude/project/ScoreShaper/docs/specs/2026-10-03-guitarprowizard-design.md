# GuitarProWizard — Design Spec

> Historical: the approved 1.0 design (3 October 2026). The app has grown since (pitch, practice speeds, library, the Start tab); the current behaviour is in [README.md](../../../README.md), upkeep in [MAINTAINING.md](../../../MAINTAINING.md).

Status: approved, final · Date: 2026-10-03 · Deadline: complete, verified app within 2 hours of the development session's start.
This spec merges and replaces both earlier chats (Guitar Pro 8 MIDI batch export + Guitar Pro splitter). Where they disagree, this spec wins.

## 1. Product

1. Windows desktop app that batch-processes Guitar Pro files fully automatically: split songs into smaller files, find repeated Patterns, remove duplicates, change tracks, and save as Guitar Pro and/or MIDI.
2. Rule-based only: no manual per-file editing; the preview is read-only.
3. Made for musicians: plain musical words in the UI, no programming terms.
4. Does not use or automate the Guitar Pro program. Plain batch MIDI export = preset "Whole song → MIDI".
5. Source files are only read: never changed, moved or deleted.

## 2. Tech stack (approved dependencies — nothing else)

| Part | Choice |
|---|---|
| Language/runtime | C#, .NET 10 (SDK 10.0.401 installed), nullable + implicit usings on |
| UI | WPF (`net10.0-windows`), MVVM with CommunityToolkit.Mvvm |
| Score engine | AlphaTab NuGet **1.8.4** (latest stable, netstandard2.0, MPL-2.0): reads .gp3/.gp4/.gp5/.gpx/.gp, writes Guitar Pro 7 `.gp`, generates MIDI |
| Tests | xUnit |

Offline only; no external services.

## 3. Terms (use these words in UI and code)

| Term | Meaning |
|---|---|
| Bar | One measure. Every cut happens between bars, never inside one. |
| Part | One output piece = an ordered list of source bars → one `.gp` and/or `.mid` file. |
| Pattern | A block of 1+ whole bars whose music repeats. IDs `P1`, `P2`… by first appearance. Replaces "cell". |
| Section | Named stretch of a song, from Guitar Pro section markers or found from the music. |
| Output tracks | Tracks written to the output files. |
| Analysis tracks | Tracks used to find sections, empty bars and Patterns. |
| Empty bar | Bar with only rests in the tracks being checked. |
| Repeat block | Bars from a repeat start to its repeat end, including alternate endings. |

## 4. Input

| Setting | Default |
|---|---|
| Input folder | last used (saved) |
| Include subfolders | on |
| File types | .gp, .gpx, .gp5, .gp4, .gp3 (all on) |

Skipped automatically: hidden/system files, Office temp files (`~$*`), the output folder and its `_reports` folder when they sit inside the input folder.

## 5. Split

### 5.1 Methods (choose one)

| Method | Settings (default) | Behavior |
|---|---|---|
| Whole song | — | One part per song (plain conversion, track changes, duplicate removal). |
| Every N bars | Bars per part (16) | Cut every N bars. |
| By sections | Use section markers (on); Find sections from the music (on) | One part per section (see 5.3). |
| By repeats | — | Each repeat block is a part; bars between repeat blocks form parts. Disabled when "Write out repeats" is on. |
| Equal parts | Number of parts (4) | N parts with near-equal bar counts. |
| By empty bars | Empty bars in a row (2) | Runs of at least that many empty bars (analysis tracks) cut the song; the run itself is left out, except bars where an output track still plays. |
| Every N beats (added after delivery) | Beats per part (2, 1-64) | Every bar is cut into parts of N quarter beats, saved as short bars (e.g. 2/4); parts never cross a bar line and the 5.2 rules are not used. A cut is left out when a note of a written pitched track sounds across it or continues into it (tie, slide, hammer-on, slur) or it falls inside a tuplet, so notes are never shortened; rests across a cut are split, drum hits and notes of unwritten tracks may be shortened. Each output file group is cut on its own copy, so only its own notes can stop a cut. |

### 5.2 Rules for every method (replaces "Hybrid")

| Rule | Default | Behavior |
|---|---|---|
| Minimum bars per part | 4 | A shorter part joins the previous part (the first part joins the next). |
| Maximum bars per part | 32 | A longer part is cut at the best boundary inside it (section > repeat > every-4-bars grid), else at the maximum. |
| Snap to a section/repeat boundary within ± bars | 2 | Used by Every N bars and Equal parts. 0 = off. |
| Keep repeat blocks whole | on | Never cut inside a repeat block, unless the block is longer than the maximum (then warn). |
| Allow a shorter last part | on | Off → a short last part joins the previous part. |
| Leave out empty bars at start and end | on | Empty bars (empty in **all output tracks**) before the first note and after the last note are left out. Silent bars in the middle stay, so backing tracks and per-track files keep the song's timing (changed after delivery; it used to remove every empty bar). |
| Write out repeats | off | On → repeat signs and alternate endings become plain bars before anything else. Endings play in turn ("1.", "2.", "3."), an ending lasts until its repeat sign or the next ending, and a repeat without a start sign repeats from after the previous repeat (refined after delivery). D.C./D.S./Coda jumps are not written out (warning). |

- Output bar numbers always start at 1; reports show the original bar numbers.
- Every part is named after the section where it starts (all methods).

### 5.3 Finding sections (no external tools; deterministic)

1. Section markers are always boundaries (when on) and give the section names.
2. In stretches without markers, candidate boundaries earn points: repeat start/end, double bar line, key or time-signature change, edge of an empty-bar run → 3; tempo change, start of a repeated Pattern (at least the minimum Pattern length) → 2; every 4 bars from the last boundary → 1.
3. Walk from the start: take the highest-scoring candidate between the minimum and maximum part length (tie → earliest). The 4-bar count alone is no sign: without another sign nothing is cut when at most 16 bars are left (or the longest part, if that is shorter; a pickup bar comes on top); else the cut comes after the largest multiple of 4 bars up to 16 and the longest part, going back in steps of 4 so that the shortest part remains. When the shortest part is above 16 or no multiple fits: the first 4-bar place, or else a cut near the maximum.
4. Names: marker text; otherwise "Section A", "Section B"… Sections with the same music (current match settings) share a letter and get a number: "Section A 2".
5. Section finding never merges or removes sections. Verse 1 and Verse 2 stay separate unless duplicate removal finds them identical under the match settings.
6. The preview and report show why each boundary was chosen: marker, repeat, music, every N, empty bars.

## 6. Patterns and duplicate removal

### 6.1 Matching

| Setting | Default | Meaning |
|---|---|---|
| Compare | Notes and rhythm | "Exact" also compares playing techniques (bends, slides, hammer-ons, palm mute, harmonics, ghost/dead notes, accents…) and dynamics. Lyrics, chord names, text and fingering are never compared. |
| Transposed copies count as the same | off | Same music shifted by any number of semitones. |
| Octave copies count as the same | off | Same music shifted by whole octaves only. |
| Similarity | 100% | Share of notes (position, length, pitch) that must match; below 100% = "nearly the same" (range 50–100). |
| Same music on different tracks gets the same Pattern ID | off | A Pattern may match across tracks (e.g. bass doubling guitar); only Pattern IDs change, duplicate removal always compares a part's tracks together; drums never match pitched tracks. |
| Pattern length | 2–16 bars | Allowed range 1–64. |

- The shift for transposed/octave matching is measured over the whole block, not per bar.
- Drum tracks are never transposed (their "pitch" is the drum sound).
- Pattern finding always runs (for the report and the `{pattern}` name variable), even when removal is off.

### 6.2 Removal

| Setting | Default |
|---|---|
| Remove duplicates | Both — Off / In the whole song / After splitting / Both / Repeated parts only (added after delivery: drops whole parts that sound like an earlier part, never cuts inside a part) |
| Copies to keep | 1 |
| Keep | First copies (or Last copies) |

- **In the whole song** (before splitting): scan bars left to right; at each bar take the longest block (max → min length) that matches an earlier non-overlapping block → that is a repeat of its Pattern; jump past it. Keep the chosen copies of each Pattern, leave out the others. Example: `A A A B B C C → A B C`.
- **After splitting**: first remove repeats inside each part the same way, then drop any part whose music matches an earlier part (report: "same as Part 2").
- A repeat block is removed only as a whole, never partly.
- After removal: ties into removed bars are cleared; the first bar after a gap gets the tempo, time and key in effect; a section marker on a removed bar moves to the next kept bar.

## 7. Tracks

### 7.1 Track rule (one syntax wherever tracks are chosen)

- Empty or `All` → all tracks.
- Instrument families: `Guitars, Bass, Drums, Keys, Vocals, Strings, Winds, Synth, Other` — from the track's instrument sound; drum tracks → Drums; names containing "vocal", "voice" or "vox" → Vocals.
- Track numbers: `#1`, `#2-4`. Name text in quotes: `"Lead"` (name contains it, any case).
- Combine with commas: `Guitars, "Keys 2", #5`. Invalid rule → clear error next to the field.

### 7.2 Which tracks

| Setting | Default |
|---|---|
| Keep tracks (output tracks) | All |
| Analysis uses | Output tracks — or All tracks / a track rule. One setting drives section finding, empty-bar cutting, Pattern finding, matching and duplicate removal. |
| Output files | All output tracks together — or One file per track / One file per instrument family |

Every output file from one source has the same track set (except one file per track/family). Everything works for any instrument: guitar, bass, drums, piano, vocals…

### 7.3 Track operations (ordered list; each row = operation + track rule + settings + When)

| Operation | Settings | Result |
|---|---|---|
| Remove | rule | Matching tracks removed. |
| Keep only | rule | Other tracks removed. |
| Duplicate | rule, copies (1) | Exact copies named "<name> (copy)". |
| Rename | rule, replace text → with | |
| Reorder | family order, e.g. `Vocals, Guitars, Keys, Bass, Drums` | Matching tracks first in that order; others keep their order. |
| Merge | rule, new name (first track's name) | One track; each source track's notes become a separate voice (max 4 voices per bar). Different string tunings → notes re-fretted to the first track's tuning. Drums mixed with pitched tracks, more than 4 voices, or notes that cannot be placed → this file fails with a clear reason (never silent loss). |
| Split by pitch | rule; split note (C4) **or** ranges (`E1-B2, C3-B4, C5-`) | Each matching track becomes one track per range: "<name> (Low)" / "(High)" or "<name> (C3-B4)". Each note goes to the range holding its sounding pitch; the split note belongs to the upper range; tab strings/frets are kept; drums split by drum sound number. |

- When: **Before split** → splitting and Pattern finding see the changed tracks; one file per track/family before split → each track/family is split and de-duplicated on its own. **After split** → splitting uses the original tracks, then each part is changed.
- Note names: C4 = middle C = MIDI 60; sharps and flats allowed (C#4, Db4).

## 8. Keep in output

- Always kept: instrument sounds, tuning, capo, tempo and tempo changes, time and key signatures, clefs, track settings (volume, pan, color), song info (title, artist, album…), triplet feel.
- Optional, all on by default: Lyrics · Chord names and diagrams · Section markers · Dynamics · Playing techniques.

## 9. Output

| Setting | Default |
|---|---|
| Output folder | last used (saved); must differ from the input folder |
| Format | Guitar Pro + MIDI — or Guitar Pro / MIDI |
| Folder per song | on → `<output>/<same subfolders as input>/<song>/` |
| Folder per track/family | on (only with one file per track/family) |
| File name template | `{song} - {part:00} - {section}` |
| If a file exists | Skip — or Overwrite / Add number |

- Variables: `{song}` file name, `{title}` song title, `{part}`, `{parts}` total, `{section}`, `{start}` `{end}` original bars, `{track}` track or family name, `{pattern}` main Pattern ID. `{part:00}` pads with zeros. Empty variables and leftover separators are removed; invalid file-name characters become `_`.
- Guitar Pro output = Guitar Pro 7 `.gp` (opens in GP7 and GP8). MIDI = Standard MIDI File type 1 `.mid`, one per part, all output tracks.
- Write to a temporary file, validate, then rename: no half-written files.

## 10. Run, preview, report, presets

- **Preview** (read-only): runs everything except writing. Table per file: parts, original bars, section, Patterns, removed duplicates, tracks, file names, warnings.
- **Process / Cancel / Open output folder.** Progress shows `23 / 147`, current file, Successful / Failed / Skipped counts, and a log area. UI stays responsive (background work, progress reporting, cancellation token).
- **Time estimates for every operation** that can take over 1 second (folder scan, Preview, Process, Cancel): progress bar, elapsed time and "about 3 min 20 s left", updated every second; the CLI prints the same line.
    - Work per file = its size in bytes; a running file counts by step (load 10%, analyze 30%, write 60% split evenly over its parts).
    - Speed = finished work ÷ elapsed wall time, smoothed over recent seconds (this also covers parallel files). Time left = remaining work ÷ speed.
    - Show "Estimating…" until 2 files finished or 3 seconds passed; never negative, no wild jumps. Cancel shows "Stopping after the current file…".
    - Accuracy target: within ±20% of the real finish time once 10% of the work is done. The log records estimate vs actual at 25/50/75%, and the summary shows total time.
- File status: Pending, Processing, Success, Skipped, Failed, Cancelled. One bad file never stops the batch. Cancel stops before the next part/file and leaves finished files intact.
- **Parallel files**: on, every core but one (all on 1-2 core PCs), and no more songs than half the PC's memory allows at about 700 MB each; the biggest files start first. alphaTab loads still run one at a time (changed after delivery; it used half the cores).
- **Validate outputs** (on): bar, track and note counts match the plan; no bar lost or duplicated except by duplicate removal; repeat signs and alternate endings complete; the `.gp` reopens with alphaTab; the `.mid` reopens with DryWetMIDI's strict reader (added after delivery). Failure → Failed with the reason, and the invalid output is deleted. Never report success that was not verified.
- **Report** per batch in `<output>/_reports/<yyyy-MM-dd_HH-mm-ss>/`: `report.csv` (one row per part, sorted by source then part: source, outputs, status, original bars, section, Patterns, same as, tracks, warnings, time taken) and `log.txt` (timestamps, errors). Replaces the earlier "manifest".
- **Input validation**: numbers in range, minimum ≤ maximum, folders exist and differ, note names and track rules parse. Problems show next to the field and disable Process (the CLI exits with the message).
- **Settings**: last settings restored at start; "Save as preset" stores user presets; all in `%AppData%\GuitarProWizard\`.

Built-in presets (everything not listed = defaults):

| Preset | Settings |
|---|---|
| Split + match + remove duplicates (default) | Every 16 bars, duplicates Both, Guitar Pro + MIDI |
| Whole song → MIDI | Whole song, duplicates Off, MIDI only |
| Every 8 / 16 / 32 bars | Every N bars, duplicates Off |
| By sections · By repeats · By empty bars · Equal parts | That method, duplicates Off |
| Remove duplicate Patterns | Whole song, duplicates In the whole song |
| One file per instrument | Whole song, one file per instrument family |
| Split track by pitch | Whole song, Split by pitch `Guitars, Keys` at C4, Before split |
| Merge tracks | Whole song, Merge `Guitars`, Before split |
| Added after delivery (user request): | |
| Every 4 bars | Every N bars (4), duplicates Off |
| Practice loops: 4 bars, each once | Every 4 bars, duplicates Repeated parts only |
| Each section once | By sections, duplicates Repeated parts only |
| Remove duplicate Patterns in any key | Whole song, duplicates In the whole song, transposed and octave copies match |
| Whole song → Guitar Pro | Whole song, duplicates Off, Guitar Pro only |
| Whole song, repeats written out | Whole song, duplicates Off, Write out repeats |
| Plain notes only | Whole song, Guitar Pro only, keep no lyrics, chords, markers, dynamics or techniques |
| One file per track | Whole song, one file per track |
| Split guitar, bass and drums separately | Defaults, Keep tracks `Guitars, Bass, Drums`, one file per instrument family |
| Split every track separately · Split every instrument separately | Defaults, all tracks, one file per track / per instrument family |
| Every beat · Every 2 beats | Every N beats (1 / 2), duplicates Off |
| Every 2 beats, each once | Every N beats (2), duplicates Repeated parts only |
| Guitars only · Bass only · Drums only | Whole song, Keep tracks = that family |
| Backing track without guitars / bass / drums → MIDI | Whole song, MIDI only, Remove that family, Before split |
| Standard track order | Whole song, Reorder `Vocals, Guitars, Keys, Bass, Drums` |
| Custom | Whatever the user set |

### 10a. MIDI input (added after delivery, user request; package Melanchall.DryWetMidi.Nativeless 8.0.3 approved)

- File types `.mid` / `.midi` (one tick box, on by default); a file is treated as MIDI when it starts with `MThd`.
- MIDI → `MidiSong` (DryWetMIDI) → alphaTex text → alphaTab song → Guitar Pro 7 bytes; from there the normal pipeline (step 1 below) runs unchanged.
- One track per MIDI track and instrument; channel 10 = drums. Channels that set the same instrument are joined; channels that never set one stay apart. Names, programs, time signatures and tempos kept; a tempo change inside a bar is added at its place in the bar (changed after delivery).
- Grid of 24 steps per quarter note. Each beat of each track is straight (32nd notes) or triplet (16th-note triplets), chosen by which grid fits the note starts better (triplet only when its rounding error is at most half the straight error); triplet beats are written with `{tu 3}`. Up to 4 voices; long notes split into tied notes; bar lines tie notes over.
- Tempo marks below 1 BPM are removed on load with a warning (any input file), because alphaTab's MIDI writer runs away at tempo 0.
- Strings and frets chosen by the app: guitar E standard (7/8 strings when lower notes need them, then all strings tuned down), bass 4 strings (5 when needed, then tuned down), cheapest placement near the previous chord, max fret 24. Other families are written as pitched notes without tab.
- Anything shortened, joined or left out is reported as a warning on the file.

## 11. Pipeline per source file (deterministic order)

1. Load with alphaTab; unreadable → Failed with reason.
2. Write out repeats (if on).
3. Track operations marked Before split (may create one job per track/family).
4. Analyze: bar fingerprints (analysis tracks), empty bars, repeat blocks, sections, Patterns.
5. Duplicate removal in the whole song.
6. Split (method + rules).
7. Duplicate removal after splitting.
8. Track operations marked After split (may create one file per track/family).
9. Build each part's score; drop optional content per "Keep in output".
10. Validate, write `.gp`/`.mid`, reopen check.
11. Report rows and log lines.

## 12. Architecture

```
GuitarProWizard.sln
src/GuitarProWizard.Core/        net10.0, all logic, no UI
    Settings/     settings + defaults, presets, settings store
    Loading/      source scanner, score reader (alphaTab load / fresh copy)
    Music/        bar fingerprints, note names, instrument families, track rules
    Analysis/     empty bars, repeat blocks, sections, Pattern finder + matcher
    Splitting/    one class per method + shared split rules
    Duplicates/   duplicate remover (both stages)
    Tracks/       one class per track operation + output-file modes
    Building/     score builder (new score from a bar list + track plan), repeat writer
    Export/       Guitar Pro writer, MIDI writer, file namer
    Validation/   output validator
    Batch/        batch processor, progress, report writer, run log
src/GuitarProWizard.App/         net10.0-windows WPF (MVVM)
src/GuitarProWizard.Cli/         net10.0 console: --input --output [--preset "<name>"] [--settings <file>] [--dry-run]
tests/GuitarProWizard.Tests/     xUnit
input/    user's test songs (git-ignored)    output/   run results (git-ignored)
```

- Main data: a song analysis (score, empty bars, repeat blocks, sections, Pattern occurrences) and part plans (part number, source bar list, section, Pattern IDs, "same as", track plan). Small interfaces: split method, track operation, score builder, writers.
- Keep Core free of UI code so the CLI, the app and the tests share it.

### alphaTab notes (top risks — prove them in the first 15 minutes)

- Confirm names by compiling, not by research: `ScoreLoader.LoadScoreFromBytes`, `Gp7Exporter.Export`, `MidiFileGenerator` + `AlphaSynthMidiFileHandler` + `MidiFile.ToBinary`, `Score.Finish(settings)`, `AlphaTexImporter` (small test songs).
- Fresh deep copy = load the source bytes again. Build a part as a new `Score`: copy song info and tracks/staves, re-add the chosen master bars and bars (`AddMasterBar` / `AddBar`) after clearing their previous/next links, then `Finish`.
- Fix-ups per part: tempo in effect goes on the first bar; ties crossing a gap are cleared; broken repeat blocks/alternate endings are closed or removed (warning); first bar is not a pickup bar unless it was source bar 1.
- Sounding pitch = the note's computed MIDI value (`RealValue`); drums use the drum sound number.
- Check that two files can load in parallel safely.

## 13. Quality

- Follow `.claude/CLAUDE.md`. Add `.editorconfig` (UTF-8, CRLF, 4 spaces) and `.gitignore` (`bin/`, `obj/`, `input/*`, `output/`). The user's songs are never committed.
- Build: 0 errors, 0 warnings.
- Unit tests (small songs built with alphaTex or code): scanning; naming and conflicts; every split method and rule; matching (exact, notes and rhythm, transposed, octave, similarity, drums, across tracks); duplicate removal (`A A A B B C C → A B C`, keep last, 2 copies, repeat blocks whole, tie cleanup); every track operation (note counts for pitch split and merge, rule parsing, families); score builder (tempo carry-over, `.gp` reopen, MIDI header); batch (bad file continues, cancel, skip existing, report rows); time estimator (fake clock: steady speed → exact, mixed file sizes, parallel files, "Estimating…" start, never negative).
- Live test: CLI over every file in `input/` (with subfolders) using presets "Split + match + remove duplicates", "Whole song → MIDI", "One file per instrument", "Split track by pitch"; check the report, reopen outputs, and confirm time estimates met the ±20% target in the log. Then launch the WPF app, run Preview and Process on `input/`, and check screenshots.

## 14. Milestones (2-hour time box; start time recorded in `PROGRESS.md`)

| Time | Milestone | Done when |
|---|---|---|
| 0:00–0:15 | M0 Setup + alphaTab spike | Solution builds; every file in `input/` loads; bars 1–4 of one song export to `.gp` + `.mid` and reopen. |
| 0:15–0:30 | M1 Contracts | Settings with defaults, data types, interfaces, score builder skeleton; committed. |
| 0:30–1:15 | M2 Parallel modules | A: Splitting + sections · B: Patterns + duplicates · C: Track operations · D: WPF UI — each in its own worktree with green build + tests. Main session: Building, Export, Validation, Batch, report, CLI. |
| 1:15–1:35 | M3 Integrate | Merged; full build + all tests green; CLI live test on `input/`. |
| 1:35–1:50 | M4 GUI live test | Screenshots of Preview and a finished batch checked. |
| 1:50–2:00 | M5 Final report | README with build/run steps; report delivered. |

After 1:45 only fixes and verification. Commit locally at every milestone; never push.

## 15. Known limits (state in README)

- Guitar Pro output is Guitar Pro 7 format; GP8-only details alphaTab cannot read are lost (warn when detected).
- MIDI comes from alphaTab, not Guitar Pro's own exporter, so playback can differ slightly.
- D.C./D.S./Coda jumps are not written out.
- Section finding from the music is a rule-based estimate; section markers always win.

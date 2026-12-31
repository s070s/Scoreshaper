# Audio input: research, measurements and one proposal (SS-AUDIO-RESEARCH)

Done 2026-12-06. Every number below was measured in this task on generated music (section 4); every licence fact
was read on the project's own page the same day (`research/audio/results/candidates.md` has each source link).

## 1. Summary

- **Single lines are good, full mixes are not.** pYIN (a method with no trained model) found single lines with
  these shares of found notes right / right notes found: clean guitar 98 / 100, distorted guitar 91 / 94, sung
  melody 97 / 100, bass 96 / 84, a fast 16th run 80 / 69, bends and slides 45 / 100. A full band mix (guitar, bass,
  drums) gives 52-70 / 71-73 with Basic Pitch on the whole audio, or 41-53 / 84-90 with Demucs stems first; most of
  a mix's notes would need checking by hand.
- **Licences are the real limit.** Basic Pitch (notes) is Apache-2.0 including its model file, but was trained partly
  on music that allows only non-commercial research. Demucs (stems) has no licence for its model weights at all: the
  author says he cannot grant one and that they likely fall under a non-commercial licence, so shipping them would
  need Meta's permission. Only the plain methods without a trained model (pYIN, the librosa beat finder, the drum and
  key methods written here) are clearly fine to sell, with their licence notices shipped. The owner decides the
  licence level (question 3).
- **Cross-check.** With only the licence-clean methods (pYIN and the spectrum method), 94-100 % of the notes both
  agree on were right on single lines, but they covered only 8-73 % of the right notes on guitar and bass (97 % on
  the sung melody): most guitar and bass notes stay unsure. Adding Basic Pitch does not raise that coverage; only a
  check that also uses Demucs reached 95-100 % on single guitar lines, and Demucs has no licence. In full mixes the
  sure notes were 67-90 % right, so a "sure" mark there must not be presented as certain.
- **Within the limits.** The heaviest pipeline (stems first) took 151-204 s for a 2.4-3.3 minute mix with 4 threads
  and at most 1.6 GB of memory; the others take 6-16 s per method and under 0.6 GB (PESTO 1 GB).
- **Recommended:** stage 1 offers audio input for **one instrument at a time** (single notes, bass, a sung melody,
  drums), with tempo and key, the cross-check and the review step; chords come only if the owner accepts the
  training-data doubt of Basic Pitch; full band mixes wait for a stem splitter that may be sold (section 7).

## 2. Limits (owner 8a)

Reference PC: a 4-core processor from about 2017, 8 GB RAM, no graphics card, Windows 10 or 11. Starting limits:
the whole add-on download at most about 500 MB, peak memory at most 4 GB, a 3-minute full mix done in at most
6 minutes. Measured on this PC (Intel Core i5-9600K from 2018, 6 cores, no graphics card used) with every method
limited to 4 threads, while another project's work shared the PC.

Proposed final limits: add-on download at most 150 MB (section 10 estimates stage 1 under 10 MB, stage 2 about
30 MB, about 115 MB with a stem splitter), peak memory at most 2 GB (measured 1.6 GB with Demucs), a 3-minute mix
at most 6 minutes (measured 3.4 minutes here with Demucs; the 2017 reference PC is estimated about 1.3 times slower,
about 4.5 minutes: to be checked on such a PC before release). Stage 1 alone stays far inside: 20-31 s and under
0.4 GB for a 38-second take.

## 3. Candidates

Full table with links to every licence text: `research/audio/results/candidates.md`. Short form:

| Step | Candidate | Code licence | Model licence and training data | Size | Verdict |
|---|---|---|---|---|---|
| Split into stems | Demucs htdemucs | [MIT](https://github.com/adefossez/demucs/blob/main/LICENSE) | [README](https://github.com/adefossez/demucs#license): the weight licence "is not clear", the author cannot grant one, models trained with Meta's internal songs likely fall under a non-commercial licence; trained on MUSDB18-HQ (research only) and 800 Meta songs | 84 MB model | out for selling without Meta's permission; measured for comparison |
| | Spleeter 2 stems (ONNX in sherpa-onnx) | [MIT](https://github.com/deezer/spleeter/blob/master/LICENSE); sherpa-onnx [Apache-2.0](https://github.com/k2-fsa/sherpa-onnx/blob/master/LICENSE) | not stated; private training data | 35 MB | licence doubt; splits only voice from the rest, so not measured (the test songs have no singer) |
| | Open-Unmix | MIT | best model non-commercial (CC BY-NC-SA 4.0) | - | out |
| | UVR MDX-Net, RoFormer models | MIT tools | weight licences not stated | 30-170 MB | out |
| Notes (any instrument) | Basic Pitch (Spotify) | [Apache-2.0](https://github.com/spotify/basic-pitch/blob/main/LICENSE) with a [NOTICE](https://github.com/spotify/basic-pitch/blob/main/NOTICE) to ship | the ONNX model file is in the Apache-2.0 repository and wheel; trained on GuitarSet, MAESTRO ([non-commercial](https://magenta.tensorflow.org/datasets/maestro)), Slakh, iKala, MedleyDB (non-commercial); GuitarSet, Slakh and iKala licences unconfirmed (Zenodo unreachable) | 0.23 MB ONNX | licence doubt (training data only); measured |
| | MT3 | Apache-2.0 | not stated; JAX only, no CPU figures | not stated | out |
| | YourMT3 | GPL-3.0 | checkpoints 361-758 MB | - | out (GPL, size) |
| | Omnizart | MIT | not stated; TensorFlow only (375 MB) and a C build | 2-23 MB | out on size and setup (owner chose not to download it) |
| | ByteDance piano | Apache-2.0 (README) | MAESTRO (non-commercial); archived | - | out |
| Single lines, voice | pYIN (librosa) | [ISC](https://github.com/librosa/librosa/blob/main/LICENSE.md) (notice to ship) | no trained model | in librosa | fits limits and selling; measured |
| | PESTO | LGPL-3.0 | not stated; trained on MIR-1K singing | 0.5 MB | licence doubt; measured |
| | CREPE, torchcrepe | MIT | not stated; MedleyDB (non-commercial) in training | 2-89 MB | licence doubt; not measured |
| Drums | ADTOF | CC BY-NC-SA 4.0 | non-commercial | - | out |
| | Band onsets (written here, librosa) | ISC (as above) | no trained model | none | fits; measured |
| Tempo, bars | beat_this (JKU) | [MIT](https://github.com/CPJKU/beat_this/blob/main/LICENSE) | [README](https://github.com/CPJKU/beat_this#license): weights MIT; authors warn some training audio is copyrighted or under limited Creative Commons licences | 8 MB (small) | licence doubt (low); measured |
| | librosa beat tracker | ISC (as above) | no trained model | none | fits; measured |
| | madmom, BeatNet | [BSD-2 code, models CC BY-NC-SA](https://github.com/CPJKU/madmom/blob/main/LICENSE) / [CC BY 4.0](https://github.com/mjhydri/BeatNet/blob/main/LICENSE) | models non-commercial / BeatNet depends on madmom | - | out |
| Key | key profiles on the found notes (written here) | own code; the profile numbers are published research data (Krumhansl, *Cognitive Foundations of Musical Pitch*, 1990) | no trained model | none | fits; measured (weak, section 5) |
| Reading audio in .NET | NAudio + Windows Media Foundation | NAudio [MIT](https://github.com/naudio/NAudio/blob/main/LICENSE); Media Foundation is part of Windows (nothing shipped; "N" editions need the Media Feature Pack) | - | under 1 MB | fits |
| Running models in .NET | ONNX Runtime | MIT ([NuGet package licence](https://api.nuget.org/v3-flatcontainer/microsoft.ml.onnxruntime/1.32.0/microsoft.ml.onnxruntime.nuspec); the GitHub repository did not answer on 2026-12-06), third-party notices to ship | - | about 15-20 MB native part (estimate) | fits |

## 4. Test set

Generated music only (no real artists' music, nothing from `input/`). `research/audio/make-test-set.mjs` writes each
case as MIDI with its right answers (`truth.json`: every note's pitch, start and end in seconds, bends, tempo, key);
`render-test-set.mjs` renders the mixes and stems with FluidSynth 2.6.3 and the GeneralUser GS 2.0.3 sound bank
(free for any use) at 44.1 kHz.

| Case | What it plays | Length |
|---|---|---|
| mono-clean | single-note line in 8ths, clean electric guitar | 16 bars, 100 BPM |
| mono-distorted | the same line, distorted guitar | 16 bars |
| fast-run | 16th-note run, clean guitar | 16 bars, 140 BPM |
| two-note | two-note chords (thirds), clean guitar | 16 bars |
| chords-clean | full strummed chords (Am F C G), acoustic guitar | 16 bars |
| chords-distorted | power chords, distorted guitar | 16 bars |
| bends-slides | every 4th note bent a whole step, every 4th slid a whole step | 16 bars |
| piano | melody in 8ths over held chords | 16 bars |
| sung-lead | long notes with vibrato, "voice oohs" sound | 16 bars |
| bass-line | bass line in 8ths | 16 bars |
| drums | rock groove with tom fills and crashes | 16 bars |
| test-track-01, -05, -11 | three of the 12 store demo songs (guitar, bass, drums), as stems and as the full mix | 80 bars, 96 / 120 / 132 BPM, 2.4-3.3 minutes |

Sound-bank instruments are cleaner than real recordings (no room, no string noise, perfect timing), so real audio
will score lower than this; the owner's own recordings with a known tab would show how much (question 1).

## 5. Measurements

Scored by `research/audio/evaluate.mjs`: a found note is right when its pitch is the same and it starts within
50 ms of a right note (each right note counts once). **Precision** = share of the found notes that are right;
**recall** = share of the right notes that were found. Drums count by hit and drum piece (kick, snare, hi-hat, tom,
cymbal). Methods:

- **whole-basicpitch**: Basic Pitch on the whole audio, with quiet overtones left out (a note 12, 19 or 24
  semitones above a louder note starting with it); **raw-** without that filter.
- **stems-basicpitch**: Demucs splits the audio into drums, bass, other and vocals; Basic Pitch on each pitched
  stem, band onsets on the drum stem. **truestems-basicpitch**: the same on the test set's own perfect stems, the
  best that "stems first" could ever give.
- **mono-pyin**, **mono-pesto**: a pitch track cut into notes (single lines only).
- **second-cqt**: a plain spectrum method written here (no trained model), the cross-check's independent second way.

Pitched notes, precision / recall in %:

| Case | whole-basicpitch | raw-whole-basicpitch | stems-basicpitch | truestems-basicpitch | mono-pyin | mono-pesto | second-cqt |
|---|---|---|---|---|---|---|---|
| mono-clean | 93 / 100 | 53 / 100 | 35 / 100 | - | **98 / 100** | 66 / 96 | 18 / 63 |
| mono-distorted | 58 / 97 | 43 / 97 | 22 / 98 | - | **91 / 94** | 56 / 16 | 16 / 74 |
| fast-run | **86 / 100** | 63 / 100 | 55 / 100 | - | 80 / 69 | 84 / 63 | 17 / 23 |
| bends-slides | 46 / 100 | 38 / 100 | 21 / 100 | - | 45 / 100 | 41 / 92 | 12 / 56 |
| bass-line | 41 / 66 | 28 / 66 | 19 / 83 | - | **96 / 84** | 13 / 18 | 5 / 8 |
| sung-lead | 78 / 100 | 78 / 100 | 11 / 100 | - | **97 / 100** | 64 / 94 | 94 / 97 |
| two-note | **86 / 100** | 47 / 100 | 39 / 100 | - | - | - | 22 / 60 |
| chords-clean | 68 / 53 | **75 / 94** | 25 / 69 | - | - | - | 34 / 52 |
| chords-distorted | 27 / 42 | 35 / 67 | 10 / 48 | - | - | - | 23 / 46 |
| piano | 67 / 90 | 66 / 95 | 34 / 91 | - | - | - | 34 / 46 |
| test-track-01 (mix) | 52 / 71 | 44 / 84 | 41 / 89 | 75 / 95 | - | - | 10 / 17 |
| test-track-05 (mix) | 70 / 73 | 50 / 86 | 43 / 84 | 90 / 96 | - | - | 14 / 20 |
| test-track-11 (mix) | 64 / 73 | 50 / 84 | 53 / 90 | 90 / 94 | - | - | 12 / 20 |

What this says:
- Basic Pitch finds nearly every note but adds the octave and twelfth of guitar notes as notes of their own; the
  overtone filter fixes that for single lines and two-note chords, and hurts full chords (whose octaves are real).
- pYIN is the best on single lines, bass and voice, and it needs no trained model.
- Bends and slides: the bent or slid-to pitch comes out as an extra note (Basic Pitch on the whole audio 46 % right,
  pYIN 45 %; the other methods lower).
- Distorted power chords are the hardest case (best 35 / 67).
- "Stems first" with Demucs finds more notes in a mix (84-90 %) but adds many wrong ones (41-53 % right): sound
  leaks between stems and each stem's leak is transcribed again. With perfect stems the same method reaches
  75-90 % / 94-96 %, so better splitting, not better transcription, is what a mix needs.
- On audio with one instrument, Demucs spreads it over several stems and the notes double; stems first only makes
  sense for mixes.

Drum hits, precision / recall in %:

| Case | band onsets, whole audio | band onsets, Demucs drum stem | band onsets, perfect drum stem |
|---|---|---|---|
| drums (alone) | 53 / 67 | 52 / 68 | - |
| test-track-01 | 50 / 93 | 69 / 93 | 61 / 91 |
| test-track-05 | 52 / 89 | 67 / 92 | 62 / 88 |
| test-track-11 | 54 / 91 | 69 / 89 | 64 / 87 |

The simple band method finds 89-93 % of the hits in a band mix and knows only kick, snare and hi-hat (toms and
cymbals are missed). On the whole audio (the licence-clean way) about half of what it finds is right (50-54 %); on
the Demucs drum stem about 2 in 3 (67-69 %). On audio without drums the Demucs drum stem still gave 160-509 false
hits; its level tells them apart (`research/audio/results/drum-levels.json`, `measure-drum-levels.py`): -27.8 dB or
lower against the mix when there are no drums, -7 to -8 dB when there are. A gate at -20 dB is part of stage 2.

Tempo (right within 4 %) and key:

| Case | Right | beat_this (small) | librosa | Key from Basic Pitch notes | Key from pYIN notes |
|---|---|---|---|---|---|
| test-track-01 | 96 | 96.8 right | 95.7 right | C minor, right | - |
| test-track-05 | 120 | 120.0 right | 117.5 right | F# minor, right | - |
| test-track-11 | 132 | 130.4 right | 129.2 right | F minor, right | - |
| drums | 100 | 100.0 right | 99.4 right | - | - |
| bass-line, bends-slides, two-note | 100 | right | right | 0 of 3 right | 0 of 2 right |
| mono-clean, mono-distorted, piano | 100 | 65 wrong, 200 double, 50 half | right | 1 of 3 right | 0 of 2 right |
| chords-clean, chords-distorted, sung-lead | 100 | half | half | 3 of 3 right | 1 of 1 right |
| fast-run | 140 | 375 wrong | 112 wrong | wrong | wrong |

With drums both beat finders are right; without drums half or double tempo is common (the user can fix it with one
choice), and a fast 16th run fooled both. The key is right on every demo song (a major key and its relative minor
count as one, as ScoreShaper does). On one instrument alone, the stage-1 way, the key from pYIN notes was right in
1 of 6 single lines: the generated lines wander without a clear home note, so this is a weak test, but stage 1 must
treat the key as a suggestion the user confirms.

Time and memory (4 threads; full table in `research/audio/results/tables.md`):

| Method | 38-second case | 2.4-3.3 minute mix | Peak memory |
|---|---|---|---|
| whole-basicpitch | 6-7 s | 10-12 s | 0.2-0.3 GB |
| mono-pyin | 8-9 s | - | 0.4 GB |
| mono-pesto | 12-14 s | - | 1.0 GB |
| stems-basicpitch (Demucs included) | 43-71 s | 151-204 s | 1.1-1.6 GB |
| band onsets (drums) | 6 s | 6 s (+ Demucs if from the stem) | 0.3-0.4 GB |
| beat_this / librosa tempo | 6-14 s / 7-16 s | 9-12 s / 7 s | 0.4-0.5 / 0.2-0.4 GB |

## 6. Cross-check (owner 6a)

Owner 6a asked for three ways on the same audio: (1) the whole audio; (2) stems first; (3) a second, different
model. A note all ways find (same pitch, start within 50 ms) is "sure", every other note is "unsure". Three
versions were measured; only the last two may be shipped.

**As asked, needs Demucs (which cannot be shipped):** (1) Basic Pitch on the whole audio; (2) Demucs stems, each
with Basic Pitch; (3) the plain spectrum method on every case and pYIN on single lines. "Two ways" = (1) and (2) only.

| Case | Second way | Sure notes that are right | Found notes left unsure | Right notes covered by sure notes |
|---|---|---|---|---|
| mono-clean | pYIN | 100 % | 7 % | 100 % |
| mono-distorted | pYIN | 98 % | 42 % | 95 % |
| fast-run | pYIN | 100 % | 41 % | 68 % |
| sung-lead | pYIN | 100 % | 22 % | 100 % |
| bass-line | pYIN | 84 % | 57 % | 59 % |
| bends-slides | pYIN | 58 % | 21 % | 100 % |
| two-note | spectrum | 95 % | 46 % | 60 % |
| chords-clean | spectrum | 86 % | 53 % | 32 % |
| chords-distorted | spectrum | 91 % | 79 % | 30 % |
| piano | spectrum | 97 % | 68 % | 41 % |
| test-track-01 / -05 / -11 (mix) | spectrum | 86 / 87 / 90 % | 90 / 84 / 85 % | 12 / 15 / 16 % |
| test-track-01 / -05 / -11 (mix) | two ways | 67 / 82 / 83 % | 25 / 19 / 23 % | 69 / 69 / 72 % |

**Stage 1 (licence-clean):** pYIN and the spectrum method only; a note both find is sure.

| Case | Sure notes that are right | Found notes left unsure | Right notes covered by sure notes |
|---|---|---|---|
| mono-clean | 100 % | 38 % | 63 % |
| mono-distorted | 98 % | 28 % | 73 % |
| fast-run | 94 % | 79 % | 17 % |
| bass-line | 100 % | 91 % | 8 % |
| bends-slides | 100 % | 75 % | 56 % |
| sung-lead | 100 % | 6 % | 97 % |

**Stage 2 without Demucs (may be shipped if the owner accepts Basic Pitch):** Basic Pitch on the whole audio, pYIN
on single lines (the spectrum method again on chords), and the spectrum method.

| Case | Sure notes that are right | Found notes left unsure | Right notes covered by sure notes |
|---|---|---|---|
| mono-clean | 100 % | 41 % | 63 % |
| mono-distorted | 98 % | 57 % | 70 % |
| fast-run | 100 % | 85 % | 18 % |
| bass-line | 100 % | 95 % | 8 % |
| bends-slides | 100 % | 74 % | 56 % |
| sung-lead | 100 % | 24 % | 97 % |
| two-note | 95 % | 46 % | 60 % |
| chords-clean | 86 % | 53 % | 32 % |
| chords-distorted | 91 % | 79 % | 30 % |
| piano | 97 % | 68 % | 42 % |
| test-track-01 / -05 / -11 (mix) | 82 / 79 / 79 % | 89 / 82 / 82 % | 12 / 15 / 16 % |

In both shippable versions the spectrum method limits how many notes can become sure: Basic Pitch does not raise the
coverage of single lines over stage 1. Only the Demucs version reached 95-100 % coverage on single guitar lines, and
it cannot be shipped.

What the app may state (BR-002): "In our tests with generated music, 94-100 % of the notes marked sure on a single
line were right; on guitar and bass many notes are left for you to check." For chords and mixes no such sentence:
either most notes stay unsure (spectrum way) or 1 in 6 to 1 in 3 "sure" notes is wrong (two ways). Bends made wrong
sure notes in the Demucs version (58 % right), so a bent note must stay unsure (section 9).

## 7. Recommended pipeline

**Stage 1, licence-clean (no trained model; the only condition is shipping the librosa ISC and NAudio MIT notices
in a third-party notices file):**

1. The user picks a sound file (WAV, MP3, FLAC, M4A through Windows Media Foundation) and says what it is: "single
   notes (guitar, bass, voice...)" or "drums".
2. Single notes: pYIN pitch track cut into notes (right / found: clean guitar 98 / 100, distorted 91 / 94, voice
   97 / 100, bass 96 / 84, fast 16th run 80 / 69, bends 45 / 100). Drums: band onsets for kick, snare and hi-hat
   (53 / 67 alone, 50-54 / 89-93 in a band mix).
3. Tempo and bars: librosa beat tracker (right on every case with drums and on most without; half or double tempo
   is offered as a one-click fix). Key from the notes as a suggestion the user confirms (right in 1 of 6 generated
   single lines; ScoreShaper's own key rule then applies).
4. Cross-check: pYIN and the spectrum method; agreed notes are sure (94-100 % right), the rest unsure; on guitar and
   bass most notes stay unsure (section 6), so the review step carries most of the work.
5. Notes become a MIDI file and go through ScoreShaper's MIDI import (section 8).

Measured: 20-31 s for a 38-second take (pYIN, spectrum method and beat finder one after another, each starting
Python and its libraries), under 0.4 GB. Download: a few MB of code plus the .NET libraries (no models).

**Stage 2, only with the owner's yes to the licence doubt (question 3):**

- Basic Pitch (ONNX, 0.23 MB, Apache-2.0 with its NOTICE shipped; doubt: non-commercial music in its training) as the
  main note finder for chords and as a further way in the cross-check (fast runs 86 / 100, two-note chords
  86 / 100, full clean chords 75 / 94 without the overtone filter). In the cross-check it keeps sure notes 95-100 %
  right on single lines and two-note chords but does not cover more notes than stage 1 (section 6).
- beat_this small (8 MB, MIT weights; low doubt: some training audio copyrighted) for tempo, bars and downbeats.
- Full mixes need a stem splitter. Demucs (measured here) has **no licence for its weights**: it may not be shipped
  unless Meta gives permission. With it, a band recording gave notes 41-53 % right and 84-90 % found: a draft that
  the user corrects. A splitter with a clear licence was not found (section 3), so full mixes stay out until one is.
- Measured: a 3.3-minute mix in 204 s and 1.6 GB on this PC.

Not recommended: PESTO (worse than pYIN on guitar, 1 GB of memory), Spleeter (splits only voice from the rest),
Omnizart, MT3, YourMT3, Open-Unmix, ADTOF, madmom (licence or size).

## 8. From notes to a ScoreShaper song (FR-006)

The add-on writes one MIDI file per song and the app reads it with the MIDI import it already has
(`MidiImporter.ToScore`: MIDI → alphaTex → song). So everything ScoreShaper already does for MIDI files works the same
for audio: bars, note lengths, tracks, strings and frets.

- **Tempo and bars:** the beat tracker gives the beats (and in stage 2 the first beat of each bar); the add-on writes
  them as the MIDI file's tempo (one tempo when the song is steady, a change where it drifts) and 4/4 unless the
  downbeats say 3/4 or 6/8. Notes keep their measured times; the existing rhythm grid (`RhythmGrid`) rounds them to
  written lengths per beat, including triplets, as it does for any MIDI file.
- **Tracks and names:** one track per instrument: "Guitar (from audio)", "Bass (from audio)", "Drums (from audio)",
  "Piano (from audio)", "Vocals (from audio)", with the matching General MIDI sound, so ScoreShaper's instrument
  families, presets and file names treat them like any other track.
- **Strings and frets (owner 7a):** guitar and bass tracks get strings and frets from ScoreShaper's tab planner
  (`TabPlanner.ChooseTuning`, `PlaceChord`): the same rules as for MIDI input, lowest effort for the hand.
- **What cannot be heard:** which string and fret a player used (the planner chooses one playable way), palm mutes,
  hammer-ons and pull-offs versus picked notes, let-ring, strum direction, ghost notes, and the tuning (the planner
  picks standard or a lower tuning from the lowest note). Bends and slides arrive as an extra note at the bent pitch
  (section 5). The app says so once on the song: "Made from audio: strings, frets and playing marks are ScoreShaper's
  choice, not the player's."

## 9. Review step (FR-007)

- A song made from audio is marked **"From audio, not checked"** in the results and in the song list; its file name
  gets no mark, so the user's files stay clean.
- Unsure notes are shown in the editor (SS-EDITOR-RESEARCH stage 1) in a second colour with a dotted outline; a key
  jumps to the next unsure note; keeping, moving, changing or deleting a note makes it sure. A counter shows
  "12 notes to check". A note that follows a bend or slide is always unsure.
- Rule: **a song with unchecked unsure notes does not enter a run** (Preview lists it as "needs checking: 12 notes").
  When the counter reaches 0 the mark becomes "From audio, checked" and the song is normal input.
- Owner question 2: should a button "Accept all unsure notes" exist?

## 10. Delivery (FR-008)

- **A separate free download:** "ScoreShaper Audio Add-on" as its own file on the same itch.io page (butler channel
  `windows-audio-addon`), free for buyers and for Demo users; the main zip stays the size it is now.
- **What it holds:** .NET code (pYIN, onsets, beats, key, cross-check, MIDI writing), NAudio, a third-party notices
  file (librosa ISC, NAudio MIT; in stage 2 also the Apache-2.0 text and Basic Pitch's NOTICE, beat_this MIT and
  ONNX Runtime's third-party notices), and in stage 2 ONNX Runtime with the Basic Pitch and beat_this models
  converted to ONNX. Estimated download: stage 1 under 10 MB, stage 2 about 30 MB (plus about 84 MB if a stem
  splitter like Demucs could ever be shipped); no Python, no PyTorch (the Python set-up used for measuring is about
  1 GB on disk and is not shipped).
- **Where it goes:** the user unzips it into the ScoreShaper folder (one folder, `Audio Add-on`). The app looks there
  when it starts; without it, the Audio button says "Get the free Audio Add-on" and opens the itch.io page.
- **Check:** the add-on holds a list of its files with SHA-256 sums; the app checks every file before the first use
  after an update and names a damaged or missing file ("Download the add-on again").
- **Demo edition:** audio input works in the Demo with the Demo's usual limit (10 saved songs per run), so people can
  try it on their own audio before buying.
- **Windows warning:** the add-on is not code-signed (owner rule), so Windows may warn the first time. Text for the
  itch.io install notes: "Windows may say it protected your PC. Click More info, then Run anyway. The add-on works
  offline and sends nothing anywhere."

## 11. What it cannot do

- Full band mixes: not offered until a stem splitter that may be sold exists; measured with Demucs they were drafts
  (41-53 % of the found notes right).
- Chords with distortion: at best 35 % right, 67 % found.
- Bends, slides and vibrato become extra notes; playing marks (mutes, hammer-ons, let-ring, harmonics) are not found.
- Which string and fret, and the tuning, are ScoreShaper's choice.
- Drums: only kick, snare and hi-hat in stage 1; toms and cymbals are missed.
- Tempo: half or double is common without drums; very fast runs can give a wrong tempo.
- All numbers come from clean sound-bank audio; real recordings will score lower (by how much is unknown until the
  owner's recordings are measured).

## 12. Draft build tasks (written properly by SS-V2-PLAN after the owner's yes)

1. AU-READ: read WAV, MP3, FLAC and M4A in .NET (NAudio and Media Foundation), mixed to mono and resampled; tests on
   generated files.
2. AU-PYIN: pYIN pitch track and note cutting in C# (ported from librosa, ISC), matching this research's numbers on
   the test set within 2 points.
3. AU-DRUMS-BEATS: band-onset drums, beat tracker and key in C#, same check.
4. AU-CROSS: cross-check and the sure / unsure mark stored with each note.
5. AU-MIDI: notes, tempo and bars to MIDI, then into `MidiImporter`; track names "(from audio)".
6. AU-UI: Audio button, file choice, "what is it" choice, progress with Stop, results marked "From audio".
7. AU-REVIEW: unsure notes in the editor and the "no unchecked notes in a run" rule (needs the editor's stage 1).
8. AU-PACK: the add-on zip, SHA-256 list, third-party notices file, the app finding and checking it, butler
   channel, itch.io texts.
9. AU-ACCURACY: the test set of this research run on every build of the add-on, failing on a drop of more than
   2 points.
10. Stage 2 only: AU-ONNX (Basic Pitch and beat_this in ONNX with the same numbers as here), AU-CHORDS (Basic Pitch
    for chords). AU-STEMS (mixes: stem split, drum gate at -20 dB, each stem transcribed) only once a stem splitter
    with a licence that allows selling exists.

## 13. Questions for the owner

1. Do you have your own recordings with a known tab (a guitar take and its Guitar Pro file)? They would show how
   much lower real audio scores than the generated test set. Without them the numbers above stay "on generated
   music only".
2. Should the editor have an "Accept all unsure notes" button? Yes = faster, but wrong notes may enter runs unseen;
   No = every unsure note is looked at once (recommended).
3. Licence level. (a) Recommended: stage 1 only, licence-clean: single notes, voice, bass and drums from one
   instrument at a time; no chords, no full mixes. (b) Also stage 2: chords with Basic Pitch and better tempo with
   beat_this; both have licences that allow selling, but their training used some research-only or copyrighted
   music (a lawyer's opinion would settle it; that costs money). Full band mixes stay out either way: Demucs has no
   licence for its weights. (c) No audio input.
4. Stage 1 takes one instrument at a time and leaves most guitar and bass notes for the user to check; is that
   useful enough to build?

**Owner answers 2026-12-06 (SS-AUDIO-OK):** 1. No own recordings: build on the generated test music. 2. The button is
always shown; pressing it is the user's choice (no separate setting). 3. Stage 1 now; stage 2 later, after written
permission from Spotify and JKU, a lawyer's opinion, or the owner accepting the training-music doubt. 4. Yes (follows
from choosing stage 1).

## 14. Running the measurements again (AC-002) and files

Kept in `research/audio/`: `midi-lib.mjs`, `make-test-set.mjs`, `render-test-set.mjs`, `transcribe.py`, `run-all.mjs`,
`evaluate.mjs`, `make-tables.mjs`, `measure-drum-levels.py`, and `results/` (`results.json`, `tables.md`,
`results-rerun.json`, `drum-levels.json`, `candidates.md`). Steps (the temp folder `%TEMP%\claude\ss-audio` = `<work>`):

1. Demo songs as MIDI: `node media-pipeline/make-songs.mjs <work>/songs/atex`, then the ScoreShaper CLI with
   `--preset "Whole songs as MIDI files"` into `<work>/songs/midi`.
2. `node make-test-set.mjs <work>/cases <work>/songs/midi`, then `node render-test-set.mjs <work>/cases
   <fluidsynth.exe> <GeneralUser-GS.sf2>`.
3. Python 3.12 with `uv`: `onnxruntime sherpa-onnx torch torchaudio pesto-pitch beat-this librosa soundfile demucs
   pretty_midi mir_eval resampy`, and `basic-pitch` with `--no-deps` (it would pull an old TensorFlow).
4. With `TORCH_HOME` and `SS_AUDIO_WORK` in `<work>`: `node run-all.mjs <work>/cases <work>/predictions
   <python.exe> [cases]` (31 minutes for all 14 cases), then `node evaluate.mjs <work>/cases <work>/predictions
   <work>/results.json` and `node make-tables.mjs <work>/results.json`.

Rerun check (AC-002) on mono-clean and two-note: every method gave the same numbers again except "stems first",
where Demucs is not bit-exact: the same right notes were found, and the total of found notes differed by 1-3 %
(365 vs 370, 332 vs 342).

Downloads used (owner's yes 2026-12-06), all in the temp folder and removed after this task: FluidSynth 2.6.3
(GitHub, LGPL-2.1, 2.7 MB), GeneralUser GS 2.0.3 (GitHub, free for any use, 32 MB), and from PyPI: torch 2.15
(127 MB), librosa 1.0.1 with numpy, scipy, numba and scikit-learn (about 100 MB), onnxruntime 1.32 (17 MB),
sherpa-onnx 2.0.3 (2.4 MB), basic-pitch 0.4.0, pesto-pitch 2.0.1, beat-this 1.1.0, demucs 4.1.0 (each under 1 MB),
plus the Demucs htdemucs model (81 MB on disk, Hugging Face; Demucs saves it in `%USERPROFILE%\.cache\huggingface`,
also removed) and the beat_this small model (8 MB, JKU). The Spleeter ONNX
model was approved but not fetched (not needed: no singer in the test songs).

# Generated audio test set

Eleven test cases for the Audio Add-on (the seven of stage 1 and the four chord cases of Audio 2), made from generated music only (never real artists' music, never
`input/`): `mono-clean`, `mono-distorted`, `fast-run`, `bends-slides`, `bass-line`, `sung-lead`, `drums`, and `two-note`, `chords-clean`, `chords-distorted`, `piano`. Each case is
16 bars of A minor with known right answers (`truth.json`). The scripts are ported from
`research/audio/` (SS-AUDIO-RESEARCH), and the cases are note for note the ones the research measured, so the
research numbers in `tests/GuitarProWizard.AudioAccuracy/baseline.json` stay comparable.

The rendered audio is never committed: it goes to `%TEMP%\claude\ss-audio-set` (Git Bash: `/tmp/claude/ss-audio-set`).

## Render the set

1. Download FluidSynth and the sound bank into the temp folder (they are not part of ScoreShaper and are deleted
   after use). Versions used so far:
   - FluidSynth 2.6.3 (LGPL-2.1): `https://github.com/FluidSynth/fluidsynth/releases/download/v2.6.3/fluidsynth-v2.6.3-win10-x64-cpp11.zip`
     (2.7 MB), unzipped to `%TEMP%\claude\ss-audio-tools\fluidsynth`.
   - GeneralUser GS 2.0.3 (free for any use, by S. Christian Collins):
     `https://github.com/mrbumpy409/GeneralUser-GS/raw/main/GeneralUser-GS.sf2` (32 MB), saved to
     `%TEMP%\claude\ss-audio-tools\soundbank`.
2. Write the MIDI files and the right answers:
   `node tests/audio-set/make-test-set.mjs "%TEMP%\claude\ss-audio-set"`
3. Render them to sound (CPU-heavy: through the wrapper; about 4 seconds on the dev PC). This writes `mix.wav` in
   every case folder, and `mix.flac` for `mono-clean`:
   `node ~/.claude/scripts/heavy.mjs -- node tests/audio-set/render-test-set.mjs "%TEMP%\claude\ss-audio-set" <fluidsynth.exe> <GeneralUser-GS.sf2>`

## Score a method

`dotnet run --project tests/GuitarProWizard.AudioAccuracy -- "%TEMP%\claude\ss-audio-set" "%TEMP%\claude\ss-audio-scores" truth`

The runner scores a method on the eleven cases and writes `scores-<method>.json` plus a copy of `baseline.json` (the
research numbers, in percent) into the output folder. The `truth` method hands back the right answers, so it must
score 100 / 100 on every case; it proves the rendered set and the scoring work. It also reads `mono-clean/mix.flac`
through the add-on and checks that its length equals the WAV's.

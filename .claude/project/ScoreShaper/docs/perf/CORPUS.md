# ScoreShaper stress corpus (SS-PERF-CORPUS, 2026-12-12)

The songs every SS-PERF task measures with: generated extreme songs plus the real library in `input/` (read-only).

## Generated stress songs

Make them (app repo, Release build first) into an empty temp folder, never into the repository:

```
dotnet build -c Release
tests/GuitarProWizard.Benchmarks/bin/Release/net10.0/GuitarProWizard.Benchmarks.exe corpus %TEMP%\claude\ss-corpus
```

(`dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- corpus <folder>` does the same.) The command writes 18 files,
opens each one through the Editor's open path (`EditorSongs.Open`) and exits 1 when a file does not give its expected
result. The generator is `tests/GuitarProWizard.Benchmarks/StressSongs.cs`; damaged files use a fixed seed, so every run
writes the same bytes.

| Case | Content | .gp | .mid |
|---|---|---|---|
| long-1000-bars-6-tracks | guitar, bass, keys, drums, guitar, keys | 788 KB | 796 KB |
| long-5000-bars-2-tracks | guitar, bass | 888 KB | 764 KB |
| wide-20-tracks-300-bars | guitar, bass, keys, drums repeated | 840 KB | 824 KB |
| dense-64ths-500-bars | 64 sixty-fourth notes per bar | 484 KB | 376 KB |
| drums-500-bars | 16th hits with two-note chords | 128 KB | 128 KB |
| tuplets-300-bars | triplet 8ths, quintuplet and septuplet 16ths per bar | 80 KB | 64 KB |
| changes-200-tempo-and-key | a tempo and a key change in each of 200 bars (checked in the .gp: 200 of each) | 32 KB | 24 KB |
| damaged-noise | 64 KB of noise (.mid: a MIDI header, then noise) | fails | fails |
| cut-short | the first half of long-1000-bars-6-tracks | fails | opens with "ends early" warning |

Expected results, all met on 2026-12-12:
- Every good file opens in the Editor path with no bar length problems.
- Damaged files fail with the plain message ("This is not a Guitar Pro, MIDI or MusicXML file..." or "This file ends too early...").
- The cut-short MIDI file keeps what it holds (4 of 6 tracks, 1000 bars) and warns. This is by design (`MidiFileReader.TolerantReading`).

The CLI run with "Whole songs as Guitar Pro files" over the 18 files gave Done 15 and Failed 3 (the three damaged files, with
the same plain messages). Two of the done files were marked "Done, check":
- cut-short.mid, with the "ends early" warning.
- dense-64ths-500-bars.mid: 1500 notes were left out, with a warning. The MIDI import grid stops at 32nd notes (`RhythmGrid`), so 64ths merge.

The app's MIDI files carry no key signature events (the changes song: 200 tempo events, 0 key events); the Guitar Pro files do.

First open times (Editor path, one cold Release run while other sessions used the PC; not the baseline, which SS-PERF-BASELINE
measures): long-1000 .gp 5.0 s (includes the one-time alphaTab warm-up), long-5000 .gp 4.9 s, wide-20 .gp 4.9 s,
wide-20 .mid 14.8 s, dense-64ths .gp 3.0 s; every other file under 2 s.

## The real library (`C:\Users\GS\Desktop\Metal`, read-only)

Owner 2026-12-13: the SS-PERF tasks read the library from `C:\Users\GS\Desktop\Metal`. It holds the same 1,162 songs as
`input/` plus the damaged `Joe Satriani - Mind Storm.gp4` (1,163 files, 92 MB), so the library run also covers one real
broken file. The figures below were taken on `input/`.

1,162 songs, 88.9 MB, one folder:

| Type | Songs | Median | Largest | Total |
|---|---|---|---|---|
| .gp5 | 582 | 88 KB | 336 KB | 53.6 MB |
| .gp (7/8) | 201 | 40 KB | 379 KB | 11.1 MB |
| .gp4 | 185 | 49 KB | 252 KB | 9.8 MB |
| .gp3 | 112 | 45 KB | 310 KB | 5.5 MB |
| .gpx | 82 | 92 KB | 349 KB | 9.0 MB |

Sizes: 41 under 20 KB, 361 at 20-50 KB, 456 at 50-100 KB, 292 at 100-300 KB, 12 at 300 KB or more. The largest is
Symphony X - Iconoclast (ver 4).gp at 379 KB.

Scenarios for the batch and memory tasks (SS-PERF-BATCH, SS-PERF-MEMORY):
- **Full library run:** the CLI over all of `input/` with each MAINTAINING.md "Library check" preset; output to an empty temp
  folder. Measure total time, songs per second and peak memory.
- **Largest songs:** the 12 files of 300 KB or more, for open, render and Editor timings.
- **Open and close:** 50 songs taken in name order from `input/`, opened and closed one after another in the Editor path,
  memory read after each 10.

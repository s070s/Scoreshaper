Pitched notes, precision / recall in % (start within 50 ms, same pitch):

| Case | whole-basicpitch | raw-whole-basicpitch | stems-basicpitch | truestems-basicpitch | mono-pyin | mono-pesto | second-cqt |
|---|---|---|---|---|---|---|---|
| bass-line | 41 / 66 | 28 / 66 | 19 / 83 | - | 96 / 84 | 13 / 18 | 5 / 8 |
| bends-slides | 46 / 100 | 38 / 100 | 21 / 100 | - | 45 / 100 | 41 / 92 | 12 / 56 |
| chords-clean | 68 / 53 | 75 / 94 | 25 / 69 | - | - | - | 34 / 52 |
| chords-distorted | 27 / 42 | 35 / 67 | 10 / 48 | - | - | - | 23 / 46 |
| fast-run | 86 / 100 | 63 / 100 | 55 / 100 | - | 80 / 69 | 84 / 63 | 17 / 23 |
| mono-clean | 93 / 100 | 53 / 100 | 35 / 100 | - | 98 / 100 | 66 / 96 | 18 / 63 |
| mono-distorted | 58 / 97 | 43 / 97 | 22 / 98 | - | 91 / 94 | 56 / 16 | 16 / 74 |
| piano | 67 / 90 | 66 / 95 | 34 / 91 | - | - | - | 34 / 46 |
| sung-lead | 78 / 100 | 78 / 100 | 11 / 100 | - | 97 / 100 | 64 / 94 | 94 / 97 |
| test-track-01 | 52 / 71 | 44 / 84 | 41 / 89 | 75 / 95 | - | - | 10 / 17 |
| test-track-05 | 70 / 73 | 50 / 86 | 43 / 84 | 90 / 96 | - | - | 14 / 20 |
| test-track-11 | 64 / 73 | 50 / 84 | 53 / 90 | 90 / 94 | - | - | 12 / 20 |
| two-note | 86 / 100 | 47 / 100 | 39 / 100 | - | - | - | 22 / 60 |

Drum hits, precision / recall in % (start within 50 ms, same drum piece):

| Case | drums-bands-whole | drums-bands-stem | stems-basicpitch | truestems-basicpitch |
|---|---|---|---|---|
| bass-line | - | - | no drums; 396 false hits | - |
| bends-slides | - | - | no drums; 294 false hits | - |
| chords-clean | - | - | no drums; 291 false hits | - |
| chords-distorted | - | - | no drums; 292 false hits | - |
| drums | 53 / 67 | 52 / 68 | - | - |
| fast-run | - | - | no drums; 509 false hits | - |
| mono-clean | - | - | no drums; 381 false hits | - |
| mono-distorted | - | - | no drums; 160 false hits | - |
| piano | - | - | no drums; 284 false hits | - |
| sung-lead | - | - | no drums; 260 false hits | - |
| test-track-01 | 50 / 93 | 69 / 93 | 69 / 93 | 61 / 91 |
| test-track-05 | 52 / 89 | 67 / 92 | 67 / 92 | 62 / 88 |
| test-track-11 | 54 / 91 | 69 / 89 | 69 / 89 | 64 / 87 |
| two-note | - | - | no drums; 202 false hits | - |

Tempo found (right within 4 %; "x2" or "/2" = double or half) and key from the found notes:

| Case | Right tempo | beat_this | librosa | Key from Basic Pitch notes | Key from pYIN notes |
|---|---|---|---|---|---|
| bass-line | 100 | 100.0 (right) | 99.4 (right) | G major (wrong) | G major (wrong) |
| bends-slides | 100 | 100.0 (right) | 99.4 (right) | D minor (wrong) | D minor (wrong) |
| chords-clean | 100 | 50.0 (half/double) | 49.7 (half/double) | C major (right) | - |
| chords-distorted | 100 | 50.0 (half/double) | 49.7 (half/double) | C major (right) | - |
| drums | 100 | 100.0 (right) | 99.4 (right) | - | - |
| fast-run | 140 | 375.0 (wrong) | 112.3 (wrong) | D minor (wrong) | D minor (wrong) |
| mono-clean | 100 | 65.2 (wrong) | 99.4 (right) | G major (wrong) | G major (wrong) |
| mono-distorted | 100 | 200.0 (half/double) | 99.4 (right) | G major (wrong) | G major (wrong) |
| piano | 100 | 50.0 (half/double) | 99.4 (right) | C major (right) | - |
| sung-lead | 100 | 50.0 (half/double) | 49.7 (half/double) | C major (right) | C major (right) |
| test-track-01 | 96 | 96.8 (right) | 95.7 (right) | C minor (right) | - |
| test-track-05 | 120 | 120.0 (right) | 117.5 (right) | F# minor (right) | - |
| test-track-11 | 132 | 130.4 (right) | 129.2 (right) | F minor (right) | - |
| two-note | 100 | 100.0 (right) | 99.4 (right) | F major (wrong) | - |

Cross-check (whole audio, Demucs stems, second way): sure notes and how many of them are right:

| Case | Second way | Notes found | Sure | Sure and right (%) | Unsure (% of found) | Right notes covered by sure (%) |
|---|---|---|---|---|---|---|
| bass-line | stage 1: pYIN + spectrum only | 113 | 10 | 100 | 91 | 8 |
| bass-line | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 205 | 10 | 100 | 95 | 8 |
| bass-line | none (two ways) | 205 | 200 | 43 | 2 | 66 |
| bass-line | spectrum | 205 | 25 | 40 | 88 | 8 |
| bass-line | pYIN | 205 | 89 | 84 | 57 | 59 |
| bends-slides | stage 1: pYIN + spectrum only | 142 | 36 | 100 | 75 | 56 |
| bends-slides | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 140 | 36 | 100 | 74 | 56 |
| bends-slides | none (two ways) | 140 | 137 | 47 | 2 | 100 |
| bends-slides | spectrum | 140 | 43 | 84 | 69 | 56 |
| bends-slides | pYIN | 140 | 111 | 58 | 21 | 100 |
| chords-clean | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 139 | 65 | 86 | 53 | 32 |
| chords-clean | none (two ways) | 139 | 133 | 71 | 4 | 53 |
| chords-clean | spectrum | 139 | 65 | 86 | 53 | 32 |
| chords-distorted | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 150 | 32 | 91 | 79 | 30 |
| chords-distorted | none (two ways) | 150 | 144 | 28 | 4 | 42 |
| chords-distorted | spectrum | 150 | 32 | 91 | 79 | 30 |
| fast-run | stage 1: pYIN + spectrum only | 220 | 47 | 94 | 79 | 17 |
| fast-run | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 297 | 45 | 100 | 85 | 18 |
| fast-run | none (two ways) | 297 | 293 | 87 | 1 | 100 |
| fast-run | spectrum | 297 | 62 | 98 | 79 | 24 |
| fast-run | pYIN | 297 | 174 | 100 | 41 | 68 |
| mono-clean | stage 1: pYIN + spectrum only | 130 | 81 | 100 | 38 | 63 |
| mono-clean | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 137 | 81 | 100 | 41 | 63 |
| mono-clean | none (two ways) | 137 | 132 | 97 | 4 | 100 |
| mono-clean | spectrum | 137 | 81 | 100 | 41 | 63 |
| mono-clean | pYIN | 137 | 128 | 100 | 7 | 100 |
| mono-distorted | stage 1: pYIN + spectrum only | 132 | 95 | 98 | 28 | 73 |
| mono-distorted | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 213 | 92 | 98 | 57 | 70 |
| mono-distorted | none (two ways) | 213 | 206 | 60 | 3 | 97 |
| mono-distorted | spectrum | 213 | 99 | 92 | 54 | 71 |
| mono-distorted | pYIN | 213 | 124 | 98 | 42 | 95 |
| piano | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 236 | 76 | 97 | 68 | 42 |
| piano | none (two ways) | 236 | 225 | 70 | 5 | 89 |
| piano | spectrum | 236 | 75 | 97 | 68 | 41 |
| sung-lead | stage 1: pYIN + spectrum only | 33 | 31 | 100 | 6 | 97 |
| sung-lead | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 41 | 31 | 100 | 24 | 97 |
| sung-lead | none (two ways) | 41 | 40 | 80 | 2 | 100 |
| sung-lead | spectrum | 41 | 31 | 100 | 24 | 97 |
| sung-lead | pYIN | 41 | 32 | 100 | 22 | 100 |
| test-track-01 | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 2169 | 239 | 82 | 89 | 12 |
| test-track-01 | none (two ways) | 2169 | 1628 | 67 | 25 | 69 |
| test-track-01 | spectrum | 2169 | 226 | 86 | 90 | 12 |
| test-track-05 | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 1672 | 304 | 79 | 82 | 15 |
| test-track-05 | none (two ways) | 1672 | 1351 | 82 | 19 | 69 |
| test-track-05 | spectrum | 1672 | 274 | 87 | 84 | 15 |
| test-track-11 | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 1820 | 321 | 79 | 82 | 16 |
| test-track-11 | none (two ways) | 1820 | 1396 | 83 | 23 | 72 |
| test-track-11 | spectrum | 1820 | 282 | 90 | 85 | 16 |
| two-note | stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum | 149 | 81 | 95 | 46 | 60 |
| two-note | none (two ways) | 149 | 145 | 88 | 3 | 100 |
| two-note | spectrum | 149 | 81 | 95 | 46 | 60 |

Time (s) and peak memory (MB) per method, 4 threads:

| Case | drums-bands-stem | drums-bands-whole | mono-pesto | mono-pyin | raw-whole-basicpitch | second-cqt | stems-basicpitch | tempo-beatthis | tempo-librosa | truestems-basicpitch | whole-basicpitch |
|---|---|---|---|---|---|---|---|---|---|---|---|
| bass-line | - | - | 14 s, 1006 MB | 8 s, 364 MB | 6 s, 210 MB | 5 s, 218 MB | 61 s, 1154 MB | 8 s, 396 MB | 16 s, 273 MB | - | 6 s, 210 MB |
| bends-slides | - | - | 14 s, 1014 MB | 9 s, 364 MB | 6 s, 210 MB | 6 s, 219 MB | 71 s, 1153 MB | 14 s, 391 MB | 7 s, 224 MB | - | 7 s, 209 MB |
| chords-clean | - | - | - | - | 6 s, 210 MB | 6 s, 217 MB | 49 s, 1170 MB | 7 s, 390 MB | 7 s, 223 MB | - | 6 s, 211 MB |
| chords-distorted | - | - | - | - | 6 s, 210 MB | 6 s, 218 MB | 53 s, 1137 MB | 7 s, 391 MB | 7 s, 222 MB | - | 6 s, 209 MB |
| drums | 71 s, 1253 MB | 6 s, 254 MB | - | - | - | - | - | 8 s, 410 MB | 7 s, 246 MB | - | - |
| fast-run | - | - | 12 s, 856 MB | 8 s, 325 MB | 6 s, 202 MB | 5 s, 210 MB | 43 s, 1146 MB | 7 s, 383 MB | 7 s, 214 MB | - | 6 s, 202 MB |
| mono-clean | - | - | 13 s, 1033 MB | 9 s, 365 MB | 6 s, 209 MB | 5 s, 218 MB | 46 s, 1179 MB | 7 s, 390 MB | 7 s, 224 MB | - | 6 s, 209 MB |
| mono-distorted | - | - | 13 s, 1013 MB | 9 s, 366 MB | 6 s, 209 MB | 6 s, 220 MB | 53 s, 1122 MB | 7 s, 390 MB | 7 s, 222 MB | - | 6 s, 210 MB |
| piano | - | - | - | - | 6 s, 210 MB | 5 s, 221 MB | 53 s, 1179 MB | 7 s, 391 MB | 7 s, 225 MB | - | 6 s, 212 MB |
| sung-lead | - | - | 13 s, 1022 MB | 8 s, 365 MB | 6 s, 212 MB | 5 s, 220 MB | 53 s, 1121 MB | 7 s, 390 MB | 7 s, 225 MB | - | 6 s, 210 MB |
| test-track-01 | 6 s, 397 MB | 6 s, 397 MB | - | - | 10 s, 323 MB | 6 s, 326 MB | 204 s, 1599 MB | 12 s, 537 MB | 7 s, 358 MB | 15 s, 432 MB | 12 s, 324 MB |
| test-track-05 | 6 s, 354 MB | 6 s, 355 MB | - | - | 9 s, 296 MB | 6 s, 301 MB | 156 s, 1494 MB | 10 s, 483 MB | 7 s, 326 MB | 14 s, 393 MB | 10 s, 294 MB |
| test-track-11 | 6 s, 336 MB | 6 s, 341 MB | - | - | 9 s, 285 MB | 6 s, 289 MB | 151 s, 1450 MB | 9 s, 481 MB | 7 s, 310 MB | 12 s, 375 MB | 10 s, 284 MB |
| two-note | - | - | - | - | 6 s, 209 MB | 5 s, 221 MB | 48 s, 1172 MB | 6 s, 393 MB | 7 s, 227 MB | - | 6 s, 210 MB |

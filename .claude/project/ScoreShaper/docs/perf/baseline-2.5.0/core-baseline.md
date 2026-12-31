# ScoreShaper Core baseline

Machine: Intel(R) Core(TM) i5-9600K CPU @ 3.70GHz, 6 logical cores, 31.9 GB RAM, Microsoft Windows 10.0.26300, .NET 10.0.16, Release build, process priority BelowNormal

Started 2026-12-13 12:17:56, took 1726 s. Times are in milliseconds; the budget is judged on p95 (on the slowest run for a budget of "each").

| Scenario | n | p50 ms | p95 ms | max ms | alloc MB/run | budget ms | result | note |
|---|---:|---:|---:|---:|---:|---:|---|---|
| Open stress long-1000-bars-6-tracks.gp (cold) | 1 | 4256 | 4256 | 4256 | 1187 | 1000 | miss | first open of the process, includes JIT and loading; 6 tracks, 1000 bars, 787 KB |
| Open stress long-1000-bars-6-tracks.gp (warm) | 5 | 3272 | 3450 | 3450 | 1169 | 1000 | miss | 5 opens after the cold one |
| Open stress changes-200-tempo-and-key.gp (cold) | 1 | 96.4 | 96.4 | 96.4 | 38.4 | - | no budget | first open of this file; 1 tracks, 200 bars, 31 KB |
| Open stress changes-200-tempo-and-key.gp (warm) | 5 | 103 | 130 | 130 | 38.4 | - | no budget | 5 opens after the cold one |
| Open stress changes-200-tempo-and-key.mid (cold) | 1 | 123 | 123 | 123 | 13.4 | - | no budget | first open of this file; 1 tracks, 200 bars, 22 KB |
| Open stress changes-200-tempo-and-key.mid (warm) | 5 | 35.7 | 39.4 | 39.4 | 13.3 | - | no budget | 5 opens after the cold one |
| Open stress dense-64ths-500-bars.gp (cold) | 1 | 1886 | 1886 | 1886 | 675 | - | no budget | first open of this file; 1 tracks, 500 bars, 481 KB |
| Open stress dense-64ths-500-bars.gp (warm) | 5 | 1841 | 1917 | 1917 | 675 | - | no budget | 5 opens after the cold one |
| Open stress dense-64ths-500-bars.mid (cold) | 1 | 533 | 533 | 533 | 152 | - | no budget | first open of this file; 1 tracks, 500 bars, 375 KB |
| Open stress dense-64ths-500-bars.mid (warm) | 5 | 442 | 524 | 524 | 150 | - | no budget | 5 opens after the cold one |
| Open stress drums-500-bars.gp (cold) | 1 | 377 | 377 | 377 | 158 | - | no budget | first open of this file; 1 tracks, 500 bars, 124 KB |
| Open stress drums-500-bars.gp (warm) | 5 | 438 | 448 | 448 | 158 | - | no budget | 5 opens after the cold one |
| Open stress drums-500-bars.mid (cold) | 1 | 131 | 131 | 131 | 50.9 | - | no budget | first open of this file; 1 tracks, 500 bars, 125 KB |
| Open stress drums-500-bars.mid (warm) | 5 | 144 | 162 | 162 | 50.9 | - | no budget | 5 opens after the cold one |
| Open stress long-1000-bars-6-tracks.mid (cold) | 1 | 925 | 925 | 925 | 342 | - | no budget | first open of this file; 6 tracks, 1000 bars, 793 KB |
| Open stress long-1000-bars-6-tracks.mid (warm) | 5 | 911 | 1021 | 1021 | 342 | - | no budget | 5 opens after the cold one |
| Open stress long-5000-bars-2-tracks.gp (cold) | 1 | 4216 | 4216 | 4216 | 1351 | - | no budget | first open of this file; 2 tracks, 5000 bars, 885 KB |
| Open stress long-5000-bars-2-tracks.gp (warm) | 5 | 3934 | 4307 | 4307 | 1351 | - | no budget | 5 opens after the cold one |
| Open stress long-5000-bars-2-tracks.mid (cold) | 1 | 1070 | 1070 | 1070 | 475 | - | no budget | first open of this file; 2 tracks, 5000 bars, 761 KB |
| Open stress long-5000-bars-2-tracks.mid (warm) | 5 | 1188 | 1330 | 1330 | 474 | - | no budget | 5 opens after the cold one |
| Open stress tuplets-300-bars.gp (cold) | 1 | 236 | 236 | 236 | 103 | - | no budget | first open of this file; 1 tracks, 300 bars, 79 KB |
| Open stress tuplets-300-bars.gp (warm) | 5 | 311 | 321 | 321 | 103 | - | no budget | 5 opens after the cold one |
| Open stress tuplets-300-bars.mid (cold) | 1 | 65.4 | 65.4 | 65.4 | 39.4 | - | no budget | first open of this file; 1 tracks, 300 bars, 61 KB |
| Open stress tuplets-300-bars.mid (warm) | 5 | 91.3 | 110 | 110 | 39.9 | - | no budget | 5 opens after the cold one |
| Open stress wide-20-tracks-300-bars.gp (cold) | 1 | 3353 | 3353 | 3353 | 1178 | - | no budget | first open of this file; 20 tracks, 300 bars, 838 KB |
| Open stress wide-20-tracks-300-bars.gp (warm) | 5 | 3033 | 3343 | 3343 | 1178 | - | no budget | 5 opens after the cold one |
| Open stress wide-20-tracks-300-bars.mid (cold) | 1 | 8845 | 8845 | 8845 | 376 | - | no budget | first open of this file; 20 tracks, 300 bars, 822 KB |
| Open stress wide-20-tracks-300-bars.mid (warm) | 5 | 8672 | 8744 | 8744 | 376 | - | no budget | 5 opens after the cold one |
| Open library Symphony X - Iconoclast (ver 4 by luishenri001).gp (cold) | 1 | 1970 | 1970 | 1970 | 748 | - | no budget | first open of this file; 11 tracks, 357 bars, 379 KB |
| Open library Symphony X - Iconoclast (ver 4 by luishenri001).gp (warm) | 5 | 2233 | 2308 | 2308 | 748 | - | no budget | 5 opens after the cold one |
| Open library Dream Theater - Scarred (ver 4 by Khashoggi).gp (cold) | 1 | 1585 | 1585 | 1585 | 659 | - | no budget | first open of this file; 19 tracks, 294 bars, 372 KB |
| Open library Dream Theater - Scarred (ver 4 by Khashoggi).gp (warm) | 5 | 1952 | 2035 | 2035 | 659 | - | no budget | 5 opens after the cold one |
| Open library Obscura - Diluvium.gpx (cold) | 1 | 160 | 160 | 160 | 65.1 | - | no budget | first open of this file; 5 tracks, 176 bars, 349 KB |
| Open library Obscura - Diluvium.gpx (warm) | 5 | 213 | 242 | 242 | 65.2 | - | no budget | 5 opens after the cold one |
| Open library Avenged Sevenfold - Exist.gpx (cold) | 1 | 539 | 539 | 539 | 162 | - | no budget | first open of this file; 14 tracks, 598 bars, 348 KB |
| Open library Avenged Sevenfold - Exist.gpx (warm) | 5 | 597 | 710 | 710 | 162 | - | no budget | 5 opens after the cold one |
| Open library Obscura - Mortification Of The Vulgar Sun.gpx (cold) | 1 | 190 | 190 | 190 | 78.0 | - | no budget | first open of this file; 10 tracks, 205 bars, 347 KB |
| Open library Obscura - Mortification Of The Vulgar Sun.gpx (warm) | 5 | 237 | 276 | 276 | 78.0 | - | no budget | 5 opens after the cold one |
| Open library Dream Theater - A Nightmare To Remember (ver 5 by novaXire).gp5 (cold) | 1 | 172 | 172 | 172 | 47.2 | - | no budget | first open of this file; 10 tracks, 490 bars, 335 KB |
| Open library Dream Theater - A Nightmare To Remember (ver 5 by novaXire).gp5 (warm) | 5 | 156 | 198 | 198 | 47.2 | - | no budget | 5 opens after the cold one |
| Open library Dream Theater - Take The Time (ver 5 by Khashoggi).gp (cold) | 1 | 1525 | 1525 | 1525 | 550 | - | no budget | first open of this file; 17 tracks, 254 bars, 324 KB |
| Open library Dream Theater - Take The Time (ver 5 by Khashoggi).gp (warm) | 5 | 1635 | 1647 | 1647 | 550 | - | no budget | 5 opens after the cold one |
| Open library Dream Theater - The Ministry Of Lost Souls (ver 3 by dreamworld4321).gp5 (cold) | 1 | 105 | 105 | 105 | 43.9 | - | no budget | first open of this file; 10 tracks, 371 bars, 323 KB |
| Open library Dream Theater - The Ministry Of Lost Souls (ver 3 by dreamworld4321).gp5 (warm) | 5 | 158 | 171 | 171 | 43.9 | - | no budget | 5 opens after the cold one |
| Open library Symphony X - The Odyssey.gp3 (cold) | 1 | 192 | 192 | 192 | 70.1 | - | no budget | first open of this file; 16 tracks, 804 bars, 309 KB |
| Open library Symphony X - The Odyssey.gp3 (warm) | 5 | 251 | 263 | 263 | 70.1 | - | no budget | 5 opens after the cold one |
| Open library Dream Theater - In The Presence Of Enemies Part 2 (ver 2 by dreamworld4321).gp5 (cold) | 1 | 97.9 | 97.9 | 97.9 | 46.3 | - | no budget | first open of this file; 9 tracks, 436 bars, 309 KB |
| Open library Dream Theater - In The Presence Of Enemies Part 2 (ver 2 by dreamworld4321).gp5 (warm) | 5 | 174 | 215 | 215 | 46.3 | - | no budget | 5 opens after the cold one |
| Open library Meshuggah - Dancers To A Discordant System (ver 3 by Stuart XIV).gp5 (cold) | 1 | 104 | 104 | 104 | 37.6 | - | no budget | first open of this file; 7 tracks, 300 bars, 303 KB |
| Open library Meshuggah - Dancers To A Discordant System (ver 3 by Stuart XIV).gp5 (warm) | 5 | 128 | 144 | 144 | 37.6 | - | no budget | 5 opens after the cold one |
| Piano roll model build | 20 | 7.39 | 9.32 | 9.41 | 3.63 | - | no budget | track 1 of the 1000-bar song, 1600x800 software frame, 8 bars and 48 pitches in view |
| Piano roll open (build and first frame) | 20 | 9.82 | 11.8 | 13.3 | 3.64 | - | no budget | track 1 of the 1000-bar song, 1600x800 software frame, 8 bars and 48 pitches in view |
| Piano roll full redraw | 20 | 3.03 | 3.22 | 3.73 | 0.0460 | 50.0 | pass | track 1 of the 1000-bar song, 1600x800 software frame, 8 bars and 48 pitches in view |
| Play: make the song's sound after an edit (MIDI written and read) | 5 | 431 | 685 | 685 | 113 | - | no budget | EditorPlayback.TryPrepare on the 1000-bar song; runs before the first Play after any edit, so a Play after an edit adds it to the row below |
| Play from the start to first note-on | 30 | 25.0 | 25.0 | 25.1 | 0.0166 | 30.0 | pass | Play request to the first note-on handed to the output; the engine's own 25 ms lead is in it |
| Play from the middle to first note-on | 30 | 25.0 | 25.5 | 37.8 | 0.0303 | 30.0 | pass | the engine first sends the channel settings of that place (the chase) |
| MIDI keyboard key to note-on message (MidiLiveSound) | 1000 | 0.0001 | 0.0001 | 0.0040 | 0.0000 | 30.0 | pass | 1000 NoteOn events, guitar voice with its instrument message; the budget is the whole key-to-sound path, of which only this Core step is measured here |
| Score tools: run on the whole 1000-bar song | 66 | 534 | 8482 | 38105 | 329 | 1000 | miss | 66 tools measured, 8 stopped at the time limit (not in the times, each a miss), 42 refused, 0 failed, 29 skipped (per tool below); slowest measured euclid-pattern 38104.5 ms; judged on the slowest too... |
| Score tools: undo | 60 | 52.3 | 308 | 437 | - | 1000 | pass | 66 tools measured, 8 stopped at the time limit (not in the times, each a miss), 42 refused, 0 failed, 29 skipped (per tool below); slowest measured repeat-selected 437.5 ms; judged on the slowest tool |
| Score tools: redo | 60 | 279 | 3335 | 37692 | - | 1000 | miss | 66 tools measured, 8 stopped at the time limit (not in the times, each a miss), 42 refused, 0 failed, 29 skipped (per tool below); slowest measured euclid-pattern 37691.8 ms; judged on the slowest too... |

## Score tools on the 1000-bar song, one by one

| Tool | run ms | undo ms | redo ms | alloc MB (run) | result | note |
|---|---:|---:|---:|---:|---|---|
| invert-selection | 7793 | - | - | 22.5 | miss | no undo step: it changes the selection or a setting, not the song |
| select-by-pitch | 7292 | - | - | 33.2 | miss | no undo step: it changes the selection or a setting, not the song |
| select-by-criteria | 7624 | - | - | 38.1 | miss | no undo step: it changes the selection or a setting, not the song |
| select-odd-even | 8780 | - | - | 42.8 | miss | no undo step: it changes the selection or a setting, not the song |
| select-alternating | 8424 | - | - | 52.3 | miss | no undo step: it changes the selection or a setting, not the song |
| select-with-offset | 8482 | - | - | 74.1 | miss | no undo step: it changes the selection or a setting, not the song |
| remap-scale | 510 | 119 | 467 | 164 | pass | Skipped 12000 beats on a drum track: bar 1 beat 1, bar 1 beat 2, bar 1 beat 4, bar 1 beat 6, bar 1 beat 7 and 11995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pi... |
| remap-pitches | 491 | 71.6 | 239 | 174 | pass | Skipped 4000 beats on a drum track: bar 1 beat 3, bar 1 beat 7, bar 1 beat 11, bar 1 beat 15, bar 2 beat 3 and 3995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pi... |
| transpose-diatonically | 442 | 195 | 329 | 134 | pass | Skipped 16000 beats on a drum track: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 15995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pi... |
| transpose | 449 | 126 | 315 | 130 | pass | Skipped 16000 beats on a drum track: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 15995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pi... |
| invert-intervals | 468 | 37.4 | 457 | 192 | pass | Skipped 16000 beats on a drum track: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 15995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pi... |
| reverse-pitch-only | 566 | 130 | 524 | 197 | pass | Skipped 8000 beats on a drum track: bar 1 beat 3, bar 1 beat 4, bar 1 beat 5, bar 1 beat 6, bar 1 beat 11 and 7995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pit... |
| retrograde | 975 | 308 | 875 | 144 | pass |  |
| retrograde-inversion | 1394 | 403 | 1270 | 331 | miss | Skipped 16000 beats on a drum track: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 15995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pi... |
| rotate | 673 | 127 | 538 | 209 | pass | Skipped 8000 beats on a drum track: bar 1 beat 3, bar 1 beat 4, bar 1 beat 5, bar 1 beat 6, bar 1 beat 11 and 7995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pit... |
| chord-builder | - | - | - | - | miss | stopped after 90 s (opening the song, run, undo and redo together) |
| harmonize | - | - | - | - | miss | stopped after 90 s (opening the song, run, undo and redo together) |
| change-velocity | 230 | 24.4 | 163 | 58.2 | pass |  |
| set-velocity | 229 | 24.5 | 179 | 58.2 | pass |  |
| velocity-ramp | 234 | 21.7 | 162 | 58.0 | pass |  |
| compress-velocity | 146 | - | - | - | refused | No selected note changes with this ratio. |
| humanize | 226 | 19.8 | 166 | 61.3 | pass |  |
| randomize | 239 | 19.6 | 167 | 61.2 | pass |  |
| arpeggio | 3651 | 98.6 | 3221 | 131 | miss | Skipped 4000 beats on a drum track: bar 1 beat 1, bar 1 beat 7, bar 1 beat 9, bar 1 beat 15, bar 2 beat 1 and 3995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pit... |
| strum | 3403 | 222 | 3163 | 116 | miss |  |
| trill | 260 | 131 | 279 | 90.2 | pass | Skipped 16000 beats on a drum track: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 15995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pi... |
| tremolo | 310 | 275 | 238 | 98.4 | pass | Skipped 16000 beats whose length does not fit this speed: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 15995 more. Choose a faster or slower speed: a note must last 2, 4 or... |
| slides | 272 | 132 | 301 | 88.6 | pass | Skipped 16000 beats on a drum track: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 15995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pi... |
| quantize | 178 | - | - | - | refused | No selected note moves with these settings. |
| swing | 333 | 20.3 | 171 | 48.8 | pass |  |
| displace | 1114 | 300 | 959 | 173 | miss |  |
| bend-vibrato | 468 | 25.2 | 288 | 111 | pass |  |
| bend-ramp | 285 | 19.6 | 252 | 75.0 | pass |  |
| half-double | 1300 | - | - | - | refused | The longer notes need more room than the bars after the selection have, so nothing was changed: select fewer notes, or add empty bars after them first (Ctrl+Insert). |
| map-subdivision | - | - | - | - | miss | stopped after 90 s (opening the song, run, undo and redo together) |
| pattern-library | 15.6 | - | - | - | refused | Choose a saved pattern first, or save the selection as a pattern. |
| random-pattern | - | - | - | - | miss | stopped after 90 s (opening the song, run, undo and redo together) |
| euclid-pattern | 38105 | 49.2 | 37692 | 8943 | miss |  |
| ostinato | - | - | - | - | miss | stopped after 90 s (opening the song, run, undo and redo together) |
| polymeter | - | - | - | - | miss | stopped after 90 s (opening the song, run, undo and redo together) |
| polyrhythm | - | - | - | - | miss | stopped after 90 s (opening the song, run, undo and redo together) |
| chord-progression | - | - | - | - | miss | stopped after 90 s (opening the song, run, undo and redo together) |
| tuning | 26.0 | - | - | - | refused | The tuning and the capo are already like this. |
| pitch-range | 49.2 | 15.2 | 9.68 | 9.20 | pass |  |
| keyswitch | 16.3 | - | - | - | refused | Tick a technique under Map and pick its keyswitch note: the track has no map yet. |
| change-durations | 258 | 15.8 | 164 | 59.9 | pass |  |
| remove-overlap | 171 | - | - | - | refused | No selected note rings past the next note. |
| lengthen-gaps | 254 | - | - | - | refused | No selected note has a rest after it to fill. |
| close-gaps | 257 | - | - | - | refused | The selection has no rests to close. |
| soloize | 883 | 151 | 602 | 125 | pass |  |
| split-notes | 3189 | - | - | - | refused | No selected note lasts over a split point, so nothing was changed. |
| arrange-bars | 570 | 373 | 494 | 156 | pass |  |
| fill-rests | 19.0 | - | - | - | refused | No selected bar has room for more rests. |
| repeat-selected | 30849 | 437 | 32486 | 5542 | miss |  |
| repeat-last | - | - | - | - | skipped | repeats the last tool and has no work of its own; every tool is measured on its own row |
| new-track | 27008 | - | - | - | refused | All MIDI channels of this song are used: delete a track first. |
| new-part | - | - | - | - | skipped | writes a new song file |
| duplicate-after | 373 | - | - | - | refused | The notes would run past the end of the song. Add 1000 bars at the end of the song first, then try again. |
| join-notes | 371 | - | - | - | refused | Nothing to join. Select two or more notes of the same pitch that touch or overlap. |
| split-at-grid | 2669 | 53.3 | 1194 | 192 | miss |  |
| legato | 502 | - | - | - | refused | Nothing to lengthen. The selected notes already reach the next note. |
| shorten-overlaps | 611 | - | - | - | refused | Nothing to shorten. No selected note runs into the next note of its pitch. |
| set-length | 1580 | 31.2 | 632 | 140 | miss |  |
| set-pitch | 1573 | 43.6 | 678 | 158 | miss |  |
| build-chord | 4265 | 56.1 | 2291 | 266 | miss |  |
| remove-duplicates | 368 | - | - | - | refused | No duplicate notes in the selection. |
| select-underneath | 372 | - | - | - | refused | No other note lies under this one. |
| duplicate-before | 396 | - | - | - | refused | The copies would start before the beginning of the song. There is not enough room before the selection. |
| duplicate-into-time | 375 | - | - | - | refused | Select a stretch of time on the ruler first. |
| flip-upside-down | 1665 | 43.0 | 593 | 149 | miss |  |
| flip-back-to-front | 1415 | 41.9 | 608 | 126 | miss |  |
| stretch-to-tempo | 430 | - | - | - | refused | The source tempo is the song's tempo (120 bpm) already, so there is nothing to stretch. |
| exact-nudge | 425 | - | - | - | refused | The notes would run past the end of the song. Add 1 bar at the end of the song first, then try again. |
| fixed-length-percent | 1496 | 46.2 | 633 | 131 | miss |  |
| change-string-up | 35.4 | - | - | - | refused | The note E2 has no other string that can play it. |
| change-string-down | 35.7 | - | - | - | refused | The note E2 has no other string that can play it. |
| move-to-string | 61.3 | - | - | - | refused | String 1 cannot play the note E2. |
| set-fret | 1193 | 44.9 | 606 | 129 | miss |  |
| hammer-pull-off | 474 | 61.6 | 117 | 39.3 | pass | Skipped 5 beats with no next note on the same string to slide to: bar 1000 beat 2, bar 1000 beat 3, bar 1000 beat 5, bar 1000 beat 6, bar 1000 beat 8. Write the note to slide to after it, or choose a ... |
| palm-mute | 464 | 63.2 | 101 | 38.8 | pass |  |
| let-ring | 467 | 63.4 | 98.0 | 38.8 | pass |  |
| dead-note | 467 | 61.6 | 94.6 | 38.8 | pass |  |
| roll-slide | 275 | 133 | 299 | 88.6 | pass | Skipped 16000 beats on a drum track: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 15995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pi... |
| tie-to-next | 43.7 | - | - | - | refused | The note E2 has no note of the same pitch right after it to tie to. |
| untie | 35.8 | - | - | - | refused | The selected notes are not tied. |
| chop-notes | 2614 | 40.2 | 1104 | 196 | miss |  |
| groove-and-swing | 460 | - | - | - | refused | Nothing changes: the swing, accent and feel are all off, or no selected note is an off-beat note. |
| add-grace-note | 899 | 46.7 | 240 | 83.3 | pass | No grace note a semitone below fits in bar 1. No grace note a semitone below fits in bar 2. No grace note a semitone below fits in bar 3. No grace note a semitone below fits in bar 4. No grace note a ... |
| loop-time-selection | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| clear-loop | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| stop-all-sound | - | - | - | - | skipped | sends to the sound output |
| hide-empty-drum-rows | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| key-detection-top-three | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| out-of-scale-notes | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| fold-to-scale | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| play-from-bar | - | - | - | - | skipped | starts playback |
| metronome-volume | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| record-while-playing | - | - | - | - | skipped | starts playback and recording from a MIDI keyboard |
| tap-tempo | - | - | - | - | skipped | needs live taps |
| computer-keyboard-piano | - | - | - | - | skipped | plays notes live from the computer keyboard |
| computer-keyboard-entry | - | - | - | - | skipped | enters notes live from the computer keyboard |
| computer-keyboard-velocity | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| merge-midi | - | - | - | - | skipped | opens a file dialog and reads a MIDI file |
| show-hide-curve-points | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| remove-bends | 411 | - | - | - | refused | The selected notes have no bend. |
| bent-to-plain | 417 | - | - | - | refused | The selected notes have no pitch curve. |
| copy-paste-curve | - | - | - | - | skipped | uses the roll's curve clipboard |
| ramp-note | 534 | 13.4 | 97.8 | 42.7 | pass |  |
| apply-bend-preset | 16.4 | - | - | - | refused | Type the name of a saved bend preset. |
| tension-curve | 370 | - | - | - | refused | Select two neighbouring notes. |
| vibrato-quick-key | 497 | 10.2 | 105 | 41.4 | pass |  |
| vibrato-settings | 555 | 10.8 | 106 | 45.9 | pass |  |
| delete-vibrato | 432 | - | - | - | refused | The selected notes have no vibrato. |
| export-selection-midi | - | - | - | - | skipped | writes a MIDI file |
| natural-harmonic | 540 | - | - | - | refused | Skipped 8000 beats where no harmonic of this kind sounds that pitch on its string: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 7995 more. A natural harmonic rings only at ... |
| other-harmonics | 472 | - | - | - | refused | Skipped 8000 beats where no harmonic of this kind sounds that pitch on its string: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 7995 more. A natural harmonic rings only at ... |
| roll-tapping | 601 | 59.2 | 71.7 | 44.9 | pass |  |
| roll-tremolo-picking | 529 | 52.8 | 80.1 | 39.4 | pass |  |
| roll-trill | 518 | 52.2 | 93.0 | 40.5 | pass |  |
| roll-accent | 523 | 51.5 | 88.0 | 40.7 | pass |  |
| roll-staccato | 626 | 54.8 | 82.2 | 45.9 | pass |  |
| pick-stroke | 503 | 52.1 | 78.1 | 39.7 | pass |  |
| slap-and-pop | 531 | 52.3 | 76.8 | 39.7 | pass |  |
| show-only-technique | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| fill-drum-row | 459 | - | - | - | refused | Fill a drum row works on a drum track. |
| flam | 1584 | 88.7 | 511 | 175 | miss | Skipped 28000 beats that are not on a drum track: bar 1 beat 1, bar 1 beat 1, bar 1 beat 1, bar 1 beat 1, bar 1 beat 1 and 27995 more. Rolls and flams are for drum hits: select hits of a drum track. |
| drum-roll | 234 | - | - | - | refused | Skipped 16000 beats whose length does not fit this speed: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3, bar 1 beat 4, bar 1 beat 5 and 15995 more. Choose a faster or slower speed: a note must last 2, 4 or... |
| move-to-track | 42.8 | - | - | - | refused | The notes are in that track already. Choose another track. |
| copy-to-new-track | 6175 | 2.36 | 5203 | 1095 | miss |  |
| set-sustain-pedal | 392 | - | - | - | refused | The sustain pedal is for keyboard tracks. |
| remove-sustain-pedal | 393 | - | - | - | refused | The sustain pedal is for keyboard tracks. |
| written-pitch-rows | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| ghost-note | 474 | 52.8 | 89.0 | 35.5 | pass |  |
| copy-paste-lane-values | - | - | - | - | skipped | uses the roll's lane clipboard |
| note-colour-by | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| lane-shows | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| time-signature-from-bar | 26.6 | - | - | - | refused | Bar 1 has this time signature already. |
| key-signature-from-bar | 27.0 | - | - | - | refused | Bar 1 has this key already. |
| insert-bars-from-ruler | 89.2 | 10.0 | 37.3 | 12.5 | pass |  |
| delete-bars-from-ruler | 51.4 | 16.2 | 10.4 | 9.39 | pass |  |
| roll-help | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |
| open-song-in-roll | - | - | - | - | skipped | opens a file dialog and another song |
| hear-stamp-chord | - | - | - | - | skipped | plays a chord on the sound output |
| arpeggio-last | 3603 | 91.8 | 3335 | 127 | miss | Skipped 4000 beats on a drum track: bar 1 beat 1, bar 1 beat 7, bar 1 beat 9, bar 1 beat 15, bar 2 beat 1 and 3995 more. Drum notes are drum sounds, so this tool leaves them: choose the notes of a pit... |
| side-tool-bar-buttons | - | - | - | - | skipped | a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song |

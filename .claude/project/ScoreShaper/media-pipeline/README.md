# ScoreShaper store media pipeline

Makes every store picture and video from the released program, without touching the screen, keyboard or sound of
the PC it runs on (except step 9b, which plays one part aloud; the app runs on a hidden Windows desktop; heavy steps run at idle priority). Made for 1.2.4 on
2026-11-23; the method is in `release/STORE-LISTING.md` section 6b. Work files go to `%TEMP%\claude\ss-media`
(below `<media>`), never into a repo.

**What to film:** `SCRIPT.md` (one presentation, 12 how-tos, 20 shorts; captions only). `node media-pipeline/check-script.mjs` checks it after a change.
`capture-scenes210.ps1` and `stories210-*.ps1` still follow the script before it, `../archive/SCRIPT-2026-12.md`, and are changed when capture starts.

Needs: the released app unpacked in `release/out/ScoreShaper-<version>-win-x64/ScoreShaper-<version>/`
(`session.ps1` names the path; change the version there), the CLI built from the same commit to `<media>/cli`
(`dotnet publish src/GuitarProWizard.Cli -c Release -o <media>/cli`), FFmpeg (path in `video-lib.ps1`), Poppler's
`pdftoppm`, FluidSynth 2.6.2 and the MuseScore General sound bank in `<media>/tools` (STORE-LISTING 6b says where from).

| Order | Script | Makes |
|---|---|---|
| 1-3, 7-8 | `make-sources.ps1` | the 12 demo songs (`make-songs.mjs`: "Test Track 01" to "12", original music, 80 bars, 8 sections, guitar, bass, drums) as Guitar Pro files in `<media>/songs/Guitar Tabs` (`convert-songs.ps1`, the app's own reader and writer) and as MIDI in `<media>/songs/MIDI Songs`; `<media>/stills/sheet-estandard.png`, `sheet-dropd.png` (page 1 of Test Track 01's chorus sheet, 909x1286) and `sample-sheet.pdf`; the sound in `<media>/audio/wav/` (`orig`, `cam`, `speedup`, `backing`, `bass`, `test-track-02`, `-06`, `-12`: the names `make-videos.ps1` reads), rendered by FluidSynth with `-F` (to a file; without it a song plays through the speakers) |
| 4 | Copy `%APPDATA%\ScoreShaper\settings.json` to `<media>/settings-template.json` | the settings every scene starts from (`session.ps1` swaps in the T: folders) |
| 5 | `run-on-desktop.ps1 -Script capture-shots.ps1` | screenshots 1 to 6 in `<media>/frames/shots` |
| 6 | `run-on-desktop.ps1 -Script capture-stories.ps1` | the frames of every video story in `<media>/frames/<story>`; a failed run resumes |
| 9 | `make-videos.ps1` (`-Only` names some videos) | every video but the demo, thumbnails, `.srt` and the GIF in `<media>/out` |
| 9, then | `make-short-sound.ps1` (needs `music\Loop1.mid` … `Loop5.mid`) | the owner's loops as the sound of `tiktok-01` … `-10` in `<media>/out` (Loop n on videos n and n+5), in place of the demo songs' sound |
| 9a | `run-on-desktop.ps1 -Script capture-real-run.ps1 -TimeoutMinutes 110` (the app is raised to normal priority: the time shown is real) | a real run on the owner's `Desktop\Scoreshaper Input` into `Scoreshaper Output` (that folder fills up: about 1.3 GB for 1,234 songs); frames every 0.5 s / 1 s in `<media>/frames/real-run`, the preset list page by page (`real-2-all-00` …), and `run.json` (capture time and the app's own Total time); add `-ScriptArguments '-ListOnly'` to take only the list pages again (about 1 min, no run) |
| 9b | `run-on-desktop.ps1 -Script capture-playback.ps1` (plays about 15 s through the speakers: the whole part) | one part playing (`-SongPath`, default Kryptonite) in `<media>/frames/playback`; the MIDI the app played as `<media>/audio/part.mid` |
| 9c | `fluidsynth -ni -F <media>/audio/part-raw.wav -r 48000 C:\Windows\System32\drivers\gm.dls <media>/audio/part.mid`, then `Export-NormalizedSound` (video-lib) to `<media>/audio/owner/part.wav`; the owner's music (`music\2.Scoreshaper Loop.mid`) rendered with MuseScore General and normalized the same way to `loop.wav` there | the part's sound as the app plays it (Windows' own sound bank) and the background music |
| 9e | `pwsh -NoProfile -File measure-played-midi.ps1 -Midi <temp>/claude/ss-sound-probe/<name>.mid` (the sound proof tests write the MIDI the app sent; through heavy.mjs) | the played MIDI rendered by FluidSynth with gm.dls: WAV length, peak level, each sound, each silence (where a Stop was) and each sound against the notes the app sent (`<name>.levels.json`) |
| 9d | `make-run-demo.ps1`, after step 10 (it reads screenshots 2 to 7 from `release/images`); then copy the two demo files to `release/video` | `ScoreShaper-demo-16x9.mp4` and `-9x16.mp4` in `<media>/out`: steps (with the whole preset list), live timer, the last seconds of the run, total time, the whole part playing in sync with its cursor, feature pages; the loop music throughout, out under the part |
| 10 | Copy `<media>/frames/shots/screenshot-*.png`, `<media>/stills/sheet-estandard.png` (as `screenshot-7-sheet.png`), `<media>/stills/sample-sheet.pdf` and `<media>/out/demo-loop.gif` to `release/images`; the rest of `<media>/out` to `release/video` | the release files (`release/video` is not in git) |
| 11 | `pwsh release/make-images.ps1` (in the repo, after step 10) | covers and banner from the new sheet picture |
| 12 | Copy into `site/media` as `release/SITE-MEDIA.md` lists, and update its sizes | the website's pictures and videos |

**Store pictures with real tabs (2.10.0, 2026-12-20; owner rule 2026-12-17: real tabs, no "Test Track" songs).** Copy the tabs to show into
`<media>/metal-songs/Guitar Tabs` (never write into `Desktop\Metal`) and set `SCORESHAPER_SONGS_ROOT` to `<media>/metal-songs` (and, when the owner's mouse pointer may
cross the window's close button, `SCORESHAPER_PARK_X=-16`) before `run-on-desktop.ps1`: `session.ps1` then maps that folder as `T:\` in place of the demo songs and keeps its output.
Delete `<media>/metal-songs/Practice Parts` before an Editor picture (the Files panel would list it). Scripts: `capture-shots.ps1 -FirstSong '<file>' -PartRow 3` (screenshots 1-6),
`capture-menus.ps1 -SongFile '<file>' -Menu Note,Right-click -Height 1200 -ExePath '<exe>'` (8, 9), `capture-release-tools.ps1 -SongFile '<file>' -ExePath '<exe>'` (10, 11),
`capture-store-stage3.ps1 -ExePath '<exe>' -RealSong '<file>'` (12), `capture-store-2100.ps1 -Shot Roll|Sound|Export|Tuner|Audio` (13 to 17; Audio exports the sound with the app's Export as audio
and reads it with the add-on), `capture-sheet.ps1` (7 and `sample-sheet.pdf`). Look at every picture before it is copied to `release/images`.

`run-on-desktop.ps1` passes `-ScriptArguments` (parameter text) to the capture script and stops it after `-TimeoutMinutes` (default 60) and then does the session's clean-up
itself (app stopped, T: removed, settings restored). Run FFmpeg or FluidSynth by hand through `run-idle.ps1`.

`session.ps1` backs up `%APPDATA%\ScoreShaper`, maps the demo songs to drive `T:` and restores the settings byte for
byte after every story (it prints "settings restored, hashes match"). `capture-lib.ps1` holds the UI Automation and
PrintWindow helpers; `video-lib.ps1` the still pictures, sound and FFmpeg assembly; `run-idle.ps1` runs one program at
idle priority on the last core.

## Remotion renderer (animated how-to and short videos)

`make-videos.ps1 -Renderer Remotion` makes the 16x9 and 9x16 videos with [Remotion](https://github.com/remotion-dev/remotion) instead of
joined still pictures: the camera glides from one clicked element to the next, a cursor travels to the element and clicks (on the
second the tick sound plays), captions fade in, scenes cross-fade as before. The loop video and the GIF stay on FFmpeg. The default
renderer is still `Ffmpeg`.

- Same inputs as before: the captured frames (with their clicked-element boxes), the sheet pictures and the per-video sound from
  `Export-SoundTrack`. `video-lib.ps1`'s `Get-SceneGeometry` (crop, picture area, highlight) is the one source of the layout for both renderers.
- `remotion-lib.ps1` writes one `spec.json` per video and format, copies only the pictures it uses to `<media>/remotion/<video>-<format>/public`,
  renders the picture without sound, and FFmpeg adds the sound. The scenes are in `remotion/src` (`Story.jsx` timing and camera hand-over,
  `Scene.jsx` camera, cursor, caption, highlight, `EndCard.jsx`).
- Setup once: `npm install` in `remotion/` (Remotion 4.0.550 pinned; free for a single person or up to 3 employees, see its LICENSE). The
  render uses the `chrome-headless-shell.exe` Playwright already installed, so nothing is downloaded. Run it through
  `node ~/.claude/scripts/heavy.mjs -- pwsh -NoProfile -File make-videos.ps1 -Renderer Remotion -Only <names>`.
- Status 2026-12-17: written and parse-checked, the spec JSON checked against real frames; no video has been rendered with it yet. Render
  one how-to video first and look at the cursor timing, the camera moves and the end card before using it for a release.

## Release walks (2.6.0)

Walks check a built app on the hidden desktop: one PASS, FAIL or SKIP line per step, a picture per step in `<media>/frames/<walk>`, the text found, a summary at the end and
a non-zero exit when a step failed. They share `walk-lib.ps1` (step runner, Editor readers) and need the settings template (`<media>/settings-template.json`), the demo songs
(`<media>/songs`) and, for the registry and `.mid` steps, the app build folder's `GuitarProWizard.Core.dll` (default `src/GuitarProWizard.App/bin/Release/net10.0-windows/win-x64`
of the app repo, made by `dotnet publish` of the same commit). Pass the arguments in the colon form, `"-ScriptArguments:-ExePath '<exe>'"`, from a wrapper `.ps1`.

| Script | Checks |
|---|---|
| `capture-audit-walk.ps1` (`-Session Start`, `Editor`, `Restore`) | the 2.6.0 audit changes: Get started tick, icon menus (Help, both More buttons, Preset menu, every menu of the bar), the Tools menu against the registry, Shortcuts against the guide block, transport and speed list, toolbar and track strip names, Go to on Esc, F6, F5 from the Editor, Help > Get started from the Editor, and the real recovery question answered with Restore |
| `capture-extra-walk.ps1` (`-Only Devices,Synth,Saves,Audio,Guide,Startup`) | MIDI device list, GS Wavetable synth (opened through winmm, its answer reported), save and reopen as .gp, .mid and .musicxml, Audio area with the add-on missing and installed (`-Addon200Zip`, `-AddonZip`), the version and F1 guide (`-AllowBrowser`: F1 starts the default browser), one cold start with `SCORESHAPER_PERF=1`, and no new file in the app's log folder |

A pop-up menu opened through UI Automation cannot be closed on the hidden desktop, so a step that opens one is the last of its session and the app is ended at once by its id.

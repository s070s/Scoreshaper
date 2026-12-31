// Writes the video specs of the 2.2 videos (make-video22.ps1 -Spec) from the recorded scenes (capture-scenes22.ps1),
// following the approved storyboard (docs/VIDEO-STORYBOARD-2.2.0.html): the trailer, 10 shorts, 7 how-tos, the catalog.
// Shot times come from each scene's own events (clicks, keys, marks), so a recaptured scene needs no edit here.
// It also cuts the app-sound pieces a shot needs (the part playing, the slowed song) with FFmpeg.
//   node make-specs22.mjs [<media folder>]     (default %TEMP%\claude\ss-media)
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const media = process.argv[2] ?? path.join(process.env.TEMP, 'claude', 'ss-media');
const scenesRoot = path.join(media, 'scenes22');
const music = path.join(media, 'music22');
const cards = path.join(media, 'cards22');
const specsRoot = path.join(media, 'specs22');
fs.mkdirSync(specsRoot, { recursive: true });

// Window areas (window pixels of the 1936x1168 window): the whole window, the toolbars with the first lines of the
// sheet, the sheet's first system, the Details panel side.
const FULL = [0, 0, 1936, 1168];
const TOP = [100, 110, 1300, 760];
const SHEET = [440, 150, 1000, 560];
const FIRST_SYSTEM = [470, 330, 800, 520];
const STRIP = [100, 110, 1500, 1000];
// Where the start of the app's sound shows ([left, top, width, height]): the play highlight on the sheet, the line of
// the results list's preview strip, the bar highlight of the loop scene.
const SHEET_PLAY_AREA = [380, 280, 900, 420];
const PART_LINE_AREA = [826, 1056, 694, 44];
const LOOP_PLAY_AREA = [380, 250, 900, 600];
// Powerslave: bar 1 is 15/16 at 134 bpm. The app's count-in is one bar like the bar where playing starts.
const FIRST_BAR_MS = 3.75 * 60000 / 134;

const sceneCache = new Map();
function scene(name) {
  if (!sceneCache.has(name)) {
    const file = path.join(scenesRoot, name, 'scene.json');
    if (!fs.existsSync(file)) throw new Error(`Scene ${name} is not recorded (${file}).`);
    sceneCache.set(name, JSON.parse(fs.readFileSync(file, 'utf8').replace(/^﻿/, '')));
  }
  return sceneCache.get(name);
}
const lastMs = (name) => scene(name).frames.at(-1).ms;
const clicks = (name) => scene(name).events.filter((event) => event.kind === 'click').map((event) => event.ms);
const keyAt = (name, text) => {
  const event = scene(name).events.find((item) => item.kind === 'key' && item.text === text);
  if (!event) throw new Error(`Scene ${name} has no key ${text}.`);
  return event.ms;
};
const markAt = (name, startsWith) => {
  const event = scene(name).events.find((item) => item.kind === 'mark' && item.text.startsWith(startsWith));
  if (!event) throw new Error(`Scene ${name} has no mark "${startsWith}".`);
  return event;
};

// When the app's sound really started: the first recorded frame after afterMs in which the play position moved inside
// region ([left, top, width, height] in window pixels). While it is recorded the app starts its sound up to ~2 s after
// the click, so the app sound is placed from the moving picture, never from the click. Half a frame gap is the error.
function soundStartAt(name, afterMs, region, threshold = 0.3) {
  const frames = scene(name).frames;
  const first = frames.findIndex((frame) => frame.ms >= afterMs);
  const last = frames.findLastIndex((frame) => frame.ms <= afterMs + 6000);
  if (first < 0 || last <= first) throw new Error(`Scene ${name} has no frames after ${afterMs} ms.`);
  const [left, top, width, height] = region.map((value) => Math.floor(value / 2) * 2);
  const run = spawnSync('ffmpeg', ['-v', 'error', '-start_number', String(parseInt(frames[first].file, 10)), '-i', path.join(scenesRoot, name, '%06d.png'),
    '-frames:v', String(last - first + 1), '-vf', `crop=${width}:${height}:${left}:${top},scale=${width / 2}:${height / 2},format=gray`, '-f', 'rawvideo', '-'],
  { maxBuffer: 1 << 30 });
  if (run.status !== 0) throw new Error(`ffmpeg could not read the frames of ${name}: ${run.stderr}`);
  const size = (width / 2) * (height / 2);
  const differences = [];
  for (let index = 1; index <= last - first; index++) {
    let sum = 0;
    for (let pixel = 0; pixel < size; pixel++) sum += Math.abs(run.stdout[index * size + pixel] - run.stdout[(index - 1) * size + pixel]);
    differences.push(sum / size);
    if (sum / size >= threshold) {
      // A long gap before the changed frame is the app busy starting the sound (no frame can be taken meanwhile),
      // so the start is taken just before that frame, not in the middle of the gap.
      const changed = frames[first + index].ms;
      const ms = Math.round(changed - Math.min(40, (changed - frames[first + index - 1].ms) / 2));
      console.log(`${name}: sound starts ${ms - afterMs} ms after ${afterMs} ms (picture change ${differences.map((value) => value.toFixed(1)).join(' ')})`);
      return ms;
    }
  }
  throw new Error(`Scene ${name}: the play position never moved after ${afterMs} ms (${differences.map((value) => value.toFixed(1)).join(' ')}).`);
}
// An app-sound shot opens on the click when the sound follows within 1.2 s, else 1.2 s before the sound.
const SOUND_LEAD_MS = 1200;
function soundShot(name, clickMs, soundMs, seconds, caption, appSound, songOffsetSeconds, options) {
  const fromMs = Math.max(clickMs - 300, soundMs - SOUND_LEAD_MS);
  return shot(name, fromMs, fromMs + seconds * 1000, seconds, caption,
    { ...options, appSound, appSoundOffset: Number((songOffsetSeconds - (soundMs - fromMs) / 1000).toFixed(3)) });
}

// One shot of a scene from fromMs to toMs, shown for `seconds` (the speed follows); app sound only at speed 1.
function shot(name, fromMs, toMs, seconds, caption, options = {}) {
  const to = Math.min(toMs, lastMs(name));
  const from = Math.max(0, fromMs);
  const speed = Number(((to - from) / 1000 / seconds).toFixed(3));
  if (options.appSound && Math.abs(speed - 1) > 0.02) throw new Error(`Shot "${caption}" of ${name} plays app sound at speed ${speed}.`);
  const zoom = options.zoom ?? { from: options.area ?? FULL, to: options.area ?? FULL };
  const result = { scene: path.join(scenesRoot, name), fromMs: from, toMs: to, speed, caption, zoom, sound: options.appSound ? 'app' : 'music' };
  if (options.focus) result.focus = options.focus;
  if (options.appSound) {
    result.appSound = options.appSound;
    result.appSoundOffsetSeconds = options.appSoundOffset ?? 0;
  }
  return result;
}
const still = (file, seconds, caption = '') => ({ still: path.join(cards, file), fromMs: 0, toMs: seconds * 1000, speed: 1, caption, sound: 'music' });

function writeSpec(name, aspect, musicFile, shots) {
  const spec = { name, aspect, music: path.join(music, musicFile), musicStartSeconds: 0, shots };
  const file = path.join(specsRoot, `${name}-${aspect}.json`);
  fs.writeFileSync(file, JSON.stringify(spec, null, 2));
  const total = shots.reduce((sum, item) => sum + (item.toMs - item.fromMs) / 1000 / item.speed, 0) - 0.3 * (shots.length - 1);
  console.log(`${path.basename(file)}: ${shots.length} shots, ${total.toFixed(1)} s`);
}

function ffmpeg(args) {
  const run = spawnSync('ffmpeg', ['-v', 'error', '-y', ...args], { encoding: 'utf8' });
  if (run.status !== 0) throw new Error(`ffmpeg ${args.join(' ')}: ${run.stderr}`);
}

// ---- app sound pieces ----------------------------------------------------------------------------------------
const powerslave = path.join(music, 'Iron Maiden - Powerslave.wav');
const powerslaveMetro = path.join(music, 'powerslave-metro.wav');

// play-loop: Play selection (Ctrl+Space) starts the count-in, then bars 1-4 loop with the metronome; later the speed
// drops to 70 % at the second click on the Speed list. With "Line as bar" the highlight shows bar 1 during the
// count-in and moves at bar 2, one count-in bar and bar 1 (both 15/16) after the sound started: that move dates the
// start. The slowed part plays the music bed: the app paused while it changed the speed, so its sound there cannot be
// placed exactly.
const playStart = keyAt('play-loop', 'Ctrl+Space');
const loopShown = soundStartAt('play-loop', playStart + 600, LOOP_PLAY_AREA);
const loopBarTwo = soundStartAt('play-loop', loopShown + 300, LOOP_PLAY_AREA, 1);
const loopSound = Math.round(loopBarTwo - 2 * FIRST_BAR_MS);
if (loopShown < loopSound || loopShown - loopSound > 600) throw new Error(`play-loop: the highlight (${loopShown} ms) does not fit the start ${loopSound} ms from bar 2 (${loopBarTwo} ms).`);
const speedClicks = clicks('play-loop').filter((ms) => ms > playStart);
const speedPick = speedClicks[1];
const slowFrom = speedPick - 3500;

// The part the real run opens and plays: its file (from the run's output) rendered like the app plays it.
const RUN = 'real-run';
const runClicks = clicks(RUN);
const runDone = markAt(RUN, 'run done').ms;
const processClick = runClicks.filter((ms) => ms < runDone).at(-1);
const partMark = markAt(RUN, 'part:');
const partPlay = runClicks.find((ms) => ms > partMark.ms);
const partSound = path.join(music, 'cut-part.wav');
if (!fs.existsSync(partSound)) throw new Error(`Render the played part first: ${partSound} (${partMark.text}).`);
const partSoundAt = soundStartAt(RUN, partPlay, PART_LINE_AREA);
const presetClick = runClicks[0];

// ---- shots used by several videos ------------------------------------------------------------------------------
const sheetPlay = clicks('sheet-play')[0];
const sheetSound = soundStartAt('sheet-play', sheetPlay, SHEET_PLAY_AREA);
const playing = (seconds, caption) => soundShot('sheet-play', sheetPlay, sheetSound, seconds, caption, powerslave, 0,
  { zoom: { from: [380, 300, 1000, 700], to: FIRST_SYSTEM }, focus: FIRST_SYSTEM });
const runPick = (seconds, caption) => shot(RUN, presetClick - 1500, processClick + 600, seconds, caption, { area: [0, 60, 1260, 1100], focus: [40, 60, 520, 1050] });
const runRunning = (seconds, caption) => shot(RUN, processClick + 600, runDone + 1200, seconds, caption, { area: [560, 100, 1376, 774], focus: [560, 100, 560, 700] });
const runResult = (seconds, caption) => shot(RUN, runDone + 1200, partMark.ms, seconds, caption,
  { zoom: { from: [560, 100, 1376, 774], to: [560, 100, 1100, 620] }, focus: [560, 100, 560, 700] });
const partPlaying = (seconds, caption) => soundShot(RUN, partPlay, partSoundAt, seconds, caption, partSound, 0,
  { area: [560, 100, 1376, 1000], focus: [560, 100, 560, 980] });

const longer = clicks('longer-note');
const longerNote = (seconds, caption) => shot('longer-note', longer[0] - 600, lastMs('longer-note'), seconds, caption, { area: SHEET, focus: [480, 300, 600, 300] });
const chord = clicks('chord-note');
const chordNote = (seconds, caption) => shot('chord-note', keyAt('chord-note', 'Up') - 800, lastMs('chord-note'), seconds, caption,
  { zoom: { from: [440, 150, 1496, 700], to: [440, 150, 1496, 700] }, focus: [480, 300, 600, 300] });
const drums = clicks('tracks-drums');
const drumAdd = (seconds, caption) => shot('tracks-drums', drums[0] - 400, drums[4] + 1500, seconds, caption, { area: FULL, focus: [700, 100, 1236, 900] });
const drumHits = (seconds, caption) => shot('tracks-drums', keyAt('tracks-drums', 'Down') - 600, lastMs('tracks-drums'), seconds, caption, { area: [100, 330, 1600, 780], focus: [480, 330, 760, 700] });
const zoomShot = (seconds, caption) => shot('zoom', clicks('zoom')[0] - 500, lastMs('zoom'), seconds, caption, { area: FULL, focus: [300, 150, 1336, 1000] });
const keys = clicks('key-scale');
const keyPick = (seconds, caption) => shot('key-scale', keys[0] - 300, keys[4] + 1800, seconds, caption, { area: [600, 100, 1336, 960], focus: [1100, 300, 836, 700] });
const scaleList = (seconds, caption) => shot('key-scale', keys[5] - 400, lastMs('key-scale'), seconds, caption, { area: [0, 300, 1936, 868], focus: [0, 500, 1100, 600] });
const loopStart = clicks('play-loop')[0];
const loopSetup = (seconds, caption) => shot('play-loop', loopStart - 300, playStart - 200, seconds, caption, { area: TOP, focus: [100, 110, 1000, 700] });
const countIn = (seconds, caption) => soundShot('play-loop', playStart, loopSound, seconds, caption, powerslaveMetro, 0,
  { area: TOP, focus: [400, 200, 900, 600] });
const slowDown = (seconds, caption) => shot('play-loop', slowFrom, slowFrom + seconds * 1000, seconds, caption,
  { area: [500, 110, 1100, 700], focus: [700, 150, 700, 500] });
const findTool = (seconds, caption) => shot('find-tool', keyAt('find-tool', 'Ctrl+Q') - 1800, keyAt('find-tool', 'Escape') - 300, seconds, caption, { area: FULL, focus: [0, 100, 1300, 900] });
const progression = clicks('chord-progression');
const progressionOpen = (seconds, caption) => shot('chord-progression', progression[0] - 400, progression[4] + 800, seconds, caption, { area: FULL, focus: [300, 100, 1300, 900] });
const progressionLive = (seconds, caption) => shot('chord-progression', progression[4] + 800, lastMs('chord-progression'), seconds, caption, { area: FULL, focus: [460, 200, 700, 700] });
const skip = clicks('skip-message');
const skipped = (seconds, caption) => shot('skip-message', skip[3] - 800, lastMs('skip-message'), seconds, caption,
  { zoom: { from: FULL, to: [100, 300, 1550, 560] }, focus: [100, 300, 800, 700] });
const myScales = (seconds, caption) => shot('my-scales', clicks('my-scales')[0] - 400, lastMs('my-scales'), seconds, caption, { area: FULL, focus: [600, 100, 1336, 1000] });

// ---- the trailer (storyboard 0:00-0:56) ----------------------------------------------------------------------
const trailer = [
  playing(3.2, 'All my tabs. Ready to practice.'),
  still('logo-ASPECT.png', 2.2),
  runPick(4.2, 'Point it at your tab folder.'),
  runRunning(4.3, 'Real run. Real timer.'),
  runResult(2.6, 'Every song, cut into parts.'),
  partPlaying(4.2, 'Click a part. It plays.'),
  longerNote(4.2, 'Longer note? The bar makes room.'),
  chordNote(3.4, 'Change one note of a chord.'),
  drumHits(3.4, 'Tracks, drums, mute and solo.'),
  zoomShot(3.4, 'Page sized. Dark if you like.'),
  scaleList(3.4, 'Any key. 42 scales.'),
  countIn(4.2, 'Loop it with a click track.'),
  slowDown(3.4, 'Slow it down. Keep the pitch.'),
  findTool(3.4, "Type a tool's name."),
  progressionLive(4.2, 'See it before you press OK.'),
  skipped(4.2, 'It tells you what it skipped.'),
  still('end-ASPECT.png', 3.2),
];
const forAspect = (shots, aspect) => shots.map((item) => (item.still ? { ...item, still: item.still.replace('ASPECT', aspect) } : item));
for (const aspect of ['16x9', '9x16']) writeSpec('trailer', aspect, 'loop1-bed.wav', forAspect(trailer, aspect));

// ---- the 10 shorts (9x16, the problem first, the end card "link in profile") ---------------------------------
const end = still('end-phone-9x16.png', 2.5);
const shorts = [
  ['01', 'loop1-bed.wav', [runResult(2.5, 'Your tab folder, one click?'), runPick(3, 'Pick the folder and preset.'), runRunning(3.5, 'Every song, cut into parts.'), partPlaying(4, 'Click a part. It plays.'), end]],
  ['02', 't02.wav', [shot('longer-note', lastMs('longer-note') - 2500, lastMs('longer-note'), 2.5, 'Bar full? Not anymore.', { area: SHEET, focus: [440, 300, 1000, 400] }), longerNote(6, 'Longer note. The music moves over.'), end]],
  ['03', 't03.wav', [shot('chord-note', lastMs('chord-note') - 2500, lastMs('chord-note'), 2.5, 'One wrong note in a chord?', { area: [440, 150, 1496, 700], focus: [440, 300, 1496, 400] }), chordNote(6.5, 'Pick its octave in Details.'), playing(3.5, 'Play it right away.'), end]],
  ['04', 'loop4-bed.wav', [slowDown(2.5, 'Practice slower, same pitch?'), countIn(4, 'Play it with a count-in.'), slowDown(5.5, 'Pick 70 %. Same pitch.'), end]],
  ['05', 'loop5-bed.wav', [drumHits(2.5, 'Drums in your tabs?'), drumAdd(3.5, 'Add a drum track.'), drumHits(5, 'Type the hits. Mute, solo.'), end]],
  ['06', 'loop1-bed.wav', [skipped(2.5, 'Whole song in another key?'), keyPick(4.5, 'Pick the root, then Minor.'), skipped(4.5, 'Move it within the scale.'), end]],
  ['07', 't02.wav', [findTool(2.5, '58 tools. Which one?'), findTool(4.5, 'Press Ctrl+Q. Type its name.'), progressionLive(4.5, 'Watch the music change.'), end]],
  ['08', 't03.wav', [progressionLive(2.5, 'I-V-vi-IV in two clicks?'), progressionOpen(4, 'Select a bar. Open the tool.'), progressionLive(4.5, 'Four chords. Press OK.'), end]],
  ['09', 'loop4-bed.wav', [countIn(2.5, 'A lesson plan in four bars?'), loopSetup(4.5, 'Loop, metronome and count-in.'), countIn(4.5, 'Count-in, then it plays.'), end]],
  ['10', 'loop5-bed.wav', [zoomShot(2.5, 'Tabs too big on screen?'), zoomShot(6, 'Zoom out to the page.'), playing(3, 'Dark sheet, easy on eyes.'), end]],
];
for (const [number, musicFile, shots] of shorts) writeSpec(`short-${number}`, '9x16', musicFile, shots);

// ---- the how-tos (16x9 and 9x16): five remade batch stories, two new Editor ones ------------------------------
function runStory(name, resultCaption, hookCaption) {
  const sceneName = `run-${name}`;
  const storyClicks = clicks(sceneName);
  const done = markAt(sceneName, 'run done').ms;
  const process = storyClicks.filter((ms) => ms < done).at(-1);
  const last = lastMs(sceneName);
  return [
    shot(sceneName, last - 3000, last, 3, hookCaption, { area: [560, 100, 1376, 774], focus: [560, 100, 560, 700] }),
    shot(sceneName, 0, storyClicks[0] - 300, 2.5, '1. Pick your tab folder.', { area: [0, 60, 1260, 700], focus: [40, 60, 520, 1050] }),
    shot(sceneName, storyClicks[0] - 300, process - 400, 4.5, '2. Pick the preset.', { area: [0, 60, 1260, 1100], focus: [40, 60, 520, 1050] }),
    shot(sceneName, process - 400, done + 1500, 4, '3. Press Process.', { area: [0, 60, 1936, 1100], focus: [40, 60, 520, 1050] }),
    shot(sceneName, done + 1500, last, 6, resultCaption, { zoom: { from: [0, 60, 1936, 1100], to: [560, 100, 1376, 774] }, focus: [560, 100, 560, 700] }),
  ];
}
const howtos = [
  ['midi-to-tab', 'loop4-bed.wav', () => runStory('midi-to-tab', 'Guitar Pro tabs, strings chosen.', 'MIDI file in, tab out.')],
  ['print', 'loop5-bed.wav', () => runStory('print', 'One PDF sheet per instrument.', 'Print the tab you practice.')],
  ['retune', 'loop1-bed.wav', () => runStory('retune', 'Every note checked and moved.', 'Your songs, now in Drop D.')],
  ['slow-down', 'loop4-bed.wav', () => runStory('slow-down', 'Loops at 70, 85, 100 %.', 'Too fast? Practice it slower.')],
  ['transpose', 'loop5-bed.wav', () => runStory('transpose', 'Every song now in C Major.', 'Move songs to another key.')],
  ['live-preview', 'loop1-bed.wav', () => [
    progressionLive(3, 'See the change before keeping it.'),
    findTool(4.5, 'Press Ctrl+Q. Type its name.'),
    progressionOpen(4.5, 'Select a bar. Open the tool.'),
    progressionLive(6, 'The music changes as you edit.'),
    skipped(5, 'Skipped notes are explained.'),
  ]],
  ['keys-scales', 'loop4-bed.wav', () => [
    scaleList(3, 'Any key. 42 scales.'),
    keyPick(6, 'Root first, then Major or Minor.'),
    scaleList(5.5, 'The scale on the fretboard.'),
    myScales(7, 'Make your own from 12 notes.'),
  ]],
];
// A video whose scenes are not all recorded yet is reported and left out; the others are still written.
function tryVideo(name, write) {
  try { write(); } catch (error) { console.log(`${name}: skipped, ${error.message}`); }
}
for (const [name, musicFile, build] of howtos) {
  tryVideo(`howto-${name}`, () => {
    const shots = build();
    for (const aspect of ['16x9', '9x16']) writeSpec(`howto-${name}`, aspect, musicFile, [...shots, still(`end-${aspect}.png`, 3)]);
  });
}

// ---- the catalog (16x9): the whole library listed, then filtered by key and tuning ----------------------------
tryVideo('catalog', () => {
  const all = 'run-catalog';
  const filtered = 'run-catalog-filtered';
  const allDone = markAt(all, 'run done').ms;
  const filteredClicks = clicks(filtered);
  writeSpec('catalog', '16x9', 'loop1-bed.wav', [
    shot(all, allDone + 1500, lastMs(all), 3, 'Every song in one list.', { area: [560, 100, 1376, 774] }),
    shot(all, clicks(all)[0] - 300, allDone + 1500, 6, 'Key and level for every song.', { area: [0, 60, 1936, 1100] }),
    shot(filtered, filteredClicks[0] - 300, filteredClicks.at(-1) + 400, 5, 'Filter: E Minor, Drop D.', { area: [0, 60, 1040, 1100] }),
    shot(filtered, filteredClicks.at(-1) + 400, lastMs(filtered), 5, 'Five songs match. The rest skipped.', { zoom: { from: [0, 60, 1936, 1100], to: [560, 100, 1376, 774] } }),
    still('end-16x9.png', 3),
  ]);
});

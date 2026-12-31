// Builds the sound files of the 2.2 videos in <media>\music22 (make-specs22.mjs and make-video22.ps1 read them):
//   - t01..t05.wav: the music of the old shorts (release\video\tiktok-0N.mp4), used as the short beds;
//   - loop1/4/5-bed.wav: 240 s seamless beds (a 2 s intro, then one loop body repeated; loop1's body ends in the demo music);
//   - "Iron Maiden - Powerslave.wav": the song as the app plays it (CLI "Whole songs as MIDI files", FluidSynth, gm.dls);
//   - powerslave-metro.wav: the app's one-bar count-in, then the song with the metronome (134 bpm, bar 1 in 15/16).
// The played part (cut-part.wav) is rendered after the real run is recorded, with -Part <its .mid>.
//   node make-sounds22.mjs <media> <fluidsynth.exe> <cli.exe> <songs folder with the four demo songs> [-Part <part.mid>]
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const [media, fluidSynth, cli, songs, partFlag, partMidi] = process.argv.slice(2);
if (!media || !fluidSynth) throw new Error('Usage: node make-sounds22.mjs <media> <fluidsynth.exe> <cli.exe> <songs> [-Part <part.mid>]');
const music = path.join(media, 'music22');
const oldVideos = path.resolve('C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/release/video');
const soundFont = 'C:\\Windows\\System32\\drivers\\gm.dls';
const rate = 48000;
// Like the app (Core ClickTrack): the count-in is one bar in the time signature of the bar where playing starts, a
// click on every beat of that signature. Powerslave opens with one bar of 15/16, then 4/4 at 134 bpm.
const bpm = 134;
const firstBarClicks = 15;
const firstBarQuarters = 3.75;
fs.mkdirSync(music, { recursive: true });

function run(program, args) {
  const result = spawnSync(program, args, { encoding: 'utf8' });
  if (result.status !== 0) throw new Error(`${path.basename(program)} ${args.join(' ')}: ${result.stderr || result.stdout}`);
  return result.stdout;
}
const ffmpeg = (args) => run('ffmpeg', ['-v', 'error', '-y', ...args]);
const at = (name) => path.join(music, name);
const render = (midi, wav) => run(fluidSynth, ['-ni', '-q', '-g', '0.5', '-r', String(rate), '-F', wav, soundFont, midi]);

if (partFlag === '-Part') {
  render(partMidi, at('cut-part.wav'));
  console.log(`cut-part.wav from ${path.basename(partMidi)}`);
  process.exit(0);
}

// ---- the beds ---------------------------------------------------------------------------------------------------
for (const number of ['01', '02', '03', '04', '05']) ffmpeg(['-i', path.join(oldVideos, `tiktok-${number}.mp4`), '-vn', '-ac', '2', '-ar', String(rate), at(`t${number}.wav`)]);
ffmpeg(['-i', path.join(oldVideos, 'ScoreShaper-demo-16x9.mp4'), '-vn', '-ac', '2', '-ar', String(rate), at('demo.wav')]);
ffmpeg(['-i', at('t01.wav'), '-i', at('demo.wav'), '-filter_complex',
  '[0]atrim=2.0:15.02,asetpts=N/SR/TB[a];[1]atrim=15.0:25.273,asetpts=N/SR/TB,volume=-0.32dB[b];[a][b]acrossfade=d=0.02:c1=tri:c2=tri[body]',
  '-map', '[body]', at('loop1-body.wav')]);
for (const [number, bodyEnd] of [['4', 14.8], ['5', 13.636]]) ffmpeg(['-i', at(`t0${number}.wav`), '-af', `atrim=2.0:${bodyEnd},asetpts=N/SR/TB`, at(`loop${number}-body.wav`)]);
for (const number of ['1', '4', '5']) {
  ffmpeg(['-i', at(`t0${number}.wav`), '-af', 'atrim=0:2.0', at(`loop${number}-intro.wav`)]);
  ffmpeg(['-i', at(`loop${number}-intro.wav`), '-stream_loop', '30', '-i', at(`loop${number}-body.wav`), '-filter_complex', '[0][1]concat=n=2:v=0:a=1,atrim=0:240', at(`loop${number}-bed.wav`)]);
}

// ---- Powerslave as the app plays it, and with the count-in and metronome ----------------------------------------
const midiFolder = path.join(media, 'midi22');
run(cli, ['--input', songs, '--output', midiFolder, '--preset', 'Whole songs as MIDI files']);
const songMidi = fs.readdirSync(midiFolder, { recursive: true }).map(String).find((name) => /Powerslave.*\.mid$/i.test(name));
if (!songMidi) throw new Error(`No Powerslave MIDI file in ${midiFolder}.`);
const song = at('Iron Maiden - Powerslave.wav');
render(path.join(midiFolder, songMidi), song);

const clickSeconds = 40;
const beat = 60 / bpm;
const samples = new Float32Array(Math.ceil(clickSeconds * rate));
function click(seconds, isAccent) {
  const frequency = isAccent ? 1600 : 1100;
  const start = Math.floor(seconds * rate);
  for (let index = 0; index < Math.floor(0.035 * rate) && start + index < samples.length; index++) {
    samples[start + index] += 0.45 * Math.sin(2 * Math.PI * frequency * index / rate) * Math.exp(-index / (0.008 * rate));
  }
}
const firstBarSeconds = firstBarQuarters * beat;
const firstBarClick = firstBarSeconds / firstBarClicks;
for (let index = 0; index < firstBarClicks; index++) click(index * firstBarClick, index === 0);
const songStart = firstBarSeconds;
for (let index = 0; index < firstBarClicks; index++) click(songStart + index * firstBarClick, index === 0);
for (let time = songStart + firstBarQuarters * beat, index = 0; time < clickSeconds; index++, time += beat) click(time, index % 4 === 0);
const wave = Buffer.alloc(44 + samples.length * 4);
wave.write('RIFF', 0); wave.writeUInt32LE(36 + samples.length * 4, 4); wave.write('WAVE', 8);
wave.write('fmt ', 12); wave.writeUInt32LE(16, 16); wave.writeUInt16LE(1, 20); wave.writeUInt16LE(2, 22);
wave.writeUInt32LE(rate, 24); wave.writeUInt32LE(rate * 4, 28); wave.writeUInt16LE(4, 32); wave.writeUInt16LE(16, 34);
wave.write('data', 36); wave.writeUInt32LE(samples.length * 4, 40);
for (let index = 0; index < samples.length; index++) {
  const value = Math.max(-1, Math.min(1, samples[index])) * 32767;
  wave.writeInt16LE(value | 0, 44 + index * 4);
  wave.writeInt16LE(value | 0, 46 + index * 4);
}
fs.writeFileSync(at('clicks-powerslave.wav'), wave);
const delayMs = Math.round(songStart * 1000);
ffmpeg(['-i', at('clicks-powerslave.wav'), '-i', song, '-filter_complex', `[1]atrim=0:38,adelay=${delayMs}|${delayMs}[s];[0][s]amix=inputs=2:normalize=0,atrim=0:${clickSeconds}`, at('powerslave-metro.wav')]);
console.log(`music22 ready: beds, Powerslave, count-in (song starts ${songStart.toFixed(3)} s after the first click)`);

// node make-cache.mjs   reads all songs with song-reader.mjs in two processes and writes cache/<place>.json and cache/index.json
import fs from 'node:fs';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { CACHE, INPUT, listSongs, readSong, eachBeat } from './song-reader.mjs';

const HALVES = 2;
const started = Date.now();
const half = process.argv[2] === undefined ? null : Number(process.argv[2]);

/** One line of the index: numbers that let a script choose songs without opening them. */
function describe(file, place) {
  const entry = { place, file, format: path.extname(file).slice(1).toLowerCase(), cache: `${String(place).padStart(4, '0')}.json` };
  try {
    const song = readSong(INPUT + file);
    const counts = { bars: song.bars.length, tracks: song.tracks.length, drumTracks: song.tracks.filter(track => track.drums).length, staves: 0, beats: 0, notes: 0, ties: 0, lostTies: song.lostTies ?? 0, bytesLeft: song.bytesLeft ?? 0, graces: 0, harmonics: 0, bends: 0, filePitchDiffers: 0 };
    counts.staves = song.tracks.reduce((sum, track) => sum + track.staffCount, 0);
    for (const { beat } of eachBeat(song)) {
      counts.beats++;
      if (beat.grace) counts.graces++;
      for (const note of beat.notes) {
        counts.notes++;
        if (note.tieFrom) counts.ties++;
        if (note.harm) counts.harmonics++;
        if (note.bend) counts.bends++;
        if (note.filePitch !== undefined) counts.filePitchDiffers++;
      }
    }
    fs.writeFileSync(path.join(CACHE, entry.cache), JSON.stringify(song));
    Object.assign(entry, { version: song.version, title: song.title ?? '', artist: song.artist ?? '', tempo: song.tempo }, counts);
    if (song.warnings) entry.warnings = song.warnings;
  } catch (error) { entry.error = String(error.message ?? error); entry.errorAt = error.stack?.split('\n')[1]?.trim(); }
  return entry;
}

if (half !== null) {
  const entries = [];
  listSongs().forEach((file, index) => { if (index % HALVES === half) entries.push(describe(file, index + 1)); });
  fs.writeFileSync(path.join(CACHE, `half${half}.json`), JSON.stringify(entries));
} else {
  fs.mkdirSync(CACHE, { recursive: true });
  const codes = await Promise.all(Array.from({ length: HALVES }, (_, number) => new Promise(done => spawn(process.execPath, [fileURLToPath(import.meta.url), number], { stdio: 'inherit' }).on('exit', done))));
  if (codes.some(code => code !== 0)) throw new Error(`a half failed: ${codes}`);
  const songs = Array.from({ length: HALVES }, (_, number) => JSON.parse(fs.readFileSync(path.join(CACHE, `half${number}.json`), 'utf8'))).flat().sort((a, b) => a.place - b.place);
  const seconds = Math.round((Date.now() - started) / 100) / 10, failed = songs.filter(song => song.error);
  fs.writeFileSync(path.join(CACHE, 'index.json'), JSON.stringify({ made: new Date().toISOString(), seconds, input: INPUT, songs }, null, 1));
  for (let number = 0; number < HALVES; number++) fs.rmSync(path.join(CACHE, `half${number}.json`));
  const perFormat = {};
  for (const song of songs) { const count = perFormat[song.format] ??= [0, 0]; count[0]++; if (song.error) count[1]++; }
  console.log(`${songs.length} songs in ${seconds} s; per format [songs, not readable]: ${JSON.stringify(perFormat)}`);
  for (const song of failed.slice(0, 40)) console.log(`place ${song.place} (${song.format}): ${song.error} ${song.errorAt ?? ''}`);
}

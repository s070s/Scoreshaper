// node check-cache.mjs   laws and known numbers for the cache; the full list of bar exceptions goes to cache/bar-exceptions.json
import fs from 'node:fs';
import path from 'node:path';
import { CACHE, readIndex, walkSongs, eachBeat, noteAt, harmonicPitch } from './song-reader.mjs';

const started = Date.now();
const { songs } = readIndex();
const old = entry => /^gp[345]$/.test(entry.format);
const say = (name, value, wanted) => console.log(`${wanted === undefined ? '    ' : String(value) === String(wanted) ? 'OK  ' : 'DIFF'} ${name}: ${value}${wanted === undefined ? '' : ` (known: ${wanted})`}`);

// ---- laws: bar lengths
const bars = {}; // per format: how many voices of a bar add up, and why the others do not
const exceptions = [];
/** The length in ticks as it is written, without alphaTab's cutting to whole ticks. */
const exactLength = beat => { const plain = 3840 / (beat.dur < 0 ? 1 / -beat.dur : beat.dur) * [1, 1.5, 1.75][beat.dots ?? 0]; return beat.tuplet && beat.tuplet[1] > 0 ? plain * beat.tuplet[1] / beat.tuplet[0] : plain; };
function checkBar(entry, song, trackIndex, staffIndex, bar, voice, beats) {
  const count = bars[entry.format] ??= { right: 0, empty: 0, rounding: 0, 'tuplet 2, 4 or 8 that alphaTab does not shorten': 0, short: 0, long: 0, songs: new Set() };
  if (beats.every(beat => beat.empty)) { count.empty++; return; }
  const wanted = song.bars[bar].len, main = beats.filter(beat => !beat.grace), sum = main.reduce((total, beat) => total + beat.len, 0);
  if (sum === wanted) { count.right++; return; }
  if (main.length === 1 && main[0].rest && main[0].dur === 1) { count.right++; return; }
  const exact = main.reduce((total, beat) => total + exactLength(beat), 0);
  if (Math.abs(exact - wanted) < 0.01) { count.rounding++; return; }
  const why = main.some(beat => beat.tuplet?.[1] === -1) ? 'tuplet 2, 4 or 8 that alphaTab does not shorten' : sum < wanted ? 'short' : 'long';
  count[why]++;
  count.songs.add(entry.place);
  exceptions.push({ place: entry.place, format: entry.format, track: trackIndex + 1, staff: staffIndex + 1, bar: bar + 1, voice: voice + 1, wanted, sum, why });
}

// ---- known numbers of earlier rounds
const GUITAR = { 6: [40, 45, 50, 55, 59, 64], 7: [35, 40, 45, 50, 55, 59, 64], 8: [30, 35, 40, 45, 50, 55, 59, 64] };
const BASS = { 4: [28, 33, 38, 43], 5: [23, 28, 33, 38, 43], 6: [23, 28, 33, 38, 43, 48] };
/** For guitar and bass staves with a usual number of strings: D standard (every string two half tones lower) and the own tuning, both lowest string first. */
function lowerTuning(track, staff) {
  if (staff.drums || !staff.tuning) return null;
  const family = track.program >= 24 && track.program <= 31 ? GUITAR : track.program >= 32 && track.program <= 39 ? BASS : null;
  const wanted = family?.[staff.tuning.length]?.map(pitch => pitch - 2), own = [...staff.tuning].reverse();
  return wanted ? { wanted, own, same: wanted.every((pitch, string) => pitch === own[string]) } : null;
}
const harmonics = { all: 0, songs: 0, artificial: 0, songsWithArtificial: 0, artificialOld: 0, songsOld: 0 };
const drums = { old: { songs: 0, doubled: 0, blocked: 0, hits: 0 }, gp: { songs: 0, doubled: 0, blocked: 0, hits: 0 }, gpx: { songs: 0, doubled: 0, blocked: 0, hits: 0 } };
const law = { ties: 0, tieWithoutOrigin: 0, tieOnSharedOrigin: 0, badAddress: 0, pitchOutside: 0, pitchOutsideSongs: new Set(), velocityOutside: 0, stringOutside: 0, negativeFret: 0, playbackBack: 0, startWrong: 0 };

for (const { entry, song } of walkSongs()) {
  song.bars.reduce((start, bar) => { if (bar.start !== start) law.startWrong++; return start + bar.len; }, 0);
  for (const [trackIndex, track] of song.tracks.entries()) for (const [staffIndex, staff] of track.staves.entries()) {
    if (staff.bars.length !== song.bars.length) law.startWrong++;
    staff.bars.forEach((voices, bar) => voices.forEach((beats, voice) => { if (beats.length) checkBar(entry, song, trackIndex, staffIndex, bar, voice, beats); }));
  }
  const lowered = new Map(song.tracks.flatMap(track => track.staves.map(staff => [staff, lowerTuning(track, staff)])));
  let natural = 0, artificial = 0, drumHits = false, doubled = 0, blocked = 0;
  const kind = old(entry) ? 'old' : entry.format;
  for (const { track, staff, voice, bar, index, beat, trackIndex, staffIndex } of eachBeat(song)) {
    const sounds = new Map();
    beat.notes.forEach((note, noteIndex) => {
      if (note.vel < 1 || note.vel > 127) law.velocityOutside++;
      if (note.tieFrom) {
        law.ties++;
        const origin = noteAt(song, trackIndex, staffIndex, voice, note.tieFrom);
        if (!origin) law.tieWithoutOrigin++;
        else if (`${origin.tieTo}` !== `${[bar, index, noteIndex]}`) law.tieOnSharedOrigin++;
      }
      for (const name of ['tieTo', 'hopoTo', 'hopoFrom', 'slideTo']) if (note[name] && !noteAt(song, trackIndex, staffIndex, voice, note[name])) law.badAddress++;
      if (staff.drums) {
        const sound = kind === 'old' ? note.drum : note.sound; // earlier rounds compared the number of the file in old songs
        if (!beat.grace && !(kind === 'old' && note.tieFrom)) sounds.set(sound, (sounds.get(sound) ?? 0) + 1);
        return;
      }
      if (!(note.pitch >= 0 && note.pitch <= 127)) { law.pitchOutside++; law.pitchOutsideSongs.add(entry.place); }
      if (staff.tuning && !(note.str >= 1 && note.str <= staff.tuning.length)) law.stringOutside++;
      if (note.fret < 0) law.negativeFret++;
      // counted as in round 8: guitar and bass, no tied and no dead notes, no harmonic without a sound of its own
      const change = lowered.get(staff), up = harmonicPitch(note.harmAt ?? 0);
      if (note.harm !== 'Natural' || note.tieFrom || note.dead || !change || !up) return;
      natural++;
      if (change.same) return;
      const above = change.own[note.str - 1] + up - change.wanted[note.str - 1], fret = above - up;
      if (above !== up && ![12, 19, 24, 28].includes(above) && fret >= 0 && fret <= 24) artificial++;
    });
    if (!sounds.size) continue;
    drumHits = true;
    const counts = [...sounds.values()];
    if (counts.some(count => count > 1)) { doubled++; blocked += counts.filter(count => count === 1).length; }
  }
  harmonics.all += natural; harmonics.artificial += artificial;
  if (natural) harmonics.songs++;
  if (artificial) { harmonics.songsWithArtificial++; if (kind === 'old') harmonics.songsOld++; }
  if (kind === 'old') harmonics.artificialOld += artificial;
  if (drumHits) drums[kind].songs++;
  if (doubled) drums[kind].doubled++;
  if (blocked) { drums[kind].blocked++; drums[kind].hits += blocked; }
}

const total = (list, field) => list.reduce((sum, entry) => sum + (entry[field] ?? 0), 0);
const oldSongs = songs.filter(old), gpSongs = songs.filter(song => song.format === 'gp');
console.log('--- known numbers');
say('songs', songs.length, 1162);
say('songs that cannot be read', songs.filter(song => song.error).length);
say('bars in old songs', total(oldSongs, 'bars'), 148977);
say('bars in .gp songs', total(gpSongs, 'bars'), 32407);
say('songs without a title', songs.filter(song => !song.title?.trim()).length, 91);
say('natural harmonics / songs with one', `${harmonics.all} / ${harmonics.songs}`, '6300 / 239');
say('natural harmonics that turn artificial in D standard / songs', `${harmonics.artificial} / ${harmonics.songsWithArtificial}`, '4451 / 180');
say('  the same in old songs only', `${harmonics.artificialOld} / ${harmonics.songsOld}`);
console.log('     why: the earlier readers looked for "Natural"; 40 .gp songs (Guitar Pro 8) write "natural". alphaTab reads both, so the cache is right; without those 40 songs it gives 6300 / 239 and 4451 / 180.');
for (const [kind, wanted] of [['old', '746 / 187 / 114 / 10130'], ['gp', '176 / 22 / 12 / 459'], ['gpx', '56 / 0 / 0 / 0']]) say(`drums in ${kind} songs: songs / with a doubled drum in a beat / with another hit beside it / those hits`, Object.values(drums[kind]).join(' / '), wanted);
const all = Object.values(drums), sumOf = name => all.reduce((sum, one) => sum + one[name], 0);
say('drums together: hits in songs of drum songs', `${sumOf('hits')} in ${sumOf('blocked')} of ${sumOf('songs')}`, '10589 in 126 of 978');
console.log('     why: alphaTab reads drum 27 as 42 (28 as 60, 32 as 31), so songs 164, 586 and 905 have 207 hits more; song 776 (454 hits) and three others have a channel 10 track without the drum mark, which is no drum track for alphaTab.');
console.log('--- laws');
say('master bars that do not follow each other, or staves with another number of bars', law.startWrong, 0);
say('tied notes', law.ties);
say('tied notes whose origin is missing in the model', law.tieWithoutOrigin, 0);
say('tied notes of the file without any origin (alphaTab makes normal notes of them)', `${total(songs, 'lostTies')} in ${songs.filter(song => song.lostTies).length} songs`);
say('tied notes that hang on a note which holds another tie as well (song 864: two notes on one string in one beat)', law.tieOnSharedOrigin, 2);
say('other addresses that lead nowhere', law.badAddress, 0);
say('pitches outside 0 to 127', `${law.pitchOutside} in songs ${[...law.pitchOutsideSongs].join(' ') || '-'}`);
say('strings outside the tuning', law.stringOutside, 0);
say('frets below 0 (so in the files: dead notes, notes below the lowest string)', law.negativeFret);
say('velocities outside 1 to 127', law.velocityOutside, 0);
say('.gp notes whose fret + string + capo is not the MIDI number of the file (5 and 847: capo 12; 864: two notes on one string)', `${total(songs, 'filePitchDiffers')} in songs ${songs.filter(song => song.filePitchDiffers).map(song => song.place).join(' ')}`);
const bytesLeft = {};
for (const song of oldSongs) bytesLeft[song.bytesLeft ?? 0] = (bytesLeft[song.bytesLeft ?? 0] ?? 0) + 1;
say('old songs by bytes left behind the last beat (0 to 4 is normal)', JSON.stringify(bytesLeft));
console.log('--- bars: voices that add up, and those that do not (two earlier readers give the same sum for each short and long one: the files are so)');
for (const [format, count] of Object.entries(bars)) console.log(`    ${format}: ${Object.entries(count).map(([name, value]) => `${name} ${value.size ?? value}`).join(', ')}`);
fs.writeFileSync(path.join(CACHE, 'bar-exceptions.json'), JSON.stringify(exceptions));
console.log(`checked in ${Math.round((Date.now() - started) / 100) / 10} s`);

/*
 SONG READER: one plain model for .gp, .gpx, .gp5, .gp4 and .gp3, with the meaning alphaTab 1.8.4 gives a song after
 its finish step (ScoreLoader.LoadScoreFromBytes with default settings). It is a port of the C# in
 ../ss-audit/alphatab (Gp3To5Importer, GpifParser, GpxFileSystem, ModelUtils.Consolidate, Score.Finish), quirks included.

   import { listSongs, songPath, readSong, readIndex, loadSong, walkSongs, eachBeat, eachNote, noteAt } from './song-reader.mjs';
   readSong(fullPath)        reads the file itself (5 to 300 ms)
   loadSong(place or entry)  reads the same model from the cache (made by make-cache.mjs)
   walkSongs(entry => true)  all songs of the cache, one after the other: yields { entry, song }
   eachBeat(song)            yields { track, staff, bar, voice, index, beat, master, trackIndex, staffIndex }  (bar = place from 0)
   eachNote(song)            the same plus { note, noteIndex }
   noteAt(song, trackIndex, staffIndex, voice, [bar, beat, note])   the note an address (tieFrom, tieTo, ...) points to

 A FIELD THAT IS NOT THERE HAS ITS DEFAULT: false, 0, none or empty. Never written: false, null, "", []. Exceptions that are
 always written: at, len, dur of a beat, notes of a beat (empty list = rest), dyn of a beat with notes, vel of a note.
 All ticks: 960 per quarter. Bar, beat and note places count from 0 (bar number on paper = place + 1).

 SONG   file, format ("gp3" "gp4" "gp5" "gpx" "gp"), version (old files: a number, 300 to 510; .gp and .gpx: the text GPVersion of the program that wrote it, "8.1.3")
        title, subtitle, artist, album, words, music, copyright, tab (who wrote it), instructions, notices
        tempo (first BPM), tempoLabel, bars [MASTER BAR], tracks [TRACK]
        warnings: things of the file that alphaTab reads in a strange way (texts for people)
        lostTies (tied notes without an origin: alphaTab makes normal notes of them), bytesLeft (old files: bytes behind the last beat)
        lyricsTrack, lyricsLines [[start bar from 0, text]]: old files, the lines as typed (the words also stand on the beats)

 MASTER BAR   num, den, start (tick in the song, bars written once, no repeats), len (ticks of the time signature; a pickup
        bar has the length of its music), pickup, key (-7 flats to 7 sharps, as staff 1 of track 1 has it), minor
        repeatStart, repeatCount (times the part is played, at the repeat end), endings (bits: 1 = first ending, 2 = second)
        section (text), letter (rehearsal letter; only with section or alone), hasSection
        feel ("Triplet8th" "Triplet16th" "Dotted8th" "Dotted16th" "Scottish8th" "Scottish16th")
        directions ["TargetCoda" "TargetSegno" "TargetFine" "JumpDaCapo" "JumpDalSegnoAlCoda" ...]
        tempos [{ at (0 to 1 of the bar), bpm, linear, text, hidden }]: as alphaTab lists them, not sorted; OLD FILES HAVE THE
          FIRST TEMPO TWICE in bar 1, and a second mark with the same bpm in one bar is lost (both are so in alphaTab)
        freeTime, doubleBar, fermatas [[tick in the bar, "Short" "Medium" "Long", length]]

 TRACK  name, short (at most 10 letters), program (0 to 127; drums 0), bank, port, channel, channel2 (0 to 15 and more, as
        alphaTab numbers them anew: drums 9), volume and pan (0 to 16; centre 8), muted, solo, hidden (not in the multi-track view)
        drums, kit [[id, sound, name]] (only .gp files with an own drum list)
        tuning, capo: of the first staff; staffCount; staves [STAFF]
        (two old tracks on the same channel share program, volume, pan, mute and solo: the last track wins)
 STAFF  tuning [pitch of the highest string ... lowest] (absent for drums and piano), capo, tuningName, drums
        transpose (display transposition; -12 for guitars), noTab, noNotes (staff kinds that are switched off)
        keys [[key, minor (0/1)] per bar] only when they differ from the master bars; clef of the first bar
        bars [bar place][voice] = [BEAT]. A second or later voice that is empty is [], so are missing voices.

 BEAT   at, len: display start in the bar and display length. pAt, pLen: playback start and length, only when they differ
        dur: written duration 1 2 4 8 16 32 64 128 256 (-2 = double whole, -4 = four wholes); dots 1 or 2; tuplet [3, 2]
          (old files: [2, -1], [4, -1] and [8, -1] for tuplet numbers alphaTab does not shorten)
        rest, empty (an empty place, no written rest), grace "before" or "on" (len 0; dur as alphaTab sets it, pLen = its sound)
        text, chord (name), chordBox [first fret, highest string ... lowest] (-1 = not played), lyrics [per line]
        dyn "ppp" to "fff" (one for the whole beat), cresc "Crescendo" or "Decrescendo"
        whammy [[offset 0 to 60, value]] (value 4 = whole tone, 2 = half tone), whammyType "Custom" "Dive" "Dip" "Hold" "Predive" "PrediveDive"
        vibrato "Slight" or "Wide" (with the bar), fade "FadeIn" "FadeOut" "VolumeSwell"
        brush "BrushUp" "BrushDown" "ArpeggioUp" "ArpeggioDown", brushLen (ticks), rasgueado, golpe
        tremolo (marks, 1 to 5), pick "Up" or "Down", slap, pop, tap
        ottava "8va" "8vb" "15ma" "15mb", wah "Open" "Closed", slashed, deadSlap, barre [fret, "Half" or "Full"], timer, legato
        letRing, palmMute (some note has it, or it carries over a rest)
        autos [{ type "program" "volume" "pan" "bank", at (0 to 1 of the bar), value }]
 NOTE   str (1 = LOWEST string), fret (can be below 0, so in the files: dead notes, notes below the string), both absent for piano; pitch (real MIDI number with capo and harmonic; NOT there on drum staves)
        drum (articulation as alphaTab has it: old files and .gpx a sound id, .gp a place in kit), sound (the MIDI drum that is
          heard, also where alphaTab keeps a drum grace note as a string note: then str and fret are there and drum is not)
        tieFrom, tieTo [bar, beat, note]: this note is held on from that note / that note holds this one on (same staff and voice)
        hopoTo, hopoFrom (hammer-on or pull-off), slideTo [bar, beat, note]
        slide "Shift" "Legato" "OutUp" "OutDown" "PickSlideDown" "PickSlideUp", slideIn "IntoFromBelow" "IntoFromAbove"
        bend [[offset 0 to 60, value]] (value 4 = whole tone; after alphaTab's own clean-up), bendType "Bend" "Release" "BendRelease"
          "Hold" "Prebend" "PrebendBend" "PrebendRelease" "Custom"
        harm "Natural" "Artificial" "Pinch" "Tap" "Semi" "Feedback", harmAt (fret value such as 12, 7, 3.2)
        vibrato "Slight" "Wide", dead, ghost, accent "Normal" "Heavy" "Tenuto", staccato, palmMute, letRing
        trill (real pitch of the second note), trillFret, trillSpeed (16, 32, 64), ornament, tapLeft
        leftFinger, rightFinger (0 thumb, 1 index, 2 middle, 3 ring, 4 little; -1 open or dead)
        accidental "ForceSharp" "ForceFlat" "ForceNatural" "ForceNone" "ForceDoubleSharp" "ForceDoubleFlat"
        percent (sounding part of the length, old files, only when not 1), vel (velocity 1 to 127 as alphaTab's MIDI writer gives it)
        filePitch (.gp only: the MIDI number written in the file, only when it is not the pitch of fret + string + capo)

 NOT IN THE MODEL: page setup and style sheets, colours, beam marks, stem directions, sustain pedals, simile marks, sync points
   and audio tracks, RSE sound settings. NOT APPLIED: the app's own repairs after loading (DrumKitFixer renumbers drum, BendSimplifier
   shortens odd bends, ConcertKeyFixer moves keys back, TempoFixer drops 0 BPM); swing (feel) does not move any playback tick.
 Texts of old files are read as UTF-8, as the app does: accented letters of old Windows files come out as U+FFFD.
*/
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';

export const INPUT = 'C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/input/';
export const CACHE = path.join(path.dirname(fileURLToPath(import.meta.url)), 'cache');

// ---------------------------------------------------------------- walking
/** Relative paths of all songs, sorted by name (code order, as earlier rounds sorted them); place = position + 1. */
export const listSongs = () => fs.readdirSync(INPUT, { recursive: true }).map(String).filter(name => /\.gp[345x]?$/i.test(name)).sort();
export const songPath = place => INPUT + listSongs()[place - 1];
let indexInMemory;
export const readIndex = () => indexInMemory ??= JSON.parse(fs.readFileSync(path.join(CACHE, 'index.json'), 'utf8'));
export function loadSong(placeOrEntry) {
  const entry = typeof placeOrEntry === 'number' ? readIndex().songs[placeOrEntry - 1] : placeOrEntry;
  return JSON.parse(fs.readFileSync(path.join(CACHE, entry.cache), 'utf8'));
}
export function* walkSongs(wanted = () => true) {
  for (const entry of readIndex().songs) if (!entry.error && wanted(entry)) yield { entry, song: loadSong(entry) };
}
export function* eachBeat(song) {
  for (const [trackIndex, track] of song.tracks.entries())
    for (const [staffIndex, staff] of track.staves.entries())
      for (let bar = 0; bar < staff.bars.length; bar++)
        for (let voice = 0; voice < staff.bars[bar].length; voice++) {
          const beats = staff.bars[bar][voice];
          for (let index = 0; index < beats.length; index++) yield { track, staff, bar, voice, index, beat: beats[index], master: song.bars[bar], trackIndex, staffIndex };
        }
}
export function* eachNote(song) {
  for (const place of eachBeat(song)) for (let noteIndex = 0; noteIndex < place.beat.notes.length; noteIndex++) yield { ...place, note: place.beat.notes[noteIndex], noteIndex };
}
export const noteAt = (song, trackIndex, staffIndex, voice, [bar, beat, note]) => song.tracks[trackIndex].staves[staffIndex].bars[bar][voice][beat].notes[note];

// ---------------------------------------------------------------- reading a file
export function readSong(filePath) {
  const bytes = fs.readFileSync(filePath);
  const start = bytes.toString('latin1', 0, 4);
  let song;
  if (start.startsWith('PK')) song = readGpif(unzip(bytes), 'gp');
  else if (start === 'BCFZ' || start === 'BCFS') song = readGpif(openGpx(bytes), 'gpx');
  else song = readOld(bytes);
  if (!song.format) song.format = path.extname(filePath).slice(1).toLowerCase();
  finishSong(song);
  return toPlain(song, path.basename(filePath));
}

// ---------------------------------------------------------------- building blocks, with alphaTab's default values
const newSong = () => ({ texts: {}, bars: [], tracks: [], warnings: [] });
const newMaster = () => ({ index: 0, num: 4, den: 4, start: 0, pickup: false, repeatStart: false, repeatCount: 0, endings: 0, section: null, feel: '', directions: [], tempos: [], freeTime: false, doubleBar: false, fermatas: [] });
const newSound = () => ({ volume: 15, pan: 8, port: 1, program: 0, bank: 0, channel: 0, channel2: 0, muted: false, solo: false });
const newTrack = () => ({ index: 0, name: '', short: '', hidden: false, kit: [], staves: [], sound: newSound() });
const newStaff = track => ({ track, index: track.staves.length, bars: [], tuning: [], tuningName: '', capo: 0, transpose: 0, drums: false, tab: true, notes: true, chords: new Map() });
const newBar = () => ({ index: 0, prev: null, next: null, staff: null, voices: [], clef: 'G2', key: 0, minor: 0 });
const newVoice = () => ({ bar: null, index: 0, beats: [], empty: true });
const newBeat = () => ({ index: 0, prev: null, next: null, voice: null, notes: [], byString: null, empty: false, dur: 4, dots: 0, tupletNum: -1, tupletDen: -1, grace: '', graceGroup: null, at: 0, len: 0, pAt: 0, pLen: 0,
  text: null, chordId: null, lyrics: null, dyn: 'f', cresc: '', whammy: null, whammyType: '', vibrato: '', fade: '', brush: '', brushLen: 0, rasgueado: '', golpe: '', tremolo: null, pick: '', slap: false, pop: false, tap: false,
  ottava: '', wah: '', slashed: false, deadSlap: false, barreFret: -1, barreShape: '', timer: null, legato: false, letRing: false, palmMute: false, autos: [] });
const newNote = () => ({ beat: null, index: 0, str: -1, fret: -1, octave: -1, tone: -1, drum: -1, tie: false, tieOrigin: null, tieTarget: null, hopo: false, hopoTarget: null, hopoOrigin: null, slide: '', slideIn: '', slideTarget: null,
  bend: null, bendType: '', bendOrigin: null, continued: false, harm: '', harmAt: 0, vibrato: '', dead: false, ghost: false, accent: '', staccato: false, palmMute: false, letRing: false, trill: -1, trillSpeed: 32, ornament: '', tapLeft: false,
  leftFinger: -2, rightFinger: -2, accidental: '', percent: 1, filePitch: null });

function addMaster(song, master) {
  master.index = song.bars.length;
  song.bars.push(master);
}
function addStaves(track, count) { while (track.staves.length < count) track.staves.push(newStaff(track)); }
function addBar(staff, bar) {
  bar.staff = staff;
  bar.index = staff.bars.length;
  if (staff.bars.length) { bar.prev = staff.bars.at(-1); bar.prev.next = bar; }
  staff.bars.push(bar);
}
function addVoice(bar, voice) { voice.bar = bar; voice.index = bar.voices.length; bar.voices.push(voice); }
function addBeat(voice, beat) {
  beat.voice = voice;
  beat.index = voice.beats.length;
  voice.beats.push(beat);
  if (!beat.empty) voice.empty = false;
}
function addNote(beat, note) {
  note.beat = beat;
  note.index = beat.notes.length;
  beat.notes.push(note);
  if (note.str >= 0) (beat.byString ??= [])[note.str] = note;
}
const addWhammy = (beat, offset, value) => { (beat.whammy ??= []).push([offset, value]); beat.whammyType ||= 'Custom'; };
const addBend = (note, offset, value) => { (note.bend ??= []).push([offset, value]); note.bendType ||= 'Custom'; };
const emptyBeat = () => Object.assign(newBeat(), { empty: true });

// ---------------------------------------------------------------- music rules of alphaTab
const same = (a, b) => Math.abs(a - b) < 1e-5;
const ticksOf = duration => Math.trunc(960 * (4 / (duration < 0 ? 1 / -duration : duration)));
const barTicks = master => master.num * ticksOf(master.den);
const isRest = beat => beat.empty || (!beat.deadSlap && beat.notes.length === 0);
const harmonicValue = fret => ({ 2: 2.4, 3: 3.2, 8: 8.2, 10: 9.6, 14: 14.7, 15: 14.7, 21: 21.7, 22: 21.7 })[fret] ?? ([4, 5, 7, 9, 12, 16, 17, 19, 24].includes(fret) ? fret : 12);
/** Half tones a harmonic at this fret value sounds above the open string (natural) or above the fretted note (others). */
export function harmonicPitch(at) {
  if (same(at, 2.4)) return 36;
  if (same(at, 2.7)) return 34;
  if (at < 3) return 0;
  for (const [limit, up] of [[3.5, 31], [4, 28], [5, 24], [6, 34], [7, 19], [8.5, 36], [9, 28], [10, 34], [11, 0], [12, 12]]) if (at <= limit) return up;
  if (at < 14) return 0;
  for (const [limit, up] of [[15, 34], [16, 28], [17, 36], [18, 0], [19, 19], [21, 0], [22, 36], [24, 24]]) if (at <= limit) return up;
  return 0;
}
function openPitch(note) { // with capo
  const { tuning, capo } = note.beat.voice.bar.staff;
  if (!tuning.length) return capo;
  const pitch = tuning[tuning.length - note.str];
  if (pitch === undefined) throw new Error(`string ${note.str} on a staff with ${tuning.length} strings`);
  return capo + pitch;
}
function pitchOf(note, withHarmonic = true) {
  if (note.str < 0) return note.drum >= 0 ? note.drum : note.octave >= 0 && note.tone >= 0 ? note.octave * 12 + note.tone : 0;
  const open = openPitch(note);
  if (!withHarmonic || !note.harm) return note.fret + open;
  return note.harm === 'Natural' ? harmonicPitch(note.harmAt) + open : note.fret + open + harmonicPitch(note.harmAt);
}
const KEY_ACCIDENTALS = Array.from({ length: 15 }, (_, place) => {
  const key = place - 7, degrees = [0, 0, 0, 0, 0, 0, 0];
  for (let i = 0; i < Math.abs(key); i++) degrees[(key > 0 ? [3, 0, 4, 1, 5, 2, 6] : [6, 2, 5, 1, 4, 0, 3])[i]] = Math.sign(key);
  return degrees;
});
const SPELLINGS = [[[0, 0], [1, -2], [6, 1]], [[0, 1], [1, -1], [6, 2]], [[1, 0], [0, 2], [2, -2]], [[1, 1], [2, -1], [3, -2]], [[2, 0], [1, 2], [3, -1]], [[3, 0], [2, 1], [4, -2]], [[3, 1], [4, -1], [2, 2]], [[4, 0], [3, 2], [5, -2]], [[4, 1], [5, -1]], [[5, 0], [4, 2], [6, -2]], [[5, 1], [6, -1], [0, -2]], [[6, 0], [5, 2], [0, -1]]];
/** The accidental a note of this pitch shows in this key: 1 sharp, -1 flat, 0 natural, null none. */
function shownAccidental(key, pitch) {
  const chroma = ((pitch % 12) + 12) % 12, ofKey = KEY_ACCIDENTALS[key + 7];
  if (!ofKey) throw new Error(`key signature ${key}`);
  const found = SPELLINGS[chroma].find(([degree, offset]) => ofKey[degree] === offset);
  if (found) return null;
  const black = [1, 3, 6, 8, 10].includes(chroma);
  return black ? (key < 0 ? -1 : 1) : 0;
}
const VELOCITY = { ppp: 15, pp: 31, p: 47, mp: 63, mf: 79, f: 95, ff: 111, fff: 127 };
function velocityOf(note, drums) {
  const steps = (!drums && note.hopoOrigin ? -1 : 0) + (note.ghost ? -1 : 0) + (note.accent === 'Normal' ? 1 : note.accent === 'Heavy' ? 2 : 0);
  return Math.min(Math.max(VELOCITY[note.beat.dyn] + steps * 16, 1), 127);
}

// ---------------------------------------------------------------- .gp3, .gp4, .gp5 (Gp3To5Importer)
const utf8 = new TextDecoder('utf-8', { ignoreBOM: true }), utf16be = new TextDecoder('utf-16be', { ignoreBOM: true }), utf16le = new TextDecoder('utf-16le', { ignoreBOM: true });
const decode = bytes => (bytes.length > 2 && bytes[0] === 254 && bytes[1] === 255 ? utf16be : bytes.length > 2 && bytes[0] === 255 && bytes[1] === 254 ? utf16le : utf8).decode(bytes);
const OLD_DIRECTIONS = ['TargetCoda', 'TargetDoubleCoda', 'TargetSegno', 'TargetSegnoSegno', 'TargetFine', 'JumpDaCapo', 'JumpDaCapoAlCoda', 'JumpDaCapoAlDoubleCoda', 'JumpDaCapoAlFine', 'JumpDalSegno', 'JumpDalSegnoAlCoda', 'JumpDalSegnoAlDoubleCoda', 'JumpDalSegnoAlFine', 'JumpDalSegnoSegno', 'JumpDalSegnoSegnoAlCoda', 'JumpDalSegnoSegnoAlDoubleCoda', 'JumpDalSegnoSegnoAlFine', 'JumpDaCoda', 'JumpDaDoubleCoda'];
const OLD_DRUMS = { 27: 42, 28: 60, 29: 29, 30: 30, 32: 31 };
const OLD_DYNAMICS = [null, 'ppp', 'pp', 'p', 'mp', 'mf', 'f', 'ff', 'fff'];

function readOld(data) {
  let at = 0;
  const size = data.length;
  const byte = () => (at < size ? data[at++] : -1);
  const skip = count => { at += count; };
  const int32 = () => { const a = byte(), b = byte(), c = byte(), d = byte(); return (d << 24) | (c << 16) | (b << 8) | a; };
  const int16 = () => { const a = byte(), b = byte(); return (((b << 8) | a) << 16) >> 16; };
  const int8 = () => ((byte() & 255) << 24) >> 24;
  const take = count => { const from = Math.min(at, size), part = data.subarray(from, Math.max(from, Math.min(size, at + count))); at += part.length; return part; };
  const string = length => {
    if (length > 128e6) throw new Error('text longer than the limit');
    if (length < 0) throw new Error('text with a negative length');
    const part = take(length);
    return decode(part.length === length ? part : Buffer.concat([part, Buffer.alloc(length - part.length)]));
  };
  const textByteLength = length => { const used = byte(), part = take(length); if (used < 0) throw new Error('text with a negative length'); return decode(part.subarray(0, Math.min(used, length))); };
  const textUnused = () => { skip(4); return string(byte()); };
  const textInt = () => string(int32());
  const textIntByte = () => { const length = int32() - 1; byte(); return string(length); };
  const limit = (value, most, what) => { if (value > most) throw new Error(`${what} ${value} is over alphaTab's limit of ${most}`); return value; };

  const song = newSong();
  const head = textByteLength(30);
  if (!head.startsWith('FICHIER GUITAR PRO ')) throw new Error('not a Guitar Pro file');
  const [major, minor] = head.slice(20).split('.');
  const version = song.version = 100 * parseInt(major, 10) + parseInt(minor, 10);

  const texts = song.texts;
  for (const name of ['title', 'subtitle', 'artist', 'album', 'words']) texts[name] = textUnused();
  texts.music = version >= 500 ? textUnused() : texts.words;
  for (const name of ['copyright', 'tab', 'instructions']) texts[name] = textUnused();
  const noticeLines = limit(int32(), 1000, 'notice line count'), notices = [];
  for (let i = 0; i < noticeLines; i++) notices.push(textUnused());
  texts.notices = notices.join('\r\n');
  const swingAll = version < 500 && byte() !== 0;
  if (version >= 400) {
    song.lyricsTrack = int32() - 1;
    song.lyrics = [];
    for (let i = 0; i < 5; i++) { const bar = int32() - 1; song.lyrics.push({ bar, text: textInt() }); }
  }
  if (version >= 510) skip(19);
  const firstTempo = { type: 'tempo', at: 0, value: 0, linear: false, text: '' };
  if (version >= 500) {
    skip(28);
    int16();
    for (let i = 0; i < 10; i++) textIntByte();
    firstTempo.text = textIntByte();
  }
  firstTempo.value = int32();
  if (version >= 510) byte();
  int32();
  if (version >= 400) byte();
  const sounds = [];
  for (let i = 0; i < 64; i++) {
    sounds.push(Object.assign(newSound(), { channel: 2 * i, channel2: 2 * i + 1, program: int32(), volume: byte(), pan: byte() }));
    skip(6);
  }
  const directionsAt = new Map();
  if (version >= 500) {
    for (const direction of OLD_DIRECTIONS) {
      const bar = int16();
      if (bar !== -1) directionsAt.set(bar - 1, [...directionsAt.get(bar - 1) ?? [], direction]);
    }
    skip(4);
  }
  const barCount = limit(int32(), 1000, 'bar count'), trackCount = limit(int32(), 100, 'track count');

  // master bars
  const keyAt = new Map();
  for (let index = 0; index < barCount; index++) {
    const master = newMaster(), before = song.bars.at(-1), flags = byte();
    if (!before && firstTempo.value > 0) master.tempos.push(firstTempo);
    master.num = flags & 1 ? byte() : before?.num ?? 4;
    master.den = flags & 2 ? byte() : before?.den ?? 4;
    master.repeatStart = (flags & 4) !== 0;
    if (flags & 8) master.repeatCount = byte() + (version >= 500 ? 0 : 1);
    if (flags & 16 && version < 500) {
      let used = 0;
      for (let place = index - 1; place >= 0 && (!(song.bars[place].repeatCount > 0) || place === index - 1) && !song.bars[place].repeatStart; place--) used |= song.bars[place].endings;
      const last = byte();
      for (let i = 0; i < 8; i++) if (last > i && !(used & (1 << i))) master.endings |= 1 << i;
    }
    if (flags & 32) { master.section = { text: textIntByte(), letter: '' }; byte(); byte(); byte(); skip(1); }
    if (flags & 64) keyAt.set(index, [int8(), byte()]);
    if (version >= 500) {
      if (flags & 3) skip(4);
      master.endings = byte();
      const feel = byte();
      master.feel = feel === 1 ? 'Triplet8th' : feel === 2 ? 'Triplet16th' : '';
      byte();
    } else master.feel = swingAll ? 'Triplet8th' : '';
    master.doubleBar = (flags & 128) !== 0;
    master.directions = directionsAt.get(index) ?? [];
    addMaster(song, master);
  }

  // tracks
  for (let index = 0; index < trackCount; index++) {
    const track = newTrack(), flags = byte();
    addStaves(track, 1);
    track.index = index;
    song.tracks.push(track);
    const staff = track.staves[0];
    track.name = textByteLength(40);
    staff.drums = (flags & 1) !== 0;
    if (version >= 500) track.hidden = !(flags & 8);
    const strings = int32();
    for (let i = 0; i < 7; i++) { const pitch = int32(); if (strings > i) staff.tuning.push(pitch); }
    const port = int32(), channel = int32() - 1, channel2 = int32() - 1;
    skip(4);
    if (channel >= 0 && channel < sounds.length) {
      const sound = sounds[channel], ofPort = sounds[(port - 1) * 16 + channel];
      if (port > 1 && ofPort && ofPort.program !== sound.program) song.warnings.push(`track ${index + 1} is on port ${port} with program ${ofPort.program} in the file, alphaTab takes program ${sound.program} of port 1`);
      Object.assign(sound, { port, solo: (flags & 16) !== 0, muted: (flags & 32) !== 0, channel2 });
      if ((sound.program >= 24 && sound.program <= 39) || sound.program === 105 || sound.program === 43) staff.transpose = -12;
      if (song.tracks.some(other => other.sound === sound)) song.warnings.push(`track ${index + 1} shares its channel with an earlier track`);
      track.sound = sound;
    }
    staff.capo = int32();
    skip(4); // colour
    let bass = false;
    if (version >= 500) {
      const kinds = byte();
      staff.tab = (kinds & 1) !== 0;
      staff.notes = (kinds & 2) !== 0;
      byte(); byte();
      track.sound.bank = byte();
      byte();
      const clef = int32();
      if (clef !== 12 && !staff.tuning.length) throw new Error('track without strings');
      bass = clef === 12 || staff.tuning.at(-1) < 35;
      skip(8); skip(10); byte(); byte(); skip(16);
      if (version >= 510) { skip(4); textIntByte(); textIntByte(); }
    } else {
      if (!staff.tuning.length) throw new Error('track without strings');
      bass = staff.tuning.at(-1) < 35;
    }
    track.clef = staff.drums ? 'Neutral' : bass ? 'F4' : 'G2';
  }

  const readPoints = add => {
    byte(); int32();
    const count = limit(int32(), 240, 'bend point count');
    for (let i = 0; i < count; i++) { const offset = int32(), value = Math.trunc(int32() / 25); byte(); add(offset, value); }
  };
  const readChord = (beat, staff) => {
    const chord = { name: '', first: 0, strings: [] }, stringCount = staff.tuning.length;
    const frets = count => { for (let i = 0; i < count; i++) { const fret = int32(); if (i < stringCount) chord.strings.push(fret); } };
    const newForm = before => {
      skip(before); chord.name = textByteLength(21); skip(4); chord.first = int32(); frets(7);
      if (byte() > 5) throw new Error('chord with more than 5 barres');
      take(5); skip(26);
    };
    if (version >= 500) newForm(17);
    else if (byte() !== 0) {
      if (version >= 400) newForm(16);
      else { skip(25); chord.name = textByteLength(34); chord.first = int32(); frets(6); skip(36); }
    } else {
      chord.name = textIntByte();
      chord.first = int32();
      if (chord.first > 0) frets(version >= 406 ? 7 : 6);
    }
    if (chord.name) { beat.chordId = `${staff.chords.size}`; staff.chords.set(beat.chordId, chord); }
  };
  const strokeTicks = value => ({ 1: 30, 2: 30, 3: 60, 4: 120, 5: 240, 6: 480 })[value] ?? 0;
  const readBeatEffects = beat => {
    const first = byte(), second = version >= 400 ? byte() : 0;
    if (first & 16) beat.fade = 'FadeIn';
    if ((version < 400 && first & 1) || first & 2) beat.vibrato = 'Slight';
    if (second & 1) beat.rasgueado = 'Ii';
    if (first & 32) {
      const kind = int8();
      if (kind === 1) beat.tap = true; else if (kind === 2) beat.slap = true; else if (kind === 3) beat.pop = true;
      if (version < 400) skip(4);
    }
    if (second & 4) readPoints((offset, value) => addWhammy(beat, offset, value));
    if (first & 64) {
      const one = byte(), two = byte(), [up, down] = version < 500 ? [two, one] : [one, two];
      if (up > 0) { beat.brush = 'BrushUp'; beat.brushLen = strokeTicks(up); } else if (down > 0) { beat.brush = 'BrushDown'; beat.brushLen = strokeTicks(down); }
    }
    if (second & 2) { const stroke = int8(); beat.pick = stroke === 1 ? 'Up' : stroke === 2 ? 'Down' : ''; }
    return version < 400 && first & 4 ? 'Natural' : version < 400 && first & 8 ? 'Artificial' : '';
  };
  const readMix = beat => {
    const program = int8();
    if (version >= 500) skip(16);
    const volume = int8(), pan = int8(), others = [int8(), int8(), int8(), int8()];
    if (version >= 500) textIntByte();
    const tempo = int32();
    for (const value of [volume, pan, ...others]) if (value >= 0) byte();
    if (tempo >= 0) { int8(); if (version >= 510) byte(); }
    if (version >= 400) byte();
    if (version >= 500) { const wah = int8(); if (wah >= 100) beat.wah = 'Closed'; else if (wah >= 0) beat.wah = 'Open'; }
    if (version >= 510) { textIntByte(); textIntByte(); }
    const auto = (type, value) => ({ type, value, at: 0, linear: true, text: '' });
    if (volume >= 0) beat.autos.push(auto('volume', volume));
    if (pan >= 0) beat.autos.push(auto('pan', pan));
    if (program >= 0) beat.autos.push(auto('program', program));
    if (tempo >= 0) {
      const mark = auto('tempo', tempo), marks = song.bars[beat.voice.bar.index].tempos;
      beat.autos.push(mark);
      if (!marks.some(other => other.at === 0 && other.value === tempo)) marks.push(mark);
      else if (beat.index > 0) song.warnings.push(`bar ${beat.voice.bar.index + 1}: tempo ${tempo} is written again in the bar, alphaTab keeps the first mark only`);
    }
  };
  const readGrace = (voice, note) => {
    const beat = newBeat(), grace = newNote();
    grace.str = note.str;
    grace.fret = int8();
    beat.dur = 32;
    beat.dyn = OLD_DYNAMICS[int8()] ?? 'f';
    const way = int8();
    if (way === 1) { grace.slide = 'Legato'; grace.slideTarget = note; } else if (way === 3) grace.hopo = true;
    skip(1);
    beat.grace = 'before';
    if (version >= 500) { const flags = byte(); grace.dead = (flags & 1) !== 0; if (flags & 2) beat.grace = 'on'; }
    const main = voice.beats.pop();
    addBeat(voice, beat);
    addBeat(voice, main);
    addNote(beat, grace);
  };
  const readHarmonic = note => {
    const kind = byte(), set = (type, fret) => { note.harm = type; note.harmAt = harmonicValue(fret); };
    if (version >= 500) {
      if (kind === 1) set('Natural', note.fret);
      else if (kind === 2) {
        const tone = byte();
        let accidental = byte();
        const octave = byte();
        if (accidental === 255) accidental = -1;
        const played = (note.fret + openPitch(note)) % 12;
        let wanted = tone + accidental + octave * 12;
        if (wanted < played) wanted += 12;
        set('Artificial', wanted - played);
      } else if (kind === 3) set('Tap', byte());
      else if (kind === 4) set('Pinch', 12);
      else if (kind === 5) set('Semi', 12);
    } else if (version >= 400) {
      const known = { 1: ['Natural', note.fret], 3: ['Tap', 12], 4: ['Pinch', 12], 5: ['Semi', 12], 15: ['Artificial', 5], 17: ['Artificial', 7], 22: ['Artificial', 12] }[kind];
      if (known) set(...known);
    }
  };
  const readSlide = note => {
    const kind = int8();
    if (version >= 500) {
      note.slide = kind & 1 ? 'Shift' : kind & 2 ? 'Legato' : kind & 4 ? 'OutDown' : kind & 8 ? 'OutUp' : '';
      note.slideIn = kind & 16 ? 'IntoFromBelow' : kind & 32 ? 'IntoFromAbove' : '';
    } else {
      note.slide = { 1: 'Shift', 2: 'Legato', 3: 'OutDown', 4: 'OutUp' }[kind] ?? '';
      note.slideIn = { [-1]: 'IntoFromBelow', [-2]: 'IntoFromAbove' }[kind] ?? '';
    }
  };
  const readNoteEffects = (voice, beat, note) => {
    const first = byte(), second = version >= 400 ? byte() : 0;
    if (first & 1) readPoints((offset, value) => addBend(note, offset, value));
    if (first & 16) readGrace(voice, note);
    if (second & 4) beat.tremolo = byte();
    if (second & 8) readSlide(note); else if (version < 400 && first & 4) note.slide = 'Shift';
    if (second & 16) readHarmonic(note);
    if (second & 32) { note.trill = byte() + openPitch(note); note.trillSpeed = { 1: 16, 2: 32, 3: 64 }[byte()] ?? 32; }
    note.letRing = (first & 8) !== 0;
    note.hopo = (first & 2) !== 0;
    if (second & 64) note.vibrato = 'Slight';
    note.palmMute = (second & 2) !== 0;
    note.staccato = (second & 1) !== 0;
  };
  const readNote = (staff, bar, voice, beat, stringIndex) => {
    const note = newNote(), flags = byte();
    note.str = staff.tuning.length - stringIndex;
    note.accent = flags & 2 ? 'Heavy' : flags & 64 ? 'Normal' : '';
    note.ghost = (flags & 4) !== 0;
    if (flags & 32) { const kind = byte(); if (kind === 3) note.dead = true; else if (kind === 2) note.tie = true; }
    if (flags & 1 && version < 500) { byte(); byte(); }
    if (flags & 16) beat.dyn = OLD_DYNAMICS[int8()] ?? 'f';
    if (flags & 32) note.fret = int8();
    if (flags & 128) { note.leftFinger = int8(); note.rightFinger = int8(); }
    let otherSpelling = false;
    if (version >= 500) {
      if (flags & 1) { const part = take(8); note.percent = part.length === 8 ? part.readDoubleBE(0) : 0; }
      otherSpelling = (byte() & 2) !== 0;
    }
    addNote(beat, note);
    if (flags & 8) readNoteEffects(voice, beat, note);
    if (staff.drums) { note.drum = OLD_DRUMS[note.fret] ?? note.fret; note.str = -1; note.fret = -1; }
    if (otherSpelling) { const sign = shownAccidental(bar.key, pitchOf(note, false)); if (sign === 1) note.accidental = 'ForceFlat'; else if (sign === -1) note.accidental = 'ForceSharp'; }
    return note;
  };
  const readBeat = (staff, bar, voice) => {
    const beat = newBeat(), flags = byte();
    if (flags & 1) beat.dots = 1;
    if (flags & 64) beat.empty = (byte() & 2) === 0;
    addBeat(voice, beat);
    beat.dur = { [-2]: 1, [-1]: 2, 0: 4, 1: 8, 2: 16, 3: 32, 4: 64 }[int8()] ?? 4;
    if (flags & 32) {
      const count = beat.tupletNum = int32();
      if (count === 1) beat.tupletDen = 1;
      else if (count === 3) beat.tupletDen = 2;
      else if (count >= 5 && count <= 7) beat.tupletDen = 4;
      else if (count >= 9 && count <= 13) beat.tupletDen = 8;
      else if (count !== 2 && count !== 4 && count !== 8) beat.tupletNum = beat.tupletDen = 1;
    }
    if (flags & 2) readChord(beat, staff);
    if (flags & 4) beat.text = textUnused();
    const harmonicOfBeat = flags & 8 ? readBeatEffects(beat) : '';
    if (flags & 16) readMix(beat);
    const strings = byte();
    for (let bit = 6; bit >= 0; bit--) {
      if (!(strings & (1 << bit)) || 6 - bit >= staff.tuning.length) continue;
      const note = readNote(staff, bar, voice, beat, 6 - bit);
      if (harmonicOfBeat) { note.harm = harmonicOfBeat; note.harmAt = harmonicValue(note.fret); }
    }
    if (version >= 500) {
      const more = int16();
      beat.ottava = more & 256 ? '15mb' : more & 64 ? '15ma' : more & 32 ? '8vb' : more & 16 ? '8va' : '';
      if (more & 2048) byte();
    }
  };
  for (let index = 0; index < barCount; index++) {
    for (const track of song.tracks) {
      const bar = newBar(), staff = track.staves[0];
      bar.clef = track.clef;
      addBar(staff, bar);
      [bar.key, bar.minor] = keyAt.get(index) ?? (bar.prev ? [bar.prev.key, bar.prev.minor] : [0, 0]);
      if (version >= 500) byte();
      for (let i = 0; i < (version >= 500 ? 2 : 1); i++) {
        const count = int32();
        if (count === 0) continue;
        const voice = newVoice();
        addVoice(bar, voice);
        limit(count, 100, 'beat count');
        for (let j = 0; j < count; j++) readBeat(staff, bar, voice);
      }
    }
  }
  song.bytesLeft = size - at;
  if (song.bytesLeft < 0) song.warnings.push('the file ends too early');
  if (song.bars.length) song.bars[0].tempos.push({ type: 'tempo', at: 0, value: tempoOf(song), linear: false, text: song.bars[0].tempos[0]?.text ?? '' });
  return song;
}
const tempoOf = song => song.bars[0]?.tempos[0]?.value ?? 120;

// ---------------------------------------------------------------- .gp (zip) and .gpx (BCFZ) containers: the parts by name
function unzip(bytes) {
  let end = bytes.length - 22;
  while (end >= 0 && bytes.readUInt32LE(end) !== 0x06054b50) end--;
  if (end < 0) throw new Error('no zip archive');
  const parts = {};
  let at = bytes.readUInt32LE(end + 16);
  for (let left = bytes.readUInt16LE(end + 10); left > 0; left--) {
    const method = bytes.readUInt16LE(at + 10), size = bytes.readUInt32LE(at + 20), nameLength = bytes.readUInt16LE(at + 28), local = bytes.readUInt32LE(at + 42);
    const name = bytes.toString('utf8', at + 46, at + 46 + nameLength).split('/').at(-1);
    const from = local + 30 + bytes.readUInt16LE(local + 26) + bytes.readUInt16LE(local + 28);
    if (['score.gpif', 'PartConfiguration', 'LayoutConfiguration'].includes(name)) parts[name] = method ? zlib.inflateRawSync(bytes.subarray(from, from + size)) : bytes.subarray(from, from + size);
    at += 46 + nameLength + bytes.readUInt16LE(at + 30) + bytes.readUInt16LE(at + 32);
  }
  return parts;
}
function decompressGpx(bytes) {
  const wanted = bytes.readInt32LE(4), out = Buffer.alloc(wanted + 65536), bitsInFile = bytes.length * 8;
  let bit = 64, size = 0;
  const one = () => { const value = (bytes[bit >> 3] >> (7 - (bit & 7))) & 1; bit++; return value; };
  const high = count => { let value = 0; while (count--) value = (value << 1) | one(); return value; };
  const low = count => { let value = 0; for (let i = 0; i < count; i++) value |= one() << i; return value; };
  while (size < wanted && bit < bitsInFile) {
    if (one()) {
      const width = high(4), back = low(width), length = Math.min(back, low(width)), from = size - back;
      for (let i = 0; i < length; i++) out[size++] = out[from + i];
    } else for (let count = low(2); count > 0 && bit + 8 <= bitsInFile; count--) out[size++] = high(8);
  }
  return out.subarray(4, size); // without the inner BCFS mark
}
function openGpx(bytes) {
  const data = bytes.toString('latin1', 0, 4) === 'BCFZ' ? decompressGpx(bytes) : bytes.subarray(4), SECTOR = 4096, parts = {};
  for (let at = SECTOR; at + 3 < data.length; at += SECTOR) {
    if (data.readInt32LE(at) !== 2) continue;
    const name = data.toString('latin1', at + 4, at + 131).replace(/\0[\s\S]*$/, ''), size = data.readInt32LE(at + 140), blocks = [];
    let list = at + 148, block;
    while ((block = data.readInt32LE(list)) !== 0) { at = block * SECTOR; blocks.push(data.subarray(at, at + SECTOR)); list += 4; }
    parts[name] = Buffer.concat(blocks).subarray(0, size);
  }
  return parts;
}

// ---------------------------------------------------------------- small XML reader with the text rules of alphaTab's XmlNode
const ENTITIES = { lt: '<', gt: '>', amp: '&', quot: '"', apos: "'" };
const unescape = text => (text.includes('&') ? text.replace(/&(#x[\da-f]+|#\d+|\w+);/gi, (whole, name) => (name[0] !== '#' ? ENTITIES[name] ?? whole : String.fromCodePoint(name[1] === 'x' ? parseInt(name.slice(2), 16) : parseInt(name.slice(1), 10)))) : text);
function parseXml(source) {
  const root = { n: '', a: '', c: [], t: '', cdata: null }, open = [root];
  let node = root, at = 0;
  for (;;) {
    const tag = source.indexOf('<', at);
    if (tag < 0) break;
    if (tag > at && !node.c.length) node.t += source.slice(at, tag);
    const mark = source.charCodeAt(tag + 1);
    if (mark === 47) { // </
      at = source.indexOf('>', tag) + 1;
      open.pop();
      node = open.at(-1);
      if (!node) throw new Error('XML: closing tag without a start');
    } else if (mark === 33 && source.startsWith('<![CDATA[', tag)) {
      const end = source.indexOf(']]>', tag);
      node.cdata = source.slice(tag + 9, end);
      at = end + 3;
    } else if (mark === 33 && source.startsWith('<!--', tag)) at = source.indexOf('-->', tag) + 3;
    else if (mark === 63 || mark === 33) at = source.indexOf('>', tag) + 1;
    else {
      let end = source.indexOf('>', tag);
      if (end < 0) throw new Error('XML: unexpected end');
      const closed = source.charCodeAt(end - 1) === 47, inner = source.slice(tag + 1, closed ? end - 1 : end), space = inner.search(/\s/);
      const child = { n: space < 0 ? inner : inner.slice(0, space), a: space < 0 ? '' : inner.slice(space), c: [], t: '', cdata: null };
      node.c.push(child);
      if (!closed) { open.push(child); node = child; }
      at = end + 1;
    }
  }
  if (open.length !== 1) throw new Error('XML: unexpected end');
  return root;
}
const textOf = node => (node.cdata !== null ? node.cdata : node.c.length ? node.c.map(textOf).join('').trim() : unescape(node.t).trim());
const attribute = (node, name) => { const found = new RegExp(`\\s${name}\\s*=\\s*(?:"([^"]*)"|'([^']*)')`).exec(node.a); return found ? unescape(found[1] ?? found[2]) : ''; };
const childOf = (node, name) => { for (const child of node.c) if (child.n === name) return child; return null; };
const childText = (node, name) => { const child = childOf(node, name); return child ? textOf(child) : undefined; };
const toInt = (text, fallback) => (text && /^\s*[+-]?\d+\s*$/.test(text) ? parseInt(text, 10) : fallback);
const toFloat = (text, fallback) => (text && /^\s*[+-]?(\d[\d,]*\.?\d*|\.\d+)\s*$/.test(text) ? parseFloat(text.replaceAll(',', '')) : fallback); // as in C#: no exponents
const words = text => (text ? text.split(' ').map(word => word.trim()).filter(Boolean) : []);

// ---------------------------------------------------------------- score.gpif (GpifParser)
const NOTE_VALUES = { Long: -4, DoubleWhole: -2, Whole: 1, Half: 2, Quarter: 4, Eighth: 8, '16th': 16, '32nd': 32, '64th': 64, '128th': 128, '256th': 256 };
const NOTE_NAMES = ['C', 'Db', 'D', 'Eb', 'E', 'F', 'Gb', 'G', 'Ab', 'A', 'Bb', 'B'];
const FINGERS = { P: 0, I: 1, M: 2, A: 3, C: 4 };
const FEELS = ['Triplet8th', 'Triplet16th', 'Dotted8th', 'Dotted16th', 'Scottish8th', 'Scottish16th'];
const JUMPS = { DaCapo: 'JumpDaCapo', DaCapoAlCoda: 'JumpDaCapoAlCoda', DaCapoAlDoubleCoda: 'JumpDaCapoAlDoubleCoda', DaCapoAlFine: 'JumpDaCapoAlFine', DaSegno: 'JumpDalSegno', DaSegnoAlCoda: 'JumpDalSegnoAlCoda', DaSegnoAlDoubleCoda: 'JumpDalSegnoAlDoubleCoda', DaSegnoAlFine: 'JumpDalSegnoAlFine', DaSegnoSegno: 'JumpDalSegnoSegno', DaSegnoSegnoAlCoda: 'JumpDalSegnoSegnoAlCoda', DaSegnoSegnoAlDoubleCoda: 'JumpDalSegnoSegnoAlDoubleCoda', DaSegnoSegnoAlFine: 'JumpDalSegnoSegnoAlFine', DaCoda: 'JumpDaCoda', DaDoubleCoda: 'JumpDaDoubleCoda' };
const HARMONICS = { natural: 'Natural', artificial: 'Artificial', pinch: 'Pinch', tap: 'Tap', semi: 'Semi', feedback: 'Feedback' };
const RASGUEADOS = { ii_1: 'Ii', mi_1: 'Mi', mii_1: 'MiiTriplet', mii_2: 'MiiAnapaest', pmp_1: 'PmpTriplet', pmp_2: 'PmpAnapaest', pei_1: 'PeiTriplet', pei_2: 'PeiAnapaest', pai_1: 'PaiTriplet', pai_2: 'PaiAnapaest', ami_1: 'AmiTriplet', ami_2: 'AmiAnapaest', ppp_1: 'Ppp', amii_1: 'Amii', amip_1: 'Amip', eami_1: 'Eami', eamii_1: 'Eamii', peami_1: 'Peami' };
/** Guitar Pro 6 drums: [element][variation] = sound id. */
const GPX_DRUMS = [[35, 35, 35], [38, 91, 37], [99, 100, 99], [56, 100, 56], [102, 103, 102], [43, 43, 43], [45, 45, 45], [47, 47, 47], [48, 48, 48], [50, 50, 50], [42, 92, 46], [44, 44, 44], [57, 98, 57], [49, 97, 49], [55, 95, 55], [51, 93, 127], [52, 96, 52]];
const KEY_TABLE = ['7b 6b 5b 4b 3b 2b 1b 0# 1# 2# 3# 4# 5# 6# 7#', '2b 1b 0# 1# 2# 3# 4# 5# 6# 7# 4b 3b 2b 1b 0#', '3# 4# 7b 6b 5b 4b 3b 2b 1b 0# 1# 2# 3# 4# 5#', '4b 3b 2b 1b 0# 1# 2# 3# 4# 5# 6# 7# 4b 3b 2b', '1# 2# 3# 4# 7b 6b 5b 4b 3b 2b 1b 0# 1# 2# 3#', '6b 5b 4b 3b 2b 1b 0# 1# 2# 3# 4# 5# 6# 7# 4b', '1b 0# 1# 2# 3# 4# 7b 6# 7# 4b 3b 2b 1b 0# 1#', '4# 7b 6b 5b 4b 3b 2b 1b 0# 1# 2# 3# 4# 5# 6#', '3b 2b 1b 0# 1# 2# 3# 4# 5# 6# 7# 4b 3b 2b 1b', '2# 3# 4# 7b 6b 5b 4b 3b 2b 1b 0# 1# 2# 3# 4#', '5b 4b 3b 2b 1b 0# 1# 2# 3# 4# 5# 6# 7# 4b 3b', '0# 1# 2# 3# 4# 7b 6b 6# 4b 3b 2b 1b 0# 1# 2#']
  .map(row => row.split(' ').map(key => (key[1] === 'b' ? -key[0] : +key[0]) || 0));
const moveKey = (key, up) => (up ? KEY_TABLE[up][key + 7] : key);
const bendValue = text => Math.trunc(toFloat(text, 0) * 0.04);
const bendOffset = text => toFloat(text, 0) * 0.6;

/** The up to four points of a bend or whammy curve, from the properties of the file (both use the same scheme). */
function curvePoints(values) {
  const from = [values.OriginOffset ?? 0, values.OriginValue ?? 0];
  const hasEnd = values.DestinationValue !== undefined || values.DestinationOffset !== undefined;
  // alphaTab starts an end point at 60 only when its value comes first in the file
  const to = [values.DestinationOffset ?? (hasEnd && values.endByOffset ? 0 : 60), values.DestinationValue ?? 0];
  const { MiddleValue: middle, MiddleOffset1: first, MiddleOffset2: second } = values, points = [from];
  if (first !== undefined && middle !== undefined) points.push([first, middle]);
  if (second !== undefined && middle !== undefined) points.push([second, middle]);
  if (first === undefined && second === undefined && middle !== undefined) points.push([30, middle]);
  return [...points, to];
}

function readGpif(parts, format) {
  const source = parts['score.gpif'];
  if (!source?.length) throw new Error('no score.gpif in the file');
  const gpif = parseXml(decode(source)).c.at(-1);
  if (gpif?.n !== 'GPIF') throw new Error('the XML is no GPIF');
  const song = Object.assign(newSong(), { format });
  song.version = childText(gpif, 'GPVersion');
  const texts = song.texts;
  const masterAutos = new Map(), tracksById = new Map(), keyAt = new Map(), barsOfMaster = [], barById = new Map(), voicesOfBar = new Map(), voiceById = new Map(), beatsOfVoice = new Map(), beatById = new Map(), noteById = new Map(), rhythmById = new Map();
  let trackOrder = [], pickup = false, lyricsOnBeats = false;

  // ---- automations
  const readAutomations = (node, target, sounds) => {
    for (const auto of node.c) {
      if (auto.n !== 'Automation') continue;
      let type, linear = false, bar = -1, at = 0, value = 0, unit = 0, name = null, text = '', hidden = false;
      for (const item of auto.c) {
        if (item.n === 'Type') type = textOf(item);
        else if (item.n === 'Linear') linear = textOf(item).toLowerCase() === 'true';
        else if (item.n === 'Bar') bar = toInt(textOf(item), 0);
        else if (item.n === 'Position') at = toFloat(textOf(item), 0);
        else if (item.n === 'Text') text = textOf(item);
        else if (item.n === 'Visible') hidden = textOf(item).toLowerCase() !== 'true';
        else if (item.n === 'Value') {
          if (item.cdata !== null) name = item.cdata;
          else if (!item.c.length) { const list = words(textOf(item)); value = toFloat(list[0], 0); unit = list.length === 1 ? 1 : toInt(list[1], 0); }
        }
      }
      const made = [], make = (kind, number) => made.push({ type: kind, value: number, at, linear, text, hidden });
      if (type === 'Tempo') make('tempo', value * [1, 0.5, 1, 1.5, 2, 3][unit < 1 || unit > 5 ? 2 : unit]);
      else if (type === 'Sound' && name && sounds?.has(name)) { make('bank', sounds.get(name).bank); make('program', sounds.get(name).program); }
      if (made.length && bar >= 0) target.set(bar, [...target.get(bar) ?? [], ...made]);
    }
  };

  // ---- tracks
  const readTuning = node => words(childText(node, 'Pitches')).map(word => toInt(word, 0)).reverse();
  const readChordItem = (staves, item) => {
    const chord = { name: attribute(item, 'name'), first: 0, strings: [] }, diagram = childOf(item, 'Diagram');
    for (const staff of staves) staff.chords.set(attribute(item, 'id'), chord);
    if (!diagram) return;
    const count = toInt(attribute(diagram, 'stringCount'), 6), base = toInt(attribute(diagram, 'baseFret'), 0);
    chord.first = base + 1;
    chord.strings = Array(count).fill(-1);
    for (const fret of diagram.c) if (fret.n === 'Fret') chord.strings[count - toInt(attribute(fret, 'string'), 0) - 1] = base + toInt(attribute(fret, 'fret'), 0);
  };
  const readStaffProperty = (staves, property, ofTrack) => {
    const name = attribute(property, 'name');
    if (name === 'Tuning') {
      if (ofTrack || childOf(property, 'Pitches')) { const tuning = readTuning(property); for (const staff of staves) staff.tuning = tuning; }
      const label = childText(property, 'Label');
      if (!ofTrack && label !== undefined) staves[0].tuningName = label;
      for (const staff of staves) if (ofTrack || !staff.drums) staff.tab = true;
    } else if (name === 'DiagramCollection' || name === 'ChordCollection') {
      for (const item of childOf(property, 'Items')?.c ?? []) if (item.n === 'Item') readChordItem(staves, item);
    } else if (name === 'CapoFret') for (const staff of staves) staff.capo = toInt(childText(property, 'Fret'), 0);
  };
  const readTrack = node => {
    const track = newTrack(), id = attribute(node, 'id');
    addStaves(track, 1);
    track.autosAt = new Map();
    let sounds = null;
    for (const item of node.c) {
      switch (item.n) {
        case 'Name': track.name = textOf(item); break;
        case 'ShortName': track.short = textOf(item); break;
        case 'Instrument': if (/(-gs|GrandStaff)$/.test(attribute(item, 'ref'))) addStaves(track, 2); break;
        case 'InstrumentSet':
          for (const part of item.c) {
            if (part.n === 'Type' && textOf(part) === 'drumKit') for (const staff of track.staves) staff.drums = true;
            if (part.n !== 'Elements') continue;
            for (const element of part.c) {
              if (element.n !== 'Element') continue;
              const name = childText(element, 'Name') ?? '';
              for (const list of element.c) if (list.n === 'Articulations') for (const piece of list.c) if (piece.n === 'Articulation')
                track.kit.push([toInt((childText(piece, 'InputMidiNumbers') ?? '').split(' ')[0], 0), childOf(piece, 'OutputMidiNumber') ? toInt(childText(piece, 'OutputMidiNumber'), 0) : -1, name]);
            }
          }
          break;
        case 'Lyrics':
          track.lyrics = item.c.filter(line => line.n === 'Line').map(line => ({ bar: toInt(childText(line, 'Offset'), 0), text: childText(line, 'Text') ?? '' }));
          break;
        case 'Properties': for (const property of item.c) if (property.n === 'Property') readStaffProperty(track.staves, property, true); break;
        case 'GeneralMidi': case 'MIDISettings': case 'MidiConnection': {
          const names = { Program: 'program', Port: 'port', PrimaryChannel: 'channel', SecondaryChannel: 'channel2' };
          for (const value of item.c) if (names[value.n]) track.sound[names[value.n]] = toInt(textOf(value), 0);
          if (attribute(item, 'table') === 'Percussion') for (const staff of track.staves) staff.drums = true;
          break;
        }
        case 'Sounds':
          for (const sound of item.c) {
            if (sound.n !== 'Sound') continue;
            const midi = childOf(sound, 'MIDI'), number = name => toInt(midi && childText(midi, name), 0);
            const made = { program: number('Program'), bank: ((number('MSB') & 127) << 7) | number('LSB') };
            if (!sounds) { sounds = new Map(); Object.assign(track.sound, made); }
            sounds.set(['Path', 'Name', 'Role'].map(name => childText(sound, name) ?? '').join(';'), made);
          }
          break;
        case 'PlaybackState': track.sound.solo = textOf(item) === 'Solo'; track.sound.muted = textOf(item) === 'Mute'; break;
        case 'PartSounding':
          for (const part of item.c) {
            if (part.n === 'TranspositionPitch') for (const staff of track.staves) staff.transpose = toInt(textOf(part), 0);
            else if (part.n === 'NominalKey') track.keyUp = Math.max(0, NOTE_NAMES.indexOf(textOf(part)));
          }
          break;
        case 'Transpose': {
          const up = toInt(childText(item, 'Octave'), 0) * 12 + toInt(childText(item, 'Chromatic'), 0);
          for (const staff of track.staves) staff.transpose = up;
          track.keyUp = ((up % 12) + 12) % 12;
          break;
        }
        case 'Staves': {
          let count = 0;
          for (const staffNode of item.c) {
            if (staffNode.n !== 'Staff') continue;
            addStaves(track, ++count);
            for (const list of staffNode.c) if (list.n === 'Properties') for (const property of list.c) if (property.n === 'Property') readStaffProperty([track.staves[count - 1]], property, false);
          }
          break;
        }
        case 'RSE':
          for (const strip of item.c) if (strip.n === 'ChannelStrip') for (const list of strip.c) {
            if (list.n !== 'Parameters') continue;
            const values = words(list.cdata ?? list.t);
            if (values.length < 12) continue;
            if (values.length === 12) throw new Error('channel strip with 12 values');
            track.sound.pan = Math.floor(toFloat(values[11], 0.5) * 16);
            track.sound.volume = Math.floor(toFloat(values[12], 0.9) * 16);
          }
          break;
        case 'Automations': readAutomations(item, track.autosAt, sounds); break;
      }
    }
    tracksById.set(id, track);
  };

  // ---- master bars
  const readMaster = node => {
    const master = newMaster();
    master.pickup = pickup && song.bars.length === 0;
    for (const item of node.c) {
      switch (item.n) {
        case 'Time': { const [num, den] = textOf(item).split('/'); master.num = toInt(num, 4); master.den = toInt(den, 4); break; }
        case 'FreeTime': master.freeTime = true; break;
        case 'DoubleBar': master.doubleBar = true; break;
        case 'Section': master.section = { letter: childText(item, 'Letter') ?? '', text: childText(item, 'Text') ?? '' }; break;
        case 'Repeat':
          if (attribute(item, 'start').toLowerCase() === 'true') master.repeatStart = true;
          if (attribute(item, 'end').toLowerCase() === 'true' && attribute(item, 'count')) master.repeatCount = toInt(attribute(item, 'count'), 1);
          break;
        case 'AlternateEndings': for (const number of words(textOf(item))) master.endings |= 1 << (toInt(number, 0) - 1); break;
        case 'Bars': barsOfMaster.push(words(textOf(item))); break;
        case 'TripletFeel': { const feel = textOf(item); master.feel = FEELS.includes(feel) ? feel : ''; break; }
        case 'Key': keyAt.set(song.bars.length, [toInt(childText(item, 'AccidentalCount'), 0), (childText(item, 'Mode') ?? '').toLowerCase() === 'minor' ? 1 : 0]); break;
        case 'Fermatas':
          for (const mark of item.c) {
            if (mark.n !== 'Fermata') continue;
            const [above, below] = (childText(mark, 'Offset') ?? '').split('/');
            const tick = below === undefined ? 0 : Math.trunc((toInt(above, 4) / toInt(below, 4)) * 960), type = childText(mark, 'Type');
            master.fermatas = [...master.fermatas.filter(other => other[0] !== tick), [tick, ['Short', 'Medium', 'Long'].includes(type) ? type : 'Medium', toFloat(childText(mark, 'Length'), 0)]];
          }
          break;
        case 'Directions':
          for (const mark of item.c) {
            const name = textOf(mark), known = mark.n === 'Target' ? (['Coda', 'DoubleCoda', 'Segno', 'SegnoSegno', 'Fine'].includes(name) ? `Target${name}` : null) : mark.n === 'Jump' ? JUMPS[name] : null;
            if (known && !master.directions.includes(known)) master.directions.push(known);
          }
          break;
      }
    }
    addMaster(song, master);
  };

  // ---- beats: every beat of the file is a list of changes, so each use can be made anew
  const readCurve = (properties, prefix) => {
    const values = {};
    let used = false;
    for (const property of properties) {
      const name = attribute(property, 'name');
      if (!name.startsWith(prefix)) continue;
      const part = name.slice(prefix.length);
      if (part === '' || (prefix === 'Bend' && part === 'ed')) { used = true; continue; }
      if (part === 'DestinationOffset' && values.DestinationValue === undefined) values.endByOffset = true;
      values[part] = part.includes('Offset') ? bendOffset(childText(property, 'Float')) : bendValue(childText(property, 'Float'));
    }
    return used ? curvePoints(values) : null;
  };
  const readBeat = node => {
    const set = {}, made = { set, notes: [], rhythm: null };
    for (const item of node.c) {
      switch (item.n) {
        case 'Notes': made.notes = words(textOf(item)).filter(id => id !== '-1'); break;
        case 'Rhythm': made.rhythm = attribute(item, 'ref'); break;
        case 'Fadding': { const fade = textOf(item); if (['FadeIn', 'FadeOut', 'VolumeSwell'].includes(fade)) set.fade = fade; break; }
        case 'Tremolo': set.tremolo = { '1/2': 1, '1/4': 2, '1/8': 3 }[textOf(item)] ?? 0; break;
        case 'Chord': set.chordId = textOf(item); break;
        case 'Hairpin': { const cresc = textOf(item); if (cresc === 'Crescendo' || cresc === 'Decrescendo') set.cresc = cresc; break; }
        case 'Arpeggio': set.brush = textOf(item) === 'Up' ? 'ArpeggioUp' : 'ArpeggioDown'; break;
        case 'FreeText': set.text = textOf(item); break;
        case 'Dynamic': { const dyn = textOf(item).toLowerCase(); if (dyn in VELOCITY) set.dyn = dyn; break; }
        case 'GraceNotes': { const grace = textOf(item); if (grace === 'OnBeat') set.grace = 'on'; else if (grace === 'BeforeBeat') set.grace = 'before'; break; }
        case 'Legato': if (attribute(item, 'origin') === 'true') set.legato = true; break;
        case 'Whammy': {
          const value = name => bendValue(attribute(item, name)), offset = name => bendOffset(attribute(item, name));
          (made.whammy ??= []).push([offset('originOffset'), value('originValue')], [offset('middleOffset1'), value('middleValue')], [offset('middleOffset2'), value('middleValue')], [offset('destinationOffset'), value('destinationValue')]);
          break;
        }
        case 'Ottavia': { const ottava = textOf(item); if (['8va', '8vb', '15ma', '15mb'].includes(ottava)) set.ottava = ottava; break; }
        case 'Lyrics': set.lyrics = item.c.filter(line => line.n === 'Line').map(textOf); lyricsOnBeats = true; break;
        case 'Slashed': set.slashed = true; break;
        case 'DeadSlapped': set.deadSlap = true; break;
        case 'Golpe': { const golpe = textOf(item); if (golpe === 'Finger' || golpe === 'Thumb') set.golpe = golpe; break; }
        case 'Wah': { const wah = textOf(item); if (wah === 'Open' || wah === 'Closed') set.wah = wah; break; }
        case 'Timer': set.timer = Math.max(-1, toInt(textOf(item), -1)); break;
        case 'XProperties': for (const property of item.c) if (property.n === 'XProperty' && attribute(property, 'id') === '687935489') set.brushLen = toInt(childText(property, 'Int'), 0); break;
        case 'Properties': {
          for (const property of item.c) {
            if (property.n !== 'Property') continue;
            switch (attribute(property, 'name')) {
              case 'Brush': set.brush = childText(property, 'Direction') === 'Up' ? 'BrushUp' : 'BrushDown'; break;
              case 'PickStroke': set.pick = childText(property, 'Direction') === 'Up' ? 'Up' : 'Down'; break;
              case 'Slapped': if (childOf(property, 'Enable')) set.slap = true; break;
              case 'Popped': if (childOf(property, 'Enable')) set.pop = true; break;
              case 'VibratoWTremBar': { const strength = childText(property, 'Strength'); if (strength === 'Wide' || strength === 'Slight') set.vibrato = strength; break; }
              case 'BarreFret': set.barreFret = toInt(childText(property, 'Fret'), 0); break;
              case 'BarreString': set.barreShape = { 0: 'Full', 1: 'Half' }[childText(property, 'String')] ?? ''; break;
              case 'Rasgueado': set.rasgueado = RASGUEADOS[childText(property, 'Rasgueado')] ?? ''; break;
            }
          }
          const curve = readCurve(item.c, 'WhammyBar');
          if (curve) made.whammy = [...made.whammy ?? [], ...curve];
          break;
        }
      }
    }
    beatById.set(attribute(node, 'id'), made);
  };

  // ---- notes
  const readNote = node => {
    const set = {}, made = { set, bend: null, tapped: false };
    for (const item of node.c) {
      switch (item.n) {
        case 'AntiAccent': if (textOf(item).toLowerCase() === 'normal') set.ghost = true; break;
        case 'LetRing': set.letRing = true; break;
        case 'Trill': set.trill = toInt(textOf(item), -1); set.trillSpeed = 16; break;
        case 'Accent': {
          const bits = toInt(textOf(item), 0);
          if (bits & 1) set.staccato = true;
          if (bits & 4) set.accent = 'Heavy';
          if (bits & 8) set.accent = 'Normal';
          if (bits & 16) set.accent = 'Tenuto';
          break;
        }
        case 'Tie': if (attribute(item, 'destination').toLowerCase() === 'true') set.tie = true; break;
        case 'Vibrato': { const vibrato = textOf(item); if (vibrato === 'Slight' || vibrato === 'Wide') set.vibrato = vibrato; break; }
        case 'LeftFingering': set.leftFinger = FINGERS[textOf(item)] ?? -2; break;
        case 'RightFingering': set.rightFinger = FINGERS[textOf(item)] ?? -2; break;
        case 'InstrumentArticulation': set.drum = toInt(textOf(item), 0); break;
        case 'Ornament': { const ornament = textOf(item); if (['Turn', 'InvertedTurn', 'UpperMordent', 'LowerMordent'].includes(ornament)) set.ornament = ornament; break; }
        case 'Properties': {
          let element = -1, variation = -1, written = false;
          const readSpelling = property => {
            const accidental = childOf(property, 'Pitch') && childText(childOf(property, 'Pitch'), 'Accidental');
            const known = { '': 'ForceNatural', x: 'ForceDoubleSharp', '#': 'ForceSharp', b: 'ForceFlat', bb: 'ForceDoubleFlat' }[accidental];
            if (known) set.accidental = known;
          };
          for (const property of item.c) {
            if (property.n !== 'Property') continue;
            switch (attribute(property, 'name')) {
              case 'String': set.str = toInt(childText(property, 'String'), 0) + 1; break;
              case 'Fret': set.fret = toInt(childText(property, 'Fret'), 0); break;
              case 'Element': element = toInt(childText(property, 'Element'), 0); break;
              case 'Variation': variation = toInt(childText(property, 'Variation'), 0); break;
              case 'Tapped': made.tapped = true; break;
              case 'HarmonicType': { const kind = childText(property, 'HType')?.toLowerCase(); if (kind === 'noharmonic') set.harm = ''; else if (HARMONICS[kind]) set.harm = HARMONICS[kind]; break; }
              case 'HarmonicFret': { const at = childText(property, 'HFret'); if (at !== undefined) set.harmAt = toFloat(at, 0); break; }
              case 'Muted': if (childOf(property, 'Enable')) set.dead = true; break;
              case 'PalmMuted': if (childOf(property, 'Enable')) set.palmMute = true; break;
              case 'Octave': set.octave = toInt(childText(property, 'Number'), 0); set.tone ??= 0; break;
              case 'Tone': set.tone = toInt(childText(property, 'Step'), 0); break;
              case 'ConcertPitch': if (!written) readSpelling(property); break;
              case 'TransposedPitch': set.accidental = ''; readSpelling(property); written = true; break;
              case 'HopoOrigin': if (childOf(property, 'Enable')) set.hopo = true; break;
              case 'LeftHandTapped': set.tapLeft = true; break;
              case 'Midi': set.filePitch = toInt(childText(property, 'Number'), null); break;
              case 'Slide': {
                const bits = toInt(childText(property, 'Flags'), 0);
                set.slide = bits & 64 ? 'PickSlideDown' : bits & 128 ? 'PickSlideUp' : bits & 1 ? 'Shift' : bits & 2 ? 'Legato' : bits & 4 ? 'OutDown' : bits & 8 ? 'OutUp' : '';
                set.slideIn = bits & 16 ? 'IntoFromBelow' : bits & 32 ? 'IntoFromAbove' : '';
                break;
              }
            }
          }
          made.bend = readCurve(item.c, 'Bend');
          if (element !== -1 && variation !== -1) set.drum = element >= GPX_DRUMS.length ? 38 : GPX_DRUMS[element][variation >= GPX_DRUMS.length ? 0 : variation];
          break;
        }
      }
    }
    noteById.set(attribute(node, 'id'), made);
  };
  const readRhythm = node => {
    const made = { dur: 4, dots: 0, tupletNum: -1, tupletDen: -1 };
    for (const item of node.c) {
      if (item.n === 'NoteValue') made.dur = NOTE_VALUES[textOf(item)] ?? made.dur;
      else if (item.n === 'PrimaryTuplet') { made.tupletNum = toInt(attribute(item, 'num'), -1); made.tupletDen = toInt(attribute(item, 'den'), -1); }
      else if (item.n === 'AugmentationDot') made.dots = toInt(attribute(item, 'count'), 0);
    }
    rhythmById.set(attribute(node, 'id'), made);
  };
  const readScore = node => {
    const names = { Title: 'title', SubTitle: 'subtitle', Artist: 'artist', Album: 'album', Words: 'words', Music: 'music', Copyright: 'copyright', Tabber: 'tab', Instructions: 'instructions', Notices: 'notices' };
    for (const item of node.c) {
      if (names[item.n]) texts[names[item.n]] = textOf(item);
      else if (item.n === 'WordsAndMusic' && textOf(item)) { texts.words ||= textOf(item); texts.music ||= textOf(item); }
    }
  };
  for (const part of gpif.c) {
    const each = (name, read) => { for (const item of part.c) if (item.n === name) read(item); };
    switch (part.n) {
      case 'Score': readScore(part); break;
      case 'MasterTrack':
        for (const item of part.c) {
          if (item.n === 'Automations') readAutomations(item, masterAutos, null);
          else if (item.n === 'Tracks') trackOrder = words(textOf(item));
          else if (item.n === 'Anacrusis') pickup = true;
        }
        break;
      case 'Tracks': each('Track', readTrack); break;
      case 'MasterBars': each('MasterBar', readMaster); break;
      case 'Bars':
        each('Bar', item => {
          const bar = newBar(), clef = childText(item, 'Clef'), voices = childText(item, 'Voices');
          if (['Neutral', 'G2', 'F4', 'C4', 'C3'].includes(clef)) bar.clef = clef;
          barById.set(attribute(item, 'id'), bar);
          if (voices !== undefined) voicesOfBar.set(bar, words(voices));
        });
        break;
      case 'Voices': each('Voice', item => { voiceById.set(attribute(item, 'id'), newVoice()); beatsOfVoice.set(attribute(item, 'id'), words(childText(item, 'Beats'))); }); break;
      case 'Beats': each('Beat', readBeat); break;
      case 'Notes': each('Note', readNote); break;
      case 'Rhythms': each('Rhythm', readRhythm); break;
    }
  }

  // ---- putting it together (GpifParser._buildModel)
  if (!song.bars.length) throw new Error('song without bars');
  song.bars.at(-1).doubleBar = false;
  for (const id of trackOrder) { const track = tracksById.get(id); track.index = song.tracks.length; song.tracks.push(track); }
  const startKey = track => [moveKey(0, track?.keyUp ?? 0), 0];
  for (const row of barsOfMaster) {
    let staffIndex = 0, trackIndex = 0, key = startKey(song.tracks[0]);
    for (const id of row) {
      const track = song.tracks[trackIndex];
      if (!track) break;
      if (id === '-1') { trackIndex++; continue; }
      const bar = barById.get(id), staff = track.staves[staffIndex];
      if (!bar) throw new Error(`bar ${id} is not in the file`);
      if (bar.staff) song.warnings.push(`the file uses bar ${id} twice`);
      addBar(staff, bar);
      if (keyAt.has(bar.index)) { const [fileKey, minor] = keyAt.get(bar.index); key = [moveKey(fileKey, track.keyUp ?? 0), minor]; }
      [bar.key, bar.minor] = key;
      for (const voiceId of voicesOfBar.get(bar) ?? []) {
        if (voiceId === '-1') { const voice = newVoice(); addVoice(bar, voice); addBeat(voice, emptyBeat()); continue; }
        const voice = voiceById.get(voiceId);
        if (voice.bar) song.warnings.push(`the file uses voice ${voiceId} twice`);
        addVoice(bar, voice);
        for (const beatId of beatsOfVoice.get(voiceId)) {
          if (beatId === '-1') continue;
          const made = beatById.get(beatId), beat = Object.assign(newBeat(), made.set, rhythmById.get(made.rhythm));
          if (beat.lyrics) beat.lyrics = [...beat.lyrics];
          for (const [offset, value] of made.whammy ?? []) addWhammy(beat, offset, value);
          addBeat(voice, beat);
          for (const noteId of made.notes) {
            const madeNote = noteById.get(noteId), note = Object.assign(newNote(), madeNote.set);
            for (const [offset, value] of madeNote.bend ?? []) addBend(note, offset, value);
            if (staff.drums) note.fret = note.str = -1; else note.drum = -1;
            addNote(beat, note);
            if (madeNote.tapped) beat.tap = true;
          }
        }
      }
      if (staffIndex === track.staves.length - 1) { trackIndex++; staffIndex = 0; } else staffIndex++;
      key = startKey(song.tracks[trackIndex]);
    }
  }
  for (const track of song.tracks) {
    if (!track.staves.some(staff => staff.drums)) track.kit = [];
    for (const [index, autos] of track.autosAt) {
      const beat = track.staves[0].bars[index]?.voices[0]?.beats[0];
      if (beat) beat.autos.push(...autos.filter(auto => auto.type !== 'bank' || auto.value !== 0 || index !== 0));
    }
  }
  for (const [index, autos] of masterAutos) song.bars[index]?.tempos.push(...autos.filter(auto => auto.type === 'tempo'));
  applyViews(song, parts);
  song.lyricsOnBeats = lyricsOnBeats;
  return song;
}

/** PartConfiguration and LayoutConfiguration: which staff kinds and which tracks are shown. */
function applyViews(song, parts) {
  const reader = data => { let at = 0; const byte = () => (at < data.length ? data[at++] : -1); return { byte, int: () => (byte() << 24) | (byte() << 16) | (byte() << 8) | byte() }; };
  if (!parts.PartConfiguration?.length) return;
  const views = [], part = reader(parts.PartConfiguration);
  for (let count = part.int(); count > 0; count--) {
    part.byte();
    const groups = [];
    for (let left = part.int(); left > 0; left--) groups.push(part.byte() || 1);
    views.push(groups);
  }
  song.views = views[0]; // used after the finish step, as alphaTab does
  if (!parts.LayoutConfiguration?.length || !views.length) return;
  const layout = reader(parts.LayoutConfiguration);
  layout.int(); layout.byte(); layout.byte();
  views[0].forEach((_, index) => { const shown = layout.byte() !== 0; if (song.tracks[index]) song.tracks[index].hidden = !shown; });
}

// ---------------------------------------------------------------- the finish step (ModelUtils.Consolidate, Score.Finish, lyrics)
function finishSong(song) {
  consolidate(song);
  for (const track of song.tracks) {
    track.short ||= track.name.slice(0, 10);
    for (const staff of track.staves) {
      if (staff.drums) { staff.tuning = []; staff.transpose = 0; staff.tab = false; }
      if (!staff.tuning.length) staff.tab = false;
      for (const bar of staff.bars) for (const voice of bar.voices) finishVoice(voice, song);
      if (staff.drums) track.sound.program = 0;
    }
  }
  for (const master of song.bars) {
    if (master.index > 0) { const before = song.bars[master.index - 1]; master.start = before.start + before.len; }
    master.len = master.pickup ? Math.max(0, ...song.tracks.flatMap(track => track.staves.map(staff => musicTicks(staff.bars[master.index])))) : barTicks(master);
  }
  if (song.lyrics) {
    if (song.lyricsTrack >= 0) {
      if (!song.tracks[song.lyricsTrack]) throw new Error(`lyrics for track ${song.lyricsTrack + 1}, which does not exist`);
      applyLyrics(song.tracks[song.lyricsTrack], song.lyrics);
    }
  } else if (!song.lyricsOnBeats) for (const track of song.tracks) if (track.lyrics) applyLyrics(track, track.lyrics);
  song.views?.forEach((bits, index) => {
    for (const staff of song.tracks[index]?.staves ?? []) { if (!staff.drums) staff.tab = (bits & 2) !== 0; staff.notes = (bits & 1) !== 0; }
  });
}
function musicTicks(bar) {
  return Math.max(0, ...(bar?.voices ?? []).map(voice => { const first = voice.beats[0], last = voice.beats.at(-1); return !last || voice.beats.every(beat => beat.empty) ? 0 : last.pAt + last.pLen - first.pAt; }));
}
function consolidate(song) {
  if (!song.bars.length) throw new Error('song without bars'); // alphaTab makes one empty bar; no song of the folder needs it
  const used = new Set([9]);
  for (const track of song.tracks) {
    const sound = track.sound;
    if (track.staves.length === 1 && track.staves[0].drums) sound.channel = sound.channel2 = 9;
    else for (const name of ['channel', 'channel2']) {
      if (sound[name] !== 9) while (used.has(sound[name])) sound[name]++;
      used.add(sound[name]);
    }
    for (const staff of track.staves) {
      for (const bar of staff.bars) for (const voice of bar.voices) if (!voice.beats.length) addBeat(voice, emptyBeat());
      const voices = staff.bars.length ? staff.bars[0].voices.length : 1;
      while (staff.bars.length < song.bars.length) {
        const bar = newBar();
        addBar(staff, bar);
        if (bar.prev) Object.assign(bar, { clef: bar.prev.clef, key: bar.prev.key, minor: bar.prev.minor });
        for (let i = 0; i < voices; i++) { const voice = newVoice(); addVoice(bar, voice); addBeat(voice, emptyBeat()); }
      }
    }
  }
  const tempos = song.bars[0].tempos;
  if (!tempos.some(mark => mark.at === 0)) tempos.push({ type: 'tempo', at: 0, value: tempoOf(song), linear: false, text: tempos[0]?.text ?? '', hidden: true });
}

function finishVoice(voice, song) {
  const { bar, beats } = voice;
  let group = null;
  beats.forEach((beat, index) => {
    beat.index = index;
    if (index < beats.length - 1) { beat.next = beats[index + 1]; beat.next.prev = beat; }
    else if (bar.next) {
      const nextVoice = bar.next.voices[voice.index];
      if (!nextVoice) throw new Error(`bar ${bar.index + 2} has no voice ${voice.index + 1}`); // alphaTab fails here as well
      if (nextVoice.beats.length) { beat.next = nextVoice.beats[0]; beat.next.prev = beat; }
    }
    for (const note of beat.notes) { note.pitchWhenChained = note.str < 0 ? pitchOf(note) : null; chainNote(note); }
    if (beat.grace) (group ??= []).push(beat), beat.graceGroup = group;
    else { beat.graceGroup = group; group = null; }
  });
  let at = 0, sounding = 0;
  for (const beat of beats) {
    finishBeat(beat, song);
    if (!beat.grace && beat.graceGroup) {
      const first = beat.graceGroup[0], last = beat.graceGroup.at(-1), length = last.pAt + last.pLen - first.pAt;
      if (first.grace === 'before') {
        const before = first.prev;
        if (before) { before.pLen -= length; sounding = before.voice !== voice ? -length : before.pAt + before.pLen; } else sounding = -length;
        for (const grace of beat.graceGroup) { grace.pAt = sounding; sounding += grace.pLen; }
      } else {
        beat.pLen -= length;
        sounding = last.pAt + last.pLen;
      }
    }
    beat.at = at;
    beat.pAt = sounding;
    // marks inside the bar get their place now (FinishTuplet); old files keep the same object in the tempo list
    const ticks = barTicks(song.bars[bar.index]);
    for (const auto of beat.autos) if (auto.at === 0) auto.at = beat.pAt / ticks;
    beat.autos = beat.autos.filter(auto => auto.type !== 'tempo');
    at += beat.len;
    sounding += beat.pLen;
  }
}
function finishBeat(beat, song) {
  const { voice } = beat, { bar } = voice;
  if (beat.index === 0 && voice.index === 0 && bar.index === 0 && bar.staff.index === 0 && !beat.autos.some(auto => auto.type === 'program')) beat.autos.push({ type: 'program', value: bar.staff.track.sound.program, at: 0 });
  if (beat.grace) beat.dur = { 1: 8, 2: 16 }[beat.graceGroup.length] ?? 32;
  if (!beat.brush) beat.brushLen = 0;
  if (beat.tremolo !== null && (beat.tremolo < 0 || beat.tremolo > 5)) beat.tremolo = null;
  for (const note of beat.notes) {
    finishNote(note);
    if (note.letRing) beat.letRing = true;
    if (note.palmMute) beat.palmMute = true;
  }
  if (!isRest(beat) && (!beat.letRing || !beat.palmMute)) {
    for (let before = beat.prev; before && isRest(before); before = before.prev) {
      if (!beat.letRing) before.letRing = false;
      if (!beat.palmMute) before.palmMute = false;
    }
  } else if (isRest(beat) && beat.prev) {
    if (beat.prev.letRing) beat.letRing = true;
    if (beat.prev.palmMute) beat.palmMute = true;
  }
  if (beat.whammy) finishWhammy(beat);
  const length = lengthOf(beat, song);
  if (beat.grace) { beat.len = 0; beat.pLen = beat.dur === 16 ? 60 : beat.dur === 32 ? 30 : 120; } else beat.len = beat.pLen = length;
}
function lengthOf(beat, song) {
  if (isRest(beat) && beat.voice.beats.length === 1 && beat.dur === 1) return barTicks(song.bars[beat.voice.bar.index]);
  let ticks = ticksOf(beat.dur);
  if (beat.dots === 2) ticks += Math.trunc(ticks / 4) * 3; else if (beat.dots === 1) ticks += Math.trunc(ticks / 2);
  if (beat.tupletDen > 0 && beat.tupletNum >= 0) ticks = Math.trunc((ticks * beat.tupletDen) / beat.tupletNum);
  return ticks;
}
/** Dive, dip and so on; points in the middle that say nothing are taken out. */
function finishWhammy(beat) {
  const points = beat.whammy, values = points.map(point => point[1]), continued = !!beat.prev?.whammy && beat.prev.whammyType !== '';
  const raised = values[0] !== 0 && !continued, [a, b, c, d] = values;
  const kindOf = (first, middle, last) => ((first < middle && middle < last) || (first > middle && middle > last) ? 'slope' : (first > middle && middle < last) || (first < middle && middle > last) ? 'dip' : first === middle && middle === last ? 'flat' : null);
  if (points.length === 4 && b === c) {
    const kind = kindOf(a, b, d);
    if (kind === 'slope') { beat.whammyType = raised ? 'PrediveDive' : 'Dive'; points.splice(1, 2); }
    else if (kind === 'dip') { beat.whammyType = 'Dip'; if (points[1][0] === points[2][0]) points.splice(2, 1); }
    else if (kind === 'flat') { beat.whammyType = raised ? 'Predive' : 'Hold'; points.splice(1, 2); }
  } else if (points.length === 3) {
    const kind = kindOf(a, b, c);
    if (kind === 'slope') { beat.whammyType = raised ? 'PrediveDive' : 'Dive'; points.splice(1, 1); }
    else if (kind === 'dip') beat.whammyType = 'Dip';
    else if (kind === 'flat') { beat.whammyType = raised ? 'Predive' : 'Hold'; points.splice(1, 1); }
  } else if (points.length === 2) beat.whammyType = a !== b ? (raised ? 'PrediveDive' : 'Dive') : raised ? 'Predive' : 'Hold';
}

const onString = (beat, string) => (string >= 0 ? beat.byString?.[string] : undefined);
function findTieOrigin(note) {
  const bar = note.beat.voice.bar.index;
  for (let beat = note.beat.prev; beat && beat.voice.bar.index >= bar - 3; beat = beat.prev) {
    if (note.str >= 0) { const found = onString(beat, note.str); if (found) return found; }
    else if (note.octave === -1 && note.tone === -1) { if (note.index < beat.notes.length) return beat.notes[note.index]; }
    else { const pitch = pitchOf(note), found = beat.notes.findLast(other => (other.pitchWhenChained ?? pitchOf(other)) === pitch); if (found) return found; }
  }
  return null;
}
function chainNote(note) {
  if (!note.tie && !note.tieOrigin) return;
  const origin = note.tieOrigin ?? findTieOrigin(note);
  if (!origin) { note.tie = false; note.lostTie = true; return; }
  origin.tieTarget = note;
  note.tieOrigin = origin;
  note.fret = origin.fret; note.octave = origin.octave; note.tone = origin.tone;
  if (origin.bend && origin.bendType) note.bendOrigin = origin;
}
function nextOnString(note) {
  const bar = note.beat.voice.bar.index;
  for (let beat = note.beat.next; beat && beat.voice.bar.index <= bar + 3; beat = beat.next) { const found = onString(beat, note.str); if (found) return found; }
  return null;
}
function findHopoTarget(note) {
  const { bar } = note.beat.voice, strings = bar.staff.tuning.length;
  for (let beat = note.beat.next; beat && beat.voice.bar.index <= bar.index + 3; beat = beat.next) {
    let found = onString(beat, note.str);
    if (found) return found;
    for (let string = note.str; string > 0; string--) if ((found = onString(beat, string))) { if (found.tapLeft) return found; break; }
    for (let string = note.str; string <= strings; string++) if ((found = onString(beat, string))) { if (found.tapLeft) return found; break; }
  }
  return null;
}
function finishNote(note) {
  if (note.tie) chainNote(note);
  if (note.hopo) {
    const target = findHopoTarget(note);
    if (target) { note.hopoTarget = target; target.hopoOrigin = note; } else note.hopo = false;
  }
  if (note.slide === 'Shift' || note.slide === 'Legato') {
    note.slideTarget ??= nextOnString(note);
    if (!note.slideTarget) note.slide = '';
  }
  if (!note.bend) note.bendType = '';
  else {
    note.continued = note.tie && !!note.tieOrigin.bend && note.tieOrigin.bendType !== '';
    if (note.bendType === 'Custom') finishBend(note);
  }
  if (firstBendValue(note) > 0) note.accidental = '';
}
function firstBendValue(note) {
  const half = value => Math.floor(value / 2), lastOf = points => half(points.at(-1)[1]);
  if (note.bend && note.bendType) return half(note.bend[0][1]);
  if (note.bendOrigin) return lastOf(note.bendOrigin.bend);
  if (note.tie && note.tieOrigin.bendOrigin) return lastOf(note.tieOrigin.bendOrigin.bend);
  const { beat } = note;
  return beat.whammy && beat.whammyType ? half(beat.whammy[0][1]) : 0;
}
function finishBend(note) {
  const points = note.bend, [a, b, c, d] = points.map(point => point[1]), raised = a > 0 && !note.continued;
  const down = note.continued ? 'Release' : 'PrebendRelease', up = raised ? 'PrebendBend' : 'Bend', flat = raised ? 'Prebend' : 'Hold';
  if (points.length === 4) {
    if (b !== c) return;
    if (d > a) { if (b > d) note.bendType = 'BendRelease'; else { note.bendType = up; points.splice(1, 2); } }
    else if (d < a) { note.bendType = down; points.splice(1, 2); }
    else if (b > a) note.bendType = 'BendRelease';
    else { note.bendType = flat; points.splice(1, 2); }
  } else if (points.length === 3) {
    if ((c > a && b > c) || (c === a && b > a)) { note.bendType = 'BendRelease'; points.splice(1, 0, [...points[1]]); }
    else { note.bendType = c > a ? up : c < a ? down : flat; points.splice(1, 1); }
  } else if (points.length === 2) note.bendType = b > a ? up : b < a ? down : flat;
}

// ---------------------------------------------------------------- lyrics (Lyrics.Finish and Track.ApplyLyrics)
function lyricWords(text) {
  const chunks = [], add = (from, to) => chunks.push(text.slice(from, to).replaceAll('+', ' ').replace(/_+$/, ''));
  let state = 'begin', after = 'begin', skipSpace = false, start = 0, at = 0;
  while (at < text.length) {
    const letter = text[at];
    if (state === 'ignore') {
      if (letter !== '\n' && letter !== '\r' && letter !== '\t') {
        if (letter !== ' ') { skipSpace = false; state = after; continue; }
        if (!skipSpace) { state = after; continue; }
      }
    } else if (state === 'begin') {
      if (letter === '[') state = 'comment'; else { start = at; state = 'text'; continue; }
    } else if (state === 'comment') { if (letter === ']') state = 'begin'; }
    else if (state === 'text') {
      if (letter === '-') state = 'dash';
      else if (letter === '\r' || letter === '\n' || letter === ' ') { add(start, at); state = 'ignore'; after = 'begin'; }
    } else if (letter !== '-') { add(start, at); skipSpace = true; state = 'ignore'; after = 'begin'; continue; }
    at++;
  }
  if (state === 'text' && at !== start) add(start, at);
  return chunks;
}
function applyLyrics(track, lines) {
  const { bars } = track.staves[0];
  lines.forEach((line, number) => {
    if (!(line.bar >= 0 && line.bar < bars.length)) return;
    let beat = bars[line.bar].voices[0].beats[0];
    for (const word of lyricWords(line.text)) {
      while (beat && isRest(beat)) beat = beat.next;
      if (!beat) break;
      beat.lyrics ??= Array(lines.length).fill('');
      beat.lyrics[number] = word;
      beat = beat.next;
    }
  });
}

// ---------------------------------------------------------------- the plain model
/** alphaTab's standard drum list: sound ids that play another MIDI drum; every other id plays itself. */
const DRUM_SOUND = { 29: 59, 30: 49, 31: 40, 33: 37, 34: 38, 83: 53, 84: 53, 91: 38, 92: 46, 93: 51, 94: 51, 95: 55, 96: 52, 97: 49, 98: 57, 99: 56, 100: 56, 101: 56, 102: 56, 103: 56, 104: 60, 105: 60, 106: 61, 107: 61, 108: 64, 109: 64, 110: 63, 111: 54, 112: 54, 113: 54, 114: 43, 115: 49, 116: 49, 117: 69, 118: 70, 119: 70, 120: 70, 122: 82, 123: 53, 124: 62, 125: 62, 126: 59, 127: 59 };
const round = number => Math.round(number * 1e4) / 1e4;
/** The object without its default values: false, 0, '', null, empty lists. */
function tidy(object) {
  const result = {};
  for (const name in object) { const value = object[name]; if (value && !(Array.isArray(value) && !value.length)) result[name] = value; }
  return result;
}
const placeOf = note => note && [note.beat.voice.bar.index, note.beat.index, note.index];
const pointsOf = points => points?.map(([offset, value]) => [round(offset), value]);

function plainNote(note, staff, track) {
  const plain = {};
  if (note.str >= 0) { plain.str = note.str; plain.fret = note.fret; }
  if (staff.drums) {
    if (note.drum >= 0) plain.drum = note.drum;
    const own = note.drum >= 0 ? track.kit[note.drum] : undefined, id = note.drum >= 0 ? note.drum : note.str >= 0 ? pitchOf(note) : -1;
    if (own) plain.sound = own[1]; else if (id >= 0) plain.sound = DRUM_SOUND[id] ?? id;
  } else {
    plain.pitch = pitchOf(note);
    if (note.filePitch !== null && note.filePitch !== pitchOf(note, false)) plain.filePitch = note.filePitch;
  }
  Object.assign(plain, tidy({ tieFrom: note.tie && placeOf(note.tieOrigin), tieTo: placeOf(note.tieTarget), hopoTo: note.hopo && placeOf(note.hopoTarget), hopoFrom: placeOf(note.hopoOrigin),
    slide: note.slide, slideTo: (note.slide === 'Shift' || note.slide === 'Legato') && placeOf(note.slideTarget), slideIn: note.slideIn, bend: pointsOf(note.bend), bendType: note.bendType, harm: note.harm, harmAt: note.harm && note.harmAt,
    vibrato: note.vibrato, dead: note.dead, ghost: note.ghost, accent: note.accent, staccato: note.staccato, palmMute: note.palmMute, letRing: note.letRing, ornament: note.ornament, tapLeft: note.tapLeft, accidental: note.accidental }));
  if (note.trill >= 0) { plain.trill = note.trill; plain.trillFret = note.trill - openPitch(note); plain.trillSpeed = note.trillSpeed; }
  if (note.leftFinger !== -2) plain.leftFinger = note.leftFinger;
  if (note.rightFinger !== -2) plain.rightFinger = note.rightFinger;
  if (note.percent !== 1) plain.percent = round(note.percent);
  plain.vel = velocityOf(note, staff.drums);
  return plain;
}
function plainBeat(beat, staff, track) {
  const plain = { at: beat.at, len: beat.len };
  if (beat.pAt !== beat.at) plain.pAt = beat.pAt;
  if (beat.pLen !== beat.len) plain.pLen = beat.pLen;
  plain.dur = beat.dur;
  const chord = beat.chordId ? staff.chords.get(beat.chordId) : null;
  const hasTuplet = (beat.tupletDen !== -1 || beat.tupletNum !== -1) && !(beat.tupletDen === 1 && beat.tupletNum === 1);
  Object.assign(plain, tidy({ dots: beat.dots, tuplet: hasTuplet && [beat.tupletNum, beat.tupletDen], rest: isRest(beat), empty: beat.empty, grace: beat.grace, text: beat.text, chord: chord?.name, chordBox: chord?.strings.length ? [chord.first, ...chord.strings] : null,
    lyrics: beat.lyrics, dyn: beat.notes.length ? beat.dyn : '', cresc: beat.cresc, whammy: pointsOf(beat.whammy), whammyType: beat.whammyType, vibrato: beat.vibrato, fade: beat.fade, brush: beat.brush, brushLen: beat.brushLen, rasgueado: beat.rasgueado, golpe: beat.golpe,
    pick: beat.pick, slap: beat.slap, pop: beat.pop, tap: beat.tap, ottava: beat.ottava, wah: beat.wah, slashed: beat.slashed, deadSlap: beat.deadSlap, barre: beat.barreShape && beat.barreFret >= 0 && [beat.barreFret, beat.barreShape], legato: beat.legato,
    letRing: beat.letRing, palmMute: beat.palmMute, autos: beat.autos.map(auto => ({ type: auto.type, at: round(auto.at), value: auto.value })) }));
  if (beat.tremolo !== null) plain.tremolo = beat.tremolo;
  if (beat.timer !== null) plain.timer = beat.timer;
  plain.notes = beat.notes.map(note => plainNote(note, staff, track));
  return plain;
}
function plainStaff(staff, song) {
  const track = staff.track, firstBars = song.tracks[0].staves[0].bars;
  const keysDiffer = staff.bars.some((bar, index) => bar.key !== firstBars[index]?.key || bar.minor !== firstBars[index]?.minor);
  const plain = tidy({ tuning: staff.tuning, tuningName: staff.tuningName, capo: staff.capo, drums: staff.drums, transpose: staff.transpose, noTab: !staff.tab, noNotes: !staff.notes, clef: staff.bars[0]?.clef, keys: keysDiffer && staff.bars.map(bar => [bar.key, bar.minor]) });
  plain.bars = staff.bars.map(bar => bar.voices.map((voice, index) => (index > 0 && voice.beats.every(beat => beat.empty && !beat.notes.length) ? [] : voice.beats.map(beat => plainBeat(beat, staff, track)))));
  return plain;
}
function toPlain(song, file) {
  const firstStaff = song.tracks[0].staves[0];
  const lostTies = song.tracks.reduce((sum, track) => sum + track.staves.reduce((all, staff) => all + staff.bars.reduce((some, bar) => some + bar.voices.reduce((few, voice) => few + voice.beats.reduce((n, beat) => n + beat.notes.filter(note => note.lostTie).length, 0), 0), 0), 0), 0);
  if (lostTies) song.warnings.push(`${lostTies} tied notes have no note to hold on, alphaTab strikes them`);
  return {
    file, format: song.format, ...tidy({ version: song.version, ...song.texts }), tempo: tempoOf(song), ...tidy({ tempoLabel: song.bars[0].tempos[0]?.text, warnings: song.warnings, lostTies, bytesLeft: song.bytesLeft }),
    ...(song.lyrics?.some(line => line.text) ? { lyricsTrack: song.lyricsTrack, lyricsLines: song.lyrics.map(line => [line.bar, line.text]) } : {}),
    bars: song.bars.map(master => ({
      num: master.num, den: master.den, start: master.start, len: master.len, key: firstStaff.bars[master.index].key,
      ...tidy({ minor: firstStaff.bars[master.index].minor === 1, pickup: master.pickup, repeatStart: master.repeatStart, repeatCount: master.repeatCount, endings: master.endings, hasSection: !!master.section, section: master.section?.text, letter: master.section?.letter,
        feel: master.feel, directions: master.directions, freeTime: master.freeTime, doubleBar: master.doubleBar, fermatas: master.fermatas }),
      ...(master.tempos.length ? { tempos: master.tempos.map(mark => ({ at: round(mark.at), bpm: mark.value, ...tidy({ linear: mark.linear, text: mark.text, hidden: mark.hidden }) })) } : {}),
    })),
    tracks: song.tracks.map(track => {
      const { program, bank, port, channel, channel2, volume, pan, muted, solo } = track.sound, staff = track.staves[0];
      return { name: track.name, short: track.short, program, port, channel, channel2, volume, pan, ...tidy({ bank, muted, solo, hidden: track.hidden, drums: track.staves.some(one => one.drums), kit: track.kit, tuning: staff.tuning, capo: staff.capo }),
        staffCount: track.staves.length, staves: track.staves.map(one => plainStaff(one, song)) };
    }),
  };
}

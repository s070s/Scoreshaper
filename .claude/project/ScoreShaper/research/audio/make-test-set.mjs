// Writes the audio test set for SS-AUDIO-RESEARCH: MIDI files with known right answers (truth.json per case).
// Generated music only (BR-003). Rendering to sound is render-test-set.ps1 (FluidSynth).
// Usage: node make-test-set.mjs <output folder> <folder with the demo songs' MIDI (CLI preset "Whole songs as MIDI files")>
import { mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { readMidiNotes, writeMidi } from './midi-lib.mjs';

const [outputFolder, demoFolder] = process.argv.slice(2);
if (!outputFolder || !demoFolder) {
    console.error('Usage: node make-test-set.mjs <output folder> <demo MIDI folder>');
    process.exit(1);
}

// Demo songs measured (of the 12 in media-pipeline/make-songs.mjs): name, tonic (C = 0), tempo. All minor keys.
const DEMO_SONGS = [['Test Track 01', 0, 96], ['Test Track 05', 6, 120], ['Test Track 11', 5, 132]];
const TONIC_A = 9;
const NATURAL_MINOR = [0, 2, 3, 5, 7, 8, 10];
const BARS = 16;
const BEATS_PER_BAR = 4;
// General MIDI programs (0-based).
const PROGRAM = { piano: 0, steelGuitar: 25, cleanGuitar: 27, distortionGuitar: 30, fingerBass: 33, voiceOohs: 53 };
const DRUM_CHANNEL = 9;
const DRUM = { kick: 36, snare: 38, closedHat: 42, openHat: 46, lowTom: 45, midTom: 48, highTom: 50, crash: 49 };

function seededRandom(seed) {
    let state = seed >>> 0;
    return () => {
        state = (state * 1664525 + 1013904223) >>> 0;
        return state / 4294967296;
    };
}

/** The pitch of a scale degree of A minor, degree 0 = basePitch's A. */
function minorPitch(degree, basePitch) {
    const octave = Math.floor(degree / NATURAL_MINOR.length);
    const step = ((degree % NATURAL_MINOR.length) + NATURAL_MINOR.length) % NATURAL_MINOR.length;
    return basePitch + octave * 12 + NATURAL_MINOR[step];
}

/** A random walk over A minor: one note per step, kept between the lowest and highest degree. */
function walk(random, count, lowDegree, highDegree) {
    const degrees = [];
    let degree = Math.round((lowDegree + highDegree) / 2);
    for (let index = 0; index < count; index += 1) {
        const move = Math.floor(random() * 5) - 2;
        degree = Math.max(lowDegree, Math.min(highDegree, degree + move));
        degrees.push(degree);
    }
    return degrees;
}

function noteLine(degrees, beatsEach, basePitch) {
    return degrees.map((degree, index) => ({ beat: index * beatsEach, type: 'note', pitch: minorPitch(degree, basePitch), beats: beatsEach * 0.95 }));
}

// Chord progression i - VI - III - VII in A minor: root pitches of the low guitar voicing.
const PROGRESSION = [45, 41, 48, 43];
// Full open-position style voicings (six or five strings) for Am, F, C, G.
const FULL_CHORDS = [[45, 52, 57, 60, 64], [41, 48, 53, 57, 60, 65], [48, 52, 55, 60, 64], [43, 47, 50, 55, 59, 67]];

function strummed(chords, beatsEach, spreadBeats) {
    const events = [];
    chords.forEach((pitches, index) => {
        pitches.forEach((pitch, stringIndex) => {
            const beat = index * beatsEach + stringIndex * spreadBeats;
            events.push({ beat, type: 'note', pitch, beats: beatsEach * 0.95 - stringIndex * spreadBeats });
        });
    });
    return events;
}

function repeatChords(chordList, total) {
    return Array.from({ length: total }, (_, index) => chordList[index % chordList.length]);
}

function bendsAndSlides(random) {
    const events = [];
    const degrees = walk(random, BARS * BEATS_PER_BAR, 3, 10);
    degrees.forEach((degree, index) => {
        const pitch = minorPitch(degree, 45);
        const beat = index;
        events.push({ beat, type: 'note', pitch, beats: 0.95 });
        const kind = index % 4;
        if (kind === 1) {
            // Bend up a whole step in the second half of the note, then back to normal for the next note.
            for (let step = 1; step <= 8; step += 1) events.push({ beat: beat + 0.4 + step * 0.03, type: 'bend', semitones: (2 * step) / 8 });
            events.push({ beat: beat + 0.97, type: 'bend', semitones: 0 });
        } else if (kind === 3) {
            // Slide up a whole step over the whole note.
            for (let step = 1; step <= 12; step += 1) events.push({ beat: beat + step * 0.07, type: 'bend', semitones: (2 * step) / 12 });
            events.push({ beat: beat + 0.97, type: 'bend', semitones: 0 });
        }
    });
    return events;
}

function vibratoMelody(random) {
    const events = [];
    const degrees = walk(random, BARS * 2, 2, 9);
    degrees.forEach((degree, index) => {
        const beat = index * 2;
        events.push({ beat, type: 'note', pitch: minorPitch(degree, 57), beats: 1.98 });
        // Gentle vibrato (±0.15 semitone, about 5 per second at 100 BPM) from the second beat on.
        for (let step = 0; step < 16; step += 1) {
            const semitones = 0.15 * Math.sin((step / 16) * 2 * Math.PI * 4);
            events.push({ beat: beat + 0.9 + step * 0.065, type: 'bend', semitones });
        }
        events.push({ beat: beat + 1.99, type: 'bend', semitones: 0 });
    });
    return events;
}

function pianoTracks(random) {
    const right = noteLine(walk(random, BARS * BEATS_PER_BAR * 2, 7, 18), 0.5, 57);
    const left = [];
    repeatChords([[45, 52, 57], [41, 48, 53], [48, 52, 55], [43, 50, 55]], BARS).forEach((pitches, index) => {
        for (const pitch of pitches) left.push({ beat: index * BEATS_PER_BAR, type: 'note', pitch: pitch - 12, beats: 3.9 });
    });
    return [...right, ...left];
}

function drumGroove() {
    const events = [];
    const hit = (beat, pitch, velocity = 96) => events.push({ beat, type: 'note', pitch, beats: 0.1, velocity });
    for (let bar = 0; bar < BARS; bar += 1) {
        const start = bar * BEATS_PER_BAR;
        const isFillBar = bar % 4 === 3;
        if (bar % 4 === 0) hit(start, DRUM.crash, 110);
        for (let eighth = 0; eighth < 8; eighth += 1) {
            const beat = start + eighth / 2;
            if (isFillBar && eighth >= 4) continue;
            hit(beat, eighth === 7 ? DRUM.openHat : DRUM.closedHat, 70);
        }
        for (const beat of [0, 1.5, 2.5]) hit(start + beat, DRUM.kick, 105);
        for (const beat of [1, 3]) if (!(isFillBar && beat === 3)) hit(start + beat, DRUM.snare, 110);
        if (isFillBar) {
            [DRUM.highTom, DRUM.highTom, DRUM.midTom, DRUM.midTom, DRUM.lowTom, DRUM.lowTom, DRUM.snare, DRUM.snare]
                .forEach((pitch, index) => hit(start + 2 + index * 0.25, pitch, 100));
        }
    }
    return events;
}

/** Each generated case: name, tempo, kind of music, and its tracks. All in A minor, 16 bars of 4/4. */
function generatedCases() {
    const random = seededRandom(20261206);
    const line = walk(random, BARS * BEATS_PER_BAR * 2, 3, 13);
    const guitar = (program, events) => ({ name: 'Guitar', channel: 0, program, events });
    const powerChords = repeatChords(PROGRESSION, BARS * 2).map((root) => [root, root + 7, root + 12]);
    const dyadDegrees = walk(random, BARS * BEATS_PER_BAR, 3, 10);
    const dyads = dyadDegrees.flatMap((degree, index) => [
        { beat: index, type: 'note', pitch: minorPitch(degree, 45), beats: 0.95 },
        { beat: index, type: 'note', pitch: minorPitch(degree + 2, 45), beats: 0.95 },
    ]);
    return [
        { name: 'mono-clean', bpm: 100, kind: 'single-note line, clean guitar', tracks: [guitar(PROGRAM.cleanGuitar, noteLine(line, 0.5, 45))] },
        { name: 'mono-distorted', bpm: 100, kind: 'single-note line, distorted guitar', tracks: [guitar(PROGRAM.distortionGuitar, noteLine(line, 0.5, 45))] },
        { name: 'fast-run', bpm: 140, kind: '16th-note run, clean guitar', tracks: [guitar(PROGRAM.cleanGuitar, noteLine(walk(random, BARS * BEATS_PER_BAR * 4, 3, 14), 0.25, 45))] },
        { name: 'two-note', bpm: 100, kind: 'two-note chords (thirds), clean guitar', tracks: [guitar(PROGRAM.cleanGuitar, dyads)] },
        { name: 'chords-clean', bpm: 100, kind: 'full strummed chords, acoustic guitar', tracks: [guitar(PROGRAM.steelGuitar, strummed(repeatChords(FULL_CHORDS, BARS * 2), 2, 0.02))] },
        { name: 'chords-distorted', bpm: 100, kind: 'power chords, distorted guitar', tracks: [guitar(PROGRAM.distortionGuitar, strummed(powerChords, 2, 0.01))] },
        { name: 'bends-slides', bpm: 100, kind: 'bends and slides, clean guitar', tracks: [guitar(PROGRAM.cleanGuitar, bendsAndSlides(random))] },
        { name: 'piano', bpm: 100, kind: 'piano, melody and chords', tracks: [{ name: 'Piano', channel: 0, program: PROGRAM.piano, events: pianoTracks(random) }] },
        { name: 'sung-lead', bpm: 100, kind: 'sung-like lead with vibrato', tracks: [{ name: 'Voice', channel: 0, program: PROGRAM.voiceOohs, events: vibratoMelody(random) }] },
        { name: 'bass-line', bpm: 100, kind: 'bass line', tracks: [{ name: 'Bass', channel: 0, program: PROGRAM.fingerBass, events: noteLine(walk(random, BARS * BEATS_PER_BAR * 2, -7, 3), 0.5, 33) }] },
        { name: 'drums', bpm: 100, kind: 'rock drum groove with fills', tracks: [{ name: 'Drums', channel: DRUM_CHANNEL, program: 0, events: drumGroove() }] },
    ];
}

function writeCase(name, midiBytes, truth, stems) {
    const folder = join(outputFolder, name);
    mkdirSync(join(folder, 'stems'), { recursive: true });
    writeFileSync(join(folder, 'mix.mid'), midiBytes);
    for (const [stemName, stemBytes] of stems) writeFileSync(join(folder, 'stems', `${stemName}.mid`), stemBytes);
    writeFileSync(join(folder, 'truth.json'), JSON.stringify(truth, null, 1) + '\n');
}

/** Bends in the truth: each note's bend is the largest bend while it sounds (0 = none). */
function bendOfNotes(track, notes) {
    const bends = track.events.filter((event) => event.type === 'bend');
    return notes.map((note) => {
        const during = bends.filter((bend) => bend.beat >= note.beat && bend.beat < note.beat + note.beats + 0.03);
        return Math.max(0, ...during.map((bend) => Math.abs(bend.semitones)));
    });
}

function stemName(notes, trackIndex) {
    const first = notes.find((note) => note.track === trackIndex);
    if (!first) return `track-${trackIndex}`;
    if (first.isDrum) return 'drums';
    if (first.program >= 32 && first.program <= 39) return 'bass';
    if (first.program >= 24 && first.program <= 31) return 'guitar';
    return (first.trackName ?? `track-${trackIndex}`).toLowerCase().replace(/[^a-z0-9]+/g, '-');
}

/** One MIDI file per instrument track, written again from its notes (a song with one steady tempo). */
function stemsFromNotes(notes, bpm) {
    const trackIndexes = [...new Set(notes.map((note) => note.track))];
    return trackIndexes.map((trackIndex) => {
        const trackNotes = notes.filter((note) => note.track === trackIndex);
        const first = trackNotes[0];
        const toBeats = (seconds) => (seconds * bpm) / 60;
        const events = trackNotes.map((note) => ({ beat: toBeats(note.start), type: 'note', pitch: note.pitch, beats: toBeats(note.end - note.start) }));
        const track = { name: stemName(notes, trackIndex), channel: first.channel, program: first.program, events };
        return [track.name, writeMidi({ bpm, tracks: [track] })];
    });
}

for (const testCase of generatedCases()) {
    const bytes = writeMidi({ bpm: testCase.bpm, tracks: testCase.tracks });
    const { notes } = readMidiNotes(bytes);
    const track = testCase.tracks[0];
    const noteEvents = track.events.filter((event) => event.type === 'note').sort((a, b) => a.beat - b.beat || a.pitch - b.pitch);
    const bends = bendOfNotes(track, noteEvents);
    notes.forEach((note, index) => { note.bend = bends[index] ?? 0; });
    const truth = { case: testCase.name, kind: testCase.kind, bpm: testCase.bpm, beatsPerBar: BEATS_PER_BAR, bars: BARS, key: { tonic: TONIC_A, mode: 'minor' }, notes };
    writeCase(testCase.name, bytes, truth, [[stemName(notes, 1), bytes]]);
}

const demoFiles = readdirSync(demoFolder, { recursive: true }).map(String).filter((path) => path.endsWith('.mid'));
for (const [songName, tonic, bpm] of DEMO_SONGS) {
    const path = demoFiles.find((file) => file.endsWith(`${songName} - 01.mid`));
    if (!path) throw new Error(`Missing demo song MIDI: ${songName}`);
    const bytes = readFileSync(join(demoFolder, path));
    const { notes } = readMidiNotes(bytes);
    const stems = stemsFromNotes(notes, bpm);
    const caseName = songName.toLowerCase().replace(/ /g, '-');
    const truth = { case: caseName, kind: 'demo song: guitar, bass, drums', bpm, beatsPerBar: BEATS_PER_BAR, bars: 80, key: { tonic, mode: 'minor' }, notes };
    writeCase(caseName, bytes, truth, stems);
}
console.log(`wrote ${generatedCases().length + DEMO_SONGS.length} cases to ${outputFolder}`);

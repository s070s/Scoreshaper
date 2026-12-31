// Writes the original demo songs used in the ScoreShaper store pictures and videos as alphaTex files.
// No real artists' music: every riff is made from a seeded random walk over a minor scale.
// Usage: node make-songs.mjs <output folder>
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const outputFolder = process.argv[2];
if (!outputFolder) {
    console.error('Usage: node make-songs.mjs <output folder>');
    process.exit(1);
}

// Name, tonic of the minor key (MIDI pitch class, C = 0), tempo.
const SONGS = [
    ['Test Track 01', 0, 96], ['Test Track 02', 5, 104], ['Test Track 03', 1, 92], ['Test Track 04', 6, 100],
    ['Test Track 05', 6, 120], ['Test Track 06', 11, 126], ['Test Track 07', 10, 112], ['Test Track 08', 11, 88],
    ['Test Track 09', 8, 84], ['Test Track 10', 7, 108], ['Test Track 11', 5, 132], ['Test Track 12', 8, 118],
];
const SECTIONS = ['Intro', 'Verse', 'Pre-chorus', 'Chorus', 'Bridge', 'Interlude', 'Solo', 'Outro'];
const BARS_PER_SECTION = 10;
const EIGHTHS_PER_BAR = 8;
const NATURAL_MINOR = [0, 2, 3, 5, 7, 8, 10];
// Open strings of a standard-tuned guitar, string 1 (high E) to string 6 (low E), and a 4-string bass.
const GUITAR_STRINGS = [64, 59, 55, 50, 45, 40];
const BASS_STRINGS = [43, 38, 33, 28];
const HIGHEST_FRET = 15;
const LOWEST_RIFF_PITCH = 55;

function seededRandom(seed) {
    let state = seed >>> 0;
    return () => {
        state = (state * 1664525 + 1013904223) >>> 0;
        return state / 4294967296;
    };
}

/** A pitch in the scale: degree 0 is the tonic in the octave that starts at basePitch (a C). */
function scalePitch(tonic, degree, basePitch) {
    const octave = Math.floor(degree / NATURAL_MINOR.length);
    const step = ((degree % NATURAL_MINOR.length) + NATURAL_MINOR.length) % NATURAL_MINOR.length;
    return basePitch + tonic + octave * 12 + NATURAL_MINOR[step];
}

/** fret.string for a pitch, preferring the middle of the neck; null when no string can play it. */
function fretted(pitch, strings, preferredFret) {
    let best = null;
    strings.forEach((open, index) => {
        const fret = pitch - open;
        if (fret < 0 || fret > HIGHEST_FRET) {
            return;
        }
        const distance = Math.abs(fret - preferredFret);
        if (best === null || distance < best.distance) {
            best = { fret, string: index + 1, distance };
        }
    });
    return best;
}

/** One guitar bar of eighth notes: a walk over the scale, some beats as a fifth (power-chord double stop). */
function makeRiffBar(random, tonic, lowDegree, degreeRange) {
    const beats = [];
    let degree = lowDegree + Math.floor(random() * 5);
    for (let eighth = 0; eighth < EIGHTHS_PER_BAR; eighth++) {
        degree += Math.floor(random() * 5) - 2;
        degree = Math.max(lowDegree, Math.min(lowDegree + degreeRange, degree));
        // The first beat of the bar falls on the tonic or the fifth so the key is clear from the notes.
        const usedDegree = eighth === 0 ? lowDegree + (random() < 0.6 ? 0 : 4) : degree;
        // Riffs sit in the middle of the neck: pitches below G3 go up an octave.
        const scaleTop = scalePitch(tonic, usedDegree, 48);
        const top = scaleTop < LOWEST_RIFF_PITCH ? scaleTop + 12 : scaleTop;
        // Every pitch of the ranges used fits strings 1 to 5 within the highest fret; the tonic is the fallback.
        const note = fretted(top, GUITAR_STRINGS.slice(0, 5), 9) ?? fretted(scalePitch(tonic, 0, 48), GUITAR_STRINGS, 9);
        const fifthBelow = fretted(top - 7, GUITAR_STRINGS, note ? note.fret : 9);
        const doubleStop = random() < 0.45 && note && fifthBelow && fifthBelow.string > note.string;
        beats.push(doubleStop ? `(${note.fret}.${note.string} ${fifthBelow.fret}.${fifthBelow.string})` : `${note.fret}.${note.string}`);
    }
    return beats.join(' ');
}

/** The bass plays the root of the bar's first guitar note, in eighths, with a step on the last beat. */
function makeBassBar(random, tonic, sectionIndex) {
    const rootDegree = [0, 0, 5, 3, 4, 0, 6, 0][sectionIndex];
    const root = fretted(scalePitch(tonic, rootDegree, 36), BASS_STRINGS, 5);
    const step = fretted(scalePitch(tonic, rootDegree + (random() < 0.5 ? 1 : -1), 36), BASS_STRINGS, 5) ?? root;
    const beats = Array.from({ length: EIGHTHS_PER_BAR - 1 }, () => `${root.fret}.${root.string}`);
    beats.push(`${step.fret}.${step.string}`);
    return beats.join(' ');
}

const DRUM_BARS = {
    calm: '(36 42) 42 (38 42) 42 (36 42) 42 (38 42) 42',
    driving: '(36 42) 42 (38 42) (36 42) (36 42) 42 (38 42) 42',
    loud: '(36 49) 42 (38 42) 42 (36 42) (36 42) (38 42) (38 42)',
};
const SECTION_DRUMS = ['calm', 'driving', 'driving', 'loud', 'calm', 'driving', 'loud', 'loud'];

function makeSong([title, tonic, tempo], songIndex) {
    const random = seededRandom(1000 + songIndex * 7919);
    const guitarBars = [];
    const bassBars = [];
    const drumBars = [];
    SECTIONS.forEach((section, sectionIndex) => {
        // Each section has 2 to 4 different riff bars, repeated in a pattern, so repeats can be left out.
        const riffCount = 2 + Math.floor(random() * 3);
        // The solo sits higher on the neck than the riffs.
        const isSolo = SECTIONS[sectionIndex] === 'Solo';
        const lowDegree = isSolo ? 3 : 0;
        const degreeRange = isSolo ? 7 : 9;
        const riffs = Array.from({ length: riffCount }, () => makeRiffBar(random, tonic, lowDegree, degreeRange));
        const bassRiffs = Array.from({ length: riffCount }, () => makeBassBar(random, tonic, sectionIndex));
        for (let bar = 0; bar < BARS_PER_SECTION; bar++) {
            const riffIndex = bar % riffCount;
            // Bar settings such as the section come before the duration (":8"), so every bar names its duration.
            const marker = bar === 0 ? `\\section "${section}" ` : '';
            guitarBars.push(`${marker}:8 ${riffs[riffIndex]}`);
            bassBars.push(bassRiffs[riffIndex]);
            drumBars.push(DRUM_BARS[SECTION_DRUMS[sectionIndex]]);
        }
    });
    return [
        `\\title "${title}" \\tempo ${tempo} .`,
        `\\track "Lead Guitar" \\instrument 29 ${guitarBars.join(' | ')} |`,
        `\\track "Bass" \\instrument 33 \\tuning G2 D2 A1 E1 :8 ${bassBars.join(' | ')} |`,
        `\\track "Drums" \\instrument percussion :8 ${drumBars.join(' | ')} |`,
    ].join('\n');
}

mkdirSync(outputFolder, { recursive: true });
SONGS.forEach((song, index) => {
    writeFileSync(join(outputFolder, `${song[0]}.atex`), makeSong(song, index) + '\n');
});
console.log(`wrote ${SONGS.length} songs to ${outputFolder}`);

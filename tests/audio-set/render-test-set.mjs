// Renders the mix.mid of every case of the audio test set to sound with FluidSynth: a 44.1 kHz stereo mix.wav next to it.
// One case (FLAC_CASE) is also written as mix.flac, so the add-on's FLAC reading can be checked on a real FLAC file.
// Ported from research/audio/render-test-set.mjs.
// Usage: node render-test-set.mjs <cases folder> <fluidsynth.exe> <sound bank .sf2>
import { execFileSync } from 'node:child_process';
import { existsSync, readdirSync } from 'node:fs';
import { join } from 'node:path';

const [casesFolder, fluidsynth, soundBank] = process.argv.slice(2);
if (!casesFolder || !fluidsynth || !soundBank) {
    console.error('Usage: node render-test-set.mjs <cases folder> <fluidsynth.exe> <sound bank .sf2>');
    process.exit(1);
}

const SAMPLE_RATE = '44100';
const GAIN = '0.5'; // FluidSynth's default 0.2 is quiet; 0.5 keeps full mixes below clipping.
const FLAC_CASE = 'mono-clean';

function render(midiPath, audioPath, fileType) {
    // -n no MIDI input, -i no shell, -q quiet, -F render to file (faster than real time), -T the file type.
    const options = ['-ni', '-q', '-g', GAIN, '-r', SAMPLE_RATE, '-T', fileType, '-F', audioPath];
    execFileSync(fluidsynth, [...options, soundBank, midiPath], { stdio: 'inherit' });
}

const caseNames = readdirSync(casesFolder).filter((name) => existsSync(join(casesFolder, name, 'mix.mid')));
for (const caseName of caseNames) {
    const midiPath = join(casesFolder, caseName, 'mix.mid');
    render(midiPath, join(casesFolder, caseName, 'mix.wav'), 'wav');
    if (caseName === FLAC_CASE) render(midiPath, join(casesFolder, caseName, 'mix.flac'), 'flac');
}
console.log(`rendered ${caseNames.length} cases`);

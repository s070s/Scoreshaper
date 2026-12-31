// Renders every MIDI file of the audio test set to sound with FluidSynth (44.1 kHz stereo WAV next to each MIDI file).
// Usage: node render-test-set.mjs <cases folder> <fluidsynth.exe> <sound bank .sf2>
import { execFileSync } from 'node:child_process';
import { readdirSync } from 'node:fs';
import { join } from 'node:path';

const [casesFolder, fluidsynth, soundBank] = process.argv.slice(2);
if (!casesFolder || !fluidsynth || !soundBank) {
    console.error('Usage: node render-test-set.mjs <cases folder> <fluidsynth.exe> <sound bank .sf2>');
    process.exit(1);
}

const SAMPLE_RATE = '44100';
const GAIN = '0.5'; // FluidSynth's default 0.2 is quiet; 0.5 keeps full mixes below clipping.

const midiFiles = readdirSync(casesFolder, { recursive: true }).map(String).filter((path) => path.endsWith('.mid'));
for (const relativePath of midiFiles) {
    const midiPath = join(casesFolder, relativePath);
    const wavPath = midiPath.replace(/\.mid$/, '.wav');
    // -n no MIDI input, -i no shell, -q quiet, -F render to file (faster than real time).
    execFileSync(fluidsynth, ['-ni', '-q', '-g', GAIN, '-r', SAMPLE_RATE, '-F', wavPath, soundBank, midiPath], { stdio: 'inherit' });
}
console.log(`rendered ${midiFiles.length} files`);

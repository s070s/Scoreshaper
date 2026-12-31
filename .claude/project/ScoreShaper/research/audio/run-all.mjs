// Runs every transcription method on every case of the audio test set, one after another (one CPU-heavy job).
// Usage: node run-all.mjs <cases folder> <predictions folder> <python.exe> [case names...]
// Environment: TORCH_HOME (model cache) and SS_AUDIO_WORK (Demucs stems) point into the temp folder.
import { execFileSync } from 'node:child_process';
import { existsSync, readdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const [casesFolder, predictionsFolder, python, ...onlyCases] = process.argv.slice(2);
if (!casesFolder || !predictionsFolder || !python) {
    console.error('Usage: node run-all.mjs <cases folder> <predictions folder> <python.exe> [case names...]');
    process.exit(1);
}
const probe = join(dirname(fileURLToPath(import.meta.url)), 'transcribe.py');

const SINGLE_LINES = ['mono-clean', 'mono-distorted', 'fast-run', 'bends-slides', 'sung-lead', 'bass-line'];
const EVERY_CASE = ['whole-basicpitch', 'raw-whole-basicpitch', 'stems-basicpitch', 'second-cqt', 'tempo-beatthis', 'tempo-librosa'];

function methodsFor(caseName) {
    if (caseName === 'drums') return ['drums-bands-whole', 'drums-bands-stem', 'tempo-beatthis', 'tempo-librosa'];
    const methods = [...EVERY_CASE];
    if (SINGLE_LINES.includes(caseName)) methods.push('mono-pyin', 'mono-pesto');
    if (caseName.startsWith('test-track-')) methods.push('truestems-basicpitch', 'drums-bands-whole', 'drums-bands-stem');
    return methods;
}

const cases = readdirSync(casesFolder).filter((name) => existsSync(join(casesFolder, name, 'mix.wav')));
for (const caseName of cases.filter((name) => onlyCases.length === 0 || onlyCases.includes(name))) {
    for (const method of methodsFor(caseName)) {
        const output = join(predictionsFolder, caseName, `${method}.json`);
        if (existsSync(output)) continue; // a stopped run goes on where it stopped
        execFileSync(python, [probe, method, join(casesFolder, caseName), output], { stdio: 'inherit' });
    }
}

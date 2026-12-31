// Prints the measurement tables of AUDIO-RESEARCH.md (Markdown) from the results of evaluate.mjs.
// Usage: node make-tables.mjs <results.json>
import { readFileSync } from 'node:fs';

const resultsPath = process.argv[2];
if (!resultsPath) {
    console.error('Usage: node make-tables.mjs <results.json>');
    process.exit(1);
}
const results = JSON.parse(readFileSync(resultsPath, 'utf8'));
const percent = (value) => (value === undefined ? '' : `${Math.round(value * 100)}`);
const cell = (score) => {
    if (!score) return '-';
    if (score.right === 0) return `no drums; ${score.found} false hits`;
    return `${percent(score.precision)} / ${percent(score.recall)}`;
};

const PITCHED_METHODS = ['whole-basicpitch', 'raw-whole-basicpitch', 'stems-basicpitch', 'truestems-basicpitch', 'mono-pyin', 'mono-pesto', 'second-cqt'];
console.log('Pitched notes, precision / recall in % (start within 50 ms, same pitch):\n');
console.log(`| Case | ${PITCHED_METHODS.join(' | ')} |`);
console.log(`|---|${PITCHED_METHODS.map(() => '---').join('|')}|`);
for (const [caseName, caseResult] of Object.entries(results)) {
    if (caseName === 'drums') continue;
    console.log(`| ${caseName} | ${PITCHED_METHODS.map((method) => cell(caseResult.methods[method]?.pitched)).join(' | ')} |`);
}

const DRUM_METHODS = ['drums-bands-whole', 'drums-bands-stem', 'stems-basicpitch', 'truestems-basicpitch'];
console.log('\nDrum hits, precision / recall in % (start within 50 ms, same drum piece):\n');
console.log(`| Case | ${DRUM_METHODS.join(' | ')} |`);
console.log(`|---|${DRUM_METHODS.map(() => '---').join('|')}|`);
for (const [caseName, caseResult] of Object.entries(results)) {
    if (!DRUM_METHODS.some((method) => caseResult.methods[method]?.drums)) continue;
    console.log(`| ${caseName} | ${DRUM_METHODS.map((method) => cell(caseResult.methods[method]?.drums)).join(' | ')} |`);
}

console.log('\nTempo found (right within 4 %; "x2" or "/2" = double or half) and key from the found notes:\n');
console.log('| Case | Right tempo | beat_this | librosa | Key from Basic Pitch notes | Key from pYIN notes |');
console.log('|---|---|---|---|---|---|');
const NOTE_NAMES = ['C', 'C#', 'D', 'Eb', 'E', 'F', 'F#', 'G', 'Ab', 'A', 'Bb', 'B'];
for (const [caseName, caseResult] of Object.entries(results)) {
    const tempo = (method) => {
        const found = caseResult.methods[method]?.tempo;
        if (!found) return '-';
        const mark = found.right ? 'right' : found.halfOrDouble ? 'half/double' : 'wrong';
        return `${found.found.toFixed(1)} (${mark})`;
    };
    const keyText = (method) => {
        const key = caseResult.methods[method]?.key;
        return key ? `${NOTE_NAMES[key.found.tonic]} ${key.found.mode} (${key.right ? 'right' : 'wrong'})` : '-';
    };
    console.log(`| ${caseName} | ${caseResult.rightBpm ?? ''} | ${tempo('tempo-beatthis')} | ${tempo('tempo-librosa')} | ${keyText('whole-basicpitch')} | ${keyText('mono-pyin')} |`);
}

console.log('\nCross-check (whole audio, Demucs stems, second way): sure notes and how many of them are right:\n');
console.log('| Case | Second way | Notes found | Sure | Sure and right (%) | Unsure (% of found) | Right notes covered by sure (%) |');
console.log('|---|---|---|---|---|---|---|');
for (const [caseName, caseResult] of Object.entries(results)) {
    for (const [label, check] of [['stage 1: pYIN + spectrum only', caseResult.crossCheckStage1], ['stage 2 without Demucs: Basic Pitch + pYIN (single lines) + spectrum', caseResult.crossCheckStage2], ['none (two ways)', caseResult.crossCheckTwoWays], ['spectrum', caseResult.crossCheck], ['pYIN', caseResult.crossCheckPyin]]) {
        if (!check) continue;
        console.log(`| ${caseName} | ${label} | ${check.found} | ${check.sure} | ${percent(check.surePrecision)} | ${percent(check.unsureShare)} | ${percent(check.rightNotesCoveredBySure)} |`);
    }
}

console.log('\nTime (s) and peak memory (MB) per method, 4 threads:\n');
const ALL_METHODS = [...new Set(Object.values(results).flatMap((caseResult) => Object.keys(caseResult.methods)))].sort();
console.log(`| Case | ${ALL_METHODS.join(' | ')} |`);
console.log(`|---|${ALL_METHODS.map(() => '---').join('|')}|`);
for (const [caseName, caseResult] of Object.entries(results)) {
    const timeCell = (method) => {
        const found = caseResult.methods[method];
        return found && found.seconds !== undefined ? `${Math.round(found.seconds)} s, ${found.peakMB} MB` : '-';
    };
    console.log(`| ${caseName} | ${ALL_METHODS.map(timeCell).join(' | ')} |`);
}

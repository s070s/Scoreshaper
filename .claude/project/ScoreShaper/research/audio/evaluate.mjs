// Scores transcriptions against the known right answers of the audio test set, and does the cross-check.
// Usage: node evaluate.mjs <cases folder> <predictions folder> <results.json>
//   Predictions: <predictions folder>/<case>/<method>.json = { notes: [{ pitch, start, end, isDrum? }], bpm?, key? }
//   The cross-check uses whole-basicpitch, stems-basicpitch and second-cqt (and mono-pyin on single lines).
import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

export const ONSET_TOLERANCE = 0.05; // seconds (FR-004)
const TEMPO_TOLERANCE = 0.04; // 4%

// Drum pieces by General MIDI drum pitch; a hit counts when the piece and the time match.
const DRUM_PIECES = {
    kick: [35, 36],
    snare: [37, 38, 39, 40],
    hihat: [42, 44, 46],
    tom: [41, 43, 45, 47, 48, 50],
    cymbal: [49, 51, 52, 53, 55, 57, 59],
};

export function drumPiece(pitch) {
    for (const [piece, pitches] of Object.entries(DRUM_PIECES)) if (pitches.includes(pitch)) return piece;
    return 'other';
}

/**
 * Matches found notes to right notes one to one: same pitch (or drum piece), start within the tolerance,
 * closest start first. Returns the number of matches and the matched pairs.
 */
export function matchNotes(truthNotes, foundNotes, sameSound) {
    const candidates = [];
    foundNotes.forEach((found, foundIndex) => {
        truthNotes.forEach((truth, truthIndex) => {
            const distance = Math.abs(found.start - truth.start);
            if (distance <= ONSET_TOLERANCE && sameSound(truth, found)) candidates.push({ foundIndex, truthIndex, distance });
        });
    });
    candidates.sort((a, b) => a.distance - b.distance);
    const usedFound = new Set();
    const usedTruth = new Set();
    const pairs = [];
    for (const candidate of candidates) {
        if (usedFound.has(candidate.foundIndex) || usedTruth.has(candidate.truthIndex)) continue;
        usedFound.add(candidate.foundIndex);
        usedTruth.add(candidate.truthIndex);
        pairs.push(candidate);
    }
    return pairs;
}

const samePitch = (truth, found) => truth.pitch === found.pitch;
const samePiece = (truth, found) => drumPiece(truth.pitch) === drumPiece(found.pitch);

function score(truthNotes, foundNotes, sameSound) {
    const matched = matchNotes(truthNotes, foundNotes, sameSound).length;
    const precision = foundNotes.length === 0 ? 0 : matched / foundNotes.length;
    const recall = truthNotes.length === 0 ? 0 : matched / truthNotes.length;
    const f1 = precision + recall === 0 ? 0 : (2 * precision * recall) / (precision + recall);
    return { right: truthNotes.length, found: foundNotes.length, matched, precision, recall, f1 };
}

/** The major key with the same signature: A minor and C major both give 0 (C). */
function keySignature(key) {
    const RELATIVE_MAJOR_STEP = 3;
    return key.mode === 'minor' ? (key.tonic + RELATIVE_MAJOR_STEP) % 12 : key.tonic;
}

/** Pitched and drum scores of one transcription, plus tempo and key right or wrong when it gave them. */
export function evaluate(truth, prediction) {
    const pitchedTruth = truth.notes.filter((note) => !note.isDrum);
    const drumTruth = truth.notes.filter((note) => note.isDrum);
    const pitchedFound = prediction.notes.filter((note) => !note.isDrum);
    const drumFound = prediction.notes.filter((note) => note.isDrum);
    const result = {};
    if (pitchedFound.length > 0 || prediction.pitched === true) result.pitched = score(pitchedTruth, pitchedFound, samePitch);
    if (drumFound.length > 0 || prediction.drums === true) result.drums = score(drumTruth, drumFound, samePiece);
    if (prediction.bpm) {
        const error = Math.abs(prediction.bpm - truth.bpm) / truth.bpm;
        const halfOrDouble = [truth.bpm / 2, truth.bpm * 2].some((bpm) => Math.abs(prediction.bpm - bpm) / bpm <= TEMPO_TOLERANCE);
        result.tempo = { found: prediction.bpm, right: error <= TEMPO_TOLERANCE, halfOrDouble };
    }
    if (prediction.key) {
        // Same key signature counts as right: ScoreShaper treats a major key and its relative minor as one (C/Am).
        result.key = { found: prediction.key, right: keySignature(prediction.key) === keySignature(truth.key) };
    }
    return result;
}

/**
 * Cross-check (owner 6a): a note found by all three ways (same pitch, start within the tolerance) is "sure".
 * Reports how many sure notes are right and how many found notes stay unsure.
 */
export function crossCheck(truth, whole, stems, second) {
    const pitched = (prediction) => prediction.notes.filter((note) => !note.isDrum);
    const base = pitched(whole);
    const agreeStems = new Set(matchNotes(base, pitched(stems), samePitch).map((pair) => pair.truthIndex));
    const agreeSecond = new Set(matchNotes(base, pitched(second), samePitch).map((pair) => pair.truthIndex));
    const sure = base.filter((_, index) => agreeStems.has(index) && agreeSecond.has(index));
    const unsure = base.filter((_, index) => !(agreeStems.has(index) && agreeSecond.has(index)));
    const truthNotes = truth.notes.filter((note) => !note.isDrum);
    const sureRight = matchNotes(truthNotes, sure, samePitch).length;
    const unsureRight = matchNotes(truthNotes, unsure, samePitch).length;
    return {
        found: base.length,
        sure: sure.length,
        sureRight,
        surePrecision: sure.length === 0 ? 0 : sureRight / sure.length,
        unsure: unsure.length,
        unsureShare: base.length === 0 ? 0 : unsure.length / base.length,
        unsureRight,
        rightNotesCoveredBySure: truthNotes.length === 0 ? 0 : sureRight / truthNotes.length,
    };
}

function readJson(path) {
    return JSON.parse(readFileSync(path, 'utf8'));
}

function main() {
    const [casesFolder, predictionsFolder, resultsPath] = process.argv.slice(2);
    if (!casesFolder || !predictionsFolder || !resultsPath) {
        console.error('Usage: node evaluate.mjs <cases folder> <predictions folder> <results.json>');
        process.exit(1);
    }
    const results = {};
    for (const caseName of readdirSync(casesFolder).sort()) {
        const truthPath = join(casesFolder, caseName, 'truth.json');
        const caseFolder = join(predictionsFolder, caseName);
        if (!existsSync(truthPath) || !existsSync(caseFolder)) continue;
        const truth = readJson(truthPath);
        const predictions = {};
        for (const file of readdirSync(caseFolder).filter((name) => name.endsWith('.json'))) {
            predictions[file.replace(/\.json$/, '')] = readJson(join(caseFolder, file));
        }
        const caseResult = { kind: truth.kind, rightBpm: truth.bpm, methods: {} };
        for (const [method, prediction] of Object.entries(predictions)) {
            caseResult.methods[method] = { ...evaluate(truth, prediction), seconds: prediction.seconds, peakMB: prediction.peakMB };
        }
        const [whole, stems] = [predictions['whole-basicpitch'], predictions['stems-basicpitch']];
        // The second way: the spectrum method everywhere; on single lines also pYIN, a stronger second model.
        if (whole && stems && predictions['second-cqt']) caseResult.crossCheck = crossCheck(truth, whole, stems, predictions['second-cqt']);
        // Two ways only (whole audio and stems agree), for comparison.
        if (whole && stems) caseResult.crossCheckTwoWays = crossCheck(truth, whole, stems, stems);
        // Stage 2 that may be shipped (no Demucs): Basic Pitch on the whole audio, pYIN on single lines, spectrum method.
        if (whole && predictions['second-cqt']) {
            const middle = predictions['mono-pyin'] ?? predictions['second-cqt'];
            caseResult.crossCheckStage2 = crossCheck(truth, whole, middle, predictions['second-cqt']);
        }
        // Stage 1 (no trained model): pYIN and the spectrum method must agree.
        if (predictions['mono-pyin'] && predictions['second-cqt']) {
            caseResult.crossCheckStage1 = crossCheck(truth, predictions['mono-pyin'], predictions['second-cqt'], predictions['second-cqt']);
        }
        if (whole && stems && predictions['mono-pyin']) caseResult.crossCheckPyin = crossCheck(truth, whole, stems, predictions['mono-pyin']);
        results[caseName] = caseResult;
    }
    writeFileSync(resultsPath, JSON.stringify(results, null, 1) + '\n');
    for (const [caseName, caseResult] of Object.entries(results)) {
        for (const [method, result] of Object.entries(caseResult.methods)) {
            const part = (name) => (result[name] ? `${name} P ${result[name].precision.toFixed(2)} R ${result[name].recall.toFixed(2)}` : '');
            console.log(`${caseName.padEnd(18)} ${method.padEnd(26)} ${part('pitched')} ${part('drums')}`.trimEnd());
        }
    }
}

if (import.meta.url === `file:///${process.argv[1].replace(/\\/g, '/')}`) main();

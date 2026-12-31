// Refuses Audio 2 work until the owner's go is written down (task SS-AU2-GO).
// The go sentence must stand, word for word, in both HANDOFF.md and SPEC.md section 6.
// Usage: node check-au2-go.mjs [folder holding HANDOFF.md and SPEC.md]   (default: the ScoreShaper folder)
// Exit 0 = the go is there; exit 1 = it is missing, so no SS-AU2 build task may start.
import { readFileSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const GO_SENTENCE =
  'Audio 2 go (owner, 2026-12-20): the owner accepts the training-music doubt of Basic Pitch and beat_this ' +
  '(their licences allow selling, but part of their training music was research-only or copyrighted), ' +
  'so Audio 2 may be built and shipped.';

const folder = process.argv[2] ?? join(dirname(fileURLToPath(import.meta.url)), '..');

function readOrEmpty(path) {
  try {
    return readFileSync(path, 'utf8');
  } catch {
    return '';
  }
}

function specSectionSix(text) {
  const start = text.indexOf('## 6.');
  if (start < 0) return '';
  const end = text.indexOf('\n## 7.', start);
  return end < 0 ? text.slice(start) : text.slice(start, end);
}

const missing = [];
if (!readOrEmpty(join(folder, 'HANDOFF.md')).includes(GO_SENTENCE)) missing.push('HANDOFF.md');
if (!specSectionSix(readOrEmpty(join(folder, 'SPEC.md'))).includes(GO_SENTENCE)) missing.push('SPEC.md section 6');

if (missing.length > 0) {
  console.error(`No Audio 2 go: the owner's sentence is missing from ${missing.join(' and ')}. Do not start an SS-AU2 build task.`);
  process.exit(1);
}
console.log('Audio 2 go found in HANDOFF.md and SPEC.md section 6.');

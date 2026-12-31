// Builds docs/research/EDITOR-FEATURES.md from the reading notes (SS-EDITOR-RESEARCH).
// Usage: node make-features.mjs <notes folder> <intro.md> <output.md>
// The notes folder holds: notes.jsonl (every feature note, numbered "n"), pages-*.tsv (every page read), merged-*.jsonl
// (the checklist) and verdict-changes.json (verdicts changed by hand after the merge).
import { readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const AREA_ORDER = [
  'files', 'score-setup', 'tracks', 'note-entry', 'editing', 'rhythm', 'bars-meter-key', 'repeats-structure', 'voices',
  'guitar-techniques', 'expression', 'drums', 'text-lyrics-chords', 'layout-print-style', 'playback-sound', 'midi-audio-io',
  'tools', 'view-ui', 'customization', 'accessibility', 'online-account', 'install-support',
];
const AREA_TITLES = {
  'files': 'Files', 'score-setup': 'Score setup', 'tracks': 'Tracks, instruments and tunings', 'note-entry': 'Note entry',
  'editing': 'Editing', 'rhythm': 'Rhythm', 'bars-meter-key': 'Bars, time, key and tempo', 'repeats-structure': 'Repeats and song structure',
  'voices': 'Voices', 'guitar-techniques': 'Guitar techniques', 'expression': 'Expression', 'drums': 'Drums',
  'text-lyrics-chords': 'Text, lyrics and chords', 'layout-print-style': 'Layout, print and style', 'playback-sound': 'Playback and sound',
  'midi-audio-io': 'MIDI and audio in and out', 'tools': 'Tools', 'view-ui': 'View and navigation', 'customization': 'Customization',
  'accessibility': 'Accessibility', 'online-account': 'Online and accounts', 'install-support': 'Install and support',
};
// The owner merged the first 8 stages into these 4 on 2026-12-06 (notes rewritten: 2-4 -> 2, 5-6 -> 3, 7-8 -> 4).
const VERDICTS = ['stage 1', 'stage 2', 'stage 3', 'stage 4', 'built', 'not planned'];
// Column titles in the stage table; a verdict without an entry shows its own name.
const VERDICT_TITLES = { built: 'built by 2.2.0' };

function fail(message) {
  console.error(`make-features: ${message}`);
  process.exit(1);
}

function normalUrl(url) {
  return url.trim().replace(/\.md$/, '').replace(/\/$/, '');
}

function readJsonLines(path) {
  return readFileSync(path, 'utf8').split('\n').filter((line) => line.trim() !== '').map((line) => JSON.parse(line));
}

// Markdown table cells must not contain a pipe or a line break.
function cell(text) {
  return String(text ?? '').replace(/\|/g, '/').replace(/\s+/g, ' ').trim();
}

function links(urls) {
  return urls.map((url, index) => `[${index + 1}](${normalUrl(url)})`).join(' ');
}

function readPages(folder) {
  const pages = [];
  for (const name of readdirSync(folder).filter((file) => file.startsWith('pages-') && file.endsWith('.tsv')).sort()) {
    for (const line of readFileSync(join(folder, name), 'utf8').split('\n')) {
      if (line.trim() === '') {
        continue;
      }

      const [url, title, count, note] = line.replace(/\r$/, '').split('\t');
      pages.push({ url: normalUrl(url), title, notes: Number(count), note: note ?? '' });
    }
  }

  return pages;
}

function check(notes, merged, pages) {
  const owner = new Map();
  for (const feature of merged) {
    if (!VERDICTS.includes(feature.verdict)) {
      fail(`${feature.id}: unknown verdict "${feature.verdict}"`);
    }

    if (!AREA_ORDER.includes(feature.area)) {
      fail(`${feature.id}: unknown area "${feature.area}"`);
    }

    for (const number of feature.sources) {
      if (owner.has(number)) {
        fail(`note ${number} is in both ${owner.get(number)} and ${feature.id}`);
      }

      owner.set(number, feature.id);
    }
  }

  const missing = notes.filter((note) => !owner.has(note.n)).map((note) => note.n);
  if (missing.length > 0) {
    fail(`notes in no checklist feature: ${missing.join(', ')}`);
  }

  const ids = new Set();
  for (const feature of merged) {
    if (ids.has(feature.id)) {
      fail(`id ${feature.id} used twice`);
    }

    ids.add(feature.id);
  }

  const pageUrls = new Set(pages.map((page) => page.url));
  const unknown = [...new Set(notes.map((note) => normalUrl(note.url)))].filter((url) => !pageUrls.has(url));
  if (unknown.length > 0) {
    fail(`notes from pages missing in the page lists: ${unknown.join(', ')}`);
  }
}

// Verdicts changed by hand after the merge: { "<id>": ["<verdict>", "<reason>"] }.
function applyVerdictChanges(merged, path) {
  const changes = JSON.parse(readFileSync(path, 'utf8'));
  for (const [id, [verdict, reason]] of Object.entries(changes)) {
    const feature = merged.find((candidate) => candidate.id === id);
    if (!feature) {
      fail(`verdict change for unknown feature ${id}`);
    }

    feature.verdict = verdict;
    feature.reason = `${reason} (changed after review)`;
  }
}

function coverageTable(pages, manualHost, featuresByUrl) {
  const rows = pages.filter((page) => page.url.includes(manualHost));
  const lines = ['| Page | Notes taken | Checklist features | Remark |', '|---|---:|---:|---|'];
  for (const page of rows) {
    const features = featuresByUrl.get(page.url)?.size ?? 0;
    lines.push(`| [${cell(page.title)}](${page.url}) | ${page.notes} | ${features} | ${cell(page.note)} |`);
  }

  return { text: lines.join('\n'), count: rows.length };
}

function checklist(merged) {
  const parts = [];
  for (const area of AREA_ORDER) {
    const features = merged.filter((feature) => feature.area === area).sort((first, second) => first.id.localeCompare(second.id));
    if (features.length === 0) {
      continue;
    }

    parts.push(`### ${AREA_TITLES[area]} (${features.length})\n`);
    parts.push('| ID | Feature | MuseScore | Guitar Pro | In | ScoreShaper today | Verdict | Why |');
    parts.push('|---|---|---|---|---|---|---|---|');
    for (const feature of features) {
      const where = feature.ms.length > 0 && feature.gp.length > 0 ? 'both' : feature.ms.length > 0 ? 'MS' : 'GP';
      parts.push(`| ${feature.id} | ${cell(feature.feature)} | ${links(feature.ms)} | ${links(feature.gp)} | ${where} | ${cell(feature.scoreshaper)} | ${feature.verdict} | ${cell(feature.reason)} |`);
    }

    parts.push('');
  }

  return parts.join('\n');
}

// Says how many features earlier versions already built (they left their stage; the proof is in the Why column).
function builtNote(merged) {
  const count = merged.filter((feature) => feature.verdict === 'built').length;
  return `2026-12-11: ${count} features that versions 2.1.0 and 2.2.0 already built (score tools, panes, play bar, track strip) left their stage; `
    + 'their verdict is now "built", with the evidence in the Why column. Partly built features stay in their stage.';
}

function stageTable(merged) {
  const lines = ['| Area | ' + VERDICTS.map((verdict) => VERDICT_TITLES[verdict] ?? verdict).join(' | ') + ' | All |', '|---|' + VERDICTS.map(() => '---:').join('|') + '|---:|'];
  const total = VERDICTS.map(() => 0);
  for (const area of AREA_ORDER) {
    const counts = VERDICTS.map((verdict) => merged.filter((feature) => feature.area === area && feature.verdict === verdict).length);
    counts.forEach((count, index) => { total[index] += count; });
    lines.push(`| ${AREA_TITLES[area]} | ${counts.join(' | ')} | ${counts.reduce((sum, count) => sum + count, 0)} |`);
  }

  lines.push(`| **All** | ${total.map((count) => `**${count}**`).join(' | ')} | **${merged.length}** |`);
  return lines.join('\n');
}

function main() {
  const [folder, introPath, outputPath] = process.argv.slice(2);
  if (!outputPath) {
    fail('usage: node make-features.mjs <notes folder> <intro.md> <output.md>');
  }

  const notes = readJsonLines(join(folder, 'notes.jsonl'));
  const merged = readdirSync(folder).filter((file) => file.startsWith('merged-') && file.endsWith('.jsonl')).sort()
    .flatMap((file) => readJsonLines(join(folder, file)));
  const pages = readPages(folder);
  applyVerdictChanges(merged, join(folder, 'verdict-changes.json'));
  check(notes, merged, pages);

  const featuresByUrl = new Map();
  for (const feature of merged) {
    for (const url of [...feature.ms, ...feature.gp].map(normalUrl)) {
      if (!featuresByUrl.has(url)) {
        featuresByUrl.set(url, new Set());
      }

      featuresByUrl.get(url).add(feature.id);
    }
  }

  const museScore = coverageTable(pages, 'handbook.musescore.org', featuresByUrl);
  const guitarPro = coverageTable(pages, 'guitar-pro.com', featuresByUrl);
  const both = merged.filter((feature) => feature.ms.length > 0 && feature.gp.length > 0).length;
  const summary = `${merged.length} checklist features from ${notes.length} notes on ${pages.length} pages `
    + `(MuseScore ${museScore.count}, Guitar Pro ${guitarPro.count}); ${both} features are in both programs.`;

  const document = [
    readFileSync(introPath, 'utf8').trimEnd(),
    '',
    '## 3. Stages at a glance',
    '',
    summary,
    builtNote(merged),
    '',
    stageTable(merged),
    '',
    '## 4. Checklist',
    '',
    '"In": which program has it (MS = MuseScore Studio, GP = Guitar Pro 8). Links go to the manual pages the feature was taken from.',
    '',
    checklist(merged),
    '## 5. Coverage of the manuals',
    '',
    '"Notes taken" counts the reading notes from a page before doubles were merged; "Checklist features" counts the merged features that cite the page. A 0 has its reason in "Remark".',
    '',
    `### MuseScore Studio handbook (${museScore.count} pages)`,
    '',
    museScore.text,
    '',
    `### Guitar Pro 8 user guide (${guitarPro.count} pages)`,
    '',
    guitarPro.text,
    '',
  ].join('\n');
  writeFileSync(outputPath, document, 'utf8');
  console.log(summary);
}

main();

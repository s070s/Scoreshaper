'use strict';
// PreToolUse for Edit, MultiEdit, Write and NotebookEdit (a client with other edit tools has its plugin map
// their arguments to file_path, old_string, new_string and content): blocks lockfiles, secret files,
// generated files, check-silencing code, files in another agent client's folders (client.json foreignRoots) and the
// installed guards (<config dir>/hooks/, client.json guardFiles).
const fs = require('fs');
const os = require('os');
const path = require('path');

const HOOK = 'pre-edit-write';
const lib = require('./boot').loadLib(HOOK, 'refuse');
const foreign = lib.foreign;
const LOCKFILES = new Set(['package-lock.json', 'npm-shrinkwrap.json', 'pnpm-lock.yaml', 'yarn.lock', 'bun.lock',
  'bun.lockb', 'uv.lock', 'poetry.lock', 'pipfile.lock', 'cargo.lock', 'composer.lock', 'gemfile.lock', 'go.sum',
  'packages.lock.json', 'flake.lock', 'deno.lock', 'pdm.lock', 'pixi.lock', 'pubspec.lock', 'podfile.lock', 'mix.lock', 'paket.lock',
  'gradle.lockfile']);
// coverage and obj are git-ignored where a project generates them (isGitIgnored below), and are real source folders elsewhere
const GENERATED_SEGMENTS = new Set(['node_modules', '.next']);
const GENERATED_NAME = /\.g\.cs$|\.Designer\.cs$|\.generated\.|\.min\.(js|css)$/i;
// only on a comment line: a doc that mentions generated output in prose is no generated file. The phrase must speak of
// this file: "do not edit the/any/files ..." or "this <other thing>" and "auto-generated header/comment/marker" speak of others.
const MARKER_PHRASE = String.raw`(auto-generated(?![ \t]+(header|comment|marker)s?\b)|@generated|do not edit`
  + String.raw`(?![ \t]+(the|any|files|these)\b)(?![ \t]+this[ \t]+(?!(file|directly|manually)\b|by hand\W*$)\S))`;
const GENERATED_MARKER = new RegExp(String.raw`^\s*(\/\/|#|\/\*|\*|<!--|--|;|'|"""|''')[^\n]*${MARKER_PHRASE}`, 'im');
// in Markdown # and * are headings and list items: only an HTML comment is a comment there
const MARKDOWN_MARKER = new RegExp(String.raw`^\s*<!--[^\n]*${MARKER_PHRASE}`, 'im');
const MARKDOWN_EXTENSIONS = new Set(['.md', '.mdx', '.markdown']);
// how much of the marker line a refusal quotes
const MARKER_QUOTE_CHARS = 80;
// the marker is looked for in the first lines, read in chunks of this size up to the maximum
const MARKER_CHUNK_BYTES = 64 * 1024;
const MARKER_READ_MAX_BYTES = 1024 * 1024;
const LINE_FEED = 0x0a;
// whole-file silencing check: a larger file is checked by its changed texts only
const WHOLE_FILE_CHECK_MAX_BYTES = 16 * 1024 * 1024;

function escapeRegExp(text) {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

// the client's local instruction file (client.json localInstructionFile) is git-ignored on purpose
const IGNORED_BUT_EDITABLE = new RegExp(`^(${escapeRegExp(lib.client.localInstructionFile)}|settings\\.local\\.json)$|\\.local\\.`, 'i');

// A git-ignored file the agent may still edit: the ones above, and the dev-server config <settings folder>/launch.json
// (the rules point the agent at it, and a project may ignore its whole settings folder).
function isIgnoredButEditable(filePath, name) {
  if (IGNORED_BUT_EDITABLE.test(name)) return true;
  const folder = foreign.projectSettingsFolder();
  const parent = path.basename(path.dirname(filePath));
  return folder !== null && name.toLowerCase() === 'launch.json' && parent.toLowerCase() === folder.toLowerCase();
}

const CODE_EXTENSIONS = new Set(['.js', '.jsx', '.ts', '.tsx', '.mjs', '.cjs', '.vue', '.svelte', '.py', '.cs', '.rs', '.go', '.java', '.kt',
  '.ipynb', '.mts', '.cts']);
// A marker inside a comment. The marker comes first and the comment start is looked for behind it: a pattern that
// starts at the comment would scan the rest of a long line again from every comment start in it (one line of URLs).
const inComment = (marker, starts = String.raw`\/\/|\/\*|#`) => new RegExp(`${marker}(?<=(?:${starts})[^\\n]*?${marker})`);
// Counted per pattern, so that swapping one silencer for another is still an addition.
// .skip counts when unconditional: skip(), skip(true, ...), a title string first, or a title then a function
// (anything but a string). Playwright's conditional skip(condition, 'reason') stays allowed.
const SILENCING_PATTERNS = [
  inComment('@ts-ignore'),
  inComment('@ts-nocheck'),
  inComment('eslint-disable', String.raw`\/\/|\/\*|#|<!--`),
  // with modifiers before and after (it.concurrent.only, it.only.each`table`)
  /\b(it|test|describe|suite|context)(\.\w+)*\.only(\.\w+)*\s*[(`]/,
  /\b(it|test|describe|suite|context)(\.\w+)*\.skip\.each\s*[(`]/,
  /\b(it|test|describe|suite|context)\.skip\(\s*(\)|['"`]|true\b|[\w$.]+\s*,\s*[\w$(])/,
  /\bx(it|describe|test)\(/,
  // a focused test by its short name, with a title: model.fit(x, y) and def fit(self) are none
  /(?<![\w$.])f(it|describe)\(\s*['"`]/,
  // JS/TS: more silencers and Playwright's fixme
  inComment('@ts-expect-error'),
  inComment('biome-ignore', String.raw`\/\/|\/\*`),
  /\b(it|test)\.fixme\(/,
  // Python: comment pragmas and test-skipping decorators
  /#\s*noqa\b/,
  /#\s*type:\s*ignore\b/,
  /#\s*pylint:\s*disable\b/,
  /#\s*(ruff|flake8):\s*noqa\b/,
  /#\s*mypy:\s*ignore-errors\b/,
  /#\s*pyright:\s*ignore\b/,
  /\bpytest\.mark\.skip(if)?\b/,
  /@unittest\.skip(If|Unless)?\b/,
  // skips a whole module; inside an if it is the usual conditional skip, which stays allowed
  /\bpytest\.skip\([^)\n]*\ballow_module_level\s*=\s*True\b/,
  // C#: pragma at the line start, skipped xUnit tests, NUnit/MSTest [Ignore]
  /^[ \t]*#pragma\s+warning\s+disable\b/m,
  /\[(Fact|Theory)\s*\([^\])\n]*\bSkip\s*=/,
  /\[Ignore\b/,
  // Rust: attributes only (#[...] / #![...])
  /#\[ignore\b/,
  /#!?\[(allow|expect)\(/,
  // Go: nolint comments
  /\/\/\s*nolint\b/,
  // Java/Kotlin: annotations at a word start, so e-mail-like text and plain words do not trip
  /(?:^|\s)@(Disabled|Ignore|SuppressWarnings)\b/m,
];
// silencers whose text is ordinary code in other languages (a lambda named t, a list of names in brackets) count only
// in files of these types
const LANGUAGE_PATTERNS = {
  // Go's unconditional skips
  '.go': [/\bt\.Skip(Now|f)?\(/],
  // C#: the ignore attribute after another one in the same brackets
  '.cs': [/\bIgnore\b(?<=\[[^\]\n]*,\s*Ignore)/],
};
const MARKER_LINES = 5;

// The pattern's own flags stay (m lets ^ match at every line start), plus g to count every match.
function countMatches(pattern, text) {
  const flags = pattern.flags.includes('g') ? pattern.flags : `${pattern.flags}g`;
  return (text.match(new RegExp(pattern.source, flags)) || []).length;
}

function addsSilencing(before, after, extension) {
  return [...SILENCING_PATTERNS, ...(LANGUAGE_PATTERNS[extension] || [])]
    .some(pattern => countMatches(pattern, after) > countMatches(pattern, before));
}

function readCurrentContent(filePath) {
  try {
    return fs.readFileSync(filePath, 'utf8');
  } catch {
    return '';
  }
}

// cell-N: how NotebookEdit names the Nth cell (from 0) of a notebook whose cells have no id (nbformat 4.4)
const CELL_INDEX_ID = /^cell-(\d+)$/;

// The cell a NotebookEdit cell_id names: by its id, else by its cell-N place; null when none matches.
function findCell(cells, cellId) {
  if (typeof cellId !== 'string' || cellId === '') return null;
  const byId = cells.find(candidate => candidate && candidate.id === cellId);
  if (byId) return byId;
  const index = CELL_INDEX_ID.exec(cellId);
  const byIndex = index ? cells[Number(index[1])] : null;
  return byIndex && !byIndex.id ? byIndex : null;
}

// A notebook cell as stored; null when the notebook or the cell cannot be read.
function readCell(notebookPath, cellId) {
  try {
    const notebook = JSON.parse(readCurrentContent(notebookPath));
    return findCell(Array.isArray(notebook.cells) ? notebook.cells : [], cellId);
  } catch {
    return null;
  }
}

const cellSource = cell => {
  const source = cell ? cell.source : '';
  return Array.isArray(source) ? source.join('') : String(source || '');
};

// Markdown and raw cells are prose, not code: the type the call gives, else the stored cell's.
const PROSE_CELL_TYPES = new Set(['markdown', 'raw']);

// [old, new] text pairs of this tool call: only silencing code that is added counts, an Edit may keep existing one.
// NotebookEdit replaces (or inserts) one cell: its new_source against that cell's current source.
function changedTexts(toolInput, filePath) {
  const asText = value => (typeof value === 'string' ? value : '');
  const edits = Array.isArray(toolInput.edits) ? toolInput.edits : [toolInput];
  // a null or non-object edit carries no text
  const pairs = edits.filter(edit => edit && typeof edit === 'object')
    .map(edit => [asText(edit.old_string), asText(edit.new_string)]);
  if (typeof toolInput.content === 'string') pairs.push([readCurrentContent(filePath), toolInput.content]);
  if (typeof toolInput.new_source === 'string') {
    const cell = toolInput.edit_mode === 'insert' ? null : readCell(filePath, toolInput.cell_id);
    const cellType = toolInput.cell_type || (cell && cell.cell_type);
    if (!PROSE_CELL_TYPES.has(cellType)) pairs.push([cellSource(cell), toolInput.new_source]);
  }
  // an edit that finishes a silencer whose start is already in the file (// @ts-fo -> ignore) shows only against the whole text
  if (typeof toolInput.content !== 'string' && typeof toolInput.new_source !== 'string' && isWholeFileCheckable(filePath)) {
    const before = readCurrentContent(filePath).replace(/\r\n/g, '\n');
    pairs.push([before, resultingText(toolInput, before)]);
  }
  return pairs;
}

function isWholeFileCheckable(filePath) {
  try {
    const stats = fs.statSync(filePath);
    return stats.isFile() && stats.size <= WHOLE_FILE_CHECK_MAX_BYTES;
  } catch {
    return false;
  }
}

function nearestExistingDir(filePath) {
  let directory = path.dirname(filePath);
  while (!fs.existsSync(directory)) {
    const parent = path.dirname(directory);
    if (parent === directory) return null;
    directory = parent;
  }
  return directory;
}

// Long-form, forward-slash, lower-case path; the existing part of its folder is resolved (foreign.canonical) so 8.3
// short names expand. The file's own name stays as given: a link at the file is not followed.
function canonical(filePath) {
  const resolved = path.join(foreign.canonical(path.dirname(filePath)), path.basename(filePath));
  return lib.normalizeSlashes(resolved).toLowerCase();
}

// The canonical form of each folder, ending in a slash, so a path under it starts with it.
function prefixesOf(folders) {
  return folders.map(folder => canonical(path.join(folder, 'x')).replace(/x$/, ''));
}

// The client's own temp folders (foreign.tempFolders: the same list the foreign-root checks use), each with a trailing slash.
function ownTempPrefixes() {
  return prefixesOf(foreign.tempFolders().map(temp => path.join(temp, lib.client.tempName)));
}

// client.json readOnlyModes (optional; Claude Code's plan mode): the permission modes in which no dialog guards an
// edit any more (permission-request.js approves them all), so this hook refuses every edit there except in the
// client's own config dir (the plan file, memory files) and temp folder (scratch). A plans folder moved elsewhere
// (Claude Code's plansDirectory setting) is not known here.
function isReadOnlyMode(mode) {
  return (lib.client.readOnlyModes || []).includes(mode);
}

// The installed guards (<config dir>/hooks/ and client.json guardFiles, foreign.guardRootOfPath) are built by
// install.ps1 from the set-up repo, so no edit changes one, in any mode: Bypass approves every dialog, and an edited
// guard would let the next command through unchecked.
// the agent does not rebuild the guards itself: install.ps1 is the owner's step
const GUARD_HINT = 'ask me (install.ps1 rebuilds it from the set-up repo)';

// The file's text after this tool call: a Write's content, or the current text with each edit applied in turn (an
// old_string the text lacks changes nothing, as the client then refuses the edit). Line ends are compared as \n.
function resultingText(toolInput, current) {
  if (typeof toolInput.content === 'string') return toolInput.content;
  const unixLines = text => text.replace(/\r\n/g, '\n');
  const edits = Array.isArray(toolInput.edits) ? toolInput.edits : [toolInput];
  let text = unixLines(current);
  for (const edit of edits) {
    if (!edit || typeof edit !== 'object' || typeof edit.old_string !== 'string' || typeof edit.new_string !== 'string') continue;
    const oldText = unixLines(edit.old_string);
    const newText = unixLines(edit.new_string);
    if (oldText === '') text = `${newText}${text}`;
    else if (edit.replace_all === true) text = text.split(oldText).join(newText);
    else if (text.includes(oldText)) text = text.replace(oldText, () => newText);
  }
  return text;
}

// The guard switches (client.json guardSwitches) a settings text sets to true; null when the text is no JSON.
function switchesOn(text) {
  try {
    const settings = JSON.parse(text.replace(/^﻿/, ''));
    return lib.client.guardSwitches.filter(name => settings && typeof settings === 'object' && settings[name] === true);
  } catch {
    return null;
  }
}

// True when a text that is no JSON still names a guard switch (\uXXXX escapes read as their characters).
function namesGuardSwitch(text) {
  const decoded = text.replace(/\\u([0-9a-f]{4})/gi, (match, code) => String.fromCharCode(parseInt(code, 16))).toLowerCase();
  return lib.client.guardSwitches.some(name => decoded.includes(name.toLowerCase()));
}

// True when the tool call leaves a settings file with a guard switch set to true that was not before. The resulting
// file is parsed as JSON, so escapes ("disableAllHooks") and an edit of the value alone (false -> true) count;
// a result that does not parse but names a switch is refused too.
function addsGuardSwitch(toolInput, filePath) {
  if ((lib.client.guardSwitches || []).length === 0) return false;
  const before = readCurrentContent(filePath);
  const afterText = resultingText(toolInput, before);
  const after = switchesOn(afterText);
  if (after === null) return namesGuardSwitch(afterText);
  const wasOn = switchesOn(before) || [];
  return after.some(name => !wasOn.includes(name));
}

// The parts of a TOML text tomlValues reads, each matched where the last one ended (y).
const TOML_GAP = /(?:[ \t\r\n]|#[^\n]*)*/y;
const TOML_SPACES = /[ \t]*/y;
const TOML_LINE_END = /[ \t]*(?:#[^\n]*)?(?:\r?\n|$)/y;
const TOML_KEY_PART = /"((?:\\.|[^"\\\n])*)"|'([^'\n]*)'|([A-Za-z0-9_-]+)/y;
const TOML_STRING = /"""(?:\\[^]|(?!""")[^\\])*"{3,5}|'''(?:(?!''')[^])*'{3,5}|"(?:\\.|[^"\\\n])*"|'[^'\n]*'/y;
// a number, true, false or a date (which may have a space before its time)
const TOML_BARE_VALUE = /[^\s,\]}#"'[{=]+(?: \d\d:[^\s,\]}#]*)?/y;

const decodeUnicodeEscapes = text => text.replace(/\\(?:u([0-9a-f]{4})|U([0-9a-f]{8})|x([0-9a-f]{2}))/gi, (match, ...codes) => {
  const code = parseInt(codes.slice(0, 3).find(Boolean), 16);
  return code <= 0x10ffff ? String.fromCodePoint(code) : match;
});

// The values of a TOML text as { path, value } (path: the table's and the key's names; value: the text as written),
// those of inline tables and arrays included; throws on a text it cannot read. The installed hooks carry no TOML
// library, and a guard switch can be spelled as a table, a dotted key, an inline table or a quoted key.
function tomlValues(text) {
  const values = [];
  let position = 0;
  const take = pattern => {
    pattern.lastIndex = position;
    const match = pattern.exec(text);
    if (match) position = pattern.lastIndex;
    return match;
  };
  const takeText = expected => {
    if (!text.startsWith(expected, position)) return false;
    position += expected.length;
    return true;
  };
  const need = found => {
    if (!found) throw new SyntaxError(`unreadable TOML at ${position}`);
    return found;
  };
  const readKey = () => {
    const names = [];
    do {
      take(TOML_SPACES);
      const [, quoted, literal, bare] = need(take(TOML_KEY_PART));
      names.push(quoted === undefined ? literal ?? bare : decodeUnicodeEscapes(quoted));
      take(TOML_SPACES);
    } while (takeText('.'));
    return names;
  };
  const readPair = table => {
    const keyPath = [...table, ...readKey()];
    need(takeText('='));
    take(TOML_SPACES);
    readValue(keyPath);
  };
  const readList = (close, readItem) => {
    take(TOML_GAP);
    while (!takeText(close)) {
      readItem();
      take(TOML_GAP);
      if (!takeText(',')) need(text.startsWith(close, position));
      take(TOML_GAP);
    }
  };
  const readValue = keyPath => {
    if (takeText('[')) readList(']', () => readValue([...keyPath, '[]']));
    else if (takeText('{')) readList('}', () => readPair(keyPath));
    else values.push({ path: keyPath, value: need(take(TOML_STRING) || take(TOML_BARE_VALUE))[0] });
  };
  let table = [];
  for (take(TOML_GAP); position < text.length; take(TOML_GAP)) {
    if (takeText('[')) {
      const isArrayTable = takeText('[');
      table = readKey();
      need(takeText(isArrayTable ? ']]' : ']'));
    } else {
      readPair(table);
    }
    need(take(TOML_LINE_END));
  }
  return values;
}

// The client.json tomlGuardSwitches a TOML text sets to false (in a profile's table too: [profiles.x.features]); null
// when the text cannot be read.
function tomlSwitchesOff(text) {
  try {
    const off = tomlValues(text.replace(/^﻿/, '')).filter(({ value }) => value === 'false').map(({ path: names }) => names.join('.'));
    return lib.client.tomlGuardSwitches.filter(entry => off.some(name => name === entry || name.endsWith(`.${entry}`)));
  } catch {
    return null;
  }
}

// True when a TOML text sets a switch to false that `before` does not, or cannot be read but holds a switch's names and false.
function switchesTomlOff(before, after) {
  const off = tomlSwitchesOff(after);
  if (off === null) {
    const words = new Set(decodeUnicodeEscapes(after).split(/[^A-Za-z0-9_-]+/));
    return words.has('false') && lib.client.tomlGuardSwitches.some(entry => entry.split('.').every(name => words.has(name)));
  }
  const wasOff = tomlSwitchesOff(before) || [];
  return off.some(entry => !wasOff.includes(entry));
}

// The text with oldText replaced wherever it stands as whole lines; null when it is empty or stands nowhere so.
function replaceLines(text, oldText, newText) {
  const wholeLines = new RegExp(`(?<![^\\n])${escapeRegExp(oldText)}(?![^\\n])`, 'g');
  return oldText !== '' && text.search(wholeLines) >= 0 ? text.replace(wholeLines, () => newText) : null;
}

// True when the tool call switches a guard switch off in a project's config.toml. `patched` (patch.js payloadFor)
// comes with a patch: its text may be the one of a moved file, and each hunk's context lines say where it lands. An
// old text is replaced wherever it stands, since a hunk may name its place by an @@ line only the client reads. An
// edit without a place (nothing to find, or context lines that differ from the file's) is judged as lines of the
// switch's own table too.
function addsTomlSwitch(toolInput, filePath, patched) {
  const unixLines = text => (typeof text === 'string' ? text.replace(/\r\n/g, '\n') : '');
  const before = unixLines(readCurrentContent(filePath));
  if (typeof toolInput.content === 'string') return switchesTomlOff(before, unixLines(toolInput.content));
  const tables = new Set(lib.client.tomlGuardSwitches.map(entry => entry.slice(0, entry.lastIndexOf('.'))));
  const { source, hunks = [] } = patched || {};
  let after = source ? unixLines(readCurrentContent(source)) : before;
  for (const [index, edit] of (Array.isArray(toolInput.edits) ? toolInput.edits : [toolInput]).entries()) {
    if (!edit || typeof edit !== 'object' || typeof edit.new_string !== 'string') continue;
    const oldText = unixLines(edit.old_string);
    const newText = unixLines(edit.new_string);
    const hunk = hunks[index];
    const placed = hunk && replaceLines(after, hunk.before, hunk.after);
    if (typeof placed === 'string') {
      after = placed;
      continue;
    }
    const isFound = oldText !== '' && after.includes(oldText);
    const [oldLines, newLines] = hunk ? [hunk.before, hunk.after] : [oldText, newText];
    if ((hunk || !isFound) && [...tables].some(table => switchesTomlOff(`[${table}]\n${oldLines}`, `[${table}]\n${newLines}`))) return true;
    if (isFound) after = replaceLines(after, oldText, newText) ?? after.replaceAll(oldText, () => newText);
  }
  return switchesTomlOff(before, after);
}

// How the client opens a file path: ~ is the home folder, /c/... is drive C (the Git Bash form), a set environment
// variable (%NAME%, ${NAME}, $NAME) is its value, and a relative path lies in the session's folder.
function clientPath(filePath, cwd) {
  const expanded = filePath
    .replace(/%([A-Za-z_]\w*)%|\$\{([A-Za-z_]\w*)\}|\$([A-Za-z_]\w*)/g, (match, ...names) => {
      const value = process.env[names.slice(0, 3).find(Boolean)];
      return value === undefined || value === '' ? match : value;
    })
    .replace(/^~(?=[\\/]|$)/, os.homedir())
    .replace(/^[\\/]([a-z])(?=[\\/]|$)/i, '$1:');
  return path.isAbsolute(expanded) || typeof cwd !== 'string' || cwd === '' ? expanded : path.resolve(cwd, expanded);
}

// A git that cannot answer (another owner's repo, a damaged index, a time-out) does not stop the edit: a note and a
// hooks.log line say so. A PC without git has no ignored files.
function isGitIgnored(filePath, notes) {
  const directory = nearestExistingDir(filePath);
  if (!directory) return false;
  const relative = lib.normalizeSlashes(path.relative(directory, filePath));
  const result = lib.run('git', ['-C', directory, 'check-ignore', '-q', '--', relative], { env: { ...process.env, LC_ALL: 'C' } });
  if (result.status === 0) return true;
  if (result.status === 1 || result.errorCode === 'ENOENT' || lib.isNoRepository(result)) return false;
  const why = result.stderr.split(/\r?\n/)[0] || lib.describeRunFailure(result);
  const note = `git could not tell whether ${path.basename(filePath)} is git-ignored (${why})`;
  lib.log(HOOK, `error: ${note}`);
  notes.push(note);
  return false;
}

// The first MARKER_LINES lines of the file, read in chunks until they are complete (at most MARKER_READ_MAX_BYTES, so a
// huge file or a file without line ends is not read whole); '' when it cannot be read.
function readHead(filePath) {
  let descriptor;
  try {
    if (!fs.statSync(filePath).isFile()) return '';
    descriptor = fs.openSync(filePath, 'r');
    const chunks = [];
    let position = 0;
    let lineEnds = 0;
    while (position < MARKER_READ_MAX_BYTES && lineEnds < MARKER_LINES) {
      const buffer = Buffer.alloc(MARKER_CHUNK_BYTES);
      const bytesRead = fs.readSync(descriptor, buffer, 0, MARKER_CHUNK_BYTES, position);
      if (bytesRead === 0) break;
      chunks.push(buffer.subarray(0, bytesRead));
      lineEnds += buffer.subarray(0, bytesRead).filter(byte => byte === LINE_FEED).length;
      position += bytesRead;
    }
    return Buffer.concat(chunks).toString('utf8').split(/\r?\n/).slice(0, MARKER_LINES).join('\n');
  } catch {
    return '';
  } finally {
    if (descriptor !== undefined) fs.closeSync(descriptor);
  }
}

// The line of the file's head that marks it as generated, or null.
function generatedMarkerLine(filePath) {
  const marker = MARKDOWN_EXTENSIONS.has(path.extname(filePath).toLowerCase()) ? MARKDOWN_MARKER : GENERATED_MARKER;
  const match = marker.exec(readHead(filePath));
  if (!match) return null;
  return match.input.slice(match.index).trimStart().split(/\r?\n/)[0].slice(0, MARKER_QUOTE_CHARS);
}

const REGENERATE = 'regenerate instead';

// Refuses a file that is not hand-written: by its folder, name or marker, or because git ignores it.
function checkHandWritten(filePath, name, notes) {
  const segments = lib.normalizeSlashes(filePath).split('/');
  const isInGeneratedFolder = segments.some(segment => GENERATED_SEGMENTS.has(segment.toLowerCase()));
  if (isInGeneratedFolder || GENERATED_NAME.test(name)) stop('generated file', REGENERATE);
  if (!isIgnoredButEditable(filePath, name) && isGitIgnored(filePath, notes)) {
    stop('git-ignored file', 'edit the source it is built from; for a hand-written ignored file, ask me');
  }
  const markerLine = generatedMarkerLine(filePath);
  if (markerLine) stop('generated file', `${REGENERATE} (its marker line: "${markerLine}")`);
}

function isFile(filePath) {
  try {
    return fs.statSync(filePath).isFile();
  } catch {
    return false;
  }
}

// How the file system opens the path as written: only ~ is expanded; . and .. and a relative path are resolved
// lexically, so a variable name or a /x/ drive form in it is just a folder name here.
function literalPath(filePath, cwd) {
  const homeExpanded = filePath.replace(/^~(?=[\\/]|$)/, os.homedir());
  return path.resolve(typeof cwd === 'string' && cwd !== '' ? cwd : process.cwd(), homeExpanded);
}

const PARENT_SEGMENT = /(^|[\\/])\.\.([\\/]|$)/;

// The guards that refuse a path for where it leads: another client's folder, an installed guard, a settings file
// that would switch the hooks off.
function checkPlacement(reading, givenPath, toolInput, patched) {
  // \\?\ prefixes, 8.3 short names and junctions are resolved first
  if (foreign.foreignRootOfPath(reading)) {
    stop(`${givenPath} belongs to another agent client`, foreign.ownCopyHint());
  }
  // the same path handling: \\?\, the loopback share, 8.3 short names, trailing dots, an NTFS stream
  if (foreign.guardRootOfPath(reading)) stop(`${givenPath} is an installed guard file`, GUARD_HINT);
  // a project's settings file wins over the user's: a guard switch turned on there switches every guard off
  if (foreign.isSwitchSettingsFile(reading) && addsGuardSwitch(toolInput, reading)) {
    stop(`${givenPath} would switch every hook off (${lib.client.guardSwitches.join(', ')})`, 'ask me');
  }
  if (foreign.isTomlSwitchFile(reading) && addsTomlSwitch(toolInput, reading, patched)) {
    stop(`${givenPath} would switch every hook off (${lib.client.tomlGuardSwitches.join(', ')} = false)`, 'ask me');
  }
}

// True when the path is one of this client's own credential stores below its config dir (client.json credentialPaths
// <config>/<path>; a folder ends in /). `target` is canonical(); Windows also opens a name with a trailing dot or ::$DATA.
function isOwnCredentialStore(target) {
  const opened = target.replace(/(::\$data|[. ]+)$/, '');
  return (lib.client.credentialPaths || []).some(({ path: entry }) => {
    if (!entry.startsWith('<config>/')) return false;
    const store = canonical(path.join(lib.configDir(), entry.slice('<config>/'.length)));
    return entry.endsWith('/') ? opened.startsWith(`${store}/`) : opened === store;
  });
}

// The checks of one edit call; a refusal ends the process.
function checkEdit(input, notes) {
  const toolInput = lib.field(input, 'tool_input');
  // NotebookEdit names its file notebook_path
  const givenPath = lib.field(toolInput, 'file_path') || lib.field(toolInput, 'notebook_path');
  if (typeof givenPath !== 'string' || givenPath === '') return;
  // every check sees the file the client opens: ~, /c/ and variables expanded
  const filePath = clientPath(givenPath, lib.field(input, 'cwd'));
  // The client may expand a variable or a /x/ form where the file system does not, and Windows resolves a .. after it
  // lexically: a path like proj/$TEMP/../../.codex/x leads into another folder than the expanded reading shows. The
  // placement guards check both readings (the second only when it differs).
  const literal = literalPath(givenPath, lib.field(input, 'cwd'));
  const readings = path.resolve(filePath).toLowerCase() === literal.toLowerCase() ? [filePath] : [filePath, literal];
  for (const reading of readings) checkPlacement(reading, givenPath, toolInput, lib.field(input, 'patched'));
  // a name such as $USER.tsx is a file of that name where one exists, whatever the variable holds
  const contentReadings = readings.length > 1 && isFile(literal) ? readings.filter(isFile) : [filePath];
  // an allowance (the plan file, scratch folders) needs every reading inside it, and the file a link at the path leads to;
  // a path without .. lies in one place
  const targets = (PARENT_SEGMENT.test(givenPath) ? readings : contentReadings)
    .flatMap(reading => [reading, lib.secrets.linkedFile(reading)]).filter(Boolean).map(canonical);
  const configPrefixes = prefixesOf([lib.configDir()]);
  const tempPrefixes = ownTempPrefixes();
  const mode = lib.field(input, 'permission_mode');
  const isInside = prefixes => targets.every(target => prefixes.some(prefix => target.startsWith(prefix)));
  if (isReadOnlyMode(mode) && !isInside([...configPrefixes, ...tempPrefixes])) {
    stop(`${mode} mode is read-only: ${givenPath} is changed after the plan is approved`, 'write only the plan file until then');
  }
  // the config dir is writable, this client's own logins in it are not
  if (targets.some(isOwnCredentialStore)) stop('secret file', lib.secrets.secretHint(filePath));
  if (isInside([...configPrefixes, ...tempPrefixes.map(prefix => `${prefix}new/`)])) return;
  for (const reading of contentReadings) checkContent(reading, toolInput, notes);
}

// The checks of the file itself: its name, whether it is hand-written and what the edit adds to it.
function checkContent(filePath, toolInput, notes) {
  const name = path.basename(lib.normalizeSlashes(filePath));
  if (LOCKFILES.has(name.toLowerCase())) stop('lockfiles are generated', 'regenerate with the package manager');
  // the whole path: an 8.3 short name (ENV~1) and a link are resolved and a trailing \ or \. dropped
  if (lib.secrets.leadsToSecret(filePath)) stop('secret file', lib.secrets.secretHint(filePath));
  checkHandWritten(filePath, name, notes);

  const extension = path.extname(name).toLowerCase();
  if (!CODE_EXTENSIONS.has(extension)) return;
  if (changedTexts(toolInput, filePath).some(([before, after]) => addsSilencing(before, after, extension))) {
    stop('code silences a check or focuses/skips tests', 'fix the root cause or ask');
  }
}

// The Codex, Copilot and OpenCode adapters send all files of one patch to one process: { ...call, batch: [edit, ...] }.
// A batch that cannot be read is refused, never passed over.
function editCallsOf(input) {
  if (!Object.hasOwn(input, 'batch')) return [input];
  const edits = input.batch;
  const isEdit = edit => Boolean(edit && typeof edit === 'object' && edit.tool_input);
  if (!Array.isArray(edits) || edits.length === 0 || !edits.every(isEdit)) stop('the batch of edits cannot be read', 'repeat the edit');
  return edits.map(edit => ({ ...input, ...edit }));
}

// what one file of a batch needs at most to be checked, git included
const FILE_CHECK_MIN_MS = 1000;

lib.main(HOOK, input => {
  const notes = [];
  for (const [index, call] of editCallsOf(input).entries()) {
    // a later file of a batch with no time left would skip its git question and pass
    if (index > 0 && lib.remainingMs() < FILE_CHECK_MIN_MS) stop('too many files to check in the hook\'s time', 'split the patch');
    checkEdit(call, notes);
  }
  if (notes.length > 0) {
    lib.writeOut(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', additionalContext: notes.join('\n') } }));
  }
}, { failClosed: true });

function stop(rule, replacement) {
  lib.block(HOOK, rule, replacement);
}

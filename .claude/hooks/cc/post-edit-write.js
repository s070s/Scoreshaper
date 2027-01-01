'use strict';
// PostToolUse for Edit and Write: runs the formatter/linter the project already has on the changed file. For a client
// that formats nothing unless its config enables its formatters, this is the formatter: prettier, eslint --fix,
// biome, ruff, rustfmt, gofmt, plus PSScriptAnalyzer findings.
const fs = require('fs');
const path = require('path');

const HOOK = 'post-edit-write';
const lib = require('./boot').loadLib(HOOK, 'report');
const ESLINT_EXTENSIONS = new Set(['.js', '.jsx', '.mjs', '.cjs', '.ts', '.tsx', '.mts', '.cts', '.vue', '.svelte']);
const PRETTIER_EXTENSIONS = new Set([...ESLINT_EXTENSIONS, '.json', '.jsonc', '.css', '.scss', '.md', '.yaml', '.yml', '.html']);
const BIOME_EXTENSIONS = new Set([...ESLINT_EXTENSIONS, '.json', '.jsonc', '.css']);
const POWERSHELL_EXTENSIONS = new Set(['.ps1', '.psm1', '.psd1']);
const MAX_REPORT_LINES = 20;
const TOOL_TIMEOUT_MS = 50000;
const GIT_TIMEOUT_MS = 5000;
const PRETTIER_CONFIGS = [/^\.prettierrc/, /^prettier\.config\./];
// what prettier says of a file of a type it does not know
const NO_PARSER_MESSAGE = /No parser could be inferred for file/;
const ESLINT_FLAT_CONFIG = /^eslint\.config\./;
const ESLINT_CONFIGS = [ESLINT_FLAT_CONFIG, /^\.eslintrc/];
const BIOME_CONFIG = /^biome\.jsonc?$/;
const RUFF_CONFIGS = [/^\.?ruff\.toml$/];

// A project tool in the node_modules/.bin nearest to the file (`folders`: foldersUpwards), with the folder that holds
// that node_modules; null when none has it.
function localBin(folders, name) {
  for (const folder of folders) {
    const base = path.join(folder, 'node_modules', '.bin', name);
    const candidates = process.platform === 'win32' ? [`${base}.cmd`, `${base}.exe`] : [base];
    const executable = candidates.find(candidate => fs.existsSync(candidate));
    if (executable) return { executable, folder };
  }
  return null;
}

// Per tool: the config file names, the package.json key that also configures it (null for none), and a pyproject.toml
// table pattern that does (null for none).
const TOOL_CONFIGS = {
  prettier: { names: PRETTIER_CONFIGS, packageJsonKey: 'prettier', pyprojectTable: null },
  eslint: { names: ESLINT_CONFIGS, packageJsonKey: 'eslintConfig', pyprojectTable: null },
  biome: { names: [BIOME_CONFIG], packageJsonKey: null, pyprojectTable: null },
  ruff: { names: RUFF_CONFIGS, packageJsonKey: null, pyprojectTable: /^\s*\[tool\.ruff[\].]/m },
};

// path.relative compares case-insensitively on Windows (a lower-case drive letter from the client meets git's C:/...
// root) and says whether the folder is still inside the repo.
function isInside(root, folder) {
  const relative = path.relative(root, folder);
  return relative !== '..' && !relative.startsWith(`..${path.sep}`) && !path.isAbsolute(relative);
}

// The file's folder and every folder above it up to the repo root, the nearest first.
function foldersUpwards(root, filePath) {
  const stop = path.resolve(root);
  const folders = [];
  let folder = path.resolve(path.dirname(filePath));
  while (isInside(stop, folder)) {
    folders.push(folder);
    const parent = path.dirname(folder);
    if (parent === folder) break;
    folder = parent;
  }
  return folders;
}

function entriesOf(folder) {
  return fs.existsSync(folder) ? fs.readdirSync(folder) : [];
}

// The tools (names of TOOL_CONFIGS) the project has a config for in one of the folders: a hoisted tool without a
// project config would reformat the file by its own defaults.
function configuredTools(folders) {
  const found = new Set();
  for (const folder of folders) {
    const entries = entriesOf(folder);
    const packageKeys = packageJsonKeys(path.join(folder, 'package.json'));
    const pyprojectText = entries.includes('pyproject.toml') ? readText(path.join(folder, 'pyproject.toml')) : '';
    for (const [tool, { names, packageJsonKey, pyprojectTable }] of Object.entries(TOOL_CONFIGS)) {
      const hasConfigFile = entries.some(entry => names.some(pattern => pattern.test(entry)));
      const hasPackageKey = packageJsonKey !== null && packageKeys.includes(packageJsonKey);
      const hasPyprojectTable = pyprojectTable !== null && pyprojectTable.test(pyprojectText);
      if (hasConfigFile || hasPackageKey || hasPyprojectTable) found.add(tool);
    }
  }
  return found;
}

// The folder nearest to the file that holds an entry of this name; undefined without one.
function nearestWith(folders, name) {
  return folders.find(folder => entriesOf(folder).some(entry => name.test(entry)));
}

// The folder to run a tool in that looks for its config from the working directory upwards (eslint 9 with
// eslint.config.*, biome): the one that holds its node_modules, or below that the folder of the config nearest to the
// file, which the tool would miss from above.
function configFolder(folders, tool, configName) {
  return nearestWith(folders.slice(0, folders.indexOf(tool.folder)), configName) || tool.folder;
}

// Prettier looks for a plugin its config names from the working directory, so it runs in the folder that holds its
// node_modules. Of the ignore files it reads there only that folder's .prettierignore, and prettier 3 its .gitignore, so
// when another folder up to the repo root has one, all of them are named: an ignored file stays as it is. Prettier 3
// reads every file named, prettier 2 only the last: the .prettierignore it reads by itself, else the nearest one.
function prettierIgnoreArgs(folders, tool) {
  const existing = name => folders.map(folder => path.join(folder, name)).filter(file => fs.existsSync(file)).reverse();
  const isOwn = file => path.dirname(file) === tool.folder;
  const prettierIgnores = existing('.prettierignore');
  const ignoreFiles = [...existing('.gitignore'), ...prettierIgnores.filter(file => !isOwn(file)), ...prettierIgnores.filter(isOwn)];
  return ignoreFiles.every(isOwn) ? [] : ignoreFiles.flatMap(file => ['--ignore-path', file]);
}

// Eslint with an .eslintrc reads .eslintignore, or package.json's eslintIgnore, only from the working directory, and one
// per run: it runs in the folder that holds its node_modules when that has one, else in the nearest folder that does. An
// eslint.config.* holds its own ignores.
function eslintFolder(folders, tool) {
  if (nearestWith(folders, ESLINT_FLAT_CONFIG)) return configFolder(folders, tool, ESLINT_FLAT_CONFIG);
  const hasIgnores = folder => fs.existsSync(path.join(folder, '.eslintignore')) || packageJsonKeys(path.join(folder, 'package.json')).includes('eslintIgnore');
  return [tool.folder, ...folders].find(hasIgnores) || tool.folder;
}

function readText(file) {
  try {
    return fs.readFileSync(file, 'utf8');
  } catch {
    return '';
  }
}

function packageJsonKeys(file) {
  try {
    return Object.keys(JSON.parse(fs.readFileSync(file, 'utf8')));
  } catch {
    return [];
  }
}

function ruffPath(folders) {
  const venvRuff = folders.map(folder => path.join(folder, '.venv', 'Scripts', 'ruff.exe')).find(candidate => fs.existsSync(candidate));
  return venvRuff || lib.resolveCommand('ruff');
}

// The body of a TOML table ([name] on a line of its own, up to the next table), '' without one.
function tomlTable(text, name) {
  const lines = text.split(/\r?\n/);
  const start = lines.findIndex(line => new RegExp(`^\\s*\\[\\s*${name.replace('.', '\\s*\\.\\s*')}\\s*\\]`).test(line));
  if (start === -1) return '';
  const body = lines.slice(start + 1);
  const end = body.findIndex(line => /^\s*\[/.test(line));
  return body.slice(0, end === -1 ? body.length : end).join('\n');
}

const EDITION = /^\s*edition\s*=\s*["'](\d{4})["']/m;
const INHERITED_EDITION = /^\s*edition\s*(?:\.\s*workspace\s*=\s*true|=\s*\{[^}\n]*\bworkspace\s*=\s*true)/m;
// for a file of no crate and no edition in rustfmt.toml: rustfmt's own default is 2015, which knows no async
const DEFAULT_RUST_EDITION = '2021';

// The Rust edition of the file's crate, as cargo fmt passes it to rustfmt: from the nearest Cargo.toml of a package, or
// from the workspace's it inherits from. Null when rustfmt is to take its own: rustfmt.toml's, else 2015.
function rustEdition(folders, rustfmtConfig) {
  const manifests = folders.map(folder => readText(path.join(folder, 'Cargo.toml')));
  const packageTable = manifests.map(text => tomlTable(text, 'package')).find(Boolean);
  const editionTable = INHERITED_EDITION.test(packageTable || '')
    ? manifests.map(text => tomlTable(text, 'workspace.package')).find(Boolean) : packageTable;
  const edition = EDITION.exec(editionTable || '');
  if (edition) return edition[1];
  return packageTable || EDITION.test(rustfmtConfig) ? null : DEFAULT_RUST_EDITION;
}

// rustfmt formats the modules a file declares (mod other;) with it when it gets the file's name, so it gets the text on
// stdin and the hook writes its output back. It runs in the file's folder, where it starts the search for rustfmt.toml.
// Its line endings of a stdin text do not follow the text, so they are named, unless the project sets them.
function rustfmtStep(executable, folders, filePath) {
  const rustfmtConfig = folders.flatMap(folder => [path.join(folder, '.rustfmt.toml'), path.join(folder, 'rustfmt.toml')]).map(readText).find(Boolean) || '';
  const bytes = fs.readFileSync(filePath);
  const edition = rustEdition(folders, rustfmtConfig);
  const args = edition ? ['--edition', edition] : [];
  if (!/^\s*newline_style\s*=\s*["'](?!Auto\b)/m.test(rustfmtConfig)) {
    args.push('--config', `newline_style=${bytes[bytes.indexOf(BYTE.lf) - 1] === BYTE.cr ? 'Windows' : 'Unix'}`);
  }
  return { executable, args, cwd: path.dirname(filePath), stdin: bytes };
}

// How a step's output counts: a formatter (no kind) that fails is a failure; a lint step's exit 1 with output (what is
// left after --fix) and a report step's output (always exit 0) are findings, information for the model.
const STEP_KIND = { lint: 'lint', report: 'report' };

const nonBlankLines = text => text.split(/\r?\n/).filter(line => line.trim() !== '');

// Eslint prints a table under the file's path, with the totals below it: the path and the totals are no findings, and the
// width of the columns depends on the other findings.
const ESLINT_TOTALS = /^\S+ \d+ problems? \(|^\d+ errors? and \d+ warnings? potentially fixable/;

function eslintFindings(output, filePath) {
  const isHeader = line => path.isAbsolute(line) && path.basename(line).toLowerCase() === path.basename(filePath).toLowerCase();
  return nonBlankLines(output).map(line => line.trim().replace(/\s{2,}/g, ' ')).filter(line => !isHeader(line) && !ESLINT_TOTALS.test(line));
}

// Ruff and biome print one line per finding as GitHub annotations: "::error title=<rule>,file=<path>,line=1,...,col=5,...::<text>"
// (% and line breaks in the text as %25 and %0A). Their other lines are totals.
const ANNOTATION = /^::(\w+) title=([^,]*),.*?,line=(\d+),.*?\bcol=(\d+),.*?::(.*)$/;

function annotationsOf(output) {
  return nonBlankLines(output).map(line => ANNOTATION.exec(line)).filter(Boolean)
    .map(([, level, title, line, column, text]) => ({ level, title, line, column, text: text.replace(/%0[AD].*$/, '').replace(/%25/g, '%') }));
}

// a ruff text holds its place and rule already: "a.py:1:8: F401 ..."
const ruffFindings = output => annotationsOf(output).map(({ text }) => text);
const biomeFindings = output => annotationsOf(output).map(({ level, title, line, column, text }) => `${line}:${column} ${level} ${title} ${text}`);

// Each step: { executable, args, cwd, kind, findingsOf, label, stdin }; the ones without a cwd run in the repo root, a lint
// step's findingsOf(stdout, file) gives its findings, one line each, and a step with a stdin (the file's bytes) prints the
// formatted file. Only tools that already exist in the project or on PATH.
function plannedSteps(root, filePath) {
  const extension = path.extname(filePath).toLowerCase();
  const steps = [];
  const folders = foldersUpwards(root, filePath);
  const configured = [PRETTIER_EXTENSIONS, ESLINT_EXTENSIONS, BIOME_EXTENSIONS].some(extensions => extensions.has(extension)) || extension === '.py'
    ? configuredTools(folders) : new Set();
  if (PRETTIER_EXTENSIONS.has(extension)) {
    const prettier = localBin(folders, 'prettier');
    // --ignore-unknown passes over a file without a parser (.svelte without its plugin). A prettier too old to know it takes
    // a word after it as its value, so it does not stand before the file.
    const args = prettier ? ['--write', filePath, '--ignore-unknown', ...prettierIgnoreArgs(folders, prettier)] : [];
    if (prettier && configured.has('prettier')) steps.push({ executable: prettier.executable, args, cwd: prettier.folder });
  }
  if (BIOME_EXTENSIONS.has(extension)) {
    const isScript = ESLINT_EXTENSIONS.has(extension);
    const eslint = isScript && configured.has('eslint') ? localBin(folders, 'eslint') : null;
    // biome formats too: a file that is no script is prettier's where the project configures prettier
    const biome = configured.has('biome') && (isScript || !configured.has('prettier')) ? localBin(folders, 'biome') : null;
    if (eslint) {
      steps.push({ executable: eslint.executable, args: ['--fix', filePath], cwd: eslintFolder(folders, eslint), kind: STEP_KIND.lint, findingsOf: eslintFindings });
    } else if (biome) {
      // a file the project's biome.json leaves out is no error
      const args = ['check', '--write', '--no-errors-on-unmatched', '--reporter=github', filePath];
      steps.push({ executable: biome.executable, args, cwd: configFolder(folders, biome, BIOME_CONFIG), kind: STEP_KIND.lint, findingsOf: biomeFindings });
    }
  }
  if (extension === '.py' && configured.has('ruff')) {
    const ruff = ruffPath(folders);
    // F401 (unused import) stays a finding: its fix would delete an import added one edit before its first use. The github
    // format is the one-line form every ruff knows; concise came with 0.2.
    const checkArgs = ['check', '--fix', '--unfixable', 'F401', '--output-format', 'github', filePath];
    if (ruff) steps.push({ executable: ruff, args: ['format', filePath] }, { executable: ruff, args: checkArgs, kind: STEP_KIND.lint, findingsOf: ruffFindings });
  }
  if (POWERSHELL_EXTENSIONS.has(extension)) {
    const pwsh = lib.resolveCommand('pwsh');
    // PowerShell ends a quoted string at a typographic apostrophe too, and -Path reads [ ] * ? as a pattern
    const quotedPath = filePath.replace(/['\u2018-\u201b]/g, '$&$&');
    // report only: -Fix renamed functions without their calls and added a BOM; findings are information (exit 0)
    const script = `if (Get-Module -ListAvailable -Name PSScriptAnalyzer) { Invoke-ScriptAnalyzer -Path ([WildcardPattern]::Escape('${quotedPath}')) | ForEach-Object { "$($_.Severity) line $($_.Line) $($_.RuleName): $($_.Message)" } }`;
    if (pwsh) steps.push({ executable: pwsh, args: ['-NoProfile', '-NonInteractive', '-Command', script], kind: STEP_KIND.report, label: 'PSScriptAnalyzer' });
  }
  if (extension === '.rs') {
    const rustfmt = lib.resolveCommand('rustfmt');
    if (rustfmt) steps.push(rustfmtStep(rustfmt, folders, filePath));
  }
  if (extension === '.go') {
    const gofmt = lib.resolveCommand('gofmt');
    if (gofmt) steps.push({ executable: gofmt, args: ['-w', filePath] });
  }
  return steps;
}

// A session's wip.md is re-read on every resume: past these sizes it is a log, not the in-flight table it should be.
const WIP_FILE = /[\\/]memory[\\/]wip\.md$/i;
const WIP_MAX_BYTES = 8 * 1024;
const WIP_MAX_LINE_CHARS = 400;

function wipSizeNote(filePath) {
  if (!WIP_FILE.test(filePath)) return null;
  const text = fs.readFileSync(filePath, 'utf8');
  const longLines = text.split(/\r?\n/).filter(line => line.length > WIP_MAX_LINE_CHARS).length;
  const bytes = Buffer.byteLength(text, 'utf8');
  if (bytes <= WIP_MAX_BYTES && longLines === 0) return null;
  return `wip.md is ${Math.round(bytes / 1024)} KB with ${longLines} line(s) over ${WIP_MAX_LINE_CHARS} characters: keep only the in-flight table (edited in place, about 300 characters per row), Done (one short line per landed task), Next, Decisions, Blockers, the ledger's path; move history to git or the handoff files (skill program-ledger)`;
}

// A file the repo does not track yet, written with LF only, in a folder whose tracked files are committed with CRLF:
// the Write tool's LF would make it the odd one out, so it gets CRLF like its neighbours of the same extension.
// Tracked files keep theirs; a shell script never gets CRLF (bash fails on \r). Bytes, not text: a file that is no
// UTF-8 keeps every byte.
const EOL_NEIGHBOURS_CHECKED = 20;
const LF_ONLY_EXTENSIONS = new Set(['.sh', '.bash', '.zsh']);
const BYTE = { lf: 0x0a, cr: 0x0d, nul: 0x00 };

function isShellScript(filePath, bytes) {
  return LF_ONLY_EXTENSIONS.has(path.extname(filePath).toLowerCase()) || bytes.subarray(0, 2).toString('latin1') === '#!';
}

// The bytes with every LF turned into CRLF.
function withCrlf(bytes) {
  const lineCount = bytes.reduce((count, byte) => count + (byte === BYTE.lf ? 1 : 0), 0);
  const converted = Buffer.alloc(bytes.length + lineCount);
  let offset = 0;
  for (const byte of bytes) {
    if (byte === BYTE.lf) converted[offset++] = BYTE.cr;
    converted[offset++] = byte;
  }
  return converted;
}

// The repo root: the nearest folder above the file that holds a .git (a folder, or a file in a worktree); null outside a
// repo. Walking up costs no process, where `git rev-parse` cost about 100 ms per edit.
function findRepoRoot(startFolder) {
  let folder = path.resolve(startFolder);
  while (!fs.existsSync(path.join(folder, '.git'))) {
    const parent = path.dirname(folder);
    if (parent === folder) return null;
    folder = parent;
  }
  return folder;
}

// Only a file the tool call creates can be a new, untracked file: a Write (content, also a patch's Add File) or an
// Edit with old_string "" (creates the file).
function createsFile(toolInput) {
  return typeof toolInput.content === 'string' || toolInput.old_string === '';
}

function matchNeighbourLineEndings(root, filePath) {
  const bytes = fs.readFileSync(filePath);
  if (bytes.includes(BYTE.cr) || bytes.includes(BYTE.nul) || !bytes.includes(BYTE.lf) || isShellScript(filePath, bytes)) return null;
  const folder = path.dirname(filePath);
  const extension = path.extname(filePath).toLowerCase();
  // only the files of the folder itself: --eol reads each file it lists, and "." would list the subfolders' too
  const listing = lib.run('git', ['-C', folder, '-c', 'core.quotePath=false', 'ls-files', '--eol', '--', ':(glob)*'], { timeout: GIT_TIMEOUT_MS });
  if (listing.status !== 0) return null;
  const entries = listing.stdout.split(/\r?\n/).filter(line => line.trim() !== '').map(line => ({ line, name: line.split('\t').pop() }));
  // a tracked file keeps the line ends it has
  if (entries.some(entry => entry.name.toLowerCase() === path.basename(filePath).toLowerCase())) return null;
  const sameKind = entries.filter(entry => path.extname(entry.name).toLowerCase() === extension).map(entry => entry.line);
  const indexEndings = sameKind.slice(0, EOL_NEIGHBOURS_CHECKED).map(line => (/^i\/(\S+)/.exec(line) || [])[1]).filter(Boolean);
  const crlf = indexEndings.filter(ending => ending === 'crlf').length;
  if (indexEndings.length === 0 || crlf * 2 <= indexEndings.length) return null;
  // an eol or text attribute (.gitattributes) already decides how git stores the file
  const attributes = lib.run('git', ['-C', folder, 'check-attr', 'eol', 'text', '--', path.basename(filePath)], { timeout: GIT_TIMEOUT_MS });
  if (attributes.status !== 0 || /: (?:eol|text): (?!unspecified)/.test(attributes.stdout)) return null;
  // an edit made while git answered would be written over with the old bytes
  if (!fs.readFileSync(filePath).equals(bytes)) return null;
  fs.writeFileSync(filePath, withCrlf(bytes));
  return `${path.relative(root, filePath)}: line endings set to CRLF like the tracked files of its folder`;
}


// Findings (a lint step's leftovers, PSScriptAnalyzer's report) are sent once per session: the same finding of the same
// file is not sent again after the next edit. The state is one file per session in the client's temp folder: per edited
// file and finding text without line numbers (an edit that only moves a finding does not bring it back) how many the
// last run found and the lines of those that were shown. More of them than last time are new ones, and the ones only
// counted in "(+n more)" are sent once a shown one is gone.
function seenFilePath(sessionId) {
  const startFile = lib.startFilePath(sessionId);
  return startFile ? startFile.replace(/\.start$/, '.post-edit.json') : null;
}

function readSeenFindings(seenFile) {
  try {
    const seen = JSON.parse(fs.readFileSync(seenFile, 'utf8'));
    return seen && typeof seen === 'object' && !Array.isArray(seen) ? seen : {};
  } catch {
    return {};
  }
}

function findingKey(finding) {
  const withoutPlace = finding.line.replace(/\bline \d+\b/g, 'line').replace(/:\d+:\d+:?/g, ':').replace(/^\s*\d+:\d+\s+/, '');
  return `${finding.label}|${withoutPlace.trim()}`;
}

// What the last run left in the state for one file: finding key -> { count, shown }.
function lastFindings(seen, filePath) {
  const entries = seen[filePath] && typeof seen[filePath] === 'object' ? Object.entries(seen[filePath]) : [];
  return new Map(entries.filter(([, last]) => last && Number.isInteger(last.count) && Array.isArray(last.shown)));
}

// The findings to send now, the first MAX_REPORT_LINES of which are shown; the state then holds this edit's findings of
// the file.
function takeNewFindings(sessionId, filePath, findings) {
  const seenFile = seenFilePath(sessionId);
  if (!seenFile) return findings;
  // most edits have no findings and no state: nothing to read or write
  if (findings.length === 0 && !fs.existsSync(seenFile)) return findings;
  const seen = readSeenFindings(seenFile);
  const lastByKey = lastFindings(seen, filePath);
  const byKey = Map.groupBy(findings, findingKey);
  const isShownOneGone = [...lastByKey].some(([key, last]) => last.shown.length > 0 && (byKey.get(key) || []).length < last.count);
  const fresh = new Set();
  const state = new Map();
  for (const [key, group] of byKey) {
    const last = lastByKey.get(key) || { count: 0, shown: [] };
    // of findings with the same text the ones at a place shown before are the old ones, else the later ones are new
    const isAtShownPlace = finding => last.shown.includes(finding.line);
    const [shownBefore, elsewhere] = [group.filter(isAtShownPlace), group.filter(finding => !isAtShownPlace(finding))];
    const onlyCounted = Math.min(last.count - last.shown.length, elsewhere.length);
    const stillOnlyCounted = isShownOneGone ? 0 : onlyCounted;
    const freshCount = Math.max(0, group.length - last.count) + onlyCounted - stillOnlyCounted;
    const ordered = [...shownBefore, ...elsewhere];
    const oldCount = group.length - freshCount;
    for (const finding of ordered.slice(oldCount)) fresh.add(finding);
    state.set(key, { count: group.length, shown: ordered.slice(0, oldCount - stillOnlyCounted).map(finding => finding.line) });
  }
  const freshInOrder = findings.filter(finding => fresh.has(finding));
  for (const finding of freshInOrder.slice(0, MAX_REPORT_LINES)) state.get(findingKey(finding)).shown.push(finding.line);
  try {
    lib.ensureTempDir();
    lib.writeFileAtomic(seenFile, JSON.stringify({ ...seen, [filePath]: Object.fromEntries(state) }));
  } catch {
    // the findings are sent again next time
  }
  return freshInOrder;
}

// A run that ended at its timeout (or had no time left): the tool did not check the file.
function isTimeout(result) {
  return result.errorCode === 'ETIMEDOUT' || (result.status === -1 && !result.errorCode);
}

lib.main(HOOK, input => {
  const toolInput = lib.field(input, 'tool_input');
  const filePath = lib.field(toolInput, 'file_path');
  if (typeof filePath !== 'string' || !fs.existsSync(filePath)) return;
  const wipNote = wipSizeNote(filePath);
  if (wipNote) {
    lib.writeOut(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PostToolUse', additionalContext: wipNote } }));
    return;
  }
  const root = findRepoRoot(path.dirname(filePath));
  if (!root) return;
  const eolNote = createsFile(toolInput) ? matchNeighbourLineEndings(root, filePath) : null;
  if (eolNote) lib.log(HOOK, eolNote);

  const findings = [];
  const notChecked = [];
  // absolute, because a tool may run in another folder than the hook
  for (const { executable, args, cwd = root, kind, findingsOf, label, stdin } of plannedSteps(root, path.resolve(filePath))) {
    const result = lib.run(executable, args, { cwd, input: stdin, timeout: TOOL_TIMEOUT_MS });
    // a step with a stdin prints the file, or a part of it when it fails: not a message
    const output = `${stdin ? '' : result.stdout}${result.stderr}`.trim();
    const toolName = label || path.basename(executable);
    // a tool that could not start did not check the file either: the edit is not faulty
    if (result.status !== 0 && (isTimeout(result) || result.errorCode)) {
      const why = isTimeout(result) ? 'timeout' : lib.describeRunFailure(result);
      notChecked.push(`${toolName} not checked (${why})`);
      continue;
    }
    if (result.status !== 0 && NO_PARSER_MESSAGE.test(output)) {
      lib.log(HOOK, `${toolName} does not handle ${path.basename(filePath)}`);
      continue;
    }
    // what a lint step leaves after its fixes is a finding, like PSScriptAnalyzer's; any other failure is one of the tool
    const isLintFinding = kind === STEP_KIND.lint && result.status === 1 && output !== '';
    if (result.status !== 0 && !isLintFinding) {
      const firstLines = output.split(/\r?\n/).slice(0, MAX_REPORT_LINES).join('\n');
      lib.writeErr(`hook ${HOOK}: ${path.basename(executable)} failed on ${filePath} (exit ${result.status}):\n${firstLines}\n`);
      process.exit(2);
    }
    if (stdin && result.stdout !== '' && !stdin.equals(Buffer.from(result.stdout))) fs.writeFileSync(filePath, result.stdout);
    if (output && (kind === STEP_KIND.report || isLintFinding)) {
      // an output without a finding of the known form (a broken config) comes as it is
      const known = findingsOf ? findingsOf(result.stdout, filePath) : [];
      findings.push(...(known.length > 0 ? known : nonBlankLines(output)).map(line => ({ label: toolName, line })));
    } else if (output) {
      lib.log(HOOK, `${toolName}: ${output.split(/\r?\n/)[0]}`);
    }
  }

  // Findings may predate this edit, so they go to the model as context, not as a failure.
  const fresh = takeNewFindings(lib.field(input, 'session_id'), filePath, findings);
  const notes = [];
  if (fresh.length > 0) {
    const labels = [...new Set(fresh.map(finding => finding.label))].join(', ');
    const shown = fresh.slice(0, MAX_REPORT_LINES).map(finding => finding.line).join('\n');
    const more = fresh.length > MAX_REPORT_LINES ? `\n(+${fresh.length - MAX_REPORT_LINES} more)` : '';
    const repeated = findings.length - fresh.length > 0 ? `\n(${findings.length - fresh.length} earlier findings unchanged)` : '';
    notes.push(`${labels} findings in ${filePath} (information; may predate this edit):\n${shown}${more}${repeated}`);
  }
  notes.push(...notChecked.map(note => `${note} on ${filePath}`));
  if (notes.length > 0) {
    lib.writeOut(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PostToolUse', additionalContext: notes.join('\n') } }));
  }
});

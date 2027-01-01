// Prints the skeleton of a project map: projects, languages, entry points, scripts, configuration, tests, folders and what
// was left out. Strictly read-only. It opens only build files (package.json, justfile, ...); every other file is known by
// its name and size, so a secret file is named at most. Usage:
//   node map.mjs [<folder>] [--max-lines <n>]          the skeleton (default folder: the current one)
//   node map.mjs [<folder>] --against <map document>   what the document misses, and paths in it that are gone
// Exit: 0 ok, 1 missing folder or document, 2 bad arguments.
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';

const FAILED_EXIT_CODE = 1;
const USAGE_EXIT_CODE = 2;
const DEFAULT_MAX_LINES = 160;
const MINIMUM_MAX_LINES = 40;
const MAX_LINE_CHARS = 220;
const GIT_TIMEOUT_MS = 60000;
const GIT_MAX_BUFFER_BYTES = 256 * 1024 * 1024;
// A walk outside git stops here, so a wrong folder (a whole drive) cannot run for minutes.
const MAX_WALKED_FILES = 100000;
const MAX_BUILD_FILE_BYTES = 1024 * 1024;
const FOLDER_DEPTH = 2;
const TOP_LANGUAGES = 8;

// Folders whose content a tool makes, whatever stands beside them.
const GENERATED_FOLDERS = new Set(['node_modules', '__pycache__', '.venv', 'venv', '.next', '.nuxt', '.svelte-kit', '.turbo', '.gradle',
  '.pytest_cache', '.mypy_cache', '.ruff_cache', '.tox', '.godot', 'coverage', 'dist', 'DerivedData', 'bower_components']);
// Folders that are build output only beside the build file that writes them; elsewhere they can hold sources.
const OUTPUT_FOLDERS = {
  bin: /\.(cs|fs|vb)proj$/i,
  obj: /\.(cs|fs|vb)proj$/i,
  target: /^(Cargo\.toml|pom\.xml)$/,
  build: /^(package\.json|build\.gradle(\.kts)?|CMakeLists\.txt|pyproject\.toml|setup\.py)$/,
  out: /^(package\.json|CMakeLists\.txt)$/,
  Library: /^ProjectSettings$/,
};
const GENERATED_FILE = /(^|\/)(package-lock\.json|pnpm-lock\.yaml|yarn\.lock|uv\.lock|poetry\.lock|Cargo\.lock|composer\.lock|go\.sum|packages\.lock\.json)$|\.(min\.(js|css)|js\.map|css\.map|designer\.cs|g\.cs|pb\.go)$/i;
const VERSION_CONTROL_FOLDERS = new Set(['.git', '.hg', '.svn']);

const SECRET_FILE = /^(\.env(\..+)?|\.envrc|mise\.local\.toml|\.netrc|\.npmrc|\.pypirc|\.git-credentials|\.?credentials(\.json)?|auth\.json|secrets?\.(json|ya?ml|toml)|.+\.(pem|key|pfx|p12|ppk|kdbx|keystore|jks)|id_(rsa|dsa|ecdsa|ed25519))$/i;
const SECRET_TEMPLATE = /\.(example|sample|template|dist)$/i;

const PROJECT_FILE = /^(package\.json|pyproject\.toml|setup\.py|Cargo\.toml|go\.mod|pom\.xml|build\.gradle(\.kts)?|composer\.json|Gemfile|CMakeLists\.txt|project\.godot|pubspec\.yaml|Package\.swift|.+\.(cs|fs|vb)proj)$/;
const ENTRY_FILE = /^(main|index|app|server|cli|program|__main__|manage)\.(js|mjs|cjs|ts|tsx|jsx|py|go|rs|cs|java|kt|php|rb|c|cpp|swift|dart)$/i;
// An index file deeper than this is a module's own index, not where the program starts.
const MAX_ENTRY_DEPTH = 3;
const START_SCRIPT = /^(install|uninstall|setup|start|run|build|deploy|bootstrap)[^/]*\.(ps1|sh|cmd|bat)$/i;
const CONFIG_FILE = /^(.+\.config\.(js|cjs|mjs|ts|json)|tsconfig.*\.json|\.editorconfig|\.gitattributes|\.eslintrc.*|\.prettierrc.*|ruff\.toml|pytest\.ini|tox\.ini|mise\.toml|\.mise\.toml|docker-compose.*\.ya?ml|compose\.ya?ml|Dockerfile.*|appsettings.*\.json|Directory\.(Build|Packages)\.props|global\.json|\.gitlab-ci\.yml|renovate\.json|settings\.json|CLAUDE\.md|AGENTS\.md)$/i;
const CI_WORKFLOW = /(^|\/)\.github\/workflows\/[^/]+\.ya?ml$/;
const TEST_FILE = /(\.(test|spec)\.[^/]+$|(^|\/)test_[^/]+\.py$|_test\.(py|go|dart)$|Tests?\.(cs|java|kt|php)$|\.Tests\.ps1$|_spec\.rb$)/;
const DOCUMENT_FILE = /(^|\/)(README|ARCHITECTURE|DESIGN|CONTRIBUTING|CHANGELOG|MAP|MANUAL|HANDOFF)[^/]*\.(md|rst|txt)$/i;

const LANGUAGES = {
  js: 'JavaScript', mjs: 'JavaScript', cjs: 'JavaScript', jsx: 'JavaScript', ts: 'TypeScript', tsx: 'TypeScript', py: 'Python', cs: 'C#',
  fs: 'F#', vb: 'Visual Basic', java: 'Java', kt: 'Kotlin', go: 'Go', rs: 'Rust', c: 'C', h: 'C', cpp: 'C++', hpp: 'C++', rb: 'Ruby', php: 'PHP',
  swift: 'Swift', dart: 'Dart', gd: 'GDScript', lua: 'Lua', ps1: 'PowerShell', psm1: 'PowerShell', sh: 'Shell', bash: 'Shell', sql: 'SQL',
  html: 'HTML', css: 'CSS', scss: 'CSS', vue: 'Vue', svelte: 'Svelte', astro: 'Astro', md: 'Markdown', mdx: 'Markdown', xaml: 'XAML',
};

class UsageError extends Error {}
class FailedError extends Error {}

function parseArguments(argv) {
  const parsed = { folder: null, maxLines: DEFAULT_MAX_LINES, against: null };
  for (let index = 0; index < argv.length; index += 1) {
    const argument = argv[index];
    if (argument === '--max-lines' || argument === '--against') {
      const value = argv[index + 1];
      if (value === undefined) throw new UsageError(`${argument} needs a value`);
      if (argument === '--against') parsed.against = value;
      else parsed.maxLines = Number(value);
      index += 1;
    } else if (argument.startsWith('--')) throw new UsageError(`unknown option ${argument}`);
    else if (parsed.folder !== null) throw new UsageError('give one folder');
    else parsed.folder = argument;
  }
  if (!Number.isInteger(parsed.maxLines) || parsed.maxLines < MINIMUM_MAX_LINES) {
    throw new UsageError(`--max-lines needs a whole number from ${MINIMUM_MAX_LINES} up`);
  }
  return parsed;
}

// The output of a git command, or null when git is missing, fails or refuses the folder.
function gitOutput(folder, args) {
  const result = spawnSync('git', ['-C', folder, ...args], {
    encoding: 'utf8', timeout: GIT_TIMEOUT_MS, maxBuffer: GIT_MAX_BUFFER_BYTES, windowsHide: true,
    // status-like commands must not refresh the index: the script changes nothing
    env: { ...process.env, GIT_OPTIONAL_LOCKS: '0' },
  });
  return result.status === 0 ? result.stdout : null;
}

const zeroSeparated = (text) => (text ?? '').split('\0').filter(Boolean);
const baseNameOf = (filePath) => filePath.slice(filePath.lastIndexOf('/') + 1);
const folderOf = (filePath) => (filePath.includes('/') ? filePath.slice(0, filePath.lastIndexOf('/')) : '');
const isSecret = (filePath) => SECRET_FILE.test(baseNameOf(filePath)) && !SECRET_TEMPLATE.test(filePath);

function isGeneratedFolder(name, siblingNames) {
  if (GENERATED_FOLDERS.has(name)) return true;
  const buildFile = Object.hasOwn(OUTPUT_FOLDERS, name) ? OUTPUT_FOLDERS[name] : null;
  return buildFile !== null && siblingNames.some((sibling) => buildFile.test(sibling));
}

// A folder this user may not read counts as empty.
function readFolder(folder) {
  try {
    return fs.readdirSync(folder, { withFileTypes: true });
  } catch {
    return [];
  }
}

// Lists a git repository through git, so its own ignore rules count. Returns false when git cannot list it.
function collectFromGit(root, prefix, found) {
  const folder = path.join(root, prefix);
  const listed = gitOutput(folder, ['ls-files', '-z', '--cached', '--others', '--exclude-standard']);
  if (listed === null) return false;
  for (const name of new Set(zeroSeparated(listed))) addGitPath(root, prefix + name, found);
  const ignored = gitOutput(folder, ['ls-files', '-z', '--others', '--ignored', '--exclude-standard', '--directory']);
  for (const name of zeroSeparated(ignored)) {
    if (isSecret(name)) found.secrets.add(prefix + name);
    else found.leftOut.add(prefix + name);
  }
  return true;
}

function addGitPath(root, relativePath, found) {
  const cleanPath = relativePath.replace(/\/$/, '');
  const stat = fs.lstatSync(path.join(root, cleanPath), { throwIfNoEntry: false });
  if (!stat) return; // deleted in the work tree
  if (stat.isDirectory()) collectNestedRepository(root, cleanPath, found);
  else addFile(cleanPath, stat.size, found);
}

// A submodule or a repository inside the folder: git names it as one entry only.
function collectNestedRepository(root, relativePath, found) {
  found.repositories.add(relativePath);
  if (!collectFromGit(root, `${relativePath}/`, found)) collectFromDisk(root, relativePath, found);
}

function addFile(relativePath, size, found) {
  if (isSecret(relativePath)) found.secrets.add(relativePath);
  else found.files.push({ path: relativePath, size });
}

// Walks a folder that is no git repository. Links are not followed.
function collectFromDisk(root, relativePath, found) {
  const entries = readFolder(path.join(root, relativePath)).sort((first, second) => first.name.localeCompare(second.name));
  const names = entries.map((entry) => entry.name);
  for (const entry of entries) {
    if (found.files.length >= MAX_WALKED_FILES) {
      found.stoppedEarly = true;
      return;
    }
    const childPath = relativePath === '' ? entry.name : `${relativePath}/${entry.name}`;
    if (entry.isDirectory()) collectFolder(root, childPath, names, found);
    else if (entry.isFile()) addFile(childPath, fs.lstatSync(path.join(root, childPath), { throwIfNoEntry: false })?.size ?? 0, found);
  }
}

function collectFolder(root, relativePath, siblingNames, found) {
  const name = baseNameOf(relativePath);
  if (VERSION_CONTROL_FOLDERS.has(name)) return;
  if (isGeneratedFolder(name, siblingNames)) found.leftOut.add(`${relativePath}/`);
  else if (fs.existsSync(path.join(root, relativePath, '.git'))) collectNestedRepository(root, relativePath, found);
  else collectFromDisk(root, relativePath, found);
}

// Moves generated files and folders that git tracks (or does not ignore) from the files to what is left out.
function setGeneratedAside(found) {
  const namesByFolder = new Map();
  for (const file of found.files) {
    const parts = file.path.split('/');
    parts.forEach((part, index) => {
      const parent = parts.slice(0, index).join('/');
      if (!namesByFolder.has(parent)) namesByFolder.set(parent, new Set());
      namesByFolder.get(parent).add(part);
    });
  }
  const generatedFolderOf = (filePath) => {
    const parts = filePath.split('/').slice(0, -1);
    const index = parts.findIndex((part, position) => isGeneratedFolder(part, [...namesByFolder.get(parts.slice(0, position).join('/'))]));
    return index < 0 ? null : `${parts.slice(0, index + 1).join('/')}/`;
  };
  found.files = found.files.filter((file) => {
    const generated = generatedFolderOf(file.path) ?? (GENERATED_FILE.test(file.path) ? file.path : null);
    if (generated !== null) found.leftOut.add(generated);
    return generated === null;
  });
}

function collect(root) {
  const found = { files: [], secrets: new Set(), leftOut: new Set(), repositories: new Set(), stoppedEarly: false, commit: null, isGit: false };
  found.isGit = gitOutput(root, ['rev-parse', '--is-inside-work-tree'])?.trim() === 'true';
  if (found.isGit) found.commit = gitOutput(root, ['rev-parse', '--short', 'HEAD'])?.trim() ?? null;
  if (!found.isGit || !collectFromGit(root, '', found)) collectFromDisk(root, '', found);
  setGeneratedAside(found);
  found.files.sort((first, second) => first.path.localeCompare(second.path));
  return found;
}

function readBuildFile(root, file) {
  if (file.size > MAX_BUILD_FILE_BYTES) return '';
  return fs.readFileSync(path.join(root, file.path), 'utf8').replace(/^\uFEFF/, '').replace(/\r\n/g, '\n');
}

function parsePackageJson(text) {
  try {
    const parsed = JSON.parse(text);
    return parsed !== null && typeof parsed === 'object' ? parsed : {};
  } catch {
    return {};
  }
}

// The keys of one TOML table, or the names of its sub-tables ("[tasks.build]").
function tomlNames(text, table) {
  const names = [];
  let currentTable = '';
  for (const line of text.split('\n')) {
    const header = /^\s*\[([^\]]+)\]/.exec(line);
    if (header) {
      currentTable = header[1].trim();
      if (currentTable.startsWith(`${table}.`)) names.push(currentTable.slice(table.length + 1).replace(/"/g, ''));
      continue;
    }
    const key = /^\s*"?([\w.:-]+)"?\s*=/.exec(line);
    if (key && currentTable === table) names.push(key[1]);
  }
  return names;
}

const matchedNames = (text, pattern) => [...text.matchAll(pattern)].map((match) => match[1]);

// Which names a build file offers to run. Only names: a command line could hold a password.
const TASK_READERS = [
  { file: /^package\.json$/, read: (text) => Object.keys(parsePackageJson(text).scripts ?? {}) },
  { file: /^\.?justfile$/i, read: (text) => matchedNames(text, /^@?([A-Za-z][\w-]*)(?:[ \t][^:\n]*)?:(?!=)/gm) },
  { file: /^\.?mise\.toml$/, read: (text) => tomlNames(text, 'tasks') },
  { file: /^(GNU)?makefile$/i, read: (text) => matchedNames(text, /^([A-Za-z][\w-]*)[ \t]*:(?![=:])/gm) },
  { file: /^pyproject\.toml$/, read: (text) => [...tomlNames(text, 'project.scripts'), ...tomlNames(text, 'tool.poetry.scripts')] },
  { file: /^Taskfile\.ya?ml$/i, read: (text) => matchedNames(text.split(/^tasks:/m)[1] ?? '', /^ {2}([\w:-]+):/gm) },
];

function taskLines(root, files) {
  const lines = [];
  for (const file of files) {
    const reader = TASK_READERS.find((candidate) => candidate.file.test(baseNameOf(file.path)));
    const names = reader ? [...new Set(reader.read(readBuildFile(root, file)))] : [];
    if (names.length > 0) lines.push(`${file.path}: ${names.join(', ')}`);
  }
  return lines;
}

// The files package.json starts from: main, module and bin.
function packageEntries(root, file) {
  const parsed = parsePackageJson(readBuildFile(root, file));
  const bins = typeof parsed.bin === 'string' ? [parsed.bin] : Object.values(parsed.bin ?? {});
  const named = [['main', parsed.main], ['module', parsed.module], ...bins.map((target) => ['bin', target])];
  return named.filter(([, target]) => typeof target === 'string')
    .map(([field, target]) => [path.posix.join(folderOf(file.path), target), `${field} in ${file.path}`]);
}

function entryLines(root, files) {
  const reasons = new Map();
  for (const file of files.filter((candidate) => baseNameOf(candidate.path) === 'package.json')) {
    for (const [entryPath, reason] of packageEntries(root, file)) if (!reasons.has(entryPath)) reasons.set(entryPath, reason);
  }
  for (const file of files) {
    if (reasons.has(file.path) || TEST_FILE.test(file.path)) continue;
    const name = baseNameOf(file.path);
    const depth = file.path.split('/').length - 1;
    if (ENTRY_FILE.test(name) && depth <= MAX_ENTRY_DEPTH) reasons.set(file.path, 'by its name');
    else if (START_SCRIPT.test(name) && depth <= 1) reasons.set(file.path, 'script to start by hand');
  }
  const depthOf = (entryPath) => entryPath.split('/').length;
  return [...reasons].sort((first, second) => depthOf(first[0]) - depthOf(second[0]) || first[0].localeCompare(second[0]))
    .map(([entryPath, reason]) => `${entryPath} (${reason})`);
}

function projectLines(files, repositories) {
  const factsByFolder = new Map([...repositories].map((folder) => [folder, []]));
  for (const file of files) {
    if (!PROJECT_FILE.test(baseNameOf(file.path))) continue;
    const folder = folderOf(file.path);
    if (!factsByFolder.has(folder)) factsByFolder.set(folder, []);
    factsByFolder.get(folder).push(baseNameOf(file.path));
  }
  return [...factsByFolder].sort((first, second) => first[0].localeCompare(second[0])).map(([folder, names]) => {
    const facts = repositories.has(folder) ? [...names, 'own git repository'] : names;
    return `${folder === '' ? '.' : folder}/ (${facts.join(', ')})`;
  });
}

function sizeText(bytes) {
  if (bytes < 1024) return `${bytes} B`;
  const kilobytes = bytes / 1024;
  return kilobytes < 1024 ? `${Math.round(kilobytes)} KB` : `${(kilobytes / 1024).toFixed(1)} MB`;
}

const totalSize = (files) => files.reduce((sum, file) => sum + file.size, 0);
const fileCountText = (count) => `${count} ${count === 1 ? 'file' : 'files'}`;

// [language, files] pairs, the largest first.
function byLanguage(files) {
  const groups = new Map();
  for (const file of files) {
    const extension = /\.([^./]+)$/.exec(file.path)?.[1].toLowerCase();
    const language = LANGUAGES[extension];
    if (!language) continue;
    if (!groups.has(language)) groups.set(language, []);
    groups.get(language).push(file);
  }
  return [...groups].sort((first, second) => totalSize(second[1]) - totalSize(first[1]));
}

// Every folder down to FOLDER_DEPTH with what lies in and below it.
function folderGroups(files) {
  const groups = new Map();
  for (const file of files) {
    const parts = file.path.split('/').slice(0, -1);
    for (let depth = 1; depth <= Math.min(parts.length, FOLDER_DEPTH); depth += 1) {
      const folder = parts.slice(0, depth).join('/');
      if (!groups.has(folder)) groups.set(folder, []);
      groups.get(folder).push(file);
    }
  }
  return groups;
}

// Folders in tree order. When they do not all fit, the top folders stay and the largest folders below them fill the rest.
function folderLines(files, limit) {
  const all = [...folderGroups(files)];
  const isTop = ([folder]) => !folder.includes('/');
  const inner = all.filter((group) => !isTop(group)).sort((first, second) => totalSize(second[1]) - totalSize(first[1]));
  const topFolders = all.filter(isTop);
  const innerLimit = all.length <= limit ? inner.length : Math.max(0, limit - topFolders.length);
  const shown = [...topFolders, ...inner.slice(0, innerLimit)].sort((first, second) => first[0].localeCompare(second[0]));
  const lines = shown.map(([folder, inside]) => {
    const language = byLanguage(inside)[0]?.[0];
    return `${folder}/ - ${fileCountText(inside.length)}, ${sizeText(totalSize(inside))}${language ? `, mostly ${language}` : ''}`;
  });
  return { lines, hidden: all.length - shown.length };
}

function testLines(files) {
  const testFiles = files.filter((file) => TEST_FILE.test(file.path));
  if (testFiles.length === 0) return [];
  const counts = new Map();
  for (const file of testFiles) {
    const folder = file.path.split('/').slice(0, -1).slice(0, FOLDER_DEPTH).join('/');
    counts.set(folder, (counts.get(folder) ?? 0) + 1);
  }
  const folders = [...counts].sort((first, second) => second[1] - first[1]);
  return [`${testFiles.length} test ${testFiles.length === 1 ? 'file' : 'files'}`, ...folders.map(([folder, count]) => `${folder === '' ? '.' : folder}/ - ${count}`)];
}

const shorten = (line) => (line.length <= MAX_LINE_CHARS ? line : `${line.slice(0, MAX_LINE_CHARS - 3)}...`);

// One section: at most `limit` entries, then how many were cut. `hidden` counts entries that were left out before.
function sectionLines(title, entries, limit, hidden = 0) {
  if (entries.length === 0) return [];
  const shown = entries.length <= limit ? entries : entries.slice(0, limit - 1);
  const cut = entries.length - shown.length + hidden;
  const cutLine = cut > 0 ? [`- and ${cut} more`] : [];
  return ['', `## ${title}`, ...shown.map((entry) => shorten(`- ${entry}`)), ...cutLine];
}

// Shares of the lines left after the headings (nine sections with three extra lines each, and the three head lines).
const SECTION_SHARES = { projects: 0.14, entries: 0.14, tasks: 0.1, configuration: 0.1, tests: 0.08, folders: 0.24, documents: 0.08, secrets: 0.05, leftOut: 0.07 };
const HEADING_LINES = 30;

function skeleton(root, found, maxLines) {
  const { files } = found;
  const limitOf = (name) => Math.max(1, Math.floor((maxLines - HEADING_LINES) * SECTION_SHARES[name]));
  const pathsMatching = (matches) => files.map((file) => file.path).filter(matches);
  const languages = byLanguage(files).slice(0, TOP_LANGUAGES).map(([language, inside]) => `${language} ${fileCountText(inside.length)} ${sizeText(totalSize(inside))}`);
  const gitText = found.isGit ? `git repository at ${found.commit ?? 'no commit yet'}` : 'no git repository';
  const folders = folderLines(files, limitOf('folders'));
  return [
    shorten(`# Map skeleton: ${path.basename(root)}`),
    `${gitText}; ${fileCountText(files.length)}, ${sizeText(totalSize(files))}${found.stoppedEarly ? ` (stopped at ${MAX_WALKED_FILES} files: map a smaller folder)` : ''}`,
    shorten(`Languages: ${languages.join(', ') || 'none known'}`),
    ...sectionLines('Projects', projectLines(files, found.repositories), limitOf('projects')),
    ...sectionLines('Entry points', entryLines(root, files), limitOf('entries')),
    ...sectionLines('Scripts and tasks', taskLines(root, files), limitOf('tasks')),
    ...sectionLines('Configuration', pathsMatching((filePath) => CONFIG_FILE.test(baseNameOf(filePath)) || CI_WORKFLOW.test(filePath)), limitOf('configuration')),
    ...sectionLines('Tests', testLines(files), limitOf('tests')),
    ...sectionLines('Folders', folders.lines, limitOf('folders'), folders.hidden),
    ...sectionLines('Documents', pathsMatching((filePath) => DOCUMENT_FILE.test(filePath)), limitOf('documents')),
    ...sectionLines('Secret files (never open them)', [...found.secrets].sort(), limitOf('secrets')),
    ...sectionLines('Left out (generated or ignored)', [...found.leftOut].sort(), limitOf('leftOut')),
  ];
}

// The paths a map document names in backticks: with a slash, without spaces, wildcards, placeholders or a web address.
function pathsInDocument(text) {
  const quoted = [...text.matchAll(/`([^`\n]+)`/g)].map((match) => match[1]);
  const isPath = (word) => word.includes('/') && !/[\s*<>{}$|]|:\/\/|^[/~@-]/.test(word);
  return [...new Set(quoted.filter(isPath).map((word) => word.replace(/^\.\//, '')))];
}

function comparison(root, found, documentPath) {
  if (!fs.existsSync(documentPath)) throw new FailedError(`no such map document: ${documentPath}`);
  const text = fs.readFileSync(documentPath, 'utf8');
  const named = pathsInDocument(text);
  const existsOnDisk = (name) => fs.existsSync(path.join(root, name)) || fs.existsSync(path.join(path.dirname(documentPath), name));
  // A table under a heading "core/" may name "hooks/lib.js": a path that ends some file's path is no lost one.
  const slashedFiles = found.files.map((file) => `/${file.path}`);
  const isPartOfAPath = (name) => slashedFiles.some((filePath) => (name.endsWith('/') ? filePath.includes(`/${name}`) : filePath.endsWith(`/${name}`)));
  const gone = named.filter((name) => !existsOnDisk(name) && !isPartOfAPath(name)).map((name) => `gone: ${name}`);
  const topFolders = [...folderGroups(found.files).keys()].filter((folder) => !folder.includes('/'));
  const missing = topFolders.filter((folder) => !named.some((name) => name.startsWith(`${folder}/`)));
  const lines = [...gone, ...missing.map((folder) => `not in the map: ${folder}/`)];
  return lines.length > 0 ? lines : ['map: every main folder is named and every path exists'];
}

function main() {
  const parsed = parseArguments(process.argv.slice(2));
  const root = path.resolve(parsed.folder ?? '.');
  if (!fs.statSync(root, { throwIfNoEntry: false })?.isDirectory()) throw new FailedError(`no such folder: ${root}`);
  const found = collect(root);
  const lines = parsed.against === null ? skeleton(root, found, parsed.maxLines) : comparison(root, found, path.resolve(parsed.against));
  process.stdout.write(`${lines.join('\n')}\n`);
}

try {
  main();
} catch (error) {
  process.stderr.write(`map: ${String(error.message).split('\n')[0]}\n`);
  process.exitCode = error instanceof UsageError ? USAGE_EXIT_CODE : FAILED_EXIT_CODE;
}

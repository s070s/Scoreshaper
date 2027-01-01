// Prints the test, analysis and profiling plan for a project, with no reasoning needed: which stacks its files show,
// the guides to read, and per role (tests, coverage, mutation, analyze, security, secrets, sast, outdated, cpu, memory,
// benchmark, load, page) the first tool that is ready here with its command, plus the tools still missing and how to
// install them. Options of a role that do different jobs carry a "kind" in stacks.json (types, lint, format): each kind
// gets its first ready tool, or every tool of it that the project declares. Usage:
//   node plan.mjs [project folder] [--roles tests,analyze]
// --roles prints only those roles (names as in stacks.json), anywhere in the arguments; the folder is the one other
// argument and defaults to '.'.
// Exit code: 0, or 1 when the folder does not exist, a role or an option is unknown, or a second folder is given.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const SCRIPT_DIR = path.dirname(fileURLToPath(import.meta.url));
const SKILL_DIR = path.dirname(SCRIPT_DIR);
const SKILLS_DIR = path.dirname(SKILL_DIR);
// The client's config dir (where install.ps1 writes pc-profile.json): its own environment variable, else the defaults in
// order (a leading $NAME is that environment variable, skipped when unset; ~ is the home folder).
// Skills can live apart from the hooks (one client installs its skills outside its config folder), so this file reads the profile itself.
const CONFIG_DIR_ENV = 'CLAUDE_CONFIG_DIR';
const CONFIG_DIR_DEFAULTS = '~/.claude'.split('|');
const STACKS_PATH = path.join(SKILL_DIR, 'stacks.json');
const INVENTORY_PATH = path.join(SKILLS_DIR, 'fresh-pc-setup', 'inventory.json');
const SETUP_PATH = path.join(SKILLS_DIR, 'fresh-pc-setup', 'scripts', 'setup.ps1');
const GUIDES_DIR = path.join(SKILLS_DIR, 'tech-guides');
const USAGE_TEXT = 'usage: node plan.mjs [project folder] [--roles tests,analyze]';
// Markers deeper than this are a vendored or sample project, not the app.
const MAX_MARKER_DEPTH = 3;
// Dependency, build, cache and generated-report folders: their files never mark a stack.
const SKIPPED_FOLDERS = new Set([
  'node_modules', '.git', '.venv', 'venv', 'bin', 'obj', 'target', 'build', 'dist', 'out', '.next', 'Library', 'Temp',
  '.godot', 'coverage', 'htmlcov', '_build', 'site', '__pycache__', '.tox', '.pytest_cache', '.mypy_cache', 'vendor',
  'third_party', '.vs', '.idea',
]);
// stands for "the project uses Yarn 2 or newer" in the "when" and "unless" lists of stacks.json
const MODERN_YARN = 'yarn@2+';
const NODE_BIN_FOLDER = path.join('node_modules', '.bin');
const LOCAL_BIN_FOLDERS = [NODE_BIN_FOLDER, path.join('.venv', 'Scripts'), path.join('.venv', 'bin')];
const UNITY_HUB_EDITORS = path.join(process.env.ProgramFiles || 'C:\\Program Files', 'Unity', 'Hub', 'Editor');
// <temp> in commands: the perf output folder, with forward slashes so the same path works in pwsh and Git Bash.
const PERF_DIR = path.join(os.tmpdir(), 'claude', 'perf').split(path.sep).join('/');
// The Microsoft Store's python.exe and python3.exe aliases point here when no Python is installed.
const PYTHON_STORE_STUB = 'appinstallerpythonredirector.exe';

// One default config dir with its $NAME or ~ start filled in; null when it needs an unset variable.
function expandConfigDir(template) {
  if (template.startsWith('~')) return path.join(os.homedir(), template.slice(1));
  const variable = /^\$(\w+)/.exec(template);
  if (!variable) return template;
  const value = process.env[variable[1]];
  return value ? path.join(value, template.slice(variable[0].length)) : null;
}

// The config dirs to look in: the client's variable, then each default.
function configDirCandidates() {
  return [process.env[CONFIG_DIR_ENV], ...CONFIG_DIR_DEFAULTS.map(expandConfigDir)].filter(Boolean);
}

// The PC profile (hardware, chosen optional tools) of the first config dir that holds a readable one; an empty object
// when none does.
function readPcProfile() {
  for (const configDir of configDirCandidates()) {
    try {
      const profile = readJson(path.join(configDir, 'pc-profile.json'));
      if (profile && typeof profile === 'object') return profile;
    } catch {
      // missing or unreadable here: try the next folder
    }
  }
  return {};
}

function readJson(filePath) {
  return JSON.parse(fs.readFileSync(filePath, 'utf8').replace(/^\uFEFF/, ''));
}

function readText(filePath) {
  try {
    return fs.readFileSync(filePath, 'utf8');
  } catch {
    return '';
  }
}

function fileName(file) {
  return file.slice(file.lastIndexOf('/') + 1);
}

// A name pattern with * wildcards (*.csproj, next.config.*, requirements*.txt), compared case-insensitively.
function nameMatches(pattern, name) {
  const expression = pattern.split('*').map(part => part.replace(/[.+?^${}()|[\]\\]/g, '\\$&')).join('.*');
  return new RegExp(`^${expression}$`, 'i').test(name);
}

// A packages folder that NuGet filled: packages/<id>.<version>/ with the .nupkg file in it. In a JavaScript monorepo a
// folder of that name holds the project's own code.
function isNugetFolder(folder) {
  if (path.basename(folder) !== 'packages') return false;
  try {
    return fs.readdirSync(folder, { withFileTypes: true })
      .some(entry => entry.isDirectory() && fs.readdirSync(path.join(folder, entry.name)).some(name => /\.nupkg$/i.test(name)));
  } catch {
    return false;
  }
}

// Every file under the project, as paths relative to it with forward slashes, down to MAX_MARKER_DEPTH folders.
// Symbolic links are not followed, so a link loop cannot recurse.
function projectFiles(projectDir) {
  const found = [];
  const visit = (directory, depth) => {
    let entries;
    try {
      entries = fs.readdirSync(directory, { withFileTypes: true });
    } catch {
      return;
    }
    for (const entry of entries) {
      const fullPath = path.join(directory, entry.name);
      if (entry.isFile()) found.push(path.relative(projectDir, fullPath).split(path.sep).join('/'));
      else if (entry.isDirectory() && depth < MAX_MARKER_DEPTH && !SKIPPED_FOLDERS.has(entry.name) && !isNugetFolder(fullPath)) visit(fullPath, depth + 1);
    }
  };
  visit(projectDir, 0);
  return found;
}

// A marker is a name pattern (package.json, *.csproj), a root-only name (/index.html) or a path from a project root
// (ProjectSettings/ProjectVersion.txt); it returns the folder of the shallowest file it matches, or null.
function markerFolder(marker, files) {
  const rootOnly = marker.startsWith('/');
  const isPath = !rootOnly && marker.includes('/');
  const matches = file => {
    if (rootOnly) return !file.includes('/') && nameMatches(marker.slice(1), file);
    if (isPath) return file === marker || file.endsWith(`/${marker}`);
    return nameMatches(marker, fileName(file));
  };
  const depth = file => file.split('/').length;
  const file = files.filter(matches).sort((first, second) => depth(first) - depth(second))[0];
  if (file === undefined) return null;
  if (!isPath) return path.posix.dirname(file);
  return file.slice(0, file.length - marker.length).replace(/\/$/, '') || '.';
}

// One entry per stack found: the shallowest folder any of its markers shows (a root .sln beats src/App/App.csproj).
// A stack flagged "always" (tools every repository gets: secret and vulnerability scanners) is listed at the root.
function detectStacks(stacks, files) {
  const detected = [];
  const depth = folder => (folder === '.' ? 0 : folder.split('/').length);
  for (const stack of stacks) {
    if (stack.always) {
      detected.push({ stack, folder: '.', marker: 'always' });
      continue;
    }
    const found = stack.markers
      .map(marker => ({ stack, folder: markerFolder(marker, files), marker }))
      .filter(entry => entry.folder !== null)
      .sort((first, second) => depth(first.folder) - depth(second.folder));
    if (found.length > 0) detected.push(found[0]);
  }
  return detected;
}

// Package names compare case-insensitively, with - and _ alike (Python normalizes them so).
function normalizeName(name) {
  return name.toLowerCase().replace(/_/g, '-');
}

function withoutComments(text, marker) {
  return text.split('\n').map(line => line.split(marker)[0]).join('\n');
}

// A TOML file as its tables: [{ header: 'project.optional-dependencies', lines: [...] }], comments removed; the
// lines before the first header belong to header ''. Enough for dependency tables, not a full TOML parser.
function tomlTables(text) {
  const tables = [{ header: '', lines: [] }];
  for (const rawLine of text.replace(/\r\n/g, '\n').split('\n')) {
    const line = rawLine.replace(/\s+#.*$|^#.*$/, '');
    const header = /^\s*\[\[?\s*([^\]]+?)\s*\]\]?\s*$/.exec(line);
    if (header) tables.push({ header: header[1].replace(/["']/g, ''), lines: [] });
    else tables.at(-1).lines.push(line);
  }
  return tables;
}

// The requirements of setup.cfg: the indented lines, or the value itself, of the *_require(s) keys in [options], and
// every list in [options.extras_require].
function setupCfgDependencies(text) {
  const names = [];
  for (const table of tomlTables(text)) {
    if (!['options', 'options.extras_require'].includes(table.header)) continue;
    let listed = false;
    for (const line of table.lines) {
      const entry = /^([^\s=:][^=:]*?)\s*[=:](.*)$/.exec(line);
      if (entry) listed = table.header === 'options.extras_require' || /^(?:install|setup|tests)[_-]requires?$/.test(entry[1]);
      if (listed) names.push(requirementName(entry ? entry[2] : line));
    }
  }
  return names;
}

// The requirements written out in a setup.py: the strings in the [list] or {dictionary} of its *_require(s) arguments,
// without the dictionary's keys (the names of extras).
function setupPyDependencies(source) {
  const names = [];
  const argument = /\b(?:install|setup|tests|extras)_requires?\s*=\s*(\[(?:[^\]"']|"[^"]*"|'[^']*')*\]|\{(?:[^}"']|"[^"]*"|'[^']*')*\})/g;
  for (const [, value] of withoutComments(source, '#').matchAll(argument)) {
    for (const [, , text, colon] of value.matchAll(/(["'])(.*?)\1(\s*:)?/g)) if (!colon) names.push(requirementName(text));
  }
  return names;
}

// Keys of the package tables of a Pipfile.
function pipfileDependencies(text) {
  return tomlTables(text).filter(table => ['packages', 'dev-packages'].includes(table.header))
    .flatMap(table => table.lines.map(line => TOML_KEY.exec(line)?.[1]));
}

const TOML_KEY = /^\s*["']?([A-Za-z0-9][A-Za-z0-9._-]*)["']?\s*=/;

// The quoted strings of every array value in the lines, keyed by the array's key; a ] inside a quoted string
// (coverage[toml]) does not end the array.
function tomlArrays(lines) {
  const arrays = new Map();
  let key = null;
  for (const line of lines) {
    let rest = line;
    const start = TOML_KEY.exec(line);
    if (key === null && start && /=\s*\[/.test(line)) {
      key = start[1];
      arrays.set(key, []);
      rest = line.slice(line.indexOf('[') + 1);
    }
    if (key === null) continue;
    for (const match of rest.matchAll(/"([^"]*)"|'([^']*)'|(\])/g)) {
      if (match[3]) {
        key = null;
        break;
      }
      arrays.get(key).push(match[1] ?? match[2]);
    }
  }
  return arrays;
}

function requirementName(requirement) {
  return /^\s*([A-Za-z0-9][A-Za-z0-9._-]*)/.exec(requirement)?.[1];
}

// PEP 621 dependencies, optional dependencies, PEP 735 dependency groups, uv's and PDM's dev dependencies and Poetry
// dependency tables only: keywords, scripts and tool settings are not dependencies.
function pyprojectDependencies(text) {
  const names = [];
  for (const table of tomlTables(text)) {
    const arrays = tomlArrays(table.lines);
    if (table.header === 'project') names.push(...(arrays.get('dependencies') || []).map(requirementName));
    if (table.header === 'tool.uv') names.push(...(arrays.get('dev-dependencies') || []).map(requirementName));
    const groupTables = ['project.optional-dependencies', 'dependency-groups', 'tool.pdm.dev-dependencies'];
    if (groupTables.includes(table.header)) {
      for (const values of arrays.values()) names.push(...values.map(requirementName));
    }
    if (/^tool\.poetry(\.group\.[^.]+)?\.(dev-)?dependencies$/.test(table.header)) {
      for (const line of table.lines) names.push(TOML_KEY.exec(line)?.[1]);
    }
  }
  return names;
}

// Keys of [dependencies], [dev-dependencies], [build-dependencies] (also under target.<cfg>.), and the
// [dependencies.<name>] table form; [package] and [features] keys are not dependencies.
function cargoDependencies(text) {
  const names = [];
  for (const table of tomlTables(text)) {
    const named = /(?:^|\.)(?:dev-|build-)?dependencies\.([A-Za-z0-9_-]+)$/.exec(table.header);
    if (named) names.push(named[1]);
    else if (/(?:^|\.)(?:dev-|build-)?dependencies$/.test(table.header)) {
      for (const line of table.lines) names.push(TOML_KEY.exec(line)?.[1]);
    }
  }
  return names;
}

// Names a manifest declares as dependencies, read by its format; comments, scripts and other text do not count.
function declaredNames(name, text) {
  const names = [];
  const collect = (pattern, source) => {
    for (const match of source.matchAll(pattern)) names.push(match[1]);
  };
  if (name === 'package.json') {
    try {
      const manifest = JSON.parse(text.replace(/^\uFEFF/, ''));
      for (const field of ['dependencies', 'devDependencies', 'peerDependencies', 'optionalDependencies']) {
        names.push(...Object.keys((manifest && manifest[field]) || {}));
      }
    } catch {
      // a malformed package.json declares nothing
    }
  } else if (/\.(cs|fs)proj$|\.props$/i.test(name)) {
    const source = text.replace(/<!--[\s\S]*?-->/g, '');
    collect(/<(?:Package(?:Reference|Version)|FrameworkReference)\s+[^>]*?Include="([^"]+)"/gi, source);
    collect(/<Project\s+[^>]*?Sdk="([^"/]+)/gi, source);
  } else if (/^requirements.*\.txt$/i.test(name)) {
    collect(/^\s*([A-Za-z0-9][A-Za-z0-9._-]*)/gm, withoutComments(text, '#'));
  } else if (name === 'pyproject.toml') {
    names.push(...pyprojectDependencies(text));
  } else if (name === 'setup.cfg') {
    names.push(...setupCfgDependencies(text));
  } else if (name === 'setup.py') {
    names.push(...setupPyDependencies(text));
  } else if (name === 'Pipfile') {
    names.push(...pipfileDependencies(text));
  } else if (name === 'Cargo.toml') {
    names.push(...cargoDependencies(text));
  } else if (name === 'CMakeLists.txt') {
    const source = withoutComments(text, '#');
    collect(/find_package\s*\(\s*([A-Za-z0-9_-]+)/gi, source);
    collect(/\b([A-Za-z0-9_-]+)::/g, source);
  } else if (name === 'vcpkg.json') {
    try {
      for (const entry of JSON.parse(text).dependencies || []) names.push(typeof entry === 'string' ? entry : entry.name);
    } catch {
      // a malformed vcpkg.json declares nothing
    }
  } else if (name === 'conanfile.txt') {
    collect(/^\s*([A-Za-z0-9_.-]+)\//gm, withoutComments(text, '#'));
  }
  return names.filter(Boolean).map(normalizeName);
}

// The dependencies the stack's own manifests (stacks.json "manifests") declare in its folder or below; a pattern
// with a leading / counts only directly in the stack's folder (a nested package.json is another package), one with a
// leading .../ also in the folders above it (MSBuild reads its Directory.*.props files there). withNested counts the
// nested packages too.
function declaredDependencies(stack, projectDir, files, folder, withNested = false) {
  const declared = new Set();
  for (const file of manifestFiles(stack, files, folder, withNested)) {
    for (const dependency of declaredNames(fileName(file), readText(path.join(projectDir, file)))) declared.add(dependency);
  }
  return declared;
}

// The manifests of the stack in <folder>, and those of the folders above it where the pattern allows them.
function manifestFiles(stack, files, folder, withNested) {
  const prefix = folder === '.' ? '' : `${folder}/`;
  const isManifest = file => (stack.manifests || []).some(pattern => {
    const fileFolder = path.posix.dirname(file);
    const isAbove = fileFolder === '.' || prefix.startsWith(`${fileFolder}/`);
    if (pattern.startsWith('.../') && isAbove) return nameMatches(pattern.slice('.../'.length), fileName(file));
    if (!file.startsWith(prefix)) return false;
    const relative = file.slice(prefix.length);
    if (pattern.startsWith('/') && !withNested) return !relative.includes('/') && nameMatches(pattern.slice(1), relative);
    return nameMatches(pattern.replace(/^(\.\.\.)?\//, ''), fileName(file));
  });
  return files.filter(isManifest);
}

function executableNames(bin) {
  if (process.platform !== 'win32') return [bin];
  const extensions = (process.env.PATHEXT || '.EXE;.CMD;.BAT;.COM').split(';').filter(Boolean);
  return [bin, ...extensions.map(extension => bin + extension.toLowerCase())];
}

// A real program: a non-empty file, or a Microsoft Store alias (stat fails on those) that points at an installed
// app, not at the Store's "install Python" redirector.
function isProgram(filePath) {
  try {
    return fs.statSync(filePath).size > 0;
  } catch {
    try {
      return !fs.readlinkSync(filePath).toLowerCase().endsWith(PYTHON_STORE_STUB);
    } catch {
      return false;
    }
  }
}

// Where a program really lives: the end of its links. realpath fails on a Store alias (stat is denied) and on a
// dangling link, so those give their link target, and anything else the path itself.
function programTarget(filePath) {
  try {
    return fs.realpathSync(filePath);
  } catch {
    try {
      return path.resolve(path.dirname(filePath), fs.readlinkSync(filePath));
    } catch {
      return filePath;
    }
  }
}

// The file names of a folder, read once per run (lowercase on Windows, where names ignore case); empty when the
// folder is missing. Testing names against this set replaces a stat call per name and folder.
const folderListings = new Map();
function folderNames(folder) {
  if (!folderListings.has(folder)) {
    let names = [];
    try {
      names = fs.readdirSync(folder);
    } catch {
      names = [];
    }
    folderListings.set(folder, new Set(process.platform === 'win32' ? names.map(name => name.toLowerCase()) : names));
  }
  return folderListings.get(folder);
}

// The first program file for bin in the folders, or null. Only a name the folder lists is stat'ed (isProgram).
function findProgram(bin, folders) {
  const names = executableNames(bin);
  for (const folder of folders) {
    const listed = folderNames(folder);
    const found = names
      .filter(name => listed.has(process.platform === 'win32' ? name.toLowerCase() : name))
      .map(name => path.join(folder, name))
      .find(isProgram);
    if (found) return found;
  }
  return null;
}

function onPath(bin, folders) {
  return findProgram(bin, folders) !== null;
}

// PowerShell module folders: PSModulePath plus the PowerShell 7 defaults, since a PSModulePath inherited from Git Bash
// or Windows PowerShell lacks them: Documents\PowerShell\Modules (Documents may live under OneDrive), $PSHOME\Modules
// and the all-users folder beside $PSHOME (Program Files\PowerShell\Modules), found from the pwsh on PATH.
function moduleFolders(binFolders) {
  const documentsFolders = [os.homedir(), process.env.OneDrive].filter(Boolean).map(base => path.join(base, 'Documents', 'PowerShell', 'Modules'));
  const pwsh = findProgram('pwsh', binFolders);
  const powershellHome = pwsh && path.dirname(programTarget(pwsh));
  const installFolders = powershellHome ? [path.join(powershellHome, 'Modules'), path.join(path.dirname(powershellHome), 'Modules')] : [];
  const fromEnvironment = (process.env.PSModulePath || '').split(path.delimiter).filter(Boolean);
  return [...fromEnvironment, ...documentsFolders, ...installFolders];
}

// A module is installed when one of its version folders (Pester\5.7.1) has at least the required major version.
function hasModule(module, binFolders) {
  return moduleFolders(binFolders).some(folder => {
    try {
      return fs.readdirSync(path.join(folder, module.name)).some(version => Number.parseInt(version, 10) >= module.minimumMajor);
    } catch {
      return false;
    }
  });
}

// Unity.exe is not on PATH: the Hub installs each editor under Editor\<version>, the version the project names.
function unityEditor(stackDir) {
  const text = readText(path.join(stackDir, 'ProjectSettings', 'ProjectVersion.txt'));
  const version = /m_EditorVersion:\s*(\S+)/.exec(text)?.[1];
  const editor = version && path.join(UNITY_HUB_EDITORS, version, 'Editor', 'Unity.exe');
  return editor && fs.existsSync(editor) ? editor : null;
}

// What an option still lacks here; an empty list means it is ready. A missing file means the option does not
// apply to this project (npm audit without package-lock.json), so it is never proposed.
function missingParts(option, context) {
  const missing = [];
  for (const bin of [].concat(option.bin || [])) {
    if (bin === 'Unity') {
      if (!context.unityEditor) missing.push({ kind: 'program', bin, text: 'the Unity editor ProjectVersion.txt names (Unity Hub)' });
    } else if (!onPath(bin, context.binFolders)) {
      missing.push({ kind: 'program', bin, text: `program ${bin}` });
    }
  }
  if (option.module && !hasModule(option.module, context.binFolders)) {
    missing.push({ kind: 'program', text: `PowerShell module ${option.module.name} ${option.module.minimumMajor}+` });
  }
  if (option.dependency && !context.declared.has(normalizeName(option.dependency))) {
    missing.push({ kind: 'dependency', text: `project dependency ${option.dependency}` });
  }
  if (option.path && !fs.existsSync(path.join(context.stackDir, option.path))) missing.push({ kind: 'file', text: `file ${option.path}` });
  return missing;
}

// A fallback (node --test) does not apply when the project declares the tool it stands in for (vitest, "unless");
// a runner's own option applies only when the project declares that runner ("when").
function applies(option, context) {
  const isDeclared = dependency => context.declared.has(normalizeName(dependency));
  if ((option.unless || []).some(isDeclared)) return false;
  return !option.when || option.when.some(isDeclared);
}

// The package an option's program comes from when the project installs it (node_modules/.bin), else null: always
// for projectBin options, and for "package" options (tsc from typescript) once the project declares that package.
function projectPackage(option, context) {
  if (option.projectBin) return option.dependency;
  return option.package && context.declared.has(normalizeName(option.package)) ? option.package : null;
}

// What the project declares of an option, or null: the package above, or for an option with a kind its program by name
// (mypy in pyproject.toml).
function declaredTool(option, context) {
  const fromPackage = projectPackage(option, context);
  if (fromPackage || !option.kind) return fromPackage;
  return [].concat(option.bin || []).find(bin => context.declared.has(normalizeName(bin))) || null;
}

// A perf folder with a space (a user name with one) is quoted as a whole argument (-o "C:/A B/x.json",
// "--dir=C:/A B/prof"), which pwsh and Git Bash read alike; an argument already in quotes is left as it is, and the
// punctuation after a path in a note stays outside the quotes.
function placeholdersFilled(text, context) {
  const withTemp = /\s/.test(PERF_DIR)
    ? text.replace(/(^|\s)([^\s"]*<temp>[^\s"]*?)(?=[;,.)]*(?:\s|$))/g, (match, space, argument) => `${space}"${argument}"`)
    : text;
  return withTemp.replace(/<temp>/g, PERF_DIR).replace(/<Unity\.exe>/g, context.unityEditor || '<Unity.exe>');
}

// How the shell reaches a program that the project's own install brings, relative to the stack's folder: npx for
// node_modules/.bin (also before that install ran), the path for .venv. Null for a program on the PATH, or for none.
function projectForm(bin, option, context) {
  const found = findProgram(bin, context.binFolders);
  if (!found) return projectPackage(option, context) ? `npx ${bin}` : null;
  const folder = LOCAL_BIN_FOLDERS.find(local => path.dirname(found) === path.join(context.stackDir, local));
  if (!folder) return null;
  return folder === NODE_BIN_FOLDER ? `npx ${bin}` : `${folder.split(path.sep).join('/')}/${bin}`;
}

// The option's programs in a command or note, each in the form that runs here; python too, which some commands start
// for another program (py-spy record -- python <app>).
function programsReachable(text, option, context) {
  let reachable = text;
  for (const bin of new Set([...[].concat(option.bin || []), 'python'])) {
    const form = projectForm(bin, option, context);
    const word = bin.replace(/[.+]/g, '\\$&');
    if (form) reachable = reachable.replace(new RegExp(`(?<=^|[\\s"(])(?<!\\bnpx )${word}(?=\\s|$)`, 'g'), form);
  }
  return reachable;
}

// For a fallback such as node --test in a workspace root: the packages whose declared runner it stands in for, since it
// finds none of their tests and still passes.
function uncoveredMembers(option, context) {
  const uncovered = context.members.flatMap(({ folder, declared }) => {
    const runner = (option.unless || []).find(name => declared.has(normalizeName(name)));
    return runner ? [`${folder} (${runner})`] : [];
  });
  return uncovered.length > 0 ? `does not run the tests of ${uncovered.join(', ')}: run the plan for those folders too` : '';
}

function commandText(option, context) {
  const [command, ownNote] = [option.run, option.note || ''].map(text => placeholdersFilled(programsReachable(text, option, context), context));
  const note = [ownNote, uncoveredMembers(option, context)].filter(Boolean).join('; ');
  return note ? `${command}  (${note})` : command;
}

// The item that a setup run installs for a tool: the tool itself, or its host for an item bundled with another.
function setupItem(item, inventoryById) {
  return item.kind === 'included' ? inventoryById.get(item.with) || item : item;
}

// How a missing program gets here: the setup script for installable items, by hand for the rest. Free to install:
// an essential item, or one this PC chose (pc-profile.json "optional" lists the chosen items with their groups
// expanded, as setup.ps1 reads them).
function recordInstall(toolId, context, installs) {
  const item = context.inventoryById.get(toolId);
  if (!item) return installs.byHand.set(toolId, 'not in inventory.json');
  if (item.kind === 'reference') return installs.byHand.set(toolId, item.reason);
  const host = setupItem(item, context.inventoryById);
  const free = host.tier === 'essential' || context.chosen.has(host.id);
  return (free ? installs.install : installs.ask).add(host.id);
}

function packageManifest(stackDir) {
  try {
    return readJson(path.join(stackDir, 'package.json')) || {};
  } catch {
    return {};
  }
}

// Yarn 2 and newer, which have other commands than Yarn 1: .yarnrc.yml or the packageManager field shows them.
function usesModernYarn(stackDir, manifest) {
  return fs.existsSync(path.join(stackDir, '.yarnrc.yml')) || /^yarn@(?!1\.)/.test(manifest.packageManager || '');
}

// The other packages in the folder of a workspace root (npm, Yarn or pnpm) with what each declares; empty elsewhere,
// where a package.json further down is another project.
function workspaceMembers(folder, manifest, shared) {
  if (!manifest.workspaces && !fs.existsSync(path.join(shared.projectDir, folder, 'pnpm-workspace.yaml'))) return [];
  const prefix = folder === '.' ? '' : `${folder}/`;
  return shared.files
    .filter(file => file.startsWith(prefix) && file.slice(prefix.length).endsWith('/package.json'))
    .map(file => ({ folder: path.posix.dirname(file), declared: new Set(declaredNames('package.json', readText(path.join(shared.projectDir, file)))) }));
}

// The option to propose when none is ready: the first one that applies and lacks only programs, else the
// first one that applies and also lacks a project dependency.
function proposal(options, context) {
  const candidates = options
    .map(option => ({ option, missing: missingParts(option, context) }))
    .filter(candidate => candidate.missing.every(part => part.kind !== 'file'));
  return candidates.find(candidate => candidate.missing.every(part => part.kind === 'program')) || candidates[0] || null;
}

// The options to name for one kind of a role: every one the project declares, else the first that is ready. Options
// without a kind are alternatives, so one is enough: the first that is ready or that the project's own install brings.
function namedOptions(options, context) {
  const usable = options
    .map(option => ({ option, missing: missingParts(option, context), declared: declaredTool(option, context) }))
    .filter(({ missing, declared }) => missing.length === 0 || (declared && missing.every(part => part.kind === 'program')));
  const own = usable.filter(({ option, declared }) => option.kind && declared);
  return own.length > 0 ? own : usable.slice(0, 1);
}

function printRole(role, allOptions, context, installs) {
  const label = role.padEnd(9);
  const options = allOptions.filter(option => applies(option, context));
  const kinds = [...new Set(options.map(option => option.kind))];
  const named = kinds.flatMap(kind => namedOptions(options.filter(option => option.kind === kind), context));
  for (const { option, missing } of named) {
    const fromPackage = projectPackage(option, context);
    if (missing.length === 0) {
      console.log(`  ${label} ready    ${commandText(option, context)}`);
    } else if (fromPackage) {
      // The program comes from the project's own install (node_modules/.bin), not from the setup script.
      console.log(`  ${label} missing  ${missing.map(part => part.text).join(', ')} (the project declares ${fromPackage}: install the project's dependencies); then ${commandText(option, context)}`);
    } else {
      printProposal(label, option, missing, context, installs);
    }
  }
  if (named.length > 0) return;
  const proposed = proposal(options, context);
  if (proposed) printProposal(label, proposed.option, proposed.missing, context, installs);
  else console.log(`  ${label} n/a      no option applies to this project`);
}

function printProposal(label, option, missing, context, installs) {
  console.log(`  ${label} missing  ${option.tool}: ${missing.map(part => part.text).join(', ')}; then ${commandText(option, context)}`);
  // Each missing program is its own item (python is cpython, not the hyperfine option's tool); a module is the option's.
  // A project bin comes with the project dependency, so the setup script has nothing to install for it.
  const programs = projectPackage(option, context) ? [] : missing.filter(entry => entry.kind === 'program');
  for (const part of programs) {
    recordInstall((part.bin && context.programs[part.bin]) || option.tool, context, installs);
  }
  if (missing.some(part => part.kind === 'dependency')) installs.dependencies.add(`${option.dependency} (${context.folder})`);
}

// The guides to read: every plain name, and { guide, when } once a manifest of the stack, also one of a nested package,
// declares a dependency that a "when" pattern names. With no manifest among the files read (they end a few folders deep)
// nothing is known of the dependencies, so every guide stays.
function guidesFor(stack, shared, folder) {
  const declared = [...declaredDependencies(stack, shared.projectDir, shared.files, folder, true)];
  const isUnread = manifestFiles(stack, shared.files, folder, true).length === 0;
  return stack.guides
    .filter(entry => isUnread || !entry.when || entry.when.some(pattern => declared.some(name => nameMatches(normalizeName(pattern), name))))
    .map(entry => path.join(GUIDES_DIR, entry.guide || entry));
}

function printStack(entry, roles, shared, installs) {
  const { stack, folder, marker } = entry;
  const hasTools = roles.some(role => (stack.options[role] || []).length > 0);
  if (!hasTools && stack.always) return;
  const stackDir = path.join(shared.projectDir, folder);
  const pathFolders = (process.env.PATH || process.env.Path || '').split(path.delimiter).filter(Boolean);
  const binFolders = [...LOCAL_BIN_FOLDERS.map(local => path.join(stackDir, local)), ...pathFolders];
  const declared = declaredDependencies(stack, shared.projectDir, shared.files, folder);
  const unity = stack.id === 'unity' ? unityEditor(stackDir) : null;
  const manifest = stack.id === 'node' ? packageManifest(stackDir) : {};
  if (stack.id === 'node' && usesModernYarn(stackDir, manifest)) declared.add(MODERN_YARN);
  const members = stack.id === 'node' ? workspaceMembers(folder, manifest, shared) : [];
  const context = { ...shared, folder, stackDir, binFolders, declared, members, unityEditor: unity };
  console.log(`\n${stack.name} in ${folder} (${marker})`);
  if (folder !== '.') console.log(`  run its commands in: ${folder}`);
  if (hasTools && stack.guides.length > 0) {
    console.log(`  guides: ${guidesFor(stack, shared, folder).join(', ')}${stack.guidesNote ? `  (${stack.guidesNote})` : ''}`);
  }
  const scripts = Object.keys(manifest.scripts || {});
  if (scripts.length > 0) console.log(`  package.json scripts (the project's own come first): ${scripts.join(', ')}`);
  for (const role of roles) {
    const options = stack.options[role] || [];
    if (options.length > 0) printRole(role, options, context, installs);
    // A role asked for with --roles is never left out in silence: that would read as nothing to do.
    else if (shared.rolesGiven && !stack.always) console.log(`  ${role.padEnd(9)} n/a      no tool in this plan`);
  }
}

function printInstalls(installs) {
  const setup = `pwsh -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "${SETUP_PATH}"`;
  const anything = installs.install.size + installs.ask.size + installs.dependencies.size + installs.byHand.size;
  if (anything > 0) {
    console.log('\nmeaning: "install now" = run it; "only after the user agrees" = ask first, in one batched question; "by hand" = tell the user.');
  }
  if (installs.install.size > 0) console.log(`install now (essential or chosen; -DryRun first): ${setup} -Only ${[...installs.install].join(',')}`);
  if (installs.ask.size > 0) console.log(`only after the user agrees (optional, not chosen): ${setup} -Only ${[...installs.ask].join(',')}`);
  if (installs.dependencies.size > 0) console.log(`only after the user agrees, add project dependencies: ${[...installs.dependencies].join(', ')}`);
  for (const [tool, reason] of installs.byHand) console.log(`by hand: ${tool}: ${reason}`);
}

// The folder and the --roles list (--roles a,b or --roles=a,b), or null for all roles; "problem" names an argument that is
// neither, since a plan for the wrong folder looks like a valid one.
function parseArguments(argv) {
  const parsed = { folder: '.', roles: null };
  let folderGiven = false;
  for (let index = 0; index < argv.length; index++) {
    const argument = argv[index];
    if (argument === '--roles') parsed.roles = (argv[++index] || '').split(',');
    else if (argument.startsWith('--roles=')) parsed.roles = argument.slice('--roles='.length).split(',');
    else if (argument.startsWith('-')) return { problem: `unknown option ${argument}` };
    else if (folderGiven) return { problem: `one project folder only, not also ${argument}` };
    else {
      parsed.folder = argument;
      folderGiven = true;
    }
  }
  return parsed;
}

function main() {
  const { folder, roles: requestedRoles, problem } = parseArguments(process.argv.slice(2));
  if (problem) {
    console.log(`plan: ${problem}\n${USAGE_TEXT}`);
    return 1;
  }
  const projectDir = path.resolve(folder);
  if (!fs.existsSync(projectDir) || !fs.statSync(projectDir).isDirectory()) {
    console.log(`plan: no folder ${projectDir}`);
    return 1;
  }
  const { roles: knownRoles, programs, stacks } = readJson(STACKS_PATH);
  const unknownRole = (requestedRoles || []).find(role => !knownRoles.includes(role));
  if (unknownRole !== undefined) {
    console.log(`plan: unknown role ${unknownRole} (roles: ${knownRoles.join(', ')})`);
    return 1;
  }
  const roles = requestedRoles ? knownRoles.filter(role => requestedRoles.includes(role)) : knownRoles;
  const inventory = readJson(INVENTORY_PATH);
  const inventoryById = new Map([...inventory.tools, ...(inventory.plugins ?? []), ...(inventory.mcp ?? [])].map(item => [item.id, item]));
  const selection = readPcProfile().selection || {};
  const chosen = new Set([...(selection.chosen || []), ...(selection.optional || [])]);
  // the commands print <temp> as this folder and write into it, so it must exist before the first one runs
  fs.mkdirSync(PERF_DIR, { recursive: true });
  const files = projectFiles(projectDir);
  const detected = detectStacks(stacks, files);
  // a docs-only or unknown project still gets the repository-wide scanners (secrets, vulnerabilities)
  if (detected.every(entry => entry.stack.always)) {
    console.log(`plan: no known stack in ${projectDir} (markers: stacks.json); repository-wide tools only`);
  }
  const installs = { install: new Set(), ask: new Set(), dependencies: new Set(), byHand: new Map() };
  const shared = { projectDir, files, inventoryById, chosen, programs, rolesGiven: requestedRoles !== null };
  for (const entry of detected) printStack(entry, roles, shared, installs);
  printInstalls(installs);
  return 0;
}

export { declaredNames, isProgram };

// Run only when started as a script, not when a test imports the helpers above.
function startedDirectly() {
  try {
    const started = fs.realpathSync(process.argv[1] || '');
    const own = fs.realpathSync(fileURLToPath(import.meta.url));
    return process.platform === 'win32' ? started.toLowerCase() === own.toLowerCase() : started === own;
  } catch {
    return false;
  }
}

if (startedDirectly()) process.exitCode = main();

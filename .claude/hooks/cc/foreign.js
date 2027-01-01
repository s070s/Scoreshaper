'use strict';
// The other agent clients' folders and files (client.json foreignRoots): their config dirs, data folders and temp
// folders. pre-bash, pre-edit-write and pre-read refuse a command, an edit or a read that names one, so a client never
// reads or writes another client's copy. An entry is "~/<path>" (home folder), "<temp>/<path>" (the temp folder) or
// "$NAME[/<path>]" (an environment variable). The installer's clients.json adds every other installed client's folders
// as absolute paths, so a config dir set by a variable only that client has is known too. A root that holds this
// client's own config dir or temp folder is left out.
// The checks:
//   foreignRootIn(text)          a root's spellings anywhere in a text (code strings included): ~/x, $HOME/x,
//                                %TEMP%\x, join(homedir(), 'x'), Join-Path $env:TEMP x, the absolute path, ...
//   foreignRootOfWord(word, dirs) one path, resolved the way a shell would (variables, ~ and ~user, /tmp, Git Bash
//                                drives, relative to the working directories, . and .., globs, 8.3 short names), and
//                                compared with the roots folder by folder
//   foreignRootOfPath(path)      one absolute path with its existing part resolved (short names, junctions, links)
//   foreignRootBelow(folder)     a root inside a folder a tool searches recursively (the home folder excepted unless
//                                the caller reads contents there)
// guardRootIn, guardRootOfWord and guardRootOfPath are the same checks against the installed guards instead: this
// client's <config dir>/hooks/, its client.json guardFiles, the installer's clients.json and the config dir itself (only
// as a whole, as rm -r or mv of it takes the guards with it). pre-bash refuses a command that writes, moves, deletes or links one; pre-edit-write an
// edit of one.
const fs = require('fs');
const os = require('os');
const path = require('path');
const client = require('./client');
const paths = require('./paths');
const spellings = require('./spellings');

const HOME_ENTRY = /^~\/(.+)$/;
const TEMP_ENTRY = /^<temp>\/(.+)$/;
const VARIABLE_ENTRY = /^\$([A-Za-z_][A-Za-z0-9_]*)(?:\/(.+))?$/;
// the installed hooks below the config dir (core/hooks as install.ps1 copies it)
const INSTALLED_HOOKS_FOLDER = 'hooks';
// A spelling counts only as a whole path start: not inside a longer name (x~/..., my$temp/...) ...
// ("${ROOT}/tmp/x" and "$(pwd)/tmp/x" are paths below ROOT and the folder, as "$ROOT/tmp/x" is)
const BEFORE_BOUNDARY = /[\w.$%~})-]/;
// ... and not as the start of a longer name (~/.client-old, ~/.client.json).
const AFTER_BOUNDARY = /[\w.-]/;
// Variable references in a word: ${env:NAME}, $env:NAME, ${NAME}, $NAME, %NAME%.
const VARIABLE_REFERENCE = /\$\{env:([a-z_]\w*)\}|\$env:([a-z_]\w*)|\$\{([a-z_]\w*)\}|\$([a-z_]\w*)|%([a-z_]\w*)%/gi;
const GLOB_CHARACTER = /[*?[]/;
// A glob segment that stands for any number of folders, where the caller's glob syntax has one (options.globStar)
const GLOB_STAR = '**';
// An 8.3 short name (CLAUDE~1, CONFIG~1, CLAUDE~1.JSO): up to 6 characters of the long name, ~ and a number.
const SHORT_NAME = /^([^~.\s]{1,6})~\d+(?:\.[^.]{0,3})?$/;
const SHORT_NAME_IN_PATH = /~\d/;
const DRIVE_PATH = /^[a-z]:\//;
const DRIVE_ROOT = /^[a-z]:$/;
const LEADING_DRIVE = /^[a-z]:(?=\/)/;
// the length of a drive's root with its slash (c:/)
const DRIVE_ROOT_LENGTH = 3;
const GIT_BASH_ROOT = '/';
const ASSIGNMENT_WORD = /^[A-Za-z_]\w*=/;
const MAY_NAME_A_ROOT = /[/\\$%~(]/;
// A word that is one plain name (no folder separator, variable, ~, glob or short name): relative to a working
// directory it can only be a root that lies directly in that directory.
const PLAIN_NAME = /^[^/\\$%~*?[]+$/;
// Words longer than this, or with a line break, are code or text, not one path; foreignRootIn still reads them.
const MAX_PATH_WORD = 1024;
const MAX_PARENT_PASSES = 20;
// Bash expands {a,b} into separate words; more alternatives than this are not checked one by one.
const MAX_BRACE_ALTERNATIVES = 64;
// what foreignRootOfWord returns for a word with more alternatives: the callers refuse it with its own message
const TOO_MANY_ALTERNATIVES = `a {...} group of more than ${MAX_BRACE_ALTERNATIVES} alternatives`;
// Longer texts are code, not one command line: their braces are blocks and object literals, not bash expansions.
const MAX_BRACE_TEXT = 4096;
// a bash number range ({1..100}, {0..20..5}), its first number kept
const NUMBER_SEQUENCE = /\{(-?\d+)\.\.-?\d+(?:\.\.-?\d+)?\}/g;

// The text with each number range cut to its first number (log{1..100}.txt gives log1.txt): the range makes the same
// names but for their digits, so one of them stands for all.
function numberRangeSample(text) {
  return String(text).replace(NUMBER_SEQUENCE, '$1');
}

// The text with each number range made a * (id_ed{1..30000} gives id_ed*): one glob for every name the range makes,
// for checks that must see each of them (a secret such as id_ed25519, kill's process ids).
function numberRangeGlob(text) {
  return String(text).replace(NUMBER_SEQUENCE, '*');
}

// The administrative share of a drive (\\<host>\c$ and its \\?\UNC\ form) is taken for that drive itself, whatever the
// host: loopback, this PC's name and every LAN address of this PC (\\<address>\c$) reach the local disk, and no
// list of them is complete. Worked out on the slashed text, before doubled slashes are joined.
const ADMIN_SHARE = /(^|[^\w.$%~:/-])\/\/(?:\?\/unc\/)?[^/\s'"`]+\/([a-z])\$(?=\/|$)/g;

function localShare() {
  return ADMIN_SHARE;
}

// Windows drops the dots and spaces that end a folder name (.codex./x is .codex/x); a name of dots only stays.
const TRAILING_DOTS_OR_SPACES = /([^/. ])[. ]+(?=\/|$)/g;
// In a text (a command, code) a space before a / is a word break, so only the dots are dropped there.
const TRAILING_DOTS = /([^/. ])\.+(?=\/|$)/g;

// A Windows device path (\\.\C:\x, \\?\GLOBALROOT\Device\..., \\?\Volume{GUID}\..., \\?\BootPartition\...) names any
// file under a name no check can compare. Allowed: \\?\ before a drive letter or UNC\ (resolved and checked like any
// path) and \\.\pipe\ (a pipe, not a file) unless a '..' segment climbs out of it.
const DEVICE_START = String.raw`[\\/]{2}(?:\.[\\/](?!pipe[\\/](?!(?:[^'"\r\n]*[\\/])?\.\.(?:[\\/]|$)))|\?[\\/](?![a-z]:(?:[\\/]|$)|unc[\\/]))`;
const DEVICE_PATH = new RegExp(String.raw`(?<![\w.:\\/])${DEVICE_START}`, 'i');
// a word that is such a path as a whole
const DEVICE_WORD = new RegExp(`^${DEVICE_START}`, 'i');
// In a text a device or drive name must follow, and no regular expression go on there: new RegExp('\\d+\\.\\d+') holds \\.\ too.
const DEVICE_PATH_IN_TEXT = new RegExp(String.raw`(?<![\w.:\\/+*?)\]}])${DEVICE_START}(?=[a-z]:|[\w{}-]{2,}(?:[\\/:\s'"]|$))`, 'i');
const DEVICE_ENTRY = 'a Windows device path (\\\\.\\ or \\\\?\\ not followed by a drive)';
// In one path or one word a quote or a line break is an ordinary character, and Windows drops '..' by text alone:
// a \\.\pipe\ path with a '..' segment anywhere after it climbs out.
const PIPE_CLIMB = /(?<![\w.:\\/])[\\/]{2}\.[\\/]pipe[\\/](?:[\s\S]*[\\/])?\.\.(?:[\\/]|$)/i;

// Lower case, forward slashes, no doubled slashes, a local drive share as the drive: the form every spelling and text
// is compared in.
function comparable(text) {
  const slashed = String(text).toLowerCase().replace(/\\/g, '/');
  const withDrive = slashed.includes('$') ? slashed.replace(localShare(), '$1$2:') : slashed;
  return withDrive.replace(/\/{2,}/g, '/');
}

// . and .. in a comparable path resolved as Windows does it: above a drive's root they stay at that root (c:/../x is c:/x).
function withoutParentSteps(text) {
  const mayPassRoot = text.includes('/..') && DRIVE_PATH.test(text);
  return mayPassRoot ? path.win32.normalize(text).replace(/\\/g, '/') : path.posix.normalize(text);
}

// A path in comparable form without the dots and spaces that end a folder name.
const withoutTrailingDotsOrSpaces = text => text.replace(TRAILING_DOTS_OR_SPACES, '$1');

// The alternatives of the first {a,b,...} group in a text (nested and later groups too), each as a whole text: bash
// makes ~/.{x,y}/f into ~/.x/f and ~/.y/f without checking that they exist. A group without a comma (${NAME}) stays.
// At most MAX_BRACE_ALTERNATIVES texts (the array's `truncated` is then true); a text without such a group is
// returned alone. Sequences ({a..d}, {1..9..2}) count as groups too.
function braceAlternatives(text, limit = MAX_BRACE_ALTERNATIVES) {
  if (!text.includes('{') || !(text.includes(',') || text.includes('..'))) return [text];
  for (let start = text.indexOf('{'); start >= 0; start = text.indexOf('{', start + 1)) {
    const group = braceGroupAt(text, start, limit);
    if (!group) continue;
    const results = [];
    for (const part of group.parts) {
      const inner = braceAlternatives(`${text.slice(0, start)}${part}${text.slice(group.end + 1)}`, limit);
      for (const alternative of inner) {
        results.push(alternative);
        if (results.length > limit) break;
      }
      if (inner.truncated || results.length > limit) {
        results.length = Math.min(results.length, limit);
        results.truncated = true;
        return results;
      }
    }
    return results;
  }
  return [text];
}

const BRACE_SEQUENCE = /^(-?\d+|[A-Za-z])\.\.(-?\d+|[A-Za-z])(?:\.\.(-?\d+))?$/;

// The words of a bash sequence body (a..d, 1..9, 9..1..2), at most `max` + 1 of them; null when it is no sequence.
function sequenceParts(body, max) {
  const match = BRACE_SEQUENCE.exec(body);
  if (!match) return null;
  const numeric = /\d/.test(match[1]);
  if (numeric !== /\d/.test(match[2])) return null;
  const first = numeric ? Number(match[1]) : match[1].charCodeAt(0);
  const last = numeric ? Number(match[2]) : match[2].charCodeAt(0);
  const step = Math.max(1, Math.abs(Number(match[3] || 1))) * (last >= first ? 1 : -1);
  const parts = [];
  for (let value = first; step > 0 ? value <= last : value >= last; value += step) {
    parts.push(numeric ? String(value) : String.fromCharCode(value));
    if (parts.length > max) break;
  }
  return parts;
}

// The parts of the {...} group that opens at `start`, split at its own commas (or a sequence's words), and the index
// of its closing brace; null when the group has neither or is not closed.
function braceGroupAt(text, start, limit = MAX_BRACE_ALTERNATIVES) {
  let depth = 0;
  let partStart = start + 1;
  const parts = [];
  for (let index = start; index < text.length; index++) {
    const character = text[index];
    if (character === '{') depth++;
    else if (character === ',' && depth === 1) {
      parts.push(text.slice(partStart, index));
      partStart = index + 1;
    } else if (character === '}' && --depth === 0) {
      if (parts.length === 0) {
        const sequence = sequenceParts(text.slice(start + 1, index), limit);
        return sequence ? { parts: sequence, end: index } : null;
      }
      parts.push(text.slice(partStart, index));
      return { parts, end: index };
    }
  }
  return null;
}

// ~/./x -> ~/x and ~/a/../x -> ~/x inside any text, so a detour through . or .. still names the folder.
function withoutDotSegments(text) {
  let result = text.replace(/\/(?:\.\/)+/g, '/');
  for (let pass = 0; pass < MAX_PARENT_PASSES && result.includes('/..'); pass++) {
    const next = result.replace(/\/(?!\.\.?(?:[/\s'"`]|$))[^/\s'"`]+\/\.\.(?=[/\s'"`]|$)/g, '');
    if (next === result) break;
    result = next;
  }
  return result;
}

// An absolute path in its Windows (c:/x) and Git Bash (/c/x) spellings.
function absoluteSpellings(absolute) {
  const windows = comparable(absolute).replace(/\/$/, '');
  const gitBash = windows.replace(/^([a-z]):/, (match, drive) => `/${drive}`);
  return windows === gitBash ? [windows] : [windows, gitBash];
}

const joined = (bases, rest) => bases.map(base => (rest ? `${base}/${comparable(rest)}` : base));
const unique = values => [...new Set(values)];

// ~user: the home folder spelled with the user's name (~gs/.x).
function userHomePrefix() {
  return `~${path.basename(os.homedir()).toLowerCase()}`;
}

// Every folder the temp folder is known by: os.tmpdir(), TEMP, TMP and %LOCALAPPDATA%\Temp (the Windows default).
function tempFolders() {
  const localAppData = process.env.LOCALAPPDATA;
  return unique([os.tmpdir(), process.env.TEMP, process.env.TMP, localAppData && path.join(localAppData, 'Temp')]
    .filter(Boolean).map(folder => path.resolve(folder)));
}

// { entry, absolutes, spellings, join, name } for one foreignRoots entry; absolutes is empty for an unset variable.
function resolveEntry(entry) {
  const home = HOME_ENTRY.exec(entry);
  if (home) {
    return {
      entry,
      rest: home[1],
      absolutes: [path.join(os.homedir(), home[1])],
      spellings: joined([...spellings.HOME_PREFIXES, userHomePrefix()], home[1]),
      join: spellings.joinPattern(spellings.joinBases(spellings.HOME_PREFIXES, spellings.HOME_CALLS), home[1]),
    };
  }
  const temp = TEMP_ENTRY.exec(entry);
  if (temp) {
    return {
      entry,
      rest: temp[1],
      absolutes: tempFolders().map(folder => path.join(folder, temp[1])),
      spellings: joined(spellings.TEMP_PREFIXES, temp[1]),
      join: spellings.joinPattern(spellings.joinBases(spellings.TEMP_PREFIXES, spellings.TEMP_CALLS), temp[1]),
    };
  }
  const variable = VARIABLE_ENTRY.exec(entry);
  // an installed guard of a config dir outside the home folder: its absolute path, spelled only as such
  if (!variable) return { entry, rest: '', absolutes: [path.resolve(entry)], spellings: [], join: null };
  const bases = spellings.variableSpellings(variable[1].toLowerCase());
  const value = process.env[variable[1]];
  const rest = variable[2] || '';
  const absolutes = value ? [rest ? path.join(value, rest) : path.resolve(value)] : [];
  return { entry, rest, absolutes, spellings: joined(bases, rest), join: spellings.joinPattern(bases, rest) };
}

// The text every spelling of a root ends with (".config/opencode", "/codex"): a text without it names no spelling,
// so most words of a long command are passed over with one search per root.
function commonEnding(texts) {
  let ending = texts[0];
  for (const text of texts) {
    while (!text.endsWith(ending)) ending = ending.slice(1);
  }
  return ending;
}

const segmentsOf = absolute => comparable(absolute).replace(/\/$/, '').split('/');

// True when `inner` is `outer` or lies below it (compared lower-cased, with slashes).
function isWithin(inner, outer) {
  const innerPath = comparable(path.resolve(inner)).replace(/\/$/, '');
  const outerPath = comparable(path.resolve(outer)).replace(/\/$/, '');
  return innerPath === outerPath || innerPath.startsWith(`${outerPath}/`);
}

function ownConfigDir() {
  try {
    return paths.configDir();
  } catch {
    return null;
  }
}

function ownFolders() {
  return [ownConfigDir(), paths.TEMP_DIR].filter(Boolean);
}

// True when an absolute path is this client's own config dir or one of its ownedPaths (its state files and app
// folders), or lies below one: places only the client's own tools and installer change.
function isOwnClientPath(absolute) {
  const owned = [ownConfigDir(), ...client.ownedPaths.flatMap(entry => resolveEntry(entry).absolutes)].filter(Boolean);
  const resolved = canonical(absolute);
  return owned.some(folder => isWithin(absolute, folder) || isWithin(resolved, canonical(folder)));
}

// The existing part of an absolute path resolved (8.3 short names expanded, junctions and links followed), the rest
// appended; the path as it is when nothing of it exists or it cannot be resolved.
function canonical(absolute) {
  let existing = absolute;
  while (!fs.existsSync(existing)) {
    const parent = path.dirname(existing);
    if (parent === existing) return absolute;
    existing = parent;
  }
  try {
    return path.join(fs.realpathSync.native(existing), path.relative(existing, absolute));
  } catch {
    return absolute;
  }
}

// A resolved entry in the form the checks compare: every spelling, the folders' segments, the join pattern. An exact
// root matches only itself, not a path below it.
function preparedRoot(root, exact = false) {
  const allSpellings = unique([...root.spellings, ...root.absolutes.flatMap(absoluteSpellings)]);
  const lastNames = unique(root.absolutes.map(absolute => segmentsOf(absolute).pop()));
  return {
    entry: root.entry,
    exact,
    spellings: allSpellings,
    tail: commonEnding(allSpellings),
    // Join-Path $HOME .client matches below the root too: an exact root is found by its spellings and paths only
    join: root.join && !exact ? new RegExp(root.join) : null,
    joinName: root.rest ? comparable(root.rest).split('/').filter(Boolean).pop() : null,
    lastNames,
    segments: root.absolutes.map(segmentsOf),
    canonicalAbsolutes: null,
    canonicalSegments: null,
    absolutes: root.absolutes,
  };
}

// The installer's record of every installed client's folders (install.ps1 writes it, no client does):
// %LOCALAPPDATA%\TailorAgents\clients.json, or the file AGENT_CLIENTS_FILE names (tests).
const CLIENTS_FILE_ENV = 'AGENT_CLIENTS_FILE';
const CLIENTS_FILE_NAME = 'clients.json';
// The installer's data folder; then its name before the repo was renamed from OptimizeAgentsForPc (2026-12-20), which a
// PC keeps until its installer runs again (that run moves it).
const DATA_FOLDER_NAMES = ['TailorAgents', 'OptimizeAgentsForPc'];
const ABSOLUTE_DRIVE_PATH = /^[A-Za-z]:[\\/]/;

// Where clients.json may be: the file AGENT_CLIENTS_FILE names, else one per data folder name; none without LOCALAPPDATA.
function clientsFileCandidates() {
  if (process.env[CLIENTS_FILE_ENV]) return [path.resolve(process.env[CLIENTS_FILE_ENV])];
  if (!process.env.LOCALAPPDATA) return [];
  return DATA_FOLDER_NAMES.map(name => path.join(process.env.LOCALAPPDATA, name, CLIENTS_FILE_NAME));
}

// The clients.json that is read: the first candidate that exists, else the first one.
function clientsFilePath() {
  const candidates = clientsFileCandidates();
  return candidates.find(candidate => fs.existsSync(candidate)) || candidates[0] || null;
}

// One client's absolute folders and files in clients.json: config dir, install roots, temp folder, owned paths.
function recordedFolders(record) {
  if (!record || typeof record !== 'object') return [];
  const lists = [record.roots, record.ownedPaths].filter(Array.isArray).flat();
  return [record.configDir, record.tempDir, ...lists]
    .filter(value => typeof value === 'string' && ABSOLUTE_DRIVE_PATH.test(value));
}

// The other installed clients' folders as clients.json records them (a config dir set by a variable this process does
// not share); [] when the file is missing or broken.
function installedForeignEntries() {
  const file = clientsFilePath();
  if (!file) return [];
  try {
    const data = JSON.parse(fs.readFileSync(file, 'utf8').replace(/^﻿/, ''));
    const records = data && typeof data.clients === 'object' && data.clients !== null ? data.clients : {};
    return unique(Object.entries(records).filter(([id]) => id !== client.id).flatMap(([, record]) => recordedFolders(record)));
  } catch {
    return [];
  }
}

// The copies uninstall.ps1 keeps of the other clients' files: ~/<data folder name>-backup/<time>/<client>/, looked up on the
// disk because no list holds the <time>. Its shared/ folder is no client's.
function uninstallBackupEntries() {
  const foldersIn = folder => {
    try {
      const entries = fs.readdirSync(path.join(os.homedir(), folder), { withFileTypes: true });
      return entries.filter(entry => entry.isDirectory()).map(entry => `${folder}/${entry.name}`);
    } catch {
      return [];
    }
  };
  return DATA_FOLDER_NAMES.flatMap(name => foldersIn(`${name}-backup`)).flatMap(foldersIn)
    .filter(folder => ![client.id, 'shared'].includes(path.posix.basename(folder).toLowerCase())).map(folder => `~/${folder}`);
}

// The resolved foreign roots: client.json foreignRoots, the other installed clients' folders and their uninstall backups. A folder that holds
// this client's own folders is left out (a variable pointing at this client's own config dir, a temp folder that is
// set inside another client's), and a root with no folder left is left out with its spellings.
function buildForeignRoots() {
  const own = ownFolders();
  const holdsOwn = absolute => own.some(folder => isWithin(folder, absolute));
  return [...client.foreignRoots, ...installedForeignEntries(), ...uninstallBackupEntries()].map(resolveEntry)
    .filter(root => root.absolutes.length === 0 || !root.absolutes.every(holdsOwn))
    .map(root => ({ ...root, absolutes: root.absolutes.filter(absolute => !holdsOwn(absolute)) }))
    .map(root => preparedRoot(root));
}

// The config dir as entries: ~/<path> when it lies below the home folder (so ~ and $HOME spell it), else its absolute
// path; and $<configDirEnv>, its variable (when unset only its spelling, which a shell would expand to nothing).
function configDirEntries(configDir) {
  const relative = path.relative(path.resolve(os.homedir()), path.resolve(configDir));
  const belowHome = relative !== '' && !relative.startsWith('..') && !path.isAbsolute(relative);
  return [belowHome ? `~/${relative.replace(/\\/g, '/')}` : path.resolve(configDir), `$${client.configDirEnv}`];
}

// The installed guards: <config dir>/hooks/ and client.json guardFiles (a folder ends in /) with every path below
// them, and the config dir itself as an exact root.
function buildGuardRoots() {
  const configDir = ownConfigDir();
  if (!configDir) return [];
  const names = [INSTALLED_HOOKS_FOLDER, ...(client.guardFiles || []).map(name => name.replace(/\/+$/, ''))];
  // clients.json too: an agent that edits it would take the other clients' folders out of every guard; its folder as
  // an exact root, so a move or delete of the whole folder takes it away no more; every candidate, so the folder of
  // either name is guarded while a PC still has the former one
  const clientsFiles = clientsFileCandidates();
  return [
    ...configDirEntries(configDir).flatMap(base => [
      preparedRoot(resolveEntry(base), true),
      ...names.map(name => preparedRoot(resolveEntry(`${base}/${name}`))),
    ]),
    ...clientsFiles.flatMap(clientsFile => [
      preparedRoot(resolveEntry(clientsFile)),
      preparedRoot(resolveEntry(path.dirname(clientsFile)), true),
    ]),
  ];
}

// A set of roots the checks compare against, built once on first use. `resolveInside`: relative words are resolved
// against a working directory inside one of its roots too (the foreign set leaves them, or every word would be
// refused in a session started there; a guard's folder is never a reason to skip the check).
function rootSet(build, resolveInside) {
  return { build, resolveInside, roots: null, names: null, directoryRoots: new Map() };
}

// The folders below the config dir that hold guard files (agents/, rules/), as exact roots: only what takes the folder away or
// replaces files in it is refused.
function buildGuardFolders() {
  const configDir = ownConfigDir();
  const folders = unique((client.guardFiles || []).filter(name => /\/./.test(name)).map(name => path.posix.dirname(name)));
  return configDir ? configDirEntries(configDir).flatMap(base => folders.map(folder => preparedRoot(resolveEntry(`${base}/${folder}`), true))) : [];
}

const FOREIGN_SET = rootSet(buildForeignRoots, false);
const GUARD_SET = rootSet(buildGuardRoots, true);
const GUARD_FOLDER_SET = rootSet(buildGuardFolders, true);

function rootsOf(set) {
  if (!set.roots) set.roots = set.build();
  return set.roots;
}

function foreignRoots() {
  return rootsOf(FOREIGN_SET);
}

// The last folder names of every root of a set (.claude, opencode, skills, ...), for the plain-name shortcut.
function rootNames(set) {
  if (!set.names) set.names = new Set(rootsOf(set).flatMap(root => root.lastNames));
  return set.names;
}

// A root's folders with their existing part resolved, worked out once per root and only when a check needs them: the
// segments, the folder list and the folder texts below are all built from it, so each root costs one set of disk lookups.
function canonicalAbsolutesOf(root) {
  if (!root.canonicalAbsolutes) root.canonicalAbsolutes = unique(root.absolutes.map(canonical));
  return root.canonicalAbsolutes;
}

// The segments of a root's folders with their existing part resolved.
function canonicalSegmentsOf(root) {
  if (!root.canonicalSegments) root.canonicalSegments = canonicalAbsolutesOf(root).map(segmentsOf);
  return root.canonicalSegments;
}

// What may follow the / after a whole root (~/.client/ "...): the end of the path, not a name inside it.
const PATH_END = /^(?:$|[\s'"`;|&)])/;

// A spelling at `index` is a whole path start; for an exact root also a whole path (~/.client or ~/.client/, not
// ~/.client/x).
function startsPathAt(text, index, length, exact) {
  const before = index === 0 ? '' : text[index - 1];
  const after = text[index + length] || '';
  if (BEFORE_BOUNDARY.test(before) || AFTER_BOUNDARY.test(after)) return false;
  return !exact || after !== '/' || PATH_END.test(text.slice(index + length + 1));
}

function spellingIn(searched, root) {
  if (!searched.includes(root.tail)) return false;
  for (const spelling of root.spellings) {
    let index = searched.indexOf(spelling);
    while (index >= 0) {
      if (startsPathAt(searched, index, spelling.length, root.exact)) return true;
      index = searched.indexOf(spelling, index + 1);
    }
  }
  return false;
}

// The foreignRoots entry a text names (a path, a word, a code string), else null; each brace alternative counts, and so
// does the text with its ${NAME<operator>word} in their plain spelling (${HOME:?}/x is $HOME/x).
function foreignRootIn(text, set = FOREIGN_SET) {
  // every spelling and join holds one of these; most words of a command hold none
  if (!MAY_NAME_A_ROOT.test(text)) return null;
  const plain = withPlainExpansions(String(text));
  return foreignRootInSpelling(text, set) || (plain === String(text) ? null : foreignRootInSpelling(plain, set));
}

function foreignRootInSpelling(text, set) {
  const direct = foreignRootInText(text, set);
  if (direct || text.length > MAX_BRACE_TEXT) return direct;
  for (const alternative of braceAlternatives(String(text))) {
    const found = alternative === text ? null : foreignRootInText(alternative, set);
    if (found) return found;
  }
  return null;
}

// A command substitution that only prints the home folder ($(cygpath -u ~), $(Resolve-Path ~), $(echo $HOME)).
const HOME_SUBSTITUTION = new RegExp(String.raw`\$\((?:resolve-path|convert-path|cygpath(?: -[uwm])?|realpath|echo) ['"]?(?:${spellings.HOME_SUBSTITUTION_ALTERNATION})['"]?\)`, 'gi');
// The same substitution split into words at its spaces, as an unquoted bash $( ) is: the word that holds its end ("~)/x").
const HOME_SUBSTITUTION_END = new RegExp(String.raw`(?<![\w$~])(?:${spellings.HOME_SUBSTITUTION_ALTERNATION})['"]?\)(?=[\\/])`, 'gi');

// A text with each such substitution written as ~, so the folder it names is compared as a home path.
function withoutHomeSubstitution(text) {
  return text.includes(')') ? text.replace(HOME_SUBSTITUTION, '~').replace(HOME_SUBSTITUTION_END, '~') : text;
}

// An empty default of a variable read in code: process.env.X || '', os.environ.get('X', '')
const EMPTY_CODE_DEFAULT = /\s*(?:\|\||\?\?)\s*(?:''|"")|,\s*(?:''|"")(?=\))/g;

function foreignRootInText(text, set) {
  if (DEVICE_PATH_IN_TEXT.test(text)) return DEVICE_ENTRY;
  const searched = comparable(withoutHomeSubstitution(text)).replace(EMPTY_CODE_DEFAULT, '');
  const variants = [searched];
  if (searched.includes('./') || searched.endsWith('.')) variants.push(searched.replace(TRAILING_DOTS, '$1'));
  const texts = searched.includes('/.') ? [...variants, withoutDotSegments(searched)] : variants;
  for (const root of rootsOf(set)) {
    for (const candidate of texts) {
      if (spellingIn(candidate, root)) return root.entry;
      if (root.join && candidate.includes(root.joinName) && root.join.test(candidate)) return root.entry;
    }
  }
  return null;
}

// How a glob treats names that start with a dot: bash matches them only by a pattern that starts with a dot;
// PowerShell, cmd and the Glob and Grep tools match them like any other name.
const DOT_NAMES_HIDDEN = { dotNamesHidden: true };

// A glob segment (*, ?, [abc], [!abc], [^abc]) against one folder name.
function globMatches(pattern, name, options) {
  if (options.dotNamesHidden && name.startsWith('.') && !pattern.startsWith('.')) return false;
  return spellings.globMatches(pattern, name);
}

// An 8.3 short name (CLAUDE~1) against the long name it may stand for (.claude): its first letters, dots dropped.
function shortNameMatches(segment, name) {
  const short = SHORT_NAME.exec(segment);
  if (!short) return false;
  return name.replace(/^\.+/, '').replace(/[.\s]/g, '').startsWith(short[1]);
}

function segmentMatches(segment, name, options) {
  if (segment === name) return true;
  if (GLOB_CHARACTER.test(segment)) return globMatches(segment, name, options);
  return shortNameMatches(segment, name);
}

// A path's segments lie in the root's (an exact root: are the root's).
function startsWithSegments(candidate, rootSegments, options, exact = false) {
  if (options.globStar && candidate.includes(GLOB_STAR)) return globStarMatches(candidate, 0, rootSegments, 0, options, exact, new Set());
  if (candidate.length < rootSegments.length || (exact && candidate.length !== rootSegments.length)) return false;
  return rootSegments.every((name, index) => segmentMatches(candidate[index], name, options));
}

// The same for a glob whose ** segment stands for zero or more folders (the file tools' C:/**/.client/*.json reaches
// C:/Users/x/.client), from candidate segment `at` and root segment `rootAt` on. `failed` holds the positions already
// tried, so many ** segments cost no more than one pass per pair.
function globStarMatches(candidate, at, rootSegments, rootAt, options, exact, failed) {
  if (rootAt === rootSegments.length) return !exact || candidate.slice(at).every(segment => segment === GLOB_STAR);
  if (at === candidate.length) return false;
  const key = `${at}/${rootAt}`;
  if (failed.has(key)) return false;
  const matches = candidate[at] === GLOB_STAR
    ? globStarMatches(candidate, at + 1, rootSegments, rootAt, options, exact, failed)
      || globStarMatches(candidate, at, rootSegments, rootAt + 1, options, exact, failed)
    : segmentMatches(candidate[at], rootSegments[rootAt], options)
      && globStarMatches(candidate, at + 1, rootSegments, rootAt + 1, options, exact, failed);
  if (!matches) failed.add(key);
  return matches;
}

// The entry of the root an absolute path (c:/x/y, already comparable and normalized) lies in, else null.
function rootOfNormalized(normalized, options = DOT_NAMES_HIDDEN, set = FOREIGN_SET) {
  const loose = GLOB_CHARACTER.test(normalized) || SHORT_NAME_IN_PATH.test(normalized);
  const candidate = normalized.replace(/\/$/, '').split('/');
  for (const root of rootsOf(set)) {
    if (!loose && !root.lastNames.some(name => normalized.includes(name))) continue;
    if (root.segments.some(segments => startsWithSegments(candidate, segments, options, root.exact))) return root.entry;
  }
  return null;
}

// The foreignRoots entry an absolute path lies in, else null. `resolve` also compares its existing part resolved
// (8.3 short names, junctions, links) with the roots resolved the same way.
function foreignRootOfAbsolute(absolute, resolve, options = DOT_NAMES_HIDDEN, set = FOREIGN_SET) {
  const normalized = withoutParentSteps(withoutTrailingDotsOrSpaces(comparable(absolute)));
  const found = rootOfNormalized(normalized, options, set);
  if (found || !resolve) return found;
  const resolved = withoutParentSteps(withoutTrailingDotsOrSpaces(comparable(canonical(absolute))));
  const candidate = resolved.replace(/\/$/, '').split('/');
  const root = rootsOf(set).find(entry => [...entry.segments, ...canonicalSegmentsOf(entry)]
    .some(segments => startsWithSegments(candidate, segments, options, entry.exact)));
  return root ? root.entry : null;
}

// An NTFS stream after a file name (settings.json::$DATA, x.js:extra:$DATA) names that file's contents: the path
// without it. A drive's colon (c:) and a variable's ($env:TEMP) are no stream; null when the text has no stream.
function withoutStream(text) {
  const nameStart = Math.max(text.lastIndexOf('/'), text.lastIndexOf('\\')) + 1;
  const colon = text.indexOf(':', nameStart);
  if (colon <= nameStart || (nameStart === 0 && colon === 1)) return null;
  if (/\$\{?env$/i.test(text.slice(nameStart, colon))) return null;
  return text.slice(0, colon);
}

// A path without its \\?\ or \\.\ prefix. An administrative share is taken for its drive (localShare), so it is resolved
// on the local disk: no network call to the share's host, which may hang past the hook's timeout.
function localDrivePath(text) {
  return text.replace(/^[\\/]{2}\?[\\/]unc[\\/]/i, '//').replace(/^[\\/]{2}[?.][\\/]/, '')
    .replace(/^[\\/]{2}[^\\/\s]+[\\/]([a-z])\$(?=[\\/]|$)/i, '$1:');
}

// The foreignRoots entry an absolute path lies in, else null: pre-edit-write's and pre-read's file, with a \\?\ or
// \\.\ prefix and an NTFS stream removed and its existing part resolved.
function foreignRootOfPath(filePath, set = FOREIGN_SET) {
  const raw = String(filePath);
  if (DEVICE_PATH.test(raw) || PIPE_CLIMB.test(raw)) return DEVICE_ENTRY;
  const plain = localDrivePath(raw);
  const stream = withoutStream(plain);
  return foreignRootOfAbsolute(path.resolve(plain), true, DOT_NAMES_HIDDEN, set)
    || (stream ? foreignRootOfAbsolute(path.resolve(stream), true, DOT_NAMES_HIDDEN, set) : null);
}

// The value of a variable a word names; the home and temp folders also when the shell's own variable is unset.
function variableValue(name) {
  const upper = name.toUpperCase();
  if (process.env[name] !== undefined) return process.env[name];
  if (upper === 'HOME' || upper === 'USERPROFILE') return os.homedir();
  if (upper === 'TEMP' || upper === 'TMP' || upper === 'TMPDIR') return os.tmpdir();
  return undefined;
}

// The longest ${...} read; a longer one stays as written.
const MAX_EXPANSION_TEXT = 1024;
const EXPANSION_PARTS = /^([A-Za-z_]\w*|[0-9@*])(\[[^\]]*\])?(?:(:?[-=+?]|%%?|##?|\/\/?|\^\^?|,,?|:)([\s\S]*))?$/;
// ${x:-word}, ${x-word}, ${x:=word}, ${x=word}: the word when x is unset (or empty)
const DEFAULT_OPERATORS = new Set([':-', '-', ':=', '=']);
// ${x:+word}, ${x+word}: the word when x is set
const ALTERNATE_OPERATORS = new Set([':+', '+']);

// Where the } of the ${ at `offset` is, or -1; ${A:-${B:-x}} nests, and \} is a plain character when `escapes` is true.
function closingBrace(text, offset, escapes) {
  const end = Math.min(text.length, offset + MAX_EXPANSION_TEXT);
  let depth = 0;
  for (let at = offset + 2; at < end; at++) {
    if (escapes && text[at] === '\\') at++;
    else if (text[at] === '$' && text[at + 1] === '{') {
      depth++;
      at++;
    } else if (text[at] === '}') {
      if (depth === 0) return at;
      depth--;
    }
  }
  return -1;
}

// The bash expansion ${NAME[index]<operator>word} at `offset`, up to its own closing brace: { name, index, operator,
// word, length }. `name` is null for a form this does not read (${#x}, ${!x}, ${x@Q}); null when the brace is not closed.
function parameterExpansion(text, offset) {
  let close = closingBrace(text, offset, true);
  // (${x%\\} in double quotes reaches the hook as ${x%\})
  if (close < 0) close = closingBrace(text, offset, false);
  if (close < 0) return null;
  const [, name = null, index = '', operator = '', word = ''] = EXPANSION_PARTS.exec(text.slice(offset + 2, close)) || [];
  return { name, index, operator, word, length: close + 1 - offset };
}

// A ${x%pattern} or ${x#pattern} pattern as the source of a regular expression, or null for one this does not read: a
// class, an expansion or more than one *.
function affixSource(pattern) {
  const plain = pattern.replace(/["']/g, '');
  if (/[[$`(]/.test(plain) || plain.split('*').length > 2) return null;
  return plain.replace(/\\(.)/g, '$1').replace(/[\\^$.|+()[\]{}]/g, '\\$&').replace(/\*/g, '[\\s\\S]*').replace(/\?/g, '[\\s\\S]');
}

// A value without the shortest (% #) or longest (%% ##) end or start its pattern matches.
function withoutAffix(value, operator, pattern) {
  const source = affixSource(pattern);
  if (source === null || value.length > MAX_EXPANSION_TEXT) return null;
  const matcher = new RegExp(`^${source}$`);
  const fromEnd = operator.startsWith('%');
  for (let step = 0; step <= value.length; step++) {
    const size = operator.length === 1 ? step : value.length - step;
    const affix = fromEnd ? value.slice(value.length - size) : value.slice(0, size);
    if (matcher.test(affix)) return fromEnd ? value.slice(0, value.length - size) : value.slice(size);
  }
  return value;
}

// What ${x<operator>word} makes of the value x is set to; null for a word this does not read.
function operatorValue(value, operator, word) {
  if (operator === '' || DEFAULT_OPERATORS.has(operator) || operator === ':?' || operator === '?') return value;
  if (operator[0] === '%' || operator[0] === '#') return withoutAffix(value, operator, word);
  if (operator[0] === '/') {
    // ${x//\\//}: only the slashes change, which the comparison does itself
    if (/^[\\/]*$/.test(word)) return value;
    const [, pattern, replacement = ''] = /^((?:\\.|[^\\/])+)(?:\/([\s\S]*))?$/.exec(word.replace(/["']/g, '')) || [];
    if (pattern === undefined || /[*?[$`]|^[#%]/.test(pattern) || /[$`]/.test(replacement)) return null;
    const from = pattern.replace(/\\(.)/g, '$1');
    return operator === '//' ? value.replaceAll(from, () => replacement) : value.replace(from, () => replacement);
  }
  if (word !== '') return null;
  if (operator === '^^') return value.toUpperCase();
  if (operator === ',,') return value.toLowerCase();
  if (operator === '^') return value.slice(0, 1).toUpperCase() + value.slice(1);
  return operator === ',' ? value.slice(0, 1).toLowerCase() + value.slice(1) : null;
}

const withoutEndSlash = folder => folder.replace(/\\/g, '/').replace(/\/+$/, '');

// The plain spelling of an expansion with an operator, or null when it stays as written: ${HOME:?} and ${HOME%/} are
// ${HOME}, ${XDG_DATA_HOME:-$HOME/.local/share} is its word when the variable is unset here.
function plainExpansion({ name, index, operator, word }) {
  if (name === null || index !== '' || operator === '') return null;
  const value = variableValue(name);
  const usesWord = value === undefined ? DEFAULT_OPERATORS.has(operator) : ALTERNATE_OPERATORS.has(operator);
  if (usesWord) return withPlainExpansions(word.replace(/["']/g, ''));
  const changed = value === undefined ? null : operatorValue(value, operator, word);
  if (changed === null) return null;
  return withoutEndSlash(changed) === withoutEndSlash(value) ? `\${${name}}` : changed;
}

// A text with every ${NAME<operator>word} it can read in its plain spelling.
function withPlainExpansions(text) {
  let result = '';
  let cursor = 0;
  for (let at = text.indexOf('${'); at >= 0; at = text.indexOf('${', cursor)) {
    const expansion = parameterExpansion(text, at);
    const plain = expansion ? plainExpansion(expansion) : null;
    const end = plain === null ? at + 2 : at + expansion.length;
    result += text.slice(cursor, at) + (plain === null ? '${' : plain);
    cursor = end;
  }
  return result + text.slice(cursor);
}

// The working directory at the start of a word: $PWD, ${PWD}, PowerShell's $PWD.Path and $($PWD.Path).
const CURRENT_FOLDER = /^(?:\$\(\$pwd(?:\.path)?\)|\$(?:\{pwd\}|pwd)(?:\.path)?)(?=[\\/]|$)/i;

// A word as the absolute or relative path a shell would make of it (forward slashes), or null when it holds a
// variable that is not set here. $PWD gives a relative path: the environment's value is the folder the hook started in,
// not the one a cd before the command went to.
function expandWord(word) {
  const { text, unknownAt } = withVariableValues(word);
  return unknownAt < 0 ? shellPath(text) : null;
}

// The same of a word with a variable that is not set here, up to the name that holds the first one (../.x/$f/y gives
// ../.x/$f): the folders before it already tell whose the path is. null when no folder stands before it.
function expandKnownFolders(word) {
  const { text, unknownAt } = withVariableValues(word);
  const folders = text.slice(0, unknownAt).replace(/\\/g, '/');
  if (!folders.includes('/')) return null;
  return shellPath(folders + text.slice(unknownAt).replace(/[\\/][\s\S]*$/, ''));
}

// The word with the values of its variables, and where the first one stands that is not set here (it stays as written); -1
// when every one is known.
function withVariableValues(word) {
  const source = withPlainExpansions(word.replace(CURRENT_FOLDER, '.'));
  let text = '';
  let cursor = 0;
  let unknownAt = -1;
  for (const reference of source.matchAll(VARIABLE_REFERENCE)) {
    const value = variableValue(reference.slice(1, 6).find(Boolean));
    text += source.slice(cursor, reference.index);
    if (value === undefined && unknownAt < 0) unknownAt = text.length;
    text += value === undefined ? reference[0] : value;
    cursor = reference.index + reference[0].length;
  }
  return { text: text + source.slice(cursor), unknownAt };
}

// ~, ~user, /tmp, /c/ and WSL's /mnt/c/ in a path as the folders they stand for, with forward slashes.
function shellPath(expanded) {
  let text = expanded.replace(/\\/g, '/');
  const home = os.homedir().replace(/\\/g, '/');
  const user = path.basename(os.homedir()).toLowerCase();
  text = text.replace(/^~([^/]*)(?=\/|$)/, (match, name) => (name === '' || name.toLowerCase() === user ? home : match));
  if (/^\/tmp(?:\/|$)/i.test(text)) text = os.tmpdir().replace(/\\/g, '/') + text.slice('/tmp'.length);
  return text.replace(/^(?:\/mnt|(?:\/proc)?\/cygdrive)?\/([a-z])(?=\/|$)/i, '$1:');
}

// A path glued to a PowerShell parameter: -LiteralPath:../x (-vC:/x is a letter and a drive)
const PARAMETER_PATH = /^-[A-Za-z]{3,}:(.+)$/s;
// A path glued to a short option: -oC:/x, -C$HOME/x, -o.x
const SHORT_OPTION_PATH = /^-[A-Za-z]((?=\.|[^\\/]*[\\/]).+)$/s;

// The value part of an option word (--file=x, if=x, -Path:x, -oC:/x); null for a plain flag.
function optionValue(word) {
  const equals = word.indexOf('=');
  if (equals > 0) return word.slice(equals + 1);
  return (PARAMETER_PATH.exec(word) || SHORT_OPTION_PATH.exec(word))?.[1] ?? null;
}

// True when a working directory itself lies in a root of the set (the session was started there).
function insideRoot(directory, set) {
  if (!set.directoryRoots.has(directory)) {
    set.directoryRoots.set(directory, rootOfNormalized(path.posix.normalize(directory), DOT_NAMES_HIDDEN, set));
  }
  return set.directoryRoots.get(directory) !== null;
}

// The foreignRoots entry one word of a command names as a path, else null. `directories` are the working directories
// the command may run in (comparable absolute paths); a relative word is resolved against each. `options.dotNamesHidden`
// (the default) is bash's glob rule; PowerShell, cmd and the file tools pass false. Each brace alternative counts;
// `options.literalBraces`: no shell expands the word's braces, so their number does not matter.
function foreignRootOfWord(word, directories, options = DOT_NAMES_HIDDEN, set = FOREIGN_SET) {
  if (PIPE_CLIMB.test(word) || (set === FOREIGN_SET && DEVICE_WORD.test(word))) return DEVICE_ENTRY;
  if (word.length > MAX_PATH_WORD || word.includes('\n') || word.includes('://')) return null;
  const alternatives = braceAlternatives(word);
  // the alternatives past the cap are not checked, so the word is refused as if it named a root; one whose braces no
  // shell expands (quoted JSON, a jq program) is checked as it is written
  if (alternatives.truncated && !options.literalBraces) return TOO_MANY_ALTERNATIVES;
  for (const alternative of alternatives.truncated ? [word] : alternatives) {
    const found = foreignRootOfOneWord(alternative, directories, options, set);
    if (found) return found;
  }
  return null;
}

function foreignRootOfOneWord(rawWord, directories, options, set) {
  const word = withoutHomeSubstitution(rawWord);
  // --file=x and NAME=x name the path x
  const written = word.startsWith('-') || ASSIGNMENT_WORD.test(word) ? optionValue(word) : word;
  // curl -d @x and -F f=@x read the file x
  const value = written && written.replace(/^@/, '');
  if (!value) return null;
  // x::$DATA is x (and its $DATA no variable)
  const stream = withoutStream(value);
  return rootOfValue(value, directories, options, set) || (stream ? rootOfValue(stream, directories, options, set) : null);
}

function rootOfValue(value, directories, options, set) {
  // a working directory inside a root (resolveInside) makes any plain name a path inside it
  const shortcut = !set.resolveInside || !directories.some(directory => insideRoot(directory, set));
  if (shortcut && PLAIN_NAME.test(value) && !rootNames(set).has(value.toLowerCase().replace(/[. ]+$/, ''))) return null;
  const expanded = expandWord(value) ?? expandKnownFolders(value);
  if (expanded === null || expanded === '') return null;
  const lowered = withoutTrailingDotsOrSpaces(comparable(expanded));
  let candidates;
  if (DRIVE_PATH.test(lowered)) candidates = [lowered];
  else if (lowered.startsWith('/')) {
    // \Users\x without a drive lies on the drive of the working directory
    candidates = unique(directories.map(directory => LEADING_DRIVE.exec(directory)?.[0]).filter(Boolean)).map(drive => drive + lowered);
  } else {
    // a foreign root's folder as the working directory: relative words are not resolved against it, or every word
    // would be refused
    candidates = directories.filter(directory => set.resolveInside || !insideRoot(directory, set))
      .map(directory => inDirectory(directory, lowered));
  }
  for (const candidate of candidates) {
    const normalized = withoutParentSteps(candidate);
    const found = rootOfNormalized(normalized, options, set);
    if (found) return found;
    // an absolute drive path may run through a junction (C:\Documents and Settings is C:\Users): resolve its existing part
    if (SHORT_NAME_IN_PATH.test(normalized) || DRIVE_PATH.test(lowered)) {
      const resolved = foreignRootOfAbsolute(normalized, true, options, set);
      if (resolved) return resolved;
    }
  }
  return null;
}

// A root's folders as written and resolved, worked out once (a tool input of many paths checks each against them).
function folderAbsolutesOf(root) {
  if (!root.folderAbsolutes) root.folderAbsolutes = unique([...root.absolutes, ...canonicalAbsolutesOf(root)]);
  return root.folderAbsolutes;
}

// A folder as directoryOf gives it (c:/x, c:/ for a drive's root, / for Git Bash's root) as an absolute path on disk.
// A bare drive (c:) from any other caller is that drive's root too: path.resolve would make it the current folder on
// that drive.
function absoluteFolder(folder) {
  const text = String(folder);
  return path.resolve(DRIVE_ROOT.test(text.toLowerCase()) ? `${text}/` : text);
}

// The foreignRoots entry whose folder lies inside `folder` (a search of a root's parent folder reads the root), else
// null. With `homeExempt` the home folder itself is left out: every home root lies in it, and a tool that only lists
// names there reads none of their contents. A content search (Grep) passes false.
function foreignRootBelow(folder, homeExempt = true) {
  const plain = absoluteFolder(String(folder).replace(/^[\\/]{2}[?.][\\/]/, ''));
  const home = comparable(path.resolve(os.homedir())).replace(/\/$/, '');
  const folders = unique([plain, canonical(plain)]);
  if (homeExempt && folders.some(candidate => comparable(candidate).replace(/\/$/, '') === home)) return null;
  const root = foreignRoots().find(entry => folderAbsolutesOf(entry)
    .some(absolute => folders.some(candidate => isWithin(absolute, candidate))));
  return root ? root.entry : null;
}

let cachedFolderTexts = null;

// Every foreign root's folder as comparable text, as written and resolved, without a trailing slash.
function foreignFolderTexts() {
  if (!cachedFolderTexts) {
    cachedFolderTexts = unique(foreignRoots().flatMap(folderAbsolutesOf)
      .map(absolute => comparable(absolute).replace(/\/$/, '')));
  }
  return cachedFolderTexts;
}

// True when an absolute folder is a foreign root, holds one or lies in one, compared as text only (no disk access),
// so a glob's many matches can be sorted out before the full checks resolve the few that remain.
function mayLeadToForeign(folder) {
  const text = comparable(absoluteFolder(folder)).replace(/\/$/, '');
  return foreignFolderTexts().some(root => root === text || root.startsWith(`${text}/`) || text.startsWith(`${root}/`));
}

// A working directory in the form foreignRootOfWord takes, or null when the word is no directory the hook can resolve.
function directoryOf(word, directories) {
  const expanded = expandWord(word);
  if (expanded === null) return null;
  const lowered = comparable(expanded === '' ? os.homedir() : expanded);
  // cd / in Git Bash: the root whose c/ ... z/ are the drives
  if (lowered === GIT_BASH_ROOT) return lowered;
  // cd /c (expanded to c:) and c:/: a drive's root keeps its slash, since a bare c: is the current folder on that drive
  // for path.resolve and rg (a Grep of C:/ would search the hook's own folder instead of the drive)
  if (DRIVE_ROOT.test(lowered)) return `${lowered}/`;
  if (DRIVE_PATH.test(lowered)) {
    // Windows' rules: .. above a drive's root stays at that root (c:/.. is c:/)
    const normalized = withoutParentSteps(lowered);
    return normalized.length > DRIVE_ROOT_LENGTH ? normalized.replace(/\/$/, '') : normalized;
  }
  if (lowered.startsWith('/') || directories.length === 0) return null;
  const folder = inDirectory(directories[directories.length - 1], lowered);
  // Git Bash's root (cd /, then .) keeps its slash: without it the folder would read as no folder at all
  return folder === GIT_BASH_ROOT ? folder : folder.replace(/\/$/, '');
}

// A relative path in a working directory, comparable; below Git Bash's root (cd /) its c/ ... z/ names are the drives.
function inDirectory(directory, relative) {
  const joined = withoutParentSteps(`${directory === GIT_BASH_ROOT ? '' : directory}/${relative}`);
  return joined.replace(/^\/([a-z])(?=\/|$)/, '$1:');
}

// The replacement a refusal names: this client's own config dir and temp folder.
function ownCopyHint() {
  return `this client's own config dir (${ownConfigDir()}) or temp folder (${paths.TEMP_DIR})`;
}

// client.json guardSwitches (Claude Code's disableAllHooks) are settings keys that switch every hook off, and a
// project's settings file (<repo>/<folder>/settings.json or settings.local.json, <folder> one of client.json
// switchSettingsFolders or else the name of the default config dir) wins over the user's. The pattern of such a key
// set to true in JSON text (with escaped quotes too, as in a shell string); null when the client has none.
function guardSwitchPattern() {
  const names = client.guardSwitches || [];
  if (names.length === 0) return null;
  return new RegExp(String.raw`\b(?:${names.map(spellings.escapeRegExp).join('|')})\b\\?["']?\s*:\s*true\b`, 'g');
}

// The folder name a project's settings files are in: the last name of the first ~/ configDirDefault entry.
function projectSettingsFolder() {
  const entry = client.configDirDefault.find(candidate => HOME_ENTRY.test(candidate));
  return entry ? path.posix.basename(entry) : null;
}

const PROJECT_SETTINGS_NAME = /^settings(?:\.local)?\.json$/i;

// The separators, dots and spaces that end a path, which Windows drops (settings.json\. opens settings.json).
const TRAILING_SEPARATORS_DOTS_SPACES = /[\\/. ]+$/;

// The project folders whose settings files can set a guard switch, each as its folder names: client.json
// switchSettingsFolders (Copilot's .github/copilot and .claude), else the config dir's folder name.
function switchSettingsFolders() {
  const folders = client.switchSettingsFolders || [projectSettingsFolder()];
  return folders.filter(Boolean).map(folder => folder.split('/'));
}

// True for a file whose name matches the pattern in a folder with these last names; . and .. segments, trailing
// separators, dots and spaces and an NTFS stream are dropped first.
function isFileInFolder(filePath, folderParts, namePattern) {
  const text = path.win32.normalize(String(filePath)).replace(TRAILING_SEPARATORS_DOTS_SPACES, '').replace(/\\/g, '/');
  const parts = (withoutStream(text) || text).replace(TRAILING_SEPARATORS_DOTS_SPACES, '').split('/');
  const name = parts.pop() || '';
  if (folderParts === null || !namePattern.test(name) || parts.length < folderParts.length) return false;
  return parts.slice(-folderParts.length).join('/').toLowerCase() === folderParts.join('/').toLowerCase();
}

// True for a settings file (settings.json, settings.local.json) in a folder where a guard switch turns the hooks off.
const isSwitchSettingsFile = filePath => switchSettingsFolders().some(parts => isFileInFolder(filePath, parts, PROJECT_SETTINGS_NAME));

const PROJECT_TOML_NAME = /^config\.toml$/i;

// True for a project's config.toml in a folder named as the config dir (.codex/config.toml), where a client.json
// tomlGuardSwitches key turns the hooks off; false for a client without such keys.
const isTomlSwitchFile = filePath => isFileInFolder(filePath, tomlSwitchFolderParts(), PROJECT_TOML_NAME);

function tomlSwitchFolderParts() {
  const folder = (client.tomlGuardSwitches || []).length === 0 ? null : projectSettingsFolder();
  return folder === null ? null : [folder];
}

// True when a text names a file (a pattern text) in a folder with these last names (<folder>/x, <folder>\x).
function namesFileInFolder(text, folderParts, nameText) {
  if (folderParts === null) return false;
  const folder = folderParts.map(spellings.escapeRegExp).join(String.raw`[\\/]+`);
  return new RegExp(String.raw`(?:^|[\\/'"\s=])${folder}[\\/]+${nameText}`, 'i').test(text);
}

// True when a text names such a settings file (<folder>/settings.local.json, <folder>\settings.json).
const namesSwitchSettingsFile = text => switchSettingsFolders()
  .some(parts => namesFileInFolder(text, parts, String.raw`settings(?:\.local)?\.json`));

// A project file this client's guard switches can be set in, JSON or TOML, as a path and as named in a text; a client
// without switches of a kind has no such file.
const hasJsonSwitches = (client.guardSwitches || []).length > 0;
const isSwitchFile = filePath => (hasJsonSwitches && isSwitchSettingsFile(filePath)) || isTomlSwitchFile(filePath);
const namesSwitchFile = text => (hasJsonSwitches && namesSwitchSettingsFile(text))
  || namesFileInFolder(text, tomlSwitchFolderParts(), String.raw`config\.toml`);

// The installed guard (its entry: ~/<config>/hooks, ~/<config>/settings.json, the config dir) a text, a word or an
// absolute path names, else null: the same spellings and path handling as the foreign-root checks.
const guardRootIn = text => foreignRootIn(text, GUARD_SET);
const guardRootOfWord = (word, directories, options = DOT_NAMES_HIDDEN) => foreignRootOfWord(word, directories, options, GUARD_SET);
const guardFolderOfWord = (word, directories, options = DOT_NAMES_HIDDEN) => foreignRootOfWord(word, directories, options, GUARD_FOLDER_SET);
const guardRootOfPath = filePath => foreignRootOfPath(filePath, GUARD_SET);

module.exports = { ALTERNATE_OPERATORS, DEFAULT_OPERATORS, DEVICE_ENTRY, GLOB_CHARACTER, MAX_BRACE_ALTERNATIVES, TOO_MANY_ALTERNATIVES, absoluteFolder, braceAlternatives, canonical, comparable, directoryOf,
  expandWord, foreignRootBelow, foreignRootIn, foreignRootOfPath, foreignRootOfWord, guardFolderOfWord, guardRootIn, guardRootOfPath, guardRootOfWord, guardSwitchPattern, isOwnClientPath, isSwitchFile,
  isSwitchSettingsFile, operatorValue, parameterExpansion, isTomlSwitchFile, projectSettingsFolder, tempFolders, isWithin, localDrivePath, mayLeadToForeign, namesSwitchFile, namesSwitchSettingsFile, numberRangeGlob,
  numberRangeSample, ownCopyHint };

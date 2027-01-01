'use strict';
// The git guard for reverse-engineering targets (pre-bash, through checkGit): in a repo that has .agents/project/re/,
// git add, git stage, git update-index --add, git mv, git commit -a and a commit of what is staged refuse a path that
// matches a pattern of .agents/project/re/targets.json ({"targets":[{"name","sha256","size","patterns":["glob",...]}]}) or the built-in list
// below (disc and ROM images, firmware images, app packages and binaries, Ghidra projects). A repo without that
// folder is never touched: it costs one existence check per folder level up to the repo root. Kept apart from
// secrets.js so targets.json stays readable. Node built-ins only; the caller passes the function that runs git.
// stagedFiles lists what an add or a commit takes in any repo, for pre-bash's check of secret files.
// Names are compared in lower case: Windows file names ignore case.

const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const RE_FOLDER = ['.agents', 'project', 're'];
const TARGETS_FILE = 'targets.json';
const LISTING_TIMEOUT_MS = 8000;
// stagedFiles runs in every repo and may stay silent, so a slow listing must not hold the call
const STAGED_LISTING_TIMEOUT_MS = 2500;
const FATAL_STATUS = 128;
const SHA256_TEXT = /^[0-9a-f]{64}$/i;
const HASH_CHUNK_BYTES = 1 << 20;
// hashing all files of one call: past this the call is refused, well before the client's hook time ends (which would
// let the command through)
const HASH_TIME_LIMIT_MS = 4000;
// what the hook needs of its time after the hashing, to print the refusal
const HASH_RESERVE_MS = 1000;
const TOO_SLOW_TO_HASH = 'too slow to hash';
// a path word the shell expands before git sees it ($name, $(...), a backtick)
// libfoo.so.1.1: a shared library with its version
const VERSIONED_LIBRARY_PATTERN = /\.so(\.\d+)+$/;
const EXPANDED_WORD = /[$`]/;
// git mv --dry-run fails like this when a source or the destination is not there yet, or a glob is not expanded
const MOVE_NOT_THERE_YET = /bad source|destination directory does not exist|destination '.*' is not a directory/;
const ARTIFACT_HINT = 'keep targets in <temp>/re/<target>/ and ignored, never in a commit';

// .md (Mega Drive) is left out of the built-in list: every Markdown file would match. Name such ROMs in targets.json.
const BUILT_IN_EXTENSIONS = new Set([
  // disc and ROM images
  '.iso', '.cue', '.bin', '.img', '.chd', '.cso', '.nes', '.sfc', '.smc', '.gb', '.gbc', '.gba', '.n64', '.z64', '.v64',
  '.nds', '.3ds', '.gen', '.sms', '.pce', '.pbp',
  // firmware images
  '.fw', '.rom', '.uf2', '.trx', '.squashfs', '.ubi', '.jffs2',
  // app packages and binaries
  '.apk', '.xapk', '.aab', '.ipa', '.appx', '.msix', '.exe', '.dll', '.so', '.dylib',
  // Ghidra projects and databases (.rep is a folder)
  '.gpr', '.gzf',
]);
const GHIDRA_FOLDER_EXTENSION = '.rep';

function toPosix(text) {
  return text.replace(/\\/g, '/');
}

// The characters a gitignore pattern escapes with a backslash (re_workspace.py writes them so): the backslash makes
// the next one a plain character. Any other backslash is a Windows path separator.
const ESCAPABLE = ' []*?!#\\';
const ESCAPE_MARK = '\u0000';

// A gitignore-style glob as a regular expression: ** any depth, * and ? inside one name; with no / it matches a name
// at any depth. A path under a matching folder matches too (the caller tests every leading folder).
function globToRegExp(glob) {
  // an escaped character becomes ESCAPE_MARK + the character, so the separator rewrite leaves it alone
  const marked = glob.trim().replace(/\\(.)/g, (whole, next) => (ESCAPABLE.includes(next) ? ESCAPE_MARK + next : whole));
  const normalized = toPosix(marked).replace(/\/+$/, '');
  const anchored = normalized.includes('/');
  const body = normalized.replace(/^\//, '');
  let source = '';
  for (let index = 0; index < body.length; index++) {
    const char = body[index];
    if (char === ESCAPE_MARK && index + 1 < body.length) {
      source += body[++index].replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    } else if (char === '*' && body[index + 1] === '*') {
      // **/ is any folders (or none); a ** that ends the glob or stands in a name is any run
      const folders = body[index + 2] === '/' && (index === 0 || body[index - 1] === '/');
      source += folders ? '(?:.*/)?' : '.*';
      index += folders ? 2 : 1;
    } else if (char === '*') {
      source += '[^/]*';
    } else if (char === '?') {
      source += '[^/]';
    } else if (char === '[' && body.indexOf(']', index + 2) > 0) {
      // a [...] class: [!x] is [^x]
      const end = body.indexOf(']', index + 2);
      const inside = body.slice(index + 1, end);
      const negated = inside.startsWith('!') || inside.startsWith('^');
      source += `[${negated ? '^' : ''}${(negated ? inside.slice(1) : inside).replace(/[\\^[]/g, '\\$&')}]`;
      index = end;
    } else {
      source += char.replace(/[.+^${}()|[\]\\]/g, '\\$&');
    }
  }
  return new RegExp(anchored ? `^${source}$` : `(^|/)${source}$`, 'i');
}

// The top of the repo that holds `folder` (the nearest folder up with a .git entry); null outside a repo. git prints its
// paths relative to this top.
function findRepoTop(folder) {
  let current = path.resolve(folder);
  for (;;) {
    if (fs.existsSync(path.join(current, '.git'))) return current;
    const parent = path.dirname(current);
    if (parent === current) return null;
    current = parent;
  }
}

function isDirectory(candidate) {
  try {
    return fs.statSync(candidate).isDirectory();
  } catch {
    return false;
  }
}

// { targets: [{ name, matchers, sha256, size }] } from targets.json (none when the file is absent); { error } when it cannot be read.
function readTargets(root) {
  const file = path.join(root, ...RE_FOLDER, TARGETS_FILE);
  let text;
  try {
    text = fs.readFileSync(file, 'utf8');
  } catch (error) {
    return error.code === 'ENOENT' ? { targets: [] } : { error: `${file} cannot be read (${error.code || error.message})` };
  }
  try {
    const parsed = JSON.parse(text.replace(/^﻿/, ''));
    if (!parsed || !Array.isArray(parsed.targets)) throw new Error('"targets" is not a list');
    const targets = parsed.targets.map(target => {
      if (!target || typeof target !== 'object') throw new Error('a target is not an object');
      const patterns = target.patterns === undefined ? [] : target.patterns;
      if (!Array.isArray(patterns) || patterns.some(pattern => typeof pattern !== 'string')) throw new Error('"patterns" is not a list of text');
      return {
        name: typeof target.name === 'string' ? target.name : '(unnamed)',
        matchers: patterns.filter(Boolean).map(globToRegExp),
        // a file target with both: a listed file of this size and hash is a copy of it, whatever its name
        sha256: typeof target.sha256 === 'string' && SHA256_TEXT.test(target.sha256) ? target.sha256.toLowerCase() : null,
        size: Number.isSafeInteger(target.size) && target.size >= 0 ? target.size : null,
      };
    });
    return { targets };
  } catch (error) {
    return { error: `${file} is not valid (${error.message})` };
  }
}

// What a repo-relative path is: the target's name (targets.json), 'built-in' for the built-in list, or null.
function matchedBy(relativePath, targets) {
  const segments = toPosix(relativePath).split('/').filter(Boolean);
  const lowerName = segments[segments.length - 1].toLowerCase();
  const extension = path.posix.extname(lowerName);
  if ((BUILT_IN_EXTENSIONS.has(extension) && lowerName !== extension) || VERSIONED_LIBRARY_PATTERN.test(lowerName)) return 'a disc, firmware, app or Ghidra file type';
  if (segments.some(segment => segment.toLowerCase().endsWith(GHIDRA_FOLDER_EXTENSION) && segment.length > GHIDRA_FOLDER_EXTENSION.length)) {
    return 'a Ghidra project folder (.rep)';
  }
  // every leading folder counts too: a pattern naming a folder covers what is inside it
  const prefixes = segments.map((segment, index) => segments.slice(0, index + 1).join('/'));
  for (const target of targets) {
    if (target.matchers.some(matcher => prefixes.some(prefix => matcher.test(prefix)))) return `target "${target.name}"`;
  }
  return null;
}

// The SHA-256 of a file, read in chunks; null when it cannot be read, TOO_SLOW_TO_HASH past the deadline.
function hashOfFile(file, deadline) {
  let handle;
  try {
    handle = fs.openSync(file, 'r');
    const hash = crypto.createHash('sha256');
    const chunk = Buffer.alloc(HASH_CHUNK_BYTES);
    for (let count = fs.readSync(handle, chunk, 0, chunk.length, null); count > 0; count = fs.readSync(handle, chunk, 0, chunk.length, null)) {
      hash.update(chunk.subarray(0, count));
      if (Date.now() > deadline) return TOO_SLOW_TO_HASH;
    }
    return hash.digest('hex');
  } catch {
    return null;
  } finally {
    if (handle !== undefined) fs.closeSync(handle);
  }
}

// The target whose bytes the file holds (same size, then same SHA-256), or null. Only a file whose size equals a
// target's size is hashed, so a listing of many files costs one stat each. TOO_SLOW_TO_HASH as for hashOfFile.
function copyOfTarget(absolute, targets, deadline) {
  const sized = targets.filter(target => target.sha256 !== null && target.size !== null);
  if (sized.length === 0) return null;
  let stats;
  try {
    stats = fs.statSync(absolute);
  } catch {
    return null;
  }
  const sameSize = stats.isFile() ? sized.filter(target => target.size === stats.size) : [];
  if (sameSize.length === 0) return null;
  const hash = hashOfFile(absolute, deadline);
  if (hash === TOO_SLOW_TO_HASH) return hash;
  return sameSize.find(target => target.sha256 === hash) || null;
}

// The folder the git command works in: the folder the hook follows, moved by each -C of the global flags.
function workingFolder(startFolder, globalArgs, toPath) {
  let folder = startFolder;
  for (let index = 0; index < globalArgs.length; index++) {
    if (globalArgs[index] === '-C' && globalArgs[index + 1] !== undefined) folder = path.resolve(folder, toPath(globalArgs[index + 1]));
  }
  return path.resolve(folder);
}

// The git dir and work tree the command names: --git-dir / --work-tree (glued or separate; a relative value is
// relative to the folder after the -C before it), else the GIT_DIR= / GIT_WORK_TREE= words in front of git.
function explicitPlaces(call, toPath) {
  let folder = call.folder;
  const places = { gitDir: null, workTree: null };
  const args = call.globalArgs;
  for (let index = 0; index < args.length; index++) {
    const glued = /^--(git-dir|work-tree)=(.*)$/.exec(args[index]);
    const separate = (args[index] === '--git-dir' || args[index] === '--work-tree') && args[index + 1] !== undefined;
    if (args[index] === '-C' && args[index + 1] !== undefined) folder = path.resolve(folder, toPath(args[++index]));
    else if (glued) places[glued[1] === 'git-dir' ? 'gitDir' : 'workTree'] = path.resolve(folder, toPath(glued[2]));
    else if (separate) {
      places[args[index] === '--git-dir' ? 'gitDir' : 'workTree'] = path.resolve(folder, toPath(args[index + 1]));
      index++;
    }
  }
  const env = {};
  for (const word of call.prefixWords || []) {
    // as written: git itself reads a relative index file from the top of the work tree
    const index = /^GIT_INDEX_FILE=(.*)$/.exec(word);
    if (index) env.GIT_INDEX_FILE = toPath(index[1]);
    const assignment = /^GIT_(DIR|WORK_TREE)=(.*)$/.exec(word);
    if (!assignment) continue;
    const key = assignment[1] === 'DIR' ? 'gitDir' : 'workTree';
    env[`GIT_${assignment[1]}`] = path.resolve(call.folder, toPath(assignment[2]));
    if (places[key] === null) places[key] = env[`GIT_${assignment[1]}`];
  }
  return { ...places, env };
}

// The top of the repo the command works on when it has .agents/project/re/, else null. A --work-tree is the top;
// with only a --git-dir the folder is the top (git's rule), tried with the folder above the git dir too.
function reTopOf(places, folder) {
  const hasReFolder = candidate => isDirectory(path.join(candidate, ...RE_FOLDER));
  if (places.workTree) return hasReFolder(places.workTree) ? places.workTree : null;
  if (places.gitDir) return [folder, path.dirname(places.gitDir)].find(hasReFolder) || null;
  const top = findRepoTop(folder);
  return top !== null && hasReFolder(top) ? top : null;
}

function listingFailure(what) {
  return { rule: `${what} could not be checked for reverse-engineering targets`, hint: 'split the command, or name the files one by one' };
}

// True when the word is the flag or an abbreviation git accepts (at least minimumLength characters), with or without =value.
function isFlag(word, longFlag, minimumLength) {
  const name = word.split('=')[0];
  return name.startsWith('--') && name.length >= minimumLength && longFlag.startsWith(name);
}

// The global flags the listing run keeps: where git works (-C, --git-dir, --work-tree) and how it reads pathspecs.
// Never -c, --config-env or --exec-path: a one-off config such as core.fsmonitor would run code inside the hook.
const PATHSPEC_GLOBAL_FLAGS = new Set(['--literal-pathspecs', '--glob-pathspecs', '--noglob-pathspecs', '--icase-pathspecs']);
const PLACE_FLAGS = new Set(['-C', '--git-dir', '--work-tree']);
const VALUE_GLOBAL_FLAGS = new Set(['-c', '--config-env', '--namespace', '--super-prefix', '--attr-source', '--shallow-file']);
function safeGlobalArgs(globalArgs, toPath) {
  const kept = [];
  for (let index = 0; index < globalArgs.length; index++) {
    const word = globalArgs[index];
    const glued = /^(--git-dir|--work-tree)=(.*)$/.exec(word);
    if (PLACE_FLAGS.has(word) && globalArgs[index + 1] !== undefined) {
      kept.push(word, toPath(globalArgs[index + 1]));
      index++;
    } else if (glued) {
      kept.push(`${glued[1]}=${toPath(glued[2])}`);
    } else if (PATHSPEC_GLOBAL_FLAGS.has(word)) {
      kept.push(word);
    } else if (VALUE_GLOBAL_FLAGS.has(word)) {
      index++;
    }
  }
  return kept;
}

// git's messages in English whatever the user's language: gitListing reads the text "did not match any file"
const ENGLISH_GIT_ENV = { LC_ALL: 'C', LANGUAGE: 'C' };

function runGit(call, args, timeout) {
  const config = ['-c', 'core.quotePath=false', '-c', 'core.fsmonitor=false'];
  return call.run('git', [...safeGlobalArgs(call.globalArgs, call.toPath), ...config, ...args],
    { cwd: call.folder, timeout, env: { ...process.env, ...call.gitEnv, ...ENGLISH_GIT_ENV } });
}

// The text lines of a git run, and whether it named a pathspec that matches no file; null when git did not run (time
// out, no git).
function gitListing(call, args) {
  const result = runGit(call, args, LISTING_TIMEOUT_MS);
  if (result.status === null || result.status < 0) return null;
  // a dry run that died (index.lock held, another fatal error) lists nothing, which is not "nothing staged"; an
  // unmatched pathspec is no failure here, the real command fails on it too (pathsOfAdd looks at the name itself)
  const hasUnmatched = result.status >= FATAL_STATUS && /did not match any file/.test(result.stderr);
  if (result.status >= FATAL_STATUS && !hasUnmatched) return null;
  return { lines: result.stdout.split(/\r?\n/).filter(Boolean), hasUnmatched };
}

function gitLines(call, args) {
  const listing = gitListing(call, args);
  return listing === null ? null : listing.lines;
}

function unquoted(line) {
  return line.replace(/^'(.*)'$/, '$1').replace(/^"(.*)"$/, '$1');
}

// The pathspec-from-file flag of the words: { present, readsInput } (the value - is standard input, which the listing
// run cannot feed).
function pathspecFile(words) {
  const at = words.findIndex(word => isFlag(word, '--pathspec-from-file', 13));
  if (at < 0) return { present: false, readsInput: false };
  const value = words[at].includes('=') ? words[at].slice(words[at].indexOf('=') + 1) : words[at + 1];
  return { present: true, readsInput: value === '-' };
}

const INTERACTIVE_LONG_FLAGS = [['--patch', 6], ['--interactive', 5], ['--edit', 4]];
function isInteractiveFlag(word) {
  return /^-[A-Za-z]*[pie][A-Za-z]*$/.test(word) || INTERACTIVE_LONG_FLAGS.some(([flag, length]) => isFlag(word, flag, length));
}

// The interactive flags of the words dropped: -p -i -e, even inside a cluster (-Ap is -A).
function withoutInteractiveFlags(words) {
  return words.flatMap(word => {
    if (/^-[A-Za-z]+$/.test(word)) {
      const letters = word.slice(1).replace(/[pie]/g, '');
      return letters === '' ? [] : [`-${letters}`];
    }
    return isInteractiveFlag(word) ? [] : [word];
  });
}

const isInside = (folder, absolute) => {
  const relative = path.relative(folder, absolute);
  return relative !== '..' && !relative.startsWith(`..${path.sep}`) && !path.isAbsolute(relative);
};

// The file or folder a pathspec word names, as an absolute path; null for an excluding one (:!x, :(exclude)x).
function pathOfPathspec(word, folder, call) {
  const magic = /^:(?:\(([^)]*)\)|([/!^]+):?)(.*)$/.exec(word);
  if (!magic) return path.resolve(folder, call.toPath(word));
  if (/[!^]/.test(magic[2] || '') || /\bexclude\b/.test(magic[1] || '')) return null;
  const isFromTop = (magic[2] || '').includes('/') || /\btop\b/.test(magic[1] || '');
  return path.resolve(isFromTop ? call.top : folder, magic[3]);
}

// The words of a git add that name nothing yet: an earlier part of the command (cp, curl -o) may write that file
// before git runs. A name that is there is listed by the dry run, and a deleted one (`removed`) stages nothing new.
// A glob counts as such a name even when all it matches now is tracked and unchanged: the part before may write a new
// match.
function namesNotThereYet(call, removed) {
  const dashes = call.rest.indexOf('--');
  const words = call.rest.filter((word, index) => (dashes >= 0 && index > dashes) || !word.startsWith('-'));
  const fromFile = pathspecFile(call.rest).present ? pathspecsFromFile(call) || [] : [];
  // git takes names from the top of a work tree that does not hold the folder it runs in (--work-tree)
  const folder = isInside(call.top, call.workFolder) ? call.workFolder : call.top;
  return [...words, ...fromFile].map(word => pathOfPathspec(word, folder, call))
    .filter(absolute => absolute !== null && !fs.existsSync(absolute) && !removed.some(gone => isInside(absolute, gone)));
}

// ~/repo/x and /c/repo/x as the path the shell gives git, when it lies in the repo (git stops at a path outside it).
function asGitGetsIt(word, call) {
  if (!/^(?:~(?:[\\/]|$)|\/[a-z](?:\/|$))/i.test(word)) return word;
  const absolute = path.resolve(call.toPath(word));
  return isInside(call.top, absolute) ? absolute : word;
}

// The paths git add would take, relative to the repo top: git add --dry-run with the same flags and pathspecs (it
// honors .gitignore, -A, -u, -f). An interactive add (-p, -i, -e) may stage any tracked change: listed as -u. One name
// that matches nothing ends the dry run before it lists the others: it runs again without that name, which is checked
// as it is written.
function pathsOfAdd(call) {
  const interactive = call.rest.some(isInteractiveFlag);
  const flags = (interactive ? ['-u', ...withoutInteractiveFlags(call.rest)] : call.rest).map(word => asGitGetsIt(word, call));
  // a folder that an earlier part of the command makes: git cannot run there yet, the words are checked as written
  if (!isDirectory(call.folder)) return { fromGit: [], fromWords: namesNotThereYet(call, []) };
  const first = gitListing(call, ['add', '--dry-run', ...flags]);
  if (first === null) return null;
  const lines = first.hasUnmatched ? gitLines(call, ['add', '--dry-run', '--ignore-missing', ...flags]) : first.lines;
  if (lines === null) return null;
  // a "remove" line is a deletion: it takes nothing new into the repo
  const named = action => lines.filter(line => line.startsWith(`${action} `)).map(line => unquoted(line.slice(action.length + 1)));
  const removed = first.hasUnmatched ? named('remove').map(name => path.resolve(call.top, name)) : [];
  return { fromGit: named('add'), fromWords: first.hasUnmatched ? namesNotThereYet(call, removed) : [] };
}

// The files an earlier part of the command copies to a place this git add takes (call.copiedFiles), as { source,
// target }: the dry run cannot list them, they are not there yet. One that .gitignore keeps out is none, unless -f takes it.
function copiedFilesOfAdd(call) {
  const dashes = call.rest.indexOf('--');
  const flags = call.rest.filter((word, index) => word.startsWith('-') && (dashes < 0 || index < dashes));
  const takesTrackedOnly = flags.some(word => isFlag(word, '--update', 4) || /^-[A-Za-z]*u/.test(word));
  if (takesTrackedOnly) return [];
  const words = call.rest.filter((word, index) => (dashes >= 0 && index > dashes) || !word.startsWith('-'));
  const isTaken = file => words.length === 0 || words.some(word => takesFile(word, file, call));
  const isForced = flags.some(word => isFlag(word, '--force', 4) || /^-[A-Za-z]*f/.test(word));
  const isIgnored = file => !isForced && runGit(call, ['check-ignore', '-q', '--', file], LISTING_TIMEOUT_MS).status === 0;
  return (call.copiedFiles || []).flatMap(copiedTo).filter(({ source, target }) => isInside(call.top, target) && fs.existsSync(source)
    && !isDirectory(source) && isTaken(target) && !isIgnored(target));
}

// The files a copy makes: inside a destination that is a folder; one that is not there yet may be a folder made earlier in
// the line, so both.
function copiedTo({ source, destination }) {
  const inside = { source, target: path.join(destination, path.basename(source)) };
  if (isDirectory(destination)) return [inside];
  return fs.existsSync(destination) ? [{ source, target: destination }] : [{ source, target: destination }, inside];
}

// Whether a pathspec word names the file, a folder above it or a pattern that matches it.
function takesFile(word, file, call) {
  const named = pathOfPathspec(word, call.workFolder, call);
  if (named === null) return false;
  if (isInside(named, file)) return true;
  if (!/[*?[]/.test(word)) return false;
  const relative = toPosix(path.relative(call.workFolder, file));
  return globToRegExp(word).test(relative) || globToRegExp(`${word}/**`).test(relative);
}

// git mv: the destination word (relative to the folder) and each possible destination of a "Renaming <a> to <b>" line,
// which are tried against the repo top and the folder both. A source leaves its name behind, so only its bytes are
// checked (contentOnly).
function pathsOfMove(call) {
  const words = call.rest.filter(word => !word.startsWith('-')).map(word => asGitGetsIt(word, call));
  const sources = words.slice(0, -1);
  const destination = words.slice(-1);
  const result = isDirectory(call.folder) ? runGit(call, ['mv', '--dry-run', ...call.rest.map(word => asGitGetsIt(word, call))], LISTING_TIMEOUT_MS) : null;
  const isAhead = result === null || (result.status >= FATAL_STATUS && MOVE_NOT_THERE_YET.test(result.stderr));
  if (!isAhead && (result.status === null || result.status < 0 || result.status >= FATAL_STATUS)) return null;
  const lines = isAhead ? [] : result.stdout.split(/\r?\n/);
  const destinations = [];
  for (const line of lines) {
    const match = /^Renaming (.*)$/.exec(line);
    if (!match) continue;
    for (let at = match[1].indexOf(' to '); at >= 0; at = match[1].indexOf(' to ', at + 1)) destinations.push(match[1].slice(at + 4));
  }
  // not there yet: inside a destination that is a folder, each source keeps its name
  const intoFolder = isAhead ? destination.flatMap(folder => sources.map(source => path.posix.join(toPosix(folder), path.posix.basename(toPosix(source))))) : [];
  return { fromGit: destinations, fromWords: [...destination, ...intoFolder, ...destinations], contentOnly: sources };
}

// update-index --add (or --index-info, which adds without it): the names it would put in the index; null when it
// reads them from standard input.
function pathsOfUpdateIndex(call) {
  if (call.rest.some(word => isFlag(word, '--stdin', 5) || isFlag(word, '--index-info', 9))) return null;
  const words = call.rest.filter(word => !word.startsWith('-'));
  // --cacheinfo <mode>,<object>,<path> or <mode> <object> <path>: the path is the last part
  return { fromGit: [], fromWords: words.flatMap(word => [word, word.slice(word.lastIndexOf(',') + 1)]) };
}

// The tracked files commit -a (or commit <paths>) would stage: the changed ones, not the deleted, from the repo top. For
// paths also what is staged under them: a commit with paths commits that content too.
function pathsOfCommit(call, pathspecs) {
  const lines = gitLines(call, ['diff', '--name-only', '--no-relative', '--diff-filter=d', '--', ...pathspecs]);
  if (lines === null) return null;
  if (pathspecs.length === 0) return { fromGit: lines, fromWords: [] };
  const staged = stagedLists(call, pathspecs);
  return staged === null ? null : { ...staged, fromGit: [...lines, ...staged.fromGit] };
}

// What the index holds against HEAD: the new names (a copy and a rename count as new ones) to match, and the changed
// files, whose names are in the repo already, for their bytes alone.
function stagedLists(call, pathspecs) {
  const list = filter => gitLines(call, ['diff', '--cached', '--no-renames', '--name-only', '--no-relative', `--diff-filter=${filter}`, '--', ...pathspecs]);
  const added = list('ACT');
  const changed = list('M');
  if (added === null || changed === null) return null;
  return { fromGit: added, fromWords: [], contentOnly: changed.map(name => path.resolve(call.top, name)) };
}

// A C-quoted pathspec line ("a\tb", "caf\303\251") as the name it stands for.
function unquoteC(line) {
  if (!/^".*"$/.test(line)) return line;
  const bytes = [];
  const escapes = { n: 10, t: 9, r: 13, a: 7, b: 8, f: 12, v: 11 };
  const body = line.slice(1, -1);
  for (let index = 0; index < body.length; index++) {
    const octal = /^[0-3][0-7]{2}/.exec(body.slice(index + 1, index + 4));
    if (body[index] !== '\\') bytes.push(...Buffer.from(body[index]));
    else if (octal) {
      bytes.push(parseInt(octal[0], 8));
      index += 3;
    } else {
      const next = body[++index];
      bytes.push(next in escapes ? escapes[next] : next.charCodeAt(0));
    }
  }
  return Buffer.from(bytes).toString('utf8');
}

// The pathspecs the --pathspec-from-file of a commit names, read here (relative to the git command's folder) instead
// of by a git dry run, which would hash the listed files into .git/objects and lock the index. null when unreadable.
function pathspecsFromFile(call) {
  const at = call.rest.findIndex(word => isFlag(word, '--pathspec-from-file', 13));
  const value = call.rest[at].includes('=') ? call.rest[at].slice(call.rest[at].indexOf('=') + 1) : call.rest[at + 1];
  const nulSeparated = call.rest.some(word => isFlag(word, '--pathspec-file-nul', 13));
  let text;
  try {
    text = fs.readFileSync(path.resolve(workingFolder(call.folder, call.globalArgs, call.toPath), call.toPath(value)), 'utf8');
  } catch {
    return null;
  }
  const lines = nulSeparated ? text.split('\0') : text.split('\n').map(line => unquoteC(line.replace(/\r$/, '')));
  return lines.filter(Boolean);
}

// The pathspecs of the --pathspec-from-file and of `words`, the path words of the command line (the flag's own value, when
// it is a word of its own, is none); null when the file is unreadable.
function withPathspecsFromFile(call, words) {
  const filePathspecs = pathspecsFromFile(call);
  if (filePathspecs === null) return null;
  const separateValue = call.rest.findIndex(word => isFlag(word, '--pathspec-from-file', 13) && !word.includes('='));
  return [...words.filter(word => separateValue < 0 || word !== call.rest[separateValue + 1]), ...filePathspecs];
}

// commit --pathspec-from-file=<f>: the tracked changes under the pathspecs of the file and of the command line.
function pathsOfCommitFromFile(call) {
  const pathspecs = withPathspecsFromFile(call, call.commitPathspecs);
  if (pathspecs === null) return null;
  // no pathspec at all: git commit has nothing to take (and an empty diff pathspec would list every change)
  if (pathspecs.length === 0) return { fromGit: [], fromWords: [] };
  return pathsOfCommit(call, pathspecs);
}

// True when the commit takes the whole index: -a, -i/--include, or no paths and no pathspec file. A commit with paths
// alone (git's --only) commits just those paths and leaves what else is staged out.
function commitTakesIndex(call) {
  if (call.commitAll) return true;
  const words = call.flagWords || call.rest;
  const include = words.some(word => isFlag(word, '--include', 4) || /^-[^-mFCctSu]*i/.test(word));
  // an expanded path word may name nothing, or anything that is staged
  if (call.commitPathspecs.some(word => EXPANDED_WORD.test(word))) return true;
  const hasPaths = call.commitPathspecs.length > 0 || pathspecFile(call.rest).present;
  return include || !hasPaths;
}

// A commit: what it takes of the index, plus what -a or its paths would stage.
function pathsOfCommitCall(call) {
  const takes = pathsOfCommitTakes(call);
  if (takes === null) return null;
  if (!commitTakesIndex(call)) return takes;
  // the whole index, whatever put a file there (git apply --cached, restore --staged --source, read-tree)
  const staged = stagedLists(call, []);
  if (staged === null) return null;
  return {
    fromGit: [...staged.fromGit, ...takes.fromGit],
    fromWords: [...staged.fromWords, ...takes.fromWords],
    contentOnly: [...staged.contentOnly, ...(takes.contentOnly || [])],
  };
}

function pathsOfCommitTakes(call) {
  // commit: -a stages every changed tracked file; commit <paths> takes those paths as they are
  if (call.commitAll) return pathsOfCommit(call, []);
  if (pathspecFile(call.rest).present) return pathsOfCommitFromFile(call);
  const pathspecs = literalPathspecs(call);
  if (pathspecs.length > 0) return pathsOfCommit(call, pathspecs);
  return { fromGit: [], fromWords: [] };
}

// commit's path words that the hook can read, as git gets them.
function literalPathspecs(call) {
  return call.commitPathspecs.filter(word => !EXPANDED_WORD.test(word)).map(word => asGitGetsIt(word, call));
}

// The paths the git call would stage or name, or null when they could not be listed.
function pathsOf(call) {
  if (call.subcommand === 'add' || call.subcommand === 'stage') return pathsOfAdd(call);
  if (call.subcommand === 'mv') return pathsOfMove(call);
  if (call.subcommand === 'update-index') return pathsOfUpdateIndex(call);
  return pathsOfCommitCall(call);
}

const GUARDED_SUBCOMMANDS = new Set(['add', 'stage', 'mv', 'update-index', 'commit']);

// Whether the call stages anything: a dry run, a commit of what is staged already, or an update-index that adds
// nothing, does not.
function stages(call) {
  const beforeDashes = call.rest.slice(0, call.rest.indexOf('--') < 0 ? call.rest.length : call.rest.indexOf('--'));
  if (call.subcommand === 'commit') {
    // flagWords: the message values of -m and the like are no flags; the word after a short group that ends in a
    // value letter (-am "--dry-run") is such a value too
    const words = call.flagWords || call.rest;
    if (words.some((word, index) => isFlag(word, '--dry-run', 5) && !/^-[A-Za-z]*[mFCcutS]$/.test(words[index - 1] || ''))) return false;
    return true;
  }
  if (call.subcommand === 'add' || call.subcommand === 'stage' || call.subcommand === 'mv') {
    if (beforeDashes.some(word => isFlag(word, '--dry-run', 5) || /^-[A-Za-z]*n[A-Za-z]*$/.test(word))) return false;
  }
  if (call.subcommand === 'update-index') return call.rest.some(word => isFlag(word, '--add', 4) || isFlag(word, '--index-info', 9));
  return true;
}

// Returns { rule, hint } when the git call would stage a reverse-engineering target, else null. `call`:
//   { globalArgs, prefixWords, subcommand, rest, flagWords, folder, copiedFiles, run, toPath, inputUnknown, commitAll,
//     commitPathspecs }
// prefixWords = the words before git (GIT_DIR=x git add ...); flagWords = rest without the values of -m and the like.
// copiedFiles = the copies earlier in the command line, { source, destination } (absolute paths);
// folder = where the hook thinks the command runs (a Windows path); toPath = Git Bash path -> Windows path;
// inputUnknown = the command's paths come from somewhere the hook cannot read (xargs, {}, a variable);
// commitAll = commit -a/--all/-am; commitPathspecs = commit's path words;
// remainingMs = the time the hook has left (optional; checks earlier in the command line may have used most of it).
function check(call) {
  if (!GUARDED_SUBCOMMANDS.has(call.subcommand) || !stages(call)) return null;
  const toPath = call.toPath || (text => text);
  const folder = workingFolder(call.folder, call.globalArgs, toPath);
  const places = explicitPlaces(call, toPath);
  const top = reTopOf(places, folder);
  if (top === null) return null;
  const read = readTargets(top);
  // a commit of what is staged already still meets the built-in list when targets.json is unreadable
  const plainCommit = call.subcommand === 'commit' && !call.commitAll && call.commitPathspecs.length === 0 && !pathspecFile(call.rest).present;
  const targets = read.targets || [];
  const error = plainCommit ? null : read.error;
  if (error) {
    return { rule: `git ${call.subcommand} is refused while ${error}`, hint: 'fix the file, then retry' };
  }
  const what = `git ${call.subcommand}`;
  const isAdd = call.subcommand === 'add' || call.subcommand === 'stage';
  const fileFlags = isAdd || call.subcommand === 'commit' ? pathspecFile(call.rest) : null;
  if (call.inputUnknown || (fileFlags && fileFlags.readsInput)) return listingFailure(what);
  const listed = pathsOf({ ...call, toPath, gitEnv: places.env, top, workFolder: folder });
  if (listed === null) return listingFailure(what);
  // git prints names from the repo top; the words of the command are relative to its folder
  const absolutes = [...listed.fromGit.map(name => path.resolve(top, name)), ...listed.fromWords.map(name => path.resolve(folder, name))];
  const copied = isAdd ? copiedFilesOfAdd({ ...call, toPath, gitEnv: places.env, top, workFolder: folder }) : [];
  const moved = (listed.contentOnly || []).map(name => path.resolve(folder, name));
  const staged = [
    ...absolutes.map(target => ({ target, source: target, isNamed: true })),
    ...copied.map(copy => ({ ...copy, isNamed: true })),
    ...moved.map(target => ({ target, source: target, isNamed: false })),
  ];
  const timeLeft = call.remainingMs ? call.remainingMs() - HASH_RESERVE_MS : HASH_TIME_LIMIT_MS;
  const deadline = Date.now() + Math.min(HASH_TIME_LIMIT_MS, timeLeft);
  for (const { target: absolute, source, isNamed } of staged) {
    const relative = toPosix(path.relative(top, absolute));
    if (relative === '' || relative.startsWith('..') || path.isAbsolute(relative)) continue;
    const reason = isNamed ? matchedBy(relative, targets) : null;
    if (reason) return { rule: `${what} would stage ${relative}, ${reason} of .agents/project/re/`, hint: ARTIFACT_HINT };
    const copy = copyOfTarget(source, targets, deadline);
    if (copy === TOO_SLOW_TO_HASH) return { rule: `${what} would stage ${relative}, too large to compare with the target of its size in time`, hint: ARTIFACT_HINT };
    if (copy) return { rule: `${what} would stage ${relative}, a copy of target "${copy.name}" (same size and SHA-256) of .agents/project/re/`, hint: ARTIFACT_HINT };
  }
  return null;
}

// The -z entries of a git run that only reads: no lock taken, no object written; null when it failed.
function gitEntries(call, args) {
  const result = runGit(call, ['--no-optional-locks', ...args], STAGED_LISTING_TIMEOUT_MS);
  return result.status === 0 ? result.stdout.split('\0').filter(Boolean) : null;
}

// git's files under the pathspecs that a stage would take: the changed tracked ones, and with `untracked` (the flags of
// git ls-files that list them) the new ones; a deleted file is left out. The changed ones come from git diff: ls-files -m
// looks at one file after the other and takes over a second in a repo of many thousand files.
function changedFiles(call, pathspecs, untracked = []) {
  const changed = gitEntries(call, ['diff', '-z', '--name-only', '--no-relative', '--diff-filter=d', '--', ...pathspecs]);
  const added = untracked.length === 0 ? [] : gitEntries(call, ['ls-files', '-z', ...untracked, '--', ...pathspecs]);
  if (changed === null || added === null) return null;
  // (git diff prints names from the repo top, ls-files from the folder git runs in)
  return [
    ...changed.map(name => ({ path: path.resolve(call.top, name), isNew: false })),
    ...added.map(name => ({ path: path.resolve(call.workFolder, name), isNew: true })),
  ];
}

const WHOLE_TREE = [':/'];
// a glob or pathspec magic
const PATHSPEC_PATTERN = /^:|[*?[]/;

// What git add takes. A word that is neither a folder nor a pattern names one file, which pre-bash checks by its name.
function filesOfAdd(call) {
  const dashes = call.rest.indexOf('--');
  const flags = (dashes < 0 ? call.rest : call.rest.slice(0, dashes)).filter(word => word.startsWith('-'));
  const has = (letter, longFlag, minimumLength) => flags.some(word => isFlag(word, longFlag, minimumLength)
    || (letter !== null && new RegExp(`^-[A-Za-z]*${letter}`).test(word)));
  if (has(null, '--refresh', 5)) return [];
  const words = call.rest.filter((word, index) => (dashes >= 0 && index > dashes) || !word.startsWith('-'))
    .map(word => asGitGetsIt(word, call));
  const fromFile = pathspecFile(call.rest).present;
  const pathspecs = fromFile ? withPathspecsFromFile(call, words) : words;
  if (pathspecs === null) return null;
  const trackedOnly = has('u', '--update', 4) || has(null, '--renormalize', 5) || flags.some(isInteractiveFlag);
  const takesTree = trackedOnly || has('A', '--all', 3) || has(null, '--no-ignore-removal', 7);
  if (pathspecs.length === 0 && !takesTree) return [];
  const namesFile = word => !PATHSPEC_PATTERN.test(word) && !isDirectory(path.resolve(call.workFolder, call.toPath(word)));
  if (pathspecs.length > 0 && !fromFile && pathspecs.every(namesFile)) return [];
  const untracked = has('f', '--force', 4) ? ['-o'] : ['-o', '--exclude-standard'];
  return changedFiles(call, pathspecs.length > 0 ? pathspecs : WHOLE_TREE, trackedOnly ? [] : untracked);
}

// What a commit takes: the changed tracked files of -a or of its paths, and the files the index adds (a renamed one is not
// new).
function filesOfCommit(call) {
  const words = pathspecFile(call.rest).present ? withPathspecsFromFile(call, call.commitPathspecs) : literalPathspecs(call);
  if (words === null) return null;
  const takesIndex = commitTakesIndex(call);
  if (!takesIndex && words.length === 0) return [];
  // (takesChanges: -a, or --patch and --interactive, which offer every change)
  const taken = call.commitAll || (call.takesChanges && words.length === 0) ? WHOLE_TREE : words;
  const changed = taken.length === 0 ? [] : changedFiles(call, taken);
  const added = gitEntries(call, ['diff', '--cached', '-z', '--name-only', '--no-relative', '-M', '--diff-filter=A', '--', ...(takesIndex ? [] : words)]);
  if (changed === null || added === null) return null;
  return [...changed, ...added.map(name => ({ path: path.resolve(call.top, name), isNew: true }))];
}

// The files of a commit that ends a merge, a cherry-pick or a step of a rebase, without the new ones the other side's commit holds already.
function withoutMergedFiles(call, files) {
  const nameOf = file => toPosix(path.relative(call.top, file.path));
  const names = files.filter(file => file.isNew).map(nameOf);
  if (names.length === 0) return files;
  const merged = new Set(['MERGE_HEAD', 'CHERRY_PICK_HEAD', 'REBASE_HEAD']
    .flatMap(head => gitEntries(call, ['ls-tree', '-r', '-z', '--name-only', '--full-tree', head, '--', ...names]) || []));
  return files.filter(file => !file.isNew || !merged.has(nameOf(file)));
}

// The files a git add, stage or commit would take that `isWanted` picks by their absolute path: { files: [{ path, isNew:
// git does not track it yet, or no commit holds it }], folder: the one git runs in }. null when git cannot say (no repo, a
// failed or slow listing, pathspecs from standard input). `call` as for check.
function stagedFiles(call, isWanted) {
  const folder = workingFolder(call.folder, call.globalArgs, call.toPath);
  const places = explicitPlaces(call, call.toPath);
  const top = places.workTree || (places.gitDir ? folder : findRepoTop(folder));
  if (top === null || pathspecFile(call.rest).readsInput) return null;
  if (!stages(call)) return { files: [], folder };
  // git takes names from the top of a work tree that does not hold the folder it runs in (--work-tree)
  const listing = { ...call, gitEnv: places.env, top, workFolder: isInside(top, folder) ? folder : top };
  const isCommit = call.subcommand === 'commit';
  const listed = isCommit ? filesOfCommit(listing) : filesOfAdd(listing);
  if (listed === null) return null;
  const files = listed.filter(file => isWanted(file.path));
  return { files: isCommit ? withoutMergedFiles(listing, files) : files, folder };
}

module.exports = { check, globToRegExp, stagedFiles };

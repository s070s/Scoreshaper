'use strict';
// PreToolUse for the read-only file tools (Read, Glob, Grep; a client with other read tools has its plugin pass their
// input as it is) and for MCP tools (Claude's matcher ^mcp__; the adapters also send the tools they do not know):
// refuses a read of another agent client's folders and files (client.json foreignRoots), so their
// settings, sign-ins and sessions stay unread, as pre-bash refuses cat and Get-Content of them, and a read of a secret
// file (secrets.js: .env, *.pem, id_rsa, ...) in any folder, except by a tool that only lists names, and of the lines of
// this client's settings files that hold a secret. Every text of the input, in arrays and nested objects too, is checked
// as a path (relative ones against the tool's path field and the working directory) and as a folder the tool may search
// recursively; a search's pattern is text.
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');

const HOOK = 'pre-read';
const lib = require('./boot').loadLib(HOOK, 'refuse');
const foreign = lib.foreign;
// tool name (lower case) -> the input fields that hold a search text, never a path
const TEXT_FIELDS = { grep: new Set(['pattern']) };
// Grep's file filter: Claude's glob, or include (Codex grep_files, OpenCode grep)
const GREP_GLOB_FIELDS = ['glob', 'include'];
// the input fields that name the folder a tool reads in (Glob's and Grep's path, Codex list_dir's dir_path)
const FOLDER_FIELDS = ['path', 'directory', 'cwd', 'dir_path'];
// the field a search tool names several folders in, as one text or a list (Copilot's Grep and Glob: docs/CLIENT-FACTS.md);
// any other tool's paths (an MCP tool's) lists files. Only a client with client.json searchPathsField searches those
// folders instead of the working directory: another may drop the unknown field and search the working directory.
const FOLDER_LIST_FIELD = 'paths';
const PATHS_REPLACE_CWD = lib.client.searchPathsField === true;
const READ_RANGE_FIELD = lib.client.readRangeField;
// the file tools that search or list a folder (Grep, Glob, List: the adapters pass their clients' file tools under
// these names): they read the working directory without a path. Any other tool (a web search, an MCP tool named
// search or list) reads no file of the working directory.
const SEARCH_TOOL = /^(grep|glob|list)$/;
// the file tools that only list file names: a secret file's name is no read of its contents
const NAME_LIST_TOOL = /^(glob|list)$/;
const GLOB_CHARACTER = foreign.GLOB_CHARACTER;
// the file tools' globs match names that start with a dot too (*/settings.json finds .client/settings.json), and their
// ** stands for any number of folders (C:/**/.client/*.json)
const TOOL_GLOBS = { dotNamesHidden: false, globStar: true };
// nested input deeper than this is not a tool's input shape; its texts are still checked up to this depth
const MAX_INPUT_DEPTH = 8;
// An MCP tool's input mixes paths with prose, search queries, typed text and web addresses. A text with a space or a
// line break, or a URL other than file:, is prose: it is searched for a client's folder spelled as a whole path (code
// such as readFileSync('~/.client/auth.json')), never for a secret's name. A line with a space is a path all the same
// when it starts like a rooted one (ROOTED_START) and no second one follows (C:/a.js reads C:/.env), or when it holds a
// slash in a field named for a file (C:/Users/Test User/app/.env). A bare name (.env, server.key) counts as a file only
// in a field named for one.
const MCP_TOOL = /^mcp__/;
// An MCP tool whose own name (after the server's) says that it runs commands, and the fields that hold one: the command
// gets the shell tool's check. A tool that runs code (a `code` or `script` field) has its text searched as any other.
const COMMAND_TOOL = /run|exec|shell|terminal|command|bash|pwsh/;
const COMMAND_FIELDS = ['command', 'cmd'];
const POWERSHELL_NAME = /powershell|pwsh/;
const URL_SCHEME = /^[a-z][\w+.-]*:\/\//i;
const FILE_URL = /^file:/i;
// A file: URL anywhere in a text, and what a browser decodes in one: %xx escapes (%2Eclient) and a legacy C| drive.
const FILE_URL_IN_TEXT = /file:/i;
const URL_ESCAPE = /%([0-9a-f]{2})/gi;
const LEGACY_URL_DRIVE = /(file:\/*)([a-z])\|/gi;
// C:/x, ~/x, $HOME/x, ${HOME}/x, $env:TEMP/x, %TEMP%/x, file:/x and, of the texts that start with a slash, one with a
// second folder level and no space before it: "/renew the certs/server.pem" is a slash command and "// reads ./.env" a
// comment.
const ROOTED = /(?:(?:[a-z]:|~|\$\{?[\w:]+\}?|%[^%\s]+%|file:)[\\/]|[\\/]{1,2}[^\\/\s]+[\\/])/i;
const ROOTED_START = new RegExp(`^${ROOTED.source}`, 'i');
const SECOND_ROOTED_START = new RegExp(`\\s${ROOTED.source}`, 'i');
const ROUTE_START = /^\/([^\\/\s]{2,})\/\S*(?:\s+\S+){2}/;
const USUAL_ROOT_FOLDERS = new Set(['applications', 'bin', 'cygdrive', 'data', 'etc', 'home', 'library', 'media', 'mnt', 'opt', 'private', 'proc',
  'root', 'run', 'srv', 'tmp', 'users', 'usr', 'var', 'volumes', 'workspace', 'workspaces']);
const BARE_NAME = /^[^/\\~$%]+$/;
const PATH_FIELD = /path|file|dir|folder|cwd|root|uri|location|source|target|dest/i;
// An input with these text fields names a path inside a remote repository (GitHub's get_file_contents {owner, repo,
// path: '/'}), not a folder on this disk: only a text that can only be local (C:/x, ~/x, $HOME/x, %TEMP%\x) is
// checked as a folder that may hold another client's.
const REPOSITORY_FIELDS = ['owner', 'repo'];
const LOCAL_ROOTED = /^(?:[a-z]:|~|\$|%)/i;
const GREP_TOOL = 'grep';
const READ_TOOL = 'read';
// Grep's output modes that print no matched line, and its fields for the lines shown around one
const GREP_NAME_MODES = new Set(['files_with_matches', 'count']);
const GREP_CONTEXT_FIELDS = ['-A', '-B', '-C', 'context'];
// more texts than this in one input (counted once each) are refused unchecked; checking stops when less than
// MIN_REMAINING_MS is left, so a large input is checked as far as the time allows and refused, not let through
const MAX_INPUT_TEXTS = 5000;
const MIN_REMAINING_MS = 1000;
// a refusal quotes at most this many characters of a text (an MCP body may be many KB)
const MAX_SHOWN_TEXT = 160;
// the rg listing of a Grep's files ends this long before the hook's own time, and never runs longer than the max
const LISTING_RESERVE_MS = 1000;
const LISTING_MAX_MS = 5000;
// A clean listing (no secret file) is kept with the change times of the folders it covers and of the ignore files that
// shaped it, one file per search in pre-read-listings/ next to this hook (<config dir>/hooks/cc/ when installed). That
// folder lies in the installed guards, so the agent cannot write there (pre-edit-write and pre-bash refuse it): in the
// temp folder it could forge an entry and switch the secret check off. A Grep of the same folder within LISTING_CACHE_MS
// whose folders and ignore files are all unchanged reuses it instead of walking the tree again: a file added, removed
// or renamed changes its folder's time, an edited ignore file its own. Only a Grep with no glob, include or type is
// kept: a narrowed one lists too few files to stamp every folder. Not seen: a file added in a folder that held no
// listed file (an empty one, or one whose files are all ignored), and a change above the searched folder (an ignore
// file there, a .git removed, git's global excludes file), so the time limit stays short.
const LISTING_CACHE_FOLDER = path.join(__dirname, 'pre-read-listings');
const LISTING_CACHE_MS = 60000;
// a listing of more folders than this is not kept: checking their times would cost about as much as the walk
const LISTING_CACHE_MAX_FOLDERS = 20000;
// a folder changed this close to the walk's start, or later, may have changed during it: that listing is not kept
const LISTING_CLOCK_SLACK_MS = 100;
// the ignore files rg reads in each folder (git's only inside a repository)
const IGNORE_FILE_NAMES = new Set(['.gitignore', '.ignore', '.rgignore']);

function stop(rule, replacement) {
  lib.block(HOOK, rule, replacement);
}

// The check of an MCP tool's command as the shell tool's: pre-bash.js runs on it and its refusal or ask is this hook's.
function checkCommandOf(toolName, toolInput, input) {
  const command = COMMAND_FIELDS.map(name => toolInput[name]).find(value => typeof value === 'string' && value.trim() !== '');
  if (command === undefined || !COMMAND_TOOL.test(toolName.split('__').pop())) return;
  const payload = { ...input, tool_name: POWERSHELL_NAME.test(toolName) ? 'PowerShell' : 'Bash', tool_input: { command } };
  const result = lib.run(process.execPath, [path.join(__dirname, 'pre-bash.js')], { input: JSON.stringify(payload) });
  if (result.status === 2) {
    lib.writeErr(result.stderr);
    process.exit(2);
  }
  if (result.status !== 0) stop('the command of this call could not be checked', 'the shell tool');
  if (result.stdout !== '') lib.writeOut(result.stdout);
}

// Tools that may write, by their names (MCP servers' and other clients'): their paths are held off the installed guards.
// The client's own edit tools go to pre-edit-write.js instead.
const WRITING_TOOL = /write|edit|move|create|delete/;
const GUARD_HINT = 'ask me (install.ps1 rebuilds it from the set-up repo)';

// True when a text (relative to the folders) leads into the installed guards.
function leadsIntoGuards(value, directories) {
  return Boolean(foreign.guardRootOfWord(value, directories, { ...TOOL_GLOBS, literalBraces: true })
    || (path.isAbsolute(value) && !GLOB_CHARACTER.test(value) && foreign.guardRootOfPath(value)));
}

// The folders the input's single folder fields name.
function folderFieldsOf(toolInput) {
  return FOLDER_FIELDS.map(name => toolInput[name]).filter(value => typeof value === 'string' && value !== '');
}

// The folders a search tool reads, as its input names them: its first folder field and every entry of paths. An empty
// text stands for the working directory, which is read too when no folder field, nor paths where it counts as one
// (PATHS_REPLACE_CWD), names a folder.
function searchFolders(toolInput) {
  const listed = [toolInput[FOLDER_LIST_FIELD]].flat(MAX_INPUT_DEPTH).filter(value => typeof value === 'string');
  const single = folderFieldsOf(toolInput).slice(0, 1);
  const namesFolder = single.length > 0 || (PATHS_REPLACE_CWD && listed.length > 0);
  return [...new Set([...(namesFolder ? single : ['']), ...listed])];
}

// The working directories a relative input field is read from: the folders the tool names, then the session's folder.
function readDirectories(folders, cwd) {
  return [...[...new Set(folders)].map(folder => path.resolve(cwd, folder)), cwd]
    .map(directory => foreign.directoryOf(directory, []))
    .filter(Boolean);
}

// Every non-empty text of a field's value, in arrays and nested objects too, with the name of the field that holds it:
// { paths: ['a', 'b'] } gives a and b, both of paths.
function textsOf(value, field, depth, found) {
  if (typeof value === 'string') {
    if (value !== '') found.push({ value, field });
  } else if (Array.isArray(value) && depth < MAX_INPUT_DEPTH) {
    for (const item of value) textsOf(item, field, depth + 1, found);
  } else if (value && typeof value === 'object' && depth < MAX_INPUT_DEPTH) {
    for (const [name, item] of Object.entries(value)) textsOf(item, name, depth + 1, found);
  }
  return found;
}

// A question tool (client.json questionTools) only shows its text to the user and reads no file, so its prose may
// name any folder (a recap of an install).
const SHOWN_TEXT_TOOLS = new Set((lib.client.questionTools || []).map(tool => String(tool.name).toLowerCase()));

// True for a text that starts with a web route and goes on for two words or more (/api/login reads config/.env): its first
// name is no drive letter, no usual root folder and no folder that is there.
function startsWithRoute(value) {
  const route = ROUTE_START.exec(value);
  return route !== null && !USUAL_ROOT_FOLDERS.has(route[1].toLowerCase()) && !fs.existsSync(`/${route[1]}`);
}

// True for an MCP text that is prose or a web address, not a path (MCP_TOOL above).
function isProse(value, field) {
  if (URL_SCHEME.test(value) && !FILE_URL.test(value)) return true;
  if (!/\s/.test(value)) return false;
  const isRootedPath = ROOTED_START.test(value) && !SECOND_ROOTED_START.test(value) && (PATH_FIELD.test(field) || !startsWithRoute(value));
  const isSpacedPath = isRootedPath || (PATH_FIELD.test(field) && /[\\/]/.test(value));
  return /[\r\n]/.test(value) || !isSpacedPath;
}

// A text as a refusal quotes it: control characters (a line break inside a path) escaped so the refusal stays one
// line, and a long text cut to its start, with the root it names (`named`) when one is known.
function shownText(value, named = null) {
  const escaped = value.replace(/[\u0000-\u001f\u007f]/g, character => JSON.stringify(character).slice(1, -1));
  if (escaped.length <= MAX_SHOWN_TEXT) return escaped;
  const naming = named ? `, naming ${named}` : '';
  return `${escaped.slice(0, MAX_SHOWN_TEXT)}... (${escaped.length} characters${naming})`;
}

// A text with a file: URL as a browser opens it (file:///C:/x/%2Eclient is C:/x/.client); null when it has no file:
// URL or nothing to decode.
function decodedFileUrl(value) {
  if (!FILE_URL_IN_TEXT.test(value)) return null;
  let decoded;
  try {
    decoded = decodeURIComponent(value);
  } catch {
    // a lone % in prose: each %xx escape on its own
    decoded = value.replace(URL_ESCAPE, (match, hex) => String.fromCharCode(parseInt(hex, 16)));
  }
  decoded = decoded.replace(LEGACY_URL_DRIVE, '$1$2:');
  return decoded === value ? null : decoded;
}

// Grep's file filter as rg gets it: glob and include both (a client sends one of them; both together are searched as
// either, which lists at least the files the Grep reads).
function grepGlobOf(toolInput) {
  return GREP_GLOB_FIELDS.map(name => toolInput[name]).filter(value => typeof value === 'string' && value !== '').join(' ');
}

// The folder a text names when it may hold another client's folder: for a search tool any folder it names (it may not
// exist yet as the tool runs), for any other tool only an existing folder (a file or a missing path holds none, so a
// Read of a file costs no root lookups).
function folderToCheck(value, directories, searchTool) {
  const folder = foreign.directoryOf(value, directories);
  if (!folder || searchTool) return folder;
  try {
    const stats = fs.statSync(foreign.absoluteFolder(folder), { throwIfNoEntry: false });
    return stats && stats.isDirectory() ? folder : null;
  } catch {
    // a name the disk refuses to look up is checked as a folder: the stricter side
    return folder;
  }
}

// A Grep of `folder` narrowed by its glob: the literal folder names the glob starts with move into the folder
// (Desktop/Dev/** in the home folder searches <home>/Desktop/Dev with **). Several globs, or one that starts with a
// pattern, a negation (!x) or .., leave both as they are.
function narrowedSearch(folder, glob) {
  const whole = { folder, glob };
  if (!glob || grepGlobs(glob).length !== 1) return whole;
  const names = glob.replace(/\\/g, '/').replace(/^\/+/, '').split('/');
  let literal = 0;
  while (literal < names.length - 1 && !/[*?[{!,]/.test(names[literal]) && !['', '.', '..'].includes(names[literal])) literal++;
  if (literal === 0) return whole;
  return { folder: path.posix.join(folder, ...names.slice(0, literal)), glob: names.slice(literal).join('/') };
}

// True when only the glob of a text leads to a foreign root (~/.*/x.md), not the folders before it.
function reachesByGlob(value, directories, checks) {
  const globAt = value.search(GLOB_CHARACTER);
  const folder = globAt < 0 ? value : value.slice(0, globAt).replace(/[^\\/]*$/, '');
  return globAt >= 0 && !foreign.foreignRootIn(value)
    && !foreign.foreignRootOfWord(folder, directories, { ...TOOL_GLOBS, literalBraces: checks.literalBraces });
}

// The refusal for a text that names a foreign root as a path or a code string, or a folder holding one (Grep in
// ~/.config); null when it names none.
// `search`: { homeExempt, glob } of foreign.foreignRootBelow and narrowedSearch above. Code strings in prose count
// (fs.readFileSync('C:/Users/x/.client/auth.json')): foreignRootIn finds a root's spelling only as a whole path.
// `checks`: { onDisk: false for a text that can be no path on disk (MCP prose with a line break), which is then only
// searched for a root's spelling; folder: whether it is checked as a folder holding a root; literalBraces: no tool expands
// its {a,b}; searchTool }.
function refusalOf(value, directories, search, checks) {
  const found = foreign.foreignRootIn(value) || foreign.foreignRootOfWord(value, directories, { ...TOOL_GLOBS, literalBraces: checks.literalBraces })
    || (checks.onDisk && !GLOB_CHARACTER.test(value) && path.isAbsolute(value) ? foreign.foreignRootOfPath(value) : null);
  if (found === foreign.TOO_MANY_ALTERNATIVES) {
    stop(`${shownText(value)} has a {...} group of more than ${foreign.MAX_BRACE_ALTERNATIVES} alternatives to check`, 'name the paths');
  }
  if (found === foreign.DEVICE_ENTRY) stop(`${shownText(value)} holds ${found}, a name no check can compare`, 'the plain path (C:\\x)');
  if (found && reachesByGlob(value, directories, checks)) return `${shownText(value, found)} may hold another agent client's folder (${found})`;
  if (found) return `${shownText(value, found)} belongs to another agent client`;
  if (!checks.onDisk || !checks.folder || GLOB_CHARACTER.test(value)) return null;
  const folder = folderToCheck(value, directories, checks.searchTool);
  const below = folder ? foreign.foreignRootBelow(narrowedSearch(folder, search.glob).folder, search.homeExempt) : null;
  return below ? `${shownText(value)} may hold another agent client's folder (${below}); name the file, or search a folder below it` : null;
}

// Grep's glob field split as the client passes it to rg: at spaces, and at commas outside a {...} group.
function grepGlobs(glob) {
  if (typeof glob !== 'string') return [];
  return glob.split(/\s+/).flatMap(part => (part.includes('{') ? [part] : part.split(','))).filter(Boolean);
}

const RG_MISSING = Symbol('rg is not installed');
// What rg says (its exit code 2) about arguments and folders the Grep itself cannot read either: an unknown type, a
// glob it cannot parse, a path that is missing (os error 2, 3), closed to this user (5 on Windows, 13 elsewhere) or no
// folder name (123 and 267 on Windows, 20 elsewhere).
const RG_READS_NOTHING = /unrecognized file type|error parsing glob|\(os error (?:2|3|5|13|20|123|267)\)/;
// A glob rg matches the same from every folder: a name alone (*.md), or a name below ** (**/*.ts). A glob with any other
// slash is matched against the path from the folder rg was started in.
const UNANCHORED_GLOB = /^!?(?:\*\*\/)*[^\\/]*$/;
// A path that goes into a folder and out again (src/..): rg names the files below it src/../x, which the glob src/** matches,
// and takes the working directory off an absolute one (<cwd>/../web gives ../web/x).
const CLIMBS_BACK = /[^\\/.](?:[\\/]+\.)*[\\/]+\.\.(?:[\\/]|$)/;

// A rooted path with a part that changes nothing or climbs back (C:/x/./web, C:/x/., C:/x//web, C:/x/a/../web): rg names the
// files below it by that spelling too.
const NEEDLESS_SEGMENT = /[^\\/][\\/]+(?:[\\/]|\.{1,2}(?:[\\/]|$))/;

function isFolder(folder) {
  try {
    return fs.statSync(folder).isDirectory();
  } catch {
    return false;
  }
}

// The rg runs that list what a Grep of `folders` reads, as { cwd, targets, globs }. Which folder a client starts rg in is
// not recorded, so a glob with a slash is read both ways: from the search folder (config/** there is <folder>/config/**)
// and from the working directory (config/** with the path <cwd>/config is that folder itself). Each run starts at the
// literal folders of its glob, so a glob that names a project below the home folder does not walk the whole home folder.
// A relative path, and an absolute one that climbs back, is also given to rg as it is (`names`, the folders as the input
// names them): for the target . in a folder below a repo's top, rg 14 lists a .env that the .gitignore at the top hides,
// and only ../web matches the glob ../web/**. The other runs never have the target ., so a plain absolute path or none
// keeps to that .gitignore.
function listingRuns(folders, names, glob, cwd) {
  const globs = grepGlobs(glob);
  if (globs.every(part => UNANCHORED_GLOB.test(part))) return [{ targets: folders, globs }];
  const runs = [];
  const fromCwd = narrowedSearch(cwd, glob);
  for (const [index, searched] of folders.entries()) {
    const folder = path.resolve(cwd, searched);
    const below = narrowedSearch(folder, glob);
    // a missing folder holds no file, and a file is checked by its name
    if (isFolder(below.folder)) runs.push({ cwd: below.folder, targets: [below.folder], globs: grepGlobs(below.glob) });
    if (!isFolder(cwd)) continue;
    const isCwd = foreign.comparable(folder) === foreign.comparable(path.resolve(cwd));
    const target = isCwd ? null : targetFromCwd(folder, fromCwd, glob, cwd);
    if (target) runs.push({ cwd, targets: [target], globs });
    const name = names[index];
    if (name === '' || name === target || (path.isAbsolute(name) && !NEEDLESS_SEGMENT.test(name)) || !isFolder(path.resolve(cwd, name))) continue;
    // a glob that starts with a literal folder overrides the ignore files, so the runs above list what this one would
    if (fromCwd.glob === glob || CLIMBS_BACK.test(name)) runs.push({ cwd, targets: [name], globs });
  }
  return runs;
}

// The part of `folder` that a glob read from the working directory can reach, as rg gets it there; null when there is
// none. `fromCwd` is narrowedSearch of the working directory: its folder has the glob's own spelling of the names,
// which rg compares by case.
function targetFromCwd(folder, fromCwd, glob, cwd) {
  const relative = target => path.relative(cwd, target) || path.resolve(cwd);
  if (fromCwd.glob === glob) return foreign.isWithin(folder, cwd) ? relative(folder) : folder;
  if (foreign.isWithin(folder, fromCwd.folder)) return relative(path.join(fromCwd.folder, path.relative(fromCwd.folder, folder)));
  return foreign.isWithin(fromCwd.folder, folder) && fs.existsSync(fromCwd.folder) ? relative(fromCwd.folder) : null;
}

// The files one rg run lists; null when rg could not list them in time, RG_MISSING when rg does not start (lib.run
// reports both as status -1), { rgError } with rg's own words when it failed.
function listedFiles(run, type) {
  const args = ['--files', '--hidden', ...run.globs.flatMap(glob => ['--glob', glob])];
  if (type !== '') args.push('--type', type);
  const timeout = Math.min(LISTING_MAX_MS, lib.remainingMs() - LISTING_RESERVE_MS);
  const result = lib.run('rg', [...args, '--', ...run.targets], { timeout, cwd: run.cwd });
  if (result.errorCode === 'ENOENT') return RG_MISSING;
  if (result.status === -1) return null;
  const listed = result.stdout.split(/\r?\n/).filter(line => line !== '');
  // rg failed before it listed anything: no proof that there is no secret file
  const errors = result.stderr.split(/\r?\n/).filter(Boolean);
  if (result.status > 1 && listed.length === 0 && !(errors.length > 0 && errors.every(line => RG_READS_NOTHING.test(line)))) {
    return { rgError: errors[0] || `exit code ${result.status}` };
  }
  return run.cwd ? listed.map(line => path.resolve(run.cwd, line)) : listed;
}

// Whether a read of a settings file that holds a secret shows it (secrets.js configSecretsShown): the lines the Read tool's
// input names (offset and limit, or client.json readRangeField: [first, last], -1 for the end), else the whole file.
function readShows(toolName, toolInput) {
  if (toolName !== READ_TOOL) return undefined;
  if (READ_RANGE_FIELD) {
    const [first, last] = [toolInput[READ_RANGE_FIELD]].flat().map(Number);
    return first > 0 && Number.isInteger(last) ? lib.secrets.linesShown(first, last < 0 ? Infinity : last - first) : undefined;
  }
  const { offset, limit } = toolInput;
  if (offset === undefined && limit === undefined) return undefined;
  const count = Number(limit);
  return lib.secrets.linesShown(Number(offset) || 0, count > 0 ? count : Infinity);
}

// The same for a Grep: the lines its pattern matches and their context.
function grepShows(toolInput) {
  if (toolInput.output_mode === undefined ? lib.client.grepListsNames : GREP_NAME_MODES.has(toolInput.output_mode)) return () => false;
  if (typeof toolInput.pattern !== 'string' || toolInput.multiline === true) return undefined;
  return lib.secrets.matchesShown([toolInput.pattern], { context: Math.max(0, ...GREP_CONTEXT_FIELDS.map(name => Number(toolInput[name]) || 0)) });
}

function refuseConfigSecret(filePath, cwd, isShown) {
  const rule = lib.secrets.configSecretsShown(filePath, cwd, isShown);
  if (rule) stop(rule, 'Read other lines of it (a line range), or search it for one key that holds no secret');
}

// The secret files (secrets.js) a Grep of `folders` reads: rg lists the files the search covers as Grep runs it (hidden
// files included, the ignore files honoured, its glob and type applied; a glob overrides the ignore files), and the
// secret ones are picked out. A git-ignored .env is thus no reason to refuse; an unignored one, or *.toml reaching an
// ignored mise.local.toml, is. `names`: listingRuns. Null, RG_MISSING or { rgError } as listedFiles.
function secretFilesSearched(folders, names, toolInput, cwd) {
  const glob = grepGlobOf(toolInput);
  const type = typeof toolInput.type === 'string' ? toolInput.type : '';
  // a folder relative to the hook's own folder has no stable meaning: its listing is not kept; neither is one narrowed by
  // a glob or type, whose few listed files stamp too few folders to see a secret file added in another one, nor one of
  // several folders
  const [folder] = folders;
  // a Grep of one named file needs no listing and keeps none: its name is checked, and its lines if a settings file
  if (folders.every(isNamedFile)) {
    const secretFiles = folders.filter(file => lib.secrets.leadsToSecret(file));
    if (secretFiles.length === 0) folders.filter(file => lib.secrets.configFileOf(file) !== null).forEach(file => refuseConfigSecret(file, undefined, grepShows(toolInput)));
    return secretFiles;
  }
  const cacheKey = folders.length === 1 && path.isAbsolute(folder) && glob === '' && type === ''
    ? JSON.stringify([foreign.comparable(path.resolve(folder)), glob, type]) : null;
  if (cacheKey && keptListingIsClean(cacheKey, folder)) return [];
  for (const run of listingRuns(folders, names, glob, cwd)) {
    const startMs = Date.now();
    const listed = listedFiles(run, type);
    if (!Array.isArray(listed)) return listed;
    const secretFiles = listed.filter(file => lib.secrets.isSecretPath(file));
    if (secretFiles.length > 0) return secretFiles;
    // a settings file among them is judged by its text and the pattern, so its listing is not kept as clean
    const configFiles = listed.filter(file => lib.secrets.configFileOf(file) !== null);
    configFiles.forEach(file => refuseConfigSecret(file, undefined, grepShows(toolInput)));
    if (cacheKey && configFiles.length === 0) keepCleanListing(cacheKey, folder, listed, startMs);
  }
  return [];
}

function isNamedFile(filePath) {
  try {
    return path.isAbsolute(filePath) && fs.statSync(filePath).isFile();
  } catch {
    return false;
  }
}

// A file's or folder's change time, or null when it does not exist.
function changeTimeOf(file) {
  try {
    const stats = fs.statSync(file, { throwIfNoEntry: false });
    return stats ? stats.mtimeMs : null;
  } catch {
    return null;
  }
}

// What a clean listing depends on (LISTING_CACHE_FOLDER above), as [path, change time] pairs: the search folder, every
// folder between it and a listed file, and the ignore files in them. Null when there are more folders than
// LISTING_CACHE_MAX_FOLDERS.
function listingStamp(folder, listed) {
  const top = path.resolve(folder);
  const folders = new Set([top]);
  const files = new Set();
  for (const line of listed) {
    const file = path.resolve(top, line);
    if (IGNORE_FILE_NAMES.has(path.basename(file).toLowerCase())) files.add(file);
    for (let parent = path.dirname(file); parent !== top && !folders.has(parent) && parent !== path.dirname(parent); parent = path.dirname(parent)) {
      folders.add(parent);
    }
    if (folders.size > LISTING_CACHE_MAX_FOLDERS) return null;
  }
  // the searched folder's own ignore files and git excludes; nothing above it is looked at (the guards touch no folder
  // outside the one they check), so a change there is seen only once LISTING_CACHE_MS has passed
  for (const name of IGNORE_FILE_NAMES) files.add(path.join(top, name));
  files.add(path.join(top, '.git', 'info', 'exclude'));
  return [...folders, ...files].map(file => [file, changeTimeOf(file)]);
}

function listingCacheFile(cacheKey) {
  return path.join(LISTING_CACHE_FOLDER, `${crypto.createHash('sha1').update(cacheKey).digest('hex')}.json`);
}

// The kept listing of a search, or null when there is none or the file is not one.
function readKeptListing(cacheKey) {
  try {
    const entry = JSON.parse(fs.readFileSync(listingCacheFile(cacheKey), 'utf8'));
    return entry && entry.key === cacheKey && typeof entry.startMs === 'number' && Array.isArray(entry.stamp) ? entry : null;
  } catch {
    return null;
  }
}

// True when a kept clean listing of the same search is younger than LISTING_CACHE_MS, its stamp holds the searched
// folder itself, and nothing it depends on changed.
function keptListingIsClean(cacheKey, folder) {
  const entry = readKeptListing(cacheKey);
  if (!entry) return false;
  const age = Date.now() - entry.startMs;
  if (!(age >= 0 && age < LISTING_CACHE_MS)) return false;
  const top = path.resolve(folder);
  const stampedPairs = entry.stamp.filter(pair => Array.isArray(pair) && typeof pair[0] === 'string');
  if (stampedPairs.length !== entry.stamp.length || !stampedPairs.some(([stamped, changeTime]) => stamped === top && typeof changeTime === 'number')) return false;
  return stampedPairs.every(([stamped, changeTime]) => changeTime === changeTimeOf(stamped));
}

// Deletes the kept listings that are too old to be used, so the folder holds only the last minute's searches.
function removeExpiredListings(cacheFolder) {
  for (const name of fs.readdirSync(cacheFolder)) {
    const file = path.join(cacheFolder, name);
    try {
      if (Date.now() - fs.statSync(file).mtimeMs > LISTING_CACHE_MS) fs.unlinkSync(file);
    } catch {
      // gone already, or in use: the next Grep tries again
    }
  }
}

// Keeps a clean listing, unless something it depends on changed after the walk began (the walk may have missed it).
// The cache only saves time: a failure to write it is no refusal.
function keepCleanListing(cacheKey, folder, listed, startMs) {
  try {
    const stamp = listingStamp(folder, listed);
    if (!stamp || stamp.some(([, changeTime]) => changeTime !== null && changeTime >= startMs - LISTING_CLOCK_SLACK_MS)) return;
    const file = listingCacheFile(cacheKey);
    fs.mkdirSync(path.dirname(file), { recursive: true });
    lib.writeFileAtomic(file, JSON.stringify({ key: cacheKey, startMs, stamp }));
    removeExpiredListings(path.dirname(file));
  } catch {
    // the next Grep walks the tree again
  }
}

// `names`: the folders as the input names them, '' for the working directory (searchFolders).
function refuseSecretsSearched(names, directories, toolInput, cwd) {
  const folders = names.map(name => (name === '' ? cwd : foreign.directoryOf(name, directories) || name));
  const found = secretFilesSearched(folders, names, toolInput, cwd);
  const shown = shownText(folders.join(', '));
  if (found === RG_MISSING) stop(`rg is not installed, so the files ${shown} holds cannot be checked for secret files`, 'install the toolkit (skill fresh-pc-setup)');
  if (found === null) stop(`the files ${shown} holds could not be listed in time for secret files (rg)`, 'search a smaller folder or name a glob');
  if (found.rgError) stop(`the files ${shown} holds could not be checked for secret files, rg failed (${shownText(found.rgError)})`, 'fix what rg reports, or read the files by name');
  if (found.length > 0) stop(`${shownText(found[0])} is a secret file this search would read`, `${lib.secrets.secretHint(found[0])}, or a glob that leaves it out`);
}

lib.main(HOOK, input => {
  const toolInput = lib.field(input, 'tool_input');
  if (!toolInput || typeof toolInput !== 'object') return;
  const toolName = String(lib.field(input, 'tool_name') || '').toLowerCase();
  if (SHOWN_TEXT_TOOLS.has(toolName)) return;
  const cwdField = lib.field(input, 'cwd');
  const cwd = typeof cwdField === 'string' && cwdField !== '' ? cwdField : process.cwd();
  const textFields = TEXT_FIELDS[toolName] || new Set();
  // .env, *.pem, id_rsa (secrets.js) are never read, wherever they are; Grep's glob *.key would read them too
  const readsContents = !NAME_LIST_TOOL.test(toolName);
  const isGrep = toolName === GREP_TOOL;
  // Grep reads every file's contents (rg --hidden): the home folder is no exemption for it, unless its glob limits it
  // to a folder below (Desktop/**); a name listing (Glob, List) reads no contents there
  const search = { homeExempt: !isGrep, glob: isGrep ? grepGlobOf(toolInput) : '' };
  const searchTool = SEARCH_TOOL.test(toolName);
  const searched = searchTool ? searchFolders(toolInput) : [];
  const directories = readDirectories(folderFieldsOf(toolInput), cwd);
  // a search's pattern is read from the folders of paths too; those entries are not read from each other
  const patternDirectories = readDirectories([...folderFieldsOf(toolInput), ...searched.filter(folder => folder !== '')], cwd);
  // a search that names no folder reads the working directory: refused when that folder holds another client's folder
  const cwdRoot = !searched.includes('') ? null
    : foreign.foreignRootBelow(narrowedSearch(foreign.directoryOf(cwd, []) || cwd, search.glob).folder, search.homeExempt);
  if (cwdRoot) stop(`${cwd} may hold another agent client's folder (${cwdRoot}); name the file, or give the search a folder below it`, foreign.ownCopyHint());
  const mcpTool = MCP_TOOL.test(toolName);
  const writingTool = WRITING_TOOL.test(toolName);
  const repositoryInput = !searchTool && REPOSITORY_FIELDS.every(name => typeof toolInput[name] === 'string' && toolInput[name] !== '');
  const allTexts = Object.entries(toolInput).filter(([name]) => !textFields.has(name))
    .flatMap(([name, fieldValue]) => textsOf(fieldValue, name, 0, []));
  // the same text in the same field is checked once
  const texts = [...new Map(allTexts.map(text => [`${text.field}\u0000${text.value}`, text])).values()];
  // each text costs a few disk lookups: an input of thousands would run past the client's timeout, which lets it through
  if (texts.length > MAX_INPUT_TEXTS) stop(`the input holds ${texts.length} texts, more than the ${MAX_INPUT_TEXTS} the guard checks`, 'split the call');
  for (const { value, field } of texts) {
    if (lib.remainingMs() < MIN_REMAINING_MS) stop('the input could not be checked in time', 'split the call');
    const prose = mcpTool && isProse(value, field);
    const namesFile = !(mcpTool && BARE_NAME.test(value) && !PATH_FIELD.test(field));
    // Grep's glob reads a secret only when one is on disk where it searches (refuseSecretsSearched below)
    const checksName = readsContents && !prose && namesFile && !(isGrep && GREP_GLOB_FIELDS.includes(field));
    const checks = {
      onDisk: !(prose && /[\r\n]/.test(value)),
      folder: !repositoryInput || LOCAL_ROOTED.test(value),
      // (Glob and Grep expand {a,b}; an MCP tool's JSON or program text is as it is written)
      literalBraces: mcpTool,
      searchTool,
    };
    // a file: URL is checked as written and as a browser decodes it (%2Eclient is .client)
    for (const form of [value, decodedFileUrl(value)].filter(Boolean)) {
      if (checksName && lib.secrets.mayNameSecret(form, cwd)) stop(`${shownText(form)} is a secret file`, lib.secrets.secretHint(form, cwd));
      if (checksName && !isGrep) refuseConfigSecret(form, cwd, readShows(toolName, toolInput));
      const refusal = refusalOf(form, field === FOLDER_LIST_FIELD ? directories : patternDirectories, search, checks);
      if (refusal) stop(refusal, foreign.ownCopyHint());
      // only a text that stands for a path: a note or a body that names a guard file is none
      const isPathText = !isProse(value, field) && (PATH_FIELD.test(field) || ROOTED_START.test(value));
      if (writingTool && isPathText && leadsIntoGuards(form, directories)) stop(`${shownText(form)} is an installed guard file`, GUARD_HINT);
    }
  }
  if (isGrep) refuseSecretsSearched(searched, directories, toolInput, cwd);
  if (mcpTool) checkCommandOf(toolName, toolInput, input);
}, { failClosed: true });

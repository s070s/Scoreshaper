'use strict';
// The one list of secret file names, for every hook that guards a read or an edit (pre-bash, pre-read,
// pre-edit-write, and through them every client's adapter): .env, .env.*, .env-*, .env_* and *.env (not the templates),
// .dev.vars, .envrc, mise.local.toml, *.pem, *.key, the key containers *.pfx, *.p12 and *.ppk, the SSH private keys id_rsa, id_dsa,
// id_ecdsa, id_ed25519 (their -sk and suffixed forms; the .pub halves are public) and the credential stores
// .git-credentials, .credentials.json, mcp-auth.json, .netrc, .pypirc and .pgpass. Names are compared in lower case: Windows file names ignore
// case. The client's own credential stores (client.json credentialPaths, such as <config>/auth.json) count by their
// whole path, so an auth.json in a project stays readable. The client's settings files that may hold a token (client.json
// configsWithSecrets) stay readable too, but for the lines and keys that hold one (configSecretsShown).
// Node built-ins, client.js, paths.js (the config dir) and foreign.js (brace groups, path spellings) only.

const fs = require('fs');
const os = require('os');
const path = require('path');
const client = require('./client');
const foreign = require('./foreign');
const paths = require('./paths');
const { globMatches } = require('./spellings');

// A file name that holds secrets; in .env* a glob character may follow .env (cat .env*).
// An id_rsa name with a code or text extension (id_rsa.go, id_rsa_test.go) is a source file about keys, not a key.
// process.env, import.meta.env and PowerShell's $settings.env are code, no prod.env; f=.env (local f=.env) and @([string]'.env')
// are words around a name.
const SECRET_NAME = /^(\.env([.*?_-].*)?|(?!\$|(?:process|bun|(?:import\.)?meta)\.env$)[^=[\]'"]+\.env|\.dev\.vars|\.envrc|mise\.local\.toml|.+\.pem|.+\.key|.+\.pfx|.+\.p12|.+\.ppk|\.git-credentials|\.netrc|_netrc|\.pypirc|\.pgpass|\.credentials\.json|mcp-auth\.json|id_(rsa|dsa|ecdsa|ed25519)(?!.*\.(pub|go|js|ts|py|rs|cs|md|txt)$).*)$/;
// .env templates hold no secrets and stay readable and editable, a stage's too (.env.local.example, a glob .env.*.example)
const ENV_TEMPLATES = new Set(['.env.example', '.env.sample', '.env.template', '.env.dist']);
// .env-example, .env-prod.example, example.env and prod.example.env
const OTHER_ENV_TEMPLATE = /^(?:\.env[-_](?:.*\.)?|(?!\.env\.)(?:.+[._-])?(?=[a-z]+\.env$))(?:example|sample|template|dist)(?:\.env)?$/;
const isEnvTemplate = fileName => ENV_TEMPLATES.has(fileName.replace(/^\.env[.*].*(?=\.)/, '.env')) || OTHER_ENV_TEMPLATE.test(fileName);
// Sample secret and everyday names: a glob that matches a secret but no everyday file is read as a secret path.
const SECRET_NAME_SAMPLES = ['.env', '.env.local', '.env.production', 'prod.env', '.envrc', 'mise.local.toml', 'cert.pem',
  'server.key', 'cert.pfx', 'cert.p12', 'putty.ppk', 'id_rsa', 'id_dsa', 'id_ecdsa', 'id_ed25519', '.git-credentials',
  '.credentials.json', 'mcp-auth.json'];
// Of these, the names a glob reaches only by spelling a part of them (.e*, id_*, *env): refused whatever the folder holds.
const SPELLED_NAME_SAMPLES = ['.env', '.envrc', 'id_rsa', 'id_dsa', 'id_ecdsa', 'id_ed25519', '.git-credentials', '.credentials.json'];
// The decoys only exempt catch-alls (*, *.*): a glob such as *.toml or .*rc can reach mise.local.toml or .envrc,
// so it stays a secret read; name the files instead.
const NON_SECRET_NAME_SAMPLES = ['readme.md', 'index.js', 'main.py', 'package.json', 'notes.txt', 'config.yaml',
  'styles.css', 'app.ts'];
// * and ?, a [...] class ([.]env) and a {a,b} group (*.{env,local})
const GLOB_CHARACTER = /[*?[{]/;
// the separators, dots and spaces that end a path, which Windows drops (.env\. opens .env)
const TRAILING_SEPARATORS_DOTS_SPACES = /[\\/. ]+$/;
// \\server\share\x and //server/x: asking the disk about it waits for that server
const NETWORK_PATH = /^[\\/]{2}/;
// an 8.3 short name somewhere in a path (ENV~1, MISELO~1.TOM)
const SHORT_NAME_PART = /~\d/;
// The refusal's Use: text for a secret file
const SECRET_HINT = 'leave secret files to me ("Steps only I can do")';
// credentialPaths and configsWithSecrets entries: <config>/<path> (the client's config dir), ~/<path> or $NAME/<path>
const CONFIG_ENTRY = /^<config>\/(.+)$/;
const HOME_ENTRY = /^~\/(.+)$/;
const VARIABLE_ENTRY = /^\$([A-Za-z_][A-Za-z0-9_]*)\/(.+)$/;

// The last part of a path, in lower case, as Windows opens it: C:\Users\x\.ssh\ID_RSA gives id_rsa; . and ..
// segments, trailing separators (.env\, .env\.), an NTFS stream (.env::$DATA, .env:) and trailing dots and spaces
// (".env ", ".env.") are dropped. path.basename would give . for .env\. instead.
function baseNameOf(filePath) {
  const trimmed = path.win32.normalize(String(filePath)).replace(TRAILING_SEPARATORS_DOTS_SPACES, '');
  // C:.env is .env in drive C's current folder: the drive goes before the stream part
  // (a [[:alpha:]] of a glob is no stream)
  return trimmed.split(/[\\/]/).pop().toLowerCase().replace(/^[a-z]:/, '').replace(/(?<!\[):(?!\]).*$/, '')
    .replace(/[. ]+$/, '');
}

// The long name of an existing file a path names by an 8.3 short name (ENV~1 for .env, MISELO~1.TOM for
// mise.local.toml), in lower case; null when the path has no short name or does not exist. A relative path is
// resolved against `directory` (else the hook's own folder); ~ and set variables are expanded as a shell would.
function longBaseNameOf(filePath, directory) {
  const text = String(filePath);
  if (!SHORT_NAME_PART.test(text)) return null;
  const expanded = foreign.expandWord(text.replace(TRAILING_SEPARATORS_DOTS_SPACES, '')) || text;
  try {
    return baseNameOf(fs.realpathSync.native(path.resolve(directory || '.', foreign.localDrivePath(expanded))));
  } catch {
    return null;
  }
}

let lastNames = { filePath: null, directory: null, names: [] };

// The names a path's file is opened by: its own name and, for an 8.3 short name, the long one. The last path's are kept:
// a file of a listing is asked about more than once.
function namesOf(filePath, directory) {
  if (lastNames.filePath !== filePath || lastNames.directory !== directory) {
    const longName = longBaseNameOf(filePath, directory);
    lastNames = { filePath, directory, names: longName ? [baseNameOf(filePath), longName] : [baseNameOf(filePath)] };
  }
  return lastNames.names;
}

// A glob name with a * for each {a,b} or {1..9} group: it matches every name the groups make.
function widestGlob(name) {
  const widened = name.replace(/\{[^{}]*(?:,|\.\.)[^{}]*\}/g, '*');
  return widened === name ? name : widestGlob(widened);
}

// True when a glob name (.e*, id_*, *.pem, [.]env, *.{env,local}) could match a secret name but no everyday file, so
// a catch-all such as * or *.* is not taken for a secret (.* is: it reaches .env and no everyday file). Each {a,b} alternative is checked; too many count as a
// secret when any text in place of the groups would make one (a quoted list of JSON objects makes none).
function globCouldMatchSecret(name) {
  if (!GLOB_CHARACTER.test(name)) return false;
  // a number range stands as a * for every name it makes (log{1..100}.txt as log*.txt, id_ed{1..30000} as id_ed*)
  const alternatives = name.includes('{') ? foreign.braceAlternatives(foreign.numberRangeGlob(name)) : [name];
  if (alternatives.truncated) return SECRET_NAME_SAMPLES.some(sample => globMatches(widestGlob(name), sample));
  const matchesSecret = glob => isSecretName(glob);
  return alternatives.some(glob => matchesSecret(glob) || (SECRET_NAME_SAMPLES.some(sample => globMatches(glob, sample))
    && !NON_SECRET_NAME_SAMPLES.some(sample => globMatches(glob, sample))));
}

const isSecretName = name => !isEnvTemplate(name) && SECRET_NAME.test(name);

// True for a glob with a free stem and no extension of its own (server*, *auth*, cert.*): it matches a sample such as
// server.key by chance, and src/server.ts just as well, so the files on disk decide.
function hasFreeStem(name) {
  const stem = name.replace(/\.\*$/, '');
  return !/[.{]/.test(stem) && !SPELLED_NAME_SAMPLES.some(sample => globMatches(name, sample));
}

// Another client's folder is never looked into, not even to check a path: the guards refuse such a path by its text.
const isForeign = absolute => Boolean(foreign.foreignRootIn(absolute));

// The files a glob matches in its folder; null when the folder is not known (a variable, a glob or no `directory` to
// start from) or cannot be read.
function filesMatched(filePath, directory) {
  const text = String(filePath);
  const written = text.slice(0, Math.max(text.lastIndexOf('/'), text.lastIndexOf('\\')) + 1);
  if (GLOB_CHARACTER.test(written) || /[$%`]/.test(written)) return null;
  const folder = foreign.localDrivePath(foreign.expandWord(written) || written);
  if (NETWORK_PATH.test(folder) || (!directory && !path.isAbsolute(folder))) return null;
  const absolute = path.resolve(directory || '.', folder);
  if (isForeign(absolute)) return null;
  try {
    return fs.readdirSync(absolute).filter(entry => globMatches(baseNameOf(text), entry.toLowerCase())).map(entry => path.join(absolute, entry));
  } catch {
    return null;
  }
}

// One entry's path as an absolute path; null when its config dir or variable is not known here.
function credentialAbsolute(entryPath) {
  const config = CONFIG_ENTRY.exec(entryPath);
  const home = HOME_ENTRY.exec(entryPath);
  const variable = VARIABLE_ENTRY.exec(entryPath);
  let base = null;
  let rest = '';
  if (config) {
    try {
      base = paths.configDir();
    } catch {
      base = null;
    }
    rest = config[1];
  } else if (home) {
    base = os.homedir();
    rest = home[1];
  } else if (variable) {
    base = process.env[variable[1]] || null;
    rest = variable[2];
  }
  return base ? path.resolve(base, ...rest.split('/')) : null;
}

// The forms a path is compared in: as written and with its existing part resolved (8.3 short names, junctions).
const comparableForms = absolute => [...new Set([absolute, foreign.canonical(absolute)]
  .map(form => foreign.comparable(form).replace(/\/$/, '')))];

// The files, and folders (a path that ends in /), a client.json list of entries names: { entry, name, isFolder, forms }. The
// forms look at the disk, so they are worked out only for a store whose name matches.
function storesOf(entries) {
  return entries.flatMap(entry => {
    const absolute = credentialAbsolute(entry.path);
    if (!absolute) return [];
    let forms = null;
    return [{
      entry,
      name: path.basename(absolute).toLowerCase(),
      isFolder: entry.path.endsWith('/'),
      get forms() {
        forms = forms || comparableForms(absolute);
        return forms;
      },
    }];
  });
}

// The token files other programs keep in the home folder, by their whole path: a project's .npmrc or config.json stays readable.
// `within`: the folder of a file with a very common name; only a path that opens something in a folder of that name is
// compared with it, so an ordinary file named config costs no look at the home folder.
const HOME_STORES = [
  { path: '~/.npmrc', use: 'npm config list for the settings (it hides the tokens)' },
  { path: '~/.aws/credentials', use: 'aws configure list for the profile (it masks the keys)' },
  { path: '~/.docker/config.json' },
  { path: '~/.config/gh/hosts.yml', use: 'gh auth status for the account (it masks the token)' },
  { path: '$XDG_CONFIG_HOME/gh/hosts.yml', use: 'gh auth status for the account (it masks the token)' },
  { path: '$APPDATA/GitHub CLI/hosts.yml', use: 'gh auth status for the account (it masks the token)' },
  { path: '$APPDATA/postgresql/pgpass.conf' },
  { path: '~/.kube/config', within: '.kube', use: 'kubectl config view for the settings (it hides the keys)' },
  { path: '~/.cargo/credentials.toml' },
  { path: '~/.cargo/credentials' },
  ...['~/.config/gcloud', '$APPDATA/gcloud'].flatMap(folder => ['application_default_credentials.json', 'credentials.db', 'access_tokens.db', 'legacy_credentials/']
    .map(name => ({ path: `${folder}/${name}`, use: 'gcloud auth list for the accounts' }))),
  { path: '~/.terraform.d/credentials.tfrc.json' },
  { path: '$APPDATA/terraform.d/credentials.tfrc.json' },
  { path: '~/.config/rclone/rclone.conf', use: 'rclone listremotes for the names' },
  { path: '$APPDATA/rclone/rclone.conf', use: 'rclone listremotes for the names' },
  { path: '~/.composer/auth.json' },
  { path: '~/.config/composer/auth.json' },
  { path: '$APPDATA/Composer/auth.json' },
  ...['msal_token_cache.json', 'msal_token_cache.bin', 'accessTokens.json', 'service_principal_entries.json', 'service_principal_entries.bin']
    .map(name => ({ path: `~/.azure/${name}`, use: 'az account show for the account' })),
  { path: '~/.nuget/NuGet/NuGet.Config', use: 'dotnet nuget list source for the sources' },
  { path: '$APPDATA/NuGet/NuGet.Config', use: 'dotnet nuget list source for the sources' },
];
// The folders in the home folder that hold keys or such files: copied, packed or sent whole, their keys go along.
const KEY_FOLDERS = ['~/.ssh/', '~/.aws/', '~/.gnupg/', '~/.gnupg/private-keys-v1.d/', '~/.kube/', '~/.docker/', '~/.azure/', '~/.config/gh/', '$XDG_CONFIG_HOME/gh/',
  '$APPDATA/GitHub CLI/', '~/.config/gcloud/', '$APPDATA/gcloud/'];
// <store>.backup beside the store, and <config>/backups/<store>.backup.<time>: a client keeps copies of its store there
const STORE_BACKUP = /\.backup(?:\..*)?$/;

let credentialStores = null;

// The client's credential stores, worked out once.
function credentialStoresOf() {
  if (!credentialStores) credentialStores = storesOf([...(client.credentialPaths || []), ...HOME_STORES]);
  return credentialStores;
}

let keyFolders = null;

// True when `folder` (an absolute path) is one of the KEY_FOLDERS or holds one (the home folder, ~/.config).
function holdsKeyFolder(folder) {
  if (NETWORK_PATH.test(folder) || isForeign(folder)) return false;
  if (!keyFolders) keyFolders = storesOf(KEY_FOLDERS.map(entry => ({ path: entry }))).flatMap(store => store.forms);
  const forms = comparableForms(path.resolve(folder)).map(form => form.replace(/\/$/, ''));
  return forms.some(form => keyFolders.some(keys => keys === form || keys.startsWith(`${form}/`)));
}

// True when a path names a template (.env.example), which holds no values.
const isTemplatePath = filePath => isEnvTemplate(baseNameOf(filePath));

// A path without an NTFS stream after its last name (auth.json::$DATA, auth.json:), which Windows opens as the file;
// the colon of a drive (C:auth.json) stays.
function withoutStream(text) {
  const lastSeparator = Math.max(text.lastIndexOf('/'), text.lastIndexOf('\\'));
  const colon = text.indexOf(':', lastSeparator + 1);
  const isDrive = lastSeparator < 0 && colon === 1;
  return colon < 0 || isDrive ? text : text.slice(0, colon);
}

// The absolute paths Windows may open for a path: relative to `directory` (else the hook's own folder), an NTFS stream
// and the separators, dots and spaces that end it dropped. One reading is the text as written (`..` resolved by text,
// so `dir/$UNSET/../auth.json` is `dir/auth.json`), one has ~ and set variables expanded; a variable that is not set
// leaves only the text reading.
function openedAbsolutes(filePath, directory) {
  const trimmed = String(filePath).replace(TRAILING_SEPARATORS_DOTS_SPACES, '');
  const plain = foreign.localDrivePath(withoutStream(trimmed).replace(TRAILING_SEPARATORS_DOTS_SPACES, ''));
  const base = directory ? foreign.expandWord(String(directory)) || String(directory) : '.';
  const readings = [path.resolve(base, plain)];
  const expanded = foreign.expandWord(plain);
  if (expanded) readings.push(path.resolve(base, foreign.localDrivePath(expanded)));
  return readings;
}

// The credentialPaths entry a path names, else null: a store itself, or anything below a store that is a folder. Only a
// path whose file name is a store's name, or that has a folder store's name (or an 8.3 short name) in it, is resolved,
// so a listing of many files costs no disk lookups.
function credentialEntryOf(filePath, directory) {
  if (filePath === undefined || filePath === null) return null;
  const names = namesOf(filePath, directory);
  if (names.some(name => STORE_BACKUP.test(name))) return backedUpEntryOf(filePath, directory);
  // the folder it is relative to may lie in a store, and a variable may hold the store's name (its value costs no disk lookup)
  const texts = [directory || process.cwd(), String(filePath)];
  const written = [...texts, ...texts.filter(text => /[$%~]/.test(text)).map(text => foreign.expandWord(text) || '')].join('/').toLowerCase();
  const mayBeBelow = store => written.includes(store.name) || SHORT_NAME_PART.test(written);
  const stores = credentialStoresOf().filter(store => (store.isFolder ? mayBeBelow(store) : names.includes(store.name)));
  if (stores.length === 0) return null;
  const forms = openedAbsolutes(filePath, directory).flatMap(comparableForms);
  const isInItsFolder = ({ entry }) => !entry.within || forms.some(opened => opened.includes(`/${entry.within}/`));
  const store = stores.filter(isInItsFolder).find(candidate => candidate.forms.some(form => (candidate.isFolder
    ? forms.some(opened => opened.startsWith(`${form}/`)) : forms.includes(form))));
  return store ? store.entry : null;
}

// The entry of the store a file in its folder, or in the config dir's backups folder, is a backup of; else null.
function backedUpEntryOf(filePath, directory) {
  const [original] = String(filePath).replace(TRAILING_SEPARATORS_DOTS_SPACES, '').split(/\.backup(?=[^\\/]*$)/);
  const entry = credentialEntryOf(original, directory);
  if (entry) return entry;
  const name = baseNameOf(original);
  const isInBackups = openedAbsolutes(filePath, directory).some(opened => path.basename(path.dirname(opened)).toLowerCase() === 'backups');
  const store = isInBackups ? credentialStoresOf().find(candidate => !candidate.isFolder && candidate.name === name) : undefined;
  return store ? store.entry : null;
}

// What the disk said about a folder or a link, asked once: a command line's words are read in every folder a cd may have reached.
const existingFolders = new Map();
const linkTargets = new Map();

function lookedUp(answers, key, lookUp) {
  if (!answers.has(key)) answers.set(key, lookUp(key));
  return answers.get(key);
}

function linkTargetOf(absolute) {
  if (isForeign(absolute)) return null;
  if (!lookedUp(existingFolders, path.dirname(absolute), folder => fs.existsSync(folder))) return null;
  try {
    const stats = fs.lstatSync(absolute, { throwIfNoEntry: false });
    return stats && stats.isSymbolicLink() ? fs.realpathSync.native(absolute) : null;
  } catch {
    return null;
  }
}

// The file a path leads to when the path itself is a link (notes.txt -> .env), else null.
function linkedFile(filePath, directory) {
  const text = String(filePath);
  if (text === '' || GLOB_CHARACTER.test(text) || /[\r\n]/.test(text)) return null;
  const written = foreign.localDrivePath(foreign.expandWord(text) || text);
  if (NETWORK_PATH.test(written)) return null;
  return lookedUp(linkTargets, path.resolve(directory || '.', written), linkTargetOf);
}

// isSecretPath for one path a tool is given, also through a link. A listing of many files is checked by isSecretPath: it
// costs no disk lookup per file.
function leadsToSecret(filePath, directory) {
  if (isSecretPath(filePath, directory)) return true;
  const linked = linkedFile(filePath, directory);
  return linked !== null && isSecretPath(linked);
}

// True when the path's file name is a secret one (a template is not), by its own or its long name, or the path is one
// of the client's credential stores.
function isSecretPath(filePath, directory) {
  return namesOf(filePath, directory).some(isSecretName) || credentialEntryOf(filePath, directory) !== null;
}

// True when the path's file name is a secret one, or a glob that could match one: for a glob with a free stem, one of the
// files it matches on disk, where they are known.
function mayNameSecret(filePath, directory) {
  if (leadsToSecret(filePath, directory)) return true;
  const name = baseNameOf(filePath);
  if (isEnvTemplate(name) || !globCouldMatchSecret(name)) return false;
  const matched = hasFreeStem(name) ? filesMatched(filePath, directory) : null;
  return matched === null || matched.some(file => isSecretPath(file));
}

// The Use: text of a refusal of a secret path: a credential store's own replacement first (its credentialPaths `use`,
// such as the client's command that lists its MCP servers), then the general one. A glob may only mean files beside it.
function secretHint(filePath, directory) {
  const entry = credentialEntryOf(filePath, directory);
  if (GLOB_CHARACTER.test(baseNameOf(filePath))) return `write the names of the files out in place of the glob; ${SECRET_HINT}`;
  return entry && entry.use ? `${entry.use}; else ${SECRET_HINT}` : SECRET_HINT;
}

// --- A secret in the client's own settings files (client.json configsWithSecrets) ---
// Such a file is JSON (comments allowed) or TOML. What counts as a secret follows sync.ps1 and tools/toml-merge.mjs,
// which keep the same values out of the set-up repo: the value of a secret-looking name in a map of environment
// variables or headers, a value that looks like a token wherever it stands, a name=value pair or a flag with a secret
// name in a command. Not counted: a reference ({env:NAME}, $NAME, <placeholder>), a number or switch, a path, the name of
// a program that keeps the secret (credential.helper=store).

// The copies the installer and hand edits leave beside a file: settings.json.bak-20260101-120000, config.toml.bak
const BACKUP_SUFFIX = /\.bak(?:[-.][^\\/]*)?$/i;
// a larger file is no settings file; it is judged by its first part
const MAX_CONFIG_CHARS = 2000000;
const SECRET_KEY_NAME = /KEY(?!BOARD|WORDS?)|TOKEN(?!S|_LIMIT|I[SZ])|SECRET|PASSWORD|PASSWD|CRED|AUTH(?!OR(?!I[SZ]))|HEADER|COOKIE|SESSION|(?:^|_)(?:PAT|PWD|DSN|CONN|CONNSTR|CONNECTION)(?:_|$)/i;
// outside such a map only a name that says it holds the value itself (apiKey, experimental_bearer_token), not one that
// is about secrets (apiKeyHelper, a permission rule for *token)
const SECRET_VALUE_KEY = /^[\w.-]*(?:(?:api|access|private|secret)[_-]?key|token|password|passwd|secret|cookie|authorization)$/i;
const VALUE_MAP = /^(?:env|environment|set|headers|http_headers)$/i;
// an environment variable's name, in a map or at the top of a file of variables
const ENVIRONMENT_NAME = /^[A-Z][A-Z0-9_]*$/;
// keys whose values are the names of environment variables (bearer_token_env_var, env_vars, env_http_headers)
const NAMES_VARIABLES = /(?:^|_)env_vars?$|^env_http_headers$/i;
const REFERENCES = /\{(?:env|file):[^}]*\}|\$\{(?:env:)?\w+\}|\$env:\w+|\$[A-Z_][A-Z0-9_]*\b|%[A-Za-z_]\w*%|<[^<>]*>/g;
const TOKEN_VALUES = [
  /\b(?:Bearer|Basic)\s+(?=\S*\d)[A-Za-z0-9]\S{7,}/i,
  /\bAuthorization['"]?\s*[:=]\s*(?:(?:Bearer|Basic|Token)\s+)?(?!(?:Bearer|Basic|Token)\b)[A-Za-z0-9]/i,
  /[a-z][a-z0-9+.-]*:\/\/[^/\s:@]+:[^/\s@]+@/i,
  /(?<![A-Za-z0-9])(?:ghp_|gho_|ghs_|github_pat_|sk-|xox[abpsr]-|AKIA|AIza|glpat-|npm_)[A-Za-z0-9_-]{8,}/,
  /eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\./,
];
const LONG_WORD = /^(?=[^0-9]*[0-9])(?=[^A-Za-z]*[A-Za-z])[A-Za-z0-9+/=_-]{32,}$/;
const EMBEDDED_ASSIGNMENT = /(?:^|[?&;#,\s("'])-*([A-Za-z0-9_.-]+)=["']?([^&?#,\s"']+)/g;
const FLAG_ITEM = /^-{1,2}([A-Za-z0-9_.-]+)$/;
// --no-auth, --use-keyring: the item after an on/off flag is no value of it
const SWITCH_FLAG = /^(?:no|use|enable|disable|with|without|skip)-/i;
const PLAIN_VALUE = /^(?:\d{1,6}|true|false|on|off|yes|no|none|null|allow|ask|deny)$/i;
const PATH_VALUE = /^(?:[A-Za-z]:|~|\.{1,2})[\\/]/;
// a time or a limit, whose value may be a long number (API_KEY_HELPER_TTL_MS)
const MEASURE_NAME = /_(?:MS|SECS?|SECONDS|MINUTES|HOURS|DAYS|TTL|TIMEOUT|LIMIT|SIZE|COUNT)$/i;
const HELPER_NAME = /(?:^|\.)helper$/i;
// One token of the text: space, a comment, a string, a separator or a bare word.
const JSON_TOKEN = /\s+|\/\/[^\n]*|\/\*[\s\S]*?(?:\*\/|$)|"(?:[^"\\]|\\[\s\S])*"|[{}[\]:,]|[^\s{}[\]:,"/]+|[\s\S]/g;
const TOML_TOKEN = /\n|[^\S\n]+|#[^\n]*|\"{3}[\s\S]*?\"{3}|'{3}[\s\S]*?'{3}|"(?:[^"\\\n]|\\.)*"|'[^'\n]*'|[{}[\]=,.]|[^\s{}[\]=,."'#]+|[\s\S]/g;
const QUOTED_TOKEN = /^("{3}|'{3}|"|')([\s\S]*)\1$/;

function unquoted(token) {
  try {
    return token.startsWith('"""') ? token.slice(3, -3) : JSON.parse(token);
  } catch {
    return QUOTED_TOKEN.exec(token)[2];
  }
}

// The strings and comments of a JSON or TOML text: { keys (the names of the keys that lead to it), value, previous (the
// item before it in a list), firstLine, lastLine }, and the names of all keys. Tolerant: a text that is not valid still
// gives what it holds.
function configStrings(text, toml) {
  const found = [];
  const names = new Set();
  const separator = toml ? '=' : ':';
  // the open tables and lists, the innermost last; `keyRead`: the pair's separator was seen, a value follows
  const frames = [{ keys: [], key: [], list: false, keyRead: false }];
  let inHeader = false;
  let lastLine = 1;
  for (const [token] of text.matchAll(toml ? TOML_TOKEN : JSON_TOKEN)) {
    const frame = frames[frames.length - 1];
    const firstLine = lastLine;
    for (const character of token) if (character === '\n') lastLine++;
    const atTop = toml && frames.length === 1;
    if (toml ? token.startsWith('#') : /^\/[/*]/.test(token)) {
      found.push({ keys: [], value: token, firstLine, lastLine });
    } else if (atTop && token === '\n') {
      if (inHeader) frame.keys = frame.key;
      Object.assign(frame, { key: [], keyRead: false });
      inHeader = false;
    } else if (/^\s+$/.test(token)) {
      continue;
    } else if (atTop && token === '[' && !frame.keyRead) {
      inHeader = true;
    } else if (inHeader && /^[\].]$/.test(token)) {
      continue;
    } else if (token === '{' || token === '[') {
      const list = token === '[';
      frames.push({ keys: frame.list ? frame.keys : [...frame.keys, ...frame.key], key: [], list, keyRead: list });
    } else if (token === '}' || token === ']') {
      if (frames.length > 1) frames.pop();
    } else if (token === separator) {
      frame.keyRead = true;
    } else if (token === ',') {
      if (!frame.list) Object.assign(frame, { key: [], keyRead: false });
    } else if (!frame.keyRead) {
      if (token === '.') continue;
      frame.key.push(QUOTED_TOKEN.test(token) ? unquoted(token) : token);
      names.add(frame.key[frame.key.length - 1]);
    } else if (QUOTED_TOKEN.test(token)) {
      const value = unquoted(token);
      found.push({ keys: [...frame.keys, ...frame.key], value, previous: frame.list ? frame.previous : undefined, firstLine, lastLine });
      frame.previous = value;
    }
  }
  return { strings: found, names };
}

// True when a value is more than a header name, a Bearer or Basic word, a switch or a path.
function isFilledValue(value) {
  const rest = value.trim().replace(/^[A-Za-z0-9-]+:\s+/, '').replace(/^(?:Bearer|Basic)(?:\s+|$)/i, '').trim();
  return /[A-Za-z0-9]/.test(rest) && !PLAIN_VALUE.test(rest) && !PATH_VALUE.test(rest);
}

const isMeasure = (name, value) => MEASURE_NAME.test(name) && /^\d+$/.test(value);
const isSecretArgument = (name, value) => SECRET_KEY_NAME.test(name) && !SWITCH_FLAG.test(name) && !HELPER_NAME.test(name)
  && !isMeasure(name, value) && isFilledValue(value);

// True when one of configStrings' texts holds a secret.
function holdsSecret({ keys, value, previous }) {
  const text = value.replace(REFERENCES, '').trim();
  if (TOKEN_VALUES.some(pattern => pattern.test(text))) return true;
  if ([...text.matchAll(EMBEDDED_ASSIGNMENT)].some(([, name, assigned]) => isSecretArgument(name, assigned))) return true;
  const flag = previous === undefined ? null : FLAG_ITEM.exec(previous);
  if (flag && !text.startsWith('-') && isSecretArgument(flag[1], text)) return true;
  const name = keys[keys.length - 1] || '';
  const map = keys[keys.length - 2] || '';
  if (NAMES_VARIABLES.test(name) || NAMES_VARIABLES.test(map) || isMeasure(name, text) || !isFilledValue(text)) return false;
  if (SECRET_VALUE_KEY.test(name)) return true;
  return (VALUE_MAP.test(map) || ENVIRONMENT_NAME.test(name)) && (SECRET_KEY_NAME.test(name) || LONG_WORD.test(text));
}

let configStores = null;

// The name of an environment variable that says it holds a credential (GITHUB_TOKEN, OPENAI_API_KEY), not its id, file or limit.
const CREDENTIAL_VARIABLE = /(?:API|ACCESS|PRIVATE|SECRET|ENCRYPTION|SIGNING|AUTH|MASTER)_?KEY|(?:^|_)(?:KEY|PAT)$|TOKEN(?!S|_LIMIT|I[SZ])|SECRET|PASSW(?:OR)?D|PASSPHRASE|CREDENTIAL|CONNECTION_?STRING/i;
const CREDENTIAL_DETAIL = /_(?:ID|FILE|PATH|DIR|URL|URI|NAME|HELPER|TYPE)$/i;
const namesCredential = name => CREDENTIAL_VARIABLE.test(name) && !CREDENTIAL_DETAIL.test(name) && !MEASURE_NAME.test(name);

// The path of the settings file (configsWithSecrets), or of a .bak copy of one, that a path opens; null for any other.
function configFileOf(filePath, directory) {
  if (!configStores) configStores = storesOf((client.configsWithSecrets || []).map(entry => ({ path: entry })));
  if (configStores.length === 0 || filePath === undefined || filePath === null) return null;
  const original = text => text.replace(BACKUP_SUFFIX, '');
  const names = namesOf(filePath, directory).map(original);
  const stores = configStores.filter(store => names.includes(store.name));
  if (stores.length === 0) return null;
  return openedAbsolutes(filePath, directory).find(absolute => comparableForms(absolute).map(original)
    .some(form => stores.some(store => store.forms.includes(form)))) || null;
}

const configsRead = new Map();

// What a settings file holds: { file, lines, secrets (configStrings' texts that hold one), names (of every key, in lower
// case) }, read once;
// null when it cannot be read (then no reader shows it either).
function readConfig(file) {
  if (configsRead.has(file)) return configsRead.get(file);
  let config = null;
  try {
    const text = fs.readFileSync(file, 'utf8').slice(0, MAX_CONFIG_CHARS);
    const { strings, names } = configStrings(text, /\.toml$/i.test(file.replace(BACKUP_SUFFIX, '')));
    config = { file, lines: text.split('\n'), secrets: strings.filter(holdsSecret), names: new Set([...names].map(name => name.toLowerCase())) };
  } catch {
    config = null;
  }
  configsRead.set(file, config);
  return config;
}

// The rule of a refusal when a read of a settings file shows a secret it holds, else null. `isShown(secret, config)`
// says whether this read shows a secret's lines or value (default: it shows the whole file).
function configSecretsShown(filePath, directory, isShown = () => true) {
  const file = configFileOf(filePath, directory);
  const config = file ? readConfig(file) : null;
  const shown = config ? config.secrets.filter(secret => isShown(secret, config)) : [];
  if (shown.length === 0) return null;
  const lines = [...new Set(shown.map(secret => secret.firstLine))];
  return `${path.basename(file)} holds a secret value on line ${lines.slice(0, 5).join(', ')}${lines.length > 5 ? ', ...' : ''}`;
}

// isShown for a read of `count` lines from `first` on (both from 1; one line more, as some tools count from 0).
const linesShown = (first, count) => secret => secret.lastLine >= first && secret.firstLine <= first + count;

// --- Which lines a search shows ---

const ESCAPED = /[\\^$.*+?()[\]{}|]/g;
// one step of a pattern: an escape, a [...] class or a character
const PATTERN_STEP = /\\[\s\S]|\[\^?\]?(?:\\[\s\S]|[^\]\\])*\]|[\s\S]/g;
const BASIC_OPERATORS = '|(){}+?';
// what JavaScript reads as grep, and as rg and grep -P, do; any other \<letter> means something else there
const GREP_ESCAPE = /^\\(?:[wWsSbB1-9]|[^A-Za-z0-9`'])$/;
const RG_ESCAPE = /^\\(?:[dDwWsSbBntfv1-9]|[^A-Za-z0-9`'])$/;

// A [...] class as JavaScript reads it too; null for one it reads differently ([[:upper:]], []x], [a&&b], grep's [\w]).
function classStep(step, isGrep) {
  const body = step.replace(/^\[\^?/, '').slice(0, -1);
  if (body === '' || body.startsWith(']') || /\[|&&|--|~~/.test(body.replace(/\\[\s\S]/g, ''))) return null;
  if (isGrep ? body.includes('\\') : /\\[^dDwWsSntfv\W]/.test(body)) return null;
  return step;
}

// One step of grep's basic syntax in JavaScript's: \| \( \) \{ \} \+ \? are the operators and the bare signs text, and so
// are a ^ that does not start an alternative and a $ that does not end one.
function basicStep(step, before, after) {
  if (step.length === 2 && BASIC_OPERATORS.includes(step[1])) return step[1];
  const isText = BASIC_OPERATORS.includes(step) || (step === '^' && before !== undefined && !/^\\[(|]$/.test(before))
    || (step === '$' && after !== undefined && !/^\\[)|]$/.test(after));
  return isText ? `\\${step}` : step;
}

// A search pattern as JavaScript expressions, one that ignores letter case and one that does not: the tool may do either,
// and each matches lines the other leaves out (KEY, [^a-z]). Null when JavaScript would read the pattern differently from
// the tool, so it may match any line. `syntax`: 'rg' (and grep -P), 'basic', 'extended' or 'fixed'.
function searchExpressions(pattern, syntax) {
  if (syntax === 'fixed') return [new RegExp(pattern.replace(ESCAPED, '\\$&'), 'i')];
  const isGrep = syntax !== 'rg';
  const steps = (isGrep ? pattern : pattern.replace(/^\(\?[imsu]+\)/, '')).match(PATTERN_STEP) || [];
  const read = steps.map((step, index) => {
    if (step.length > 2 || step === '[]') return classStep(step, isGrep);
    if (step === '\\<' || step === '\\>') return '\\b';
    if (step.length === 2 && !(isGrep ? GREP_ESCAPE : RG_ESCAPE).test(step)) return null;
    return syntax === 'basic' ? basicStep(step, steps[index - 1], steps[index + 1]) : step;
  });
  const source = read.join('');
  // rg's \b{start} is a word boundary, JavaScript's the text {start} after one
  if (read.some((step, index) => /^\\[bB]$/.test(step) && read[index + 1] === '{')) return null;
  if (read.includes(null) || /\{,/.test(source) || (isGrep ? /\(\?/ : /\(\?(?!:|=|!|<[=!])/).test(source)) return null;
  try {
    return [new RegExp(source, 'i'), new RegExp(source)];
  } catch {
    return null;
  }
}

// A line as a command before the search may have printed it: behind its number (in a column of six, as cat -n and nl write
// it) or its file's name, or formatted anew.
const printedForms = (line, number, file) => [`${foreign.comparable(file)}:${number}:${line}`, `${file}-${number}-${line}`,
  `${String(number).padStart(6)}\t${line}`, line.replace(/"\s*:\s*/g, '": ')];

// isShown for a search: a line that holds the secret, or one within `context` lines of it, matches one of the patterns.
// `printed`: the text comes from a command that may have changed the lines (see printedForms), so an anchored pattern may
// match any of them.
function matchesShown(patterns, { context = 0, syntax = 'rg', printed = false } = {}) {
  const single = patterns.flatMap(pattern => pattern.split('\n'));
  const expressions = single.flatMap(pattern => searchExpressions(pattern, syntax));
  if (expressions.includes(null) || (printed && syntax !== 'fixed' && single.some(pattern => /[\^$]/.test(pattern)))) return () => true;
  return (secret, { file, lines }) => {
    const first = Math.max(0, secret.firstLine - 1 - context);
    return lines.slice(first, secret.lastLine + context).some((text, index) => {
      // rg and grep keep the \r of a CRLF line, which JavaScript's . does not match
      const line = text.replace(/\r$/, '');
      const forms = printed ? [line, ...printedForms(line, first + index + 1, file)] : [line, text];
      return expressions.some(expression => forms.some(form => expression.test(form)));
    });
  };
}

// --- Which keys a query shows ---
// The places of the file a query prints, as [{ path, opaque }]: `path` the key names that lead there, in lower case ('*'
// for any one, or none in a list), [] for the whole text; `opaque` when a later key can no longer narrow it (a changed or
// rebuilt value). No place: names, counts or nothing. What is not read shows the whole of what it is applied to.

const WHOLE_FILE = [{ path: [], opaque: false }];
const asOpaque = places => places.map(place => ({ ...place, opaque: true }));
const below = (places, key) => places.map(place => (place.opaque ? place : { path: [...place.path, key.toLowerCase()], opaque: false }));

// True when one of the places holds the secret, or is it.
function placesHold(places, secret) {
  const keys = secret.keys.map(key => key.toLowerCase());
  const leads = (path, index, at) => {
    if (index === path.length) return true;
    if (path[index] === '*' && leads(path, index + 1, at)) return true;
    return at < keys.length && (path[index] === '*' || path[index] === keys[at]) && leads(path, index + 1, at + 1);
  };
  return places.some(({ path }) => leads(path, 0, 0));
}

// Reads another value than its input (a variable, input, yq's parent), prints beside its result (debug), or hides code
// in a string or a comment.
const UNREAD_FILTER = /[$#]|\\\(|(?<![.\w"])(?:inputs?|def|parents?|root|debug|stderr|error|halt_error)\b/;
const NAMES_FILTER = /^(?:keys|keys_unsorted|length|utf8bytelength|type|empty|not|paths|leaf_paths|has\("[^"]*"\))(?:\[\d*\])?\??$/;
const LITERAL_FILTER = /^(?:"[^"\\]*"|-?\d+(?:\.\d+)?|true|false|null|empty)$/;
const DEFAULT_VALUE = /\s*\/\/\s*(?:"[^"\\]*"|-?\d+(?:\.\d+)?|true|false|null|empty)$/;
const FILTER_KEY = { jq: /\.\[?"([^"\\*?]*)"\]?|\["([^"\\*?]*)"\]|\.([A-Za-z_]\w*)|\.?\[(-?\d*(?::-?\d*)?)\]|\?|^\.$/y,
  // yq takes a dash in a bare key
  yq: /\.\[?"([^"\\*?]*)"\]?|\["([^"\\*?]*)"\]|\.([A-Za-z_][\w-]*)|\.?\[(-?\d*(?::-?\d*)?)\]|\?|^\.$/y };
const FILTER_PICK = /^(?:"([^"\\*?]*)"|([A-Za-z_][\w-]*))(?:\s*:\s*([\s\S]+))?$/;

// The parts of a filter between the `separator`s outside its strings and brackets (|= is no pipe); null when a bracket
// or string does not close.
function filterParts(text, separator) {
  const parts = [''];
  let depth = 0;
  for (const [step] of text.matchAll(/"(?:[^"\\]|\\[\s\S])*"|[\s\S]/g)) {
    if (step === '"') return null;
    if ('([{'.includes(step)) depth++;
    if (')]}'.includes(step) && --depth < 0) return null;
    if (step === separator && depth === 0) parts.push('');
    else parts[parts.length - 1] += step;
  }
  if (depth !== 0) return null;
  // .a |= 1 changes .a and prints the whole
  return separator === '|' ? parts.reduce((read, part) => {
    if (part.startsWith('=')) read.push(`${read.pop()}|${part}`);
    else read.push(part);
    return read;
  }, []) : parts;
}

function pathPlaces(item, input, tool) {
  const key = FILTER_KEY[tool];
  let places = input;
  for (let at = 0; at < item.length; at = key.lastIndex) {
    key.lastIndex = at;
    const match = key.exec(item);
    if (!match) return null;
    const name = match[1] ?? match[2] ?? match[3];
    if (name !== undefined) places = below(places, name);
    else if (match[4] === '') places = below(places, '*');
  }
  return places;
}

function filterItemPlaces(item, input, tool) {
  if (NAMES_FILTER.test(item) || LITERAL_FILTER.test(item)) return [];
  const places = item === '' ? null : pathPlaces(item, input, tool);
  if (places) return places;
  const call = /^(select|map|map_values)?([([{])([\s\S]*)[)\]}]$/.exec(item);
  // (.a) + (.b) does not close where it ends
  const closes = call && filterParts(call[3], '|') !== null;
  if (closes && call[1] === 'select') return input;
  if (closes && call[1]) return asOpaque(filterPlaces(call[3], below(input, '*'), tool));
  if (closes && call[2] === '(') return filterPlaces(call[3], input, tool);
  if (closes && call[2] === '[') return asOpaque(filterPlaces(call[3], input, tool));
  const picks = closes ? filterParts(call[3], ',').map(pick => FILTER_PICK.exec(pick.trim())) : [null];
  if (picks.includes(null)) return asOpaque(input);
  return asOpaque(picks.flatMap(([, quoted, bare, value]) => (value ? filterPlaces(value, input, tool) : below(input, quoted ?? bare))));
}

// The places a jq or yq filter prints of its input.
function filterPlaces(query, input = WHOLE_FILE, tool = 'jq') {
  const stages = UNREAD_FILTER.test(query) ? null : filterParts(query, '|');
  if (!stages) return asOpaque(WHOLE_FILE);
  return stages.reduce((places, stage) => filterParts(stage, ',')
    .flatMap(item => filterItemPlaces(item.trim().replace(DEFAULT_VALUE, ''), places, tool)), input);
}

// .name, ?.name, .'name', ['name'], [0] and .get('name') after a value; [name] is a quoted one whose quotes a shell took
const MEMBER = /^(?:\.get\(\s*(["'])([^"']+)\1[^()]*\)|\??\.(?:(["'])([^"']+)\3|([A-Za-z_][\w]*))|(?:\?\.)?\[\s*(?:(["'`]?)([A-Za-z_][^"'`\]]*)\6|-?\d+)\s*\])/;
// members that give a count or names of keys
const NAMES_MEMBER = /^(?:\.psobject\.properties\.name|\.(?:count|length|keys))\b(?!\s*\.)(?:\(\))?/i;

// { places, length }: what the members written at the start of `text` leave of `places`, in PowerShell or code. A name that
// is no key of the file is a method or a property of the value, which may show the whole of it.
function memberPlaces(text, places, names) {
  let left = places;
  let length = 0;
  for (;;) {
    const rest = text.slice(length);
    const member = MEMBER.exec(rest);
    const name = member ? member[2] ?? member[4] ?? member[5] ?? member[7] : undefined;
    const isKey = name !== undefined && names.has(name.toLowerCase()) && rest[member[0].length] !== '(';
    const counts = isKey ? null : NAMES_MEMBER.exec(rest);
    if (counts) return { places: [], length: length + counts[0].length };
    if (!member) return { places: left, length };
    if (name !== undefined && !isKey) return { places: asOpaque(left), length };
    if (isKey) left = below(left, name);
    length += member[0].length;
  }
}

// Around a value in code: .read(), .toString() and the like after it; the rest of a call's arguments and its ); before it
// JSON.parse( or json.load(, and await, require('fs'). or fs. of a read call.
const TEXT_METHODS = /^(?:\s*\.\s*(?:read|toString|decode|trim|strip|text)\s*\([^()]*\))*/;
const CALL_END = /^(?:\s*,\s*(?:\w+\s*=\s*)?(?:(["'`])[^"'`]*\1|\{[^{}]*\}|\w+))*\s*\)/;
const VALUE_LEAD = /([\w$.]*(?:parse|loads?|decode)\s*\(\s*)?(?:await\s+)?(?:(?:require|import)\s*\(\s*["'`][\w:]+["'`]\s*\)\s*\.\s*|[\w$]+\s*\.\s*)*$/;
const MAX_LEAD_CHARS = 300;

// The places code shows of the value that stands at code.slice(start, end), after which `openCalls` ( are still open:
// the keys read from it, or those read from the variable it is kept in, in JavaScript, Python and languages like them.
function codePlaces(code, start, end, names, openCalls = 0, seen = new Set()) {
  const written = code.slice(Math.max(0, start - MAX_LEAD_CHARS), start);
  const lead = VALUE_LEAD.exec(written);
  const before = written.slice(0, lead.index);
  let after = end + TEXT_METHODS.exec(code.slice(end))[0].length;
  for (let open = openCalls + (lead[1] ? 1 : 0); open > 0; open--) {
    const closed = CALL_END.exec(code.slice(after));
    if (!closed) return WHOLE_FILE;
    after += closed[0].length;
    after += TEXT_METHODS.exec(code.slice(after))[0].length;
  }
  const { places, length } = memberPlaces(code.slice(after), WHOLE_FILE, names);
  if (/\b(?:Object\s*\.\s*keys|len)\s*\(\s*$/.test(before)) return [];
  if (length > 0 || places.length === 0) return places;
  const picked = /\{([^{}]*)\}\s*=\s*$/.exec(before);
  if (picked) {
    const keys = picked[1].split(',').map(key => /^\s*([\w$]+)\s*(?::|=|$)/.exec(key));
    return keys.includes(null) ? places : keys.flatMap(key => below(places, key[1]));
  }
  const kept = /(?:^|[^\w$.])([A-Za-z_$][\w$]*)\s*=\s*$/.exec(before) || /^\s*as\s+([A-Za-z_]\w*)\s*:/.exec(code.slice(after));
  if (!kept || seen.has(kept[1])) return places;
  seen.add(kept[1]);
  // each use of the variable, but not the places it gets a value (s = ..., as f:)
  const uses = code.matchAll(new RegExp(`(?<![\\w$.]|\\bas\\s+)${kept[1].replace(ESCAPED, '\\$&')}(?![\\w$])(?!\\s*=(?!=))`, 'g'));
  return [...uses].flatMap(use => codePlaces(code, use.index, use.index + kept[1].length, names, 0, seen));
}

module.exports = { ENV_TEMPLATES, SECRET_HINT, WHOLE_FILE, asOpaque, below, codePlaces, configFileOf, configSecretsShown, filterPlaces, globMatches,
  holdsKeyFolder, isSecretPath, isTemplatePath, leadsToSecret, linesShown, linkedFile, matchesShown, mayNameSecret, memberPlaces, namesCredential, placesHold, secretHint };

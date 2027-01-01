'use strict';
// PreToolUse for Bash and PowerShell: blocks slow, interactive or risky commands and names the replacement.
const fs = require('fs');
const os = require('os');
const path = require('path');

const HOOK = 'pre-bash';
const lib = require('./boot').loadLib(HOOK, 'refuse', ['./waitloop']);
const spellings = require('./spellings');
const waitloop = require('./waitloop');
const foreign = lib.foreign;
// The commands that need your confirmation, one list for every client (render.mjs also turns it into the permission
// rules of clients that have them): core/policy/shell-policy.json, installed next to this file. Read once before the
// command is checked; a missing, unreadable or malformed file is logged and every command then needs confirmation,
// while the blocks below still run.
const SHELL_POLICY_FILE = path.join(__dirname, 'shell-policy.json');
const POLICY_UNREADABLE_REASON = 'every command (shell-policy.json is unreadable)';
// command name -> its ask entries in file order (a Map, so a command named like an Object property finds nothing);
// undefined until read, null when the file could not be used
let askEntriesCache;
// client.json: the client's names for its edit and read tools, and where it starts dev servers instead of a shell
const TOOL_NAMES = lib.client.toolNames;
const DEV_SERVER_HINT = lib.client.devServerHint;
const MAX_NESTING = 5;
// A command longer than this is blocked rather than risk the 10 s hook timeout analysing it.
const MAX_COMMAND_BYTES = 64 * 1024;
// Claude Code's tool that streams a command's output lines as events (docs/CLIENT-FACTS.md)
const MONITOR_TOOL = 'Monitor';
// The lexer's cost grows with the square of the bracket depth; real commands stay far below this.
const MAX_BRACKET_DEPTH = 100;

const isStringList = value => Array.isArray(value) && value.every(item => typeof item === 'string');
const isOptional = (value, check) => value === undefined || check(value);
const isPlainObject = value => Boolean(value) && typeof value === 'object' && !Array.isArray(value);

// True when the entry has every field confirmationReason and matchesPolicyEntry read, each of the type they expect.
function isValidAskEntry(entry) {
  if (!isPlainObject(entry) || !isStringList(entry.commands) || typeof entry.reason !== 'string') return false;
  if (!isOptional(entry.words, words => Array.isArray(words) && words.every(isStringList))) return false;
  if (!isOptional(entry.noArgs, noArgs => typeof noArgs === 'boolean')) return false;
  const isModule = module => isPlainObject(module) && isStringList(module.names) && typeof module.then === 'string';
  if (!isOptional(entry.module, isModule)) return false;
  if (!isOptional(entry.argPattern, isPattern) || !isOptional(entry.unless, isStringList)) return false;
  if (!isOptional(entry.unlessFirst, isStringList)) return false;
  if (!isOptional(entry.argNotLast, flag => typeof flag === 'boolean') || !isOptional(entry.skipBefore, isStringList)) return false;
  if (!isOptional(entry.dryRun, flag => typeof flag === 'boolean')) return false;
  return isOptional(entry.options, options => isPlainObject(options)
    && isOptional(options.exact, isStringList) && isOptional(options.withValue, isStringList)
    && isOptional(options.prefixOf, isStringList)
    && isOptional(options.shortLetters, letters => typeof letters === 'string')
    && isOptional(options.shortValueLetters, letters => typeof letters === 'string'));
}

// An argPattern: a regular expression's text that compiles (an empty one would match every argument).
function isPattern(value) {
  if (typeof value !== 'string' || value === '') return false;
  try {
    new RegExp(value, 'i');
    return true;
  } catch {
    return false;
  }
}

function readAskEntries() {
  const policy = JSON.parse(fs.readFileSync(SHELL_POLICY_FILE, 'utf8').replace(/^﻿/, ''));
  if (!isPlainObject(policy) || !Array.isArray(policy.ask)) throw new Error('no "ask" list');
  const invalidIndex = policy.ask.findIndex(entry => !isValidAskEntry(entry));
  if (invalidIndex >= 0) throw new Error(`ask entry ${invalidIndex} is malformed`);
  const byCommand = new Map();
  for (const entry of policy.ask) {
    // compiled once: an argument matching it is the entry's condition (case does not matter: robocopy /mir is /MIR)
    if (entry.argPattern !== undefined) entry.argRegExp = new RegExp(entry.argPattern, 'i');
    for (const command of entry.commands) {
      if (!byCommand.has(command)) byCommand.set(command, []);
      byCommand.get(command).push(entry);
    }
  }
  return byCommand;
}

// The ask entries by command, read once; null (logged) when the file is missing, unreadable or malformed.
function askEntriesByCommand() {
  if (askEntriesCache !== undefined) return askEntriesCache;
  try {
    askEntriesCache = readAskEntries();
  } catch (error) {
    lib.log(HOOK, `${SHELL_POLICY_FILE}: ${error.message}`);
    askEntriesCache = null;
  }
  return askEntriesCache;
}

// The [ of a terminal colour (\033[31m, \e[0m, PowerShell's `e[0m), which no ] closes.
const COLOR_CODE_START = /(?:\\0?33|\\x1b|\\u001b|\\e|`e|\x1b)\[/gi;

// The deepest run of open ( { [ in the raw text (quotes ignored: only an extreme depth matters).
function bracketDepth(text) {
  let depth = 0;
  let deepest = 0;
  for (const char of text.replace(COLOR_CODE_START, '')) {
    if (char === '(' || char === '{' || char === '[') deepest = Math.max(deepest, ++depth);
    else if ((char === ')' || char === '}' || char === ']') && depth > 0) depth--;
  }
  return deepest;
}
const SEPARATOR_OPS = new Set([';', '&&', '||', '|', '|&', '&', '\n', '$(', '(', '@(', ')', '{', '}']);
// The character before a glued { whose braces are text of the PowerShell word, no script block: @{ } (stash@{0} too),
// ${name} and git's v1^{commit}.
const WORD_BRACE_BEFORE = /[@$^]/;
// A key and its = right before a glued { in a PowerShell @{ }: @{e={...}}, or e={...} after a blank or a ; in it.
const HASHTABLE_KEY_START = /(?:^|\{)\w+=$/;
// cmd //c is the Git Bash spelling of cmd /c (a single / would be turned into a path)
const NESTED_COMMAND_FLAGS = new Set(['-c', '-command', '/c', '/k', '//c', '//k']);
const SHELL_PROGRAMS = new Set(['cmd', 'pwsh', 'powershell', 'bash', 'sh', 'zsh', 'dash', 'ksh', 'wsl']);
const POSIX_SHELLS = new Set(['bash', 'sh', 'zsh', 'dash', 'ksh']);
// bash -lc, sh -ec: a single-dash flag group holding c runs the next word as a command.
const GROUPED_COMMAND_FLAG = /^-[A-Za-z]*c[A-Za-z]*$/;
// bash -s, sh -xs: a single-dash flag group holding s reads the script from standard input.
const GROUPED_STDIN_FLAG = /^-[A-Za-z]*s[A-Za-z]*$/;
// bash -o pipefail, -euo pipefail, +O extglob, --rcfile f: a POSIX shell option that takes the next word as its value
const POSIX_SHELL_VALUE_OPTION = /^(?:[-+][A-Za-z]*[oO]|--rcfile|--init-file)$/;
// cmd /c, /k, /cTEXT (the text glued to the flag is group 1), the Git Bash spellings //c and //k, and other switches written
// together with it (/s/c, /v:on/c): cmd runs that text instead of reading standard input
const CMD_TEXT_FLAG = /^(?:\/\/?[abd-jl-z](?::\w+)?)*\/\/?[ck]([\s\S]*)$/i;
// -EncodedCommand's value: base64 text, whole groups of four characters
const BASE64_TEXT = /^[A-Za-z0-9+/]+={0,2}$/;
const BASE64_GROUP_LENGTH = 4;
// The operators that open and close a ( ), $( ) or { } group in splitCommands' operator lists, and the pipes.
const GROUP_OPEN_OPERATORS = new Set(['(', '@(', '$(', '{']);
const GROUP_CLOSE_OPERATORS = new Set([')', '}']);
const PIPE_OPERATORS = new Set(['|', '|&']);
// rd/s/q, taskkill/f, dir/a:h: a cmd command (group 1) with its switches (group 2) glued to it, no path (tools/git.exe)
const CMD_GLUED_SWITCHES = /^([\w-]+)((?:\/(?:[a-z?]|im|pid|fi)(?::[\w-]+)?)+)$/i;
const CMD_QUOTED_LINE = /^\s*"([\s\S]*)"([^"]*)$/;
// Words that may come before the command name of a statement: { cd, if cd, ! find, builtin cd, ...
const STATEMENT_KEYWORDS = new Set(['{', '!', 'if', 'then', 'do', 'while', 'until', 'elif', 'elseif', 'else', 'builtin']);
// The bash keywords a ( may be glued to: if(git push), do(rm -rf x), time(make)
const GROUP_AFTER_KEYWORDS = new Set(['if', 'elif', 'while', 'until', 'then', 'do', 'else', 'time', 'coproc', '!']);
// CDPATH can send a relative cd anywhere.
const CDPATH_MENTION = /\bCDPATH\b/;
const CDPATH_UNSET = /\bunset(?:[ \t]+-v)?(?:[ \t]+\w+)*?[ \t]+CDPATH\b/g;
const mentionsCdPath = text => CDPATH_MENTION.test(text) && CDPATH_MENTION.test(text.replace(CDPATH_UNSET, ''));
const CDPATH_ASSIGNMENT = /\bCDPATH=(?:"([^"$`]*)"|'([^']*)'|([^\s;&|()"'$`]*)(?![^\s;&|()]))/g;
// A shell function (cd() {, function go) may run any cd: no cd of the command line is followed.
const FUNCTION_DEFINITION = /(^|[\s;&|(){}])(function\s+[^\s(){};&|]+|[^\s(){};&|'"]+\s*\(\s*\)\s*[{(])/;
const VARIABLE_WORD = /^\$(\{[A-Za-z_][A-Za-z0-9_]*\}|[A-Za-z_][A-Za-z0-9_]*)$/;
// source /dev/stdin and . /dev/stdin run their input as a script.
const STDIN_SCRIPT_PATHS = new Set(['/dev/stdin', '/dev/fd/0', '/proc/self/fd/0']);
const SCRIPT_RUNNERS = new Set(['eval', 'source', '.']);
const INVOKE_EXPRESSION_COMMANDS = new Set(['invoke-expression', 'iex']);
// Producers whose literal output we can read when it is piped into a shell: echo 'git stash' | bash.
const SHELL_TEXT_PRODUCERS = new Set(['echo', 'printf', 'write-output', 'write-host']);
// A printf directive: %%, or % with any flags, width or precision and its conversion letter (%s, %-10s, %d).
const PRINTF_DIRECTIVE = /%(?:%|[^%a-zA-Z]*[a-zA-Z])/g;
// The directives whose printed text the hook reads: the argument as it is (%s), with escapes read (%b), shell-quoted (%q).
const PRINTF_TEXT_DIRECTIVES = new Set(['%s', '%b', '%q']);
// Shell syntax of the text being read: bash and friends, PowerShell, or cmd.
const ESCAPE_CHARS = { posix: '\\', powershell: '`', cmd: '^' };
// The characters a backslash escapes inside bash "..." (before any other it stays a backslash)
const POSIX_QUOTED_ESCAPES = '"\\$`\n';
const MAX_CODE_POINT = 0x10ffff;
// PowerShell accepts curly quotes as real quotes: ‘ ’ ‚ ‛ pair like ' and “ ” „ like ", straight and curly mixing freely.
const POWERSHELL_SINGLE_QUOTES = "'‘’‚‛";
const POWERSHELL_DOUBLE_QUOTES = '"“”„';
// PowerShell reads every Unicode space (no-break, en, em, ideographic, ...) as a blank between words, and the
// en dash, em dash and horizontal bar as a hyphen.
const POWERSHELL_UNICODE_SPACE = /[\u00a0\u0085\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000\f\v]/g;
const POWERSHELL_DASH = /[\u2013\u2014\u2015]/g;
// powershell.exe 5.1 runs bare words after its switches as a command (pwsh 7 takes the first as a -File script):
// the parameters that take the next word as their value, and -File, whose script the guard cannot read.
const WINDOWS_POWERSHELL_VALUE_PARAMS = ['-psconsolefile', '-version', '-inputformat', '-outputformat', '-windowstyle',
  '-executionpolicy', '-ep', '-configurationname'];
const WINDOWS_POWERSHELL_FILE_PARAM = '-file';
// pwsh 7's parameters that take a value, beyond those of powershell.exe
const PWSH_VALUE_PARAMS = [...WINDOWS_POWERSHELL_VALUE_PARAMS, '-workingdirectory', '-wd', '-settingsfile', '-configurationfile', '-custompipename'];
const POWERSHELL_QUOTE_CHARS = POWERSHELL_SINGLE_QUOTES + POWERSHELL_DOUBLE_QUOTES;
// A PowerShell word an @' or @" here-string may be glued to: one ending in an operator
// ($s=@', 'x',@', (@', 'a'+@'), in the ] of a cast ([xml]@') or in the : of a parameter (-Body:@')
const HERE_STRING_AFTER_WORD = /(?:[=,(+\]]|^-\w+:)$/;
const ANSI_ESCAPES = { n: '\n', t: '\t', r: '\r', a: '\x07', b: '\b', e: '\x1b', f: '\f', v: '\v' };
// A `cd` is followed only when it starts a statement (or follows &&) and only && comes after it.
const CD_FOLLOWABLE_BEFORE = new Set(['start', '&&', ';', '\n']);
// Commands that change the directory in ways this hook does not follow: the directory becomes unknown.
const UNKNOWN_DIRECTORY_COMMANDS = new Set(['pushd', 'popd', 'push-location', 'pop-location', 'set-location', 'sl',
  'chdir', 'eval', 'source', '.']);
// NAME=x, NAME+=x, NAME[0]=x
const ASSIGNMENT = /^[A-Za-z_]\w*(?:\[[^\]]*\])?\+?=/;
// PowerShell `$out = <command>`, `$null = ...`, `$script:x += ...`: the target is a variable and a second word
// is the assignment operator; the command after it must still be checked.
// A member or an item of the variable is a target too: $p.x = git stash, $p[0] = git stash.
const POWERSHELL_ASSIGNMENT_TARGET = /^\$[\w:{}]+(?:\.\w+|\[[^\]]*\])*$/;
// one word of a list of targets: $x, or ,$y or $x,$y
const POWERSHELL_TARGET_LIST = /^,?(?:(?:\[[\w.[\]]+\])?\$[\w:{}]+(?:\.\w+|\[[^\]]*\])*,?)*$/;
// return git push, exit git push and throw git push run the command after them
const POWERSHELL_ENDING_KEYWORDS = new Set(['return', 'throw', 'exit']);
const POWERSHELL_ASSIGNMENT_OPS = new Set(['=', '+=', '-=', '*=', '/=', '%=', '??=']);
// the target and operator glued to the command of its value: $p=Start-Process, $p.x=git
const POWERSHELL_GLUED_ASSIGNMENT_PREFIX = /^\$(?:[\w:]+|\{[^}]*\})(?:\.\w+|\[[^\]]*\])*[+\-*/%]?=(?=.)/;
// a target and operator with nothing glued after them ($f= before a group: $f=(git stash)): the command comes next
const POWERSHELL_GLUED_ASSIGNMENT_WORD = /^\$(?:[\w:]+|\{[^}]*\})(?:\.\w+|\[[^\]]*\])*[+\-*/%]?=$/;
// The words that tell whether a statement starts a process: Start-Process, $p=saps, $p = Start-Process, $p = . saps.
const STATEMENT_START_WORDS = 4;
// The source of a word that is only literals in a PowerShell list: 'text', "text" ($x inside, no $( )), numbers, plain
// variables and commas ('reset', or ,'--hard' or 1,2 or $a). Smart quotes are made plain first, and a here-string
// (@'...'@, or @"..."@ with no $( ) in it) is read as '' (see LITERAL_HERE_STRING).
// (a number or variable takes all its characters, so a long word that fails is not retried at every split)
const LITERAL_LIST_WORD = /^(?:'(?:[^']|'')*'(?!')|"(?:[^"`$]|""|`[\s\S]|\$(?!\())*"(?!")|,|[+-]?\d+(?:\.\d+)?(?![\d.])|\$[A-Za-z_][\w:]*(?![\w:]))+$/;
const LITERAL_HERE_STRING = /@'[ \t]*\r?\n(?:[^\n]*\n)*?'@|@"[ \t]*\r?\n(?:(?:(?!\$\()[^\n])*\n)*?"@/g;
const SMART_SINGLE_QUOTES = /[‘’‚‛]/g;
const SMART_DOUBLE_QUOTES = /[“”„]/g;
// A PowerShell word a ( glued to it calls as a method ($s.Replace(, 'a'.Split(, [IO.File]::WriteAllText(,
// (Get-Date).AddDays(): its member name ends the word, and its source starts with $, a quote, [ or the . after a ).
const POWERSHELL_METHOD_WORD = /(?:\.|::)[A-Za-z_]\w*$/;
const POWERSHELL_METHOD_SOURCE_START = /^[$'"‘’‚‛“”„[.]/;
// After a PowerShell ( ) of literals, a character that ends it as a value of its own (('x','stash')[1] indexes it)
const LITERAL_GROUP_FOLLOWERS = /[\s,;|)}&]/;
// The word a Start-Process argument ( ) that holds more than literals stands for (see the lexer's closeList), named as
// the asks name a group after a command
const COMPUTED_LIST_WORD = '$(...)';
// splitCommands' name for the ) of a PowerShell method call ($s.Replace('a', 'b')): a ) link like any other, but no
// group closes there (the raw operators keep it apart)
const WORD_PAREN = ')word';
// bash: files=( before the first value of an array, a word of its own when a blank follows the (.
const ARRAY_VALUE_START = /^[A-Za-z_]\w*\+?=\($/;
// ... and the word its ( is glued to
const ARRAY_NAME = /^[A-Za-z_]\w*\+?=$/;
// The statements a PowerShell ( ) after its first word does not hand to that word as an argument: if ('x') { }
const POWERSHELL_GROUP_KEYWORDS = new Set(['if', 'elseif', 'while', 'until', 'switch', 'foreach', 'for', 'function', 'filter',
  'param', 'catch', 'trap', 'workflow', 'configuration']);
// PowerShell cast of a parenthesised command, e.g. [void](git stash): the [type] glued before a ( opens a group.
const POWERSHELL_CAST_WORD = /^\[[\w.]+\]$/;
// Wrappers that run the command after them (see commandStart); the lists name the flags that take a value.
const HEAVY_SCRIPT = 'heavy.mjs';
const MISE_EXEC_WORDS = new Set(['x', 'exec']);
// wsl [flags] <command>: wsl runs the rest as a command; these flags take a value before it.
const WSL_VALUE_FLAGS = ['-d', '--distribution', '-u', '--user', '--cd', '--shell-type'];
// wsl --shutdown and wsl --unregister <name> run no command: wsl itself is the command then
const WSL_OWN_ACTIONS = /^--(?:shutdown|unregister)$/i;
// Start-Process git -ArgumentList 'stash' runs git stash; saps and start are its PowerShell aliases.
const START_PROCESS_COMMANDS = new Set(['start-process', 'saps', 'start']);
// cmd's start /switches that take the next word as their value (start /d C:\x git push)
const CMD_START_VALUE_SWITCHES = new Set(['d', 'node', 'affinity']);
// cmd's if: the conditions with one word after them (if exist x del x), and the comparisons between two (if %n% GTR 1 del x)
const CMD_CONDITION_WORDS = new Set(['exist', 'defined', 'errorlevel', 'cmdextversion']);
const CMD_COMPARISON = /^(?:==|equ|neq|lss|leq|gtr|geq)$/i;
// ssh-agent [flags] <command> runs the command; these flags take a value before it.
const SSH_AGENT_VALUE_FLAGS = ['-a', '-E', '-t', '-P'];
// Start-Process parameters that take a value, so the value is not mistaken for the file or an argument.
const START_PROCESS_VALUE_PARAMS = ['-filepath', '-argumentlist', '-args', '-workingdirectory', '-verb',
  '-windowstyle', '-credential', '-redirectstandardoutput', '-redirectstandarderror', '-redirectstandardinput'];
const SUDO_VALUE_FLAGS = ['-u', '-g', '-C', '-D', '-h', '-p', '-r', '-t', '-U', '-T', '--user', '--group', '--chdir',
  '--host', '--prompt', '--role', '--type', '--other-user', '--command-timeout'];
// env: the short flags that take a value (-u NAME, -C DIR, -S TEXT) and the long ones that take the next word
const ENV_VALUE_LETTERS = 'uCS';
const ENV_LONG_VALUE_FLAGS = new Set(['--unset', '--chdir']);
const XARGS_VALUE_FLAGS =['-a', '-I', '-d', '-E', '-n', '-L', '-P', '-s', '--arg-file', '--delimiter', '--max-args',
  '--max-lines', '--max-procs', '--max-chars', '--process-slot-var'];
// An xargs flag word: the first letter of a group that takes a value (-0I{}, -rn1; -i, -e and -l only a glued one), or a
// long flag, and the value glued to it.
const XARGS_FLAG = /^(?:-[^-IiadEenLlPs]*([IiadEenLlPs])|(--[a-z-]+)=?)([\s\S]*)$/;
// Wrappers whose rule is "flags, then the command": the flags that take the next word as their value, and what else may
// stand before the command (`operand`); with a flag of `ownActions` they run none. commandStart looks them up by commandName, so wsl.exe and /usr/bin/time count.
const FLAG_WRAPPERS = new Map([
  ['time', { valueFlags: ['-f', '--format', '-o', '--output'] }],
  // command -v git only prints where git is
  ['command', { valueFlags: [], ownActions: /^-p?[vV]/ }],
  ['nohup', { valueFlags: [] }],
  ['winpty', { valueFlags: [] }],
  // coproc git push runs git push; coproc NAME { ... } runs the group, which the lexer splits off
  ['coproc', { valueFlags: [] }],
  // exec -a NAME cmd: NAME is the name the command runs under, not the command
  ['exec', { valueFlags: ['-a'] }],
  ['stdbuf', { valueFlags: ['-i', '-o', '-e'] }],
  ['nice', { valueFlags: ['-n', '--adjustment'] }],
  // the duration: 60, .5, 5m, $T, "${T:-60}s", $((60*5)), $(x)
  ['timeout', { valueFlags: ['-k', '-s', '--kill-after', '--signal'], operand: /^(?:\.?\d|\$)/ }],
  ['sudo', { valueFlags: SUDO_VALUE_FLAGS }],
  ['ssh-agent', { valueFlags: SSH_AGENT_VALUE_FLAGS }],
  // (wsl ~ [-d Ubuntu] <command> starts in the home folder)
  ['wsl', { valueFlags: WSL_VALUE_FLAGS, ownActions: WSL_OWN_ACTIONS, operand: /^~$/, flagsAfterOperand: true }],
  ['xargs', { valueFlags: XARGS_VALUE_FLAGS }],
  ['setsid', { valueFlags: [] }],
  // busybox rm -rf x runs its own rm
  ['busybox', { valueFlags: [] }],
  // watch joins its words to one shell text
  ['watch', { valueFlags: ['-n', '--interval', '-q', '--equexit'], runsText: true }],
  ['xvfb-run', { valueFlags: ['-n', '--server-num', '-e', '--error-file', '-f', '--auth-file', '-p', '--xauth-protocol', '-s',
    '--server-args', '-w', '--wait'] }],
  // script -qc '<text>' <file>; on macOS script <file> <command>
  ['script', { valueFlags: ['-t', '-I', '-O', '-B', '-T', '-m', '-E', '-o'], operand: /./, commandFlag: /^(?:-[a-z]*c|--command)(?:=([\s\S]*))?$/ }],
  ['gsudo', { valueFlags: ['-u', '--user', '-i', '--integrity', '--loglevel'] }],
  // (the variables after them are skipped as any VAR=value is)
  ['cross-env', { valueFlags: [] }],
  ['cross-env-shell', { valueFlags: [], runsText: true }],
  ['env-cmd', { valueFlags: ['-f', '--file', '-e', '--environments', '-r', '--rc-file'] }],
  // npm's dotenv [flags] -- <command>, python's dotenv run <command>
  ['dotenv', { valueFlags: ['-e', '-v', '-p', '-f'], operand: /^run$/ }],
  ['dotenv-cli', { valueFlags: ['-e', '-v', '-p'] }],
  // flock <file> <command>, flock <file> -c '<text>'
  ['flock', { valueFlags: ['-w', '--wait', '--timeout', '-E', '--conflict-exit-code'], operand: /./, textFlags: ['-c', '--command'] }],
  // parallel joins the words before ::: to one shell text
  ['parallel', { valueFlags: ['-j', '--jobs', '-a', '--arg-file', '-n', '-N', '-d', '--delimiter', '-C', '--colsep', '-I',
    '--delay', '--timeout', '--results', '--joblog', '--tmpdir', '--workdir', '--wd', '-S', '--sshlogin'], runsText: true }],
]);
// The flags of those wrappers that name a file of secrets the wrapper loads (dotenv -e .env -- npm test)
const WRAPPER_ENV_FILE_FLAGS = new Map([
  ['dotenv', ['-e', '-f']],
  ['dotenv-cli', ['-e']],
  ['env-cmd', ['-f', '--file']],
]);
const DOPPLER_VALUE_FLAGS = ['-p', '--project', '-c', '--config', '-t', '--token', '--scope', '--config-dir'];
// Programs that run a command only after a word of their own (poetry run <command>): that word, the flags before and after it
// that take a value, and whether a name comes first (npm explore <package> -- <command>). `commandFlag`, here and above: a flag
// whose value is the whole command as one shell text.
const SUBCOMMAND_WRAPPERS = new Map([
  ['poetry', { subcommand: 'run', globalValueFlags: ['-C', '--directory', '-P', '--project'], valueFlags: [] }],
  ['pipenv', { subcommand: 'run', globalValueFlags: ['--python'], valueFlags: [] }],
  ['conda', { subcommand: 'run', globalValueFlags: [], valueFlags: ['-n', '--name', '-p', '--prefix', '--cwd'] }],
  ['fnm', { subcommand: 'exec', globalValueFlags: ['--fnm-dir', '--log-level', '--arch'], valueFlags: ['--using'] }],
  ['volta', { subcommand: 'run', globalValueFlags: [], valueFlags: ['--node', '--npm', '--pnpm', '--yarn', '--env'] }],
  ['npm', { subcommand: 'explore', globalValueFlags: ['--prefix', '-C'], valueFlags: [], takesName: true }],
  ['bundle', { subcommand: 'exec', globalValueFlags: [], valueFlags: [] }],
  ['direnv', { subcommand: 'exec', globalValueFlags: [], valueFlags: [], takesName: true }],
  ['doppler', { subcommand: 'run', globalValueFlags: DOPPLER_VALUE_FLAGS, valueFlags: [...DOPPLER_VALUE_FLAGS, '--mount', '--mount-format',
    '--mount-template', '--mount-max-reads', '--fallback', '--name-transformer'], commandFlag: /^--command(?:=([\s\S]*))?$/ }],
  ['op', { subcommand: 'run', globalValueFlags: ['--account', '--config', '--session'], valueFlags: ['--env-file', '--account'] }],
  ['pdm', { subcommand: 'run', globalValueFlags: ['-c', '--config'], valueFlags: ['-p', '--project'] }],
  ['hatch', { subcommand: 'run', globalValueFlags: ['-e', '--env', '-p', '--project', '--data-dir', '--cache-dir', '--config'], valueFlags: [] }],
  ['pipx', { subcommand: 'run', globalValueFlags: [], valueFlags: ['--spec', '--python', '--pip-args', '--index-url', '-i', '--with'] }],
]);
// mise's global flags that take a value (mise -C app exec -- git push)
const MISE_VALUE_FLAGS = ['-C', '--cd', '-E', '--env', '-j', '--jobs', '--log-level', '--output'];
// forfiles writes a character of its command as 0x and two hex digits (0x22 is a quote)
const FORFILES_HEX_CHARACTER = /0x([0-9a-f]{2})/gi;
// Programs whose arguments are command lines (hyperfine 'npm test', concurrently "npm:dev" "npm run api"): the flags whose
// value is a command line too, the flags with another value, and the flags with two of them
const TEXT_RUNNERS = new Map([
  ['hyperfine', { textFlags: ['-p', '--prepare', '-s', '--setup', '-c', '--cleanup', '-C', '--conclude', '--reference'],
    valueFlags: ['-w', '--warmup', '-m', '--min-runs', '-M', '--max-runs', '-r', '--runs', '-S', '--shell', '--style', '--sort',
      '-u', '--time-unit', '-D', '--parameter-step-size', '--export-asciidoc', '--export-csv', '--export-json', '--export-markdown',
      '--export-orgmode', '--output', '--input', '-n', '--command-name'],
    pairFlags: ['-L', '--parameter-list'] }],
  ['concurrently', { textFlags: ['--teardown'],
    valueFlags: ['-n', '--names', '-c', '--prefix-colors', '-p', '--prefix', '-l', '--prefix-length', '-m', '--max-processes',
      '-s', '--success', '-t', '--timestamp-format', '--restart-tries', '--restart-after', '--default-input-target', '--hide',
      '--name-separator', '--kill-signal'],
    pairFlags: [] }],
]);
// concurrently's short form of a package script: npm:dev, pnpm:build
const SCRIPT_SHORT_FORM = /^(npm|pnpm|yarn|bun|node|deno):(.+)$/;
const RESERVED_NAME = /^(nul|con|prn|aux|com[1-9]|lpt[1-9])(\..*)?$/i;
const BAD_SEARCH_ROOT = /^(\/|\/[a-z]\/?|[a-z]:[\\/]?|~[\\/]?|\$home[\\/]?|\$\{home\}[\\/]?|\$env:userprofile[\\/]?|\$userprofile[\\/]?|%userprofile%[\\/]?)$/i;
// A search root with one of these is a glob the shell expands; checkSearchRoots checks what it matches.
const SEARCH_GLOB_CHARACTER = /[*?[]/;
// The entries under Git Bash's / that can hold another client's folder: /tmp and the drive letters.
const GIT_BASH_ROOT_NAMES = ['tmp', ...'abcdefghijklmnopqrstuvwxyz'];
// More matched entries than this in one search root glob is refused instead of checked one by one.
const MAX_GLOB_MATCHES = 500;
const NULL_TARGETS = new Set(['/dev/null', '/dev/stdout', '/dev/stderr', '$null', '&1', '&2']);
// PowerShell has no /dev: there /dev/null means C:\dev\null, so only these are null targets.
const POWERSHELL_NULL_TARGETS = new Set(['$null', '&1', '&2']);
// The client's temp folder name (client.json tempName), lower case as the prefixes are compared.
const TEMP_NAME = lib.client.tempName.toLowerCase();
// /tmp and the $temp/$tmp variables are Git Bash's: in PowerShell /tmp is C:\tmp and $temp is unset.
const POSIX_TEMP_PREFIXES = [`/tmp/${TEMP_NAME}/`, `\${tmpdir:-/tmp}/${TEMP_NAME}/`, `$localappdata/temp/${TEMP_NAME}/`,
  `\${localappdata}/temp/${TEMP_NAME}/`, `$temp/${TEMP_NAME}/`, `\${temp}/${TEMP_NAME}/`, `$tmp/${TEMP_NAME}/`,
  `\${tmp}/${TEMP_NAME}/`];
const TEMP_PREFIXES = ['$env:temp', '$env:tmp', '${env:temp}', '${env:tmp}', '$env:localappdata/temp', '${env:localappdata}/temp'].map(folder => `${folder}/${TEMP_NAME}/`);
const CMD_TEMP_PREFIXES = [`%temp%/${TEMP_NAME}/`, `%tmp%/${TEMP_NAME}/`, `%localappdata%/temp/${TEMP_NAME}/`];
// The real temp folder as an absolute Windows path (C:/Users/x/AppData/Local/Temp/<temp name>/), lowercase.
const TEMP_DIR_PREFIX = `${lib.normalizeSlashes(lib.TEMP_DIR).toLowerCase()}/`;
const WRITE_COMMANDS = new Set(['tee', 'tee-object', 'set-content', 'out-file', 'add-content', 'export-csv', 'epcsv',
  'export-clixml', 'start-transcript']);
const POWERSHELL_WRITE_ALIASES = new Map([['sc', 'set-content'], ['ac', 'add-content'], ['ni', 'new-item']]);
// (checkWriteTarget looks at the names the WRITE_COMMANDS write)
const PATH_ARG_COMMANDS = new Set(['touch', 'mkdir', 'cp', 'mv', 'ln', 'new-item']);
// A folder tar -C/--directory and unzip -d make or enter: a reserved device name there is as bad as in a file name.
const DIRECTORY_OPTIONS = new Map([['tar', /^(?:-C|--directory)=?(.*)$/], ['unzip', /^-d(.*)$/]]);
// [IO.File]::WriteAllText('path', ...): the call and its first argument are one word (dotNetWriteTarget joins the
// words of a call written with a space after its parenthesis); casts such as [void] may come before it.
const DOTNET_WRITE_CALL = String.raw`io\.file\]::(?:(?:write|append)all(?:text|lines|bytes)(?:async)?|create|createtext|appendtext|openwrite)`;
const DOTNET_WRITE_WORD = new RegExp(String.raw`^(?:\[[\w.]+\])*\[(?:system\.)?${DOTNET_WRITE_CALL}\((['"]?)([^'",)]*)\1`, 'i');
// [IO.StreamWriter]::new(x), New-Object IO.StreamWriter x and, for an [xml] text, $x.Save(x): x may be an open stream too
const DOTNET_STREAM_WRITER_WORD = /^\[(?:system\.)?io\.streamwriter\]::new\((['"]?)([^'",)]*)\1/i;
const STREAM_WRITER_TYPE = /^(?:system\.)?io\.streamwriter$/i;
const XML_SAVE_WORD = /^\$\w+\.save\((['"]?)([^'",)]*)\1/i;
const XML_CAST = /\[(?:system\.)?xml(?:\.xmldocument)?\]/i;
// Parameters of the PowerShell write commands that name the file (with their aliases), and the ones that take any
// other value, so that value is not taken for the file. Each may be shortened or given as -Name:value.
const PATH_PARAMETERS = ['-filepath', '-path', '-literalpath', '-pspath', '-lp'];
const WRITE_VALUE_PARAMETERS = ['-encoding', '-value', '-variable', '-width', '-inputobject', '-filter', '-include',
  '-exclude', '-credential', '-stream', '-itemtype', '-name', '-delimiter', '-depth', '-usequotes', '-quotefields'];
// cmd's own null device (cmd /c "dir 2>nul"); elsewhere a file named nul is created that Windows cannot delete
const CMD_NULL_DEVICE = 'nul';
// git submodule foreach <command>, git bisect run <command> (git rebase --exec: rebaseExecTokens)
const GIT_COMMAND_RUNNERS = new Map([['submodule', 'foreach'], ['bisect', 'run']]);
const GIT_SAFE_FLAGS = new Set(['-b', '-B', '--orphan', '--track', '--detach']);
const GH_CHECKOUT_VALUE_FLAGS = new Set(['-b', '--branch', '-R', '--repo']);
// A word of git checkout that can only be a path: a glob, or pathspec magic (:/, :(glob)x). No branch name may hold
// these characters. What an expansion holds (${b##*/}, $b.Trim('* '), $(git branch --list 'x*')) is no part of the name.
const GIT_PATHSPEC = /^:|[*?[]/;
const GIT_EXCLUDED_PATHSPEC = /^:(?:[!^]|\((?:[^)]*,)?exclude[,)])/;
// ([string]'main'): the type before a text
const TEXT_TYPE = /^\[(?:system\.)?(?:string|object|array|version|uri|char)(?:\[\])?\]/i;
const EXPANSION_TEXT = /\$\([\s\S]*\)|`[\s\S]*`|\$\{[^}]*(?:\}|$)|\$(?:(?:\w+:)?\w+(?:\.\w+(?:\([\s\S]*)?|\[[^\]]*\])*|[*?@#!$-])/g;
// ${b}?.Name in PowerShell: a member of a variable that may be empty (in bash the ? is a glob)
const NULL_CONDITIONAL_MEMBER = /(\$\{[^}]*\}|\$\w+)\?(?=\.\w)/g;
// [regex]::Match($out, 'x').Value in PowerShell: the hook holds such a value as it is written, and it is no name
const STATIC_CALL_TEXT = /\[[a-z][\w.]*(?:\[[\w.,]*\])*\]::\w[\s\S]*/gi;
// git stash subcommands that only read; every other form (bare git stash included) moves changes away.
// (stash create only prints the id of the commit it makes)
const GIT_STASH_READ_ONLY = new Set(['list', 'show', 'create', '--help', '-h']);
// git checkout -b <new branch>
const CHECKOUT_VALUE_LETTERS = 'bB';
const GIT_HOOKS_PATH = /^core\.hookspath(=|$)/i;
const GIT_ALIAS = /^alias\./i;
// git's own commands (git --list-cmds=main, git 2.56): git never runs an alias of one of these names, so only another
// subcommand is looked up as an alias
const GIT_COMMANDS = new Set(('add am annotate apply archive backfill bisect blame branch bugreport bundle cat-file check-attr '
  + 'check-ignore check-mailmap check-ref-format checkout checkout-index cherry cherry-pick citool clean clone column commit '
  + 'commit-graph commit-tree config count-objects credential credential-cache credential-store credential-wincred daemon '
  + 'describe diagnose diff diff-files diff-index diff-pairs diff-tree difftool fast-export fast-import fetch fetch-pack '
  + 'filter-branch fmt-merge-msg for-each-ref for-each-repo format-patch fsck fsck-objects gc get-tar-commit-id grep gui '
  + 'hash-object help history hook http-backend http-fetch http-push imap-send index-pack init init-db interpret-trailers '
  + 'last-modified log ls-files ls-remote ls-tree mailinfo mailsplit maintenance merge merge-base merge-file merge-index '
  + 'merge-octopus merge-one-file merge-ours merge-recursive merge-resolve merge-subtree merge-tree mergetool mktag mktree '
  + 'multi-pack-index mv name-rev notes pack-objects pack-redundant pack-refs patch-id prune prune-packed pull push '
  + 'quiltimport range-diff read-tree rebase receive-pack reflog refs remote repack replace replay repo request-pull rerere '
  + 'reset restore rev-list rev-parse revert rm send-email send-pack shortlog show show-branch show-index show-ref '
  + 'sparse-checkout stage stash status stripspace submodule subtree survey switch symbolic-ref tag unpack-file '
  + 'unpack-objects update-index update-ref update-server-info upload-archive upload-pack var verify-commit verify-pack '
  + 'verify-tag version whatchanged worktree write-tree').split(' '));
// git config --get-regexp ^alias\. for a git subcommand that may be an alias
const GIT_ALIAS_TIMEOUT_MS = 3000;
// git -c include.path=<file> / includeIf.<cond>.path=<file> pulls in a config file that can set hooks or aliases.
const GIT_INCLUDE_PATH = /^include(if\.[^=]*)?\.path(=|$)/i;
// GIT_CONFIG, GIT_CONFIG_GLOBAL and GIT_CONFIG_SYSTEM point git at a whole config file (not GIT_CONFIG_COUNT/KEY/VALUE).
const GIT_CONFIG_FILE_ENV = /^(GIT_CONFIG(_GLOBAL|_SYSTEM)?=|\$env:GIT_CONFIG(_GLOBAL|_SYSTEM)?(=|$))/i;
const CONFIG_ENV_PREFIX = '--config-env=';
// clean.requireForce set to anything but true (a --config-env variable name included): git clean then deletes
const CLEAN_FORCE_KEY = /^clean\.requireforce$/i;
const CLEAN_FORCE_OFF = /^clean\.requireforce=(?!(true|yes|on|1)$)/i;
const GIT_TRUE_VALUE = /^(true|yes|on|1)$/i;
// One-off config from the environment (GIT_CONFIG_KEY_<n>, GIT_CONFIG_PARAMETERS) naming a key that -c may not set.
const GIT_CONFIG_ENVIRONMENT = /\bGIT_CONFIG_(KEY_\d+|PARAMETERS)\b[^\n;&|]*?(core\.hookspath|alias\.|clean\.requireforce)/i;
// git config words that read or remove a key: the word after the key is then no value being set.
const GIT_CONFIG_READ_FLAGS = new Set(['--get', '--get-all', '--get-regexp', '--get-urlmatch', '--unset', '--unset-all',
  '-l', '--list']);
const GIT_CONFIG_READ_SUBCOMMANDS = new Set(['get', 'list', 'unset']);
// git commit -n is --no-verify; these short flags take a value, so letters after them are that value
const GIT_COMMIT_VALUE_LETTERS = 'mFCctSu';
// a short group of commit flags whose last letter takes the next word as its value (-qm "text"); an earlier value letter
// takes the rest of the group (-mt: the message is "t"), and -S and -u take a glued value only
const GIT_COMMIT_VALUE_GROUP = new RegExp(`^-[^-${GIT_COMMIT_VALUE_LETTERS}]*[mFCct]$`);
// the subcommands whose -n is --no-verify, with their value letters (merge -n leaves the stat out, push -n is a dry run)
const NO_VERIFY_SHORT = new Map([['commit', GIT_COMMIT_VALUE_LETTERS], ['am', 'CpS']]);
const REBASE_VALUE_FLAGS = new Set(['-x', '--exec', '-s', '--strategy', '-X', '--strategy-option', '--onto']);
const GIT_GLOBAL_VALUE_FLAGS = new Set(['-C', '-c', '--git-dir', '--work-tree', '--namespace', '--super-prefix', '--config-env', '--attr-source', '--shallow-file']);
const PACKAGE_RUNNERS = new Set(['npm', 'pnpm', 'yarn', 'bun']);
// npm's settings that take a value and often stand before its subcommand (npm --loglevel error run dev); npx takes them too
const NPM_SETTING_FLAGS = ['--loglevel', '--registry', '--cache', '--userconfig', '--globalconfig', '--script-shell'];
// Package manager flags that take the next word as their value (pnpm --filter web add react).
const PACKAGE_VALUE_FLAGS = new Map([
  ['npm', new Set(['--prefix', '-C', '-w', '--workspace', ...NPM_SETTING_FLAGS])],
  ['pnpm', new Set(['--filter', '-F', '--filter-prod', '-C', '--dir', '--reporter', '--loglevel', '--registry', '--store-dir'])],
  // (the last five are yarn workspaces foreach's)
  ['yarn', new Set(['--cwd', '--include', '--exclude', '--from', '-j', '--jobs'])],
  ['bun', new Set(['--cwd', '--filter', '-F'])],
]);
// Short flags of other ask commands that take the next word as their value (gh -R o/r pr merge, mise -C dir use).
const COMMAND_VALUE_FLAGS = new Map([
  ['gh', ['-R', '-X', '-H', '-f', '-F']],
  ['mise', ['-C', '-E', '-j']],
  ['uv', ['-p']],
  ['docker', ['-H', '-c', '-l', '-f', '-p']],
  ['docker-compose', ['-f', '-p']],
  ['wrangler', ['-c', '-e']],
  ['kubectl', ['-n', '-s']],
  ['helm', ['-n']],
  ['go', ['-C']],
  ['firebase', ['-P']],
]);
// git show $x, git log $x (git-output: --output writes a file) give no computed-option ask: a commit or range in a
// variable is the usual use, kept without an ask on purpose (tests/core/pre-bash.cases.json).
const COMPUTED_OPTION_EXEMPT_ENTRIES = new Set(['git-output']);
// Entries that ask only when the program and the words they name are written out. Their options, words and patterns are
// common (docker build -t "$image" ., psql "$url" -c "select 1", "$ADB" uninstall com.x): a computed program or argument
// beside them says nothing about a push, a deploy or a delete.
const SPELLED_ONLY_ENTRIES = new Set(['worktree-script-remove-force', 'vercel-production', 'deploy-cli-package', 'changeset-publish', 'wrangler-deploy',
  'wrangler-pages-deploy', 'wrangler-versions-deploy', 'docker-image-push', 'docker-build-push', 'docker-buildx-push',
  'docker-volume-remove', 'docker-system-prune', 'docker-compose-down-volumes', 'docker-compose-tool-push',
  'docker-compose-tool-down-volumes', 'system-uninstaller', 'vssadmin-delete', 'wsl-shutdown', 'net-stop', 'service-change', 'prisma-migrate-reset',
  'prisma-push-data-loss', 'supabase-db-reset', 'django-flush', 'artisan-migrate-fresh', 'rails-db-drop', 'dotnet-ef-drop',
  'sql-drop', 'redis-flush', 'terraform-destroy', 'kubectl-delete', 'helm-uninstall', 'aws-s3-remove', 'aws-s3-sync-delete',
  'az-group-delete', 'git-branch-force', 'git-checkout-reset-branch', 'git-switch-reset-branch', 'git-tag-delete', 'git-reflog-drop',
  'git-gc-prune-now', 'gh-release-change', 'gh-issue-delete', 'gh-repo-change', 'gh-secret-change', 'gh-workflow-run',
  'gh-run-delete', 'python-twine-upload', 'poetry-publish', 'gem-push', 'choco-push', 'npm-audit-fix', 'pnpm-audit-fix',
  'yarn-global-add', 'python-project-install', 'conda-install', 'uv-tool-upgrade', 'mise-upgrade', 'dotnet-tool-update',
  'dotnet-package-add', 'wsl-unregister', 'shx-rm', 'registry-change', 'registry-item-change', 'netsh-change', 'schtasks-change',
  'npm-config-set', 'npm-set', 'git-apply-reverse', 'patch-reverse', 'git-history-rewrite', 'history-rewrite-tool', 'history-rewrite-script',
  'git-lfs-migrate', 'git-worktree-reset-branch', 'git-fetch-reset-branch', 'git-fetch-force-branch', 'git-prune', 'tool-publish',
  'registry-publish', 'npm-package-change', 'docker-remove-volumes', 'wrangler-delete', 'wrangler-resource-delete', 'wrangler-secret-change', // gitleaks:allow (a rule name)
  'wrangler-d1-sql', 'wrangler-d1-migrate', 'deploy-cli-remove', 'orm-db-drop', 'database-client-drop', 'terraform-apply', 'aws-delete',
  'cloud-delete', 'rclone-delete', 'archive-delete-sources', 'zip-move', 'project-package-install', 'linux-package-install', 'pacman-change',
  'corepack-change', 'editor-extension', 'gh-item-delete', 'linux-service-change']);
// An argPattern that names one file, (^|[\\/])land\.mjs$, as its source; group 1: the name with its dots escaped.
const FILE_NAME_PATTERN = /^\(\^\|\[\\\\\/\]\)((?:[\w-]|\\\.)+)\$$/;
// Flags of commands with an option ask entry (rg --pre, fd --exec, git rm -f) whose next word is their value, never
// an option: rg -e "$pattern" asks nothing (computedOptionReason)
const OPTION_VALUE_FLAGS = new Map([
  ['rg', ['-e', '--regexp', '-g', '--glob', '--iglob', '-t', '--type', '-T', '--type-not', '-f', '--file', '-r', '--replace',
    '-m', '--max-count', '-A', '-B', '-C', '--after-context', '--before-context', '--context', '-E', '--encoding', '-j',
    '--threads', '-M', '--max-columns', '--max-depth', '-d']],
  ['fd', ['-e', '--extension', '-t', '--type', '-E', '--exclude', '-d', '--max-depth', '--min-depth', '--exact-depth', '-j',
    '--threads', '-S', '--size', '-c', '--color', '--changed-within', '--changed-before', '--base-directory', '-C',
    '--search-path', '-o', '--owner']],
  ['git', ['-n', '--max-count', '--skip', '--author', '--committer', '--grep', '-S', '-G', '-L', '-u']],
]);
// git takes any unambiguous start of a long flag (--del for --delete); --x is the shortest one checked
const MIN_LONG_FLAG_PREFIX = 3;
// Flags that only print (yarn --version): a command with these and no words does not install.
const INFO_FLAGS = new Set(['--version', '-v', '-V', '--help', '-h']);
// Package runner subcommands that run another command (npm exec -- git push, pnpm dlx x, bun x y) and the flags whose
// value they take; -c / --call of npm exec holds a command line of its own.
const PACKAGE_EXEC_SUBCOMMANDS = new Map([
  ['npm', new Set(['exec', 'x'])],
  ['pnpm', new Set(['dlx', 'exec'])],
  ['yarn', new Set(['dlx', 'exec'])],
  ['bun', new Set(['x'])],
]);
// These managers run a tool by its bare name (pnpm vercel deploy), as with exec: every command of the ask list counts, and
// these, which start a browser, never end, stop a process or run another command.
const PACKAGE_BIN_RUNNERS = new Set(['pnpm', 'yarn', 'bun']);
const PACKAGE_BIN_TOOLS = new Set(['turbo', 'playwright', 'cypress', 'cross-env', 'cross-env-shell', 'env-cmd', 'dotenv', 'dotenv-cli',
  'concurrently', 'kill-port', 'kill-port-process', 'fkill', 'fkill-cli']);
// ... but not the ask list's names that are a subcommand of a manager (pnpm rm, yarn npm publish) or a usual script (yarn bundle).
const NO_PACKAGE_BINS = new Set(['rm', 'unlink', 'npm', 'patch', 'bundle']);
const PACKAGE_EXEC_VALUE_FLAGS = ['-p', '--package', '-w', '--workspace', ...NPM_SETTING_FLAGS];
const NPM_EXEC_CALL_FLAGS = new Set(['-c', '--call']);
// uvx, uv tool run and uv run run the command after their flags; the flags that take a value.
const UV_RUN_VALUE_FLAGS = ['--from', '--with', '--with-editable', '--with-requirements', '-p', '--python', '--project',
  '--directory', '--package', '--extra', '--group', '--env-file', '--index', '--default-index', '-w', '--python-preference'];
// uv's global flags that take a value (uv --directory x run git push)
const UV_GLOBAL_VALUE_FLAGS = ['--directory', '--project', '--cache-dir', '--config-file', '--color', '-p', '--python',
  '--python-preference', '--allow-insecure-host', '--index', '--default-index'];
// corepack <package manager> runs that package manager
const COREPACK_TOOLS = new Set(['npm', 'npx', 'pnpm', 'yarn', 'pnpx', 'yarnpkg']);
const DEV_SCRIPTS = new Set(['dev', 'start', 'serve', 'preview']);
// A later part of a script's name that says it ends: dev:setup, start:clean, dev-deps
const ENDING_SCRIPT_PARTS = new Set(['build', 'setup', 'install', 'migrate', 'seed', 'test', 'lint', 'deps', 'clean', 'stop']);
const SCRIPT_NAME_SEPARATOR = /[:-]/;
const ALWAYS_SERVERS = new Set(['webpack-dev-server', 'nodemon', 'live-server', 'http-server', 'uvicorn', 'gunicorn', 'serve',
  'start-storybook']);
// Programs that serve with one of these subcommands, and their flags whose value may stand before it
const SERVER_SUBCOMMANDS = new Map([
  ['next', { subcommands: ['dev', 'start'] }],
  ['nuxt', { subcommands: ['dev', 'preview'] }],
  ['astro', { subcommands: ['dev', 'preview'] }],
  ['ng', { subcommands: ['serve'] }],
  ['webpack', { subcommands: ['serve'] }],
  ['storybook', { subcommands: ['dev'] }],
  ['wrangler', { subcommands: ['dev'], valueFlags: ['-c', '--config', '-e', '--env', '--cwd'] }],
  ['hugo', { subcommands: ['server', 'serve'] }],
  ['mkdocs', { subcommands: ['serve'] }],
  ['jekyll', { subcommands: ['serve', 'server'] }],
  ['django-admin', { subcommands: ['runserver'] }],
  ['manage.py', { subcommands: ['runserver'] }],
  ['flask', { subcommands: ['run'], valueFlags: ['-A', '--app', '-e', '--env-file'] }],
]);
const VITE_VALUE_FLAGS = new Set(['-c', '--config', '--base', '-l', '--logLevel', '-m', '--mode', '--port', '--host', '--configLoader']);
// python -m <module>: these run the program of the same name
const PYTHON_COMMAND = /^(?:python|py)[\d.]*$/;
const PYTHON_SERVER_MODULES = new Set(['flask', 'uvicorn', 'gunicorn', 'mkdocs']);
// Other programs that run a project's scripts by name: the word before the name (`subcommands`), the flags whose value comes
// before it, whether several names may be given, and the flags that only list or show. `startEnds`: a start recipe of just or
// make often starts something in the background and ends.
const TASK_RUNNERS = new Map([
  ['just', { valueFlags: ['-f', '--justfile', '-d', '--working-directory', '--shell', '--dotenv-path', '--color'], startEnds: true,
    listFlags: ['-n', '--dry-run', '-l', '--list', '-s', '--show', '--summary', '--evaluate'] }],
  ['make', { valueFlags: ['-C', '--directory', '-f', '--file', '-I'], several: true, startEnds: true,
    listFlags: ['-n', '--dry-run', '--just-print', '-q', '-t'] }],
  ['mise', { valueFlags: MISE_VALUE_FLAGS, subcommands: ['run', 'r'], listFlags: ['-n', '--dry-run'] }],
  ['deno', { valueFlags: ['--cwd', '-c', '--config', '-f', '--filter'], subcommands: ['task'] }],
  ['task', { valueFlags: ['-d', '--dir', '-t', '--taskfile', '-o', '--output', '-C', '--concurrency'], several: true,
    listFlags: ['-n', '--dry', '-l', '--list', '-a', '--list-all', '--summary', '--status'] }],
  ['turbo', { valueFlags: ['--filter', '-F', '--cwd', '--concurrency', '--output-logs', '--log-order', '--env-mode', '--cache-dir'],
    optionalSubcommand: 'run', several: true, listFlags: ['--dry-run', '--dry', '--graph'] }],
  ['npm-run-all', { valueFlags: ['--max-parallel'], several: true }],
  ['run-p', { valueFlags: ['--max-parallel'], several: true }],
  ['run-s', { valueFlags: [], several: true }],
]);
const NX_TARGET_FLAGS = new Set(['-t', '--target', '--targets']);
// Programs whose -w is watch mode; for rollup also in a group (-cw). tsc takes no groups.
const WATCH_SHORT_FLAG_COMMANDS = new Set(['webpack', 'rollup', 'esbuild', 'tsc', 'tailwindcss', 'mocha']);
const GROUPED_WATCH_FLAG = /^-[a-z]*w$/;
// A first positional of watch (or dev) starts watch mode: vitest watch, cargo watch -x test, tsx watch a.ts
const WATCH_SUBCOMMANDS = new Map([['vitest', new Set(['watch', 'dev'])], ['cargo', new Set(['watch'])], ['tsx', new Set(['watch'])]]);
// What decides that a dotnet project runs to its end or serves, opens a window or keeps running
// Every SDK a project file names (Project Sdk=, Import Sdk=, <Sdk Name=>); only the plain console SDK runs to its end
const DOTNET_SDK_NAMES = /(?:\bSdk|<Sdk\s+Name)\s*=\s*["']([^"']*)["']/gi;
const DOTNET_PLAIN_SDK = 'Microsoft.NET.Sdk';
// Properties that make a project a window, a dashboard or a host that keeps running
const DOTNET_RUNNING_PROPERTY = /<(?:UseMaui|UseWPF|UseWindowsForms|IsAspireHost)>\s*true\s*<\/(?:UseMaui|UseWPF|UseWindowsForms|IsAspireHost)>/i;
const DOTNET_OUTPUT_TYPE = /<OutputType>\s*([^<\s]*)\s*<\/OutputType>/gi;
const DOTNET_PROJECT_FILE = /\.(?:cs|fs|vb)proj$/i;
const DOTNET_PROJECT_MAX_BYTES = 262144;
// These make a test runner print or list only: no browser starts
const INFORMATION_FLAGS = new Set(['--list', '--help', '-h', '--version']);
// flask run -h is --host
const FLASK_INFORMATION_FLAGS = new Set(['--list', '--help', '--version']);
const RG_VALUE_FLAGS = new Set(['-e', '-f', '-g', '-t', '-T', '-m', '-M', '-C', '-A', '-B', '-j', '-d', '-r', '-E',
  '--regexp', '--file', '--glob', '--iglob', '--type', '--type-not', '--max-count', '--max-columns', '--context',
  '--after-context', '--before-context', '--threads', '--max-depth', '--replace', '--sort', '--sortr', '--color',
  '--colors', '--encoding', '--pre', '--max-filesize', '--engine', '--type-add', '--path-separator', '--pre-glob', '--ignore-file',
  '--context-separator', '--field-context-separator', '--field-match-separator', '--hyperlink-format', '--hostname-bin']);
const FD_VALUE_FLAGS = new Set(['-e', '-E', '-t', '-d', '-j', '-c', '-S', '--extension', '--exclude', '--type',
  '--max-depth', '--min-depth', '--exact-depth', '--changed-within', '--changed-before', '--max-results', '--threads',
  '--color', '--size', '--owner', '--format', '--ignore-file']);
const FD_ROOT_FLAGS = new Set(['--search-path', '--base-directory', '-C']);
// a drive root as foreign.directoryOf gives it (c: or c:/), or Git Bash's / (the drives lie below it)
const DRIVE_ROOT_FOLDER = /^(?:[a-z]:\/?|\/)$/i;
const FD_ROOT_FLAG_VALUE = /^--(search-path|base-directory)=(.*)$/;
const FD_ABSOLUTE_ROOT = /^([a-z]:|[\\/]|~|\$|%)/i;
const FD_STOP_FLAGS = new Set(['-x', '-X', '--exec', '--exec-batch']);
const FD_VALUE_LETTERS = 'eEtdjcSoC';
// fd flags whose listing is no plain list of names below the folder, or not the same one each time (-1)
const FD_UNREAD_LISTING = /^(?:--(?:color|format|hyperlink|list|path-sep|base-dir|max-results|quiet)|-[a-zA-Z]*[lcqC]|-1$)/;
// Programs fd -x may run on a secret file: they show its name, its size or its kind, never its text.
const NAME_SHOWING_PROGRAMS = new Set(['stat', 'readlink', 'realpath', 'basename', 'dirname', 'ls', 'echo', 'printf', 'du', 'file']);
const AST_GREP_VALUE_FLAGS = new Set(['-p', '-l', '-r', '-c', '-j', '--pattern', '--lang', '--rewrite', '--config',
  '--selector', '--strictness', '--threads', '--globs', '--rule', '--inline-rules']);
const AST_GREP_SUBCOMMANDS = new Set(['run', 'scan', 'test', 'new', 'lsp', 'completions']);
// Shell commands that read, encode, dump or copy a file; secret files are never read from the shell.
// Any other command that names a secret file reads it (cat, tar, iconv, yq, Import-Csv; cp, mv and ln make a copy
// that reads it later). These only test, list, delete or write it, or print the name: git has its own list.
const SECRET_SAFE_COMMANDS = new Set(['ls', 'dir', 'eza', 'stat', 'file', 'du', 'test', '[', '[[', 'test-path', 'rm',
  'unlink', 'remove-item', 'del', 'erase', 'ri', 'touch', 'chmod', 'chown', 'mkdir', 'echo', 'printf', 'write-output',
  'write-host', 'tee', 'tee-object', 'set-content', 'add-content', 'out-file', 'get-item', 'gi', 'get-childitem', 'gci', 'fd',
  'basename', 'dirname', 'realpath', 'readlink', 'cygpath', 'cd', 'pushd', 'set-location', 'sl', 'git']);
const PROVIDER_PATH_WORD = /\$\{[a-z]:([^}]+)\}/gi;
const DOTNET_FILE_READ = /\[\s*(?:system\.)?io\.(?:file|fileinfo|streamreader|filestream)\s*\]\s*::\s*(?:read\w*|open\w*|copy|move|replace|new)\s*\(\s*(['"]?)([^'",)]*)\1/gi;
// ([IO.StreamReader]'.env').ReadToEnd() and New-Object System.IO.StreamReader('.env') open the file as well
const DOTNET_FILE_CAST = /\[\s*(?:system\.)?io\.(?:fileinfo|streamreader|filestream|binaryreader)\s*\]\s*(['"])([^'"]*)\1/gi;
const DOTNET_FILE_NEW_OBJECT = /new-object\s+(?:-typename\s+)?(?:system\.)?io\.(?:streamreader|filestream|fileinfo|binaryreader)\b[^;|\n]*?(['"])([^'"]*)\1/gi;
// the .NET calls among them that move or copy a file and print nothing
const DOTNET_FILE_TRANSFER = /::\s*(?:copy|move|replace)/i;
// An interpreter's read call with a quoted path as its first argument, and the quoted mode after it (open('.env', 'w')).
const CODE_READ_CALL = /\b(?:open|openSync|fopen|file|read|readFile|readFileSync|readTextFile|readTextFileSync|readlines|createReadStream|read_text|read_bytes|file_get_contents|loadEnvFile|dotenv_values|load_dotenv|copyFile|copyFileSync|cp|cpSync|rename|renameSync|openAsBlob|copy|copy2|copyfile|shutil\s*\.\s*move|os\s*\.\s*replace|getlines|fileinput\s*\.\s*input|read_csv|read_table|loadtxt|genfromtxt|readfile|File\s*\.\s*foreach)\s*\(\s*(?:(?:file|path|filename|dotenv_path)\s*=\s*)?[rRbBuU]{0,2}(['"`])([^'"`]+)\1(?:\s*,\s*(?:mode\s*=\s*)?(['"`])([^'"`]*)\3)?/g;
// those that copy or move the file: the text after it is the new name, no mode
const CODE_TRANSFER_CALL = /^(?:cop|cp|rename|shutil|os)/;
// perl's open(F, '<', '.env'), open(my $f, '<.env') and open(F, '.env')
const PERL_OPEN = /\bopen\s*\(?\s*(?:my\s+)?\$?\w+\s*,\s*(?:(['"])<[^'"]*\1\s*,\s*)?(['"])\s*<?\s*([^'"]+?)\s*\2/g;
// Path('.env').read_text() and .open()
const CODE_PATH_READ = /\bPath\s*\(\s*[rRbBuU]{0,2}(['"`])([^'"`]+)\1\s*\)\s*\.\s*(?:read_text|read_bytes|open)\b/g;
// Path('~/x').expanduser() names the same file
const CODE_SAME_PATH = /(\bPath\s*\(\s*[rRbBuU]{0,2}(['"`])[^'"`]+\2\s*\))(?:\s*\.\s*(?:expanduser|resolve|absolute)\s*\(\s*\))+/g;
// import s from './x.json', and the quoted path a variable is given, as a Path too, before a call takes it or it is read
// (p = '.env'; open(p); p = Path('.env'); p.read_text(), but not p.open('w')), also behind Python's os.path.expanduser
const CODE_IMPORT = /\bimport\b([\w$*{}\s,]+?)\bfrom\s*((['"`])[^'"`]+\3)/g;
const CODE_EXPANDED_PATH = /\b(?:os\s*\.\s*path\s*\.\s*)?expanduser\s*\(\s*([rRbBuU]{0,2}(['"`])[^'"`]*\2)\s*\)/g;
const CODE_PATH_VARIABLE = /(?<![\w$.])([A-Za-z_$][\w$]*)\s*=\s*(?:(?:pathlib\s*\.\s*)?Path\s*\(\s*)?([rRbBuU]{0,2}(['"`])[^'"`\n]+\3)(?!\s*\)\s*[./])/g;
const CODE_VARIABLE_USE = /\(\s*([A-Za-z_$][\w$]*)\s*(?=[,)])|(?<![\w$.])([A-Za-z_$][\w$]*)(?=\s*\.\s*(?:read_text|read_bytes|open(?!\s*\(\s*(?:mode\s*=\s*)?['"][wax]))\b)/g;
// a JSON file loaded as a module
const CODE_MODULE_READ = /\b(?:require|import)\s*\(\s*(['"`])([^'"`]+)\1/g;
// The dotenv loaders called with no path read .env: process.loadEnvFile(), load_dotenv(), dotenv_values(),
// require('dotenv').config()
const CODE_DEFAULT_ENV_READ = /\b(?:loadEnvFile|load_dotenv|dotenv_values)\s*\(\s*\)|dotenv['"`)]*\s*\.\s*config\s*\(\s*\)/;
// a mode that only writes, appends or creates: w, a, x (with b or t)
const CODE_WRITE_MODE = /^[wax][bt]?$/;
// Safe commands that print the names, paths or items of what they name, one list for the secret and the guard checks:
// a name they hand on (into a pipe, a $( ), a variable, a file, an outer command or a method call on the item) reaches
// a reader or a writer all the same (ls .env | xargs cat, gc (gi .env), du -a <guard folder> | xargs rm).
const NAME_PRINTERS = new Set(['ls', 'dir', 'get-childitem', 'gci', 'get-item', 'gi', 'find', 'fd', 'eza', 'tree', 'stat',
  'du', 'file', 'realpath', 'readlink', 'resolve-path', 'rvpa', 'convert-path', 'cvpa', 'cygpath', 'dirname', 'basename',
  'split-path', 'join-path']);
// Those that print a part of the path, or what the file is, but never its whole path.
const PATH_PART_PRINTERS = new Set(['dirname', 'basename', 'split-path', 'stat', 'du', 'file']);
// Name printers that list a folder: with a show-hidden flag (or in PowerShell, whose listing shows dot names) the
// names of the secret files in it are printed too (ls -A | xargs cat).
const FOLDER_LISTERS = new Set(['ls', 'dir', 'eza', 'get-childitem', 'gci']);
const POWERSHELL_HIDDEN_FLAG = /^-(?:fo|for|forc|force|h|hi|hid|hidd|hidde|hidden)(?::\S*)?$/i;
// Commands that pass names on or only count, sort or show them: a name printer's output that reaches only these is
// never used as a path (ls .env | head, Get-ChildItem .env | Select-Object Length); grep and rg only without paths.
const NAME_ONLY_FILTERS = new Set(['head', 'tail', 'wc', 'sort', 'uniq', 'cut', 'tr', 'grep', 'rg', 'tee', 'tee-object',
  'select-object', 'select', 'measure-object', 'measure', 'where-object', 'where', '?', 'sort-object', 'out-string',
  'format-table', 'format-list', 'format-wide', 'format-custom', 'ft', 'fl', 'fw']);
// PowerShell keywords whose ( ) is a condition, not an argument of a command: if ((Get-Item .env).Length -gt 0)
const POWERSHELL_CONDITION_KEYWORDS = new Set(['if', 'elseif', 'while', 'until', 'switch', 'foreach', 'for']);
// git subcommands that show or store a file's contents (git diff .env, git grep x -- .env, git blame .env, and
// git add -f .env or git update-index --add .env, whose staged copy git diff --cached shows; git format-patch writes
// the changes to a file)
const GIT_SECRET_READ_SUBCOMMANDS = new Set(['grep', 'blame', 'annotate', 'diff', 'difftool', 'merge-file', 'cat-file', 'archive', 'mv', 'add', 'stage',
  'hash-object', 'update-index', 'format-patch']);
// Secret names a repository may hold on purpose (test certificates, a direnv file): once git tracks such a file, its
// changes may be committed. A tracked .env, credential store or private SSH key may not.
const SHAREABLE_SECRET_NAME = /^(?!\.env\.|id_(?:rsa|dsa|ecdsa|ed25519)).*\.(?:pem|key|pfx|p12)$|^(?:\.envrc|mise\.local\.toml)$/i;
const MAX_STAGED_SECRETS_SHOWN = 3;
// git log -p -- .env and git log -L1,2:.env show the file's changes; git log --oneline -- .env only its commits
// (git diff-tree, diff-index and diff-files likewise print a patch only with a patch flag)
const GIT_PATCH_LOG_SUBCOMMANDS = new Set(['log', 'reflog', 'whatchanged', 'diff-tree', 'diff-index', 'diff-files']);
const GIT_PATCH_FLAG = /^(?:-p|-u|--patch(?:-with-(?:stat|raw))?|-U\d*|--unified(?:=.*)?|--word-diff(?:=.*)?|--color-words(?:=.*)?|--cc|--dd|-c|-L.*|--binary|--remerge-diff|--diff-merges(?:=(?!off$|none$).*)?)$/;
// git show and git diff print a patch unless one of these leaves it out (git show --stat HEAD -- .env)
// The flags of git log whose value is a text to look for or a date: no file.
const GIT_LOG_TEXT_FLAGS = new Set(['-S', '-G', '--grep', '--author', '--committer', '--since', '--until', '--after', '--before', '--grep-reflog']);
const GIT_LOG_TEXT_GLUED = /^--(?:grep|author|committer|since|until|after|before|grep-reflog|format|pretty)=/;
const GIT_NO_PATCH_FLAG = /^(?:-s|--no-patch|--quiet|--stat(?:=.*)?|--numstat|--shortstat|--name-only|--name-status|--summary|--raw|--dirstat(?:=.*)?|--compact-summary)$/;
// The short flags of a search that take a value (alone, or as the last letter of a group like -nm 1).
const SEARCH_VALUE_LETTERS = { rg: 'efgtTmMCABjdrE', grep: 'efmABCdD' };
const GREP_LONG_VALUE_FLAGS = new Set(['--regexp', '--file', '--max-count', '--after-context', '--before-context',
  '--context', '--include', '--exclude', '--exclude-dir', '--exclude-from', '--label', '--devices', '--directories',
  '--binary-files', '--group-separator',
  // (git grep's own)
  '--max-depth', '--threads']);
// grep's flags that take a value, from the two lists above (-e and --regexp give the pattern instead)
const GREP_SHORT_VALUE_FLAGS = [...SEARCH_VALUE_LETTERS.grep].filter(letter => letter !== 'e').map(letter => `-${letter}`);
const GREP_VALUE_FLAGS = new Set([...GREP_SHORT_VALUE_FLAGS, ...[...GREP_LONG_VALUE_FLAGS].filter(flag => flag !== '--regexp')]);
const GREP_SYNTAX = {
  valueFlags: GREP_VALUE_FLAGS,
  patternFlags: new Set(['-e', '--regexp']),
  fileFlags: new Set(['-f', '--file']),
};
const AWK_SYNTAX = {
  // (gawk's -i inplace, -l readfile and -E x.awk)
  valueFlags: new Set(['-f', '-v', '-F', '--file', '--assign', '--field-separator', '-i', '--include', '-l', '--load', '-E', '--exec']),
  patternFlags: new Set(),
  fileFlags: new Set(['-f', '--file', '-E', '--exec']),
};
// rg's flags that choose which files it reads (checkSecretFilesSearched hands them to rg --files): alone, with a value,
// and the letters of a short group (-u, -uu and -. show hidden and ignored files, -L follows links; -g, -t, -T, -d)
const RG_SELECTION_FLAGS = new Set(['--hidden', '--no-hidden', '--unrestricted', '--follow', '--no-follow', '--no-ignore',
  '--ignore', '--no-ignore-vcs', '--no-ignore-dot', '--no-ignore-parent', '--no-ignore-global', '--no-ignore-exclude',
  '--no-ignore-files', '--glob-case-insensitive', '--one-file-system']);
const RG_SELECTION_VALUE_FLAGS = new Set(['-g', '-t', '-T', '-d', '--glob', '--iglob', '--type', '--type-not',
  '--max-depth', '--type-add', '--ignore-file']);
const RG_SELECTION_LETTERS = new Map([['u', '-u'], ['.', '--hidden'], ['L', '-L']]);
const RG_SELECTION_VALUE_LETTERS = 'gtTd';
// rg runs that read no file contents
const RG_NO_SEARCH_FLAGS = new Set(['--files', '--type-list', '--version', '-V', '--help', '-h']);
// the listing of an rg search's files gets up to 5 s and leaves 1 s of the hook's time for the rest of the checks
const SEARCH_LISTING_MAX_MS = 5000;
const SEARCH_LISTING_RESERVE_MS = 1000;
// lines of a file listing scanned between two looks at the clock
const SEARCH_LISTING_CHECK_INTERVAL = 2000;
// How rg, grep, sed, awk and jq take their pattern, script or filter (see secretReadCandidates).
const PATTERN_FIRST_COMMANDS = new Map([
  ['rg', { valueFlags: RG_VALUE_FLAGS, patternFlags: new Set(['-e', '--regexp']), fileFlags: new Set(['-f', '--file']) }],
  ['grep', GREP_SYNTAX],
  ['egrep', GREP_SYNTAX],
  ['fgrep', GREP_SYNTAX],
  ['sed', { valueFlags: new Set(['-f', '-l', '--file', '--line-length']), patternFlags: new Set(['-e', '--expression']),
    fileFlags: new Set(['-f', '--file']) }],
  ['awk', AWK_SYNTAX],
  ['gawk', AWK_SYNTAX],
  // jq's first positional is the filter (jq '.env' settings.json reads settings.json, not .env)
  ['jq', { valueFlags: new Set(['-f', '--from-file', '-L', '--indent']), patternFlags: new Set(),
    fileFlags: new Set(['-f', '--from-file']) }],
  ['yq', { valueFlags: new Set(['-f', '--from-file', '-I', '--indent', '-o', '--output-format', '-p', '--input-format']),
    patternFlags: new Set(), fileFlags: new Set(['--from-file']) }],
]);
// A browser test run needs both of these pointed at <temp>/browser-profiles, by an assignment before it.
const PROFILE_VARIABLES = ['TEMP', 'TMP'];
const PROFILE_FOLDER = /browser-profiles/i;
// NAME=value that makes a hook manager (husky, lefthook, pre-commit, simple-git-hooks) skip a repo's hooks, and the git
// commands that run hooks
const GIT_HOOKS_SWITCH = /^(?:(?:HUSKY|LEFTHOOK)=(?:0|false)|(?:SKIP|HUSKY_SKIP_HOOKS|SKIP_SIMPLE_GIT_HOOKS)=(?!0?$).*)$/is;
const GIT_HOOK_RUNNERS = new Set(['commit', 'push', 'merge', 'pull', 'rebase', 'cherry-pick', 'revert', 'am']);
// NAME=value (bash, env, export, cmd's set) and PowerShell's $env:NAME=value as one word
const VARIABLE_ASSIGNMENT = /^(?:\$env:)?([A-Za-z_][A-Za-z0-9_]*)=([\s\S]*)$/i;
const POWERSHELL_ENV_TARGET = /^\$env:([A-Za-z_][A-Za-z0-9_]*)$/i;
// Commands whose NAME=value arguments set variables for the rest of the command line
const EXPORT_COMMANDS = new Set(['export', 'declare', 'typeset']);
// Settings "ask" rules prompt even in bypassPermissions mode, so these confirmations live here instead.
const MODE_WITHOUT_CONFIRMATIONS = 'bypassPermissions';
// Of the helpers only this one pushes, publishes and deploys (skill orchestrator, references/authority.md). The words are
// those the reasons of the ask entries name these actions with.
const RELEASE_HELPER = 'releaser';
const RELEASE_ACTION = /(?<!\bdb )\b(push|publish|deploy|upload|gh release)/i;
// Plan mode is read-only, so a confirmation there is a refusal (until the plan is approved).
const READ_ONLY_MODE = 'plan';
const PYTHON_COMMANDS = new Set(['python', 'python3', 'py']);
// Git Bash turns a plain /tmp/x argument into a Windows path, but not one inside the code string of node -e,
// python -c or pwsh -Command: there the program resolves it to C:\tmp\x. The path must follow some character (a
// quote, a space, a paren: a word that starts with it is a plain argument) and end the name /tmp (/tmp/, '/tmp'):
// prose such as "the /tmp path" stays allowed.
const NODE_CODE_FLAGS = new Set(['-e', '-p', '-pe', '--eval', '--print']);
// python options whose value is the next word
const PYTHON_VALUE_OPTIONS = new Set(['-W', '-X']);
// The option letters of the interpreters with grouped short options (shortOptionWords)
const PYTHON_OPTIONS = { code: 'c', values: 'WX', module: 'm' };
const SHORT_OPTIONS = new Map([...[...PYTHON_COMMANDS].map(name => [name, PYTHON_OPTIONS]),
  ['perl', { code: 'eE', values: 'I', glued: 'FMVmx' }], ['ruby', { code: 'e', values: 'CEIr', glued: 'FTWx' }],
  ['php', { code: 'BERr', values: 'cd' }]]);
const GIT_BASH_TMP_PATH = /[^\w.:/\\$~-]\/tmp(?=\/|['"`)]|$)/;
// In PowerShell code a statement or pipeline also ends a path: Get-ChildItem /tmp; ... or /tmp | ...
const GIT_BASH_TMP_PATH_PWSH = /[^\w.:/\\$~-]\/tmp(?=[\/'"`)]|\s*[;|,]|\s*$)/;
// PowerShell list commands (Get-ChildItem and its gci, dir and ls aliases) whose -Recurse walks the tree like fd.
const POWERSHELL_LIST_COMMANDS = new Set(['get-childitem', 'gci', 'dir', 'ls']);
// -Depth implies -Recurse; -de is its shortest unambiguous prefix (-di is -Directory)
const DEPTH_MIN_LENGTH = 3;
// ls --rec is the shortest prefix GNU ls takes for --recursive (--re could be --reverse)
const LS_RECURSIVE_MIN_LENGTH = 5;
const STOP_PROCESS_COMMANDS = new Set(['stop-process', 'spps', 'kill']);
// ps is Get-Process only in PowerShell; in bash it lists every process.
const GET_PROCESS_COMMANDS = new Set(['get-process', 'gps']);
// Commands that pick processes by name (or list them all) for a kill to read their PIDs from.
const PROCESS_LOOKUP_COMMANDS = new Set(['pgrep', 'pidof', 'ps', 'tasklist']);
// Commands that tell which process holds a port, and those that stop it.
const PORT_LOOKUP_COMMANDS = new Set(['lsof', 'netstat', 'ss', 'get-nettcpconnection', 'get-netudpendpoint']);
const PORT_STOP_COMMANDS = new Set(['kill-port', 'kill-port-process']);
const PORT_OR_NAME_STOP_COMMANDS = new Set(['fkill', 'fkill-cli']);
// The filters that pick a bash ps or tasklist listing's lines by name: ps -W | grep node, tasklist | findstr node.
const PROCESS_FILTER_COMMANDS = new Set(['grep', 'egrep', 'fgrep', 'rg', 'awk', 'gawk', 'sed', 'findstr', 'select-string',
  'sls', 'where-object', '?', 'where']);
// Get-CimInstance and Get-WmiObject list processes, by name or command line, with the Win32_Process class.
const CIM_QUERY_COMMANDS = new Set(['get-ciminstance', 'gcim', 'get-wmiobject', 'gwmi']);
const PROCESS_CLASS = /win32_process\b/i;
// The .NET calls that list processes by name or all of them: [Diagnostics.Process]::GetProcessesByName('node').
const PROCESS_LIST_CALL = /::getprocesses(?:byname)?\s*\(/i;
// The lookups inside a quoted substitution such as kill "$(pgrep node)".
const PROCESS_LOOKUP_TEXT = /(^|[\s;&|(`])(pgrep|pidof|ps|tasklist|get-process|gps)(?=[\s;&|)`]|$)|::getprocesses(?:byname)?\s*\(|win32_process\b/i;
// The .Kill() method of a process object ((Get-Process node).Kill()) and .Terminate() of a WMI one.
const KILL_METHOD = /\.(?:kill|terminate)\(/i;
// (without its ( after a } or an item, where the lexer splits it off: (Get-Process).Where{ ... }.Kill())
const KILL_MEMBER = /\.(?:kill|terminate)$/i;
// Invoke-CimMethod -MethodName Terminate and Invoke-WmiMethod -Name Terminate end the processes they are given.
const CIM_METHOD_COMMANDS = new Set(['invoke-cimmethod', 'icim', 'invoke-wmimethod', 'iwmi']);
// wmic process where <filter> delete (or call terminate) ends what the filter picks; only processid=<n> is one PID.
const WMIC_STOP = /(?:^|\s)(?:delete|call\s+terminate)(?:\s|$)/i;
const WMIC_PID_FILTER = /^where\s+["'(]*\s*processid\s*=\s*\d+\s*["')]*\s+(?:delete|call\s+terminate)\b/i;
const TASKKILL_NAME_FLAGS = new Set(['/im', '//im', '-im']);
// taskkill /PID <n> stops one exact process.
const TASKKILL_PID_FLAGS = new Set(['/pid', '//pid', '-pid']);
// taskkill /FI "<filter>" picks by name, window title, user and so on; only "PID eq <n>" is one exact PID.
const TASKKILL_FILTER_FLAGS = new Set(['/fi', '//fi', '-fi']);
const TASKKILL_PID_FILTER = /^pid\s+eq\s+\d+$/i;
// bash kill: -s and -n take the signal
const KILL_VALUE_FLAGS = new Set(['-s', '-n']);
const BARE_REPO_ENTRIES = ['HEAD', 'objects', 'refs'];
// Folders that hold global config or programs: a shell write outside temp never goes there (isProtectedFolder).
const PROTECTED_FOLDER_VARIABLES = ['APPDATA', 'LOCALAPPDATA', 'ProgramData', 'ProgramFiles', 'ProgramFiles(x86)', 'SystemRoot'];
// Stop-Process switches: they take no value, so the word after one is a target.
const POWERSHELL_STOP_SWITCHES = ['-force', '-passthru', '-whatif', '-confirm', '-verbose', '-debug'];
// a PID, a comma list of PIDs, a variable ($pid, $process.Id) or a bash job spec (%1)
const PROCESS_ID = /^\d+(?:,\d+)*,?$|^[$%]/;
// Only numeric PIDs (a comma list included): a kill whose targets are all numbers is a literal, safe kill.
const NUMERIC_PIDS = /^\d+(?:,\d+)*,?$/;
// ForEach-Object (and its % and foreach aliases): `Get-Process node | % Kill` calls .Kill() on each process.
const FOREACH_COMMANDS = new Set(['foreach-object', 'foreach', '%']);
const MEMBER_NAME_PARAMETER = /^-mem[a-z]*(?::(.+))?$/i;
// The PowerShell commands that run a script block for each item of the pipe.
const ITEM_BLOCK_COMMANDS = new Set([...FOREACH_COMMANDS, 'where-object', 'where', '?']);
// A word only known at run time: a variable or a bash $( ) kept in its word, a PowerShell array @( ), splat @name or
// hashtable @{ } (git @{a='stash'}.a runs git stash).
// (an npm package @scope/name is a name)
const COMPUTED_WORD = /^(\$|@(?![\w.-]+\/[\w.-])[\w({]|`)/;
// PowerShell's splat of a variable as a whole word: @params
const POWERSHELL_SPLAT = /^@([A-Za-z_]\w*)$/;
// a variable or $( ) inside a word ("pu$('sh')", pu$x): a policy word holding one is computed too
const EMBEDDED_EXPANSION = /\$[\w{(]/;
// cmd's variables %NAME% (and %NAME:~0,3%) and, with delayed expansion, !NAME!: at the start of a word and inside one
const CMD_COMPUTED_WORD = /^(?:%[A-Za-z_][^%\s]*%|![A-Za-z_][^!\s]*!)/;
const CMD_EMBEDDED_EXPANSION = /%[A-Za-z_][^%\s]*%|![A-Za-z_][^!\s]*!/;
// $@, $*, ${a[@]} and ${a[*]}: a list of words of unknown length (the command name and as many words as it holds)
const WORD_LIST_EXPANSION = /\$(?:[@*]|\{[^}]*\[[@*]\]\})/;
// The word that stands for what xargs reads from an input the hook cannot see.
const XARGS_INPUT_WORD = '$(xargs input)';
// A PowerShell $( ) or ( ) right after a command's last word is that command's next word.
const GROUP_OPENERS = new Set(['$(', '(', '@(']);
// Variables of the system and the shell itself that the hook leaves as written in a command's words (the path checks
// read them): they are no text a command of the same line computed.
const READABLE_VARIABLES = new Set(['home', 'userprofile', 'temp', 'tmp', 'tmpdir', 'pwd', 'oldpwd', 'user', 'username',
  'path', 'shell', 'hostname', 'computername', 'appdata', 'localappdata', 'programdata', 'programfiles', 'systemroot',
  'windir', 'os', 'random', 'seconds', 'lineno', 'ppid', 'bashpid', 'uid', 'euid', '$', '?', '!', '#', 'true', 'false',
  'null', 'pshome', 'psscriptroot', 'homedrive', 'homepath']);
const DEFAULT_IFS = ' \t\n';
// What secretUseIndexes reads (see "A secret file a program only uses").
const ENV_FILE_RUNNERS = new Set(['node', 'bun', 'tsx']);
const SCRIPT_ENV_FILE_FLAG = /^--env-file(?:-if-exists)?(?:=(.*))?$/s;
const SCRIPT_CODE_FLAG = /^(-[A-Za-z]*[ceip]|--eval|--print|--interactive)(=|$)/;
// code that runs beside the script file: the runner's options from a variable, or a data: module
const CODE_BESIDE_SCRIPT = /\b(NODE_OPTIONS|BUN_OPTIONS)\b|data:[a-z]+\//i;
const SCRIPT_FILE = /\.(?:[cm]?[jt]sx?|py|rb|pl|php)$/i;
const ENV_FILE_NAME = /(^|[\\/])[\w.-]*\.env([-_][\w-]+)?(\.[\w-]+)*$/i;
const DOCKER_GLOBAL_VALUE_FLAGS = ['-H', '--host', '-c', '--context', '-l', '--log-level', '--config'];
const DOCKER_RUN_VALUE_FLAG = /^(--(env|volume|publish|name|network|net|workdir|user|entrypoint|label|label-file|memory|memory-swap|cpus|cpu-shares|platform|mount|hostname|restart|pull|add-host|device|dns|ip|shm-size|tmpfs|ulimit|cap-add|cap-drop|security-opt|gpus|log-driver|log-opt|expose|link|attach|pid|ipc|userns|cidfile|runtime|isolation|group-add|health-cmd|stop-signal|stop-timeout|network-alias|volumes-from)|-[A-Za-z]*[aehlmpuvw])$/;
const COMPOSE_VALUE_FLAGS = new Set(['-f', '--file', '-p', '--project-name', '--profile', '--project-directory', '--ansi',
  '--progress', '--parallel']);
const COMPOSE_RUN_SUBCOMMANDS = new Set(['up', 'run', 'build']);
const SSH_VALUE_FLAG = /^-[46AaCfGgKkMNnqsTtVvXxYy]*([BbcDEeFIiJLlmOoPpQRSWw])(.*)$/s;
const ENVIRONMENT_SHOWERS = new Set(['env', 'printenv', 'set', 'export', 'declare', 'typeset', 'compgen', 'cat', 'echo',
  'printf', 'xargs', 'awk', 'gawk', 'eval', 'ash', 'fish', 'busybox']);
// workflow.mjs's warnings that leave secret_use unsure, and its time limit (a node start on a busy PC takes seconds)
const UNREAD_SETTINGS = /^workflow: (ignoring (unreadable |secret_use |.*\(not a JSON object\))|project file not read)/m;
const WORKFLOW_TIMEOUT_MS = 4000;
// What checkGitHooksUnset reads: the config scopes, the words that point git at another repo or file, a cd to a folder
// only the run knows, and the hooks git runs.
const GIT_CONFIG_SCOPES = new Set(['--local', '--global', '--system', '--worktree']);
const GIT_OTHER_REPO_WORD = /^(--git-dir|--work-tree|--file|--blob|--config-env|-f|GIT_(DIR|WORK_TREE|CONFIG\w*)=)/;
const COMPUTED_FOLDER_CHANGE = /(^|[\s;&|({])(cd|chdir|pushd|sl|set-location|push-location)\s[^;&|\n]*[$`(%]/i;
const GIT_HOOK_NAMES = ['applypatch-msg', 'pre-applypatch', 'post-applypatch', 'pre-commit', 'pre-merge-commit',
  'prepare-commit-msg', 'commit-msg', 'post-commit', 'pre-rebase', 'post-checkout', 'post-merge', 'pre-push', 'pre-receive',
  'update', 'proc-receive', 'post-receive', 'post-update', 'reference-transaction', 'push-to-checkout', 'pre-auto-gc',
  'post-rewrite', 'sendemail-validate', 'fsmonitor-watchman', 'post-index-change'];
const GIT_HOOKS_TIMEOUT_MS = 2000;
// The words isSureDryRun reads: another spelling around --dry-run, git push's program, force, delete and value flags,
// its short dry-run flag (alone or in a group of flags that force nothing), and a value that turns npm's flag off.
const OTHER_DRY_RUN_WORD = /^-+(no-)?d/i;
const GIT_PUSH_PROGRAM_FLAG = /^--(rec|ex)/;
const GIT_PUSH_FORCE_WORD = /^(-[A-Za-z0-9]*[fd]|--(fo|mi|de|pru)|[+:])/;
const GIT_PUSH_VALUE_FLAG = /^(-[A-Za-z0-9]*o|--(pu|rep|rec|ex)[a-z-]*)$/;
const GIT_PUSH_SHORT_DRY_RUN = /^-[nqvu46]*n[nqvu46]*$/;
const FALSE_WORD = /^(false|null|0)$/i;
// A word that starts with a folder variable of the system or the shell ($HOME/src, $env:TEMP\x, "${PWD}"): env: and
// braces, then / or \ or the word's end (isFolderPath).
const FOLDER_VARIABLES = ['HOME', 'USERPROFILE', 'TEMP', 'TMP', 'PWD', 'PSScriptRoot', 'LOCALAPPDATA', 'APPDATA'];
const FOLDER_NAMES = `(env:)?(${FOLDER_VARIABLES.join('|')})`;
const FOLDER_VARIABLE_PATH = new RegExp(`^\\$(?:\\{${FOLDER_NAMES}\\}|${FOLDER_NAMES})(?=$|[\\\\/])`, 'i');
const DEFAULT_IFS_SPLIT = /[ \t\n]+/;
// node flags that take the next word as their value (NODE_CODE_FLAGS run code instead of a script)
const NODE_VALUE_FLAGS = new Set(['-r', '--require', '--import', '--loader', '--experimental-loader', '--env-file', '-C',
  '--conditions', '--input-type', '--title', '--disable-warning', '--env-file-if-exists', '--unhandled-rejections']);
// The flags of node and ruby that load the module their value names, and those with the value glued on
const LOAD_FLAG = /^(?:-r|--require|--import)$/;
const LOAD_FLAG_WITH_VALUE = /^--(?:require|import)=/;
// IFS=: a pattern that matches nothing
const NO_SPLIT = /(?!)/;
// the operators before a statement that still run it whatever came before (a group closing, ;, a new line), and the
// first operator after one that runs it in a pipe or in the background
const SURE_RUN_OPERATORS = new Set([';', '\n', ')', '}']);
const RUNS_APART_OPERATORS = new Set(['|', '|&', '&']);
// PowerShell commands that set variables by name
const POWERSHELL_VARIABLE_COMMANDS = new Set(['set-variable', 'sv', 'new-variable', 'nv', 'clear-variable', 'clv',
  'remove-variable', 'rv', 'get-variable', 'gv']);
// the variable: drive, [ref], the PSVariable API and .Value = (on what Get-Variable returns) set PowerShell variables
// too
const POWERSHELL_VARIABLE_WRITE = /variable:|\[ref\]|psvariable|\.value\s*=(?!=)/i;
// $h = $HOME: the home folder, as an unquoted ~ stands for it
const POWERSHELL_HOME_VARIABLE = /^\$(?:home|env:userprofile|env:home)$/i;
// a $( ) whose only command prints shell set-up (eval "$(ssh-agent -s)", eval $(opam env)): eval runs that set-up
// (one line: a line break would start another command)
// (a bare ssh-agent prints the set-up for the shell it runs in)
const ENV_SETUP_BODY = /^(?:ssh-agent(?:\.exe)?(?:[ \t]+-[sc])?|(?:mise[ \t]+(?:activate|env)|direnv[ \t]+(?:hook|export)|fnm[ \t]+env|opam[ \t]+env|brew[ \t]+shellenv)(?:[ \t]+[\w.=-]+)*)$/;
// a line that defines a function or alias named like one of those tools runs its own text instead (PowerShell too:
// function Mise { }, Set-Alias mise x, ${function:mise} = { })
const ENV_SETUP_TOOL_DEFINITION = /(?:^|[^\w.-])(?:ssh-agent|mise|direnv|fnm|opam|brew)(?:\.exe)?\s*\(\s*\)|\b(?:function|alias|set-alias|new-alias|sal|nal)\s+(?:-name\s+)?['"]?(?:ssh-agent|mise|direnv|fnm|opam|brew)(?![\w.-])|function:(?:ssh-agent|mise|direnv|fnm|opam|brew)(?![\w.-])/i;
// mise activate pwsh, fnm env --shell powershell: the word that makes a set-up tool print PowerShell
const POWERSHELL_SHELL_WORDS = new Set(['pwsh', 'powershell']);
// The most values of for-loop variables one word or command text is checked with, one by one.
const MAX_LOOP_VALUES = 16;
// The most ways to put the values of a word's variables together that are all checked (context.candidates); above it a
// sample with each value in it is (combinedTexts, uniqueCandidates).
const MAX_CANDIDATE_TEXTS = 256;
// The most texts of one word or variable after that; above it a command that takes the word is refused.
const MAX_SAMPLED_TEXTS = 1024;
// where a text of such a sample is cut into parts
const CANDIDATE_PART_SEPARATORS = /[\s,:=@<>"'();&|]+/;
// a word (or a variable) with more texts than that
const TOO_MANY_CANDIDATES = Symbol('too many candidate texts');
// The words a bash block starts and ends with, at the head of a statement (openCandidateBlocks)
const BLOCK_OPENING_WORDS = new Set(['if', 'while', 'until', 'for', 'select', 'case']);
const BLOCK_CLOSING_WORDS = new Set(['fi', 'done', 'esac']);
const BLOCK_INNER_WORDS = new Set(['then', 'do', '!', 'time', 'builtin']);
// bash commands that set variables from NAME=value arguments, and those that set them from input or a list
const DECLARE_COMMANDS = new Set(['export', 'declare', 'typeset', 'local', 'readonly']);
const VARIABLE_READ_COMMANDS = new Set(['read', 'mapfile', 'readarray']);
const ALIAS_COMMANDS = new Set(['set-alias', 'sal', 'new-alias', 'nal']);
// Set-Alias/New-Alias parameters other than -Value that take a value
const ALIAS_VALUE_PARAMETERS = ['-name', '-description', '-option', '-scope'];
const DOTNET_STATIC_DELETE = /\[\s*(system\.)?io\.(file|directory|fileinfo|directoryinfo)\s*\]\s*::\s*delete\s*\(/i;
const DOTNET_DELETE_METHOD = /\.delete\s*\(/i;
// (gci *.log).ForEach('Delete') calls the method on each item: the call as the masked text shows it, and with its text
const FOREACH_METHOD_CALL = /\.foreach\s*\(/gi;
const FOREACH_DELETE_ARGUMENT = /^\s*['"]delete['"]\s*[,)]/i;
// [Environment]::SetEnvironmentVariable(<name>, <value>, 'User'): kept for the user or the PC; without the third argument,
// or with Process, it is gone with the shell
const SET_ENVIRONMENT_CALL = /\[\s*(?:system\.)?environment\s*\]\s*::\s*setenvironmentvariable\s*\(/gi;
const LASTING_ENVIRONMENT_TARGET = /,\s*(?:['"]?|\[(?:system\.)?environmentvariabletarget\]::)(?:user|machine)['"]?\s*$/i;
// [Diagnostics.Process]::Start(<file>, <arguments>) and [scriptblock]::Create(<text>) as the lexer leaves them in a
// word (quotes and the closing parenthesis gone); group 1 is the text after the opening parenthesis.
const DOTNET_RUN_CALL = /^\[\s*(?:system\.)?(?:diagnostics\.process|scriptblock|management\.automation\.scriptblock)\s*\]::(?:start|create)\((.*)$/i;
// $ExecutionContext.InvokeCommand.InvokeScript(<text>) and .NewScriptBlock(<text>) run or build a script from text.
const DOTNET_SCRIPT_CALL = /\.(?:invokescript|newscriptblock)\((.*)$/i;
// A PowerShell call operator (& or .) before a variable, $( ) or ( ), read on the text with quoted parts blanked;
// group 2 is the operator, group 3 the start of the target.
const COMPUTED_CALL = /(^|[\s;|{(])([&.])[ \t]*(\$\(|\(|\$)/g;
// $g, ${g}, $env:TOOL, $tool.Path
const POWERSHELL_VARIABLE = /^\$(\{[^}]*\}|[\w:]+)(\.\w+)*/;
const STATEMENT_END = /[;|\n})]|&&/;
// Commands that read a file's contents: kill $(cat x.pid) and Stop-Process -Id (Get-Content x.pid) read a PID file.
const FILE_READ_COMMANDS = new Set(['cat', 'get-content', 'gc', 'type', 'more']);
// The PowerShell cmdlets (and their aliases) whose -Exclude leaves files out; a native program gets -Exclude as a word.
const EXCLUDE_COMMANDS = new Set(['get-content', 'gc', 'cat', 'type', 'copy-item', 'copy', 'cp', 'cpi', 'move-item', 'move',
  'mv', 'mi', 'get-childitem', 'gci', 'dir', 'ls', 'remove-item', 'rm', 'del', 'ri', 'erase', 'rd', 'rmdir', 'get-item', 'gi',
  'clear-content', 'clc', 'set-content', 'sc', 'add-content', 'ac', 'clear-item', 'cli', 'set-item', 'si', 'invoke-item', 'ii',
  'get-itemproperty', 'gp', 'test-path']);
const SUBSTITUTION_TEXT = /\$\(|`/;

// The watch flag as a whole argument word, quoted or not (--watch=false stays allowed, as below).
const WATCH_WORD = /^--watch(all|-path)?$|^--watch(all|-path)?=(?!false$)/i;
// --headed, --ui and --ui=<value> open a test runner's browser or UI
const INTERACTIVE_TEST_FLAG = /^--(headed|ui)(=|$)/;
// Commands whose arguments are search patterns, text or messages: a quoted "--watch" there is no watch mode.
const TEXT_ARGUMENT_COMMANDS = new Set(['rg', 'grep', 'egrep', 'fgrep', 'git', 'echo', 'printf', 'sed', 'awk', 'gawk',
  'ast-grep', 'sg', 'fd', 'write-output', 'write-host']);
// Programs that run words of their arguments as a command: flock <file> <command>. docker, podman and kubectl do so
// after exec or run.
const ARGUMENT_RUNNERS = new Set(['flock', 'parallel', 'watch', 'cross-env', 'ssh', 'setsid', 'ionice', 'taskset', 'chroot',
  'strace', 'systemd-run', 'doas', 'gsudo']);
const CONTAINER_COMMANDS = new Set(['docker', 'podman', 'kubectl']);
// Programs that hand a command to another host or a container, for checkRemoteCommands: after the host (ssh), or after
// `verbs` and an image, container, service or pod. `valueFlags`: their short flags that take a value; `switches`: the
// usual long flags that take none (any other long flag may take the next word or not: both readings count).
// `endsFlags`: the command follows a -- (kubectl exec pod -c app -- ls).
const shortFlags = letters => new Set([...letters].map(letter => `-${letter}`));
const CONTAINER_RUNNER = {
  verbs: new Set(['run', 'exec']),
  valueFlags: shortFlags('acehlmpuvw'),
  switches: new Set(['--rm', '--init', '--interactive', '--tty', '--detach', '--privileged', '--read-only', '--quiet',
    '--build', '--no-deps', '--no-TTY', '--service-ports', '--quiet-pull', '--remove-orphans', '--publish-all']),
};
const REMOTE_RUNNERS = new Map([
  ['ssh', { valueFlags: shortFlags('BbcDEeFIiJLlmOoPpQRSWw'), switches: new Set() }],
  ['docker', CONTAINER_RUNNER],
  ['docker-compose', CONTAINER_RUNNER],
  ['podman', CONTAINER_RUNNER],
  ['kubectl', { verbs: new Set(['run', 'exec']), valueFlags: shortFlags('cfns'), switches: new Set(['--stdin', '--tty', '--quiet', '--rm']),
    endsFlags: true }],
]);
// The first program words between docker and its run or exec: docker compose exec, docker container run
const RUNNER_GROUPS = new Set(['compose', 'container']);
// find's flags that run the command after them
const FIND_RUN_FLAG = /^-(?:exec|ok)(?:dir)?$/;
// Searches whose first positional (or -e value) is a pattern, not a path (checkForeignRoots).
const SEARCH_COMMANDS = new Set(['rg', 'grep', 'egrep', 'fgrep']);
// rg modes without a pattern: every positional is a path.
const SEARCH_WITHOUT_PATTERN = new Set(['--files', '--type-list']);
// Flags whose value is text (a message, a search, a title, a code pattern), never a path: the value word follows, or
// is glued on (-mtext, --grep=text). git also takes -m as the last letter of a group (-am "text").
const TEXT_VALUE_FLAGS = new Map([
  ['git', { separate: new Set(['-m', '--message', '--grep', '-S', '-G', '--author', '--committer', '--trailer']),
    glued: /^(?:-[a-z]*m.|--message=|--grep=|-S.|-G.|--author=|--committer=|--trailer=)/, group: /^-[^-mFCctSu]*m$/ }],
  ['gh', { separate: new Set(['-t', '--title', '-b', '--body', '--subject', '-n', '--notes', '-S', '--search']),
    glued: /^(?:--title=|--body=|--subject=|--notes=|--search=)/ }],
  ['ast-grep', { separate: new Set(['-p', '--pattern', '-r', '--rewrite']), glued: /^(?:--pattern=|--rewrite=)/ }],
  ['sg', { separate: new Set(['-p', '--pattern', '-r', '--rewrite']), glued: /^(?:--pattern=|--rewrite=)/ }],
]);
// PowerShell commands that write the text they are given, and the parameter that takes it
const CONTENT_VALUE_PARAMS = new Map([['set-content', '-value'], ['add-content', '-value'], ['out-file', '-inputobject']]);
// their parameters that take no value
const CONTENT_SWITCHES = ['-force', '-nonewline', '-passthru', '-whatif', '-confirm', '-asbytestream', '-noclobber', '-append',
  '-verbose', '-debug'];
// Programs that run a heredoc or here-string as code: its text is searched for another client's folders.
const CODE_INTERPRETERS = new Set(['node', 'python', 'python3', 'py', 'deno', 'bun', 'ruby', 'perl', 'php', 'pwsh',
  'powershell', 'tsx', 'ts-node']);
// Commands that change the working directory, and those that run in the folder of their -C value.
const DIRECTORY_COMMANDS = new Set(['cd', 'chdir', 'set-location', 'sl', 'pushd', 'push-location']);
const DIRECTORY_FLAG_COMMANDS = new Set(['git', 'tar', 'make']);
// The links that start a command inside an unquoted $( ) or <( ) group.
const SUBSTITUTION_OPENERS = new Set(['$(', '<(']);
// The links between the commands of one PowerShell expression split at its parentheses, and the longest text such a
// chain is followed for (a path expression is short; a long chain is a script).
const GROUP_LINKS = new Set(['(', ')']);
const MAX_CONCATENATION = 4096;
// How much of a word naming another client's folder the refusal quotes (a code string can be long).
const FOREIGN_WORD_SHOWN = 120;
// git flags whose value is the next word (a message, file, author, ...): -m "-n is blocked" is no -n.
const GIT_MESSAGE_VALUE_FLAGS = new Set(['-m', '--message', '-F', '--file', '-C', '-c', '--reuse-message',
  '--reedit-message', '--author', '--date', '--template', '-t', '--fixup', '--squash', '--trailer', '--cleanup']);

// "Anywhere" rules: tested on the command text with quoted parts blanked out. Get-ChildItem -Recurse, Select-String,
// --no-verify, dotnet watch and the interactive test UI are checked per command (checkCommand), so a search
// pattern, an echo or a name such as sls-app stays text; so is tail -f and Get-Content -Wait (checkFollowedFile).
const TAIL_FOLLOW_FLAG = /^(?:-(?!fo)[\da-eg-zA-EG-Z]*[fF][a-zA-Z]?\d*|--follow(?:=.*)?)$/;
const FILE_PRINTERS = new Set(['get-content', 'gc', 'cat', 'type']);
const FOLLOWED_CONTAINER_LOG = /\b(?:docker|podman|kubectl|docker-compose)\b[^\n;|&]*\slogs\b[^\n;|&]*\s(?:-[a-z]*f|--follow)(?![\w-]|=false)/;
const FOLLOWED_JOURNAL = /\bjournalctl\b[^\n;|&]*\s(?:-[a-z]*f[a-z]?|--follow)(?![\w-])/;
// following a log polls it until the call's timeout: one bounded read, or the run's own completion notice. A Monitor
// call (monitorAllowed) streams the lines it follows as events and is killed at its own timeout.
const FOLLOWED_LOG = { rule: 'following a log never ends and polls until the timeout', use: `tail -n 20 <log> once, or ${lib.client.waitHint}`,
  monitorAllowed: true };
const ANYWHERE_RULES = [
  { ...FOLLOWED_LOG, pattern: new RegExp([FOLLOWED_CONTAINER_LOG, FOLLOWED_JOURNAL].map(({ source }) => source).join('|'), 'i') },
];

// A wait loop (until/while … sleep, PowerShell while/do/for(;;) … Start-Sleep) started detached from the call outlives
// its caller when the text it waits for never comes (a run that never started, a deleted log). Checked on the raw
// command, so a loop inside bash -c '…' or a Start-Job { } block counts too. Each loop is judged by its own text and
// the statements that enclose it, found in single passes (a long command must not cost the hook its time budget).
// A for/foreach/ForEach-Object/% { } over a list (group 1 or 2) ends by itself: only a foreground one is refused (it
// polls all the same).
const WAIT_LOOP_START = /\b(?:until|while)\b|\bdo\s*\{|\bfor\s*\(\(?\s*;\s*;\s*\)\)?|\b(for(?:each(?:-object)?)?)\b|(?<![\w$%])(%)(?=\s*\{)/gi;
const WAIT_WORD = new RegExp(String.raw`\b(?:(?:start-)?sleep\b|${waitloop.PING_WAIT}|wait-event\b|${waitloop.TIMEOUT_WAIT})`, 'i');
// Where a statement starts, and the commands that wait: one copy in waitloop.js, shared with the sweep.
const STATEMENT_START = waitloop.STATEMENT_START;
const WAIT_STATEMENT = new RegExp(`${STATEMENT_START}(?:${waitloop.WAIT_COMMANDS})`, 'i');
// do and done as keywords start a statement (a path such as /tmp/x/done is no loop end)
// (here and below, the blanks after a start stop at a line break, a start itself: see waitloop.js)
const POSIX_LOOP_KEYWORD = /(?:^|[;&|\n])[^\S\n]*(do|done)\b/gi;
const POWERSHELL_CONDITION_OPENER = /^\s*\(/;
const POWERSHELL_BODY_OPENER = /^\s*\{/;
const POWERSHELL_TAIL_CONDITION = /^\s*(?:while|until)\s*\(/i;
const POWERSHELL_TAIL_SPAN = 64;
// how far back the ${ a # stands in is looked for
const EXPANSION_LOOK_BEHIND = 1024;
const MAX_WAIT_LOOPS = 64;
// for NAME in WORDS; do (bash), foreach ($x in LIST) { (PowerShell), 1..5 | ForEach-Object { (the range before the pipe)
const POSIX_FOR_LIST = /^\s+\w+\s+in\s+([^;\n]*?)\s*(?:;|\n)\s*do\b/i;
const POWERSHELL_FOREACH_LIST = /^\s*\(\s*\$\w+\s+in\s+([^()$]*?)\s*\)\s*\{/i;
const PIPED_RANGE = /(-?\d+\.\.-?\d+)\s*\|\s*$/;
const RANGE_ITEM = /^\{?(-?\d+)\.\.(-?\d+)\}?$/;
// one literal word of a list: a name, a number, a path, a quoted text without a substitution
const PLAIN_ITEM = /^(?:[\w.:/@%+=~-]+|'[^']*'|"[^"$`]*")$/;
const RETRY_EXIT = /\bbreak\b/i;
// ForEach-Object -Process { } and its other parameters before or between the script blocks
const FOREACH_OBJECT_WORD = /^(?:foreach-object|%)$/i;
const FOREACH_PARAMETER = /^\s+-(?:process|parallel|begin|end|throttlelimit|timeoutseconds|asjob)(?::?\s*\d+)?(?=[\s{])/i;
const FOREACH_NEXT_BLOCK = /^\s+-(?:process|begin|end)(?=\s*\{)/i;
// cmd: for /l %i in (1,1,100) do timeout /t 5
const CMD_FOR_HEADER = /^\s+(?:\/[a-z]\s+)?%%?\w+\s+in\s*\(/i;
const CMD_FOR_BODY_END = /[\n"']/;
// name() { ... } and function name { ... }: group 1 or 2 is the name, the match ends at the {
const SLEEP_FUNCTION_DEFINITION = /(?:^|[;&|\n({])[^\S\n]*(?:function\s+([\w-]+)\s*(?:\(\s*\))?|([\w-]+)\s*\(\s*\))\s*\{/gi;
const MAX_FUNCTIONS = 16;
const FOREGROUND_WAIT_RULE = 'a sleep-based wait loop or long sleep polls instead of waiting for the job';
// this client's way to wait for a job (client.json waitHint, from its phrases.json wait-hint slot)
const FOREGROUND_WAIT_USE = lib.client.waitHint;
// a loop also polls a log or a server: only a loop that names a request tool gets the curl advice
const LOOP_WAIT_USE = `${FOREGROUND_WAIT_USE}; read its log once with tail -n 20`;
const SERVER_WAIT_USE = '; wait for a server with one curl --retry 30 --retry-delay 2 --retry-connrefused';
const REQUEST_TOOL = /\b(?:curl|wget|invoke-webrequest|iwr)\b/i;
// Sleeps adding up to more than this, outside the background, are a wait too (sleep 119; tail log).
const MAX_FOREGROUND_SLEEP_SECONDS = 30;
// sleep 90, Start-Sleep -Seconds 90, Start-Sleep -Milliseconds 90000 (group 1 = the parameter), timeout /t 90 (group 4),
// ping -n 91 (group 5, one second per echo after the first), ping -t (group 6, never ends).
const SLEEP_STATEMENT = new RegExp(`${STATEMENT_START}(?:(?:start-)?sleep\\s+(?:-(s[a-z]*|m[a-z]*)\\s+)?(\\d+(?:\\.\\d+)?)([smhd]?)(?![\\w.])`
  + `|(?=${waitloop.TIMEOUT_WAIT})timeout(?:\\.exe)?\\s+(?:\\/+(?:t|nobreak)\\s+)*(\\d+)`
  + `|ping(?:\\.exe)?\\s+(?:[^;&|\\n]{0,200}?\\s)?-(?:n\\s+(\\d+)|(t)\\b))`, 'gi');
const SLEEP_BRACE_GROUP = new RegExp(`${STATEMENT_START}sleep\\s+[^;&|\\n]*\\{`, 'i');
const SLEEP_UNIT_SECONDS = { '': 1, s: 1, m: 60, h: 3600, d: 86400 };
// one operand of GNU sleep: a number (1.5, .5, 1e3, +900, 0x400) or inf/infinity, with an optional unit
const SLEEP_OPERAND = /^\+?(0x[0-9a-f]+|(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?|inf(?:inity)?)([smhd]?)$/i;
// [Threading.Thread]::Sleep(600000): the lexer keeps the call and its first argument in one word
const THREAD_SLEEP_CALL = new RegExp(`^${waitloop.THREAD_SLEEP_CALL_START}(.*)$`, 'i');
const PROCESS_START_INFO_NEW = /^\[\s*(?:system\.)?diagnostics\.processstartinfo\s*\]::new\((.*)$/i;
const PROCESS_START_INFO_TYPE = /^(?:system\.)?diagnostics\.processstartinfo$/i;
const MILLISECONDS_PER_SECOND = 1000;
// Detached: a job or process start in a statement that encloses the loop, or a lone & ending the loop's statement.
const DETACH_WORD = /\b(?:nohup|setsid|start-job|start-threadjob|start-process)\b/i;
// sticky: tried at one position of the text, without copying it
const REDIRECTION = /\d*(?:&>>?|[<>]+&?[\d-]*)/y;
// What bounds a loop: a timeout command in a statement that encloses it, or in the loop's own text a deadline or a
// counter compare (isBoundedByText).
const TIMEOUT_PREFIX = /(?:^|[\s(])timeout(?:\.exe)?\s+(?:--?\w[\w-]*(?:=\S+|\s+[A-Z]+\b|\s+\d[\w.]*)?\s+)*\d+(?:\.\d+)?[smhd]?\s/i;
const LOOP_DEADLINE = /get-date|stopwatch|\$deadline\b|\[datetime\]/i;
const COUNTER_COMPARE = /\s-(?:lt|le|gt|ge)\s+["']?[$\w]/gi;
const ARITHMETIC_COMPARE = /\(\(((?:[^()]|\([^()]*\))*)[<>]=?\s*[$\w]/gi;
// how far back the left side of a compare is looked for
const COMPARE_LOOK_BEHIND = 512;
// A while/until/for keyword starts a statement (git log --grep=while is text); the look-behind, taken before the
// keyword's leading blanks, is short.
const STATEMENT_START_BEFORE = /(?:[;&|\n({!'"`]|\b(?:do|then|else|time))\s*$/;
const STATEMENT_LOOK_BEHIND = 32;
// Shell block keywords at a statement start: an opener adds a level, fi/done/esac close one.
const BLOCK_KEYWORD = /(?:^|[;&|\n(]|\b(?:then|do|else|elif|time))[^\S\n]*(if|for|while|until|case|select|fi|done|esac)\b/gi;
// words that may stand before the keyword that opens a block ( do if x; ... )
const BLOCK_PREFIX_WORDS = new Set(['do', 'then', 'else', 'elif', 'time', '!']);
// Quotes are levels too: bash -c '…' and pwsh -Command "…" hold a nested script.
const GROUP_CLOSERS = { '(': ')', '{': '}', "'": "'", '"': '"' };
const STATEMENT_SEPARATORS = new Set([';', '\n', '|', '&']);

function isQuote(char) {
  return char === "'" || char === '"';
}

// Opening bracket index -> closing bracket index, quotes ignored.
function matchingBrackets(text) {
  const closers = new Map();
  const open = [];
  for (let index = 0; index < text.length; index++) {
    const char = text[index];
    if (char === '(' || char === '{') open.push(index);
    else if ((char === ')' || char === '}') && open.length > 0) closers.set(open.pop(), index);
  }
  return closers;
}

// Whether the character at `index` opens a group inside the group closed by `closer`: no quote opens inside a quote,
// and inside double quotes only $( and ${ open a bracket ("(" is text).
function opensGroup(text, index, closer) {
  const char = text[index];
  if (!GROUP_CLOSERS[char]) return false;
  if (isQuote(char)) return !isQuote(closer);
  return closer !== '"' || text[index - 1] === '$';
}

// A # that opens a comment: at the start, or after white space, a separator or an opening bracket ($#, ${#x} and
// ${line%% #*} are no comments).
function startsComment(text, index) {
  return text[index] === '#' && (index === 0 || /[\s;&|(]/.test(text[index - 1])) && !insideExpansion(text, index);
}

// True when `index` stands in a ${ } that opens before it on its line; only the last characters are looked at.
function insideExpansion(text, index) {
  let depth = 0;
  for (let at = index - 1; at > 0 && at > index - EXPANSION_LOOK_BEHIND && text[at] !== '\n'; at--) {
    if (text[at] === '}') depth++;
    if (text[at] !== '{') continue;
    if (depth > 0) depth--;
    else if (text[at - 1] === '$') return opensParameterExpansion(text, at - 1) && closesOnLine(text, index, '}');
  }
  return false;
}

// The index of the line break that ends the line holding `index`, or the text's length.
function lineEnd(text, index) {
  const lineBreak = text.indexOf('\n', index);
  return lineBreak === -1 ? text.length : lineBreak;
}

function startsStatement(text, index) {
  let position = index;
  while (position > 0 && (text[position - 1] === ' ' || text[position - 1] === '\t')) position--;
  if (position === 0) return true;
  return STATEMENT_START_BEFORE.test(text.slice(Math.max(0, position - STATEMENT_LOOK_BEHIND), position));
}

// The index after the first fi/done/esac from `from` on that closes a block opened before `from` (the loop sits in
// that block, which a & after it may send to the background), or -1 when none does.
function enclosingBlockEnd(text, from) {
  let depth = 0;
  BLOCK_KEYWORD.lastIndex = from;
  for (let match = BLOCK_KEYWORD.exec(text); match; match = BLOCK_KEYWORD.exec(text)) {
    depth += BLOCK_CLOSING_WORDS.has(match[1].toLowerCase()) ? -1 : 1;
    if (depth < 0) return match.index + match[0].length;
  }
  return -1;
}

// For each loop start: `statements`, the text of every statement that encloses it, outermost first, each from its
// start to the bracket or quote that opens the next level (the last one ends at the loop); `closers`, the closing
// characters of the groups it sits in, innermost last. A loop start inside a comment gets no entry.
function enclosingStatements(text, loopStarts) {
  const wanted = new Set(loopStarts);
  const found = new Map();
  const levels = [];
  let statementStart = 0;
  for (let index = 0; index < text.length; index++) {
    if (wanted.has(index)) {
      const statements = [...levels.map(level => text.slice(level.statementStart, level.openedAt)), text.slice(statementStart, index)];
      found.set(index, { statements, closers: levels.map(level => level.closer) });
    }
    const char = text[index];
    const top = levels[levels.length - 1];
    // a comment's apostrophe opens no quote
    if (startsComment(text, index) && !isQuote(top?.closer)) index = lineEnd(text, index) - 1;
    // a backslash-escaped quote inside double quotes stays text
    else if (char === '\\' && top?.closer === '"' && isQuote(text[index + 1])) index++;
    else if (top && char === top.closer) statementStart = levels.pop().statementStart;
    else if (STATEMENT_SEPARATORS.has(char)) statementStart = index + 1;
    else if (opensGroup(text, index, top?.closer)) {
      levels.push({ statementStart, openedAt: index, closer: GROUP_CLOSERS[char] });
      statementStart = index + 1;
    }
  }
  return found;
}

// The end of a POSIX loop: the done that closes the first do from `from` on, nested loops counted; -1 when there is
// none (prose with "while" in it).
function posixLoopEnd(text, from) {
  let depth = 0;
  POSIX_LOOP_KEYWORD.lastIndex = from;
  for (let match = POSIX_LOOP_KEYWORD.exec(text); match; match = POSIX_LOOP_KEYWORD.exec(text)) {
    depth += match[1].toLowerCase() === 'do' ? 1 : -1;
    if (depth <= 0) return depth === 0 ? match.index + match[0].length : -1;
  }
  return -1;
}

// The group closer that matches the opener a pattern ends with, right after `from`; undefined when there is none.
function closerAfter(text, from, pattern, closers) {
  const opener = pattern.exec(text.slice(from, from + POWERSHELL_TAIL_SPAN));
  return opener ? closers.get(from + opener[0].length - 1) : undefined;
}

// do { } while/until ( ): ends at the condition's ); -1 for a bash do { …; } group, which is no loop.
function doLoopEnd(text, start, closers) {
  const bodyEnd = closers.get(start.matchEnd - 1);
  if (bodyEnd === undefined) return -1;
  const conditionEnd = closerAfter(text, bodyEnd + 1, POWERSHELL_TAIL_CONDITION, closers);
  return conditionEnd === undefined ? -1 : conditionEnd + 1;
}

// The end of the loop at `start`, or -1 when the text there is no loop: while/until/for with a ( ) condition and a
// { } body is a PowerShell loop ending at the body's }, anything else a POSIX loop ending at its done.
function waitLoopEnd(text, start, closers) {
  if (start.opensBlock) return doLoopEnd(text, start, closers);
  if (!startsStatement(text, start.index)) return -1;
  const cmdEnd = cmdForEnd(text, start, closers);
  if (cmdEnd !== -1) return cmdEnd;
  let conditionEnd = start.matchEnd;
  const forEachObject = FOREACH_OBJECT_WORD.test(text.slice(start.index, start.matchEnd));
  if (forEachObject) conditionEnd += forEachParametersLength(text, conditionEnd);
  if (POWERSHELL_CONDITION_OPENER.test(text.slice(conditionEnd, conditionEnd + POWERSHELL_TAIL_SPAN))) {
    const close = closerAfter(text, conditionEnd, POWERSHELL_CONDITION_OPENER, closers);
    if (close === undefined) return -1;
    conditionEnd = close + 1;
  }
  if (!POWERSHELL_BODY_OPENER.test(text.slice(conditionEnd, conditionEnd + POWERSHELL_TAIL_SPAN))) return posixLoopEnd(text, start.matchEnd);
  const bodyEnd = closerAfter(text, conditionEnd, POWERSHELL_BODY_OPENER, closers);
  if (bodyEnd === undefined) return -1;
  return forEachObject ? forEachLastBlockEnd(text, bodyEnd, closers) + 1 : bodyEnd + 1;
}

// The length of the parameters (-Process, -ThrottleLimit 4) between ForEach-Object and its first script block.
function forEachParametersLength(text, from) {
  let length = 0;
  for (let found = FOREACH_PARAMETER.exec(text.slice(from, from + POWERSHELL_TAIL_SPAN)); found;
    found = FOREACH_PARAMETER.exec(text.slice(from + length, from + length + POWERSHELL_TAIL_SPAN))) {
    length += found[0].length;
  }
  return length;
}

// ForEach-Object -Begin { } -Process { } -End { }: the closing bracket of the last script block that follows
// the one closed at `bodyEnd`.
function forEachLastBlockEnd(text, bodyEnd, closers) {
  let end = bodyEnd;
  for (let next = FOREACH_NEXT_BLOCK.exec(text.slice(end + 1, end + 1 + POWERSHELL_TAIL_SPAN)); next;
    next = FOREACH_NEXT_BLOCK.exec(text.slice(end + 1, end + 1 + POWERSHELL_TAIL_SPAN))) {
    const blockEnd = closers.get(text.indexOf('{', end + 1 + next[0].length));
    if (blockEnd === undefined) return end;
    end = blockEnd;
  }
  return end;
}

// cmd's for [/l] %i in (list) do <statement>: the statement runs to the end of the line or of the quote around it;
// -1 when the text is no such loop.
function cmdForEnd(text, start, closers) {
  const header = CMD_FOR_HEADER.exec(text.slice(start.matchEnd, start.matchEnd + POWERSHELL_TAIL_SPAN));
  if (!header) return -1;
  const listEnd = closers.get(start.matchEnd + header[0].length - 1);
  if (listEnd === undefined || !/^\s*do\b/i.test(text.slice(listEnd + 1, listEnd + 1 + POWERSHELL_TAIL_SPAN))) return -1;
  const bodyEnd = text.slice(listEnd + 1).search(CMD_FOR_BODY_END);
  return bodyEnd === -1 ? text.length : listEnd + 1 + bodyEnd;
}

// The index after a group of the scan's own that is open (closer innermost last), stepping over a \" in double
// quotes and opening the groups inside it.
function stepInsideGroup(text, index, open) {
  const char = text[index];
  const closer = open[open.length - 1];
  if (char === '\\' && closer === '"') return index + 1;
  if (char === closer) open.pop();
  else if (opensGroup(text, index, closer)) open.push(GROUP_CLOSERS[char]);
  return index;
}

// The length of a redirection (2>&1, &>, >>, <) at `index`, else 0; a digit counts only where a run of digits
// starts, so a long number is read once.
function redirectionLength(text, index) {
  const char = text[index];
  const opens = /[<>&]/.test(char) || (/\d/.test(char) && !/\d/.test(text[index - 1] || ''));
  if (!opens) return 0;
  REDIRECTION.lastIndex = index;
  const redirection = REDIRECTION.exec(text);
  return redirection ? redirection[0].length : 0;
}

// Whether the loop's statement, from the loop's end on, ends with a lone & (not &&, |&, &> or >&). It steps over
// && and || chains, pipes, redirections, comments, words and groups of its own, and goes on past a ) } or quote that
// closes a group holding the loop (`outer`, innermost last), so { …; done; } & and bash -c '…' & count. After a ; or
// line break inside such a group the loop's statement is over: the group's other statements are skipped up to its
// closer, and the statement the group belongs to goes on.
function endsDetached(text, end, outer) {
  const open = [];
  const enclosing = [...outer];
  let skippingSiblings = false;
  for (let index = end; index < text.length; index++) {
    const char = text[index];
    if (open.length > 0) {
      index = stepInsideGroup(text, index, open);
      continue;
    }
    if (startsComment(text, index)) {
      index = lineEnd(text, index) - 1;
      continue;
    }
    if (char === enclosing[enclosing.length - 1]) {
      enclosing.pop();
      skippingSiblings = false;
      continue;
    }
    // at the scan's own level any quote opens a group, even inside an enclosing quote of the other kind
    if (isQuote(char) || opensGroup(text, index, enclosing[enclosing.length - 1])) {
      open.push(GROUP_CLOSERS[char]);
      continue;
    }
    if (skippingSiblings) continue;
    const redirection = redirectionLength(text, index);
    if (redirection > 0) index += redirection - 1;
    else if ((char === '&' || char === '|') && text[index + 1] === char) index++;
    else if (char === '|' && text[index + 1] === '&') index++;
    else if (char === '&') return true;
    else if ((char === ';' || char === '\n') && enclosing.length > 0) skippingSiblings = true;
    else if (char === ';' || char === '\n') {
      // the statement is over, unless the loop sits in an if/for/while/case block that goes on: then its end
      const blockEnd = enclosingBlockEnd(text, index);
      if (blockEnd === -1) return false;
      index = blockEnd - 1;
    }
  }
  return false;
}

function waitLoopStarts(command) {
  const starts = [];
  WAIT_LOOP_START.lastIndex = 0;
  for (let match = WAIT_LOOP_START.exec(command); match && starts.length < MAX_WAIT_LOOPS; match = WAIT_LOOP_START.exec(command)) {
    starts.push({ index: match.index, matchEnd: match.index + match[0].length, opensBlock: /^do/i.test(match[0]),
      finite: match[1] !== undefined || match[2] !== undefined });
  }
  return starts;
}

// How many times a for/foreach/% loop runs, read from its header: a word list (for i in 1 2 3), a brace or .. range, a
// comma list; NaN when the list is computed ($(seq 1 100), a glob, a variable) or the header is not one of these.
function loopIterations(command, start) {
  const header = command.slice(start.matchEnd, start.matchEnd + POWERSHELL_TAIL_SPAN * 2);
  const listText = (POSIX_FOR_LIST.exec(header) || POWERSHELL_FOREACH_LIST.exec(header) || [])[1];
  if (listText !== undefined) return countListItems(listText);
  const piped = PIPED_RANGE.exec(command.slice(Math.max(0, start.index - POWERSHELL_TAIL_SPAN), start.index));
  return piped ? countListItems(piped[1]) : Number.NaN;
}

function countListItems(listText) {
  let count = 0;
  for (const item of listText.trim().split(/[\s,]+/)) {
    const range = RANGE_ITEM.exec(item);
    if (range) count += Math.abs(Number(range[2]) - Number(range[1])) + 1;
    else if (PLAIN_ITEM.test(item)) count += 1;
    else return Number.NaN;
  }
  return count;
}

// A loop that tries a few times and leaves at its first success (a retry after a transient file lock, a server that
// is about to answer) and waits no more in all than a single sleep may: items x the seconds of one pass <= 30, every
// wait of the loop a literal one. A loop with no break, a computed list or a nested loop stays a wait.
function isShortRetryLoop(command, start, loopText) {
  const wait = retryLoopWait(command, start, loopText);
  return wait !== null && wait.total <= MAX_FOREGROUND_SLEEP_SECONDS;
}

// The seconds a retry loop (finite list, leaves at a success, every wait a literal sleep) can wait: `total` for all its
// passes, `afterFirstPass` for the passes after the first (checkLongSleep counts the loop's sleeps once); null when the
// loop is none.
function retryLoopWait(command, start, loopText) {
  if (!start.finite || !RETRY_EXIT.test(loopText) || waitLoopStarts(loopText).length !== 1) return null;
  if (loopCallsSleepingFunction(command, loopText)) return null;
  const waits = loopText.match(new RegExp(WAIT_STATEMENT.source, 'gi')) || [];
  const sleeps = [...loopText.matchAll(SLEEP_STATEMENT)];
  if (waits.length === 0 || waits.length !== sleeps.length) return null;
  const secondsPerPass = sleeps.reduce((total, match) => total + sleepSeconds(match), 0);
  const iterations = loopIterations(command, start);
  if (Number.isNaN(iterations)) return null;
  return { total: iterations * secondsPerPass, afterFirstPass: Math.max(0, iterations - 1) * secondsPerPass };
}

// True when the loop calls a function the command defines whose body sleeps: its seconds are no literal ones of the
// loop, so the loop's total cannot be counted.
function loopCallsSleepingFunction(command, loopText) {
  const closers = matchingBrackets(command);
  const callPatternOf = name => new RegExp(`${STATEMENT_START}${name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}(?![\\w-])`, 'i');
  const bodies = [];
  for (const definition of [...command.matchAll(SLEEP_FUNCTION_DEFINITION)].slice(0, MAX_FUNCTIONS)) {
    const open = definition.index + definition[0].length - 1;
    const close = closers.get(open);
    if (close !== undefined) bodies.push({ name: definition[1] || definition[2], body: command.slice(open, close) });
  }
  // a function sleeps when its body sleeps or calls a function that sleeps (g(){ f; } with f(){ sleep 25; })
  const sleeping = new Set(bodies.filter(item => [...item.body.matchAll(SLEEP_STATEMENT)].length > 0).map(item => item.name));
  for (let added = true; added;) {
    added = false;
    for (const item of bodies) {
      if (sleeping.has(item.name) || ![...sleeping].some(name => callPatternOf(name).test(item.body))) continue;
      sleeping.add(item.name);
      added = true;
    }
  }
  return [...sleeping].some(name => callPatternOf(name).test(loopText));
}

// The seconds the short retry loops of a command wait beyond the one pass its sleeps are counted for.
function retryLoopExtraSeconds(command) {
  if (!WAIT_WORD.test(command)) return 0;
  const closers = matchingBrackets(command);
  let extra = 0;
  for (const start of waitLoopStarts(command)) {
    const end = waitLoopEnd(command, start, closers);
    if (end === -1) continue;
    const wait = retryLoopWait(command, start, command.slice(start.index, end));
    if (wait !== null) extra += wait.afterFirstPass;
  }
  return extra;
}

// `bounded`: the call ends at a time limit of its own (a Monitor call, killed at its timeout_ms).
// True when the left side of a compare is what a command printed or how many items it gave ($(rg -c DONE x.log), (Get-Process
// x).Count, $files.Length): that tells whether the awaited thing happened, not how long the loop has run. The date is a clock.
function comparesOutput(leftSide) {
  const side = leftSide.trimEnd().replace(/["']$/, '');
  if (/\.(?:count|length)$/i.test(side)) return true;
  if (side.endsWith('`')) return !/`\s*date\b[^`]*`$/.test(side);
  if (!side.endsWith(')')) return false;
  let depth = 0;
  let open = side.length - 1;
  for (; open >= 0; open--) {
    if (side[open] === ')') depth++;
    else if (side[open] === '(' && --depth === 0) break;
  }
  const body = side.slice(open + 1, -1).trim();
  return open >= 0 && !/^date\b/.test(body) && (side[open - 1] === '$' || /^[a-z][\w-]*(?:\s|$)/i.test(body));
}

// True when a loop's text holds a deadline or compares a counter, so it ends by itself.
function isBoundedByText(loopText) {
  if (LOOP_DEADLINE.test(loopText)) return true;
  const counts = [...loopText.matchAll(COUNTER_COMPARE)]
    .some(compare => !comparesOutput(loopText.slice(Math.max(0, compare.index - COMPARE_LOOK_BEHIND), compare.index)));
  return counts || [...loopText.matchAll(ARITHMETIC_COMPARE)].some(compare => !comparesOutput(compare[1]));
}

function checkWaitLoop(command, runsInBackground, bounded = false) {
  if (!WAIT_WORD.test(command)) return;
  const starts = waitLoopStarts(command);
  if (starts.length === 0) return;
  const closers = matchingBrackets(command);
  const enclosing = enclosingStatements(command, starts.map(start => start.index));
  for (const start of starts) {
    const end = waitLoopEnd(command, start, closers);
    const loopText = end === -1 ? '' : command.slice(start.index, end);
    if (!WAIT_STATEMENT.test(loopText)) continue;
    const found = enclosing.get(start.index);
    if (!found) continue;
    const { statements, closers: outer } = found;
    const detached = runsInBackground || statements.some(statement => DETACH_WORD.test(statement))
      || endsDetached(command, end, outer);
    // a foreground wait loop, bounded or not, holds the call (and its agent) polling until the text comes or the
    // call times out
    if (!detached) {
      if (isShortRetryLoop(command, start, loopText)) continue;
      lib.block(HOOK, FOREGROUND_WAIT_RULE, REQUEST_TOOL.test(loopText) ? LOOP_WAIT_USE + SERVER_WAIT_USE : LOOP_WAIT_USE);
    }
    if (bounded || start.finite || isBoundedByText(loopText) || statements.some(statement => TIMEOUT_PREFIX.test(statement))) continue;
    lib.block(HOOK, 'a background wait loop with no time limit keeps running after this session when the text it waits for never comes',
      'wait for the completion notice, or bound the loop: timeout <seconds> before it, a counter (-lt 30) or a Get-Date deadline');
  }
}

// Commands that read a heredoc only as data (cat > x.sh <<'EOF', tee x <<'EOF', git commit -F - <<'EOF')
const DATA_HEREDOC_READERS = new Set(['cat', 'tee', 'git']);
// The interpreters whose words after a script file are that script's own (node tools/note.mjs 'sleep 60')
const SCRIPT_FILE_RUNNERS = /^(?:node|python[\d.]*|py)$/;
// What starts a command substitution that runs inside data text: $( ) everywhere, `...` in bash
const DATA_SUBSTITUTION_START = { posix: /\$\(|`/g, powershell: /\$\(/g, cmd: /(?!)/g };

const blankText = text => text.replace(/[^\n]/g, ' ');

// The text from `start` to `end` blanked, but for the commands of each $( ) (and bash `...`) in it, which run: they
// stay as waitScanText leaves them. The result is as long as the part it replaces.
function blankKeepingSubstitutions(text, start, end, dialect) {
  const opener = new RegExp(DATA_SUBSTITUTION_START[dialect].source, 'g');
  let result = '';
  let cursor = start;
  opener.lastIndex = start;
  for (let match = opener.exec(text); match && match.index < end; match = opener.exec(text)) {
    const bodyStart = match.index + match[0].length;
    const closer = match[0] === '`' ? closingBacktick(text, match.index) : closingParen(text, match.index + 1, dialect);
    const close = Math.min(closer, end);
    result += blankText(text.slice(cursor, bodyStart)) + waitScanText(text.slice(bodyStart, close), dialect);
    cursor = close;
    opener.lastIndex = Math.max(close, bodyStart);
  }
  return result + blankText(text.slice(cursor, end));
}

// The command text the wait checks scan: the raw text with its plain data blanked, so a helper script written to a
// file, a commit message or a note that mentions a sleep is no wait. Blanked are the bodies of heredocs cat, tee or git
// read, the text Set-Content, Add-Content and Out-File write, and the words a command reads as text only (a git -m
// message, a git grep pattern, what echo prints, the words after a node or python script file), each only when nothing but
// cat, tee or git reads it from a pipe, and comments; a $( ) inside them runs, so it stays. Any other
// text stays as written (bash -c '...', a heredoc fed to a shell, a PowerShell variable's here-string), so a loop
// there still counts. The result is as long as the text, so positions in it are positions in the text.
function waitScanText(text, dialect) {
  const { tokens, comments } = lex(text, dialect);
  const ranges = comments.map(comment => ({ ...comment, runsSubstitutions: false }));
  const commands = splitCommands(tokens, dialect);
  // a command inside a ( ) or { } group, or the left side of an output >( ), that feeds a pipe is piped on as well
  const producedFor = new Set();
  for (const producer of pipeProducers(commands, dialect)) {
    if (!producer) continue;
    for (let index = producer.start; index <= producer.end; index++) producedFor.add(index);
  }
  const nameOf = ({ words }) => {
    const values = words.map(token => token.value);
    return commandName(values[commandStart(values, null, dialect)] || '');
  };
  const pipesOn = position => {
    const { before, after } = commands[position];
    return after === '|' || after === '|&' || SUBSTITUTION_OPENERS.has(before) || producedFor.has(position);
  };
  // cat <<EOF | tee x: what the text goes to only stores it
  const endsAsData = position => {
    let last = position;
    while (commands[last].after === '|' && !SUBSTITUTION_OPENERS.has(commands[last].before) && DATA_HEREDOC_READERS.has(nameOf(commands[last + 1]))) last++;
    return !pipesOn(last);
  };
  const addWord = token => token && ranges.push({ start: token.start, end: token.end,
    runsSubstitutions: Boolean(token.refs?.length || token.expansions?.length || token.bodies) });
  for (const [position, command] of commands.entries()) {
    const words = command.words.map(token => token.value);
    const start = commandStart(words, null, dialect);
    const isLoneText = dialect === 'powershell' && command.after === '|' && words.length === 1 && command.words[0].quoted;
    if (feedsContentWriter(command, dialect) || (isLoneText && endsAsData(position))) addWord(command.words[0]);
    if (start >= words.length || !endsAsData(position)) continue;
    const name = commandName(words[start]);
    if (DATA_HEREDOC_READERS.has(name)) {
      command.heredocs.forEach(heredoc => ranges.push({ start: heredoc.bodyStart, end: heredoc.bodyEnd,
        runsSubstitutions: !heredoc.quoted }));
    }
    const args = words.slice(start + 1);
    // sed's e command runs its text
    if (name === 'sed' && sedScripts(args).map(sedScriptActions).some(actions => actions.runsInput || actions.runs.length > 0)) continue;
    const scriptAt = SCRIPT_FILE_RUNNERS.test(name) ? interpreterScriptIndex(name, args) : -1;
    if (scriptAt >= 0) command.words.slice(start + 1 + scriptAt + 1).forEach(addWord);
    textOnlyIndexes(name, args, command.words.slice(start + 1), dialect).forEach(index => addWord(command.words[start + 1 + index]));
  }
  let result = '';
  let cursor = 0;
  // a word added from the output of a $( ) has no place in the text
  const placed = ranges.filter(range => range && range.start !== undefined && range.start >= 0);
  const sorted = placed.sort((left, right) => left.start - right.start);
  for (const range of sorted) {
    if (range.start < cursor) continue;
    result += text.slice(cursor, range.start);
    // a quoted heredoc runs nothing; a word or an unquoted heredoc runs its $( )
    result += range.runsSubstitutions === false ? blankText(text.slice(range.start, range.end))
      : blankKeepingSubstitutions(text, range.start, range.end, dialect);
    cursor = range.end;
  }
  return result + text.slice(cursor);
}

// The seconds one SLEEP_STATEMENT match waits.
function sleepSeconds(match) {
  const [, parameter, amount, unit, timeoutSeconds, pingCount, endlessPing] = match;
  if (endlessPing) return Infinity;
  if (timeoutSeconds !== undefined) return Number(timeoutSeconds);
  if (pingCount !== undefined) return Math.max(Number(pingCount) - 1, 0);
  if (parameter && parameter.toLowerCase().startsWith('m')) return Number(amount) / MILLISECONDS_PER_SECOND;
  return Number(amount) * SLEEP_UNIT_SECONDS[unit.toLowerCase()];
}

// The sleeps of a function body, once more for each call after the first (f() { sleep 20; }; f; f sleeps 40): the
// text holds the sleep once, the run waits for every call.
function repeatedFunctionSleepSeconds(command) {
  let extra = 0;
  const closers = matchingBrackets(command);
  for (const definition of [...command.matchAll(SLEEP_FUNCTION_DEFINITION)].slice(0, MAX_FUNCTIONS)) {
    const open = definition.index + definition[0].length - 1;
    const close = closers.get(open);
    if (close === undefined) continue;
    let bodySeconds = 0;
    for (const match of command.slice(open, close).matchAll(SLEEP_STATEMENT)) bodySeconds += sleepSeconds(match);
    if (bodySeconds === 0) continue;
    const callPattern = new RegExp(`${STATEMENT_START}${definition[1] || definition[2]}(?![\\w-])`, 'gi');
    const calls = [...command.matchAll(callPattern)].filter(call => call.index < definition.index || call.index > open);
    extra += bodySeconds * Math.max(0, calls.length - 1);
  }
  return extra;
}

// A lone & (no &&, |&, &>, >& or 2>&1)
const BACKGROUND_OPERATOR = /(?<![&|<>])&(?![&>])/;
// In a text with more sleeps than this each counts as one in the foreground: every look for its & reads the whole text.
const MAX_BACKGROUND_SLEEPS = 20;

// True when the sleep whose words end at `end` runs in a job that bash sends to the background ((sleep 60; kill 123) &) and
// no wait for it follows. In cmd's text an & only separates commands.
function sleepsInBackground(text, end) {
  if (text.split(/\bsleep\b/i, MAX_BACKGROUND_SLEEPS + 2).length > MAX_BACKGROUND_SLEEPS + 1) return false;
  if (!BACKGROUND_OPERATOR.test(text.slice(end)) || /(?:^|[;&|\n(])\s*wait\b/.test(text.slice(end))) return false;
  const found = enclosingStatements(text, [end - 1]).get(end - 1);
  return Boolean(found) && !found.statements.some(statement => /\bcmd(?:\.exe)?\s/i.test(statement)) && endsDetached(text, end, found.closers);
}

// sleep 119; tail log: long sleeps in the foreground (sleep 25 && sleep 25 adds up) wait for a job the way a loop does.
function checkLongSleep(command, runsInBackground) {
  if (runsInBackground) return;
  // sleep {1..1000} sleeps the sum of every number the group makes
  if (SLEEP_BRACE_GROUP.test(command)) lib.block(HOOK, FOREGROUND_WAIT_RULE, FOREGROUND_WAIT_USE);
  let total = 0;
  for (const match of command.matchAll(SLEEP_STATEMENT)) {
    if (!sleepsInBackground(command, match.index + match[0].length)) total += sleepSeconds(match);
  }
  total += repeatedFunctionSleepSeconds(command);
  total += retryLoopExtraSeconds(command);
  if (total > MAX_FOREGROUND_SLEEP_SECONDS) lib.block(HOOK, FOREGROUND_WAIT_RULE, FOREGROUND_WAIT_USE);
}

// Set while the value of a git alias is checked, so that a block names the alias as its cause.
let blockCause = '';

// Above 0 while a nested text is read as written (analyzeWrittenText): a refusal there ends only that reading.
let writtenReadings = 0;
const WRITTEN_READING_STOPPED = Symbol('written reading stopped');

function stop(rule, replacement) {
  if (writtenReadings > 0) throw WRITTEN_READING_STOPPED;
  lib.block(HOOK, blockCause ? `${blockCause}: ${rule}` : rule, replacement);
}

// Above 0 while a script file is read that the same command line wrote (checkWrittenScript).
let scriptReadings = 0;

// A refusal about how the agent itself works (a slow or blocked tool, a wait, where files are written, text the guard cannot
// read), not about harm: a script file may do these things.
function advise(rule, replacement) {
  if (scriptReadings === 0) stop(rule, replacement);
}

// Fail closed: a command the check cannot finish before the hook's time ends would otherwise be let through by the
// client's own timeout. Called in the loops whose cost grows with the command.
function stopWhenOutOfTime() {
  if (lib.remainingMs() > 0) return;
  writtenReadings = 0;
  stop('the command takes too long to check before the hook times out', 'split it into smaller commands');
}

const INSTALLABLE_TOOLS = new Set(['rg', 'fd', 'eza', 'tokei']);

// What to use while a tool is missing; '' when nothing fits (tokei's counts need rg).
function missingToolFallback(executable) {
  if (executable === 'rg') return 'git grep -n inside a repo';
  if (!lib.resolveCommand('rg')) return executable === 'tokei' ? '' : 'git ls-files';
  return executable === 'tokei' ? "rg -c '' <file>" : "rg --files -g '<glob>'";
}

// rg, fd, eza and tokei may be missing on a fresh PC: say how to install them and what to use meanwhile.
function withInstallHint(tool) {
  const executable = tool.split(' ')[0];
  if (!INSTALLABLE_TOOLS.has(executable) || lib.resolveCommand(executable)) return tool;
  const fallback = missingToolFallback(executable);
  return `${tool} (not installed → skill fresh-pc-setup${fallback ? `; meanwhile ${fallback}` : ''})`;
}

// Reads the heredoc operator at `index` (`<<`): the whole delimiter word, quotes and backslashes removed.
// Null when the delimiter cannot be read reliably, so that nothing is skipped.
function parseHeredocStart(text, index) {
  let cursor = index + 2;
  const stripTabs = text[cursor] === '-';
  if (stripTabs) cursor++;
  while (text[cursor] === ' ' || text[cursor] === '\t') cursor++;
  let delimiter = '';
  let quoted = false;
  let quote = null;
  for (; cursor < text.length; cursor++) {
    const char = text[cursor];
    // <<$'EOF' and <<$"EOF" drop the $, <<$NAME keeps it: bash expands nothing in the delimiter
    if (!quote && char === '$' && /['"]/.test(text[cursor + 1] || '')) continue;
    if (quote) {
      if (char === quote) quote = null;
      else delimiter += char;
    } else if (char === "'" || char === '"') {
      quote = char;
      quoted = true;
    } else if (char === '\\') {
      cursor++;
      if (cursor >= text.length) return null;
      delimiter += text[cursor];
      quoted = true;
    } else if (/[\s;&|<>()]/.test(char)) {
      break;
    } else if (char === '`' || (char === '$' && text[cursor + 1] === '(')) {
      return null;
    } else {
      delimiter += char;
    }
  }
  if (quote || delimiter === '') return null;
  return { delimiter, stripTabs, quoted, length: cursor - index, body: '' };
}

// True when only whitespace follows `pos` up to the end of its line: a PowerShell here-string opener (@' or @")
// must stand at the end of its line, so @'foo'@ on one line is not a here-string.
function hereStringStartsLine(text, pos) {
  let cursor = pos;
  while (text[cursor] === ' ' || text[cursor] === '\t' || text[cursor] === '\r') cursor++;
  return cursor >= text.length || text[cursor] === '\n';
}

// The PowerShell here-string starting at `index` (@' or @", curly quotes too): its literal body and the index past
// the closing '@/"@. The body ends at a line that begins with a quote of the same kind (straight or curly) and @.
// @" interpolates, so $( ) in it runs.
function parsePowershellHereString(text, index) {
  const quoteChar = normalizedQuote(text[index + 1], 'powershell');
  const isTerminator = lineStart => normalizedQuote(text[lineStart], 'powershell') === quoteChar && text[lineStart + 1] === '@';
  const openerLineEnd = text.indexOf('\n', index + 2);
  // an opener on the last line has no body; without this guard the body would start at 0 and the scan run backwards
  if (openerLineEnd < 0) return { interpolated: quoteChar === '"', bodyStart: text.length, bodyEnd: text.length, end: text.length };
  const bodyStart = openerLineEnd + 1;
  let bodyEnd = text.length;
  let end = text.length;
  for (let lineStart = bodyStart; lineStart <= text.length;) {
    if (isTerminator(lineStart)) {
      bodyEnd = lineStart;
      end = lineStart + 2;
      break;
    }
    const nextNewline = text.indexOf('\n', lineStart);
    if (nextNewline < 0) break;
    lineStart = nextNewline + 1;
  }
  return { interpolated: quoteChar === '"', bodyStart, bodyEnd, end };
}

// True when the text at `start` (just after >&) is an fd number or '-' ending the word: >&2, >&-, not >&file.
function isDuplicationTarget(text, start) {
  let cursor = start;
  while (/[\d-]/.test(text[cursor] || '')) cursor++;
  return cursor > start && (cursor >= text.length || /[\s;&|()<>]/.test(text[cursor]));
}

// The masked text with spaces put back where an escape or a line continuation made it shorter, so that each of its
// positions is the same position in the text (computedCalls cuts the text at positions found in it).
function alignedMask(masked, shifts) {
  let aligned = '';
  let cursor = 0;
  for (const { at, count } of shifts) {
    aligned += masked.slice(cursor, at) + ' '.repeat(count);
    cursor = at;
  }
  return aligned + masked.slice(cursor);
}

// PowerShell's `u{70} at `index` (the backtick) is the character of that code point: { text, length } or null.
function powershellUnicodeEscape(text, index, dialect) {
  if (dialect !== 'powershell') return null;
  const match = /^`u\{([0-9a-fA-F]{1,6})\}/.exec(text.slice(index, index + 11));
  if (!match) return null;
  const codePoint = parseInt(match[1], 16);
  if (codePoint > MAX_CODE_POINT) return null;
  return { text: String.fromCodePoint(codePoint), length: match[0].length };
}

// The escape at `index` (a backslash) inside bash $'...': its text and how many characters it spans.
function decodeAnsiEscape(text, index) {
  const rest = text.slice(index + 1, index + 4);
  const hex = /^x([0-9a-fA-F]{1,2})/.exec(rest);
  if (hex) return { text: String.fromCharCode(Number.parseInt(hex[1], 16)), length: hex[0].length + 1 };
  const octal = /^[0-7]{1,3}/.exec(rest);
  if (octal) return { text: String.fromCharCode(Number.parseInt(octal[0], 8)), length: octal[0].length + 1 };
  const next = text[index + 1];
  return { text: Object.prototype.hasOwnProperty.call(ANSI_ESCAPES, next) ? ANSI_ESCAPES[next] : next, length: 2 };
}

// Where the text PowerShell hands on as it is after --% ends: at the line's end, or at a | or && outside "...".
function stopParsedEnd(text, start) {
  let inQuotes = false;
  for (let index = start; index < text.length; index++) {
    const char = text[index];
    if (char === '\n' || char === '\r') return index;
    if (char === '"') inQuotes = !inQuotes;
    else if (!inQuotes && (char === '|' || (char === '&' && text[index + 1] === '&'))) return index;
  }
  return text.length;
}

// The words a Windows program reads from that text: only " groups (\" is a quote of the text), so an apostrophe, a backtick,
// ; and # are text.
function nativeWords(text, start, end) {
  const words = [];
  let word = null;
  let inQuotes = false;
  for (let index = start; index < end; index++) {
    const char = text[index];
    if (!inQuotes && /\s/.test(char)) {
      word = null;
      continue;
    }
    if (!word) {
      word = { type: 'word', value: '', quoted: false, expansions: [], refs: [], braces: false, start: index, end };
      words.push(word);
    }
    if (char === '\\' && text[index + 1] === '"') word.value += text[++index];
    else if (char !== '"') word.value += char;
    else {
      inQuotes = !inQuotes;
      word.quoted = true;
    }
  }
  return words;
}

// True when `closer` appears between `start` and the end of its line.
function closesOnLine(text, start, closer) {
  const lineEnd = text.indexOf('\n', start);
  return text.slice(start, lineEnd < 0 ? text.length : lineEnd).includes(closer);
}

// What is text of the word inside ${ }, where it would end the word, split the command or start a comment outside.
const BRACE_TEXT = ' \t\r#;|&()';

// True when the ${ at `index` opens a parameter expansion that ends on its line: ${x%% #*}, not bash 5.3's ${ command; }
// and ${| command; }, whose text runs.
function opensParameterExpansion(text, index) {
  return text[index] === '$' && text[index + 1] === '{' && !/[\s|]/.test(text[index + 2] || ' ')
    && closesOnLine(text, index + 2, '}');
}

// Tells for each index of a bash "..." text whether it lies in a ${x:-"..."} there: a " in it is one of its own and does
// not end the text. Asked from left to right.
function quotedExpansionReader(text) {
  // the end of the outermost ${ } read last, and how far a ${ without its } was looked for
  let end = -1;
  let searchedTo = -1;
  return index => {
    if (index > end && index > searchedTo && opensParameterExpansion(text, index)) {
      const close = quotedExpansionEnd(text, index);
      if (close < 0) searchedTo = lineEnd(text, index);
      else end = close;
    }
    return index < end;
  };
}

// The index of the } that closes the ${ at `start` inside "...", past the "..." and the ${ } in it; -1 without one on its line.
function quotedExpansionEnd(text, start) {
  // for each open ${: whether a "..." of its own is open
  const inQuotes = [];
  for (let index = start; index < text.length && text[index] !== '\n'; index++) {
    const char = text[index];
    if (char === '\\') {
      index++;
    } else if (opensQuotedSubstitution(text, index, 'posix')) {
      index = substitutionEnd(text, index, 'posix');
    } else if (char === '$' && text[index + 1] === '{') {
      inQuotes.push(false);
      index++;
    } else if (char === '"') {
      inQuotes.push(!inQuotes.pop());
    } else if (char === '}' && !inQuotes.at(-1)) {
      inQuotes.pop();
      if (inQuotes.length === 0) return index;
    }
  }
  return -1;
}

// Index just after the bodies of the pending heredocs, which start at `start`; each ends at its delimiter line.
// Inside $( ) a line `EOF)` also ends the body: the index then points at the `)`.
// The text of each body is stored on its heredoc.
function skipHeredocBodies(text, start, pendingHeredocs, insideGroup) {
  let position = start;
  while (pendingHeredocs.length > 0) {
    const heredoc = pendingHeredocs.shift();
    const bodyStart = position;
    heredoc.body = text.slice(bodyStart);
    // where the body lies in the text (for waitScanText)
    heredoc.bodyStart = bodyStart;
    heredoc.bodyEnd = text.length;
    while (position < text.length) {
      const lineStart = position;
      let lineEnd = text.indexOf('\n', position);
      if (lineEnd < 0) lineEnd = text.length;
      const line = text.slice(position, lineEnd).replace(/\r$/, '');
      position = lineEnd;
      const delimiterLine = heredoc.stripTabs ? line.replace(/^\t+/, '') : line;
      // foo \ joins the next line in an unquoted heredoc: an EOF there is text
      const isJoined = !heredoc.quoted && lineStart > bodyStart && /(?<!\\)(?:\\\\)*\\$/.test(text.slice(text.lastIndexOf('\n', lineStart - 2) + 1, lineStart - 1));
      if (isJoined) {
        position = Math.min(lineEnd + 1, text.length);
        continue;
      }
      if (delimiterLine === heredoc.delimiter) {
        heredoc.body = text.slice(bodyStart, lineStart);
        heredoc.bodyEnd = lineStart;
        break;
      }
      if (insideGroup && delimiterLine.startsWith(`${heredoc.delimiter})`)) {
        heredoc.body = text.slice(bodyStart, lineStart);
        heredoc.bodyEnd = lineStart;
        position = lineStart + (line.length - delimiterLine.length) + heredoc.delimiter.length;
        break;
      }
      position = Math.min(lineEnd + 1, text.length);
    }
  }
  return position;
}

// The straight quote a quote character stands for ('/") so a straight opener can close a curly one in PowerShell;
// null when the character is no quote in this dialect.
function normalizedQuote(char, dialect) {
  if (char === "'" || char === '"') return char;
  if (dialect !== 'powershell') return null;
  if (POWERSHELL_SINGLE_QUOTES.includes(char)) return "'";
  if (POWERSHELL_DOUBLE_QUOTES.includes(char)) return '"';
  return null;
}

// Index of the backtick closing the one at `start`; the text length when it is not closed.
function closingBacktick(text, start) {
  for (let index = start + 1; index < text.length; index++) {
    if (text[index] === '\\') index++;
    else if (text[index] === '`') return index;
  }
  return text.length;
}

// True when a bash case $x in ... esac starts at `index`, not the word case in an argument (echo case x in y).
const CASE_HEAD = /case\s+[^;&|\n]*?\sin\s[\s\S]*?\besac\b/y;
const COMMAND_POSITION = /(?:^|[(;&|\n{]|\b(?:do|then|else|time|!))\s*$/;
function startsCase(text, index) {
  CASE_HEAD.lastIndex = index;
  return text.startsWith('case', index) && CASE_HEAD.test(text) && COMMAND_POSITION.test(text.slice(Math.max(0, index - 40), index));
}

// Index of the ) closing the ( at `start`, past quoted text and nested ( ); the text length when it is not closed.
// A $( ) inside "..." has quotes of its own ("$(f "$(g "it's")")"), so it is passed as a whole.
// In bash it also passes comments and heredoc bodies, whose quotes and parentheses are text:
// "$(cat <<'EOF'\nit's done\nEOF\n)" ends at the ) after EOF. Inside ${ } a #, << or ) is text ($(echo ${x%% #*})).
// In PowerShell it passes comments (# and <# #>) and here-strings.
function closingParen(text, start, dialect) {
  const posix = dialect === 'posix';
  const escapeChar = ESCAPE_CHARS[dialect];
  let depth = 0;
  let quote = null;
  const pendingHeredocs = [];
  // the depth of an open (( )) (0: none): inside it << is a shift, no heredoc
  let arithmeticDepth = 0;
  // the depth at which each open ${ stands: it is the innermost bracket while the depth is the same
  const braceDepths = [];
  // bash: the depth of each open case ... esac, whose labels a) close nothing
  const caseDepths = [];
  const isInQuotedExpansion = quotedExpansionReader(text);
  for (let index = start; index < text.length; index++) {
    const char = text[index];
    const inBrace = braceDepths.at(-1) === depth;
    if (posix && !quote && (char === 'c' || char === 'e') && /[\s;&|(]/.test(text[index - 1] || ' ')) {
      if (startsCase(text, index)) caseDepths.push(depth);
      else if (/^esac\b/.test(text.slice(index, index + 5))) caseDepths.pop();
    }
    const heredocStart = posix && !quote && !inBrace && arithmeticDepth === 0 && char === '<' && text[index + 1] === '<'
      && text[index + 2] !== '<' ? parseHeredocStart(text, index) : null;
    const straightQuote = dialect === 'cmd' && char === "'" ? null : normalizedQuote(char, dialect);
    const startsWord = /[\s;&|({]/.test(text[index - 1] || ' ');
    if (char === escapeChar && quote !== "'") {
      index++;
    } else if (quote) {
      const ownsQuote = posix && quote === '"' && isInQuotedExpansion(index);
      if (straightQuote === quote && !ownsQuote) quote = null;
      else if (quote === '"' && opensQuotedSubstitution(text, index, dialect)) index = substitutionEnd(text, index, dialect);
    } else if (dialect === 'powershell' && startsWord && (char === '#' || (char === '<' && text[index + 1] === '#'))) {
      const closer = char === '#' ? text.indexOf('\n', index) : text.indexOf('#>', index + 2);
      if (closer < 0) return text.length;
      index = char === '#' ? closer - 1 : closer + 1;
    } else if (dialect === 'powershell' && char === '@' && normalizedQuote(text[index + 1], dialect) !== null
      && /[\s;&|({=,+]/.test(text[index - 1] || ' ') && hereStringStartsLine(text, index + 2)) {
      index = parsePowershellHereString(text, index).end - 1;
    } else if (posix && char === '`') {
      index = closingBacktick(text, index);
    } else if (heredocStart) {
      pendingHeredocs.push(heredocStart);
      index += heredocStart.length - 1;
    } else if (posix && char === '\n' && pendingHeredocs.length > 0) {
      // the bodies start on the next line; a line `EOF)` ends a body and leaves the ) to be read
      index = skipHeredocBodies(text, index + 1, pendingHeredocs, true) - 1;
    } else if (dialect === 'powershell' && char === '$' && text[index + 1] === '{' && text.includes('}', index)) {
      // any text is a name there: ${y%% #*}
      index = text.indexOf('}', index);
    } else if (posix && opensParameterExpansion(text, index)) {
      braceDepths.push(depth);
      index++;
    } else if (inBrace && char === '}') {
      braceDepths.pop();
    } else if (inBrace && BRACE_TEXT.includes(char) && !(char === '(' && /[$<>]/.test(text[index - 1]))) {
      continue;
    } else if (posix && char === '#' && /[\s;&|(]/.test(text[index - 1] || ' ')) {
      // a comment runs to the end of the line
      const lineEnd = text.indexOf('\n', index);
      index = (lineEnd < 0 ? text.length : lineEnd) - 1;
    } else if (straightQuote !== null) {
      quote = straightQuote;
    } else if (char === '(') {
      depth++;
      if (posix && text[index + 1] === '(' && arithmeticDepth === 0) arithmeticDepth = depth;
    } else if (char === ')' && caseDepths.at(-1) !== depth) {
      if (depth === arithmeticDepth) arithmeticDepth = 0;
      depth--;
      if (depth === 0) return index;
    }
  }
  return text.length;
}

// True for $(( )) at `index`, not for a $( ) that starts with a subshell: $((cat f) | sort).
const isArithmetic = (text, index) => text[index + 2] === '('
  && closingParen(text, index + 2, 'posix') === closingParen(text, index + 1, 'posix') - 1;

// The index of the last character of the substitution at `index`: bash `...`, or a $( ).
const substitutionEnd = (text, index, dialect) => (text[index] === '`' ? closingBacktick(text, index) : closingParen(text, index + 1, dialect));

// The command substitution starting at `index` (bash `...`, or $( ) inside double quotes): its end index and the
// command text it runs. Inside backticks a backslash before $, ` or \ only escapes that character, in "..." also one before ".
function readSubstitution(text, index, dialect, inQuotes) {
  const end = substitutionEnd(text, index, dialect);
  const body = text[index] === '`' ? text.slice(index + 1, end).replace(inQuotes ? /\\([$`\\"])/g : /\\([$`\\])/g, '$1') : text.slice(index + 2, end);
  return { end, body };
}

// A command whose whole output is the home folder: echo ~, cygpath -u ~, realpath "$HOME", Resolve-Path ~, ...
const HOME_REFERENCE = String.raw`(['"]?)(?:${spellings.HOME_SUBSTITUTION_ALTERNATION})\1`;
const HOME_PRINTING = new RegExp(String.raw`^\s*(?:(?:echo|cygpath(?:\s+-[a-z]+)*|realpath(?:\s+-[a-z]+)*|readlink\s+-[a-z]*f[a-z]*`
  + String.raw`|resolve-path|convert-path|rvpa|cvpa|get-item|gi)(?:\s+-(?:path|literalpath|lp))?\s+)?${HOME_REFERENCE}\s*$`, 'i');
// The same command in PowerShell parentheses, with the member that holds the path: (Resolve-Path ~).Path
const POWERSHELL_HOME_WRAPPED = /^\s*\(([\s\S]*)\)\s*(?:\.(?:path|providerpath|fullname))?\s*$/i;
const POWERSHELL_HOME_MEMBER = /^\.(?:path|providerpath|fullname)\b/i;
// What such a substitution starts with, tested before its end is looked for (sticky, at the text after the opener).
const HOME_SUBSTITUTION_START = /\s*\(?\s*(?:echo|cygpath|realpath|readlink|resolve-path|convert-path|rvpa|cvpa|get-item|gi|~|\$)/iy;
// A character after $ that starts a variable: $name, ${name}, $1, $@, $*, $#, $?, $$, $!
const VARIABLE_START = /[A-Za-z_{0-9@*#?$!]/;

function homePrintingBody(body) {
  if (HOME_PRINTING.test(body)) return true;
  const wrapped = POWERSHELL_HOME_WRAPPED.exec(body);
  return Boolean(wrapped) && HOME_PRINTING.test(wrapped[1]);
}

// The index after a substitution that only prints the home folder, whose ( or backtick is at `open` (in PowerShell
// with a .Path member after its parenthesis); -1 for any other substitution.
function homeSubstitutionEnd(text, open, dialect) {
  HOME_SUBSTITUTION_START.lastIndex = open + 1;
  if (!HOME_SUBSTITUTION_START.test(text)) return -1;
  const close = text[open] === '`' ? closingBacktick(text, open) : closingParen(text, open, dialect);
  if (close >= text.length || !homePrintingBody(text.slice(open + 1, close))) return -1;
  const member = dialect === 'powershell' ? POWERSHELL_HOME_MEMBER.exec(text.slice(close + 1, close + 16)) : null;
  return close + 1 + (member ? member[0].length : 0);
}

// bash: a[1<<2]=x, whose << is a shift
const SHIFT_IN_INDEX = /\[[^\]\s]*<<[^\]\s]*\]\+?=/y;
function opensShiftIndex(text, index) {
  SHIFT_IN_INDEX.lastIndex = index;
  return SHIFT_IN_INDEX.test(text);
}

// Splits a command line into words and operators. Quoted text stays inside its word, so separators and
// redirections inside quotes are ignored; `masked` is the text with every quoted part blanked out.
// `dialect` (posix, powershell or cmd) sets the escape character, the quotes, comments and heredocs.
// `substitutions` holds the command text of each `...` and of each $( ) inside double quotes: it runs too. The word it
// stands in lists the same entries ({ body }) as its `bodies`.
function lex(text, dialect) {
  const posix = dialect === 'posix';
  const escapeChar = ESCAPE_CHARS[dialect];
  const quoteChars = dialect === 'cmd' ? '"' : dialect === 'powershell' ? POWERSHELL_QUOTE_CHARS : '\'"';
  const tokens = [];
  const substitutions = [];
  // where each comment stands in the text: { start, end }
  const comments = [];
  // the substitutions of the word being read
  let wordBodies = [];
  const addSubstitution = (body, isBlock = false) => {
    const substitution = { body, isBlock };
    substitutions.push(substitution);
    wordBodies.push(substitution);
  };
  let masked = '';
  // where the masked text is shorter than the text (an escape or a line continuation): for alignedMask
  const maskShifts = [];
  let word = '';
  let inWord = false;
  let wordQuoted = false;
  let wordExpansions = [];
  // where in the word a variable or a substitution is expanded (not inside single quotes), for expandWords
  let wordRefs = [];
  // an unquoted { in the word: bash may expand it as {a,b} or {a..c}
  let wordBraces = false;
  // where in the word each unquoted ${ and its } is, and the blanks between them: bash splits the text of ${x:-a b}
  // there (expansionWords)
  let wordMarks = [];
  // PowerShell: the word calls a method in an argument ('stash'.Trim()), and the kind of the last glued ( read
  let wordMethodCall = false;
  let wordOpenCalls = 0;
  // bash: the word is the first one of an array, files=(a
  let wordStartsArray = false;
  // PowerShell: where the first quote of the word opens ([string]'a.txt': the type is outside it, see castOf)
  let quotedFrom = null;
  let parenKind = null;
  let quote = null;
  let ansiQuote = false;
  let dollarIndex = -1;
  const pendingHeredocs = [];
  // open (, $( , (( , $(( , $[ , ${ and { groups: inside arithmetic and ${ } `<<` and `>` are no operators.
  // A command group or script block ('block') is like a subshell ('group'): redirections inside it are real. A
  // PowerShell { that stays in its word ('word-brace') is counted for its } only.
  const groups = [];
  // the $( operator token that opened each group (null for the others), so its ) can record the text inside
  const groupOpeners = [];
  const openGroup = (kind, opener = null) => {
    groups.push(kind);
    groupOpeners.push(opener);
  };
  const closeGroup = () => {
    groups.pop();
    return groupOpeners.pop() || null;
  };
  const inExpansion = () => groups.some(group => group !== 'group' && group !== 'block' && group !== 'word-brace');
  // PowerShell: where the unquoted commas of the word are (outside a ( [ { glued in it): it is a list, a,b or
  // '.env','x.txt' (see listItemsOf), and how deep the word's own brackets are
  let wordCommas = [];
  let wordNesting = 0;
  // PowerShell: one level for the line and one per open ( ), $( ), @( ) or { } (they open and close with an operator
  // token, as `groups` does), for the statement being read at that level: its first words (three hold $p = Start-Process),
  // whether a separator came before it in the level, whether the statement around the level's opener starts a process
  // (see processStatement), and how many ( glued in a word ($s.Replace(, see gluedParenKind) wait for their ).
  // A ( ), $( ) or @( ) that is an argument of a command (words come before it in its statement, or it stands in such a
  // group) records where its opener is among the tokens (`listStart`), and its own words and its ; and line breaks
  // (`content`), and whether nothing else came in it (`literal`): see closeList.
  const newLevel = (holdsProcess, listStart, opensAt) => ({ words: [], separated: false, holdsProcess, listStart, opensAt,
    wordParens: 0, content: listStart >= 0 ? [] : null, literal: true });
  const levels = [newLevel(false, -1)];
  let closedLevel = null;
  // True when the statement being read is a Start-Process (saps) command, or is the first statement of a group that is
  // an argument of one (Start-Process git -ArgumentList (@('stash'))), or any statement of such a group that is a list
  // (@('reset'; @('--hard'))); a leading assignment ($p = Start-Process) counts.
  const processStatement = () => {
    const level = levels[levels.length - 1];
    return statementStartsProcess(level.words) || ((!level.separated || level.listStart >= 0) && level.holdsProcess);
  };
  // a group in this level is an argument: Get-Content ('.env'), $a = @('x'), not if ('x'), foreach ($i in 1) or
  // ('x').Length
  const keywordStatement = level => level.words.length > 0 && POWERSHELL_GROUP_KEYWORDS.has(level.words[0].value.toLowerCase());
  const isArgumentLevel = level => !keywordStatement(level) && (level.listStart >= 0 || level.words.length > 0);
  const noteWord = token => {
    const level = levels[levels.length - 1];
    if (level.words.length < STATEMENT_START_WORDS) level.words.push(token);
    if (level.content) level.content.push(token);
  };
  const noteOperator = (value, opensAt, wordParen) => {
    closedLevel = null;
    const level = levels[levels.length - 1];
    if (wordParen) return;
    if (GROUP_OPENERS.has(value)) {
      const inProcess = processStatement();
      const listed = (inProcess && !keywordStatement(level)) || isArgumentLevel(level);
      levels.push(newLevel(inProcess, listed ? tokens.length - 1 : -1, opensAt));
    } else if (value === '{') {
      // a script block's statements start afresh
      if (level.content) level.literal = false;
      levels.push(newLevel(false, -1));
    } else if ((value === ')' || value === '}') && levels.length > 1) {
      closedLevel = levels.pop();
      // the statement after a } starts afresh; one after a ( ) goes on
      if (value === '}') Object.assign(levels[levels.length - 1], { words: [], separated: true });
    } else if (value !== ')' && value !== '}') {
      if (level.content && (value === ';' || value === '\n')) level.content.push(tokens[tokens.length - 1]);
      else if (level.content) level.literal = false;
      level.words = [];
      level.separated = true;
    }
  };
  // where the current word starts in the text, and the index the loop is at (the word ends there): for waitScanText
  let wordStart = 0;
  let position = 0;
  const pushWord = () => {
    if (inWord) {
      const token = { type: 'word', value: word, quoted: wordQuoted, expansions: wordExpansions, refs: wordRefs,
        braces: wordBraces, start: wordStart, end: position };
      if (dialect === 'cmd') token.source = text.slice(wordStart, position);
      if (wordCommas.length > 0) token.items = splitAtOffsets(word, wordCommas);
      if (wordMethodCall) token.methodCall = true;
      if (wordStartsArray) token.startsArray = true;
      if (wordMarks.length > 0) token.expansionMarks = wordMarks;
      // how many ( glued in it wait for their ) after it (WORD_PAREN)
      if (wordOpenCalls > 0) token.openCalls = wordOpenCalls;
      if (quotedFrom !== null) token.quotedFrom = quotedFrom;
      if (wordBodies.length > 0) token.bodies = wordBodies;
      tokens.push(token);
      if (dialect === 'powershell') noteWord(token);
    }
    word = '';
    inWord = false;
    wordQuoted = false;
    wordExpansions = [];
    wordRefs = [];
    wordBraces = false;
    wordMarks = [];
    wordBodies = [];
    wordMethodCall = false;
    wordOpenCalls = 0;
    wordStartsArray = false;
    quotedFrom = null;
    wordCommas = [];
    wordNesting = 0;
  };
  const pushOp = (value, details = {}) => {
    pushWord();
    const token = { type: 'op', value, ...details };
    tokens.push(token);
    if (dialect === 'powershell') noteOperator(value, position, Boolean(details.wordParen));
    return token;
  };
  // At the ) of an argument ( ), $( ) or @( ) (`level`, closed): one that holds only literals (@('reset', '--hard'),
  // ('stash'), @(@('a'), 'b'), @('x'; '.env')) and ends where its value ends is one word, its items joined by commas,
  // so the words after it (-FilePath git, ,'.env') stay the command's and the list's items are checked
  // (collapseLiteralList). One that holds anything else (a command, an expression, @(git stash), ('st'+'ash')) stays a
  // group whose commands are checked; in a Start-Process statement it becomes a computed word instead, its text checked
  // as a substitution (computedListWord): the program gets arguments the hook cannot read.
  const closeList = (level, gluedAfter) => {
    const parent = levels[levels.length - 1];
    const items = level.literal && !gluedAfter ? literalListItems(level.content, text) : null;
    // @() holds no item: it stays a group, as an empty list adds no word
    if (items !== null && items.length === 0) return;
    if (items !== null) {
      collapseLiteralList(level, items);
      return;
    }
    if (parent.content) parent.literal = false;
    if (level.holdsProcess) computedListWord(level, parent, gluedAfter);
  };
  const collapseLiteralList = (level, items) => {
    const words = level.content.filter(token => token.type === 'word');
    const bodies = bodiesOf(tokens.splice(level.listStart));
    // one plain word stays as it is, with what it expands ("$HOME/.ssh/id_rsa"); a list is its items
    const token = words.length === 1 && !words[0].literalList && !listItemsOf(words[0]) ? words[0]
      : { type: 'word', value: items.join(','), quoted: words.some(word => word.quoted), expansions: [], refs: [],
        braces: false, start: level.opensAt, end: position + 1, items, literalList: true };
    // (@('x') is a list all the same, for the += of recordPowershellCandidates)
    if (text[level.opensAt] === '@') token.isArray = true;
    if (bodies.length > 0) token.bodies = bodies;
    tokens.push(token);
    noteWord(token);
  };
  // The computed word stands where the list stood, so the words after its ) stay in the statement (Start-Process
  // -ArgumentList @((Get-Date), 'stash') git runs git); the list's text runs as a substitution. A list inside another
  // Start-Process list only hands its word to that list, which becomes one computed word with every literal in it.
  // A group a member read is glued to ((Get-Command git).Source) stays a group, the computed word before it, so the
  // program it looks up is read (withGroupArguments).
  const computedListWord = (level, parent, gluedAfter) => {
    const literalItems = level.content.flatMap(token => literalWordItems(token, text));
    const token = { type: 'word', value: COMPUTED_LIST_WORD, quoted: false, expansions: [], refs: [], braces: false,
      start: level.opensAt, end: level.opensAt, literalItems, computedList: true };
    if (parent.holdsProcess && parent.listStart >= 0) {
      parent.content.push(token);
      return;
    }
    if (gluedAfter) {
      tokens.splice(level.listStart, 0, token);
      if (parent.content) parent.content.push(token);
      return;
    }
    const openerLength = text[level.opensAt] === '(' ? 1 : 2;
    const list = { body: text.slice(level.opensAt + openerLength, position) };
    substitutions.push(list);
    // the quoted literals anywhere in it, script blocks too (@(foreach ($i in 1) { 'stash' })), as withGroupArguments
    // reads those of a group
    token.groupLiterals = tokens.slice(level.listStart).filter(word => word.type === 'word' && word.quoted)
      .flatMap(word => (listItemsOf(word) || powershellIdParts(word.value)).filter(Boolean))
      .map(part => ({ type: 'word', value: part, quoted: true, expansions: [], refs: [], braces: false, fromGroup: true }));
    token.bodies = [...bodiesOf(tokens.splice(level.listStart)), list];
    tokens.push(token);
    noteWord(token);
  };
  // PowerShell: what a ( glued to the word being read is. Inside the word's own brackets ($s.Replace((git stash), 'x'),
  // @{a=(git stash)}, $a[(git stash)]) it stays in the word, and its text runs as a substitution ('inline'); after a
  // method name ($s.Replace(, 'a'.Split(, [IO.File]::WriteAllText() it is the call's and stays in the word
  // ('method'); after any other word it opens a group ('group'), as PowerShell reads it: a(git stash), $f=(git stash),
  // $f=@(git stash), -Path:(git stash), 'a',(git stash) and ,@(git stash) run git stash.
  // The word's source as written decides: the member name ends it outside quotes ('b.c'(x) is a text and a group), a
  // leading . follows a ) ((Get-Date).AddDays(1), not ./x.ps1(x)), and a [type] starts an expression (at the start
  // of a statement or after $x =; an argument [x].y(x) is a word and a group).
  let inlineGroupEnd = -1;
  const gluedParenKind = index => {
    if (wordNesting > 0) return 'inline';
    const source = text.slice(wordStart, index);
    if (!POWERSHELL_METHOD_WORD.test(source) || !POWERSHELL_METHOD_SOURCE_START.test(source)) return 'group';
    if (source.startsWith('.') && text[wordStart - 1] !== ')') return 'group';
    // ((git tag)[0].Trim('* '))
    if (source.startsWith('[') && text[wordStart - 1] !== ')' && !atExpressionStart()) return 'group';
    return 'method';
  };
  // the words of the PowerShell statement being read, without the target and operator of an assignment
  const statementValueWords = () => {
    const { words } = levels[levels.length - 1];
    const assignment = powershellAssignment(words);
    return assignment ? assignment.valueTokens : words;
  };
  // bash: the word being read is a keyword at the start of a statement, so a ( glued to it opens a subshell; not the () of a
  // function (time() { ... }) and no pattern (ls !(a|b)).
  const isGluedKeyword = next => {
    if (!posix || wordQuoted || next === ')' || !GROUP_AFTER_KEYWORDS.has(word)) return false;
    const last = tokens[tokens.length - 1];
    return !last || (last.type === 'op' ? SEPARATOR_OPS.has(last.value) : GROUP_AFTER_KEYWORDS.has(last.value));
  };
  // PowerShell reads the statement's next word as an expression: nothing came before it in the statement but an
  // assignment and casts ($x = [IO.File]::ReadAllText(...), [void] [IO.File]::WriteAllText(...)).
  const atExpressionStart = () => statementValueWords().every(token => !token.quoted && POWERSHELL_CAST_WORD.test(token.value));
  // PowerShell: a # glued to the word being read starts a comment where the word has ended: after a , or a quoted text, and
  // in an expression after a variable, a ] or an operator ($x = $y# note, not Write-Output $x#y).
  const startsGluedComment = index => {
    const source = text.slice(wordStart, index);
    if (/^(['"])[\s\S]*\1$|,$/.test(source)) return true;
    const written = levels[levels.length - 1].words;
    if (source === '=') return written.length === 1 && written[0].value.startsWith('$');
    const afterOperator = written.length > 0 && /^(?:\$|\d)/.test(statementValueWords()[0]?.value || '') && /^[-+*/%]$/.test(written.at(-1).value);
    return /^\$[\w:.]+$|[\]'"]$/.test(source) && (atExpressionStart() || afterOperator);
  };
  // PowerShell: whether a { glued to the word being read is part of it. One in an argument of a command stays, so the
  // words after its } stay the command's (rg [0-9]{3} .env), and its text is checked as a block of its own
  // (argumentBrace); so do an empty {} (xargs -I{}) and WORD_BRACE_BEFORE's, which hold no block. Any other one ends the
  // word and opens a block: try{ }, else{ }, function f{ }, $sb={ }, %{ }, .{ }, $x.ForEach({ }), a hashtable key's
  // e={ }, ForEach-Object -Process{ }.
  const holdsNoBlock = index => WORD_BRACE_BEFORE.test(text[index - 1]) || text[index + 1] === '}';
  const bracesStayInWord = index => {
    if (holdsNoBlock(index)) return true;
    if (atExpressionStart() || keywordStatement(levels[levels.length - 1])) return false;
    if (groups[groups.length - 1] === 'word-brace' && HASHTABLE_KEY_START.test(word)) return false;
    return !(/^-\w+$/.test(word) && ITEM_BLOCK_COMMANDS.has(commandName(statementValueWords()[0].value)));
  };
  // the outermost { } in an argument whose text is a block of its own: where the text starts, and the groups around it
  let argumentBrace = null;
  // A substitution that only prints the home folder ($(cygpath -u ~), `echo ~`, PowerShell (Resolve-Path ~).Path)
  // becomes ~ in its word, so the path glued to it is read as a home path. `open` is the ( or backtick; the index of
  // the text after the substitution, or -1 when it is no such substitution. `start` ($ or the opener) is in `masked`
  // already.
  const takeHomeSubstitution = (start, open) => {
    const end = homeSubstitutionEnd(text, open, dialect);
    if (end < 0) return -1;
    word += '~';
    inWord = true;
    masked += text.slice(start + 1, end).replace(/[^\n]/g, ' ');
    return end;
  };
  // The substitution stays in its word as written; its command text goes to `substitutions`, blanked in `masked`.
  const takeSubstitution = index => {
    const homeEnd = takeHomeSubstitution(index, text[index] === '`' ? index : index + 1);
    if (homeEnd >= 0) return homeEnd - 1;
    const { end, body } = readSubstitution(text, index, dialect, quote !== null);
    wordRefs.push({ offset: word.length, kind: 'substitution', body, length: end + 1 - index, quoted: quote !== null });
    addSubstitution(body);
    // kept as written in the word, and listed: bash replaces it by its output before the program starts
    wordExpansions.push(text.slice(index, end + 1));
    word += text.slice(index, end + 1);
    inWord = true;
    masked += text.slice(index + 1, end + 1).replace(/[^\n]/g, ' ');
    return end;
  };
  let powershellHomeEnd = -1;
  const isInQuotedExpansion = quotedExpansionReader(text);
  for (let index = 0; index < text.length; index++) {
    const char = text[index];
    const next = text[index + 1];
    position = index;
    if (!inWord) wordStart = index;
    if (quote) {
      masked += char === '\n' ? '\n' : ' ';
      // bash: \" \\ \$ \` inside "..." (so "\`x\`" and "\$(x)" run nothing), and \ before a newline drops both;
      // PowerShell: the backtick escapes inside "..."
      const quotedEscape = quote === '"' && (posix ? char === '\\' && next !== undefined && POSIX_QUOTED_ESCAPES.includes(next)
        : dialect === 'powershell' && char === '`' && next !== undefined);
      const ownsQuote = posix && quote === '"' && isInQuotedExpansion(index);
      if (ownsQuote && char === '"') continue;
      if (normalizedQuote(char, dialect) === quote) {
        if (dialect === 'powershell' && normalizedQuote(next, dialect) === quote) {
          // PowerShell: '' and "" inside a text of the same quotes are one quote of the text ('& ''C:\a b\git.exe'' stash')
          word += next;
          masked += ' ';
          index++;
          continue;
        }
        quote = null;
        ansiQuote = false;
      } else if (ansiQuote && char === '\\' && next !== undefined) {
        const decoded = decodeAnsiEscape(text, index);
        word += decoded.text;
        masked += ' '.repeat(decoded.length - 1);
        index += decoded.length - 1;
      } else if (quotedEscape) {
        const unicode = powershellUnicodeEscape(text, index, dialect);
        const lineContinues = posix && next === '\n';
        word += unicode ? unicode.text : lineContinues ? '' : next;
        masked += lineContinues ? '\n' : ' '.repeat(unicode ? unicode.length - 1 : 1);
        index += unicode ? unicode.length - 1 : 1;
      } else if (quote === '"' && opensQuotedSubstitution(text, index, dialect)) {
        index = takeSubstitution(index);
      } else {
        if (quote === '"' && dialect !== 'cmd' && char === '$' && VARIABLE_START.test(next || '')) {
          wordRefs.push({ offset: word.length, kind: 'variable', quoted: true });
        }
        word += char;
      }
      continue;
    }
    if (char === '-' && dialect === 'powershell' && !inWord && /^--%(?:\s|$)/.test(text.slice(index, index + 4)) && statementValueWords().length > 0) {
      // cmd /c --% rmdir /s /q x: the rest of the line goes to the program as it is
      const end = stopParsedEnd(text, index);
      for (const token of nativeWords(text, index + '--%'.length, end)) {
        tokens.push(token);
        noteWord(token);
      }
      masked += text.slice(index, end).replace(/"[^"]*"?/g, blankText);
      index = end - 1;
      continue;
    }
    masked += quoteChars.includes(char) ? ' ' : char;
    const canStartHeredoc = posix && char === '<' && next === '<' && text[index + 2] !== '<' && !inExpansion();
    const heredocStart = canStartHeredoc ? parseHeredocStart(text, index) : null;
    const continuesLine = char === escapeChar && (next === '\n' || (next === '\r' && text[index + 2] === '\n'));
    // bash drops an unquoted backslash before any character (g\it runs git); PowerShell and cmd drop their escape
    const escapes = char === escapeChar && next !== undefined;
    if (quoteChars.includes(char)) {
      // bash $'...' (escapes decoded) and $"...": the $ is not part of the word
      if (posix && dollarIndex === index - 1 && word.endsWith('$')) {
        word = word.slice(0, -1);
        ansiQuote = char === "'";
      }
      quote = normalizedQuote(char, dialect);
      inWord = true;
      if (dialect === 'powershell' && !wordQuoted) quotedFrom = word.length;
      wordQuoted = true;
    } else if (continuesLine) {
      // escape-newline (bash \, PowerShell `, cmd ^) continues the line
      const skipped = next === '\n' ? 1 : 2;
      maskShifts.push({ at: masked.length, count: skipped });
      index += skipped;
    } else if (escapes) {
      // the escape character leaves the masked text too, so --no-ver\ify still reads --no-verify
      const unicode = powershellUnicodeEscape(text, index, dialect);
      const escaped = unicode ? unicode.text : next;
      const consumed = unicode ? unicode.length : 2;
      word += escaped;
      masked = masked.slice(0, -1) + escaped;
      maskShifts.push({ at: masked.length - escaped.length, count: consumed - escaped.length });
      inWord = true;
      index += consumed - 1;
    } else if (posix && char === '`') {
      masked = `${masked.slice(0, -1)} `;
      index = takeSubstitution(index);
    } else if (dialect === 'powershell' && char === '@' && normalizedQuote(next, dialect) !== null
      && (!inWord || HERE_STRING_AFTER_WORD.test(word)) && hereStringStartsLine(text, index + 2)) {
      // PowerShell here-string @'...'@ / @"..."@ (also glued: $s=@', 'x',@'): its body is literal text (no quote
      // inside it desyncs the lexer) and the word's value (git @'<line>stash<line>'@ runs git stash); @" interpolates,
      // so each $( ) in the body not escaped by a backtick is analysed as a command.
      const here = parsePowershellHereString(text, index);
      if (here.interpolated) {
        for (let scan = here.bodyStart; scan < here.bodyEnd; scan++) {
          if (text[scan] === '`') {
            scan++;
          } else if (text[scan] === '$' && text[scan + 1] === '(') {
            const close = closingParen(text, scan + 1, dialect);
            addSubstitution(text.slice(scan + 2, close));
            scan = close;
          }
        }
      }
      word += text.slice(here.bodyStart, here.bodyEnd).replace(/\r?\n$/, '');
      inWord = true;
      wordQuoted = true;
      masked += text.slice(index + 1, here.end).replace(/[^\n]/g, ' ');
      index = here.end - 1;
    } else if (posix && groups[groups.length - 1] === 'brace' && char === '$' && next === '(' && !isArithmetic(text, index)) {
      // ${1:-$(fs=(a b); cat "${fs[@]}")}: a text of its own, as in quotes, so a ) of its fs=( ) or case label ends nothing here
      masked = `${masked.slice(0, -1)} `;
      index = takeSubstitution(index);
    } else if (groups[groups.length - 1] === 'brace' && BRACE_TEXT.includes(char)) {
      // ${line%% #*}, ${x:-a b}, PowerShell ${env:ProgramFiles(x86)}: text of the word up to the }
      masked = `${masked.slice(0, -1)} `;
      if (/\s/.test(char)) wordMarks.push({ offset: word.length, kind: 'blank' });
      word += char;
      inWord = true;
    } else if (char === '#' && dialect !== 'cmd' && (!inWord || (dialect === 'powershell' && startsGluedComment(index)))) {
      // a comment runs to the end of the line
      pushWord();
      let lineEnd = text.indexOf('\n', index);
      if (lineEnd < 0) lineEnd = text.length;
      masked += ' '.repeat(lineEnd - index - 1);
      comments.push({ start: index, end: lineEnd });
      index = lineEnd - 1;
    } else if (dialect === 'powershell' && char === '<' && next === '#' && !inWord) {
      // PowerShell block comment <# ... #>
      const closer = text.indexOf('#>', index + 2);
      const commentEnd = closer < 0 ? text.length : closer + 2;
      masked += text.slice(index + 1, commentEnd).replace(/[^\n]/g, ' ');
      comments.push({ start: index, end: commentEnd });
      index = commentEnd - 1;
    } else if (char === ' ' || char === '\t' || char === '\r') {
      pushWord();
    } else if (char === '\n') {
      pushOp('\n');
      // an unclosed $[ or ${ ends with its line
      for (let position = groups.length - 1; position >= 0; position--) {
        if (groups[position] === 'arithmetic-bracket' || groups[position] === 'brace') {
          groups.splice(position, 1);
          groupOpeners.splice(position, 1);
        }
      }
      // the body of a heredoc is data, not commands
      const bodyEnd = skipHeredocBodies(text, index + 1, pendingHeredocs, groups.includes('group'));
      masked += text.slice(index + 1, bodyEnd).replace(/[^\n]/g, ' ');
      index = bodyEnd - 1;
    } else if (heredocStart) {
      // cat<<EOF: the word before ends at the operator
      pushWord();
      pendingHeredocs.push(heredocStart);
      tokens.push({ type: 'heredoc', heredoc: heredocStart });
      masked += ' '.repeat(heredocStart.length - 1);
      index += heredocStart.length - 1;
    } else if (posix && char === '<' && next === '<' && text[index + 2] === '<') {
      // here-string: the next word is fed to the command's input
      masked += '<<';
      index += 2;
      pushOp('herestring');
    } else if (posix && (char === '<' || char === '>') && next === '(') {
      // process substitution <( ) and >( ): a command group like $( )
      openGroup('group');
      masked += next;
      index++;
      // process: bash <(curl ...) runs the group's output as its script (processSubstitutionScript)
      pushOp('$(', { process: char });
    } else if (opensInputRedirect(text, index, dialect) && !inExpansion()) {
      // <file and 0<file feed the file to the command's input; <&3 duplicates a descriptor
      const fdPrefix = inWord && !wordQuoted && word !== '&' && REDIRECT_PREFIX[dialect].test(word);
      if (fdPrefix) {
        word = '';
        inWord = false;
      } else {
        pushWord();
      }
      if (next === '&' && isDuplicationTarget(text, index + 2)) {
        let cursor = index + 2;
        while (/[\d-]/.test(text[cursor] || '')) cursor++;
        masked += text.slice(index + 1, cursor);
        index = cursor - 1;
        pushOp('dup');
      } else {
        pushOp('input');
      }
    } else if (char === '>') {
      // inside (( )), $(( )), $[ ] and ${ } > is no redirection
      if (inExpansion()) {
        word += char;
        inWord = true;
        continue;
      }
      // 2>f and &>f: the word before is part of the operator; x>f: the word before is an argument
      // (PowerShell's *>f writes every stream)
      const fdPrefix = inWord && !wordQuoted && REDIRECT_PREFIX[dialect].test(word);
      // 2>f leaves the output itself where it was
      const keepsOutput = fdPrefix && !['1', '&', '*'].includes(word);
      if (fdPrefix) {
        word = '';
        inWord = false;
      } else {
        pushWord();
      }
      let cursor = index + 1;
      // >> appends, >| overrides noclobber
      if (text[cursor] === '>' || text[cursor] === '|') cursor++;
      if (text[cursor] === '&' && isDuplicationTarget(text, cursor + 1)) {
        // fd duplication such as 2>&1: no file target
        cursor++;
        while (/[\d-]/.test(text[cursor] || '')) cursor++;
        masked += text.slice(index + 1, cursor);
        index = cursor - 1;
        pushOp('dup');
      } else {
        // >&file writes both streams to the file
        if (text[cursor] === '&') cursor++;
        masked += text.slice(index + 1, cursor);
        index = cursor - 1;
        pushOp('redir', { keepsOutput });
      }
    } else if (char === '&') {
      if (next === '>' && (!inWord || posix)) {
        // (bash: git&>f too)
        pushWord();
        word = '&';
        inWord = true;
        wordStart = index;
      } else if (next === '&') {
        masked += next;
        index++;
        pushOp('&&');
      } else {
        pushOp('&');
      }
    } else if (char === '|') {
      if (next === '|' || next === '&') {
        masked += next;
        index++;
        pushOp(next === '|' ? '||' : '|&');
      } else {
        pushOp('|');
      }
    } else if (char === ';') {
      pushOp(';');
    } else if (char === '$' && next === '(') {
      // $(( is bash arithmetic; PowerShell and cmd have none, so their > stays a redirect
      const opensArithmetic = posix && text[index + 2] === '(';
      const homeEnd = opensArithmetic ? -1 : takeHomeSubstitution(index, index + 1);
      if (homeEnd >= 0) {
        index = homeEnd - 1;
        continue;
      }
      // glued: the $( continues a word (x=$(...), a$(...)); its ) records the text inside and what follows it
      const glued = inWord;
      const opener = pushOp('$(', { start: index, glued, arithmetic: opensArithmetic, body: null });
      openGroup(opensArithmetic ? 'arithmetic' : 'group', opener);
      masked += next;
      index++;
      if (opensArithmetic) {
        masked += '(';
        index++;
        pushOp('(');
      }
    } else if (posix && char === '$' && next === '[' && closesOnLine(text, index + 2, ']')) {
      openGroup('arithmetic-bracket');
      masked += next;
      word += '$[';
      inWord = true;
      index++;
    } else if (posix && char === '[' && inWord && opensShiftIndex(text, index)) {
      openGroup('arithmetic-bracket');
      word += char;
    } else if (char === ']' && groups[groups.length - 1] === 'arithmetic-bracket') {
      closeGroup();
      word += char;
      inWord = true;
    } else if (dialect !== 'cmd' && opensParameterExpansion(text, index)) {
      // ${x/<</y}: a parameter expansion, no heredoc or redirection inside; in PowerShell a variable, any text its name
      openGroup('brace');
      masked += next;
      wordRefs.push({ offset: word.length, kind: 'variable', quoted: false });
      wordMarks.push({ offset: word.length, kind: 'open' });
      word += '${';
      inWord = true;
      index++;
    } else if (char === '}' && groups[groups.length - 1] === 'brace') {
      closeGroup();
      wordMarks.push({ offset: word.length, kind: 'close' });
      word += char;
      inWord = true;
    } else if (char === '{' && !inExpansion() && (!inWord || (dialect === 'powershell' && !bracesStayInWord(index)))
      && (dialect === 'powershell' || next === undefined || /[\s(]/.test(next))) {
      // a command group or script block: { git stash; } in bash, ForEach-Object { git stash } in PowerShell.
      // A glued { stays part of the word in bash (brace expansion {a,b}); in PowerShell see bracesStayInWord.
      openGroup('block');
      pushOp('{');
    } else if (char === '}' && groups[groups.length - 1] === 'block') {
      // pushOp first flushes the pending word, so git stash} closes the block after the stash word
      closeGroup();
      pushOp('}');
    } else if (char === ')' && dialect === 'powershell' && levels[levels.length - 1].wordParens > 0) {
      // the ) of a ( that stays in its word ($s.Replace('a', 'b'), see gluedParenKind): no group closes
      levels[levels.length - 1].wordParens--;
      pushOp(char, { opener: null, gluedAfter: next !== undefined && !/[\s;&|()<>]/.test(next), wordParen: true });
    } else if (char === ')') {
      const closesArithmetic = groups[groups.length - 1] === 'arithmetic' && next === ')';
      const opener = closeGroup();
      const end = closesArithmetic ? index + 1 : index;
      if (opener) opener.body = text.slice(opener.start + 2, end);
      // gluedAfter: a word starts right after the ) and continues the word of the substitution ($(echo gi)t)
      // or the text of the ${ } it stands in goes on (${x:-$(date) y})
      const after = text[end + 1];
      const closing = { opener, gluedAfter: after !== undefined && (!/[\s;&|()<>]/.test(after) || groups[groups.length - 1] === 'brace') };
      pushOp(char, closesArithmetic ? {} : closing);
      if (closedLevel && closedLevel.listStart >= 0) closeList(closedLevel, next !== undefined && !LITERAL_GROUP_FOLLOWERS.test(next));
      if (closesArithmetic) {
        masked += next;
        index++;
        pushOp(')', closing);
      }
    } else if (char === '@' && next === '(' && dialect === 'powershell' && (!inWord || gluedParenKind(index) === 'group')) {
      // a PowerShell array @( ) is a command group like ( ), glued to a word too (see gluedParenKind; closeList for
      // a list of literals)
      openGroup('group');
      pushOp('@(');
      masked += next;
      index++;
    } else if (char === '(' && dialect === 'powershell' && inWord && !POWERSHELL_CAST_WORD.test(word)
      && (parenKind = gluedParenKind(index)) !== 'group') {
      // a ( in a word's brackets or a method call's (see gluedParenKind): the text of one in brackets runs, once for
      // the outermost such ( so nested ones are not read again here. A method call in an argument (git 'stash'.Trim())
      // gives a value the hook cannot read: the word is marked (see withComputedMethodCalls).
      if (parenKind === 'method' && !atExpressionStart()) wordMethodCall = true;
      if (wordNesting > 0 && index > inlineGroupEnd) {
        inlineGroupEnd = closingParen(text, index, dialect);
        addSubstitution(text.slice(index + 1, inlineGroupEnd));
      }
      levels[levels.length - 1].wordParens++;
      wordOpenCalls++;
      wordNesting++;
      word += char;
    } else if (char === '(' && !posix && !inWord && (powershellHomeEnd = takeHomeSubstitution(index, index)) >= 0) {
      // PowerShell (Resolve-Path ~) and (Resolve-Path ~).Path print the home folder: ~ in the word
      index = powershellHomeEnd - 1;
    } else if (char === '(' && (!inWord || (posix && next === '(') || isGluedKeyword(next)
      || (!posix && POWERSHELL_CAST_WORD.test(word)) || dialect === 'powershell')) {
      // (( also opens arithmetic when glued to a word: for((i=0; ...)), if((x << y)); bash only.
      // In PowerShell/cmd a [type] cast glued before ( wraps a command group: [void](git stash); PowerShell opens one
      // after any word but a method name or the word's own brackets (gluedParenKind)
      const opensArithmetic = posix && next === '(';
      openGroup(opensArithmetic ? 'arithmetic' : 'group');
      pushOp(char);
      if (opensArithmetic) {
        masked += next;
        index++;
        pushOp('(');
      }
    } else {
      if (char === '$') {
        dollarIndex = index;
        if (dialect !== 'cmd' && VARIABLE_START.test(next || '')) wordRefs.push({ offset: word.length, kind: 'variable', quoted: false });
      }
      // a { outside quotes and outside ${ }: bash's brace expansion {a,b} (PowerShell and cmd have none)
      if (char === '{' && posix) wordBraces = true;
      if (char === '(' && posix && ARRAY_NAME.test(word)) wordStartsArray = true;
      if (dialect === 'powershell') {
        if (char === ',' && wordNesting === 0) wordCommas.push(word.length);
        if (char === '{') {
          if (!argumentBrace && !holdsNoBlock(index)) argumentBrace = { start: index + 1, depth: groups.length };
          openGroup('word-brace');
        } else if (char === '}' && groups[groups.length - 1] === 'word-brace') {
          closeGroup();
          if (argumentBrace && groups.length <= argumentBrace.depth) {
            addSubstitution(text.slice(argumentBrace.start, index), true);
            argumentBrace = null;
          }
        }
        if ('([{'.includes(char)) wordNesting++;
        else if (']}'.includes(char)) wordNesting = Math.max(0, wordNesting - 1);
      }
      word += char;
      inWord = true;
    }
  }
  position = text.length;
  pushWord();
  return { tokens, masked, aligned: alignedMask(masked, maskShifts), substitutions, comments };
}

// The substitutions the words of a token list hold.
const bodiesOf = tokens => tokens.flatMap(token => token.bodies || []);

// The parts of a word between the commas at `offsets` (a,b, -> a, b and an empty last part).
function splitAtOffsets(word, offsets) {
  const parts = [];
  let from = 0;
  offsets.forEach(offset => {
    parts.push(word.slice(from, offset));
    from = offset + 1;
  });
  parts.push(word.slice(from));
  return parts;
}

// The list items a PowerShell word holds (a,b and '.env','x.txt' hold two; a, ends in an empty item that a comma
// joins to the next word), or null for a word that is no list or whose value changed after the lexer split it.
function listItemsOf(token) {
  return token.items && token.items.join(',') === token.value ? token.items : null;
}

// PowerShell words as the shell binds them: the words a comma joins ('reset', '--hard' or a.txt ,b.txt) are one
// value. One entry per value: the words it takes (`count`), its items (empty ones dropped) and whether it is a list.
// A word's comma is one its lexer items show: its first item is empty when it starts with a comma, its last when it
// ends with one; a list word joined by the lexer (`literalList`) has neither.
function commaRuns(tokens) {
  const runs = [];
  let joinsNext = false;
  for (const token of tokens) {
    const parts = listItemsOf(token) || [token.value];
    const commaParts = !token.literalList && parts.length > 1;
    const run = joinsNext || (commaParts && parts[0] === '' && runs.length > 0) ? runs[runs.length - 1] : null;
    const items = parts.filter(part => part !== '');
    if (run) {
      run.count++;
      run.items.push(...items);
      run.list = true;
    } else {
      runs.push({ count: 1, items, list: parts.length > 1 || Boolean(token.literalList) });
    }
    joinsNext = commaParts && parts[parts.length - 1] === '';
  }
  return runs;
}

// The arguments of a PowerShell command as it binds them (see commaRuns): { value, items, words, fromGroup } with the
// items of a list (null for a plain word), the words it takes as written and whether its first word is a literal of
// a group after the command (see withGroupArguments); a list's value is its items joined by commas.
function powershellArguments(argTokens) {
  const bound = [];
  let position = 0;
  for (const run of commaRuns(argTokens)) {
    const token = argTokens[position];
    const value = run.list && run.count > 1 ? run.items.join(',') : token.value;
    const words = argTokens.slice(position, position + run.count).map(word => word.value);
    bound.push({ value, items: run.list ? run.items : null, words, fromGroup: Boolean(token.fromGroup) });
    position += run.count;
  }
  return bound;
}

// The items of a ( ) or @( ) whose words (`content`) are only literals: quoted texts, numbers and variables joined by
// commas, ; or line breaks, and lists of that kind already joined into one word (@(@('a'), 'b')); null when it holds
// anything else (a command, an operator, a group, two literals with no comma between them). `text` is the lexed text,
// where each word's source is read.
function literalListItems(content, text) {
  const items = [];
  let statement = [];
  const endStatement = () => {
    const runs = commaRuns(statement);
    statement = [];
    if (runs.length > 1) return false;
    if (runs.length === 1) items.push(...runs[0].items);
    return true;
  };
  for (const token of content) {
    if (token.type === 'op' && (token.value === ';' || token.value === '\n')) {
      if (!endStatement()) return null;
      continue;
    }
    if (token.type !== 'word' || !isLiteralWord(token, text)) return null;
    statement.push(token);
  }
  return endStatement() ? items : null;
}

// A word of a PowerShell list that is only literals (see LITERAL_LIST_WORD), or a list the lexer joined.
function isLiteralWord(token, text) {
  if (token.literalList) return true;
  if (token.computedList) return false;
  const source = text.slice(token.start, token.end).replace(SMART_SINGLE_QUOTES, "'").replace(SMART_DOUBLE_QUOTES, '"')
    .replace(LITERAL_HERE_STRING, "''");
  return LITERAL_LIST_WORD.test(source);
}

// The literal items one word of a PowerShell ( ) holds ('reset', gives reset; a computed list word the literals it
// holds), for the reading of a Start-Process list with its literals only (see analyzeCommand); none for any other word.
function literalWordItems(token, text) {
  if (token.type !== 'word') return [];
  if (token.computedList) return token.literalItems;
  if (!isLiteralWord(token, text)) return [];
  return (listItemsOf(token) || [token.value]).filter(item => item !== '');
}

function statementStartsProcess(words) {
  const wordTokens = words.filter(token => token.type === 'word');
  const assignment = powershellAssignment(wordTokens);
  const valueTokens = assignment ? assignment.valueTokens : wordTokens;
  // the dot-source operator runs the command after it: . Start-Process git, $p = . saps git
  const dotSourced = valueTokens.length > 1 && !valueTokens[0].quoted && valueTokens[0].value === '.';
  const first = valueTokens[dotSourced ? 1 : 0];
  return Boolean(first) && START_PROCESS_COMMANDS.has(commandName(first.value));
}

// A single < (no heredoc or here-string <<) is input redirection in bash and cmd; PowerShell has none.
// The word before < or > that names the descriptor it redirects: 2>f, bash's 10>f and {fd}>f; & and PowerShell's * for both streams.
const REDIRECT_PREFIX = { posix: /^(?:\d+|&|\{[A-Za-z_]\w*\})$/, powershell: /^[\d&*]$/, cmd: /^[\d&]$/ };

function opensInputRedirect(text, index, dialect) {
  if (dialect === 'powershell' || text[index] !== '<') return false;
  return text[index + 1] !== '<' && text[index - 1] !== '<';
}

// Inside "...": bash runs `...` and $( ) (not $(( arithmetic)), PowerShell runs $( ); cmd has neither.
function opensQuotedSubstitution(text, index, dialect) {
  const char = text[index];
  if (dialect === 'posix' && char === '`') return true;
  if (dialect === 'cmd' || char !== '$' || text[index + 1] !== '(') return false;
  return !(dialect === 'posix' && text[index + 2] === '(');
}

// The operators that take the next word, and the command's list its text goes to.
const WORD_OPERATORS = new Map([['redir', 'redirectTargets'], ['input', 'inputs'], ['herestring', 'hereStrings']]);

// The word a $( ) or $(( )) stands for, as the lexer gives one in quotes or backticks: its text, listed as an expansion.
// `group`: its commands are among the line's commands too.
function substitutionWord(opener) {
  const body = opener.body ?? '';
  const value = `$(${body})`;
  return { type: 'word', value, quoted: false, expansions: [value], refs: [{ offset: 0, kind: 'substitution', body, length: value.length }],
    braces: false, start: opener.start, end: opener.start + value.length, group: true };
}

// Glues `piece` to the end of the word `token` (x=$(...), $(...)/x).
function appendToWord(token, piece) {
  const offset = token.value.length;
  token.value += piece.value;
  token.quoted = token.quoted || piece.quoted;
  piece.expansions.forEach(expansion => token.expansions.push(expansion));
  const shifted = marks => marks.map(mark => ({ ...mark, offset: mark.offset + offset }));
  token.refs.push(...shifted(piece.refs));
  if (piece.expansionMarks) token.expansionMarks = [...(token.expansionMarks || []), ...shifted(piece.expansionMarks)];
  token.braces = token.braces || piece.braces;
  token.group = token.group || piece.group;
  token.end = piece.end;
}

// The ) of a case pattern inside a $( ) is read as the end of the $( ): the words after it are a command in the case.
const endsInCasePattern = body => /\bcase\s/.test(body) && /\sin\s/.test(body) && !/\besac\b/.test(body);

// One name for the operators that join two commands: the operator, or 'mixed' for several different ones.
const linkOf = operators => (operators.length > 0 && operators.every(operator => operator === operators[0]) ? operators[0] : 'mixed');

// The tokens of a bash text without what the lexer takes for operators where bash reads a pattern or a value: the labels of
// a case ... esac (wc|bat), the | ( ) < > && and || inside [[ ]], and the line breaks between the values of an array. A word
// after them is no command. What stands in a $( ) there is a command and stays.
function withoutPatternOperators(tokens) {
  if (!tokens.some(token => token.startsArray || token.value === 'case' || token.value === '[[')) return tokens;
  const kept = [];
  // 'label', 'test', 'array' or null (commands), the case ... esac open, and the ( open in a pattern; one frame per open ( or $(
  let frame = { reads: null, openCases: 0, parens: 0 };
  const outerFrames = [];
  let previous = null;
  const startsStatement = () => !previous || (previous.type === 'op' ? SEPARATOR_OPS.has(previous.value) : STATEMENT_KEYWORDS.has(previous.value));
  const readWord = token => {
    if (frame.reads === 'label' && token.value !== 'esac') {
      if (/^[^()]*\([^()]*$/.test(token.value) && !token.quoted) frame.parens++;
      return false;
    }
    if (frame.reads === 'label') Object.assign(frame, { reads: null, openCases: frame.openCases - 1 });
    else if (frame.reads === 'test' && token.value === ']]') frame.reads = null;
    else if (frame.reads === null && token.value === 'esac' && startsStatement() && frame.openCases > 0) frame.openCases--;
    else if (frame.reads === null && token.value === 'case' && startsStatement()) frame.reads = 'case';
    else if (frame.reads === 'case' && token.value === 'in') Object.assign(frame, { reads: 'label', openCases: frame.openCases + 1, parens: 0 });
    else if (frame.reads === null && token.value === '[[' && startsStatement()) frame.reads = 'test';
    else if (frame.reads === null && token.startsArray) frame.reads = 'array';
    return true;
  };
  const readOperator = token => {
    const { value } = token;
    if (value === '$(' || (GROUP_OPENERS.has(value) && !['label', 'test'].includes(frame.reads))) {
      outerFrames.push(frame);
      frame = { reads: null, openCases: 0, parens: 0 };
      return true;
    }
    if (frame.reads === 'test') return !['|', '||', '&&', '(', ')', 'redir', 'input', '\n'].includes(value);
    if (frame.reads === 'array') {
      if (value === ')') frame.reads = null;
      return value !== '\n';
    }
    if (frame.reads === 'label') {
      if (value === '(' && previous && previous.value !== '(' && previous.value !== ')') return false;
      if (value === ')' && frame.parens > 0) frame.parens--;
      else if (value === ')') frame.reads = null;
      return value === '\n' || (value === ')' && frame.reads === null);
    }
    if (value === ')' && frame.openCases === 0 && outerFrames.length > 0) frame = outerFrames.pop();
    else if (value === ';' && previous?.value === ';' && frame.openCases > 0) Object.assign(frame, { reads: 'label', parens: 0 });
    return true;
  };
  for (const token of tokens) {
    const keeps = token.type === 'word' ? readWord(token) : token.type !== 'op' || readOperator(token);
    if (keeps) kept.push(token);
    previous = token;
  }
  return kept;
}

// Groups tokens into simple commands: words, redirection targets, heredocs and here-strings. `before` and `after`
// name the separator joining a command to its neighbours: one operator, 'mixed' for several different ones, 'start'/'end'.
// `bodies` are the quoted "$( )" and `...` among a command's words, which run right before it.
// `opensBefore` and `closesAfter` count the posix ( ) subshells that open right before a command and close right
// after it (a 'mixed' link hides them).
// A bash command goes on after a $( ) among its words: git reset $(git merge-base a b) --hard is one command with the
// $( ) as a computed word, then the commands inside the $( ). `endOperators` are the operators after its last word, and
// the command after it has `afterOuter`: the index of that outer command, and how many of its own `beforeOperators`
// stand before the outer command's end. When nothing follows the ), no word is added: the $( after the command (its
// `after`) tells the checks that a computed word comes there, and `lastGroup` is that word (`lastGroupJoins`: glued to
// the word before it). The first word after a ) with
// nothing glued to it has `afterGroup` (see commandsInArguments).
function splitCommands(lexed, dialect = 'posix') {
  const tokens = dialect === 'posix' ? withoutPatternOperators(lexed) : lexed;
  const newCommand = () => ({ words: [], redirectTargets: [], redirectTokens: [], inputs: [], inputTokens: [], heredocs: [],
    hereStrings: [], bodies: [], before: 'start', after: 'end', opensBefore: 0, closesAfter: 0 });
  const isSubstitution = token => dialect === 'posix' && token.type === 'op' && token.value === '$(' && token.start !== undefined;
  const all = [];
  let current = newCommand();
  // after the ) of a $( ) `current` is the outer command again: { used: something follows the ) }; else null
  let goesOn = null;
  // the computed word of that $( ), added once something follows it: { word, body, joins: the word it is glued to }
  let pending = null;
  // a ) of the outer command is right before here, with nothing glued to it: the next word gets `afterGroup`
  let afterGroup = false;
  // where the last word went ({ token, texts, index }: `texts` lists a redirect's or an input's text), whether the next
  // word or $( is glued to it, and the redirect that the $( right after it fills
  let lastSlot = null;
  let glueNext = false;
  let awaited = null;
  // one entry per open ( or $( : bash runs the output of a $( ) that stands where a command name goes ($(echo git) push),
  // so the command after its ) starts with that computed word (`namesCommand`); any other $( ) belongs to `outer`
  const groups = [];
  // the commands whose name is among their words: a later $( ) of theirs names none
  const named = new Set();
  const tracker = subshellTracker();
  let previousOp = null;
  // { } blocks open around the current command; with the ( ) and $( ) frames: its groupDepth (an assignment in a
  // group may not run, or runs in a subshell)
  let blockDepth = 0;
  const appendToSlot = piece => {
    appendToWord(lastSlot.token, piece);
    if (lastSlot.texts) lastSlot.texts[lastSlot.index] = lastSlot.token.value;
  };
  const useOuter = () => {
    if (goesOn) goesOn.used = true;
    if (!pending) return;
    if (pending.joins) appendToWord(pending.joins, pending.word);
    else current.words.push(pending.word);
    pending = null;
  };
  const finishCommand = () => {
    if (pending) {
      current.lastGroup = pending.word;
      current.lastGroupJoins = Boolean(pending.joins);
    }
    if (pending && !glueNext && !pending.arithmetic) addLiteralOutput(current, pending.body, Boolean(pending.joins), dialect);
    pending = null;
    if (!goesOn) {
      tracker.finish(current);
      all.push(current);
    } else if (goesOn.used) {
      all.push({ goesOn: current });
    }
  };
  for (let index = 0; index < tokens.length; index++) {
    const token = tokens[index];
    if (token.type === 'op' && token.value === '{') blockDepth++;
    if (token.type === 'op' && token.value === '}') blockDepth = Math.max(0, blockDepth - 1);
    if (token.type === 'op' && SEPARATOR_OPS.has(token.value)) {
      const substitution = isSubstitution(token);
      if (dialect === 'posix' && token.value === '$(' && pending) useOuter();
      const slot = awaited || (substitution && (token.glued || glueNext) ? lastSlot : null);
      const mayName = substitution && !token.arithmetic && !slot && !named.has(current);
      // (read with the $( as a word: timeout $(x) takes it as its duration, npx -c $(x) and env -S git $(x) run it as
      // part of their command line; env -S git $(echo stash): an output the hook can read is an argument of that git)
      const wrapped = { text: null };
      const nameIndex = mayName ? commandStart([...current.words.map(word => word.value), '$('], wrapped) : -1;
      const namesCommand = mayName && (nameIndex === current.words.length || wrapped.text === '$('
        || (/ \$\($/.test(wrapped.text || '') && literalOutput(token.body ?? '', dialect) === null));
      if (mayName && nameIndex < current.words.length) named.add(current);
      // bash <(...): the command reads a file a <( ) group's output fills
      // (bash -s < <(...): with a < before it the group is the command's input)
      if (token.process === '<') Object.assign(current, { afterInputProcess: true, inputFromProcess: tokens[index - 1]?.value === 'input' });
      // cat x | tee >(bash): the command writes into the group, whose first command reads that output
      if (token.process === '>') current.afterOutputProcess = true;
      finishCommand();
      tracker.operator(token.value, previousOp);
      // (the ) of a PowerShell method call, $s.Replace('a', 'b'), is told apart for groupStatements: WORD_PAREN)
      all.push(token.wordParen ? WORD_PAREN : token.value);
      if (token.value === '$(' || token.value === '(' || token.value === '@(') {
        groups.push({ namesCommand, outer: substitution && !namesCommand ? current : null, slot, afterGroup });
      }
      const closed = token.value === ')' ? groups.pop() : null;
      const group = closed && token.opener ? closed : null;
      current = newCommand();
      goesOn = null;
      lastSlot = null;
      awaited = null;
      glueNext = false;
      afterGroup = false;
      if (group && (group.namesCommand || group.outer)) {
        const word = substitutionWord(token.opener);
        glueNext = Boolean(token.gluedAfter);
        if (group.outer && !endsInCasePattern(token.opener.body)) {
          current = group.outer;
          goesOn = { used: false };
          afterGroup = true;
        }
        if (group.namesCommand) {
          current.words.push(word);
          lastSlot = { token: word };
        } else if (group.slot && group.slot.texts) {
          lastSlot = group.slot;
          appendToSlot(word);
        } else if (goesOn) {
          const joins = group.slot ? group.slot.token : null;
          word.afterGroup = group.afterGroup && !joins && !token.opener.arithmetic;
          pending = { word, body: token.opener.body ?? '', joins, arithmetic: Boolean(token.opener.arithmetic) };
          lastSlot = { token: joins || word };
        } else {
          glueNext = false;
        }
      }
    } else if (token.type === 'word') {
      if (goesOn && !(glueNext && lastSlot.texts)) useOuter();
      if (token.bodies) current.bodies.push(...token.bodies);
      // (Get-Item x).Length: right after the )
      if (index > 0 && tokens[index - 1].gluedAfter) token.followsGroup = true;
      if (glueNext) {
        appendToSlot(token);
        // (> $(x)/a: the ) belongs to the redirect, the word after it does not)
        if (!lastSlot.texts) afterGroup = false;
      } else {
        if (afterGroup) token.afterGroup = true;
        afterGroup = false;
        if (current.words.length === 0) {
          tracker.firstWord(token.value);
          current.groupDepth = tracker.depth() + blockDepth;
        }
        current.words.push(token);
        lastSlot = { token };
      }
      glueNext = false;
    } else if (token.type === 'op' && WORD_OPERATORS.has(token.value)) {
      // > x, < x and <<< x take the next word; > $(echo src)/x.txt takes the $( )'s output with the word glued after it
      const source = tokens[index + 1];
      const opensSlot = token.value !== 'herestring' && Boolean(source) && isSubstitution(source);
      if (source && (source.type === 'word' || opensSlot)) {
        useOuter();
        const written = opensSlot ? { type: 'word', value: '', quoted: false, expansions: [], refs: [], braces: false } : source;
        if (source.bodies) current.bodies.push(...source.bodies);
        const texts = current[WORD_OPERATORS.get(token.value)];
        texts.push(written.value);
        if (token.value === 'redir') current.redirectTokens.push(written);
        // a computed target is no known one
        if (token.value === 'redir' && !token.keepsOutput) current.outputTarget = opensSlot ? undefined : written.value;
        if (token.value === 'input') current.inputTokens.push(written);
        lastSlot = { token: written, texts, index: texts.length - 1 };
        glueNext = false;
        if (opensSlot) awaited = lastSlot;
        else index++;
      } else if (dialect === 'powershell' && token.value === 'redir' && source && GROUP_OPENERS.has(source.value)) {
        // > (Join-Path a b): the group after this command makes the path (checkGroupWriteTargets)
        current.redirectsToGroup = true;
      }
    } else if (token.type === 'heredoc') {
      useOuter();
      current.heredocs.push(token.heredoc);
    } else if (token.value === 'dup') {
      // $(x)2>&1: nothing is glued after the ) but the duplication
      glueNext = false;
    }
    previousOp = token.type === 'op' ? token.value : null;
  }
  finishCommand();
  const commands = linkCommands(all);
  if (dialect === 'cmd') commands.forEach(plainCmdWords);
  return commands;
}

// The words of a cmd command made plain for commandStart: the @ before a command (@del x, do @rd /s /q x, @call @git push)
// only keeps cmd from printing the line and is no part of the name, an if condition with a blank after its == only
// (if %x%== 1 del y) becomes one word, and switches glued to the name (rd/s/q x, cmd/c x) become words of their own.
function plainCmdWords(command) {
  const { words } = command;
  const compared = words.findIndex(({ source }) => /[^=]==$/.test(source));
  if (compared > 0 && compared + 1 < words.length && words.slice(0, compared).some(({ value }) => /^@*if$/i.test(value))) {
    const [left, right] = words.slice(compared, compared + 2);
    words.splice(compared, 2, { ...left, value: left.value + right.value, source: left.source + right.source });
  }
  for (let from = 0; ;) {
    from += commandStart(words.slice(from).map(token => token.value), null, 'cmd');
    const token = words[from];
    const glued = token && CMD_GLUED_SWITCHES.exec(token.source);
    if (glued) {
      const parts = [glued[1], ...glued[2].match(/\/[^/]+/g)];
      words.splice(from, 1, ...parts.map(value => ({ ...token, value, source: value })));
      continue;
    }
    if (!token || !token.source.startsWith('@')) return;
    const value = token.value.replace(/^@+/, '');
    words.splice(from, 1, ...(value === '' ? [] : [{ ...token, value, source: value }]));
  }
}

// The commands of splitCommands' list (commands, the operators between them, and { goesOn } where an outer command went
// on after its $( ) and ends), each linked to its neighbours.
function linkCommands(all) {
  const commands = [];
  const places = new Map();
  let operators = [];
  let rawOperators = [];
  // the outer command that ended after the last command of its $( ), and how many of `operators` came before its end
  let outer = null;
  const endOuter = () => {
    outer.command.endOperators = operators.slice(outer.operatorCount);
    outer.command.after = linkOf(outer.command.endOperators);
  };
  const linkAfter = command => {
    command.afterOperators = operators;
    command.afterRawOperators = rawOperators;
  };
  all.forEach(item => {
    if (typeof item === 'string') {
      operators.push(item === WORD_PAREN ? ')' : item);
      rawOperators.push(item);
      return;
    }
    const previous = commands[commands.length - 1];
    if (item.goesOn) {
      if (outer) endOuter();
      else previous.after = linkOf(operators);
      linkAfter(previous);
      outer = { command: item.goesOn, index: places.get(item.goesOn), operatorCount: operators.length };
      outer.command.after = 'end';
      outer.command.endOperators = [];
      return;
    }
    if (isEmptyCommand(item)) return;
    const link = linkOf(outer ? operators.slice(outer.operatorCount) : operators);
    if (previous) {
      if (!outer) previous.after = link;
      linkAfter(previous);
      // the guard check looks at what follows a ( ): (Get-Item x).Length reads a property of it
      previous.next = item;
    }
    if (outer) {
      endOuter();
      outer.command.next = item;
      item.afterOuter = { index: outer.index, operatorCount: outer.operatorCount };
      outer = null;
    }
    // the command before, for a PowerShell ( ) that is an argument of it: gc (gi .env)
    item.previous = previous;
    if (previous || operators.length > 0) item.before = link;
    item.beforeOperators = operators;
    item.beforeRawOperators = rawOperators;
    // PowerShell's call operator & right before the command ($g = 'git'; & $g stash links it by ; and &)
    item.afterAmpersand = operators[operators.length - 1] === '&';
    operators = [];
    rawOperators = [];
    places.set(item, commands.length);
    commands.push(item);
  });
  return commands;
}

// git $(echo stash): the literal output of a $( ) in an argument becomes the command's next words; when the $( is
// glued to the word before it (x=$(echo git)) the output completes that word, which is then marked `substituted` (no
// computed value). A $( ) whose output the hook cannot read leaves the command as it is. The first word gets the
// `afterGroup` of the $( ) it comes from (flock $(x) $(echo git stash)).
function addLiteralOutput(command, body, endsWord, dialect) {
  const output = literalOutput(body, dialect);
  // eval "$(ssh-agent -s)" runs the shell setup the tool prints
  if (output === null && ENV_SETUP_BODY.test(body.trim())) command.afterEnvSetup = true;
  if (output === null) return;
  // the words as written, for the asks a computed word gets (writtenWords): the output only adds words to check
  if (!command.writtenWords) command.writtenWords = command.words.map(token => ({ ...token }));
  // the $( right after the command (its `after`) is read: eval $(echo git status) runs known text
  command.afterResolved = true;
  const last = command.words[command.words.length - 1];
  if (endsWord && last) {
    last.value += output;
    last.substituted = true;
    return;
  }
  output.split(/\s+/).filter(Boolean).forEach((value, at) => command.words.push({ type: 'word', value, quoted: false, expansions: [],
    refs: [], braces: false, afterGroup: at === 0 && command.lastGroup.afterGroup }));
}

function isEmptyCommand(command) {
  return command.words.length === 0 && command.redirectTargets.length === 0 && command.inputs.length === 0
    && command.heredocs.length === 0 && command.hereStrings.length === 0 && !command.redirectsToGroup;
}

// Counts posix subshells for splitCommands. A ( opens one; the ( and ) of $( ), <( ), >( ) and $(( )) do not, and
// neither does the ) ending a case pattern (case x in a) ...) or a stray ), so only a subshell's own ) closes one.
function subshellTracker() {
  const frames = [{ subshell: false, openCases: 0 }];
  let opensPending = 0;
  let lastCommand = null;
  return {
    // a command ends: the subshells opened since the last command with content open before it
    finish(command) {
      if (isEmptyCommand(command)) return;
      command.opensBefore = opensPending;
      opensPending = 0;
      lastCommand = command;
    },
    // the ( ) and $( ) frames open around the next command
    depth() {
      return frames.length - 1;
    },
    firstWord(word) {
      const frame = frames[frames.length - 1];
      if (word === 'case') frame.openCases++;
      else if (word === 'esac' && frame.openCases > 0) frame.openCases--;
    },
    operator(value, previousOp) {
      const frame = frames[frames.length - 1];
      if (value === '(' || value === '@(' || value === '$(') {
        // the second ( of $(( belongs to the substitution
        const subshell = (value === '(' || value === '@(') && previousOp !== '$(';
        frames.push({ subshell, openCases: 0 });
        if (subshell) opensPending++;
        return;
      }
      if (value !== ')' || frame.openCases > 0 || frames.length === 1) return;
      frames.pop();
      if (frame.subshell && lastCommand) lastCommand.closesAfter++;
    },
  };
}

// The index of the program cmd's start runs, from `index` (the word after start): past a title (an empty or quoted
// word with a space, which start reads as the window title) and its /switches, three of which take a value.
function cmdStartProgramIndex(words, index) {
  let cursor = index;
  if (cursor < words.length && (words[cursor] === '' || /\s/.test(words[cursor]))) cursor++;
  while (cursor < words.length && /^\/\/?[a-z]+$/i.test(words[cursor])) {
    const switchName = words[cursor].replace(/^\/+/, '').toLowerCase();
    cursor++;
    if (CMD_START_VALUE_SWITCHES.has(switchName)) cursor++;
  }
  return cursor;
}

// The index of the command after cmd's if, whose condition starts at `index`: [/i] [not] exist x, defined x, errorlevel 1,
// a==b (also with blanks around the ==) or a EQU b.
function cmdConditionEnd(words, index) {
  let cursor = index;
  while (/^(?:\/\/?i|not)$/i.test(words[cursor] || '')) cursor++;
  if (CMD_CONDITION_WORDS.has((words[cursor] || '').toLowerCase())) return cursor + 2;
  const next = words[cursor + 1] || '';
  if (CMD_COMPARISON.test(next)) return cursor + 3;
  if ((words[cursor] || '').includes('==')) return cursor + 1;
  return next.startsWith('==') ? cursor + 2 : cursor;
}

// The index after the flags from `start` on and the values they take; a value flag may end a group (xargs -0I {}, -rn 1).
function skipFlags(words, start, valueFlags) {
  let index = start;
  // (a lone - is an operand: uv run - reads stdin)
  while (index < words.length && words[index].startsWith('-') && words[index] !== '-') {
    const flag = words[index];
    index++;
    if (valueFlags.includes(flag) || clusterTakesNextWord(flag, new Set(valueFlags))) index++;
  }
  return index;
}

// node [node flags] <...>/heavy.mjs [--pwsh] -- <command>: index of the command; -1 when the script is not heavy.mjs.
// heavy.mjs refuses a call without --, but the words after the script are still checked as the command then, so a
// blocked command is never let through by leaving the -- out. A single word after it is a whole command line in Git
// Bash or, with --pwsh, PowerShell syntax: it goes to `wrapped`.
function heavyCommandStart(words, index, wrapped) {
  let scriptIndex = index + 1;
  while (scriptIndex < words.length && words[scriptIndex].startsWith('-')) scriptIndex++;
  if (commandName(words[scriptIndex] || '') !== HEAVY_SCRIPT) return -1;
  const separator = words.indexOf('--', scriptIndex + 1);
  const start = separator < 0 ? scriptIndex + 1 : separator + 1;
  if (wrapped && start === words.length - 1) {
    wrapped.text = words[start];
    wrapped.dialect = words.slice(scriptIndex + 1, start).includes('--pwsh') ? 'powershell' : 'posix';
  }
  return start;
}

// The env short flag in a group (-iS, -vu NAME) that takes a value: the first of -u, -C and -S; the rest of the
// group is its value, or the next word when nothing follows. Null when the group holds none.
function envValueFlag(flag) {
  if (!/^-[^-]/.test(flag)) return null;
  for (let position = 1; position < flag.length; position++) {
    if (ENV_VALUE_LETTERS.includes(flag[position])) {
      return { letter: flag[position], gluedValue: flag.slice(position + 1) };
    }
  }
  return null;
}

// The text of env -S <text> / -S<text> / -iS <text> / --split-string[=]<text> with the words after it, which env
// splits into a command line; null when `flag` is no split-string flag.
function envSplitText(words, flagIndex) {
  const flag = words[flagIndex];
  const valueFlag = envValueFlag(flag);
  let text = null;
  if (valueFlag && valueFlag.letter === 'S') text = valueFlag.gluedValue;
  else if (flag === '--split-string') text = '';
  else if (flag.startsWith('--split-string=')) text = flag.slice('--split-string='.length);
  if (text === null) return null;
  const separate = text === '' && !flag.startsWith('--split-string=');
  if (separate) text = words[flagIndex + 1] === undefined ? '' : words[flagIndex + 1];
  return [text, ...words.slice(flagIndex + (separate ? 2 : 1))].join(' ');
}

// True when an env flag takes the next word as its value: -u NAME, -C DIR (alone or ending a group), --unset, --chdir.
function envFlagTakesNextWord(flag) {
  if (ENV_LONG_VALUE_FLAGS.has(flag)) return true;
  const valueFlag = envValueFlag(flag);
  return Boolean(valueFlag) && valueFlag.gluedValue === '';
}

// poetry run <command>, npm explore <package> -- <command>: the index of the command; -1 when the program runs none.
function subcommandWrapperStart(words, index, { subcommand, globalValueFlags, valueFlags, takesName }) {
  const position = skipFlags(words, index + 1, globalValueFlags);
  if ((words[position] || '').toLowerCase() !== subcommand) return -1;
  return skipFlags(words, position + (takesName ? 2 : 1), valueFlags);
}

// mise [flags] exec [tools] -- <command>, or -c <text> in place of the command: { index } or { text }; null when mise runs none.
function miseExec(words, index) {
  const position = skipFlags(words, index + 1, MISE_VALUE_FLAGS);
  if (!MISE_EXEC_WORDS.has((words[position] || '').toLowerCase())) return null;
  for (let cursor = position + 1; cursor < words.length; cursor++) {
    if (words[cursor] === '--') return { index: cursor + 1 };
    if (words[cursor] === '-c' || words[cursor] === '--command') return { text: words[cursor + 1] || '' };
    if (words[cursor].startsWith('--command=')) return { text: words[cursor].slice('--command='.length) };
  }
  return null;
}

// The text a FLAG_WRAPPERS program hands to a shell, from `index` (the word after its flags): the value of a text flag, or all
// words of a program that joins them; null when it runs the words as they are. parallel ::: 'a' 'b' without a command runs
// the values.
function wrapperText(words, index, { textFlags = [], runsText }) {
  if (textFlags.includes(words[index])) return words[index + 1] || '';
  if (!runsText || index >= words.length) return null;
  const valuesAt = words.findIndex((word, position) => position >= index && /^:::/.test(word));
  if (valuesAt === index) return words.slice(index + 1).join('\n');
  return words.slice(index, valuesAt < 0 ? undefined : valuesAt).join(' ');
}

// The shell text a wrapper's own command flag holds (script -qc '<text>', doppler run --command '<text>'); null without one.
function commandFlagText(words, index, commandFlag) {
  if (!commandFlag) return null;
  const end = words.indexOf('--', index);
  const at = words.findIndex((word, position) => position > index && (end < 0 || position < end) && commandFlag.test(word));
  return at < 0 ? null : commandFlag.exec(words[at])[1] ?? words[at + 1] ?? '';
}

// forfiles [/p dir] ... /c "<command>": the command line cmd runs for each file; null without one.
function forfilesText(words, index) {
  const flagIndex = words.findIndex((word, position) => position > index && /^\/\/?c$/i.test(word));
  if (flagIndex < 0) return null;
  return (words[flagIndex + 1] || '').replace(FORFILES_HEX_CHARACTER, (match, hex) => String.fromCharCode(parseInt(hex, 16)));
}

// True when the word after a return, throw or exit is a command (return git push), not a value it hands back (throw "no x.env").
function endingKeywordRunsNext(words, index) {
  const next = words[index + 1] || '';
  return /^\w[\w.-]*$/.test(next) || (/^[^\s$]+$/.test(next) && index + 2 < words.length);
}

// The index after the targets of $a, $b = <command>, at the operator; -1 when the words from `index` are no such list.
function powershellTargetListEnd(words, index) {
  let position = index;
  while (position < words.length && POWERSHELL_TARGET_LIST.test(words[position])) position++;
  const isList = words.slice(index, position).some(word => word.includes(','));
  return isList && POWERSHELL_ASSIGNMENT_OPS.has(words[position]) ? position : -1;
}

// Skips VAR=value assignments, statement keywords ({, !, if, then, do, ..., builtin) and wrapper words
// (time, timeout, nice, env, xargs, npx, sudo, winpty, mise x --, poetry run, node heavy.mjs --, ...).
// A wrapper holding the command as one text (env -S, heavy.mjs -- '<text>') stores it in `wrapped`.
function commandStart(words, wrapped = null, dialect = 'posix') {
  let index = 0;
  for (;;) {
    while (index < words.length && ASSIGNMENT.test(words[index])) index++;
    const word = (words[index] || '').toLowerCase();
    const name = commandName(word);
    const wrapper = FLAG_WRAPPERS.get(name);
    const heavyStart = name === 'node' ? heavyCommandStart(words, index, wrapped) : -1;
    if (dialect === 'powershell' && POWERSHELL_ASSIGNMENT_TARGET.test(word.replace(POWERSHELL_TARGET_TYPE, ''))
      && POWERSHELL_ASSIGNMENT_OPS.has(words[index + 1])) {
      index += 2;
    } else if (dialect === 'powershell' && POWERSHELL_GLUED_ASSIGNMENT_WORD.test(word) && index + 1 < words.length) {
      // $f= git stash
      index++;
    } else if (dialect === 'powershell' && word.startsWith('$') && powershellTargetListEnd(words, index) >= 0) {
      index = powershellTargetListEnd(words, index) + 1;
    } else if (dialect === 'powershell' && POWERSHELL_ENDING_KEYWORDS.has(word) && endingKeywordRunsNext(words, index)) {
      index++;
    } else if (dialect === 'cmd' && word === 'if') {
      index = cmdConditionEnd(words, index + 1);
    } else if (STATEMENT_KEYWORDS.has(word)) {
      index++;
    } else if (heavyStart >= 0) {
      index = heavyStart;
    } else if (dialect === 'powershell' && START_PROCESS_COMMANDS.has(commandName(word.replace(POWERSHELL_GLUED_ASSIGNMENT_PREFIX, '')))) {
      if (wrapped) {
        const inner = startProcessInner(words, index);
        if (inner) Object.assign(wrapped, { text: inner, dialect: 'powershell' });
      }
      return words.length;
    } else if (dialect !== 'powershell' && commandName(word) === 'start') {
      // cmd's start (Git Bash's start runs it too): start ["title"] [/b /min /d <dir> ...] <program> <args>
      index = cmdStartProgramIndex(words, index + 1);
    } else if (dialect === 'cmd' && word === 'call') {
      index++;
    } else if (commandFlagText(words, index, (wrapper || SUBCOMMAND_WRAPPERS.get(name))?.commandFlag) !== null) {
      const { commandFlag } = wrapper || SUBCOMMAND_WRAPPERS.get(name);
      if (wrapped) Object.assign(wrapped, { text: commandFlagText(words, index, commandFlag), dialect: 'posix' });
      return words.length;
    } else if (wrapper) {
      const after = skipFlags(words, index + 1, wrapper.valueFlags);
      if (wrapper.ownActions && words.slice(index + 1, after).some(flag => wrapper.ownActions.test(flag))) return index;
      index = after;
      if (wrapper.operand && wrapper.operand.test(words[index] || '')) index++;
      if (wrapper.flagsAfterOperand) index = skipFlags(words, index, wrapper.valueFlags);
      const text = wrapperText(words, index, wrapper);
      if (text !== null) {
        if (wrapped) Object.assign(wrapped, { text, dialect: 'posix' });
        return words.length;
      }
    } else if (SUBCOMMAND_WRAPPERS.has(name) && subcommandWrapperStart(words, index, SUBCOMMAND_WRAPPERS.get(name)) >= 0) {
      index = subcommandWrapperStart(words, index, SUBCOMMAND_WRAPPERS.get(name));
    } else if (name === 'mise' && miseExec(words, index)) {
      const { index: commandIndex, text } = miseExec(words, index);
      if (text !== undefined) {
        if (wrapped) Object.assign(wrapped, { text, dialect: 'posix' });
        return words.length;
      }
      index = commandIndex;
    } else if (name === 'forfiles' && forfilesText(words, index) !== null) {
      if (wrapped) Object.assign(wrapped, { text: forfilesText(words, index), dialect: 'cmd' });
      return words.length;
    } else if (name === 'env') {
      index++;
      while (index < words.length && (words[index].startsWith('-') || ASSIGNMENT.test(words[index]))) {
        const splitText = envSplitText(words, index);
        if (splitText !== null) {
          if (wrapped) Object.assign(wrapped, { text: splitText, dialect: 'posix' });
          return words.length;
        }
        const flag = words[index];
        index++;
        if (envFlagTakesNextWord(flag)) index++;
      }
    } else if (['npx', 'bunx', 'pnpx'].includes(commandName(word))) {
      // npx -c 'git push': the value is a command line
      const callText = commandName(word) === 'npx' ? npmCallText(words, index + 1) : null;
      if (callText !== null) {
        if (wrapped) Object.assign(wrapped, { text: callText, dialect: 'posix' });
        return words.length;
      }
      index = skipFlags(words, index + 1, PACKAGE_EXEC_VALUE_FLAGS);
    } else if (packageExecIndex(words, index) >= 0) {
      const subcommand = packageExecIndex(words, index);
      const callText = commandName(word) === 'npm' ? npmCallText(words, subcommand + 1) : null;
      if (callText !== null) {
        if (wrapped) Object.assign(wrapped, { text: callText, dialect: 'posix' });
        return words.length;
      }
      index = skipFlags(words, subcommand + 1, PACKAGE_EXEC_VALUE_FLAGS);
    } else if (commandName(word) === 'uvx') {
      index = skipFlags(words, index + 1, UV_RUN_VALUE_FLAGS);
    } else if (commandName(word) === 'uv' && uvRunIndex(words, index) >= 0) {
      index = skipFlags(words, uvRunIndex(words, index) + 1, UV_RUN_VALUE_FLAGS);
    } else if (commandName(word) === 'corepack' && COREPACK_TOOLS.has(commandName(words[index + 1] || ''))) {
      index++;
    } else {
      return index;
    }
  }
}

// The names of the words asked about so far: most checks of a command ask for the same word again.
const commandNames = new Map();

function commandName(word) {
  if (!commandNames.has(word)) commandNames.set(word, readCommandName(word));
  return commandNames.get(word);
}

function readCommandName(word) {
  if (CHANGESETS_PACKAGE.test(word)) return 'changeset';
  const parts = word.split(/[\\/]/);
  const base = parts.pop().toLowerCase();
  // sc is PowerShell's Set-Content, sc.exe the service control program
  if (base === 'sc.exe') return base;
  // PowerShell finds npm.ps1 (and a .com) on the PATH by its bare name; a path to a script is that script
  const bareName = parts.length === 0 ? base.replace(/\.(ps1|com)$/, '') : base;
  return bareName.replace(/\.(exe|cmd|bat)$/, '').replace(/(.)@.*$/, '$1').replace(VERSIONED_INTERPRETER, '$1');
}

// python3.12, pythonw, node22, php8.3 (python3 is a name of its own in the lists)
const VERSIONED_INTERPRETER = /^(python|node|perl|php|ruby)(?!3$)(?:w|\d[\d.]*w?)$/;

// npx @changesets/cli runs the program changeset, whose name the package's does not end in
const CHANGESETS_PACKAGE = /^@changesets\/cli(?:@|$)/i;

const isPackageBin = word => PACKAGE_BIN_TOOLS.has(word) || (!NO_PACKAGE_BINS.has(word) && Boolean(askEntriesByCommand()?.has(word)));

// npm --yes exec, pnpm -r exec, yarn workspace web exec, bun --cwd x x: the index of the package manager's exec
// subcommand after its flags (a PACKAGE_VALUE_FLAGS flag takes the next word) and yarn's workspace <name>; -1 when the
// subcommand is no exec one.
function packageExecIndex(words, index) {
  const name = commandName(words[index] || '');
  const subcommands = PACKAGE_EXEC_SUBCOMMANDS.get(name);
  if (!subcommands) return -1;
  const valueFlags = PACKAGE_VALUE_FLAGS.get(name);
  let position = index + 1;
  while (position < words.length) {
    const word = words[position];
    if (name === 'yarn' && (word === 'workspace' || (word === 'workspaces' && words[position + 1] === 'foreach'))) position += 2;
    else if (word.startsWith('-') && word.length > 1) position += valueFlags.has(word) ? 2 : 1;
    else break;
  }
  const subcommand = (words[position] || '').toLowerCase();
  // pnpm vercel deploy: the tool stands where exec would; pnpm run playwright test: behind run
  if (PACKAGE_BIN_RUNNERS.has(name) && isPackageBin(subcommand)) return position - 1;
  if (PACKAGE_BIN_RUNNERS.has(name) && subcommand === 'run' && isPackageBin(words[skipFlags(words, position + 1, [])])) return position;
  return subcommands.has(subcommand) ? position : -1;
}

// The command lines among the arguments of a TEXT_RUNNERS program: hyperfine --prepare 'git clean -fdx' 'npm test'. concurrently's
// npm:dev is npm run dev.
function commandLinesOf(name, args) {
  const { textFlags, valueFlags, pairFlags } = TEXT_RUNNERS.get(name);
  const texts = [];
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    const glued = textFlags.find(flag => flag.startsWith('--') && arg.startsWith(`${flag}=`));
    if (textFlags.includes(arg)) texts.push(args[++index] || '');
    else if (glued) texts.push(arg.slice(glued.length + 1));
    else if (valueFlags.includes(arg)) index++;
    else if (pairFlags.includes(arg)) index += 2;
    else if (!arg.startsWith('-')) texts.push(arg.replace(SCRIPT_SHORT_FORM, '$1 run $2'));
  }
  return texts;
}

// npm exec -c 'git push', npx --call='git push': the command line of the -c/--call value among the flags from `from`
// on; null without one.
function npmCallText(words, from) {
  for (let position = from; position < words.length; position++) {
    const word = words[position];
    if (word === '--' || !word.startsWith('-')) return null;
    if (NPM_EXEC_CALL_FLAGS.has(word)) return words[position + 1] ?? '';
    if (word.startsWith('--call=')) return word.slice('--call='.length);
    if (PACKAGE_EXEC_VALUE_FLAGS.includes(word)) position++;
  }
  return null;
}

// uv --directory x run, uv tool run: the index of run after uv's global flags; -1 when uv runs no command.
function uvRunIndex(words, index) {
  let position = skipFlags(words, index + 1, UV_GLOBAL_VALUE_FLAGS);
  if (words[position] === 'tool') position = skipFlags(words, position + 1, UV_GLOBAL_VALUE_FLAGS);
  return words[position] === 'run' ? position : -1;
}

// A PowerShell parameter word (-Arg, -ArgumentList, -File:x) is an unambiguous prefix of `full`.
function psParameterPrefix(word, full) {
  const name = word.toLowerCase().split(':')[0];
  return name.length >= 2 && name.startsWith('-') && full.startsWith(name);
}

// A Start-Process -ArgumentList value: 'stash', stash,pop or @('stash','pop') split into separate argument words.
function splitArgumentList(word) {
  const array = /^@?\((.*?)\)?$/.exec(word);
  const text = array ? array[1] : word;
  return text.split(',').map(part => part.trim()).filter(Boolean);
}

// Start-Process git -ArgumentList 'stash' -Wait: the inner command text (the file then its arguments), or null.
// A list with a space around a comma ('reset', '--hard' or 'reset' ,'--hard') arrives as several words: they are one
// value, joined while a comma ends one word or starts the next. -ArgumentList:'stash' holds its value; -Wait:$true too.
function startProcessInner(words, index) {
  const rest = words.slice(index + 1);
  let filePath = null;
  const argumentWords = [];
  const positionals = [];
  let position = 0;
  const takeList = first => {
    let value = first;
    while (position + 1 < rest.length && (value.endsWith(',') || rest[position + 1].startsWith(','))) value += `,${rest[++position]}`;
    return value;
  };
  for (; position < rest.length; position++) {
    const word = rest[position];
    // Start-Process pwsh '-c git push': a quoted argument list with spaces is no parameter
    if (word.startsWith('-') && word.length > 1 && !/\s/.test(word)) {
      const colon = word.indexOf(':');
      const glued = colon >= 0 ? word.slice(colon + 1) : '';
      const hasValue = glued !== '' || rest[position + 1] !== undefined;
      const takeValue = () => takeList(glued !== '' ? glued : rest[++position]);
      const valueParam = START_PROCESS_VALUE_PARAMS.find(param => psParameterPrefix(word, param));
      if (valueParam === '-filepath' && hasValue) filePath = takeValue();
      else if ((psParameterPrefix(word, '-argumentlist') || psParameterPrefix(word, '-args')) && hasValue) {
        argumentWords.push(...splitArgumentList(takeValue()));
      } else if ((valueParam || word.endsWith(':')) && glued === '') {
        position++;
      }
    } else {
      positionals.push(takeList(word));
    }
  }
  // the positional words fill -FilePath, then -ArgumentList; with -FilePath named the first one is the list
  const listPosition = filePath === null ? 1 : 0;
  if (filePath === null) filePath = positionals[0];
  if (argumentWords.length === 0 && positionals.length > listPosition) argumentWords.push(...splitArgumentList(positionals[listPosition]));
  if (!filePath) return null;
  // C:\Program Files\Git\cmd\git.exe is one name
  const program = /\s/.test(filePath) ? `& '${filePath.replace(/'/g, "''")}'` : filePath;
  return [program, ...argumentWords].join(' ');
}

// A cluster of short flags (-nm) whose first value-taking flag is its last letter takes the next word as that value
// (-nm 1); one with letters after it holds the value itself (-m1n).
function clusterTakesNextWord(arg, valueFlags) {
  if (arg.startsWith('--') || arg.length < 3) return false;
  const letters = [...arg.slice(1)];
  return letters.findIndex(letter => valueFlags.has(`-${letter}`)) === letters.length - 1;
}

// The first value-taking flag letter of a short-flag cluster or single short flag (-ne -> e), else null.
function firstValueLetter(arg, valueFlags) {
  if (!/^-[^-]/.test(arg)) return null;
  return [...arg.slice(1)].find(letter => valueFlags.has(`-${letter}`)) || null;
}

// Non-flag arguments, skipping the values of flags that take one; `clusters` also reads short-flag clusters.
// After -- every word is an argument, a dash word too (rg -- -x C:/ searches C:/ for -x).
function positionals(args, valueFlags, stopFlags = new Set(), clusters = false) {
  const result = [];
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (stopFlags.has(arg)) break;
    if (arg === '--') {
      result.push(...args.slice(index + 1));
      break;
    }
    if (arg.startsWith('-') && arg.length > 1) {
      if (valueFlags.has(arg) || (clusters && clusterTakesNextWord(arg, valueFlags))) index++;
      continue;
    }
    result.push(arg);
  }
  return result;
}

function searchRoots(name, args) {
  if (name === 'rg') {
    // -e and -f (also in a cluster: -ne x, -efoo) give the pattern, so every positional is a root
    const explicitPattern = args.some(arg => ['--regexp', '--file', '--files', '--type-list'].includes(arg) || /^--(regexp|file)=/.test(arg)
      || ['e', 'f'].includes(firstValueLetter(arg, RG_VALUE_FLAGS)));
    const words = positionals(args, RG_VALUE_FLAGS, new Set(), true);
    return explicitPattern ? words : words.slice(1);
  }
  if (name === 'fd') {
    const roots = [];
    const bases = [];
    args.forEach((arg, index) => {
      const glued = FD_ROOT_FLAG_VALUE.exec(arg);
      const flag = glued ? `--${glued[1]}` : arg;
      const value = glued ? glued[2] : args[index + 1];
      if (!(glued || FD_ROOT_FLAGS.has(arg)) || !value) return;
      roots.push(value);
      if (flag !== '--search-path') bases.push(value);
    });
    // fd enters the --base-directory first: its relative roots start there, not in the working directory
    const positionalRoots = positionals(args, new Set([...FD_VALUE_FLAGS, ...FD_ROOT_FLAGS]), FD_STOP_FLAGS, true).slice(1);
    const underBase = root => (bases.length === 0 || FD_ABSOLUTE_ROOT.test(root) ? [root] : bases.map(base => `${base}/${root}`));
    return roots.concat(positionalRoots.flatMap(underBase));
  }
  const words = positionals(args, AST_GREP_VALUE_FLAGS, new Set(), true);
  return AST_GREP_SUBCOMMANDS.has(words[0]) ? words.slice(1) : words;
}

// A search of a drive root or the home folder is refused; so is a search of a folder that holds another client's
// folder (the temp root holds every client's temp folder), which would read that folder too. No root: the working
// directory is searched. A root with glob characters is checked as every folder it matches.
function checkSearchRoots(name, args, context) {
  const roots = searchRoots(name, args);
  if (roots.some(root => BAD_SEARCH_ROOT.test(root))) advise('search root is a drive root or home', 'scope the search to the project folder');
  // fd lists names only; rg and grep read every file's contents, so the home folder (C:/Users/x, or cd ~ first) is
  // no exemption for them
  // ... unless its names are handed on (fd | xargs cat reads every file it lists)
  const homeExempt = name === 'fd' && !context.fdNamesHandedOn;
  for (const root of roots.length > 0 ? roots : ['.']) {
    stopWhenOutOfTime();
    // bash makes /{tmp,x} into /tmp and /x without checking that they exist
    const alternatives = foreign.braceAlternatives(root);
    if (alternatives.truncated) stop('search root has too many {...} alternatives to check', 'name the folders to search');
    for (const alternative of alternatives) {
      const folders = SEARCH_GLOB_CHARACTER.test(alternative)
        ? globPaths(lib.normalizeSlashes(alternative), context.pathDirectories, { left: MAX_GLOB_MATCHES })
        : [foreign.directoryOf(alternative, context.pathDirectories)];
      // a drive root also when it is spelled D:/. or D:/x/.., or is the working directory (cd / is Git Bash's root)
      if (folders.some(folder => folder && DRIVE_ROOT_FOLDER.test(lib.normalizeSlashes(folder)))) {
        advise('search root is a drive root or home', 'scope the search to the project folder');
      }
      for (const folder of folders.filter(Boolean)) {
        if (foreign.foreignRootOfPath(folder)) refuseForeign(root);
        // the root only holds another client's folders: the search is too wide, it is no foreign path
        if (foreign.foreignRootBelow(folder, homeExempt)) {
          advise(`search root ${root} may hold another agent client's folders`,
            'name the file, or scope the search to the project folder or a folder below this one');
        }
      }
    }
  }
}

// A folder entry a glob matched: { name, linked } (linked: a junction or link, which can lead anywhere).
function folderEntries(folder) {
  return fs.readdirSync(folder, { withFileTypes: true }).map(entry => ({ name: entry.name, linked: entry.isSymbolicLink() }));
}

function resolvedFolder(folder) {
  try {
    return fs.realpathSync.native(folder);
  } catch {
    return folder;
  }
}

// The paths a glob path (forward slashes) matches that may lead to another client's folder, as directoryOf gives
// them: each glob segment is matched against the entries of the folder before it; after a leading / (Git Bash)
// against the folders bash has there (tmp, the drives). Only a match that is a foreign root, holds one or lies in one
// (compared as text, the folder also resolved), or is a link, is kept and checked in full; every other match cannot
// reach one, so a glob over many files costs no disk look-ups. [a-z] classes count as one character of any kind,
// which only refuses more. More than MAX_GLOB_MATCHES kept matches are refused rather than checked in part.
function globPaths(text, directories, budget) {
  const segments = text.split('/');
  const globIndex = segments.findIndex(segment => SEARCH_GLOB_CHARACTER.test(segment));
  if (globIndex < 0) return [foreign.directoryOf(text, directories)];
  const prefix = segments.slice(0, globIndex).join('/');
  const glob = segments[globIndex].replace(/\[[^\]]*\]/g, '?');
  const rest = segments.slice(globIndex + 1);
  const fromGitBashRoot = prefix === '' && text.startsWith('/');
  let entries;
  let mayLead;
  if (fromGitBashRoot) {
    entries = GIT_BASH_ROOT_NAMES.map(name => ({ name, linked: false }));
    mayLead = name => {
      const folder = foreign.directoryOf(`/${name}`, directories);
      return Boolean(folder) && foreign.mayLeadToForeign(folder);
    };
  } else {
    const folder = foreign.directoryOf(prefix === '' ? '.' : `${prefix}/`, directories);
    if (!folder) return [];
    try {
      entries = folderEntries(folder);
    } catch {
      return [];
    }
    const resolved = resolvedFolder(folder);
    // the plain part of the path after the match (up to the next glob) may pass through a link below the match
    const nextGlob = rest.findIndex(segment => SEARCH_GLOB_CHARACTER.test(segment));
    const plainRest = rest.slice(0, nextGlob < 0 ? rest.length : nextGlob);
    mayLead = name => foreign.mayLeadToForeign(path.join(folder, name)) || foreign.mayLeadToForeign(path.join(resolved, name))
      || (plainRest.length > 0 && foreign.mayLeadToForeign(foreign.canonical(path.join(folder, name, ...plainRest))));
  }
  const kept = entries.filter(entry => lib.secrets.globMatches(glob, entry.name) && (entry.linked || mayLead(entry.name)));
  budget.left -= kept.length;
  if (budget.left < 0) stop('search root glob matches too many folders near other clients\' folders', 'name the folders to search');
  const base = prefix === '' && !fromGitBashRoot ? '' : `${prefix}/`;
  return kept.flatMap(entry => globPaths([`${base}${entry.name}`, ...rest].join('/'), directories, budget));
}

function isNullTarget(target, dialect) {
  return (dialect === 'powershell' ? POWERSHELL_NULL_TARGETS : NULL_TARGETS).has(target.toLowerCase());
}

function isUnderTemp(target, cwd, dialect) {
  const lowered = lib.normalizeSlashes(target).toLowerCase();
  if (isNullTarget(lowered, dialect)) return true;
  // resolve `..` before the prefix test, so /tmp/<temp name>/../../x does not count as temp
  const normalized = path.posix.normalize(lowered);
  const prefixes = { powershell: TEMP_PREFIXES, cmd: [...CMD_TEMP_PREFIXES, ...POSIX_TEMP_PREFIXES] }[dialect] || [...POSIX_TEMP_PREFIXES, ...TEMP_PREFIXES];
  if (prefixes.some(prefix => normalized.startsWith(prefix))) return true;
  // only the real temp folder counts (C:/..., /c/..., ~/...), never a temp/<temp name> folder elsewhere
  if (lib.normalizeSlashes(toWindowsPath(normalized)).toLowerCase().startsWith(TEMP_DIR_PREFIX)) return true;
  const isRelative = !/^([a-z]:|\/|~|\$|%)/i.test(lowered);
  if (!isRelative || !cwd) return false;
  return isUnderTemp(`${lib.normalizeSlashes(cwd)}/${normalized}`, null, dialect);
}

// Git Bash and shell paths as Windows paths: /c/Users/x -> C:/Users/x, ~ and $HOME -> the home folder.
function toWindowsPath(text) {
  const normalized = lib.normalizeSlashes(text);
  if (/^(~|\$home|\$\{home\}|\$env:userprofile)(\/|$)/i.test(normalized)) {
    return path.join(os.homedir(), normalized.replace(/^[^/]*/, ''));
  }
  if (process.platform !== 'win32') return normalized;
  return normalized.replace(/^\/([a-z])(?=\/|$)/i, (match, drive) => `${drive.toUpperCase()}:`);
}

// Every folder and file name of the path is tested (out/con/x, /tmp/x/aux/). The hint for a write names the way to
// discard output in the shell's own dialect; `discards` false (cp, mv, mkdir: the name is a real file) asks for
// another name.
function checkReservedName(target, dialect = 'posix', discards = true) {
  const reserved = lib.normalizeSlashes(target).split('/').filter(Boolean).find(segment => RESERVED_NAME.test(segment));
  if (reserved === undefined) return;
  const discard = dialect === 'powershell' ? '$null' : '/dev/null';
  const hint = discards && !reserved.includes('.') ? discard : `another file name (${discard} discards output)`;
  advise(`"${reserved}" is a reserved device name`, hint);
}

// True when a command's own output goes to the null device (not 2>/dev/null, and /dev/stdout prints).
const sendsOutputAway = ({ outputTarget }, dialect) => outputTarget !== undefined && isNullTarget(outputTarget, dialect)
  && !/^(?:&|\/dev\/std)/.test(outputTarget);

// The existing folder a write target lands in when that folder is outside every git work tree and outside this
// client's own config dir and owned paths (a work folder such as ~/project-work/out): shell writes there cannot drift a
// repo file's line endings or encoding. False for a target with a variable, glob or POSIX-only path, or an unknown cwd.
function isFreeWorkFolderTarget(target, cwd) {
  const windowsTarget = lib.normalizeSlashes(toWindowsPath(lib.normalizeSlashes(target)));
  if (/[$%`*?{}]/.test(windowsTarget) || windowsTarget.startsWith('/')) return false;
  const isAbsolute = /^[a-z]:\//i.test(windowsTarget);
  if (!isAbsolute && !cwd) return false;
  // resolved, so an 8.3 short name (CLAUDE~1) or a junction is judged by the folder it leads to
  const full = foreign.canonical(path.resolve(isAbsolute ? windowsTarget : path.join(cwd, windowsTarget)));
  const directory = path.dirname(full);
  if (!fs.existsSync(directory) || foreign.isOwnClientPath(full) || isProtectedFolder(directory)) return false;
  for (let folder = directory; ; folder = path.dirname(folder)) {
    if (isRepoFolder(folder)) return false;
    if (path.dirname(folder) === folder) return true;
  }
}

// A work tree (.git folder or file) or a bare repo (HEAD, objects and refs).
function isRepoFolder(folder) {
  if (fs.existsSync(path.join(folder, '.git'))) return true;
  return BARE_REPO_ENTRIES.every(entry => fs.existsSync(path.join(folder, entry)));
}

// PowerShell's profiles, in the documents folder of home, or of the OneDrive in it
const POWERSHELL_PROFILE_FOLDER = /^(?:onedrive[^\\/]*[\\/])?documents[\\/](?:windows)?powershell(?:[\\/]|$)/i;

// The home folder and every folder above it, a dot-folder of home (.ssh, .config, ~/.bashrc sits in home itself), the
// folder of PowerShell's profiles, and the app-data, program and Windows folders: global config, never a work folder.
function isProtectedFolder(directory) {
  const home = foreign.canonical(os.homedir());
  if (foreign.isWithin(home, directory)) return true;
  const fromHome = path.relative(home, directory);
  const insideHome = fromHome !== '' && !fromHome.startsWith('..') && !path.isAbsolute(fromHome);
  if (insideHome && (fromHome.startsWith('.') || POWERSHELL_PROFILE_FOLDER.test(fromHome))) return true;
  // the Windows temp folder sits in LOCALAPPDATA and holds every program's scratch, no config
  const windowsTemp = process.env.LOCALAPPDATA && foreign.canonical(path.join(process.env.LOCALAPPDATA, 'Temp'));
  if (windowsTemp && foreign.isWithin(directory, windowsTemp)) return false;
  return PROTECTED_FOLDER_VARIABLES.some(name => process.env[name] && foreign.isWithin(directory, foreign.canonical(process.env[name])));
}

// $out/a.txt: a folder in a variable whose value the line does not show
const UNREAD_FOLDER = /^\$\{?(?!(?:home|pwd|env:\w+|localappdata|appdata|userprofile|temp|tmp)\b)\w/i;

// Both readings must be safe: a backslash is a path separator for Windows tools and an escape for bash,
// where /tmp/<temp name>/\.\./x means /tmp/<temp name>/../x.
function checkWriteTarget(target, context) {
  const { dialect } = context;
  const cwd = context.cwd ?? context.settledFolder;
  if (container && !container.mounted) return;
  // Set-Content env:NAME x sets a variable, no file
  if (dialect === 'powershell' && /^(?:env|variable):/i.test(target)) return;
  const bashTarget = target.replace(/\\(.)/g, '$1');
  checkReservedName(target, dialect);
  checkReservedName(bashTarget, dialect);
  if (dialect === 'powershell' && NULL_TARGETS.has(target.toLowerCase()) && !isNullTarget(target, dialect)) {
    advise(`${target} is no PowerShell path (it means C:\\dev there)`, '$null discards output');
  }
  const bashClimbs = bashTarget.split('/').includes('..');
  // (/tmp is Git Bash's temp folder, which path.resolve would read as C:\tmp)
  const workFolder = context.cwd ?? (context.settledFolder?.startsWith('/') ? null : context.settledFolder);
  const allowed = candidate => isUnderTemp(candidate, cwd, dialect) || isFreeWorkFolderTarget(candidate, workFolder);
  if (!allowed(target) || (bashClimbs && !allowed(bashTarget))) {
    // /tmp/<temp name>/ and $temp/<temp name>/ are Git Bash's temp folder; PowerShell reads them as C:\tmp and a variable never set
    const posixTemp = dialect === 'powershell' && POSIX_TEMP_PREFIXES.find(prefix => target.toLowerCase().startsWith(prefix));
    if (posixTemp) {
      const prefixName = posixTemp.startsWith('/tmp/') ? '/tmp is C:\\tmp' : `${posixTemp.slice(0, posixTemp.indexOf('/'))} is not set`;
      advise(`${prefixName} in PowerShell`, `$env:TEMP\\${lib.client.tempName}\\...`);
    }
    if (UNREAD_FOLDER.test(target)) advise(`shell writes to ${target}, a path the hook cannot read`, `write <temp>/<name> out in full, or the ${TOOL_NAMES.edit} tool`);
    if (cwd === null && !foreign.directoryOf(target, [])) {
      advise(`shell writes to ${target}, and the cd before it may fail or not run`, `cd <folder> && <command>, the full path, or the ${TOOL_NAMES.edit} tool`);
    }
    advise(`shell writes to ${target} (a repo, this client's own files, or a home, app-data or program folder)`, `${TOOL_NAMES.edit} tool, or redirect into <temp> or a work folder outside every repo`);
  }
}

// The folder values of tar -C x / --directory x / --directory=x and unzip -d x (also glued: -Cx, -dx), which make or enter that folder.
function directoryOptionValues(name, args) {
  const pattern = DIRECTORY_OPTIONS.get(name);
  if (!pattern) return [];
  const values = [];
  args.forEach((arg, index) => {
    const match = pattern.exec(arg);
    if (!match) return;
    const separate = match[1] === '' && !arg.startsWith('--directory=');
    values.push(separate ? args[index + 1] : match[1]);
  });
  return values.filter(value => value);
}

// Every file a write command writes: bash tee writes each file it names; the PowerShell commands (tee there is
// Tee-Object) write the value of -FilePath/-Path/-LiteralPath (-FilePath x or -FilePath:x), else their first positional.
function writeCommandTargets(name, args, dialect) {
  if (name === 'tee' && dialect !== 'powershell') return args.filter(arg => !arg.startsWith('-'));
  const named = [];
  let firstPositional = null;
  let itemName;
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (!arg.startsWith('-') || arg.length === 1) {
      if (firstPositional === null) firstPositional = arg;
      continue;
    }
    const takesPath = PATH_PARAMETERS.some(parameter => psParameterPrefix(arg, parameter));
    const takesValue = takesPath || WRITE_VALUE_PARAMETERS.some(parameter => psParameterPrefix(arg, parameter));
    // -Path:x holds its value; -Path: (before a ( ) PowerShell reads as a value of its own) takes the next word
    const colon = arg.indexOf(':');
    let value = colon >= 0 && colon < arg.length - 1 ? arg.slice(colon + 1) : undefined;
    if (value === undefined && takesValue) value = args[++index];
    if (takesPath && value !== undefined) named.push(value);
    if (psParameterPrefix(arg, '-name') && value !== undefined) itemName = value;
  }
  // New-Item -Path <folder> -Name <file> makes <folder>/<file>; with no -Path it is the current folder's
  if (name === 'new-item' && itemName !== undefined) return [`${named[0] ?? firstPositional ?? '.'}/${itemName}`];
  // Start-Transcript with no path writes a transcript file into the user's own folders: judged as the home folder
  if (name === 'start-transcript' && named.length === 0 && firstPositional === null) {
    return [path.join(os.homedir(), 'PowerShell_transcript.txt')];
  }
  if (named.length > 0) return named;
  return firstPositional === null ? [] : [firstPositional];
}

// The words of a package manager command from its subcommand on: flag values are skipped and
// yarn workspace <name> and yarn workspaces foreach are dropped, so pnpm --filter web add react and yarn workspace web
// add react read as add.
function packageWords(name, args, extraValueFlags = []) {
  const words = positionals(args, new Set([...PACKAGE_VALUE_FLAGS.get(name), ...extraValueFlags]));
  const isForeach = words[0] === 'workspaces' && words[1] === 'foreach';
  return name === 'yarn' && (words[0] === 'workspace' || isForeach) ? words.slice(2) : words;
}

// The script a package manager command runs (npm run dev, yarn dev), or undefined.
function packageScript(name, args) {
  const scriptWords = packageWords(name, args);
  const scriptIndex = scriptWords[0] === 'run' || scriptWords[0] === 'run-script' ? 1 : 0;
  return scriptWords[scriptIndex];
}

// True for a script that serves by its name: its first part is dev, start, serve or preview (dev:web, start:dev) and no later
// part says that it ends. build:dev, db:start and dev:setup end by themselves.
function isServerScript(script) {
  const [first, ...rest] = script.toLowerCase().split(SCRIPT_NAME_SEPARATOR);
  return DEV_SCRIPTS.has(first) && !rest.some(part => ENDING_SCRIPT_PARTS.has(part));
}

// watch, watch:css, test:watch
function isWatchScript(script) {
  const parts = script.toLowerCase().split(SCRIPT_NAME_SEPARATOR);
  return parts[0] === 'watch' || parts.at(-1) === 'watch';
}

// The names of the project scripts a command runs: npm run dev, just dev, mise run dev, node --run dev, nx serve web; [] for a
// program that runs none.
function projectScripts(name, args) {
  if (PACKAGE_RUNNERS.has(name)) return [packageScript(name, args) || ''];
  if (name === 'node') {
    const runAt = args.findIndex(arg => arg === '--run' || arg.startsWith('--run='));
    return runAt < 0 ? [] : [args[runAt].slice('--run='.length) || args[runAt + 1] || ''];
  }
  if (name === 'nx') return nxTargets(args);
  const runner = TASK_RUNNERS.get(name);
  if (!runner || args.some(arg => (runner.listFlags || []).includes(arg))) return [];
  const words = positionals(args, new Set(runner.valueFlags)).filter(word => !ASSIGNMENT.test(word));
  if (runner.subcommands && !runner.subcommands.includes(words[0])) return [];
  const names = runner.subcommands || words[0] === runner.optionalSubcommand ? words.slice(1) : words;
  const scripts = runner.several ? names : names.slice(0, 1);
  return runner.startEnds ? scripts.filter(script => !/^start/i.test(script)) : scripts;
}

// nx serve web, nx run web:serve:production, nx run-many -t serve
function nxTargets(args) {
  const [subcommand = '', project = ''] = args.filter(arg => !arg.startsWith('-'));
  if (subcommand === 'run') return [project.split(':')[1] || ''];
  if (subcommand !== 'run-many' && subcommand !== 'affected') return [subcommand];
  const flagAt = args.findIndex(arg => NX_TARGET_FLAGS.has(arg.split('=')[0]));
  if (flagAt < 0) return [];
  return (args[flagAt].split('=')[1] || args[flagAt + 1] || '').split(',');
}

// Runs that watch for changes and never end: vitest watch, cargo watch, a *:watch script, webpack -w.
function isWatchRun(name, args) {
  // (cargo +nightly watch: the toolchain comes first)
  const words = args.filter(arg => !/^[-+]/.test(arg));
  if (projectScripts(name, args).some(isWatchScript)) return true;
  if (WATCH_SUBCOMMANDS.has(name)) return WATCH_SUBCOMMANDS.get(name).has(words[0]);
  return WATCH_SHORT_FLAG_COMMANDS.has(name)
    && args.some(arg => arg === '-w' || (name === 'rollup' && GROUPED_WATCH_FLAG.test(arg)));
}

// The project a `dotnet run` runs: --project <value>, --project=<value>, -p <value> (a -p value with = is a property),
// or the current folder.
function dotnetRunProject(args, cwd) {
  const beforeSeparator = args.includes('--') ? args.slice(0, args.indexOf('--')) : args;
  const flagged = beforeSeparator.find(arg => arg.startsWith('--project='));
  const flagIndex = beforeSeparator.findIndex((arg, index) => arg === '--project' || (arg === '-p' && !beforeSeparator[index + 1]?.includes('=')));
  const named = flagged ? flagged.slice('--project='.length) : beforeSeparator[flagIndex + 1] || '';
  const hasProject = Boolean(flagged) || flagIndex >= 0;
  // ~/app, $HOME/app and /c/app as Windows names them
  const project = hasProject ? toWindowsPath(foreign.expandWord(named) ?? named) : '.';
  return path.resolve(toWindowsPath(cwd || process.cwd()), project);
}

// True when a project file is a plain console project that runs to its end: only the Microsoft.NET.Sdk SDK, no window
// or host property, and an Exe or unset output type.
function dotnetProjectRunsToEnd(projectText) {
  const sdkNames = [...projectText.matchAll(DOTNET_SDK_NAMES)].map(match => match[1]);
  if (sdkNames.some(sdkName => sdkName !== DOTNET_PLAIN_SDK)) return false;
  if (DOTNET_RUNNING_PROPERTY.test(projectText)) return false;
  return [...projectText.matchAll(DOTNET_OUTPUT_TYPE)].every(match => match[1].toLowerCase() === 'exe');
}

// Whether `dotnet run` may not end (a server, a window, a worker, a dashboard, a launchSettings.json with an
// applicationUrl) or the project cannot be read: only a plain console project that runs to its end is allowed.
function dotnetRunNeverEnds(args, cwd) {
  const target = dotnetRunProject(args, cwd);
  try {
    const projectFile = DOTNET_PROJECT_FILE.test(target) ? target : dotnetProjectIn(target);
    if (!projectFile) return true;
    if (fs.statSync(projectFile).size > DOTNET_PROJECT_MAX_BYTES) return true;
    if (!dotnetProjectRunsToEnd(fs.readFileSync(projectFile, 'utf8'))) return true;
    const launchSettings = path.join(path.dirname(projectFile), 'Properties', 'launchSettings.json');
    return fs.existsSync(launchSettings) && /"applicationUrl"/.test(fs.readFileSync(launchSettings, 'utf8'));
  } catch {
    return true;
  }
}

// The one project file in a folder, or null when there are none or several (dotnet run itself refuses several).
function dotnetProjectIn(folder) {
  const projects = fs.readdirSync(folder).filter(entry => DOTNET_PROJECT_FILE.test(entry));
  return projects.length === 1 ? path.join(folder, projects[0]) : null;
}

const STATIC_SERVER_SCRIPT = /(?:^|[\\/])serve-static\.mjs$/;
function isDevServer(name, args, cwd) {
  // python -m flask run is flask run
  const moduleAt = PYTHON_COMMAND.test(name) ? args.indexOf('-m') : -1;
  if (moduleAt >= 0 && PYTHON_SERVER_MODULES.has(args[moduleAt + 1])) return isDevServer(args[moduleAt + 1], args.slice(moduleAt + 2), cwd);
  // serve --help and serve --version print and end; words after -- belong to the program the script runs, and -h is
  // flask run's --host
  const ownArgs = args.includes('--') ? args.slice(0, args.indexOf('--')) : args;
  const informationFlags = name === 'flask' ? FLASK_INFORMATION_FLAGS : INFORMATION_FLAGS;
  if (ownArgs.some(arg => arg !== '--list' && informationFlags.has(arg))) return false;
  const words = args.filter(arg => !arg.startsWith('-'));
  if (projectScripts(name, args).some(isServerScript)) return true;
  if (name === 'vite') {
    const [subcommand = 'dev'] = positionals(args, VITE_VALUE_FLAGS);
    return ['dev', 'serve', 'preview'].includes(subcommand);
  }
  if (name === 'esbuild') return args.some(arg => /^--serve(?:dir)?(?:=|$)/.test(arg));
  if (SERVER_SUBCOMMANDS.has(name)) {
    const { subcommands, valueFlags } = SERVER_SUBCOMMANDS.get(name);
    return subcommands.includes(positionals(args, new Set(valueFlags))[0]);
  }
  if (ALWAYS_SERVERS.has(name)) return true;
  // the server of the skill visual-safe-deploy
  if (name === 'node') return STATIC_SERVER_SCRIPT.test(args[interpreterScriptIndex(name, args)] || '') && args.some(arg => /^--root(?:=|$)/.test(arg));
  if (PYTHON_COMMAND.test(name)) {
    const runsManage = /(^|[\\/])manage\.py$/.test(words[0] || '') && words[1] === 'runserver';
    return runsManage || (args[args.indexOf('-m') + 1] === 'http.server' && args.includes('-m'));
  }
  if (name === 'php') return args.includes('-S') || (words[0] === 'artisan' && words[1] === 'serve');
  if (name === 'dotnet') return words[0] === 'run' && dotnetRunNeverEnds(args, cwd);
  return false;
}

// flags that may stand before the subcommand (playwright --config x.ts test)
const BROWSER_TEST_VALUE_FLAGS = new Set(['-c', '--config', '-C', '--config-file', '--project', '--reporter']);
// their subcommands that open a window and wait for a person
const INTERACTIVE_BROWSER_SUBCOMMANDS = new Map([['playwright', new Set(['codegen', 'open', 'show-trace'])], ['cypress', new Set(['open'])]]);

function isBrowserTestRun(name, args) {
  if (args.some(arg => INFORMATION_FLAGS.has(arg))) return false;
  if (name === 'lighthouse') return true;
  const subcommand = positionals(args, BROWSER_TEST_VALUE_FLAGS)[0];
  return (name === 'playwright' && subcommand === 'test') || (name === 'cypress' && subcommand === 'run');
}

function pathExists(cwd, candidate) {
  try {
    return fs.existsSync(path.resolve(cwd || process.cwd(), candidate));
  } catch {
    return false;
  }
}

// The argument indexes that name a subcommand or a package script, never a file: git commit, npm run build
function subcommandIndexes(name, args) {
  if (name === 'git') return [gitSubcommandIndex(args)];
  if (!PACKAGE_RUNNERS.has(name)) return [];
  const first = args.findIndex((arg, index) => !arg.startsWith('-') && !PACKAGE_VALUE_FLAGS.get(name).has(args[index - 1]));
  return /^run(?:-script)?$/.test(args[first]) ? [first, first + 1] : [first];
}

// Index of the git subcommand, skipping global flags (the ones in GIT_GLOBAL_VALUE_FLAGS take a separate value).
function gitSubcommandIndex(args) {
  let index = 0;
  while (index < args.length && args[index].startsWith('-')) {
    index += GIT_GLOBAL_VALUE_FLAGS.has(args[index]) ? 2 : 1;
  }
  return index;
}

// Config values set by global -c / --config-env flags before the subcommand (--config-env=<value> too).
function globalConfigValues(args, subcommandIndex) {
  const values = [];
  args.slice(0, subcommandIndex).forEach((arg, index) => {
    if (args[index - 1] === '-c' || args[index - 1] === '--config-env') values.push(arg);
    else if (arg.startsWith(CONFIG_ENV_PREFIX)) values.push(arg.slice(CONFIG_ENV_PREFIX.length));
  });
  return values;
}

// True when a global -c / --config-env turns clean.requireForce off, so git clean deletes without --force.
function dropsCleanForce(args, subcommandIndex) {
  return globalConfigValues(args, subcommandIndex).some(value => CLEAN_FORCE_OFF.test(value));
}

// True when a global -c sets core.hooksPath, which swaps out the repo's hooks.
function overridesHooksPath(args, subcommandIndex) {
  return globalConfigValues(args, subcommandIndex).some(value => GIT_HOOKS_PATH.test(value));
}

// True when a global -c defines an alias, which can hide any subcommand (git -c alias.r='reset --hard' r).
function definesAlias(args, subcommandIndex) {
  return globalConfigValues(args, subcommandIndex).some(value => GIT_ALIAS.test(value));
}

// True when any argument is the long flag, a prefix git accepts for it (--har for --hard), or a short flag group
// holding the letter (-SW holds S and W; -sSTABLE holds s, a letter of `valueLetters`, and its value). minimumLength keeps ambiguous prefixes like --m (--mixed/--merge) out.
function hasGitFlag(args, longFlag, minimumLength, shortLetter, valueLetters = '') {
  if (shortLetter && shortGroupHas(args, shortLetter, valueLetters)) return true;
  return args.some(arg => {
    const name = arg.split('=')[0];
    return name.startsWith('--') && name.length >= minimumLength && longFlag.startsWith(name);
  });
}

// gh pr checkout --force (gh co is its alias) resets the local branch to the pull request.
function checkGhCheckout(args) {
  const [group, action] = positionals(args, GH_CHECKOUT_VALUE_FLAGS);
  if (group !== 'co' && (group !== 'pr' || action !== 'checkout')) return;
  const flags = args.filter((arg, index) => !GH_CHECKOUT_VALUE_FLAGS.has(args[index - 1]));
  if (flags.some(arg => /^--force(?:=(?!false$)|$)/.test(arg)) || shortGroupHas(flags, 'f', 'bR')) {
    stop('never discard changes you did not make', 'gh pr checkout <number> without --force; else ask');
  }
}

// What to do instead of a refused discarding form, per subcommand (all of these keep every change).
function discardHint(subcommand) {
  if (subcommand === 'restore') return 'git diff to see the changes, git restore --staged to unstage; else ask';
  if (subcommand === 'reset') return 'git diff to see the changes, git reset --keep or git restore --staged to unstage; else ask';
  if (subcommand === 'clean') return 'git clean -n lists what would go; else ask';
  if (subcommand === 'switch') return 'git switch <branch> without --force; else ask';
  if (subcommand === 'submodule') return 'git submodule update or deinit without --force, which stops at local changes; else ask';
  return 'ask';
}

// Unstaging (restore --staged without --worktree) and reset without --hard/--merge keep every file change;
// the other forms throw changes away. reset --keep stays allowed: it aborts instead of overwriting a changed file.
// clean deletes only with --force, --interactive (yes | git clean -i answers its menu) or clean.requireForce off, and
// nothing with --dry-run; submodule deinit --force empties the folder of a submodule with its changes, and submodule
// update --force checks its files out over them;
// switch throws changes away with --force or --discard-changes
// (--force needs its full spelling there: --forc could also be --force-create).
const RESTORE_VALUE_LETTERS = 'sU';
// git clean -e <pattern>, -fde <pattern>
const CLEAN_VALUE_FLAGS = new Set(['-e', '--exclude']);
const CLEAN_VALUE_GROUP = /^-[a-zA-Z]*e$/;
// the words before --, which may be flags
const beforeDashes = args => (args.includes('--') ? args.slice(0, args.indexOf('--')) : args);

function discardsChanges(subcommand, rest, cleanForceOff) {
  if (subcommand === 'restore') {
    return !hasGitFlag(rest, '--staged', 4, 'S', RESTORE_VALUE_LETTERS) || hasGitFlag(rest, '--worktree', 3, 'W', RESTORE_VALUE_LETTERS);
  }
  if (subcommand === 'reset') return hasGitFlag(rest, '--hard', 3) || hasGitFlag(rest, '--merge', 4);
  if (subcommand === 'clean') {
    const flags = beforeDashes(withoutFlagValues(rest, CLEAN_VALUE_FLAGS, CLEAN_VALUE_GROUP));
    return !hasGitFlag(flags, '--dry-run', 3, 'n', 'e')
      && (cleanForceOff || hasGitFlag(flags, '--force', 3, 'f', 'e') || hasGitFlag(flags, '--interactive', 3, 'i', 'e'));
  }
  if (subcommand === 'switch') return hasGitFlag(rest, '--force', 7, 'f', 'cC') || hasGitFlag(rest, '--discard-changes', 4);
  // checkout-index -a/-f and read-tree -u --reset overwrite working-tree files
  if (subcommand === 'checkout-index') return hasGitFlag(rest, '--force', 3, 'f') || hasGitFlag(rest, '--all', 3, 'a');
  if (subcommand === 'read-tree') return rest.includes('-u') && hasGitFlag(rest, '--reset', 4);
  if (subcommand === 'submodule') {
    return ['deinit', 'update'].includes(rest.find(arg => !arg.startsWith('-'))) && hasGitFlag(rest, '--force', 3, 'f');
  }
  return false;
}

// True when a short flag group (-n, -an) holds the letter before any letter that takes a value: in -mnote the
// n is part of the message.
function shortGroupHas(args, letter, valueLetters) {
  return args.some(arg => {
    // (git am -3n: a digit is a flag of the group too)
    if (!/^-[A-Za-z\d]/.test(arg)) return false;
    for (const char of arg.slice(1)) {
      if (char === letter) return true;
      if (valueLetters.includes(char) || !/[A-Za-z\d]/.test(char)) return false;
    }
    return false;
  });
}

// The value of git config alias.<x> runs as `git <value>`, or with a leading ! as a shell command: it gets the
// same checks as that command, so an alias cannot hide one that is blocked or one that asks.
function checkGitAliasValue(cause, value, context) {
  const confirmation = context.confirmation;
  blockCause = cause;
  const text = value.startsWith('!') ? value.slice(1) : `git ${value}`;
  analyzeText(text, context, context.depth + 1, 'posix');
  blockCause = '';
  context.confirmation = confirmation || context.confirmation;
}

// The aliases git reads for a folder (repo, global and system config, includes too), name (lower case) -> value;
// null when git cannot tell. Asked once per folder.
const gitAliasesByFolder = new Map();
const DASHED_COMMAND_NAME = /^[A-Za-z0-9][A-Za-z0-9_-]*$/;
const GIT_EXEC_PATH_TIMEOUT_MS = 2000;
function configuredGitAliases(context) {
  const folder = toWindowsPath(context.cwd || context.inputCwd || process.cwd());
  if (gitAliasesByFolder.has(folder)) return gitAliasesByFolder.get(folder);
  const result = lib.run('git', ['-C', folder, 'config', '-z', '--get-regexp', '^alias\\.'], { timeout: GIT_ALIAS_TIMEOUT_MS });
  let aliases = null;
  // exit 1 with no output: no alias is set
  if (result.status === 0 || (result.status === 1 && result.stdout === '')) {
    aliases = new Map();
    result.stdout.split('\0').forEach(entry => {
      const match = /^alias\.([^\n]+)\n([\s\S]*)$/i.exec(entry);
      if (match) aliases.set(match[1].toLowerCase(), match[2]);
    });
  }
  gitAliasesByFolder.set(folder, aliases);
  return aliases;
}

// git pp with alias.pp = push: a subcommand git does not have runs the alias of that name, set earlier in the text
// (git config alias.pp push; git pp) or in git's config. Its value is checked with the words after it.
// True when git would run `git-<name>` as a program: an .exe or a script without extension in git's exec path or on PATH
// (git for Windows does not run git-<name>.cmd or .bat as one).
function runsAsGitProgram(subcommand) {
  if (!DASHED_COMMAND_NAME.test(subcommand)) return false;
  const execPath = lib.run('git', ['--exec-path'], { timeout: GIT_EXEC_PATH_TIMEOUT_MS });
  const pathText = process.env.PATH || process.env.Path || '';
  const directories = [...(execPath.status === 0 ? [execPath.stdout.trim()] : []), ...pathText.split(path.delimiter)].filter(Boolean);
  const fileNames = [`git-${subcommand}.exe`, `git-${subcommand}`];
  return directories.some(directory => fileNames.some(fileName => {
    const found = fs.statSync(path.join(directory, fileName), { throwIfNoEntry: false });
    return Boolean(found) && found.isFile();
  }));
}

function checkGitAliasUse(subcommand, rest, context) {
  const name = subcommand.toLowerCase();
  let value = context.gitAliases ? context.gitAliases.get(name) : undefined;
  if (value === undefined) {
    const aliases = configuredGitAliases(context);
    if (aliases === null) {
      if (!context.confirmation) context.confirmation = `git ${subcommand} (maybe a git alias; git's config could not be read)`;
      return;
    }
    value = aliases.get(name);
  }
  if (value === undefined) return;
  // git runs a git-<name> program before it looks at an alias of that name (git lfs, git flow); looked for only now,
  // when an alias exists, because it costs a disk search
  if (runsAsGitProgram(subcommand)) return;
  checkGitAliasValue(`git ${subcommand} (alias.${name})`, [value, ...rest.map(shellQuoted)].join(' '), context);
}

// git config [--global] [set] core.hooksPath <dir> swaps out the hooks for good; git config alias.<x> '<value>'
// may hide a blocked command behind a new name. Reading or unsetting a key stays allowed.
// git config --unset core.hooksPath turns hooks off only while the key points at a folder that holds one; unsetting a
// dead value repairs a repo. Refused too where the hook cannot tell which repo or file git changes.
function checkGitHooksUnset(globalArgs, rest, context, prefixWords) {
  const unsets = hasGitFlag(rest, '--unset', 4) || hasGitFlag(rest, '--unset-all', 9) || rest.find(arg => !arg.startsWith('-')) === 'unset';
  if (!unsets || !rest.some(arg => GIT_HOOKS_PATH.test(arg))) return;
  if (mayUnsetLiveHooksPath(globalArgs, rest, context, prefixWords)) stop('unsetting core.hooksPath turns the hooks off', 'fix the hook failure');
}

function mayUnsetLiveHooksPath(globalArgs, rest, context, prefixWords) {
  const words = [...globalArgs, ...rest, ...prefixWords];
  if (words.some(word => isComputedWord(word, context.dialect) || hasEmbeddedExpansion(word, context.dialect)
    || GIT_OTHER_REPO_WORD.test(word))) return true;
  if (COMPUTED_FOLDER_CHANGE.test(context.raw)) return true;
  const scope = rest.find(arg => GIT_CONFIG_SCOPES.has(arg)) || '--local';
  const folders = commandFolders(context, gitFolderChanges(globalArgs, prefixWords)).filter(folder => fs.existsSync(folder));
  return folders.length === 0 || folders.some(folder => mayHoldLiveHooks(folder, scope));
}

// True when core.hooksPath, as `scope` holds it for this folder, names a folder with a hook file, or git cannot tell.
function mayHoldLiveHooks(folder, scope) {
  const git = (...args) => lib.run('git', ['-C', folder, ...args], { timeout: GIT_HOOKS_TIMEOUT_MS });
  const value = git('config', scope, '--type=path', '--get', 'core.hooksPath');
  // 1: the key is not set
  if (value.status === 1) return false;
  const topLevel = git('rev-parse', '--show-toplevel');
  // outside a repo there is no local value to unset
  if (value.status === 128 && scope === '--local') return topLevel.status !== 128;
  if (value.status !== 0) return true;
  const written = value.stdout.replace(/\r?\n$/, '');
  if (topLevel.status !== 0 && !path.isAbsolute(toWindowsPath(written))) return true;
  const hooksFolder = path.resolve(topLevel.status === 0 ? topLevel.stdout.trim() : folder, toWindowsPath(written));
  return GIT_HOOK_NAMES.some(name => fs.existsSync(path.join(hooksFolder, name)));
}

function checkGitConfig(rest, context) {
  const firstWord = rest.find(arg => !arg.startsWith('-'));
  if (rest.some(arg => GIT_CONFIG_READ_FLAGS.has(arg)) || GIT_CONFIG_READ_SUBCOMMANDS.has(firstWord)) return;
  const keyIndex = rest.findIndex(word => GIT_HOOKS_PATH.test(word) || GIT_ALIAS.test(word) || CLEAN_FORCE_KEY.test(word));
  if (keyIndex < 0) return;
  const key = rest[keyIndex];
  const value = rest[keyIndex + 1];
  if (value === undefined) return;
  if (GIT_HOOKS_PATH.test(key)) stop('core.hooksPath skips the hooks', 'fix the hook failure');
  if (CLEAN_FORCE_KEY.test(key)) {
    if (!GIT_TRUE_VALUE.test(value)) stop('clean.requireForce off lets git clean delete without --force', 'leave clean.requireForce on; git clean -n lists what would go, else ask');
    return;
  }
  if (!context.gitAliases) context.gitAliases = new Map();
  context.gitAliases.set(key.replace(GIT_ALIAS, '').toLowerCase(), value);
  checkGitAliasValue(`git config ${key}`, value, context);
}

// The arguments without the value word after each flag in `valueFlags`.
// valueLetterGroup (optional): a short flag group whose last letter takes a value (-qm "text") drops that value too.
function withoutFlagValues(args, valueFlags, valueLetterGroup) {
  const result = [];
  for (let index = 0; index < args.length; index++) {
    result.push(args[index]);
    if (valueFlags.has(args[index]) || (valueLetterGroup && valueLetterGroup.test(args[index]))) index++;
  }
  return result;
}

// "$PWD/x" and $HOME/x as the path the shell hands git; any other word, or $PWD after a cd the hook cannot read, as it is.
const OWN_FOLDER_START = /^\$(?:PWD|HOME|\{(?:PWD|HOME)\})(?=[\\/]|$)/i;

function withOwnFolder(word, context) {
  if (!OWN_FOLDER_START.test(word) || (context.inUnknownFolder && /^\$\{?PWD/i.test(word))) return word;
  return foreign.expandWord(word) ?? word;
}

// git add/stage/mv/update-index --add/commit -a of a reverse-engineering target in a repo with .agents/project/re/
// (re-artifacts.js), and an add or a commit of a secret file in any repo. Loaded when a git call needs it: a missing
// module ends in the hook's own fail-closed refusal.
const GIT_RE_GUARDED = new Set(['add', 'stage', 'mv', 'update-index', 'commit']);
function checkGitReArtifacts(globalArgs, subcommand, writtenRest, writtenFlagWords, context, inputUnknown, prefixWords) {
  // (in a submodule of git submodule foreach, whose folder the hook does not know, git would list the wrong files)
  if (!GIT_RE_GUARDED.has(subcommand) || context.inSubmodules) return;
  const [rest, flagWords] = [writtenRest, writtenFlagWords].map(words => words.map(word => withOwnFolder(word, context)));
  const indexFile = context.gitIndexFile;
  const commitAll = subcommand === 'commit'
    && (hasGitFlag(flagWords, '--all', 5) || shortGroupHas(flagWords, 'a', GIT_COMMIT_VALUE_LETTERS));
  // names from xargs, fd -x {} or a variable cannot be listed; a commit message may hold a variable
  const computedNames = subcommand !== 'commit'
    && [...globalArgs, ...rest].some(word => word.includes('{}') || isComputedWord(word) || EMBEDDED_EXPANSION.test(word));
  const call = {
    globalArgs,
    prefixWords: indexFile ? [indexFile, ...prefixWords] : prefixWords,
    flagWords,
    subcommand,
    rest,
    folder: toWindowsPath(context.cwd || context.inputCwd || process.cwd()),
    copiedFiles: context.copiedFiles,
    run: lib.run,
    remainingMs: lib.remainingMs,
    toPath: toWindowsPath,
    inputUnknown: inputUnknown || computedNames || (indexFile !== null && /[$`]/.test(indexFile)),
    commitAll,
    commitPathspecs: subcommand === 'commit' ? flagWords.filter(word => !word.startsWith('-')) : [],
  };
  const verdict = require('./re-artifacts').check(call);
  if (verdict) stop(verdict.rule, verdict.hint);
  if (['add', 'stage', 'commit'].includes(subcommand)) checkGitStagedSecrets(call, context);
}

// git add -A, git add <folder>, git commit -a and a commit of what is staged take files the command does not name: refused
// when git lists a secret file among them (SHAREABLE_SECRET_NAME: only a new one). Silent when git cannot list them.
function checkGitStagedSecrets(call, context) {
  const globalArgs = withoutComputedFolders(call.globalArgs);
  const isInteractive = call.subcommand === 'commit' && (hasGitFlag(call.flagWords, '--patch', 5)
    || hasGitFlag(call.flagWords, '--interactive', 6) || shortGroupHas(call.flagWords, 'p', GIT_COMMIT_VALUE_LETTERS));
  const { stagedFiles } = require('./re-artifacts');
  for (const folder of context.gitFolders) {
    const staged = stagedFiles({ ...call, folder, globalArgs, takesChanges: call.commitAll || isInteractive }, lib.secrets.isSecretPath);
    const isTaken = file => (file.isNew || !SHAREABLE_SECRET_NAME.test(path.basename(file.path)))
      && !(call.subcommand === 'commit' && context.unstagedPaths.some(isUnstaged => isUnstaged(file.path)));
    const files = staged ? staged.files.filter(isTaken) : [];
    if (files.length === 0) continue;
    const names = files.map(file => path.relative(staged.folder, file.path).replace(/\\/g, '/'));
    const shown = names.slice(0, MAX_STAGED_SECRETS_SHOWN);
    const more = names.length > shown.length ? ` and ${names.length - shown.length} more` : '';
    stop(`never commit secrets: git ${call.subcommand} would take ${shown.join(', ')}${more}`, stagedSecretHint(call, files[0].isNew, shown));
  }
}

function stagedSecretHint(call, isNew, names) {
  if (call.subcommand === 'commit') {
    return isNew ? `git rm --cached ${names.map(shellQuoted).join(' ')} and a .gitignore line for it; a file the branch holds on purpose: ask`
      : 'git commit <paths> without it; else ask';
  }
  // the command as it was, with the secret files left out
  const dashes = call.rest.indexOf('--');
  const flags = call.rest.filter((word, index) => word.startsWith('-') && (dashes < 0 || index < dashes));
  const paths = call.rest.filter(word => !flags.includes(word) && word !== '--').map(shellQuoted);
  const words = ['git', call.subcommand, ...flags, '--', ...(paths.length > 0 ? paths : ['.']), ...names.map(name => `':!${name}'`)];
  return isNew ? `a .gitignore line for it, or ${words.join(' ')}` : `${words.join(' ')}; else ask`;
}

// The global flags of git without a -C the hook cannot read (git -C "$root" add -A): the folder is then most likely the
// repo the line works in already.
function withoutComputedFolders(globalArgs) {
  const isComputed = index => globalArgs[index] === '-C' && EMBEDDED_EXPANSION.test(globalArgs[index + 1] || '');
  return globalArgs.filter((arg, index) => !isComputed(index) && !(index > 0 && isComputed(index - 1)));
}

// git rm --cached .env, git restore --staged .env, git reset [HEAD] [.env]: a commit later in the line does not take these
// files, although git still lists them now.
function recordUnstagedPaths(globalArgs, subcommand, rest, context) {
  const isUnstaging = (subcommand === 'rm' && hasGitFlag(rest, '--cached', 3))
    || (subcommand === 'restore' && hasGitFlag(rest, '--staged', 4, 'S', RESTORE_VALUE_LETTERS))
    || (subcommand === 'reset' && !hasGitFlag(rest, '--soft', 4) && !hasGitFlag(rest, '--patch', 3, 'p'));
  if (!isUnstaging) return;
  const words = rest.filter(word => !word.startsWith('-'));
  const changes = gitFolderChanges(withoutComputedFolders(globalArgs), []);
  for (const start of context.gitFolders) {
    const folder = changes.reduce(enterFolder, start);
    const namesFile = word => GIT_PATHSPEC.test(word) || pathExists(folder, toWindowsPath(word));
    // (git reset HEAD .env, git reset abc123: a revision first)
    const paths = subcommand === 'reset' && words.length > 0 && !rest.includes('--') && !namesFile(words[0]) ? words.slice(1) : words;
    if (subcommand === 'reset' && paths.length === 0) context.unstagedPaths.push(() => true);
    for (const word of paths) {
      const matcher = GIT_PATHSPEC.test(word) ? require('./re-artifacts').globToRegExp(word) : null;
      const target = path.resolve(folder, toWindowsPath(word));
      context.unstagedPaths.push(file => (matcher ? matcher.test(lib.normalizeSlashes(path.relative(folder, file))) : foreign.isWithin(file, target)));
    }
  }
}

// The arguments as git's words ('git reset --hard') when checkGit would refuse them for discarding or stashing
// changes (a checkout path is not looked up: only checkout --force or --), else null.
function refusedGitForm(args) {
  const index = gitSubcommandIndex(args);
  const subcommand = args[index];
  const rest = args.slice(index + 1);
  const discards = discardsChanges(subcommand, rest, dropsCleanForce(args, index))
    || (subcommand === 'checkout' && (hasGitFlag(rest, '--force', 3, 'f', CHECKOUT_VALUE_LETTERS) || rest.includes('--')));
  const stashes = subcommand === 'stash' && !GIT_STASH_READ_ONLY.has(rest[0]);
  return discards || stashes ? `git ${args.join(' ')}` : null;
}

// What a git command may not do: skip the hooks, hide its real subcommand, print a secret file, commit RE artifacts or
// discard changes.
function checkGit(args, context, inputUnknown = false, prefixWords = []) {
  const index = gitSubcommandIndex(args);
  if (overridesHooksPath(args, index)) stop('core.hooksPath skips the hooks', 'fix the hook failure');
  if (definesAlias(args, index)) stop('a one-off -c alias hides the real subcommand', 'run the git command itself');
  if (globalConfigValues(args, index).some(value => GIT_INCLUDE_PATH.test(value))) {
    stop('git -c include.path pulls in a config file the hook cannot see', 'run the git command itself');
  }
  const subcommand = args[index];
  const rest = args.slice(index + 1);
  const flagWords = gitFlagWords(subcommand, rest);
  checkGitNoVerify(subcommand, flagWords);
  checkGitHooksSwitch(subcommand, prefixWords, context);
  checkGitSecretReads(subcommand, rest, index === 0 ? context : null);
  checkGitReArtifacts(args.slice(0, index), subcommand, rest, flagWords, context, inputUnknown, prefixWords);
  recordUnstagedPaths(args.slice(0, index), subcommand, rest, context);
  if (subcommand === 'config') {
    checkGitHooksUnset(args.slice(0, index), rest, context, prefixWords);
    checkGitConfig(rest, context);
  }
  if (subcommand !== undefined && !GIT_COMMANDS.has(subcommand) && !isComputedWord(subcommand)) {
    checkGitAliasUse(subcommand, rest, context);
  }
  checkGitDiscards(args, index, context, prefixWords);
}

// A git command's words without the values of its flags. rebase and am take -m, -C, -c and -t without one.
function gitFlagWords(subcommand, rest) {
  if (subcommand === 'rebase') return withoutFlagValues(rest, REBASE_VALUE_FLAGS);
  if (subcommand === 'am') return rest;
  return withoutFlagValues(rest, GIT_MESSAGE_VALUE_FLAGS, subcommand === 'commit' ? GIT_COMMIT_VALUE_GROUP : undefined);
}

// (git log -S --no-verify and git grep -e --no-verify only look for the text; an unknown subcommand may be any)
function skipsGitHooks(subcommand, flagWords) {
  if (GIT_COMMANDS.has(subcommand) && !GIT_HOOK_RUNNERS.has(subcommand)) return false;
  const flags = beforeDashes(flagWords);
  return hasGitFlag(flags, '--no-verify', 9) || (NO_VERIFY_SHORT.has(subcommand) && shortGroupHas(flags, 'n', NO_VERIFY_SHORT.get(subcommand)));
}

function checkGitNoVerify(subcommand, flagWords) {
  if (skipsGitHooks(subcommand, flagWords)) stop('--no-verify skips the hooks', 'fix the hook failure');
}

// HUSKY=0 git commit, export SKIP=lint; git commit: the hook manager's own way to skip the hooks.
function checkGitHooksSwitch(subcommand, prefixWords, context) {
  const hookSwitch = prefixWords.find(word => GIT_HOOKS_SWITCH.test(word)) ?? [...context.gitHooksSwitches][0];
  if (hookSwitch && GIT_HOOK_RUNNERS.has(subcommand)) stop(`${hookSwitch.split('=')[0]} skips the hooks`, 'fix the hook failure');
}

// git log's words without the texts it looks for (-S .env, --grep=.env)
function withoutLogTexts(rest) {
  const flags = beforeDashes(rest);
  const isText = (arg, index) => GIT_LOG_TEXT_GLUED.test(arg) || GIT_LOG_TEXT_FLAGS.has(flags[index - 1]);
  return [...flags.filter((arg, index) => !isText(arg, index)), ...rest.slice(flags.length)];
}

// git cat-file --batch prints the files whose REV:path names it reads from its input (--batch-check only their size)
function checkGitBatchReads(args, command, context) {
  const index = gitSubcommandIndex(args);
  if (args[index] !== 'cat-file' || !args.slice(index + 1).some(arg => /^--batch(?:-command)?(?:=|$)/.test(arg))) return;
  const names = codeOnInput(command).join('\n').split(/\s+/).filter(word => word.includes(':'));
  names.forEach(word => refuseSecretWord(word.slice(word.lastIndexOf(':') + 1), context));
}

// `context`: null when git works in a folder of its own (git -C x)
function checkGitSecretReads(subcommand, rest, context) {
  // git diff --no-index /dev/null .env and git show :.env / HEAD:.env read a secret file's contents, and so do
  // git cat-file -p HEAD:.env and git diff HEAD~1:.env HEAD:.env (a REV:path word names the file after its last :)
  // (git add takes files of the folder only, the others also show deleted files and other revisions)
  const folders = subcommand === 'add' && context ? secretDirectories(context) : [undefined];
  const secretRevArg = arg => {
    const file = arg.includes(':') && !GIT_EXCLUDED_PATHSPEC.test(arg) ? arg.slice(arg.lastIndexOf(':') + 1) : arg;
    return folders.some(folder => isSecretFile(file, folder));
  };
  const patchFlag = rest.some(arg => GIT_PATCH_FLAG.test(arg));
  const leavesPatchOut = !patchFlag && rest.some(arg => GIT_NO_PATCH_FLAG.test(arg));
  if (GIT_SECRET_READ_SUBCOMMANDS.has(subcommand) && !(subcommand === 'diff' && leavesPatchOut)
    && secretReadCandidates(subcommand, rest).some(secretRevArg)) {
    secretReadBlocked();
  }
  if (subcommand === 'show' && rest.some(arg => arg.includes(':') && secretRevArg(arg))) secretReadBlocked();
  // git show HEAD -- .env prints the file's changes unless --stat, --name-only or -s leaves the patch out
  const showsPatch = subcommand === 'show' && !leavesPatchOut;
  // git stash show -p -- .env, like git log -p
  const stashPatch = subcommand === 'stash' && rest[0] === 'show' && patchFlag;
  // git range-diff always prints the patches of two ranges
  const rangeDiffPatch = subcommand === 'range-diff';
  if ((showsPatch || stashPatch || rangeDiffPatch || (GIT_PATCH_LOG_SUBCOMMANDS.has(subcommand) && patchFlag)) && withoutLogTexts(rest).some(secretRevArg)) {
    secretReadBlocked();
  }
}

// restore and reset discard changes in the forms of discardsChanges; checkout with --force or with a path: a GIT_PATHSPEC
// word, or one that exists from any folder the command may run in (commandFolders), git -C and --work-tree applied.
function checkGitDiscards(args, index, context, prefixWords) {
  const subcommand = args[index];
  const rest = args.slice(index + 1);
  if (discardsChanges(subcommand, rest, dropsCleanForce(args, index))) stop('never discard changes you did not make', discardHint(subcommand));
  if (subcommand === 'stash' && !GIT_STASH_READ_ONLY.has(rest[0])) {
    stop('never stash changes you did not make', 'commit your own work on a branch or use git worktree add; git stash list or show to read; else ask');
  }
  if (subcommand !== 'checkout') return;
  if (hasGitFlag(rest, '--force', 3, 'f', CHECKOUT_VALUE_LETTERS)) stop('never discard changes you did not make', 'git switch <branch> to change branches; else ask');
  if (rest.some(arg => GIT_SAFE_FLAGS.has(arg))) return;
  const directories = commandFolders(context, gitFolderChanges(args.slice(0, index), prefixWords));
  const withoutExpansions = arg => (context.dialect === 'powershell'
    ? arg.replace(TEXT_TYPE, '').replace(STATIC_CALL_TEXT, '').replace(NULL_CONDITIONAL_MEMBER, '$1') : arg).replace(EXPANSION_TEXT, '');
  const namesPath = rest.some(arg => !arg.startsWith('-') && (GIT_PATHSPEC.test(withoutExpansions(arg))
    || directories.some(directory => pathExists(directory, toWindowsPath(arg)))));
  if (rest.includes('--') || hasGitFlag(rest, '--pathspec-from-file', 13) || namesPath) pathCheckoutBlocked();
}

function pathCheckoutBlocked() {
  stop('never discard changes you did not make', 'git switch <branch> to change branches; restoring files needs the owner\'s go');
}

// git -C $(git rev-parse --show-toplevel) checkout src/a.txt: the hook cannot look the word up in a folder a $( ) gives,
// so it may be a file whose changes the checkout throws away. submodule foreach, bisect run and rebase -x run a command
// there. A $( ) in any other option before the subcommand counts too. git checkout $(git merge-base main HEAD) "$f" puts
// files back whose names the hook cannot see, wherever it runs. `tokens` are git's words, `args` their texts (with the
// word xargs adds and the $( ) the line ends with).
function computedFolderReason(tokens, args) {
  const index = gitSubcommandIndex(args);
  const subcommand = args[index];
  const rest = args.slice(index + 1);
  const firstWord = rest.find(arg => !arg.startsWith('-'));
  const runsCommand = (GIT_COMMAND_RUNNERS.has(subcommand) && GIT_COMMAND_RUNNERS.get(subcommand) === firstWord)
    || (subcommand === 'rebase' && hasGitFlag(rest, '--exec', 4, 'x'));
  const mayNameFile = subcommand === 'checkout' && firstWord !== undefined && !rest.some(arg => GIT_SAFE_FLAGS.has(arg));
  if (!runsCommand && !mayNameFile) return null;
  const risk = runsCommand ? 'it runs a command there' : 'it may discard changes to a file';
  if (tokens.slice(0, index).some(token => token.group)) {
    return `git ${subcommand} ${rest.join(' ')} (in a folder the hook cannot see, or with a computed option; ${risk})`;
  }
  const revision = mayNameFile ? tokens.findIndex((token, at) => at > index && token.group) : -1;
  if (revision < 0 || !args.slice(revision + 1).some(arg => !arg.startsWith('-') && /[$`]/.test(arg))) return null;
  return `git checkout ${rest.join(' ')} (of files the hook cannot see; ${risk})`;
}

// The commands git runs itself, from git's own words: the words after submodule foreach or bisect run, and the value of
// each rebase --exec: { words, isText: one word, a text git hands to a shell (no word: a $( ) or xargs gives it),
// inSubmodules: it runs in the folders of the submodules }.
// `goesOn`: a $( ) or the input of xargs adds words at the end.
function gitInnerCommands(tokens, goesOn) {
  const values = tokens.map(token => token.value);
  const index = gitSubcommandIndex(values);
  if (values[index] === 'rebase') return rebaseExecTokens(tokens.slice(index + 1)).map(words => ({ words, isText: true }));
  const isWord = (value, at) => at > index && !value.startsWith('-');
  const runsAt = values.findIndex(isWord);
  if (runsAt < 0 || !GIT_COMMAND_RUNNERS.has(values[index]) || GIT_COMMAND_RUNNERS.get(values[index]) !== values[runsAt]) return [];
  const start = values.findIndex((value, at) => at > runsAt && !value.startsWith('-'));
  const words = start < 0 ? [] : tokens.slice(start);
  return [{ words, isText: words.length + (goesOn ? 1 : 0) < 2, inSubmodules: values[index] === 'submodule' }];
}

// The value of each -x and --exec of git rebase: the next word (-x 'npm test', -ix 'npm test') or glued on (--exec='npm
// test'). A letter before the x that takes a value itself (-Xtheirs, -s, -S, -C, -r) ends the group.
function rebaseExecTokens(tokens) {
  const found = [];
  for (let index = 0; index < tokens.length; index++) {
    const token = tokens[index];
    const flag = /^(?:--ex(?:ec?)?(?:=|$)|-[^-sxXSCr]*x)/.exec(token.value);
    if (!flag) continue;
    const withoutFlag = value => value.slice(flag[0].length);
    // (--exec=$(cmd) at the end of the line: the $( ) gives the value)
    if (token.value === '--exec=') found.push([]);
    else if (token.value === flag[0]) found.push(tokens.slice(++index, index + 1));
    else found.push([{ ...token, value: withoutFlag(token.value), variants: token.variants && token.variants.map(withoutFlag) }]);
  }
  return found;
}

// The file a word may read: a flag word's glued value (--file=.env, -Path:.env), dd's if=/of= value, curl's @file;
// null for an exclusion glob or a plain flag.
function secretCandidateOf(word) {
  if (!word) return null;
  // a leading ! is an exclusion glob (rg --glob '!*.pem'), and so is git's :!, :^ or :(exclude): a filter, never a file the
  // command reads
  if (word.startsWith('!') || GIT_EXCLUDED_PATHSPEC.test(word)) return null;
  let value = word.startsWith('-') ? word.replace(/^-[^=:]*[=:]/, '') : word;
  if (value.startsWith('-') || value.startsWith('!')) return null;
  // dd reads if=<file> and writes of=<file>
  value = value.replace(/^(if|of)=/i, '');
  // curl -d @.env, -F f=@.env and -F 'f=<.env' (httpie x=@.env) send the file's contents
  value = value.replace(/^(?:[\w.-]*=)?[@<]/, '');
  // https://example.com/cert.pem is no file of this PC (s3:// and file:// may be a store of secrets)
  return /^https?:\/\//i.test(value) ? null : value;
}

// A file name of secrets.js's list, or a glob that could match one (cat .e*, cat .*, cat ~/.ssh/id_*, cat *.pem; a
// catch-all such as * or *.* is none), or one of the client's credential stores by its whole path (relative to `directory`).
function isSecretFile(word, directory) {
  const value = secretCandidateOf(word);
  return value !== null && value !== '' && lib.secrets.mayNameSecret(value, directory);
}

// True when the word names a secret file in any folder the command line may be in (never hand isSecretFile to .some():
// its second argument is the folder, not the index).
function namesSecretFile(word, context) {
  return secretDirectories(context).some(folder => isSecretFile(word, folder));
}

// Refuses the read when the word names a secret file in any folder the command line may be in, with the hint of the
// store it names.
function refuseSecretWord(word, context) {
  const folders = secretDirectories(context);
  const matched = folders.findIndex(folder => isSecretFile(word, folder));
  if (matched >= 0) secretReadBlocked(word, folders[matched]);
}

// The folders a relative word of a command may be relative to, as Windows paths: the working directory when the hook
// knows it, else (after cd ~ ; ..., a newline, ||, a subshell or pushd) the start folder and every folder the line
// changed to, and an undefined one when a cd went to a folder the hook cannot read (cd "$x"). Never empty: a word is then
// read against the hook's own folder.
function secretDirectories(context) {
  // a followed cd's folder is a Git Bash path (cd /tmp/x && ...): resolved as recordDirectoryChange resolves it
  const followed = context.cwd ? foreign.directoryOf(context.cwd, context.pathDirectories || []) : null;
  const folders = followed ? [followed] : [context.inputCwd, ...(context.pathDirectories || []), ...context.candidateDirectories];
  const known = [...new Set(folders.filter(Boolean).map(toWindowsPath))];
  const isUnknown = known.length === 0 || (!followed && context.inUnknownFolder);
  return isUnknown ? [undefined, ...known] : known;
}

// Every folder a command may run in, as Windows paths: the followed directory, the start folder and those of
// secretDirectories (which gives only the followed one when there is one, so the union never loses a folder). With
// `changes` (the folder values a command's own options give, in order: git -C a -C b) also each of them after the
// changes. A folder the hook cannot read (cd "$x") adds nothing; the known ones stay.
function commandFolders(context, changes = []) {
  const known = [context.cwd, context.inputCwd, ...secretDirectories(context)].filter(Boolean).map(toWindowsPath);
  // an absolute change stands alone (directoryOf reads /tmp and variables too), a relative one starts at the folder
  const changed = changes.length === 0 ? [] : known.map(folder => changes.reduce(enterFolder, folder));
  return [...new Set([...known, ...changed])];
}

const enterFolder = (folder, change) => foreign.directoryOf(change, []) || path.resolve(folder, toWindowsPath(change));

// The folders git's own arguments and variables move it to, in the order git applies them: each -C, then the work tree
// (--work-tree or GIT_WORK_TREE=).
function gitFolderChanges(globalArgs, prefixWords) {
  const folders = [];
  const workTrees = prefixWords.filter(word => word.startsWith('GIT_WORK_TREE=')).map(word => word.slice('GIT_WORK_TREE='.length));
  for (let index = 0; index < globalArgs.length; index++) {
    const arg = globalArgs[index];
    if (arg.startsWith('--work-tree=')) workTrees.push(arg.slice('--work-tree='.length));
    if (!GIT_GLOBAL_VALUE_FLAGS.has(arg)) continue;
    const value = globalArgs[++index];
    if (arg === '-C') folders.push(value);
    if (arg === '--work-tree') workTrees.push(value);
  }
  return [...folders, ...workTrees.slice(-1)].filter(Boolean);
}

// A PowerShell command's bound arguments (see powershellArguments) without each -Exclude (-ex, -Exclude:x too) and
// its value: what a copy, move, read or listing leaves out, which it never reads. The value is the one bound argument
// after it, so a list ('.env', '.git' or .env, .git) is left out whole, and a quoted comma ('x,' .env) is text: .env
// is read. A value glued on (-Exclude:x) takes no word after it.
function withoutExcludeValues(bound) {
  const kept = [];
  for (let index = 0; index < bound.length; index++) {
    const { value } = bound[index];
    const name = value.toLowerCase().split(':')[0];
    if (name.length < 3 || !'-exclude'.startsWith(name)) {
      kept.push(bound[index]);
      continue;
    }
    const glued = value.includes(':') && !value.endsWith(':');
    if (!glued) index++;
  }
  return kept;
}

// The -e or -f of a short option that gives rg, grep, sed or awk its pattern or script (-e'x', -ne x, -fx): { letter, glued:
// the value standing in the same word, '' for the next one }; null for any other word.
function patternOption(arg, { valueFlags, patternFlags, fileFlags }) {
  const letter = firstValueLetter(arg, new Set([...valueFlags, ...patternFlags]));
  if (!letter || !(patternFlags.has(`-${letter}`) || fileFlags.has(`-${letter}`))) return null;
  return { letter, glued: arg.slice(arg.indexOf(letter, 1) + 1) };
}

// The options whose values name no file the command reads: what it leaves out (tar --exclude .env, zip -x a.txt .env, robocopy
// /XF .env) and a path into its data (gh --jq .data.key, jq --arg key x). values: option -> how many words it takes; glued: the
// option with its value in one word; list: the option that takes every word up to the next listEnd.
const EXCLUDED_BY_FLAG = { values: new Map([['--exclude', 1]]), glued: /^--exclude=/ };
const NO_FILE_OPTIONS = new Map([
  ...['tar', 'bsdtar', 'rsync', 'grep', 'egrep', 'fgrep'].map(name => [name, EXCLUDED_BY_FLAG]),
  ['diff', { values: new Map([['--exclude', 1], ['-x', 1]]), glued: /^--exclude=/ }],
  ['zip', { values: new Map(), list: /^(?:-x|--exclude)$/, listEnd: /^[-@]/ }],
  ['robocopy', { values: new Map(), list: /^\/{1,2}x[fd]$/i, listEnd: /^\// }],
  ['gh', { values: new Map([['--jq', 1], ['-q', 1], ...[...TEXT_VALUE_FLAGS.get('gh').separate].map(flag => [flag, 1])]),
    glued: /^--(?:jq|title|body|subject|notes|search)=/ }],
  ['jq', { values: new Map([['--arg', 2], ['--argjson', 2]]) }],
]);
const SD_VALUE_FLAGS = new Set(['-f', '--flags', '-n', '--max-replacements']);
const YQ_EVAL_COMMANDS = new Set(['e', 'eval', 'ea', 'eval-all']);

// A command's arguments without the values of its NO_FILE_OPTIONS, the code an interpreter gets as text (node -p "x.key": the
// files it reads are checkInterpreterSecretReads'), the keys of npm pkg get and yq's eval.
// curl -F "f=@a.txt,b.txt;type=text/plain", -F 'f=<.env' and --form: the files one form value sends; a plain value and the
// text of --form-string send none.
const CURL_FORM_FLAG = /^(?:-[a-zA-Z#]*F|--form(?:=|$))/;
const CURL_FORM_FILES = /^[^=]*=\s*[@<]([\s\S]*)$/;
const CURL_FORM_ATTRIBUTE = /^\s*(?:type|filename|headers|encoder|format)=/i;

function curlFileArgs(args) {
  const kept = [];
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    const flag = CURL_FORM_FLAG.exec(arg);
    if (arg === '--form-string') index++;
    else if (!flag && !arg.startsWith('--form-string=')) kept.push(arg);
    if (!flag) continue;
    const value = arg.slice(flag[0].length) || args[++index] || '';
    const parts = (CURL_FORM_FILES.exec(value)?.[1] || '').match(/(?:"(?:\\.|[^"\\])*"|[^",;])+/g) || [];
    kept.push(...parts.filter(part => !CURL_FORM_ATTRIBUTE.test(part)).map(part => part.trim().replace(/^"|"$/g, '')));
  }
  return kept;
}

function possibleFileArgs(name, args) {
  if (name === 'curl') return curlFileArgs(args);
  if (PACKAGE_RUNNERS.has(name) && args[0] === 'pkg') return [];
  // sd <pattern> <replacement> <files>
  if (name === 'sd') return positionals(args, SD_VALUE_FLAGS).slice(2);
  if (name === 'yq' && YQ_EVAL_COMMANDS.has(args.find(arg => !arg.startsWith('-')))) return args.filter(arg => !YQ_EVAL_COMMANDS.has(arg));
  const codeIndex = CODE_INTERPRETERS.has(name) && !POWERSHELL_SHELL_WORDS.has(name) ? interpreterCode(name, args).index : -1;
  if (codeIndex >= 0) return args.filter((arg, index) => index !== codeIndex);
  const options = NO_FILE_OPTIONS.get(name);
  if (!options) return args;
  const kept = [];
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (arg === '--') return [...kept, ...args.slice(index)];
    if (options.list?.test(arg)) while (index + 1 < args.length && !options.listEnd.test(args[index + 1])) index++;
    else if (options.values.has(arg)) index += options.values.get(arg);
    else if (!options.glued?.test(arg)) kept.push(arg);
  }
  return kept;
}

// The words a reading command may take as files: for rg, grep, sed and awk not the pattern or script (the first
// positional unless -e/-f gives it, and every -e value), so rg id_rsa src only searches for the text. yq's only word is
// its file (yq .env), unless the command `readsInput` (cat x.yml | yq .env.FOO) or -n gives it none.
function secretReadCandidates(name, allArgs, readsInput = true) {
  const args = possibleFileArgs(name, allArgs);
  // rg --files lists file names and reads no content
  if (name === 'rg' && args.includes('--files')) return [];
  const syntax = PATTERN_FIRST_COMMANDS.get(name);
  if (!syntax) return args;
  let patternGiven = args.some(arg => syntax.patternFlags.has(arg) || syntax.fileFlags.has(arg)
    || patternOption(arg, syntax) || /^--(regexp|file|expression)=/.test(arg));
  const candidates = [];
  let firstWord;
  let hasFile = patternGiven;
  // after -- every word is the pattern or a file, a dash word too (rg -- -x .env)
  let optionsEnded = false;
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    const option = optionsEnded ? null : patternOption(arg, syntax);
    if (!optionsEnded && arg === '--') {
      optionsEnded = true;
    } else if (optionsEnded) {
      if (patternGiven) candidates.push(arg);
      patternGiven = true;
    } else if (option) {
      const value = option.glued || args[++index];
      if (syntax.fileFlags.has(`-${option.letter}`)) candidates.push(value);
    } else if (syntax.patternFlags.has(arg)) {
      index++;
    } else if (arg.startsWith('-') && arg.length > 1) {
      candidates.push(arg);
      if (syntax.valueFlags.has(arg) || clusterTakesNextWord(arg, syntax.valueFlags)) candidates.push(args[++index]);
    } else if (patternGiven) {
      candidates.push(arg);
      hasFile = true;
    } else {
      patternGiven = true;
      firstWord = arg;
    }
  }
  const isLoneFile = name === 'yq' && !hasFile && !readsInput && firstWord !== undefined && !args.some(arg => /^(?:-n|--null-input)$/.test(arg));
  return isLoneFile ? [...candidates, firstWord] : candidates;
}

// True when a command's input comes from a pipe, a < file, a heredoc or a here-string, or xargs adds words of its own.
function readsItsInput(command) {
  return PIPE_LINKS.has(command.before) || PIPE_LINKS.has((command.beforeOperators || []).at(-1)) || command.inputs.length > 0
    || command.heredocs.length > 0 || command.hereStrings.length > 0 || Boolean(command.xargsInputUnknown);
}

// ${C:.env} reads a file through PowerShell's drive provider; [IO.File]::ReadAllText('.env') and the other .NET reads,
// opens, copies and moves take the path as their first argument.
function checkPowershellSecretReads(written, context) {
  // "$((Get-Location).Path)\.env" and [IO.Path]::Combine($PWD, '.env') as the path they give
  const text = written.replace(/\$?\(\s*(?:\(\s*)?(?:get-location|gl|pwd)\s*\)(?:\s*\.path\s*\)?)?/gi, '$PWD')
    .replace(/\[(?:system\.)?io\.path\]::(?:combine|join)\(([^()]*)\)/gi, (call, parts) => parts.split(',').map(part => part.trim().replace(/^['"]|['"]$/g, '')).join('/'));
  for (const match of text.matchAll(PROVIDER_PATH_WORD)) refuseSecretWord(match[1], context);
  for (const pattern of [DOTNET_FILE_READ, DOTNET_FILE_CAST, DOTNET_FILE_NEW_OBJECT]) {
    for (const match of text.matchAll(pattern)) {
      // $p = '.env'; [IO.File]::ReadAllText($p)
      const variable = /^\$([A-Za-z_]\w*)$/.exec(match[2].trim());
      match[2] = (variable && variableValue(variable[1], context, 'powershell').value) || match[2];
      refuseSecretWord(match[2], context);
      if (!DOTNET_FILE_TRANSFER.test(match[0])) refuseDotNetConfigRead(match, text, context);
    }
  }
}

// (the - of uv run - is python's: it reads its code on stdin)
const runsCode = name => CODE_INTERPRETERS.has(name) || name === '-';

// The literal code a command is given on its input: a heredoc, a here-string, or the text a pipe or <( ) hands it.
const codeOnInput = command => [...command.heredocs.map(heredoc => heredoc.body), ...command.hereStrings, ...(command.pipedCode || [])];

// The code an interpreter runs (python -c, node -e, deno eval, a heredoc or pipe fed to it) reads a secret file through a read
// call whose first argument is a quoted path: open('.env'), readFileSync(".env"), Deno.readTextFile('.env'),
// File.read('.env'), file_get_contents('.env'), dotenv_values('.env'), and Path('.env').read_text(). Only read calls
// count: os.path.exists('.env') or a text that names .env passes, and so does open('.env', 'w'), a write. The client's own
// settings file is read by require('<file>') and import too.
function checkInterpreterSecretReads(name, args, command, context) {
  if (!runsCode(name)) return;
  for (const code of [...args, ...codeOnInput(command)].map(withQuotedPaths)) {
    // the keys the code reads after the call; its ( is still open, that of .read_text is not read yet
    const showsAfter = (match, openCalls, end) => (secret, config) => lib.secrets.placesHold(
      lib.secrets.codePlaces(code, match.index, end, config.names, openCalls), secret);
    if (CODE_DEFAULT_ENV_READ.test(code)) secretReadBlocked();
    for (const match of code.matchAll(CODE_READ_CALL)) {
      const writes = match[4] !== undefined && CODE_WRITE_MODE.test(match[4]) && !CODE_TRANSFER_CALL.test(match[0]);
      if (writes) continue;
      refuseSecretWord(match[2], context);
      if (CODE_TRANSFER_CALL.test(match[0])) refuseKeyFolder(match[2], context.pathDirectories);
      refuseConfigWord(match[2], context, showsAfter(match, 1, match.index + match[0].length));
    }
    if (name === 'perl') [...code.matchAll(PERL_OPEN)].forEach(match => refuseSecretWord(match[3], context));
    for (const match of code.matchAll(CODE_PATH_READ)) {
      refuseSecretWord(match[2], context);
      const end = match.index + match[0].length;
      refuseConfigWord(match[2], context, showsAfter(match, 0, end + /^(?:\s*\([^()]*\))?/.exec(code.slice(end))[0].length));
    }
    for (const match of code.matchAll(CODE_MODULE_READ)) {
      refuseConfigWord(match[2], context, showsAfter(match, 1, match.index + match[0].length));
    }
  }
}

// Code with the quoted path written where a call takes it: p = 'x'; open(p) as open('x'), p = Path('x'); p.read_text() as
// Path('x').read_text(), and import s from 'x' as s = require('x').
function withQuotedPaths(code) {
  const written = code.replace(CODE_EXPANDED_PATH, '$1').replace(CODE_SAME_PATH, '$1').replace(CODE_IMPORT, '$1 = require($2)');
  const assigned = [...written.matchAll(CODE_PATH_VARIABLE)];
  if (assigned.length === 0) return written;
  return written.replace(CODE_VARIABLE_USE, (text, argument, receiver, index) => {
    const value = assigned.findLast(match => match[1] === (argument || receiver) && match.index < index);
    if (!value) return text;
    return argument ? `(${value[2]}` : `Path(${value[2]})`;
  });
}

// A name printer (NAME_PRINTERS) that prints a secret file's name and hands its output on reads it: into a
// pipe that reaches a command using the names as paths, a $( ) or backticks, a PowerShell assignment, an outer
// command of a ( ) (gc (gi .env)), a ( ) whose item gets a method call ((Get-Item .env).Length passes), fd -x, or a
// file (ls .env > l.txt). It prints one when its words name one, a filter after it does (ls -a | grep -x .env), or it
// lists a folder that holds one (ls -A | xargs cat). The client's own settings file is read whole when a reader stands on
// the line that gets its name; without one the name or its size is only shown (echo "$(ls -l f)").
function checkSecretNamesHandedOn(command, name, args, words, start, context) {
  if (!NAME_PRINTERS.has(name)) return;
  const { dialect } = context;
  const pipe = followNamesPipe(command, context);
  // Join-Path ~ .aws/credentials
  const named = name === 'join-path' ? [...args, args.filter(arg => !arg.startsWith('-')).join('/')] : args;
  const secretArg = named.find(arg => namesSecretFile(arg, context));
  const namesSecret = secretArg !== undefined || pipe.filterNamesSecret;
  const powershell = dialect === 'powershell';
  const callsItem = powershell && command.after === ')' && !readsMember(command.next);
  const execs = name === 'fd' && fdExecParts(args).run !== null;
  const assigned = assignsOutput(words, start, dialect);
  const writesNames = command.redirectTargets.some(target => !isNullTarget(target, dialect)
    && !isCmdNullDevice(target, dialect));
  // Test-Path (Get-Item .env) only tests the file; Test-Path ($p = Get-Item .env), a pipe or a redirect in the
  // ( ) keeps or passes on its name
  const outerWords = powershell && isArgumentGroup(command) ? command.previous.words.map(token => token.value) : [];
  const testsOnly = commandName(outerWords[commandStart(outerWords, null, dialect)] || '') === 'test-path';
  if (testsOnly && !assigned && !writesNames && !pipesInsideGroup(command) && !args.some(isOutputVariableFlag)) return;
  const loopItem = powershell ? foreachItemOf(command) : undefined;
  const loops = loopItem !== undefined && handsOnItem(command, loopItem);
  if (loopItem !== undefined && !loops && !assigned && !writesNames && !pipe.reachesPathUser) return;
  const handedOn = loops || context.outputHandedOn || pipe.reachesPathUser || SUBSTITUTION_OPENERS.has(command.before)
    || assigned || callsItem || (powershell && isArgumentGroup(command)) || execs;
  if (namesSecret && (handedOn || writesNames)) {
    if (secretArg !== undefined) refuseSecretWord(secretArg, context);
    secretReadBlocked();
  }
  context.runsPlainly = words.slice(0, start).every(word => STATEMENT_WORD.test(word));
  if (!namesSecret && handedOn && listsSecretFile(name, args, context) && !lineOnlyShowsNames(context)) secretReadBlocked();
  if (handedOn && lib.client.configsWithSecrets && !PATH_PART_PRINTERS.has(name) && lineHoldsReader(context)) {
    named.forEach(arg => refuseConfigWord(arg, context));
  }
}

// -OutVariable p, -ov p, -PipelineVariable:p, -pv p: the variable gets what the command prints.
function isOutputVariableFlag(arg) {
  return /^-(?:ov|pv)(?::|$)/i.test(arg) || (arg.length > 4 && (psParameterPrefix(arg, '-outvariable') || psParameterPrefix(arg, '-pipelinevariable')));
}

// True when the output of a command in ( ) goes into a pipe before the last of its ( ) closes: ((gi x) | tee -Variable p).
function pipesInsideGroup(command) {
  let open = (command.beforeRawOperators || []).filter(operator => GROUP_OPENERS.has(operator)).length;
  for (const operator of command.afterRawOperators || []) {
    if (open === 0) return false;
    if (PIPE_LINKS.has(operator)) return true;
    if (operator === ')') open--;
  }
  return PIPE_LINKS.has(command.after);
}

// True when a command of the line, or of the line around its $( ), reads files; one that only filters names (| head) does
// not, nor one whose words are all literal (jq .model x.json), unless a pipe, a $( ) or a ( ) hands it a name.
// A copy made under the printed name and read by its own (cp "$b" x.json; cat x.json) passes, as cp <file> x.json does.
function lineHoldsReader({ text, outputHandedOn, dialect }) {
  const line = `${outputHandedOn || ''}\n${text}`;
  const key = `${dialect} ${line}`;
  if (!linesWithReader.has(key)) linesWithReader.set(key, holdsReader(line, dialect));
  return linesWithReader.get(key);
}

// The answers of lineHoldsReader: every command of a line asks for the same line.
const linesWithReader = new Map();

function holdsReader(line, dialect) {
  return splitCommands(lex(line, dialect).tokens, dialect).some(command => {
    const { before, beforeOperators = [], afterOperators = [], heredocs } = command;
    const words = command.words.map(token => token.value);
    const start = commandStart(words, null, dialect);
    const name = commandName(words[start] || '');
    if (PIPE_LINKS.has(before) && NAME_ONLY_FILTERS.has(name) && !runsByXargs(words, start)) return false;
    const canGetName = beforeOperators.some(link => PIPE_LINKS.has(link)) || /[(<]/.test(afterOperators[0]) || runsByXargs(words, start);
    const texts = [...words, ...command.inputs, ...command.hereStrings, ...heredocs.map(heredoc => heredoc.body)];
    if (!canGetName && !texts.some(text => /[$`@%({]/.test(text))) return false;
    return CONFIG_TEXT_READERS.has(name) || name === 'rg' || CODE_INTERPRETERS.has(name);
  });
}

// True when no command of the line, or of the line around its $( ), can open the files a folder listing names: each one that
// can get a name (as in holdsReader) only shows, filters, counts or keeps it. Any command not known for that counts as a reader.
function lineOnlyShowsNames({ text, outputHandedOn, dialect }) {
  const line = `${outputHandedOn || ''}\n${text}`;
  const key = `names ${dialect} ${line}`;
  if (!linesWithReader.has(key)) {
    linesWithReader.set(key, textOnlyShowsNames(line, dialect));
  }
  return linesWithReader.get(key);
}

function textOnlyShowsNames(text, dialect) {
  const { tokens, substitutions } = lex(text, dialect);
  return splitCommands(tokens, dialect).every(command => onlyShowsNames(command, dialect))
    && substitutions.every(({ body }) => textOnlyShowsNames(body, dialect));
}

// fd's own words and those of the command it runs on the names (-x cat, -Hx cat {}, --exec=cat): run is null without one.
function fdExecParts(args) {
  for (let index = 0; index < args.length && args[index] !== '--'; index++) {
    const long = /^--exe[^=]*(?:=(.*))?$/s.exec(args[index]);
    if (long) return { own: args.slice(0, index), run: [long[1], ...args.slice(index + 1)].filter(word => word !== undefined) };
    if (!/^-[a-zA-Z]/.test(args[index])) {
      if (FD_VALUE_FLAGS.has(args[index]) || FD_ROOT_FLAGS.has(args[index])) index++;
      continue;
    }
    const letters = args[index].slice(1);
    const at = [...letters].findIndex(letter => /[xX]/.test(letter) || FD_VALUE_LETTERS.includes(letter));
    if (at < 0) continue;
    const rest = letters.slice(at + 1);
    if (/[xX]/.test(letters[at])) {
      return { own: [...args.slice(0, index), ...(at > 0 ? [`-${letters.slice(0, at)}`] : [])], run: [...(rest ? [rest.replace(/^=/, '')] : []), ...args.slice(index + 1)] };
    }
    if (rest === '') index++;
  }
  return { own: args, run: null };
}

// Commands that print or filter the lines a pipe hands them, and read a file only when they are given one.
const NAME_LINE_FILTERS = new Set(['head', 'tail', 'wc', 'sort', 'uniq', 'cut', 'tr', 'grep', 'rg', 'cat', 'nl', 'tac', 'awk', 'gawk']);
const AWK_READS_OR_RUNS = /\b(?:system|getline|ARGV)\b|\|/;
const NAME_LIST_SHOWERS = new Set([...NAME_PRINTERS, ...SHELL_TEXT_PRODUCERS, ...NAME_ONLY_FILTERS, 'foreach-object', '%', 'foreach', 'group-object',
  'group', 'convertto-json', 'convertto-csv', 'out-file', 'out-host', 'out-null', 'set-content', 'add-content', 'get-unique', 'gu', 'get-date', 'test-path',
  'for', 'read', 'test', '[', '[[', ':', 'true', 'return', 'break', 'continue', 'in']);
// $_.Name, $n, .Count, 'text', 5: a value, not a call and nothing that opens the file ($_.OpenText())
const SHOWN_VALUE = /^(?:[$.][\w:.{}[\]]*|\d\w*)$/;
const OPENS_ITEM = /^\.?open|\.(?:open|read)|\]::|\(/i;
const POSIX_TEXT_COMMANDS = new Set([...SHELL_TEXT_PRODUCERS, 'test', '[', '[[']);

// True when a word may call a method that opens a file; the commands in its $( ) are judged on their own.
function mayOpenItem(token, name, dialect) {
  if (dialect !== 'powershell' && POSIX_TEXT_COMMANDS.has(name)) return false;
  const ownText = (token.expansions || []).filter(expansion => /^(?:\$\(|`)/.test(expansion)).reduce((text, expansion) => text.replace(expansion, () => ''), token.value);
  return OPENS_ITEM.test(ownText);
}

function onlyShowsNames(command, dialect) {
  const { before, beforeOperators = [], afterOperators = [], heredocs } = command;
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  if (start >= words.length) return true;
  const name = commandName(words[start]);
  const args = words.slice(start + 1);
  if (runsByXargs(words, start)) return false;
  const run = name === 'fd' ? fdExecParts(args).run : null;
  if (run !== null) return NAME_SHOWING_PROGRAMS.has(commandName(run[0] || ''));
  const isPiped = PIPE_LINKS.has(before);
  const texts = [...words, ...command.inputs, ...command.hereStrings, ...heredocs.map(heredoc => heredoc.body)];
  const getsNames = isPiped || beforeOperators.some(link => PIPE_LINKS.has(link) || link === '{') || /[(<]/.test(afterOperators[0])
    || texts.some(text => /[$`@%({]/.test(text));
  if (!getsNames) return true;
  if (command.words.slice(start + 1).some(token => mayOpenItem(token, name, dialect))) return false;
  if (dialect !== 'powershell' && NAME_LINE_FILTERS.has(name)) {
    const files = secretReadCandidates(name, args).filter(arg => !arg.startsWith('-'));
    return isPiped && files.length === 0 && !(AWK_COMMANDS.has(name) && AWK_READS_OR_RUNS.test(args.join(' ')));
  }
  if (NAME_LIST_SHOWERS.has(name)) return true;
  return dialect === 'powershell' && !command.afterAmpersand && !OPENS_ITEM.test(words[start])
    && (command.words[start].quoted || SHOWN_VALUE.test(words[start]));
}

// xargs rg x: the command is run with the words xargs is handed, so it does not read its input
const runsByXargs = (words, start) => words.slice(0, start).some(word => commandName(word) === 'xargs');

// Follows a pipe from a name printer past NAME_ONLY_FILTERS: reachesPathUser when another command gets the names
// (xargs cat, Get-Content, while read) or a filter hands them into a block; filterNamesSecret when a filter's words
// name a secret file (grep -x .env). grep x file reads its own file, not the names.
function followNamesPipe(command, context) {
  const { dialect } = context;
  let current = command;
  let filterNamesSecret = false;
  while (PIPE_LINKS.has(current.after) && current.next) {
    const nextWords = current.next.words.map(token => token.value);
    const nextStart = commandStart(nextWords, null, dialect);
    const nextName = commandName(nextWords[nextStart] || '');
    const nextArgs = nextWords.slice(nextStart + 1);
    // xargs rg x: the names become rg's file arguments, so rg reads them instead of filtering them
    if (runsByXargs(nextWords, nextStart) || !NAME_ONLY_FILTERS.has(nextName)) return { reachesPathUser: true, filterNamesSecret };
    if (nextArgs.some(arg => namesSecretFile(arg, context))) filterNamesSecret = true;
    const searchesFiles = (nextName === 'grep' || nextName === 'rg')
      && secretReadCandidates(nextName, nextArgs).some(arg => !arg.startsWith('-'));
    if (searchesFiles) return { reachesPathUser: false, filterNamesSecret };
    current = current.next;
  }
  const endsChain = current === command || MEMBER_READ_ENDS.has(current.after);
  return { reachesPathUser: !endsChain, filterNamesSecret };
}

// A PowerShell ( ) that is an argument of the command before it: gc (gi .env), Get-Content -Path (gci x).FullName;
// not one that starts the statement ((Get-Item .env).Length) or a condition (if ((gi x).Length -gt 0)).
function isArgumentGroup(command) {
  const operators = command.beforeOperators || [];
  if (!command.previous || operators.length === 0 || !operators.every(operator => operator === '(' || operator === '@(' || operator === '$(')) {
    return false;
  }
  const previousWords = command.previous.words.map(token => token.value);
  return previousWords.length > 0 && !POWERSHELL_CONDITION_KEYWORDS.has(previousWords[0].toLowerCase());
}

// True when a folder lister lists a folder holding a secret file it shows (a dot name only with a show-hidden flag,
// or in PowerShell): one readdir per listed folder, no recursion. fd -H is run to see what it lists.
function listsSecretFile(name, args, context) {
  const powershell = context.dialect === 'powershell';
  // fd -H/-u/--hidden; ls -a/-A/-la/--all, eza -a; Get-ChildItem -Force/-Hidden
  const hiddenLetter = name === 'fd' ? /^-[a-zA-Z]*[Hu]/ : /^-[a-zA-Z]*[aA]/;
  const showsHidden = args.some(arg => (powershell && name !== 'fd' && name !== 'eza' ? POWERSHELL_HIDDEN_FLAG.test(arg)
    : /^--(?:all|almost-all|hidden|unrestricted)$/.test(arg) || hiddenLetter.test(arg)));
  // fd -H -g '*.bak-*' or -e js prints only matches of a glob or extension that names no secret (one that does is
  // refused as a named secret)
  if (name === 'fd') {
    const isNameFilter = arg => /^(?:-g|--glob|-e|--extension)(?:=|$)/.test(arg);
    return showsHidden && !args.some(isNameFilter) && fdListsSecretFile(args, context);
  }
  if (!FOLDER_LISTERS.has(name)) return false;
  if (powershell && args.some(arg => /^-ad$/i.test(arg) || (arg.length > 3 && psParameterPrefix(arg, '-directory')))) return false;
  const showsDotNames = showsHidden || powershell;
  const cwds = secretDirectories(context).filter(Boolean);
  if (cwds.length === 0) return false;
  const operands = args.filter(arg => !arg.startsWith('-'));
  const folders = operands.length === 0 ? cwds
    : cwds.flatMap(cwd => operands.map(operand => path.resolve(cwd, toWindowsPath(operand))));
  return folders.some(folder => {
    let entries;
    try {
      entries = fs.readdirSync(folder);
    } catch {
      return false;
    }
    // the whole path: a credential store (auth.json) is a secret only in its own folder
    return entries.some(entry => (showsDotNames || !entry.startsWith('.')) && lib.secrets.isSecretPath(path.join(folder, entry)));
  });
}

// The words before a command that change nothing about where it runs (not env -C, sudo or wsl).
const STATEMENT_WORD = /^(?:if|then|elif|else|while|until|do|!|\{|time)$/;
// a function, an alias or the second round of a loop may run fd elsewhere than the words before it tell
const FD_RUNS_LATER = /\b(?:alias|set-alias|new-alias|sal|nal|trap)\b|\bdo\b[^]*\bfd\b|(?:\b(?:for|foreach|foreach-object|while|do)\b|%)[^{;]*\{[^}]*\bfd\b/i;
// Commands besides those that show names after which fd still lists the same files in the same folder.
const FILE_KEEPERS = new Set(['fd', 'xargs', 'sed', 'diff', 'jq', 'yq', 'set', 'if', 'fi', 'done', 'then', 'else', 'esac', 'case']);

// context.listingUnsure: a command before may have changed the folder or its files in a way the hook does not follow (cd -, popd,
// source, z src, touch, git checkout), so what fd lists for the hook is not what it lists for the shell.
function recordListingDoubt(command, context) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, context.dialect);
  if (command.redirectTargets.some(target => namesSecretFile(target, context))) context.listingUnsure = true;
  if (start >= words.length) return;
  const name = commandName(words[start]);
  const args = words.slice(start + 1);
  const isPlainCd = CD_COMMANDS.has(name) && args.length > 0 && !args.some(arg => /^[-+]\d*$|OLDPWD/.test(arg)) && !mentionsCdPath(context.raw);
  const isGitReader = name === 'git' && GIT_READ_SUBCOMMANDS.has(args[gitSubcommandIndex(args)]);
  if (!isPlainCd && !isGitReader && ![NAME_LIST_SHOWERS, NAME_LINE_FILTERS, FILE_KEEPERS].some(names => names.has(name))) context.listingUnsure = true;
}

// True when fd with these arguments lists a secret file, or a folder that directly holds one (a command may read the folder);
// also when the hook cannot tell: a computed word, a folder it does not know, fd args after the ; of -x, a listing cut short.
function fdListsSecretFile(args, context) {
  const { own, run } = fdExecParts(args);
  const folders = secretDirectories(context);
  const isUnread = arg => FD_UNREAD_LISTING.test(arg) || /[$`]/.test(arg);
  if (container || !context.runsPlainly || context.listingUnsure || context.definesFunction || FD_RUNS_LATER.test(context.raw)) return true;
  if (own.some(isUnread) || (run || []).some(word => /^\\?;$/.test(word)) || !folders.every(Boolean)) return true;
  if (searchRoots('fd', own).some(root => BAD_SEARCH_ROOT.test(root))) return true;
  const words = own.map(arg => programPath(arg, context));
  return folders.some(folder => {
    const result = runListing('fd', words, folder);
    if (result.status === -1 || result.errorCode) return true;
    return result.stdout.split(/\r?\n|\0/).filter(Boolean).some(line => {
      stopWhenOutOfTime();
      return lib.secrets.isSecretPath(line, folder) || (/[\\/]$/.test(line) && holdsSecretFile(path.resolve(folder, line)));
    });
  });
}

function holdsSecretFile(folder) {
  try {
    return fs.readdirSync(folder).some(entry => lib.secrets.isSecretPath(path.join(folder, entry)));
  } catch {
    return false;
  }
}

// A catch-all glob word of a reading command (cat ssh/*, Get-Content keys/*.*) reads every file it matches: one readdir
// of its folder finds a secret file among them (a dot name only where the glob matches one: PowerShell, or a glob that
// starts with a dot). A glob in the folder part or a variable whose value is not known is not followed.
function globReachesSecretFile(word, context) {
  return filesOfGlob(word, context).some(({ file }) => lib.secrets.isSecretPath(file));
}

// A written folder with the values of $HOME, $env:USERPROFILE and the other variables that are set put in; null when one is not known.
const withKnownVariables = written => (/[$%]/.test(written) ? foreign.expandWord(written) : written);

// The files a glob word matches in the folders the command line may be in: { file (a Windows path), typed (as the shell
// writes the word) }.
function filesOfGlob(word, context) {
  if (!word || word.startsWith('-')) return [];
  const normalized = lib.normalizeSlashes(word);
  const slash = normalized.lastIndexOf('/');
  const folderPart = withKnownVariables(slash < 0 ? '.' : normalized.slice(0, slash) || '/');
  const pattern = normalized.slice(slash + 1);
  if (!/[*?[]/.test(pattern) || folderPart === null || /[*?[{$%]/.test(folderPart)) return [];
  const matchesDotNames = context.dialect === 'powershell' || pattern.startsWith('.');
  return secretDirectories(context).filter(Boolean).flatMap(cwd => {
    const folder = path.resolve(cwd, toWindowsPath(folderPart));
    let entries;
    try {
      entries = fs.readdirSync(folder);
    } catch {
      return [];
    }
    return entries.filter(entry => (matchesDotNames || !entry.startsWith('.')) && lib.secrets.globMatches(pattern, entry))
      .map(entry => ({ file: path.join(folder, entry), typed: `${normalized.slice(0, slash + 1)}${entry}` }));
  });
}

// The flags of an rg search that choose the files it reads (hidden and ignored files, globs, types, depth, links), in
// a form rg --files takes: -u, -uu, -. and -L in a short group become their own words.
function rgSelectionFlags(args) {
  const flags = [];
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (arg === '--') break;
    const gluedLong = /^(--[a-z-]+)=/.exec(arg);
    if (RG_SELECTION_FLAGS.has(arg) || (gluedLong && RG_SELECTION_VALUE_FLAGS.has(gluedLong[1]))) {
      flags.push(arg);
    } else if (RG_SELECTION_VALUE_FLAGS.has(arg)) {
      if (index + 1 < args.length) flags.push(arg, args[++index]);
    } else if (RG_VALUE_FLAGS.has(arg)) {
      index++;
    } else if (/^-[^-]/.test(arg)) {
      index += rgShortGroupSelection(arg, args[index + 1], flags);
    }
  }
  return flags;
}

// Adds the file-choosing letters of a short flag group (-nuu, -g*.ts, -ng '*.ts') to `flags`; returns 1 when the group's
// last letter took the next word as its value, else 0.
function rgShortGroupSelection(group, nextWord, flags) {
  for (let position = 1; position < group.length; position++) {
    const letter = group[position];
    if (RG_SELECTION_LETTERS.has(letter)) flags.push(RG_SELECTION_LETTERS.get(letter));
    if (!SEARCH_VALUE_LETTERS.rg.includes(letter)) continue;
    const gluedValue = group.slice(position + 1);
    const value = gluedValue || nextWord;
    if (RG_SELECTION_VALUE_LETTERS.includes(letter) && value !== undefined) flags.push(`-${letter}`, value);
    return gluedValue ? 0 : 1;
  }
  return 0;
}

// The rg listings checkSecretFilesSearched already found free of secret files (folder and arguments), for this run, with
// the client's settings files each lists.
const searchesListed = new Map();

// rg reads every file below its folders that its flags choose (rg -uu reads an ignored .env, rg BEGIN keys reads a
// plain id_ed25519): rg --files with the same flags lists them, and a secret file among them refuses the search, as the
// Grep tool's search is refused. No folder: the working directory, unless rg reads its input (a pipe, < x, xargs).
// A folder with a glob or a variable that is not set is not listed (cat keys/* is globReachesSecretFile's). The working directory is
// each folder a relative word may be relative to (secretDirectories): after cd x; rg foo, or Set-Location x; rg foo,
// both the start folder and x.
function checkSecretFilesSearched(command, args, context) {
  if (args.some(arg => RG_NO_SEARCH_FLAGS.has(arg)) || searchesQuietly('rg', args)) return;
  const roots = searchRoots('rg', args);
  // a pipe right before rg feeds it, after a ) too (diff <(jq . a) <(jq . b) | rg x)
  if (roots.length === 0 && readsItsInput(command)) return;
  secretDirectories(context).filter(Boolean).forEach(directory => checkSecretFilesSearchedIn(directory, args, roots));
}

// The arguments of the rg --files that lists what an rg search with these arguments reads below `directory`; null when
// none of its folders exists.
function searchListingArgs(directory, args, roots) {
  const folders = (roots.length > 0 ? roots : ['.']).map(withKnownVariables).filter(root => root !== null && root !== '-' && !/[*?[{$%`]/.test(root))
    .map(toWindowsPath).filter(folder => fs.existsSync(path.resolve(directory, folder)));
  return folders.length === 0 ? null : ['--files', ...rgSelectionFlags(args), '--', ...folders];
}

// checkSecretFilesSearched for one working directory (a Windows path).
function checkSecretFilesSearchedIn(directory, args, roots) {
  const listingArgs = searchListingArgs(directory, args, roots);
  if (listingArgs === null) return;
  // the same search twice in one command line is listed once
  const key = JSON.stringify([directory, listingArgs]);
  const refuseShown = files => files.forEach(file => refuseConfigSecret(file, directory, searchShows('rg', args)));
  if (searchesListed.has(key)) {
    refuseShown(searchesListed.get(key));
    return;
  }
  const configFiles = [];
  searchesListed.set(key, configFiles);
  const timeout = Math.min(SEARCH_LISTING_MAX_MS, lib.remainingMs() - SEARCH_LISTING_RESERVE_MS);
  const result = lib.run('rg', listingArgs, { cwd: directory, timeout });
  // no rg: the search does not run either
  if (result.errorCode === 'ENOENT') return;
  // a listing that timed out or overflowed its buffer is cut short and may be huge: stop before scanning it
  if (result.status === -1 || result.errorCode) {
    stop('the files this rg search would read could not be listed in time for secret files', 'search a smaller folder or name a glob');
  }
  let scanned = 0;
  for (const line of result.stdout.split(/\r?\n/)) {
    if (++scanned % SEARCH_LISTING_CHECK_INTERVAL === 0) stopWhenOutOfTime();
    if (line !== '' && lib.secrets.configFileOf(line, directory) !== null) configFiles.push(line);
    if (line === '' || !lib.secrets.isSecretPath(line, directory)) continue;
    stop(`never read secrets from the shell: ${line} is a secret file this search would read`,
      `${lib.secrets.secretHint(line, directory)}, or a folder or -g glob that leaves it out`);
  }
  refuseShown(configFiles);
}

// --- The client's own settings files (client.json configsWithSecrets): readable, but for the secrets they hold ---

// Commands that print a file's text, whole or in part (rg with a path: checkSecretFilesSearchedIn).
const CONFIG_TEXT_READERS = new Set(['cat', 'head', 'tail', 'less', 'more', 'bat', 'type', 'get-content', 'gc', 'nl', 'tac',
  'strings', 'od', 'xxd', 'hexdump', 'base64', 'sort', 'uniq', 'cut', 'tr', 'diff', 'difft', 'compare-object', 'sed', 'awk',
  'gawk', 'grep', 'egrep', 'fgrep', 'jq', 'yq', 'paste', 'column', 'fold', 'fmt', 'rev', 'expand', 'iconv', 'format-hex']);
// Commands that print none of the text a pipe hands them.
const TEXT_SINKS = new Set(['wc', 'measure-object', 'measure', 'sha256sum', 'sha1sum', 'md5sum', 'test-json', 'out-null']);
const HEAD_DEFAULT_LINES = 10;

function refuseConfigSecret(file, directory, isShown) {
  const rule = lib.secrets.configSecretsShown(file, directory, isShown);
  if (rule) stop(`never read secrets from the shell: ${rule}`, "name one key that holds no secret (jq '.<key>' <file>, rg -n '<key>' <file>)");
}

// refuseConfigSecret for a word, in every folder it may be relative to; a glob (settings.json.bak-*) by the files it matches.
function refuseConfigWord(word, context, isShown) {
  const value = secretCandidateOf(word);
  if (!value) return;
  for (const directory of secretDirectories(context)) {
    if (!/[*?[]/.test(path.basename(value))) {
      refuseConfigSecret(value, directory, isShown);
      continue;
    }
    const folder = path.resolve(directory || '.', foreign.expandWord(path.dirname(value)) || path.dirname(value));
    let entries = [];
    try {
      entries = fs.readdirSync(folder);
    } catch {
      // no such folder: the command reads nothing there
    }
    entries.filter(entry => lib.secrets.globMatches(path.basename(value), entry))
      .forEach(entry => refuseConfigSecret(path.join(folder, entry), undefined, isShown));
  }
}

// What a search prints, read from its arguments: { shown: 'nothing' } for names or counts only, 'all' for a form that is
// not read (-v, a pattern file), else 'matches', with the patterns, their syntax (secrets.js matchesShown) and the context.
function searchForm(name, args) {
  const valueFlags = name === 'rg' ? RG_VALUE_FLAGS : GREP_VALUE_FLAGS;
  const letterFlags = new Set([...valueFlags, '-e']);
  const patterns = [];
  const form = { shown: 'matches', patterns, context: 0, syntax: { rg: 'rg', egrep: 'extended', fgrep: 'fixed' }[name] || 'basic', rewrites: false };
  for (let index = 0; index < args.length && args[index] !== '--'; index++) {
    const arg = args[index];
    if (/^--(?:files|files-with-matches|files-without-match|count|count-matches|quiet|silent)$/.test(arg)) return { shown: 'nothing' };
    if (/^--(?:invert-match|multiline|null-data|file|passthru)(?:=|$)/.test(arg)) return { shown: 'all' };
    const long = /^--(regexp|context|after-context|before-context)(?:=([\s\S]*))?$/.exec(arg);
    const letter = firstValueLetter(arg, letterFlags);
    const switches = /^-[^-]/.test(arg) ? arg.slice(1).split(letter || /$/)[0] : '';
    if (/[lcq]/.test(switches)) return { shown: 'nothing' };
    if (/[vUz]/.test(switches) || letter === 'f') return { shown: 'all' };
    if (switches.includes('F') || arg === '--fixed-strings') form.syntax = 'fixed';
    else if (switches.includes('P') || arg === '--perl-regexp') form.syntax = 'rg';
    else if (name !== 'rg' && (switches.includes('E') || arg === '--extended-regexp')) form.syntax = 'extended';
    if (letter === 'r' || /[bp0]/.test(switches) || /^--(?:replace|column|vimgrep|json|byte-offset|pretty|null|color)(?:=|$)/.test(arg)) form.rewrites = true;
    // grep -3 is -C 3
    form.context = Math.max(form.context, Number((/\d+/.exec(switches) || [0])[0]));
    if (!long && !letter) continue;
    const glued = long ? long[2] : arg.slice(arg.indexOf(letter, 1) + 1);
    const value = glued || args[++index] || '';
    if (long ? long[1] === 'regexp' : letter === 'e') patterns.push(value);
    else if (long || 'ABC'.includes(letter)) form.context = Math.max(form.context, Number(value) || 0);
  }
  if (patterns.length === 0) patterns.push(...positionals(args, valueFlags, new Set(), true).slice(0, 1));
  return patterns.length > 0 ? form : { shown: 'all' };
}

// Which secrets an rg of a file or folder shows (an isShown of secrets.js); undefined for all.
function searchShows(name, args) {
  const form = searchForm(name, args);
  if (form.shown === 'nothing') return () => false;
  return form.shown === 'matches' ? lib.secrets.matchesShown(form.patterns, form) : undefined;
}

// A PowerShell command's arguments: { options (parameter name -> its value), files (the other words) }; null when a word is
// no parameter of `names`, of which those in `switches` take no value.
function powershellOptions(args, names, switches) {
  const options = new Map();
  const files = [];
  for (let index = 0; index < args.length; index++) {
    const parameter = /^-([a-z]+)(?::([\s\S]*))?$/i.exec(args[index]);
    if (!parameter) {
      files.push(args[index]);
      continue;
    }
    const typed = parameter[1].toLowerCase();
    const matches = names.includes(typed) ? [typed] : names.filter(name => name.startsWith(typed));
    if (matches.length !== 1) return null;
    options.set(matches[0], parameter[2] || (switches.includes(matches[0]) ? '' : args[++index] ?? ''));
  }
  return { options, files };
}

const GET_CONTENT_SWITCHES = ['raw', 'wait', 'force', 'asbytestream'];
const GET_CONTENT_PARAMETERS = [...GET_CONTENT_SWITCHES, 'path', 'literalpath', 'pspath', 'readcount', 'totalcount', 'head', 'first', 'tail', 'last',
  'delimiter', 'encoding', 'filter', 'include', 'exclude', 'credential', 'stream', 'erroraction'];
const SELECT_SWITCHES = ['unique', 'wait', 'caseinsensitive'];
const SELECT_PARAMETERS = [...SELECT_SWITCHES, 'property', 'excludeproperty', 'expandproperty', 'first', 'last', 'skip', 'skiplast', 'index',
  'skipindex'];

const LINE_COUNT = /^([+-]?)(\d+)$/;

// The part of its text a head or tail prints: { part ([first, last] line it is handed -> [first, last] it prints), files };
// null for a form that is not read (bytes, -f).
function headOrTailPart(name, args) {
  let count = String(HEAD_DEFAULT_LINES);
  const files = [];
  for (let index = 0; index < args.length; index++) {
    const lines = /^(?:-n|--lines(?:=|$)|-(?=\d))(.*)$/.exec(args[index]);
    if (lines) count = lines[1] || args[++index] || '';
    else if (args[index] === '-' || !args[index].startsWith('-')) files.push(args[index]);
    else if (!/^(?:-[qv]|--quiet|--silent|--verbose)$/.test(args[index])) return null;
  }
  const read = LINE_COUNT.exec(count);
  if (!read) return null;
  const number = Number(read[2]);
  if (name === 'head') return { files, part: ([first, last]) => [first, read[1] === '-' ? last - number : Math.min(last, first + number - 1)] };
  return { files, part: ([first, last]) => [read[1] === '+' ? first + Math.max(number, 1) - 1 : Math.max(first, last - number + 1), last] };
}

// The same for Get-Content's and Select-Object's -First, -Last, -Skip and their other names.
function countedPart(options) {
  const count = (...names) => {
    const name = names.find(candidate => options.has(candidate));
    return name === undefined ? undefined : Number(options.get(name) || NaN);
  };
  const head = count('first', 'totalcount', 'head');
  const tail = count('last', 'tail');
  const skip = count('skip') ?? 0;
  const skipLast = count('skiplast') ?? 0;
  if ([head ?? 0, tail ?? 0, skip, skipLast].some(Number.isNaN) || (head !== undefined && tail !== undefined)) return null;
  // with -Last, -Skip leaves out lines at the end
  if (tail !== undefined) return ([first, last]) => [Math.max(first, last - skip - tail + 1), last - skip];
  return ([first, last]) => [first + skip, Math.min(last - skipLast, head === undefined ? last : first + skip + head - 1)];
}

// jq's and yq's flags that take values, by how many; the flags that make each value one line or change the text it is in
const FILTER_VALUE_FLAGS = {
  jq: { '--arg': 2, '--argjson': 2, '--slurpfile': 2, '--rawfile': 2, '--indent': 1, '-L': 1 },
  yq: { '-p': 1, '-o': 1, '-I': 1, '-s': 1, '--input-format': 1, '--output-format': 1, '--indent': 1, '--front-matter': 1, '--split-exp': 1 },
};
const FILTER_UNREAD_FLAG = /^(?:-[a-zA-Z]*[fR]|--(?:from-file|raw-input|stream|expression)\b)/;
const FILTER_REWRITING_FLAG = /^(?:-[a-zA-Z]*[cj]|--(?:compact-output|join-output|indent))/;

// The filter of a jq or yq command, null for a form that is not read.
function filterOf(name, args) {
  for (let index = 0; index < args.length; index++) {
    if (FILTER_UNREAD_FLAG.test(args[index])) return null;
    const isCommand = name === 'yq' && /^(?:e|ea|eval|eval-all)$/.test(args[index]);
    if (!args[index].startsWith('-') && !isCommand) return args[index];
    index += FILTER_VALUE_FLAGS[name][args[index]] || 0;
  }
  return null;
}

// What a pipeline prints of a settings file, followed command by command. The state: `lines` (the file's [first, last]
// lines it may show), `places` (the keys it may show: secrets.js filterPlaces), `checks` (what else a secret must pass to
// be shown) and `form`: 'file' (these lines as they stand in the file), 'text' (the same as one PowerShell string),
// 'lines' (lines of the file in another order), 'printed' (lines with a number or name before them, or formatted anew),
// 'object' (parsed) or 'changed'. A command that is not known shows all it is handed.
const SHOWS_NOTHING = { form: 'changed', lines: [1, Infinity], places: [], checks: [] };
const LINE_ORDER_COMMANDS = new Set(['sort', 'tac', 'uniq', 'less', 'more', 'sort-object']);
const FOLLOWED_NAMES = { gc: 'get-content', select: 'select-object', foreach: 'foreach-object', '%': 'foreach-object', where: 'where-object',
  '?': 'where-object' };
const WRITTEN_OUT = /^(?!\/dev\/)/;

// True when the words name one file, so its lines are the first ones of the output.
const namesOneFile = files => files.length <= 1 && !files.some(file => /[,*?[{]/.test(file));

function afterSearch(state, name, args) {
  const search = searchForm(name, args);
  if (search.shown === 'nothing') return SHOWS_NOTHING;
  const inOrder = state.form === 'file' || state.form === 'text';
  const isRead = search.shown === 'matches' && (inOrder || (['lines', 'printed'].includes(state.form) && search.context === 0));
  const checks = isRead ? [...state.checks, lib.secrets.matchesShown(search.patterns, { ...search, printed: state.form === 'printed' })] : state.checks;
  return { ...state, checks, form: isRead && !search.rewrites ? 'printed' : 'changed' };
}

function afterFilter(state, name, args) {
  const filter = filterOf(name, args);
  const places = filter === null ? lib.secrets.asOpaque(state.places) : lib.secrets.filterPlaces(filter, state.places, name);
  // yq prints another format than the file's; a rebuilt value may be one line
  const keepsLines = name === 'jq' && !args.some(arg => FILTER_REWRITING_FLAG.test(arg)) && !places.some(place => place.opaque);
  return { ...state, places, form: keepsLines ? 'printed' : 'changed' };
}

function afterSelectObject(state, args, names) {
  const read = powershellOptions(args, SELECT_PARAMETERS, SELECT_SWITCHES);
  const { options, files } = read || { options: new Map(), files: [] };
  const picked = [options.get('property'), options.get('expandproperty'), ...files].filter(Boolean).join(',').split(',').filter(Boolean);
  const isRead = read && !['excludeproperty', 'index', 'skipindex'].some(name => options.has(name)) && !picked.some(key => /[^\w.-]/.test(key));
  if (!isRead) return { ...state, form: 'changed', places: lib.secrets.asOpaque(state.places) };
  if (picked.length > 0) {
    // a name that is no key of the file may be a property of the value (PSObject)
    const kept = picked.flatMap(key => lib.secrets.memberPlaces(`.${key}`, state.places, names).places);
    return { ...state, form: 'object', places: options.has('property') || files.length > 0 ? lib.secrets.asOpaque(kept) : kept };
  }
  const part = state.form === 'file' && !options.has('unique') ? countedPart(options) : null;
  return part ? { ...state, lines: part(state.lines) } : state;
}

// The state after one command of the pipeline.
function afterCommand(state, name, args, command, names) {
  const followed = FOLLOWED_NAMES[name] || name;
  if (state.form === 'credentials') return afterCredentials(state, followed, args, command, names);
  const isFile = state.form === 'file';
  const asText = isFile || state.form === 'text';
  if (TEXT_SINKS.has(followed)) return SHOWS_NOTHING;
  if (['rg', 'grep', 'egrep', 'fgrep'].includes(followed)) return afterSearch(state, followed, args);
  if (followed === 'jq' || followed === 'yq') return afterFilter(state, followed, args);
  if (followed === 'select-object') return afterSelectObject(state, args, names);
  if (followed === 'tee' || followed === 'tee-object') return state;
  if (followed === 'where-object') return isFile ? { ...state, form: 'lines' } : state;
  if (followed === 'convertfrom-json') return { ...state, form: 'object' };
  if (followed === 'convertto-json') {
    const oneLine = args.some(arg => psParameterPrefix(arg, '-compress')) || state.places.some(place => place.opaque);
    return { ...state, form: oneLine ? 'changed' : 'printed' };
  }
  if (followed === 'get-content') {
    const read = powershellOptions(args, GET_CONTENT_PARAMETERS, GET_CONTENT_SWITCHES);
    if (!read) return { ...state, form: 'changed' };
    const files = [...read.files, read.options.get('path'), read.options.get('literalpath')].filter(Boolean);
    const part = countedPart(read.options);
    const lines = part ? part(state.lines) : state.lines;
    if (['raw', 'readcount', 'delimiter'].some(option => read.options.has(option))) return { ...state, lines, form: 'text' };
    return { ...state, lines, form: part && namesOneFile(files) ? 'file' : 'lines' };
  }
  if (followed === 'cat' || followed === 'type') {
    const files = args.filter(arg => arg !== '-');
    const flags = files.filter(arg => arg.startsWith('-'));
    // the other flags write signs into the lines (-A, -E, -T)
    if (flags.length > 0) return { ...state, form: flags.every(flag => /^-[bns]+$|^--number/.test(flag)) ? 'printed' : 'changed' };
    return asText && namesOneFile([...files, ...command.inputs]) ? state : { ...state, form: asText ? 'lines' : state.form };
  }
  if (followed === 'head' || followed === 'tail') {
    const read = asText ? headOrTailPart(followed, args) : null;
    if (!read) return { ...state, form: asText ? 'lines' : state.form };
    return { ...state, lines: read.part(state.lines), form: namesOneFile([...read.files, ...command.inputs]) ? state.form : 'lines' };
  }
  // sed -n '10,20p'
  const range = followed === 'sed' && args[0] === '-n' ? /^(\d+)(?:,(\d+|\$))?p$/.exec(args[1] || '') : null;
  if (range && asText && args.length <= 3) {
    const [first, last] = state.lines;
    const end = range[2] === '$' ? last : first + Number(range[2] || range[1]) - 1;
    return { ...state, lines: [first + Number(range[1]) - 1, Math.min(last, end)] };
  }
  if (LINE_ORDER_COMMANDS.has(followed)) {
    if (followed === 'uniq' && args.some(arg => arg.startsWith('-'))) return { ...state, form: 'changed' };
    return asText || state.form === 'lines' ? { ...state, form: 'lines' } : state;
  }
  if (followed === 'nl') return { ...state, form: args.every(arg => !arg.startsWith('-') || arg === '-ba') ? 'printed' : 'changed' };
  if (followed === 'diff' && args.some(arg => /^(?:-q|--brief)$/.test(arg))) return SHOWS_NOTHING;
  return { ...state, form: 'changed', places: state.form === 'object' ? lib.secrets.asOpaque(state.places) : state.places };
}

const PIPELINE_VALUE = /\$(?:_|PSItem)\b/gi;

// The script block that follows a command (ForEach-Object { ... }), with the blocks directly after it (% { begin } { process }):
// { commands, last, operators (after its }) }; null when none does. The } that ends the text is not among the operators.
function blockAfter(command) {
  if ((command.afterOperators || [])[0] !== '{') return null;
  const commands = [];
  let depth = 0;
  let last = command;
  for (let current = command; current; current = current.next) {
    if (current !== command) commands.push(current);
    last = current;
    const operators = current.afterOperators || [];
    for (let index = 0; index < operators.length; index++) {
      if (operators[index] === '{') depth++;
      if (operators[index] === '}' && --depth === 0 && operators[index + 1] !== '{') return { commands, last: current, operators: operators.slice(index + 1) };
    }
  }
  return { commands, last, operators: [] };
}

// The places the uses of $_ in a block show; a whole object in a string, or another name for it, shows it all.
function blockPlaces(commands, places, names) {
  const words = commands.flatMap(command => command.words);
  if (words.some(({ value }) => /\$(?:input|args)\b|^param\b/i.test(value))) return lib.secrets.asOpaque(places);
  return words.flatMap(({ value, quoted }) => [...value.matchAll(PIPELINE_VALUE)].flatMap(use => {
    const inText = quoted && !value.slice(0, use.index).includes('$(');
    return lib.secrets.asOpaque(inText ? places : lib.secrets.memberPlaces(value.slice(use.index + use[0].length), places, names).places);
  }));
}

// Follows the text a command prints through the pipes, the ) of its groups and the members read after them, up to the
// end of its statement. `state`: after the command itself; `inArgument`: its output is an argument of another command
// (rg x <(cat f), Write-Output (gc f | ConvertFrom-Json).model), which shows what it is handed.
function followPipeline(state, command, inArgument, dialect, names) {
  // (endOperators: past the $( ) of its arguments)
  const operatorsAfter = ({ endOperators, afterOperators }) => endOperators || afterOperators || [];
  let current = command;
  let operators = operatorsAfter(command);
  let shown = state;
  for (;;) {
    if (sendsOutputAway(current, dialect)) return SHOWS_NOTHING;
    const linkIndex = operators.findIndex(operator => operator !== ')');
    const links = linkIndex < 0 ? [] : operators.slice(linkIndex);
    const closes = operators.length - links.length;
    const { next } = current;
    // (echo a; cat f) | head: the file's lines are not the first ones
    if (closes > 0 && shown.form === 'file' && (command.beforeOperators || []).at(-1) !== '(') shown = { ...shown, form: 'lines' };
    if (closes > 0 && links.length === 0 && next && /^[.[]/.test((next.words[0] || {}).value || '')) {
      const { places } = lib.secrets.memberPlaces(next.words[0].value, shown.places, names);
      shown = { ...shown, places };
      if (inArgument) return shown;
    } else if (links.length === 1 && PIPE_LINKS.has(links[0]) && next && !(closes > 0 && inArgument)) {
      const words = next.words.map(token => token.value);
      const start = commandStart(words, null, dialect);
      const name = runsByXargs(words, start) ? 'xargs' : commandName(words[start] || '');
      const args = words.slice(start + 1);
      const isForEach = (FOLLOWED_NAMES[name] || name) === 'foreach-object';
      const block = args.length === 0 ? blockAfter(next) : null;
      if (isForEach && block) shown = { ...shown, form: 'changed', places: blockPlaces(block.commands, shown.places, names) };
      else if (isForEach && args.length === 1 && /^\w+$/.test(args[0])) {
        shown = { ...shown, places: lib.secrets.memberPlaces(`.${args[0]}`, shown.places, names).places };
      } else shown = afterCommand(shown, name, args, next, names);
      if (block) {
        current = block.last;
        operators = block.operators;
        continue;
      }
    } else {
      if (['jq', 'yq'].includes(commandName((current.words[0] || {}).value || '')) && WRITTEN_OUT.test(current.outputTarget ?? '/dev/')) return SHOWS_NOTHING;
      return shown;
    }
    current = next;
    operators = operatorsAfter(next);
  }
}

// True for a place inside "..." that no $( opens: PowerShell prints a variable there whole ("$c.model").
function standsInText(text, index) {
  const before = text.slice(0, index).replace(/`[\s\S]/g, '  ');
  return before.split('"').length % 2 === 0 && !before.slice(before.lastIndexOf('"')).includes('$(');
}

// What the command line shows of a variable that keeps a settings file's text or object: one state per use of it.
function variableStates(target, state, text, names) {
  const scope = '(?:(?:global|script|local|private):)?';
  const variable = `${scope}${new RegExp(`^\\$\\{?${scope}([\\w:]+)`, 'i').exec(target)[1]}`;
  const uses = text.matchAll(new RegExp(`\\$(?:\\{${variable}\\}|${variable}(?![\\w:]))(?!\\s*=)`, 'gi'));
  return [...uses].map(use => {
    if (standsInText(text, use.index)) return { ...state, places: lib.secrets.asOpaque(state.places) };
    const rest = text.slice(use.index + use[0].length);
    const { places, length } = lib.secrets.memberPlaces(rest, state.places, names);
    // the statement goes on as if a command had printed the value
    const [printed] = splitCommands(lex(`x${rest.slice(length)}`, 'powershell').tokens, 'powershell');
    return printed ? followPipeline({ ...state, places }, printed, false, 'powershell', names) : { ...state, places };
  });
}

// Which secrets of a settings file a command that reads it shows (an isShown of secrets.js), with the commands its text
// is piped to and, for $x = <reader>, with what the command line then does with $x.
function readerShows(command, name, args, words, start, context) {
  const statesOf = new Map();
  const statesFor = config => {
    const total = config.lines.length - (config.lines.at(-1) === '' ? 1 : 0);
    const whole = { form: 'file', lines: [1, total], places: lib.secrets.WHOLE_FILE, checks: [] };
    const read = afterCommand(whole, name, args, command, config.names);
    const end = followPipeline(read, command, isArgumentGroup(command) || SUBSTITUTION_OPENERS.has(command.before), context.dialect, config.names);
    if (!assignsOutput(words, start, context.dialect)) return [end];
    // $a = $b = <reader> fills both
    return words.slice(0, start).filter(word => POWERSHELL_ASSIGNMENT_TARGET.test(word))
      .flatMap(target => variableStates(target, end, context.text, config.names));
  };
  return (secret, config) => {
    if (!statesOf.has(config)) statesOf.set(config, statesFor(config));
    return statesOf.get(config).some(({ lines, places, checks }) => secret.lastLine >= lines[0] && secret.firstLine <= lines[1]
      && lib.secrets.placesHold(places, secret) && checks.every(check => check(secret, config)));
  };
}

// Refuses a [IO.File]::ReadAllText or ReadAllLines of the client's settings file as the Get-Content that reads the same;
// any other .NET read shows the whole file.
function refuseDotNetConfigRead(match, text, context) {
  const call = /::\s*read(alltext|alllines|lines)\s*\(/i.exec(match[0]);
  const end = text.indexOf(')', match.index + match[0].length);
  let isShown;
  if (call && end >= 0) {
    const reader = `Get-Content '${match[2]}'${call[1].toLowerCase() === 'alltext' ? ' -Raw' : ''}`;
    const grouped = /[.[]/.test(text[end + 1] || '') ? `(${reader})` : reader;
    const commands = splitCommands(lex(text.slice(0, match.index) + grouped + text.slice(end + 1), 'powershell').tokens, 'powershell');
    const command = commands.find(candidate => candidate.words.some(({ value }) => value.toLowerCase() === 'get-content')
      && candidate.words.some(({ value }) => value === match[2]));
    const words = command ? command.words.map(token => token.value) : [];
    const start = commandStart(words, null, 'powershell');
    if (commandName(words[start] || '') === 'get-content') isShown = readerShows(command, 'get-content', words.slice(start + 1), words, start, context);
  }
  refuseConfigWord(match[2], context, isShown);
}

// Copilot's list of its MCP servers masks env and header values as text, but prints them whole as JSON or on request
// (docs/CLIENT-FACTS.md, Copilot, "Credential stores").
const CLEAR_VALUE_FLAG = /^--(?:json|show-secrets)(?:=|$)/i;

function checkCopilotMcpSecrets(name, args) {
  if (name !== 'copilot') return;
  const mcpIndex = args.indexOf('mcp');
  const subcommand = mcpIndex < 0 ? undefined : args.slice(mcpIndex + 1).find(arg => !arg.startsWith('-'));
  if ((subcommand !== 'list' && subcommand !== 'get') || !args.some(arg => CLEAR_VALUE_FLAG.test(arg))) return;
  stop('copilot mcp with --json or --show-secrets prints the MCP servers\' tokens', 'copilot mcp list, or copilot mcp get <name>, without them (they mask the values)');
}

// Refuses this client's own command line that switches its hooks off (client.json guardSwitchCommands): the client writes the
// setting itself, so no settings file is named. A text that only mentions such a line is one argument of another command.
function checkGuardSwitchCommands(name, args) {
  const words = [name, ...args].map(word => word.replace(/\s*\n\s*/g, ' ')).join('\n');
  if (!(lib.client.guardSwitchCommands || []).some(pattern => new RegExp(pattern, 'im').test(words))) return;
  stop(`${name} is told to switch every hook off`, 'ask me');
}

// --- Credentials a command prints without naming a file ---
// env, printenv, set, export -p, Get-ChildItem env:, the registry's Environment key and code that prints the whole environment;
// one variable or setting with a credential's name; gh auth token, git credential fill. What the pipe behind it lets through
// counts (followPipeline): env | grep -i proxy and env | cut -d= -f1 print none, and what only goes to a program, a variable
// or a $( ) is not printed.
const CREDENTIAL_SAMPLES = ['API_KEY', 'ACCESS_TOKEN', 'CLIENT_SECRET', 'PASSWORD'];
const VARIABLE_LISTERS = new Set(['export', 'declare', 'typeset']);
const ENVIRONMENT_DRIVE = /^(?:[\w.\\]*environment::|env:)[\\/]?(.*)$/i;
const ENVIRONMENT_DRIVE_READERS = new Set([...POWERSHELL_LIST_COMMANDS, 'get-item', 'gi', 'get-content', 'gc', 'cat', 'type']);
const ENVIRONMENT_REGISTRY_KEY = /^(?:registry::)?(?:hkcu|hkey_current_user|hklm|hkey_local_machine):?[\\/](?:.*[\\/])?environment[\\/]?$/i;
const REGISTRY_VALUE_READERS = new Set(['get-itemproperty', 'gp', 'get-itempropertyvalue', 'gpv', 'get-item', 'gi', 'reg']);
const DOTNET_ENVIRONMENT_READ = /^\[(?:system\.)?environment\]::getenvironmentvariable(s?)\(([^(),]*)[^()]*\)?$/i;
const SETTING_WITH_CREDENTIAL = /(?:^|:)_(?:auth|authtoken|password)$|^npmauthtoken$/i;
// What code prints: the whole environment, or one variable of it (the names are its groups).
const CODE_PRINT = String.raw`(?:console\.\w+|\bprint|\bpprint|\.write)\s*\(\s*(?:[^()]*,\s*)?(?:(?:JSON\.stringify|json\.dumps|dict|str)\s*\(\s*){0,2}`;
const CODE_PRINTS_ENVIRONMENT = new RegExp(String.raw`${CODE_PRINT}(?:process\.env|os\.environ)(?:\.(?:copy|items)\(\))?\s*[,)]`);
const CODE_VARIABLE = String.raw`(?:process\.env(?:\.(\w+)|\[\s*['"](\w+)['"]\s*\])|os\.(?:environ|environ\.get|getenv)\s*[[(]\s*['"](\w+)['"]\s*(?:,[^()]*)?[\])])`;
const CODE_PRINTS_VARIABLE = new RegExp(String.raw`${CODE_PRINT}${CODE_VARIABLE}\s*[,)]`, 'g');
const CODE_IS_ENVIRONMENT = /^\s*(?:JSON\.stringify\(\s*)?process\.env\s*(?:[,)]|;?\s*$)/;
const CODE_IS_VARIABLE = new RegExp(String.raw`^\s*${CODE_VARIABLE}\s*;?\s*$`, 'g');

const credentialVariables = () => [...new Set([...CREDENTIAL_SAMPLES, ...Object.keys(process.env).filter(lib.secrets.namesCredential)])];

// The credential variables among the names, an empty list or a glob standing for every one it matches.
function credentialsNamed(names) {
  if (names.length === 0) return credentialVariables();
  return names.flatMap(name => (/[*?[]/.test(name) || name === ''
    ? credentialVariables().filter(variable => lib.secrets.globMatches(name || '*', variable))
    : [name].filter(lib.secrets.namesCredential)));
}

// The credential variables whose value is a whole word part of what echo or a lone "$env:X" prints; not ${X:+set}, ${#X}
// or a variable the line sets itself.
function credentialsInTokens(tokens, context) {
  const powershell = context.dialect === 'powershell';
  return tokens.flatMap(token => (token.refs || []).filter(ref => ref.kind !== 'substitution').map(ref => {
    const { name, complex } = variableAt(token.value, ref.offset, context.dialect, ref.quoted) || {};
    const variable = complex || !name ? '' : powershell ? (/^env:(\w+)$/i.exec(name) || [])[1] || '' : name;
    // ($?, $@ and $1 hold none)
    if (!(powershell ? /^\w+$/ : /^[A-Z][A-Z\d_]*$/).test(variable) || !lib.secrets.namesCredential(variable)) return null;
    const isSet = new RegExp(`\\b${variable}\\s*=|\\bread\\b.*\\b${variable}\\b`).test(context.raw);
    return isSet ? null : variable;
  }).filter(Boolean));
}

function credentialsInCode(name, args, command) {
  const own = interpreterCode(name, args);
  const isValue = /^(?:-p|-pe|--print)$/.test(args[own.index - 1] || '') || /^--print=/.test(args[own.index] || '');
  const codes = [own.text, ...codeOnInput(command)];
  if (codes.some(code => CODE_PRINTS_ENVIRONMENT.test(code)) || (isValue && CODE_IS_ENVIRONMENT.test(own.text))) return credentialVariables();
  const printed = codes.flatMap(code => [...code.matchAll(CODE_PRINTS_VARIABLE)]).concat(isValue ? [...own.text.matchAll(CODE_IS_VARIABLE)] : []);
  return printed.map(match => match[1] || match[2] || match[3]).filter(lib.secrets.namesCredential);
}

// True when a command goes on after the $( ) that follows this one: env $(cat vars) git push.
function followsSubstitution({ next }) {
  let current = next;
  while (current && !current.words[0]?.group) current = current.next;
  return Boolean(current) && current.words.length > 1;
}

// The names of the credentials the command itself prints; [] for none.
function credentialsPrinted(command, name, args, words, start, context) {
  const { dialect } = context;
  const operands = args.filter(arg => !/^[-+]./.test(arg));
  if (start >= words.length) {
    // env $(cat vars) git push: the command env runs starts with the $( )
    if (command.after === '$(' && followsSubstitution(command)) return [];
    // (env -i starts an empty one)
    const at = words.findLastIndex(word => commandName(word) === 'env');
    return at >= 0 && !words.slice(at + 1).some(word => /^(?:-i|-|--ignore-environment|--help|--version)$/.test(word)) ? credentialVariables() : [];
  }
  if (dialect === 'powershell') {
    const read = args.length === 0 ? DOTNET_ENVIRONMENT_READ.exec(words[start]) : null;
    if (read) return credentialsNamed(read[1] ? [] : [read[2]]);
    // ([bool]$env:API_KEY prints True or False)
    if (/^\[bool\]\s*\$(?:env:\w+|\{env:\w+\})$/i.test(words.join(' '))) return [];
    if (words.length === 1 && command.words[0].value.includes('$')) return credentialsInTokens(command.words, context);
    const drive = ENVIRONMENT_DRIVE_READERS.has(name) && !args.some(arg => psParameterPrefix(arg, '-name')) ? operands.map(arg => ENVIRONMENT_DRIVE.exec(arg)).filter(Boolean) : [];
    if (drive.length > 0) return credentialsNamed(drive.map(match => match[1]));
  }
  if (REGISTRY_VALUE_READERS.has(name) && args.some(arg => ENVIRONMENT_REGISTRY_KEY.test(arg))) {
    return credentialsNamed(operands.filter(arg => !ENVIRONMENT_REGISTRY_KEY.test(arg) && !/^(?:query|\/.*)$/i.test(arg)));
  }
  if (SHELL_TEXT_PRODUCERS.has(name)) return credentialsInTokens((command.writtenWords || command.words).slice(1), context);
  if (name === 'printenv') return credentialsNamed(operands);
  if (name === 'set' && dialect !== 'powershell') {
    if (args.length === 0) return credentialVariables();
    return dialect === 'cmd' && args.length === 1 && !args[0].includes('=') ? credentialsNamed([`${args[0]}*`]) : [];
  }
  if (VARIABLE_LISTERS.has(name) && dialect === 'posix' && !args.some(arg => /^-\w*f/i.test(arg))) {
    return operands.length === 0 || args.some(arg => /^-\w*p/.test(arg)) ? credentialsNamed(operands) : [];
  }
  if (name === 'gh' && args[0] === 'auth') {
    return args[1] === 'token' || (args[1] === 'status' && args.some(arg => /^(?:--show-token|-t)$/.test(arg))) ? ['token'] : [];
  }
  if (name === 'git') {
    const index = gitSubcommandIndex(args);
    return /^credential(?:-\w+)?$/.test(args[index] || '') && /^(?:fill|get)$/.test(args.at(-1)) ? ['password'] : [];
  }
  if (PACKAGE_RUNNERS.has(name) && args.includes('get')) return args.filter(arg => SETTING_WITH_CREDENTIAL.test(arg));
  return CODE_INTERPRETERS.has(name) ? credentialsInCode(name, args, command) : credentialsOfProgram(name, args);
}

// jq .State.Status, jq '.[0].Name', jq '.data | keys': one path that names no secret, or names only
const PLAIN_JSON_PATH = /^(?:\.?\[\d*\])*(?:\.[\w-]+(?:\[\d*\])*)+$/;
const SECRET_JSON_PATH = /secret|passw|token|credential|payload|data|\benv\b|environment|\.config$|^(?:\.?\[\d*\])*\.value$/i;
const picksNoSecret = filter => /\|\s*keys$/.test(filter)
  || (PLAIN_JSON_PATH.test(filter) && !SECRET_JSON_PATH.test(filter) && !filter.split(/[.[\]]+/).some(lib.secrets.namesCredential));

// Commands of other programs whose output is a secret or holds one: the words that must follow the program in this order, flags
// and their values between them left out, and the credentials it then prints, from the arguments after those words ('rest') and all of them.
const ALL_NAMES = () => credentialVariables();
const ONE_VALUE = () => ['password'];
const unlessFlag = (pattern, printed) => (rest, args) => (args.some(arg => pattern.test(arg)) ? [] : printed(rest, args));
const CREDENTIAL_OUTPUTS = [
  { program: 'docker-compose', words: ['config'], printed: unlessFlag(/^(?:-q|--quiet|--services|--images|--profiles|--volumes|--networks|--hash|-o|--output)(?:=|$)/, ALL_NAMES) },
  { program: 'docker-compose', words: ['exec'], printed: rest => printedInContainer(rest) },
  { program: 'docker', words: ['exec'], printed: rest => printedInContainer(rest) },
  { program: 'docker', words: ['inspect'], printed: rest => printedByInspect(rest) },
  { program: 'docker', words: ['container', 'inspect'], printed: rest => printedByInspect(rest) },
  { program: 'kubectl', words: ['exec'], printed: rest => (rest.includes('--') ? environmentPrinted(rest.slice(rest.indexOf('--') + 1)) : []) },
  { program: 'kubectl', words: ['get', /^(?:[\w.,]+,)?secrets?(?:[/,].*)?$/], printed: (rest, args) => (showsSecretData(outputFormat(args)) ? ALL_NAMES() : []) },
  { program: 'kubectl', words: ['config', 'view'], printed: (rest, args) => (args.includes('--raw') ? ONE_VALUE() : []) },
  { program: 'az', words: ['keyvault', 'secret', 'show'], printed: (rest, args) => (/^(?!.*value).+/i.test(flagValue(args, '--query')) ? [] : ONE_VALUE()) },
  { program: 'terraform', words: ['output'], printed: (rest, args) => {
    const output = rest.find(arg => !arg.startsWith('-'));
    if (output !== undefined) return lib.secrets.namesCredential(output) ? [output] : [];
    return args.some(arg => /^--?json$/.test(arg)) ? ALL_NAMES() : [];
  } },
  { program: 'gcloud', words: ['secrets', 'versions', 'access'], printed: unlessFlag(/^--out-file/, ONE_VALUE) },
  { program: 'gcloud', words: ['auth', /^print-(?:access|identity)-token$/], printed: ONE_VALUE },
  { program: 'gcloud', words: ['auth', 'application-default', 'print-access-token'], printed: ONE_VALUE },
  { program: 'aws', words: ['secretsmanager', 'get-secret-value'], printed: (rest, args) => (/^(?!.*Secret(?:String|Binary)).+/.test(flagValue(args, '--query')) ? [] : ONE_VALUE()) },
  { program: 'op', words: ['read'], printed: unlessFlag(/^(?:-o|--out-file)(?:=|$)/, ONE_VALUE) },
  { program: 'heroku', words: ['config'], printed: ALL_NAMES },
  { program: 'heroku', words: ['config:get'], printed: rest => operandsOf(rest).filter(lib.secrets.namesCredential) },
  { program: 'dotnet', words: ['user-secrets', 'list'], printed: ALL_NAMES },
];
const DOCKER_EXEC_VALUE_FLAGS = ['-e', '--env', '--env-file', '-u', '--user', '-w', '--workdir', '--detach-keys', '--index'];

// The words that are neither a flag nor the word right after one.
const operandsOf = args => args.filter((arg, index) => !arg.startsWith('-') && !/^-[^=]*$/.test(args[index - 1] || ''));

function flagValue(args, flag) {
  const at = args.findIndex(arg => arg === flag || arg.startsWith(`${flag}=`));
  return at < 0 ? '' : args[at] === flag ? args[at + 1] || '' : args[at].slice(flag.length + 1);
}

// The arguments after `expected` when these words come first, in order; null when another word stands among them.
function argsAfterWords(args, expected) {
  let found = 0;
  for (let index = 0; index < args.length; index++) {
    const matches = typeof expected[found] === 'string' ? args[index] === expected[found] : expected[found].test(args[index]);
    if (matches) found++;
    else if (!args[index].startsWith('-') && !/^-[^=]*$/.test(args[index - 1] || '')) return null;
    if (found === expected.length) return args.slice(index + 1);
  }
  return null;
}

// The credentials a program of CREDENTIAL_OUTPUTS prints with these arguments. docker compose is docker-compose.
function credentialsOfProgram(name, args) {
  if (args.includes('--help')) return [];
  const composeArgs = name === 'docker' ? argsAfterWords(args, ['compose']) : null;
  const program = composeArgs ? 'docker-compose' : name;
  for (const { program: listed, words, printed } of CREDENTIAL_OUTPUTS) {
    const rest = listed === program ? argsAfterWords(composeArgs || args, words) : null;
    if (rest) return printed(rest, args);
  }
  return [];
}

// docker exec [flags] <container> <command>
const printedInContainer = rest => environmentPrinted(rest.slice(skipFlags(rest, 0, DOCKER_EXEC_VALUE_FLAGS) + 1));

function environmentPrinted(words) {
  const inner = SHELL_PROGRAMS.has(commandName(words[0] || '')) && /^-\w*c$/.test(words[1] || '') ? (words[2] || '').trim().split(/\s+/) : words;
  const operands = inner.slice(1).filter(word => !word.startsWith('-'));
  if (inner[0] === 'printenv') return credentialsNamed(operands);
  return inner[0] === 'env' && operands.length === 0 ? credentialVariables() : [];
}

// docker inspect prints a container's variables, unless --format picks something else.
function printedByInspect(rest) {
  const format = flagValue(rest, '--format') || flagValue(rest, '-f');
  return format === '' || /\bEnv\b|(?:json\s+|\{\{\s*)\.(?:Config)?\s*\}/i.test(format) ? ALL_NAMES() : [];
}

function outputFormat(args) {
  const glued = args.map(arg => /^(?:-o=?|--output=)(.+)$/.exec(arg)?.[1]).find(Boolean);
  return glued || flagValue(args, '-o') || flagValue(args, '--output');
}

const showsSecretData = format => /^(?:json|yaml|.*-file\b.*)$/.test(format) || /\bdata\b|stringData|\{\s*[.@$]?\s*\}/.test(format);

// What a command behind a pipe prints of the credentials it is handed, one NAME=value line or object each.
function afterCredentials(state, name, args, command, names) {
  const left = lines => ({ ...state, credentials: lines.map(line => line.name) });
  const lines = state.credentials.map(credential => ({ text: `${credential}=x`, name: credential }));
  if (SEARCH_COMMANDS.has(name)) return searchForm(name, args).shown === 'nothing' ? SHOWS_NOTHING : left(searchFilter(name, args)(lines));
  if (name === 'where-object') {
    const block = blockAfter(command);
    const [first, ...rest] = block ? block.commands.flatMap(inner => inner.words) : command.words.slice(1);
    // (? Name -like x)
    const filter = first ? whereFilter([block ? first : { value: `$_.${first.value}` }, ...rest]) : null;
    return filter ? left(filter(lines)) : state;
  }
  if (name === 'select-object') return { ...afterSelectObject(state, args, names), form: 'credentials' };
  if ((name === 'jq' || name === 'yq') && operandsOf(args).length <= 1 && picksNoSecret(args.at(-1) || '')) return SHOWS_NOTHING;
  const text = args.join(' ');
  const printsNames = (name === 'cut' && /-d ?=/.test(text) && /-f ?1$|-f ?1 /.test(text))
    || (AWK_COMMANDS.has(name) && /-F ?=/.test(text) && /\{ *print \$1 *;? *\}/.test(text)) || (name === 'sed' && /^(?:-E )?s(.)=\.\*\$?\1\1g?$/.test(text));
  const showsText = CONFIG_TEXT_READERS.has(name) || LINE_ORDER_COMMANDS.has(name) || /^(?:tee|tee-object|f[tlw]|(?:format|out)-(?!null)\w+|convertto-\w+)$/.test(name);
  return printsNames || !showsText ? SHOWS_NOTHING : state;
}

function checkCredentialOutput(command, name, args, words, start, context) {
  const { dialect } = context;
  const before = (command.previous?.words[0]?.value || '').toLowerCase();
  const isCondition = GROUP_OPENERS.has(command.before) && POWERSHELL_CONDITION_KEYWORDS.has(before);
  const isKept = context.outputHandedOn || SUBSTITUTION_OPENERS.has(command.before) || isCondition
    || (dialect === 'powershell' && (isArgumentGroup(command) || assignsOutput(words, start, dialect)));
  if (isKept) return;
  const credentials = credentialsPrinted(command, name, args, words, start, context);
  if (credentials.length === 0) return;
  const state = { ...SHOWS_NOTHING, form: 'credentials', places: lib.secrets.WHOLE_FILE, credentials };
  const names = new Set(['name', 'value', 'key', ...Object.keys(process.env).map(variable => variable.toLowerCase())]);
  const shown = followPipeline(state, command, false, dialect, names);
  const isShown = key => lib.secrets.placesHold(shown.places, { keys: [key] });
  if (!(shown.credentials || []).some(credential => isShown(credential) || isShown('value'))) return;
  stop('the command prints credentials into the chat', 'name what you need (printenv PATH, env | grep -i proxy), or only the names (env | cut -d= -f1, (Get-ChildItem env:).Name)');
}

// Refuses a command that is given the client's settings file, by name or as its input, when what it prints holds one of the
// file's secrets. Any command may print its input, and so may one without a name: $(<f), a loop's done < f.
function checkConfigSecretReads(command, name, args, words, start, context) {
  if (!lib.client.configsWithSecrets) return;
  const refuse = (files, reader, readerArgs) => {
    if (files.length === 0) return;
    const isShown = readerShows(command, reader, readerArgs, words, start, context);
    files.forEach(file => refuseConfigWord(file, context, isShown));
  };
  // PowerShell's a.txt,b.txt is a list
  if (CONFIG_TEXT_READERS.has(name)) refuse(secretReadCandidates(name, args, readsItsInput(command)).flatMap(word => (word || '').split(',')), name, args);
  if (CODE_INTERPRETERS.has(name) && args[0] === '-m' && args[1] === 'json.tool') refuse(args.slice(2), 'json.tool', args.slice(2));
  refuse([...command.inputs, ...filesReadByWrappers(words.slice(0, start))], runsByXargs(words, start) ? 'xargs' : name, args);
}

// `word`, when known, is the word that names the secret file: a credential store's own replacement (its client.json
// credentialPaths `use`) is named.
function secretReadBlocked(word, directory) {
  const value = word === undefined ? null : secretCandidateOf(word);
  const listed = listedSecretNames.has(value) ? `: ${value} is a secret file this command may read` : '';
  stop(`never read secrets from the shell${listed}`, value ? lib.secrets.secretHint(value, directory) : lib.secrets.SECRET_HINT);
}

// Where an exact PID comes from: the client's background task id (when its transcript shows background tasks), or the
// PID recorded when the process was started.
function stopByPortBlocked() {
  stop('a process is never stopped for holding a port: it may not be this session\'s',
    'list the port\'s PID and program first (netstat -ano | grep :<port>), then stop that exact PID only when this session started it');
}

// fuser -k 3000/tcp, kill-port 3000 and fkill :3000 stop whatever holds the port; fkill 1234 stops one PID.
function stopsPortHolder(name, args) {
  if (name === 'fuser') return args.some(arg => /^-[a-z]*k|^--kill$/i.test(arg));
  if (PORT_OR_NAME_STOP_COMMANDS.has(name)) return args.some(arg => /^:\d/.test(arg));
  return PORT_STOP_COMMANDS.has(name) && args.length > 0 && !args.some(arg => INFO_FLAGS.has(arg));
}

function stopByNameBlocked() {
  const taskHint = lib.client.backgroundTasks.launched.length > 0 ? 'TaskStop <task id>, or ' : '';
  stop('processes are never stopped by name', `stop by exact PID, only a process this session started: ${taskHint}`
    + 'the PID recorded at its start ($!, (Start-Process -PassThru).Id)');
}

// PowerShell takes any unambiguous prefix of a parameter, and -Name:value glues the value on: -N, -Na:node, -Pr.
function namesProcessParameter(word) {
  const parameter = word.toLowerCase().split(':')[0];
  return (parameter.length >= 2 && '-name'.startsWith(parameter))
    || (parameter.length >= 3 && '-processname'.startsWith(parameter));
}

// True for a PowerShell parameter that takes the next word as its value: every Stop-Process parameter but its
// switches (-Force, -PassThru, -WhatIf, -Confirm, -Verbose, -Debug, or any prefix of one) and a glued -Name:value.
// -ErrorAction SilentlyContinue and -InputObject $p skip their value; an ambiguous prefix (-W) counts as a switch, so
// the word after it stays a target.
function takesProcessValue(word) {
  const parameter = word.toLowerCase();
  if (parameter.includes(':')) return false;
  return !POWERSHELL_STOP_SWITCHES.some(name => parameter.length >= 2 && name.startsWith(parameter));
}

// The PIDs one PowerShell word holds: a list such as 1,2 or @(1, 2) is split, and its commas and brackets are no
// targets (-Id 1 , 2 gives the words 1 , 2).
function powershellIdParts(word) {
  return word.replace(/^@?\(/, '').replace(/\)$/, '').split(',').map(part => part.trim()).filter(Boolean);
}

// Arguments that name the processes to stop: the words left after the flags and their values.
function stopTargets(args, powershell) {
  const targets = [];
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (!arg.startsWith('-') || arg.length === 1) {
      targets.push(arg);
      continue;
    }
    // Stop-Process -Id <n>: the value is the target PID, not a skipped option value
    if (powershell && /^-id$/i.test(arg) && index + 1 < args.length) {
      targets.push(args[++index]);
      continue;
    }
    const takesValue = powershell ? takesProcessValue(arg) : KILL_VALUE_FLAGS.has(arg);
    if (takesValue) index++;
  }
  return powershell ? targets.flatMap(powershellIdParts) : targets;
}

// taskkill /IM <name>, or /FI with any filter but "PID eq <n>". A filter beside /PID <n> only narrows that one process.
function taskkillByName(args) {
  if (args.some(arg => TASKKILL_NAME_FLAGS.has(arg.toLowerCase()))) return true;
  if (args.some((arg, index) => TASKKILL_PID_FLAGS.has(arg.toLowerCase()) && NUMERIC_PIDS.test(args[index + 1] || ''))) return false;
  return args.some((arg, index) => TASKKILL_FILTER_FLAGS.has(arg.toLowerCase())
    && !TASKKILL_PID_FILTER.test((args[index + 1] || '').trim()));
}

// wmic process where <filter> delete (or call terminate), also as wmic path win32_process: by name unless the filter is
// one exact ProcessId.
function wmicStopsByName(args) {
  const processIndex = args.findIndex(arg => /^(?:win32_)?process$/i.test(arg));
  if (processIndex < 0 || !WMIC_STOP.test(args.join(' '))) return false;
  return !WMIC_PID_FILTER.test(args.slice(processIndex + 1).join(' '));
}

// pkill and killall; taskkill /IM or /FI; wmic process ... delete; Stop-Process, spps and PowerShell's kill with
// -Name, a name in place of a PID, or a quoted substitution that looks processes up ("$(pgrep node)").
// bash kill takes PIDs and job specs only (-n is its signal number there); kill -l lists signal names.
function stopsProcessByName(name, args, dialect) {
  if (name === 'pkill' || name === 'killall') return true;
  if (name === 'taskkill') return taskkillByName(args);
  if (name === 'wmic') return wmicStopsByName(args);
  if (terminatesByCim(name, args)) return args.some(arg => /^\s*(?:-query:)?\s*select\s/i.test(arg) && CIM_PROCESS_QUERY.test(arg));
  if (PORT_OR_NAME_STOP_COMMANDS.has(name)) return args.some(arg => !/^-|^:?\d+$/.test(arg));
  // tskill node, tskill 1234 /V
  if (name === 'tskill') return args.some(arg => !arg.startsWith('/') && !PROCESS_ID.test(arg));
  if (!STOP_PROCESS_COMMANDS.has(name)) return false;
  if (args.some(arg => SUBSTITUTION_TEXT.test(arg) && PROCESS_LOOKUP_TEXT.test(arg))) return true;
  const powershell = name !== 'kill' || dialect === 'powershell';
  if (powershell && args.some(namesProcessParameter)) return true;
  if (!powershell && args.some(arg => /^-[lL]$/.test(arg))) return false;
  // kill -9 -1, kill -- -1: -1 after the signal is every process of the user
  if (!powershell && args.slice(1).includes('-1')) return true;
  return stopTargets(args, powershell).some(target => !PROCESS_ID.test(target));
}

// The words an ask entry's "words" are compared with, and the arguments its "options" are looked for in: for git the
// subcommand (global flags skipped) and the arguments after it; for a package manager its words from the subcommand on
// (see packageWords); for any other command its arguments that do not start with '-', and all of its arguments.
// rg flags whose next word is the text to search for
const PATTERN_VALUE_FLAGS = new Set(['-e', '--regexp']);
const SUBTREE_VALUE_FLAGS = new Set(['-P', '--prefix']);

function policyWords(name, args) {
  if (name === 'git') {
    // the subcommand, then the words after it that are no flags (git worktree remove)
    const index = gitSubcommandIndex(args);
    const rest = args.slice(index + 1);
    // git subtree -P dist push
    const named = args[index] === 'subtree' ? positionals(rest, SUBTREE_VALUE_FLAGS) : rest.filter(arg => !arg.startsWith('-'));
    const words = [...args.slice(index, index + 1), ...named];
    return { words, readings: [words], options: rest, flagArgs: rest };
  }
  // npm --registry x install y, gh --repo o/r pr merge: a --flag the hook does not know may take the next word as its
  // value, so the words are read both ways and either reading counts
  const unknownLongFlags = args.filter(arg => /^--[^=]+$/.test(arg) && arg !== '--');
  if (PACKAGE_RUNNERS.has(name)) {
    const words = packageWords(name, args);
    return { words, readings: [words, packageWords(name, args, unknownLongFlags)], options: args, flagArgs: args };
  }
  // cargo +nightly install: the toolchain is no word of the command
  const givenArgs = name === 'cargo' ? args.filter(arg => !arg.startsWith('+')) : args;
  const words = givenArgs.filter(arg => !arg.startsWith('-'));
  const valueFlags = new Set([...(COMMAND_VALUE_FLAGS.get(name) || []), ...unknownLongFlags]);
  const readings = [words, positionals(givenArgs, valueFlags)];
  // dotnet add <project> package x
  if (name === 'dotnet' && words[0] === 'add') readings.push(words.filter((word, index) => index !== 1));
  return { words, readings, options: args, flagArgs: flagArguments(name, args) };
}

// The words of a command line that are in flag position, read left to right: the words before a -- reached in flag
// position, without the value of a flag in valueFlags (skipped, so a value that is -e or -- is no flag and no end
// marker: rg -e -- --count f searches for --). `ended` tells that a -- ended the options.
function wordsInFlagPosition(args, valueFlags) {
  const words = [];
  for (let index = 0; index < args.length; index++) {
    if (args[index] === '--') return { words, ended: true };
    if (valueFlags.includes(args[index])) {
      index++;
      continue;
    }
    words.push(args[index]);
  }
  return { words, ended: false };
}

// The arguments of a command that can be its flags: those before a -- (what follows is a file or a pattern), without
// the value of rg -e/--regexp (rg -e --pre x searches for the text --pre).
function flagArguments(name, args) {
  return wordsInFlagPosition(args, name === 'rg' ? [...PATTERN_VALUE_FLAGS] : []).words;
}

// True when one argument is one of the entry's options: an exact flag, a long flag alone or as --flag=value, a
// shortened long flag git takes (--del for --delete), or a short flag letter in a group (-xa) before any letter that
// takes a value (in fd -tx the x is the type, not --exec).
function hasPolicyOption(options, args) {
  const exact = options.exact || [];
  const withValue = options.withValue || [];
  if (args.some(arg => exact.includes(arg) || withValue.some(flag => arg === flag || arg.startsWith(`${flag}=`)))) return true;
  const prefixOf = options.prefixOf || [];
  const isPrefix = arg => {
    const flag = arg.split('=')[0];
    return flag.startsWith('--') && flag.length >= MIN_LONG_FLAG_PREFIX && prefixOf.some(full => full.startsWith(flag));
  };
  if (args.some(isPrefix)) return true;
  const valueLetters = options.shortValueLetters || '';
  return [...(options.shortLetters || '')].some(letter => shortGroupHas(args, letter, valueLetters));
}

// python -m pip, python -mpip and python -Im pip: the module a python command runs and the index of the word after
// it; null when it runs none (a script, -c code or - first).
function pythonModule(args) {
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (!arg.startsWith('-') || arg === '-' || arg === '--') return null;
    // switches may come before the m in one group; -c, -W and -X take the rest as their own value
    const group = /^-([A-Za-z]*?)m(.*)$/.exec(arg);
    if (group && !/[cWX]/.test(group[1])) {
      return group[2] !== '' ? { name: group[2], next: index + 1 } : { name: args[index + 1], next: index + 2 };
    }
    if (/^-[A-Za-z]*c/.test(arg)) return null;
    if (PYTHON_VALUE_OPTIONS.has(arg)) index++;
  }
  return null;
}

// python -m pip install: the module is one of module.names and module.then follows it.
function runsPolicyModule(module, args) {
  const found = pythonModule(args);
  return Boolean(found) && module.names.includes(found.name) && args.slice(found.next).includes(module.then);
}

// The reading of the command's words that the entry's words start (all of them when it names none); null when none.
function matchingWords(entry, parsed) {
  if (!entry.words) return parsed.words;
  const startsReading = reading => entry.words.every((choices, index) => choices.includes(reading[index]));
  return parsed.readings.find(startsReading) || null;
}

// yarn with no words (only flags such as --frozen-lockfile, or --cwd web) installs; yarn --version does not.
function hasNoPolicyWords(args, parsed) {
  return parsed.readings.some(reading => reading.length === 0) && !args.some(arg => INFO_FLAGS.has(arg));
}

// Every condition the entry names holds: the leading words, an option, an argument matching its argPattern, no words
// at all, a python module, and none of its `unless` arguments.
function matchesPolicyEntry(entry, args, parsed) {
  if (matchingWords(entry, parsed) === null) return false;
  if (entry.options && !hasPolicyOption(entry.options, parsed.flagArgs || parsed.options)) return false;
  // argNotLast: the last argument is where cp writes, so cp x /dev/null copies into nothing and empties no file
  const patternArgs = entry.argNotLast ? parsed.options.slice(0, -1) : parsed.options;
  const patternIndex = entry.argRegExp ? patternArgs.findIndex(arg => entry.argRegExp.test(arg)) : 0;
  if (patternIndex < 0) return false;
  // skipBefore: node --check land.mjs only reads the script, so these flags before the matching argument end the ask;
  // another word before it (node tools/x.mjs --check land.mjs) makes the flag that word's own
  const wordsBefore = patternArgs.slice(0, patternIndex);
  if (entry.skipBefore && wordsBefore.every(arg => arg.startsWith('-')) && wordsBefore.some(arg => entry.skipBefore.includes(arg))) return false;
  if (entry.noArgs && !hasNoPolicyWords(args, parsed)) return false;
  if (entry.module && !runsPolicyModule(entry.module, args)) return false;
  if (entry.unless && args.some(arg => entry.unless.includes(arg))) return false;
  // git config get: a word that ends the ask only right after the subcommand (git config --global a.b get writes)
  return !entry.unlessFirst?.includes(parsed.options[0]);
}

// The entry's reason with {command} and {word} filled in.
function policyReason(entry, name, parsed) {
  const words = matchingWords(entry, parsed) || parsed.words;
  return entry.reason.replace('{command}', name).replace('{word}', words[0]);
}

// pip3.14 is pip, and python3.12 or pythonw is python, for the ask list: the name an entry lists, for a command whose
// own name no entry lists.
function policyCommandName(name) {
  if (/^pip\d+(\.\d+)*$/.test(name)) return 'pip';
  if (/^pythonw?\d*(\.\d+)*$/.test(name)) return 'python';
  return name;
}

// A run of an entry marked dryRun (git push, npm publish) that sends nothing: --dry-run, or git push -n with no form
// that forces or deletes. Only a flag that is sure to hold counts: a whole word before any --, not the value of the flag
// before it, no other --d... or --no-d... word (--dry-run=false, --no-dry-run, --delete) that could undo it, no false
// after npm's flag, and no word the hook cannot see (a variable, a group, xargs input), which could be any of these.
function isSureDryRun(name, args, context) {
  if (context.unseenArgs || args.some(arg => isComputedWord(arg, context.dialect) || hasEmbeddedExpansion(arg, context.dialect))) return false;
  const rest = name === 'git' ? args.slice(gitSubcommandIndex(args) + 1) : args;
  if (rest.some(arg => OTHER_DRY_RUN_WORD.test(arg) && arg !== '--dry-run')) return false;
  // --receive-pack and --exec run a program even in a dry run
  if (name === 'git' && rest.some(arg => GIT_PUSH_PROGRAM_FLAG.test(arg))) return false;
  const flags = wordsInFlagPosition(rest, []).words;
  const forces = name === 'git' && rest.some(arg => GIT_PUSH_FORCE_WORD.test(arg));
  return flags.some((flag, index) => {
    const isShort = name === 'git' && !forces && GIT_PUSH_SHORT_DRY_RUN.test(flag);
    if (flag !== '--dry-run' && !isShort) return false;
    if (name === 'git') return !GIT_PUSH_VALUE_FLAG.test(flags[index - 1] || '');
    return !FALSE_WORD.test(rest[index + 1] || '');
  });
}

// npm install --help, gh pr merge -h: the flag as the only word after the subcommand prints the help and does nothing else
const showsHelp = (entry, args) => Boolean(entry.words) && args.length === entry.words.length + 1 && /^(?:--help|-h)$/.test(args.at(-1));

// Commands that need your confirmation outside bypassPermissions mode (the "ask" list of policy/shell-policy.json, the
// first matching entry of the command); null when none is needed. Without a usable list every command needs it.
function confirmationReason(name, args, context = null) {
  const askEntries = askEntriesByCommand();
  if (askEntries === null) return POLICY_UNREADABLE_REASON;
  const entries = askEntries.get(name) || askEntries.get(policyCommandName(name));
  if (!entries) return null;
  const parsed = policyWords(policyCommandName(name), args);
  const isExempt = candidate => showsHelp(candidate, args)
    || (candidate.dryRun && context !== null && isSureDryRun(name, args, context));
  const entry = entries.find(candidate => matchesPolicyEntry(candidate, args, parsed) && !isExempt(candidate));
  if (!entry) return null;
  return policyReason(entry, name, parsed);
}

// A word whose value is only known when the command runs: a variable ($c, $(...) kept in a bash word), a PowerShell
// array or splat (@('push'), @params); in cmd text also %NAME% and !NAME!.
function isComputedWord(word, dialect = 'posix') {
  return COMPUTED_WORD.test(word) || (dialect === 'cmd' && CMD_COMPUTED_WORD.test(word));
}

// A command name whose value the hook cannot read: $g, "$dir/$name", not the program a path in a variable folder ends in
// ("$env:ProgramFiles\Git\bin\git.exe" is git).
const isComputedName = (word, dialect) => isComputedWord(word, dialect) && !/[\\/][\w.+-]+$/.test(word);

// True when a variable or a $( ) stands inside the word (pu$x, "pu$('sh')"; in cmd text pu%x%).
function hasEmbeddedExpansion(word, dialect) {
  return EMBEDDED_EXPANSION.test(word) || (dialect === 'cmd' && CMD_EMBEDDED_EXPANSION.test(word));
}

// The ask a command with a computed name ($g push, & $g push, & (Get-Command git) push) would need for its arguments:
// the reason of the first ask entry with words, options or a module whose conditions the arguments meet, named with
// the computed name; null when none fits. Entries that ask for any arguments (rm, Remove-Item) or for none (yarn) are
// left out: they would make every computed call ask; delete-style arguments (-rf, -Recurse, -Force with a path) ask as
// rm or Remove-Item. Arguments in a form git refuses (reset --hard, clean -f,
// checkout -- ., stash) ask too: the name may be git.
function computedCommandReason(target, args) {
  const gitForm = refusedGitForm(args);
  if (gitForm) return `${gitForm} (run through ${target}, a command name the hook cannot see)`;
  const askEntries = askEntriesByCommand();
  if (askEntries === null) return POLICY_UNREADABLE_REASON;
  for (const [name, entries] of askEntries) {
    const parsed = policyWords(name, args);
    const entry = entries.find(candidate => (candidate.words || candidate.options || candidate.module)
      && !SPELLED_ONLY_ENTRIES.has(candidate.id) && matchesPolicyEntry(candidate, args, parsed));
    if (entry) {
      const reason = policyReason(entry, name, parsed);
      return `${reason} (run through ${target}, a command name the hook cannot see)`;
    }
  }
  if (hasDeleteStyleArguments(args)) return `rm or Remove-Item (run through ${target}, a command name the hook cannot see)`;
  return null;
}

// -r, -rf, -fr, -Recurse, -Force or --recursive with a path: the arguments of rm and Remove-Item.
function hasDeleteStyleArguments(args) {
  const hasFlag = args.some(arg => /^(-(r|rf|fr)|--?(recurse|recursive|force))$/i.test(arg));
  return hasFlag && args.some(arg => !arg.startsWith('-'));
}

// An ask command whose policy word is computed (git $c, git $('push'), git @('push'), gh pr $x): the word the ask
// depends on is unknown, so the command may be the one that needs confirmation. `after` is the operator after the
// command's last word: a PowerShell $( or ( right there is the next word, a computed one.
function computedPolicyWordReason(name, args, after, dialect = 'posix') {
  const askEntries = askEntriesByCommand();
  const wordEntries = askEntries === null ? []
    : (askEntries.get(name) || askEntries.get(policyCommandName(name)) || [])
      .filter(entry => entry.words && !SPELLED_ONLY_ENTRIES.has(entry.id));
  if (wordEntries.length === 0) return null;
  const neededWords = Math.max(...wordEntries.map(entry => entry.words.length));
  const words = policyWords(name, args).words.slice(0, neededWords);
  // A word at this index matters only when the literal words before it start some entry (gh api $url: no gh entry
  // starts with api).
  const entryContinuesAt = index => wordEntries.some(entry => entry.words.length > index
    && entry.words.slice(0, index).every((choices, position) => choices.includes(words[position].toLowerCase())));
  const computedIndex = words.findIndex(word => isComputedWord(word, dialect) || hasEmbeddedExpansion(word, dialect));
  if (computedIndex >= 0) {
    if (!entryContinuesAt(computedIndex)) return null;
    // the lexer leaves @('push') as @(push
    const shown = words.slice(0, computedIndex + 1).map(word => (word.startsWith('@(') ? '@(...)' : word));
    return `${name} ${shown.join(' ')} (a computed word; the command may need confirmation)`;
  }
  if (words.length < neededWords && GROUP_OPENERS.has(after) && entryContinuesAt(words.length)) {
    return `${name} ${[...words, `${after}...)`].join(' ')} (a computed word; the command may need confirmation)`;
  }
  return null;
}

// Set-Alias g git, New-Alias -Name zz -Value Remove-Item: { aliasName, target }, each from its parameter, else from the
// words without one in that order; undefined when missing.
function aliasDefinition(args) {
  const positional = [];
  const given = {};
  for (let index = 0; index < args.length; index++) {
    const { name, value } = splitParameter(args[index]);
    const parameter = name.length < 2 ? undefined : ['-value', ...ALIAS_VALUE_PARAMETERS].find(known => known.startsWith(name));
    if (parameter) given[parameter] = value ?? args[++index];
    else if (!name.startsWith('-')) positional.push(args[index]);
  }
  const aliasName = given['-name'] ?? positional.shift();
  return { aliasName, target: given['-value'] ?? positional.shift() };
}

// An alias for a command of the ask list runs it under a name the hook does not know, in this command line or in a
// later one of the same shell session, so defining it needs the confirmation.
function aliasReason(name, args) {
  if (!ALIAS_COMMANDS.has(name)) return null;
  const { target } = aliasDefinition(args);
  if (!target) return null;
  const targetName = commandName(target);
  const askEntries = askEntriesByCommand();
  if (askEntries !== null && !askEntries.has(targetName) && !askEntries.has(policyCommandName(targetName))) return null;
  return `an alias for ${target} (${name})`;
}

// .NET deletes in a PowerShell line: [System.IO.File]::Delete(...), [IO.Directory]::Delete(...), and a .Delete()
// method call on a FileInfo or DirectoryInfo ((Get-Item x).Delete(), $_.Delete()). They delete as Remove-Item does,
// so they need its confirmation (the remove-item entry of the ask list). Read on the text with quoted parts blanked.
function dotNetDeleteReason(masked, text, aligned) {
  const staticDelete = DOTNET_STATIC_DELETE.exec(masked);
  if (staticDelete) return deleteReason(staticDelete[0].replace(/[\s(]/g, ''));
  if (DOTNET_DELETE_METHOD.test(masked)) return deleteReason('.Delete()');
  const deletesEach = [...aligned.matchAll(FOREACH_METHOD_CALL)]
    .some(call => FOREACH_DELETE_ARGUMENT.test(text.slice(call.index + call[0].length)));
  return deletesEach ? deleteReason(".ForEach('Delete')") : null;
}

// The remove-item entry's reason for another way to delete, named `form`; null when the policy has no such entry.
function deleteReason(form) {
  const reason = confirmationReason('remove-item', []);
  return reason === null ? null : `${reason} (${form})`;
}

// [Environment]::SetEnvironmentVariable('X', '1', 'User') changes the environment for good, as setx does.
function lastingEnvironmentReason(text, aligned) {
  const calls = [...aligned.matchAll(SET_ENVIRONMENT_CALL)];
  const isLasting = calls.some(call => {
    const open = call.index + call[0].length - 1;
    return LASTING_ENVIRONMENT_TARGET.test(text.slice(open + 1, closingParen(text, open, 'powershell')));
  });
  return isLasting ? confirmationReason('setx', [])?.replace('setx', '[Environment]::SetEnvironmentVariable') : null;
}

// True when a .NET call's first argument, from `start` of its word on, is an expression: Create((irm x)),
// Create([IO.File]::ReadAllText('x')); not a text in quotes, also in ( ) of its own (Create(('git push'))).
function computesArgument(token, start) {
  const argument = token.value.slice(start);
  const textStart = start + /^[(\s]*/.exec(argument)[0].length;
  if (token.quoted && (token.quotedFrom === undefined || (token.quotedFrom >= start && token.quotedFrom <= textStart))) return false;
  return /^(?:\(|@\(|&|\[[\w.]+\](?:::|\())/.test(argument);
}

// [Diagnostics.Process]::Start('git', 'push'), [scriptblock]::Create('git push') and
// $ExecutionContext.InvokeCommand.InvokeScript('git push'): { text, form, computed }, the text they run read from the
// command's words (the lexer keeps the call and its first argument in one word: [scriptblock]::Create(git push), or
// null. computed: a script text from a variable or an expression ([scriptblock]::Create($v)), unknown to the hook.
function dotNetRunText(command, context) {
  const words = command.words.map(token => token.value);
  for (let index = 0; index < words.length; index++) {
    const match = DOTNET_RUN_CALL.exec(words[index]) || DOTNET_SCRIPT_CALL.exec(words[index]);
    if (!match || quotedTextTokens(command, 'powershell').has(command.words[index])) continue;
    const runsScript = !/diagnostics\.process/i.test(words[index]);
    const argumentStart = words[index].length - match[1].length;
    const callToken = command.words[index];
    // only the expansions inside the call's parentheses: $ExecutionContext before them is no script text
    const argumentPart = { value: callToken.value, refs: (callToken.refs || []).filter(ref => ref.offset >= argumentStart) };
    const unknown = resolveWord(argumentPart, context, 'powershell').unresolved || computesArgument(callToken, argumentStart)
      || command.words.slice(index + 1).some(token => token.unresolved) || (match[1] === '' && GROUP_OPENERS.has(command.after));
    const form = words[index].slice(0, argumentStart - 1);
    // [Diagnostics.Process]::Start($p): a program from a variable or an expression (a ProcessStartInfo) asks
    return { text: [match[1], ...words.slice(index + 1)].join(' ').replace(/,/g, ' '), form, computed: runsScript && unknown,
      unknownProcess: !runsScript && unknown };
  }
  return null;
}

// & $g push, & (Get-Command git) push, . $(...) x: a PowerShell call operator before a variable or an expression
// (PowerShell runs a variable or expression as a command only after & or .). The lexer splits an expression from
// the words after it and joins & to the operators before it, so the calls are read from the text: each call's target
// and its argument text up to the end of its statement.
function computedCalls(text, masked) {
  const calls = [];
  for (const match of masked.matchAll(COMPUTED_CALL)) {
    stopWhenOutOfTime();
    const targetStart = match.index + match[0].length - match[3].length;
    let targetEnd;
    if (match[3] === '$') {
      const variable = POWERSHELL_VARIABLE.exec(text.slice(targetStart));
      targetEnd = targetStart + (variable ? variable[0].length : 1);
      // & $env:ProgramFiles\Git\bin\git.exe push: the command's own words are checked under that name
      if (!isComputedName(/^[^\s;|)}]*/.exec(text.slice(targetStart))[0], 'powershell')) continue;
    } else {
      targetEnd = closingParen(text, match.index + match[0].length - 1, 'powershell') + 1;
    }
    const statementEnd = masked.slice(targetEnd).search(STATEMENT_END);
    const argumentText = statementEnd < 0 ? text.slice(targetEnd) : text.slice(targetEnd, targetEnd + statementEnd);
    calls.push({ target: `${match[2]} ${text.slice(targetStart, targetEnd)}`, argumentText });
  }
  return calls;
}

// The asks of a PowerShell call operator with a computed target: the arguments decide (computedCommandReason).
function checkComputedCalls(text, masked, context) {
  for (const call of computedCalls(text, masked)) {
    stopWhenOutOfTime();
    const args = lex(call.argumentText, 'powershell').tokens.filter(token => token.type === 'word').map(token => token.value);
    context.confirmation = computedCommandReason(call.target, args);
    collectConfirmation(context);
  }
}

// The parameter name and its -Name:value value (null without a colon), lower case.
function splitParameter(word) {
  const lower = word.toLowerCase();
  const colon = lower.indexOf(':');
  return colon < 0 ? { name: lower, value: null } : { name: lower.slice(0, colon), value: lower.slice(colon + 1) };
}

// Get-ChildItem walks the tree with -Recurse (any prefix or its alias -s, unless -Recurse:$false) or with -Depth above 0:
// the name of the parameter that does, else ''.
function recursiveListingParameter(args) {
  for (const [index, arg] of args.entries()) {
    const { name, value: ownValue } = splitParameter(arg);
    // -Recurse: $false and -Depth: 2 put the value in the next word, as -Depth 2 does
    const value = ownValue === '' ? (args[index + 1] || '').toLowerCase() : ownValue;
    const recurses = name === '-s' || (name.length >= 2 && '-recurse'.startsWith(name));
    if (recurses && value !== '$false') return '-Recurse';
    if (name.length < DEPTH_MIN_LENGTH || !'-depth'.startsWith(name)) continue;
    const depth = value === null ? args[index + 1] : value;
    if (depth !== '0') return '-Depth';
  }
  return '';
}

// $o = @{ Recurse = $true; Filter = '*.ts' }; Get-ChildItem @o: the splat's hashtable as -Recurse:$true -Filter:*.ts; any
// other word as it is.
function splatParameters(arg, context) {
  const [, name] = POWERSHELL_SPLAT.exec(arg) || [];
  const table = name && new RegExp(`\\$${name}\\s*=\\s*(?:\\[ordered\\])?@\\{([^{}]*)\\}`, 'i').exec(context.raw);
  if (!table) return [arg];
  return [...table[1].matchAll(/(\w+)\s*=\s*([^;\n]*)/g)].map(([, key, value]) => `-${key}:${value.trim()}`);
}

// [IO.Directory]::EnumerateFiles('.', '*.ts', 'AllDirectories') walks the tree as Get-ChildItem -Recurse does
const DOTNET_DEEP_LISTING = /(?:\]::|\.)(?:enumerate|get)(?:files|directories|filesystementries|filesysteminfos)\s*\([^)]*\balldirectories\b/i;

// Index of the code word after the interpreter's own options: node -e/-p/--eval=; -1 when there is none. The first
// non-option word is the script: a later -p is the script's own flag.
function nodeCodeIndex(args) {
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (/^--(eval|print)=/.test(arg)) return index;
    if (NODE_CODE_FLAGS.has(arg)) return index + 1;
    if (!arg.startsWith('-') || arg === '-' || arg === '--') return -1;
    if (NODE_VALUE_FLAGS.has(arg)) index++;
  }
  return -1;
}

// python -c, also in a group such as -Ic; -1 when there is none. A script, - or -m ends the interpreter's options.
const pythonCodeIndex = args => shortOptionWords(PYTHON_OPTIONS, args).code;

// The code word (perl -we <code>, ruby -r json -e <code>, or the option itself when the code is glued to it: -c'...') and
// the script word among an interpreter's arguments, each -1 when there is none, and the code's `text` without the option
// letters ('' when there is none). The letters of a short option group are read one by one: `code` takes code as its value,
// `values` another value, `module` a module instead of a script, and the rest of the word is the value of a letter of `glued`.
function shortOptionWords({ code, values, module = '', glued = '' }, args) {
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    // python - <file>: the code comes from the input
    if (arg === '-') return { code: -1, script: args.findIndex((word, at) => at > index && !word.startsWith('-')), text: '' };
    if (!arg.startsWith('-')) return { code: -1, script: index, text: '' };
    for (let position = 1; position < arg.length && /[A-Za-z\d]/.test(arg[position]); position++) {
      const letter = arg[position];
      const isLast = position === arg.length - 1;
      if (code.includes(letter)) {
        return { code: isLast ? index + 1 : index, script: -1, text: isLast ? args[index + 1] || '' : arg.slice(position + 1) };
      }
      if (module.includes(letter)) return { code: -1, script: -1, text: '' };
      if (values.includes(letter) && isLast) index++;
      if (values.includes(letter) || glued.includes(letter)) break;
    }
  }
  return { code: -1, script: -1, text: '' };
}

// The code words a program runs from its own flag (node -e, python -c, pwsh -Command ...), without the $( ) that
// bash expands in them; [] when it has none. pwsh -Command takes every word after it: each is tested on its own,
// because a word that is a bare /tmp path is a plain argument.
function codeStringsOf(name, argTokens) {
  const args = argTokens.map(token => token.value);
  let first = -1;
  let end = -1;
  if (name === 'node') first = nodeCodeIndex(args);
  else if (PYTHON_COMMANDS.has(name)) first = pythonCodeIndex(args);
  else if (name === 'pwsh' || name === 'powershell') {
    const flagIndex = args.findIndex(isPowershellTextFlag);
    first = flagIndex < 0 ? -1 : flagIndex + 1;
    if (name === 'powershell' && flagIndex < 0) first = windowsPowershellCommandIndex(args);
    // -CommandWithArgs takes one word of text: the words after it are its $args
    end = flagIndex >= 0 && powershellCommandFlag(args[flagIndex]) === 'commandWithArgs' ? first + 1 : args.length;
  }
  if (first < 0 || first >= args.length) return [];
  if (end < 0) end = first + 1;
  return argTokens.slice(first, end).map(token => (token.expansions || [])
    .reduce((text, expansion) => text.split(expansion).join(''), token.value));
}

function stopGitBashTmp(dialect) {
  if (dialect === 'powershell') {
    advise('a /tmp path inside the code string of node -e, python -c or pwsh -Command resolves to C:\\tmp there',
      `a plain argument (node -e "...process.argv[1]" $env:TEMP\\${lib.client.tempName}\\x), or process.env.TEMP / os.environ["TEMP"] in the code`);
  }
  advise('a Git Bash /tmp path inside the code string of node -e, python -c or pwsh -Command resolves to C:\\tmp there',
    `a plain argument (node -e "...process.argv[1]" /tmp/${lib.client.tempName}/x; Git Bash converts it), process.env.TEMP or `
    + `os.environ["TEMP"] in the code, or "$(cygpath -m /tmp/${lib.client.tempName}/x)" (forward slashes; backslashes break JS and Python strings)`);
}

// Select-String (sls only in PowerShell: in bash it is the serverless CLI), --no-verify, dotnet watch and an
// interactive test UI (--headed, --ui, show-report) as the words of a command, not as text an rg or echo holds.
function checkCommandWords(name, args, dialect) {
  if (name === 'select-string' || (name === 'sls' && dialect === 'powershell')) advise('Select-String is blocked', withInstallHint('rg'));
  if (TEXT_ARGUMENT_COMMANDS.has(name)) return;
  const lowerArgs = args.map(arg => arg.toLowerCase());
  if (name !== 'git' && lowerArgs.some(arg => arg === '--no-verify' || arg.startsWith('--no-verify='))) stop('--no-verify skips the hooks', 'fix the hook failure');
  if (name === 'dotnet' && lowerArgs.find(arg => !arg.startsWith('-')) === 'watch') advise('watch mode never ends', 'run once');
  const opensWindow = INTERACTIVE_BROWSER_SUBCOMMANDS.get(name)?.has(positionals(args, BROWSER_TEST_VALUE_FLAGS)[0]);
  if (opensWindow || lowerArgs.some(arg => INTERACTIVE_TEST_FLAG.test(arg) || arg === 'show-report')) {
    advise('interactive test UI is blocked', 'headless, --reporter');
  }
}

// A PowerShell command's arguments with the words of each list bound together (powershellArguments; null in another
// dialect or without the words' tokens), and the items of each list by its text.
function boundArguments(args, argTokens, context) {
  const bound = context.dialect === 'powershell' && argTokens.length === args.length ? powershellArguments(argTokens) : null;
  return { bound, listItems: new Map((bound || []).filter(arg => arg.items).map(arg => [arg.value, arg.items])) };
}

// PowerShell commands whose * names properties, services, modules, commands or jobs, and the operators whose right side is a
// pattern ($_ -notlike '*'): no file of the folder.
const NO_FILE_GLOB_COMMANDS = new Set(['format-list', 'fl', 'format-table', 'ft', 'format-wide', 'fw', 'format-custom', 'fc', 'select-object',
  'select', 'get-member', 'gm', 'get-service', 'gsv', 'get-module', 'gmo', 'get-help', 'help', 'get-command', 'gcm', 'get-process', 'gps',
  'get-job', 'gjb', 'stop-job', 'spjb', 'remove-job', 'rjb', 'get-variable', 'gv', 'get-alias', 'gal']);
const PATTERN_OPERATOR = /^-[ci]?(?:not)?(?:like|match)$/i;
const globsNoFile = (name, args, arg, { dialect }) => dialect === 'powershell'
  && (NO_FILE_GLOB_COMMANDS.has(name) || PATTERN_OPERATOR.test(args[args.indexOf(arg) - 1] || ''));

// --- A secret file a program only uses (audit4 R4-SWINDIR-09, R4-PB3-18; workflow setting secret_use) ---
// node, bun or tsx with a script, docker run with an image, docker compose up, run or build and uv run are given the
// values of an .env file, and ssh logs in with a key file: none of them shows the file. Every other word that names a
// secret file is read as before, and when in doubt the form is not one of these.

// --env-file=.env before the script, with no code of node's own (-e, -p): [index of the word that names the file, file]
function scriptEnvFileUses(name, args) {
  const uses = [];
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    const envFile = SCRIPT_ENV_FILE_FLAG.exec(arg);
    if (envFile && envFile[1] !== undefined) uses.push([index, envFile[1]]);
    else if (envFile) uses.push([index + 1, args[++index]]);
    else if (SCRIPT_CODE_FLAG.test(arg) || arg === '--run') return [];
    else if (NODE_VALUE_FLAGS.has(arg)) index++;
    else if (!arg.startsWith('-') && !(name === 'bun' && arg === 'run')) return SCRIPT_FILE.test(arg) ? uses : [];
  }
  return [];
}

// The --env-file uses among the flags from `start` on, and the index of the first word that is no flag.
function envFileFlags(args, start, takesValue) {
  const uses = [];
  let index = start;
  for (; index < args.length && args[index].startsWith('-'); index++) {
    const arg = args[index];
    if (arg === '--env-file') uses.push([index + 1, args[++index]]);
    else if (arg.startsWith('--env-file=')) uses.push([index, arg.slice('--env-file='.length)]);
    else if (takesValue(arg)) index++;
  }
  return { uses, next: index };
}

function dockerEnvFileUses(args) {
  let index = skipFlags(args, 0, DOCKER_GLOBAL_VALUE_FLAGS);
  if (args[index] === 'compose') {
    const { uses, next } = envFileFlags(args, index + 1, flag => COMPOSE_VALUE_FLAGS.has(flag));
    if (!COMPOSE_RUN_SUBCOMMANDS.has(args[next])) return [];
    return args[next] === 'run' && showsEnvironment(args.slice(next + 1)) ? [] : uses;
  }
  if (args[index] === 'container') index++;
  if (args[index] !== 'run') return [];
  const { uses, next: image } = envFileFlags(args, index + 1, flag => DOCKER_RUN_VALUE_FLAG.test(flag));
  // no image, a command that shows the environment, or code handed to the image's own program
  const shows = image >= args.length || showsEnvironment(args.slice(index + 1)) || SCRIPT_CODE_FLAG.test(args[image + 1] || '');
  return shows ? [] : uses;
}

// ssh -i <key> and -o IdentityFile=<key> before the command on the host; none without a host
function sshKeyUses(args) {
  const uses = [];
  let hasHost = false;
  for (let index = 0; index < args.length; index++) {
    if (!args[index].startsWith('-')) {
      if (hasHost) break;
      hasHost = true;
      continue;
    }
    const flag = SSH_VALUE_FLAG.exec(args[index]);
    if (!flag) continue;
    const [, letter, glued] = flag;
    const at = glued ? index : ++index;
    const value = glued || args[at] || '';
    const identity = letter === 'o' ? /^identityfile(?:=| +)(.*)$/is.exec(value) : null;
    if (letter === 'i') uses.push([at, value]);
    if (identity) uses.push([at, identity[1]]);
  }
  return hasHost ? uses : [];
}

// True when a word after docker run's or uv run's flags may print the environment: env, printenv, a shell, a print
// command, /proc/<pid>/environ, or an interpreter with code of its own or none to run.
function showsEnvironment(words) {
  const parts = words.flatMap(word => word.replace(/^--entrypoint=/, '').split(/\s+/));
  return parts.some((part, index) => {
    const name = policyCommandName(commandName(part));
    if (ENVIRONMENT_SHOWERS.has(name) || SHELL_PROGRAMS.has(name) || /\/environ\b/.test(part)) return true;
    return CODE_INTERPRETERS.has(name) && runsNoScript(parts.slice(index + 1));
  });
}

// An interpreter's words hold no script or -m module before a code flag or their end: its code comes from the line or
// from standard input.
function runsNoScript(words) {
  for (const word of words) {
    if (word === '-' || SCRIPT_CODE_FLAG.test(word)) return true;
    if (word === '-m' || SCRIPT_FILE.test(word)) return false;
  }
  return true;
}

// An .env file for a program, any other file for ssh's key; one file, no glob or list.
function isSecretUseValue(name, value) {
  if (!value || /[*?[\]{},]/.test(value)) return false;
  return name === 'ssh' ? !/\.env(\.|$)/i.test(value) : ENV_FILE_NAME.test(value);
}

// True when the command line writes the file right after its flag. A file that comes from a variable, a ${x:-...} or a
// list is not sure to be that one file.
function isWrittenValue(value, context, otherFlag = '-i') {
  const escaped = value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  return new RegExp(`(?:--env-file(?:-if-exists)?[=\\s]|${otherFlag}|identityfile[=\\s])\\s*["']?${escaped}(?=$|[\\s"';&|)])`, 'i').test(context.raw);
}

// The words of args that name a secret file the command only uses; empty when the workflow setting refuses it.
function secretUseIndexes(name, args, context) {
  let found = [];
  if (ENV_FILE_RUNNERS.has(name) && !CODE_BESIDE_SCRIPT.test(context.raw)) found = scriptEnvFileUses(name, args);
  else if (name === 'docker') found = dockerEnvFileUses(args);
  else if (name === 'ssh') found = sshKeyUses(args);
  else if (envLoaderProgram(name, args) >= 0) found = envLoaderUses(name, args);
  const secrets = found.filter(([, value]) => isSecretUseValue(name, value) && isWrittenValue(value, context, name === 'ssh' ? '-i' : ENV_LOADER_FLAG)
    && namesSecretFile(value, context));
  if (secrets.length === 0 || !secretUseAllowed(context)) return new Set();
  return new Set(secrets.map(([index]) => index));
}

// uv run --env-file .env <program>, uvx too: the flag stands before the command the hook reads, so it is checked here.
function checkUvEnvFile(words, start, context) {
  // (start may lie past the last word: PowerShell reads the {} of xargs -0I {} as a block)
  for (let index = 0; index < Math.min(start, words.length); index++) {
    const runner = commandName(words[index]);
    let run = -1;
    if (runner === 'uv') run = uvRunIndex(words, index);
    if (runner === 'uvx') run = index;
    if (run < 0) continue;
    const program = skipFlags(words, run + 1, UV_RUN_VALUE_FLAGS);
    const flags = envFileFlags(words.slice(0, program), run + 1, flag => UV_RUN_VALUE_FLAGS.includes(flag));
    const files = flags.uses.map(([, value]) => value).filter(value => value && namesSecretFile(value, context));
    if (files.length === 0) return;
    const shows = program >= words.length || showsEnvironment(words.slice(program));
    const isPlain = files.every(value => isSecretUseValue('uv', value) && isWrittenValue(value, context));
    if (shows || !isPlain || !secretUseAllowed(context)) {
      refuseSecretWord(files[0], context);
    }
    return;
  }
}

const ENV_LOADER_FLAG = '-[ef][=\\s]|--file[=\\s]';
const DOTENVX_VALUE_FLAGS = ['-f', '--env-file', '-e', '--env', '-fv', '--env-vault-file', '-fk', '--env-keys-file', '--convention', '-l', '--log-level'];
const PYTHON_DOTENV_VALUE_FLAGS = ['-f', '--file', '-q', '--quote', '-e', '--export'];

// dotenvx run -f .env -- <program>, python -m dotenv -f .env run -- <program>: the index of the program among args (their length
// when none follows); -1 for any other command, dotenvx get and python -m dotenv list, which print the values, included.
function envLoaderProgram(name, args) {
  if (name === 'dotenvx') return args[0] === 'run' ? afterDashes(args, skipFlags(args, 1, DOTENVX_VALUE_FLAGS)) : -1;
  const module = PYTHON_PROGRAM.test(name) ? pythonModule(args) : null;
  if (module?.name !== 'dotenv') return -1;
  const subcommand = skipFlags(args, module.next, PYTHON_DOTENV_VALUE_FLAGS);
  return args[subcommand] === 'run' ? afterDashes(args, skipFlags(args, subcommand + 1, [])) : -1;
}

const PYTHON_PROGRAM = /^py(?:thon[\d.]*)?$/;
const afterDashes = (args, index) => (args[index] === '--' ? index + 1 : index);

// The env files those two are given: [index of the word that names the file, file]; none when the program shows the environment.
function envLoaderUses(name, args) {
  const program = envLoaderProgram(name, args);
  if (program >= args.length || showsEnvironment(args.slice(program)) || args.slice(0, program).some(arg => arg.includes('$'))) return [];
  return args.slice(0, program).flatMap((arg, index) => {
    if (/^(?:-f|--env-file|--file)$/.test(arg)) return [[index + 1, args[index + 1]]];
    const glued = /^(?:-f|--env-file|--file)=(.*)$/s.exec(arg);
    return glued ? [[index, glued[1]]] : [];
  });
}

// The files a wrapper before the command reads. dotenv -e .env -- npm test and env-cmd -f .env npm test only use the file, as
// uv run --env-file does; python's dotenv -f .env needs its run (get and list print the values), and npm's dotenv -p prints one.
function checkWrapperFiles(words, start, context) {
  const prefix = words.slice(0, start);
  const files = filesReadByWrappers(prefix).filter(file => namesSecretFile(file, context));
  if (files.length === 0) return;
  const shows = start >= words.length || showsEnvironment(words.slice(start)) || xargsArgFiles(prefix).length > 0
    || prefix.some(word => /^-p/.test(word)) || (prefix.some(word => commandName(word) === 'dotenv' && prefix.some(flag => /^-f/.test(flag))) && !prefix.includes('run'));
  const isPlain = files.every(file => !file.includes('$') && isSecretUseValue('dotenv', file) && isWrittenValue(file, context, ENV_LOADER_FLAG));
  if (shows || !isPlain || !secretUseAllowed(context)) refuseSecretWord(files[0], context);
}

// The /workflow setting secret_use in every folder the command may run in; refused when a folder is unknown, the
// script fails or a settings file cannot be read.
function secretUseAllowed(context) {
  if (COMPUTED_FOLDER_CHANGE.test(context.raw)) return false;
  const folders = commandFolders(context).filter(folder => fs.existsSync(folder));
  return folders.length > 0 && folders.every(allowsSecretUse);
}

const secretUseByFolder = new Map();
function allowsSecretUse(folder) {
  if (!secretUseByFolder.has(folder)) secretUseByFolder.set(folder, readSecretUse(folder));
  return secretUseByFolder.get(folder);
}

function readSecretUse(folder) {
  const script = path.join(__dirname, '..', '..', 'scripts', 'workflow.mjs');
  const args = [script, 'show', '--json', '--config-dir', lib.configDir()];
  const result = lib.run(process.execPath, args, { cwd: folder, timeout: WORKFLOW_TIMEOUT_MS });
  if (result.status !== 0 || UNREAD_SETTINGS.test(result.stderr)) return false;
  try {
    return JSON.parse(result.stdout).secret_use.value === 'allow';
  } catch {
    return false;
  }
}

// for f in a .env; do test -f "$f"; done: the hook puts each value into the commands of the loop and checks them there. Not in
// a loop inside a loop (too many combinations are not followed), with a changed value ("${f%.x}") or with xargs, which gets the
// value through a pipe.
function loopBodyIsChecked(argTokens, context) {
  const variable = argTokens[0]?.value;
  return /^\w+$/.test(variable || '') && context.dialect === 'posix' && forLoopValues([null, ...argTokens]) !== null
    && context.raw.split(/\bfor\b/).length === 2 && !/\bxargs\b/.test(context.raw) && !new RegExp(`\\$\\{[!#]?${variable}[^\\w}]`).test(context.raw);
}

const CHECKSUM_COMMANDS = new Set(['md5sum', 'sha1sum', 'sha224sum', 'sha256sum', 'sha384sum', 'sha512sum', 'b2sum']);
const CHECKSUM_PLAIN_FLAG = /^(?:-[btz]+|--(?:binary|text|zero|tag))$/;

// grep -q, rg -q, cmp and sha256sum print no text of the files they are given (cmp -l and -b print the bytes that differ, and
// sha256sum -c the names a list holds).
function showsNoFileText(name, args) {
  const flags = args.filter(arg => arg.startsWith('-'));
  if (SEARCH_COMMANDS.has(name)) return searchesQuietly(name, args);
  if (name === 'cmp') return flags.every(flag => /^(?:-s|--silent|--quiet)$/.test(flag));
  return CHECKSUM_COMMANDS.has(name) && flags.every(flag => CHECKSUM_PLAIN_FLAG.test(flag));
}

function searchesQuietly(name, args) {
  const program = name === 'rg' ? 'rg' : 'grep';
  const valueFlags = program === 'rg' ? RG_VALUE_FLAGS : new Set([...GREP_VALUE_FLAGS, '-e', '--regexp']);
  const optionsEnd = args.indexOf('--');
  const flags = (optionsEnd < 0 ? args : args.slice(0, optionsEnd))
    .filter((arg, index) => index === 0 || !(valueFlags.has(args[index - 1]) || clusterTakesNextWord(args[index - 1], valueFlags)));
  return flags.includes('--quiet') || shortGroupHas(flags, 'q', SEARCH_VALUE_LETTERS[program]);
}

const CERTIFICATE_FILE = /\.pem$/i;
const OPENSSL_CERTIFICATE_FLAGS = { x509: ['-in', '-CA'], verify: ['-untrusted', '-trusted'] };

// The words that name a .pem file as a certificate, which holds nothing secret, or as the file openssl writes: openssl x509 -in
// cert.pem, openssl verify a.pem, -CAfile ca.pem, -out and -keyout, curl --cacert ca.pem. (openssl rsa -in k.pem shows a key.)
function certificateIndexes(name, args) {
  if (name !== 'openssl' && name !== 'curl') return new Set();
  const isValueOf = (index, flags) => flags.includes(args[index - 1]);
  const isCertificate = (arg, index) => {
    if (/^(?!-).+\.(?:pem|key)$/i.test(arg) && name === 'openssl' && isValueOf(index, ['-out', '-keyout'])) return true;
    if (arg.startsWith('-') || !CERTIFICATE_FILE.test(arg)) return false;
    if (name === 'curl') return isValueOf(index, ['--cacert']);
    return isValueOf(index, ['-CAfile', ...(OPENSSL_CERTIFICATE_FLAGS[args[0]] || [])]) || (args[0] === 'verify' && index > 0 && !args[index - 1].startsWith('-'))
      || (args[0] === 'verify' && index === 1);
  };
  const files = [...args.keys()].filter(index => isCertificate(args[index], index));
  // the flag goes with its value
  return new Set(files.flatMap(index => (args[index - 1].startsWith('-') ? [index - 1, index] : [index])));
}

const INSTALL_VALUE_FLAG = /^(?:-[a-zA-Z]*[mogSt]|--(?:mode|owner|group|suffix|target-directory))$/;

// cp .env.example .env writes a new .env from a template and shows no value: the index of that destination. A file that is
// there already is kept: the copy would overwrite its values.
function templateCopyIndexes(name, args, context) {
  const isInstall = name === 'install';
  if (name !== 'cp' && !isInstall && !POWERSHELL_COPY_COMMANDS.has(name)) return new Set();
  const operands = [...args.keys()].filter(index => !args[index].startsWith('-') && !(isInstall && INSTALL_VALUE_FLAG.test(args[index - 1] || '')));
  const destinations = isInstall ? new Set(operands.slice(-1)) : copyDestinationIndexes(name, args, context.dialect);
  const [destination] = destinations;
  const sources = operands.filter(index => !destinations.has(index)).map(index => args[index]);
  if (destinations.size !== 1 || !operands.includes(destination) || sources.length === 0) return new Set();
  const isLiteral = word => !/[$%`*?[\]{},]/.test(word);
  const target = args[destination];
  const folders = secretDirectories(context);
  if (![...sources, target].every(isLiteral) || !sources.every(lib.secrets.isTemplatePath) || !folders.every(Boolean)) return new Set();
  if (!namesSecretFile(target, context)) return new Set();
  const isThere = folders.some(folder => fs.existsSync(path.resolve(folder, toWindowsPath(target))));
  if (isThere) stop(`never overwrite a secret file: ${target} is there already, and the copy would replace its values`, 'leave it as it is, or name a file that does not exist yet');
  return destinations;
}

// A command that reads the files its arguments name is refused when one is a secret file, or a glob that reaches one.
function checkSecretArguments(name, allArgs, allArgTokens, context) {
  if (context.passesNames || SECRET_SAFE_COMMANDS.has(name) || (name === 'for' && loopBodyIsChecked(allArgTokens, context))) return;
  if (showsNoFileText(name, allArgs)) return;
  const usedOnly = new Set([...secretUseIndexes(name, allArgs, context), ...certificateIndexes(name, allArgs), ...templateCopyIndexes(name, allArgs, context)]);
  const args = allArgs.filter((arg, index) => !usedOnly.has(index));
  const argTokens = allArgTokens.filter((token, index) => !usedOnly.has(index));
  const { bound, listItems } = boundArguments(args, argTokens, context);
  // PowerShell's -Exclude names what a copy, move or read leaves out (Copy-Item src d -Exclude .env,.git)
  const kept = bound && EXCLUDE_COMMANDS.has(name) ? withoutExcludeValues(bound) : bound;
  const readArgs = kept ? kept.flatMap(arg => arg.words) : args;
  const readValues = kept && listItems.size > 0 ? secretReadCandidates(name, kept.map(arg => arg.value), context.readsInput) : [];
  const directories = secretDirectories(context);
  for (const arg of [...secretReadCandidates(name, readArgs, context.readsInput), ...readValues.flatMap(value => listItems.get(value) || [])]) {
    const matched = directories.findIndex(folder => isSecretFile(arg, folder));
    if (matched >= 0) secretReadBlocked(arg, directories[matched]);
    if (!globsNoFile(name, args, arg, context) && globReachesSecretFile(arg, context)) secretReadBlocked(arg, directories[0]);
  }
}

// grep -r, --recursive and -d recurse. The pattern of -e, glued to it or the word after it (grep -ne'process.env', grep -e "-r"),
// and the words after -- are no flags.
function searchesFolders(args) {
  const optionsEnd = args.indexOf('--');
  const flags = (optionsEnd < 0 ? args : args.slice(0, optionsEnd))
    .filter((arg, index) => !/^(?:-[^-efmABCdD]*e|--regexp)$/.test(args[index - 1] || ''));
  return ['r', 'R'].some(letter => shortGroupHas(flags, letter, SEARCH_VALUE_LETTERS.grep))
    || flags.some((arg, index) => ['--recursive', '--dereference-recursive', '--directories=recurse'].includes(arg.toLowerCase())
      || (arg === '-d' && flags[index + 1]?.toLowerCase() === 'recurse'));
}

// tail -f, tail --follow, Get-Content -Wait
function checkFollowedFile(name, args, context) {
  const follows = name === 'tail' ? args.some(arg => TAIL_FOLLOW_FLAG.test(arg))
    : FILE_PRINTERS.has(name) && args.some(arg => psParameterPrefix(arg, '-wait'));
  if (follows && !context.monitored) advise(FOLLOWED_LOG.rule, FOLLOWED_LOG.use);
}

function checkCommand(name, args, context, argTokens = [], inputUnknown = false, prefixWords = []) {
  checkFollowedFile(name, args, context);
  const lowerArgs = args.map(arg => arg.toLowerCase());
  const shortFlags = args.filter(arg => /^-[^-]/.test(arg));
  const tmpPattern = name === 'pwsh' || name === 'powershell' ? GIT_BASH_TMP_PATH_PWSH : GIT_BASH_TMP_PATH;
  if (codeStringsOf(name, argTokens).some(code => tmpPattern.test(code))) stopGitBashTmp(context.dialect);
  // cmd's find is the text finder (find /c /v "" counts lines): rg does that, fd does not
  if (name === 'find') adviseTool('find is blocked', withInstallHint(context.dialect === 'cmd' ? 'rg' : 'fd'));
  if (name === 'tree') adviseTool('tree is blocked', withInstallHint('eza -T'));
  // PowerShell's ls is Get-ChildItem, whose -ReadOnly is no -R: its own check below
  if (name === 'ls' && ((context.dialect !== 'powershell' && shortFlags.some(flag => /^-[A-Za-z]*R[A-Za-z]*$/.test(flag)))
    || lowerArgs.some(arg => arg.length >= LS_RECURSIVE_MIN_LENGTH && '--recursive'.startsWith(arg)))) {
    adviseTool('ls -R is blocked', withInstallHint('eza -T'));
  }
  // (cmd reads /b/s and /a-d/s as switches; in Git Bash /src/s is a path)
  const isRecursiveSwitch = arg => arg === '/s' || (context.dialect === 'cmd' && arg.startsWith('/') && arg.split('/').includes('s'));
  if (name === 'dir' && lowerArgs.some(isRecursiveSwitch)) adviseTool('dir /s is blocked', withInstallHint('fd'));
  // PowerShell dir/ls/gci/Get-ChildItem -Recurse (any prefix, any case, not :$false) or -Depth above 0 walks the
  // tree like Get-ChildItem
  const walkingParameter = context.dialect === 'powershell' && POWERSHELL_LIST_COMMANDS.has(name)
    ? recursiveListingParameter(args.flatMap(arg => splatParameters(arg, context))) : '';
  if (walkingParameter) adviseTool(`Get-ChildItem ${walkingParameter} is blocked`, withInstallHint('fd'));
  if (['grep', 'egrep', 'fgrep'].includes(name) && searchesFolders(args)) adviseTool('recursive grep is blocked', withInstallHint('rg'));
  if (name === 'wc') adviseTool('wc is blocked', `rg -c '' <file> or <command> | rg -c '' (line count), rg --count-matches '\\S+' <file> (words), ls -l <file> (bytes), ${withInstallHint('tokei')} (code stats)`);
  if (name === 'cloc') adviseTool('cloc is blocked', withInstallHint('tokei'));
  if (name === 'findstr') adviseTool('findstr is blocked', withInstallHint('rg'));
  if (name === 'fzf' && !args.some(arg => arg === '-f' || /^-f./.test(arg) || arg.startsWith('--filter'))) advise('fzf is human-only', "fzf -f '<query>' as a filter, or rg");
  if (name === 'bat' && !args.some(arg => arg === '--show-all' || /^-[A-Za-z]*A/.test(arg))) advise('bat is human-only', `the ${TOOL_NAMES.read} tool, or bat -A -pp for invisible characters`);
  if (name === 'delta') advise('delta is human-only', 'git diff --stat or git diff');
  // the anywhere rules see only unquoted text; a quoted "--watch" reaches the program all the same
  // (a quoted "--no-verify" matters to git only, where checkGit reads it)
  if (!TEXT_ARGUMENT_COMMANDS.has(name) && args.some(arg => WATCH_WORD.test(arg))) advise('watch mode never ends', 'run once');
  checkCommandWords(name, args, context.dialect);
  // PowerShell lists ('.env','x.txt', a.txt, b.txt, $f = @('.env', 'x.txt')): every item is a path to check, and a
  // native program such as git gets each item as an argument of its own
  const { bound, listItems } = boundArguments(args, argTokens, context);
  // a list is its items only (Set-Content -Path 'a.txt','b.txt' writes a.txt and b.txt, no file named a.txt,b.txt)
  const asItems = values => values.flatMap(value => listItems.get(value) || [value]);
  // the command's own arguments: not the literals of a command group after it (see withGroupArguments)
  const ownValues = bound ? bound.filter(arg => !arg.fromGroup).map(arg => arg.value) : args;
  const ownArgs = bound ? args.filter((arg, index) => !argTokens[index].fromGroup) : args;
  checkSecretArguments(name, args, argTokens, context);
  // (the pattern a ( ) lists branches by is no path of the checkout: git checkout (git branch --list 'x*'))
  const isCheckout = name === 'git' && args[gitSubcommandIndex(args)] === 'checkout';
  const gitArgs = isCheckout ? args.filter((arg, index) => !argTokens[index]?.fromGroup || !GIT_PATHSPEC.test(arg)) : args;
  if (name === 'git') checkGit(gitArgs, context, inputUnknown, prefixWords);
  if (name === 'git' && listItems.size > 0) checkGit(bound.flatMap(arg => arg.items || [arg.value]), context, inputUnknown, prefixWords);
  // fd -x git add {}: the names come from fd's output, at the end when no word has a place for them
  const execAt = name === 'fd' ? args.findIndex(arg => /^(-x|-X|--exec|--exec-batch)$/.test(arg)) : -1;
  if (execAt >= 0 && commandName(args[execAt + 1] || '') === 'git') {
    const words = args.slice(execAt + 2);
    checkGit(words, context, true);
    refuseListedCheckout((words.some(word => FD_PLACEHOLDER.test(word)) ? words : [...words, '{}'])
      .map(value => ({ value, listed: FD_PLACEHOLDER.test(value) })), context);
  }
  if (name === 'gh') checkGhCheckout(args);
  if (container === null && stopsProcessByName(name, args, context.dialect)) stopByNameBlocked();
  if (stopsPortHolder(name, args)) stopByPortBlocked();
  if (['fd', 'rg', 'ast-grep', 'sg'].includes(name)) checkSearchRoots(name, args, context);
  if (isWatchRun(name, args)) advise('watch mode never ends', 'run once');
  // (dotnet run reads its project: the folder the last cd went to)
  const projectFolder = name === 'dotnet' ? secretDirectories(context).at(-1) : null;
  if (isDevServer(name, args, projectFolder)) stop(DEV_SERVER_HINT.rule, DEV_SERVER_HINT.use);
  // PowerShell's aliases sc, ac and ni are Set-Content, Add-Content and New-Item
  const writer = context.dialect === 'powershell' ? POWERSHELL_WRITE_ALIASES.get(name) || name : name;
  if (WRITE_COMMANDS.has(writer) || (writer === 'new-item' && args.some(arg => psParameterPrefix(arg, '-value')))) {
    // (a target a PowerShell group computes is unknown: its literals are checked by withGroupArguments' reading)
    asItems(writeCommandTargets(writer, ownValues, context.dialect)).filter(target => target !== COMPUTED_LIST_WORD)
      .map(target => resolvedRedirectTarget(argTokens.find(token => token.value === target), target, context))
      .forEach(target => checkWriteTarget(target, context));
  }
  if (PATH_ARG_COMMANDS.has(writer)) {
    const names = writer === 'new-item' ? writeCommandTargets(writer, ownValues, context.dialect) : ownValues.filter(arg => !arg.startsWith('-'));
    asItems(names).forEach(name => checkReservedName(name, context.dialect, false));
  }
  directoryOptionValues(name, ownArgs).forEach(value => checkReservedName(value, context.dialect, false));
  // Remembered, not answered yet: a later block in the same command line must still win.
  // xargs adds words of its input, and a group right after the command is an argument of it
  const asking = { dialect: context.dialect, unseenArgs: inputUnknown || context.groupAfter };
  if (!context.confirmation) context.confirmation = confirmationReason(name, ownArgs, asking);
  if (!context.confirmation && context.dialect === 'powershell' && calledMember(name, args) === 'delete') {
    context.confirmation = deleteReason('ForEach-Object Delete');
  }
  // a native program gets each list item as an argument of its own: git ('push','origin') and git push,--force ask
  // as git push does
  const ownLists = bound ? bound.filter(arg => !arg.fromGroup) : [];
  if (!context.confirmation && ownLists.some(arg => arg.items)) {
    context.confirmation = confirmationReason(name, ownLists.flatMap(arg => arg.items || [arg.value]), asking);
  }
}

// Commands whose arguments are patterns, text and names, never a command: rg bash src, gh issue create --label bash
const WORD_READERS = new Set(['rg', 'grep', 'egrep', 'fgrep', 'echo', 'printf', 'write-output', 'write-host', 'gh']);

// True when a word is a shell program, however it is wrapped (sudo bash, wsl bash, mise exec -- bash ...).
function hasShellWord(command, dialect) {
  if (!command.words.some(token => SHELL_PROGRAMS.has(commandName(token.value)))) return false;
  const words = command.words.map(token => token.value);
  return !WORD_READERS.has(commandName(words[commandStart(words, null, dialect)] || ''));
}

// source /dev/stdin, . /dev/stdin and eval "$(cat)" run what their input holds.
function runsInputAsScript(command, dialect) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  const name = commandName(words[start] || '');
  if (name === 'eval') return true;
  return (name === 'source' || name === '.') && STDIN_SCRIPT_PATHS.has(words[start + 1]);
}

// For each command, the dialect of the shell that executes what feeds it (itself or a later command of its pipeline), else false; a ( ) or
// { } group before a | feeds it as a whole ((cat <<EOF ...) | bash). `producers` from pipeProducers.
// Computed in one backward pass so the whole analysis stays linear in the command length.
function computeFeedsShell(commands, dialect, producers) {
  const feeds = new Array(commands.length).fill(false);
  // the members of one fed group share their left side: it is marked once
  const marked = new Set();
  for (let index = commands.length - 1; index >= 0; index--) {
    const command = commands[index];
    const runs = hasShellWord(command, dialect) || runsInputAsScript(command, dialect);
    if (runs) feeds[index] = readsStdinAsScript(command, dialect) || feeds[index] || 'posix';
    const producer = producers[index];
    if (!feeds[index] || !producer || marked.has(producer)) continue;
    marked.add(producer);
    for (let at = producer.start; at <= producer.end; at++) feeds[at] = feeds[index];
  }
  return feeds;
}

// eval, source and . : they run text as a script.
function isScriptRunner(command, dialect) {
  const words = command.words.map(token => token.value);
  return SCRIPT_RUNNERS.has(commandName(words[commandStart(words, null, dialect)] || ''));
}

function isNestedCommandFlag(shell, word) {
  if (shell === 'cmd' && CMD_TEXT_FLAG.exec(word)?.[1] === '') return true;
  return NESTED_COMMAND_FLAGS.has(word.toLowerCase()) || (POSIX_SHELLS.has(shell) && GROUPED_COMMAND_FLAG.test(word));
}

// pwsh/powershell take any unambiguous prefix of -Command (-c, -com, ...) and of -EncodedCommand (-e, -enc, ...), and
// its alias -ec; pwsh 7.4 and later also -CommandWithArgs (-cwa, or a prefix from -commandw on).
// -Command is followed by the command text; -EncodedCommand by base64 (UTF-16LE) that decodes to it;
// -CommandWithArgs by the command text, the words after it being its $args.
function powershellCommandFlag(word) {
  const flag = powershellSwitch(word).toLowerCase();
  if (flag.length >= 2 && '-command'.startsWith(flag)) return 'command';
  if (flag === '-ec' || (flag.length >= 2 && '-encodedcommand'.startsWith(flag))) return 'encoded';
  if (flag === '-cwa' || (flag.length >= '-commandw'.length && '-commandwithargs'.startsWith(flag))) return 'commandWithArgs';
  return null;
}

// True for a flag that is followed by PowerShell command text: -Command or -CommandWithArgs.
function isPowershellTextFlag(word) {
  const flag = powershellCommandFlag(word);
  return flag === 'command' || flag === 'commandWithArgs';
}

// powershell /c, pwsh /Command and powershell <en dash>c: powershell.exe and pwsh read a leading / or Unicode dash
// of an argument as the - of a parameter.
const POWERSHELL_SWITCH_START = new RegExp(`^(?:/|${POWERSHELL_DASH.source}).`);

function powershellSwitch(word) {
  return POWERSHELL_SWITCH_START.test(word) ? `-${word.slice(1)}` : word;
}

// Decodes a -EncodedCommand base64 (UTF-16LE) argument and analyses it as PowerShell.
function analyzeEncodedCommand(word, context, depth) {
  const decoded = Buffer.from(word, 'base64').toString('utf16le');
  if (decoded) analyzeText(decoded, context, depth + 1, 'powershell');
}

// pwsh -EncodedCommand <word>: literal base64 is decoded and checked; a value the hook cannot read (a variable,
// "$(cat f)", a ( ) or $( ) right after the flag, text that is no base64) is refused.
function analyzeEncodedWord(command, words, wordIndex, form, context, depth) {
  const token = command.words[wordIndex];
  if (!token) {
    if (GROUP_OPENERS.has(command.after) && !command.afterResolved) stopComputedText(form);
    return;
  }
  const isBase64 = BASE64_TEXT.test(token.value) && token.value.length % BASE64_GROUP_LENGTH === 0;
  if (token.unresolved || !isBase64) stopComputedText(form);
  analyzeEncodedCommand(words[wordIndex], context, depth);
}

function shellDialect(shell) {
  if (shell === 'cmd') return 'cmd';
  if (shell === 'pwsh' || shell === 'powershell') return 'powershell';
  return 'posix';
}

// bash -c '...', bash -lc '...', cmd /c ..., pwsh -Command ..., "$SHELL" -c ... : the rest after a shell word and
// its flag is a command of its own, in that shell's syntax. A variable as the command word is taken for a POSIX shell.
function analyzeNestedShell(command, words, context, depth) {
  const outerContainer = container;
  container = containerOf(words, context.dialect) || container;
  try {
    analyzeNestedShellText(command, words, context, depth);
  } finally {
    container = outerContainer;
  }
}

// What docker, podman or kubectl exec and run hand a shell runs in a container, which has its own tools, files and processes:
// { mounted } tells that the command gives it a folder of this PC. null for any other command.
let container = null;
function containerOf(words, dialect) {
  const start = commandStart(words, null, dialect);
  const name = commandName(words[start] || '');
  if (name === 'ssh' || !REMOTE_RUNNERS.has(name)) return null;
  return { mounted: words.some(word => /^(?:-[a-zA-Z]*v|--volume|--mount)/.test(word)) };
}

// A refusal that names another tool of this PC (rg for grep)
function adviseTool(rule, replacement) {
  if (container === null) advise(rule, replacement);
}

function analyzeNestedShellText(command, words, context, depth) {
  const nested = nestedShellCommand(words, context.dialect);
  if (!nested) return;
  // cmd /c "bash -c 'git push'": cmd splits the text at its blanks, but bash gets the line whole and reads its ' '
  const shellAt = context.dialect === 'cmd' ? words.findIndex(word => POSIX_SHELLS.has(commandName(word))) : -1;
  const lineEnd = command.words.at(-1).end;
  if (shellAt >= 0 && command.words[shellAt].start >= 0 && words.some(word => word.includes("'"))) {
    withOwnKnownValues(context, () => analyzeText(context.text.slice(command.words[shellAt].start, lineEnd), context, depth + 1, 'posix'));
  }
  const form = nested.bare ? nested.shell : `${nested.shell} ${words[nested.flagIndex]}`;
  if (nested.encoded) {
    analyzeEncodedWord(command, words, nested.commandIndex, form, context, depth);
    return;
  }
  // bash -c "$x" and pwsh -Command $x run text from a variable or a command: the command text word for a POSIX shell
  // (the words after it are its $0, $1, ...) and for pwsh -CommandWithArgs, every word after the flag for PowerShell
  const singleWord = POSIX_SHELLS.has(nested.shell) || nested.withArgs;
  const textTokens = singleWord ? command.words.slice(nested.commandIndex, nested.commandIndex + 1)
    : command.words.slice(nested.commandIndex);
  const afterFlag = nested.commandIndex >= words.length && command.after === '$(' && !command.afterResolved;
  // cat x | xargs sh -c, xargs pwsh -c echo: xargs adds the words it reads, which become the text (or join it)
  const inputIsText = command.xargsInputUnknown && (!singleWord || nested.commandIndex >= words.length);
  if (textTokens.some(token => token.tooManyLoopValues)) stopTooManyLoopValues(form);
  if (textTokens.some(token => token.unresolved) || afterFlag || inputIsText) stopComputedText(form);
  if (nested.commandIndex < words.length) {
    const tokens = command.words.slice(nested.commandIndex);
    // cmd /cgit push: the text glued to /c starts the command
    if (nested.glued !== undefined) tokens[0] = { value: nested.glued };
    const texts = wordTextVariants(tokens);
    if (texts === null) stopTooManyLoopValues(form);
    // cmd /s /c "<whole line>" (and cmd /c with more than one quoted part) drops the first and the last quote
    if (nested.shell === 'cmd') texts.push(...texts.filter(text => CMD_QUOTED_LINE.test(text)).map(text => text.replace(CMD_QUOTED_LINE, '$1$2')));
    // the nested shell is a process of its own: what its text sets ends with it
    texts.forEach(text => withOwnKnownValues(context, () => analyzeText(text, context, depth + 1, shellDialect(nested.shell))));
    analyzeWrittenNestedShell(command, texts[0], context, depth);
  }
}

// git submodule foreach git stash, git rebase -x 'git push' main: what git runs itself gets the checks of a command of its
// own, a shell text those of sh -c '<text>'. True when the words after git's were read as a command.
function analyzeGitInnerCommands(command, start, context, depth) {
  const goesOn = Boolean((command.lastGroup && !command.afterResolved) || command.xargsInputUnknown)
    || (context.dialect === 'powershell' && GROUP_OPENERS.has(command.after));
  const inner = gitInnerCommands(command.words.slice(start + 1), goesOn);
  if (inner.length === 0) return false;
  if (depth > MAX_NESTING) stop(`the command nests more than ${MAX_NESTING} levels deep to check`, 'run the inner command directly');
  const written = writtenCommandWords(command, 'git', context.dialect);
  const writtenInner = written ? gitInnerCommands(written.slice(1), goesOn) : [];
  const shell = ['sh', '-c'].map(value => ({ type: 'word', value, quoted: false, expansions: [], refs: [], braces: false }));
  const cause = blockCause;
  const { inSubmodules } = context;
  context.inSubmodules = inSubmodules || inner.some(entry => entry.inSubmodules);
  inner.forEach(({ words, isText }, at) => {
    const asCommand = tokens => (isText ? [...shell, ...tokens] : tokens);
    const reading = { ...command, words: asCommand(words), writtenWords: writtenInner[at] && asCommand(writtenInner[at].words),
      redirectTargets: [], redirectTokens: [], inputs: [], inputTokens: [], heredocs: [], hereStrings: [] };
    blockCause = `${cause ? `${cause}: ` : ''}a command git runs itself`;
    if (isText) analyzeNestedShell(reading, reading.words.map(token => token.value), context, depth);
    else analyzeCommand(reading, false, context, depth + 1);
    blockCause = cause;
  });
  context.inSubmodules = inSubmodules;
  return inner.some(({ isText }) => !isText);
}

// bash -c "git $x" read as written too (analyzeWrittenText).
function analyzeWrittenNestedShell(command, text, context, depth) {
  if (!command.writtenWords) return;
  const written = command.writtenWords;
  const nested = nestedShellCommand(written.map(token => token.value), context.dialect);
  if (!nested || nested.encoded || nested.commandIndex >= written.length) return;
  const tokens = written.slice(nested.commandIndex);
  if (nested.glued !== undefined) tokens[0] = { value: nested.glued };
  const writtenText = tokens.map(token => token.value).join(' ');
  analyzeWrittenText(writtenText, text, context, depth + 1, shellDialect(nested.shell));
}

// The texts some words may join to when a word holds a for-loop variable (for b in x y; do bash -c "echo $b"; done):
// one text per combination of the loop values; null when there are more than MAX_LOOP_VALUES.
function wordTextVariants(tokens) {
  let texts = [''];
  for (let index = 0; index < tokens.length; index++) {
    const choices = tokens[index].variants || [tokens[index].value];
    texts = texts.flatMap(text => choices.map(choice => (index === 0 ? choice : `${text} ${choice}`)));
    if (texts.length > MAX_LOOP_VALUES) return null;
  }
  return texts;
}

// The index where a shell's own options end: at its script file (bash run.sh, pwsh -File x.ps1), whose arguments are the
// script's, or behind its last word. A word the hook cannot read may be an option (bash $flags -c x).
function shellOptionsEnd(shell, words, shellIndex) {
  const posix = POSIX_SHELLS.has(shell);
  for (let index = shellIndex + 1; index < words.length; index++) {
    const word = posix ? words[index] : powershellSwitch(words[index]);
    if (word.startsWith('$')) continue;
    if (!/^[-+]/.test(word) || (!posix && psParameterPrefix(word, WINDOWS_POWERSHELL_FILE_PARAM))) return index;
    const takesValue = posix ? POSIX_SHELL_VALUE_OPTION.test(word)
      : !word.includes(':') && PWSH_VALUE_PARAMS.some(param => psParameterPrefix(word, param));
    if (takesValue) index++;
  }
  return words.length;
}

// The first shell word with a command flag: { shell, commandIndex (the first word of its command text), encoded },
// or null.
function nestedShellCommand(words, dialect) {
  const start = commandStart(words, null, dialect);
  if (WORD_READERS.has(commandName(words[start] || ''))) return null;
  for (let shellIndex = 0; shellIndex < words.length; shellIndex++) {
    // "$SHELL" -c: a variable as the command is taken for a POSIX shell in bash only ($targets -contains $x in
    // PowerShell is a comparison)
    const variableShell = dialect === 'posix' && shellIndex === start && VARIABLE_WORD.test(words[shellIndex]);
    const shell = variableShell ? 'sh' : commandName(words[shellIndex]);
    if (!SHELL_PROGRAMS.has(shell)) continue;
    const isPowershell = shell === 'pwsh' || shell === 'powershell';
    // only as the command itself: rg -n powershell docs names the word
    const runsBare = shell === 'powershell' && shellIndex === start;
    const bareIndex = runsBare ? windowsPowershellCommandIndex(words.slice(shellIndex + 1)) : -1;
    // (only of the command itself: in docker run --entrypoint bash image -c x the word between is no script)
    const optionsEnd = shellIndex === start && shell !== 'cmd' && shell !== 'wsl' && !variableShell && bareIndex < 0
      ? shellOptionsEnd(shell, words, shellIndex) : words.length;
    for (let index = shellIndex + 1; index < optionsEnd; index++) {
      if (bareIndex >= 0 && index === shellIndex + 1 + bareIndex) {
        return { shell, commandIndex: index, flagIndex: shellIndex, encoded: false, bare: true };
      }
      const powershellFlag = isPowershell ? powershellCommandFlag(words[index]) : null;
      if (powershellFlag === 'encoded') return { shell, commandIndex: index + 1, flagIndex: index, encoded: true };
      if (powershellFlag === 'commandWithArgs') {
        return { shell, commandIndex: index + 1, flagIndex: index, encoded: false, withArgs: true };
      }
      if (powershellFlag === 'command' || isNestedCommandFlag(shell, words[index])) {
        // bash -c -- 'git stash': a -- ends the options, so the command is the word after it, not the -- itself.
        // bash -c -x 'git stash': a POSIX shell reads options after -c too, up to the first word that is none.
        const commandIndex = POSIX_SHELLS.has(shell) ? posixCommandTextIndex(words, index + 1)
          : words[index + 1] === '--' ? index + 2 : index + 1;
        return { shell, commandIndex, flagIndex: index, encoded: false };
      }
      // cmd /cgit push and cmd /c"git push": cmd reads the text glued to /c (or /k) as the start of the command
      const glued = shell === 'cmd' ? CMD_TEXT_FLAG.exec(words[index]) : null;
      if (glued) return { shell, commandIndex: index, flagIndex: index, encoded: false, glued: glued[1] };
    }
  }
  return null;
}

// The index of a POSIX shell's command text from `index` (the word after its -c): past the options bash still reads
// there (-x, +e, -o pipefail), up to the first word that is none; a - or -- ends them.
function posixCommandTextIndex(words, index) {
  let cursor = index;
  while (cursor < words.length && /^[-+]/.test(words[cursor])) {
    const option = words[cursor];
    cursor++;
    if (option === '-' || option === '--') break;
    if (POSIX_SHELL_VALUE_OPTION.test(option)) cursor++;
  }
  return cursor;
}

// How a POSIX shell's arguments (after its name) give it a script: { commandFlag: a -c flag runs a text,
// readsStdin: -s reads standard input, operand: the index of the script file word, -1 for none }.
// bash -o pipefail x.sh: the value of -o, -O, --rcfile and --init-file is no script; a - or -- ends the options.
function posixShellScript(shell, args) {
  let readsStdin = false;
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (arg === '-' || arg === '--') return { commandFlag: false, readsStdin, operand: index + 1 < args.length ? index + 1 : -1 };
    if (!/^[-+]/.test(arg)) return { commandFlag: false, readsStdin, operand: index };
    if (isNestedCommandFlag(shell, arg)) return { commandFlag: true, readsStdin, operand: -1 };
    if (GROUPED_STDIN_FLAG.test(arg)) readsStdin = true;
    if (POSIX_SHELL_VALUE_OPTION.test(arg)) index++;
  }
  return { commandFlag: false, readsStdin, operand: -1 };
}

// powershell -NoProfile git push: the index of the first bare word of powershell.exe's arguments, which 5.1 runs as
// its command text; -1 when a -Command, -EncodedCommand, -File or - (standard input) comes first, or none is bare.
function windowsPowershellCommandIndex(args) {
  for (let index = 0; index < args.length; index++) {
    const arg = powershellSwitch(args[index]);
    if (!arg.startsWith('-')) return index;
    if (arg === '-' || powershellCommandFlag(arg) || psParameterPrefix(arg, WINDOWS_POWERSHELL_FILE_PARAM)) return -1;
    // -ExecutionPolicy:Bypass holds its value
    const takesValue = WINDOWS_POWERSHELL_VALUE_PARAMS.some(param => psParameterPrefix(arg, param));
    if (takesValue && !arg.includes(':')) index++;
  }
  return -1;
}

// A heredoc's text as the shell hands it on: with an unquoted delimiter \$, \` and \\ lose their backslash.
const heredocText = heredoc => (heredoc.quoted ? heredoc.body : heredoc.body.replace(/\\([$`\\])/g, '$1'));

// A heredoc body or here-string is data, unless a shell reads it or (heredoc with unquoted delimiter) it contains
// command substitutions, which the POSIX shell runs that writes it. `runsAsScript`: the dialect of the shell that reads it.
function analyzeHeredocBodies(command, runsAsScript, context, depth) {
  const readAs = (text, dialect) => analyzeText(text, context, depth + 1, dialect);
  command.heredocs.forEach(heredoc => {
    const text = heredocText(heredoc);
    const substitutes = !heredoc.quoted && /\$\(|`/.test(heredoc.body);
    if (runsAsScript) readAs(text, runsAsScript);
    if (substitutes && (runsAsScript !== 'posix' || text !== heredoc.body)) readAs(heredoc.body, 'posix');
  });
  if (runsAsScript) command.hereStrings.forEach(hereString => readAs(hereString, runsAsScript));
}

// The value names the profile folder, or a variable already set to it ($TEMP, ${TEMP}, $env:TEMP). cmd's %TEMP% is
// not followed: cmd expands it when the whole line is read, before an earlier set on that line has run.
function namesProfileFolder(value, profileVariables) {
  if (PROFILE_FOLDER.test(value)) return true;
  const reference = /^\$\{?(?:env:)?([A-Za-z_]\w*)\}?$/i.exec(value);
  return Boolean(reference) && profileVariables.has(reference[1].toUpperCase());
}

// Records in `profileVariables` whether each NAME=value assignment sets TEMP or TMP to the profile folder.
// `known` is what references in the values see: the same set for TEMP=x TMP=$TEMP (bash assigns these one by one),
// a copy from before the statement for export, whose arguments are all expanded before it runs.
function recordAssignments(assignments, profileVariables, known = profileVariables) {
  for (const word of assignments) {
    const match = VARIABLE_ASSIGNMENT.exec(word);
    if (!match) continue;
    const name = match[1].toUpperCase();
    if (!PROFILE_VARIABLES.includes(name)) continue;
    if (namesProfileFolder(match[2], known)) profileVariables.add(name);
    else profileVariables.delete(name);
  }
}

// Records which hook switches (GIT_HOOKS_SWITCH) the variables a statement sets for the programs after it turn on, and the
// index file git reads (context.gitIndexFile: GIT_INDEX_FILE=<file>, null for git's own).
function recordGitVariables(assignments, context) {
  for (const word of assignments) {
    const indexFile = /^GIT_INDEX_FILE=(.*)$/i.exec(word);
    if (indexFile) context.gitIndexFile = indexFile[1] === '' ? null : `GIT_INDEX_FILE=${indexFile[1]}`;
    const name = `${word.split('=')[0]}=`;
    context.gitHooksSwitches = new Set([...context.gitHooksSwitches].filter(earlier => !earlier.startsWith(name)));
    if (GIT_HOOKS_SWITCH.test(word)) context.gitHooksSwitches.add(word);
  }
}

// Set-Item env:HUSKY 0 and Set-Content -Path Env:HUSKY -Value 0 set a variable as $env:HUSKY = 0 does: its NAME=value.
const ITEM_VALUE_COMMANDS = new Set(['set-item', 'si', 'set-content', 'sc', 'new-item', 'ni']);

function environmentItems(args) {
  const [target, value = ''] = args.filter(arg => !arg.startsWith('-'));
  const [, name] = /^env:[\\/]?(\w+)$/i.exec(target || '') || [];
  return name ? [`${name}=${value}`] : [];
}

// A statement that sets variables for the commands after it: TEMP=x alone, export/declare TEMP=x, cmd's set TEMP=x,
// PowerShell's $env:TEMP = x.
function recordStatementAssignments(command, context) {
  const words = command.words.map(token => token.value);
  if (words.length === 0) return;
  // ($env:TEMP = $env:TMP = 'x' sets both)
  const targets = [];
  while (context.dialect === 'powershell' && words[targets.length * 2 + 1] === '=') {
    const target = POWERSHELL_ENV_TARGET.exec(words[targets.length * 2]);
    if (!target) break;
    targets.push(target[1]);
  }
  const valueTokens = command.words.slice(targets.length * 2);
  if (targets.length > 0 && valueTokens.length > 0) {
    // $env:TEMP = Join-Path $env:TEMP '<temp>\browser-profiles': the expression's text names the folder
    const value = valueTokens.map(token => writtenPathOf(token, context) ?? token.value).join(' ');
    const assignments = targets.map(target => `${target}=${value}`);
    recordAssignments(assignments, context.profileVariables);
    recordGitVariables(assignments, context);
    return;
  }
  const name = commandName(words[0]);
  if (/^\$env:/i.test(words[0])) recordGitVariables([words[0].slice('$env:'.length)], context);
  if (context.dialect === 'powershell' && ITEM_VALUE_COMMANDS.has(name)) recordGitVariables(environmentItems(words.slice(1)), context);
  if (words.every(word => VARIABLE_ASSIGNMENT.test(word))) {
    recordAssignments(words, context.profileVariables);
  } else if (EXPORT_COMMANDS.has(name) || (context.dialect === 'cmd' && name === 'set')) {
    recordAssignments(words.slice(1), context.profileVariables, new Set(context.profileVariables));
    recordGitVariables(words.slice(1), context);
  } else if (name === 'unset' && context.dialect === 'posix') {
    words.slice(1).forEach(word => context.profileVariables.delete(word.toUpperCase()));
  }
}

// A browser test run needs TEMP and TMP set to the profile folder: by an earlier statement of the command line, or
// by NAME=value words before the command (TEMP=x TMP=y npx playwright test, env TEMP=x ..., heavy.mjs after them).
function checkBrowserProfile(prefixWords, context) {
  const profileVariables = new Set(context.profileVariables);
  recordAssignments(prefixWords, profileVariables);
  if (!PROFILE_VARIABLES.every(name => profileVariables.has(name))) {
    const assignment = context.dialect === 'powershell' ? "; first: $env:TEMP = '<temp>\\browser-profiles'; $env:TMP = $env:TEMP" : '';
    advise('browser run without the profile folder', `run with TEMP and TMP set to <temp>/browser-profiles${assignment}`);
  }
}

// The context the text a command runs sees: its NAME=value prefix words set for that text only.
function withPrefixAssignments(prefixWords, context) {
  if (prefixWords.length === 0) return context;
  const profileVariables = new Set(context.profileVariables);
  recordAssignments(prefixWords, profileVariables);
  const inner = { ...context, profileVariables };
  recordGitVariables(prefixWords, inner);
  return inner;
}

function isCmdNullDevice(target, dialect) {
  return dialect === 'cmd' && target.toLowerCase() === CMD_NULL_DEVICE;
}

// The pattern indexes of an rg or grep argument list: the first positional, or each -e/--regexp value (alone, glued,
// or ending a short-flag group: -ne x). With -f/--file (the patterns come from a file, which is checked as a path) or
// rg --files there is no pattern word.
function searchPatternIndexes(name, args) {
  const program = name === 'rg' ? 'rg' : 'grep';
  const letters = SEARCH_VALUE_LETTERS[program];
  const longValueFlags = program === 'rg' ? new Set([...RG_VALUE_FLAGS].filter(flag => flag.startsWith('--')))
    : GREP_LONG_VALUE_FLAGS;
  const patterns = new Set();
  const values = new Set();
  let explicitPattern = false;
  for (let index = 0; index < args.length && args[index] !== '--'; index++) {
    const arg = args[index];
    if (SEARCH_WITHOUT_PATTERN.has(arg)) {
      explicitPattern = true;
    } else if (arg.startsWith('--')) {
      const [flag, glued] = arg.split(/=(.*)/s);
      if (flag === '--regexp' || flag === '--file') explicitPattern = true;
      if (flag === '--regexp' && glued !== undefined) patterns.add(index);
      if (glued !== undefined || !longValueFlags.has(flag)) continue;
      values.add(index + 1);
      if (flag === '--regexp') patterns.add(index + 1);
      index++;
    } else if (arg.startsWith('-') && arg.length > 1) {
      const position = [...arg].findIndex((letter, at) => at > 0 && letters.includes(letter));
      if (position < 0) continue;
      const letter = arg[position];
      const glued = position < arg.length - 1;
      if (letter === 'e' || letter === 'f') explicitPattern = true;
      if (letter === 'e') patterns.add(glued ? index : index + 1);
      if (glued) continue;
      values.add(index + 1);
      index++;
    }
  }
  if (explicitPattern) return patterns;
  let afterSeparator = false;
  for (let index = 0; index < args.length; index++) {
    if (!afterSeparator && args[index] === '--') {
      afterSeparator = true;
    } else if ((afterSeparator || !args[index].startsWith('-')) && !values.has(index)) {
      patterns.add(index);
      break;
    }
  }
  return patterns;
}

// The script indexes of a sed argument list: each -e/--expression value, else the first positional (-f files are
// paths and checked).
// -e's/a/b/', -ne's/a/b/p' and --expression=s/a/b/: a script glued to its flag
const SED_GLUED_SCRIPT = /^(?:-[nErsuz]*e(?=.)|--expression=)/s;
const SED_SCRIPT_FILE = /^(?:-[nErsuz]*f|--file)/;
function sedScriptIndexes(args) {
  const scripts = new Set();
  let explicitScript = false;
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    // (sed -E and -nE: extended patterns, no script follows)
    if (/^-[a-zA-Z]*e$/.test(arg) || arg === '--expression') {
      explicitScript = true;
      scripts.add(++index);
    } else if (SED_GLUED_SCRIPT.test(arg)) {
      explicitScript = true;
      scripts.add(index);
    } else if (/^-[a-z]*f$/i.test(arg) || arg === '--file') {
      explicitScript = true;
      index++;
    } else if (arg.startsWith('--file=')) {
      explicitScript = true;
    }
  }
  if (explicitScript) return scripts;
  const first = args.findIndex(arg => !arg.startsWith('-'));
  if (first >= 0) scripts.add(first);
  return scripts;
}

// The texts of those scripts, without the flag one may be glued to. sed joins its -e parts with line breaks (-e '1i\' -e 'word'
// inserts "word"), up to a script file between them.
function sedScripts(args) {
  const scripts = [];
  let previous = args.length;
  for (const index of sedScriptIndexes(args)) {
    if (args[index] === undefined) continue;
    const text = args[index].replace(SED_GLUED_SCRIPT, '');
    const startsAnew = previous > index || args.slice(previous + 1, index).some(arg => SED_SCRIPT_FILE.test(arg));
    if (startsAnew) scripts.push(text);
    else scripts.push(`${scripts.pop()}\n${text}`);
    previous = index;
  }
  return scripts;
}

const CONTENT_PATH_PARAMS = ['-path', '-literalpath', '-pspath'];
// The argument indexes of the text Set-Content and Add-Content write (-Value, or their second positional, the first with
// -Path) and Out-File writes (-InputObject): text, never a path. With the words' tokens, all the words of a list ('a', 'b').
function contentValueIndexes(name, args, tokens) {
  const valueParam = CONTENT_VALUE_PARAMS.get(name);
  // (-v alone could be -Verbose)
  const isValueParam = arg => arg.length >= 3 && psParameterPrefix(arg, valueParam);
  const takesPositional = valueParam === '-value' && !args.some(isValueParam);
  let positionalCount = args.some(arg => CONTENT_PATH_PARAMS.some(param => psParameterPrefix(arg, param))) ? 1 : 0;
  const indexes = new Set();
  // what the parameter before a word takes: 'text' for -Value, 'other', or null
  let taken = null;
  let start = 0;
  for (const count of tokens ? commaRuns(tokens).map(run => run.count) : args.map(() => 1)) {
    const arg = args[start];
    const isParameter = taken === null && arg.startsWith('-') && arg.length > 1;
    if (taken === null && !isParameter) positionalCount++;
    // -Value:text holds its value, -Value text has it in the next word
    const glued = isParameter && arg.includes(':');
    const isText = isParameter ? glued && isValueParam(arg) : taken === 'text' || (taken === null && positionalCount === 2 && takesPositional);
    for (let index = start; isText && index < start + count; index++) indexes.add(index);
    const takesNext = isParameter && !glued && !CONTENT_SWITCHES.some(switchName => psParameterPrefix(arg, switchName));
    taken = takesNext ? (isValueParam(arg) ? 'text' : 'other') : null;
    start += count;
  }
  return indexes;
}

// The words of a command that a program only searches for or stores as a message (rg "x.kill(", git commit -m "..."): what they
// say is never run. Not what echo and printf print, which a later command may run.
function quotedTextTokens(command, dialect) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  const name = commandName(words[start] || '');
  if (SHELL_TEXT_PRODUCERS.has(name)) return new Set();
  const argTokens = command.words.slice(start + 1);
  return new Set([...textOnlyIndexes(name, words.slice(start + 1), argTokens, dialect)].map(index => argTokens[index]));
}

// True when the command is a lone string or here-string piped into Set-Content, Add-Content or Out-File, which write
// it as content ('text' | Set-Content x.md); Get-Content would take it as a path.
function feedsContentWriter(command, dialect) {
  if (dialect !== 'powershell' || command.words.length !== 1 || !command.words[0].quoted) return false;
  if (command.after !== '|' || !command.next) return false;
  const nextWords = command.next.words.map(token => token.value);
  return CONTENT_VALUE_PARAMS.has(commandName(nextWords[commandStart(nextWords, null, dialect)] || ''));
}

// The argument indexes a program reads as text, never as a path: everything echo and printf print (but an unquoted
// glob, which bash expands into the folder's names: echo ~/.x/*), a search pattern, a sed script, and the values of the
// TEXT_VALUE_FLAGS (git messages and searches, gh titles and bodies, ast-grep patterns).
function textOnlyIndexes(name, args, tokens, dialect) {
  if (SHELL_TEXT_PRODUCERS.has(name)) {
    const expands = index => dialect === 'posix' && !tokens[index].quoted && /[*?[]/.test(args[index]);
    return new Set([...args.keys()].filter(index => !expands(index)));
  }
  if (SEARCH_COMMANDS.has(name)) return searchPatternIndexes(name, args);
  if (name === 'sed') return sedScriptIndexes(args);
  if (CONTENT_VALUE_PARAMS.has(name)) return contentValueIndexes(name, args, tokens);
  const gitGrepPatterns = gitGrepPatternIndexes(name, args);
  if (gitGrepPatterns) return gitGrepPatterns;
  const indexes = new Set();
  const flags = TEXT_VALUE_FLAGS.get(name);
  if (!flags) return indexes;
  args.forEach((arg, index) => {
    if (flags.separate.has(arg) || (flags.group && flags.group.test(arg))) indexes.add(index + 1);
    else if (flags.glued.test(arg)) indexes.add(index);
  });
  return indexes;
}

// The word indexes the analyzer reads again as a script of their own (bash -c '<text>', eval, Invoke-Expression,
// heavy.mjs -- '<text>'): their commands are checked there, word by word, so their text is not checked here as one
// word (a pattern inside bash -c 'rg -n "~/.x" src' stays a pattern).
function nestedScriptIndexes(words, start, wrapped, dialect) {
  const indexes = new Set();
  const name = start < words.length ? commandName(words[start]) : null;
  if (name === 'eval' || INVOKE_EXPRESSION_COMMANDS.has(name)) {
    for (let index = start + 1; index < words.length; index++) indexes.add(index);
  }
  if (wrapped.text !== null && words[start] === wrapped.text) indexes.add(start);
  const nested = name ? nestedShellCommand(words, dialect) : null;
  if (nested && !nested.encoded) {
    for (let index = nested.commandIndex; index < words.length; index++) indexes.add(index);
  }
  return indexes;
}

// The folders a command's relative words are resolved against: the working directories the command line may be in,
// plus a -C <dir> of git, tar (any spelling: -Cdir, --directory dir) and make.
function commandDirectories(name, args, context) {
  const directories = [...context.pathDirectories];
  if (!DIRECTORY_FLAG_COMMANDS.has(name)) return directories;
  const { roles } = name === 'tar' ? tarRoles(args) : { roles: new Map() };
  args.forEach((arg, index) => {
    const tarFolder = roles.get(index) === 'directory' ? arg.replace(/^(?:--directory=|-[^-C]*C)/, '') : undefined;
    const value = arg === '-C' ? args[index + 1] : tarFolder ?? (/^--directory=(.+)$/.exec(arg) || [])[1];
    const directory = value === undefined ? null : foreign.directoryOf(value, context.pathDirectories);
    if (directory) directories.push(directory);
  });
  return directories;
}

// Join-Path's folder and child names as one path (Join-Path $HOME .x/y -> $HOME/.x/y); null for any other command.
function joinPathText(name, args) {
  if (name !== 'join-path') return null;
  // positional names and the values of -Path, -ChildPath and -AdditionalChildPath, in order
  const parts = args.filter(arg => !arg.startsWith('-'));
  return parts.length > 1 ? parts.join('/') : null;
}

// A path PowerShell builds with + reaches the checks split at its ( and ): ([IO.Path]::GetTempPath() + 'x\y') is three
// commands. The checked words of commands linked by ( or ) are put back together, once with the quotes of quoted
// words restored (GetTempPath() + 'x') and once without them (GetFolderPath('UserProfile') loses its inner quotes);
// both texts are returned once a lone + is among them, or a word ending in a comma after an opening ( (the arguments
// of [IO.Path]::Combine; a plain list such as Get-ChildItem $HOME, .x stays separate words), none before.
function concatenatedTexts(command, isChecked, context) {
  // ($h + '/.x') with $h = $HOME: a variable that starts a ( ) stays as written, so its known value is put in here
  const homeVariable = token => {
    const variable = !token.quoted && /^\$([A-Za-z_]\w*)$/.exec(token.value);
    return Boolean(variable) && variableValue(variable[1], context, 'powershell').value === '~';
  };
  const tokens = command.words.filter((token, index) => isChecked(index))
    .map(token => (context.dialect === 'powershell' && homeVariable(token) ? { ...token, value: '~' } : token));
  const previous = GROUP_LINKS.has(command.before) ? context.concatenation : null;
  const link = previous ? command.before : '';
  const current = {
    quoted: (previous ? previous.quoted : '') + link
      // (Resolve-Path ~).Path + '\.x' joins the home folder (the lexer's unquoted ~) to the quoted text
      + tokens.map(token => (token.value === '~' && !token.quoted ? '$HOME' : token.quoted ? `'${token.value}'` : token.value))
        .join(' '),
    plain: (previous ? previous.plain : '') + link + tokens.map(token => token.value).join(' '),
    plus: Boolean(previous && previous.plus) || tokens.some(token => token.value === '+' || (previous && token.value.endsWith(','))),
  };
  const continues = GROUP_LINKS.has(command.after) && current.quoted.length <= MAX_CONCATENATION;
  context.concatenation = continues ? current : null;
  // chain: the words of the expression so far, its outer command first (checkInstalledGuards)
  return { texts: current.plus ? [current.quoted, current.plain] : [], chain: current.plain, chained: Boolean(previous) };
}

// How the globs of the command line treat names that start with a dot: bash hides them until shopt -s dotglob.
const globOptions = context => ({ dotNamesHidden: context.dialect === 'posix' && !/\bdotglob\b/.test(context.raw) });

function foreignRootOfCandidate(candidate, directories, options) {
  return foreign.foreignRootIn(candidate) || foreign.foreignRootOfWord(candidate, directories, options);
}

// `found`: the root the text names, when the caller has it (a device path is no client's folder).
function refuseForeign(text, found = null) {
  const shown = text.length > FOREIGN_WORD_SHOWN ? `${text.slice(0, FOREIGN_WORD_SHOWN)}...` : text;
  if (found === foreign.DEVICE_ENTRY) stop(`${shown} holds ${found}, a name no check can compare`, 'the plain path (C:\\x)');
  stop(`${shown} belongs to another agent client`, foreign.ownCopyHint());
}

// What the path checks look at in a command: every redirect, input and word (code strings included), except the
// text-only arguments and the words read again as a script, the texts its words join to, and the code a heredoc or
// here-string or a pipe feeds to an interpreter; and the working directories a relative word is resolved against.
function pathScope(command, words, start, wrapped, context) {
  const name = start < words.length ? commandName(words[start]) : null;
  const args = words.slice(start + 1);
  // what echo prints into a $( ) or <( ) becomes a word of the outer command (cat $(echo ~/.x)/y), and what it prints
  // into a pipe the next command may read as paths (echo ~/.x | xargs cat): a path again
  const feedsWord = SUBSTITUTION_OPENERS.has(command.before) || command.after === '|' || command.after === '|&';
  const textOnly = name && !(feedsWord && SHELL_TEXT_PRODUCERS.has(name))
    ? textOnlyIndexes(name, args, command.words.slice(start + 1), context.dialect) : new Set();
  // 'text' | Set-Content x.md: the lone string (at index -1, the command word) is content
  if (start === 0 && feedsContentWriter(command, context.dialect)) textOnly.add(-1);
  const nested = nestedScriptIndexes(words, start, wrapped, context.dialect);
  const isChecked = index => !textOnly.has(index - start - 1) && !nested.has(index);
  const checkedWords = words.filter((word, index) => isChecked(index));
  const directories = commandDirectories(name, args, context);
  const joinedPath = joinPathText(name, args);
  // a PowerShell list word (a.txt,~/.x/y) names each of its items
  const listedItems = context.dialect === 'powershell'
    ? command.words.filter((token, index) => isChecked(index)).flatMap(token => listItemsOf(token) || []).filter(Boolean) : [];
  const candidates = [...command.redirectTargets, ...inputFilesOf(command, context), ...checkedWords, ...listedItems, ...(joinedPath ? [joinedPath] : [])];
  const options = globOptions(context);
  const concatenation = concatenatedTexts(command, isChecked, context);
  const codes = runsCode(name) ? codeOnInput(command) : [];
  // the words whose {a,b} bash expands: the lexer marks them (braces)
  const expanding = new Set([...command.words, ...command.redirectTokens, ...command.inputTokens].filter(token => token.braces).map(token => token.value));
  const optionsOf = candidate => ({ ...options, literalBraces: !expanding.has(candidate) });
  return { name, args, words, start, isChecked, directories, options, optionsOf, candidates, joinedPath, concatenation, codes };
}

// Another client's folders (client.json foreignRoots) are neither read nor written: everything in the command's
// pathScope is checked as text and as a path.
function checkForeignRoots(scope, context) {
  const { directories, candidates, concatenation, codes } = scope;
  for (const candidate of candidates) {
    stopWhenOutOfTime();
    const options = scope.optionsOf(candidate);
    const found = foreignRootOfCandidate(candidate, directories, options);
    if (found === foreign.TOO_MANY_ALTERNATIVES) {
      const sample = foreign.numberRangeSample(candidate);
      const sampleFound = sample === candidate ? found : foreignRootOfCandidate(sample, directories, options);
      if (sampleFound === foreign.TOO_MANY_ALTERNATIVES) stopTooManyAlternatives();
      if (sampleFound) refuseForeign(candidate);
      continue;
    }
    if (found) refuseForeign(candidate, found);
  }
  for (const concatenated of concatenation.texts) {
    const found = foreign.foreignRootIn(concatenated);
    if (found) refuseForeign(concatenated, found);
  }
  for (const code of codes) {
    const found = foreign.foreignRootIn(code);
    if (found) refuseForeign(code, found);
  }
  const relativePath = relativePathInCode(scope, { ...context, candidateDirectories: [] }, foreign.foreignRootOfWord, false);
  if (relativePath) refuseForeign(relativePath);
}

// --- The installed guards (<config dir>/hooks/, client.json guardFiles, the config dir itself) ---
// install.ps1 builds them from the set-up repo; a command that writes, moves, deletes or links one would turn a guard
// off (a deleted hook script is a non-blocking error to the client, so every later command runs unchecked). Reading
// them stays allowed.
const GUARD_HINT = 'ask me (install.ps1 rebuilds it from the set-up repo)';
const PIPE_LINKS = new Set(['|', '|&']);
// Commands that only read what they name and print text, not names (a guard may be their argument, their output may
// go down a pipe), and cd, which only enters a folder.
const GUARD_CONTENT_READERS = new Set(['cat', 'head', 'tail', 'less', 'more', 'bat', 'type', 'get-content', 'gc', 'rg', 'grep',
  'egrep', 'fgrep', 'diff', 'cmp', 'wc', 'sha256sum', 'sha1sum', 'md5sum', 'cksum', 'od', 'xxd', 'hexdump', 'strings',
  'jq', 'yq', 'sed', 'sort', 'uniq', 'cut', 'tr', 'nl', 'tac', 'select-string', 'sls', 'get-filehash', 'test-path', 'compare-object', 'tokei', 'test', '[',
  'cd', 'chdir', 'set-location', 'sl', 'pushd', 'push-location', 'measure-object', 'select-object', 'where-object',
  'sort-object', 'format-list', 'format-table', 'convertfrom-json', 'out-string', '[[', 'awk', 'gawk', 'base64', 'column', 'comm', 'select', 'where', '?',
  'measure', 'fl', 'ft', 'fw', 'format-wide', 'format-custom', 'group-object', 'group', 'convertto-json', 'out-host', 'oh', 'out-null']);
// Commands that print the names (or paths) of what they name: harmless alone, but a pipe, a $( ) or a variable may
// hand those names to a command that deletes them.
const GUARD_NAME_PRINTERS = new Set([...NAME_PRINTERS, ...SHELL_TEXT_PRODUCERS]);
// The flags with which a reader or name printer writes after all: sed -i, yq -i, sort -o, find -delete/-exec, fd -x,
// rg --pre (runs a program on each file), git diff/log/show --output, less -o/-O and --log-file.
const GUARD_WRITE_FLAGS = new Map([
  ['sed', /^(?:-[a-zA-Z]*i|--in-place)/],
  ['yq', /^(?:-[a-zA-Z]*i|--inplace)/],
  ['sort', /^(?:-[a-zA-Z]*o|--output)/],
  // -i, not the i in a value glued to its letter (-Mstrict, -Ilib, -e'print'), and the modules whose calls write files
  ['perl', /^-(?:[^\W\d_eimxCDEFIMV]*i|[mM](?:File::(?:Copy|Path|Slurp)|Tie::File|Archive::))/],
  ['find', /^-(?:delete|exec|execdir|ok|okdir|fprint0?|fprintf|fls)$/],
  ['fd', /^(?:-[a-zA-Z]*[xX]|--exec|--exec-batch)/],
  ['rg', /^--pre(?:=|$)/],
  ['git', /^--output(?:=|$)/],
  // awk -i inplace (what its program writes is checkAwkPrograms'), macOS base64 -o
  ['awk', /^(?:-i|--include)/],
  ['gawk', /^(?:-i|--include)/],
  ['base64', /^(?:-o|--output)/],
  ['less', /^(?:-[a-zA-Z]*[oO]|--log-file|--LOG-FILE)/],
]);
// xxd options that take the next word as their value: the second word left is the file xxd writes.
const XXD_VALUE_FLAGS = new Set(['-c', '-cols', '-g', '-groupsize', '-l', '-len', '-n', '-name', '-o', '-offset', '-s', '-seek']);
// A call on a PowerShell item that deletes, moves or writes it: $_.Delete(), $_.MoveTo('x'), $_.OpenWrite().
const ITEM_WRITE_METHOD = /\.(?:delete|moveto|copyto|replace|encrypt|decrypt|create\w*|open\w*|appendtext|setaccesscontrol)\s*\(/i;
// $_ and $PSItem: the pipeline item a script block gets
const PIPELINE_ITEM = /\$(?:_|psitem)(?![\w])/i;
// The first word of a PowerShell expression rather than a command: a variable, a group, a cast, an operator, a string
// or a number ($_.Length -gt 10, -not $_.PSIsContainer, [IO.File]::Exists($_)).
const EXPRESSION_START = /^[-$([!'"\d@]/;
const GIT_READ_SUBCOMMANDS = new Set(['diff', 'show', 'log', 'status', 'blame', 'ls-files', 'ls-tree', 'cat-file', 'grep',
  'rev-parse', 'shortlog', 'describe']);
const POWERSHELL_COPY_COMMANDS = new Set(['copy-item', 'copy', 'cpi']);
// The PowerShell flags whose value is code or an encoded command.
const POWERSHELL_CODE_FLAGS = new Set(['-c', '-e', '-E']);
// The PowerShell parameters whose value is the script file, and those that take another value.
const POWERSHELL_FILE_FLAG = /^-f(?:ile)?$/i;
const POWERSHELL_VALUE_FLAGS = /^-(?:executionpolicy|ep|ex|workingdirectory|wd|outputformat|of|inputformat|if|windowstyle|w|configurationname|settingsfile)$/i;
// The arguments of a call in code, texts and up to four levels of calls among them (open(os.path.join(dir(x), 'a'), ...)),
// and the text of a mode that writes, whole ('w', 'rb+', 'wt'), so a path before or in its place is none.
const CODE_ARGUMENT = String.raw`[^()'"]|'[^'\n]*'|"[^"\n]*"`;
const CODE_ARGUMENTS = [1, 2, 3, 4].reduce(inner => String.raw`${CODE_ARGUMENT}|\((?:${inner})*\)`, CODE_ARGUMENT);
const CODE_ONE_ARGUMENT = String.raw`(?:[^()'",]|'[^'\n]*'|"[^"\n]*"|\((?:${CODE_ARGUMENTS})*\))*`;
const CODE_WRITE_MODE_TEXT = String.raw`(?:mode\s*=\s*)?['"][rbst]*[wax+][rwaxbst+]{0,3}['":]`;
// Code that writes, moves, deletes or links a file, or runs another program: code naming a guard and holding one of
// these is refused (node -e "fs.writeFileSync(...)", python -c "open(..., 'w')", [IO.File]::WriteAllText(...)).
const WRITE_CODE = new RegExp([
  // the calls of fs under another name: const { rm } = require('fs/promises'), fsp.cp(...), f.rename(...)
  String.raw`^(?=[^]*\bpromises\b)[^]*\b(?:rm|rmdir|unlink|rename|copyFile|cp|symlink|link|truncate)\s*\(`,
  String.raw`^(?=[^]*['"\x60](?:node:)?fs['"\x60])[^]*\b(?:rm|rmdir|unlink|rename|copyFile|cp|symlink)\s*\(`,
  String.raw`\b(?:write|append)File(?:Sync)?\b`, String.raw`\bcreateWriteStream\b`, String.raw`\bfile_put_contents\b`,
  String.raw`\b(?:rm|rmdir|unlink|rename|copyFile|cp|symlink|link|truncate|ftruncate|open|write|writev|chmod)Sync\b`,
  String.raw`\bfs(?:\.promises)?\.(?:rm|rmdir|unlink|rename|copyFile|cp|symlink|link|truncate|open|write|writev)\b`,
  // perl's open($f, '<', <path>) reads, open my $f, '>', <path> writes
  String.raw`\bopen\s[^()'"\n]{0,80},\s*['"](?:\+<|\+?>|\|)`,
  String.raw`\b(?:f?open)\s*\((?![^()]*,\s*['"]<)[^()]*,\s*(?:mode\s*=\s*)?['"][^'"]*[wax+>]`, String.raw`\bopen\s*\([^)]*['"]\+?[>|]`,
  String.raw`\b(?:f?open)\s*\((?:${CODE_ARGUMENTS})*,\s*${CODE_WRITE_MODE_TEXT}`, String.raw`\.open\s*\(\s*${CODE_WRITE_MODE_TEXT}`,
  String.raw`\.(?:write_text|write_bytes|unlink|rename|rmdir|touch|symlink_to|hardlink_to|extract|extractall)\s*\(`,
  // Path.replace(target) moves a file, 'text'.replace(a, b) does not
  String.raw`\.replace\s*\(${CODE_ONE_ARGUMENT}\)`,
  // the calls of perl and php, and of python's from shutil import rmtree
  String.raw`(?<![\w.])(?:rename|rmdir|rmtree|symlink)(?:\s*\(|\s+['"$])`,
  String.raw`\bos\.(?:remove|unlink|rename|replace|rmdir|removedirs|symlink|link|truncate)\b`, String.raw`\bshutil\.`,
  String.raw`\bFile(?:Utils)?\.(?:write|delete|unlink|rename|symlink|link|truncate|open|rm|mv|cp)\w*`,
  String.raw`\b(?:WriteAll|AppendAll)\w*`, String.raw`\]::(?:Delete|Move|Copy|Replace|Create\w*|AppendText|Open\w*|Write\w*)\b`,
  String.raw`\b(?:Set|Add|Clear)-Content\b`, String.raw`\bOut-File\b`, String.raw`\b(?:Remove|Move|Copy|Rename|New)-Item\b`,
  // (/x/.exec(text) only searches)
  String.raw`\b(?:(?<!/[a-z]*\.)exec|execSync|execFile|execFileSync|spawn|spawnSync|fork|system|popen|Popen|run|call|check_call|check_output)\s*\(`,
  // os.open(p, os.O_WRONLY), fs.openSync(p, fs.constants.O_CREAT)
  String.raw`\bO_(?:WRONLY|RDWR|CREAT|TRUNC|APPEND)\b`,
  String.raw`\bchild_process\b`, String.raw`\bsubprocess\b`, String.raw`\bunlink\b`,
].join('|'), 'i');
// The same for perl and ruby only, in forms that may be ordinary text in other code: a command run without brackets (system "rm x",
// exec @args, qx(rm x), `rm x`), the calls that change a file, the modules whose calls do, and -i switched on in the code ($^I).
const SCRIPT_WRITE_CODE = new RegExp([
  String.raw`(?<![\w.$@%&>:-])(?:system|exec)(?:\s*['"$@{]|\s+(?:q[qw]?\b|join\b|sprintf\b))`,
  String.raw`(?<![\w.$@%&>:-])qx\s*[^\w\s,;=)]`, '%x[({[]', '`[^`]+`',
  String.raw`(?<![\w.$@%&>:-])(?:truncate|link|chmod|chown|sysopen)(?:\s*\(|\s+['"$@\d])`,
  String.raw`\bFile::(?:Copy|Path|Slurp)\b`, String.raw`\bTie::File\b`, String.raw`\bArchive::`,
  // IO::File->new($p, 'w'), path($p)->spew('x')
  String.raw`\bIO::File->new\s*\([^()]*,\s*(?!\s|['"](?:r['"b]|<))`, String.raw`->(?:spew|append|remove|move|copy|edit|touch)\w*`,
  // a mode that is no plain text: open(my $f, q(>), $p), open(my $f, $mode, $p)
  String.raw`\bopen\b[^;'"\n]{0,80},\s*(?:qq?[^\w\s]\s*\+?[>|]|\$\w+\s*,)`, String.raw`\$\^I\b`,
].join('|'));
const writesInCode = (name, code) => WRITE_CODE.test(code) || ((name === 'perl' || name === 'ruby') && SCRIPT_WRITE_CODE.test(code));
// The .NET calls that only read a file or test for it: [IO.File]::ReadAllText($HOME + '\x') reads.
const DOTNET_READ_CALL = /^\[(?:system\.)?io\.(?:file|directory)\]::(?:read\w*|exists|get\w*)$/i;
const DOTNET_READ_WORD = /^\[(?:system\.)?io\.(?:file|directory)\]::(?:read\w*|exists|get\w*)\(/i;

// The index of the word an interpreter runs as its script (node x.js, pwsh -File x.ps1, python x.py); -1 for code
// given as text (-e, -c) or none.
function interpreterScriptIndex(name, args) {
  if (SHORT_OPTIONS.has(name)) return shortOptionWords(SHORT_OPTIONS.get(name), args).script;
  if (!POWERSHELL_SHELL_WORDS.has(name)) {
    const script = nodeScriptWord(args);
    return script === null ? -1 : args.indexOf(script);
  }
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (POWERSHELL_FILE_FLAG.test(arg)) return index + 1;
    if (POWERSHELL_CODE_FLAGS.has(arg)) return -1;
    if (!arg.startsWith('-')) return index;
    if (POWERSHELL_VALUE_FLAGS.test(arg)) index++;
  }
  return -1;
}

// The code an interpreter runs from its own flag (node -e <code>, --eval=<code>, python -X utf8 -c <code>): the index of the
// word that holds it, -1 when there is none, and its text without the flag it may be glued to (python -c'<code>').
function interpreterCode(name, args) {
  if (SHORT_OPTIONS.has(name)) {
    const { code, text } = shortOptionWords(SHORT_OPTIONS.get(name), args);
    return { index: code, text };
  }
  let index = -1;
  if (POWERSHELL_SHELL_WORDS.has(name)) {
    const first = args.findIndex(arg => POWERSHELL_CODE_FLAGS.has(arg) || !arg.startsWith('-'));
    if (first >= 0 && POWERSHELL_CODE_FLAGS.has(args[first])) index = first + 1;
  } else {
    index = nodeCodeIndex(args);
  }
  return { index, text: (args[index] || '').replace(/^--(?:eval|print)=/, '') };
}

// The parameters of Copy-Item and Move-Item whose value is neither the source nor the destination, and cp's
const COPY_VALUE_PARAMETERS = ['-exclude', '-include', '-filter', '-erroraction', '-warningaction', '-informationaction', '-progressaction',
  '-errorvariable', '-warningvariable', '-informationvariable', '-outvariable', '-outbuffer', '-pipelinevariable', '-credential', '-fromsession', '-tosession'];
const COPY_VALUE_ALIAS = /^-(?:ea|wa|infa|proga|ev|wv|iv|ov|ob|pv)$/i;
const CP_VALUE_FLAG = /^(?:-[a-zA-Z]*S|--suffix)$/;
// cmd's copy /y, move /-y, and //y in Git Bash
const CMD_COPY_SWITCH = /^\/{1,2}-?[a-z]$/i;

// The argument indexes a copy writes: cp's last positional or its -t value, Copy-Item's -Destination or second positional
// (a list, a, b, is one), cmd's last path; every index when cp makes links (-l, -s), which write through to the guard later.
function copyDestinationIndexes(name, args, dialect) {
  if (dialect === 'cmd') {
    const paths = [...args.keys()].filter(index => !CMD_COPY_SWITCH.test(args[index]));
    return new Set(paths.length < 2 ? [] : [paths.at(-1)]);
  }
  const powershell = POWERSHELL_COPY_COMMANDS.has(name) || (dialect === 'powershell' && name === 'cp');
  const listGoesOn = index => index > 0 && (args[index - 1].endsWith(',') || args[index].startsWith(','));
  const isValueFlag = arg => (powershell ? COPY_VALUE_ALIAS.test(arg) || COPY_VALUE_PARAMETERS.some(parameter => arg.length > 2 && parameter.startsWith(arg.toLowerCase()))
    : CP_VALUE_FLAG.test(arg));
  const positionals = [];
  const destinations = new Set();
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (powershell && psParameterPrefix(arg, '-destination')) {
      if (arg.includes(':')) destinations.add(index);
      else destinations.add(++index);
    } else if (isValueFlag(arg)) {
      index++;
      while (powershell && index + 1 < args.length && listGoesOn(index + 1)) index++;
    } else if (!powershell && /^(?:-[a-zA-Z]*t|--target-directory)$/.test(arg)) {
      destinations.add(++index);
    } else if (!powershell && /^(?:--target-directory=|-[a-zA-Z]*t.)/.test(arg)) {
      destinations.add(index);
    } else if (!powershell && /^(?:-[a-zA-Z]*[ls]|--link|--symbolic-link)/.test(arg)) {
      return new Set(args.keys());
    } else if (!arg.startsWith('-') && !(powershell && positionals.length > 0 && listGoesOn(index))) {
      positionals.push(index);
    }
  }
  if (destinations.size > 0) return destinations;
  const destination = powershell ? positionals[1] : positionals[positionals.length - 1];
  return new Set(destination === undefined || positionals.length < 2 ? [] : [destination]);
}

// The client's own scripts/workflow.mjs (the workflow skill) writes only workflow.json in the folder its --config-dir
// names, and the skill passes the config dir itself: that value is read, not a guard the script changes.
const OWN_WORKFLOW_SCRIPT = 'scripts/workflow.mjs';

// A path spelled with ~, $HOME, an MSYS drive or backslashes as one comparable text (lower case, no trailing slash);
// null when a variable in it is unknown.
function comparablePath(word) {
  const expanded = foreign.expandWord(word);
  return expanded === null ? null : expanded.replace(/\/+$/, '').toLowerCase();
}

// The indexes of the --config-dir values when node runs this client's own scripts/workflow.mjs and every such value
// is the config dir itself; else none. A word whose expansion the hook cannot read (HOME="$(cat f)" earlier in the
// line) is never trusted: the hook's environment would spell it differently from the shell's. One with operators on
// variables the line does not set (${NAME:-$HOME/x}) is: both read the same environment.
function ownWorkflowConfigDirIndexes(args, scriptIndex, tokens) {
  const none = new Set();
  const configDir = lib.configDir();
  const ownDir = configDir ? comparablePath(configDir) : null;
  if (scriptIndex < 0 || !ownDir) return none;
  const unresolved = index => Boolean(tokens && tokens[index] && tokens[index].unresolved && !tokens[index].fromEnvironment);
  if (unresolved(scriptIndex) || comparablePath(args[scriptIndex]) !== `${ownDir}/${OWN_WORKFLOW_SCRIPT}`) return none;
  const values = new Set();
  for (let index = scriptIndex + 1; index < args.length; index++) {
    if (args[index] !== '--config-dir') continue;
    if (unresolved(index + 1) || comparablePath(args[index + 1] ?? '') !== ownDir) return none;
    values.add(++index);
  }
  return values;
}

// The index of the file xxd writes: its second word that is no option or option value (- for the input counts); -1
// when it has none.
function xxdOutputIndex(args) {
  const files = [];
  for (let index = 0; index < args.length; index++) {
    if (XXD_VALUE_FLAGS.has(args[index])) index++;
    else if (!args[index].startsWith('-') || args[index] === '-') files.push(index);
  }
  return files.length > 1 ? files[1] : -1;
}

// The argument indexes of git grep's patterns, texts to look for as in rg and grep (git grep -l '~/.x/hooks' lists the files that
// hold it, none of the folder itself); null for any other command.
function gitGrepPatternIndexes(name, args) {
  const subcommand = name === 'git' ? gitSubcommandIndex(args) : -1;
  if (args[subcommand] !== 'grep') return null;
  return new Set([...searchPatternIndexes('grep', args.slice(subcommand + 1))].map(index => index + subcommand + 1));
}

// How a command uses the guards it names at these argument indexes (-1: a word before the command, such as an
// assignment it runs with): 'read', 'names' (prints their names) or 'write'. `tokens`: the resolved words of args, when
// the caller has them.
function guardUse(name, args, namedIndexes, dialect, tokens) {
  const writeFlag = GUARD_WRITE_FLAGS.get(name);
  if (writeFlag && args.some(arg => writeFlag.test(arg))) return 'write';
  // uniq <input> <output> writes its second file, and so does xxd (xxd -r -p hex.txt <file>)
  if (name === 'uniq' && args.filter(arg => !arg.startsWith('-')).length > 1) return 'write';
  if (name === 'xxd' && xxdOutputIndex(args) >= 0 && namedIndexes.includes(xxdOutputIndex(args))) return 'write';
  // (git status marks its names, which no command takes as they are)
  if (printsFileNames(name, args) && !(name === 'git' && args[gitSubcommandIndex(args)] === 'status')
    && !namedIndexes.every(index => gitGrepPatternIndexes(name, args)?.has(index))) return 'names';
  if (GUARD_CONTENT_READERS.has(name)) return 'read';
  if (GUARD_NAME_PRINTERS.has(name)) return 'names';
  if (name === 'git') return GIT_READ_SUBCOMMANDS.has(args[gitSubcommandIndex(args)]) ? 'read' : 'write';
  if (name === 'cp' || POWERSHELL_COPY_COMMANDS.has(name)) {
    const destinations = copyDestinationIndexes(name, args, dialect);
    return namedIndexes.some(index => index < 0 || destinations.has(index)) ? 'write' : 'read';
  }
  // bash -n x.sh only checks the syntax
  if (POSIX_SHELLS.has(name) && args[0] === '-n') return 'read';
  // the words a loop goes over are names: its commands are checked with each of them
  if (name === 'for' && dialect === 'posix') return 'read';
  if (name === 'robocopy' || name === 'compress-archive') return archiveUse(name, args, namedIndexes);
  if (CODE_INTERPRETERS.has(name)) {
    if (PYTHON_COMMANDS.has(name) && args[0] === '-m' && args[1] === 'json.tool') return jsonToolUse(args, namedIndexes);
    const script = interpreterScriptIndex(name, args);
    const code = interpreterCode(name, args);
    const configDirValues = name === 'node' ? ownWorkflowConfigDirIndexes(args, script, tokens) : new Set();
    // node -r <file> only runs the file, as node <file> does; the words after the script or code are no options of node
    const first = Math.max(script, code.index);
    const isLoaded = index => (first < 0 || index < first) && !WRITE_CODE.test(args[index])
      && (LOAD_FLAG.test(args[index - 1]) || LOAD_FLAG_WITH_VALUE.test(args[index]));
    // perl -ne 'print if /x/' <file> gets the file's lines
    const readsLines = name === 'perl' && args.some(arg => /^-[\w]*[np]/.test(arg)) && !writesInCode(name, code.text);
    const harmless = index => (index >= 0 && index === script) || (readsLines && index > code.index) || configDirValues.has(index) || isLoaded(index)
      || ((index < 0 || index === code.index) && !writesInCode(name, code.text));
    return namedIndexes.every(harmless) ? 'read' : 'write';
  }
  if (name === 'tar' || name === 'bsdtar') return tarUse(args, namedIndexes);
  if (name === 'rsync') return rsyncUse(args, namedIndexes);
  return 'write';
}

// python -m json.tool <in> <out> writes its second file.
function jsonToolUse(args, namedIndexes) {
  const files = [...args.keys()].filter(index => index > 1 && !args[index].startsWith('-') && args[index - 1] !== '--indent');
  return namedIndexes.every(index => index === files[0]) ? 'read' : 'write';
}

// robocopy <from> <to> writes its second folder (and with /MOV or /MOVE empties the first); Compress-Archive its second path
// or -DestinationPath.
function archiveUse(name, args, namedIndexes) {
  const isRobocopy = name === 'robocopy';
  if (isRobocopy && args.some(arg => /^\/{1,2}mov/i.test(arg))) return 'write';
  if (isRobocopy) return namedIndexes.every(index => index === 0) ? 'read' : 'write';
  const isValue = index => /^-/.test(args[index - 1] || '') && !['-update', '-force', '-passthru'].some(flag => psParameterPrefix(args[index - 1], flag));
  const first = args.findIndex((arg, index) => !arg.startsWith('-') && !isValue(index));
  const reads = index => index === first || ['-path', '-literalpath'].some(flag => psParameterPrefix(args[index - 1] || '', flag));
  return namedIndexes.every(reads) ? 'read' : 'write';
}

// tar and rsync read what they copy: only their archive or destination is written (tar -c/-r/-u -f, rsync's last
// path), and tar -x writes wherever it extracts (its -C folder or the working folder). tar's short flags that take a
// value (the rest of the cluster or the next word), and its long ones written with a separate value.
const TAR_VALUE_LETTERS = new Set(['f', 'C', 'T', 'X', 'b', 'H', 'K', 'N', 'g', 'L', 'V', 'F', 'I']);
const TAR_LONG_VALUE_FLAGS = new Set(['--file', '--directory', '--files-from', '--exclude-from', '--exclude',
  '--listed-incremental', '--transform', '--xform', '--use-compress-program', '--strip-components', '--strip', '--owner', '--group',
  '--uid', '--gid', '--uname', '--gname', '--owner-map', '--group-map', '--mode', '--mtime', '--newer', '--newer-mtime', '--after-date',
  '--format', '--options', '--pax-option', '--blocking-factor', '--record-size', '--tape-length', '--label', '--level', '--sort', '--suffix',
  '--starting-file', '--volno-file', '--index-file', '--quoting-style', '--warning', '--to-command', '--passphrase']);
const TAR_MODES = { c: 'create', r: 'create', u: 'create', A: 'create', x: 'extract', t: 'list', d: 'list' };
const TAR_LONG_MODES = { '--create': 'create', '--append': 'create', '--update': 'create', '--concatenate': 'create',
  '--catenate': 'create', '--extract': 'extract', '--get': 'extract', '--list': 'list', '--diff': 'list',
  '--compare': 'list' };
// the tar flags whose value is only read: the lists of files to archive or leave out, and files that only give a date or names
const TAR_READ_VALUE_FLAGS = new Set(['T', 'X', '--files-from', '--exclude-from', '--exclude', '--owner-map', '--group-map', '--mtime',
  '--newer', '--newer-mtime', '--after-date']);

function tarValueRole(flag) {
  if (flag === 'f' || flag === '--file') return 'archive';
  if (flag === 'C' || flag === '--directory') return 'directory';
  return TAR_READ_VALUE_FLAGS.has(flag) ? 'read' : 'value';
}

// tar's mode (create, extract, list; null when none is given), whether it deletes what it archived, and each argument
// index's role: 'archive' (-f), 'directory' (-C), 'read' (a file list), 'value' (another flag's value), 'flag' or
// 'member' (a file to archive or extract).
function tarRoles(args) {
  const roles = new Map();
  const pending = [];
  let mode = null;
  let removesFiles = false;
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (pending.length > 0) {
      roles.set(index, pending.shift());
      continue;
    }
    // old style: tar czf a.tgz x takes every value from the next words
    const oldStyle = index === 0 && /^[A-Za-z]+$/.test(arg);
    if (arg.startsWith('--')) {
      const [flag, value] = arg.split(/=(.*)/s);
      mode = TAR_LONG_MODES[flag] || mode;
      if (flag === '--remove-files') removesFiles = true;
      roles.set(index, value === undefined ? 'flag' : tarValueRole(flag));
      if (value === undefined && TAR_LONG_VALUE_FLAGS.has(flag)) pending.push(tarValueRole(flag));
    } else if (oldStyle || (arg.startsWith('-') && arg.length > 1)) {
      roles.set(index, 'flag');
      const letters = oldStyle ? arg : arg.slice(1);
      for (let position = 0; position < letters.length; position++) {
        const letter = letters[position];
        mode = TAR_MODES[letter] || mode;
        if (!TAR_VALUE_LETTERS.has(letter)) continue;
        // -fa.tgz and -Cdir take the rest of the cluster
        if (!oldStyle && position + 1 < letters.length) {
          roles.set(index, tarValueRole(letter));
          break;
        }
        pending.push(tarValueRole(letter));
      }
    } else {
      roles.set(index, 'member');
    }
  }
  return { mode, roles, removesFiles };
}

// What tar does with the guards at these argument indexes: a create writes only its archive, an extract writes.
function tarUse(args, namedIndexes) {
  const { mode, roles, removesFiles } = tarRoles(args);
  if (mode === null || mode === 'extract' || removesFiles) return 'write';
  const reads = index => {
    const role = roles.get(index);
    if (role === 'archive') return mode === 'list';
    // (the czf of tar czf a.tgz x is a word like a file's, below a cd into the guards' folder too)
    return role === 'member' || role === 'read' || role === 'directory' || role === 'flag';
  };
  return namedIndexes.every(reads) ? 'read' : 'write';
}

// rsync's flags that take the next word as their value, and those whose value it only reads.
const RSYNC_VALUE_FLAGS = new Set(['-e', '-f', '-T', '-B', '-M', '--rsh', '--filter', '--exclude', '--include',
  '--exclude-from', '--include-from', '--files-from', '--log-file', '--backup-dir', '--temp-dir', '--partial-dir',
  '--compare-dest', '--copy-dest', '--link-dest', '--password-file', '--out-format', '--chmod', '--rsync-path',
  '--suffix', '--write-batch', '--only-write-batch', '--read-batch', '--remote-option']);
const RSYNC_READ_VALUE_FLAGS = new Set(['-f', '--filter', '--exclude', '--include', '--exclude-from', '--include-from',
  '--files-from', '--compare-dest', '--copy-dest', '--link-dest', '--password-file', '--read-batch', '--out-format',
  '--chmod']);
const RSYNC_SOURCE_REMOVERS = new Set(['--remove-source-files', '--remove-sent-files']);

// What rsync does with the guards at these argument indexes: its sources are read, its destination (the last path)
// and the files other flags name are written; --remove-source-files deletes the sources too.
function rsyncUse(args, namedIndexes) {
  const positionals = [];
  const readIndexes = new Set();
  let removesSources = false;
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    const flag = arg.split('=')[0];
    if (RSYNC_SOURCE_REMOVERS.has(flag)) removesSources = true;
    if (RSYNC_VALUE_FLAGS.has(arg)) {
      if (RSYNC_READ_VALUE_FLAGS.has(arg)) readIndexes.add(index + 1);
      index++;
    } else if (arg.startsWith('-')) {
      if (arg.includes('=') && RSYNC_READ_VALUE_FLAGS.has(flag)) readIndexes.add(index);
    } else {
      positionals.push(index);
    }
  }
  const destination = positionals.length >= 2 ? positionals[positionals.length - 1] : null;
  const reads = index => readIndexes.has(index)
    || (!removesSources && positionals.includes(index) && index !== destination);
  return namedIndexes.every(reads) ? 'read' : 'write';
}

// sed commands whose argument is the rest of the line: r/R read a file, w/W write one, e runs a command, a/i/c add
// text; those that take a label or a number up to the next ; and those that take none.
const SED_LINE_ARGUMENT_COMMANDS = 'rRwWeaic';
const SED_SHORT_ARGUMENT_COMMANDS = ':btTvlqQL';
// GNU sed's own names for its output streams (w /dev/stdout), no files
const SED_SPECIAL_FILES = new Set(['/dev/stdout', '/dev/stderr']);

// The end of a sed s or y part that starts at `start` and ends at the unescaped `delimiter`.
// (`isPattern`: a [ ] in it may hold the delimiter: s/[^/]*$/x/)
function sedPartEnd(script, start, delimiter, isPattern = false) {
  let cursor = start;
  while (cursor < script.length && script[cursor] !== delimiter && script[cursor] !== '\n') {
    if (isPattern && script[cursor] === '[') cursor = bracketEnd(script, cursor) + 1;
    else cursor += script[cursor] === '\\' ? 2 : 1;
  }
  return cursor;
}

// The index of the ] that closes a regular expression's [ at `open`: a ] right after [ or [^ is text, and so is one in [:space:].
// `open` itself when the line does not close it (the [ is then a plain character). `escapes`: \] is text too (awk).
function bracketEnd(text, open, escapes = false) {
  let cursor = open + 1;
  if (text[cursor] === '^') cursor++;
  if (text[cursor] === ']') cursor++;
  while (cursor < text.length && text[cursor] !== '\n') {
    if (text[cursor] === ']') return cursor;
    const named = text[cursor] === '[' && /[:.=]/.test(text[cursor + 1] || '') ? text.indexOf(`${text[cursor + 1]}]`, cursor + 2) : -1;
    if (named >= 0) cursor = named + 2;
    else cursor += escapes && text[cursor] === '\\' ? 2 : 1;
  }
  return open;
}

// The end of a sed address at `start`: line numbers, $, /regex/ and \cregexc with their I and M flags, first~step,
// and a second address after a comma.
function sedAddressEnd(script, start) {
  let cursor = start;
  for (;;) {
    if (script[cursor] === '/' || (script[cursor] === '\\' && cursor + 1 < script.length)) {
      const delimiter = script[cursor] === '/' ? '/' : script[cursor + 1];
      cursor = sedPartEnd(script, cursor + (delimiter === '/' ? 1 : 2), delimiter, true) + 1;
      while (/[IM]/.test(script[cursor] || '')) cursor++;
    } else {
      while (/[\d$~+]/.test(script[cursor] || '')) cursor++;
    }
    if (script[cursor] !== ',') return cursor;
    cursor++;
  }
}

// The text of a sed command's argument: from `start` past leading blanks to the end of the line.
function sedLineArgument(script, start) {
  const lineEnd = script.indexOf('\n', start);
  const end = lineEnd < 0 ? script.length : lineEnd;
  return { text: script.slice(start, end).replace(/^[ \t]+/, ''), end };
}

// What a sed script does beyond editing text: { reads, writes, runs, runsInput } — the files its r/R commands read,
// the files its w/W commands and s///w flags write, the command texts of its e commands, and whether it runs text it
// reads from its input (e alone, the s///e flag).
function sedScriptActions(script) {
  const actions = { reads: [], writes: [], runs: [], runsInput: false };
  let cursor = 0;
  while (cursor < script.length) {
    if (/[\s;{}!]/.test(script[cursor])) {
      cursor++;
      continue;
    }
    cursor = sedAddressEnd(script, cursor);
    while (/[\s!]/.test(script[cursor] || '')) cursor++;
    const command = script[cursor];
    if (command === undefined) break;
    cursor++;
    if (command === '#') {
      cursor = sedLineArgument(script, cursor).end;
    } else if (SED_LINE_ARGUMENT_COMMANDS.includes(command)) {
      const argument = sedLineArgument(script, cursor);
      if ('rR'.includes(command)) actions.reads.push(argument.text);
      if ('wW'.includes(command)) actions.writes.push(argument.text);
      if (command === 'e' && argument.text === '') actions.runsInput = true;
      if (command === 'e' && argument.text !== '') actions.runs.push(argument.text);
      // a\ and a line ending in \ go on with the next line of text (a\<newline>write this is text, no w command)
      let line = argument;
      while ('aic'.includes(command) && line.text.endsWith('\\') && line.end < script.length) {
        line = sedLineArgument(script, line.end + 1);
      }
      cursor = line.end;
    } else if (SED_SHORT_ARGUMENT_COMMANDS.includes(command)) {
      while (cursor < script.length && !/[;\n}]/.test(script[cursor])) cursor++;
    } else if (command === 's' || command === 'y') {
      const delimiter = script[cursor];
      const patternEnd = sedPartEnd(script, cursor + 1, delimiter, command === 's');
      cursor = sedPartEnd(script, patternEnd + 1, delimiter) + 1;
      // the s flags: g, p, a number, i/I, m/M, e (run the result), w <file> (the rest of the line)
      while (command === 's' && /[^\s;}]/.test(script[cursor] || '')) {
        const flag = script[cursor];
        cursor++;
        if (flag === 'e') actions.runsInput = true;
        if (flag === 'w') {
          const argument = sedLineArgument(script, cursor);
          actions.writes.push(argument.text);
          cursor = argument.end;
        }
      }
    }
  }
  return actions;
}

// sed runs the command of its e command, and with e alone or the s///e flag a command it reads from its input; its r
// and R commands read a file, its w and W commands and the s///w flag write one: each file is checked like a file a
// command reads or a redirect writes, and each command text like the commands of a nested shell.
function checkSedScripts(args, context, depth) {
  const options = globOptions(context);
  const isForeign = file => foreignRootOfCandidate(file, context.pathDirectories, options);
  for (const script of sedScripts(args)) {
    const actions = sedScriptActions(script);
    if (actions.runsInput) stopComputedText('sed e (or the s///e flag)');
    for (const file of [...actions.reads, ...actions.writes]) if (isForeign(file)) refuseForeign(file);
    actions.reads.forEach(file => refuseSecretWord(file, context));
    actions.writes.filter(file => !SED_SPECIAL_FILES.has(file)).forEach(file => checkWriteTarget(file, context));
    actions.runs.forEach(text => analyzeText(text, context, depth + 1, 'posix'));
  }
}

// awk and its variants run commands (system("cmd"), print | "cmd", "cmd" | getline) and write files (print > "f",
// printf >> "f"); their own names for the output streams are no files.
const AWK_COMMANDS = new Set(['awk', 'gawk', 'mawk', 'nawk']);
const AWK_SPECIAL_FILES = new Set(['/dev/stdout', '/dev/stderr', '-']);
// getline < "file", getline line < "file", getline lines[i] < "file", up to the string
const AWK_FILE_READ = /\bgetline\b\s*(?:\$?\w+(?:\[[^\]]*\])?)?\s*<\s*(?=")/g;
// After these code characters a / starts a regular expression, not a division.
const AWK_REGEX_FOLLOWS = /[(,{};!~&|=?:\n]/;

// The indexes of the program texts awk runs: each -e/--source value (gawk), else its first word that is no option or
// option value; none when -f names a program file.
function awkProgramIndexes(args) {
  const indexes = [];
  let programGiven = false;
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (arg === '-e' || arg === '--source') {
      indexes.push(++index);
      programGiven = true;
    } else if (AWK_SYNTAX.fileFlags.has(arg) || arg.startsWith('--file=')) {
      programGiven = true;
      if (AWK_SYNTAX.fileFlags.has(arg)) index++;
    } else if (arg === '--' || !arg.startsWith('-') || arg === '-') {
      const program = arg === '--' ? index + 1 : index;
      if (!programGiven) indexes.push(program);
      break;
    } else if (AWK_SYNTAX.valueFlags.has(arg)) {
      index++;
    }
  }
  return indexes.filter(index => index < args.length);
}

// The end of the awk string or regular expression literal that opens at `start` (the index of its closing character,
// or the text's length when it is not closed).
function awkLiteralEnd(program, start, closer) {
  let cursor = start + 1;
  while (cursor < program.length && program[cursor] !== closer && !(closer === '/' && program[cursor] === '\n')) {
    if (closer === '/' && program[cursor] === '[') cursor = bracketEnd(program, cursor, true) + 1;
    else cursor += program[cursor] === '\\' ? 2 : 1;
  }
  return Math.min(cursor, program.length);
}

// The program with the inside of every string, regular expression and comment blanked out (same length), and each
// string's value by the index of its opening quote: the scan then finds print, system and | only in code.
function awkMaskedProgram(program) {
  let masked = '';
  const strings = new Map();
  let previousCode = '';
  let index = 0;
  while (index < program.length) {
    const char = program[index];
    const opensRegex = char === '/' && (previousCode === '' || AWK_REGEX_FOLLOWS.test(previousCode));
    if (char === '"' || opensRegex) {
      const end = awkLiteralEnd(program, index, char);
      if (char === '"') strings.set(index, program.slice(index + 1, end).replace(/\\(.)/g, '$1'));
      // an unclosed regular expression ends at the newline, which stays
      masked += char + ' '.repeat(Math.max(0, end - index - 1)) + (end < program.length ? program[end] : '');
      previousCode = char;
      index = end + 1;
    } else if (char === '#') {
      const lineEnd = program.indexOf('\n', index);
      const end = lineEnd < 0 ? program.length : lineEnd;
      masked += ' '.repeat(end - index);
      index = end;
    } else {
      masked += char;
      if (!/\s/.test(char)) previousCode = char;
      index++;
    }
  }
  return { masked, strings };
}

// The end of the awk expression that starts at `start`: the first ; } newline or unmatched ) outside brackets, or one of
// the `stops` characters there.
function awkExpressionEnd(masked, start, stops = '') {
  let depth = 0;
  for (let cursor = start; cursor < masked.length; cursor++) {
    const char = masked[cursor];
    if (char === '(' || char === '[') depth++;
    if ((char === ')' || char === ']') && --depth < 0) return cursor;
    if (depth === 0 && (';}\n'.includes(char) || stops.includes(char))) return cursor;
  }
  return masked.length;
}

// The value of an expression that is one string literal ("rm x"), else null (a variable, a concatenation, a call).
function awkLiteral(masked, strings, start, end) {
  const text = masked.slice(start, end);
  const offset = text.length - text.trimStart().length;
  return /^" *"$/.test(text.trim()) ? strings.get(start + offset) : null;
}

// What an awk program does beyond printing: { runs, piped, writes, computed } — the command texts it runs
// (system("...") and "..." | getline; piped: print | "...", which gets awk's output as its input), the files print and
// printf write (> and >>), the files getline reads (getline line < "file"), and the form whose command or file is
// computed (system(cmd), print > $1 ".txt"), which the hook cannot read.
function awkProgramActions(program) {
  const { masked, strings } = awkMaskedProgram(program);
  const reads = [...masked.matchAll(AWK_FILE_READ)].map(match => strings.get(match.index + match[0].length));
  const actions = { runs: [], piped: [], writes: [], reads, computed: null };
  const take = (start, end, form, list) => {
    const value = awkLiteral(masked, strings, start, end);
    if (value === null || value === undefined) actions.computed = actions.computed || form;
    else list.push(value);
  };
  for (const match of masked.matchAll(/\bsystem\s*\(/g)) {
    const start = match.index + match[0].length;
    take(start, awkExpressionEnd(masked, start), 'awk system()', actions.runs);
  }
  for (const match of masked.matchAll(/\bprintf?\b/g)) {
    const statementEnd = awkExpressionEnd(masked, match.index + match[0].length);
    const output = /(>>?|(?<!\|)\|&?)(?!\|)/.exec(awkOutsideBrackets(masked, match.index + match[0].length, statementEnd));
    if (!output) continue;
    const targetStart = match.index + match[0].length + output.index + output[0].length;
    const pipes = output[1].startsWith('|');
    take(targetStart, statementEnd, pipes ? 'awk print |' : 'awk print >', pipes ? actions.piped : actions.writes);
  }
  for (const match of masked.matchAll(/(?<!\|)\|&?\s*getline\b/g)) {
    // the command is the expression right before the |: from the last ( ; { } newline , or = before it
    const before = masked.slice(0, match.index);
    const start = Math.max(...['(', ';', '{', '}', '\n', ',', '='].map(char => before.lastIndexOf(char))) + 1;
    take(start, match.index, 'awk | getline', actions.runs);
  }
  return actions;
}

// The part of a print statement outside ( ) and [ ] (blanked inside them), where a > or | is an output redirection.
function awkOutsideBrackets(masked, start, end) {
  let depth = 0;
  let text = '';
  for (let cursor = start; cursor < end; cursor++) {
    const char = masked[cursor];
    if (char === '(' || char === '[') depth++;
    text += depth === 0 ? char : ' ';
    if (char === ')' || char === ']') depth--;
  }
  return text;
}

// An awk program's commands are checked like the commands of a nested shell, and the files it writes like the
// targets of a redirect (another client's folders and the installed guards included).
function checkAwkPrograms(args, context, depth) {
  const options = globOptions(context);
  for (const index of awkProgramIndexes(args)) {
    const actions = awkProgramActions(args[index]);
    if (actions.computed) stopComputedText(actions.computed);
    for (const file of actions.reads) {
      if (foreignRootOfCandidate(file, context.pathDirectories, options)) refuseForeign(file);
      refuseSecretWord(file, context);
    }
    for (const file of actions.writes.filter(name => !AWK_SPECIAL_FILES.has(name))) {
      if (foreignRootOfCandidate(file, context.pathDirectories, options)) refuseForeign(file);
      if (foreign.guardRootIn(file) || foreign.guardRootOfWord(file, context.pathDirectories, options)) {
        refuseGuard(file, 'its awk program writes it');
      }
      checkWriteTarget(file, context);
    }
    actions.runs.forEach(text => analyzeText(text, context, depth + 1, 'posix'));
    // the command reads what awk prints, text the hook cannot see (print | "sh" runs it)
    actions.piped.forEach(text => analyzeText(`cat | ${text}`, context, depth + 1, 'posix'));
  }
}

// The installed guard a sed script writes, else undefined.
const sedWrittenGuard = args => sedScripts(args).flatMap(script => sedScriptActions(script).writes).find(file => foreign.guardRootIn(file));

// --- Programs that write into the folder they run in without naming a file ---
// cd <config dir> && tar xzf b.tgz names no guard and still replaces it. Each reader gives the paths its program writes
// that way, relative to that folder: '.' for files only the archive, the patch or the repo knows, a name when the command
// shows it (curl -O takes it from the address), none when the command lists, tests or names its target or members: a
// word it names is checked like any other word. A target glued to its flag (7z x -oX, unzip -dX) is no such word, so the
// reader gives it.
const ANY_FILE = ['.'];
const hasFlag = (args, flags) => args.some(arg => flags.includes(arg.split('=')[0]));

// The values glued to a flag, as the pattern's group.
const gluedValues = (args, pattern) => args.map(arg => pattern.exec(arg)?.[1]).filter(Boolean);

function tarExtracts(args) {
  const { mode, roles } = tarRoles(args);
  if (mode !== 'extract' || hasFlag(args, ['--to-stdout', '--to-command', '--one-top-level'])) return [];
  const folders = gluedValues(args, /^-[^-fCTXbHKNgLVFI]*C(.+)$/);
  if (folders.length > 0) return folders;
  const named = [...roles].some(([index, role]) => role === 'member' || role === 'directory'
    || (role === 'flag' && /^-?[A-Za-z]*O/.test(args[index])));
  return named ? [] : ANY_FILE;
}

function unzipExtracts(args) {
  // -x <members>: the words after it are left out
  const leftOut = args.indexOf('-x');
  const used = leftOut < 0 ? args : args.slice(0, leftOut);
  if ([...'ltvzpcZ'].some(letter => shortGroupHas(args, letter, 'dP'))) return [];
  const folders = gluedValues(args, /^-[^-dP]*d(.+)$/);
  if (folders.length > 0) return folders;
  return shortGroupHas(args, 'd', 'P') || positionals(used, new Set(['-P'])).length > 1 ? [] : ANY_FILE;
}

function sevenZipExtracts(args) {
  const [action, ...names] = positionals(args, new Set());
  if (!/^[xe]$/i.test(action || '') || args.some(arg => /^-so/i.test(arg))) return [];
  const folders = gluedValues(args, /^-o(.+)$/i);
  if (folders.length > 0) return folders;
  return names.length < 2 ? ANY_FILE : [];
}

const PATCH_VALUE_FLAGS = new Set(['-p', '-i', '-r', '-B', '-D', '-F', '-V', '-Y', '-z', '-g', '--strip', '--input', '--fuzz']);

function patchWrites(args) {
  if (hasFlag(args, ['--dry-run', '--directory', '--output']) || ['d', 'o'].some(letter => shortGroupHas(args, letter, 'pirBDFVYzg'))) return [];
  return positionals(args, PATCH_VALUE_FLAGS, new Set(), true).length > 0 ? [] : ANY_FILE;
}

function cpioExtracts(args) {
  const extracts = shortGroupHas(args, 'i', 'CEFHIMNOR') || hasFlag(args, ['--extract']);
  return extracts && !shortGroupHas(args, 't', 'CEFHIMNOR') && !hasFlag(args, ['--list', '--to-stdout', '-D', '--directory']) ? ANY_FILE : [];
}

// git subcommands that put other versions of the tracked files into the work tree (restore, reset --hard and stash are
// refused in every folder)
const GIT_TREE_WRITERS = new Set(['apply', 'am', 'pull', 'merge', 'rebase', 'cherry-pick', 'revert', 'checkout', 'switch',
  'clean', 'reset']);

function gitWritesTree(args) {
  const index = gitSubcommandIndex(args);
  const rest = args.slice(index + 1);
  if (!GIT_TREE_WRITERS.has(args[index]) || rest.includes('--dry-run')) return [];
  if (args[index] === 'apply' && hasFlag(rest, ['--check', '--stat', '--numstat', '--summary', '--cached'])) return [];
  if (args[index] === 'reset' && !hasFlag(rest, ['--keep', '--merge'])) return [];
  if (args[index] === 'clean' && hasGitFlag(rest, '--dry-run', 3, 'n')) return [];
  // git checkout -b x: a new branch on the files as they are
  const makesBranch = ['checkout', 'switch'].includes(args[index]) && rest.some(arg => /^(?:-[bBcC]|--create|--force-create|--orphan)$/.test(arg));
  return makesBranch && positionals(rest, new Set()).length < 2 ? [] : ANY_FILE;
}

// The file names a download takes from its addresses (https://example.com/x.js?v=1 and "$BASE/x.js" give x.js). An address
// with no name the hook can read ("$URL", "$BASE/$f.js") gives one that is no guard, so only a guard folder refuses it.
function addressNames(args) {
  const addresses = args.filter(arg => /^(?:[a-z][a-z\d+.-]*:\/\/|[\w-]+(?:\.[\w-]+)+\/|\$.*\/)/is.test(arg));
  const names = addresses.map(address => address.replace(/^[a-z][a-z\d+.-]*:\/\//i, '').replace(/[?#].*$/s, '').split('/').slice(1).pop());
  return names.length === 0 ? ['download'] : names.map(name => (/\$|%\w+%/.test(name) ? 'download' : name || 'index.html'));
}

const CURL_VALUE_LETTERS = 'AbcCdDeEFhHKmoPQrtTuUwxXyYz';

function curlDownloads(args) {
  // (-#LO, -4O: # and digits are flags too)
  const flags = args.map(arg => (/^-[\w#:]+$/.test(arg) ? arg.replace(/[\d#:]/g, '') : arg));
  const namesFile = shortGroupHas(flags, 'O', CURL_VALUE_LETTERS) || hasFlag(args, ['--remote-name', '--remote-name-all']);
  return namesFile && !hasFlag(args, ['--output-dir']) ? addressNames(args) : [];
}

function wgetDownloads(args) {
  const named = hasFlag(args, ['--output-document', '--directory-prefix', '--spider'])
    || ['O', 'P'].some(letter => shortGroupHas(args, letter, 'oaeBtTwQUlADIiRX'));
  return named ? [] : addressNames(args);
}

// gh release download and gh run download with no folder; -p names the files
function ghDownloads(args) {
  const [group, action] = positionals(args, new Set(['-R', '--repo']));
  const named = hasFlag(args, ['--dir', '--pattern', '--output']) || ['D', 'p', 'O'].some(letter => shortGroupHas(args, letter, 'RnA'));
  return ['release', 'run'].includes(group) && action === 'download' && !named ? ANY_FILE : [];
}

const FOLDER_WRITERS = new Map([['tar', tarExtracts], ['bsdtar', tarExtracts], ['unzip', unzipExtracts], ['7z', sevenZipExtracts],
  ['7za', sevenZipExtracts], ['7zr', sevenZipExtracts], ['7zz', sevenZipExtracts], ['patch', patchWrites], ['cpio', cpioExtracts],
  ['git', gitWritesTree], ['curl', curlDownloads], ['wget', wgetDownloads], ['gh', ghDownloads]]);

// The folders a command runs in, as the path checks compare them: the followed cd's folder, else the start folder and
// every folder the line changed to (secretDirectories). `changes`: the folder values of git's own options.
function runFolders(context, changes = []) {
  const folders = secretDirectories(context).filter(Boolean).map(folder => foreign.directoryOf(changes.reduce(enterFolder, folder), []));
  return [...new Set(folders.filter(Boolean))];
}

function checkFolderWrites(scope, context) {
  const { name, args, words, start, options } = scope;
  const files = FOLDER_WRITERS.has(name) ? FOLDER_WRITERS.get(name)(args) : [];
  if (files.length === 0) return;
  const changes = name === 'git' ? gitFolderChanges(args.slice(0, gitSubcommandIndex(args)), words.slice(0, start)) : [];
  for (const folder of runFolders(context, changes)) {
    const file = files.find(candidate => foreign.guardRootOfWord(candidate, [folder], options));
    if (file) refuseGuard(file === '.' ? folder : file, file === '.' ? `${name} writes into the folder it runs in` : `${name} writes it`);
  }
}

// --- Paths in an interpreter's code that are relative to the folder it runs in ---
// cd <config dir> && node -e "fs.writeFileSync('settings.json', x)": the text between two quotes counts when it looks like
// a path (a slash or an extension). A bare name is as often a key (s['hooks']), so it counts only as an argument of a
// call that takes files; the second one (cp(src, 'hooks')) only of a call that writes it (os.replace(a, b) moves a file,
// text.replace(a, b) does not).
const CODE_QUOTES = /['"`\n]/;
const CODE_PATH_TEXT = /^(?![/~$%]|[a-z]:)[^\s(),;=<>|&:]+$/i;
const CODE_PATH_MARK = /\/|\.\w+$/;
const CODE_FILE_CALL = /\b(?:open|rm|rmdir|unlink|cp|copyFile|truncate|chmod|mkdir|writeFile|appendFile|remove|removedirs|rmtree|Path|join|resolve|readdir|listdir|rm_rf|rm_r|rename|symlink|link|move|copy2?|copyfile|copytree|cp_r|mv|extractall)(?:Sync)?\s*\(\s*(?:\w+\s*=\s*)?r?(['"`])([\w.-]+)\1/g;
const CODE_DESTINATION_CALL = /\b(?:cp|copyFile|rename|os\.replace|symlink|link|move|copy2?|copyfile|copytree|cp_r|mv|extract|unpack_archive)(?:Sync)?\s*\((?:[^,()]|\([^()]*\))+,\s*(?:\w+\s*=\s*)?r?(['"`])([\w.-]+)\1/g;
const CODE_JOIN_CALL = /\b(?:join|resolve)\s*\(\s*(['"`])[\w.-]+\1\s*,\s*(['"`])([\w.-]+)\2/g;
// A text with one of these may be a glob, a regular expression or a template: 'hooks/*.js', '.*/', `hooks/${name}`
const CODE_PATTERN = /[*?[\]{}+^$]/;
const CODE_REGULAR_EXPRESSION = /\.[*+]|\\[^\w\\]|[+^$]/;

// The relative paths a code names. A pattern stands for the folder its text begins with (nothing for '*/x.json'), and for
// itself where `globs` asks for it and it is no regular expression.
function relativePathsInCode(code, globs) {
  const paths = [...code.matchAll(CODE_FILE_CALL), ...code.matchAll(CODE_DESTINATION_CALL)].map(match => match[2]);
  paths.push(...[...code.matchAll(CODE_JOIN_CALL)].map(match => match[3]));
  for (const written of code.split(CODE_QUOTES)) {
    const text = written.replace(/^[+<>|\s]+/, '').replace(/\\+/g, '/');
    if (!CODE_PATH_TEXT.test(text) || !CODE_PATH_MARK.test(text)) continue;
    const pattern = CODE_PATTERN.exec(text);
    if (pattern) paths.push(text.slice(0, text.lastIndexOf('/', pattern.index) + 1));
    if (!pattern || (globs && !CODE_REGULAR_EXPRESSION.test(written))) paths.push(text);
  }
  return [...new Set(paths.filter(Boolean))];
}

// The shell commands a code runs as words: execSync('rm -rf hooks'), subprocess.run(['rm', '-rf', 'hooks']).
const CODE_SHELL_CALL = /\b(?:exec|execFile|spawn|system|popen|run|call|check_call|check_output)(?:Sync)?\s*\(([^()]*)/gi;
const CODE_TEXT = /(['"`])((?:\\.|(?!\1)[^\\])*)\1/gs;

function shellCommandsInCode(code) {
  return [...code.matchAll(CODE_SHELL_CALL)].flatMap(call => {
    const texts = [...call[1].matchAll(CODE_TEXT)].map(match => match[2]);
    if (texts.length === 0) return [];
    if (!/\s/.test(texts[0])) return [texts];
    return texts[0].replace(/["']/g, '').split(/[;|&\n]+/).map(text => text.replace(/>+/g, ' > ').split(/\s+/).filter(Boolean));
  });
}

// The words of these commands that name a path; with `writesOnly` those the command may write.
function shellPathsInCode(code, writesOnly) {
  return shellCommandsInCode(code).flatMap(([first, ...args]) => {
    const name = commandName(first || '');
    return args.filter((arg, index) => !writesOnly || args[index - 1] === '>' || guardUse(name, args, [index], 'posix') === 'write');
  });
}

// .replace(a, b) and .exec() on a text or a regular expression, which write no file (os.replace(a, b) moves one, and code
// that has child_process still counts as code that writes)
const CODE_TEXT_CALL = /(?<!\bos)\.replace\s*\((?=\s*(?:\/(?:\\.|[^/\\\n])+\/\w*|(['"`])(?:\\.|(?!\1)[^\\\n])*\1|[^,()'"`/]+)\s*,)|(?<!\bKernel)\.exec\s*\(/g;
const writesFiles = (name, code) => writesInCode(name, code.replace(CODE_TEXT_CALL, '.text('));

// The first path in the code of a command, relative to a folder it runs in, that `rootOf` finds a root for; else undefined.
// `writesOnly`: only code and shell commands that may write.
function relativePathInCode(scope, context, rootOf, writesOnly) {
  if (!CODE_INTERPRETERS.has(scope.name)) return undefined;
  const { index: codeIndex, text: codeText } = interpreterCode(scope.name, scope.args);
  const codes = [...scope.codes, ...scope.args.map((arg, index) => (index === codeIndex ? codeText : arg)).filter(arg => arg.includes('('))]
    .filter(code => !writesOnly || writesFiles(scope.name, code));
  const folders = codes.length === 0 ? [] : runFolders(context);
  if (folders.length === 0) return undefined;
  // (no shell expands a {a,b} in a code, and the globs of Python and Node leave out names that start with a dot)
  const isRoot = text => ![null, foreign.TOO_MANY_ALTERNATIVES].includes(rootOf(text, folders, { dotNamesHidden: true }));
  return codes.flatMap(code => [...relativePathsInCode(code, writesOnly), ...shellPathsInCode(code, writesOnly)]).find(isRoot);
}

// The words after a ( ) that only read a property of what it printed: (Get-Item x).Length, then the end or ; (not a
// method call such as .Delete(), and not into a pipe).
const MEMBER_READ = /^(?:\.[A-Za-z_]\w*)+$/;
const MEMBER_READ_ENDS = new Set(['end', ';', '&&', '||', '\n']);

function readsMember(next) {
  return Boolean(next) && next.before === ')' && next.words.length === 1 && MEMBER_READ.test(next.words[0].value)
    && next.redirectTargets.length === 0 && MEMBER_READ_ENDS.has(next.after);
}

function refuseGuard(text, how) {
  const shown = text.length > FOREIGN_WORD_SHOWN ? `${text.slice(0, FOREIGN_WORD_SHOWN)}...` : text;
  stop(`${shown} is an installed guard (${how})`, GUARD_HINT);
}

// A PowerShell assignment before the command ($x = Get-ChildItem ...): the names it prints are kept for later use.
function assignsOutput(words, start, dialect) {
  return dialect === 'powershell' && start >= 2 && POWERSHELL_ASSIGNMENT_TARGET.test(words[0]);
}

// True when a statement of its own starts here, not the next link of a pipeline (} | Format-Table).
const startsNewStatement = command => (command.beforeOperators || []).some(operator => MEMBER_READ_ENDS.has(operator))
  && !continuesPipeline(command) && !pipeFollowsLastClose(command.beforeOperators);

// The first command of the pipeline a command is in ($a = Get-ChildItem x of ... | Where-Object { ... } | Sort-Object).
function statementStart(command) {
  let first = command;
  while (first.previous && !(first.groupDepth <= command.groupDepth && startsNewStatement(first))) first = first.previous;
  return first;
}

// After a reader handed guard items opens a script block (Get-ChildItem <hooks> | Where-Object { $_ | Remove-Item }),
// the rest of the line is checked for what the items reach: the block's first command, one linked to it by a pipe (or
// a mixed link such as } |) and one that names $_ or $PSItem may only read them, and no call may delete, move or write
// one. An expression ($_.Length -gt 10, -not $_.PSIsContainer) only reads.
function checkGuardItemsInBlock(command, name, args, words, start, context) {
  const block = context.guardItemsInBlock;
  // the pipeline with the block is over, and none of its items is kept in a variable: a new statement has none of them
  if (command.groupDepth <= block.depth && !block.keepsItem && startsNewStatement(command)) {
    context.guardItemsInBlock = null;
    return;
  }
  const namesItem = words.some(word => PIPELINE_ITEM.test(word));
  if (namesItem && powershellAssignment(command.words)) block.keepsItem = true;
  if (!namesItem && !['{', '|', '|&', 'mixed'].includes(command.before)) return;
  const shown = `${words.join(' ')} (handed the guard's items)`;
  if (words.some(word => ITEM_WRITE_METHOD.test(word) || WRITE_CODE.test(word))) refuseGuard(shown, 'it may write them');
  const expression = name === null || EXPRESSION_START.test(words[start]) || STATEMENT_KEYWORDS.has(name);
  if (!expression && guardUse(name, args, [-1], context.dialect) === 'write') refuseGuard(shown, `${name} may write them`);
}

// --- A path a PowerShell ( ) builds from values of the line ---
// foreach ($f in 'hooks', 'x') { Copy-Item $f (Join-Path $HOME ".x\$f") }: a ( ) is read as written by concatenatedTexts, so
// the values its variables hold or may hold are put in here, for the installed guards only.

// The paths Join-Path, + and [IO.Path]::Combine may build in this command.
function builtPathTexts(command, name, start, context) {
  const { words } = command;
  const texts = [];
  if (name === 'join-path') {
    const joined = joinedPathTexts(command, words.slice(start + 1), context);
    return joined === TOO_MANY_CANDIDATES ? texts : joined;
  }
  const isPlus = token => token !== undefined && token.value === '+' && !token.quoted;
  // (what stands before the last ( is the call the path is given to)
  const add = (lists, change) => {
    const built = combinedTexts(lists, joinedParts);
    if (built !== TOO_MANY_CANDIDATES) texts.push(...built.map(text => change(text.slice(text.lastIndexOf('(') + 1).replace(/[,\s]+$/, ''))));
  };
  for (let index = start; index < words.length; index++) {
    if (isPlus(words[index + 1])) {
      const parts = [words[index]];
      while (isPlus(words[index + 1]) && words[index + 2]) parts.push(words[index += 2]);
      add(parts.map(token => partTexts(token, context, 'powershell')), text => text);
    } else if (/\]::(?:combine|join)\(/i.test(words[index].value)) {
      const parts = words.slice(index).flatMap(token => [partTexts(token, context, 'powershell'), [',']]);
      add(parts, text => text.split(',').map(part => part.trim()).filter(Boolean).join('/'));
      break;
    }
  }
  return texts;
}

// Properties, methods and an index glued to a ( ): .FullName, .Replace('a', 'b'), [0].Delete(). A word after a space
// (( ) .\backup) is the next argument.
const GROUP_MEMBERS = /^(?:\[[^\]]*\]|\??\.[A-Za-z_]\w*)+/;

// The words after a ( ) that are arguments of the command around it: without the members glued to the ( ) and the arguments of a
// method among them.
function wordsAfterMembers(words) {
  if (!words[0]?.followsGroup || !GROUP_MEMBERS.test(words[0].value)) return words;
  return words[0].value.includes('(') ? [] : words.slice(1);
}

// Adds the words that stand after the ( ) of a taker: a member of that ( ) to its `members`, the others to its arguments (those
// of another ( ) after it are left out).
function addWordsAfter(taker, words) {
  const member = words[0]?.followsGroup ? GROUP_MEMBERS.exec(words[0].value) : null;
  if (member && taker.after.length === 0) taker.members += member[0];
  taker.after.push(...wordsAfterMembers(words).map(token => token.value));
}

// The calls and commands whose argument the path is, the nearest first, each as its words before and after that argument:
// those glued to it ([IO.File]::Delete($d), then the command around each ( it stands in. _ stands for another ( ) there.
// `members`: what is read or called on the ( ) itself (see addWordsAfter). `pipe`: the command a | after it gives its output to;
// `ownPipe`: the one that gets the path itself (Join-Path ... | x).
function pathTakers(command, start) {
  const own = command.words.slice(start).map(token => token.value).join(' ');
  const calls = [...own.matchAll(/(?:\[[\w.]+\]::|\.)\w+(?=\()/g)].map(match => ({ before: [match[0]], members: '', after: [], pipe: null })).reverse();
  // (a quoted text at the head of an expression keeps its quote: 'x ' + ( ) runs no command)
  const textOf = (token, index) => (token.quoted && index === 0 ? `'${token.value}'` : token.value.replace(/\($/, ''));
  const takers = [];
  let closed = 0;
  let ended = false;
  for (let current = command; current && !ended; current = current.previous) {
    for (const operator of [...(current.beforeRawOperators || [])].reverse()) {
      if (operator === ')') {
        closed++;
        if (closed === 1 && takers.length > 0) takers.at(-1).before.unshift('_');
      } else if (GROUP_OPENERS.has(operator) && closed > 0) {
        closed--;
      } else if (operator === '(') {
        takers.push({ before: [], members: '', after: [], pipe: null });
      } else if (operator !== WORD_PAREN && closed === 0) {
        ended = true;
        break;
      }
    }
    if (ended || takers.length === 0 || closed > 0 || !current.previous) continue;
    const { words, afterRawOperators } = current.previous;
    // (a method that is still open, (Get-Item x).CopyTo( ( ) ), is the call that gets the path)
    const isOpenCall = words[0]?.value.includes('(') && (afterRawOperators || [])[0] !== WORD_PAREN;
    takers.at(-1).before.unshift(...(isOpenCall ? words : wordsAfterMembers(words)).map(textOf));
  }
  let level = 0;
  let depth = 0;
  let ownPipe = null;
  // (what stands after a | is no argument)
  let piped = false;
  for (let current = command; current && level <= takers.length; current = current.next) {
    if (current !== command && depth === 0 && level > 0 && !piped) addWordsAfter(takers[level - 1], current.words);
    for (const operator of current.afterRawOperators || []) {
      if (operator === ')') {
        if (depth === 0) {
          level++;
          piped = false;
        } else {
          depth--;
        }
      } else if (GROUP_OPENERS.has(operator)) {
        if (depth === 0 && level > 0 && level <= takers.length && !piped) takers[level - 1].after.push('_');
        depth++;
      } else if (operator === '|' && depth === 0) {
        if (level === 0 && !piped) ownPipe = current.next;
        else if (!piped && level <= takers.length) takers[level - 1].pipe = current.next;
        piped = true;
      } else if (operator !== WORD_PAREN && depth === 0) {
        return { takers: [...calls, ...takers], ownPipe };
      }
    }
  }
  return { takers: [...calls, ...takers], ownPipe };
}

const READING_VERB = /^(?:get|test|import|measure|compare|resolve|read)-/;

// The properties of an item that give its path again: (Get-Item x).FullName
const PATH_MEMBER = /^(?:fullname|pspath|path|providerpath)$/i;
// The methods of a text that give the path again: (Join-Path $a $b).Replace('\\', '/')
const PATH_TEXT_METHOD = /^(?:tostring|trim(?:start|end)?|to(?:lower|upper)(?:invariant)?|replace)$/i;
const ITEM_GETTER = /^(?:get-item|get-childitem|gi|gci|ls|dir)$/;

// What the members of a ( ) make of the 'path' or the 'item' it gives: a 'path' or an 'item' again, a 'write' of it, or a
// 'value' that names nothing (.Length). .Replace(a, b) moves a file onto an item, but only changes a text.
function memberResult(members, given) {
  let result = given;
  for (const name of members.replace(/\[[^\]]*\]/g, '').match(/\w+/g) || []) {
    const isText = result !== 'item' && PATH_TEXT_METHOD.test(name);
    if (!isText && ITEM_WRITE_METHOD.test(`.${name}(`)) return 'write';
    if (result === 'value' || isText) continue;
    result = PATH_MEMBER.test(name) || /^tostring$/i.test(name) ? 'path' : 'value';
  }
  return result;
}

// True when what takes a path a ( ) builds may write it. The nearest command decides, with the path as its next argument
// (Copy-Item x ( ) writes it, Copy-Item ( ) x reads it); a keyword, an assignment, a cast, a call that only makes a text and
// a command that only shows the name hand it on. Get-Item and the like hand on the items it names: to a method
// ((Get-Item ( )).Delete()), and to a pipe, whose next command is marked as fed with a guard (checkInstalledGuards).
function pathMayBeWritten(command, start) {
  const { takers, ownPipe } = pathTakers(command, start);
  const feed = consumer => {
    if (consumer) consumer.fedGuardNames = true;
  };
  feed(ownPipe);
  let given = 'path';
  for (const { before: words, members, after, pipe } of takers) {
    given = memberResult(members, given);
    if (given === 'write' || given === 'value') return given === 'write';
    if (POWERSHELL_ASSIGNMENT_OPS.has(words[1])) words.splice(0, 2);
    while (words.length > 0 && (STATEMENT_KEYWORDS.has(words[0].toLowerCase()) || POWERSHELL_GROUP_KEYWORDS.has(words[0].toLowerCase())
      || POWERSHELL_CAST_WORD.test(words[0]))) {
      if (/(?:file|directory|system)info\]$/i.test(words.shift())) given = 'item';
    }
    if (words.length > 0) {
      const [first, ...args] = words;
      const name = commandName(first);
      if (DOTNET_READ_CALL.test(first)) return false;
      // (.CopyTo( is a method, .\x.ps1 a program)
      if (EXPRESSION_START.test(first) || /^\.(?!\.?[\\/])/.test(first)) {
        if (WRITE_CODE.test(first) || /\.(?:copyto|moveto)$/i.test(first)) return true;
      } else if (name !== 'return' && !NAME_SHOWERS.has(name)) {
        const use = guardUse(name, [...args, '_', ...after], [args.length], 'powershell');
        if (use !== 'names') return use === 'write' && !READING_VERB.test(name);
        given = ITEM_GETTER.test(name) ? 'item' : 'path';
      }
    }
    feed(pipe);
  }
  return false;
}

// What may stand before the command of a PowerShell expression: if (, return (, $s =, [xml]$x =, [bool](
const EXPRESSION_HEAD = /^(?:[\s(]+|(?:if|elseif|while|until|switch|return)(?=[\s(])|(?:\[[a-z][\w.]*(?:\[\])?\])?\$[\w:]+\s*=|\[[a-z][\w.]*(?:\[\])?\](?=[\s(]))*/i;
// A variable that may name the folder: this client's own config dir variable, and one no program of the line gets (local d=...,
// readonly D=...). What a command does with it is checked where the command uses it.
function namesInVariable(words, index, start, dialect) {
  if (dialect === 'powershell') return index === 0 && POWERSHELL_ASSIGNMENT_OPS.has(words[1]);
  const variable = /^([A-Za-z_]\w*)=/.exec(words[index])?.[1];
  if (!variable) return false;
  const isExported = words[start] === 'export' || words.slice(start + 1).some(word => /^-\w*x/.test(word)) || process.env[variable] !== undefined;
  if (index < start || (DECLARE_COMMANDS.has(words[start]) && isExported)) return variable === lib.client.configDirEnv;
  return DECLARE_COMMANDS.has(words[start]);
}

// A folder that holds guard files (agents/, Codex' rules/): moving or deleting it takes them away, and a copy or move into
// it replaces those with the name of a file it brings (a folder or a glob may bring any). Its names in a pipe are guards.
function checkGuardFolders({ name, args, start, isChecked, directories, optionsOf }, command, context) {
  if (name === null) return;
  const destinations = folderDestinationIndexes(name, args, context.dialect);
  const feedsNames = PIPE_LINKS.has(command.after) && guardUse(name, args, [], context.dialect) === 'names';
  // (each word looked up costs time: only what copies, moves, deletes or lists)
  if (!FOLDER_MOVE_COMMANDS.has(name) && destinations.size === 0 && !feedsNames) return;
  const isFolder = index => isChecked(start + 1 + index) && Boolean(foreign.guardFolderOfWord(args[index], directories, optionsOf(args[index])));
  const named = [...args.keys()].filter(isFolder);
  if (named.length === 0) return;
  const emptiesTarget = name === 'rsync' && args.some(arg => arg.startsWith('--del'));
  const taken = named.find(index => (destinations.has(index) ? emptiesTarget : FOLDER_MOVE_COMMANDS.has(name)));
  if (taken !== undefined) refuseGuard(args[taken], `${name} takes the guard files in it away`);
  const target = named.find(index => destinations.has(index));
  const replaces = (source, index) => {
    if (destinations.has(index) || /^-/.test(source)) return false;
    const fileName = lastPathName(source);
    return /[*?[{$]/.test(fileName) || !fileName.includes('.') || Boolean(foreign.guardRootOfWord(`${args[target]}/${fileName}`, directories, optionsOf(source)));
  };
  const source = target === undefined ? undefined : args.find(replaces);
  if (source !== undefined) refuseGuard(`${args[target]}/${lastPathName(source)}`, `${name} writes it`);
  if (feedsNames) context.guardNamesFed = true;
}

const lastPathName = file => file.replace(/[\\/]+$/, '').split(/[\\/]/).pop();

// The installed guards are never written, moved, deleted or linked by a shell command, in any mode: what pathScope
// lists (redirect targets, checked words, the joined path, the concatenated texts and an interpreter's
// code) are compared with them, and a command that names one passes only when it reads it (guardUse). Names printed
// into a pipe pass only to readers; into a $( ), a variable or an outer command of a ( ) expression only to a reader.
// The guard whose name a word of a command holds through a quoted "$( )" that prints it (rm "$(dirname ~/.x/hooks/cc)"), or
// through a variable set from one (d="$(realpath ~/.x/hooks)"; rm -r "$d"); undefined for any other word.
function guardPrintedInto(token, context) {
  const printer = (token.bodies || []).find(body => context.guardPrinters.has(body));
  if (printer) return context.guardPrinters.get(printer);
  if (context.guardVariables.size === 0) return undefined;
  const names = [...token.value.matchAll(/\$\{?(\w+)/g)].map(match => match[1].toLowerCase());
  return context.guardVariables.get(names.find(name => context.guardVariables.has(name)));
}

// d="$(realpath ~/.x/hooks)" and $d = "$(Resolve-Path ~/.x/hooks)": a later command that takes the variable takes the guard;
// a new value ends that.
function recordGuardVariables(command, start, context) {
  if (context.guardPrinters.size === 0) return;
  command.words.slice(0, Math.max(start, 1)).forEach((token, index) => {
    const target = /^(?:([A-Za-z_]\w*)=|\$(\w+)(?:=|$))/.exec(token.value);
    if (!target) return;
    const name = (target[1] || target[2]).toLowerCase();
    const next = command.words.slice(index + 1, index + 3).find(({ value }) => value !== '=');
    const printed = guardPrintedInto(token, context) || (target[2] && next ? guardPrintedInto(next, context) : undefined);
    if (printed) context.guardVariables.set(name, printed);
    else context.guardVariables.delete(name);
  });
}

function checkInstalledGuards(scope, command, context) {
  const { name, args, words, start, isChecked, directories, optionsOf, joinedPath, concatenation, codes } = scope;
  const fedNames = (context.guardNamesFed && PIPE_LINKS.has(command.before)) || command.fedGuardNames;
  context.guardNamesFed = false;
  if (context.guardItemsInBlock) checkGuardItemsInBlock(command, name, args, words, start, context);
  // (a word is asked for more than once, and each answer looks at the disk)
  const guards = new Map();
  const guardOf = candidate => {
    if (!guards.has(candidate)) {
      guards.set(candidate, foreign.guardRootIn(candidate) || foreign.guardRootOfWord(candidate, directories, optionsOf(candidate)));
    }
    return guards.get(candidate);
  };
  for (const target of command.redirectTargets) {
    if (guardOf(target)) refuseGuard(target, 'the redirect writes it');
  }
  checkFolderWrites(scope, context);
  checkGuardFolders(scope, command, context);
  // [IO.File]::ReadAllText("$HOME\x") is one word: a read when the call is one
  if (start < words.length && DOTNET_READ_WORD.test(words[start])) return;
  const namedIndexes = [];
  let shown = null;
  const ownCode = CODE_INTERPRETERS.has(name) ? interpreterCode(name, args) : { index: -1 };
  const codeIndex = ownCode.index >= 0 ? start + 1 + ownCode.index : -1;
  // a word with spaces is a text (a --note, a message), not one path: only an interpreter's code is searched as text
  const namesGuard = (word, index) => {
    if (index === codeIndex) return guardOf(ownCode.text);
    return /\s/.test(word) ? foreign.guardRootOfWord(word, directories, optionsOf(word)) : guardOf(word);
  };
  const subcommands = subcommandIndexes(name, args);
  words.forEach((word, index) => {
    // the program a command runs is executed, not written (but a .NET call word holds its arguments)
    if (!isChecked(index) || subcommands.includes(index - start - 1) || (index === start && !word.includes('(')) || namesInVariable(words, index, start, context.dialect) || !namesGuard(word, index)) return;
    namedIndexes.push(index > start ? index - start - 1 : -1);
    shown = shown || word;
  });
  if (context.guardPrinters.size > 0) {
    command.words.slice(start + 1).forEach((token, index) => {
      const printed = guardPrintedInto(token, context);
      if (!printed || !isChecked(start + 1 + index)) return;
      namedIndexes.push(index);
      shown = shown || printed;
    });
    recordGuardVariables(command, start, context);
  }
  if (joinedPath && guardOf(joinedPath)) {
    namedIndexes.push(0);
    shown = shown || joinedPath;
  }
  const namedCode = codes.find(code => guardOf(code));
  if (namedCode && writesInCode(name, namedCode)) refuseGuard(namedCode, `${name} runs code that writes it`);
  const relativePath = relativePathInCode(scope, context, foreign.guardRootOfWord, true);
  if (relativePath) refuseGuard(relativePath, `${name} runs code that writes it, in the folder of a cd`);
  const sedTarget = name === 'sed' ? sedWrittenGuard(args) : undefined;
  if (sedTarget) refuseGuard(sedTarget, 'its sed script writes it');
  // the chain's first command: Get-Content(Join-Path ... and $s = Get-Content(... give get-content
  const outerName = commandName(concatenation.chain.replace(EXPRESSION_HEAD, '').split(/[\s()]+/).find(Boolean) || '');
  const outerReads = GUARD_CONTENT_READERS.has(outerName) || DOTNET_READ_CALL.test(outerName);
  const namedText = concatenation.texts.find(text => guardOf(text));
  if (namedText && (!outerReads || WRITE_CODE.test(namedText))) refuseGuard(namedText, `${outerName} may write it`);
  const builtPath = context.dialect === 'powershell' ? builtPathTexts(command, name, start, context).find(guardOf) : undefined;
  if (builtPath && pathMayBeWritten(command, start)) refuseGuard(builtPath, 'the command that gets it from the ( ) may write it');
  if (fedNames) {
    // the names a command before it printed into the pipe: this command gets them as its input
    const use = name === null ? 'read' : guardUse(name, args, [-1], context.dialect);
    if (use === 'write') refuseGuard(`${name} (fed the guard's names by the pipe)`, `${name} may write what it is given`);
    if (PIPE_LINKS.has(command.after)) context.guardNamesFed = true;
    else context.printedGuard = context.printedGuard || "the guard's names";
    // Where-Object { ... }, Sort-Object { ... }: the script block gets each item as $_
    if (command.after === '{' && context.dialect === 'powershell') {
      const first = statementStart(command);
      context.guardItemsInBlock = { depth: command.groupDepth, keepsItem: Boolean(powershellAssignment(first.words)) };
    }
  }
  // a plain assignment: its value is checked where a command uses it
  if (namedIndexes.length === 0 || name === null) return;
  if (concatenation.chained) {
    // inside a ( ) of a PowerShell expression: the outer command decides what happens to the value, which the inner
    // one is (a path as its first word) or prints (Join-Path, Resolve-Path)
    const innerWrites = !guardOf(words[start]) && guardUse(name, args, namedIndexes, context.dialect) === 'write';
    if (innerWrites || !outerReads || WRITE_CODE.test(concatenation.chain)) refuseGuard(shown, `${outerName} may write it`);
    return;
  }
  const use = guardUse(name, args, namedIndexes, context.dialect, command.words.slice(start + 1));
  if (use === 'write') refuseGuard(shown, `${name} writes, moves, deletes or links it`);
  if (use !== 'names') return;
  if (PIPE_LINKS.has(command.after)) {
    context.guardNamesFed = true;
  } else if (command.after === ')' && readsMember(command.next) && !SUBSTITUTION_OPENERS.has(command.before)
    && !assignsOutput(words, start, context.dialect)) {
    // (Get-Item <guard>).Length: a property of the item is read, its name is not handed on
  } else if (SUBSTITUTION_OPENERS.has(command.before) || GROUP_LINKS.has(command.after) || command.after === 'mixed'
    || assignsOutput(words, start, context.dialect)) {
    refuseGuard(shown, `the names ${name} prints are handed on`);
  } else {
    // in a quoted "$( )" the command around it gets them (analyzeSubstitution)
    context.printedGuard = context.printedGuard || shown;
  }
}

// Commands that only delete what they name: a deleted settings file turns no switch on.
const DELETE_ONLY_COMMANDS = new Set(['rm', 'del', 'erase', 'remove-item', 'ri', 'rmdir', 'rd', 'unlink']);
// git subcommands that leave the working file as it is: they stage, commit or delete it, or ask about it.
const GIT_INDEX_SUBCOMMANDS = new Set(['add', 'stage', 'commit', 'rm', 'check-ignore']);
const MOVE_COMMANDS = new Set(['mv', 'move-item', 'mi', 'move']);

// True when a git command does not change the content of the files it names: the index commands, git restore --staged
// (no --worktree), git reset with no --hard, --merge or --keep, and git mv away from the named file (its source).
function gitLeavesFilesAlone(args, namedIndexes, context) {
  const subcommandIndex = gitSubcommandIndex(args);
  const subcommand = args[subcommandIndex];
  const options = args.slice(subcommandIndex + 1);
  if (GIT_INDEX_SUBCOMMANDS.has(subcommand)) return true;
  if (subcommand === 'restore') {
    return options.some(option => option === '--staged' || option === '-S') && !options.some(option => option === '--worktree' || option === '-W');
  }
  if (subcommand === 'reset') return !options.some(option => ['--hard', '--merge', '--keep'].includes(option));
  if (subcommand !== 'mv') return false;
  const destinations = copyDestinationIndexes('cp', options, context.dialect);
  return !namedIndexes.some(index => destinations.has(index - subcommandIndex - 1));
}

// True when a command writes the switch settings files it names at these argument indexes: as guardUse says, but a
// delete, git add/commit/rm/check-ignore, and a copy or move away from it leave its content alone.
function writesSwitchSettings(name, args, namedIndexes, context) {
  if (DELETE_ONLY_COMMANDS.has(name)) return false;
  if (name === 'git' && gitLeavesFilesAlone(args, namedIndexes, context)) return false;
  if (MOVE_COMMANDS.has(name)) {
    const copyName = name === 'mv' && context.dialect !== 'powershell' ? 'cp' : 'copy-item';
    const destinations = copyDestinationIndexes(copyName, args, context.dialect);
    return namedIndexes.some(index => destinations.has(index));
  }
  return guardUse(name, args, namedIndexes, context.dialect) === 'write';
}

// What joins the parts of a path in code: join('.x', 'a.json'), Path('.x') / 'a.json'
const CODE_PATH_JOINT = /(['"`])\s*\)?\s*[,/]\s*[rbf]?(['"`])/g;
const namesSwitchFileInCode = code => [code, code.replace(CODE_PATH_JOINT, '/')].some(foreign.namesSwitchFile);

// client.json guardSwitches: a project's settings file wins over the user's, so a shell command that writes one
// (yq -i, sed -i, cp onto it, a redirect, interpreter code) may turn a switch on in a form checkGuardSwitches cannot
// see in its text (yq ".disableAllHooks = true"); the edit tool checks the switch. The same goes for the project's
// config.toml of a client with tomlGuardSwitches (Codex's features.hooks = false). Reading it, copying it away,
// deleting, staging and committing it stay allowed.
function checkSwitchSettingsWrites(scope, command, context) {
  const switches = [...(lib.client.guardSwitches || []), ...(lib.client.tomlGuardSwitches || []).map(key => `${key} = false`)];
  if (switches.length === 0) return;
  const refuse = text => {
    const shown = text.length > FOREIGN_WORD_SHOWN ? `${text.slice(0, FOREIGN_WORD_SHOWN)}...` : text;
    stop(`a shell command writes ${shown}, where ${switches.join(' or ')} switches every hook off`,
      `the ${TOOL_NAMES.edit} tool (it checks the switch)`);
  };
  // cd .claude && sed -i ... settings.json: the name is relative to a folder the line may be in
  const isSwitchFile = word => foreign.isSwitchFile(word) || (/^[\w.][^:]*\.(?:json|toml)$/i.test(word)
    && runFolders(context).some(folder => foreign.isSwitchFile(`${folder}/${word}`)));
  const target = command.redirectTargets.find(isSwitchFile);
  if (target) refuse(target);
  const { name, args, words, start, isChecked, codes } = scope;
  if (name === null) return;
  const writingCode = [...codes, ...(CODE_INTERPRETERS.has(name) ? [interpreterCode(name, args).text] : [])]
    .find(text => namesSwitchFileInCode(text) && writesInCode(name, text));
  if (writingCode) refuse(writingCode);
  // $f -eq '.codex/config.toml', if ($changed -contains $f), foreach ($f in 'a', '.codex/config.toml')
  if (context.dialect === 'powershell' && !command.afterAmpersand && words[start].startsWith('$')
    && (/^in$/i.test(args[0]) || GROUP_OPERATOR.test(args[0]))) return;
  const namedIndexes = [];
  words.forEach((word, index) => {
    if (index > start && isChecked(index) && isSwitchFile(word)) namedIndexes.push(index - start - 1);
  });
  // cp settings.local.json .claude/: the copy has the name of its source
  const destinations = folderDestinationIndexes(name, args, context.dialect);
  const copied = [...destinations].flatMap(at => args.filter((arg, index) => !destinations.has(index)).map(arg => `${args[at]}/${lastPathName(arg)}`));
  if (copied.some(isSwitchFile)) refuse(copied.find(isSwitchFile));
  if (namedIndexes.length > 0 && writesSwitchSettings(name, args, namedIndexes, context)) refuse(args[namedIndexes[0]]);
}

// Commands that move or delete whole folders, and those that copy or archive them: a folder that holds another
// client's folder takes it along (mv ~/.config x moves OpenCode's config, tar -C ~ -czf x.tgz .config copies it), and
// one that holds this client's config dir moves or deletes the guards in it.
const FOLDER_MOVE_COMMANDS = new Set([...MOVE_COMMANDS, 'rename-item', 'ren', 'rni', 'rm', 'rmdir', 'rd', 'del', 'erase',
  'remove-item', 'ri']);
const FOLDER_COPY_COMMANDS = new Set(['cp', ...POWERSHELL_COPY_COMMANDS, 'robocopy', 'xcopy', 'rsync', 'tar', 'bsdtar',
  'zip', '7z', 'compress-archive']);
// robocopy and xcopy switches (/E, /MIR, /XD:x), which are no paths
const WINDOWS_COPY_COMMANDS = new Set(['robocopy', 'xcopy']);
const WINDOWS_SWITCH = /^\/[a-z0-9]+(?::\S*)?$/i;

// The argument indexes a copy or move writes to (its destination), which may hold anything.
function folderDestinationIndexes(name, args, dialect) {
  if (MOVE_COMMANDS.has(name)) {
    return copyDestinationIndexes(name === 'mv' && dialect !== 'powershell' ? 'cp' : 'copy-item', args, dialect);
  }
  if (name === 'cp' || POWERSHELL_COPY_COMMANDS.has(name)) return copyDestinationIndexes(name, args, dialect);
  const lastIsDestination = name === 'rsync' || name === 'scp';
  if (!WINDOWS_COPY_COMMANDS.has(name) && !lastIsDestination) return new Set();
  const paths = [...args.keys()].filter(index => !args[index].startsWith('-') && !WINDOWS_SWITCH.test(args[index]));
  if (paths.length < 2) return new Set();
  return new Set([lastIsDestination ? paths[paths.length - 1] : paths[1]]);
}

// A move, copy, archive or delete of a folder that holds another client's folder (the home folder only for a move or
// delete), or of a folder above this client's config dir, is refused; its destination is not checked. A reading with
// candidate values (checkCandidateReading) looks only for the config dir.
function checkFoldersHoldingRoots(scope, context, checksForeign = true) {
  const { name, args, start, isChecked, directories } = scope;
  const movesOrDeletes = FOLDER_MOVE_COMMANDS.has(name);
  if (!movesOrDeletes && !FOLDER_COPY_COMMANDS.has(name) && name !== 'unzip') return;
  const destinations = folderDestinationIndexes(name, args, context.dialect);
  const configDir = lib.configDir();
  args.forEach((arg, index) => {
    const isSwitch = arg.startsWith('-') || (WINDOWS_COPY_COMMANDS.has(name) && WINDOWS_SWITCH.test(arg));
    if (isSwitch || destinations.has(index) || !isChecked(start + 1 + index)) return;
    const folder = foreign.directoryOf(arg, directories);
    if (!folder) return;
    const root = checksForeign ? foreign.foreignRootBelow(folder, !movesOrDeletes) : null;
    if (root) {
      stop(`${arg} may hold ${root}, which belongs to another agent client`, 'name only the files or folders of this task inside it');
    }
    const aboveConfigDir = configDir && foreign.isWithin(configDir, folder) && !foreign.isWithin(folder, configDir);
    if (movesOrDeletes && aboveConfigDir) refuseGuard(arg, `${name} moves or deletes the folder that holds the config dir`);
  });
  if (checksForeign) checkFoldersLanding(scope, destinations);
}

// cp -r dist/.x ~/, unzip t.zip '.x/*' -d ~: a folder put into home under the name of a client's folder there is merged into
// it, guards and settings included. (rsync's dist/.x/ puts what it holds there, not the folder.)
function checkFoldersLanding({ name, args, start, isChecked, directories }, destinations) {
  const targets = name === 'unzip' ? directoryOptionValues(name, args) : [...destinations].map(index => args[index]?.replace(/^(?:-[a-zA-Z]*t|--target-directory=|-\w+:)(?=.)/, ''));
  const configDir = lib.configDir();
  for (const target of targets.filter(Boolean)) {
    const folder = foreign.directoryOf(target, directories);
    if (!folder) continue;
    args.forEach((arg, index) => {
      const isContent = name === 'rsync' && /[\\/]$/.test(arg);
      if (arg.startsWith('-') || arg === target || destinations.has(index) || isContent || !isChecked(start + 1 + index)) return;
      const parts = arg.replace(/,$/, '').split(/[\\/]/).filter(Boolean);
      const landed = path.posix.join(folder, (name === 'unzip' ? parts[0] : parts.at(-1)) || '.');
      if (configDir && landed !== folder && foreign.isWithin(configDir, landed)) refuseGuard(arg, `${name} puts it over the config dir ${landed}`);
      if (landed !== folder && foreign.foreignRootOfWord(landed, [])) refuseForeign(arg);
    });
  }
}

// A folder that holds keys (~/.ssh, ~/.aws), or one above it, is not copied, packed or sent: its keys go along.
function refuseKeyFolder(word, directories) {
  const folder = foreign.directoryOf(word, directories);
  if (folder && lib.secrets.holdsKeyFolder(folder)) {
    stop(`never copy or send a folder that holds keys or tokens: ${word}`, 'name only the files without secrets in it (~/.ssh/config, ~/.ssh/id_ed25519.pub)');
  }
}

const KEY_FOLDER_COPY_COMMANDS = new Set([...FOLDER_COPY_COMMANDS, 'scp', '7za', '7zz']);
const SCP_VALUE_FLAGS = new Set(['-c', '-D', '-F', '-i', '-J', '-l', '-o', '-P', '-S', '-X']);
const SFTP_UPLOAD = /^\s*-?(?:put|mput|reput)\s+(.+)$/gim;

// The folders a copy, archive or upload command reads, and the files an sftp batch sends.
function checkKeyFoldersCopied({ name, args, start, isChecked, directories }, command, context) {
  if (name === 'sftp') {
    const uploads = codeOnInput(command).flatMap(text => [...text.matchAll(SFTP_UPLOAD)].flatMap(match => match[1].trim().split(/\s+/)));
    uploads.map(word => word.replace(/^["']|["']$/g, '')).filter(word => !word.startsWith('-')).forEach(word => {
      refuseSecretWord(word, context);
      refuseKeyFolder(word, directories);
    });
    return;
  }
  if (!KEY_FOLDER_COPY_COMMANDS.has(name)) return;
  const destinations = folderDestinationIndexes(name, args, context.dialect);
  const tar = name === 'tar' || name === 'bsdtar' ? tarRoles(args) : null;
  if (tar && (tar.mode === 'extract' || tar.mode === 'list')) return;
  const valueFlags = name === 'scp' ? SCP_VALUE_FLAGS : name === 'rsync' ? RSYNC_VALUE_FLAGS : new Set();
  args.forEach((arg, index) => {
    const isSource = tar ? tar.roles.get(index) === 'member' : !arg.startsWith('-') && !valueFlags.has(args[index - 1]) && !destinations.has(index);
    if (isSource && isChecked(start + 1 + index)) refuseKeyFolder(arg, directories);
  });
}

// After cd, Set-Location or pushd, relative words are resolved against the new folder, the start folder and every
// folder the line changed to before (the cd may have failed, run in a subshell, or a cd -, popd or Pop-Location may
// go back); kept for the rest of the command line, nested shells included. The newest folder comes last: the next
// relative cd starts from it.
function recordDirectoryChange(command, context) {
  recordGitFolder(command, context);
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, context.dialect);
  const name = start < words.length ? commandName(words[start]) : null;
  if (!DIRECTORY_COMMANDS.has(name)) return;
  // cmd's cd /d <dir> also changes the drive: /d is a switch, not the target (a lone cd /d is Git Bash's D: drive)
  const allArgs = command.words.slice(start + 1);
  const args = allArgs.length > 1 ? allArgs.filter(token => token.value.toLowerCase() !== '/d') : allArgs;
  const target = directoryChangeTarget(args, context.dialect);
  // a bare cd goes home; cd - and an unreadable target leave the folders as they are
  if (target === undefined && args.length > 0) return;
  const latest = context.pathDirectories.slice(-1);
  if (target) recordCandidateDirectories(target, latest, context);
  const texts = target === undefined ? [''] : directoryTargetTexts(target, context.dialect);
  const directories = texts.map(text => foreign.directoryOf(text, latest)).filter(Boolean);
  if (directories.length === 0) {
    context.inUnknownFolder = true;
    return;
  }
  const cdPathDirectories = name === 'cd' && target !== undefined ? cdPathTargets(target.value, latest, context) : [];
  const added = [...new Set([...directories, ...cdPathDirectories])];
  context.pathDirectories = [...context.pathDirectories.filter(folder => !added.includes(folder)), ...added];
}

// context.settledFolder: the folder the shell is in for sure after cd <folder>; or a newline, for the files the line writes; null when
// the cd may fail, may not run, or goes where the hook cannot read. (After cd <folder> && context.cwd has it.) It keeps the written
// spelling, as context.cwd does, so ; and && get the same answer.
function recordSettledFolder(command, unexpanded, context) {
  const followsMkdir = command.before === '&&' && context.afterMkdir === unexpanded;
  const isSure = surelyRuns(followsMkdir ? { ...command, beforeOperators: [] } : command, context);
  recordFoldersMade(command, isSure, context);
  const name = commandName(command.words[0]?.value || '');
  const words = command.words.map(token => token.value);
  const programName = commandName(words[commandStart(words, null, context.dialect)] || '');
  if (programName === 'set' && context.dialect === 'posix') recordStopOnError(isSure, words.slice(1), context);
  if (![name, programName].some(word => DIRECTORY_COMMANDS.has(word) || UNKNOWN_DIRECTORY_COMMANDS.has(word))) return;
  const folder = CD_COMMANDS.has(name) && context.dialect !== 'cmd' && isSure && !CD_CHANGED.test(context.raw)
    && !(LOOP_OR_TRAP.test(context.raw) && [...context.raw.matchAll(DIRECTORY_CHANGE_WORD)].length > 1) ? cdFolder(command, context) : null;
  const isThere = folder !== null && !context.definesFunction && (stopsWhenItFails(command, context) || context.madeFolders.has(folder.full)
    || (isFolder(folder.full) && !context.removedPaths.some(removed => removed === null || foreign.isWithin(folder.full, removed))));
  context.settledFolder = isThere ? folder.written : null;
}

const CD_COMMANDS = new Set(['cd', 'chdir', 'set-location', 'sl']);
// an alias or a trap may change what cd does, or where the shell is
const CD_CHANGED = /\b(?:alias|set-alias|new-alias|sal|nal|trap)\b/i;
// the second round of a loop starts where a cd in the first one went
const LOOP_OR_TRAP = /\b(?:for|foreach|while|until|do|select)\b|%\s*\{/i;
const DIRECTORY_CHANGE_WORD = /(?<![\w.-])(?:cd|chdir|pushd|popd|set-location|sl|push-location|pop-location|eval|source)(?![\w.-])|(?:^|[;&|({\n]|\b(?:do|then|else))\s*\.\s/gi;

// True for a statement of the line itself: in no branch, loop, group or pipe, and after no && or ||.
const surelyRuns = (command, context) => context.candidateBlocks.length === 1 && !mayNotSetVariables(command, context);

// The folder a relative cd leads to from `folder`, in its spelling; null when .. would take away the ~ or $TEMP it starts with.
function folderBelow(folder, relative) {
  const from = lib.normalizeSlashes(folder);
  const [root] = from.split('/');
  const joined = path.posix.normalize(`${from}/${relative}`);
  return !/^[~$%]/.test(root) || joined === root || joined.startsWith(`${root}/`) ? joined : null;
}

// The folder a cd goes to: { full, written }, the full path and the spelling of the line; null when the hook cannot read it.
function cdFolder(command, context) {
  const target = directoryChangeTarget(command.words.slice(1), context.dialect);
  const texts = target ? directoryTargetTexts(target, context.dialect) : [];
  if (texts.length !== 1) return null;
  const alone = foreign.directoryOf(texts[0], []);
  if (alone === null && (context.settledFolder === null || mentionsCdPath(context.raw))) return null;
  const full = alone ?? foreign.directoryOf(texts[0], [foreign.directoryOf(context.settledFolder, [])].filter(Boolean));
  if (full === null || /[*?[\]{}$%`]/.test(full)) return null;
  const typed = lib.normalizeSlashes(texts[0]);
  if (alone !== null) return { full, written: typed };
  return { full, written: folderBelow(context.settledFolder, typed) };
}

// cd <folder> || exit 1; and set -e; cd <folder>; end the script when the cd fails.
function stopsWhenItFails(command, context) {
  if (context.dialect !== 'posix') return false;
  const endsStatement = link => link === undefined || link === null || link === ';' || link === '\n';
  if (command.after !== '||') return context.stopsOnError && endsStatement(command.after);
  const { next } = command;
  return Boolean(next) && next.words[0]?.value === 'exit' && next.words.length <= 2 && next.redirectTargets.length === 0 && /^\d*$/.test(next.words[1]?.value || '')
    && endsStatement(next.after);
}

function recordStopOnError(isSure, args, context) {
  const turns = sign => args.some((arg, index) => new RegExp(`^\\${sign}[a-zA-Z]*e`).test(arg) || (new RegExp(`^\\${sign}[a-zA-Z]*o$`).test(arg) && args[index + 1] === 'errexit'));
  if (turns('+')) context.stopsOnError = false;
  else if (turns('-') && isSure) context.stopsOnError = true;
}

// context.madeFolders: what mkdir -p (New-Item -ItemType Directory) of a sure statement made; removedPaths: what the line deleted
// or moved away, null for a path the hook cannot read; afterMkdir: the command after that mkdir, sure to run after its && too.
function recordFoldersMade(command, isSure, context) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, context.dialect);
  const name = commandName(words[start] || '');
  const args = words.slice(start + 1);
  const folderOf = arg => foreign.directoryOf(arg, context.pathDirectories.slice(-1));
  const operands = args.filter(arg => !arg.startsWith('-'));
  if (FOLDER_MOVE_COMMANDS.has(name)) {
    const removed = operands.length === 0 ? [null] : operands.map(arg => (/[*?[{]/.test(arg) ? null : folderOf(arg)));
    context.removedPaths.push(...removed);
    context.madeFolders = new Set([...context.madeFolders].filter(folder => !removed.some(gone => gone === null || foreign.isWithin(folder, gone))));
  }
  const powershell = context.dialect === 'powershell';
  const makesFolders = powershell ? ['mkdir', 'md'].includes(name) || (['new-item', 'ni'].includes(name) && operands.some(arg => /^directory$/i.test(arg)))
    : name === 'mkdir' && args.some(arg => /^-[a-zA-Z]*p|^--parents$/.test(arg));
  context.afterMkdir = null;
  if (!makesFolders || start > 0 || !isSure) return;
  context.afterMkdir = command.next;
  operands.map(folderOf).filter(Boolean).forEach(folder => context.madeFolders.add(folder));
}

function isFolder(folder) {
  try {
    return fs.statSync(folder).isDirectory();
  } catch {
    return false;
  }
}

// context.gitFolders: where a git command after this one works, for the listing of what it stages. Only the folder the
// last cd goes to; one the hook cannot read (cd "$(git rev-parse --show-toplevel)", cd "$root", popd) leaves it as it was.
function recordGitFolder(command, context) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, context.dialect);
  if (start >= words.length || !DIRECTORY_COMMANDS.has(commandName(words[start]))) return;
  const target = directoryChangeTarget(command.words.slice(start + 1).filter(token => token.value.toLowerCase() !== '/d'), context.dialect);
  if (!target || target.value === '-') return;
  const texts = Array.isArray(target.candidates) ? target.candidates : directoryTargetTexts(target, context.dialect);
  const folders = texts.filter(text => !/\$\(|`/.test(text)).map(text => foreign.directoryOf(text, context.gitFolders)).filter(Boolean);
  if (folders.length > 0) context.gitFolders = [...new Set(folders.map(toWindowsPath))];
}

// context.copiedFiles: the files a cp or mv puts somewhere, as { source, destination }, for a git add after it: git cannot list
// a file that is not there yet. A copy of a whole folder or of names by a pattern is not followed.
function recordCopiedFiles(command, context) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, context.dialect);
  const name = start < words.length ? commandName(words[start]) : null;
  if (name !== 'cp' && !POWERSHELL_COPY_COMMANDS.has(name) && !MOVE_COMMANDS.has(name)) return;
  const args = words.slice(start + 1);
  const destinations = copyDestinationIndexes(name === 'mv' ? 'cp' : name.replace(/^(?:move-item|mi|move)$/, 'copy-item'), args, context.dialect);
  const [destinationIndex] = destinations;
  // (-Destination (Join-Path ...): the value is no word of this command)
  if (destinations.size !== 1 || args[destinationIndex] === undefined) return;
  const destination = args[destinationIndex].replace(/^(?:--target-directory=|-[a-zA-Z]*t(?=.)|-[a-zA-Z]+:)/, '');
  const sources = args.filter((arg, index) => index !== destinationIndex && !arg.startsWith('-'));
  for (const folder of context.gitFolders) {
    const absolute = text => path.resolve(folder, toWindowsPath(text));
    context.copiedFiles.push(...sources.map(source => ({ source: absolute(source), destination: absolute(destination) })));
  }
}

// The folders a cd goes to for the values its variables may hold (context.candidates), for the secret, guard and git
// checks; the other clients' folders are not looked for in them.
function recordCandidateDirectories(target, latest, context) {
  if (!Array.isArray(target.candidates)) return;
  const folders = target.candidates.filter(text => !/[*?[]/.test(text)).map(text => foreign.directoryOf(text, latest)).filter(Boolean);
  context.candidateDirectories = [...new Set([...context.candidateDirectories, ...folders])];
}

// The word a cd, Set-Location or Push-Location goes to: the value of -Path or -LiteralPath (spelled out, a prefix or
// an alias, glued on as -Path:../x too), else the first word that is no parameter; undefined when there is none.
function directoryChangeTarget(args, dialect) {
  if (dialect !== 'powershell') return args.find(token => !token.value.startsWith('-'));
  for (let index = 0; index < args.length; index++) {
    const value = args[index].value;
    const colon = value.indexOf(':');
    const name = (colon > 0 ? value.slice(0, colon) : value).toLowerCase();
    if (!isLocationParameter(name)) continue;
    if (colon < 0 || colon === value.length - 1) return args[index + 1];
    return { ...args[index], value: value.slice(colon + 1), refs: [], variants: null, unresolved: false };
  }
  return args.find(token => !token.value.startsWith('-'));
}

// Set-Location's and Push-Location's folder parameters: -Path (from -pat: -pa is -PassThru too), -LiteralPath and its
// aliases -LP and -PSPath.
function isLocationParameter(name) {
  if (name.length >= 4 && '-path'.startsWith(name)) return true;
  if (name.length >= 2 && '-literalpath'.startsWith(name)) return true;
  return name === '-lp' || (name.length >= 3 && '-pspath'.startsWith(name));
}

// The texts a cd target may stand for: each value of a for-loop variable (for d in a b; do cd "$d"), the target with
// the fixed text of its $( ) put in (cd "$(printf %s ../keys)", printf formats filled in), else the word as it is.
function directoryTargetTexts(token, dialect) {
  if (token.variants) return token.variants;
  const refs = token.refs || [];
  if (!token.unresolved || refs.length === 0 || refs.some(ref => ref.kind !== 'substitution')) return [token.value];
  let text = '';
  let cursor = 0;
  for (const ref of refs) {
    const output = ref.offset < cursor ? null : literalOutput(ref.body, dialect, true);
    if (output === null) return [token.value];
    text += token.value.slice(cursor, ref.offset) + output;
    cursor = ref.offset + ref.length;
  }
  return [text + token.value.slice(cursor)];
}

// CDPATH=~ cd .codex: with CDPATH set in the line, bash's cd looks for a relative target (not ./x, ../x or /x) in each
// CDPATH folder first. The folders it may land in; a CDPATH value the hook cannot read is refused.
function cdPathTargets(target, latest, context) {
  if (context.dialect !== 'posix' || !mentionsCdPath(context.raw) || /^(\.\.?(\/|$)|[\\/~$%]|[a-z]:)/i.test(target)) return [];
  const values = [...context.raw.matchAll(CDPATH_ASSIGNMENT)].map(match => match[1] ?? match[2] ?? match[3]);
  const entries = values.flatMap(value => value.split(/:(?![\\/])/));
  const texts = entries.map(entry => (entry === '' ? target : `${entry}/${target}`));
  // the folder cd lands in is the word as cd reads it: another client's folder is refused as cd ~/.x is
  const foreignText = texts.find(text => foreign.foreignRootOfWord(text, latest));
  if (foreignText) refuseForeign(foreignText);
  const directories = texts.map(text => foreign.directoryOf(text, latest));
  const assignments = (context.raw.match(/\bCDPATH=/g) || []).length;
  if (values.length === 0 || values.length < assignments || directories.includes(null)) {
    stop('cd with CDPATH set to folders the hook cannot read may land anywhere', 'cd with the full path, without CDPATH');
  }
  return directories;
}

// The variable that starts at `offset` of a word: { name, length }, or { length, complex: true } for a form the hook
// does not follow (${x:-y}, ${#x}, PowerShell $x.Path and $x[0] outside quotes); null when no variable starts there.
// An item of a list (${a[0]}, ${a[@]}, $a[0]) also has `list`, the list's name, and `itemLength`, the length with the
// index; a bash form with an operator has `expansion` (foreign.parameterExpansion).
function variableAt(value, offset, dialect, quoted) {
  const rest = value.slice(offset);
  if (rest.startsWith('${')) {
    const close = rest.indexOf('}');
    if (close < 0) return { length: rest.length, complex: true };
    const inner = rest.slice(2, close);
    const simple = dialect === 'powershell' ? /^[^}]+$/.test(inner) : /^[A-Za-z_]\w*$/.test(inner);
    if (simple) return { name: inner, length: close + 1 };
    const expansion = dialect === 'posix' ? foreign.parameterExpansion(rest, 0) : null;
    if (!expansion) return { length: close + 1, complex: true };
    const { name, index, operator, length } = expansion;
    return { length, complex: true, expansion, list: index !== '' && operator === '' ? name : undefined, itemLength: length };
  }
  if (dialect === 'powershell') {
    const match = /^\$((?:env:|script:|global:|local:)?[A-Za-z_]\w*)/i.exec(rest);
    if (!match) return null;
    const member = quoted ? null : /^(?:\.[A-Za-z_]|\[(?:[^\]]*\])?)/.exec(rest.slice(match[0].length));
    if (!member) return { name: match[1], length: match[0].length };
    return { length: match[0].length, complex: true, list: member[0].startsWith('[') ? match[1] : undefined,
      itemLength: match[0].length + member[0].length };
  }
  const match = /^\$([A-Za-z_]\w*|[0-9@*#?$!-])/.exec(rest);
  return match ? { name: match[1], length: match[0].length } : null;
}

// What a variable of the command line stands for: { value } for one set to literal text earlier in the line (and
// bash's default IFS), { readable: true } for a variable of the system the hook leaves as written ($HOME, $env:TEMP),
// else {} (computed: set from a command, or not set in this line at all). A for-loop variable gives { values } for a
// list of literal words, { globs } for a list with glob words (its value is unknown, but matches one of them).
function variableValue(name, context, dialect) {
  const key = dialect === 'powershell' ? `ps:${name.toLowerCase()}` : name;
  const followed = !context.unknownValues.has(dialect) && !context.ambiguousVariables.has(key);
  if (!followed && (context.knownValues.has(key) || (dialect === 'posix' && name === 'IFS'))) return {};
  if (context.knownValues.has(key)) {
    const value = context.knownValues.get(key);
    if (Array.isArray(value)) return { values: value };
    // a PowerShell list ($a = @('reset', '--hard')) stands as its items joined by commas
    if (value !== null && typeof value === 'object' && value.list) return { value: value.list.join(','), list: value.list };
    if (value !== null && typeof value === 'object') return { globs: value.globs };
    return value === null ? {} : { value };
  }
  if (dialect === 'posix' && name === 'IFS') return { value: DEFAULT_IFS };
  const plain = name.toLowerCase().replace(/^(?:env|script|global|local):/, '');
  if (READABLE_VARIABLES.has(plain) || /^env:/i.test(name)) return { readable: true };
  return {};
}

// mktemp -d /tmp/x/run.XXXX makes and prints a path in the folder its template names; null without a template, or with a flag
// (-t, -p, --tmpdir) that puts it elsewhere.
function mktempTemplate(args) {
  const [template, ...others] = args.filter(arg => !/^-[dqu]+$/.test(arg));
  return template && others.length === 0 && !template.startsWith('-') ? template : null;
}

// $(cygpath -u "$TEMP") prints the temp folder, unless the line has set the variable itself; null for any other body.
const CYGPATH_TEMP = /^\s*cygpath(?:\s+-[amuw]+)*\s+"?\$\{?(TEMP|TMP)\}?"?\s*$/;
function tempFolderOutput(body, context) {
  const [, name] = CYGPATH_TEMP.exec(body) || [];
  return name && variableValue(name, context, 'posix').value === undefined ? `$${name}` : null;
}

// The literal output of a substitution body that only prints fixed text (echo git, printf push, Write-Output x),
// trailing line breaks dropped as bash drops them; null for any other body. A printf with a format or several words
// is read only when `fillsPrintfFormats` asks for it (a folder a cd goes to: more folders are only more checks).
function literalOutput(body, dialect, fillsPrintfFormats = false) {
  const { tokens, substitutions } = lex(body, dialect);
  if (substitutions.length > 0 || tokens.some(token => token.type !== 'word')) return null;
  const words = tokens.filter(token => token.type === 'word');
  if (words.length === 0 || words.some(token => token.refs.length > 0 || token.braces)) return null;
  const name = commandName(words[0].value);
  const args = words.slice(1).map(token => token.value);
  // printf -- -D prints -D
  if (name === 'mktemp' && dialect === 'posix') return mktempTemplate(args);
  const printfOperands = name === 'printf' && args[0] === '--' ? args.slice(1) : args;
  if (name === 'printf' && !fillsPrintfFormats && (printfOperands.length !== 1 || printfOperands[0].includes('%'))) return null;
  const text = producerText(name, args);
  return text === null ? null : text.replace(/\n+$/, '');
}

// The text echo, printf, Write-Output or Write-Host prints for these arguments; null for another command, or when an
// escape the hook does not read (\x70, \165, \c) may change it: echo -e and printf turn them into other characters.
function producerText(name, args) {
  if (!SHELL_TEXT_PRODUCERS.has(name)) return null;
  if (name === 'printf') return printfText(args);
  // echo takes only leading -n, -e and -E groups as flags and prints any other word (echo --hard); Write-Output and
  // Write-Host take -Parameters
  let flagCount = 0;
  if (name === 'echo') while (flagCount < args.length && /^-[neE]+$/.test(args[flagCount])) flagCount++;
  const flags = args.slice(0, flagCount);
  const printed = name === 'echo' ? args.slice(flagCount)
    : args.filter(arg => !(arg.startsWith('-') && arg.length > 1));
  const text = printed.join(' ');
  const interpretsEscapes = name === 'echo' && flags.some(flag => flag.includes('e'));
  if (interpretsEscapes && UNREAD_ESCAPE.test(text)) return null;
  return applyTextEscapes(text);
}

// The text printf prints. A format with %s, %b or %q is filled with the arguments, once per group of arguments it
// takes, as printf repeats it; any other directive (%d, %5s, %c) gives null. A format with none is read with its
// arguments joined, as before. printf -v NAME sets a variable and prints nothing; after -- no word is an option.
function printfText(args) {
  if (args[0] === '-v') return '';
  const operands = args[0] === '--' ? args.slice(1) : args;
  if (operands.length === 0) return '';
  const [format, ...values] = operands;
  const directives = [...format.matchAll(PRINTF_DIRECTIVE)];
  const valueDirectives = directives.filter(match => match[0] !== '%%');
  if (valueDirectives.length === 0) {
    const printed = args[0] === '--' ? operands : operands.filter(arg => !(arg.startsWith('-') && arg.length > 1));
    const text = printed.join(' ').replace(/%%/g, '%');
    return UNREAD_ESCAPE.test(text) ? null : applyTextEscapes(text);
  }
  if (valueDirectives.some(match => !PRINTF_TEXT_DIRECTIVES.has(match[0]))) return null;
  if (UNREAD_ESCAPE.test(format.replace(PRINTF_DIRECTIVE, ''))) return null;
  const passes = Math.max(1, Math.ceil(values.length / valueDirectives.length));
  let output = '';
  let next = 0;
  for (let pass = 0; pass < passes; pass++) {
    let cursor = 0;
    for (const match of directives) {
      output += applyTextEscapes(format.slice(cursor, match.index));
      cursor = match.index + match[0].length;
      // a missing argument prints as empty text
      const value = match[0] === '%%' ? '%' : printfValue(match[0], next < values.length ? values[next] : '');
      if (match[0] !== '%%') next++;
      if (value === null) return null;
      output += value;
    }
    output += applyTextEscapes(format.slice(cursor));
    // a long format repeated for many arguments: more text than a command may hold is not read
    if (output.length > MAX_COMMAND_BYTES) return null;
  }
  return output;
}

// The text one printf directive prints for its argument; null for a %b escape the hook does not read.
function printfValue(directive, value) {
  if (directive === '%q') return shellQuoted(value);
  if (directive === '%b') return UNREAD_ESCAPE.test(value) ? null : applyTextEscapes(value);
  return value;
}

// One word with each expansion the hook can read put in: a variable set to literal text earlier in the line, a
// substitution that prints literal text. { value, fields, changed, unresolved, variants }: value is the word with
// the known values put in (a for-loop variable kept as written); fields are the words bash makes of it, splitting
// only the unquoted expansions; unresolved when an expansion stays unknown, the split uses an IFS other than bash's
// default, or the for-loop values make too many combinations; variants lists every value the word takes when it
// holds for-loop variables (one value per loop pass for every reference to the same variable).
function resolveWord(token, context, dialect) {
  const splat = splatName(token, dialect);
  if (splat) return splatValue(token, splat, context);
  const pieces = [];
  let cursor = 0;
  let changed = false;
  let unresolved = false;
  // PowerShell: the items of a list variable that is the whole unquoted word (git $a hands each item on)
  let items;
  const addLiteral = text => pieces.push({ text, splits: false });
  for (const ref of token.refs || []) {
    if (ref.offset < cursor) continue;
    addLiteral(token.value.slice(cursor, ref.offset));
    cursor = ref.offset;
    // only an unquoted expansion splits, also in a word quoted elsewhere ($x"")
    const splits = dialect === 'posix' && !ref.quoted;
    if (ref.kind === 'substitution') {
      const output = literalOutput(ref.body, dialect) ?? tempFolderOutput(ref.body, context);
      const written = token.value.slice(ref.offset, ref.offset + ref.length);
      pieces.push(output === null ? { text: written, splits: false } : { text: output, splits });
      changed = changed || output !== null;
      unresolved = unresolved || output === null;
      cursor = ref.offset + ref.length;
      continue;
    }
    const variable = variableAt(token.value, ref.offset, dialect, ref.quoted);
    if (!variable) continue;
    const known = variable.complex ? {} : variableValue(variable.name, context, dialect);
    const written = token.value.slice(ref.offset, ref.offset + variable.length);
    if (known.values) pieces.push({ text: written, loop: variable.name, values: known.values, splits });
    else pieces.push(known.value === undefined ? { text: written, splits: false } : { text: known.value, splits });
    if (known.list && !ref.quoted && ref.offset === 0 && variable.length === token.value.length) items = known.list;
    changed = changed || known.value !== undefined;
    unresolved = unresolved || (known.value === undefined && !known.readable && !known.values);
    cursor = ref.offset + variable.length;
  }
  addLiteral(token.value.slice(cursor));
  const value = pieces.map(piece => piece.text).join('');
  const splitter = splitPattern(context, pieces);
  if (splitter === null) unresolved = true;
  const fields = splitter === null ? [value] : wordFields(pieces, splitter, {});
  const loopNames = [...new Set(pieces.filter(piece => piece.loop).map(piece => piece.loop))];
  if (loopNames.length === 0) return { value, fields, splitUnknown: splitter === null, changed, unresolved, variants: null, items };
  // count the combinations before making them: one per pass of every loop variable
  const combinations = loopNames.reduce((count, name) => count * pieces.find(piece => piece.loop === name).values.length, 1);
  if (combinations > MAX_LOOP_VALUES || splitter === null) {
    return { value, fields, splitUnknown: splitter === null, changed, unresolved: true, variants: null,
      tooManyLoopValues: combinations > MAX_LOOP_VALUES && !unresolved };
  }
  let passes = [{}];
  loopNames.forEach(name => {
    const values = pieces.find(piece => piece.loop === name).values;
    passes = passes.flatMap(pass => values.map(loopValue => ({ ...pass, [name]: loopValue })));
  });
  const variantFields = passes.map(pass => wordFields(pieces, splitter, pass));
  // a loop value the shell splits into more words is not followed: the word stays unknown
  if (variantFields.some(words => words.length !== 1)) return { value, fields, splitUnknown: splitter === null, changed, unresolved: true, variants: null };
  return { value, fields, splitUnknown: splitter === null, changed, unresolved, variants: variantFields.map(words => words[0]) };
}

// The variable of a PowerShell splat (@name); null for any other word.
const splatName = (token, dialect) => (dialect === 'powershell' && !token.quoted && POWERSHELL_SPLAT.exec(token.value)?.[1]) || null;

// PowerShell's splat @name of a variable the line set to a list or a text ($f = @('x', '.env'); Get-Content @f
// reads both): its items as the command's arguments, as resolveWord gives them; the word as written (a computed word,
// see COMPUTED_WORD) when the value is unknown.
function splatValue(token, name, context) {
  const known = variableValue(name, context, 'powershell');
  const value = known.value === undefined ? token.value : known.value;
  return { value, fields: [value], splitUnknown: false, changed: known.value !== undefined, unresolved: false, variants: null,
    items: known.list };
}

// The characters bash splits unquoted expansions at: bash's default IFS (also when IFS is unset in the line), or the
// characters of an IFS set to literal text (IFS=, splits at commas; IFS= splits nowhere); null when the word has an
// unquoted expansion and IFS is computed.
function splitPattern(context, pieces) {
  if (!pieces.some(piece => piece.splits)) return DEFAULT_IFS_SPLIT;
  const ifs = variableValue('IFS', context, 'posix');
  if (ifs.value === undefined) return null;
  if (ifs.value === DEFAULT_IFS) return DEFAULT_IFS_SPLIT;
  if (ifs.value === '') return NO_SPLIT;
  return new RegExp(`${characterClass(ifs.value)}+`);
}

// A pattern's source for one of these characters (no character: matches nothing).
const characterClass = chars => (chars === '' ? '(?:(?!))'
  : `[${[...chars].map(char => `\\u${char.charCodeAt(0).toString(16).padStart(4, '0')}`).join('')}]`);

// The words bash makes of a word's pieces: the text of an unquoted expansion splits at the IFS characters, literal
// and quoted text never does; `pass` gives the for-loop variables their values. Empty words from a split are dropped.
function wordFields(pieces, splitter, pass) {
  const fields = [''];
  let split = false;
  pieces.forEach(piece => {
    const text = piece.loop && pass[piece.loop] !== undefined ? pass[piece.loop] : piece.text;
    if (!piece.splits) {
      fields[fields.length - 1] += text;
      return;
    }
    const parts = text.split(splitter);
    if (parts.length > 1) split = true;
    fields[fields.length - 1] += parts[0];
    parts.slice(1).forEach(part => fields.push(part));
  });
  return split ? fields.filter(Boolean) : fields;
}

// bash's brace expansion of one word ({git,x}, file{,.bak}, {a..c}); a ${...} inside the word is no brace group.
// Null when it makes more than foreign.MAX_BRACE_ALTERNATIVES words.
function braceExpansions(value) {
  const parameters = [];
  const masked = value.replace(/\$\{[^}]*\}/g, match => {
    parameters.push(match);
    return `\u0000${parameters.length - 1}\u0000`;
  });
  const alternatives = foreign.braceAlternatives(masked);
  if (alternatives.truncated) return null;
  return alternatives.map(alternative => alternative.replace(/\u0000(\d+)\u0000/g, (match, index) => parameters[Number(index)]));
}

function stopTooManyAlternatives() {
  stop(`a {...} group has more than ${foreign.MAX_BRACE_ALTERNATIVES} alternatives to check`, 'write the words out');
}

// True for a bash word whose variables all keep the value of the environment: none is set in the line, no file was
// sourced, and no $( ) stands in it.
function readsOnlyEnvironment(token, context) {
  if (context.unknownValues.has('posix') || token.refs.some(ref => ref.kind === 'substitution')) return false;
  const names = [...token.value.matchAll(/\$\{?([A-Za-z_]\w*)/g)].map(match => match[1]);
  return !token.value.includes('$(') && !token.value.includes('`') && names.every(name => !context.knownValues.has(name)
    && !context.ambiguousVariables.has(name) && !context.candidates.has(name));
}

// The command's words as the shell will run them, as far as the hook can read them: variables set to literal text
// earlier in the line and substitutions that print literal text put in (bash then splits an unquoted result into
// words, so $IFS splits too), and bash's brace expansion. A word whose expansion stays unknown is marked unresolved.
// A PowerShell assignment target ($x = ...) and a PowerShell variable as the command name without & stay as written.
function expandCommandWords(command, context, dialect) {
  if (dialect === 'cmd') return command;
  const assigns = dialect === 'powershell' && command.words.length > 1 && POWERSHELL_ASSIGNMENT_OPS.has(command.words[1].value);
  let changed = false;
  const words = [];
  command.words.forEach((token, index) => {
    const keep = index === 0 && dialect === 'powershell' && (assigns || !command.afterAmpersand);
    // (a PowerShell splat @name has no ref of the lexer: resolveWord reads it)
    const isSplat = splatName(token, dialect) !== null;
    const hasRefs = !keep && ((token.refs && token.refs.length > 0) || isSplat);
    const expandsBraces = dialect === 'posix' && token.braces;
    if (!hasRefs && !expandsBraces) {
      words.push(token);
      return;
    }
    const resolved = hasRefs ? resolveWord(token, context, dialect)
      : { value: token.value, fields: [token.value], changed: false, unresolved: false, variants: null };
    const candidates = resolved.unresolved || resolved.variants || (isSplat && !resolved.changed) ? candidateTexts(token, context, dialect) : null;
    // SUDO=; $SUDO git push: an unquoted variable that is empty gives no word
    if (dialect === 'posix' && !token.quoted && resolved.value === '' && !resolved.unresolved && !resolved.variants) {
      changed = true;
      return;
    }
    let values = resolved.fields;
    let sampled = false;
    if (expandsBraces) {
      let expanded = values.map(braceExpansions);
      // too many alternatives: a number range stands as a * for every word it makes (git push{,{1..100}} is checked
      // as git push push*, cat id_ed{1..30000} as cat id_ed*); a group that still makes too many words is refused
      if (expanded.some(alternatives => alternatives === null)) {
        sampled = true;
        expanded = values.map(value => {
          const sample = foreign.numberRangeGlob(value);
          return sample === value ? null : braceExpansions(sample);
        });
        if (expanded.some(alternatives => alternatives === null)) stopTooManyAlternatives();
      }
      values = expanded.flat();
    }
    // loop values are followed in one word only; a word the shell splits or brace-expands as well stays unknown
    const variants = values.length === 1 && !sampled ? resolved.variants : null;
    const unresolved = resolved.unresolved || sampled || (resolved.variants !== null && values.length > 1);
    // IFS set to computed text: bash may split the word anywhere
    const splitUnknown = Boolean(resolved.splitUnknown);
    // the loop values make more combinations than are checked: the word is literal text, just too many texts
    const tooManyLoopValues = Boolean(resolved.tooManyLoopValues);
    if (!resolved.changed && values.length === 1 && values[0] === token.value) {
      const marked = unresolved || variants || candidates;
      const fromEnvironment = unresolved && hasRefs && dialect === 'posix' && readsOnlyEnvironment(token, context);
      words.push(marked ? { ...token, fromEnvironment, unresolved, variants, splitUnknown, tooManyLoopValues, candidates, candidatesOf: token } : token);
      if (marked) changed = true;
      return;
    }
    changed = true;
    // (the lexer's list items of the word as written no longer fit its value: a list variable gives its own)
    values.forEach((value, at) => words.push({ ...token, value, refs: [], braces: false, unresolved, variants, splitUnknown,
      sampled, tooManyLoopValues, afterGroup: token.afterGroup && at === 0, items: values.length === 1 ? resolved.items : undefined,
      candidates: at === 0 ? candidates : null, candidatesOf: token }));
  });
  // the words as written keep the asks a computed word gets (analyzeCommand): a value the hook reads only adds checks
  return changed ? { ...command, words, writtenWords: command.writtenWords || command.words } : command;
}

// The variables a statement sets for the rest of the command line (context.knownValues): to its literal value, or to
// null (computed) when the value comes from a command, an expansion the hook cannot read, read, for or a +=.
// A statement that may not run, or runs in a subshell or child scope, leaves its variables unknown afterwards: one
// after || or && or in a pipe, one sent to the background, one inside ( ), $( ), { } or a block, and every statement of
// text a command in such a place runs (eval, Invoke-Expression).
function mayNotSetVariables(command, context) {
  const before = command.beforeOperators || [];
  const endsWith = (command.endOperators || command.afterOperators || [])[0];
  return context.uncertainRun || command.groupDepth > 0 || !before.every(operator => SURE_RUN_OPERATORS.has(operator))
    || RUNS_APART_OPERATORS.has(endsWith);
}

// The text of a PowerShell word with the known values and paths of its variables put in; what the hook cannot read stays as
// written ("$t\run-$(Get-Date)" is $env:TEMP\x\run-$(Get-Date)), as it does in a path written in place. null for a loop's value.
function writtenPathOf(token, context) {
  if (!token.refs || token.refs.length === 0) return token.value;
  const { value, variants } = resolveWord(token, context, 'powershell');
  if (variants) return null;
  return value.replace(/\$(?:\{([A-Za-z_]\w*)\}|([A-Za-z_]\w*))(?![\w:])/g, (written, braced, plain, index) => {
    const key = `ps:${(braced || plain).toLowerCase()}`;
    const isMember = !token.quoted && /^[.[]/.test(value.slice(index + written.length));
    const isFollowed = !context.unknownValues.has('powershell') && !context.ambiguousVariables.has(key) && !isMember;
    return (isFollowed && context.knownValues.get(`${key} path`)) || written;
  });
}

// The path Join-Path, a + chain, [IO.Path]::Combine or one text in quotes gives; null for any other value.
function builtPathOf(tokens, context) {
  const texts = tokens.map(token => writtenPathOf(token, context));
  if (tokens.length === 0 || texts.includes(null)) return null;
  const combined = /^\[(?:system\.)?io\.path\]::(?:combine|join)\(([\s\S]*?)\)?$/i.exec(texts.join(' '));
  if (!combined && tokens.length === 1 && tokens[0].quoted && !DOTNET_FILE_LISTING.test(texts[0])) return texts[0];
  if (/^join-path$/i.test(texts[0])) return joinPathText('join-path', texts.slice(1));
  if (tokens.every((token, index) => index % 2 === 0 || (token.value === '+' && !token.quoted)) && tokens.length % 2 === 1) {
    return texts.filter((text, index) => index % 2 === 0).join('');
  }
  if (!combined) return null;
  // (Combine starts again at a part that is a whole path)
  const parts = combined[1].split(',').map(part => part.trim());
  return parts.slice(parts.findLastIndex((part, index) => index === 0 || /^(?:[a-z]:|[\\/~$])/i.test(part))).join('/');
}

// $delay = 5
const PLAIN_NUMBER = /^[+-]?\d+(?:\.\d+)?$/;

function recordKnownValues(command, context, dialect) {
  const words = command.words;
  if (words.length === 0) return;
  const values = words.map(token => token.value);
  const uncertain = mayNotSetVariables(command, context);
  const name = commandName(values[commandStart(values, null, dialect)] || '');
  if (dialect === 'powershell') {
    // Set-Variable, . ./script.ps1 and the like set variables the hook does not follow
    if (POWERSHELL_VARIABLE_COMMANDS.has(name) || values[0] === '.') context.unknownValues.add('powershell');
    const assignment = powershellAssignment(withoutTargetType(words));
    if (!assignment) return;
    const { target, operator } = assignment;
    const valueTokens = withoutCast(assignment.valueTokens);
    // $p.x = 'v' and $p[0] = 'v' set a member or an item, not a variable the hook reads
    if (/[.[]/.test(target)) return;
    // (Resolve-Path ~).Path stands as an unquoted ~ (the lexer's home substitution), and so does $HOME
    const single = operator === '=' && valueTokens.length === 1 && !GROUP_OPENERS.has(command.after) && !uncertain;
    const home = single && !valueTokens[0].quoted && POWERSHELL_HOME_VARIABLE.test(valueTokens[0].value);
    const literal = single && !valueTokens[0].unresolved
      && (valueTokens[0].quoted || valueTokens[0].value === '~' || PLAIN_NUMBER.test(valueTokens[0].value))
      && !DOTNET_FILE_LISTING.test(valueTokens[0].value);
    // $a = @('reset', '--hard'): the literals of the group right after the = (the group is the next command);
    // $a = 'reset', '--hard': a list of quoted literals
    const grouped = operator === '=' && valueTokens.length === 0 && command.after === '@(' && !uncertain
      && command.afterOperators[0] === '@(' ? arrayLiteralValue(command.next) : null;
    const listed = operator === '=' && !uncertain && !GROUP_OPENERS.has(command.after) ? quotedListValue(valueTokens) : null;
    const known = home ? '~' : listed || (literal ? valueTokens[0].value : grouped);
    const key = `ps:${target.toLowerCase().replace(/^\{|\}$/g, '')}`;
    context.knownValues.set(key, known);
    // $log = Join-Path $env:TEMP 'x': no literal value, but its text says which folder it is in (writtenPathOf)
    const isPath = operator === '=' && known === null && !uncertain && !GROUP_OPENERS.has(command.after);
    context.knownValues.set(`${key} path`, isPath ? builtPathOf(valueTokens, context) : null);
    return;
  }
  if (dialect !== 'posix') return;
  // source and . run a file in this shell; declare -n makes a name stand for another variable
  const namesReference = DECLARE_COMMANDS.has(name) && values.some(value => /^-[A-Za-z]*n/.test(value));
  // declare "${n:-x}=push", export $(cat vars): a name the hook does not see as written
  const writtenValues = (command.writtenWords || words).map(token => token.value);
  const computedName = DECLARE_COMMANDS.has(name) && writtenValues.slice(writtenValues.indexOf(name) + 1)
    .some(value => !value.startsWith('-') && !/^[A-Za-z_]\w*(?:\+?=|$)/.test(value));
  if (name === 'source' || name === '.' || namesReference || computedName) context.unknownValues.add('posix');
  // do for y in c d; then x=1: the statement after its keywords
  let keywords = 0;
  while (keywords < values.length - 1 && STATEMENT_KEYWORDS.has(values[keywords]) && values[keywords] !== 'builtin') keywords++;
  const statement = words.slice(keywords);
  const statementValues = values.slice(keywords);
  const first = statementValues[0];
  let assignments = [];
  if (statementValues.every(value => ASSIGNMENT.test(value))) assignments = statement;
  else if (DECLARE_COMMANDS.has(first)) assignments = statement.slice(1).filter(token => /^[A-Za-z_]\w*\+?=/.test(token.value));
  else if (VARIABLE_READ_COMMANDS.has(first)) statementValues.slice(1).filter(word => /^[A-Za-z_]\w*$/.test(word)).forEach(word => context.knownValues.set(word, null));
  else if (first === 'for' && /^[A-Za-z_]\w*$/.test(statementValues[1] || '')) {
    context.knownValues.set(statementValues[1], uncertain ? null : forLoopValues(statement) || forLoopGlobs(statement));
  }
  else if (first === 'unset') statementValues.slice(1).forEach(word => context.knownValues.delete(word));
  assignments.forEach(token => {
    // (a[0]=x changes a part of a, as a+=x does)
    const [, variable, append, value] = /^([A-Za-z_]\w*)((?:\[[^\]]*\])?\+?)=([\s\S]*)$/.exec(token.value);
    const glued = command.after === '$(' && token === words[words.length - 1] && !token.substituted;
    // after then, do or else the assignment may not run (the variable keeps a value from before the line)
    // a=(git push) sets an array: its words are not followed
    const array = !token.quoted && value.startsWith('(');
    const computed = append || token.unresolved || token.variants || glued || uncertain || keywords > 0 || array;
    context.knownValues.set(variable, computed ? null : value);
  });
}

// The variables the command line may set in more than one place, or in a way the hook does not follow (printf -v,
// read, getopts, ${x:=v}, foreach): their value stays unknown wherever they are used. Read from the whole text, nested
// shell text included, so an assignment in a function body, a loop or a branch counts wherever it runs. PowerShell
// names are keyed ps:<lower case>.
function ambiguousVariables(raw) {
  const counts = new Map();
  const ambiguous = new Set();
  const count = key => counts.set(key, (counts.get(key) || 0) + 1);
  for (const match of raw.matchAll(/(?:^|[^\w$.:-])([A-Za-z_]\w*)\+?=/g)) count(match[1]);
  for (const match of raw.matchAll(/\b(?:for|select)\s+([A-Za-z_]\w*)\s+in\b/g)) count(match[1]);
  for (const match of raw.matchAll(/\$\{([A-Za-z_]\w*):?=/g)) count(match[1]);
  for (const match of raw.matchAll(/\$(?:(?:script|global|local|private):)?([A-Za-z_]\w*)\s*[+\-*/%]?=(?!=)/gi)) {
    count(`ps:${match[1].toLowerCase()}`);
  }
  for (const match of raw.matchAll(/\bforeach\s*\(\s*\$([A-Za-z_]\w*)/gi)) ambiguous.add(`ps:${match[1].toLowerCase()}`);
  // a few flags may come before -v (bounded, so a long line stays a linear scan)
  for (const match of raw.matchAll(/\bprintf\s+(?:\S+\s+){0,4}?-v\s*["']?([A-Za-z_]\w*)/g)) ambiguous.add(match[1]);
  for (const match of raw.matchAll(/\bgetopts\s+\S+\s+([A-Za-z_]\w*)/g)) ambiguous.add(match[1]);
  for (const match of raw.matchAll(/\b(?:read|mapfile|readarray)\b([^;&|\n)]*)/g)) {
    match[1].split(/\s+/).filter(word => /^[A-Za-z_]\w*$/.test(word)).forEach(word => ambiguous.add(word));
  }
  counts.forEach((total, key) => {
    if (total > 1) ambiguous.add(key);
  });
  return ambiguous;
}

// The known values of a nested text: its own changes over its parent's values, which it leaves as they are (a copy
// per nested text made long lines with many $( ) slow).
class LayeredValues {
  constructor(parent) {
    this.parent = parent;
    this.own = new Map();
    this.removed = new Set();
  }

  has(key) {
    return this.own.has(key) || (!this.removed.has(key) && this.parent.has(key));
  }

  get(key) {
    if (this.own.has(key)) return this.own.get(key);
    return this.removed.has(key) ? undefined : this.parent.get(key);
  }

  set(key, value) {
    this.own.set(key, value);
    this.removed.delete(key);
    return this;
  }

  delete(key) {
    const had = this.has(key);
    this.own.delete(key);
    this.removed.add(key);
    return had;
  }

  // All values as they are now, in a map of their own.
  copy() {
    const all = copyOfValues(this.parent);
    this.removed.forEach(key => all.delete(key));
    this.own.forEach((value, key) => all.set(key, value));
    return all;
  }
}

const copyOfValues = values => (values instanceof LayeredValues ? values.copy() : new Map(values));

// Runs a nested text (bash -c, pwsh -Command, $( ), a wrapper's command) with its own layer of the known values and of
// the candidates: what it sets ends with its process or subshell.
function withOwnKnownValues(context, run) {
  const { knownValues, candidates } = context;
  context.knownValues = new LayeredValues(knownValues);
  context.candidates = new LayeredValues(candidates);
  try {
    run();
  } finally {
    Object.assign(context, { knownValues, candidates });
  }
}

// --- Candidate values (context.candidates) ---
// The asks need a value that is sure, so context.knownValues holds nothing for a variable set in a branch, a function or a
// loop, set twice, or holding a bash array. The checks that refuse by path need the opposite: every literal text the
// variable may hold by now. `candidates` keeps that list per variable, and checkCandidateReadings runs those checks
// once more with each text in place. It only adds refusals; the asks never read it, and neither do the checks for the
// other clients' folders.

const candidateKey = (name, dialect) => (dialect === 'powershell' ? `ps:${name.toLowerCase().replace(/^(?:script|global|local|private):/, '')}` : name);

// A list of candidate texts, each once. Above MAX_CANDIDATE_TEXTS a sample stands for them (sampledTexts).
function uniqueCandidates(texts) {
  const unique = withoutRepeats(texts);
  if (unique.length <= MAX_CANDIDATE_TEXTS) return unique;
  const kept = sampledTexts(unique);
  return kept.length > MAX_SAMPLED_TEXTS ? TOO_MANY_CANDIDATES : kept;
}

// The texts that stand for a long list: the shortest and the longest one, and for each part of them (a word, a value
// after = or :) the shortest text with that part. Nine flags that may each be added (args="$args --x") make 512 texts
// of ten parts. Each is a text the variable may hold, so a message that mentions .env is still read as a message, and a
// part that is a file name on its own keeps its text.
function sampledTexts(unique) {
  const byLength = [...unique].sort((one, other) => one.length - other.length);
  const kept = new Set([byLength[0], byLength[byLength.length - 1]]);
  const seen = new Set();
  for (const text of byLength) {
    for (const part of text.split(CANDIDATE_PART_SEPARATORS)) {
      if (part && !seen.has(part)) kept.add(text);
      seen.add(part);
    }
  }
  // (in their order: words with the same variable are read with their texts of the same number)
  return unique.filter(text => kept.has(text));
}

// Each text once. Plain numbers count as one text (a counter names no other file than its first value does), and so do
// more than MAX_LOOP_VALUES single letters, so {1..500} and {a..z} stay one candidate.
function withoutRepeats(texts) {
  const countsAsOne = [/^\d+$/];
  if (new Set(texts.filter(text => /^[A-Za-z]$/.test(text))).size > MAX_LOOP_VALUES) countsAsOne.push(/^[A-Za-z]$/);
  const unique = new Set();
  const counted = new Set();
  for (const text of texts) {
    const kind = countsAsOne.find(pattern => pattern.test(text));
    if (!counted.has(kind)) unique.add(text);
    if (kind) counted.add(kind);
  }
  return [...unique];
}

// A list of candidate texts may hold names that came from a pipe, an input or a listing. Its `fed` maps each of them to
// what the command line itself puts around it ("$PWD/$_": "$PWD/"), so a command that only passes such a name on is told
// from one with a value the line set (checkCandidateReadings). The part is the text itself when nothing fed is in it.
const ownPart = (texts, text) => texts.fed?.get(text) ?? text;
const ownParts = texts => texts.map(text => [text, ownPart(texts, text)]);

// Marks the fed texts of a list from [text, own part] pairs. A text the line also gives itself is not fed.
function withOwnParts(texts, pairs) {
  if (texts === TOO_MANY_CANDIDATES) return texts;
  const own = new Set(pairs.filter(([text, part]) => text === part).map(([text]) => text));
  const fed = new Map();
  for (const [text, part] of pairs) {
    const earlier = fed.get(text);
    // (two different parts: none is sure)
    if (earlier && part && earlier !== part) own.add(text);
    if (!earlier) fed.set(text, part);
  }
  own.forEach(text => fed.delete(text));
  return fed.size > 0 ? Object.assign(texts, { fed }) : texts;
}

// A list with each text changed, its fed texts still marked.
const changedTexts = (texts, change) => (texts === TOO_MANY_CANDIDATES ? texts
  : withOwnParts(texts.map(change), ownParts(texts).map(pair => pair.map(change))));

const joinedParts = parts => parts.join('');

// The texts `join` makes of one text from each list (null for none), in every combination. Above MAX_CANDIDATE_TEXTS
// combinations, as many as put each text in place once: "$dir/$name" over two long lists still names each folder and
// each file. (A pair only the skipped combinations make is not seen.)
function combinedTexts(lists, join) {
  if (lists.includes(TOO_MANY_CANDIDATES)) return TOO_MANY_CANDIDATES;
  const ways = lists.reduce((count, texts) => count * texts.length, 1);
  const textsOf = rows => rows.map(join).filter(text => text !== null);
  const partsOf = rows => (lists.some(texts => texts.fed)
    ? rows.map(row => [join(row), join(row.map((text, at) => ownPart(lists[at], text))) ?? '']) : []);
  if (ways <= MAX_CANDIDATE_TEXTS) {
    const rows = lists.reduce((all, texts) => all.flatMap(row => texts.map(text => [...row, text])), [[]]);
    return withOwnParts(uniqueCandidates(textsOf(rows)), partsOf(rows));
  }
  const rows = Array.from({ length: Math.max(...lists.map(texts => texts.length)) }, (_, at) => lists.map(texts => texts[at % texts.length]));
  return withOwnParts(uniqueCandidates(textsOf(rows)), partsOf(rows));
}

// The candidates of a variable by now; null when the hook knows none. `asText`: in quotes, where the names of a listing
// are one text ("$files").
function candidatesOfVariable(name, context, dialect, asText = false) {
  const known = variableValue(name, context, dialect);
  if (known.list) return known.list;
  if (known.value !== undefined) return [known.value];
  const held = context.candidates.get(candidateKey(name, dialect));
  return heldCandidates((asText && held?.asText) || held, context);
}

// The texts a word may stand for, with the values its variables hold or may hold put in. An unknown part stays: a
// variable as written, a $( ) as $(...), because the literal end is what names the file ("$root/.env"). null for a word
// with no known part.
function candidateTexts(token, context, dialect) {
  const splat = splatName(token, dialect);
  if (splat) return candidatesOfVariable(splat, context, dialect);
  const lists = [['']];
  let cursor = 0;
  let hasKnownPart = false;
  // (parts with one text stay one list)
  const add = choices => {
    const last = lists[lists.length - 1];
    if (last.length === 1 && choices.length === 1 && !last.fed && !choices.fed) lists[lists.length - 1] = [last[0] + choices[0]];
    else lists.push(choices);
  };
  for (const ref of token.refs || []) {
    if (ref.offset < cursor) continue;
    add([token.value.slice(cursor, ref.offset)]);
    const { choices, length } = candidateChoices(token, ref, context, dialect);
    hasKnownPart = hasKnownPart || choices !== null || ref.offset > cursor;
    cursor = ref.offset + length;
    const written = ref.kind === 'substitution' ? COMPUTED_LIST_WORD : token.value.slice(ref.offset, cursor);
    add(choices || [written]);
  }
  add([token.value.slice(cursor)]);
  return hasKnownPart || cursor < token.value.length ? combinedTexts(lists, joinedParts) : null;
}

// What one expansion of a word may stand for: { choices (null: unknown), length (of the expansion in the word) }.
function candidateChoices(token, ref, context, dialect) {
  if (ref.kind === 'substitution') {
    return { choices: candidateOutputs(ref.body, context, dialect), length: ref.length };
  }
  const variable = variableAt(token.value, ref.offset, dialect, ref.quoted);
  if (!variable) return { choices: [''], length: 0 };
  if (dialect === 'powershell' && variable.complex) {
    const [item, name] = POWERSHELL_ITEM_PATH.exec(token.value.slice(ref.offset)) || [];
    if (item) return { choices: candidatesOfVariable(name, context, dialect), length: item.length };
  }
  if (variable.list) return { choices: candidatesOfVariable(variable.list, context, dialect), length: variable.itemLength };
  if (variable.complex) return { choices: expansionTexts(variable.expansion, context), length: variable.length };
  const choices = candidatesOfVariable(variable.name, context, dialect, ref.quoted);
  const written = token.value.slice(ref.offset, ref.offset + variable.length);
  // $HOME and the like stay as written: the path checks read them
  const readable = choices === null && variableValue(variable.name, context, dialect).readable;
  return { choices: readable ? [written] : choices, length: variable.length };
}

// The texts ${NAME<operator>word} may stand for: the values of NAME with the operator applied, and the word where the
// operator can put it (${x:-word} unless x is surely set, ${x:+word}); null when none is known.
function expansionTexts(expansion, context) {
  if (!expansion || expansion.name === null || expansion.index !== '') return null;
  const { name, operator, word } = expansion;
  const held = candidatesOfVariable(name, context, 'posix');
  if (held === TOO_MANY_CANDIDATES) return held;
  if (foreign.ALTERNATE_OPERATORS.has(operator)) return joinedLists([wordTexts(word, context), ['']]);
  if (foreign.DEFAULT_OPERATORS.has(operator)) {
    const isSet = Boolean(variableValue(name, context, 'posix').value);
    return isSet ? held : joinedLists([held || [], wordTexts(word, context)]);
  }
  const valueOf = text => foreign.operatorValue(text, operator, word);
  const texts = (held || []).map(valueOf).filter(value => value !== null);
  return texts.length === 0 ? null : withOwnParts(uniqueCandidates(texts), ownParts(held).map(([text, part]) => [valueOf(text), valueOf(part) ?? '']));
}

// The candidate texts of the word inside a ${x:-word}.
function wordTexts(word, context) {
  const [token] = lex(`"${word.replace(/"/g, '')}"`, 'posix').tokens;
  return token ? partTexts(token, context, 'posix') : [''];
}

// The texts a substitution body may print: the literal output of echo and printf (formats filled in), with the
// candidates of the variables in their arguments ($(printf '%s/.env' "$root")), in PowerShell a lone variable ($($p)), and
// for a command that reads files the names a listing gives ($(git ls-files)); null for any other body.
function candidateOutputs(body, context, dialect) {
  const { tokens } = lex(body, dialect);
  if (tokens.length === 0) return null;
  const isPlain = tokens.every(token => token.type === 'word');
  if (isPlain && dialect === 'powershell' && tokens.length === 1) return candidateTexts(tokens[0], context, dialect);
  const [command, ...args] = tokens;
  const texts = isPlain && command.refs.length === 0 ? candidateLines(commandName(command.value), args, context, dialect) : null;
  if (texts !== null || context.namesUse !== 'reads') return texts;
  const output = outputOfBody(body, context, dialect);
  return output && heldCandidates(candidateOutput(output, context), context);
}

// What echo or printf may print with the candidates of its arguments; null for any other command.
function candidateLines(name, args, context, dialect) {
  if (!SHELL_TEXT_PRODUCERS.has(name)) return null;
  const outputs = combinedTexts(args.map(token => partTexts(token, context, dialect)),
    line => producerText(name, line)?.replace(/\n+$/, '') ?? null);
  return outputs.length === 0 ? null : outputs;
}

// The candidate texts of a word that is a part of a text; the word as written when nothing in it is known.
function partTexts(token, context, dialect) {
  const texts = valueTexts(token, context, dialect);
  return texts.length === 0 ? [token.value] : texts;
}

// The command with the $( ) its line ends with as its last word, or glued to it, when the hook can read what that $( )
// prints (cat $(printf '%s/.env' "$root"), f=$(printf '%s/.env' src)); else the command itself.
function withLastOutput(command, context) {
  const { lastGroup, words } = command;
  const outputs = context.dialect === 'posix' && lastGroup && !command.afterResolved ? candidateTexts(lastGroup, context, 'posix') : null;
  if (outputs === null) return command;
  const last = words[words.length - 1];
  if (!command.lastGroupJoins || !last) return { ...command, words: [...words, { ...lastGroup, candidates: outputs, candidatesOf: lastGroup }] };
  const joined = { ...last, candidates: appendedTexts(partTexts(last, context, 'posix'), outputs), candidatesOf: lastGroup };
  return { ...command, words: [...words.slice(0, -1), joined] };
}

// echo "$f" | xargs cat, git ls-files | xargs cat: the xargs command with the texts its input may be as words (or put in
// for the -I string).
function withCandidateInput(command, context) {
  const { xargsSource } = command;
  if (!xargsSource) return command;
  const { producer, words, start, replace } = xargsSource;
  const producerWords = producer ? producer.words : [];
  const producerStart = commandStart(producerWords.map(token => token.value), null, context.dialect);
  const [name, ...args] = producerWords.slice(producerStart);
  // (the words of the producer have a listing's names only as far as they are known without it: `own`)
  const isLiteral = args.some(token => token.candidates) && !args.some(token => namesListedFiles(token, context));
  const printed = name && isLiteral ? candidateLines(commandName(name.value), args, context, context.dialect) : null;
  const texts = printed || heldCandidates(command.fedNames, context);
  if (texts === null || texts.length === 0) return command;
  const input = { type: 'word', quoted: false, refs: [{ quoted: false }], unresolved: true };
  if (replace === null) return { ...command, words: [...words, { ...input, value: XARGS_INPUT_WORD, candidates: texts }] };
  const putIn = token => changedTexts(texts, text => token.value.split(replace).join(text.trim()));
  return { ...command, words: words.map((token, position) => (position <= start || !token.value.includes(replace) ? token
    : { ...token, candidates: putIn(token), candidatesOf: { ...token, refs: [] } })) };
}

// The candidate texts of a word that is a value: the word itself when nothing in it is unknown, [] when the hook
// cannot read it.
function valueTexts(token, context, dialect) {
  if (token.candidates) return token.candidates;
  // (a word no command has expanded, such as one inside @( ))
  if (!token.candidatesOf && !token.unresolved && (token.refs || []).length > 0) return candidateTexts(token, context, dialect) || [];
  return token.unresolved ? [] : [token.value];
}

// Every text of several lists; TOO_MANY_CANDIDATES when one of them is.
function joinedLists(lists) {
  if (lists.includes(TOO_MANY_CANDIDATES)) return TOO_MANY_CANDIDATES;
  const texts = uniqueCandidates(lists.flat());
  return lists.some(list => list.fed) ? withOwnParts(texts, lists.flatMap(ownParts)) : texts;
}

// joinedLists for lists of which some are the names of a listing, worked out when they are needed (candidateNames).
function joinedNames(lists) {
  if (!lists.some(texts => typeof texts === 'function')) return joinedLists(lists);
  const joined = () => joinedLists(lists.map(texts => (typeof texts === 'function' ? texts() : texts)));
  const own = joinedLists(lists.map(texts => (typeof texts === 'function' ? texts.own || [] : texts)));
  const isSilent = lists.every(texts => typeof texts !== 'function' || texts.isSilent);
  return Object.assign(joined, { own, isSilent });
}

// Counts the changes to the candidates of variables: what a command prints is known only until the next (outputOfRange).
let candidateVersion = 0;

// Sets a variable's candidates: in place of the earlier ones when the statement surely runs in its block, else added to
// them.
function setCandidates(key, texts, replaces, context) {
  candidateVersion++;
  const earlier = replaces ? undefined : context.candidates.get(key);
  const all = earlier ? joinedNames([earlier, texts]) : texts;
  if (earlier && typeof all === 'function' && (earlier.asText || texts.asText)) all.asText = joinedNames([earlier.asText || earlier, texts.asText || texts]);
  if (typeof all !== 'function' && all.length === 0) context.candidates.delete(key);
  else context.candidates.set(key, all);
}

// A block (a branch, a loop, a function, a group, a nested text) has its own layer: what a statement sets takes the
// place of the earlier values inside it, and is added to them once the block ends, which may not have run.
function enterCandidateBlock(context, kind) {
  candidateVersion++;
  context.candidateBlocks.push({ kind, outer: context.candidates });
  context.candidates = new LayeredValues(context.candidates);
}

function leaveCandidateBlock(context) {
  candidateVersion++;
  const { outer } = context.candidateBlocks.pop();
  const { own } = context.candidates;
  context.candidates = outer;
  own.forEach((texts, key) => setCandidates(key, texts, false, context));
}

// Gives $_ of the script block that starts the names its command gets from the pipe (bindFedNames).
function bindBlockItem(name, context) {
  if (context.blockItem) setCandidates(candidateKey(name, 'powershell'), context.blockItem, true, context);
}

// Enters and leaves the blocks between the command before and this one: ( ), $( ), @( ) and { }, and bash's if, loops and
// case with each branch as a block of its own.
function followCandidateBlocks(command, context, dialect) {
  const blocks = context.candidateBlocks;
  const inBlock = kind => blocks[blocks.length - 1].kind === kind;
  const nextBranch = () => {
    const { kind } = blocks[blocks.length - 1];
    leaveCandidateBlock(context);
    enterCandidateBlock(context, kind);
  };
  let previous = null;
  // (the ) of a method call, WORD_PAREN among the raw operators, closes none)
  for (const operator of command.beforeRawOperators || []) {
    if (GROUP_OPEN_OPERATORS.has(operator)) {
      enterCandidateBlock(context, 'group');
      if (operator === '{') PIPELINE_ITEM_VARIABLES.forEach(name => bindBlockItem(name, context));
    }
    else if (GROUP_CLOSE_OPERATORS.has(operator) && inBlock('group')) leaveCandidateBlock(context);
    // the ) of a pattern and the ;; of a branch
    else if (inBlock('case') && (operator === ')' || (operator === ';' && previous === ';'))) nextBranch();
    previous = operator;
  }
  if (dialect !== 'posix') return;
  for (const { value, quoted } of command.words) {
    if (quoted) return;
    if (BLOCK_CLOSING_WORDS.has(value)) {
      if (inBlock('branch') || inBlock('case')) leaveCandidateBlock(context);
      return;
    }
    if (value === 'else' || value === 'elif') {
      if (inBlock('branch')) nextBranch();
    } else if (BLOCK_OPENING_WORDS.has(value)) {
      enterCandidateBlock(context, value === 'case' ? 'case' : 'branch');
      if (value === 'for' || value === 'select' || value === 'case') return;
    } else if (!BLOCK_INNER_WORDS.has(value)) {
      return;
    }
  }
}

// True when a statement surely runs once its block does, in the same shell: nothing before it (&&, ||, a pipe) decides
// whether it runs, and it runs in no pipe and not in the background. `feedsPipe`: a pipe after it changes nothing
// (PowerShell's $x = a | b sets $x).
function runsWithItsBlock(command, feedsPipe = false) {
  const before = command.beforeOperators || [];
  const lastGroup = before.findLastIndex(operator => GROUP_OPEN_OPERATORS.has(operator) || GROUP_CLOSE_OPERATORS.has(operator));
  return before.slice(lastGroup + 1).every(operator => SURE_RUN_OPERATORS.has(operator))
    && !(feedsPipe ? ['&'] : [...RUNS_APART_OPERATORS]).includes((command.endOperators || command.afterOperators || [])[0]);
}

// Records the literal texts a statement may give its variables, in every place recordKnownValues stores none.
function recordCandidates(command, context, dialect, line, at) {
  if (command.words.length === 0) return;
  const replaces = runsWithItsBlock(command);
  const add = (name, texts, appends = false) => {
    const key = candidateKey(name, dialect);
    const held = appends ? context.candidates.get(key) : null;
    const earlier = typeof held === 'function' ? held : appends ? candidatesOfVariable(name, context, dialect) : null;
    const joined = !earlier ? texts : [earlier, texts].some(list => typeof list === 'function') ? joinedNames([earlier, texts])
      : appendedTexts(earlier, texts);
    setCandidates(key, joined, replaces, context);
  };
  if (dialect === 'powershell') {
    recordPowershellCandidates(command, context, replaces, line, at);
  } else if (dialect === 'posix') {
    recordPosixCandidates(withLastOutput(command, context), context, add);
    readVariables(line, at, context).forEach(([name, texts]) => add(name, texts));
  }
}

// x+=y: each earlier text with each new one after it.
const appendedTexts = (earlier, texts) => combinedTexts([earlier, texts], joinedParts);

// a=(x y), a+=(z)
const BASH_ARRAY = /^([A-Za-z_]\w*)(\+?)=\(/;

function recordPosixCandidates(command, context, add) {
  const { words } = command;
  // ${x:=word} sets x where it stands, when x was unset
  words.forEach(token => ((token.candidatesOf || token).refs || []).forEach(ref => {
    const written = token.candidatesOf || token;
    const expansion = ref.kind === 'substitution' ? null : variableAt(written.value, ref.offset, 'posix', ref.quoted)?.expansion;
    if (expansion && expansion.name !== null && /^:?=$/.test(expansion.operator)) add(expansion.name, expansionTexts(expansion, context) || []);
  }));
  let at = 0;
  while (at < words.length - 1 && (BLOCK_INNER_WORDS.has(words[at].value) || STATEMENT_KEYWORDS.has(words[at].value))) at++;
  const statement = words.slice(at);
  const first = statement[0].value;
  // the names of the $( ) the line ends with
  const lastNames = command.lastGroup && !command.afterResolved ? substitutedNames(command.lastGroup, 0, context) : null;
  const isAssignment = token => /^[A-Za-z_]\w*\+?=/.test(token.value);
  const recordAssignments = tokens => tokens.filter(isAssignment).forEach(token => {
    const [assigned, name, append] = /^([A-Za-z_]\w*)(\+?)=/.exec(token.value);
    // f=$(x): the output of a $( ) that ends the line is no part of the word
    const glued = command.lastGroupJoins && token === words[words.length - 1] && !token.substituted && !token.candidates;
    const valuesOf = written => changedTexts(valueTexts(written, context, 'posix'), text => text.slice(assigned.length));
    const names = glued ? lastNames || [] : substitutedNames(token, assigned.length, context);
    add(name, names || textsWhenNeeded(token, context, valuesOf), append !== '');
  });
  // a=(x y), also after declare or another assignment: LC_ALL=${LANG%% *} a=(x y)
  const arrayAt = statement.findIndex(token => BASH_ARRAY.test(token.value));
  if (arrayAt >= 0 && (DECLARE_COMMANDS.has(first) || statement.slice(0, arrayAt).every(isAssignment))) {
    recordAssignments(statement.slice(0, arrayAt));
    const array = BASH_ARRAY.exec(statement[arrayAt].value);
    const lists = arrayItems(command, statement.slice(arrayAt), array[0].length, context);
    if (command.lastGroupJoins) lists.push(lastNames || []);
    // (a+=(x) adds an item, not text to the last one)
    const earlier = array[2] ? context.candidates.get(array[1]) : undefined;
    add(array[1], joinedNames(earlier ? [earlier, ...lists] : lists));
    return;
  }
  if ((first === 'for' || first === 'select') && statement.length > 2 && statement[2].value === 'in' && (statement.length > 3 || lastNames)) {
    const fieldsOf = token => candidateFields(token, context, 'posix');
    const lists = statement.slice(3).map(token => substitutedNames(token, 0, context) || textsWhenNeeded(token, context, fieldsOf));
    add(statement[1].value, joinedNames([...lists, lastNames || []]));
    return;
  }
  if (first === 'unset') {
    statement.slice(1).filter(token => /^[A-Za-z_]\w*$/.test(token.value)).forEach(token => add(token.value, []));
    return;
  }
  if (DECLARE_COMMANDS.has(first) || statement.every(isAssignment)) recordAssignments(statement);
}

// The texts of the items of a bash array, one list per word: a=(x "$y"), a=([0]=x), over several lines too.
function arrayItems(command, statement, openerLength, context) {
  const lists = [];
  const addWord = (token, skipped) => lists.push(textsWhenNeeded(token, context, written => {
    const texts = candidateFields(written, context, 'posix');
    const items = changedTexts(texts, text => text.slice(skipped).replace(/^\[[^\]]*\]=/, ''));
    return items !== TOO_MANY_CANDIDATES && items.includes('') ? withOwnParts(items.filter(Boolean), ownParts(items)) : items;
  }));
  statement.forEach((token, index) => addWord(token, index === 0 ? openerLength : 0));
  for (let current = command; current.next && current.afterOperators.every(operator => operator === '\n'); current = current.next) {
    current.next.words.forEach(token => addWord(token, 0));
  }
  return lists;
}

// A field of such a text: a blank ends it, but not one inside a ${ } the hook could not read (${x%% *}).
const CANDIDATE_FIELD = /(?:\$\{(?:[^{}]|\$\{[^{}]*\})*\}|[^ \t\n])+/g;

// The words the shell makes of each text a word may stand for: an unquoted expansion splits at its spaces, and a brace
// group makes a word of each alternative.
function candidateFields(token, context, dialect) {
  const texts = valueTexts(token, context, dialect);
  if (texts === TOO_MANY_CANDIDATES) return texts;
  return joinedLists(texts.map(text => {
    const fields = fieldsOfText(text, token, dialect);
    return texts.fed?.has(text) ? withOwnParts(fields, fields.map(field => [field, ownPart(texts, text)])) : fields;
  }));
}

function fieldsOfText(text, token, dialect) {
  const written = token.candidatesOf || token;
  const splits = dialect === 'posix' && (written.refs || []).some(ref => !ref.quoted);
  const fields = splits ? text.match(CANDIDATE_FIELD) || [] : [text];
  return dialect === 'posix' && written.braces ? fields.flatMap(field => braceExpansions(field) || [field]) : fields;
}

// What a PowerShell variable holds decides what its += does. It is kept beside its candidates, as a list of one or both.
const LIST_KIND = ['list'];
const TEXT_KIND = ['text'];
const UNKNOWN_KIND = ['list', 'text'];
// [string[]]'a.txt', [array]"$d/a", [string]$x: a type in front of a value, which the lexer leaves in the word; not
// [regex]::Match(
const POWERSHELL_CAST = /^(?:\[[a-z][\w.]*(?:\[[\w.,]*\])*\](?!\s*::))+/i;
const POWERSHELL_TEXT_CAST = /^\[(?:system\.)?string\]/i;
const POWERSHELL_LIST_CAST = /\[\]\]$|^\[array\]$/i;
// [string]$p = $_, [string[]]$f=git ls-files: the type before the target of an assignment or loop
const POWERSHELL_TARGET_TYPE = /^(?:\[[a-z][\w.,[\]]*\])+(?=\$)/i;
// a type alone, before a ( ): [bool](git status --porcelain), [string[]](git ls-files); not one that opens a file
const POWERSHELL_LONE_CAST = /^\[(?!.*(?:reader|stream|fileinfo)\])[a-z][\w.]*(?:\[[\w.,[\]]*\])*\]$/i;
// [string]::Join(',', $files)
const STRING_CALL = /^\[(?:system\.)?string\]\s*::/i;
// a type that leaves the lines of a listing as they are
const SAME_LINES_CAST = /^\[(?:array|(?:system\.)?(?:string|object)\[\])\]$/i;
// a type that keeps no name of a list
const POWERSHELL_NAMELESS_CAST = /^\[(?:system\.)?(?:bool|boolean|void|int\w*|long|double|decimal)\]$/i;

// The words of a statement without the type before its target.
function withoutTargetType(words) {
  const type = targetType(words);
  return type === '' ? words : [gluedValueToken(words[0], type.length), ...words.slice(1)];
}

const targetType = words => (POWERSHELL_TARGET_TYPE.exec(words[0]?.value || '') || [''])[0];

// The type in front of a word's value; '' without one, and for '[ab].txt', where the [ is in the quotes.
function castOf(token) {
  const [cast] = POWERSHELL_CAST.exec(token.value) || [''];
  return cast.length > token.quotedFrom ? '' : cast;
}

// The words of a PowerShell value without the type in front ([string]'main' is main); a type alone goes, as the value is
// the ( ) after it: [array](git branch).
function withoutCast([first, ...rest]) {
  const cast = first ? castOf(first) : '';
  if (cast === '') return first ? [first, ...rest] : [];
  if (cast === first.value) return rest;
  const cut = text => (text.startsWith(cast) ? text.slice(cast.length) : text);
  return [{ ...first, value: cut(first.value), quotedFrom: first.quotedFrom - cast.length,
    refs: (first.refs || []).map(ref => ({ ...ref, offset: ref.offset - cast.length })),
    items: first.items && [cut(first.items[0]), ...first.items.slice(1)],
    candidates: first.candidates && changedTexts(first.candidates, cut) }, ...rest];
}

function recordPowershellCandidates(command, context, replaces, line, at) {
  const words = withoutTargetType(command.words);
  const type = targetType(command.words);
  const set = (name, texts, kind, isSure = replaces) => {
    const key = candidateKey(name, 'powershell');
    setCandidates(key, texts, isSure, context);
    setCandidates(`${key} kind`, kind, isSure, context);
  };
  const listItems = tokens => joinedLists(tokens.map(token => {
    if (token.type === 'op' || token.value === ',') return [];
    return token.items || valueTexts(token, context, 'powershell');
  }));
  // @("$d\x", 'y'), (Join-Path $d 'x'), ($d + '\x'): the group is the next command
  const groupItems = () => {
    // (@() is empty: what comes next is another statement)
    const [opener, closer] = command.afterOperators || [];
    if (!GROUP_OPENERS.has(opener) || closer === ')' || !(command.next?.words.length > 0)) return [];
    const { words: groupWords } = command.next;
    if (opener === '(') return builtPathTexts(command.next, commandName(groupWords[0].value), 0, context);
    if (opener !== '@(') return [];
    const items = listItems(groupWords.filter(token => token.quoted));
    if (!startsPowershellValue(groupWords[0])) noteCommandTexts(items, context);
    return items;
  };
  // the names a listing gave a value go through the rest of its pipe ($f | ? { $_ -like '*.ts' }: pipelineNames); a text
  // the line set stays, whatever the pipe does
  const goesOn = pipeFollowsLastClose(command.afterOperators || []);
  const valueItems = tokens => {
    const items = listItems(tokens);
    return goesOn && items.fed ? items.filter(text => !items.fed.has(text)) : items;
  };
  // foreach ($f in 'a','b'), foreach ($f in $fs), foreach ($f in @("$d\x"))
  const source = foreachSourceWords(command, command.previous, 'powershell');
  if (source && /^\$\w+$/.test(words[0].value)) {
    const sourceTokens = withoutCast(words.slice(2));
    const items = sourceTokens.length > 0 ? valueItems(sourceTokens) : groupItems();
    const names = isGroupValue(command) ? groupNames(command, line, at, context)
      : pipelineNames(line, at, context, sourceTokens.length > 0 ? sourceTokens : words.slice(2), castOf(words[2]));
    set(words[0].value.slice(1), joinedNames([items, names || []]), UNKNOWN_KIND);
    return;
  }
  const assignment = powershellAssignment(words);
  if (!assignment || /[.[]/.test(assignment.target)) return;
  const { operator } = assignment;
  if (operator !== '=' && operator !== '+=') return;
  // ([string]$t = $files and [string]::Join(',', $files) are one text, as "$files" is)
  const isText = POWERSHELL_TEXT_CAST.test(type) || STRING_CALL.test(assignment.valueTokens[0]?.value);
  const bareTokens = withoutCast(assignment.valueTokens);
  const cast = bareTokens.length > 0 ? castOf(assignment.valueTokens[0]) : '';
  const valueTokens = isText ? bareTokens.map(token => inQuotes(token, context)) : bareTokens;
  const name = assignment.target.replace(/^\{|\}$/g, '');
  let texts = [];
  let kind = UNKNOWN_KIND;
  if (valueTokens.length === 0) {
    texts = groupItems();
    if (command.afterOperators[0] === '@(') kind = LIST_KIND;
  } else if (valueTokens[0].value.toLowerCase() === 'join-path') {
    texts = joinedPathTexts(command, valueTokens.slice(1), context);
    kind = TEXT_KIND;
  } else if (valueTokens.every((token, index) => token.quoted || token.candidates || /^\$\w+$/.test(token.value)
    || (index > 0 && token.value === ','))) {
    // (a word with nothing quoted is a command: $a = git status)
    texts = valueItems(valueTokens);
    // ([regex]::Match($text, 'v(.*)'), not [IO.Path]::Combine('src', '*.js'))
    if (DOTNET_STATIC_CALL.test(valueTokens[0].value) && !/^\[(?:system\.)?io\./i.test(valueTokens[0].value)) {
      noteCommandTexts(listItems(valueTokens.slice(1)), context);
    }
    if (valueTokens.length > 1 || valueTokens[0].items || valueTokens[0].isArray) kind = LIST_KIND;
    // (any other type may make a list of the text)
    else if (cast) kind = POWERSHELL_TEXT_CAST.test(cast) ? TEXT_KIND : UNKNOWN_KIND;
    // ('a,b'.Split(',') is a list)
    else if (valueTokens[0].quoted && (command.afterRawOperators || [])[0] !== WORD_PAREN
      && !GROUP_OPENERS.has(command.after)) kind = TEXT_KIND;
  } else if (valueTokens[0].quoted || /^[$[]/.test(valueTokens[0].value)) {
    // $p = $d + '\x', $p = [IO.Path]::Combine($d, 'x')
    texts = builtPathTexts({ ...command, words: valueTokens }, null, 0, context);
  }
  // ($f = $f | ? { ... } takes the place of the names $f had, when the hook knows what the pipe leaves)
  let isSure = replaces;
  const isCommandGroup = (command.afterOperators || [])[0] === '@(' && !startsPowershellValue(command.next?.words[0]);
  const isKnown = texts.length > 0 && !DOTNET_FILE_LISTING.test(valueTokens[0]?.value);
  // (Join-Path $PWD (git ls-files)[0])
  const joinsGroup = valueTokens[0]?.value.toLowerCase() === 'join-path' && GROUP_OPENERS.has((command.afterOperators || [])[0]);
  if (!isKnown || goesOn || joinsGroup || isCommandGroup || valueTokens.some(token => holdsListedFiles(token, context))) {
    const names = isGroupValue(command) ? groupNames(command, line, at, context, type)
      : pipelineNames(line, at, context, bareTokens.length > 0 ? valueTokens : assignment.valueTokens, type || cast);
    if (names && !names.isUnread && goesOn) isSure = runsWithItsBlock(command, true);
    texts = isKnown ? joinedNames([texts, names || []]) : names || [];
  }
  if (type !== '') kind = isText ? TEXT_KIND : POWERSHELL_LIST_CAST.test(type) ? LIST_KIND : UNKNOWN_KIND;
  if (operator === '=') {
    set(name, texts, kind, isSure);
    return;
  }
  const earlier = candidatesOfVariable(name, context, 'powershell');
  const earlierKind = context.candidates.get(`${candidateKey(name, 'powershell')} kind`) || UNKNOWN_KIND;
  // (an unknown value added to a known one leaves the texts it had)
  if (earlier === null) set(name, texts, earlierKind);
  else if (typeof texts === 'function') set(name, joinedNames([earlier, texts]), earlierKind);
  else if (texts.length > 0) set(name, powershellAppended(earlier, texts, earlierKind), earlierKind);
}

// True when a PowerShell statement starts with a value, not with a command: 'a', $x, [string]'a'.
const startsPowershellValue = token => Boolean(token) && !DOTNET_STATIC_CALL.test(token.value)
  && (token.quoted || /^[$,]/.test(token.value) || castOf(token) !== '');

// @(git tag -l 'v*'), [regex]::Match($text, 'v(.*)'): the quoted words of a command or call may be file names it reads,
// so they stay candidates for the checks of secret files. What it gives is another text, so they are no pathspec.
function noteCommandTexts(texts, context) {
  if (Array.isArray(texts)) texts.forEach(text => context.commandTexts.add(text));
}

// The words of git on one reading without the texts of noteCommandTexts, whole (git checkout $l[0]) or as the pattern in
// a word ("feat/$m").
function withoutCommandTexts(args, argTokens, context) {
  const patterns = [...context.commandTexts].filter(text => GIT_PATHSPEC.test(text));
  return args.filter((arg, at) => !argTokens[at].candidates || !context.commandTexts.has(arg))
    .map(arg => (patterns.length === 0 ? arg : patterns.reduce((left, pattern) => left.replaceAll(pattern, ''), arg)));
}

// A word of a PowerShell value with the texts its variables have in quotes, where a listing is one text.
function inQuotes(token, context) {
  const written = token.candidatesOf || token;
  if (!(written.refs?.length > 0)) return token;
  const texts = candidateTexts({ ...written, refs: written.refs.map(ref => ({ ...ref, quoted: true })) }, context, 'powershell');
  return texts === null ? token : { ...token, candidates: texts };
}

// $x += y: an item more in a list, text at the end of a text. When $x may be either, the items so far and the last text
// joined with the new one, so the texts grow with the statements and do not double with each.
function powershellAppended(earlier, texts, kind) {
  if (kind.length === 1 && kind[0] === 'text') return appendedTexts(earlier, texts);
  const items = joinedLists([earlier, texts]);
  return kind.length === 1 || items === TOO_MANY_CANDIDATES ? items : joinedLists([items, appendedTexts(earlier.slice(-1), texts)]);
}

// The paths Join-Path may make of its arguments; the arguments go on after a ( ) among them: Join-Path (Split-Path $x) '.env'.
function joinedPathTexts(command, args, context) {
  const parts = [...args, ...(wordsAfterGroups(command) || [])].filter(token => !token.value.startsWith('-'));
  return parts.map(token => partTexts(token, context, 'powershell'))
    .reduce((paths, texts) => (paths === null ? texts : appendedTexts(appendedTexts(paths, ['/']), texts)), null) || [];
}

// True when a text put in place of a word's variables could make a check refuse the command: it names, whole or in one
// of its parts (--file=x, HEAD:x, @x, open('x')), a secret file, an installed guard or a folder that holds the guards.
function mayBeRefused(text, name, context, directories) {
  if (/[*?[]/.test(text) || foreign.guardRootIn(text) || foreign.isSwitchFile(text)) return true;
  const options = globOptions(context);
  const parts = [...new Set([text, ...text.split(/[:=,@<\s"'()]+/)])].filter(Boolean);
  if (parts.some(part => namesSecretFile(part, context) || foreign.guardRootOfWord(part, directories, options)
    || namesConfigWithSecrets(part, context))) return true;
  if (!FOLDER_MOVE_COMMANDS.has(name)) return false;
  const configDir = lib.configDir();
  // (xargs gets several words as one text: echo -rf / $x | xargs rm)
  return Boolean(configDir) && [text, ...text.split(/\s+/)].some(word => {
    const folder = foreign.directoryOf(word, directories);
    return Boolean(folder) && foreign.isWithin(configDir, folder);
  });
}

// True for a client's own settings file, which a read may show a secret of (checkConfigSecretReads).
const namesConfigWithSecrets = (word, context) => Boolean(lib.client.configsWithSecrets)
  && secretDirectories(context).some(directory => lib.secrets.configFileOf(secretCandidateOf(word), directory) !== null);

const READ_WITH_EVERY_TEXT = new Set(['git', 'curl', 'wget']);

// Checks a command with the texts its variables may hold (context.candidates) put in. Only a text that could be refused
// (mayBeRefused; every text for git, whose options can discard changes, and for a download, whose address names the file it
// writes) costs a reading. In a reading every word takes its text of the same number, so words with the same variable agree.
function checkCandidateReadings(expanded, context, line, at) {
  if (context.dialect === 'cmd') return;
  const command = withFedNames(withCandidateInput(withLastOutput(withStaticCall(expanded, context), context), context), line, at, context);
  const redirects = command.redirectTokens.map(token => fileCandidates(token, context));
  const inputs = command.inputTokens.map(token => fileCandidates(token, context));
  if (!command.words.some(token => token.candidates) && ![...redirects, ...inputs].some(Boolean)) return;
  const written = command.words.map(token => token.value);
  const start = commandStart(written, null, context.dialect);
  const name = start < written.length ? commandName(written[start]) : null;
  // a list, a text, a loop's head or a command that only shows a name: a name from a pipe or a listing among its words is
  // not read there (the command it reaches is checked with it)
  const passesNames = context.namesUse !== 'reads' || isPowershellValue(command, start, context.dialect)
    || (context.dialect === 'powershell' && hashtableEntry(command.words.slice(start)) !== null);
  const lists = [...command.words.map(token => token.candidates), ...redirects, ...inputs].filter(Boolean);
  if (lists.includes(TOO_MANY_CANDIDATES)) {
    if (SHELL_TEXT_PRODUCERS.has(name) || ASSIGNMENT.test(written[0])) return;
    stop(`a word stands for more than ${MAX_SAMPLED_TEXTS} texts to check`, 'use fewer literal values per call');
  }
  const showsOnly = isMessage(command, start, context.dialect);
  const directories = [...context.pathDirectories, ...context.candidateDirectories];
  const numbers = new Set(lists.flatMap(texts => texts.flatMap((text, number) => {
    stopWhenOutOfTime();
    return READ_WITH_EVERY_TEXT.has(name) || mayBeRefused(text, name, context, directories) ? [number] : [];
  })));
  const textOf = (texts, number) => (number < texts.length ? texts[number] : texts[0]);
  const isPassedOn = (texts, text) => !mayBeRefused(ownPart(texts, text), name, context, directories);
  const assignments = leadingAssignments(command.words, context.dialect);
  const fieldsOf = (token, text, index) => (index < assignments ? [text] : fieldsOfText(text, token, context.dialect));
  numbers.forEach(number => {
    context.passesNames = showsOnly || (passesNames && lists.every(texts => isPassedOn(texts, textOf(texts, number))));
    const fileText = (texts, file) => (texts ? textOf(texts, number) : file);
    const words = command.words.flatMap((token, index) => (token.candidates
      ? fieldsOf(token, textOf(token.candidates, number), index).map(value => ({ ...token, value, refs: [], unresolved: false,
        variants: null, items: token.items ? value.split(',') : undefined })) : [token]));
    checkCandidateReading({ ...command, words, redirectTargets: command.redirectTargets.map((file, index) => fileText(redirects[index], file)),
      inputs: command.inputs.map((file, index) => fileText(inputs[index], file)), inputTokens: [] }, written[start], context);
  });
  context.passesNames = false;
}

// True for a PowerShell message that reads no file its text names: throw "Missing $p", Write-Warning ("Missing " + $p).
function isMessage(command, start, dialect) {
  if (dialect !== 'powershell') return false;
  const nameOf = ({ words }, at) => commandName(words[at]?.value || '');
  if (MESSAGE_COMMANDS.has(nameOf(command, start))) return true;
  // (a pipe after the text, inside the ( ) or a second one around it, hands it on)
  const isArgument = (command.beforeOperators || []).join('') === '(' && (command.afterOperators || [')'])[0] === ')';
  const outer = isArgument && isPowershellValue(command, start, dialect) ? command.previous : null;
  return Boolean(outer) && MESSAGE_COMMANDS.has(nameOf(outer, commandStart(outer.words.map(token => token.value), null, dialect)));
}

// The texts of the file word after > or < that has variables, else null.
function fileCandidates(token, context) {
  return token.refs && token.refs.length > 0 ? candidateTexts(token, context, context.dialect) : null;
}

// The checks that refuse by path (the installed guards, the switch settings, the folder of the config dir, secret files)
// and the refused git forms, on one reading of a command. A git subcommand that is itself computed keeps its ask.
function checkCandidateReading(command, writtenName, context) {
  stopWhenOutOfTime();
  const words = command.words.map(token => token.value);
  const wrapped = { text: null, dialect: null };
  const start = commandStart(words, wrapped, context.dialect);
  const { concatenation, guardNamesFed, guardItemsInBlock } = context;
  Object.assign(context, { concatenation: null, guardNamesFed: false, guardItemsInBlock: null });
  const scope = pathScope(command, words, start, wrapped, context);
  scope.directories.push(...context.candidateDirectories);
  checkInstalledGuards(scope, command, context);
  checkSwitchSettingsWrites(scope, command, context);
  checkFoldersHoldingRoots(scope, context, false);
  checkKeyFoldersCopied(scope, command, context);
  // (names a reading prints into a pipe reach the next command too)
  Object.assign(context, { concatenation, guardNamesFed: guardNamesFed || context.guardNamesFed, guardItemsInBlock });
  command.inputs.forEach(file => refuseSecretWord(file, context));
  checkWrapperFiles(words, start, context);
  const { name, args } = scope;
  // [IO.File]::ReadAllText($_)
  if (context.dialect === 'powershell') {
    checkPowershellSecretReads(dotnetCallText(words), context);
    checkHashtableEntryReads(command.words.slice(start), context);
  }
  // (a computed command name keeps its ask)
  if (name === null || words[start] !== writtenName) return;
  const argTokens = command.words.slice(start + 1);
  context.readsInput = readsItsInput(command);
  checkSecretArguments(name, args, argTokens, context);
  if (!context.passesNames) checkConfigSecretReads(command, name, args, words, start, context);
  if (!context.passesNames) checkSecretNamesHandedOn(command, name, args, words, start, context);
  checkInterpreterSecretReads(name, args, command, context);
  if (name !== 'git') return;
  const index = gitSubcommandIndex(args);
  if (index >= args.length || argTokens[index].candidates) return;
  gitInnerCommands(argTokens, false).filter(({ words: inner, isText }) => !isText && !inner[0].candidates).forEach(({ words: inner }) => {
    checkCandidateReading({ ...command, words: inner, redirectTargets: [], inputs: [] }, inner[0].value, context);
  });
  const rest = args.slice(index + 1);
  checkGitNoVerify(args[index], gitFlagWords(args[index], rest));
  checkGitSecretReads(args[index], rest);
  const gitArgs = withoutCommandTexts(args, argTokens, context);
  checkGitDiscards(gitArgs, gitSubcommandIndex(gitArgs), context, words.slice(0, start));
}

// --- File names one command gives to another (names-from-a-pipe) ---
// rg --files keys | xargs cat, cat $(git ls-files), 'a','.env' | % { gc $_ }: the names a command prints reach the one that
// reads the files through a pipe, a $( ), a ( ) or a variable. `printedOutput` holds what a command prints: the literals of
// a text (echo, printf, a quoted PowerShell list), or the names a listing shows, asked from the listing program itself.
// The reader gets them as candidate texts (xargs' words, read's variable, $_), so the checks that refuse by path decide:
// a listing whose names are only shown, sorted, counted or tested passes.
// A listing the hook cannot run (an unknown folder, no program, a flag that runs a command) gives nothing: no refusal.

// git subcommands that list files, and those that do so with --name-only or --name-status
const GIT_FILE_LISTS = new Set(['ls-files', 'ls-tree', 'status']);
const GIT_NAME_LISTS = new Set(['diff', 'show', 'log', 'whatchanged', 'diff-tree', 'diff-index', 'diff-files']);
const GIT_NAME_FLAG = /^--name-(?:only|status)$/;
// git subcommands that print commits
const GIT_REVISION_LISTS = new Set(['log', 'rev-list', 'merge-base']);
const FILES_WITH_MATCHES_FLAG = /^--files-(?:with(?:out)?-match(?:es)?)$/;
// git flags (or their short forms) that write a file, run a program or read the names from an input
const GIT_LISTING_ACTIONS = /^(?:--(?:ou|ext|textc|op|std|git-dir|exec)|-[a-zA-Z]*O)/;
// what git status prints before a name: ?? x, R  old -> new, modified:   x
const GIT_STATUS_PREFIX = /^(?:[ MTADRCU?!]{2} |\s+(?:[a-z][a-z ]*:\s+)?)/;
// [IO.Directory]::GetFiles('keys', '*.key', 'AllDirectories') as the lexer leaves it; group 1 is the text after the (
const DOTNET_FILE_LISTING = /^\[\s*(?:system\.)?io\.directory\s*\]::(?:get|enumerate)(?:files|filesystementries)[\s(]+(.*)$/i;
// a static .NET call as the first word of a statement: [IO.File]::ReadAllText(...)
const DOTNET_STATIC_CALL = /^\[[\w.\s]+\]\s*::/;
// A PowerShell statement that is an expression, after a -not or !: a variable, a cast of one ([bool]$x), a unary operator
// (-join $x), or a static call that opens no file by its name ([string]::Join(',', $x))
const POWERSHELL_NOT = /^(?:-not|!+)$/i;
const POWERSHELL_EXPRESSION = /^(?:[$,]|-[a-z]|\[[\w.]+\]\$|\[\s*(?:system\.)?io\.path\s*\]\s*::|\[[\w.\s]+\]\s*::\s*(?!\w*(?:read|open|load|file|start|run|copy|move|import)))/i;
// fd flags that run a program, on each name or to print the details
const FD_LISTING_ACTIONS = /^(?:-[a-zA-Z]*[xXl]|--exe|--list)/;
// a word that stands for each name in what fd -x runs
const FD_PLACEHOLDER = /\{(?:\.|\/\.?|\/\/)?\}/;
// Filters that may print a part of each line, or the lines they pick in a way the hook does not read
const PART_FILTERS = new Set(['awk', 'gawk', 'sed', 'cut', 'where-object', 'where', '?']);
// Operators that leave a part of a name or pick some of the names
const NAME_PART_OPERATOR = /^-[ci]?(?:split|replace|(?:not)?(?:match|like))$/i;
// ls .git/refs/heads lists branches
const GIT_REFS_FOLDER = /(?:^|[\\/])\.git[\\/]+(?:logs[\\/]+)?refs(?:[\\/]|$)/;
// Filters whose output is a number or no name
const COUNT_FILTERS = new Set(['wc', 'measure-object', 'measure']);
// Commands that hand the lines they read on, beside NAME_ONLY_FILTERS (awk and sed: unless they pick lines by a pattern)
const LINE_FILTERS = new Set([...NAME_ONLY_FILTERS, 'egrep', 'fgrep', 'awk', 'gawk', 'sed', 'get-unique', 'gu',
  'get-item', 'gi', 'get-childitem', 'gci', 'resolve-path', 'rvpa', 'convert-path', 'cvpa', 'write-output', 'echo']);
const WHERE_COMMANDS = new Set(['where-object', 'where', '?']);
// PowerShell commands that take the file they read, copy, move, change or delete from the pipe
const PIPED_PATH_COMMANDS = new Set(['get-content', 'gc', 'cat', 'type', 'import-csv', 'ipcsv', 'import-clixml',
  'get-filehash', 'copy-item', 'copy', 'cp', 'cpi', 'move-item', 'move', 'mv', 'mi', 'rename-item', 'ren',
  'rni', 'remove-item', 'rm', 'del', 'erase', 'ri', 'rd', 'rmdir', 'compress-archive', 'invoke-item', 'ii']);
// Commands that only show the text they get as a message
const MESSAGE_COMMANDS = new Set(['throw', 'write-warning', 'write-error', 'write-verbose', 'write-information', 'write-debug',
  'write-progress']);
// Commands that only show, compare, cut or measure the names they get, beside SECRET_SAFE_COMMANDS
const NAME_SHOWERS = new Set([...MESSAGE_COMMANDS, 'split-path', 'join-path', 'resolve-path', 'rvpa', 'convert-path', 'cvpa',
  'compare-object', 'compare', 'diff', 'convertto-json', 'measure-object', 'measure', 'get-unique', 'gu', 'set-clipboard', 'scb',
  'format-table', 'ft', 'format-list', 'fl', 'format-wide', 'fw', 'out-gridview', 'ogv', 'out-string', 'get-random',
  'out-default', 'convertto-csv']);
// and in bash (${f:?none} after : only tests the name)
const POSIX_NAME_SHOWERS = new Set(['case', ':', 'return']);
// Commands that print the path they get: a reader around them or after their pipe reads that file (gc (Join-Path $PWD $_))
const PATH_PRINTERS = new Set(['join-path', 'resolve-path', 'rvpa', 'convert-path', 'cvpa', 'get-item', 'gi', 'get-childitem',
  'gci', 'ls', 'realpath', 'readlink', 'cygpath']);
const POSIX_PATH_PRINTERS = new Set(['realpath', 'readlink', 'cygpath']);
// PowerShell commands that only show, test, sort or count what the pipe gives them; ForEach-Object and Where-Object do
// when their block holds nothing else
const ITEM_SHOWERS = new Set(['foreach-object', 'foreach', '%', 'where-object', 'where', '?', 'test-path', 'sort-object', 'sort',
  'select-object', 'select', 'measure-object', 'measure', 'group-object', 'group', 'get-unique', 'gu', 'write-host', 'write-output',
  'echo', 'out-string', 'out-host', 'oh', 'out-null', 'format-table', 'ft', 'format-list', 'fl', 'format-wide', 'fw']);
// A word of theirs that reads nothing: the item and its properties, a name or number, an operator or flag, a comma
const SHOWN_ITEM_WORD = /^(?:\$(?:_|psitem)(?:\.\w+)*|[\w*.]+|-(?!ov$|outv|pv$|pi)[a-z]+|[+,!])$/i;
// [pscustomobject]@{ or @{ at the start of a word
const HASHTABLE_START = /^(?:\[[\w.]+\])?@\{/;
// the members of a pipeline item that hold its path: $_.FullName, $f.Name
const POWERSHELL_ITEM_PATH = /^\$(\w+)(?:\[[^\]]*\])?\.(?:fullname|name|path|providerpath|pspath|pschildname)(?![\w.([])/i;
// a property of a list or a file that holds no path
const NO_PATH_MEMBER = /^\.(?:count|length|exists|mode|extension|creationtime|lastwritetime|lastaccesstime)(?:utc)?\b/i;
// the variables a script block has the pipeline's item in, and the one a nested text has xargs' word in
// (withUnknownXargsInput)
const PIPELINE_ITEM_VARIABLES = ['_', 'psitem'];
const XARGS_INPUT_VARIABLE = 'XARGS_INPUT';

// True when a command prints file names: a NAME_PRINTERS command, or a search or git command whose flags make it list
// files (rg --files, rg -l, rg -0l, grep -l, grep -L, git ls-files, git diff --name-only, git status). rg -c prints counts.
function printsFileNames(name, args) {
  if (NAME_PRINTERS.has(name)) return true;
  if (name === 'rg' && args.includes('--files')) return true;
  if (SEARCH_COMMANDS.has(name)) {
    const flags = args.map(arg => arg.replace(/^-0(?=[A-Za-z])/, '-'));
    return args.some(arg => FILES_WITH_MATCHES_FLAG.test(arg)) || shortGroupHas(flags, 'l', SEARCH_VALUE_LETTERS[name === 'rg' ? 'rg' : 'grep'])
      || (name !== 'rg' && shortGroupHas(flags, 'L', SEARCH_VALUE_LETTERS.grep));
  }
  if (name !== 'git') return false;
  const index = gitSubcommandIndex(args);
  const rest = args.slice(index + 1);
  if (args[index] === 'grep') return printsFileNames('grep', rest) || rest.includes('--name-only');
  return GIT_FILE_LISTS.has(args[index]) || (GIT_NAME_LISTS.has(args[index]) && rest.some(arg => GIT_NAME_FLAG.test(arg)));
}

// One line of a command's output: the text and the file it names. `listed`: a name of a listing, not a literal.
const literalLine = text => ({ text, name: text, listed: false });
const listedLine = (text, name = text) => ({ text, name, listed: true });

// The listings already run, for this run of the hook: the same one twice in a command line costs nothing.
const listingResults = new Map();

// A program's listing in a folder, within the cap of a search (lib.run's result).
function runListing(program, args, directory) {
  const key = JSON.stringify([program, directory, args]);
  if (!listingResults.has(key)) {
    const timeout = Math.min(SEARCH_LISTING_MAX_MS, lib.remainingMs() - SEARCH_LISTING_RESERVE_MS);
    listingResults.set(key, lib.run(program, args, { cwd: directory, timeout, env: { ...process.env, GIT_OPTIONAL_LOCKS: '0' } }));
  }
  return listingResults.get(key);
}

const listedLines = (program, args, directory) => runListing(program, args, directory).stdout.split(/\r?\n|\0/).filter(Boolean);

// How to list what a command of printsFileNames prints: a function that gives its lines; null when the hook cannot.
function fileListing(name, args, context) {
  const inEachFolder = list => () => secretDirectories(context).filter(Boolean).flatMap(list);
  // the shell or the lister fills in the glob: ls keys/* | xargs cat reads what cat keys/* reads
  if (FOLDER_LISTERS.has(name) || name === 'get-item' || name === 'gi') {
    const powershell = context.dialect === 'powershell' && name !== 'eza';
    const { words, picks } = powershell ? childItemFilter(args) : { words: args, picks: () => true };
    const globs = words.filter(arg => !arg.startsWith('-') && /[*?[]/.test(arg));
    if (globs.length === 0) return null;
    return () => globs.flatMap(glob => filesOfGlob(glob, context)).filter(({ file }) => picks(path.basename(file)))
      .map(({ file, typed }) => listedLine(powershell ? file : typed, file));
  }
  if (args.some(arg => /\$|`/.test(arg) && !/^\$(?:home|\{home\}|env:userprofile)(?:[\\/]|$)/i.test(arg))) return null;
  if (name === 'rg' && args.includes('--files')) {
    const roots = searchRoots('rg', args);
    if (roots.some(root => BAD_SEARCH_ROOT.test(root))) return null;
    return inEachFolder(directory => {
      const listing = searchListingArgs(directory, args, roots);
      return listing === null ? [] : listedLines('rg', listing, directory).map(line => listedLine(line));
    });
  }
  if (name === 'fd') {
    if (args.some(arg => FD_LISTING_ACTIONS.test(arg)) || searchRoots('fd', args).some(root => BAD_SEARCH_ROOT.test(root))) return null;
    const words = args.map(arg => programPath(arg, context));
    return inEachFolder(directory => listedLines('fd', words, directory).map(line => listedLine(line)));
  }
  return name === 'git' ? gitListing(args.map(arg => programPath(arg, context)), inEachFolder) : null;
}

// A word as the program gets it: the shell puts the home folder in, and Git Bash writes /c/x and /tmp/x as Windows paths.
function programPath(word, context) {
  if (context.dialect === 'posix' && /^\/tmp(?:\/|$)/.test(word)) return foreign.directoryOf(word, []) || word;
  return /^[~$]/.test(word) || (context.dialect === 'posix' && /^\/[a-z](?:\/|$)/i.test(word)) ? toWindowsPath(word) : word;
}

// The words of a Get-ChildItem without -Include, -Filter, -Exclude and their values, and whether these pick a file by its
// name (gci .\* -Include *.md,*.json).
function childItemFilter(args) {
  const values = { '-include': [], '-filter': [], '-exclude': [] };
  const words = [];
  let open = null;
  args.forEach((arg, index) => {
    const parameter = Object.keys(values).find(full => psParameterPrefix(arg, full));
    if (parameter) {
      const glued = arg.includes(':') ? arg.slice(arg.indexOf(':') + 1) : '';
      values[parameter].push(glued);
      open = glued === '' || glued.endsWith(',') ? parameter : null;
    } else if (open) {
      values[open].push(arg);
      if (!arg.endsWith(',') && !(args[index + 1] || '').startsWith(',')) open = null;
    } else {
      words.push(arg);
    }
  });
  const [included, filtered, excluded] = Object.values(values).map(texts => texts.flatMap(text => text.split(',')).filter(Boolean));
  const matches = (globs, file) => globs.some(glob => lib.secrets.globMatches(glob, file));
  const picks = file => [included, filtered].every(globs => globs.length === 0 || matches(globs, file)) && !matches(excluded, file);
  return { words, picks };
}

// fileListing for git: the same subcommand and words in the folders its -C goes to, with no other global option, no
// external diff and no file system monitor.
function gitListing(args, inEachFolder) {
  const index = gitSubcommandIndex(args);
  const subcommand = args[index];
  const rest = args.slice(index + 1);
  if (args.some(arg => GIT_LISTING_ACTIONS.test(arg))) return null;
  const changes = gitFolderChanges(args.slice(0, index), []);
  const config = ['-c', 'core.quotePath=false', '-c', 'core.fsmonitor=false', '--no-pager'];
  const safety = GIT_NAME_LISTS.has(subcommand) ? ['--no-ext-diff', '--no-textconv'] : [];
  // ls-files -s, ls-tree and --name-status print the name after a tab
  const nameOf = line => (subcommand === 'status' ? line.replace(GIT_STATUS_PREFIX, '').split(' -> ').at(-1) : line.split('\t').at(-1))
    .replace(/^"(.*)"$/, '$1');
  return inEachFolder(directory => {
    const folder = changes.reduce(enterFolder, directory);
    if (!fs.existsSync(folder)) return [];
    return listedLines('git', [...config, subcommand, ...safety, ...rest], folder).map(line => listedLine(line, nameOf(line)));
  });
}

// fileListing for [IO.Directory]::GetFiles(<folder>, <pattern>, <option>) and its like; null for another call or a folder
// the hook does not know.
function dotnetFileListing(tokens, context) {
  const call = DOTNET_FILE_LISTING.exec(tokens.map(token => token.value).join(' '));
  if (!call) return null;
  const [folder, pattern = '*', option = ''] = call[1].replace(/\)$/, '').split(',').map(part => part.trim());
  const root = toWindowsPath(folder.replace(/^\$pwd(?:\.path)?(?=[\\/]|$)/i, '.') || '.');
  if (/[$`*?]/.test(root) || BAD_SEARCH_ROOT.test(root)) return null;
  const depth = /alldirectories|^1$/i.test(option) ? [] : ['--max-depth', '1'];
  return () => secretDirectories(context).filter(Boolean)
    .filter(directory => fs.existsSync(path.resolve(directory, root)))
    .flatMap(directory => listedLines('rg', ['--files', '-uu', ...depth, '--', root], directory))
    .filter(line => lib.secrets.globMatches(pattern, path.basename(line))).map(line => listedLine(line));
}

// The candidates with those of the words' variables as they are now, for an output worked out later: $p = Resolve-Path $p
// reads the $p before it.
function candidatesNow(tokens, context) {
  const now = new LayeredValues(context.candidates);
  for (const token of tokens) {
    const written = token.candidatesOf || token;
    const text = [written.value, ...(written.refs || []).map(ref => ref.body || '')].join(' ');
    for (const [, name] of text.matchAll(/\$\{?(?:\w+:)?([A-Za-z_]\w*|[0-9@*#?$!-])/g)) {
      const key = candidateKey(name, context.dialect);
      const texts = context.candidates.get(key);
      if (texts) now.set(key, texts);
      else now.delete(key);
    }
  }
  return now;
}

// What the hook knows of a command's output: { runs, lines }. `lines` gives them (literalLine, listedLine), worked out
// once and only when a reader needs them; `runs`: that starts a program. The values are those the variables hold now, not
// those a later statement gives them (x=$(git ls-files); y=$x; x=a.txt; cat $y, and l="$l $f", which is set from itself).
// `oneLine`: the pipe may leave one of the lines (head -1); `isText`: the lines are one text (Out-String, -join); `own`:
// the lines as far as they are known without the listing (echo "$dir/.env"). Of a PowerShell ( ) also `inGroup`, `items`
// and `inPipe` (afterStep).
// `tokens`: the words it reads variables of.
function printedOutput(runs, context, readLines, tokens = []) {
  const { dialect } = context;
  const candidates = runs && tokens.length > 0 ? candidatesNow(tokens, context) : context.candidates;
  let known = null;
  const lines = () => {
    if (known) return known;
    // (a value read while it is worked out adds nothing to itself)
    known = [];
    const { candidates: laterCandidates, dialect: laterDialect, namesUse } = context;
    Object.assign(context, { candidates, dialect, namesUse: 'reads' });
    try {
      known = readLines();
    } finally {
      Object.assign(context, { candidates: laterCandidates, dialect: laterDialect, namesUse });
    }
    return known;
  };
  return { runs, lines };
}

// What the commands from `start` to `end` print together (one that feeds the next by a pipe prints nothing itself); null
// when the hook knows none of it. `opened`: how many of the ( before `start` the range stands in. Each range is worked out
// once as long as no variable changes, so nested ( ) cost no more than their number.
function outputOfRange(line, start, end, context, opened = 0) {
  if (line.outputs?.version !== candidateVersion) line.outputs = { version: candidateVersion, ranges: new Map() };
  const { ranges } = line.outputs;
  const key = `${start} ${end} ${opened}`;
  if (!ranges.has(key)) ranges.set(key, readOutputOfRange(line, start, end, context, opened));
  return ranges.get(key);
}

function readOutputOfRange(line, start, end, context, opened) {
  stopWhenOutOfTime();
  const { commands } = line;
  const outputs = [];
  for (let at = start; at <= end; at++) {
    const command = commands[at];
    const powershell = context.dialect === 'powershell';
    const group = powershell ? outputOfGroup(line, at, end, context, at === start ? opened : 0) : null;
    const hasGroup = takesBlock(command) || readsItsGroup(command, context);
    const last = group ? group.end : hasGroup && at < end ? groupEndIndex(commands, at + 1) : at;
    const goesOn = last < end && pipeFollowsLastClose(commands[last].afterOperators || []);
    // (what stands before a ( ) of [string]::Join( ) prints nothing itself)
    const isCall = powershell && at < end && typeBefore(commands, at + 1) === '[string]';
    const output = goesOn || isCall ? null : group ? group.output : outputOfCommand(line, at, context);
    if (output) outputs.push(output);
    at = last;
  }
  // (names a script block lost count only as the one value of a ( ): see outputOfGroup)
  const isLost = output => output.isLost && (opened === 0 || outputs.length > 1);
  return joinedOutput(outputs.map(output => (!isLost(output) ? output : output.runs ? unreadNames(context) : null)).filter(Boolean), context);
}

// The lines of some outputs one after the other; null for none.
function joinedOutput(outputs, context) {
  if (outputs.length <= 1) return outputs[0] || null;
  const joined = printedOutput(outputs.some(output => output.runs), context, () => outputs.flatMap(output => output.lines()));
  const running = outputs.filter(output => output.runs);
  joined.isSilent = running.length > 0 && running.every(output => output.isSilent);
  joined.isUnread = running.length > 0 && running.every(output => output.isUnread);
  joined.items = outputs.every(output => output.items === outputs[0].items) ? outputs[0].items : undefined;
  return outputs.some(output => output.inGroup) ? { ...joined, inGroup: true, isJoined: true } : joined;
}

// The operators before a command without line breaks and the & that runs it: (& git ls-files).
function operatorsBefore(command) {
  const operators = (command.beforeOperators || []).filter(operator => operator !== '\n');
  return command.afterAmpersand && operators.at(-1) === '&' ? operators.slice(0, -1) : operators;
}

// How many ( , $( or @( stand right before a command.
function openersBefore(command) {
  const operators = operatorsBefore(command);
  return operators.length - 1 - operators.findLastIndex(operator => !GROUP_OPENERS.has(operator));
}

// What the PowerShell ( ) that opens before the command `first` and closes at `limit` at the latest gives, with what stands
// after its ) put on it and what + or a comma adds to it ((git ls-files) + (rg --files) | sort): { output, end (the last
// command that belongs to it) }; null without one. `opened`: how many of the ( before `first` are read already.
function outputOfGroup(line, first, limit, context, opened) {
  const { commands } = line;
  const isValue = opened > 0 || isValueGroup(commands, first);
  const parts = [];
  let isList = false;
  let hasBlock = false;
  const sum = outputs => summedOutput(outputs, isList, hasBlock, context);
  for (let from = first, read = opened; ; read = 0) {
    let own = openersBefore(commands[from]) - read;
    while (own > 0 && groupClose(commands, from, own).at > limit) {
      own--;
      read++;
    }
    if (own <= 0) return parts.length > 0 ? { output: sum(parts), end: from - 1 } : null;
    const { at, isLast } = groupClose(commands, from, own);
    const output = withCast(outputOfRange(line, from, at, context, read + 1), read > 0 ? '' : typeBefore(commands, from));
    if (!isLast || at + 1 > limit || at + 1 >= commands.length) return { output: sum([...parts, output]), end: at };
    let end = at;
    // (((x) -match $p) | gc: no plain pipe any more)
    let part = output?.isOperated ? { ...output, inPipe: undefined } : output;
    let tail;
    let goesOn;
    do {
      const next = tailWords(commands, end + 1, limit);
      tail = groupTail(next.words);
      const takesNames = MEMBER_BLOCK.test(tail.member[0]?.value);
      hasBlock = hasBlock || takesNames;
      if (takesNames && part?.viaBlock) part = { ...part, isJoined: true };
      part = part && withMember({ ...part, inGroup: true }, tail.member, next.isOneStatement, context);
      ({ end, goesOn } = next);
    } while (goesOn && end < limit && end + 1 < commands.length && tail.added.length + tail.operators.length === 0);
    isList = isList || tail.isList;
    const added = tail.added.map(tokens => tokens.map(token => token.candidatesOf || token));
    const values = added.filter(tokens => tokens.length > 0 && tokens.every(isListWord));
    parts.push(part, ...values.map(tokens => outputOfCommand(line, end, context, tokens)));
    if (end + 1 > limit || !addsGroup(commands, end, tail)) {
      const isItem = first === from && added.length === 0 && isOneIndex(memberIndex(textOfWords(tail.member)));
      return { output: withOperators(sum(parts), tail.operators, isItem, isValue, context), end };
    }
    from = end + 1;
  }
}

// What the parts of a + or a list give together: one text when the first is one. (A list has each ( ) as one item: a test
// of it lets the whole item through.) `hasBlock`: a member with a block stands on one of them, .Where({ }): then the names
// a script block before it lost count again (`isLost`).
function summedOutput(parts, isList, hasBlock, context) {
  const [first, ...others] = parts.filter(part => part && (hasBlock || !part.isLost))
    .map(part => ({ ...part, inGroup: true, isLost: false, ...(isList ? { items: undefined } : {}) }));
  if (!first) return null;
  return others.length === 0 ? first : { ...joinedOutput([first, ...others], context), isText: first.isText };
}

// Where the outermost of the last `openers` ( before the command `first` closes: { at, isLast (nothing stands after the ) but
// the next command) }. The ) of a method call closes none.
function groupClose(commands, first, openers) {
  let depth = openers;
  for (let at = first; at < commands.length; at++) {
    const operators = commands[at].afterRawOperators || [];
    for (let position = 0; position < operators.length; position++) {
      if (GROUP_OPEN_OPERATORS.has(operators[position])) depth++;
      if (GROUP_CLOSE_OPERATORS.has(operators[position])) depth--;
      if (depth === 0) return { at, isLast: position === operators.length - 1 };
    }
  }
  return { at: commands.length - 1, isLast: false };
}

// .Where({ or .Where{ at the start of a word, also [0..9].Where{ and .FullName.Where{
const MEMBER_BLOCK = /^(?:\[[^\]]*\])?(?:\.\w+)+\(?\{/;
// What may stand after the } of .Where({ ... }) for it to give only what the block picks (Split gives the rest too)
const WHERE_MODE = /^\s*(?:,\s*(?:default|(first|last)(?:\s*,\s*(\d+))?)\s*)?$/i;

const openCalls = command => command.words.reduce((count, token) => count + (token.openCalls || 0), 0);
// .Where( or .Where before a { the lexer made an operator of its own
const MEMBER_BEFORE_BLOCK = /^(?:\[[^\]]*\])?(?:\.\w+)+\(?$/;
const opensMemberBlock = command => command.words.length === 1 && !command.words[0].quoted
  && MEMBER_BEFORE_BLOCK.test(command.words[0].value) && command.afterRawOperators?.[0] === '{';
const openBraces = command => command.words.reduce((count, { value }) => count + value.split('{').length - value.split('}').length, 0);
const closedCalls = operators => (operators || []).filter(operator => operator === WORD_PAREN).length;

// The words after the ) of a PowerShell ( ), from the command `at` on: { words, end (the last command they stand in: the
// block of .Where({ ... }) may take several, its { and } are among the words), isOneStatement (only line breaks stand
// between these), goesOn (the ) of a method call ends them and more of the statement follows) }.
function tailWords(commands, at, limit) {
  const words = [];
  let isOneStatement = true;
  let open = 0;
  const hasBlock = opensMemberBlock(commands[at]);
  let braces = 0;
  for (let end = at; ; end++) {
    words.push(...commands[end].words);
    const written = commands[end].afterRawOperators || [];
    let operators = written;
    if (hasBlock) {
      operators = [];
      for (const operator of written) {
        if (operator === '}') braces--;
        const isOwnBrace = braces === 0 && (operator === '}' || (operator === '{' && end === at));
        if (operator === '{') braces++;
        if (!isOwnBrace) operators.push(operator);
        else if (operator === '{') words.splice(-1, 1, { ...words.at(-1), value: `${words.at(-1).value}{` });
        else words.push({ type: 'word', value: '}', quoted: false, refs: [], expansions: [] });
      }
    }
    open += openCalls(commands[end]) - closedCalls(operators);
    // (.Where{ ... }[0]: what follows the } is a command of its own)
    const isInBlock = open > 0 || braces > 0 || (hasBlock && written.at(-1) === '}') || (!words[0]?.openCalls && MEMBER_BLOCK.test(words[0]?.value) && !memberBlock(words));
    if (!isInBlock || end >= limit || end + 1 >= commands.length) {
      return { words, end, isOneStatement, goesOn: open === 0 && operators.at(-1) === WORD_PAREN };
    }
    isOneStatement = isOneStatement && operators.every(operator => operator === '\n');
  }
}

// The block a member of a ( ) takes: { words, end (the index of the word with its }), rest (the text after the }) }; null
// when no word ends it.
function memberBlock(words) {
  const inner = words.map((token, index) => (index === 0 ? { ...token, value: token.value.replace(MEMBER_BLOCK, '') } : token));
  const end = inner.findIndex(({ value }) => value.split('}').length > value.split('{').length);
  if (end < 0) return null;
  const { value } = inner[end];
  const close = value.lastIndexOf('}');
  return { words: [...inner.slice(0, end), { ...inner[end], value: value.slice(0, close) }].filter(token => token.value !== ''), end,
    rest: [value.slice(close + 1), ...words.slice(end + 1).map(token => token.value)].join(' ') };
}

// The words after the ) of a PowerShell ( ): its index or member ([0], .FullName, .Where({ ... })), the words of each value
// + or a comma (`isList`) adds to it (none, or a type, before a ( ) that follows), and the operators after them.
function groupTail(written) {
  // ((x)[0], (y): the comma stands in the word of the index)
  const words = written.flatMap(token => (!token.quoted && /[^,],$/.test(token.value)
    ? [{ ...token, value: token.value.slice(0, -1), items: undefined }, { ...token, value: ',', items: undefined }] : [token]));
  // (.Replace('a','b'): the quotes stand in the word of the member)
  const first = words[0] && (!words[0].quoted || words[0].followsGroup) ? words[0].value : '';
  let at = /^(?:\[|\.\w)/.test(first) ? 1 : 0;
  if (at > 0 && words[0].openCalls > 0) at = words.length;
  else if (MEMBER_BLOCK.test(first)) at = (memberBlock(words)?.end ?? 0) + 1;
  else if (first.startsWith('[')) at = Math.max(at, words.findIndex(token => token.value.includes(']')) + 1);
  const member = words.slice(0, at);
  const added = [];
  let isList = false;
  while (isAddition(words[at])) {
    isList = isList || words[at].value.endsWith(',');
    const start = at + 1;
    at = start;
    while (at < words.length && !isAddition(words[at]) && (words[at].quoted || !/^-[a-z]/i.test(words[at].value))) at++;
    added.push(words.slice(start, at));
  }
  return { member, added, isList, operators: words.slice(at) };
}

const isAddition = token => Boolean(token) && !token.quoted && /^\+$|,$/.test(token.value);

// True when what stands after a ) (`tail`, up to the command `at`) adds the ( ) that follows it: (x) + (y), (x), [string[]](y).
function addsGroup(commands, at, { added, operators }) {
  if (at + 1 >= commands.length || groupOwner(commands, at + 1) !== commands[at] || openersBefore(commands[at + 1]) === 0) return false;
  const last = added.at(-1);
  return operators.length === 0 && Boolean(last) && (last.length === 0 || (last.length === 1 && loneCast(commands[at]) !== ''));
}

// True for the words after a PowerShell ( ) that add to its value, compare it or pick from it: + (y), [0] -eq $x,
// .Where{ $_ -like 'x' } + (y).
function isGroupOperator(command, context) {
  // (past the method calls between them)
  let from = command;
  for (let open = closedCalls(from.beforeRawOperators); open > 0 && from.previous; open += closedCalls(from.beforeRawOperators)) {
    from = from.previous;
    open -= openCalls(from);
  }
  from = beforeMemberBlock(from);
  if ((from.beforeRawOperators || []).at(-1) !== ')') return false;
  const { member, added, operators } = groupTail(command.words);
  if (!MEMBER_BLOCK.test(member[0]?.value)) return added.length > 0 || GROUP_OPERATOR.test(operators[0]?.value);
  const block = memberBlock(member);
  return Boolean(block) && namesUseOf({ ...command, words: block.words }, context) !== 'reads';
}

// The command .Where whose block { ... } ends right before `command` (.Where{ ... } + (y)); any other command itself.
function beforeMemberBlock(command) {
  if ((command.beforeRawOperators || []).at(-1) !== '}') return command;
  let depth = 0;
  for (let from = command; from.previous; from = from.previous) {
    const operators = from.beforeRawOperators || [];
    depth += operators.filter(operator => operator === '}').length - operators.filter(operator => operator === '{').length;
    if (depth <= 0) return opensMemberBlock(from.previous) ? from.previous : command;
  }
  return command;
}

// The command that stands before the ( of the command `first`, in the same statement.
const groupOwner = (commands, first) => (operatorsBefore(commands[first]).every(operator => GROUP_OPENERS.has(operator))
  ? commands[first - 1] : undefined);

// True when the PowerShell ( ) before the command `first` is a value ($f = (git ls-files) -like '*.ts'), not an argument.
function isValueGroup(commands, first) {
  const owner = groupOwner(commands, first);
  return !owner || isGroupValue(owner);
}

// The type right before the ( ) of the command `first`: [string[]](x), and [string] for [string]::Join(',', (x)); else ''.
function typeBefore(commands, first) {
  const owner = groupOwner(commands, first);
  if (!owner) return '';
  return STRING_CALL.test(statementValue(owner)[0]?.value) ? '[string]' : loneCast(owner);
}

// --- What a step after a PowerShell ( ) leaves of its names ---
// THE RULE: a step (Where-Object, .Where({ }), a comparison, another command of the pipe, a method, an operator) drops a
// name only when the hook has read its whole test as literal text (isReadTest) and no spelling the name can have there
// passes it. After a step the hook cannot read (a variable in a pattern, a method, a second statement, a text the line
// has changed) every name goes on. Only a count, a truth value and a property that is no path leave none.
// `items` tells what the lines are for that: 'files' (Get-ChildItem's objects), 'lines' (texts the hook knows as they
// are), undefined for anything else, which no test is read on.
// A pipe that goes from a ( ) straight into the command that reads the files, (x) | ? { ... } | gc, is read as the pipe
// without the ( ) is: there a step the hook cannot read gives no name (`inPipe`, when set: what such a command gets). A
// type before the ( ) or a sum (`isJoined`) keeps the names there too.

const behindPipe = output => (output.inPipe === undefined ? output : output.inPipe);

// The same for the command that gets the names: one that starts a listing gives it names also when the hook knows none.
const namesBehindPipe = (output, context) => behindPipe(output) || (output.runs ? unreadNames(context) : null);

// The output after a step: with only the lines `filter` lets through when its test is read, else with every name.
function afterStep(output, isRead, filter, context, marks = {}) {
  const filtered = from => from && filter && { ...from, ...printedOutput(from.runs, context, () => filter(from.lines())), ...marks };
  if (isRead && filter) return { ...filtered(output), inPipe: output.inPipe && filtered(output.inPipe) };
  if (output.isJoined) return { ...output, ...marks };
  return { ...output, ...marks, inPipe: filtered(behindPipe(output)) };
}

// afterStep for the words of a comparison or of the block of a Where; null words are never read.
const afterTest = (output, tokens, context, marks) => afterStep(output, tokens !== null && isReadTest(tokens, output.items),
  tokens && whereFilter(tokens, output.items), context, marks);

// The output with the text of each line changed in a way the hook knows; its lines are texts then.
const withChange = (output, change, context) => ({ ...output, ...printedOutput(output.runs, context,
  () => output.lines().map(line => ({ ...line, text: change(line) }))), items: 'lines' });

// True for a test that is only comparisons of the item with literal texts, joined by -and and -or: $_ -like '*.ts',
// $_.Name -notmatch '^a' (a property only of a file object).
function isReadTest(tokens, items) {
  return items !== undefined && tokens.length % 4 === 3 && tokens.every((token, index) => {
    const { value, quoted } = token;
    if (index % 4 === 3) return !quoted && /^-(?:and|or)$/i.test(value);
    if (index % 4 === 1) return !quoted && READ_COMPARISON.test(value);
    if (index % 4 === 0) return !quoted && (/^\$(?:_|psitem)$/i.test(value) || (items === 'files' && FILE_ITEM.test(value)));
    return isReadPattern(token, tokens[index - 1].value);
  });
}

const READ_COMPARISON = /^-i?(?:not)?(?:match|like|eq|ne)$/i;
const FILE_ITEM = /^\$(?:_|psitem)\.(?:fullname|name|basename|extension)$/i;

// True for a literal text that means the same for the hook as for PowerShell: no variable, no list, and in a pattern no
// class of wildcards, no escape and no class that only .NET knows (\A, [a-z-[x]], []a]).
function isReadPattern(token, operator) {
  const { value } = token;
  if (token.items || token.unresolved || (token.refs || []).length > 0 || value === '' || (!token.quoted && !/^[\w*?.\\/-]+$/.test(value))) return false;
  if (/like$/i.test(operator)) return !/[[\]`]/.test(value);
  return !/match$/i.test(operator) || !/\\[^\WwWdDsSbBtrn]|\[\^?\]|-\[|\[:|\(\?[^:=!<]/.test(value);
}

// The index right after a ( ), [0] or [0..2]; '' without one.
const memberIndex = text => (/^\[[^\]]*\]/.exec(text) || [''])[0];
const isOneIndex = index => index !== '' && !/,|\.\./.test(index);
const textOfWords = words => words.map(token => token.value).join(' ');
// The methods whose result the hook works out: .Trim(), .Substring(3)
const READ_METHOD = /^\.(?:(trim)\(|substring\((\d+))$/i;

// The output of a ( ) with its index or member put on it: one item of an index, none for a count, the lines .Where({ })
// picks, and every name for any other (THE RULE).
function withMember(output, words, isOneStatement, context) {
  const text = textOfWords(words);
  if (text === '') return output;
  const isCall = words[0].openCalls > 0;
  if (/^\.where\b/i.test(text)) {
    const block = memberBlock(words);
    const mode = isCall && block ? WHERE_MODE.exec(block.rest) : [];
    const picked = afterTest(output, block && isOneStatement && mode ? block.words : null, context);
    // (.Where{ ... }.Count, .Where{ ... }[0])
    if (block && !isCall) return withMember(picked, [{ value: block.rest }], true, context);
    return mode?.[1] && Number(mode[2] ?? 1) === 1 ? { ...picked, oneLine: true } : picked;
  }
  const index = memberIndex(text);
  const member = text.slice(index.length).trim();
  if (NO_PATH_MEMBER.test(member)) return null;
  const picked = isOneIndex(index) ? { ...output, oneLine: true } : output;
  if (member === '') return picked;
  const [, trims, from] = (output.items === 'lines' && READ_METHOD.exec(member)) || [];
  if (trims || from) return withChange(picked, line => (trims ? line.text.trim() : line.text.slice(Number(from))), context);
  const partOf = output.items === 'files' && FILE_ITEM.test(`$_${member}`) ? ITEM_PARTS[member.toLowerCase()] : null;
  return partOf ? withChange(picked, line => partOf(line.name), context) : { ...picked, items: undefined };
}

// The output of a ( ) with the operators after it put on it: the lines a comparison picks, one text for -join, no name for
// one that gives true or false, and every name for any other (THE RULE). `isItem`: it is one item, (x)[0].
function withOperators(output, words, isItem, isValue, context) {
  if (!output) return null;
  const hasOperator = operator => words.some(token => !token.quoted && operator.test(token.value));
  if (isValue && (hasOperator(TRUTH_OPERATOR) || (isItem && COMPARISON.test(words[0]?.value)))) return null;
  let picked = output;
  let at = 0;
  // ((x) -match 'a' + (y): the + comes first)
  const endsTest = token => !token || (!token.quoted && token.value.startsWith('-'));
  for (; isValue && COMPARISON.test(words[at]?.value) && words[at + 1] && endsTest(words[at + 2]); at += 2) {
    picked = afterTest(picked, [{ value: '$_' }, words[at], words[at + 1]], context);
  }
  if (at < words.length) picked = { ...picked, items: undefined };
  if (words.length > 0) picked = { ...picked, isOperated: true };
  return hasOperator(/^-join/i) && !hasOperator(/^-[ci]?split/i) ? { ...picked, isText: true } : picked;
}

// The output as the type before it makes it: [string] one text, [bool] and the numbers no name.
function withCast(output, type) {
  if (!output || POWERSHELL_NAMELESS_CAST.test(type)) return null;
  if (type === '') return output;
  const isText = output.isText || POWERSHELL_TEXT_CAST.test(type);
  return { ...output, isText, items: SAME_LINES_CAST.test(type) ? output.items : undefined, isJoined: true };
}

// The words of a PowerShell statement after its assignment, foreach ($x in or return.
function statementValue(command) {
  const words = withoutTargetType(command.words);
  const assignment = powershellAssignment(words);
  if (assignment) return assignment.valueTokens;
  if (foreachSourceWords(command, command.previous, 'powershell')) return words.slice(2);
  const rest = words.slice(commandStart(words.map(token => token.value), null, 'powershell'));
  return rest[0]?.value.toLowerCase() === 'return' ? rest.slice(1) : rest;
}

// The type that stands alone before the ( ) after a PowerShell command, else ''; ![string](x) is true or false.
function loneCast(command) {
  const value = statementValue(command).at(-1)?.value || '';
  const type = value.replace(/^!+/, '');
  if (!GROUP_OPENERS.has((command.afterOperators || [])[0]) || !POWERSHELL_LONE_CAST.test(type)) return '';
  return type === value ? type : '[bool]';
}

// True when the ( ) after a PowerShell command is the whole value of its statement ($f = (x), $f = [string[]](x)), no argument.
const isGroupValue = command => statementValue(command).length === (loneCast(command) === '' ? 0 : 1);

// cat $(ls -t *.md | head -1), git log -1 --format=%H -- $(git ls-files): the names in the ( ) or $( ) after a command that
// reads the files, or prints commits, are no output (a secret file among them is refused as that command's word).
function readsItsGroup(command, context) {
  if (!GROUP_OPENERS.has((command.afterOperators || [])[0])) return false;
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, context.dialect);
  const name = commandName(words[start] || '');
  const args = words.slice(start + 1);
  if (PATH_PRINTERS.has(name) || printsFileNames(name, args)) return false;
  return namesUseOf(command, context) === 'reads' || (name === 'git' && GIT_REVISION_LISTS.has(args[gitSubcommandIndex(args)]));
}

// A command right before the { of a script block it takes: ForEach-Object {, Where-Object {
const takesBlock = command => (command.afterOperators || [])[0] === '{';

// What one command prints, from its first word that is no assignment, keyword or wrapper on (or the words `from`, as after
// foreach ($f in): a literal list, echo's text, a file listing, or the lines it reads and hands on. null for any other.
function outputOfCommand(line, at, context, from) {
  const command = line.commands[at];
  const { dialect } = context;
  const powershell = dialect === 'powershell';
  // (foreach ($x in $files | sort): the words after `in`)
  const head = foreachSourceWords(command, command.previous, dialect) ? 2 : commandStart(command.words.map(token => token.value), null, dialect);
  const tokens = from || (powershell && targetType(command.words) !== '' ? statementValue(command) : command.words.slice(head));
  if (tokens.length === 0) return null;
  if (printsNothing(command, tokens, dialect)) return silentOutput(context);
  const listsDotnetFiles = powershell ? dotnetFileListing(tokens, context) : null;
  if (listsDotnetFiles) return printedOutput(true, context, listsDotnetFiles);
  // ('a,b'.Split(','), & 'git')
  const isExpression = powershell && !command.afterAmpersand && (command.afterRawOperators || [])[0] !== WORD_PAREN;
  if (isExpression && tokens.every(isListWord)) {
    const output = printedOutput(tokens.some(token => holdsListing(token, context)), context, () => listedValues(tokens, context).map(literalLine), tokens);
    // ($f[0]: one item)
    return { ...output, oneLine: tokens.length === 1 && /^\$\w+\[(?!.*(?:,|\.\.))/.test(tokens[0].value),
      items: tokens.every(token => !((token.candidatesOf || token).refs?.length > 0)) ? 'lines' : undefined };
  }
  if (tokens[0].quoted && isExpression) return null;
  const name = commandName(tokens[0].value);
  const args = tokens.slice(1);
  if (SHELL_TEXT_PRODUCERS.has(name) && !(powershell && args.length === 0) && !viaXargs(command, dialect)) {
    return listingInTexts(name, args, context) || printedOutput(false, context, () => printedTexts(name, args, context).map(literalLine));
  }
  if (!powershell && printsOnlyHeredocs(command)) {
    return printedOutput(false, context, () => command.heredocs.flatMap(heredoc => heredoc.body.split('\n')).map(literalLine));
  }
  const mayList = !viaXargs(command, dialect) && (name === 'git' || SEARCH_COMMANDS.has(name) || NAME_PRINTERS.has(name));
  const argTexts = mayList ? args.map(token => valueTexts(token, context, dialect)) : [];
  if (mayList && !argTexts.includes(TOO_MANY_CANDIDATES) && argTexts.every(texts => texts.length > 0)) {
    const values = argTexts.flat();
    const listing = printsFileNames(name, values) ? fileListing(name, values, context) : null;
    if (listing) return { ...printedOutput(true, context, listing), items: listedItems(name, values) };
  }
  const paths = printedPaths(command, name, args, context);
  if (paths) return paths;
  const values = args.map(token => token.value);
  const filter = lineFilter(line, at, name, values, context);
  const input = filter || powershell ? commandInput(line, at, context) : null;
  const viaBlock = input?.viaBlock || (powershell && takesBlock(command));
  if (input && !filter && takesBlock(command) && givesNoPath(line.commands[groupEndIndex(line.commands, at + 1)])) return null;
  if (!input || (!filter && !input.inGroup && !viaBlock)) return printsUnreadNames(line, at, tokens, context) ? unreadNames(context) : null;
  const marks = { oneLine: input.oneLine || leavesOneLine(name, values),
    isText: input.isText || (name === 'out-string' && !values.some(value => /^-s/i.test(value))) };
  const isWhere = WHERE_COMMANDS.has(name);
  const isSame = isWhere || name.startsWith('sort') || (SAME_LINE_FILTERS.has(name) && values.every(value => SAME_LINE_WORD.test(value)));
  marks.items = isSame ? input.items : undefined;
  if (!input.inGroup) {
    // (`isLost`: a script block the hook cannot read has no names for what comes after it, but see summedOutput)
    const output = filter ? printedOutput(input.runs, context, () => filter(input.lines())) : input;
    return { ...output, ...marks, viaBlock, isLost: input.isLost || !filter, own: filter && input.own && filter(input.own), inPipe: filter ? input.inPipe : null };
  }
  // (a pipe behind a ( ): THE RULE)
  if (COUNT_FILTERS.has(name)) return null;
  return isWhere ? afterTest(input, whereWords(line, at, values), context, marks) : afterStep(input, isSame, filter, context, marks);
}

// The output of a listing whose names the hook does not know, or that only tests something and prints none: no check that
// reads a name gets one from it. `isUnread`: git checkout knows that its word is a path (checkListedCheckout). `isSilent`:
// it names no file, and what the commands beside it print stays a word of the command that takes it.
const unreadNames = context => ({ ...printedOutput(true, context, () => []), isUnread: true });
const silentOutput = context => ({ ...printedOutput(true, context, () => []), isSilent: true });

// True for a command that only tests: ls x >/dev/null 2>&1 && echo main, git diff --name-only | rg -q x.
function printsNothing(command, tokens, dialect) {
  const name = commandName(tokens[0].value);
  const args = tokens.slice(1).map(token => token.value);
  return sendsOutputAway(command, dialect) || (SEARCH_COMMANDS.has(name)
    && (args.includes('--quiet') || shortGroupHas(args, 'q', SEARCH_VALUE_LETTERS[name === 'rg' ? 'rg' : 'grep'])));
}

// files=$(git ls-files); echo "$files" | xargs cat: what echo or a here-string (`tokens`: its words) prints of a variable that
// holds the names of a listing, or of a $( ) that prints them; null when none does.
function listingInTexts(name, tokens, context) {
  if (!tokens.some(token => namesListedFiles(token, context))) return null;
  const output = printedOutput(true, context, () => printedTexts(name, tokens.map(token => withCurrentTexts(token, context)), context).map(literalLine), tokens);
  return { ...output, own: printedTexts(name, tokens, context).map(literalLine), oneLine: tokens.some(token => holdsListing(token, context, true)) };
}

// True for a value that ends as a number or a date: $_.Length, or the command $_.Split(' ' before a ) and .Count.
function givesNoPath(command) {
  if (!command) return false;
  const last = (command.afterOperators || [])[0] === ')' ? command.next?.words[0] : command.words.at(-1);
  const [member] = /(?:\]|\w|^)(\.\w+)$/.exec(last?.value || '')?.slice(1) || [''];
  return NO_PATH_MEMBER.test(member);
}

// True when a command (`tokens`: its words) prints file names the hook cannot list: those of a folder or with an unknown
// word (ls src, git diff --name-only "$base"), or a part of a listing's lines (awk '/^ M/{print $2}').
function printsUnreadNames(line, at, tokens, context) {
  const command = line.commands[at];
  const name = commandName(tokens[0].value);
  const isPart = ([first, operator]) => first.value.startsWith('$') && (!operator || NAME_PART_OPERATOR.test(operator.value));
  if (context.dialect === 'powershell' && isPart(tokens)) return !givesNoPath(command) && holdsListedFiles(tokens[0], context);
  if (PART_FILTERS.has(name)) return !viaXargs(command, context.dialect) && Boolean(commandInput(line, at, context)?.runs);
  const values = tokens.slice(1).map(token => token.value);
  // Resolve-Path src/*.js, realpath src/*.js
  if (PATH_PRINTERS.has(name) && values.some(value => SEARCH_GLOB_CHARACTER.test(value))) return !viaXargs(command, context.dialect);
  const lists = FOLDER_LISTERS.has(name) || name === 'fd' || !NAME_PRINTERS.has(name);
  return lists && printsFileNames(name, values) && !values.some(value => GIT_REFS_FOLDER.test(value));
}

// What the lines of a listing are to a test in the same command line (`items` of THE RULE): the texts as the program gives
// them here too, or file objects; undefined for a form that prints them in another way (gci -Name, git ls-files -z).
function listedItems(name, args) {
  if (args.some(arg => /^-(?:n[a-z]*|\w*[z0]|-null|-print0|-format.*|-path-sep.*)$/i.test(arg))) return undefined;
  return (FOLDER_LISTERS.has(name) && name !== 'eza') || name === 'get-item' || name === 'gi' ? 'files' : 'lines';
}

// Commands that give the lines of their pipe unchanged, beside Sort-Object, and the words with which they do: select -First 3
const SAME_LINE_FILTERS = new Set(['select-object', 'select', 'get-unique', 'gu', 'head', 'tail', 'out-string']);
const SAME_LINE_WORD = /^(?:-(?!e|p)[a-z]+(?::?\d+)?|-?\d+)$/i;

// What a PATH_PRINTERS command prints for the variables among its words: $p = Resolve-Path $_, p=$(realpath "$f"); null for
// another command or without one.
function printedPaths(command, name, args, context) {
  const { dialect } = context;
  if (!(dialect === 'powershell' ? PATH_PRINTERS : POSIX_PATH_PRINTERS).has(name) || viaXargs(command, dialect)) return null;
  const isVariable = token => (token.candidatesOf || token).refs?.length > 0;
  if (!args.some(isVariable)) return null;
  const output = printedOutput(true, context, () => {
    const current = args.map(token => withCurrentTexts(token, context));
    const texts = name === 'join-path' ? joinedPathTexts(command, current, context)
      : joinedLists(current.filter(isVariable).map(token => token.candidates || []));
    return texts === TOO_MANY_CANDIDATES ? [] : texts.map(text => listedLine(text.replace(/^-\w+:/, '')));
  }, args);
  return { ...output, oneLine: true };
}

// The sed scripts that leave one line, with -n and without, and the awk programs: one rule for one line, one that ends
// with its first line, or the last line printed at the end (END{print NR} is a count). A s/a/b/ in the script and a BEGIN
// that prints nothing change none of that.
const SED_LINE = '(?:\\d+|\\$(?:\\w+|\\{\\w+\\}|\\(.*\\))?)';
const SED_PRINTS_ONE_LINE = new RegExp(`^${SED_LINE}\\s*(?:p(?:\\s*;\\s*(?:${SED_LINE})?\\s*q)?|\\{\\s*p\\s*(?:;\\s*q\\s*)?;?\\s*\\})$`);
const SED_KEEPS_ONE_LINE = new RegExp(`^(?:(?:1\\s*d\\s*;\\s*2|1)\\s*q|${SED_LINE}\\s*(?:!\\s*d|q\\s*;\\s*d))$`);
const SED_SUBSTITUTION = /(^|[;{])\s*(?:\d+|\$)?\s*s([^\w\s\\;{}])(?:\\.|(?!\2)[^\\])*\2(?:\\.|(?!\2)[^\\])*\2[gIi\d]*\s*(?=[;}]|$)/g;
const AWK_SETUP = /^BEGIN\s*\{(?![^{}]*\bprint)[^{}]*\}\s*;?\s*/;
const AWK_LINE = 'NR\\s*==\\s*(?:\\$\\{\\w+\\}|\\$\\((?:[^()]|\\([^()]*\\))*\\)|\\$(?![({])|[^\\s{}|,;$])+\\s*';
const AWK_FIELD = '\\$(?:\\d+|NF)';
const AWK_ONE_LINE = new RegExp([`${AWK_LINE}(?:&&[^{}|,]*)?(?:\\{[^{}]*\\})?`, '[^{}]*\\{(?![^{}]*\\bif\\b)[^{}]*\\bexit\\s*;?\\s*\\}',
  `\\{\\s*if\\s*\\(\\s*${AWK_LINE}\\)\\s*(?:\\{[^{}]*\\bprint\\b[^{}]*\\}|print\\b[^{};]*);?\\s*\\}`,
  '\\{\\s*print\\s*;?\\s*\\}\\s*;?\\s*NR\\s*==\\s*1\\s*\\{\\s*exit\\s*;?\\s*\\}',
  `(?:[^{}]*\\{\\s*(\\w+)(?:\\[NR\\])?\\s*=\\s*${AWK_FIELD}\\s*;?\\s*\\})?\\s*END\\s*\\{\\s*print(?:\\s+(?:${AWK_FIELD}|\\1(?:\\[NR\\])?))?\\s*;?\\s*\\}`]
  .map(rule => `^${rule}$`).join('|'));

// True when a filter may leave one line of many: head -1, tail -n 1, sed -n 5p, grep -m1, awk 'NR==1', select -First 1.
function leavesOneLine(name, args) {
  const text = args.join(' ');
  if (name === 'head' || name === 'tail') return /(?:^|\s)-(?:n\s*|-lines[= ])?1(?=\s|$)/.test(text);
  if (name === 'sed') {
    const printsOnly = shortGroupHas(args, 'n', 'efl') || args.includes('--quiet') || args.includes('--silent');
    const script = args.filter(arg => !/^-./.test(arg)).join(';').replace(SED_SUBSTITUTION, '$1')
      .replace(/([;{])[;\s]+/g, '$1').replace(/^;/, '').replace(/;$/, '').trim();
    return (printsOnly ? SED_PRINTS_ONE_LINE : SED_KEEPS_ONE_LINE).test(script);
  }
  if (name === 'awk' || name === 'gawk') return AWK_ONE_LINE.test((positionals(args, AWK_SYNTAX.valueFlags)[0] || '').trim().replace(AWK_SETUP, ''));
  if (name === 'select-object' || name === 'select') return /(?:^|\s)-(?:[fl]\w*[: ]1|i\w*[: ]\d+)(?=\s|$)/i.test(text);
  return SEARCH_COMMANDS.has(name) && /(?:^|\s)(?:-[a-zA-Z]*m\s*|--max-count[= ])1(?=\s|$)/.test(text);
}

// True for a word with a variable that holds the names of a listing not run yet ($files = git ls-files, "$files");
// `single`: one of them at a time, as a loop's variable or that of read does.
function holdsListing(token, context, single = false) {
  const { dialect } = context;
  const written = token.candidatesOf || token;
  return (written.refs || []).some(ref => {
    const variable = ref.kind === 'substitution' ? null : variableAt(written.value, ref.offset, dialect, ref.quoted);
    const name = variable && (variable.name || variable.list);
    const held = name ? context.candidates.get(candidateKey(name, dialect)) : null;
    return typeof held === 'function' && !(single && (variable.list || held.asText));
  });
}

// A word with the texts its variables may hold now, the names of a listing among them.
function withCurrentTexts(token, context) {
  const written = token.candidatesOf || token;
  return (written.refs || []).length === 0 ? token : { ...token, candidates: candidateTexts(written, context, context.dialect) };
}

// What `read` makes of a word: at once, or, for one with a variable that holds the names of a listing, when a command needs
// them, so the listing is not run before and the variable set from it (y=$x, for f in $files) is known to hold names too.
function textsWhenNeeded(token, context, read) {
  if (!holdsListedFiles(token, context)) return read(token);
  const output = printedOutput(true, context, () => read(withCurrentTexts(token, context)), [token]);
  const { namesUse } = context;
  context.namesUse = 'none';
  const own = read(withCurrentTexts(token, context));
  context.namesUse = namesUse;
  return Object.assign(() => output.lines(), { own });
}

// The values of a PowerShell expression that is only quoted texts, variables and lists of them.
function listedValues(tokens, context) {
  const texts = joinedLists(tokens.filter(token => !/^,+$/.test(token.value))
    .map(token => token.items || valueTexts(token, context, 'powershell')));
  return texts === TOO_MANY_CANDIDATES ? [] : texts.filter(Boolean);
}

// The lines echo, printf or Write-Output prints (each item of a PowerShell list is one).
function printedTexts(name, args, context) {
  if (context.dialect === 'powershell') return listedValues(args.filter(token => token.quoted || !token.value.startsWith('-')), context);
  const texts = candidateLines(name, args, context, context.dialect);
  return texts === null || texts === TOO_MANY_CANDIDATES ? [] : texts.flatMap(text => text.split(/[\n\0]/)).filter(Boolean);
}

// What a command reads: the left side of its pipe (past the script block of a Where-Object), or its own here-string,
// heredoc or < <( ); null when the hook knows none of it.
function commandInput(line, at, context) {
  const { commands, producers } = line;
  const command = commands[at];
  const producer = producers[at];
  if (!producer) return context.dialect === 'posix' ? redirectedInput(line, at, context) : null;
  const { start, end, argument } = producer;
  if (start > 0 && command.beforeOperators.includes('}') && takesBlock(commands[start - 1])) return outputOfCommand(line, start - 1, context);
  if (context.dialect !== 'powershell') return argument ? null : outputOfRange(line, start, end, context);
  if (command.afterOuter && !argument) return outputOfRange(line, start, end, context);
  const { first, isGroup } = elementStart(commands, end + 1);
  if (isGroup || first === end) return outputOfRange(line, first, end, context);
  // (a block that ends with a method call: only a ( ) gives the names after it, a pipe straight to a reader does not)
  if (takesBlock(commands[first])) {
    const output = outputOfCommand(line, first, context);
    return output && { ...output, inPipe: output.isJoined ? undefined : null };
  }
  // ($f = (git ls-files) | sort: the ( ) is the value, no argument; 'a' + (git ls-files) | sort)
  const [value] = statementValue(commands[first]);
  const isSum = isAddition(commands[first].words.at(-1)) && (value.quoted || /^[$[]/.test(value.value));
  return isSum || isGroupValue(commands[first]) ? outputOfRange(line, first + 1, end, context) : null;
}

// Where the part of a PowerShell pipe that ends before the | of the command `at` starts: { first (its first command),
// isGroup (it starts with a ( )) }. A ( ), a method call, what stands after them and a + over a line break belong to it.
function elementStart(commands, at) {
  let depth = 0;
  for (let first = at; ; first--) {
    const before = commands[first].beforeRawOperators || [];
    const operators = first === at ? before.slice(0, before.findLastIndex(operator => PIPE_OPERATORS.has(operator))) : before;
    let isGroup = false;
    for (const operator of operators.toReversed()) {
      if (operator === WORD_PAREN || GROUP_CLOSE_OPERATORS.has(operator)) {
        depth++;
      } else if (depth > 0) {
        if (GROUP_OPEN_OPERATORS.has(operator)) {
          depth--;
          isGroup = true;
        }
      } else if (operator !== '\n' || (first < at && !isAddition(commands[first - 1]?.words.at(-1)))) {
        return { first, isGroup };
      }
    }
    if (first === 0) return { first, isGroup };
    depth -= openCalls(commands[first - 1]) + openBraces(commands[first - 1]);
    // (a pipe in the block of .Where({ ... }))
    if (depth < 0) return { first: first - 1, isGroup: false };
  }
}

// The text after <<< or <<, or the output of < <( ), that a bash command reads.
function redirectedInput(line, at, context) {
  const command = line.commands[at];
  if (command.hereStrings.length > 0) {
    const text = command.hereStrings.at(-1);
    const body = /^\$\(([\s\S]*)\)$/.exec(text);
    const output = body && outputOfBody(body[1], context, 'posix');
    if (output) return output;
    // done <<< "$files"
    const listing = listingInTexts('echo', lex(`"${text.replace(/"/g, '')}"`, 'posix').tokens, context);
    if (listing) return listing;
    return printedOutput(false, context, () => {
      const texts = wordTexts(text, context);
      return texts === TOO_MANY_CANDIDATES ? [] : texts.flatMap(value => value.split('\n')).filter(Boolean).map(literalLine);
    });
  }
  if (command.heredocs.length > 0) {
    return printedOutput(false, context, () => command.heredocs.at(-1).body.split('\n').filter(Boolean).map(literalLine));
  }
  if (!command.afterInputProcess || at + 1 >= line.commands.length) return null;
  return outputOfRange(line, at + 1, groupEndIndex(line.commands, at + 1), context);
}

// The candidates `read` or `mapfile` gives its variables, and those variables: [name, texts] pairs. As in bash, read cuts
// a line at the characters of IFS, one field for each variable and the rest of the line for the last; with an IFS the
// hook cannot read, each variable may hold the whole line.
function readVariables(line, at, context) {
  const { words: tokens } = line.commands[at];
  const start = commandStart(tokens.map(token => token.value), null, 'posix');
  const command = tokens[start]?.value;
  if (!VARIABLE_READ_COMMANDS.has(command)) return [];
  const takesValue = command === 'read' ? /^-[a-zA-Z]*[dinNptu]$/ : /^-[a-zA-Z]*[dnOsuCc]$/;
  // (-d'' is one quoted word)
  const isFlagValue = token => Boolean(token) && !token.quoted && takesValue.test(token.value);
  const args = tokens.slice(start + 1);
  const named = args.filter((token, index) => /^[A-Za-z_]\w*$/.test(token.value) && !isFlagValue(args[index - 1])).map(token => token.value);
  const names = named.length > 0 ? named : [command === 'read' ? 'REPLY' : 'MAPFILE'];
  const input = readInput(line, at, context);
  if (!input) return names.map(name => [name, []]);
  const fillsArray = args.some(token => /^-[a-zA-Z]*a$/.test(token.value));
  const separators = command === 'read' && (fillsArray || names.length > 1) ? readSeparators(tokens.slice(0, start), context) : null;
  if (separators === null) return names.map(name => [name, candidateNames(input, context)]);
  const fieldsAt = position => item => {
    const fields = readFields(item.text, separators, fillsArray ? Infinity : names.length);
    const taken = fillsArray ? fields : fields.slice(position, position + 1);
    return taken.map(field => (item.listed ? listedLine(field, field.includes(item.name) ? item.name : field) : literalLine(field)));
  };
  return names.map((name, position) => [name,
    candidateNames(printedOutput(input.runs, context, () => input.lines().flatMap(fieldsAt(position))), context)]);
}

// The characters `read` cuts a line at: those of the IFS= before it, else of the shell's IFS; null when it is computed.
function readSeparators(prefixTokens, context) {
  const own = prefixTokens.findLast(token => token.value.startsWith('IFS='));
  if (own) return own.unresolved ? null : own.value.slice('IFS='.length);
  return variableValue('IFS', context, 'posix').value ?? null;
}

// The fields bash makes of a line: blanks around a field go, any other separator ends one, the last field is the rest.
function readFields(text, separators, count) {
  const blanks = characterClass(separators.replace(/[^ \t\n]/g, ''));
  const others = characterClass(separators.replace(/[ \t\n]/g, ''));
  const separator = new RegExp(`${blanks}*${others}${blanks}*|${blanks}+`);
  let rest = text.replace(new RegExp(`^${blanks}+|${blanks}+$`, 'g'), '');
  const fields = [];
  while (fields.length < count - 1) {
    const cut = separator.exec(rest);
    if (!cut) break;
    fields.push(rest.slice(0, cut.index));
    rest = rest.slice(cut.index + cut[0].length);
  }
  return [...fields, rest];
}

// What `read` or `mapfile` reads: its own input, else that of the loop it opens (while read f; do ...; done < <(x)).
function readInput(line, at, context) {
  const own = commandInput(line, at, context);
  if (own) return own;
  let depth = blockDepthChange(line.commands[at]);
  for (let end = at + 1; depth > 0 && end < line.commands.length; end++) {
    depth += blockDepthChange(line.commands[end]);
    if (depth === 0) return redirectedInput(line, end, context);
  }
  return null;
}

// The names the text of a $( ) lists; null when it lists none (candidateOutputs reads the text echo and printf print).
function outputOfBody(body, context, dialect) {
  const commands = splitCommands(lex(body, dialect).tokens, dialect);
  if (commands.length === 0) return null;
  const output = outputOfRange({ commands, producers: pipeProducers(commands, dialect) }, 0, commands.length - 1, { ...context, dialect });
  return output && output.runs ? { ...output, isSilent: Boolean(output.isSilent) } : null;
}

// The names among the lines a reader gets that are checked one by one: every literal, and of a listing the secret files.
function namesToCheck(lines, context) {
  const checksAll = lines.length <= MAX_CANDIDATE_TEXTS;
  let scanned = 0;
  const names = lines.filter(line => {
    if (++scanned % SEARCH_LISTING_CHECK_INTERVAL === 0) stopWhenOutOfTime();
    return (checksAll && !line.listed) || namesSecretFile(line.name, context);
  });
  names.filter(line => line.listed).forEach(line => listedSecretNames.add(line.name));
  return [...new Set(names.map(line => line.name))].slice(0, MAX_CANDIDATE_TEXTS);
}

// The file names listings gave to a reader, for the refusal's text (secretReadBlocked).
const listedSecretNames = new Set();

// The names an output holds as the candidates of a word or variable: at once for literals, else worked out when a command
// that reads files takes them (heldCandidates).
const candidateNames = (output, context) => (output.isText ? candidateOutput(output, context)
  : laterWhenRun(output, () => namesToCheck(output.lines(), context)));

// The output as the one text a $( ) gives. A text of several lines ends in one that names no file: in quotes it is no
// path. When the pipe may leave one line (head -1), any of the names may be that line.
const candidateOutput = (output, context) => laterWhenRun(output, () => {
  const lines = output.lines();
  const names = namesToCheck(lines, context);
  return names.length === 0 || lines.length === 1 || output.oneLine ? names : [[...names, '...'].join('\n')];
});

// candidateNames for a variable, with the text that a listing is in quotes.
const candidateValue = (output, context) => (output.runs
  ? Object.assign(candidateNames(output, context), { asText: candidateOutput(output, context) }) : candidateNames(output, context));

function laterWhenRun(output, texts) {
  const fedTexts = () => {
    const names = texts();
    return withOwnParts(names, names.map(name => [name, '']));
  };
  if (!output.runs) return fedTexts();
  let known = null;
  const later = () => {
    known = known || fedTexts();
    return known;
  };
  const own = output.own && withOwnParts(output.own.map(line => line.name), output.own.map(line => [line.name, '']));
  return Object.assign(later, { own, isSilent: output.isSilent, isUnread: output.isUnread });
}

// Which lines a command that reads its input hands on, as a function of them; null when it prints something else.
function lineFilter(line, at, name, args, context) {
  const command = line.commands[at];
  const block = takesBlock(command);
  if (COUNT_FILTERS.has(name)) return null;
  // % FullName, % { Join-Path $PWD $_ }: the path of each item; another block may print anything
  if (FOREACH_COMMANDS.has(name)) {
    const printsPath = block ? printsItemPath(line.commands.slice(at + 1, groupEndIndex(line.commands, at + 1) + 1))
      : args.length === 1 && POWERSHELL_ITEM_PATH.test(`$_.${args[0]}`);
    return printsPath ? lines => lines : null;
  }
  if (viaXargs(line.commands[at], context.dialect)) return SECRET_SAFE_COMMANDS.has(name) ? lines => lines : null;
  // (PowerShell's cat reads the files the pipe names)
  if (['cat', 'tac', 'nl'].includes(name) && context.dialect === 'posix') return args.some(arg => !arg.startsWith('-')) ? null : lines => lines;
  if (!LINE_FILTERS.has(name)) return null;
  if (WHERE_COMMANDS.has(name)) {
    return whereFilter(whereWords(line, at, args));
  }
  // awk '/x/', sed -n '/x/p', cut -d/ -f1: some of the lines, or a part of each
  if (['awk', 'gawk', 'sed'].includes(name)) return args.some(arg => /^\s*!?\s*\/|\$\d+\s*!?[=~]/.test(arg)) ? null : lines => lines;
  if (name === 'cut') return args.some(arg => /^-d.?\/|^\/$/.test(arg)) ? null : lines => lines;
  if (!SEARCH_COMMANDS.has(name)) return lines => lines;
  if (shortGroupHas(args, 'c', SEARCH_VALUE_LETTERS.grep) || args.includes('--count')) return null;
  return searchedFiles(name, args).some(arg => arg !== '-') ? null : searchFilter(name, args);
}

// The words of the test of a Where-Object: those of its block, or of its simple form (? Name -like x).
function whereWords(line, at, args) {
  const { commands } = line;
  if (!takesBlock(commands[at])) return [{ value: `$_.${args[0]}` }, ...commands[at].words.slice(-args.length + 1)];
  return commands.slice(at + 1, groupEndIndex(commands, at + 1) + 1).flatMap(inner => inner.words);
}

// True when all a script block does is to print the path of its item: { $_ }, { "$PWD/$_" }, { $_.FullName },
// { Resolve-Path $_ }.
function printsItemPath(commands) {
  const [first, ...rest] = commands.length === 1 ? commands[0].words : [];
  if (!first) return false;
  if (PATH_PRINTERS.has(commandName(first.value))) return rest.some(token => PIPELINE_ITEM.test(token.value));
  return rest.length === 0 && (/^(?:\S*[\\/])?\$(?:_|psitem)$/i.test(first.value) || (!first.quoted && POWERSHELL_ITEM_PATH.test(first.value)));
}

// True when xargs runs the command: it takes the names as its words.
function viaXargs(command, dialect) {
  const words = command.words.map(token => token.value);
  return runsByXargs(words, commandStart(words, null, dialect));
}

// The files grep or rg searches: its words after the pattern, without the values of its flags (rg -m 1 x).
function searchedFiles(name, args) {
  const syntax = PATTERN_FIRST_COMMANDS.get(name);
  const { valueFlags, patternFlags, fileFlags } = syntax;
  const words = positionals(args, new Set([...valueFlags, ...patternFlags]), new Set(), true);
  const givesPattern = args.some(arg => patternFlags.has(arg) || fileFlags.has(arg) || /^--(?:regexp|file)=/.test(arg)
    || patternOption(arg, syntax));
  return givesPattern ? words : words.slice(1);
}

// The lines grep or rg prints: those that match its pattern; every line when the hook cannot read the pattern.
function searchFilter(name, args) {
  const syntax = PATTERN_FIRST_COMMANDS.get(name);
  const has = (letter, flag) => shortGroupHas(args, letter, SEARCH_VALUE_LETTERS[name === 'rg' ? 'rg' : 'grep']) || args.includes(flag);
  const given = args.flatMap((arg, index) => (syntax.patternFlags.has(args[index - 1]) ? [arg] : arg.startsWith('--regexp=') ? [arg.slice(9)] : []));
  const patterns = given.length > 0 ? given : positionals(args, syntax.valueFlags, new Set(), true).slice(0, 1);
  const isFixed = name === 'fgrep' || has('F', '--fixed-strings');
  // in grep's basic syntax \( \| \+ are the operators and ( | + the characters
  const isBasic = name === 'grep' && !isFixed && !has('E', '--extended-regexp') && !has('P', '--perl-regexp');
  const toSource = pattern => {
    if (isFixed) return pattern.replace(/[\\^$.*+?()[\]{}|]/g, '\\$&');
    return isBasic ? pattern.replace(/\\?[+?(){}|]/g, match => (match.length === 2 ? match[1] : `\\${match}`)) : pattern;
  };
  const whole = has('x', '--line-regexp');
  let matchers;
  try {
    matchers = patterns.map(pattern => new RegExp(whole ? `^(?:${toSource(pattern)})$` : toSource(pattern), has('i', '--ignore-case') ? 'i' : ''));
  } catch {
    return lines => lines;
  }
  if (matchers.length === 0 || has('f', '--file')) return lines => lines;
  const inverted = has('v', '--invert-match');
  return lines => lines.filter(line => matchers.some(matcher => matcher.test(line.text)) !== inverted);
}

const COMPARISON = /^-[ci]?(not)?(match|like|eq|ne)$/i;
// The operators that give true or false for a list too, and all that a ( ) with an index or member is compared by
const TRUTH_OPERATOR = /^-(?:[ci]?(?:not)?(?:contains|in)|and|or|xor|is(?:not)?)$/i;
const GROUP_OPERATOR = /^-(?:[ci]?(?:not)?(?:match|like|contains|in|eq|ne|gt|ge|lt|le)|and|or|xor)$/i;
const ITEM_PARTS = {
  '': name => name, '.fullname': name => name, '.path': name => name,
  '.name': name => path.win32.basename(name), '.extension': name => path.win32.extname(name),
  '.basename': name => path.win32.basename(name, path.win32.extname(name)),
};

// The lines Where-Object lets through, from its comparisons of the item with a literal ($_ -like '*.ts', Name -eq x);
// every line when it compares nothing (Test-Path $_), null when it compares in a way the hook does not read. A line stays
// when one spelling of its item passes: the text, the name in it (git status prints more), of a file object ('files') also
// the name without its folder.
function whereFilter(tokens, items) {
  const values = tokens.map(token => token.value);
  const operators = values.flatMap((value, index) => (COMPARISON.test(value) || /^-(?:not)?(?:in|contains)$/i.test(value) ? [index] : []));
  if (operators.length === 0) return lines => lines;
  if (values.some(value => /^(?:-not|!.*)$/i.test(value))) return null;
  // (a side of -or that compares no name lets every line through)
  const or = values.findIndex(value => value.toLowerCase() === '-or');
  if (or >= 0) {
    const sides = [tokens.slice(0, or), tokens.slice(or + 1)].map(side => whereFilter(side, items));
    return sides.includes(null) ? null : lines => lines.filter(line => sides.some(side => side([line]).length > 0));
  }
  const tests = [];
  for (const index of operators) {
    const operator = COMPARISON.exec(values[index]);
    const item = /^\$(?:_|psitem)(\.\w+)?$/i.exec(values[index - 1] || '');
    const partOf = item ? ITEM_PARTS[(item[1] || '').toLowerCase()] : undefined;
    const spellings = line => (item[1] ? [partOf(line.name)] : [line.text, line.name, ...(items === 'files' ? [path.win32.basename(line.name)] : [])]);
    const right = values[index + 1];
    // ($_ -ne $null, $_.Length -gt 0: no choice by name)
    if (operator && /^(?:\$null|)$/i.test(right ?? '')) continue;
    if (!operator || !partOf || !right || right.startsWith('$')) return null;
    const test = comparisonTest(operator[2].toLowerCase(), right);
    if (!test) return null;
    // (\w and \b know more letters in .NET)
    const knowsMore = line => items !== undefined && /\\[wdb]/i.test(right) && /[^\x00-\x7f]/.test(line.text);
    tests.push(line => knowsMore(line) || spellings(line).some(text => test(text) !== Boolean(operator[1])));
  }
  return lines => lines.filter(line => tests.every(test => test(line)));
}

// One comparison of PowerShell as a test of a text; null for a pattern the hook cannot read.
function comparisonTest(operator, right) {
  if (operator === 'like') return text => lib.secrets.globMatches(right, text);
  if (operator !== 'match') return text => (text.toLowerCase() === right.toLowerCase()) === (operator === 'eq');
  try {
    const pattern = new RegExp(right, 'i');
    return text => pattern.test(text);
  } catch {
    return null;
  }
}

// git checkout $(git ls-files -m), git diff --name-only | xargs git checkout, for f in $files; do git checkout "$f"; done: a
// word that comes from a listing of files is a path, so git throws the changes in those files away. A word from any other
// source is usually a branch and stays allowed, and so does a listing in another place (xargs -I{} git -C {} checkout main).
function checkListedCheckout(command, line, at, context) {
  const written = command.words.map(token => token.value);
  const start = commandStart(written, null, context.dialect);
  if (commandName(written[start] || '') !== 'git') return;
  const { lastGroup } = command;
  const xargs = isListing(command.fedNames) ? command.xargsSource : null;
  const tokens = (xargs || command).words.slice(start + 1)
    .map(token => (xargs?.replace && token.value.includes(xargs.replace) ? { ...token, listed: true } : token));
  if (xargs && xargs.replace === null) tokens.push({ value: XARGS_INPUT_WORD, listed: true });
  if (lastGroup && !command.afterResolved) tokens.push(lastGroup);
  // git checkout HEAD (git ls-files -m), git checkout (git merge-base main HEAD) $_
  if (context.dialect === 'powershell') {
    tokens.push({ value: '', listed: isListing(groupNames(command, line, at, context)) },
      ...(wordsAfterGroups(command) || []));
  }
  refuseListedCheckout(tokens, context);
}

// `tokens`: the words after git, a name from a listing marked `listed` or found by its expansions.
function refuseListedCheckout(tokens, context) {
  const args = tokens.map(token => token.value);
  const index = gitSubcommandIndex(args);
  if (args[index] !== 'checkout' || args.some(arg => GIT_SAFE_FLAGS.has(arg))) return;
  if (tokens.slice(index + 1).some(token => token.listed || namesListedFiles(token, context))) pathCheckoutBlocked();
}

// git diff | git apply -R: a diff of the work tree put back throws its changes away as git checkout -- <file> does. Any other
// reverse patch asks (shell-policy.json: git-apply-reverse, patch-reverse), also git diff > x.patch; git apply -R x.patch: the
// file keeps the changes, unless git diff wrote no patch into it (git diff --stat > x.patch).
function checkReversedDiff(command, line, at, context) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, context.dialect);
  const args = words.slice(start + 1);
  if (!appliesInReverse(commandName(words[start] || ''), args)) return;
  const readsLossyFile = [...args, ...command.inputs].some(word => holdsLossyDiff(word.replace(/^(?:-i|--input=)/, ''), context));
  if (readsLossyFile || printsWorkTreeDiff(command.afterInputProcess ? line.commands[at + 1] : null, context) || readsWorkTreeDiff(line, at, context)) {
    stop('never discard changes you did not make', 'git diff to see the changes; restoring files needs the owner\'s go');
  }
}

// The value letters keep git apply -p1 and patch -i <file> from being read as a group with an R. git apply with one of the
// harmless flags only looks, or takes the changes out of the index and leaves the files alone.
const GIT_APPLY_VALUE_LETTERS = 'pC';
const PATCH_VALUE_LETTERS = 'pidoDFgBrVxYz';
const GIT_APPLY_HARMLESS_FLAG = /^--(?:check|stat|numstat|summary|cached)$/;

function appliesInReverse(name, args) {
  if (name === 'patch') return hasGitFlag(args, '--reverse', 5, 'R', PATCH_VALUE_LETTERS) && !args.includes('--dry-run');
  if (name !== 'git') return false;
  const index = gitSubcommandIndex(args);
  const rest = args.slice(index + 1);
  return args[index] === 'apply' && hasGitFlag(rest, '--reverse', 5, 'R', GIT_APPLY_VALUE_LETTERS) && !rest.some(arg => GIT_APPLY_HARMLESS_FLAG.test(arg));
}

const holdsLossyDiff = (word, context) => context.lossyDiffFiles.size > 0 && context.lossyDiffFiles.has(scriptFileKey(word, context));

// True when the pipe that feeds a command starts with a diff of the work tree (git diff | tee a.patch | git apply -R) that
// `printsDiff` takes, or with a file of lossyDiffFiles.
function readsWorkTreeDiff({ commands, producers }, at, context, printsDiff = printsWorkTreeDiff) {
  for (let producer = producers[at]; producer; producer = producers[producer.start]) {
    const isDiff = printer => printsDiff(printer, context)
      || [...printer.words.map(token => token.value), ...printer.inputs].some(word => holdsLossyDiff(word, context));
    if (commands.slice(producer.start, producer.end + 1).some(isDiff)) return true;
  }
  return false;
}

// git diff and git stash show print changes of the work tree; not git diff --cached or a diff of two commits.
function printsWorkTreeDiff(command, context) {
  const words = command ? command.words.map(token => token.value) : [];
  const start = commandStart(words, null, context.dialect);
  if (commandName(words[start] || '') !== 'git') return false;
  const args = words.slice(start + 1);
  const index = gitSubcommandIndex(args);
  const rest = args.slice(index + 1);
  if (args[index] === 'stash') return rest[0] === 'show';
  if (args[index] !== 'diff' || rest.some(arg => /^--(?:cached|staged)$/.test(arg))) return false;
  const folders = commandFolders(context, gitFolderChanges(args.slice(0, index), words.slice(0, start)));
  const revisions = beforeDashes(rest).filter(arg => !arg.startsWith('-') && !folders.some(folder => pathExists(folder, toWindowsPath(arg))));
  return revisions.length < 2 && !revisions.some(arg => /[^/\\.]\.\.|\.\.\.?[^/\\.]/.test(arg));
}

// Flags with which git diff prints no patch, or one git apply cannot read. git stash show prints a patch only with -p.
const NO_PATCH_FLAG = /^(?:-s|--(?:no-patch|quiet|(?:compact-)?summary|check|raw|name-only|name-status|word-diff|color-words|(?:num|short|dir)?stat)(?:=.*)?|--color(?:=always)?)$/;

function printsLossyDiff(command, context) {
  if (!printsWorkTreeDiff(command, context)) return false;
  const words = command.words.map(token => token.value);
  return words.some(word => NO_PATCH_FLAG.test(word)) || (words.includes('stash') && !words.some(word => /^(?:-p|-u|--patch)$/.test(word)));
}

// The files this command writes a diff without its changes to: git diff --stat > x.patch, --output=x.patch, git diff --stat | tee x.patch
function recordLossyDiffFiles(command, line, at, context, files) {
  const printsDiff = printsLossyDiff(command, context);
  if (!printsDiff && !(files.length > 0 && readsWorkTreeDiff(line, at, context, printsLossyDiff))) return;
  const words = command.words.map(token => token.value);
  const outputs = words.map((word, position) => (words[position - 1] === '--output' ? word : /^--output=(.+)/.exec(word)?.[1])).filter(Boolean);
  [...files, ...(printsDiff ? outputs : [])].forEach(file => context.lossyDiffFiles.add(scriptFileKey(file, context)));
}

// True for a word with an expansion that gives names of a listing: $(git ls-files), or a variable of holdsListedFiles.
function namesListedFiles(token, context) {
  const { refs = [] } = token.candidatesOf || token;
  return holdsListedFiles(token, context)
    || refs.some(ref => ref.kind === 'substitution' && outputOfBody(ref.body, context, context.dialect)?.isSilent === false);
}

// True for candidates that hold the names of a listing, not only the test of one (ls x >/dev/null && echo main).
const isListing = texts => typeof texts === 'function' && !texts.isSilent;

// holdsListing, also for a part of the names (${f#./}, $_.Substring(3)) and a PowerShell splat (@files).
function holdsListedFiles(token, context) {
  const { dialect } = context;
  const { value, refs = [], quoted } = token.candidatesOf || token;
  const splat = dialect === 'powershell' && !quoted ? POWERSHELL_SPLAT.exec(value) : null;
  const names = splat ? [splat[1]] : refs.filter(ref => ref.kind !== 'substitution').map(ref => {
    const variable = variableAt(value, ref.offset, dialect, ref.quoted);
    const member = variable?.complex && dialect === 'powershell' ? value.slice(ref.offset + variable.length) : '';
    if (member && !NO_PATH_MEMBER.test(member)) return /^\$(\w+)/.exec(value.slice(ref.offset))?.[1];
    return variable?.name || variable?.list || variable?.expansion?.name;
  });
  return names.some(name => Boolean(name) && isListing(context.candidates.get(candidateKey(name, dialect))));
}

// What a command does with file names among its words: 'reads' (the files, so a listing is worth running), 'sets' (it gives
// them to a variable) or 'none' (it only shows, tests, changes or deletes them).
function namesUseOf(command, context) {
  const { dialect } = context;
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  if (start >= words.length) return 'sets';
  // "- $_" + [IO.File]::ReadAllText($_)
  if (dialect === 'powershell' && dotnetCallText(words).search(DOTNET_FILE_READ) >= 0) return 'reads';
  const entry = dialect === 'powershell' ? hashtableEntry(command.words.slice(start)) : null;
  if (entry) return entry.length > 0 ? namesUseOf({ ...command, words: entry }, context) : 'none';
  const name = commandName(words[start]);
  if (DECLARE_COMMANDS.has(name) || name === 'for' || name === 'select') return 'sets';
  if (name === 'git') {
    const subcommand = words[start + 1 + gitSubcommandIndex(words.slice(start + 1))];
    return GIT_SECRET_READ_SUBCOMMANDS.has(subcommand) || GIT_PATCH_LOG_SUBCOMMANDS.has(subcommand) || subcommand === 'show' ? 'reads' : 'none';
  }
  // foreach ($x in $files | sort): the head, and the word before its (
  if (foreachSourceWords(command, command.previous, dialect)) return 'sets';
  if (dialect === 'powershell' && name === 'foreach' && start === words.length - 1) return 'none';
  // (switch -File x reads the file)
  if (dialect === 'powershell' && name === 'switch') return words.some(word => /^-f/i.test(word)) ? 'reads' : 'none';
  if (dialect === 'powershell') {
    // return $files, return gc $_
    if (name === 'return') return namesUseOf({ ...command, words: command.words.slice(start + 1) }, context);
    // [string]$text = gc $_, [string]$p = $_
    const typed = start === 0 && targetType(command.words) !== '' ? powershellAssignment(withoutTargetType(command.words)) : null;
    if (typed) return namesUseOf({ ...command, words: typed.valueTokens }, context) === 'reads' ? 'reads' : 'sets';
    if (isGroupOperator(command, context)) return 'none';
    let first = start;
    while (first < words.length && POWERSHELL_NOT.test(words[first])) first++;
    // (-not alone: a ( ) follows, a command of its own)
    const isExpression = first === words.length || POWERSHELL_EXPRESSION.test(words[first].replace(/^!+/, ''))
      || (first === words.length - 1 && loneCast(command) !== '');
    if (isExpression || isPowershellValue(command, first, dialect)) return start > 0 ? 'sets' : 'none';
  }
  if (!assignsOutput(words, start, dialect) && PATH_PRINTERS.has(name) && printsForReader(command, context)) return 'reads';
  if (!SECRET_SAFE_COMMANDS.has(name) && !(dialect === 'powershell' ? NAME_SHOWERS : POSIX_NAME_SHOWERS).has(name)) return 'reads';
  return start > 0 && dialect === 'powershell' ? 'sets' : 'none';
}

// The words of a PowerShell statement as text, with the ( of a static call the lexer took as a word's end.
const dotnetCallText = words => words.join(' ').replace(/(::\w+) /g, '$1(');

// True when what a command prints reaches one that reads files: gi $_ | gc, gc (Join-Path $PWD $_).
function printsForReader(command, context) {
  const { dialect } = context;
  for (let at = command; PIPE_LINKS.has(at.after) && at.next; at = at.next) {
    const name = commandNameOf(at.next, dialect);
    if (viaXargs(at.next, dialect)) return !SECRET_SAFE_COMMANDS.has(name);
    if (!NAME_ONLY_FILTERS.has(name)) return dialect === 'powershell' && PIPED_PATH_COMMANDS.has(name);
  }
  const outer = GROUP_OPENERS.has(command.before) ? command.previous : null;
  return Boolean(outer) && outer.words.length > 0 && namesUseOf(outer, context) === 'reads';
}

// True for a PowerShell statement that is a value and runs nothing: a quoted text ("- $_"), a list that starts with one
// ('a', 'b' | ...), a hashtable (@{ File = $_ }).
function isPowershellValue(command, start, dialect) {
  const first = command.words[start];
  if (dialect !== 'powershell' || command.afterAmpersand || !first) return false;
  return first.quoted ? !DOTNET_STATIC_CALL.test(first.value) : HASHTABLE_START.test(first.value);
}

// The words that give an entry of a PowerShell hashtable its value, as the lexer leaves them (@{ Text = gc $_ }, or
// Text = gc $_ } after a ; or a line break), when they are a command; [] for another value, null for no entry.
function hashtableEntry(words) {
  const opens = words.length > 0 && !words[0].quoted && HASHTABLE_START.test(words[0].value);
  const equals = words.findIndex(token => !token.quoted && /^[^$]*=/.test(token.value));
  if (!opens && !(equals === 0 && /^\w+=/.test(words[0].value)) && !(equals === 1 && words[1].value === '=' && /^\w+$/.test(words[0].value))) return null;
  if (equals < 0) return [];
  const { value } = words[equals];
  const glued = value.slice(value.indexOf('=') + 1);
  const [first, ...rest] = [...(glued ? [{ ...words[equals], value: glued }] : []), ...words.slice(equals + 1)];
  if (!first || first.quoted || first.candidates || !/^[a-z]/i.test(first.value)) return [];
  return [first, ...rest.map(token => (token.quoted ? token : { ...token, value: token.value.replace(/\}+$/, '') })).filter(token => token.quoted || token.value)];
}

// The commands that give the entries of a PowerShell hashtable their values ([ordered]@{ out = git push }, and b = git push }
// on a line of its own), each as a reading of the command.
function hashtableValueCommands(command) {
  const { words } = command;
  const opens = words.flatMap((token, index) => (!token.quoted && HASHTABLE_START.test(token.value) ? [index] : []));
  const entries = (opens.length > 0 ? opens : [0]).map(from => hashtableEntry(words.slice(from)));
  return entries.filter(entry => entry && entry.length > 0).map(entry => ({ ...command, words: entry, writtenWords: undefined }));
}

// @{ Text = gc $_ }: the command of an entry reads the files its arguments name (@{ Name = Split-Path $_ } only shows them).
function checkHashtableEntryReads(words, context) {
  const [command, ...args] = hashtableEntry(words) || [];
  if (command) checkSecretArguments(commandName(command.value), args.map(token => token.value), args,
    { ...context, passesNames: context.passesNames && context.namesUse !== 'reads' });
}

// True for a list of quoted texts ('a', '.env' | % { Test-Path $_ }) that is a statement of its own and whose items every
// command of the rest of its pipe only shows, tests, sorts or counts: it names no file that is read. In any other place (a
// variable, a ( ), a function, before .ForEach( )) the words of the list are checked as a command's.
function isListOnlyShown(command, start, context) {
  if (start > 0 || context.depth > 0 || command.groupDepth > 0 || command.redirectTargets.length > 0) return false;
  if (!isPowershellValue(command, start, context.dialect) || !command.words.every(isListWord)) return false;
  let depth = 0;
  for (let at = command; at; at = at.next) {
    if (at !== command && !onlyShowsItems(at)) return false;
    const operators = at.afterOperators || [];
    operators.forEach(operator => {
      if (GROUP_OPEN_OPERATORS.has(operator)) depth++;
      if (GROUP_CLOSE_OPERATORS.has(operator)) depth--;
    });
    if (depth === 0 && !pipeFollowsLastClose(operators) && MEMBER_READ_ENDS.has(operators.at(-1))) return true;
  }
  return true;
}

// A word of a PowerShell expression that is only values: a quoted text, a list, a comma, $x or $x[0].
const isListWord = token => token.quoted || Boolean(token.items) || /^,+$/.test(token.value) || /^\$\w+(?:\[|$)/.test(token.value);

// True for a command of a pipe or its script block that only shows or tests the items: a text or property of the item, an
// if with such a test, or an ITEM_SHOWERS command with words that read nothing.
function onlyShowsItems(command) {
  if (command.redirectTargets.length > 0 || command.afterAmpersand) return false;
  const statement = command.words.slice(command.words.findIndex(token => token.quoted || !/^(?:if|elseif|else|-not|!)$/i.test(token.value)));
  const [first, ...rest] = statement;
  if (!first || /^(?:if|elseif|else|-not|!)$/i.test(first.value)) return true;
  const showsOnly = token => (token.quoted ? (token.refs || []).every(ref => ref.kind !== 'substitution'
    || splitCommands(lex(ref.body, 'powershell').tokens, 'powershell').every(onlyShowsItems)) : SHOWN_ITEM_WORD.test(token.value));
  const isValue = first.quoted || /^\$/.test(first.value);
  return (isValue ? showsOnly(first) : ITEM_SHOWERS.has(commandName(first.value))) && rest.every(showsOnly);
}

// [IO.File]::ReadAllText($_) as the first word, which expandCommandWords leaves as written, with its candidate texts.
function withStaticCall(command, context) {
  const [first, ...rest] = command.words;
  if (context.dialect !== 'powershell' || !(first?.refs?.length > 0) || !DOTNET_STATIC_CALL.test(first.value)) return command;
  return { ...command, words: [{ ...first, candidates: candidateTexts(first, context, 'powershell'), candidatesOf: first }, ...rest] };
}

// What a command that reads the names of its pipe gets of it.
function pipedInput(line, at, context) {
  const input = commandInput(line, at, context);
  return input && namesBehindPipe(input, context);
}

// Gives the names a command gets from its pipe to the variable its nested text or script block has them in: $_ of the
// block that follows it, XARGS_INPUT of xargs -I{} sh -c 'cat {}'.
function bindFedNames(command, line, at, context) {
  const powershell = context.dialect === 'powershell';
  const takesPipe = powershell && PIPED_PATH_COMMANDS.has(commandNameOf(command, 'powershell'));
  if (command.xargsSource || (takesPipe && line.producers[at])) {
    const input = pipedInput(line, at, context);
    command.fedNames = input && candidateNames(input, context);
  }
  if (command.xargsSource) setCandidates(XARGS_INPUT_VARIABLE, command.fedNames || [], true, context);
  // % -Begin { } -Process { }: the later block of the same command keeps the item
  if (!powershell || (takesBlock(command) && /^-\w+$/.test(command.words[0]?.value))) return;
  context.blockItem = null;
  if (!takesBlock(command) || !line.producers[at]) return;
  const input = pipedInput(line, at, context);
  context.blockItem = input ? candidateNames(input, context) : [];
}

// The command with the names it gets from a PowerShell pipe ('.env' | Get-Content) or from the ( ) after it
// (Get-Content (git ls-files)) as one word more.
function withFedNames(command, line, at, context) {
  if (context.dialect !== 'powershell') return command;
  const names = [command.fedNames, context.namesUse === 'reads' ? groupNames(command, line, at, context) : null];
  const texts = joinedLists(names.map(held => heldCandidates(held, context) || []));
  if (texts.length === 0) return command;
  const word = { type: 'word', value: COMPUTED_LIST_WORD, quoted: true, refs: [], unresolved: true, candidates: texts, candidatesOf: { refs: [] } };
  return { ...command, words: [...command.words, word] };
}

// The names the ( ), $( ) or @( ) right after a PowerShell command gives it, or the pipe a ( ) that is a value goes on in
// ($f = (git ls-files) | sort); null without one, for a count or another property that is no path ((git ls-files).Count,
// (gi $_).Length), or when the hook knows none. `type`: that of the variable they go to.
function groupNames(command, line, at, context, type = '') {
  const { commands } = line;
  if (!GROUP_OPENERS.has((command.afterOperators || [])[0]) || at + 1 >= commands.length) return null;
  const { output, end } = outputOfGroup(line, at + 1, commands.length, context, 0) || {};
  if (end + 1 < commands.length && isGroupValue(command) && pipeFollowsLastClose(commands[end].afterOperators || [])) {
    return pipelineNames(line, end + 1, context, null, type);
  }
  const typed = withCast(output, type);
  return typed && candidateValue(typed, context);
}

// Candidates as they are now: those of a listing only for a command that reads files or sets a variable (else what is
// known without it), null when there are none.
function heldCandidates(texts, context) {
  if (typeof texts !== 'function') return texts || null;
  const names = context.namesUse === 'reads' || context.namesUse === 'sets' ? texts() : texts.own;
  return !names || names.length === 0 ? null : names;
}

// The names the rest of a PowerShell pipeline gives a variable (of the type `type`): $x = git ls-files | sort.
function pipelineNames(line, at, context, tokens, type = '') {
  const { commands } = line;
  let end = at;
  for (;;) {
    const last = takesBlock(commands[end]) && end + 1 < commands.length ? groupEndIndex(commands, end + 1) : end;
    if (last + 1 >= commands.length || !pipeFollowsLastClose(commands[last].afterOperators || [])) break;
    end = last + 1;
  }
  // ($p = Join-Path $PWD (git ls-files)[0]: the names of the ( ))
  const takesGroup = end === at && tokens?.length > 0 && PATH_PRINTERS.has(commandName(tokens[0].value))
    && GROUP_OPENERS.has((commands[at].afterOperators || [])[0]) && at + 1 < commands.length;
  const group = takesGroup ? outputOfGroup(line, at + 1, commands.length, context, 0)?.output : null;
  const last = group || outputOfCommand(line, end, context, end === at ? tokens : null);
  const output = withCast(last && !last.inGroup ? namesBehindPipe(last, context) : last, type);
  return output && candidateValue(output, context);
}

// The names a $( ) that is a whole value, from `offset` of its word on, lists (x=$(git ls-files), "$(rg --files)"); null
// for any other word.
function substitutedNames(token, offset, context) {
  const written = token.candidatesOf || token;
  const ref = (written.refs || [])[0];
  if (!ref || ref.kind !== 'substitution' || ref.offset !== offset || ref.length !== written.value.length - offset) return null;
  const output = outputOfBody(ref.body, context, 'posix');
  return output && candidateValue(output, context);
}

// --- Nested texts read again as written ---
// A nested text built from words the hook put known values in (eval git $x run as git status) is read again as
// written, with no known values, for the asks its computed words get: a variable may hold another value when the
// line runs. Only its asks count; the reading with the values put in makes the refusals.
// The reading leaves the context as it found it but for its asks and function definitions; a refusal there (eval $y
// with $y unknown) may hide the asks after it, so it asks.
function analyzeWrittenText(writtenText, text, context, depth, dialect, inputsRunAsScript = false) {
  if (writtenText === null || writtenText === text) return;
  const saved = { ...context, profileVariables: new Set(context.profileVariables), unknownValues: new Set(context.unknownValues),
    pathDirectories: [...(context.pathDirectories || [])] };
  const cause = blockCause;
  context.knownValues = new Map();
  context.candidates = new LayeredValues(new Map());
  writtenReadings++;
  try {
    analyzeText(writtenText, context, depth, dialect, inputsRunAsScript);
  } catch (error) {
    if (error !== WRITTEN_READING_STOPPED) throw error;
    if (!context.confirmation) {
      context.confirmation = 'a nested text built from variables runs computed text as written (the command may need confirmation)';
    }
  } finally {
    writtenReadings--;
    blockCause = cause;
    const { confirmation, definesFunction } = context;
    Object.keys(context).filter(key => !(key in saved)).forEach(key => delete context[key]);
    Object.assign(context, saved, { confirmation, definesFunction: definesFunction || saved.definesFunction });
  }
}

// The command's words as written (before known values and literal output were put in) from its command word on, or
// null when the hook put nothing in or the written command is another one.
function writtenCommandWords(command, name, dialect) {
  if (!command.writtenWords) return null;
  const values = command.writtenWords.map(token => token.value);
  const start = commandStart(values, null, dialect);
  if (start >= values.length || commandName(values[start]) !== name) return null;
  return command.writtenWords.slice(start);
}

// for b in sites-a pub-a: the literal words the loop variable takes, in order; null when the list is computed, a glob,
// empty (for b; do reads the arguments) or longer than MAX_LOOP_VALUES.
function forLoopValues(words) {
  if ((words[2] || {}).value !== 'in') return null;
  const list = words.slice(3);
  const isLiteral = token => !token.unresolved && !token.variants && (token.quoted || !/[*?[]/.test(token.value));
  if (list.length === 0 || list.length > MAX_LOOP_VALUES || !list.every(isLiteral)) return null;
  return list.map(token => token.value);
}

// for f in tests/*.test.mjs: { globs }, the words of a loop list of plain unquoted words with at least one glob, whose
// matches the loop variable takes; null for any other list.
function forLoopGlobs(words) {
  if ((words[2] || {}).value !== 'in') return null;
  const list = words.slice(3);
  const isPlain = token => !token.unresolved && !token.variants && !token.quoted;
  if (list.length === 0 || list.length > MAX_LOOP_VALUES || !list.every(isPlain)) return null;
  return list.some(token => /[*?[]/.test(token.value)) ? { globs: list.map(token => token.value) } : null;
}

// The value of an @( ) group of quoted literals in any of its statements ($a = @('stash') holds stash,
// $a = @('reset'; '--hard') the list reset, --hard), or null. (The lexer makes most such groups one list word; this
// reads one it left, such as @('stash')[0].)
function arrayLiteralValue(group) {
  if (!group) return null;
  const tokens = groupLiteralTokens(group, true);
  if (!tokens || tokens.length === 0) return null;
  return tokens.length === 1 ? tokens[0].value : { list: tokens.map(token => token.value) };
}

// The list that quoted literals joined by commas make ('.env','x.txt' or 'reset', '--hard'), or null for one item
// or a word that is no quoted literal.
function quotedListValue(valueTokens) {
  const isQuotedLiteral = token => token.quoted && !token.unresolved && (token.refs || []).length === 0;
  if (valueTokens.length === 0 || !valueTokens.every(isQuotedLiteral)) return null;
  const runs = commaRuns(valueTokens);
  return runs.length === 1 && runs[0].items.length > 1 ? { list: runs[0].items } : null;
}

// A PowerShell assignment in any spacing ($x = 'v', $x='v', $x= 'v', $x ='v'; a member or item target $p.x, $p[0]):
// { target, operator, valueTokens, gluedValue } with the value's tokens (a glued value as a token of its own, with its
// list items: $f='.env','x.txt'), or null.
function powershellAssignment(words) {
  const values = words.map(token => token.value);
  if (POWERSHELL_ASSIGNMENT_TARGET.test(values[0]) && POWERSHELL_ASSIGNMENT_OPS.has(values[1])) {
    return { target: values[0].slice(1), operator: values[1], valueTokens: words.slice(2), gluedValue: false };
  }
  const glued = /^\$((?:[\w:]+|\{[^}]*\})(?:\.\w+|\[[^\]]*\])*)([+\-*/%]?=)([\s\S]*)$/.exec(values[0] || '');
  if (glued) {
    if (glued[3] === '') return { target: glued[1], operator: glued[2], valueTokens: words.slice(1), gluedValue: false };
    const valueToken = gluedValueToken(words[0], values[0].length - glued[3].length);
    return { target: glued[1], operator: glued[2], valueTokens: [valueToken, ...words.slice(1)], gluedValue: true };
  }
  const gluedValue = POWERSHELL_ASSIGNMENT_TARGET.test(values[0]) ? /^([+\-*/%]?=)([\s\S]+)$/.exec(values[1] || '') : null;
  if (!gluedValue) return null;
  return { target: values[0].slice(1), operator: gluedValue[1],
    valueTokens: [gluedValueToken(words[1], gluedValue[1].length), ...words.slice(2)], gluedValue: true };
}

// The value part of a word an assignment is glued to ($f='.env','x.txt' from `offset` on), with the word's list items
// and expansions in it.
function gluedValueToken(token, offset) {
  const items = listItemsOf(token);
  const refs = (token.refs || []).filter(ref => ref.offset >= offset).map(ref => ({ ...ref, offset: ref.offset - offset }));
  return { ...token, value: token.value.slice(offset), refs, quotedFrom: token.quotedFrom - offset, items: items && items[0].length >= offset
    ? [items[0].slice(offset), ...items.slice(1)] : undefined };
}

// The words of argument tokens for the checks of computed words: one that is text as it stands (rg '$HOME', rg "@media",
// rg "\$store") is marked with a quote, so it counts as no variable, splat or substitution.
function writtenArgs(tokens, dialect) {
  return tokens.map(token => {
    // (@name and @( ) mean something in PowerShell only, outside quotes)
    const isText = token.value.startsWith('@') ? dialect !== 'powershell' || (token.quoted && token.quotedFrom === 0)
      : token.quoted && !token.unresolved && !token.group && !(token.refs || []).some(ref => ref.offset === 0);
    return isText && isComputedWord(token.value, dialect) ? `'${token.value}` : token.value;
  });
}

// The ask a computed word of the command as written gets (git $x, $g push, git $(echo push)), whatever value the hook
// read for it: a variable may hold another value when the line runs, and literal output only adds words to check.
function writtenWordsReason(command, callsName, context) {
  const written = command.writtenWords.map(token => token.value);
  const start = commandStart(written, null, context.dialect);
  if (start >= written.length) return null;
  const args = writtenArgs(command.writtenWords.slice(start + 1), context.dialect);
  if (callsName && isComputedName(written[start], context.dialect)) {
    const reason = computedNameReason(written[start], command.writtenWords[start], args);
    if (reason) return reason;
  }
  const name = commandName(written[start]);
  return computedPolicyWordReason(name, args, command.after, context.dialect)
    || computedArgReason(name, args, command.after, context.dialect, context);
}

// node $s, robocopy a b $m, gh api $u: an ask entry that matches by an argument pattern (argPattern) may match the
// computed argument, so the command asks when every other condition of the entry holds. A $( ) or ( ) right after the
// command (`after`) is a computed argument too.
function computedArgReason(name, args, after, dialect = 'posix', context = null) {
  const askEntries = askEntriesByCommand();
  // cp $x y (argNotLast) overwrites y with whatever $x is, /dev/null or not: an unknown source adds nothing to ask
  const entries = askEntries === null ? []
    : (askEntries.get(name) || askEntries.get(policyCommandName(name)) || [])
      .filter(entry => entry.argRegExp && !entry.argNotLast && !SPELLED_ONLY_ENTRIES.has(entry.id));
  if (entries.length === 0) return null;
  const allArgs = GROUP_OPENERS.has(after) ? [...args, '$(...)'] : args;
  // node runs its script word: the words after it are the script's own (node x.mjs $y runs x.mjs)
  const candidates = name === 'node' ? [nodeScriptWord(allArgs)].filter(Boolean) : allArgs;
  const parsed = policyWords(name, allArgs);
  const mayMatch = (word, pattern) => computedWordMayMatch(word, pattern, dialect, context);
  const entry = entries.find(candidate => candidates.some(word => mayMatch(word, candidate.argRegExp))
    && matchesPolicyEntry({ ...candidate, argRegExp: null }, allArgs, parsed));
  if (!entry) return null;
  const computed = candidates.find(word => mayMatch(word, entry.argRegExp));
  const shown = allArgs.slice(0, allArgs.indexOf(computed) + 1).map(word => (word.startsWith('@(') ? '@(...)' : word));
  return `${name} ${shown.join(' ')} (a computed word; the command may need confirmation)`;
}

// git rm --cached "$f" leaves the working tree alone, and git refuses --list together with -D: a computed word cannot
// turn either command into the dangerous option.
function computedOptionIsHarmless(name, args) {
  if (name !== 'git') return false;
  const rest = args.slice(gitSubcommandIndex(args));
  if (rest[0] === 'rm') return rest.includes('--cached');
  return rest[0] === 'branch' && (rest.includes('--list') || rest.includes('-l'));
}

// git branch "$flag" foo, git rm $opt f, rg $opt cat pat: an ask entry that matches by an option (git branch -D,
// rg --pre) may match a computed argument the shell turns into that option, so the command asks when every other
// condition of the entry holds. A word that starts with literal text, comes after --, or is the value of a flag
// (rg -e "$pattern"), a for-loop variable over globs that start with literal text (for f in src/*.js), or an rg or fd
// path that starts with a folder variable the line does not set (rg foo $env:TEMP\x), is no option. A $( ) or ( ) right after the command (`after`) is a computed argument too.
function computedOptionReason(name, args, after, context) {
  const dialect = context.dialect;
  const askEntries = askEntriesByCommand();
  const entries = askEntries === null ? []
    : (askEntries.get(name) || []).filter(entry => entry.options && !COMPUTED_OPTION_EXEMPT_ENTRIES.has(entry.id)
      && !SPELLED_ONLY_ENTRIES.has(entry.id));
  if (entries.length === 0 || computedOptionIsHarmless(name, args)) return null;
  const parsed = policyWords(name, args);
  const valueFlags = OPTION_VALUE_FLAGS.get(name) || [];
  const flagPosition = wordsInFlagPosition(parsed.options, valueFlags);
  const optionWords = flagPosition.words;
  const isSearch = name === 'rg' || name === 'fd';
  const mayBeOption = word => isComputedWord(word, dialect) && !isLoopOverPaths(word, context)
    && !(isSearch && isFolderPath(word, context));
  const computed = optionWords.find(mayBeOption);
  const groupAfter = GROUP_OPENERS.has(after) && !flagPosition.ended;
  if (computed === undefined && !groupAfter) return null;
  const entry = entries.find(candidate => matchesPolicyEntry({ ...candidate, options: null }, args, parsed));
  if (!entry) return null;
  const shownArgs = computed === undefined ? [...args, `${after}...)`] : args.slice(0, args.indexOf(computed) + 1);
  const shown = shownArgs.map(word => (word.startsWith('@(') ? '@(...)' : word));
  return `${name} ${shown.join(' ')} (a computed word may be an option unless -- comes before it; the command may need confirmation)`;
}

// A computed word may be an argument the pattern matches: always when an expansion ends it ($s, $(...)); when known
// text with a / or \ follows the last expansion ($S/make-rows.mjs), only when the pattern matches that text from its
// first separator on. A for-loop variable over globs ($f of for f in tests/*.test.mjs) may match only when a glob does.
function computedWordMayMatch(word, pattern, dialect = 'posix', context = null) {
  if (!isComputedWord(word, dialect)) return false;
  const loopVariable = dialect === 'posix' && context ? VARIABLE_WORD.exec(word) : null;
  const globs = loopVariable ? variableValue(loopVariable[1].replace(/^\{|\}$/g, ''), context, dialect).globs : undefined;
  if (globs) return globs.some(glob => globMayMatch(glob, pattern));
  // cmd's %x% and !x! end at their closing % or !
  const lastCmdExpansion = dialect === 'cmd' ? Math.max(word.lastIndexOf('%'), word.lastIndexOf('!')) : -1;
  const lastExpansion = Math.max(word.lastIndexOf('$'), word.lastIndexOf(')'), word.lastIndexOf('`'), word.lastIndexOf('}'),
    lastCmdExpansion);
  const tail = word.slice(lastExpansion + 1);
  const separator = tail.search(/[\\/]/);
  if (separator < 0) return true;
  return pattern.test(tail.slice(separator));
}

// $f of for f in src/*.js docs/*.md: a for-loop variable whose every glob starts with literal text other than a -, so
// every path it takes does too, and none is an option. The words of for f in src/a.js core and foreach ($f in 'src', 'core') too.
function isLoopOverPaths(word, context) {
  if (context.dialect === 'powershell') return isForeachOverPaths(word, context);
  const loopVariable = context.dialect === 'posix' ? VARIABLE_WORD.exec(word) : null;
  if (!loopVariable) return false;
  const { globs, values } = variableValue(loopVariable[1].replace(/^\{|\}$/g, ''), context, 'posix');
  return Boolean(globs || values) && (globs || values).every(item => LOOP_PATH_TEXT.test(item));
}

const LOOP_PATH_TEXT = /^[^-*?[$]/;
const QUOTED_LITERAL = String.raw`(?:'[^'\n]*'|"[^"$\`\n]*")`;

// True for the variable of foreach loops over quoted literals that are no options, when nothing else in the line sets it.
function isForeachOverPaths(word, context) {
  const name = /^\$(\w+)$/.exec(word)?.[1];
  if (!name || context.unknownValues.has('powershell')) return false;
  const list = String.raw`${QUOTED_LITERAL}(?:\s*,\s*${QUOTED_LITERAL})*`;
  const header = new RegExp(String.raw`\bforeach\s*\(\s*\$${name}\s+in\s+(?:(${list})|@\(\s*(${list})\s*\))\s*\)`, 'gi');
  const items = [...context.raw.matchAll(header)].flatMap(match => (match[1] || match[2]).match(new RegExp(QUOTED_LITERAL, 'g')));
  return items.length > 0 && items.every(item => LOOP_PATH_TEXT.test(item.slice(1, -1))) && !writesVariable(name, context.raw.replace(header, ' '));
}

// $HOME/src, $env:TEMP\x, "$PWD": a path below a folder the system or the shell names, so no option. Bash names are
// case-sensitive and have no env:. Not when the command line may set the variable itself.
function isFolderPath(word, context) {
  const match = FOLDER_VARIABLE_PATH.exec(word);
  if (!match) return false;
  const prefix = match[1] || match[3] || '';
  const name = match[2] || match[4];
  if (context.dialect === 'posix') return !prefix && FOLDER_VARIABLES.includes(name) && !maySetVariable(name, name, context);
  return context.dialect === 'powershell' && !maySetVariable(name, `ps:${`${prefix}${name}`.toLowerCase()}`, context);
}

// True when the command line may set `name` in any way: a value or a doubt the hook holds for `key`, a script it runs in
// this shell (source, Set-Variable), or a written form that sets it (NAME=, $env:NAME, x =, the env: drive, a loop,
// -OutVariable, SetEnvironmentVariable), anywhere in the text.
function maySetVariable(name, key, context) {
  return context.unknownValues.has(context.dialect) || context.knownValues.has(key) || context.ambiguousVariables.has(key)
    || writesVariable(name, context.raw);
}

// True when a written form anywhere in the text sets the variable `name`.
function writesVariable(name, text) {
  const forms = [
    `(?<![\\w$-])${name}\\+?=`,
    `\\$\\{?(?:\\w+:)?${name}\\}?(?:\\s*,\\s*\\$\\{?[\\w:]+\\}?)*\\s*(?:[+*/%:-]|\\?\\?)?=(?!=)`,
    `(?<!\\$\\{?)\\benv:[\\\\/]*${name}\\b`,
    `\\b(?:for|foreach|select)\\s*\\(?\\s*\\$?${name}\\s+in\\b`,
    `\\s-(?:ov|outvariable|pv|pipelinevariable|ev|errorvariable|wv|warningvariable|iv|informationvariable)(?::|\\s+)\\+?["']?${name}\\b`,
    'SetEnvironmentVariable',
  ];
  return new RegExp(forms.join('|'), 'i').test(text);
}

// True unless no path a glob matches can match the pattern. Read only for a pattern that names one file
// ((^|[\\/])land\.mjs$: a path whose last name is land.mjs) and a glob whose last name holds only letters, digits,
// . _ - * and ?: that last name, as a glob, is tested on the file name. Any other pattern or glob may match.
function globMayMatch(glob, pattern) {
  const fileName = FILE_NAME_PATTERN.exec(pattern.source);
  const lastName = glob.split(/[\\/]/).pop();
  if (!fileName || !/^[\w.*?-]*$/.test(lastName)) return true;
  return lib.secrets.globMatches(lastName, fileName[1].replace(/\\\./g, '.'));
}

// The script word node runs (its first word after the flags; - for standard input); null for node -e, -p or none.
function nodeScriptWord(args) {
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (NODE_CODE_FLAGS.has(arg) || /^--(?:eval|print)=/.test(arg)) return null;
    if (arg === '-' || !arg.startsWith('-')) return arg;
    if (NODE_VALUE_FLAGS.has(arg)) index++;
  }
  return null;
}

function stopComputedText(form) {
  if (form === 'trap') advise('trap runs computed text the guard cannot read', "put the action in single quotes: trap 'kill \"$PID\"' EXIT");
  // eval and Invoke-Expression most often run a tool's printed shell set-up, which mise exec runs without
  const runsSetup = form === 'eval' || INVOKE_EXPRESSION_COMMANDS.has(form);
  advise(`${form} runs computed text the guard cannot read`,
    runsSetup ? 'write the command out in full, or mise exec -- <command>' : 'write the command out in full');
}

// for a in 1 2 3 4 5; do for b in 1 2 3 4; do bash -c "echo $a $b": the text is literal, but each combination of the
// loop values is checked on its own, and there are too many.
function stopTooManyLoopValues(form) {
  stop(`${form} text takes more than ${MAX_LOOP_VALUES} loop-value combinations to check`,
    `fewer values per loop, or put the loop inside the ${form} text`);
}

// "${a[@]}" reset --hard, "$@", $a $b: a command name the hook cannot read whose words are unknown as well (a word
// list of unknown length, or no literal word after it) may be any command line, so it asks. `before` is the word before
// the name: files=( $x ) runs nothing.
function unknownCommandWordsReason(token, args, before) {
  if (!token.unresolved || ARRAY_VALUE_START.test(before || '')) return null;
  if (!WORD_LIST_EXPANSION.test(token.value) && !args.every(isComputedWord)) return null;
  return `${token.value} (the command name is computed and its words are unknown; the command may need confirmation)`;
}

// A word as shell text that stands for that one word again.
function shellQuoted(word) {
  return /^[\w./:@%+=,-]+$/.test(word) ? word : `'${word.replace(/'/g, "'\\''")}'`;
}

// The same for PowerShell; parameters and variables stay as they are.
function powershellQuoted(word) {
  return /^[\w./:@%+=,$\\-]+$/.test(word) ? word : `'${word.replace(/'/g, "''")}'`;
}

// alias g=git, alias rr='rm -rf', Set-Alias g git: the shell runs a later g push as git push. The values each name may
// have are kept for the rest of the text: a statement that may not run ([ -n "$CI" ] && alias g=echo) only adds one. A
// value the hook cannot read is kept as null.
function recordShellAlias(aliasName, value, context) {
  const earlier = context.uncertainRun ? context.shellAliases.get(aliasName) || [] : [];
  context.shellAliases.set(aliasName, [...new Set([...earlier, value])]);
}

// The aliases one command sets (alias a=x b=y, Set-Alias a x) or removes (unalias a, unalias -a).
function recordShellAliases(name, argTokens, context) {
  const args = argTokens.map(token => token.value);
  if (context.dialect === 'powershell' && ALIAS_COMMANDS.has(name)) {
    const { aliasName, target } = aliasDefinition(args);
    if (aliasName && target) recordShellAlias(aliasName.toLowerCase(), target, context);
  }
  if (context.dialect !== 'posix') return;
  if (name === 'unalias' && !context.uncertainRun) {
    (args[0] === '-a' ? [...context.shellAliases.keys()] : args).forEach(aliasName => context.shellAliases.delete(aliasName));
  }
  if (name !== 'alias') return;
  argTokens.forEach(token => {
    const match = /^([^=\s/$`'"]+)=([\s\S]*)$/.exec(token.value);
    if (match) recordShellAlias(match[1], token.unresolved ? null : match[2], context);
  });
}

// A use of an alias of the text is checked as each of its values followed by the words after it (`isFed`: with a pipe
// into it); the alias itself is left out while a value is read, as bash does (alias ls='ls -la' is no loop).
function analyzeShellAlias(aliasName, args, isFed, context, depth) {
  const aliases = context.shellAliases;
  const values = aliases.get(aliasName);
  if (values.includes(null) && !context.confirmation) {
    context.confirmation = `${aliasName} (an alias the hook cannot read; the command may need confirmation)`;
  }
  const quoted = context.dialect === 'powershell' ? powershellQuoted : shellQuoted;
  context.shellAliases = new Map(aliases);
  context.shellAliases.delete(aliasName);
  try {
    values.filter(value => value !== null).forEach(value => {
      analyzeText(`${isFed ? 'cat | ' : ''}${[value, ...args.map(quoted)].join(' ')}`, context, depth + 1, context.dialect);
    });
  } finally {
    context.shellAliases = aliases;
  }
}

// New-Object [System.]Diagnostics.ProcessStartInfo 'git','push' and [Diagnostics.ProcessStartInfo]::new('git', 'push'):
// the program and arguments it holds as one text, or null.
function processStartInfoText(words) {
  for (let index = 0; index < words.length; index++) {
    const created = PROCESS_START_INFO_NEW.exec(words[index]);
    const named = PROCESS_START_INFO_TYPE.test(words[index]) && words.slice(0, index).some(word => commandName(word) === 'new-object');
    if (!created && !named) continue;
    const parts = [...(created ? [created[1]] : []), ...words.slice(index + 1)].filter(word => !word.startsWith('-'));
    const text = parts.join(' ').replace(/[,()]/g, ' ').trim();
    return text === '' ? null : text;
  }
  return null;
}

// The seconds one literal sleep operand waits (GNU sleep: 1.5, 1e3, 2m, inf), NaN for a word sleep does not take.
function posixSleepOperandSeconds(word) {
  const match = SLEEP_OPERAND.exec(word);
  if (!match) return Number.NaN;
  const amount = /^inf/i.test(match[1]) ? Number.POSITIVE_INFINITY : Number(match[1]);
  return amount * SLEEP_UNIT_SECONDS[(match[2] || '').toLowerCase()];
}

// Start-Sleep's wait from its words: -Seconds/-Milliseconds/-Duration (any prefix, -Name:value too) or a positional
// number of seconds. { seconds, unknown }.
function startSleepSeconds(tokens) {
  let seconds = 0;
  let unknown = false;
  for (let index = 0; index < tokens.length; index++) {
    const { name, value } = splitParameter(tokens[index].value);
    const isParameter = name.startsWith('-') && name.length > 1;
    // -Verbose, -WhatIf and the other switches take no value
    if (isParameter && !/^-[smd]/.test(name)) continue;
    const valueToken = !isParameter ? tokens[index] : value !== null ? { ...tokens[index], value } : tokens[++index];
    if (!valueToken) break;
    const text = valueToken.value;
    if (valueToken.unresolved) {
      unknown = true;
      continue;
    }
    let operand = Number(text);
    if (isParameter && name.startsWith('-m')) operand /= MILLISECONDS_PER_SECOND;
    else if (isParameter && name.startsWith('-d')) operand = timeSpanSeconds(text);
    // 600kb, (60*30), (New-TimeSpan ...): a value the hook cannot read
    if (Number.isNaN(operand)) unknown = true;
    else seconds += operand;
  }
  return { seconds, unknown };
}

// A TimeSpan text ([d.]hh:mm[:ss[.fff]], or a plain number of days) in seconds; NaN when it is none.
function timeSpanSeconds(text) {
  const match = /^(?:(\d+)\.)?(\d+):(\d+)(?::(\d+(?:\.\d+)?))?$/.exec(text.trim());
  if (!match) return /^\d+$/.test(text.trim()) ? Number(text) * SLEEP_UNIT_SECONDS.d : Number.NaN;
  const [, days, hours, minutes, secs] = match;
  return Number(days || 0) * SLEEP_UNIT_SECONDS.d + Number(hours) * SLEEP_UNIT_SECONDS.h + Number(minutes) * SLEEP_UNIT_SECONDS.m
    + Number(secs || 0);
}

// The code of node -e that only waits, and in python -c a text or a comment (no code), time.sleep(<seconds>), and a while loop
// that sleeps without a clock or a counter to end it.
const NODE_LONE_TIMEOUT = /^\s*setTimeout\s*\([^;]*,\s*(\d+)\s*\)\s*;?\s*$/;
const PYTHON_TEXT = /("""|''')[\s\S]*?\1|(["'])(?:\\.|(?!\2)[^\\\n])*\2|#[^\n]*/g;
const PYTHON_SLEEP = /(?<![\w.])(?:time\s*\.\s*)?sleep\s*\(\s*(\d+(?:\.\d+)?)\s*\)/g;
const PYTHON_WAIT_LOOP = /(?:^|[;:])\s*while\b(?![\s\S]*(?:\b(?:time|monotonic|perf_counter|now)\s*\(\s*\)|[<>]=?\s*\d))[\s\S]*?(?<![\w.])(?:time\s*\.\s*)?sleep\s*\(/m;

// The seconds the code of a python -c or node -e waits. A setTimeout inside a program is a limit, no wait.
function codeSleepSeconds(name, argTokens) {
  if (name !== 'node' && !PYTHON_COMMANDS.has(name)) return 0;
  const code = codeStringsOf(name, argTokens).join('\n');
  if (name === 'node') return Number(NODE_LONE_TIMEOUT.exec(code)?.[1] || 0) / MILLISECONDS_PER_SECOND;
  if (!code.includes('sleep')) return 0;
  const statements = code.replace(PYTHON_TEXT, "''");
  if (PYTHON_WAIT_LOOP.test(statements)) return Infinity;
  return [...statements.matchAll(PYTHON_SLEEP)].reduce((sum, [, amount]) => sum + Number(amount), 0);
}

// sleep, Start-Sleep and [Threading.Thread]::Sleep(ms) read from their words (quotes removed, known variables put in):
// their waits add up over the text, and a wait the hook cannot read refuses in the foreground, as a long one does.
function checkSleepWords(command, words, start, context) {
  if (context.runsInBackground) return;
  const name = start < words.length ? commandName(words[start]) : '';
  const argTokens = command.words.slice(start + 1);
  let seconds = 0;
  let unknown = false;
  if (name === 'start-sleep' || (name === 'sleep' && context.dialect === 'powershell')) {
    ({ seconds, unknown } = startSleepSeconds(argTokens));
    // Start-Sleep -Seconds (60*30): a ( ) or $( ) after its words gives a value the hook cannot read
    if (command.after === '(' || SUBSTITUTION_OPENERS.has(command.after)) unknown = true;
  } else if (name === 'sleep' && context.dialect === 'posix') {
    argTokens.filter(token => !token.value.startsWith('-')).forEach(token => {
      const operand = posixSleepOperandSeconds(token.value);
      if (token.unresolved || Number.isNaN(operand)) unknown = true;
      else seconds += operand;
    });
    // sleep $((60*30)) or sleep $(cmd): an arithmetic or command substitution gives a value the hook cannot read
    // (its operators: $( and the ( of the arithmetic, so the link is 'mixed')
    if (SUBSTITUTION_OPENERS.has((command.afterOperators || [])[0])) unknown = true;
  } else {
    seconds = codeSleepSeconds(name, argTokens);
  }
  words.forEach((word, index) => {
    const call = THREAD_SLEEP_CALL.exec(word);
    if (!call || quotedTextTokens(command, context.dialect).has(command.words[index])) return;
    const milliseconds = Number((call[1] || words[index + 1] || '').replace(/[()\s]/g, '') || Number.NaN);
    if (Number.isNaN(milliseconds) || (command.words[index] && command.words[index].unresolved)) unknown = true;
    else seconds += milliseconds / MILLISECONDS_PER_SECOND;
  });
  if (name === 'sleep' && context.dialect === 'posix' && sleepsInBackground(context.text, command.words[start].end)) return;
  context.sleepSeconds = (context.sleepSeconds || 0) + (Number.isNaN(seconds) ? 0 : seconds);
  if (unknown || context.sleepSeconds > MAX_FOREGROUND_SLEEP_SECONDS) advise(FOREGROUND_WAIT_RULE, FOREGROUND_WAIT_USE);
}

// The redirect target or < input with the variables the line set put in ("$W/out.txt" after W=/tmp/x), so a target in temp
// is judged by where it lands; the written text when a value stays unknown or the word splits into several.
function resolvedRedirectTarget(token, written, context) {
  if (!token || !token.refs || token.refs.length === 0) return written;
  if (context.dialect === 'powershell') return builtPathOf([token], context) ?? written;
  const resolved = resolveWord(token, context, context.dialect);
  return !resolved.unresolved && resolved.fields.length === 1 ? resolved.value : written;
}

// The files the command reads through <: each one as written, and with the values the line gave its variables
// (f=.env; cat < "$f"), one per value of a loop variable.
function inputFilesOf(command, context) {
  if (command.inputs.length === 0) return command.inputs;
  const files = command.inputTokens.filter(token => token.refs && token.refs.length > 0).flatMap(token => {
    const resolved = resolveWord(token, context, context.dialect);
    return resolved.variants || resolved.fields;
  });
  return [...new Set([...command.inputs, ...files])];
}

// $stream alone may be an open stream: no path the hook can judge
const pathOrStream = text => (/^(?:\$\w+)?$/.test(text) ? null : text);

// The file [IO.File]::WriteAllText($path, ...) and its siblings write, with the variables the line set put in; the
// written text when a value stays unknown. null for any other word.
function dotNetWriteTarget(command, start, context) {
  // [void] [IO.File]::WriteAllText( 'x', ...): a cast word before the call, a space after its (
  let first = start;
  while (first + 1 < command.words.length && /^\[[\w.]+\]$/.test(command.words[first].value)) first++;
  let token = command.words[first];
  const next = command.words[first + 1];
  if (next && token.value.endsWith('(')) {
    const offset = token.value.length;
    token = { ...token, value: token.value + next.value, quoted: next.quoted, expansions: [...(token.expansions || []), ...(next.expansions || [])],
      refs: [...(token.refs || []), ...(next.refs || []).map(ref => ({ ...ref, offset: ref.offset + offset }))] };
  }
  if (commandName(token.value) === 'new-object') {
    const typeAt = command.words.findIndex((word, index) => index > first && STREAM_WRITER_TYPE.test(word.value));
    const file = typeAt < 0 ? undefined : command.words.slice(typeAt + 1).find(word => !word.value.startsWith('-'));
    return file ? pathOrStream(resolveWord(file, context, context.dialect).value) : null;
  }
  const mayTakeStream = [DOTNET_STREAM_WRITER_WORD, ...(XML_CAST.test(context.raw) ? [XML_SAVE_WORD] : [])].find(pattern => pattern.test(token.value));
  const pattern = mayTakeStream || DOTNET_WRITE_WORD;
  const written = pattern.exec(token.value);
  if (!written) return null;
  const resolved = resolveWord(token, context, context.dialect);
  const known = pattern.exec(resolved.value);
  if (mayTakeStream) return pathOrStream((known || written)[2]);
  return ((!resolved.unresolved && known) || written)[2];
}

// & $bash -lc '...', & (Join-Path $git 'bash.exe') -c '...', & (Get-Process -Id $PID).Path -NoProfile -Command '...': the call
// of a computed program with the shell named that the call shows. -lc and -NoProfile are a shell's alone; a bare -c may be
// python's or psql's, so there the program's own words must name a shell. -Command and -EncodedCommand (from -com and -enc on),
// cmd's /c and taskkill's /IM name their program too. The command itself for any other.
const SHELL_NAMED = /bash|(?:^|[^a-z])(?:z|da|k)?sh(?:\.exe)?(?![a-z])/i;
const POWERSHELL_NAMED = /pwsh|shell|\$pid\b|\$pshome\b/i;
const CMD_NAMED = /comspec|(?:^|[^a-z])cmd(?![a-z])/i;
const LOGIN_COMMAND_FLAG = /^-(?=[a-z]*[li])[a-z]*c$/;
function withComputedShellNamed(command) {
  const [first, ...rest] = command.words;
  const group = command.before === ')' ? command.previous : null;
  const callsGroup = group && (group.beforeOperators || []).slice(-2).join('') === '&(';
  if (!first || !(callsGroup || (command.afterAmpersand && VARIABLE_WORD.test(first.value)))) return command;
  const program = callsGroup ? group.words.map(token => token.value).join(' ') : first.value;
  const argTokens = callsGroup && !first.value.startsWith('.') ? command.words : rest;
  const args = argTokens.map(token => token.value);
  const isPowershellFlag = arg => (arg.length > 3 && ['-noprofile', '-noninteractive', '-command', '-encodedcommand'].some(flag => psParameterPrefix(arg, flag)));
  const isPowershell = args.some(isPowershellFlag) || POWERSHELL_NAMED.test(program);
  const isCmd = args.some(arg => CMD_TEXT_FLAG.test(arg)) || (CMD_NAMED.test(program) && args.some(arg => /^-c$/i.test(arg)));
  const isTaskkill = args.some(arg => TASKKILL_NAME_FLAGS.has(arg.toLowerCase()));
  const runsText = SHELL_NAMED.test(program) ? args.some(arg => isNestedCommandFlag('bash', arg))
    : args.some(arg => LOGIN_COMMAND_FLAG.test(arg)) && !SEARCH_COMMANDS.has(program.replace(/^\$/, '').toLowerCase());
  if (!isPowershell && !isCmd && !isTaskkill && !runsText) return command;
  const name = isPowershell ? 'pwsh' : isTaskkill ? 'taskkill' : isCmd ? 'cmd' : 'bash';
  const shell = { type: 'word', value: name, quoted: false, expansions: [], refs: [], braces: false };
  return { ...command, words: [shell, ...argTokens], writtenWords: undefined };
}

// A PowerShell command is checked as written (a command glued to an assignment split off: $p=git stash), then again
// with the literals of the group after it as its arguments, then with each computed list word of a Start-Process
// statement as the literals it holds (the first ask it finds, a computed word, keeps its reason), and with each method
// call in an argument as a computed word. A bash command is checked again with the words a ${x:-a b} in it may give.
function analyzeCommand(command, runsAsScript, context, depth, dotSources = 0) {
  const powershell = context.dialect === 'powershell';
  const written = powershell ? withGluedAssignmentSplit(withForeachSource(command)) : command;
  const waitedBefore = context.sleepSeconds || 0;
  analyzeCommandWords(written, runsAsScript, context, depth, dotSources);
  const grouped = powershell ? withGroupArguments(written) : written;
  if (grouped !== written) analyzeCommandWords(grouped, runsAsScript, context, depth, dotSources);
  const literal = powershell ? withLiteralListItems(grouped) : grouped;
  if (literal !== grouped) analyzeCommandWords(literal, runsAsScript, context, depth, dotSources);
  const shellCall = powershell ? withComputedShellNamed(written) : written;
  if (shellCall !== written) analyzeCommandWords(shellCall, runsAsScript, context, depth, dotSources);
  const computedCalls = powershell ? withComputedMethodCalls(written) : written;
  if (computedCalls !== written) analyzeCommandWords(computedCalls, runsAsScript, context, depth, dotSources);
  // what a further reading leaves for the commands after this one (names fed into a pipe, a path being joined) stays as
  // the command as written left it
  const readAlso = reading => {
    const { concatenation, guardNamesFed, guardItemsInBlock } = context;
    Object.assign(context, { concatenation: null, guardNamesFed: false, guardItemsInBlock: null });
    analyzeCommandWords(reading, runsAsScript, context, depth, dotSources);
    Object.assign(context, { concatenation, guardNamesFed, guardItemsInBlock });
  };
  const whole = powershell ? withWordsAfterGroups(written, context) : withExpansionWords(written, context);
  if (whole !== written) {
    // (its waits are in the command as written too)
    const { sleepSeconds } = context;
    context.sleepSeconds = waitedBefore;
    readAlso(whole);
    context.sleepSeconds = sleepSeconds;
  }
  if (powershell) hashtableValueCommands(written).forEach(readAlso);
  (written.otherRuns || []).forEach(readAlso);
  [withoutEmptyPrefix(written, context.dialect), withTaskkillNamed(written, context.dialect), withoutStartTitle(written, context.dialect)]
    .filter(Boolean).forEach(readAlso);
  // the command as written counted the waits its shell text holds (docker exec $(x) bash -c "sleep 20"): the longest
  // reading counts, not the sum of the readings
  let longest = context.sleepSeconds || 0;
  const readings = [written, ...(whole === written ? [] : [whole])].flatMap(reading => commandsInArguments(reading, context.dialect));
  for (const reading of readings) {
    context.sleepSeconds = waitedBefore;
    readAlso(reading);
    longest = Math.max(longest, context.sleepSeconds);
  }
  context.sleepSeconds = longest;
  if (powershell) checkGroupWriteTargets(written, context);
}

// $SUDO git reset --hard, ${DRY_RUN:-} git push, env $(cat vars) git push: an unquoted variable or $( ) where a command name
// goes may be empty (or, after env, hold only assignments), so the words after it are read as a command of their own too. Only
// where that is likely: before a program whose name is no usual subcommand ($DOCKER tree), after env or sudo, or with an
// empty default. null for any other command.
const NEVER_SUBCOMMANDS = new Set(['git', 'gh', 'npm', 'pnpm', 'yarn', 'bun', 'npx', 'taskkill', 'remove-item']);
const EMPTY_DEFAULT = /^\$\{\w+:?-\}$/;
function withoutEmptyPrefix(command, dialect) {
  if (dialect !== 'posix') return null;
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  const prefix = command.words[start];
  if (!prefix || prefix.quoted || !prefix.unresolved && !(prefix.refs || []).length || start + 1 >= words.length) return null;
  if (!/^(?:\$\{[^}]*\}|\$\w+|\$\([\s\S]*\)|`[\s\S]*`)$/.test(prefix.value)) return null;
  const isLikely = NEVER_SUBCOMMANDS.has(commandName(words[start + 1])) || EMPTY_DEFAULT.test(prefix.value)
    || ['env', 'sudo'].includes(commandName(words[start - 1] || ''));
  return isLikely ? { ...command, words: command.words.slice(start + 1), writtenWords: undefined } : null;
}

// "$TK" //F //IM node.exe: /IM is taskkill's alone, so a program in a variable that gets it is read as taskkill too. null for
// any other command.
function withTaskkillNamed(command, dialect) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  const isNamed = VARIABLE_WORD.test(words[start] || '') && words.slice(start + 1).some(word => TASKKILL_NAME_FLAGS.has(word.toLowerCase()));
  if (dialect !== 'posix' || !isNamed) return null;
  const program = { type: 'word', value: 'taskkill', quoted: false, expansions: [], refs: [], braces: false };
  return { ...command, words: [program, ...command.words.slice(start + 1)], writtenWords: undefined };
}

// start "srv" npm run dev: cmd takes a quoted word after start as the window title, whatever it holds, but the shells
// between may have dropped its quotes. So a first word that could be the title is read as one too. null for any other command.
function withoutStartTitle(command, dialect) {
  if (dialect === 'powershell') return null;
  const at = command.words.findIndex(token => commandName(token.value) === 'start');
  const title = command.words[at + 1]?.value;
  if (at < 0 || !title || /^\/|\s/.test(title)) return null;
  const before = commandStart(command.words.slice(0, at).map(token => token.value), null, dialect);
  return before < at ? null : { ...command, words: command.words.toSpliced(at + 1, 1), writtenWords: undefined };
}

// flock $(x) git stash, docker exec $(docker ps -q) rm -rf /x: a program may run the words after a $( ) of its arguments
// as a command, so those words are read as a command of their own too, unless the program takes them as text or paths
// (echo $(date) rm -rf x). One command per $( ), from the word after it to the end. A $( ) the hook cannot read that ends
// the line is such a command for the programs known to run one: flock $(x) $(cat cmd).
function commandsInArguments(command, dialect) {
  const lastGroup = command.lastGroup && command.lastGroup.afterGroup && !command.afterResolved ? command.lastGroup : null;
  if (dialect !== 'posix' || (!lastGroup && !command.words.some(token => token.afterGroup))) return [];
  const words = command.words.map(token => token.value);
  const wrapped = { text: null };
  const start = commandStart(words, wrapped, dialect);
  const name = commandName(words[start] || '');
  const args = words.slice(start + 1);
  // (fd -x and two git subcommands run their words)
  const runsWords = name === 'fd' || (name === 'git' && GIT_COMMAND_RUNNERS.has(args[gitSubcommandIndex(args)]));
  if (TEXT_ARGUMENT_COMMANDS.has(name) && !runsWords) return [];
  const written = command.writtenWords;
  const writtenStarts = written ? written.flatMap((token, index) => (token.afterGroup ? [index] : [])) : [];
  const starts = command.words.flatMap((token, index) => (token.afterGroup ? [index] : []));
  // (the literal output of a last $( ) is not among the words as written)
  const inner = starts.map((from, position) => ({ ...command, words: command.words.slice(from),
    writtenWords: written && writtenStarts[position] !== undefined ? written.slice(writtenStarts[position]) : undefined }))
    .filter((reading, position) => starts[position] > start || wrapped.text !== null);
  // (flock $(x) $(y): flock is a wrapper, so no word is left for a name)
  const isWrapped = start >= words.length && words.some(word => ARGUMENT_RUNNERS.has(commandName(word)));
  const runsLast = isWrapped || ARGUMENT_RUNNERS.has(name) || (CONTAINER_COMMANDS.has(name) && args.some(arg => arg === 'exec' || arg === 'run'));
  if (lastGroup && runsLast) {
    inner.push({ ...command, words: [{ ...lastGroup, unresolved: true }], writtenWords: undefined, lastGroup: undefined, after: 'end' });
  }
  return inner;
}

// --- Commands on another host or in a container ---
// ssh host "git reset --hard", docker exec web rm -rf /x, kubectl exec pod -- cat .env: the command a REMOTE_RUNNERS program
// hands on is read for the ask list, deletes, secret files and the git forms refused here, which ask there (git fetch &&
// git reset --hard origin/main is a usual deploy step, and the hints of the refusals are about this PC). The tool choices
// (rg for grep), the write rules and the dev servers are about this PC too, so they do not count there.

// `stdin`: the texts a shell there may read as its script (a heredoc or here-string of the ssh or docker command).
function checkRemoteCommands(command, words, start, stdin, context, depth) {
  const name = commandName(words[start] || '');
  remoteCommandPlaces(name, words, start).forEach(place => {
    if (name !== 'ssh') {
      const inner = { ...command, words: command.words.slice(place), heredocs: [], hereStrings: [], before: 'start' };
      checkRemoteCommand(inner, 'posix', stdin, context, depth);
    } else if (place < words.length) {
      // ssh joins its words with blanks, and the shell of the host reads that text
      checkRemoteText(words.slice(place).map(hereStringBody).join(' '), 'posix', stdin, context, depth + 1);
    } else {
      stdin.forEach(text => checkRemoteText(text, 'posix', [], context, depth + 1));
    }
  });
}

// The indexes in `words` where the command a REMOTE_RUNNERS program hands on may start (its end: no command); none for
// any other program or subcommand.
function remoteCommandPlaces(name, words, start) {
  const runner = REMOTE_RUNNERS.get(name);
  const verb = !runner ? -1 : runner.verbs ? remoteVerbIndex(words, start, runner.verbs) : start;
  if (verb < 0) return [];
  const separator = runner.endsFlags ? words.indexOf('--', verb) : -1;
  if (separator >= 0) return [separator + 1];
  const operands = operandPlaces(words, verb + 1, runner).filter(place => place < words.length);
  // ssh host -p 2222 ls: ssh reads flags after the host too
  return operands.flatMap(place => (runner.verbs ? [place + 1] : operandPlaces(words, place + 1, runner)));
}

// docker -H x compose -f a.yml exec: the index of run or exec after flags, their values and compose; -1 without one.
function remoteVerbIndex(words, start, verbs) {
  for (let index = start + 1; index < words.length; index++) {
    if (verbs.has(words[index])) return index;
    if (!words[index].startsWith('-') && !words[index - 1].startsWith('-') && !RUNNER_GROUPS.has(words[index])) return -1;
  }
  return -1;
}

// The indexes of the first word after the flags from `start` on: more than one when a long flag may take the word after it.
function operandPlaces(words, start, { valueFlags, switches }) {
  const places = [];
  let index = start;
  while (index < words.length && words[index].startsWith('-')) {
    const flag = words[index];
    index++;
    if (flag === '--') break;
    if (valueFlags.has(flag) || clusterTakesNextWord(flag, valueFlags)) {
      index++;
    } else if (flag.startsWith('--') && !flag.includes('=') && !switches.has(flag) && !(words[index] || '-').startsWith('-')) {
      places.push(index);
      index++;
    }
  }
  return [...places, index];
}

function checkRemoteText(text, dialect, stdin, context, depth) {
  if (depth > MAX_NESTING) stop(`the command nests more than ${MAX_NESTING} levels deep to check`, 'run the inner command directly');
  const { tokens, substitutions } = lex(text, dialect);
  splitCommands(tokens, dialect).forEach(command => checkRemoteCommand(command, dialect, stdin, context, depth));
  substitutions.forEach(({ body }) => checkRemoteText(body, dialect, [], context, depth + 1));
}

function checkRemoteCommand(command, dialect, stdin, context, depth) {
  stopWhenOutOfTime();
  const words = command.words.map(token => token.value);
  const wrapped = { text: null, dialect: null };
  const start = commandStart(words, wrapped, dialect);
  const readInside = (text, textDialect) => checkRemoteText(text, textDialect, [], context, depth + 1);
  const refuseSecret = word => {
    if (isSecretFile(word)) secretReadBlocked(word);
  };
  const ask = reason => {
    if (reason === null) return;
    collectConfirmation(context);
    context.confirmation = reason;
  };
  if (wrapped.text !== null) readInside(wrapped.text, wrapped.dialect);
  [...command.inputs, ...filesReadByWrappers(words.slice(0, start))].forEach(refuseSecret);
  const input = [...remoteScriptTexts(command, dialect), ...(continuesPipeline(command) ? [] : stdin)];
  const scriptDialect = readsStdinAsScript(command, dialect);
  if (scriptDialect) input.forEach(text => readInside(text, scriptDialect));
  if (start >= words.length) return;
  const name = commandName(words[start]);
  const args = words.slice(start + 1);
  checkFollowedFile(name, args, context);
  // (for f in .env, case x in: the head of a loop reads nothing)
  if (!SECRET_SAFE_COMMANDS.has(name) && !BLOCK_OPENING_WORDS.has(name)) secretReadCandidates(name, args, readsItsInput(command)).forEach(refuseSecret);
  if (name === 'git') {
    const index = gitSubcommandIndex(args);
    checkGitSecretReads(args[index], args.slice(index + 1));
    ask(remoteGitReason(args, index));
  }
  ask(confirmationReason(name, args));
  if (name === 'eval') readInside(args.join(' '), dialect);
  if (name === 'find') {
    if (args.includes('-delete')) ask('find -delete');
    const runs = args.findIndex(arg => FIND_RUN_FLAG.test(arg));
    if (runs >= 0) checkRemoteCommand({ ...command, words: command.words.slice(start + runs + 2) }, dialect, [], context, depth);
  }
  const nested = nestedShellCommand(words, dialect);
  if (nested && !nested.encoded && nested.commandIndex < words.length) {
    const text = [nested.glued ?? words[nested.commandIndex], ...words.slice(nested.commandIndex + 1)].join(' ');
    checkRemoteText(text, shellDialect(nested.shell), input, context, depth + 1);
  }
  checkRemoteCommands(command, words, start, input, context, depth);
}

// The texts a command gets as its input as far as the hook sees them: its heredocs and here-strings, or what the echo or
// cat <<EOF before its | prints.
function remoteScriptTexts(command, dialect) {
  const own = [...command.heredocs.map(heredoc => heredoc.body), ...command.hereStrings];
  if (own.length > 0 || !continuesPipeline(command) || !command.previous) return own;
  if (printsOnlyHeredocs(command.previous)) return command.previous.heredocs.map(heredoc => heredoc.body);
  const text = invokeProducerText(command.previous, dialect);
  return text === null ? [] : [text];
}

// The ask for a git command on another host or in a container that checkGit would refuse here: it discards or stashes
// changes, puts files back (checkout ., checkout HEAD a.txt), or skips the hooks; else null.
function remoteGitReason(args, index) {
  const subcommand = args[index];
  const rest = args.slice(index + 1);
  const operands = rest.filter(arg => !arg.startsWith('-'));
  const putsFilesBack = subcommand === 'checkout' && !rest.some(arg => GIT_SAFE_FLAGS.has(arg))
    && (operands.length > 1 || /^[.:]/.test(operands[0] || ''));
  const flagWords = gitFlagWords(subcommand, rest);
  const refusedHere = refusedGitForm(args) !== null || putsFilesBack || skipsGitHooks(subcommand, flagWords)
    || overridesHooksPath(args, index) || definesAlias(args, index);
  return refusedHere ? `git ${args.join(' ')} (on another host or in a container)` : null;
}

// git reset (git merge-base a b) --hard: the words after the ) are the command's too, but splitCommands gives them as a
// command of their own. The whole command, each ( ), $( ) or @( ) among its words as a computed word; the command
// itself when neither a word nor a second group follows a group of its, when it is no call (an expression, if, a plain
// assignment), or when it is itself what follows a ).
function withWordsAfterGroups(command, context) {
  const start = commandStart(command.words.map(token => token.value), null, 'powershell');
  if (start >= command.words.length || !/^[\w.\\/~]/.test(command.words[start].value)) return command;
  const added = wordsAfterGroups(command, 2);
  // (Join-Path (Get-Location) '.env' reads nothing: joinedPathTexts follows the path)
  const onlyNamesFile = commandName(command.words[start].value) === 'join-path' && added?.at(-1).quoted && MEMBER_READ.test(added.at(-1).value);
  if (!added || onlyNamesFile) return command;
  // (the commands after this one are not expanded yet)
  return expandCommandWords({ ...command, words: [...command.words, ...added], after: 'end', next: undefined }, context, 'powershell');
}

// The words a PowerShell command has from its first ( ), $( ) or @( ) argument on: each group as a computed word, then the
// words after it, without the members of a group ((Get-Item x).Length); null when no word follows and there are
// fewer than `enoughGroups` groups.
function wordsAfterGroups(command, enoughGroups = Infinity) {
  const group = command.next;
  if (command.before === ')' || !group || group.previous !== command) return null;
  // (the words after a method call among its arguments stand apart too: Copy-Item $f.Trim() x)
  if (!isArgumentGroup(group) && group.beforeRawOperators[0] !== WORD_PAREN) return null;
  // (`groupCommand`: the first command of the group the word stands for)
  const words = [];
  const computed = { type: 'word', value: COMPUTED_LIST_WORD, quoted: false, expansions: [], refs: [], braces: false, group: true };
  let depth = 0;
  // false at an operator that ends the command
  const follow = (operators, groupCommand) => operators.every(operator => {
    // (the end of a method call: the words go on after (git log -1).Trim())
    if (operator === WORD_PAREN) return true;
    if (GROUP_OPENERS.has(operator)) {
      if (depth === 0) words.push({ ...computed, groupCommand });
      depth++;
    } else if (operator === ')') {
      depth--;
    } else if (depth === 0 && operator !== WORD_PAREN) {
      return false;
    }
    return depth >= 0;
  });
  let ended = !follow(group.beforeRawOperators, group);
  let goesOn = false;
  for (let current = group; current && !ended; current = current.next) {
    if (depth === 0) {
      goesOn = true;
      words.push(...wordsAfterMembers(current.words));
    }
    ended = !current.next || !follow(current.afterRawOperators, current.next);
  }
  return goesOn || words.length >= enoughGroups ? words : null;
}

// The command with each argument that calls a method (git 'stash'.Trim(), see the lexer's methodCall) as a computed
// word, so it asks as git $(...) does; the reading as written keeps its literal text for the other checks. The command
// itself when it has no such word.
function withComputedMethodCalls(command) {
  if (!command.words.some(token => token.methodCall)) return command;
  const words = command.words.map(token => (token.methodCall
    ? { type: 'word', value: COMPUTED_LIST_WORD, quoted: false, expansions: [], refs: [], braces: false } : token));
  return { ...command, words };
}

// foreach ($x in git stash) { }: the command the loop runs for its items, with `foreachItem` ($x); the command itself when
// a value stands there ('find', 1,2, $list, @( )) or it is no foreach.
function withForeachSource(command) {
  const source = foreachSourceWords(command, command.previous, 'powershell');
  if (!source || source.length === 0) return command;
  const [first, ...rest] = command.words.slice(-source.length);
  if (first.quoted || !/^(?:[a-z_~]|\.{1,2}[\\/])/i.test(first.value) || first.value.endsWith(',')) return command;
  return { ...command, words: [first, ...rest], writtenWords: undefined, foreachItem: command.words[0].value };
}

// The variable of the foreach statement whose list the command gives, bare or in ( ); undefined for any other command.
function foreachItemOf(command) {
  const [variable, keyword, ...rest] = command.before === '(' && command.previous ? command.previous.words : [];
  return command.foreachItem || (keyword && keyword.value.toLowerCase() === 'in' && rest.length === 0 ? variable.value : undefined);
}

// True when a command after it takes the loop's item as an argument: gc $f.Name, not a lone $f.Name, a size or what is printed.
function handsOnItem(command, item) {
  const use = new RegExp(`${item.replace(/[$]/g, '\\$&')}(?!\\w)(\\.\\w+)?`, 'gi');
  for (let { next } = command; next; { next } = next) {
    const takes = !SHELL_TEXT_PRODUCERS.has(commandName(next.words[0]?.value || '')) && next.words.slice(1).some(({ value }) => [...value.matchAll(use)].some(([, member]) => !NO_PATH_MEMBER.test(member || '')));
    if (takes) return true;
  }
  return false;
}

// $p=git stash, $p.x=git stash, $p =git stash: PowerShell runs the command glued to the assignment. The command with
// the target, the operator and the value's first word as words of their own; the command itself for any other one, or
// a value that is no command name (a quoted text, a number, a variable).
function withGluedAssignmentSplit(command) {
  const assignment = powershellAssignment(command.words);
  if (!assignment || !assignment.gluedValue) return command;
  const [first, ...rest] = assignment.valueTokens;
  if (first.quoted || !/^[A-Za-z_.\\/]/.test(first.value)) return command;
  const target = { ...command.words[0], value: `$${assignment.target}`, items: undefined };
  const operator = { type: 'word', value: assignment.operator, quoted: false, expansions: [], refs: [], braces: false };
  return { ...command, words: [target, operator, first, ...rest] };
}

// The start of a bash ${ } whose text gives words of the command, up to that text: ${x:-a b}, ${v[0]:+a b}, ${1-a b},
// ${!x:=a b} and the replacement of ${x/y/a b}. The text of any other one (${x%% *}) is a pattern or a number.
const EXPANSION_TEXT_START = /^\$\{!?(?:[A-Za-z_]\w*|\d+|[@*#?$!-])(?:\[[\s\S]*?\])?(?::?[-=+]|\/[/#%]?(?:\\.|[^\\/])*\/)/;

// The words bash may make of a word with a ${x:-a b} in it: a and b, or foo, --x and y of foo${o:+ --x y}. Each keeps the
// variables and substitutions in it. null for a word no ${ } text splits.
function expansionWords(token) {
  const written = token.candidatesOf || token;
  const marks = written.expansionMarks || [];
  if (!marks.some(mark => mark.kind === 'blank')) return null;
  const { value } = written;
  const refs = written.refs || [];
  const words = [];
  let word = null;
  let nextRef = 0;
  let cursor = 0;
  const newWord = () => {
    word = { type: 'word', value: '', quoted: written.quoted, expansions: [], refs: [], braces: written.braces };
    words.push(word);
  };
  const addText = end => {
    for (; nextRef < refs.length && refs[nextRef].offset < end; nextRef++) {
      const { offset } = refs[nextRef];
      if (offset >= cursor) word.refs.push({ ...refs[nextRef], offset: word.value.length + offset - cursor });
    }
    word.value += value.slice(cursor, end);
  };
  newWord();
  // the open ${ }: whether the text of each gives words
  const open = [];
  const closers = closingMarks(marks);
  marks.forEach((mark, at) => {
    const givesWords = open.every(Boolean) && mark.offset >= cursor;
    if (mark.kind === 'open') {
      const start = givesWords ? EXPANSION_TEXT_START.exec(value.slice(mark.offset, closers.get(at))) : null;
      open.push(Boolean(start));
      if (!start) return;
      addText(mark.offset);
      cursor = mark.offset + start[0].length;
      return;
    }
    if (givesWords && open.length > 0) {
      addText(mark.offset);
      cursor = mark.offset + 1;
      if (mark.kind === 'blank') newWord();
    }
    if (mark.kind === 'close') open.pop();
  });
  addText(value.length);
  if (words.length === 1) return null;
  const read = words.filter(({ value: text }) => text !== '');
  // (${x:-$(y) git stash}: the word after a $( ) may start a command, see commandsInArguments)
  const endsInSubstitution = ({ value: text, refs: own }) => own.some(ref => ref.kind === 'substitution' && ref.offset + ref.length === text.length);
  read.forEach((part, at) => {
    if (at === 0 ? token.afterGroup : endsInSubstitution(read[at - 1])) part.afterGroup = true;
  });
  return read;
}

// The offset of the } of each ${ among a word's marks, by the place of the ${ in the list.
function closingMarks(marks) {
  const open = [];
  const closers = new Map();
  marks.forEach((mark, at) => {
    if (mark.kind === 'open') open.push(at);
    if (mark.kind === 'close' && open.length > 0) closers.set(open.pop(), mark.offset);
  });
  return closers;
}

// How many words of a bash command are assignments before its name (X=${y:-a b} cmd): bash splits none of them.
function leadingAssignments(tokens, dialect) {
  if (dialect !== 'posix') return 0;
  // (then X=${y:-a b}: a keyword may stand before them)
  const first = tokens.findIndex(token => !ASSIGNMENT.test(token.value) && !STATEMENT_KEYWORDS.has(token.value) && token.value !== 'time');
  return first < 0 ? tokens.length : first;
}

// The ask of a command whose name is computed (computedCommandReason), with the words the name may bring itself:
// ${DC:-docker compose} up -d has compose, up and -d. A name that is known (docker) is checked with its words by
// withExpansionWords; for the guess at another program the variable may hold, the last of them is read with the } it is
// written with, so the -r of ${CP:-cp -r} src and the upgrade of ${HELM:-helm upgrade} x are no words of rm or npm.
function computedNameReason(target, token, args) {
  const [name, ...own] = (expansionWords(token) || []).map(({ value }) => value);
  if (own.length > 0 && !isComputedWord(name)) own.push(`${own.pop()}}`);
  return computedCommandReason(target, [...own, ...args]);
}

// The command with each word that holds a ${x:-a b} or ${x:+a b} as the words it may give: npx vitest ${o:+a --watch} is
// read as npx vitest a --watch too, and ${x:-$a $b} as $a $b. The command itself when it has no such word.
function withExpansionWords(command, context) {
  const assignments = leadingAssignments(command.words, 'posix');
  let changed = false;
  const words = command.words.flatMap((token, index) => {
    const parts = index < assignments ? null : expansionWords(token);
    if (!parts) return [token];
    changed = true;
    // (a word the hook made several of, all of the same written word, is read once)
    return token.candidatesOf && command.words[index - 1]?.candidatesOf === token.candidatesOf ? [] : parts;
  });
  return changed ? expandCommandWords({ ...command, words }, context, 'posix') : command;
}

// The command with each computed list word (see the lexer's closeList) as a list of the literals it holds, or left out
// when it holds none: Start-Process git -ArgumentList @((Get-Date), 'stash') is read as -ArgumentList 'stash' too.
// The command itself when it has no such word.
function withLiteralListItems(command) {
  if (!command.words.some(token => token.computedList)) return command;
  const words = command.words.flatMap(token => {
    if (!token.computedList) return [token];
    if (token.literalItems.length === 0) return [];
    return [{ type: 'word', value: token.literalItems.join(','), quoted: true, expansions: [], refs: [], braces: false,
      items: token.literalItems, literalList: true }];
  });
  return { ...command, words };
}

// The path the commands of a PowerShell ( ) print, as builtPathOf reads it: (Join-Path $env:TEMP 'x'), (Resolve-Path a.txt),
// also with such a group inside it (Join-Path (Get-Location) 'x'); null when it is not one of these.
function pathOfGroup(group, context) {
  const tokens = [...group.words, ...(wordsAfterGroups(group, 1) || [])].map(token => {
    if (!token.groupCommand) return token;
    const inner = pathOfGroup(token.groupCommand, context);
    return inner === null ? null : { type: 'word', value: inner, quoted: true, refs: [] };
  });
  if (tokens.length === 0 || tokens.includes(null)) return null;
  const name = commandName(tokens[0].value);
  if (['get-location', 'gl', 'pwd'].includes(name)) return '$PWD';
  if (['resolve-path', 'rvpa', 'convert-path', 'cvpa', 'get-item', 'gi'].includes(name)) {
    const file = tokens.slice(1).find(token => !token.value.startsWith('-'));
    return file ? writtenPathOf(file, context) : null;
  }
  return builtPathOf(tokens, context);
}

// Set-Content (Join-Path src a.txt) x and 'x' > (Join-Path src a.txt) write the file their ( ) names; a group whose path
// cannot be read is refused as an unknown variable is. A ( ) that is the -Value is no target.
function checkGroupWriteTargets(command, context) {
  if (!command.next || command.next.previous !== command) return;
  const checkGroup = group => {
    const target = pathOfGroup(group, context) ?? `(${group.words.map(token => token.value).join(' ')} ...)`;
    if (foreign.guardRootIn(target)) refuseGuard(target, 'the command before the ( ) writes it');
    checkWriteTarget(target, context);
  };
  if (command.redirectsToGroup) checkGroup(command.next);
  const start = commandStart(command.words.map(token => token.value), null, context.dialect);
  const name = commandName(command.words[start]?.value || '');
  const writer = POWERSHELL_WRITE_ALIASES.get(name) || name;
  if (!WRITE_COMMANDS.has(writer)) return;
  // (not the literals of a group that withGroupArguments put after the words)
  const ownTokens = command.words.slice(start + 1).filter(token => !token.fromGroup);
  const tokens = [...ownTokens, ...(wordsAfterGroups(command, 1) || [])];
  const groupWord = index => `$(group ${index})`;
  const values = tokens.map((token, index) => (token.groupCommand ? groupWord(index) : token.value));
  const targets = new Set(writeCommandTargets(writer, values, context.dialect));
  tokens.filter((token, index) => targets.has(groupWord(index))).forEach(token => checkGroup(token.groupCommand));
}

// a=(x y), LC_ALL=C a+=(x y)
const setsArray = ({ words }) => Boolean(words.find(token => token.startsArray || !ASSIGNMENT.test(token.value))?.startsArray);

function analyzeCommandWords(command, runsAsScript, context, depth, dotSources) {
  stopWhenOutOfTime();
  // the command line's context: TEMP=x before bash -c gives the nested text a copy (withPrefixAssignments)
  const lineContext = context;
  const words = command.words.map(token => token.value);
  const wrapped = { text: null, dialect: null };
  // tools=(git wc) runs none of its words
  const start = setsArray(command) ? words.length : commandStart(words, wrapped, context.dialect);
  // first, so a write into another client's folder names that folder rather than the write
  const scope = pathScope(command, words, start, wrapped, context);
  checkForeignRoots(scope, context);
  // the folders a cd may have reached count for the guards only
  scope.directories.push(...context.candidateDirectories);
  command.redirectTargets.forEach((target, index) => {
    if (isCmdNullDevice(target, context.dialect)) return;
    checkWriteTarget(resolvedRedirectTarget(command.redirectTokens[index], target, context), context);
  });
  checkInstalledGuards(scope, command, context);
  checkSwitchSettingsWrites(scope, command, context);
  checkFoldersHoldingRoots(scope, context);
  checkKeyFoldersCopied(scope, command, context);
  // < .env feeds the secret to any command; so does xargs -a .env
  inputFilesOf(command, context).forEach(file => refuseSecretWord(file, context));
  checkWrapperFiles(words, start, context);
  if (context.dialect === 'powershell' && words[start]?.includes('(') && DOTNET_DEEP_LISTING.test(words.slice(start).join(' '))) {
    adviseTool('a .NET listing with AllDirectories is blocked', withInstallHint('fd'));
  }
  // [Diagnostics.Process]::Start('git', 'push') and [scriptblock]::Create('git push') run their text as commands
  const dotNetRun = context.dialect === 'powershell' ? dotNetRunText(command, context) : null;
  if (dotNetRun && dotNetRun.computed) stopComputedText(dotNetRun.form);
  if (dotNetRun && dotNetRun.unknownProcess && !context.confirmation) {
    context.confirmation = `${dotNetRun.form} (it starts a process the hook cannot see; the command may need confirmation)`;
  }
  // [IO.File]::WriteAllText('core/x.txt', ...) writes a file as Set-Content does
  const dotNetTarget = context.dialect === 'powershell' && start < words.length ? dotNetWriteTarget(command, start, context) : null;
  if (dotNetTarget !== null) checkWriteTarget(dotNetTarget, context);
  if (dotNetRun) withOwnKnownValues(context, () => analyzeText(dotNetRun.text, context, depth + 1, 'powershell'));
  // New-Object System.Diagnostics.ProcessStartInfo 'git','push': the program and arguments Process.Start runs
  const startInfo = context.dialect === 'powershell' ? processStartInfoText(words) : null;
  if (startInfo) withOwnKnownValues(context, () => analyzeText(startInfo, context, depth + 1, 'powershell'));
  checkSleepWords(command, words, start, context);
  // $(<f), done < f
  if (start >= words.length) checkConfigSecretReads(command, '', [], words, start, context);
  checkUvEnvFile(words, start, context);
  if (start >= words.length && wrapped.text === null) checkCredentialOutput(command, '', [], words, start, context);
  if (start < words.length) {
    const name = commandName(words[start]);
    // alias g=git earlier in the text: g push runs git push
    const aliasName = context.dialect === 'powershell' ? words[start].toLowerCase() : words[start];
    if (context.shellAliases.has(aliasName) && !command.words[start].quoted) {
      analyzeShellAlias(aliasName, words.slice(start + 1), continuesPipeline(command), context, depth);
    }
    recordShellAliases(name, command.words.slice(start + 1), context);
    // PowerShell's dot-source operator runs the command after it, as & does: . git stash
    if (name === '.' && context.dialect === 'powershell' && start + 1 < words.length) {
      // fail closed: a long run of dots would recurse until the stack overflows
      if (dotSources >= MAX_NESTING) stop(`the command chains more than ${MAX_NESTING} dot-source operators`, 'run the inner command directly');
      const dotSourced = { ...command, afterAmpersand: true, words: command.words.slice(start + 1), redirectTargets: [], redirectTokens: [], inputs: [], inputTokens: [],
        heredocs: [], hereStrings: [] };
      analyzeCommand(dotSourced, runsAsScript, context, depth, dotSources + 1);
      return;
    }
    const args = words.slice(start + 1);
    // fd's names go to a command that reads them (| xargs cat, $(fd ...)): checkSearchRoots keeps home closed then
    context.fdNamesHandedOn = name === 'fd' && Boolean(context.outputHandedOn || SUBSTITUTION_OPENERS.has(command.before)
      || followNamesPipe(command, context).reachesPathUser);
    context.passesNames = isListOnlyShown(command, start, context);
    context.groupAfter = GROUP_OPENERS.has(command.after);
    context.readsInput = readsItsInput(command);
    checkCommand(name, args, context, command.words.slice(start + 1), Boolean(command.xargsInputUnknown),
      words.slice(0, start));
    context.passesNames = false;
    const loaded = envLoaderProgram(name, args);
    if (loaded >= 0 && loaded < args.length) {
      analyzeCommand({ ...command, words: command.words.slice(start + 1 + loaded), redirectTargets: [], redirectTokens: [] }, runsAsScript, context, depth, dotSources);
    }
    checkSecretNamesHandedOn(command, name, args, words, start, context);
    checkInterpreterSecretReads(name, args, command, context);
    if (name === 'git') checkGitBatchReads(args, command, context);
    checkCommandsInCode(name, args, command, context, depth);
    if (TEXT_RUNNERS.has(name)) commandLinesOf(name, args).forEach(text => withOwnKnownValues(context, () => analyzeText(text, context, depth + 1, 'posix')));
    if (name === 'rg') checkSecretFilesSearched(command, args, context);
    checkConfigSecretReads(command, name, args, words, start, context);
    checkCopilotMcpSecrets(name, args);
    checkCredentialOutput(command, name, args, words, start, context);
    checkGuardSwitchCommands(name, args);
    // computed names and words hide what runs ($g push, git $c, git $('push')); an alias renames an ask command.
    // PowerShell runs a computed name only after & (checkComputedCalls reads the text for the other forms):
    // foreach ($r in $x) and if ($c -eq 'push') start with a variable and run nothing.
    const callsName = context.dialect !== 'powershell' || command.afterAmpersand;
    if (!context.confirmation && callsName && isComputedName(words[start], context.dialect)) {
      // named as checkComputedCalls names it (& $g), so the line's list holds the ask once
      const target = context.dialect === 'powershell' ? `& ${words[start]}` : words[start];
      const ownArgs = (expansionWords(command.words[start]) || []).slice(1).map(token => token.value);
      context.confirmation = computedNameReason(target, command.words[start], args);
      // (a PowerShell script run by its path in a longer line does not ask: cd x; & "$dir/build.ps1")
      if (!context.confirmation && (context.dialect !== 'powershell' || command.before === '&')) {
        context.confirmation = unknownCommandWordsReason(command.words[start], [...ownArgs, ...args], words[start - 1]);
      }
    }
    // xargs runs the command with words it reads from its input: unknown input makes them computed words
    const askArgs = writtenArgs(command.words.slice(start + 1), context.dialect);
    const policyArgs = command.xargsInputUnknown ? [...askArgs, XARGS_INPUT_WORD] : askArgs;
    if (!context.confirmation) context.confirmation = computedPolicyWordReason(name, policyArgs, command.after, context.dialect);
    if (!context.confirmation) context.confirmation = computedArgReason(name, policyArgs, command.after, context.dialect, context);
    // (the words as the shell runs them: a for-loop variable over literal words is read; xargs input of file names is
    // not taken for options, as fd -e js | xargs rg foo)
    if (!context.confirmation) context.confirmation = computedOptionReason(name, askArgs, command.after, context);
    if (!context.confirmation && name === 'git') {
      const folderArgs = command.lastGroup && !command.afterResolved ? [...policyArgs, command.lastGroup.value] : policyArgs;
      context.confirmation = computedFolderReason(command.words.slice(start + 1), folderArgs);
    }
    // a value the hook reads for a variable or a $( ) only adds checks: the words as written keep their asks
    if (!context.confirmation && command.writtenWords) context.confirmation = writtenWordsReason(command, callsName, context);
    // IFS=$y; $x: the command name may split into any command and its words
    if (!context.confirmation && callsName && command.words[start].splitUnknown) {
      context.confirmation = `${words[start]} (split at an IFS the hook cannot read; the command may need confirmation)`;
    }
    // {git,x}{,{1..70}} push: the command and its first words come from a group checked by a sample only
    if (!context.confirmation && command.words[start].sampled) {
      context.confirmation = `${words[start]} (a {...} group with a number range makes the command; it may need confirmation)`;
    }
    if (!context.confirmation && context.dialect === 'powershell') context.confirmation = aliasReason(name, args);
    if (isBrowserTestRun(name, words.slice(start + 1))) checkBrowserProfile(words.slice(0, start), context);
    // TEMP=x TMP=y before bash -c, eval or heavy.mjs -- "<text>" also hold for the commands in that text
    context = withPrefixAssignments(words.slice(0, start), context);
    const readsRest = name === 'git' && analyzeGitInnerCommands(command, start, context, depth);
    if (!readsRest) analyzeNestedShell(command, words, context, depth);
    // eval runs its arguments, and the output of any $( ) in them: heredocs there are scripts too. Text it gets from
    // a variable or a command ($x, "$(cmd)", $(cmd)) is unknown to the hook.
    if (name === 'eval') {
      // eval "$(ssh-agent -s)", eval $(opam env): the shell set-up a tool prints
      const isEvalText = token => !isEnvSetupWord(token, context);
      const textTokens = command.words.slice(start + 1).filter(isEvalText);
      const groupAfter = command.after === '$(' && !command.afterResolved
        && !(command.afterEnvSetup && !context.envSetupShadowed);
      if (textTokens.some(token => token.tooManyLoopValues)) stopTooManyLoopValues('eval');
      // cat x | xargs eval: eval runs the words xargs reads as shell text
      if (textTokens.some(token => token.unresolved) || groupAfter || command.xargsInputUnknown) stopComputedText('eval');
      const texts = wordTextVariants(textTokens);
      if (texts === null) stopTooManyLoopValues('eval');
      texts.forEach(text => analyzeText(text, context, depth + 1, 'posix', true));
      const written = writtenCommandWords(command, name, context.dialect);
      if (written) {
        const writtenText = written.slice(1).filter(isEvalText).map(token => token.value).join(' ');
        analyzeWrittenText(writtenText, texts[0], context, depth + 1, 'posix', true);
      }
    }
    // trap 'git push' EXIT runs its action as shell text when the signal comes, as eval does
    if (name === 'trap' && context.dialect === 'posix') {
      const action = command.words.slice(start + 1).find(token => !token.value.startsWith('-'));
      if (action && action.unresolved) stopComputedText('trap');
      if (action) analyzeText(action.value, context, depth + 1, 'posix');
    }
    if (name === 'sed') checkSedScripts(args, context, depth);
    if (AWK_COMMANDS.has(name)) checkAwkPrograms(args, context, depth);
    // PowerShell's eval: Invoke-Expression [-Command] "<text>"
    if (INVOKE_EXPRESSION_COMMANDS.has(name)) {
      const invokeText = tokens => tokens.filter(token => !isCommandParameter(token.value))
        .map(token => hereStringBody(token.value)).join(' ');
      const textTokens = command.words.slice(start + 1).filter(token => !isCommandParameter(token.value));
      if (textTokens.some(token => token.unresolved) || GROUP_OPENERS.has(command.after)) stopComputedText(name);
      const text = invokeText(textTokens);
      analyzeText(text, context, depth + 1, 'powershell');
      const written = writtenCommandWords(command, name, context.dialect);
      if (written) analyzeWrittenText(invokeText(written.slice(1)), text, context, depth + 1, 'powershell');
    }
  }
  if (wrapped.text !== null) withOwnKnownValues(context, () => analyzeText(wrapped.text, context, depth + 1, wrapped.dialect));
  if (wrapped.text !== null && command.writtenWords) {
    const writtenWrapped = { text: null, dialect: null };
    commandStart(command.writtenWords.map(token => token.value), writtenWrapped, context.dialect);
    if (writtenWrapped.text !== null) {
      analyzeWrittenText(writtenWrapped.text, wrapped.text, context, depth + 1, writtenWrapped.dialect);
    }
  }
  withOwnKnownValues(context, () => analyzeHeredocBodies(command, runsAsScript, context, depth));
  if (start < words.length && REMOTE_RUNNERS.has(commandName(words[start]))) {
    checkRemoteCommands(command, words, start, remoteScriptTexts(command, context.dialect), context, depth);
  }
  // an ask, a function definition or a wait found through the copy (do bash -c 'git push', TEMP=x bash -c ...) holds for
  // the whole command line
  if (context !== lineContext) {
    lineContext.confirmation = lineContext.confirmation || context.confirmation;
    lineContext.definesFunction = lineContext.definesFunction || context.definesFunction;
    lineContext.sleepSeconds = context.sleepSeconds;
  }
}

// The quoted literals of a PowerShell group's words ('.env', @('a', 'b') as a, b), as tokens; null when the group holds
// a word that is no literal (a command, a variable) and `onlyLiterals` asks for none.
function groupLiteralTokens(group, onlyLiterals = false) {
  const tokens = [];
  for (const token of groupStatements(group).flatMap(statement => statement.words)) {
    const isComma = /^,+$/.test(token.value);
    if (!token.quoted && !isComma) {
      if (onlyLiterals) return null;
      continue;
    }
    const parts = listItemsOf(token) || powershellIdParts(token.value);
    // each item a word of its own: the list's items stay with the list (copied into every item, a long list costs
    // its square in the later checks)
    tokens.push(...parts.filter(Boolean).map(part => ({ ...token, value: part, items: undefined, literalList: undefined })));
  }
  return tokens;
}

// The commands of a PowerShell group, from its first one (`group`, after the openers before it) to the ) that closes
// it: every statement (@('x'; Get-Date; '.env')) and those of the groups in it.
function groupStatements(group) {
  const statements = [];
  let depth = (group.beforeRawOperators || []).filter(operator => GROUP_OPENERS.has(operator)).length;
  for (let current = group; current && depth > 0; current = current.next) {
    statements.push(current);
    for (const operator of current.afterRawOperators || []) {
      if (GROUP_OPENERS.has(operator)) depth++;
      else if (operator === ')') depth--;
      if (depth === 0) break;
    }
  }
  return statements;
}

// PowerShell: a ( ), $( ) or @( ) right after a command's words is one of its arguments. Its quoted literals are
// handed to the command as words, so the path, secret, write and argument checks read them (Get-Content ('.env'),
// Set-Content ('x.txt') y, Start-Process git -ArgumentList (@('stash'))); and Start-Process (Get-Command git).Source
// -ArgumentList 'stash' runs the program the Get-Command names, with the words after .Source.
// The literals of a group that runs a command or computes (Join-Path $env:TEMP 'x.txt', 'x' -replace 'a', 'b') are
// its words, not its value: marked `fromGroup`, they are read as paths and secrets but not as files written, names
// or ask words (checkCommand). An assignment ($ids = (Get-Process).Id) gets none: no command takes them.
// A Start-Process list the lexer made one computed word (closeList) hands on the quoted literals in it the same way.
function withGroupArguments(command) {
  const listLiterals = command.words.flatMap(token => token.groupLiterals || []);
  const withListLiterals = listLiterals.length === 0 ? command : { ...command, words: [...command.words, ...listLiterals] };
  const group = command.next;
  if (!group || group.previous !== command || !isArgumentGroup(group)) return withListLiterals;
  const assignment = powershellAssignment(command.words);
  if (assignment && assignment.valueTokens.length === 0) return withListLiterals;
  const computes = groupLiteralTokens(group, true) === null;
  const extra = [...listLiterals, ...groupLiteralTokens(group).map(token => (computes ? { ...token, fromGroup: true } : token))];
  const startsProcess = command.words.some(token => START_PROCESS_COMMANDS.has(commandName(token.value)));
  const lookup = group.words.map(token => token.value);
  const memberRead = group.next && group.next.previous === group && (group.next.words[0]?.value || '').startsWith('.');
  if (startsProcess && memberRead && /^(?:get-command|gcm)$/i.test(lookup[0] || '')) {
    const program = group.words.slice(1).find(token => !token.value.startsWith('-'));
    if (program) extra.push(program, ...group.next.words.slice(1));
  }
  return extra.length === 0 ? command : { ...command, words: [...command.words, ...extra] };
}

// A word that is one $( ) printing shell set-up ("$(ssh-agent -s)", "$(mise activate bash)"), from a tool the line
// does not define itself.
function isEnvSetupWord(token, context) {
  if (context.envSetupShadowed) return false;
  const refs = token.refs || [];
  if (refs.length !== 1 || refs[0].kind !== 'substitution') return false;
  return refs[0].offset === 0 && refs[0].length === token.value.length && ENV_SETUP_BODY.test(refs[0].body.trim());
}

// -C, -Co, ..., -Command: the parameter of Invoke-Expression that holds the text
function isCommandParameter(word) {
  const parameter = word.toLowerCase();
  return parameter.length >= 2 && '-command'.startsWith(parameter);
}

function commandNameOf(command, dialect) {
  const words = command.words.map(token => token.value);
  return commandName(words[commandStart(words, null, dialect)] || '');
}

// bash -n and sh -n read a script and run none of it (not with +n, nor -i, which ignores the n)
const onlyChecksSyntax = options => options.some(option => /^-[a-z]*n[a-z]*$/i.test(option)) && !options.some(option => /^(?:\+[a-z]*n|-[a-z]*i)/i.test(option));

// The dialect of a shell that runs its script from stdin (so piped text is executed); null when it does not.
// A posix shell reads stdin with -s, a /dev/stdin script, or no -c flag and no script file; source and . with a
// /dev/stdin script; cmd without /c or /k; pwsh/powershell without command text or a script file; wsl alone.
function readsStdinAsScript(command, dialect) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  const name = commandName(words[start] || '');
  const rest = words.slice(start + 1);
  if (POSIX_SHELLS.has(name)) {
    const script = posixShellScript(name, rest);
    if (script.commandFlag || (script.operand < 0 && onlyChecksSyntax(rest))) return null;
    const readsStdin = script.readsStdin || script.operand < 0 || STDIN_SCRIPT_PATHS.has(rest[script.operand]);
    return readsStdin ? 'posix' : null;
  }
  if (dialect === 'posix' && (name === 'source' || name === '.')) return STDIN_SCRIPT_PATHS.has(rest[0]) ? 'posix' : null;
  if (name === 'cmd') return rest.some(word => CMD_TEXT_FLAG.test(word)) ? null : 'cmd';
  if (name === 'pwsh' || name === 'powershell') return powershellReadsStdin(rest) ? 'powershell' : null;
  // wsl with no command runs the distribution's shell, which reads stdin (wsl bash, wsl -e bash: bash is the name)
  if (start >= words.length && words.some(word => commandName(word) === 'wsl')) return 'posix';
  return null;
}

// pwsh/powershell run standard input as their script unless they get command text (-Command <text>, -EncodedCommand,
// -CommandWithArgs, powershell's bare words) or a script file (-File <file>, pwsh's first bare word); - and
// -Command - / -File - name standard input.
function powershellReadsStdin(args) {
  for (let index = 0; index < args.length; index++) {
    const arg = powershellSwitch(args[index]);
    if (arg === '-') return true;
    const flag = powershellCommandFlag(arg);
    if (flag === 'encoded') return false;
    if (flag || psParameterPrefix(arg, WINDOWS_POWERSHELL_FILE_PARAM)) return args[index + 1] === '-';
    if (!arg.startsWith('-')) return false;
    // -ExecutionPolicy:Bypass holds its value
    const takesValue = PWSH_VALUE_PARAMS.some(param => psParameterPrefix(arg, param));
    if (takesValue && !arg.includes(':')) index++;
  }
  return true;
}

// A backslash escape other than \n, \t and \r: echo -e and printf print another character for it.
const UNREAD_ESCAPE = /\\[^ntr]/;

// \n, \t and \r in a producer's literal text (printf 'git reset --hard\n') become the characters a shell would see.
function applyTextEscapes(text) {
  return text.replace(/\\n/g, '\n').replace(/\\t/g, '\t').replace(/\\r/g, '');
}

// The literal text a producer feeds down a pipe: a lone quoted string, or echo/printf/Write-Output arguments.
// Null when the producer is anything else (cat, curl, a variable), whose output the hook cannot see, or when a word
// holds a value the hook cannot read (echo "git reset $mode"; PowerShell keeps a first word such as "$cmd" as written).
function producerScriptText(command, dialect) {
  if (command.words.some(token => token.unresolved)) return null;
  const first = command.words[0];
  if (dialect === 'powershell' && first && (first.refs || []).length > 0) return null;
  if (command.words.length === 1 && first.quoted) return applyTextEscapes(first.value);
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  return producerText(commandName(words[start] || ''), words.slice(start + 1));
}

// The text Invoke-Expression gets from one producer: a lone string or here-string as its text, else as for a shell.
function invokeProducerText(command, dialect) {
  const lone = command.words.length === 1 && command.words[0].quoted;
  if (lone && !command.words[0].unresolved && (command.words[0].refs || []).length === 0) return hereStringBody(command.words[0].value);
  return producerScriptText(command, dialect);
}

// For each command, the left side of the pipe whose output it reads, or null: { start, end } (the indices of that
// command, or of every command of a ( ) or { } group before the |), with `argument` when the group is an argument of
// a command before it (echo $(cat f) | bash), whose output the hook cannot put together. A command reads the pipe
// when a | links it to that side, also inside a group the pipe feeds (cat x | (bash), cat x | { true; bash; }).
function pipeProducers(commands, dialect) {
  const producers = new Array(commands.length).fill(null);
  commands.forEach((command, index) => {
    const operators = command.beforeOperators || [];
    if (index > 0 && commands[index - 1].afterOutputProcess && operators[operators.length - 1] === '$(') {
      producers[index] = outputProcessProducer(commands, index - 1);
      return;
    }
    const pipeAt = operators.findLastIndex(operator => PIPE_OPERATORS.has(operator));
    if (pipeAt < 0 || index === 0) return;
    const producer = pipeLeftSide(commands, index, operators.slice(0, pipeAt), dialect);
    const opens = operators.slice(pipeAt + 1).filter(operator => GROUP_OPEN_OPERATORS.has(operator)).length;
    pipeFedGroup(commands, index, opens).forEach(fed => {
      producers[fed] = producer;
    });
  });
  return producers;
}

// The left side that feeds the first command of a >( ) group: the command with the >( ) (cat x > >(bash)), or for tee
// the left side of its own pipe (cat x | tee >(bash)), which tee copies into the group.
function outputProcessProducer(commands, writerIndex) {
  const writer = commands[writerIndex];
  const words = writer.words.map(token => token.value);
  const pipeAt = (writer.beforeOperators || []).findLastIndex(operator => PIPE_OPERATORS.has(operator));
  const isTee = commandName(words[commandStart(words, null, 'posix')] || '') === 'tee';
  if (!isTee || pipeAt < 0 || writerIndex === 0) return { start: writerIndex, end: writerIndex, argument: false };
  return pipeLeftSide(commands, writerIndex, writer.beforeOperators.slice(0, pipeAt));
}

// The commands before a | that feed it: the command right before (an outer command that went on after its $( ), not the
// last one inside it), or the ( ) or { } group the operators before the | close (`closing`).
function pipeLeftSide(commands, index, closing, dialect = 'posix') {
  const { afterOuter } = commands[index];
  if (afterOuter && !closing.slice(afterOuter.operatorCount).some(operator => GROUP_CLOSE_OPERATORS.has(operator))) {
    return { start: afterOuter.index, end: afterOuter.index, argument: false };
  }
  let depth = 0;
  for (let position = closing.length - 1; position >= 0; position--) {
    if (GROUP_CLOSE_OPERATORS.has(closing[position])) depth++;
    if (GROUP_OPEN_OPERATORS.has(closing[position]) && depth > 0) depth--;
  }
  if (depth === 0) return { start: index - 1, end: index - 1, argument: false };
  for (let start = index - 1; start >= 0; start--) {
    const operators = commands[start].beforeOperators || [];
    for (let position = operators.length - 1; position >= 0; position--) {
      if (GROUP_CLOSE_OPERATORS.has(operators[position])) depth++;
      if (GROUP_OPEN_OPERATORS.has(operators[position])) depth--;
      if (depth > 0) continue;
      // a separator (;, &&, a line break, |) or nothing before the opening: the group stands alone; else it is an
      // argument of the command before it. In PowerShell one right after a { or ( is the first of that block or group
      const before = operators.slice(0, position);
      const standsAlone = (start === 0 && before.length === 0)
        || (dialect === 'powershell' && GROUP_OPEN_OPERATORS.has(before.at(-1)))
        || before.some(operator => !GROUP_OPEN_OPERATORS.has(operator) && !GROUP_CLOSE_OPERATORS.has(operator));
      return { start, end: index - 1, argument: !standsAlone };
    }
  }
  return { start: 0, end: index - 1, argument: true };
}

// The change one command makes to the depth of if/for/while/until/select/case blocks: +1 for a statement that opens one
// (after a do, then or else, a ! or time too), -1 for fi, done or esac.
function blockDepthChange(command) {
  const words = command.words.map(token => token.value);
  const first = words.findIndex(word => !BLOCK_PREFIX_WORDS.has(word));
  if (first < 0) return 0;
  if (BLOCK_OPENING_WORDS.has(words[first])) return 1;
  return BLOCK_CLOSING_WORDS.has(words[first]) ? -1 : 0;
}

// The commands that read a pipe's output: the command after the |, and with `opens` ( or { right after the |, every
// command of that group that no pipe of its own feeds; when that command opens a while, until, for, select, if or
// case statement, every command up to its done, fi or esac that no pipe of its own feeds (a shell in the loop reads
// the loop's input).
function pipeFedGroup(commands, index, opens) {
  const fed = [index];
  if (opens === 0) {
    let blockDepth = blockDepthChange(commands[index]);
    for (let at = index + 1; blockDepth > 0 && at < commands.length; at++) {
      const ownPipe = (commands[at].beforeOperators || []).some(operator => PIPE_OPERATORS.has(operator));
      if (!ownPipe) fed.push(at);
      blockDepth += blockDepthChange(commands[at]);
    }
    return fed;
  }
  let depth = opens;
  for (let at = index; depth > 0 && at < commands.length; at++) {
    const ownPipe = (commands[at].beforeOperators || []).some(operator => PIPE_OPERATORS.has(operator));
    if (at > index && !ownPipe) fed.push(at);
    for (const operator of commands[at].afterOperators || []) {
      if (GROUP_OPEN_OPERATORS.has(operator)) depth++;
      if (GROUP_CLOSE_OPERATORS.has(operator)) depth--;
      if (depth === 0) break;
    }
  }
  return fed;
}

// The literal text the left side of a pipe prints, one command's after another's; null when any part of it cannot
// be read. `readOne` reads one producer.
function pipedText(commands, producer, dialect, readOne = producerScriptText) {
  if (producer.argument) return null;
  const texts = [];
  for (let index = producer.start; index <= producer.end; index++) {
    const text = readOne(commands[index], dialect);
    if (text === null) return null;
    texts.push(text);
  }
  return texts.join('\n');
}

// The literal code a pipe or <( ) gives an interpreter that names neither a script nor code: '...' | node -, a PowerShell
// here-string | python - (also from a variable), cat <<'EOF' | python3, python3 <(echo ...). None for pwsh, whose text is
// checked as commands (checkTextPipedToShell).
function pipedInterpreterCode(commands, index, pipeProducer, context, dialect) {
  const command = commands[index];
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  const name = commandName(words[start] || '');
  const args = words.slice(start + 1);
  const readsProcess = command.afterInputProcess && command.after === '$(' && index + 1 < commands.length;
  const producer = readsProcess ? { start: index + 1, end: groupEndIndex(commands, index + 1) } : pipeProducer;
  // git cat-file --batch reads the names of the files it prints, sftp its commands
  const readsNames = name === 'sftp' || (name === 'git' && args[gitSubcommandIndex(args)] === 'cat-file');
  if (!producer || !(runsCode(name) || readsNames) || POWERSHELL_SHELL_WORDS.has(name)) return [];
  const script = interpreterScriptIndex(name, args);
  const stdin = args.indexOf('-');
  const readsStdin = script < 0 || (stdin >= 0 && stdin <= script);
  if (!readsNames && (!readsStdin || args.includes('-m') || interpreterCode(name, args).index >= 0)) return [];
  const text = pipedText(commands, producer, dialect, printer => printedText(printer, context, dialect));
  return text === null ? [] : [text];
}

// The literal text a command prints: producerScriptText, a bare cat of heredocs, and a PowerShell variable the line has set.
function printedText(printer, context, dialect) {
  if (printsOnlyHeredocs(printer)) return printer.heredocs.map(heredocText).join('\n');
  if (dialect !== 'powershell') return producerScriptText(printer, dialect);
  const variable = printer.words.length === 1 ? variableAt(printer.words[0].value, 0, dialect, false) : null;
  const isWhole = variable && variable.name && variable.length === printer.words[0].value.length;
  return (isWhole && variableValue(variable.name, context, dialect).value) || invokeProducerText(printer, dialect);
}

// --- A script file the same command line writes and then runs (cat > x.sh <<'EOF' ... EOF; bash x.sh) ---
// context.writtenScripts: the literal text per file. Only what harms counts in it (advise): a script may use find or wc.
// A script written by an earlier call is not read: an accepted gap (DESIGN.md, "Accepted gaps").

const scriptFileKey = (file, context) => path.resolve(context.gitFolders[0], foreign.expandWord(file) || file).toLowerCase();

function recordWrittenScript(line, index, context, dialect) {
  const { commands } = line;
  const command = commands[index];
  const producer = line.producers[index];
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  const written = commandName(words[start] || '');
  const name = (dialect === 'powershell' && POWERSHELL_WRITE_ALIASES.get(written)) || written;
  const args = words.slice(start + 1);
  const isWriter = CONTENT_VALUE_PARAMS.has(name) || name === 'tee' || name === 'tee-object';
  const target = command.redirectTokens.at(-1);
  const files = isWriter ? writeCommandTargets(name, args, dialect)
    : command.outputTarget === undefined ? [] : [resolvedRedirectTarget(target, command.outputTarget, context)];
  recordLossyDiffFiles(command, line, index, context, files);
  if (files.length === 0) return;
  let text = null;
  const [value] = isWriter && dialect === 'powershell' && name !== 'tee-object' ? contentValueIndexes(name, args) : [];
  if (value !== undefined && args[value] !== undefined) text = hereStringBody(args[value].replace(/^-\w+:/, ''));
  else if (!isWriter) text = printedText(command, context, dialect);
  else if (command.heredocs.length > 0) text = command.heredocs.map(heredocText).join('\n');
  else if (producer) text = pipedText(commands, producer, dialect, printer => printedText(printer, context, dialect));
  if (text === null) return;
  files.map(file => scriptFileKey(file, context)).forEach(key => context.writtenScripts.set(key, `${context.writtenScripts.get(key) || ''}${text}\n`));
}

// The file a command runs as its script, with the shell's dialect ('code' for python, node and the like); null for none.
function scriptRunBy(command, dialect) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  if (start >= words.length) return null;
  const name = commandName(words[start]);
  const args = words.slice(start + 1);
  const isPowershell = POWERSHELL_SHELL_WORDS.has(name);
  // (bash -n only reads it)
  if (POSIX_SHELLS.has(name)) return args.includes('-n') ? null : { file: args[posixShellScript(name, args).operand], dialect: 'posix' };
  if (runsCode(name)) return { file: args[interpreterScriptIndex(name, args)], dialect: isPowershell ? 'powershell' : 'code' };
  const file = name === '.' || name === 'source' ? args[0] : words[start];
  const own = { '.ps1': 'powershell', '.cmd': 'cmd', '.bat': 'cmd' }[path.extname(file || '').toLowerCase()];
  return { file, dialect: own || (dialect === 'posix' ? 'posix' : 'code') };
}

// --- The commands an interpreter's code starts: execSync('git push'), subprocess.run(['git', 'stash']), perl's system() ---
// A call with its command as a text or a list of texts is checked as that command; a command in a variable is not read
// (DESIGN.md, "Accepted gaps").
const JS_STARTERS = /(?:(?<![.\w$])|\b(?:child_process['"`]?\s*\)?|childProcess|cp)\s*\.\s*)exec\s*\(|\b(?:execSync|execFile|execFileSync|spawn|spawnSync|Deno\s*\.\s*Command)\s*\(/g;
const PYTHON_STARTERS = /\b(?:subprocess|sp)\s*\.\s*(?:run|call|check_call|check_output|Popen|getoutput|getstatusoutput)\s*\(|\bos\s*\.\s*(?:system|popen)\s*\(|\bcreate_subprocess_(?:exec|shell)\s*\(|(?<![.\w])(?:Popen|check_call|check_output|getoutput)\s*\(/g;
const PYTHON_IMPORTED_STARTERS = /(?<![.\w])(?:run|call|system|popen)\s*\(/g;
const PYTHON_IMPORTS = /\bfrom\s+(?:subprocess|os)\s+import\b/;
// import subprocess as s, and the names a from subprocess import run as r, PIPE gives
const PYTHON_MODULE_ALIAS = /\b(?:subprocess|os)\s+as\s+(\w+)/g;
const PYTHON_IMPORT_LIST = /\bfrom\s+(?:subprocess|os)\s+import\s*(\([^)]*\)|[^\n;]*)/g;
const PYTHON_NAME_ALIAS = /\b(?:run|call|check_call|check_output|Popen|getoutput|getstatusoutput|system|popen)\s+as\s+(\w+)/g;
// run(args=['git', 'push']), run(shlex.split('git push'))
const PYTHON_BEFORE_COMMAND = /\s*(?:args\s*=\s*)?(?:(?:shlex\s*\.\s*)?split\s*\(\s*)?/y;
const SCRIPT_STARTERS = /(?:(?<![.\w$>:])|\b(?:Kernel|IO)\s*\.\s*)(?:system|exec|shell_exec|passthru|popen|proc_open|spawn)\b\s*\(?/g;
const SCRIPT_COMMAND_TEXTS = /(?:\bqx|%x)\s*(?:\(([^)]*)\)|\{([^}]*)\}|\[([^\]]*)\]|([/|!])((?:(?!\4).)*)\4)|`([^`]*)`/g;
const PYTHON_COMMENT_OR_TEXT = /'''[\s\S]*?'''|"""[\s\S]*?"""|'(?:\\[\s\S]|[^'\\\n])*'|"(?:\\[\s\S]|[^"\\\n])*"|#[^\n]*/g;
// (the last form is a regular expression, which stands where a value may start: s.replace(/'/g, 'x'), return /"/.test(s))
const JS_COMMENT_OR_TEXT = /`(?:\\[\s\S]|[^`\\])*`|'(?:\\[\s\S]|[^'\\\n])*'|"(?:\\[\s\S]|[^"\\\n])*"|\/\/[^\n]*|\/\*[\s\S]*?\*\/|\/(?<=(?:^|[(,=:[!&|;{}?+>\n]|\breturn)\s*\/)(?:\\.|\[(?:\\.|[^\]\\\n])*\]|[^/\\\n[])+\//g;
// a text at this place of the code, with the letters that may stand before it (r'...', f"...")
const CODE_TEXT_AT = /\s*([rRbBuUfF]{0,2})(?:'''([\s\S]*?)'''|"""([\s\S]*?)"""|`((?:\\[\s\S]|[^`\\])*)`|'((?:\\.|[^'\\\n])*)'|"((?:\\.|[^"\\\n])*)")\s*/y;
// stands for a value the code works out
const CODE_VALUE = '$CODE_VALUE';

const SCRIPT_LANGUAGES = new Set(['perl', 'ruby', 'php']);

function startersIn(name, code) {
  if (SCRIPT_LANGUAGES.has(name)) return [SCRIPT_STARTERS];
  if (!PYTHON_COMMANDS.has(name)) return [JS_STARTERS];
  const starters = PYTHON_IMPORTS.test(code) ? [PYTHON_STARTERS, PYTHON_IMPORTED_STARTERS] : [PYTHON_STARTERS];
  const modules = [...code.matchAll(PYTHON_MODULE_ALIAS)].map(match => match[1]);
  const names = [...code.matchAll(PYTHON_IMPORT_LIST)].flatMap(list => [...list[1].matchAll(PYTHON_NAME_ALIAS)].map(match => match[1]));
  if (modules.length > 0) starters.push(new RegExp(`(?<![.\\w])(?:${modules.join('|')})\\s*\\.\\s*(?:run|call|check_call|check_output|Popen|getoutput|getstatusoutput|system|popen)\\s*\\(`, 'g'));
  if (names.length > 0) starters.push(new RegExp(`(?<![.\\w])(?:${names.join('|')})\\s*\\(`, 'g'));
  return starters;
}

function commandTextsInCode(name, code) {
  const isScript = SCRIPT_LANGUAGES.has(name);
  const calls = startersIn(name, code).flatMap(starter => [...code.matchAll(starter)]);
  const own = isScript ? [...code.matchAll(SCRIPT_COMMAND_TEXTS)].map(match => match.slice(1).filter((part, at) => part && at !== 3).join('')) : [];
  if (calls.length === 0) return own;
  // a call in a text of the code (a test case, a message) or in a comment starts nothing; one in a ${ } of a text does
  const pattern = PYTHON_COMMANDS.has(name) ? PYTHON_COMMENT_OR_TEXT : JS_COMMENT_OR_TEXT;
  const texts = isScript ? [] : [...code.matchAll(pattern)];
  // a quote left over: the hook paired the quotes wrongly (if (x) /it's/.test(y)), so every call counts
  const isUnpaired = !isScript && /['"`]/.test(code.replace(pattern, ''));
  const isInText = at => !isUnpaired && texts.some(({ index, 0: text }) => at > index && at < index + text.length
    && !(text.startsWith('`') && /\$\{[^}]*$/.test(text.slice(0, at - index))));
  return [...own, ...calls.filter(({ index }) => !isInText(index)).map(call => commandOfCall(code, call.index + call[0].length)).filter(Boolean)];
}

// The shell text of the command a call's arguments give, from the place after its ( on; null when its program is not written out.
function commandOfCall(code, start) {
  PYTHON_BEFORE_COMMAND.lastIndex = start;
  PYTHON_BEFORE_COMMAND.test(code);
  const first = codeArgument(code, PYTHON_BEFORE_COMMAND.lastIndex);
  if (first.list) return first.list.map(quotedCodeWord).join(' ');
  if (first.text === null) return null;
  // spawnSync('git', ['push']), new Deno.Command('git', { args: ['push'] }), system('git', 'push')
  const list = /^,\s*(?:\{[^{}[]*?\bargs\s*:\s*)?(?=\[)/.exec(code.slice(first.end));
  if (list) return [first.text, ...codeArgument(code, first.end + list[0].length).list.map(quotedCodeWord)].join(' ');
  const words = [first.text];
  let end = first.end;
  while (code[end] === ',') {
    const next = codeArgument(code, end + 1);
    if (next.text === null || next.end <= end) break;
    words.push(quotedCodeWord(next.text));
    end = next.end;
  }
  return words.join(' ').replace(/>\s*nul\b/gi, '>/dev/null');
}

const quotedCodeWord = word => (word.includes(CODE_VALUE) ? `"${word.replace(/["\\`]/g, '\\$&')}"` : shellQuoted(word));

// One argument of a call: { text } for a text (with CODE_VALUE for what is added to it), { list } for a list of texts, text
// null for anything else; `end` is the place after it.
function codeArgument(code, start) {
  const open = /\s*\[/y;
  open.lastIndex = start;
  if (!open.test(code)) return codeText(code, start);
  const list = [];
  let end = open.lastIndex;
  while (end < code.length && !/^\s*\]/.test(code.slice(end, end + 200))) {
    const item = codeText(code, end);
    list.push(item.text ?? CODE_VALUE);
    end = item.text === null ? endOfValue(code, end) : item.end;
    if (code[end] === ',') end++;
    else break;
  }
  return { text: null, list, end: code.indexOf(']', end) + 1 || code.length };
}

function codeText(code, start) {
  CODE_TEXT_AT.lastIndex = start;
  const match = CODE_TEXT_AT.exec(code);
  if (!match) return { text: null, end: start };
  const [, prefix, ...forms] = match;
  const form = forms.findIndex(text => text !== undefined);
  let text = /r/i.test(prefix) ? forms[form] : forms[form].replace(/\\n/g, '\n').replace(/\\(["'`\\$])/g, '$1');
  if (form === 2) text = text.replace(/\$\{[^{}]*\}/g, CODE_VALUE);
  if (/f/i.test(prefix)) text = text.replace(/\{[^{}]*\}/g, CODE_VALUE);
  const { lastIndex } = CODE_TEXT_AT;
  // 'git ' + args, "git %s" % x
  if (/[+%.]/.test(code[lastIndex] || '')) return { text: code[lastIndex] === '+' ? text + CODE_VALUE : text, end: endOfValue(code, lastIndex) };
  return { text, end: lastIndex };
}

// The place of the , ) or ] that ends a value.
function endOfValue(code, start) {
  let depth = 0;
  for (let at = start; at < code.length; at++) {
    if ('([{'.includes(code[at])) depth++;
    if (depth === 0 && ',)]}'.includes(code[at])) return at;
    if (')]}'.includes(code[at])) depth--;
  }
  return code.length;
}

function checkCommandsInCode(name, args, command, context, depth) {
  if (!runsCode(name) || POWERSHELL_SHELL_WORDS.has(name)) return;
  [interpreterCode(name, args).text, ...codeOnInput(command)].filter(Boolean).flatMap(code => commandTextsInCode(name, code))
    .forEach(text => analyzeScriptText(text, 'posix', context, depth));
}

function checkWrittenScript(command, context, depth, dialect) {
  if (context.writtenScripts.size === 0) return;
  const run = scriptRunBy(command, dialect);
  const text = run && run.file ? context.writtenScripts.get(scriptFileKey(run.file, context)) : undefined;
  if (text === undefined) return;
  if (run.dialect === 'code') {
    command.pipedCode.push(text);
    return;
  }
  analyzeScriptText(text, run.dialect, context, depth);
}

// Checks a script's text for what harms (advise passes), once: a script may run itself.
function analyzeScriptText(text, dialect, context, depth) {
  const seen = `${dialect} ${text}`;
  if (context.scriptsRead.has(seen)) return;
  context.scriptsRead.add(seen);
  collectConfirmation(context);
  const { confirmations } = context;
  context.confirmations = [];
  scriptReadings++;
  withOwnKnownValues(context, () => analyzeText(text, context, depth + 1, dialect));
  scriptReadings--;
  collectConfirmation(context);
  // (a script is full of "$1" and "$file": a doubt about a computed word asks nothing there)
  context.confirmations = [...confirmations, ...context.confirmations.filter(reason => !reason.includes('may need confirmation'))];
}

// echo 'git stash' | bash, printf '...' | sh, '...' | pwsh -Command - : analyse the producer's literal text as the
// shell's script; when the producer's output cannot be read (cat, curl, a variable), block instead.
function checkTextPipedToShell(commands, index, producer, context, depth) {
  if (!producer) return;
  const consumerDialect = readsStdinAsScript(commands[index], context.dialect);
  if (!consumerDialect) return;
  // (the quoted heredocs of a bare cat were checked as the script in the cat's own turn)
  const readOne = (printer, dialect) => (printsOnlyHeredocs(printer) && printer.heredocs.every(heredoc => heredoc.quoted)
    ? '' : producerScriptText(printer, dialect));
  const text = pipedText(commands, producer, context.dialect, readOne);
  if (text !== null) analyzeText(text, context, depth + 1, consumerDialect);
  else advise('a shell runs text piped into it that the hook cannot see', 'run the command directly, not piped into a shell');
}

// bash <(curl ...), source <(cat x), . <(echo ...): a POSIX shell with no -c, -s or script word, and source or . with
// no file word, run what the <( ) right after them prints as their script. Its literal text is checked as that
// script, a tool's shell set-up (source <(mise activate bash)) runs as eval "$(mise activate bash)" does, and any
// other output is refused. The group's commands, from the one after the command to the one `processScriptGroup`
// returns, are read once their own turn has checked them (a heredoc there is checked as script first).
function processScriptGroup(commands, index, dialect) {
  const command = commands[index];
  if (dialect !== 'posix' || !command.afterInputProcess || command.after !== '$(' || index + 1 >= commands.length) return null;
  const group = { start: index + 1, end: groupEndIndex(commands, index + 1) };
  // bash -s < <(...), . /dev/stdin < <(...): the group is what the shell reads on its input
  if (command.inputFromProcess) return readsStdinAsScript(command, dialect) === 'posix' ? group : null;
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, 'posix');
  const name = commandName(words[start] || '');
  const rest = words.slice(start + 1);
  const shellScript = POSIX_SHELLS.has(name) ? posixShellScript(name, rest) : null;
  const runsGroup = shellScript ? !shellScript.commandFlag && !shellScript.readsStdin && shellScript.operand < 0
    : (name === 'source' || name === '.') && rest.length === 0;
  return runsGroup ? group : null;
}

// The check of processScriptGroup's group as the script it is.
function checkProcessScriptGroup(commands, group, context, depth) {
  const firstWords = commands[group.start].words.map(token => token.value);
  if (group.end === group.start && !context.envSetupShadowed && ENV_SETUP_BODY.test(firstWords.join(' '))) return;
  const texts = [];
  for (let at = group.start; at <= group.end; at++) {
    // source <(cat <<'EOF' ... EOF): the heredoc was checked as the script in its command's own turn
    if (printsOnlyHeredocs(commands[at])) continue;
    const text = producerScriptText(commands[at], 'posix');
    if (text === null) advise('a shell runs text from a <( ) the hook cannot see', 'run the command directly');
    texts.push(text);
  }
  analyzeText(texts.join('\n'), context, depth + 1, 'posix');
}

// cat <<'EOF' ... EOF (or cat -): a bare cat that prints only its heredocs.
function printsOnlyHeredocs(command) {
  const words = command.words.map(token => token.value);
  return words[0] === 'cat' && (words.length === 1 || (words.length === 2 && words[1] === '-')) && command.heredocs.length > 0 && command.inputs.length === 0
    && command.hereStrings.length === 0;
}

// The index of the last command of the ( ), $( ) or <( ) group that `first` opens.
function groupEndIndex(commands, first) {
  let depth = 1;
  for (let at = first; at < commands.length; at++) {
    for (const operator of commands[at].afterOperators || []) {
      if (GROUP_OPEN_OPERATORS.has(operator)) depth++;
      if (GROUP_CLOSE_OPERATORS.has(operator)) depth--;
      if (depth === 0) return at;
    }
  }
  return commands.length - 1;
}

// "<text>" | iex: the literal text before the pipe (a string, a here-string, Write-Output/echo text) is what
// Invoke-Expression runs; any other producer (a variable, Get-Content, a download) feeds it text the hook cannot read.
// A tool's PowerShell set-up (mise activate pwsh | Out-String | iex) runs as eval "$(mise activate bash)" does.
function analyzeTextPipedToInvokeExpression(commands, index, producers, context, depth) {
  const producer = producers[index];
  if (!producer) return;
  const name = commandNameOf(commands[index], context.dialect);
  if (!INVOKE_EXPRESSION_COMMANDS.has(name)) return;
  if (pipesPowershellSetup(commands, producers, producer, context)) return;
  const text = pipedText(commands, producer, context.dialect, invokeProducerText);
  if (text === null) stopComputedText(name);
  else analyzeText(text, context, depth + 1, 'powershell');
}

// mise activate pwsh | Out-String | iex, (& fnm env --shell powershell) | iex: the left side of the pipe is one
// command printing a tool's PowerShell set-up (through Out-String or not), from a tool the line does not define itself.
function pipesPowershellSetup(commands, producers, producer, context) {
  const single = side => Boolean(side) && !side.argument && side.start === side.end;
  if (context.envSetupShadowed || !single(producer)) return false;
  let setup = commands[producer.start];
  const outString = setup.words.map(token => token.value);
  if (outString.length === 1 && commandName(outString[0]) === 'out-string') {
    const before = producers[producer.start];
    if (!single(before)) return false;
    setup = commands[before.start];
  }
  if (setup.words.some(token => token.unresolved || token.quoted)) return false;
  const words = setup.words.map(token => token.value);
  const start = commandStart(words, null, 'powershell');
  const printsPowershell = words.slice(start + 1).some(word => POWERSHELL_SHELL_WORDS.has(word.toLowerCase()));
  return printsPowershell && ENV_SETUP_BODY.test(words.slice(start).join(' '));
}

// xargs <command> runs the command with the words it reads from its input: the literal text an echo or printf pipes
// into it is appended to the words (or put in for the -I string); an input the hook cannot read is marked
// (xargsInputUnknown), so a policy word it may supply makes the command ask.
function withXargsInput(command, commands, index, dialect) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  const xargsIndex = words.slice(0, start).findIndex(word => commandName(word) === 'xargs');
  if (xargsIndex < 0 || start >= words.length) return command;
  const readsFile = xargsArgFiles(words.slice(0, start)).length > 0;
  const leftIndex = command.afterOuter ? command.afterOuter.index : index - 1;
  const producer = leftIndex >= 0 && continuesPipeline(command) && !readsFile ? commands[leftIndex] : null;
  const prefix = words.slice(0, start);
  const text = producer ? producerScriptText(xargsSplitsAtNul(prefix) ? withLinesForNul(producer) : producer, dialect) : null;
  const replace = xargsReplaceString(prefix);
  if (text === null) {
    // (withCandidateInput reads the producer again with the candidates of its variables)
    const xargsSource = readsFile ? null : { producer, words: command.words, start, replace };
    return { ...withUnknownXargsInput(command, start, replace), xargsInputUnknown: true, xargsSource };
  }
  const runs = xargsRuns(text, prefix, replace);
  if (runs.length > MAX_XARGS_RUNS) {
    stop(`xargs runs its command more than ${MAX_XARGS_RUNS} times, too many to check`, 'fewer values, or give the command several at once (no -n1, -L1 or -I)');
  }
  const [first, ...others] = runs.map(items => {
    if (replace !== null) {
      return command.words.map((token, position) => (position <= start ? token : { ...token, value: token.value.split(replace).join(items[0]) }));
    }
    return [...command.words, ...items.map(value => ({ type: 'word', value, quoted: false, expansions: [], refs: [], braces: false }))];
  });
  return { ...command, words: first, otherRuns: others.map(runWords => ({ ...command, words: runWords })) };
}

const MAX_XARGS_RUNS = 100;
const xargsSplitsAtNul = prefixWords => prefixWords.some(word => word === '--null' || /^-[^-IiadEenLlPs]*0/.test(word));
// (printf '%s\0': a line break stands for the NUL)
const withLinesForNul = producer => ({ ...producer, words: producer.words.map(token => ({ ...token, value: token.value.replace(/\\0(?![0-7])/g, '\\n') })) });

// The words xargs gives each run of its command: one line with -I, N lines with -L N, N words with -n N, else all of them. It
// splits at blanks outside quotes, with -0 at NULs and with -d at that character.
function xargsRuns(text, prefixWords, replace) {
  const flags = xargsFlags(prefixWords);
  const valueOf = names => flags.find(({ name }) => names.includes(name))?.value;
  const chunks = (items, size) => (items.length === 0 ? [[]]
    : Array.from({ length: Math.ceil(items.length / size) }, (_, at) => items.slice(at * size, (at + 1) * size)));
  const countOf = names => Math.max(1, Number.parseInt(valueOf(names), 10) || 1);
  const unquoted = word => word.replace(/"([^"]*)"|'([^']*)'|\\(.)/g, '$1$2$3');
  const wordsOf = line => (line.match(/(?:"[^"]*"|'[^']*'|\\.|[^\s"'\\])+/g) || []).map(unquoted);
  const delimiter = applyTextEscapes(valueOf(['-d', '--delimiter']) || '');
  const isSplitAtOne = delimiter !== '' || xargsSplitsAtNul(prefixWords);
  const lines = text.trim().split(delimiter || '\n').map(line => (isSplitAtOne ? line : line.trimStart())).filter(Boolean);
  const itemsOf = line => (isSplitAtOne ? [line] : wordsOf(line));
  const LINES = ['-L', '--max-lines', '-l'];
  const WORDS = ['-n', '--max-args'];
  const distinct = runs => [...new Map(runs.map(items => [items.join('\0'), items])).values()];
  if (replace !== null) return lines.length === 0 ? [['']] : distinct(lines.map(line => [isSplitAtOne ? line : unquoted(line)]));
  if (valueOf(LINES) !== undefined) return distinct(chunks(lines, countOf(LINES)).map(part => part.flatMap(itemsOf)));
  const items = lines.flatMap(itemsOf);
  return valueOf(WORDS) === undefined ? [items] : distinct(chunks(items, countOf(WORDS)));
}

// xargs -I{} with an input the hook cannot read: a word that is only the -I string becomes a computed word (sh -c {},
// git {}, node {}), and the string inside a longer word becomes a variable the hook cannot read
// (bash -c 'echo {}' reads as echo "$XARGS_INPUT").
function withUnknownXargsInput(command, start, replace) {
  if (replace === null || replace === '') return command;
  const words = command.words.map((token, position) => {
    if (position <= start || !token.value.includes(replace)) return token;
    if (token.value === replace) return { ...token, value: XARGS_INPUT_WORD, quoted: false, refs: [], unresolved: true };
    return { ...token, value: token.value.split(replace).join('"$XARGS_INPUT"'), refs: [] };
  });
  return { ...command, words };
}

// xargs' own flags among the words before the command it runs, as { name, value }: -I {}, -I{} and -0I {} all give -I with
// {}. A short flag that takes no value here has the value ''.
function xargsFlags(prefixWords) {
  const xargsIndex = prefixWords.findIndex(word => commandName(word) === 'xargs');
  const flags = [];
  for (let index = xargsIndex + 1; xargsIndex >= 0 && (prefixWords[index] || '').startsWith('-'); index++) {
    const [word, letter, long, value] = XARGS_FLAG.exec(prefixWords[index]) || [prefixWords[index]];
    const name = letter ? `-${letter}` : long || word;
    flags.push({ name, value: value || (XARGS_VALUE_FLAGS.includes(name) ? prefixWords[++index] : '') || '' });
  }
  return flags;
}

// The string xargs replaces with each input line: -I X, -IX, -0I X, -i, -iX, --replace[=X]; null without one.
function xargsReplaceString(prefixWords) {
  const flag = xargsFlags(prefixWords).find(({ name }) => ['-I', '-i', '--replace'].includes(name));
  if (!flag) return null;
  return flag.value || (flag.name === '-I' ? null : '{}');
}

// The files xargs reads its words from (-a X, -aX, -0a X, --arg-file X, --arg-file=X) among the words before the command
// it runs; [] without xargs.
function xargsArgFiles(prefixWords) {
  return xargsFlags(prefixWords).filter(({ name }) => name === '-a' || name === '--arg-file').map(({ value }) => value);
}

// The files the wrappers before a command read: those of xargs, and the env file of dotenv or env-cmd.
function filesReadByWrappers(prefixWords) {
  const files = xargsArgFiles(prefixWords);
  const wrapperAt = prefixWords.findIndex(word => WRAPPER_ENV_FILE_FLAGS.has(commandName(word)));
  if (wrapperAt < 0) return files;
  const flags = WRAPPER_ENV_FILE_FLAGS.get(commandName(prefixWords[wrapperAt]));
  const flagWords = prefixWords.slice(wrapperAt + 1);
  flagWords.forEach((word, index) => {
    const flag = flags.find(candidate => word.startsWith(candidate));
    if (flag) files.push(word === flag ? flagWords[index + 1] || '' : word.slice(flag.length).replace(/^=/, ''));
  });
  return files;
}

// A here-string word (@'…'@ or @"…"@, kept whole by the lexer) as the text inside it, so Invoke-Expression's text is
// checked as commands; any other word is returned as it is.
function hereStringBody(word) {
  const match = /^@(['"])[ \t]*\r?\n([\s\S]*?)\r?\n?\1@$/.exec(word);
  return match ? match[2] : word;
}

// A process listing through CIM, WMI or .NET: Get-CimInstance Win32_Process (any filter, by name or command line),
// wmic process, [Diagnostics.Process]::GetProcessesByName('node') or ::GetProcesses().
function listsProcessesByQuery(name, args) {
  if (CIM_QUERY_COMMANDS.has(name) && args.some(arg => PROCESS_CLASS.test(arg))) return true;
  if (name === 'wmic' && args.some(arg => arg.toLowerCase() === 'process')) return true;
  return PROCESS_LIST_CALL.test(name) || args.some(arg => PROCESS_LIST_CALL.test(arg));
}

// pgrep, pidof, ps and tasklist pick processes by name or list them all, and so do the CIM, WMI and .NET listings;
// Get-Process too, unless it picks them by -Id or -InputObject.
function looksUpProcessesByName(name, args, dialect) {
  if (GET_PROCESS_COMMANDS.has(name) || (name === 'ps' && dialect === 'powershell')) return !args.some(takesProcessValue);
  return PROCESS_LOOKUP_COMMANDS.has(name) || listsProcessesByQuery(name, args);
}

function continuesPipeline(command) {
  return command.before === '|' || command.before === '|&';
}

// True when the operators before a command end in a | (line breaks after it do not count) that stands after the last
// ) or } among them: the pipeline goes on after a script block or group (Get-Process | Where-Object { ... } | Stop-Process).
function pipeFollowsLastClose(operators) {
  const lastClose = operators.findLastIndex(operator => GROUP_CLOSE_OPERATORS.has(operator));
  const afterClose = operators.slice(lastClose + 1).filter(operator => operator !== '\n');
  return PIPE_OPERATORS.has(afterClose.at(-1));
}

// True when a command enumerates processes by name: pgrep/pidof and the CIM, WMI and .NET listings always,
// Get-Process/ps (PowerShell) only with a name. A bare ps, tasklist or Get-Process (no name) and a lookup by -Id are
// not by-name lookups (but a bash ps or tasklist filtered by name is: checkStopsByLookup).
function isByNameLookup(name, args, dialect) {
  if (name === 'pgrep' || name === 'pidof') return true;
  if (GET_PROCESS_COMMANDS.has(name) || (name === 'ps' && dialect === 'powershell')) return hasProcessName(args);
  return listsProcessesByQuery(name, args);
}

// A bash ps or tasklist listing (PowerShell's ps is Get-Process), whose lines a filter or a $( ) hands on.
function isProcessListing(name, dialect) {
  return name === 'tasklist' || (name === 'ps' && dialect !== 'powershell');
}

// The words a PowerShell foreach statement loops over: foreach ($p in Get-Process node) gives Get-Process node.
function foreachSourceWords(command, previous, dialect) {
  const words = command.words.map(token => token.value);
  const opensForeach = dialect === 'powershell' && command.before === '(' && previous
    && previous.words.length === 1 && previous.words[0].value.toLowerCase() === 'foreach';
  return opensForeach && (words[1] || '').toLowerCase() === 'in' ? words.slice(2) : null;
}

// True when a word sets the variable `name` ($id = …, $id+=…, Set-Variable id, -OutVariable id, -ov:id) or a word
// right before it assigns ($id followed by =).
function setsVariable(words, index, name) {
  const word = words[index].toLowerCase();
  if (word === name || word.endsWith(`:${name}`)) return true;
  if (new RegExp(`^\\$${name}[-+*/%]?=`).test(word)) return true;
  return word === `$${name}` && /^[-+*/%]?=/.test(words[index + 1] || '');
}

// The loop variables of PowerShell foreach statements over numeric literals only (foreach ($id in 35912, 31240)
// gives id), so a Stop-Process -Id $id inside stops literal PIDs. A variable the line sets anywhere else (another
// foreach, $id = …, Set-Variable id, -OutVariable id) is not one.
function literalPidVariables(commands, dialect) {
  const variables = new Set();
  const headers = new Set();
  const computed = new Set();
  commands.forEach((command, index) => {
    const source = foreachSourceWords(command, commands[index - 1], dialect);
    const variable = /^\$(\w+)$/.exec(command.words[0]?.value || '');
    if (!source || !variable) return;
    headers.add(command);
    // no words after in: a ( ) or $( ) group gives the list
    if (source.length > 0 && source.every(word => word === ',' || NUMERIC_PIDS.test(word))) variables.add(variable[1].toLowerCase());
    else computed.add(variable[1].toLowerCase());
  });
  // another foreach over a lookup reuses the name: it is no literal PID any more
  for (const name of computed) variables.delete(name);
  for (const name of [...variables]) {
    const setElsewhere = commands.some(command => {
      const words = command.words.map(token => token.value);
      const from = headers.has(command) ? 1 : 0;
      return words.some((word, index) => index >= from && setsVariable(words, index, name));
    });
    if (setElsewhere) variables.delete(name);
  }
  return variables;
}

// The variables that hold the PID or process the line itself started: PID=$! and $p = Start-Process x -PassThru, when nothing
// else in the line sets them.
function startedPidVariables(commands, dialect) {
  const started = new Map();
  commands.forEach(command => {
    const words = command.words.map(token => token.value);
    const posixName = dialect === 'posix' && words.length === 1 ? /^(\w+)=\$!$/.exec(words[0])?.[1] : undefined;
    const isStart = START_PROCESS_COMMANDS.has((words[2] || '').toLowerCase()) && words.some(word => psParameterPrefix(word, '-passthru'));
    const powershellName = dialect === 'powershell' && words[1] === '=' && isStart ? /^\$(\w+)$/.exec(words[0])?.[1] : undefined;
    const name = posixName || powershellName;
    if (name) started.set(name, command);
  });
  const isSetElsewhere = (name, own) => commands.some(command => {
    const words = command.words.map(token => token.value);
    if (command === own) return false;
    if (dialect === 'powershell') return words.some((word, index) => setsVariable(words, index, name.toLowerCase()) || new RegExp(`\\$${name}\\s*[-+*/%]?=(?!=)`, 'i').test(word));
    return words.some(word => word === name || new RegExp(`\\b${name}\\+?=`).test(word));
  });
  return new Set([...started].filter(([name, own]) => !isSetElsewhere(name, own)).map(([name]) => name.toLowerCase()));
}

// taskkill's /PID values are not plainly safe: one is no number, or a $( ) or ( ) group gives them
// (taskkill /PID (Get-Process node).Id), unless that group reads a file.
function isUnsafeTaskkill(command, commands, index, args, dialect, filePids) {
  if (command.after === '$(' || command.after === '(') return !command.lastGroup && !readsFileGroup(commands, index, dialect);
  const pids = args.filter((arg, argIndex) => argIndex > 0 && TASKKILL_PID_FLAGS.has(args[argIndex - 1].toLowerCase()));
  return pids.some(pid => !NUMERIC_PIDS.test(pid) && !filePids.has(pid));
}

// True when a Get-Process/Stop-Process argument list names a process: a positional, or -Name/-ProcessName;
// -Id and -InputObject (and their values) do not name one.
function hasProcessName(args) {
  for (let index = 0; index < args.length; index++) {
    const arg = args[index];
    if (!arg.startsWith('-') || arg.length === 1) return true;
    if (namesProcessParameter(arg)) return true;
    if (takesProcessValue(arg)) index++;
  }
  return false;
}

// True when the group the stop command reads ($( ) or ( ) right after it) is a file read (cat/Get-Content of a .pid),
// which is a safe source of PIDs; the group's first command is the next command in the list.
function readsFileGroup(commands, index, dialect) {
  const inner = commands[index + 1];
  return Boolean(inner) && FILE_READ_COMMANDS.has(commandNameOf(inner, dialect));
}

// The $( ) words of a bash stop command, the one its line ends with (`lastGroup`) too: { fromFile: the texts of those that
// read a file, computed: true when another command gives one }.
// (`lookedUpFiles`: a file the line itself wrote a process lookup into holds no recorded PID)
function groupPids(tokens, lastGroup, lookedUpFiles) {
  const isQuotedGroup = ({ quoted, refs = [], value }) => quoted && refs.length === 1 && refs[0].kind === 'substitution' && refs[0].length === value.length;
  const words = [...tokens, lastGroup].filter(token => token && (token.group || isQuotedGroup(token)));
  const readsFile = token => token.refs.filter(ref => ref.kind === 'substitution').every(ref => {
    const commands = splitCommands(lex(ref.body, 'posix').tokens);
    return readsFileGroup(commands, -1, 'posix') && !commands[0].words.some(({ value }) => lookedUpFiles.has(value));
  });
  const fromFile = new Set(words.filter(readsFile).map(token => token.value));
  return { fromFile, computed: fromFile.size < new Set(words.map(token => token.value)).size };
}

// The member ForEach-Object reads or calls on each item, in lower case: % Kill, ForEach-Object -MemberName Kill; '' for none.
function calledMember(name, args) {
  if (!FOREACH_COMMANDS.has(name)) return '';
  const parameterAt = args.findIndex(arg => MEMBER_NAME_PARAMETER.test(arg));
  const member = parameterAt < 0 ? args.find(arg => !arg.startsWith('-'))
    : MEMBER_NAME_PARAMETER.exec(args[parameterAt])[1] || args[parameterAt + 1];
  return (member || '').toLowerCase();
}

// Get-Process node | % Kill, Get-CimInstance Win32_Process | % Terminate
const callsKillMember = (name, args) => ['kill', 'terminate'].includes(calledMember(name, args));

// Invoke-CimMethod -MethodName Terminate (GetOwner and the like only read)
const terminatesByCim = (name, args) => CIM_METHOD_COMMANDS.has(name) && args.some(arg => /^(?:-\w+:)?terminate$/i.test(arg));
// -Query "select * from Win32_Process where Name = 'node.exe'": processes picked by anything but their PID
const CIM_PROCESS_QUERY = /\bwin32_process\b(?!\s+where\s+(?:processid|handle)\s*=\s*['"]?\d+['"]?\s*$)/i;

// The words that call .Kill() or .Terminate(), not the same text in a search or a message
function killMethodWords(command, dialect) {
  const calls = command.words.filter(token => KILL_METHOD.test(token.value));
  const text = calls.length > 0 ? quotedTextTokens(command, dialect) : new Set();
  return calls.filter(token => !text.has(token)).map(token => token.value);
}

// True when a command kills processes with PIDs that are not plainly safe (not only numeric literals or a file read):
// a variable, a .Kill() method, a ForEach-Object Kill, a stop reading a lookup group, or a bare piped stop. The loop
// variable of a foreach over literal PIDs counts as a literal (literalPids).
function isUnsafeKill(command, commands, index, dialect, { literalPids, startedPids, lookedUpFiles }) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, dialect);
  const name = commandName(words[start] || '');
  const args = words.slice(start + 1);
  const killed = killMethodWords(command, dialect);
  if (killed.length > 0) return !killed.every(word => startedPids.has(/^\$(\w+)\.kill\(/i.exec(word)?.[1].toLowerCase()));
  if (callsKillMember(name, args)) return true;
  if (terminatesByCim(name, args)) return true;
  if (name !== 'taskkill' && !STOP_PROCESS_COMMANDS.has(name)) return false;
  const { fromFile, computed } = groupPids(command.words.slice(start + 1), command.lastGroup, lookedUpFiles);
  if (computed) return true;
  if (name === 'taskkill') return isUnsafeTaskkill(command, commands, index, args, dialect, fromFile);
  if (command.after === '$(' || command.after === '(') return !command.lastGroup && !readsFileGroup(commands, index, dialect);
  const targets = stopTargets(args, name !== 'kill' || dialect === 'powershell');
  const isLiteral = target => NUMERIC_PIDS.test(target) || fromFile.has(target)
    || (target.startsWith('$') && literalPids.has(target.slice(1).toLowerCase()))
    || target === '$!' || startedPids.has(/^\$\{?(\w+)\}?(?:\.id)?$/i.exec(target)?.[1].toLowerCase());
  return targets.length === 0 || targets.some(target => !isLiteral(target));
}

// The number of open PowerShell @{ } hashtables after a command's words: a word that starts with @{ opens one, and
// its braces and the later unquoted words with braces balance it (the tokenizer keeps @{ and a } after a block as words).
function hashtableDepthAfter(tokens, depth, dialect) {
  if (dialect !== 'powershell') return 0;
  let open = depth;
  // a word that starts with @{ counts although it holds a quoted value (@{n='x'): its braces are the hashtable's
  tokens.filter(token => !token.quoted || token.value.startsWith('@{')).forEach(token => {
    if (open === 0 && !token.value.startsWith('@{')) return;
    const opens = token.value.split('{').length - 1;
    const closes = token.value.split('}').length - 1;
    open = Math.max(0, open + opens - closes);
  });
  return open;
}

// A PowerShell list method that runs a script block for each item, as ForEach-Object and Where-Object do.
const ITEM_METHOD = /\.(?:foreach|where)\(?$/i;
const WHERE_METHOD = /^\.where(?:[({]|$)/i;
// A member or an item read from what a ) or } right before it closes: ( ... ).Id, ( ... )[0]
const MEMBER_START = /^(?:\.[a-z_]|\[)/i;

// What a filter of a process listing picks by name.
const PROCESS_NAME_MEMBER = /(?:^|[.\s])(?:name|processname|path|commandline|mainwindowtitle|executablepath)\b/i;
const picksByName = commands => commands.some(command => command.words.some(({ value }) => PROCESS_NAME_MEMBER.test(value)));
// Where-Object Id -eq 1234, Where-Object { $_.ProcessId -in 1234,5678 }: a filter whose only test is literal PIDs.
const LITERAL_ID_TEST = /^(?:-property\s+|\$(?:_|psitem)\.)?(?:id|processid)\s+-(?:eq|in)\s+@?\(?\d+(?:\s*,\s*\d+)*\)?$/i;

function picksByLiteralId(command, name, args) {
  if (!WHERE_COMMANDS.has(name)) return false;
  const block = blockAfter(command);
  if (!block) return LITERAL_ID_TEST.test(args.join(' '));
  return args.length === 0 && block.commands.length === 1 && LITERAL_ID_TEST.test(block.commands[0].words.map(({ value }) => value).join(' '));
}

const usesVariable = (value, name) => new RegExp(`\\$${name}(?!\\w)`, 'i').test(value);

// The PowerShell variables that hold processes picked by name, followed over the commands of checkStopsByLookup:
// $p = Get-Process | ? { $_.Name -eq 'node' }, foreach ($p in Get-Process) { if ($p.Name ...) }, and $_ in the block of a
// Get-Process | ForEach-Object. Unlike $p = Get-Process node, only a stop that takes the variable itself counts: the list
// is often only shown, beside a process the line started and stops.
function processVariables(commands, dialect) {
  const names = new Set();
  let assigned = null;
  const uses = word => [...names].some(name => usesVariable(word, name) && !NO_PATH_MEMBER.test(word.slice(name.length + 1)));
  return {
    uses,
    // the statement's variable, and those that take a followed one's items: foreach ($x in $p), $ids = $p.Id
    startStatement(command) {
      const target = dialect === 'powershell' ? /^\$(\w+)$/.exec(command.words[0]?.value || '') : null;
      assigned = target && ['=', 'in'].includes(command.words[1]?.value.toLowerCase()) ? target[1].toLowerCase() : null;
      if (assigned && command.words.slice(2).some(({ value }) => uses(value))) names.add(assigned);
    },
    pickedByFilter(command) {
      const block = blockAfter(command);
      if (assigned && picksByName([command, ...(block ? block.commands : [])])) names.add(assigned);
    },
    // (`item`: the loop's variable, without its $)
    loopsOver(item, body) {
      const picks = body.some(({ words }) => words.some(({ value }) => usesVariable(value, item) && PROCESS_NAME_MEMBER.test(value)));
      if (picks) names.add(item.toLowerCase());
    },
    leaveBlock: () => names.delete('_'),
  };
}

// A kill fed by a process lookup stops processes by name. Two shapes block:
// a pipeline lookup reaching a stop (pgrep node | xargs kill, Get-Process node | Stop-Process, also inside the script
// block of a ForEach-Object or Where-Object it reaches), and a by-name lookup co-occurring with an unsafe kill
// (kill $(pgrep node), $p = Get-Process node; $p.Kill(), pids=$(pgrep node); kill $pids, foreach ($p in Get-Process
// node) { $p.Kill() }). A bash ps or tasklist counts as by name once a filter picks its lines (ps -W | grep node) or a
// $( ) hands them on. A kill whose PIDs are literals or a file read, and a bare listing without a name, do not count.
function checkStopsByLookup(commands, dialect) {
  let pipelineLooksUp = false;
  // how many PowerShell @{ } hashtables are open: the ; inside one (Select-Object @{ n='x'; e={ $_.Id } }) separates
  // its keys, not statements, so it does not end the pipeline
  let hashtableDepth = 0;
  // one entry per open ( { or $( : what pipelineLooksUp was before it, and whether it is the script block of a
  // ForEach-Object/Where-Object (its pipeline is the one before it)
  const openGroups = [];
  // a script block leaves the pipeline as it was before it; a group that feeds a pipe is one link of it
  const closeGroup = group => {
    pipelineLooksUp = group.isItemBlock ? group.lookedUp : group.lookedUp || pipelineLooksUp;
  };
  // a process listing filtered by a Where-Object-like command in the pipeline being read
  let filteredPipeline = false;
  // the ( ) closed last holds the value of an assignment: $p = (Get-Process).Where({ ... })
  let closedValueGroup = false;
  let byNameLookup = false;
  let byNameBefore = false;
  // the same of a (Get-Process).Where({ ... }) in the statement being read: not when only its .Count is taken
  let whereLookup = false;
  let unsafeKill = false;
  // a lookup by port read so far, and how deep the groups were at a stop that takes its PID from one (kill $(lsof ...))
  let portLookup = false;
  let killGroupDepth = Infinity;
  let previous = null;
  let previousName = null;
  const lookedUpFiles = new Set();
  const safePids = { literalPids: literalPidVariables(commands, dialect), startedPids: startedPidVariables(commands, dialect), lookedUpFiles };
  const picked = processVariables(commands, dialect);
  commands.forEach((command, index) => {
    const allWords = command.words.map(token => token.value);
    const words = foreachSourceWords(command, previous, dialect) || allWords;
    const start = commandStart(words, null, dialect);
    const name = commandName(words[start] || '');
    const args = words.slice(start + 1);
    const operators = command.beforeOperators || [];
    const opensItemBlock = operators[0] === '{' && (FOREACH_COMMANDS.has(previousName) || PROCESS_FILTER_COMMANDS.has(previousName)
      || ITEM_METHOD.test(previous?.words.at(-1)?.value || ''));
    // (Get-Process).Where({ ... }, 'First').ForEach({ ... }) hands the items on as | Where-Object | ForEach-Object does:
    // a member or an item of what the ) or } before it closes, and the arguments after a method's script block
    const readsMember = dialect === 'powershell' && GROUP_CLOSE_OPERATORS.has(operators.at(-1)) && MEMBER_START.test(allWords[0] || '');
    const callsKillMethod = killMethodWords(command, dialect).length > 0 || (readsMember && KILL_MEMBER.test(allWords[0]));
    const endsMethodCall = dialect === 'powershell' && operators.at(-1) === '}' && (allWords[0] || '').startsWith(',');
    const pipelineGoesOn = pipeFollowsLastClose(operators) || readsMember || endsMethodCall;
    const insideHashtable = hashtableDepth > 0;
    hashtableDepth = hashtableDepthAfter(command.words, hashtableDepth, dialect);
    operators.forEach((operator, operatorIndex) => {
      // Get-Process; (Get-Process -Id 1234).Kill(): the ( opens in a new statement
      const startsStatement = [';', '\n', '&&', '||'].includes(operator) && (operatorIndex === 0 || GROUP_CLOSE_OPERATORS.has(operators[operatorIndex - 1]));
      if (startsStatement && !insideHashtable) {
        pipelineLooksUp = false;
        filteredPipeline = false;
      }
      if (GROUP_OPEN_OPERATORS.has(operator)) {
        const isItemBlock = opensItemBlock && operatorIndex === 0;
        const isValue = operatorIndex === 0 && (previous?.words.at(-1)?.value || '').endsWith('=');
        openGroups.push({ operator, lookedUp: pipelineLooksUp, isItemBlock, isValue });
        if (!isItemBlock) pipelineLooksUp = false;
        return;
      }
      // a close that does not match the group on top is one the tokenizer split out of a word (@(1).Count): ignored
      const top = openGroups.at(-1);
      if (!GROUP_CLOSE_OPERATORS.has(operator) || !top || (operator === '}') !== (top.operator === '{')) return;
      closedValueGroup = top.isValue;
      if (top.isItemBlock) picked.leaveBlock();
      closeGroup(openGroups.pop());
    });
    if (dialect === 'powershell' && opensItemBlock && pipelineLooksUp) picked.loopsOver('_', blockAfter(previous)?.commands || []);
    if (!pipelineGoesOn && !insideHashtable && !(opensItemBlock && operators.length === 1)) {
      pipelineLooksUp = false;
      filteredPipeline = false;
      byNameLookup = byNameLookup || whereLookup;
      whereLookup = false;
      picked.startStatement(command);
    }
    if (readsMember && NO_PATH_MEMBER.test(allWords[0])) whereLookup = false;
    const insideListGroup = openGroups.some(group => group.operator !== '{');
    if (readsMember && pipelineLooksUp && WHERE_METHOD.test(allWords[0])) {
      filteredPipeline = true;
      // the filtered listing is handed on: foreach ($p in (Get-Process).Where({ ... })), $p = (Get-Process).Where({ ... })
      if (insideListGroup || closedValueGroup) whereLookup = true;
    }
    // what the listing right before it found is only the processes with those PIDs
    if (pipelineLooksUp && continuesPipeline(command) && picksByLiteralId(command, name, args)) {
      pipelineLooksUp = false;
      byNameLookup = byNameBefore;
    }
    byNameBefore = byNameLookup;
    const stops = STOP_PROCESS_COMMANDS.has(name) || name === 'taskkill' || terminatesByCim(name, args) || callsKillMethod
      || callsKillMember(name, args);
    if ((pipelineLooksUp || filteredPipeline || allWords.some(picked.uses)) && stops) stopByNameBlocked();
    const filtersListing = continuesPipeline(command) && PROCESS_FILTER_COMMANDS.has(name)
      && isProcessListing(previousName, dialect);
    // PowerShell: Get-Process | Where-Object { ... } filters the listing by a property, which is how Stop-Process -Id
    // (Get-Process | Where-Object { $_.Name -eq 'node' }).Id picks its PIDs. The filtered listing is handed on from a ( ),
    // $( ) or @( ) that is open (( ).Id, $ids = ( ... )); one filtered in a statement of its own only reaches a stop
    // that the same pipeline goes on to
    const filtersProcesses = dialect === 'powershell' && pipelineLooksUp && continuesPipeline(command) && PROCESS_FILTER_COMMANDS.has(name);
    const filtersLookup = filtersProcesses && insideListGroup;
    if (filtersProcesses && !insideListGroup) {
      filteredPipeline = true;
      picked.pickedByFilter(command);
    }
    const handsOn = command.before === '$(' || (dialect === 'powershell' && (command.before === '(' || command.before === '@('));
    const listingHandedOn = isProcessListing(name, dialect) && handsOn;
    if (looksUpProcessesByName(name, args, dialect)) {
      pipelineLooksUp = true;
      if (words !== allWords) picked.loopsOver(allWords[0].slice(1), commands.slice(index + 1));
    } else if (picked.uses(allWords[0] || '')) pipelineLooksUp = true;
    if (isByNameLookup(name, args, dialect) || filtersListing || filtersLookup || listingHandedOn) byNameLookup = true;
    if (pipelineLooksUp) [...command.redirectTargets, ...(/^tee/.test(name) ? args : [])].forEach(file => lookedUpFiles.add(file));
    const isUnsafe = isUnsafeKill(command, commands, index, dialect, safePids);
    if (isUnsafe) unsafeKill = true;
    const looksUpPort = PORT_LOOKUP_COMMANDS.has(name);
    if (openGroups.length <= killGroupDepth) killGroupDepth = Infinity;
    if ((portLookup && (isUnsafe || (stops && continuesPipeline(command)))) || (looksUpPort && killGroupDepth < Infinity)) stopByPortBlocked();
    portLookup = portLookup || looksUpPort;
    if (isUnsafe && ['$(', '('].includes(command.after)) killGroupDepth = openGroups.length;
    for (const inner of commandsInArguments(command, dialect)) {
      const innerWords = inner.words.map(token => token.value);
      const innerStart = commandStart(innerWords, null, dialect);
      if (isByNameLookup(commandName(innerWords[innerStart] || ''), innerWords.slice(innerStart + 1), dialect)) byNameLookup = true;
      if (isUnsafe && PORT_LOOKUP_COMMANDS.has(commandName(innerWords[innerStart] || ''))) stopByPortBlocked();
      if (isUnsafeKill(inner, commands, index, dialect, safePids)) unsafeKill = true;
    }
    // a } the tokenizer left as a word (after @(1).Count) still closes the script block; a quoted '}' is text, and a
    // } that closes a hashtable is not a block's
    const lastToken = command.words.at(-1);
    if (lastToken && !lastToken.quoted && lastToken.value === '}' && !insideHashtable && openGroups.at(-1)?.operator === '{') closeGroup(openGroups.pop());
    previous = command;
    previousName = name;
  });
  if ((byNameLookup || whereLookup) && unsafeKill) stopByNameBlocked();
}

// shopt -s extglob, bash -O extglob: .@(env|x) names .env as .{env,x} does (a pattern, so a name that is not there counts too)
const EXTENDED_GLOBS = /\bextglob\b/;
const EXTENDED_GROUP = /[@?*+]\(([\w.*?|-]*)\)/g;

// PowerShell's and cmd's cd.. and cd\ (also cmd's cd..\x) are cd and its target in one word: the command with the two as
// words of their own.
function withSpacedCd(command, dialect) {
  const glued = dialect === 'posix' ? null : /^(cd|chdir)((?:\.\.|\\|\/).*)$/i.exec(command.words[0]?.value || '');
  if (!glued) return command;
  const [first, ...rest] = command.words;
  return { ...command, words: [{ ...first, value: glued[1] }, { ...first, value: glued[2] }, ...rest] };
}

// Directory after the command: a path for `cd <dir>`, null when it is unknown, undefined when nothing changes.
// Only a plain `cd <dir>` is followed: any word before it (if, {, !, builtin, VAR=x, a wrapper) makes it unknown,
// and so does a shell function defined in the command line, or a relative target when it mentions CDPATH.
function directoryAfter(command, context) {
  const words = command.words.map(token => token.value);
  const start = commandStart(words, null, context.dialect);
  const name = commandName(words[start] || '');
  if (UNKNOWN_DIRECTORY_COMMANDS.has(name)) return null;
  if (name !== 'cd') return undefined;
  if (start > 0 || context.definesFunction) return null;
  // (cmd's cd /d changes the drive too)
  const target = words.slice(start + 1).find(arg => !arg.startsWith('-') && !(context.dialect === 'cmd' && /^\/d$/i.test(arg)));
  if (!target) return null;
  const normalized = lib.normalizeSlashes(target);
  if (/^([a-z]:|\/|~|\$|%)/i.test(normalized)) return normalized;
  const cwd = context.cwd;
  if (!cwd || mentionsCdPath(context.raw)) return null;
  return folderBelow(cwd, normalized);
}

// The tokens of a text without those of quotedTextTokens.
function withoutQuotedText(tokens, dialect) {
  const text = new Set(splitCommands(tokens, dialect).flatMap(command => [...quotedTextTokens(command, dialect)]));
  return tokens.filter(token => !text.has(token));
}

// `dialect`: posix, powershell or cmd. `inputsRunAsScript`: every heredoc and here-string in the text is executed
// (text that eval runs).
function analyzeText(text, context, depth, dialect, inputsRunAsScript = false) {
  // fail closed: text nested deeper than this is never checked, so it may not run
  if (depth > MAX_NESTING) stop(`the command nests more than ${MAX_NESTING} levels deep to check`, 'run the inner command directly');
  if (dialect === 'posix' && EXTENDED_GLOBS.test(context.raw)) text = text.replace(EXTENDED_GROUP, (group, names) => `{${names.replaceAll('|', ',')},}`);
  // –Recurse and –Command are real parameters, and git<no-break space>push is two words
  if (dialect === 'powershell') text = text.replace(POWERSHELL_DASH, '-').replace(POWERSHELL_UNICODE_SPACE, ' ');
  const startDialect = context.dialect;
  const startDepth = context.depth;
  const startNamesUse = context.namesUse;
  const startText = context.text;
  context.dialect = dialect;
  context.depth = depth;
  context.text = text;
  const { tokens, masked, aligned, substitutions } = lex(text, dialect);
  // stays set for the rest of the command line, nested shells included
  if (FUNCTION_DEFINITION.test(masked)) context.definesFunction = true;
  if (dialect === 'powershell') {
    // each joins the line's list: (gi x).Delete(); & (gcm git) push names both
    for (const reason of [dotNetDeleteReason(masked, text, aligned), lastingEnvironmentReason(text, aligned)]) {
      collectConfirmation(context);
      context.confirmation = reason;
    }
    collectConfirmation(context);
    checkComputedCalls(text, aligned, context);
    checkPowershellSecretReads(text, context);
  }
  for (const check of ANYWHERE_RULES) {
    if (context.monitored && check.monitorAllowed) continue;
    if (check.pattern.test(masked)) advise(check.rule, check.use);
  }
  // tested on the word values with quotes removed, so core.hooks'P'ath and "ali"as.r are read as the real keys
  const setsGitConfig = words => GIT_CONFIG_ENVIRONMENT.test(words.map(token => token.value || '').join(' '));
  if (setsGitConfig(tokens) && setsGitConfig(withoutQuotedText(tokens, dialect))) {
    stop('GIT_CONFIG_* variables would set core.hooksPath, an alias or clean.requireForce', 'run the git command itself');
  }
  // only an assignment word (GIT_CONFIG_GLOBAL=x, PowerShell $env:GIT_CONFIG_GLOBAL), not the same text inside a
  // commit message or a search pattern
  // that a git command after it would read (git log -S "GIT_CONFIG_GLOBAL=" has the text after git)
  // (git as a word of any later token, so a nested bash -c 'git …', eval or iex text counts too)
  const setsConfigFile = tokens.some((token, index) => GIT_CONFIG_FILE_ENV.test(token.value || '')
    && tokens.slice(index + 1).some(later => /(^|[^\w.-])git(\.exe)?([^\w.-]|$)/i.test(later.value || '')));
  if (setsConfigFile) {
    stop('GIT_CONFIG, GIT_CONFIG_GLOBAL or GIT_CONFIG_SYSTEM points git at a config file the hook cannot see',
      'run the git command itself');
  }
  // each quoted "$( )" and `...` is checked once, right before the command that holds it, so it sees the values, the
  // folder and the variables the line has set by then
  const uncheckedBodies = new Set(substitutions);
  const checkBodies = bodies => bodies.filter(substitution => uncheckedBodies.delete(substitution))
    .forEach(substitution => analyzeSubstitution(substitution, context, depth, dialect));
  // A relative redirect is judged against the directory of a `cd <dir> &&` before it. Any other way of reaching
  // the redirect (||, ;, |, &, newline, subshell, $( ), a failed cd or another directory command leaves it unknown.
  const startCwd = context.cwd;
  const { settledFolder: startSettledFolder, stopsOnError: startStopsOnError } = context;
  if (depth > 0) context.stopsOnError = false;
  const commands = splitCommands(tokens, dialect);
  checkStopsByLookup(commands, dialect);
  const producers = pipeProducers(commands, dialect);
  const line = { commands, producers };
  const feedsShellAt = computeFeedsShell(commands, dialect, producers);
  let followedCd = false;
  // eval $( ... ), source <( ... ): from there on, heredocs are the script's source
  let insideScriptGroup = false;
  // what the text sets is one block: a statement that may not run may have run it (eval)
  const outerBlocks = context.candidateBlocks;
  context.candidateBlocks = [];
  enterCandidateBlock(context, 'text');
  // bash <( ... ): the <( ) groups whose output a shell runs, checked when their last command has been
  const scriptGroups = [];
  // a posix ( ) subshell's TEMP=x or export ends with it: the variables as they were before each open (
  const subshellProfileVariables = [];
  const subshellGitFolders = [];
  const startGitFolders = context.gitFolders;
  collectConfirmation(context);
  commands.forEach((unexpanded, index) => {
    stopWhenOutOfTime();
    followCandidateBlocks(unexpanded, context, dialect);
    const namesUse = namesUseOf(unexpanded, context);
    context.namesUse = namesUse;
    // the words as the shell runs them, as far as the hook can read them; later checks of the line see them too
    const command = withXargsInput(withSpacedCd(expandCommandWords(unexpanded, context, dialect), dialect), commands, index, dialect);
    commands[index] = command;
    command.pipedCode = pipedInterpreterCode(commands, index, producers[index], context, dialect);
    checkWrittenScript(command, context, depth, dialect);
    bindFedNames(command, line, index, context);
    command.inputs = command.inputs.map((written, slot) => resolvedRedirectTarget(command.inputTokens[slot], written, context));
    if (command.before !== '&&' && followedCd) {
      context.cwd = null;
      followedCd = false;
    }
    for (let open = 0; dialect === 'posix' && open < command.opensBefore; open++) {
      subshellProfileVariables.push(new Set(context.profileVariables));
      subshellGitFolders.push(context.gitFolders);
    }
    checkBodies(command.bodies);
    const runsAsScript = inputsRunAsScript || insideScriptGroup ? 'posix' : feedsShellAt[index];
    // eval text of a statement that may not run sets nothing for sure either
    const outerUncertain = context.uncertainRun;
    context.uncertainRun = mayNotSetVariables(command, context);
    analyzeCommand(command, runsAsScript, context, depth);
    context.uncertainRun = outerUncertain;
    context.namesUse = namesUse;
    checkCandidateReadings(command, context, line, index);
    checkListedCheckout(command, line, index, context);
    checkReversedDiff(command, line, index, context);
    // (Copy-Item (Join-Path $PWD $f) "$HOME\x\$f": the words after a ( ) are not among the command's own;
    // xargs ${CAT:-cat -n}: its input goes to the words the expansion gives)
    const written = command.xargsSource ? { ...command, words: command.xargsSource.words } : command;
    const reading = { posix: withExpansionWords, powershell: withWordsAfterGroups }[dialect];
    const whole = reading ? reading(written, context) : written;
    if (whole !== written) checkCandidateReadings(withXargsInput(whole, commands, index, dialect), context, line, index);
    recordKnownValues(command, context, dialect);
    recordCandidates(command, context, dialect, line, index);
    recordStatementAssignments(command, context);
    recordSettledFolder(command, unexpanded, context);
    recordListingDoubt(command, context);
    recordDirectoryChange(command, context);
    recordCopiedFiles(command, context);
    recordWrittenScript(line, index, context, dialect);
    for (let close = 0; dialect === 'posix' && close < command.closesAfter && subshellProfileVariables.length > 0; close++) {
      context.profileVariables = subshellProfileVariables.pop();
      context.gitFolders = subshellGitFolders.pop();
    }
    analyzeTextPipedToInvokeExpression(commands, index, producers, context, depth);
    checkTextPipedToShell(commands, index, producers[index], context, depth);
    const scriptGroup = processScriptGroup(commands, index, dialect);
    if (scriptGroup) scriptGroups.push(scriptGroup);
    scriptGroups.filter(group => group.end === index).forEach(group => checkProcessScriptGroup(commands, group, context, depth));
    collectConfirmation(context);
    if ((isScriptRunner(command, dialect) && command.after === '$(') || scriptGroup) insideScriptGroup = true;
    const changed = directoryAfter(command, context);
    if (changed === undefined) return;
    followedCd = changed !== null && CD_FOLLOWABLE_BEFORE.has(command.before) && command.after === '&&';
    context.cwd = followedCd ? changed : null;
  });
  // (one that stands in no command's words)
  checkBodies(substitutions);
  while (context.candidateBlocks.length > 0) leaveCandidateBlock(context);
  context.candidateBlocks = outerBlocks;
  if (dialect === 'cmd') cmdForTexts(text).forEach(inner => analyzeText(inner, context, depth + 1, 'cmd'));
  // a cd inside the text moves the folder its own .NET reads name their file from
  if (dialect === 'powershell') checkPowershellSecretReads(text, { ...context, cwd: null });
  context.cwd = startCwd;
  // (a cd in the text of eval or a block moves this shell too)
  if (context.settledFolder !== startSettledFolder) context.settledFolder = null;
  context.stopsOnError = startStopsOnError;
  context.gitFolders = startGitFolders;
  context.dialect = startDialect;
  context.depth = startDepth;
  context.namesUse = startNamesUse;
  context.text = startText;
}

// What cmd's for reads and runs, as commands of their own: for /f %i in (.env) and, with usebackq, (".env") read the file, ('git
// push') and, with usebackq, (`git push`) run the command, ("text") is a text; a plain for gives its body each name in turn.
const CMD_FOR = /\bfor\s+(?:\/([a-z])\s+)?(?:("[^"]*")\s+)?%%?(\w)\s+in\s*\(/gi;

function cmdForTexts(text) {
  return [...text.matchAll(CMD_FOR)].flatMap(({ index, 0: header, 1: flag, 2: options, 3: variable }) => {
    const start = index + header.length;
    const listed = /^(?:"[^"]*"|'[^']*'|`[^`]*`|[^)"'`])*/.exec(text.slice(start))[0];
    const list = listed.trim();
    if (/^f$/i.test(flag || '')) return cmdForInputs(list, /usebackq/i.test(options || ''));
    const body = /^\)\s*do\s+([\s\S]*)$/i.exec(text.slice(start + listed.length))?.[1];
    if (!body || /^l$/i.test(flag || '')) return [];
    const names = [...new Set(list.match(/"[^"]*"|[^\s,;"]+/g) || [])];
    if (names.length > MAX_LOOP_VALUES) stopTooManyLoopValues('cmd for');
    const use = new RegExp(`%%?(?:~[a-z]*)?${variable}`, 'g');
    return names.map(name => body.replace(use, () => name));
  });
}

function cmdForInputs(list, usesBackquotes) {
  const [commandQuote, textQuote] = usesBackquotes ? ['`', "'"] : ["'", '"'];
  if (list.startsWith(commandQuote)) return [list.slice(1, list.endsWith(commandQuote) && list.length > 1 ? -1 : undefined)];
  return list.startsWith(textQuote) ? [] : (list.match(/"[^"]*"|[^\s,;"]+/g) || []).map(file => `type ${file}`);
}

// The text of a quoted "$( )" or `...`: it runs in a subshell, so what it sets ends there, and its output is handed on
// to a command of the texts around it (checkSecretNamesHandedOn); that of a script block in an argument (`isBlock`) is
// not. What the command before it leaves for the one that holds it (names fed into a pipe, a path being joined) stays,
// and its own ask joins the line's list.
function analyzeSubstitution(substitution, context, depth, dialect) {
  const { body, isBlock } = substitution;
  const { outputHandedOn, concatenation, guardNamesFed, guardItemsInBlock, printedGuard } = context;
  const textsAround = isBlock ? outputHandedOn : `${outputHandedOn || ''}\n${context.text}`;
  Object.assign(context, { outputHandedOn: textsAround, concatenation: null, guardNamesFed: false, guardItemsInBlock: null, printedGuard: null });
  try {
    withOwnKnownValues(context, () => analyzeText(body, context, depth + 1, dialect));
    if (context.printedGuard) context.guardPrinters.set(substitution, context.printedGuard);
  } finally {
    Object.assign(context, { outputHandedOn, concatenation, guardNamesFed, guardItemsInBlock, printedGuard });
  }
  collectConfirmation(context);
}

// Moves the ask found so far into the line's list, so the next command's ask is found too: git push && rm -rf x
// names both, and the user who confirms knows every part that needs it.
function collectConfirmation(context) {
  if (!context.confirmation) return;
  if (!context.confirmations.includes(context.confirmation)) context.confirmations.push(context.confirmation);
  context.confirmation = null;
}

// client.json guardSwitches: a project's settings file wins over the user's, so a command line that names one and
// turns a switch on in its text (echo '{"<switch>": true}' > <folder>/settings.local.json) would switch every hook off.
function checkGuardSwitches(command) {
  const pattern = foreign.guardSwitchPattern();
  if (!pattern || !foreign.namesSwitchSettingsFile(command) || !pattern.test(command)) return;
  stop(`the command turns on ${lib.client.guardSwitches.join(' or ')} in a settings file, which switches every hook off`, 'ask me');
}

// The shell the command is written for: client.json shellDialect, where 'tool-name' means PowerShell for the
// PowerShell tool and a POSIX shell (Git Bash) for any other.
function inputDialect(toolName) {
  if (lib.client.shellDialect === 'powershell' || lib.client.shellDialect === 'posix') return lib.client.shellDialect;
  return toolName === 'PowerShell' ? 'powershell' : 'posix';
}

// A helper's call names it (agent_id and agent_type, only in a call of a helper); the main session's push stays its own.
function checkReleaseHelper(input, confirmations) {
  const helper = lib.field(input, 'agent_type');
  if (!lib.field(input, 'agent_id') || typeof helper !== 'string' || helper === RELEASE_HELPER) return;
  const release = confirmations.find(confirmation => RELEASE_ACTION.test(confirmation));
  if (release) stop(`${release} by the helper ${helper}: only the ${RELEASE_HELPER} pushes, publishes or deploys`, 'end with a REQUEST line for the releaser');
}

// Bypass: no output; plan mode: refused until the plan is approved; any other mode: a confirmation dialog.
function confirmationDecision(confirmation, mode) {
  if (mode === MODE_WITHOUT_CONFIRMATIONS) return null;
  if (mode === READ_ONLY_MODE) {
    return {
      permissionDecision: 'deny',
      permissionDecisionReason: `plan mode is read-only: ${confirmation} runs after the plan is approved`,
    };
  }
  return {
    permissionDecision: 'ask',
    permissionDecisionReason: `${confirmation} needs your confirmation (skipped in Bypass permissions mode)`,
  };
}

// The quick sweep (hooks/cc/quick-sweep.js): at most every few minutes this shell call starts a detached orphans-only
// sweep. Deciding costs one file create or stat in this process, so no second hook process runs per shell call
// (audit3 Z1-01, L4-03). A failure here must never refuse or delay the call.
function startQuickSweep() {
  try {
    require('./quick-sweep').startOrphansRunIfDue();
  } catch {
    // the next shell call after the interval tries again
  }
}

lib.main(HOOK, input => {
  if (lib.client.quickSweepInPreBash === true) startQuickSweep();
  const command = lib.field(lib.field(input, 'tool_input'), 'command');
  if (typeof command !== 'string' || command.trim() === '') return;
  if (Buffer.byteLength(command, 'utf8') > MAX_COMMAND_BYTES) {
    // a command this large is nearly always inline text or a heredoc, which the edit tool writes in one call
    lib.block(HOOK, `the command is over ${MAX_COMMAND_BYTES / 1024} KB, too large to check before the hook times out`,
      `${TOOL_NAMES.edit} tool for large text, else split it into smaller commands`);
  }
  if (bracketDepth(command) > MAX_BRACKET_DEPTH) {
    lib.block(HOOK, `the command nests brackets more than ${MAX_BRACKET_DEPTH} deep, too deep to check before the hook times out`,
      'split it into smaller commands');
  }
  // Claude Code's Monitor runs its command detached and kills it at its timeout_ms (at most 30 minutes): a wait loop
  // or a followed log there is its purpose, an event stream, not a poll that holds the call
  const monitored = lib.field(input, 'tool_name') === MONITOR_TOOL;
  const runsInBackground = lib.field(lib.field(input, 'tool_input'), 'run_in_background') === true || monitored;
  const dialect = inputDialect(lib.field(input, 'tool_name'));
  // the data in the text (a heredoc written to a file, a commit message) is no wait; read only when a wait word is in it
  const waitText = WAIT_WORD.test(command) ? waitScanText(command, dialect) : command;
  checkWaitLoop(waitText, runsInBackground, monitored);
  checkLongSleep(waitText, runsInBackground);
  checkGuardSwitches(command);
  const cwd = lib.field(input, 'cwd');
  const startDirectory = typeof cwd === 'string' ? cwd : process.cwd();
  // profileVariables: TEMP and TMP once a statement has set them to the browser-profiles folder; gitHooksSwitches: the
  // hook switches (GIT_HOOKS_SWITCH) set so far; gitIndexFile: see recordGitVariables
  // pathDirectories: every folder the command line may be in (the start folder and each cd target), for
  // checkForeignRoots
  // candidates: every literal text a variable may hold by now, for the checks that refuse by path (see candidateTexts);
  // candidateBlocks: the open blocks of the text being read; candidateDirectories: the folders a cd reaches with them
  // commandTexts: the texts of noteCommandTexts
  // gitFolders: see recordGitFolder; copiedFiles: see recordCopiedFiles; unstagedPaths: tests for the files of recordUnstagedPaths
  // namesUse: what the command being read does with file names (namesUseOf); blockItem: the names $_ of the next script
  // block may be (bindFedNames); passesNames: the command being checked only passes on the names among its words
  // inSubmodules: the command being checked is one of git submodule foreach (analyzeGitInnerCommands)
  // confirmations: the asks of the commands checked so far (collectConfirmation), confirmation the current one's
  const context = { raw: command, cwd: startDirectory, inputCwd: startDirectory, confirmation: null, confirmations: [],
    settledFolder: startDirectory, stopsOnError: false, listingUnsure: false, runsPlainly: false, madeFolders: new Set(), removedPaths: [], afterMkdir: null,
    definesFunction: false, runsInBackground, monitored, sleepSeconds: 0,
    dialect: null, depth: 0, profileVariables: new Set(), gitHooksSwitches: new Set(), gitIndexFile: null, knownValues: new Map(), uncertainRun: false,
    inUnknownFolder: false, shellAliases: new Map(), candidates: new LayeredValues(new Map()), candidateBlocks: [], candidateDirectories: [],
    namesUse: null, blockItem: null, passesNames: false, inSubmodules: false, commandTexts: new Set(), unstagedPaths: [],
    gitFolders: [toWindowsPath(startDirectory)], copiedFiles: [], guardPrinters: new Map(), guardVariables: new Map(), writtenScripts: new Map(), lossyDiffFiles: new Set(), scriptsRead: new Set(),
    ambiguousVariables: ambiguousVariables(command), envSetupShadowed: ENV_SETUP_TOOL_DEFINITION.test(command),
    unknownValues: new Set(POWERSHELL_VARIABLE_WRITE.test(command) ? ['powershell'] : []),
    pathDirectories: [foreign.directoryOf(path.resolve(startDirectory), [])].filter(Boolean) };
  askEntriesByCommand();
  analyzeText(command, context, 0, dialect);
  collectConfirmation(context);
  if (context.confirmations.length === 0) return;
  checkReleaseHelper(input, context.confirmations);
  const decision = confirmationDecision(context.confirmations.join('; '), lib.field(input, 'permission_mode'));
  if (decision) lib.writeOut(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', ...decision } }));
}, { failClosed: true });

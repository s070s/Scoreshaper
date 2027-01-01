'use strict';
// Finds a shell command that starts an interpreter or remote shell bare (python, node, pwsh, ssh host), for the adapter
// of a client whose shell tool can type later input into a running program (Codex): no guard can check that input, so it
// refuses the start. The command is PowerShell text.

// Interpreters that, started bare, read their own input: what is typed into the shell later goes to them, not to
// PowerShell (A5-05). Only a bare start is refused; any other command is no REPL start.
const BARE_INTERPRETERS = new Set(['python', 'python3', 'py', 'node', 'deno', 'bun', 'irb', 'ruby', 'lua', 'sqlite3', 'psql', 'mysql',
  'pwsh', 'powershell', 'cmd', 'bash', 'sh', 'ipython', 'ssh', 'wsl', 'enter-pssession']);
// flags that leave a bare interpreter interactive
const INTERACTIVE_FLAGS = new Set(['-i', '-q', '-noprofile', '-nop', '-nologo', '-nol', '-noexit', '-interactive', '--interactive', '-l',
  '-login', '--login', '/k', '/q', '-']);
// python's own flags, case-sensitive (node's -e runs code, python's -E only ignores the environment, -I only isolates)
const INTERACTIVE_FLAGS_CASED = new Set(['-u', '-B', '-E', '-I']);
// the py launcher's version flag: py -3, py -3.12 (py -0 lists the installed versions and ends)
const LAUNCHER_VERSION_FLAG = /^-[1-9](\.\d+)?$/;
// flags of the list above that make this program print something and end: psql -l lists the databases
const PRINT_AND_EXIT_FLAGS = { psql: new Set(['-l']) };
// flags of the interpreter itself that keep it reading input although it got a script or code; only PowerShell reads them
// in any letter case (python's -I is another flag than -i)
const KEEP_OPEN_FLAGS = new Set(['-i', '-noexit', '-interactive', '--interactive']);
// programs with keep-open flags of their own
const OWN_KEEP_OPEN_FLAGS = { sqlite3: new Set(['-interactive', '--interactive']) };
const POWERSHELL_PROGRAMS = new Set(['pwsh', 'powershell']);
// the flags above in PowerShell's short forms: [flag, its shortest form]
const POWERSHELL_SHORT_FORMS = [['-noexit', '-noe'], ['-interactive', '-i']];
// ruby -i edits its files in place
const NO_KEEP_OPEN_PROGRAMS = new Set(['ruby']);
// bash -i -c "ls" ends after the command
const POSIX_SHELLS = new Set(['bash', 'sh']);
const POSIX_CODE_FLAG = /^-[a-zA-Z]*c$/;
// -i in a group of letters with no c: bash -li, bash -ei
const POSIX_INTERACTIVE_GROUP = /^-(?!.*c)[a-zA-Z]*i[a-zA-Z]*$/;
// the cmd switch that starts its command: /c and /r end after it, /k keeps the prompt open; others may stand before it (/q/k)
const CMD_COMMAND_SWITCH = /^(?:\/[a-z](?::[a-z]+)?)*?\/([ckr])/i;
// what follows -File or -Command goes to the script; every PowerShell flag but these switches takes a value
const POWERSHELL_SCRIPT_FLAG = /^-(?:f|file|c|command|cwa|commandwithargs)$/i;
const POWERSHELL_SWITCHES = new Set(['-noexit', '-interactive', '-i', '-noninteractive', '-noni', '-noprofile', '-nop', '-nologo', '-nol',
  '-noprofileloadtime', '-login', '-l', '-mta', '-sta']);
// flags after whose value the interpreter still reads flags of its own (node -e 1 -i opens a prompt)
const OPTION_VALUE_FLAGS = {
  python: /^-[XW]$/,
  node: /^(?:-e|--eval|-p|-pe|--print|-r|--require|--import|--loader|--experimental-loader|-C|--conditions)$/,
  lua: /^-[el]$/,
  ipython: /^(?:-c|--profile)$/,
  bash: /^(?:--rcfile|--init-file|[-+][oO])$/,
  sh: /^[-+][oO]$/,
};
// bash +e turns an option off
const POSIX_FLAG = /^[-+]/;
// programs that read their flags after a file name too
const LATE_FLAG_PROGRAMS = new Set(['sqlite3']);
// flags whose value (the next word, or glued to the flag) is no script: python's -X and -W, ruby's -I
const VALUE_FLAGS = { python: /^-[XW]/, ruby: /^-I/ };
// a remote or WSL shell with no command of its own: the flags that take a value, so the value is no command
const REMOTE_VALUE_FLAGS = {
  // ssh flags are case-sensitive (-f goes to the background and takes no value, -F names a config file)
  ssh: new Set(['-B', '-b', '-c', '-D', '-E', '-e', '-F', '-I', '-i', '-J', '-L', '-l', '-m', '-O', '-o', '-P', '-p', '-Q',
    '-R', '-S', '-W', '-w']),
  wsl: new Set(['-d', '--distribution', '-u', '--user', '--cd']),
};
// ssh flags that print something and exit without opening a shell
const SSH_PRINT_AND_EXIT_FLAGS = new Set(['-V', '-G', '-Q']);
// ssh -T asks for no terminal, as a login test does (`ssh -T git@github.com`; owner's choice 2026-11-28 to let it run);
// a later -t asks for one again
const SSH_TERMINAL_LETTERS = new Set(['t', 'T']);
// Enter-PSSession opens a remote prompt whatever its arguments
const ALWAYS_INTERACTIVE = new Set(['enter-pssession']);
const PYTHON_VERSIONED = /^python3(\.\d+)?$/;
const PROGRAM_EXTENSION = /\.(exe|cmd|bat)$/i;
// a word up to its first | that is neither escaped nor in quotes
const BEFORE_PIPE = /^(?:`[^]|'[^']*'|"(?:`[^]|[^"`])*"|[^|`'"])*/;

// For the here-string opener at `openerIndex` (@' or @"): the index of the @ of its closing line, -1 when the text ends
// before the block closes, null when the opener is no here-string (text follows it on its line).
function hereStringClosingIndex(text, openerIndex) {
  const lineEnd = text.indexOf('\n', openerIndex);
  if (lineEnd === -1) return text.slice(openerIndex + 2).trim() === '' ? -1 : null;
  if (text.slice(openerIndex + 2, lineEnd).trim() !== '') return null;
  const closingLine = text.indexOf(`\n${text[openerIndex + 1]}@`, lineEnd);
  return closingLine === -1 ? -1 : closingLine + 2;
}

// The interpreter a command starts bare, or null: the whole command is one of BARE_INTERPRETERS with no other word
// than flags that keep it interactive (no -c, -Command, -File, script, pipe or redirection). Such a program goes on
// reading input itself, and later input would go to it while no guard checks it as such.
// Every command of the script counts (one per line, and per ; && || outside quotes): a REPL started after another
// command, or with a trailing ;, reads input just the same.
function bareInterpreterOf(command) {
  for (const words of commandsOf(String(command))) {
    const bareProgram = bareStartOf(words);
    if (bareProgram) return bareProgram;
  }
  return null;
}

// The commands of a script, each as its list of words: split at a line break, ; && and || outside quotes (a backtick
// escapes the next character, a line break too). A line break after a | or a comma ends no command: the next line reads the
// pipe or goes on with the list. Comments are left out. Words keep their quotes.
function commandsOf(script) {
  const commands = [];
  let words = [];
  let word = '';
  let quote = '';
  let goesOn = false;
  const endWord = () => {
    if (word) words.push(word);
    word = '';
  };
  const endCommand = () => {
    endWord();
    commands.push(words);
    words = [];
    goesOn = false;
  };
  for (let index = 0; index < script.length; index += 1) {
    const char = script[index];
    const closingIndex = quote === '' && char === '@' && (script[index + 1] === "'" || script[index + 1] === '"')
      ? hereStringClosingIndex(script, index) : null;
    if (closingIndex !== null) {
      // a here-string is one literal block: its lines and quotes belong to the current command
      const blockEnd = closingIndex === -1 ? script.length : closingIndex + 1;
      word += script.slice(index, blockEnd);
      goesOn = false;
      index = blockEnd - 1;
    } else if (quote === '' && word === '' && (char === '#' || script.startsWith('<#', index))) {
      index = commentEnd(script, index) - 1;
    } else if (quote === '' && /^`\r?\n/.test(script.slice(index, index + 3))) {
      endWord();
      index += script[index + 1] === '\r' ? 2 : 1;
    } else if (char === '`' && quote !== "'") {
      word += script.slice(index, index + 2);
      goesOn = false;
      index += 1;
    } else if (quote === '' && (char === ';' || script.startsWith('&&', index) || script.startsWith('||', index))) {
      endCommand();
      if (char !== ';') index += 1;
    } else if (quote === '' && (char === '\n' || char === '\r') && !goesOn) {
      endCommand();
    } else if (quote === '' && /\s/.test(char)) {
      endWord();
    } else {
      if (quote === '' && (char === "'" || char === '"')) quote = char;
      else if (char === quote) quote = '';
      word += char;
      goesOn = quote === '' && (char === '|' || char === ',');
    }
  }
  endCommand();
  return commands;
}

// The index after the comment that starts at `start`: a # comment ends before its line break, a <# comment after its #>.
function commentEnd(script, start) {
  const isBlock = script[start] === '<';
  const end = script.indexOf(isBlock ? '#>' : '\n', start + (isBlock ? 2 : 1));
  if (end === -1) return script.length;
  return isBlock ? end + 2 : end;
}

// The program of one command when it starts bare, else null.
function bareStartOf(commandWords) {
  const words = [...commandWords];
  const called = words[0] === '&';
  if (called) words.shift();
  const firstWord = words.shift() || '';
  // without the call operator a quoted word is a string (an entry of a list), no command
  if (!called && /^["']/.test(firstWord)) return null;
  const programWord = firstWord.replace(/^["']|["']$/g, '');
  const program = programWord.split(/[\\/]/).pop().toLowerCase().replace(PROGRAM_EXTENSION, '');
  if (!BARE_INTERPRETERS.has(program) && !PYTHON_VERSIONED.test(program)) return null;
  if (ALWAYS_INTERACTIVE.has(program)) return programWord;
  if (REMOTE_VALUE_FLAGS[program]) return hasNoRemoteCommand(program, words) ? programWord : null;
  const family = program === 'py' || PYTHON_VERSIONED.test(program) ? 'python' : program;
  if (family === 'cmd' && keepsCmdOpen(words)) return programWord;
  return isStartedBare(family, words.map(word => fullFlag(family, word))) ? programWord : null;
}

// Whether a cmd with these words shows its prompt after its command (cmd /k dir).
function keepsCmdOpen(words) {
  const firstCommandWord = words.findIndex(word => !word.startsWith('/') || CMD_COMMAND_SWITCH.test(word));
  const match = CMD_COMMAND_SWITCH.exec(words[firstCommandWord] || '');
  return match !== null && match[1].toLowerCase() === 'k';
}

// A flag that keeps the interpreter open, written in full: -noe is PowerShell's -noexit, bash -li holds -i.
function fullFlag(family, word) {
  if (POSIX_SHELLS.has(family)) return POSIX_INTERACTIVE_GROUP.test(word) ? '-i' : word;
  if (!POWERSHELL_PROGRAMS.has(family)) return word;
  const flag = word.toLowerCase();
  const form = POWERSHELL_SHORT_FORMS.find(([full, shortest]) => flag.startsWith(shortest) && full.startsWith(flag));
  return form ? form[0] : word;
}

function isStartedBare(family, words) {
  if (staysOpen(family, words)) return true;
  const flags = [];
  const valueFlags = VALUE_FLAGS[family];
  for (let index = 0; index < words.length; index += 1) {
    // -ExecutionPolicy <value> only sets a policy
    if (['-executionpolicy', '-ep'].includes(words[index].toLowerCase())) index += 1;
    else if (valueFlags && valueFlags.test(words[index])) index += words[index].length === 2 ? 1 : 0;
    else flags.push(words[index]);
  }
  return flags.every(flag => isInteractiveFlag(flag) && !PRINT_AND_EXIT_FLAGS[family]?.has(flag));
}

// Whether a flag of the interpreter itself keeps it reading input after its script or code (python -i x.py).
function staysOpen(family, words) {
  if (NO_KEEP_OPEN_PROGRAMS.has(family)) return false;
  const flags = ownFlagsOf(family, words);
  if (POSIX_SHELLS.has(family) && flags.some(flag => POSIX_CODE_FLAG.test(flag))) return false;
  const anyCase = POWERSHELL_PROGRAMS.has(family);
  const keepOpenFlags = OWN_KEEP_OPEN_FLAGS[family] || KEEP_OPEN_FLAGS;
  return flags.some(flag => keepOpenFlags.has(anyCase ? flag.toLowerCase() : flag));
}

function wordsBeforePipe(words) {
  const before = [];
  for (const word of words) {
    const start = word.match(BEFORE_PIPE)[0];
    const hasPipe = word[start.length] === '|';
    before.push(hasPipe ? start : word);
    if (hasPipe) break;
  }
  return before;
}

// The flags the interpreter reads itself: those before its script, code or module, whose own flags come after it
// (python tool.py -i in.csv), and before a pipe, behind which another program stands (sqlite3 a.db ".schema" | rg -i x).
function ownFlagsOf(family, commandWords) {
  const words = wordsBeforePipe(commandWords);
  if (LATE_FLAG_PROGRAMS.has(family)) return words;
  const isFlag = word => (POSIX_SHELLS.has(family) ? POSIX_FLAG.test(word) : word.startsWith('-'));
  const powerShell = POWERSHELL_PROGRAMS.has(family);
  const flags = [];
  for (let index = 0; index < words.length && isFlag(words[index]); index += 1) {
    const flag = words[index];
    if (powerShell && POWERSHELL_SCRIPT_FLAG.test(flag)) break;
    flags.push(flag);
    const takesValue = powerShell ? !POWERSHELL_SWITCHES.has(flag.toLowerCase()) : OPTION_VALUE_FLAGS[family]?.test(flag);
    if (takesValue) index += 1;
  }
  return flags;
}

const isInteractiveFlag = word => INTERACTIVE_FLAGS.has(word.toLowerCase()) || INTERACTIVE_FLAGS_CASED.has(word) || LAUNCHER_VERSION_FLAG.test(word);

// The letters of a group of ssh flags (-fN, -Tv) up to the first flag that takes a value (-o StrictHostKeyChecking=no
// holds an f that is no flag); none for a word that is no flag group.
function sshFlagLetters(word, valueFlags) {
  if (!/^-[^-]/.test(word)) return [];
  const letters = [];
  for (const letter of word.slice(1)) {
    letters.push(letter);
    if (valueFlags.has(`-${letter}`)) break;
  }
  return letters;
}

// ssh or wsl with a host or distribution and no command to run: it opens a shell that reads later input. Flags and
// their values are skipped; wsl may name the home folder (~). ssh -f goes to the background and -N runs no command, so
// neither opens a shell, nor does ssh -T unless a later -t asks for a terminal again.
function hasNoRemoteCommand(program, words) {
  const valueFlags = REMOTE_VALUE_FLAGS[program];
  const rest = [];
  let terminalLetter = null;
  for (let index = 0; index < words.length; index += 1) {
    if (program === 'ssh' && SSH_PRINT_AND_EXIT_FLAGS.has(words[index])) return false;
    const flag = program === 'ssh' ? words[index] : words[index].toLowerCase();
    if (program === 'ssh') {
      const letters = sshFlagLetters(words[index], valueFlags);
      if (letters.includes('f') || letters.includes('N')) return false;
      for (const letter of letters) if (SSH_TERMINAL_LETTERS.has(letter)) terminalLetter = letter;
    }
    if (valueFlags.has(flag)) index += 1;
    else rest.push(words[index]);
  }
  if (terminalLetter === 'T') return false;
  if (program === 'wsl') return rest.every(word => word === '~');
  return rest.filter(word => !word.startsWith('-')).length <= 1;
}

module.exports = { bareInterpreterOf };

'use strict';
// The words of a sleep-based wait loop, as source text of regular expressions: one copy for the shell guard
// (pre-bash.js) and the sweep (sweep.js), so a form one of them knows is never missed by the other.

// Where a statement starts: a wait word there is a wait (rg -c sleep "$f" in a loop only names the word).
// Also a loop condition (while sleep 5), a negation, a backtick, and a path before the command (/usr/bin/sleep).
// (the blanks after a start stop at a line break, which is a start itself: thousands of empty lines cost one pass)
// The text cmd /c runs starts one too, in quotes or not (cmd //c "ping -n 60 localhost").
const STATEMENT_START = String.raw`(?:^|[;&|\n({!` + '`' + String.raw`]|\b(?:do|then|else|while|until|time)|\bcmd(?:\.exe)?\s+(?:\/{1,2}[a-z]\s+)*\/{1,2}[ck]\s*["']?)[^\S\n]*(?:(?:command|builtin|env|exec)\s+)?(?:[\w.~:/\\-]*[/\\])?`;
// [Threading.Thread]::Sleep(600000)
const THREAD_SLEEP_CALL_START = String.raw`\[\s*(?:system\.)?threading\.thread\s*\]::sleep\(`;
// ping -n 60 localhost, ping localhost -n 60, ping -t localhost; one echo to a host (ping $h -n 1) only asks whether it answers
const PING_WAIT = String.raw`ping(?:\.exe)?\s+(?:-n\b|(?:[^;&|\n]{0,200}?\s)?-(?:t\b|n\s+(?!1\b)))`;
// Windows' timeout /t 60, /nobreak /t 60 and a bare 60; timeout 60 <command> is the other program, which ends a command
// (timeout 60 "$TOOL" too: a quote ends the text only right behind the number)
const TIMEOUT_WAIT = String.raw`timeout(?:\.exe)?\s+(?:\/{1,2}(?:t|nobreak)\b|\d+(?:(?=\s*(?:$|[;&|\n)}<>]))|(?=["'` + '`' + String.raw`])))`;
// the commands that wait: sleep, Start-Sleep, ping -n, Wait-Event, timeout /t, Thread.Sleep
const WAIT_COMMANDS = String.raw`(?:start-)?sleep\b|${PING_WAIT}|wait-event\b|${TIMEOUT_WAIT}|${THREAD_SLEEP_CALL_START}`;

module.exports = { PING_WAIT, STATEMENT_START, THREAD_SLEEP_CALL_START, TIMEOUT_WAIT, WAIT_COMMANDS };

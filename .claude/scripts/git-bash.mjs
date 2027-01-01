// How heavy.mjs and land.mjs start a command line in bash (with pipefail, and on Windows quoted for Git Bash) and how
// they stop it with everything it started.
import { spawnSync } from 'node:child_process';
import path from 'node:path';

// The arguments and the extra spawn options. Node quotes for programs of the Microsoft C runtime, which halve a doubled
// backslash only before a quote; Git Bash's own runtime (MSYS2) halves every pair inside the quotes. So for Git Bash the
// command is quoted here, as Git for Windows does for its sh, and Node passes it on as written; then the program name
// needs its quotes too (its folder can hold a space). A bare `bash` can be WSL's launcher, which reads Node's form.
export function bashCommand(bash, command, platform = process.platform) {
  const options = ['-o', 'pipefail', '-c'];
  if (platform !== 'win32' || !path.win32.isAbsolute(bash)) return { args: [...options, command], spawnOptions: {} };
  return {
    args: [...options, `"${command.replace(/["\\]/g, '\\$&')}"`],
    spawnOptions: { windowsVerbatimArguments: true, argv0: `"${bash}"` },
  };
}

const PROCESS_TABLE_TIMEOUT_MS = 10000;
const KILL_TIMEOUT_MS = 30000;
const WINDOWS_PROCESSES_SCRIPT = "Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,CreationDate | ForEach-Object { '{0} {1} {2}' -f $_.ProcessId, $_.ParentProcessId, $(if ($_.CreationDate) { ([DateTimeOffset]$_.CreationDate).ToUnixTimeMilliseconds() } else { 0 }) }";

// The numbers of each output line that matches; none when the program is missing or does not end in time.
function numbersFromOutput(program, args, pattern) {
  const output = spawnSync(program, args, { encoding: 'utf8', windowsHide: true, timeout: PROCESS_TABLE_TIMEOUT_MS }).stdout || '';
  return output.split(/\r?\n/).map(line => pattern.exec(line)).filter(Boolean).map(match => match.slice(1).map(Number));
}

// Every process with its parent and its start time (ms since 1970, 0 when Windows does not say).
function windowsProcesses() {
  for (const shell of ['pwsh', 'powershell.exe']) {
    const rows = numbersFromOutput(shell, ['-NoProfile', '-NonInteractive', '-Command', WINDOWS_PROCESSES_SCRIPT], /^(\d+) (\d+) (\d+)$/);
    if (rows.length > 0) return rows.map(([pid, parentPid, startedAt]) => ({ pid, parentPid, startedAt }));
  }
  return [];
}

// Git Bash's own process table, in Windows PIDs. The Windows parent of a program under timeout or a nested bash is a
// copy of the shell that has ended already; only this table still names the program above it.
function gitBashProcesses(bash) {
  // the columns are PID, PPID, PGID and WINPID, after a letter for a stopped process
  const rows = numbersFromOutput(bash, ['--noprofile', '--norc', '-c', '/usr/bin/ps'], /^\s*(?:[A-Z]\s+)?(\d+)\s+(\d+)\s+\d+\s+(\d+)\s/);
  const windowsPids = new Map(rows.map(([pid, , windowsPid]) => [pid, windowsPid]));
  return rows.map(([, parentPid, windowsPid]) => ({ pid: windowsPid, parentPid: windowsPids.get(parentPid) }));
}

// The PIDs of the process and everything it started, each parent before its children.
function windowsTree(rootPid, bash) {
  const processes = windowsProcesses();
  const startTimes = new Map(processes.map(entry => [entry.pid, entry.startedAt]));
  // a parent that started after its child is another program that got a reused PID
  const links = processes.filter(entry => entry.startedAt >= (startTimes.get(entry.parentPid) ?? 0));
  // read last, right before the kill: taskkill /T finds by itself what Windows links to these processes meanwhile
  if (bash) links.push(...gitBashProcesses(bash));
  const tree = new Set([rootPid]);
  // the loop also visits what it adds to the set
  for (const pid of tree) {
    for (const link of links) if (link.parentPid === pid && link.pid !== process.pid) tree.add(link.pid);
  }
  return [...tree];
}

// Kills a process and everything it started. Windows has no process groups, and taskkill /T follows only Windows' own
// parent links, which break below Git Bash programs. So the tree is collected first, from both process tables: a killed
// parent takes its links with it. Where a table cannot be read (bash is null without Git Bash), taskkill /T still finds
// what it can. Elsewhere the process leads a group of its own (detached) and the group gets the signal.
export function killProcessTree(pid, bash) {
  if (process.platform === 'win32') {
    const processIds = windowsTree(pid, bash).flatMap(treePid => ['/PID', String(treePid)]);
    // a taskkill that hangs must not hold the caller's cleanup for ever
    spawnSync('taskkill', ['/T', '/F', ...processIds], { stdio: 'ignore', windowsHide: true, timeout: KILL_TIMEOUT_MS });
    return;
  }
  try {
    process.kill(-pid, 'SIGKILL');
  } catch {
    // the group is already gone
  }
}

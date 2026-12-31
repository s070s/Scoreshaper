#Requires -Version 7
# Runs a capture script on its own hidden Windows desktop, so the ScoreShaper window it drives can take focus there
# without ever touching the screen, keyboard or focus of the person using the PC (a game, a browser).
# Usage: pwsh -NoProfile -File run-on-desktop.ps1 -Script <capture script> [-TimeoutMinutes 60] [-ScriptArguments '-ListOnly']
# The capture script runs with its own default parameters plus -ScriptArguments (PowerShell parameter text, written
# as is after the script's path). Its output goes to %TEMP%\claude\ss-media\logs\<script>.log; this script prints that
# log and exits with the script's exit code.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Script,
    [int]$TimeoutMinutes = 60,
    [string]$ScriptArguments = ''
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class HiddenDesktop
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int Size; public string Reserved, Desktop, Title;
        public int X, Y, Width, Height, CountChars, CountCharsY, FillAttribute, Flags;
        public short ShowWindow, Reserved2; public IntPtr Reserved3, StdInput, StdOutput, StdError;
    }
    [StructLayout(LayoutKind.Sequential)] struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr attributes);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string application, string commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        bool inheritHandles, uint creationFlags, IntPtr environment, string currentDirectory, ref StartupInfo startup, out ProcessInfo info);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    const uint GenericAll = 0x10000000;

    public static IntPtr Create(string name)
    {
        IntPtr desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, GenericAll, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return desktop;
    }

    /// <summary>Starts a program on the named desktop (no console window) and returns its process id.</summary>
    public static int Start(string desktopName, string program, string commandLine, string folder)
    {
        const uint NoWindow = 0x08000000;
        var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = "WinSta0\\" + desktopName };
        ProcessInfo info;
        if (!CreateProcess(program, commandLine, IntPtr.Zero, IntPtr.Zero, false, NoWindow, IntPtr.Zero, folder, ref startup, out info))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        CloseHandle(info.Thread);
        CloseHandle(info.Process);
        return info.ProcessId;
    }
}
'@

. (Join-Path $PSScriptRoot 'session.ps1')
$scriptPath = (Resolve-Path -LiteralPath $Script).Path
$logFolder = Join-Path $env:TEMP 'claude/ss-media/logs'
New-Item -ItemType Directory -Force -Path $logFolder | Out-Null
$scriptName = [IO.Path]::GetFileNameWithoutExtension($scriptPath)
$logPath = Join-Path $logFolder "$scriptName.log"
$exitPath = Join-Path $logFolder "$scriptName.exit"
Remove-Item -LiteralPath $logPath, $exitPath -ErrorAction Ignore
$pwsh = (Get-Process -Id $PID).Path
# The child writes its output and exit code to files: a process on another desktop has no console to share.
$log = $logPath -replace "'", "''"
$inner = @"
`$env:SCORESHAPER_HIDDEN_DESKTOP = '1'
`$global:LASTEXITCODE = 0
try { & '$($scriptPath -replace "'", "''")' $ScriptArguments *> '$log'; `$code = `$global:LASTEXITCODE }
catch { `$_ | Out-String | Add-Content -LiteralPath '$log'; `$code = 1 }
Set-Content -LiteralPath '$($exitPath -replace "'", "''")' -Value `$code
"@
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($inner))
$commandLine = "`"$pwsh`" -NoProfile -NonInteractive -EncodedCommand $encoded"

function Get-ProcessTreeId {
    # The process id and every descendant's, children first, so a stop never leaves an orphan behind.
    param([int]$ParentId)
    foreach ($child in @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$ParentId")) {
        Get-ProcessTreeId -ParentId $child.ProcessId
    }
    $ParentId
}

function Stop-TimedOutCapture {
    # A killed child never runs its finally blocks, so this does their work: the app (a descendant) is stopped,
    # T: is removed and the owner's ScoreShaper settings are put back from the backup the session made.
    [CmdletBinding(SupportsShouldProcess)]
    param([int]$ChildId)
    if (-not $PSCmdlet.ShouldProcess("capture process $ChildId", 'stop and undo the session')) { return }
    foreach ($processId in Get-ProcessTreeId -ParentId $ChildId) {
        Stop-Process -Id $processId -Force -ErrorAction Ignore
    }
    $backup = Join-Path $env:TEMP 'claude/ss-media/settings-backup'
    # The settings are restored even when removing T: fails.
    try {
        if (Test-Path -LiteralPath "$script:DemoDrive\") { Dismount-DemoDrive }
    } finally {
        if (Test-Path -LiteralPath $backup) { Restore-AppSetting -BackupFolder $backup }
    }
}

$desktopName = 'ScoreShaperCapture'
$desktop = [HiddenDesktop]::Create($desktopName)
try {
    $childId = [HiddenDesktop]::Start($desktopName, $pwsh, $commandLine, (Split-Path $scriptPath -Parent))
    # A child that already ended has no process left to wait for; its log and exit files tell the rest.
    $child = Get-Process -Id $childId -ErrorAction Ignore
    if ($child -and -not $child.WaitForExit($TimeoutMinutes * 60 * 1000)) {
        Stop-TimedOutCapture -ChildId $childId
        throw "The capture script did not finish within $TimeoutMinutes minutes and was stopped."
    }
} finally {
    [HiddenDesktop]::CloseDesktop($desktop) | Out-Null
}
if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath }
$code = if (Test-Path -LiteralPath $exitPath) { [int](Get-Content -LiteralPath $exitPath -Raw).Trim() } else { 1 }
exit $code

#Requires -Version 7
# Runs one program at Idle priority on the last processor core, so a game or other foreground work keeps its CPU time.
# Usage: pwsh -NoProfile -File run-idle.ps1 <program> [arguments...]
# Prints the program's output and exits with its exit code.
# Deliberately a simple script (no CmdletBinding or Parameter attributes): an advanced script would read the program's
# own switches, such as FFmpeg's -i, as its common parameters (-InformationAction) and refuse to run.
# PowerShell splits a switch with a colon (FFmpeg's -frames:v 1) before this script sees it: use the colon-free
# spelling (-vframes 1) or quote the whole switch ('-frames:v').
param([string]$Program)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
if (-not $Program) { throw 'Usage: run-idle.ps1 <program> [arguments...]' }
$lastCore = [int64]1 -shl ([Environment]::ProcessorCount - 1)

$start = New-Object System.Diagnostics.ProcessStartInfo $Program
foreach ($argument in $args) { $start.ArgumentList.Add([string]$argument) }
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true

$process = [System.Diagnostics.Process]::Start($start)
try {
    $process.PriorityClass = 'Idle'
    $process.ProcessorAffinity = [IntPtr]$lastCore
} catch [System.InvalidOperationException] {
    Write-Verbose 'The program ended before its priority could be set.'
}
# Both streams are read at the same time, or a full error stream would block the program.
$errorTask = $process.StandardError.ReadToEndAsync()
$output = $process.StandardOutput.ReadToEnd()
$process.WaitForExit()
$output
$errorTask.Result
exit $process.ExitCode

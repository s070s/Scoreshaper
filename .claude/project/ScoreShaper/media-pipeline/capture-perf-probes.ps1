#Requires -Version 7
# SS-PERF probe check: starts the app with SCORESHAPER_PERF=1, opens a demo song in the Editor, moves and types a
# little, and closes, so perf.log gets startup, input, freeze and memory lines. The Editor stays silent (no Play: the
# Play line is checked by PerfLogTests). Run through run-on-desktop.ps1 so the window never reaches the screen:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-perf-probes.ps1 -ScriptArguments "-ExePath '<exe>'"
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [string]$SongFile = 'Test Track 01.gp'
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$virtualKeyRight = 0x27
$virtualKeyThree = 0x33
$frames = Join-Path $Media 'frames/perf-probes'
# The app inherits the switch from this process.
$env:SCORESHAPER_PERF = '1'

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate (Join-Path $Media 'settings-template-editor.json') -Scene {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File $SongFile
    Select-FirstNote
    foreach ($step in 1..8) { [EditorInput]::Key($script:MainHandle, $virtualKeyRight, 200) }
    [EditorInput]::Key($script:MainHandle, $virtualKeyThree, 500)
    Start-Sleep -Milliseconds 1500
    Write-Output 'probe scene done'
}

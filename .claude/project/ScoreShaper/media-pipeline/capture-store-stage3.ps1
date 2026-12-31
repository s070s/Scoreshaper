#Requires -Version 7
# The store picture of the Editor's stage 3 (made for 2.8.0): <media>/frames/store-stage3/store-stage3.png, 1920x1080, the Editor with a song that has a title frame, two voices
# (voice 2 in its own colour), dynamics and a hairpin. The song is written with the app's own alphaTex import and Guitar Pro writer, opened in the Editor and pictured; nothing is clicked
# but the Editor tab. Run through run-on-desktop.ps1 so the window never reaches the screen:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-store-stage3.ps1 "-ScriptArguments:-ExePath '<exe>'"
# The exe folder must hold AlphaTab.dll and GuitarProWizard.Core.dll (a build folder, not the single-file release exe).
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    # A real song of the songs folder (SCORESHAPER_SONGS_ROOT, see session.ps1) shown instead of the generated "Evening Riff"; then nothing is generated.
    [string]$RealSong
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$frames = Join-Path $Media 'frames/store-stage3'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter '*.png' -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'store-stage3-songs'
$songFile = 'Evening Riff.gp'
if ($RealSong) {
    $root = $null
    $songFile = $RealSong
} else {
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
    New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
}

$quietTemplate = Join-Path $Media 'settings-template-store-stage3.json'
$settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

# An original riff: voice 1 the melody with a swell, voice 2 a held bass line under it.
$tex = "\title ""Evening Riff"" \subtitle ""Two voices"" \artist ""Test Track"" \tempo 96 .`n" +
    '\track "Guitar" \instrument 25 \section "Intro" ' +
    ':8 5.1 {dy mp} 7.1 8.1 7.1 5.1 7.1 8.1 10.1 | :8 8.1 {dy mf} 7.1 5.1 7.1 8.1 10.1 12.1 10.1 | ' +
    ':8 12.1 {dy f} 10.1 8.1 10.1 12.1 13.1 15.1 13.1 | :2 12.1 {dy ff} :2 r | ' +
    '\voice :2 5.5 {dy mp} 5.5 | :2 3.5 5.5 | :2 8.5 7.5 | :1 5.5 |'
if (-not $RealSong) {
    $libraryFolder = Split-Path -Parent $ExePath
    Add-Type -Path (Join-Path $libraryFolder 'AlphaTab.dll')
    Add-Type -Path (Join-Path $libraryFolder 'GuitarProWizard.Core.dll')
    $score = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex($tex)
    [System.IO.File]::WriteAllBytes((Join-Path $root 'Guitar Tabs/Evening Riff.gp'), [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($score))
    Write-Output "song Evening Riff.gp: $($score.Tracks.Count) track, $($score.MasterBars.Count) bars"
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File $songFile
    Select-FirstNote
    Save-Frame -Name 'store-stage3' -SettleMilliseconds 1200 | Out-Null
    Write-Output 'RESULT store picture saved: PASS'
}

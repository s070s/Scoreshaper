#Requires -Version 7
# The frames and the app's own sound of the 2.10.0 videos (../archive/SCRIPT-2026-12.md): one story per video, each in its own app session on the hidden desktop.
#   frames   <media>/frames/210-<video>/  (NNNNNN.png, scene.json, facts.json, sounds.json, complete.txt; a finished story is skipped, -Force redoes it)
#   sound    <media>/audio/210/           (WAV files made by File > Export as audio, never recorded from speakers; the app itself is muted)
# make-index210.ps1 then writes <media>/frames/210-index.json. Run through run-on-desktop.ps1 (colon form from pwsh):
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-scenes210.ps1 -TimeoutMinutes 120 "-ScriptArguments:-Only 'howto-retune'"
# -Only takes story names separated by ';' or a group: howtos, shorts, web. Stories of the shorts and the website are in capture-shorts210.ps1.
[CmdletBinding()]
param(
    [string]$Only = '',
    [switch]$Force,
    [string]$Pipeline = $PSScriptRoot,
    # The released 2.10.0 (session.ps1 names it).
    [string]$ExePath = '',
    # The release with the Audio Add-on unzipped beside it (capture-store-2100.ps1's install folder; made by Install-StoryAddonApp when missing).
    [string]$AddonExePath = '',
    # A build folder of the same commit: AlphaTab.dll and GuitarProWizard.Core.dll give the Editor's menu list and the song writer.
    [string]$LibraryFolder = (Join-Path $PSScriptRoot '../../../Dev/ScoreShaper/ScoreShaper/src/GuitarProWizard.App/bin/Release/net10.0-windows/win-x64')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'walk290-lib.ps1')
. (Join-Path $Pipeline 'walk2100-lib.ps1')
. (Join-Path $Pipeline 'appaudio-lib.ps1')
. (Join-Path $Pipeline 'capture-lib210.ps1')
Add-Type -Path (Join-Path $LibraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $LibraryFolder 'GuitarProWizard.Core.dll')
if (-not $ExePath) { $ExePath = $script:DefaultExePath }
$script:ForceStories = $Force.IsPresent
$script:Exe = $ExePath
$script:AddonExe = $AddonExePath
$script:Template = New-StorySettings -Name 'story210'
New-Item -ItemType Directory -Force -Path $script:AudioFolder210 | Out-Null

$stories = [ordered]@{}
. (Join-Path $Pipeline 'stories210-howtos.ps1')
. (Join-Path $Pipeline 'stories210-more.ps1')

$names = @(if (-not $Only) { $stories.Keys } else { $Only -split ';' })
foreach ($name in $names) {
    if (-not $stories.Contains($name)) { Write-Output "no story named $name (known: $($stories.Keys -join ', '))"; continue }
    try {
        & $stories[$name]
    } catch {
        Write-Output "STORY FAILED ${name}: $($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))"
    }
}

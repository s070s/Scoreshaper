#Requires -Version 7
# Store screenshots 1-6 (release/images/screenshot-*.png): the results of "Practice parts by section" and five pages
# of All settings. Run through run-on-desktop.ps1 so the window never reaches the screen.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    # The song whose parts are opened for screenshot 1 (the first song of the list) and the part row shown selected (0 = first part; Chorus for the demo songs).
    [string]$FirstSong = 'Test Track 01.gp',
    [int]$PartRow = 4
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$frames = Join-Path $Media 'frames/shots'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
# Real songs (SCORESHAPER_SONGS_ROOT, see session.ps1): their output folder is kept between runs, so a new run starts from none.
if ($env:SCORESHAPER_SONGS_ROOT) { Remove-Item -LiteralPath (Join-Path $env:SCORESHAPER_SONGS_ROOT 'Practice Parts') -Recurse -Force -ErrorAction Ignore }

Invoke-CaptureSession -Media $Media -FrameFolder $frames -Scene {
    # No song is opened here, but a kept recovery copy of a stopped run must not stand in the way of the first picture.
    Write-Output @(Clear-RecoveryQuestion)
    Select-Preset -Search 'Practice parts by section' -PresetName 'Practice parts by section'
    Invoke-Run | Write-Output
    Invoke-Element -Element (Find-Element -Name "Show or hide the parts of $FirstSong")
    Start-Sleep -Milliseconds 800
    $chorus = (Get-ResultRow)[$PartRow]
    Select-Element -Element $chorus
    Save-Frame -Name 'screenshot-1-results' -SettleMilliseconds 1500

    Open-SettingsPage -Page 'Split' | Out-Null
    Save-Frame -Name 'screenshot-2-split'
    Open-SettingsPage -Page 'Tracks' | Out-Null
    Save-Frame -Name 'screenshot-3-tracks' -SettleMilliseconds 1500
    Close-SettingsPage

    Select-Preset -Search 'Practice parts by section, repeats left out' -PresetName 'Practice parts by section, repeats left out'
    Open-SettingsPage -Page 'Repeats' | Out-Null
    Save-Frame -Name 'screenshot-4-duplicates'
    Close-SettingsPage

    # Pitch: the Drop D preset plus a move of 2 semitones down, so the page shows both halves.
    Select-Preset -Search 'Songs retuned to Drop D' -PresetName 'Songs retuned to Drop D'
    Open-SettingsPage -Page 'Pitch' | Out-Null
    $mode = Find-Element -Name 'Mode' -TimeoutSeconds 5
    Expand-Element -Element $mode
    $bySemitones = Find-Element -Name 'By semitones' -Root $mode -TimeoutSeconds 5
    Select-Element -Element $bySemitones
    $mode.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
    Write-ElementValue -Element (Find-Element -Name 'Semitones' -TimeoutSeconds 5) -Value '-2'
    # Focus leaves the box, so the picture shows no text cursor or clear button.
    (Find-Element -Name 'Pitch' -TimeoutSeconds 5).SetFocus()
    Save-Frame -Name 'screenshot-5-pitch'
    Close-SettingsPage

    Select-Preset -Search 'Catalog of all songs' -PresetName 'Catalog of all songs, no new song files'
    Open-SettingsPage -Page 'Library' | Out-Null
    Save-Frame -Name 'screenshot-6-library' -SettleMilliseconds 2500
    Close-SettingsPage
}

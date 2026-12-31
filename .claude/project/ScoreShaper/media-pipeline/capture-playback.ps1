#Requires -Version 7
# Frames of one part playing in the app (the Now playing bar and the moving notes strip), for the 60 s demo.
# A copy of one song is run alone in a temp folder shown as T:\<InputName>, so the owner's output folder is not
# touched. Play is really pressed: Windows plays the part through the speakers for -PlaySeconds. The MIDI the app
# plays is copied to <media>/audio/part.mid, so the video's sound is rendered from the same file.
# Run through run-on-desktop.ps1.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    # The song whose part plays (chosen by the owner, 2026-11-23).
    [string]$SongPath = (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Scoreshaper Input/3 Doors Down-Kryptonite-06-01-2026.gp'),
    [string]$Pipeline = $PSScriptRoot,
    [string]$InputName = 'Scoreshaper Input',
    [string]$OutputName = 'Scoreshaper Output',
    [string]$Preset = 'Practice parts by section',
    # The part that is played (the rows are named "<song>, part <n>, bars <a>-<b>, <status>"; part 1 of Kryptonite
    # is its Intro riff).
    [int]$PartNumber = 1,
    # Long enough for the app's start-up delay (about 3.3 s), the whole part (Kryptonite part 1: 9.7 s) and 1 s after it.
    [double]$PlaySeconds = 15
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')

Write-Output "playback: '$SongPath', preset '$Preset', part $PartNumber, $PlaySeconds s"
$frames = Join-Path $Media 'frames/playback'
$songsRoot = Join-Path $Media 'playback-songs'
Remove-Item -LiteralPath $frames, $songsRoot -Recurse -Force -ErrorAction Ignore
$inputFolder = Join-Path $songsRoot $InputName
New-Item -ItemType Directory -Force -Path $inputFolder | Out-Null
Copy-Item -LiteralPath $SongPath -Destination $inputFolder
$playFolder = Join-Path ([IO.Path]::GetTempPath()) 'ScoreShaper-play'
$partMidi = Join-Path $Media 'audio/part.mid'
New-Item -ItemType Directory -Force -Path (Split-Path $partMidi -Parent) | Out-Null

function Copy-PlayingMidi {
    # The newest temporary MIDI the app made for Play (Stop deletes it, so it is copied while the part plays).
    $newest = Get-ChildItem -LiteralPath $playFolder -Filter '*.mid' -Recurse -File -ErrorAction Ignore |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $newest) { throw "The app made no MIDI file in $playFolder." }
    Copy-Item -LiteralPath $newest.FullName -Destination $partMidi -Force
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -SongsRoot $songsRoot `
    -InputFolder "T:\$InputName" -OutputFolder "T:\$OutputName" -Scene {
    Select-Preset -Search $Preset -PresetName $Preset
    Invoke-Run | Write-Output
    $songName = ((Get-ResultRow)[0].Current.Name -split ',')[0]
    Invoke-Element -Element (Find-Element -Name "Show or hide the parts of $songName" -TimeoutSeconds 5)
    Start-Sleep -Milliseconds 800
    $partLabel = ", part $PartNumber, "
    $part = Get-ResultRow | Where-Object { $_.Current.Name.Contains($partLabel) } | Select-Object -First 1
    if (-not $part) { throw "The song has no part $PartNumber." }
    Write-Output "part: $($part.Current.Name)"
    Select-Element -Element $part
    Save-Frame -Name 'play-0-selected' -Highlight (Find-Element -Name 'Play') -SettleMilliseconds 1500

    $clock = [Diagnostics.Stopwatch]::StartNew()
    Invoke-Element -Element (Find-Element -Name 'Play')
    $copied = $false
    while ($clock.Elapsed.TotalSeconds -lt $PlaySeconds) {
        Save-Frame -Name ('play-{0:000000}' -f $clock.ElapsedMilliseconds) -SettleMilliseconds 0 | Out-Null
        if (-not $copied -and $clock.Elapsed.TotalSeconds -gt 1) {
            Copy-PlayingMidi
            $copied = $true
        }
        Start-Sleep -Milliseconds 120
    }
    # A part shorter than -PlaySeconds has already ended, and the button is Play again.
    $stop = try { Find-Element -Name 'Stop' -TimeoutSeconds 0 } catch { $null }
    if ($stop) { Invoke-Element -Element $stop } else { Write-Output 'the part had already ended' }
    @{ Part = $part.Current.Name; Song = $songName } | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $frames 'playback.json') -Encoding utf8NoBOM
}

#Requires -Version 7
# Makes every source the store pictures and videos need from the 12 demo songs (README steps 1-3, 7 and 8):
# - <media>/songs/Guitar Tabs (Guitar Pro) and <media>/songs/MIDI Songs (the midi-to-tab story's folder);
# - <media>/stills: sheet-estandard.png and sheet-dropd.png (page 1 of the chorus sheet of Test Track 01, 909x1286)
#   and sample-sheet.pdf (that E standard sheet);
# - <media>/audio/wav: the sound of the videos, rendered by FluidSynth with the MuseScore General sound bank.
# Every CLI and FluidSynth run goes through run-idle.ps1 (idle priority, one core). Needs the CLI in <media>/cli.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    # The song every sheet picture and most sounds come from (the first of make-songs.mjs).
    [string]$SongName = 'Test Track 01',
    # Other songs whose whole MIDI is rendered, as make-videos.ps1 names their sound files.
    [string[]]$ExtraSongs = @('Test Track 02', 'Test Track 06', 'Test Track 12'),
    [string]$FluidSynth = (Join-Path $env:TEMP 'claude/ss-media/tools/fluidsynth/fluidsynth-v2.6.2-win10-x64-cpp11/bin/fluidsynth.exe'),
    [string]$SoundBank = (Join-Path $env:TEMP 'claude/ss-media/tools/soundbank/MuseScore_General.sf3'),
    [string]$PopplerFolder = (Join-Path $env:LOCALAPPDATA 'Microsoft/WinGet/Packages/oschwartz10612.Poppler_Microsoft.Winget.Source_8wekyb3d8bbwe/poppler-26.09.0/Library/bin')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. (Join-Path $Pipeline 'video-lib.ps1')

$cli = Join-Path $Media 'cli/ScoreShaper.Cli.exe'
$runIdle = Join-Path $Pipeline 'run-idle.ps1'
$pdftoppm = Join-Path $PopplerFolder 'pdftoppm.exe'
foreach ($tool in $cli, $FluidSynth, $SoundBank, $pdftoppm) {
    if (-not (Test-Path -LiteralPath $tool)) { throw "Missing: $tool" }
}
$work = Join-Path $Media 'sources-work'
$songs = Join-Path $Media 'songs'
$tabs = Join-Path $songs 'Guitar Tabs'
$audio = Join-Path $Media 'audio'
$wav = Join-Path $audio 'wav'
$stills = Join-Path $Media 'stills'
$sheetPreset = 'Printable practice sheets, one per instrument'

function Invoke-Idle {
    # One program through run-idle.ps1; stops on a non-zero exit code.
    param([string[]]$Arguments)
    # The exit code is checked below, so the error can carry the program's last lines.
    $PSNativeCommandUseErrorActionPreference = $false
    $output = & pwsh -NoProfile -NonInteractive -File $runIdle @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Failed ($LASTEXITCODE): $($Arguments -join ' ')`n$(($output | Select-Object -Last 10) -join "`n")" }
    $output | Where-Object { "$_" -match '^(Done|Total)' } | ForEach-Object { Write-Output "  $_" }
}

function Invoke-Cli {
    # One CLI run on a folder into a fresh output folder; the rest of the arguments pick the preset or settings.
    param([string]$InputFolder, [string]$OutputFolder, [string[]]$Choice)
    Remove-Item -LiteralPath $OutputFolder -Recurse -Force -ErrorAction Ignore
    Invoke-Idle (@($cli, '--input', $InputFolder, '--output', $OutputFolder) + $Choice)
}

function Export-SheetPicture {
    # Page 1 of a sheet PDF as a 909x1286 picture (the size release/make-images.ps1 crops from).
    param([string]$PdfPath, [string]$OutputPath)
    $page = Join-Path $work 'sheet-page'
    & $pdftoppm -r 110 -f 1 -l 1 -png -singlefile $PdfPath $page
    Invoke-Ffmpeg @('-i', "$page.png", '-vf', 'crop=909:1286:0:0', $OutputPath) | Out-Null
}

function Export-SongSound {
    # One MIDI file rendered to <media>/audio/wav/<name>.wav.
    param([string]$Name, [string]$MidiPath)
    if (-not (Test-Path -LiteralPath $MidiPath)) { throw "Missing MIDI: $MidiPath" }
    Invoke-Idle @($FluidSynth, '-ni', '-q', '-g', '0.5', '-r', '48000', '-F', (Join-Path $wav "$Name.wav"), $SoundBank, $MidiPath)
    Write-Output "  $Name.wav"
}

Remove-Item -LiteralPath $work, $songs, (Join-Path $Media 'alphatex') -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path $work, $stills, $wav | Out-Null

Write-Output 'songs'
& node (Join-Path $Pipeline 'make-songs.mjs') (Join-Path $Media 'alphatex')
& pwsh -NoProfile -NonInteractive -File (Join-Path $Pipeline 'convert-songs.ps1') -AlphaTexFolder (Join-Path $Media 'alphatex') `
    -OutputFolder $tabs -LibraryFolder (Join-Path $Media 'cli')
if ($LASTEXITCODE -ne 0) { throw 'convert-songs.ps1 failed.' }

Write-Output 'MIDI folder'
Invoke-Cli -InputFolder $tabs -OutputFolder (Join-Path $work 'midi') -Choice @('--preset', 'Whole songs as MIDI files')
$midiSongs = Join-Path $songs 'MIDI Songs'
New-Item -ItemType Directory -Force -Path $midiSongs | Out-Null
Get-ChildItem -LiteralPath (Join-Path $work 'midi') -Filter '*.mid' -Recurse | Copy-Item -Destination $midiSongs

Write-Output 'sheets'
Invoke-Cli -InputFolder $tabs -OutputFolder (Join-Path $work 'sheets') -Choice @('--preset', $sheetPreset)
$chorusPdf = Join-Path $work "sheets/$SongName/Guitars/$SongName - 04 - Chorus.pdf"
Export-SheetPicture -PdfPath $chorusPdf -OutputPath (Join-Path $stills 'sheet-estandard.png')
Copy-Item -LiteralPath $chorusPdf -Destination (Join-Path $stills 'sample-sheet.pdf') -Force

Write-Output "versions of $SongName"
$one = Join-Path $audio 'one'
Remove-Item -LiteralPath $one -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path $one | Out-Null
Copy-Item -LiteralPath (Join-Path $tabs "$SongName.gp") -Destination $one
$dropDSettings = Join-Path $audio 'sheets-drop-d.json'
& pwsh -NoProfile -NonInteractive -File (Join-Path $Pipeline 'make-settings.ps1') -Preset $sheetPreset -Change 'Pitch.Retune=DropD' -OutputFile $dropDSettings
if ($LASTEXITCODE -ne 0) { throw 'make-settings.ps1 failed.' }
Invoke-Cli -InputFolder $one -OutputFolder (Join-Path $audio 'dropd') -Choice @('--settings', $dropDSettings)
Invoke-Cli -InputFolder $one -OutputFolder (Join-Path $audio 'cam') -Choice @('--preset', 'Songs moved to C/Am')
Invoke-Cli -InputFolder $one -OutputFolder (Join-Path $audio 'backing') -Choice @('--preset', 'MIDI backing track without guitars')
Invoke-Cli -InputFolder $one -OutputFolder (Join-Path $audio 'bass') -Choice @('--preset', 'Whole songs, bass only')
Invoke-Cli -InputFolder $one -OutputFolder (Join-Path $audio 'loops') -Choice @('--preset', 'Practice loops of 4 bars at 70, 85 and 100 percent speed')
Export-SheetPicture -PdfPath (Join-Path $audio "dropd/$SongName/Guitars/$SongName - 04 - Chorus.pdf") -OutputPath (Join-Path $stills 'sheet-dropd.png')

Write-Output 'sound'
Export-SongSound -Name 'orig' -MidiPath (Join-Path $midiSongs "$SongName - 01.mid")
foreach ($kind in 'cam', 'backing', 'bass') {
    Export-SongSound -Name $kind -MidiPath (Join-Path $audio "$kind/$SongName/$SongName - 01.mid")
}
$speedUp = Get-ChildItem -LiteralPath (Join-Path $audio 'loops') -Filter '*Chorus (speed-up)*.mid' -Recurse | Select-Object -First 1
if (-not $speedUp) { throw 'No chorus speed-up loop in the loops output.' }
Export-SongSound -Name 'speedup' -MidiPath $speedUp.FullName
foreach ($song in $ExtraSongs) {
    Export-SongSound -Name ($song.ToLowerInvariant() -replace ' ', '-') -MidiPath (Join-Path $midiSongs "$song - 01.mid")
}
Remove-Item -LiteralPath $work -Recurse -Force
Write-Output 'sources done'

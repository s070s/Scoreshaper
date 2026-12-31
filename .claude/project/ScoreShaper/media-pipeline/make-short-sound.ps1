#Requires -Version 7
# Gives the short videos tiktok-01 to -10 in <media>/out the owner's loops as sound (owner, 2026-11-24): Loop<n>.mid on
# videos n and n+5, so two videos posted one after the other never share a loop. Each loop is rendered by FluidSynth
# with the MuseScore General sound bank, repeated at its musical length (the ring-out of one pass overlaps the next),
# faded in and out, normalized to -14 LUFS; the picture is copied unchanged. Run after make-videos.ps1.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [string]$LoopFolder = (Join-Path $PSScriptRoot 'music'),
    # Musical length of Loop1 to Loop5 in seconds (bars x 4 beats x 60 / BPM, read from the MIDI files): 16 bars at
    # 165 BPM, 8 at 110, 16 at 120, 8 at 150, 8 at 165.
    [double[]]$LoopSeconds = @(23.273, 17.455, 32.0, 12.8, 11.636),
    [double]$VideoSeconds = 17.5,
    [string]$FluidSynth = (Join-Path $env:TEMP 'claude/ss-media/tools/fluidsynth/fluidsynth-v2.6.2-win10-x64-cpp11/bin/fluidsynth.exe'),
    [string]$SoundBank = (Join-Path $env:TEMP 'claude/ss-media/tools/soundbank/MuseScore_General.sf3')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. (Join-Path $Pipeline 'video-lib.ps1')

$loopCount = $LoopSeconds.Count
$owner = Join-Path $Media 'audio/owner'
$out = Join-Path $Media 'out'
$work = Join-Path $Media 'short-sound'
New-Item -ItemType Directory -Force -Path $owner, $work | Out-Null

for ($loop = 1; $loop -le $loopCount; $loop++) {
    $midi = Join-Path $LoopFolder "Loop$loop.mid"
    if (-not (Test-Path -LiteralPath $midi)) { throw "Missing: $midi" }
    & pwsh -NoProfile -NonInteractive -File (Join-Path $Pipeline 'run-idle.ps1') $FluidSynth -ni -q -g 0.5 -r 48000 `
        -F (Join-Path $owner "loop$loop-raw.wav") $SoundBank $midi
}

for ($video = 1; $video -le 2 * $loopCount; $video++) {
    $loop = (($video - 1) % $loopCount) + 1
    $length = $LoopSeconds[$loop - 1]
    $raw = Join-Path $owner "loop$loop-raw.wav"
    $passes = [math]::Ceiling($VideoSeconds / $length)
    $inputs = @()
    $labels = ''
    $filters = @()
    for ($pass = 0; $pass -lt $passes; $pass++) {
        $inputs += @('-i', $raw)
        $delay = [int][math]::Round($pass * $length * 1000)
        $filters += "[$pass]adelay=$($delay)|$($delay)[pass$pass]"
        $labels += "[pass$pass]"
    }
    $fadeStart = $VideoSeconds - 2.5
    $filters += "$($labels)amix=inputs=$($passes):normalize=0:duration=longest,atrim=0:$VideoSeconds,afade=t=in:d=0.3,afade=t=out:st=$($fadeStart):d=2.5[mixed]"
    $name = 'tiktok-{0:00}' -f $video
    $mix = Join-Path $work "$name-mix.wav"
    $sound = Join-Path $work "$name.wav"
    Invoke-Ffmpeg (@('-threads', '2') + $inputs + @('-filter_complex', ($filters -join ';'), '-map', '[mixed]', '-ar', '48000', '-ac', '2', $mix)) | Out-Null
    Export-NormalizedSound -InputPath $mix -OutputPath $sound
    $source = Join-Path $out "$name.mp4"
    $result = Join-Path $work "$name.mp4"
    Invoke-Ffmpeg @('-i', $source, '-i', $sound, '-map', '0:v', '-map', '1:a', '-c:v', 'copy', '-c:a', 'aac', '-b:a', '160k',
        '-ar', '48000', '-t', "$VideoSeconds", '-movflags', '+faststart', $result) | Out-Null
    Move-Item -LiteralPath $result -Destination $source -Force
    Write-Output "$name.mp4: Loop$loop ($passes passes)"
}
Remove-Item -LiteralPath $work -Recurse -Force

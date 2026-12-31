#Requires -Version 7
# Writes <media>/frames/210-index.json: per video its story folder, frames, the events (moves, clicks with their boxes, keys, marks, scene starts) the
# renderer needs, the facts of the run ({songs}, {time} ...) and its sound files. Shorts and the trailer that reuse a how-to story list the story and its scenes
# ("uses") instead of frames of their own. Run: pwsh -NoProfile -File make-index210.ps1
[CmdletBinding()]
param([string]$Media = (Join-Path $env:TEMP 'claude/ss-media'))
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$framesFolder = Join-Path $Media 'frames'

# Stories of their own, in the order of the plan (the video each one is; shorts marked short-).
$ownStories = [ordered]@{
    'howto-retune' = 'how-to 1'; 'howto-transpose' = 'how-to 2'; 'howto-practice-speed' = 'how-to 3'; 'howto-practice-parts' = 'how-to 4'
    'howto-print-tab' = 'how-to 5'; 'howto-midi-to-tab' = 'how-to 6'; 'howto-backing-track' = 'how-to 7'; 'howto-editor-typing' = 'how-to 8'
    'howto-editor-tools' = 'how-to 9'; 'howto-piano-roll' = 'how-to 10'; 'howto-play-along' = 'how-to 11'; 'howto-audio-addon' = 'how-to 12'
    'short-bass-only' = 'short 10'; 'short-fade-parts' = 'short 02'; 'web-run-demo' = 'website run demo'; 'web-catalog' = 'website catalog-16x9'
}
# Shorts and the trailer cut from the how-to stories: video -> story and the scenes it uses (the renderer picks the frames of those scenes).
$reused = [ordered]@{
    'short-01-retune' = @{ story = 'howto-retune'; scenes = @('folder', 'preset', 'process', 'result-tab') }
    'short-03-print-tab' = @{ story = 'howto-print-tab'; scenes = @('folder', 'preset', 'process', 'results') }
    'short-04-transpose' = @{ story = 'howto-transpose'; scenes = @('folder', 'preset', 'process', 'riff-in-c') }
    'short-05-midi-to-tab' = @{ story = 'howto-midi-to-tab'; scenes = @('folder', 'preset', 'process', 'results') }
    'short-06-practice-speed' = @{ story = 'howto-practice-speed'; scenes = @('preset', 'process', 'file-70', 'file-100') }
    'short-07-pull-me-under' = @{ story = 'howto-practice-parts'; scenes = @('folder', 'preset', 'process', 'results') }
    'short-08-bleed' = @{ story = 'howto-practice-parts'; scenes = @('bleed-folder', 'bleed-preset', 'bleed-process', 'bleed-results') }
    'short-09-backing-track' = @{ story = 'howto-backing-track'; scenes = @('folder', 'preset', 'process', 'result-open') }
    'short-11-typing' = @{ story = 'howto-editor-typing'; scenes = @('new-song', 'typing', 'typed-sound') }
    'short-12-fretboard' = @{ story = 'howto-editor-typing'; scenes = @('fretboard', 'fret-clicks') }
    'short-13-voices' = @{ story = 'howto-editor-tools'; scenes = @('open', 'merge-voices') }
    'short-14-piano-roll' = @{ story = 'howto-piano-roll'; scenes = @('open', 'tab-and-split', 'roll-controls') }
    'short-15-fuller-sound' = @{ story = 'howto-backing-track'; scenes = @('sound-settings') }
    'short-16-export-as-audio' = @{ story = 'howto-backing-track'; scenes = @('export-whole-song') }
    'short-17-tuner' = @{ story = 'howto-play-along'; scenes = @('tuner') }
    'short-18-play-along' = @{ story = 'howto-play-along'; scenes = @('open', 'add-audio-menu', 'loop') }
    'trailer' = @{ story = ''; scenes = @(); note = 'cut from the how-to stories in the order of the plan table; no frames of its own' }
}

function Read-JsonFile([string]$Path) { if (Test-Path -LiteralPath $Path) { return Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable } return $null }

$index = [ordered]@{ made = (Get-Date -Format o); videos = [ordered]@{} }
foreach ($name in $ownStories.Keys) {
    $folder = Join-Path $framesFolder "210-$name"
    $entry = [ordered]@{ video = $ownStories[$name]; storyFolder = $folder; state = 'not captured' }
    if (Test-Path -LiteralPath (Join-Path $folder 'scene.json')) {
        $scene = Read-JsonFile (Join-Path $folder 'scene.json')
        $facts = Read-JsonFile (Join-Path $folder 'facts.json')
        $sounds = Read-JsonFile (Join-Path $folder 'sounds.json')
        $state = if (Test-Path -LiteralPath (Join-Path $folder 'complete.txt')) { 'complete' } elseif (Test-Path -LiteralPath (Join-Path $folder 'incomplete.txt')) { 'incomplete (a scene failed, see facts)' } else { 'partial' }
        $entry.state = $state
        $entry.width = $scene.width
        $entry.height = $scene.height
        $entry.frameCount = @($scene.frames).Count
        $entry.frames = @($scene.frames)
        $entry.events = @($scene.events)
        $entry.sceneNames = @($scene.events | Where-Object { $_.kind -eq 'scene' } | ForEach-Object { $_.text })
        $entry.clickBoxes = @($scene.events | Where-Object { $_.kind -eq 'click' })
        $entry.facts = $facts
        $entry.sounds = @($sounds | Where-Object { $_ })
        $entry.extraPictures = @(Get-ChildItem -LiteralPath $folder -Filter '*.png' | Where-Object { $_.Name -notmatch '^\d{6}\.png$' } | ForEach-Object FullName)
    }
    $index.videos[$name] = $entry
}
foreach ($name in $reused.Keys) {
    $index.videos[$name] = [ordered]@{ video = $name; uses = $reused[$name]; state = 'cut from another story' }
}
$target = Join-Path $framesFolder '210-index.json'
$index | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $target -Encoding utf8NoBOM
Write-Output "index: $target"
foreach ($name in $index.videos.Keys) {
    $entry = $index.videos[$name]
    $frameText = if ($entry.Contains('frameCount')) { "$($entry.frameCount) frames, $(@($entry.sounds).Count) sounds" } else { '' }
    Write-Output ("{0,-28} {1} {2}" -f $name, $entry.state, $frameText)
}

#Requires -Version 7
# The demo video (about 64 s) from one real run (capture-real-run.ps1) and one part playing (capture-playback.ps1):
# the three steps, the first seconds of processing with a live timer, a cut to the last seconds, the result with the
# run's total time, the whole part playing in the app with its own sound (the music fades out under it and back in
# after it), then the feature pages. Writes ScoreShaper-demo-16x9.mp4 and -9x16.mp4.
# Music: the owner's loop (loop.wav, the owner's MIDI rendered by FluidSynth), repeated on its bar lines for the whole video.
# Dot-source with -DefineOnly to load the functions without building.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$OutputFolder = (Join-Path $env:TEMP 'claude/ss-media/out'),
    [string]$ReleaseImages = (Join-Path $PSScriptRoot '../../../Dev/ScoreShaper/ScoreShaper/release/images'),
    [string]$SoundFolder = (Join-Path $env:TEMP 'claude/ss-media/audio/owner'),
    # Seconds of one bar of the music (4 beats at 165 BPM) and the length of the loop in bars.
    [double]$BarSeconds = 4 * 60 / 165,
    [int]$LoopBars = 16,
    # How much of the start and of the end of the run the video shows, in seconds.
    [double]$LiveSeconds = 7,
    [double]$TailSeconds = 4,
    # Each page of the preset list (11 pages show all 40 jobs).
    [double]$ListPageSeconds = 0.5,
    # The playback scene starts this long before the app's sound and lasts this long after the part's last note.
    [double]$PlayLeadSeconds = 0.3,
    [double]$PlayTailSeconds = 1,
    [switch]$DefineOnly
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'video-lib.ps1')

Write-Verbose "music from $SoundFolder at $BarSeconds s per bar, loop of $LoopBars bars"
$script:TimerFont = 'C\:/Windows/Fonts/segoeuib.ttf'
$script:MusicLevel = 0.8

function Format-RunTime {
    param([double]$Seconds)
    $whole = [math]::Floor($Seconds)
    $hours = [math]::Floor($whole / 3600)
    if ($hours -gt 0) { return '{0}:{1:00}:{2:00}' -f $hours, [math]::Floor(($whole % 3600) / 60), ($whole % 60) }
    return '{0}:{1:00}' -f [math]::Floor($whole / 60), ($whole % 60)
}

function Format-RunTimeWord {
    # "51 min 20 s" for captions.
    param([double]$Seconds)
    $whole = [math]::Floor($Seconds)
    $minutes = [math]::Floor($whole / 60)
    if ($minutes -eq 0) { return "$whole s" }
    return '{0} min {1} s' -f $minutes, ($whole % 60)
}

function Get-TimerFilter {
    # drawtext filters for the timer box: a segment either counts (shows From + time since Start) or shows Fixed.
    # The text goes through small text files, so only drawtext's own %{...} syntax is needed, no filter escaping.
    param([string]$Format, [object[]]$Segments, [Parameter(Mandatory)][string]$WorkFolder)
    New-Item -ItemType Directory -Force -Path $WorkFolder | Out-Null
    $isTall = $Format -eq '9x16'
    $fontSize = if ($isTall) { 60 } else { 52 }
    $position = if ($isTall) { 'x=(w-tw)/2:y=1420' } else { 'x=w-tw-70:y=h-th-60' }
    $filters = for ($index = 0; $index -lt $Segments.Count; $index++) {
        $segment = $Segments[$index]
        $text = if ($segment.ContainsKey('Fixed')) { "Total time $(Format-RunTime $segment.Fixed)" }
        else {
            # Invariant culture: a comma as decimal sign would break FFmpeg's expressions.
            $elapsed = [string]::Format([cultureinfo]::InvariantCulture, '(t-{0}+{1})', $segment.Start, $segment.From)
            $seconds = "%{eif:mod(floor($elapsed),60):d:2}"
            if ($segment.From + $segment.End - $segment.Start -ge 3600) {
                # h:mm:ss, as Format-RunTime writes the total.
                "Processing time %{eif:floor($elapsed/3600):d}:%{eif:mod(floor($elapsed/60),60):d:2}:$seconds"
            }
            else { "Processing time %{eif:floor($elapsed/60):d}:$seconds" }
        }
        $textPath = Join-Path $WorkFolder "timer-$Format-$index.txt"
        Set-Content -LiteralPath $textPath -Value $text -NoNewline -Encoding utf8NoBOM
        $escapedPath = ($textPath -replace '\\', '/') -replace ':', '\:'
        # From Start up to, not including, End: at a switch only the next segment's text shows.
        "drawtext=fontfile='$script:TimerFont':textfile='$escapedPath':fontsize=$($fontSize):fontcolor=0xF5C518:" +
            "box=1:boxcolor=0x031526@0.92:boxborderw=18:$($position):enable='gte(t,$($segment.Start))*lt(t,$($segment.End))'"
    }
    return $filters -join ','
}

function Get-VolumeExpression {
    # A piecewise straight line through the (Time, Level) points, for FFmpeg's volume filter with eval=frame.
    param([object[]]$Points)
    $expression = "$($Points[-1].Level)"
    for ($index = $Points.Count - 2; $index -ge 0; $index--) {
        $from = $Points[$index]
        $to = $Points[$index + 1]
        $line = [string]::Format([cultureinfo]::InvariantCulture, '{0}+({1}-{0})*(t-{2})/({3}-{2})', $from.Level, $to.Level, $from.Time, $to.Time)
        $expression = "if(lt(t,$($to.Time)),$line,$expression)"
    }
    return "if(lt(t,$($Points[0].Time)),$($Points[0].Level),$expression)"
}

function Get-MusicPiece {
    # Where each copy of the loop starts: from 0 up to -FirstUntil, then again from its first bar at -SecondFrom up to
    # -Until. Each copy keeps its own ring-out, which runs under the next one as in a live band.
    param([double]$FirstUntil, [double]$SecondFrom, [double]$Until)
    $loopSeconds = $LoopBars * $BarSeconds
    for ($start = 0.0; $start -lt $FirstUntil; $start += $loopSeconds) { @{ File = 'loop'; Start = $start; Group = 'first' } }
    for ($start = $SecondFrom; $start -lt $Until; $start += $loopSeconds) { @{ File = 'loop'; Start = $start; Group = 'second' } }
}

function Export-RunSoundTrack {
    # The music (fades out for the playback and starts again after it), the part's own sound under the playback
    # (whole, only its ring-out faded), ticks on the clicks, then -14 LUFS.
    param([double]$Seconds, [double]$PlayStart, [double]$PlayEnd, [double]$PartSoundStart,
        [double[]]$ClickTimes, [string]$TickPath, [string]$OutputPath)
    $level = $script:MusicLevel
    $pieces = @(Get-MusicPiece -FirstUntil $PlayStart -SecondFrom $PlayEnd -Until $Seconds)
    $inputs = @()
    $filters = @()
    $labels = @{ first = ''; second = '' }
    for ($index = 0; $index -lt $pieces.Count; $index++) {
        $inputs += @('-i', (Join-Path $SoundFolder "$($pieces[$index].File).wav"))
        $delay = [int]($pieces[$index].Start * 1000)
        $filters += "[$index]adelay=$($delay)|$($delay)[piece$index]"
        $labels[$pieces[$index].Group] += "[piece$index]"
    }
    $firstCount = @($pieces | Where-Object Group -eq 'first').Count
    $secondCount = $pieces.Count - $firstCount
    $first = Get-VolumeExpression -Points @(
        @{ Time = 0; Level = 0 }, @{ Time = 0.15; Level = $level }
        @{ Time = $PlayStart - 0.8; Level = $level }, @{ Time = $PlayStart; Level = 0 })
    $second = Get-VolumeExpression -Points @(@{ Time = $PlayEnd; Level = 0 }, @{ Time = $PlayEnd + 0.3; Level = $level })
    $filters += "$($labels.first)amix=inputs=$($firstCount):normalize=0:duration=longest,volume='$first':eval=frame[first]"
    $filters += "$($labels.second)amix=inputs=$($secondCount):normalize=0:duration=longest,volume='$second':eval=frame[second]"
    $partIndex = $pieces.Count
    $partLength = $PlayEnd - $PartSoundStart
    $partDelay = [int]($PartSoundStart * 1000)
    $inputs += @('-i', (Join-Path $SoundFolder 'part.wav'))
    $filters += "[$partIndex]atrim=0:$partLength,afade=t=out:st=$($partLength - 0.4):d=0.4,adelay=$($partDelay)|$($partDelay)[part]"
    $mixLabels = '[first][second][part]'
    for ($index = 0; $index -lt $ClickTimes.Count; $index++) {
        $inputs += @('-i', $TickPath)
        $delay = [int]($ClickTimes[$index] * 1000)
        $filters += "[$($partIndex + 1 + $index)]adelay=$($delay)|$($delay)[tick$index]"
        $mixLabels += "[tick$index]"
    }
    $filters += "$($mixLabels)amix=inputs=$($ClickTimes.Count + 3):normalize=0:duration=longest,atrim=0:$Seconds,afade=t=out:st=$($Seconds - 2.5):d=2.5[mixed]"
    $work = "$OutputPath.mix.wav"
    Invoke-Ffmpeg (@('-threads', '2') + $inputs + @('-filter_complex', ($filters -join ';'), '-map', '[mixed]', '-ar', '48000', '-ac', '2', $work)) | Out-Null
    Export-NormalizedSound -InputPath $work -OutputPath $OutputPath
    Remove-Item -LiteralPath $work
}

function Get-TimedFrameScene {
    # Frames named <prefix><milliseconds> between two times, each shown until the next one, the last one until
    # -UntilMilliseconds. Returns the scenes.
    param([object[]]$Frames, [double]$FromMilliseconds, [double]$UntilMilliseconds, [string]$Caption, [hashtable]$Extra = @{})
    $chosen = @($Frames | Where-Object { $_.Milliseconds -ge $FromMilliseconds -and $_.Milliseconds -lt $UntilMilliseconds })
    for ($index = 0; $index -lt $chosen.Count; $index++) {
        $next = if ($index -lt $chosen.Count - 1) { $chosen[$index + 1].Milliseconds } else { $UntilMilliseconds }
        $from = if ($index -eq 0) { $FromMilliseconds } else { $chosen[$index].Milliseconds }
        @{ Caption = $Caption; Frame = $chosen[$index].Frame; Seconds = ($next - $from) / 1000 } + $Extra
    }
}

function Get-TimedFrame {
    # The frames of a folder named <prefix><digits>.png, with their times.
    param([string]$Folder, [string]$Prefix)
    $folderName = Split-Path $Folder -Leaf
    Get-ChildItem -LiteralPath $Folder -Filter "$Prefix*.png" | Where-Object { $_.BaseName -match "^$Prefix\d+$" } | Sort-Object Name |
        ForEach-Object { [pscustomobject]@{ Frame = "$folderName/$($_.BaseName)"; Milliseconds = [double]($_.BaseName.Substring($Prefix.Length)) } }
}

function Get-PlayCursorX {
    # The x of the dark play cursor in the notes strip of one frame (window pixels), or -1 if none is found.
    param([string]$Path, [hashtable]$Strip)
    $bitmap = [Drawing.Bitmap]::new($Path)
    try {
        for ($x = $Strip.Left; $x -le $Strip.Right; $x++) {
            $darkRows = @($Strip.Rows | Where-Object {
                    $pixel = $bitmap.GetPixel($x, $_)
                    $pixel.R -lt 90 -and $pixel.G -lt 90 -and $pixel.B -lt 90 })
            if ($darkRows.Count -ge 3) { return $x }
        }
        return -1
    }
    finally { $bitmap.Dispose() }
}

function Measure-PartPlay {
    # When the app's sound started (milliseconds after the Play click) and how long the part is: the play cursor stands
    # at the strip's left edge until then and crosses the whole strip at a steady speed, so the line through the first
    # and last moving frames gives both.
    param([object[]]$Frames, [string]$FramesRoot, [hashtable]$Strip)
    Add-Type -AssemblyName System.Drawing
    # Only the first pass of the cursor: it stops at the strip's end or jumps back when the part loops.
    $moving = [Collections.Generic.List[object]]::new()
    foreach ($frame in $Frames) {
        $x = Get-PlayCursorX -Path (Join-Path $FramesRoot "$($frame.Frame).png") -Strip $Strip
        if ($x -le $Strip.Left + 2) { continue }
        if ($x -ge $Strip.Right - 2 -or ($moving.Count -gt 0 -and $x -lt $moving[-1].X)) { break }
        $moving.Add([pscustomobject]@{ Milliseconds = $frame.Milliseconds; X = $x })
    }
    if ($moving.Count -lt 2) { throw 'The play cursor does not move in the playback frames.' }
    $first = $moving[0]
    $last = $moving[-1]
    $pixelsPerMillisecond = ($last.X - $first.X) / ($last.Milliseconds - $first.Milliseconds)
    return @{
        StartMilliseconds = $first.Milliseconds - ($first.X - $Strip.Left) / $pixelsPerMillisecond
        LengthMilliseconds = ($Strip.Right - $Strip.Left) / $pixelsPerMillisecond
    }
}

if ($DefineOnly) { return }

$current = [Diagnostics.Process]::GetCurrentProcess()
$current.PriorityClass = [Diagnostics.ProcessPriorityClass]::Idle
$framesRoot = Join-Path $Media 'frames'
$stillsRoot = Join-Path $Media 'stills'
New-Item -ItemType Directory -Force -Path $stillsRoot, $OutputFolder | Out-Null
foreach ($name in 'screenshot-2-split', 'screenshot-3-tracks', 'screenshot-4-duplicates', 'screenshot-5-pitch', 'screenshot-6-library', 'screenshot-7-sheet') {
    Copy-Item -LiteralPath (Join-Path $ReleaseImages "$name.png") -Destination (Join-Path $stillsRoot "$name.png") -Force
}

$run = Get-Content -LiteralPath (Join-Path $framesRoot 'real-run/run.json') -Raw | ConvertFrom-Json
# The timer follows the app's own clock (its "Total time"), which starts this long after the capture's clock. Without
# that figure (runs of an hour or more show no seconds) it follows the capture's clock.
$appSecondsProperty = $run.PSObject.Properties['AppSeconds']
if ($appSecondsProperty -and $null -ne $appSecondsProperty.Value) {
    $runSeconds = $appSecondsProperty.Value
    $appClockStart = $run.RunMilliseconds - $runSeconds * 1000
}
else {
    $runSeconds = [math]::Round($run.RunMilliseconds / 1000)
    $appClockStart = 0
}
# "17,377 parts from 1,234 songs" (the app writes the numbers without separators).
$title = $run.Title -replace '\d{4,}', { ([int]$_.Value).ToString('N0', [cultureinfo]::InvariantCulture) }
$songCount = if ($title -match 'from ([\d,]+) songs?') { $Matches[1] } else { throw "No song count in '$title'." }
$runFrames = @(Get-TimedFrame -Folder (Join-Path $framesRoot 'real-run') -Prefix 'run-')
$playFrames = @(Get-TimedFrame -Folder (Join-Path $framesRoot 'playback') -Prefix 'play-')
$liveEnd = $appClockStart + $LiveSeconds * 1000
$tailStart = [math]::Max($run.RunMilliseconds - $TailSeconds * 1000, $liveEnd)
$settingsColumn = @{ x = 0; y = 40; width = 1000; height = 1000 }
$sheetTop = @{ x = 0; y = 0; width = 909; height = 420 }
# Window pixels of the 1936x1168 frames. In 16:9 the playback scenes show the whole results pane at about its own
# size (the parts, the selected part's details, the Now playing bar with its cursor and time), down to just above the
# Play button's tooltip; on a phone the Now playing bar. The preset list scenes show the left column with the open
# list. The results title on a phone.
$playerPane = @{ x = 485; y = 200; width = 1420; height = 902 }
$playerFocus9x16 = @{ x = 617; y = 1040; width = 686; height = 60 }
$playerScene = @{ Focus = $playerPane; Mode = 'fit'; Focus9x16 = $playerFocus9x16; Mode9x16 = 'zoom' }
$leftColumn = @{ x = 16; y = 100; width = 456; height = 660 }
$resultsTitle9x16 = @{ x = 490; y = 100; width = 720; height = 200 }

$jobsCaption = '2. Choose one of 40 ready-made jobs'
# The whole preset list at a few scroll places (Save-PresetListFrame), cut without a blend (the lines would overlap),
# then the chosen job.
$jobList = @(Get-ChildItem -LiteralPath (Join-Path $framesRoot 'real-run') -Filter 'real-2-all-*.png' |
        Sort-Object { [int]($_.BaseName -replace '^real-2-all-', '') } |
        ForEach-Object { @{ Caption = $jobsCaption; Frame = "real-run/$($_.BaseName)"; Seconds = $ListPageSeconds; Highlight = $false; Focus = $leftColumn; Mode = 'fit'; Cut = $true } })
if ($jobList.Count -eq 0) { throw 'No preset list frames (real-2-all-*) in the real run.' }
$jobList[0].Click = $true
$jobList[0].Cut = $false
$opening = @(
    @{ Caption = "$songCount songs split into practice parts in $(Format-RunTimeWord $runSeconds)"; Frame = 'real-run/real-5-done'; Mode = 'full'; Highlight = $false; Seconds = 4; Focus9x16 = $resultsTitle9x16 }
    @{ Caption = '1. Choose your songs folder'; Frame = 'real-run/real-1-folder'; Seconds = 3.5; Click = $true }
) + $jobList + @(
    @{ Caption = $jobsCaption; Frame = 'real-run/real-2-c-chosen'; Seconds = 1.5; Focus = $leftColumn; Mode = 'fit' }
    @{ Caption = '3. Press Process'; Frame = 'real-run/real-3-process'; Seconds = 3; Click = $true }
)
$live = @(Get-TimedFrameScene -Frames $runFrames -FromMilliseconds $appClockStart -UntilMilliseconds $liveEnd -Caption "Processing $songCount songs (real time)" -Extra @{ Mode = 'full' })
$tail = @(Get-TimedFrameScene -Frames $runFrames -FromMilliseconds $tailStart -UntilMilliseconds $run.RunMilliseconds -Caption 'The last seconds of the run' -Extra @{ Mode = 'full' })
$result = @(
    @{ Caption = "Done: $title"; Frame = 'real-run/real-5-done'; Mode = 'full'; Highlight = $false; Seconds = 4; Focus9x16 = $resultsTitle9x16 }
    @{ Caption = 'Choose a part and press Play'; Frame = 'playback/play-0-selected'; Seconds = 2.5; Click = $true } + $playerScene
)
# The notes strip of the Now playing bar (window pixels) and the rows where its play cursor is looked for.
$notesStrip = @{ Left = 749; Right = 1771; Rows = @(1060, 1070, 1080, 1090) }
$partPlay = Measure-PartPlay -Frames $playFrames -FramesRoot $framesRoot -Strip $notesStrip
Write-Output ("the part's sound started {0:0} ms after Play and lasts {1:0} ms" -f $partPlay.StartMilliseconds, $partPlay.LengthMilliseconds)
$playFrom = $partPlay.StartMilliseconds - $PlayLeadSeconds * 1000
$playUntil = $partPlay.StartMilliseconds + $partPlay.LengthMilliseconds + $PlayTailSeconds * 1000
$lastPlayFrame = ($playFrames | Select-Object -Last 1).Milliseconds
if ($lastPlayFrame -lt $playUntil - 500) { throw "The playback frames end at $lastPlayFrame ms, before the part ends; capture with a longer -PlaySeconds." }
$playback = @(Get-TimedFrameScene -Frames $playFrames -FromMilliseconds $playFrom -UntilMilliseconds $playUntil `
        -Caption 'Playback of the part' -Extra (@{ Highlight = $false } + $playerScene))
$features = @(
    @{ Caption = 'Split by sections, bars, beats or repeats'; Image = 'screenshot-2-split'; Focus = $settingsColumn; Seconds = 2.5 }
    @{ Caption = 'Choose which tracks to keep'; Image = 'screenshot-3-tracks'; Focus = $settingsColumn; Seconds = 2.5 }
    @{ Caption = 'Leave out repeated parts'; Image = 'screenshot-4-duplicates'; Focus = $settingsColumn; Seconds = 2.5 }
    @{ Caption = 'Transpose or retune'; Image = 'screenshot-5-pitch'; Focus = $settingsColumn; Seconds = 2.5 }
    @{ Caption = 'Print notes and tab'; Image = 'screenshot-7-sheet'; Focus = $sheetTop; Seconds = 2.5 }
    @{ Caption = 'Catalog of all your songs'; Image = 'screenshot-6-library'; Focus = $settingsColumn; Seconds = 2.5 }
    @{ End = $true; Seconds = 3.5 }
)
$scenes = $opening + $live + $tail + $result + $playback + $features

# Scene start times (the stills keep their given lengths; Export-Video's cross-fades overlap the joins).
$time = 0.0
$clickTimes = @()
foreach ($scene in $scenes) {
    $scene.Start = $time
    if ($scene.ContainsKey('Click')) { $clickTimes += $time + 0.35 }
    $time += $scene.Seconds
}
$total = $time
$timerSegments = @(
    @{ Start = $live[0].Start; End = $tail[0].Start; From = 0 }
    @{ Start = $tail[0].Start; End = $result[0].Start; From = ($tailStart - $appClockStart) / 1000 }
    @{ Start = $result[0].Start; End = $result[0].Start + $result[0].Seconds; Fixed = $runSeconds }
)
$playStart = $playback[0].Start
$playEnd = $features[0].Start
$partSoundStart = $playStart + $PlayLeadSeconds
$tickPath = Join-Path $Media 'audio/tick.wav'
if (-not (Test-Path -LiteralPath $tickPath)) {
    Invoke-Ffmpeg @('-f', 'lavfi', '-i', 'aevalsrc=0.35*sin(2*PI*1800*t)*exp(-45*t):s=48000:d=0.12', '-ac', '2', $tickPath) | Out-Null
}
$sound = Join-Path $Media 'video-stills/run-demo-sound.wav'
New-Item -ItemType Directory -Force -Path (Split-Path $sound -Parent) | Out-Null
Export-RunSoundTrack -Seconds $total -PlayStart $playStart -PlayEnd $playEnd -PartSoundStart $partSoundStart `
    -ClickTimes $clickTimes -TickPath $tickPath -OutputPath $sound

foreach ($format in '16x9', '9x16') {
    $stillFolder = Join-Path $Media "video-stills/run-demo/$format"
    Remove-Item -LiteralPath $stillFolder -Recurse -Force -ErrorAction Ignore
    $stills = for ($index = 0; $index -lt $scenes.Count; $index++) {
        $scene = $scenes[$index]
        $path = Join-Path $stillFolder ('{0:000}.png' -f $index)
        if ($scene.ContainsKey('End')) { Export-EndCardStill -Format $format -Text 'Free demo, link in description' -OutputPath $path }
        else { Export-SceneStill -Scene $scene -Format $format -FramesRoot $framesRoot -StillsRoot $stillsRoot -OutputPath $path }
        [pscustomobject]@{ Path = $path; Seconds = $scene.Seconds; Cut = [bool]$scene['Cut'] }
    }
    $timer = Get-TimerFilter -Format $format -Segments $timerSegments -WorkFolder (Join-Path $Media 'check')
    $length = Export-Video -Stills $stills -Sound $sound -OutputPath (Join-Path $OutputFolder "ScoreShaper-demo-$format.mp4") -ExtraFilter $timer
    Write-Output "ScoreShaper-demo-$format.mp4: $length s (run $(Format-RunTime $runSeconds), $songCount songs)"
}

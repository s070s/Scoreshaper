#Requires -Version 7
# Makes every store video from the frames of capture-stories.ps1 and capture-shots.ps1: the five how-to videos
# (16x9, 9x16, thumbnail, .srt), the site's catalog video, the ten TikTok/Reels videos and
# the short loop (demo-loop.mp4 and demo-loop.gif). Captions come from release/STORE-LISTING.md 9c and
# docs/SHORT-VIDEO.md. Runs at idle priority on two cores so a game or other work on the PC keeps its speed.
# -Only limits the run to some videos (names as in $videos, comma-separated).
# -Renderer Remotion makes the 16x9 and 9x16 videos with Remotion (remotion-lib.ps1: gliding camera, cursor, animated
# captions); the loop video and the GIF always come from FFmpeg stills. The default, Ffmpeg, joins still pictures.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$OutputFolder = (Join-Path $env:TEMP 'claude/ss-media/out'),
    [string]$Only = '',
    [ValidateSet('Ffmpeg', 'Remotion')][string]$Renderer = 'Ffmpeg'
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'video-lib.ps1')
. (Join-Path $PSScriptRoot 'remotion-lib.ps1')

# The last two processor cores (one on a single-core PC); FFmpeg started from here inherits them.
$coreCount = [Environment]::ProcessorCount
$IdleCoreMask = if ($coreCount -ge 2) { ([int64]3) -shl ($coreCount - 2) } else { [int64]1 }
$current = [Diagnostics.Process]::GetCurrentProcess()
$current.PriorityClass = [Diagnostics.ProcessPriorityClass]::Idle
$current.ProcessorAffinity = [IntPtr]$IdleCoreMask

$framesRoot = Join-Path $Media 'frames'
$stillsRoot = Join-Path $Media 'stills'
$wav = Join-Path $Media 'audio/wav'
# Captions use the arrow sign, written as a character code so this file stays plain ASCII.
$arrow = [char]0x2192
$youTubeEnd = 'Free demo, link in description'
$phoneEnd = 'Free demo, link in profile'
# Bar 31 (the chorus) of the demo song Test Track 01 at 96 BPM; the other songs' chorus starts likewise.
$chorusSeconds = 75
# The top of a sheet picture: title and the first lines of notes and tab.
$sheetTop = @{ x = 0; y = 0; width = 909; height = 420 }

function Get-StepScene {
    # Steps 1 to 3 of a story: the songs folder, the preset list (closed, open with the search words, chosen), Process.
    param([string]$Story, [string]$FolderCaption, [string]$PresetCaption, [double[]]$Seconds)
    return @(
        @{ Caption = $FolderCaption; Frame = "$Story/$Story-1-folder"; Seconds = $Seconds[0]; Click = $true }
        @{ Caption = $PresetCaption; Frame = "$Story/$Story-2-a-button"; Seconds = $Seconds[1]; Click = $true }
        @{ Caption = $PresetCaption; Frame = "$Story/$Story-2-b-list"; Seconds = $Seconds[2]; Click = $true }
        @{ Caption = $PresetCaption; Frame = "$Story/$Story-2-c-chosen"; Seconds = $Seconds[3] }
        @{ Caption = '3  Press Process'; Frame = "$Story/$Story-3-process"; Seconds = $Seconds[4]; Click = $true }
    )
}

function Get-HowToVideo {
    param([string]$Story, [hashtable]$Hook, [string]$FolderCaption = '1  Pick your songs folder', [string]$PresetCaption,
        [object[]]$After, [string]$Words, [hashtable]$Thumbnail, [string]$Music, [double]$Offset)
    $scenes = @($Hook + @{ Seconds = 5 }) + (Get-StepScene -Story $Story -FolderCaption $FolderCaption -PresetCaption $PresetCaption -Seconds 5, 1.5, 3, 1.5, 4) +
        $After + @(@{ End = $true; Seconds = 2 })
    return @{ Name = "howto-$Story"; Formats = @('16x9', '9x16'); Scenes = $scenes; EndText = $youTubeEnd; Music = $Music; Offset = $Offset
        Subtitles = $true; Words = $Words; Thumbnail = $Thumbnail }
}

function Get-ShortVideo {
    param([string]$Number, [string]$Story, [hashtable]$Hook, [string]$FolderCaption = '1  Pick the folder', [string]$PresetCaption,
        [hashtable]$Result, [string]$Music, [double]$Offset)
    $scenes = @($Hook + @{ Seconds = 2.5 }) + (Get-StepScene -Story $Story -FolderCaption $FolderCaption -PresetCaption $PresetCaption -Seconds 2.5, 0.75, 1.5, 0.75, 2.5) +
        @($Result + @{ Seconds = 4.5 }) + @(@{ End = $true; Seconds = 2.5 })
    return @{ Name = "tiktok-$Number"; Formats = @('9x16'); Scenes = $scenes; EndText = $phoneEnd; Music = $Music; Offset = $Offset; Single = $true }
}

$videos = @(
    Get-HowToVideo -Story 'transpose' -PresetCaption '2  Pick the preset: Songs moved to C/Am' -Words 'Whole folder: C/Am' `
        -Hook @{ Caption = 'A whole folder moved to C/Am in one click'; Frame = 'transpose/transpose-5-done'; Mode = 'full' } `
        -After @(
            @{ Caption = 'Every note is checked'; Frame = 'transpose/transpose-4-running'; Mode = 'full'; Seconds = 3 }
            @{ Caption = 'Every song is in C/Am now: same riff, new key'; Frame = 'transpose/transpose-5-done'; Mode = 'full'; Seconds = 6 }
        ) -Thumbnail @{ Frame = 'transpose/transpose-5-done' } -Music (Join-Path $wav 'cam.wav') -Offset $chorusSeconds
    Get-HowToVideo -Story 'retune' -PresetCaption '2  Pick the preset: Songs retuned to Drop D' -Words "E standard $arrow Drop D" `
        -Hook @{ Caption = 'Same notes, now written for Drop D'; Image = 'sheet-dropd'; Focus = $sheetTop } `
        -After @(
            @{ Caption = 'Every note keeps its pitch'; Frame = 'retune/retune-4-running'; Mode = 'full'; Seconds = 3 }
            @{ Caption = 'Before: the tab in E standard'; Image = 'sheet-estandard'; Focus = $sheetTop; Seconds = 4 }
            @{ Caption = 'After: Drop D, it sounds the same'; Image = 'sheet-dropd'; Focus = $sheetTop; Seconds = 4 }
        ) -Thumbnail @{ Image = 'sheet-dropd'; Focus = $sheetTop } -Music (Join-Path $wav 'orig.wav') -Offset $chorusSeconds
    Get-HowToVideo -Story 'midi-to-tab' -FolderCaption '1  Pick your folder of MIDI files' -PresetCaption '2  Pick the preset: Whole songs as Guitar Pro files' `
        -Words "MIDI $arrow guitar tab" -Hook @{ Caption = 'A MIDI file turned into guitar tab'; Frame = 'midi-to-tab/midi-to-tab-5-done'; Mode = 'full' } `
        -After @(
            @{ Caption = 'Strings and frets are chosen for you'; Frame = 'midi-to-tab/midi-to-tab-4-running'; Mode = 'full'; Seconds = 3 }
            @{ Caption = 'A Guitar Pro tab for every MIDI song'; Frame = 'midi-to-tab/midi-to-tab-5-done'; Mode = 'full'; Seconds = 7 }
        ) -Thumbnail @{ Frame = 'midi-to-tab/midi-to-tab-5-done'; Focus = @{ x = 490; y = 60; width = 900; height = 480 } } -Music (Join-Path $wav 'test-track-06.wav') -Offset 57
    Get-HowToVideo -Story 'slow-down' -PresetCaption '2  Pick: practice loops at 70, 85, 100%' -Words 'Practice at 70% speed' `
        -Hook @{ Caption = 'Every riff at 70, 85 and 100% speed'; Frame = 'slow-down/slow-down-6-details' } `
        -After @(
            @{ Caption = 'Every loop at three speeds'; Frame = 'slow-down/slow-down-4-running'; Mode = 'full'; Seconds = 4 }
            @{ Caption = '70%, then 85%, then full speed'; Frame = 'slow-down/slow-down-6-details'; Seconds = 6 }
        ) -Thumbnail @{ Frame = 'slow-down/slow-down-6-details'; Focus = @{ x = 500; y = 940; width = 760; height = 100 } } -Music (Join-Path $wav 'speedup.wav') -Offset 0
    Get-HowToVideo -Story 'print-tab' -PresetCaption '2  Pick the preset: Printable practice sheets' -Words 'Print the riff as PDF' `
        -Hook @{ Caption = 'A Guitar Pro riff printed as a PDF sheet'; Image = 'sheet-estandard'; Focus = $sheetTop } `
        -After @(
            @{ Caption = 'Every sheet is checked note by note'; Frame = 'print-tab/print-tab-4-running'; Mode = 'full'; Seconds = 4 }
            @{ Caption = 'A PDF sheet for every part'; Frame = 'print-tab/print-tab-6-details'; Seconds = 6 }
        ) -Thumbnail @{ Image = 'sheet-estandard'; Focus = $sheetTop } -Music (Join-Path $wav 'orig.wav') -Offset $chorusSeconds

    # The site's catalog video (16x9 only, no subtitles or thumbnail).
    @{ Name = 'catalog-16x9'; Formats = @('16x9'); Single = $true; EndText = $youTubeEnd; Music = (Join-Path $wav 'test-track-02.wav'); Offset = 69
        Scenes = @(@{ Caption = 'A list of every song in your folder'; Frame = 'catalog/catalog-5-done'; Mode = 'full'; Seconds = 5 }) +
            (Get-StepScene -Story 'catalog' -FolderCaption '1  Pick your songs folder' -PresetCaption '2  Pick the preset: Catalog of all songs' -Seconds 5, 1.5, 3, 1.5, 4) +
            @(
                @{ Caption = 'No song file is written'; Frame = 'catalog/catalog-4-running'; Mode = 'full'; Seconds = 3 }
                @{ Caption = 'Key, tuning, tempo and level of every song'; Frame = 'catalog/catalog-5-done'; Seconds = 6 }
                @{ End = $true; Seconds = 2 }
            ) }

    Get-ShortVideo -Number '01' -Story 'retune' -PresetCaption '2  Pick Drop D' -Music (Join-Path $wav 'orig.wav') -Offset $chorusSeconds `
        -Hook @{ Caption = 'Tab in E standard? You play Drop D'; Image = 'sheet-estandard'; Focus = $sheetTop } `
        -Result @{ Caption = 'Every note keeps its pitch'; Image = 'sheet-dropd'; Focus = $sheetTop }
    Get-ShortVideo -Number '02' -Story 'parts-4-bars' -PresetCaption '2  Pick 4-bar parts' -Music (Join-Path $wav 'orig.wav') -Offset 150 `
        -Hook @{ Caption = 'Learn the solo 4 bars at a time'; Frame = 'parts-4-bars/parts-4-bars-6-rows' } `
        -Result @{ Caption = 'Every part is its own file'; Frame = 'parts-4-bars/parts-4-bars-6-rows' }
    Get-ShortVideo -Number '03' -Story 'print-tab' -PresetCaption '2  Pick Printable sheets' -Music (Join-Path $wav 'orig.wav') -Offset $chorusSeconds `
        -Hook @{ Caption = 'Stuck on a riff? Print it'; Image = 'sheet-estandard'; Focus = $sheetTop } `
        -Result @{ Caption = 'Notes and tab on one page'; Image = 'sheet-estandard'; Focus = @{ x = 0; y = 0; width = 909; height = 1000 } }
    Get-ShortVideo -Number '04' -Story 'transpose' -PresetCaption '2  Pick: moved to C/Am' -Music (Join-Path $wav 'cam.wav') -Offset $chorusSeconds `
        -Hook @{ Caption = 'Wrong key for the singer? Move the whole folder'; Frame = 'transpose/transpose-5-done' } `
        -Result @{ Caption = 'Every note checked'; Frame = 'transpose/transpose-5-done' }
    Get-ShortVideo -Number '05' -Story 'midi-to-tab' -FolderCaption '1  Pick the folder of MIDI files' -PresetCaption '2  Pick Guitar Pro files' `
        -Music (Join-Path $wav 'test-track-06.wav') -Offset 57 `
        -Hook @{ Caption = "MIDI $arrow guitar tab"; Frame = 'midi-to-tab/midi-to-tab-5-done' } `
        -Result @{ Caption = 'A tab for every song'; Frame = 'midi-to-tab/midi-to-tab-5-done' }
    Get-ShortVideo -Number '06' -Story 'slow-down' -PresetCaption '2  Pick the 70, 85, 100 preset' -Music (Join-Path $wav 'speedup.wav') -Offset 0 `
        -Hook @{ Caption = 'Too fast? Practice at 70%'; Frame = 'slow-down/slow-down-6-details' } `
        -Result @{ Caption = 'Slow to fast, one riff'; Frame = 'slow-down/slow-down-6-details' }
    Get-ShortVideo -Number '07' -Story 'parts-16-bars' -PresetCaption '2  Pick the practice parts preset' -Music (Join-Path $wav 'test-track-02.wav') -Offset 69 `
        -Hook @{ Caption = "12 songs $arrow 28 practice parts"; Frame = 'parts-16-bars/parts-16-bars-5-done' } `
        -Result @{ Caption = 'Repeats left out'; Frame = 'parts-16-bars/parts-16-bars-5-done' }
    Get-ShortVideo -Number '08' -Story 'riffs' -PresetCaption '2  Pick 1-bar riffs' -Music (Join-Path $wav 'test-track-12.wav') -Offset 61 `
        -Hook @{ Caption = 'Your riff library: each riff only once'; Frame = 'riffs/riffs-6-rows' } `
        -Result @{ Caption = 'No repeats'; Frame = 'riffs/riffs-6-rows' }
    Get-ShortVideo -Number '09' -Story 'backing' -PresetCaption '2  Pick: backing track without guitars' -Music (Join-Path $wav 'backing.wav') -Offset $chorusSeconds `
        -Hook @{ Caption = 'Play along: guitars taken out'; Frame = 'backing/backing-6-details' } `
        -Result @{ Caption = 'You are the guitarist'; Frame = 'backing/backing-6-details' }
    Get-ShortVideo -Number '10' -Story 'bass-only' -PresetCaption '2  Pick: bass only' -Music (Join-Path $wav 'bass.wav') -Offset $chorusSeconds `
        -Hook @{ Caption = 'Band practice? Bass part only'; Frame = 'bass-only/bass-only-6-details' } `
        -Result @{ Caption = 'Send it to the bassist'; Frame = 'bass-only/bass-only-6-details' }

    # The 60 s demo (ScoreShaper-demo-*.mp4) is made by make-run-demo.ps1 from a real run.

    # The short silent loop for the site and the itch.io page (GIF and MP4, 800x600).
    @{ Name = 'demo-loop'; Formats = @('loop'); Single = $true; Loop = $true
        Scenes = @(
            @{ Caption = '1. Choose your songs folder'; Frame = 'loop/loop-1-folder'; Seconds = 2.35 }
            @{ Caption = '2. Preview shows the plan'; Frame = 'loop/loop-2q-preview'; Seconds = 2.35 }
            @{ Caption = '3. Done: 96 parts from 12 songs'; Frame = 'loop/loop-6-rows'; Seconds = 2.35 }
            @{ Caption = '4. A printable sheet for every part'; Image = 'sheet-estandard'; Seconds = 2.35 }
        ) }
)

$tickPath = Join-Path $Media 'audio/tick.wav'
if (-not (Test-Path -LiteralPath $tickPath)) {
    Invoke-Ffmpeg @('-f', 'lavfi', '-i', 'aevalsrc=0.35*sin(2*PI*1800*t)*exp(-45*t):s=48000:d=0.12', '-ac', '2', $tickPath) | Out-Null
}
New-Item -ItemType Directory -Force -Path $OutputFolder | Out-Null

# Result frames whose clicked element spans the whole window width (the details line, a part row, the results table)
# get a narrower focus, so their text stays readable: the start of the details line in both formats, and the left
# columns of the table on a phone. Window pixels of the 1936x1168 frames.
$detailsFocus = @{ x = 500; y = 940; width = 760; height = 100 }
$detailsFocusTall = @{ x = 505; y = 940; width = 440; height = 100 }
$tableFocusTall = @{ x = 500; y = 60; width = 520; height = 640 }
foreach ($scene in $videos.Scenes) {
    if (-not $scene.ContainsKey('Frame') -or $scene.ContainsKey('Focus')) { continue }
    if ($scene.Frame -match '-6-details$') {
        $scene.Focus = $detailsFocus
        $scene.Focus9x16 = $detailsFocusTall
    } elseif ($scene.Frame -match '-6-rows$|-5-done$|-2q-preview$' -and $scene.Frame -notmatch '^transpose/') {
        $scene.Focus9x16 = $tableFocusTall
    }
}

foreach ($video in $videos) {
    if ($Only -and ($Only -split ',') -notcontains $video.Name) { continue }
    Write-Output "=== $($video.Name)"
    foreach ($format in $video.Formats) {
        $useRemotion = $Renderer -eq 'Remotion' -and $format -ne 'loop'
        $stillFolder = Join-Path $Media "video-stills/$($video.Name)/$format"
        Remove-Item -LiteralPath $stillFolder -Recurse -Force -ErrorAction Ignore
        # Remotion draws the scenes itself; only the sound still needs the folder.
        New-Item -ItemType Directory -Force -Path $stillFolder | Out-Null
        $stills = if ($useRemotion) { @() } else {
            for ($index = 0; $index -lt $video.Scenes.Count; $index++) {
                $scene = $video.Scenes[$index]
                $path = Join-Path $stillFolder ('{0:00}.png' -f $index)
                if ($scene.ContainsKey('End')) { Export-EndCardStill -Format $format -Text $video.EndText -OutputPath $path }
                else { Export-SceneStill -Scene $scene -Format $format -FramesRoot $framesRoot -StillsRoot $stillsRoot -OutputPath $path }
                [pscustomobject]@{ Path = $path; Seconds = $scene.Seconds }
            }
        }
        $baseName = if ($video.ContainsKey('Single')) { $video.Name } else { "$($video.Name)-$format" }
        if ($video.ContainsKey('Loop')) {
            $mp4 = Join-Path $OutputFolder "$baseName.mp4"
            Export-Video -Stills $stills -Sound '' -OutputPath $mp4 | Out-Null
            $palette = Join-Path $stillFolder 'palette.png'
            Invoke-Ffmpeg @('-i', $mp4, '-vf', 'fps=12.5,palettegen=stats_mode=diff', $palette) | Out-Null
            Invoke-Ffmpeg @('-i', $mp4, '-i', $palette, '-lavfi', 'fps=12.5[x];[x][1:v]paletteuse=dither=bayer:bayer_scale=4', '-loop', '0',
                (Join-Path $OutputFolder "$baseName.gif")) | Out-Null
            continue
        }
        $total = ($video.Scenes | Measure-Object -Property Seconds -Sum).Sum
        $clickTimes = @()
        $time = 0.0
        foreach ($scene in $video.Scenes) {
            if ($scene.ContainsKey('Click')) { $clickTimes += $time + 0.35 }
            $time += $scene.Seconds
        }
        $sound = Join-Path $stillFolder 'sound.wav'
        Export-SoundTrack -Music $video.Music -Offset $video.Offset -Seconds $total -ClickTimes $clickTimes -TickPath $tickPath -OutputPath $sound
        $videoPath = Join-Path $OutputFolder "$baseName.mp4"
        $length = if ($useRemotion) { Export-RemotionVideo -Video $video -Format $format -Sound $sound -Media $Media -OutputPath $videoPath }
        else { Export-Video -Stills $stills -Sound $sound -OutputPath $videoPath }
        Write-Output "$baseName.mp4: $length s"
    }
    if ($video.ContainsKey('Subtitles')) {
        Write-SubtitleFile -Scenes $video.Scenes -EndText $video.EndText -OutputPath (Join-Path $OutputFolder "$($video.Name).srt")
        Export-ThumbnailStill -Scene $video.Thumbnail -Words $video.Words -FramesRoot $framesRoot -StillsRoot $stillsRoot `
            -OutputPath (Join-Path $OutputFolder "$($video.Name)-thumb.png")
    }
}

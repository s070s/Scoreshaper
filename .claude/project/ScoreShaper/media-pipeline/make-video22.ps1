#Requires -Version 7
<#
.SYNOPSIS
Renders a ScoreShaper 2.2 store video (1080p, 60 fps, H.264 + AAC) from a video spec and recorded scenes.
.DESCRIPTION
-Spec reads a video spec JSON (shots of recorded scenes or still cards, captions, zoom, sound) and writes
<name>-<aspect>.mp4 and <name>.srt to -OutFolder. -SelfTest builds two synthetic scenes and a synthetic music
wav, renders a 10 s 16x9 and 9x16 video and checks them with ffprobe.
.PARAMETER Spec
Path of the video spec JSON. Relative paths inside it are relative to the spec file.
.PARAMETER OutFolder
Where the .mp4 and .srt go. Default: $env:TEMP\claude\ss-media\video22-out.
.PARAMETER Aspect
16x9 or 9x16; overrides the spec's "aspect" (to render one spec in both shapes).
.PARAMETER Resume
Keeps the frames already rendered in the work folder (continue a stopped run of the same, unchanged spec).
.PARAMETER ThrottleLimit
Frame-rendering runspaces at once. Default 5 (6-core PC, one core left free).
.PARAMETER SelfTest
Renders and checks the synthetic test videos under $env:TEMP\claude\ss-media\video22-test.
#>
[CmdletBinding(DefaultParameterSetName = 'Render')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Render')][string]$Spec,
    [Parameter(ParameterSetName = 'Render')][string]$OutFolder = (Join-Path $env:TEMP 'claude\ss-media\video22-out'),
    [Parameter(ParameterSetName = 'Render')][ValidateSet('16x9', '9x16')][string]$Aspect = '',
    [Parameter(ParameterSetName = 'Render')][switch]$Resume,
    [int]$ThrottleLimit = 5,
    [Parameter(Mandatory, ParameterSetName = 'SelfTest')][switch]$SelfTest
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'video22-lib.ps1')

# ---------- self-test: synthetic scenes, music, spec ----------

function New-TestSceneFrame {
    param([string]$Path, [string]$Title, [Drawing.Color]$Top, [Drawing.Color]$Bottom, [int]$Milliseconds, [int]$Width, [int]$Height)
    $bitmap = [Drawing.Bitmap]::new($Width, $Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $gradient = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0, 0, $Width, $Height), $Top, $Bottom, 90.0)
        $graphics.FillRectangle($gradient, 0, 0, $Width, $Height)
        $gradient.Dispose()
        $titleFont = [Drawing.Font]::new('Segoe UI', 44, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
        $textFont = [Drawing.Font]::new('Segoe UI', 28, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
        $graphics.DrawString("$Title  t=$([math]::Round($Milliseconds / 1000.0, 1)) s", $titleFont, [Drawing.Brushes]::White, 40, 30)
        $buttons = @(@(150, 330, 260, 90, 'Play'), @(750, 480, 300, 90, 'Stop'), @(480, 150, 300, 90, 'Open'))
        foreach ($button in $buttons) {
            $graphics.FillRectangle([Drawing.Brushes]::WhiteSmoke, [int]$button[0], [int]$button[1], [int]$button[2], [int]$button[3])
            $graphics.DrawString($button[4], $textFont, [Drawing.Brushes]::Black, [int]$button[0] + 20, [int]$button[1] + 24)
        }
        # The moving square: gives every frame a different look, so slow or stuck frames show.
        $squareX = 60 + ($Milliseconds / 6000.0) * ($Width - 200)
        $graphics.FillRectangle([Drawing.Brushes]::Gold, [single]$squareX, 600, 70, 70)
        $titleFont.Dispose()
        $textFont.Dispose()
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

function New-TestScene {
    param([string]$Folder, [string]$Title, [Drawing.Color]$Top, [Drawing.Color]$Bottom, [int]$Seed, [object[]]$Events)
    New-Item -ItemType Directory -Force -Path $Folder | Out-Null
    $random = [Random]::new($Seed)
    $width = 1280
    $height = 720
    $frames = @()
    $milliseconds = 0
    $index = 0
    # 4-10 frames per second, irregular.
    while ($milliseconds -le 6000) {
        $index++
        $file = '{0:000000}.png' -f $index
        New-TestSceneFrame -Path (Join-Path $Folder $file) -Title $Title -Top $Top -Bottom $Bottom -Milliseconds $milliseconds -Width $width -Height $height
        $frames += @{ file = $file; ms = $milliseconds }
        $milliseconds += $random.Next(100, 250)
    }
    $scene = @{ width = $width; height = $height; frames = $frames; events = $Events }
    Set-Content -LiteralPath (Join-Path $Folder 'scene.json') -Value ($scene | ConvertTo-Json -Depth 6) -Encoding utf8NoBOM
}

function New-TestSound {
    param([string]$Path, [string]$Filter, [double]$Seconds)
    Invoke-Ffmpeg @('-f', 'lavfi', '-i', "$Filter", '-t', "$Seconds", '-ar', '48000', '-ac', '2', $Path) | Out-Null
}

function New-TestStill {
    param([string]$Path)
    $bitmap = [Drawing.Bitmap]::new(1920, 1080)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAlias
        $graphics.Clear([Drawing.Color]::FromArgb(0x0e, 0x32, 0x5f))
        $font = [Drawing.Font]::new('Segoe UI', 120, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
        $graphics.DrawString('ScoreShaper 2.2', $font, [Drawing.Brushes]::White, 330, 440)
        $font.Dispose()
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

function Get-StreamInfo {
    param([string]$VideoPath)
    $json = & ffprobe -v error -show_entries 'format=duration:stream=codec_type,codec_name,width,height,avg_frame_rate,pix_fmt' -of json $VideoPath
    if ($LASTEXITCODE -ne 0) { throw "ffprobe failed for $VideoPath" }
    return ($json -join "`n") | ConvertFrom-Json
}

function Test-VideoFile {
    # Returns the failed checks (empty when all pass).
    param([string]$VideoPath, [double]$ExpectedSeconds, [int]$ExpectedWidth, [int]$ExpectedHeight)
    $info = Get-StreamInfo $VideoPath
    $video = @($info.streams | Where-Object { $_.codec_type -eq 'video' })[0]
    $audio = @($info.streams | Where-Object { $_.codec_type -eq 'audio' })
    $duration = [double]$info.format.duration
    $failures = @()
    if ([math]::Abs($duration - $ExpectedSeconds) -gt 0.2) { $failures += "duration $duration s, expected $ExpectedSeconds s" }
    if ($video.avg_frame_rate -ne '60/1') { $failures += "frame rate $($video.avg_frame_rate), expected 60/1" }
    if ($video.width -ne $ExpectedWidth -or $video.height -ne $ExpectedHeight) { $failures += "size $($video.width)x$($video.height), expected ${ExpectedWidth}x$ExpectedHeight" }
    if ($video.codec_name -ne 'h264' -or $video.pix_fmt -ne 'yuv420p') { $failures += "video $($video.codec_name) $($video.pix_fmt), expected h264 yuv420p" }
    if ($audio.Count -eq 0) { $failures += 'no audio stream' }
    Write-Host ("  {0}: {1:N2} s, {2}x{3}, {4}, audio streams {5}" -f (Split-Path $VideoPath -Leaf), $duration, $video.width, $video.height, $video.avg_frame_rate, $audio.Count)
    return $failures
}

function Export-CheckFrame {
    param([string]$VideoPath, [double]$Seconds, [string]$OutputPath)
    Invoke-Ffmpeg @('-ss', "$Seconds", '-i', $VideoPath, '-frames:v', '1', '-update', '1', $OutputPath) | Out-Null
}

function Invoke-SelfTest {
    param([int]$ThrottleLimit)
    $root = Join-Path $env:TEMP 'claude\ss-media\video22-test'
    New-Item -ItemType Directory -Force -Path $root | Out-Null
    $sceneA = Join-Path $root 'scene-a'
    $sceneB = Join-Path $root 'scene-b'
    New-TestScene -Folder $sceneA -Title 'Scene A' -Top ([Drawing.Color]::FromArgb(30, 90, 160)) -Bottom ([Drawing.Color]::FromArgb(10, 30, 70)) -Seed 1 -Events @(
        @{ ms = 600; kind = 'move'; x = 200; y = 600 }
        @{ ms = 1000; kind = 'move'; x = 300; y = 300 }
        @{ ms = 1800; kind = 'click'; x = 280; y = 375; box = @(150, 330, 260, 90) }
        @{ ms = 2600; kind = 'key'; text = 'Ctrl+Space' }
        @{ ms = 3300; kind = 'move'; x = 900; y = 450 }
        @{ ms = 4200; kind = 'click'; x = 900; y = 525; box = @(750, 480, 300, 90) })
    New-TestScene -Folder $sceneB -Title 'Scene B' -Top ([Drawing.Color]::FromArgb(120, 40, 100)) -Bottom ([Drawing.Color]::FromArgb(40, 10, 40)) -Seed 2 -Events @(
        @{ ms = 700; kind = 'move'; x = 500; y = 300 }
        @{ ms = 1600; kind = 'click'; x = 630; y = 195; box = @(480, 150, 300, 90) }
        @{ ms = 2400; kind = 'key'; text = 'Enter' }
        @{ ms = 3600; kind = 'click'; x = 280; y = 375; box = @(150, 330, 260, 90) })
    $musicPath = Join-Path $root 'music.wav'
    $appSoundPath = Join-Path $root 'app.wav'
    $stillPath = Join-Path $root 'card.png'
    Invoke-Ffmpeg @('-f', 'lavfi', '-i', 'sine=f=220:d=14', '-f', 'lavfi', '-i', 'sine=f=277:d=14', '-filter_complex', '[0][1]amix=inputs=2:normalize=0,tremolo=f=2:d=0.5[m]', '-map', '[m]', '-ar', '48000', '-ac', '2', $musicPath) | Out-Null
    New-TestSound -Path $appSoundPath -Filter 'sine=f=660:d=8' -Seconds 8
    New-TestStill -Path $stillPath
    # 4.0 s + 3.0 s (4500 ms at 1.5x) + 3.6 s, two 0.3 s slides: 10.0 s.
    $expectedSeconds = 4.0 + 3.0 + 3.6 - 2 * 0.3
    $failures = @()
    $checkFrames = @()
    foreach ($aspect in @('16x9', '9x16')) {
        $specPath = Join-Path $root "test-$aspect.json"
        $spec = [ordered]@{ name = 'test'; aspect = $aspect; music = $musicPath; musicStartSeconds = 1; shots = @(
                [ordered]@{ scene = $sceneA; fromMs = 0; toMs = 4000; speed = 1.0; caption = 'Click a part. It plays.'; sound = 'music'
                    zoom = @{ from = @(0, 0, 1280, 720); to = @(100, 200, 700, 394) }; focus = @(150, 330, 260, 90) }
                [ordered]@{ scene = $sceneB; fromMs = 500; toMs = 5000; speed = 1.5; caption = 'Faster and clearer'; sound = 'app'; appSound = $appSoundPath; appSoundOffsetSeconds = 0.5 }
                [ordered]@{ still = $stillPath; fromMs = 0; toMs = 3600; caption = 'ScoreShaper 2.2' }) }
        Set-Content -LiteralPath $specPath -Value ($spec | ConvertTo-Json -Depth 8) -Encoding utf8NoBOM
        Write-Host "Rendering $aspect ..."
        $result = Invoke-Video22 -SpecPath $specPath -OutFolder (Join-Path $root 'out') -Aspect $aspect -Resume $false -ThrottleLimit $ThrottleLimit
        Write-Host ("  sound {0:N1} s, frames {1:N1} s, total {2:N1} s for {3} frames" -f $result.SoundSeconds, $result.RenderSeconds, $result.TotalSeconds, $result.FrameCount)
        $size = if ($aspect -eq '16x9') { @(1920, 1080) } else { @(1080, 1920) }
        $failures += @(Test-VideoFile -VideoPath $result.Video -ExpectedSeconds $expectedSeconds -ExpectedWidth $size[0] -ExpectedHeight $size[1] | ForEach-Object { "${aspect}: $_" })
        if (-not (Test-Path -LiteralPath $result.Subtitles)) { $failures += "${aspect}: subtitle file missing" }
        # Click + box + ring + pointer; key caps; middle of the first slide; still card.
        foreach ($seconds in @(1.95, 2.9, 3.85, 8.0)) {
            $framePath = Join-Path $root ("check-$aspect-{0:0.00}.png" -f $seconds)
            Export-CheckFrame -VideoPath $result.Video -Seconds $seconds -OutputPath $framePath
            $checkFrames += $framePath
        }
    }
    Write-Host 'Check frames:'
    $checkFrames | ForEach-Object { Write-Host "  $_" }
    if ($failures.Count -gt 0) {
        $failures | ForEach-Object { Write-Host "FAIL $_" }
        exit 1
    }
    Write-Host "PASS: both videos $expectedSeconds s, 60 fps, right size, audio present."
}

if ($SelfTest) {
    Invoke-SelfTest -ThrottleLimit $ThrottleLimit
    return
}
$result = Invoke-Video22 -SpecPath $Spec -OutFolder $OutFolder -Aspect $Aspect -Resume $Resume.IsPresent -ThrottleLimit $ThrottleLimit
Write-Host ("Wrote {0} ({1:N1} s) and {2} in {3:N0} s." -f $result.Video, $result.ExpectedSeconds, $result.Subtitles, $result.TotalSeconds)

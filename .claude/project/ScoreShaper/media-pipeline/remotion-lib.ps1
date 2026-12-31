#Requires -Version 7
# Renders a store video with Remotion (the remotion/ folder) instead of FFmpeg stills: the same scenes, captions, frames
# and sound as make-videos.ps1, but the camera glides from one clicked element to the next, a cursor travels to it and
# clicks, and captions and cross-fades are animated. Needs video-lib.ps1 (dot-source it first) and `npm install` in remotion/.
# Dot-source it.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$script:RemotionFolder = Join-Path $PSScriptRoot 'remotion'

function Get-RemotionBrowser {
    # Remotion needs a headless Chrome; use the one Playwright already put on this PC, so nothing is downloaded.
    $found = Get-ChildItem -Path (Join-Path $env:LOCALAPPDATA 'ms-playwright') -Filter 'chrome-headless-shell.exe' -Recurse -ErrorAction Ignore |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $found) { throw 'No chrome-headless-shell.exe under %LOCALAPPDATA%\ms-playwright: run `npx playwright install chromium-headless-shell` first.' }
    return $found.FullName
}

function ConvertTo-HexColor {
    param([Drawing.Color]$Color)
    return '#{0:x2}{1:x2}{2:x2}' -f $Color.R, $Color.G, $Color.B
}

function Get-RemotionSceneSpec {
    # One scene as the JSON the Remotion components read (Scene.jsx, EndCard.jsx). Copies the picture it shows into
    # $PublicFolder (Remotion serves only that folder, and the media folder holds gigabytes of other frames).
    [CmdletBinding()]
    param([hashtable]$Scene, [string]$Format, [string]$EndText, [string]$FramesRoot, [string]$StillsRoot, [string]$PublicFolder,
        [Drawing.Graphics]$Graphics)
    $layout = $script:Layouts[$Format]
    if ($Scene.ContainsKey('End')) {
        $isTall = $Format -eq '9x16'
        return @{ type = 'end'; seconds = $Scene.Seconds; cut = $false; text = $EndText
            titleSize = if ($isTall) { 84 } else { 96 }; titleTop = if ($isTall) { 640 } else { 380 } }
    }
    $source = Read-SceneSource -Scene $Scene -FramesRoot $FramesRoot -StillsRoot $StillsRoot
    try {
        $geometry = Get-SceneGeometry -Scene $Scene -Format $Format -Source $source -Graphics $Graphics
        if ($Scene.ContainsKey('Image')) {
            $relative = "stills/$($Scene.Image).png"
            $sourcePath = Join-Path $StillsRoot "$($Scene.Image).png"
        } else {
            $relative = "frames/$($Scene.Frame).png"
            $sourcePath = Join-Path $FramesRoot "$($Scene.Frame).png"
        }
        $target = Join-Path $PublicFolder $relative
        New-Item -ItemType Directory -Force -Path (Split-Path $target -Parent) | Out-Null
        Copy-Item -LiteralPath $sourcePath -Destination $target -Force
        return @{
            type = 'scene'; seconds = $Scene.Seconds; cut = ($Scene.ContainsKey('Cut') -and [bool]$Scene.Cut)
            caption = $Scene.Caption; click = $Scene.ContainsKey('Click')
            image = $relative; imageWidth = $source.Image.Width; imageHeight = $source.Image.Height
            crop = $geometry.Crop
            area = @{ left = $layout.AreaLeft; top = $geometry.AreaTop; width = $layout.AreaWidth; height = $layout.AreaBottom - $geometry.AreaTop }
            highlight = $geometry.Highlight
        }
    } finally {
        $source.Image.Dispose()
    }
}

function Export-RemotionVideo {
    # Renders $Video (a hashtable of make-videos.ps1) in $Format ('16x9' or '9x16') to $OutputPath. The picture is
    # rendered without sound, then FFmpeg adds $Sound (a wav as long as the video, from Export-SoundTrack), so the sound
    # is exactly the one of the FFmpeg version. Returns the length in seconds.
    [CmdletBinding()]
    param([hashtable]$Video, [string]$Format, [string]$Sound, [string]$Media, [string]$OutputPath, [int]$Concurrency = 2)
    if ($Format -notin '16x9', '9x16') { throw "Remotion renders only 16x9 and 9x16, not '$Format'." }
    if (-not (Test-Path -LiteralPath (Join-Path $script:RemotionFolder 'node_modules'))) {
        throw "Run `npm install` in $script:RemotionFolder first."
    }
    $layout = $script:Layouts[$Format]
    $work = Join-Path $Media "remotion/$($Video.Name)-$Format"
    $publicFolder = Join-Path $work 'public'
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction Ignore
    New-Item -ItemType Directory -Force -Path $publicFolder | Out-Null

    $probe = Initialize-Picture -Width 1 -Height 1 -Color ([Drawing.Color]::Black)
    try {
        $scenes = foreach ($scene in $Video.Scenes) {
            Get-RemotionSceneSpec -Scene $scene -Format $Format -EndText $Video.EndText -FramesRoot (Join-Path $Media 'frames') `
                -StillsRoot (Join-Path $Media 'stills') -PublicFolder $publicFolder -Graphics $probe.Graphics
        }
    } finally {
        Close-Picture -Canvas $probe
    }
    $total = ($Video.Scenes | Measure-Object -Property Seconds -Sum).Sum
    $spec = @{
        format = $Format; width = $layout.Width; height = $layout.Height; fps = $script:FramesPerSecond
        fadeSeconds = $script:FadeSeconds; totalFrames = [int][math]::Round($total * $script:FramesPerSecond)
        navy = ConvertTo-HexColor $script:Navy
        layout = @{ captionTop = $layout.CaptionTop; captionWidth = $layout.CaptionWidth; captionCenter = $layout.CaptionCenter
            fontSize = $layout.FontSize; boxColor = ConvertTo-HexColor $layout.BoxColor }
        scenes = @($scenes)
    }
    $specPath = Join-Path $work 'spec.json'
    # The spec has no non-ASCII text on purpose (captions use [char] codes), and ConvertTo-Json escapes the rest.
    @{ spec = $spec } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $specPath -Encoding utf8NoBOM

    $silent = Join-Path $work 'silent.mp4'
    Push-Location $script:RemotionFolder
    try {
        & npx --no-install remotion render src/index.jsx Story $silent "--props=$specPath" "--public-dir=$publicFolder" `
            "--browser-executable=$(Get-RemotionBrowser)" "--concurrency=$Concurrency" --codec=h264 --crf=20 --muted --log=error
        if ($LASTEXITCODE -ne 0) { throw "remotion render failed ($LASTEXITCODE) for $($Video.Name) $Format" }
    } finally {
        Pop-Location
    }
    Invoke-Ffmpeg @('-i', $silent, '-i', $Sound, '-map', '0:v', '-map', '1:a', '-c:v', 'copy', '-c:a', 'aac', '-b:a', '160k', '-ar', '48000',
        '-t', "$total", '-movflags', '+faststart', $OutputPath) | Out-Null
    return $total
}

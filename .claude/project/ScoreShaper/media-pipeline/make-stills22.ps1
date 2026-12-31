#Requires -Version 7
# The store pictures of 2.2 from the recorded scenes (capture-scenes22.ps1):
#   screenshot-<n>-<name>.png  six itch.io screenshots, the window as recorded (dark theme)
#   thumb-<name>.png           eight 1280x720 YouTube thumbnails: three or four words on an accent band, the scene below
# A picture is the scene frame at a time picked from the scene's own events (see $Pictures).
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$OutFolder = (Join-Path $env:TEMP 'claude/ss-media/stills22')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$scenesRoot = Join-Path $Media 'scenes22'
New-Item -ItemType Directory -Force -Path $OutFolder | Out-Null
$accent = [Drawing.Color]::FromArgb(0, 103, 192)
$background = [Drawing.Color]::FromArgb(24, 24, 28)

function Read-Scene([string]$Name) {
    return Get-Content -LiteralPath (Join-Path $scenesRoot "$Name/scene.json") -Raw | ConvertFrom-Json
}

function Get-FramePath([string]$Name, [string]$When) {
    # When: 'last', 'click<n>+<ms>' (n from 0), 'key:<text>+<ms>' or 'mark:<start>+<ms>' (ms may be negative).
    $scene = Read-Scene $Name
    $milliseconds = 0
    if ($When -eq 'last') { $milliseconds = $scene.frames[-1].ms }
    elseif ($When -match '^click(\d+)([+-]\d+)$') { $milliseconds = @($scene.events | Where-Object kind -eq 'click')[[int]$Matches[1]].ms + [int]$Matches[2] }
    elseif ($When -match '^key:(.+?)([+-]\d+)$') { $text = $Matches[1]; $offset = [int]$Matches[2]; $milliseconds = @($scene.events | Where-Object { $_.kind -eq 'key' -and $_.text -eq $text })[0].ms + $offset }
    elseif ($When -match '^mark:(.+?)([+-]\d+)$') { $text = $Matches[1]; $offset = [int]$Matches[2]; $milliseconds = @($scene.events | Where-Object { $_.kind -eq 'mark' -and $_.text.StartsWith($text) })[0].ms + $offset }
    else { throw "Unknown time '$When'." }
    $frame = @($scene.frames | Where-Object { $_.ms -le $milliseconds })[-1]
    if (-not $frame) { $frame = $scene.frames[0] }
    return Join-Path $scenesRoot "$Name/$($frame.file)"
}

function Save-Screenshot([int]$Number, [string]$Label, [string]$Scene, [string]$When) {
    $target = Join-Path $OutFolder "screenshot-$Number-$Label.png"
    Copy-Item -LiteralPath (Get-FramePath $Scene $When) -Destination $target -Force
    Write-Output (Split-Path $target -Leaf)
}

function Save-Thumbnail([string]$Label, [string]$Words, [string]$Scene, [string]$When, [int[]]$Area) {
    $source = [Drawing.Image]::FromFile((Get-FramePath $Scene $When))
    $canvas = [Drawing.Bitmap]::new(1280, 720)
    $graphics = [Drawing.Graphics]::FromImage($canvas)
    try {
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $graphics.Clear($background)
        # The scene area fills the picture below the words, kept to its own shape (cropped to 1280x520).
        $targetTop = 200
        $targetHeight = 720 - $targetTop
        $aspect = 1280 / $targetHeight
        $width = $Area[2]; $height = $Area[3]
        if ($width / $height -gt $aspect) { $cut = $width - $height * $aspect; $Area[0] += [int]($cut / 2); $width = [int]($height * $aspect) }
        else { $cut = $height - $width / $aspect; $Area[1] += [int]($cut / 2); $height = [int]($width / $aspect) }
        $graphics.DrawImage($source, [Drawing.Rectangle]::new(0, $targetTop, 1280, $targetHeight), [Drawing.Rectangle]::new($Area[0], $Area[1], $width, $height), [Drawing.GraphicsUnit]::Pixel)
        $band = [Drawing.SolidBrush]::new($accent)
        $graphics.FillRectangle($band, 0, 0, 1280, $targetTop)
        $font = [Drawing.Font]::new('Segoe UI Black', 104, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
        while ($graphics.MeasureString($Words, $font).Width -gt 1200) { $size = $font.Size - 4; $font.Dispose(); $font = [Drawing.Font]::new('Segoe UI Black', $size, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel) }
        $format = [Drawing.StringFormat]::new()
        $format.Alignment = [Drawing.StringAlignment]::Center
        $format.LineAlignment = [Drawing.StringAlignment]::Center
        $graphics.DrawString($Words, $font, [Drawing.Brushes]::White, [Drawing.RectangleF]::new(0, 0, 1280, $targetTop), $format)
        $format.Dispose(); $font.Dispose(); $band.Dispose()
        $canvas.Save((Join-Path $OutFolder "thumb-$Label.png"), [Drawing.Imaging.ImageFormat]::Png)
        Write-Output "thumb-$Label.png"
    } finally {
        $graphics.Dispose(); $canvas.Dispose(); $source.Dispose()
    }
}

# Store screenshots (captions in docs/store-2.2.0/screenshot-captions.txt, same order).
Save-Screenshot 1 'results' 'real-run' 'mark:part:+2500'
Save-Screenshot 2 'editor' 'band' 'click0+2500'
Save-Screenshot 3 'chord-progression' 'chord-progression' 'key:4+2800'
Save-Screenshot 4 'tools-menu' 'find-tool' 'key:Ctrl+Q-150'
Save-Screenshot 5 'fretboard' 'key-scale' 'last'
Save-Screenshot 6 'catalog' 'run-catalog-filtered' 'last'

# YouTube thumbnails (storyboard: trailer and the seven how-tos).
Save-Thumbnail 'trailer' 'TABS TO PRACTICE' 'sheet-play' 'click0+3000' @(470, 330, 800, 520)
Save-Thumbnail 'live-preview' 'SEE IT FIRST' 'chord-progression' 'key:4+2800' @(400, 120, 1536, 800)
Save-Thumbnail 'keys-scales' 'FORTY-TWO SCALES' 'key-scale' 'last' @(0, 600, 1500, 500)
Save-Thumbnail 'midi-to-tab' 'MIDI TO TAB' 'run-midi-to-tab' 'last' @(40, 290, 1230, 500)
Save-Thumbnail 'print' 'TABS TO PDF' 'run-print' 'last' @(40, 290, 1230, 500)
Save-Thumbnail 'retune' 'DROP D, DONE' 'run-retune' 'last' @(40, 290, 1230, 500)
Save-Thumbnail 'slow-down' 'SLOW IT DOWN' 'play-loop' 'click8+2000' @(500, 110, 1100, 700)
Save-Thumbnail 'transpose' 'ANY KEY, FAST' 'run-transpose' 'last' @(40, 290, 1230, 500)

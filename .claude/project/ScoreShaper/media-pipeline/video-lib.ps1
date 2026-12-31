#Requires -Version 7
# Builds the store videos from captured window frames: one still picture per scene (caption box on top, the window
# zoomed to the clicked element with a yellow box, navy background), then FFmpeg joins the stills with short
# cross-fades and adds the sound (a demo song played by FluidSynth, a tick on every click, -14 LUFS). Dot-source it.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# FFmpeg on the PATH (winget Gyan.FFmpeg), else the copy that comes with FileOptimizer.
$ffmpegOnPath = Get-Command ffmpeg -CommandType Application -ErrorAction Ignore | Select-Object -First 1
$script:FfmpegPath = if ($ffmpegOnPath) { $ffmpegOnPath.Source } else { 'C:\Program Files\FileOptimizer\Plugins64\ffmpeg.exe' }
$script:FadeSeconds = 0.25
$script:FramesPerSecond = 30
$script:Navy = [Drawing.Color]::FromArgb(0x0e, 0x32, 0x5f)
$script:CaptionBoxColor = [Drawing.Color]::FromArgb(0x03, 0x15, 0x26)
$script:ThumbnailBoxColor = [Drawing.Color]::FromArgb(0x3d, 0x4f, 0x66)
$script:LoopBlue = [Drawing.Color]::FromArgb(0x1d, 0x3e, 0xb1)
$script:HighlightYellow = [Drawing.Color]::FromArgb(0xff, 0xd4, 0x00)
$script:EndCardYellow = [Drawing.Color]::FromArgb(0xf5, 0xc5, 0x18)
# The results title and first rows of the main window (window pixels), for frames without a clicked element.
$script:ResultsHeader = @{ x = 490; y = 90; width = 700; height = 260 }

# Picture sizes. 9x16: captions stay left of the right edge and the picture ends above the bottom fifth, where the
# phone apps draw their buttons.
$script:Layouts = @{
    '16x9' = @{ Width = 1920; Height = 1080; FontSize = 46; CaptionTop = 24; CaptionWidth = 1760; CaptionCenter = 960
        AreaLeft = 40; AreaTop = 130; AreaWidth = 1840; AreaBottom = 1050; MinimumCrop = 1000; BoxColor = $script:CaptionBoxColor }
    '9x16' = @{ Width = 1080; Height = 1920; FontSize = 60; CaptionTop = 150; CaptionWidth = 860; CaptionCenter = 510
        AreaLeft = 40; AreaTop = 400; AreaWidth = 1000; AreaBottom = 1500; MinimumCrop = 620; BoxColor = $script:CaptionBoxColor }
    'loop' = @{ Width = 800; Height = 600; FontSize = 30; CaptionTop = 10; CaptionWidth = 760; CaptionCenter = 400
        AreaLeft = 20; AreaTop = 60; AreaWidth = 760; AreaBottom = 590; MinimumCrop = 1936; BoxColor = $null }
}

function Initialize-Picture {
    param([int]$Width, [int]$Height, [Drawing.Color]$Color)
    $bitmap = [Drawing.Bitmap]::new($Width, $Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $graphics.Clear($Color)
    return @{ Bitmap = $bitmap; Graphics = $graphics }
}

function Save-Picture {
    param([hashtable]$Canvas, [string]$Path)
    New-Item -ItemType Directory -Force -Path (Split-Path $Path -Parent) | Out-Null
    $Canvas.Bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
}

function Close-Picture {
    # Called from finally blocks, so a failed scene does not keep its canvas alive.
    param([hashtable]$Canvas)
    if (-not $Canvas) { return }
    $Canvas.Graphics.Dispose()
    $Canvas.Bitmap.Dispose()
}

function Add-CenteredText {
    # Draws wrapped, centred text with its top at $Top (and a box behind it when $BoxColor is given); returns the bottom.
    # -MeasureOnly draws nothing and only returns the bottom.
    param([Drawing.Graphics]$Graphics, [string]$Text, [float]$FontSize, [Drawing.FontStyle]$Style, [Drawing.Color]$Color,
        [float]$Center, [float]$Top, [float]$MaximumWidth, $BoxColor = $null, [float]$PaddingX = 22, [float]$PaddingY = 10,
        [switch]$MeasureOnly)
    $font = [Drawing.Font]::new('Segoe UI', $FontSize, $Style, [Drawing.GraphicsUnit]::Pixel)
    $format = [Drawing.StringFormat]::new()
    $format.Alignment = [Drawing.StringAlignment]::Center
    try {
        $size = $Graphics.MeasureString($Text, $font, [int]$MaximumWidth, $format)
        $textWidth = [math]::Ceiling($size.Width) + 2
        $textHeight = [math]::Ceiling($size.Height)
        if (-not $BoxColor) { $PaddingY = 0 }
        if (-not $MeasureOnly) {
            $textTop = $Top
            if ($BoxColor) {
                $box = [Drawing.RectangleF]::new($Center - $textWidth / 2 - $PaddingX, $Top, $textWidth + 2 * $PaddingX, $textHeight + 2 * $PaddingY)
                $brush = [Drawing.SolidBrush]::new($BoxColor)
                $Graphics.FillRectangle($brush, $box)
                $brush.Dispose()
                $textTop = $Top + $PaddingY
            }
            $textBrush = [Drawing.SolidBrush]::new($Color)
            $Graphics.DrawString($Text, $font, $textBrush, [Drawing.RectangleF]::new($Center - $textWidth / 2, $textTop, $textWidth, $textHeight), $format)
            $textBrush.Dispose()
        }
        return $Top + $textHeight + 2 * $PaddingY
    } finally {
        $font.Dispose()
        $format.Dispose()
    }
}

function Read-SceneSource {
    # A scene shows a captured window frame (with the clicked element's box from its .json) or a plain picture.
    param([hashtable]$Scene, [string]$FramesRoot, [string]$StillsRoot)
    if ($Scene.ContainsKey('Image')) {
        $path = Join-Path $StillsRoot "$($Scene.Image).png"
        $highlight = $null
    } else {
        $path = Join-Path $FramesRoot "$($Scene.Frame).png"
        $info = Get-Content -LiteralPath ([IO.Path]::ChangeExtension($path, '.json')) -Raw | ConvertFrom-Json -AsHashtable
        $highlight = $info.highlight
    }
    $image = [Drawing.Image]::FromStream([IO.MemoryStream]::new([IO.File]::ReadAllBytes($path)))
    return @{ Image = $image; Highlight = $highlight }
}

function Get-CropBox {
    # The part of the picture to show: all of it ('full'), exactly the focus box ('fit', shown on the background
    # without filling the area), or a box with the area's shape around the focus, at least MinimumCrop pixels wide, so
    # the clicked element is large but its surroundings still show.
    param([int]$ImageWidth, [int]$ImageHeight, $Focus, [double]$Aspect, [int]$MinimumCrop, [string]$Mode)
    if ($Mode -eq 'full' -or -not $Focus) { return @{ x = 0; y = 0; width = $ImageWidth; height = $ImageHeight } }
    if ($Mode -eq 'fit') {
        $left = [math]::Max($Focus.x, 0)
        $top = [math]::Max($Focus.y, 0)
        $right = [math]::Min($Focus.x + $Focus.width, $ImageWidth)
        $bottom = [math]::Min($Focus.y + $Focus.height, $ImageHeight)
        if ($right -le $left -or $bottom -le $top) { throw "The focus box lies outside the $($ImageWidth)x$($ImageHeight) picture." }
        return @{ x = $left; y = $top; width = $right - $left; height = $bottom - $top }
    }
    $width = [math]::Max([math]::Max($Focus.width * 1.4, $Focus.height * 1.4 * $Aspect), $MinimumCrop)
    $width = [math]::Min($width, $ImageWidth)
    $height = $width / $Aspect
    if ($height -gt $ImageHeight) {
        $height = $ImageHeight
        $width = $height * $Aspect
    }
    $centerX = $Focus.x + $Focus.width / 2
    $centerY = $Focus.y + $Focus.height / 2
    $left = [math]::Min([math]::Max($centerX - $width / 2, 0), $ImageWidth - $width)
    $top = [math]::Min([math]::Max($centerY - $height / 2, 0), $ImageHeight - $height)
    return @{ x = $left; y = $top; width = $width; height = $height }
}

function Get-SceneGeometry {
    # Where a scene goes in a picture: the caption bottom, the part of the window shown (Crop, window pixels), the
    # rectangle it is drawn in (Draw, picture pixels), its Scale and the clicked element (Highlight, window pixels, or
    # $null when none is drawn). Measures the caption with $Graphics. Shared by Export-SceneStill and the Remotion spec.
    param([hashtable]$Scene, [string]$Format, [hashtable]$Source, [Drawing.Graphics]$Graphics)
    $layout = $script:Layouts[$Format]
    $captionStyle = if ($Format -eq 'loop') { [Drawing.FontStyle]::Regular } else { [Drawing.FontStyle]::Bold }
    $captionBottom = Add-CenteredText -Graphics $Graphics -Text $Scene.Caption -FontSize $layout.FontSize -Style $captionStyle `
        -Color ([Drawing.Color]::White) -Center $layout.CaptionCenter -Top $layout.CaptionTop -MaximumWidth $layout.CaptionWidth -BoxColor $layout.BoxColor -MeasureOnly
    $areaTop = [math]::Max($layout.AreaTop, $captionBottom + 30)
    $areaHeight = $layout.AreaBottom - $areaTop
    $image = $Source.Image
    # A scene may name its own focus per format (Focus9x16), then one for every format (Focus), else the click.
    $focus = if ($Scene.ContainsKey("Focus$Format")) { $Scene["Focus$Format"] }
    elseif ($Scene.ContainsKey('Focus')) { $Scene.Focus }
    else { $Source.Highlight }
    $mode = if ($Scene.ContainsKey("Mode$Format")) { $Scene["Mode$Format"] }
    elseif ($Scene.ContainsKey('Mode')) { $Scene.Mode } elseif ($Format -eq 'loop') { 'full' } else { 'zoom' }
    $minimumCrop = $layout.MinimumCrop
    if ($Format -eq '9x16' -and $mode -eq 'full') {
        # A whole window is unreadable on a phone: show the clicked element, or the results title, a bit wider.
        $mode = 'zoom'
        $minimumCrop = 1000
        if (-not $focus -and -not $Scene.ContainsKey('Image')) { $focus = $script:ResultsHeader }
    }
    $crop = Get-CropBox -ImageWidth $image.Width -ImageHeight $image.Height -Focus $focus -Aspect ($layout.AreaWidth / $areaHeight) `
        -MinimumCrop $minimumCrop -Mode $mode
    $scale = [math]::Min($layout.AreaWidth / $crop.width, $areaHeight / $crop.height)
    $drawWidth = $crop.width * $scale
    $drawHeight = $crop.height * $scale
    $showHighlight = $Source.Highlight -and $Format -ne 'loop' -and (-not $Scene.ContainsKey('Highlight') -or $Scene.Highlight)
    return @{
        CaptionBottom = $captionBottom
        AreaTop = $areaTop
        Crop = $crop
        Scale = $scale
        Draw = @{ x = $layout.AreaLeft + ($layout.AreaWidth - $drawWidth) / 2; y = $areaTop + ($areaHeight - $drawHeight) / 2
            width = $drawWidth; height = $drawHeight }
        Highlight = if ($showHighlight) { $Source.Highlight } else { $null }
    }
}

function Export-SceneStill {
    [CmdletBinding()]
    param([hashtable]$Scene, [string]$Format, [string]$FramesRoot, [string]$StillsRoot, [string]$OutputPath)
    $layout = $script:Layouts[$Format]
    $background = if ($Format -eq 'loop') { $script:LoopBlue } else { $script:Navy }
    $source = Read-SceneSource -Scene $Scene -FramesRoot $FramesRoot -StillsRoot $StillsRoot
    $canvas = $null
    try {
        $canvas = Initialize-Picture -Width $layout.Width -Height $layout.Height -Color $background
        $graphics = $canvas.Graphics
        $geometry = Get-SceneGeometry -Scene $Scene -Format $Format -Source $source -Graphics $graphics
        $captionStyle = if ($Format -eq 'loop') { [Drawing.FontStyle]::Regular } else { [Drawing.FontStyle]::Bold }
        Add-CenteredText -Graphics $graphics -Text $Scene.Caption -FontSize $layout.FontSize -Style $captionStyle `
            -Color ([Drawing.Color]::White) -Center $layout.CaptionCenter -Top $layout.CaptionTop -MaximumWidth $layout.CaptionWidth -BoxColor $layout.BoxColor | Out-Null
        $crop = $geometry.Crop
        $draw = $geometry.Draw
        $scale = $geometry.Scale
        $shadow = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(90, 0, 0, 0))
        $graphics.FillRectangle($shadow, [float]($draw.x + 8), [float]($draw.y + 8), [float]$draw.width, [float]$draw.height)
        $shadow.Dispose()
        $graphics.DrawImage($source.Image, [Drawing.RectangleF]::new($draw.x, $draw.y, $draw.width, $draw.height),
            [Drawing.RectangleF]::new($crop.x, $crop.y, $crop.width, $crop.height), [Drawing.GraphicsUnit]::Pixel)
        if ($geometry.Highlight) {
            $highlight = $geometry.Highlight
            $padding = 6
            $box = [Drawing.RectangleF]::new(
                $draw.x + ($highlight.x - $crop.x) * $scale - $padding, $draw.y + ($highlight.y - $crop.y) * $scale - $padding,
                $highlight.width * $scale + 2 * $padding, $highlight.height * $scale + 2 * $padding)
            $box.Intersect([Drawing.RectangleF]::new($draw.x, $draw.y, $draw.width, $draw.height))
            $fill = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(45, $script:HighlightYellow))
            $pen = [Drawing.Pen]::new($script:HighlightYellow, 6)
            $graphics.FillRectangle($fill, $box)
            $graphics.DrawRectangle($pen, $box.X, $box.Y, $box.Width, $box.Height)
            $fill.Dispose()
            $pen.Dispose()
        }
        Save-Picture -Canvas $canvas -Path $OutputPath
    } finally {
        $source.Image.Dispose()
        Close-Picture -Canvas $canvas
    }
}

function Export-EndCardStill {
    [CmdletBinding()]
    param([string]$Format, [string]$Text, [string]$OutputPath)
    $layout = $script:Layouts[$Format]
    $isTall = $Format -eq '9x16'
    $titleSize = if ($isTall) { 84 } else { 96 }
    $top = if ($isTall) { 640 } else { 380 }
    $canvas = Initialize-Picture -Width $layout.Width -Height $layout.Height -Color $script:Navy
    try {
        $bottom = Add-CenteredText -Graphics $canvas.Graphics -Text $Text -FontSize $titleSize -Style ([Drawing.FontStyle]::Bold) `
            -Color ([Drawing.Color]::White) -Center $layout.CaptionCenter -Top $top -MaximumWidth ($layout.CaptionWidth)
        Add-CenteredText -Graphics $canvas.Graphics -Text 'ScoreShaper for Windows' -FontSize ($titleSize * 0.5) -Style ([Drawing.FontStyle]::Regular) `
            -Color $script:EndCardYellow -Center $layout.CaptionCenter -Top ($bottom + 30) -MaximumWidth $layout.CaptionWidth | Out-Null
        Save-Picture -Canvas $canvas -Path $OutputPath
    } finally {
        Close-Picture -Canvas $canvas
    }
}

function Export-ThumbnailStill {
    # 1280x720: three or four words in a box on top, the result below.
    [CmdletBinding()]
    param([hashtable]$Scene, [string]$Words, [string]$FramesRoot, [string]$StillsRoot, [string]$OutputPath)
    $source = Read-SceneSource -Scene $Scene -FramesRoot $FramesRoot -StillsRoot $StillsRoot
    $canvas = $null
    $font = $null
    $boxBrush = $null
    try {
        $canvas = Initialize-Picture -Width 1280 -Height 720 -Color $script:Navy
        $font = [Drawing.Font]::new('Segoe UI', 88, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
        $size = $canvas.Graphics.MeasureString($Words, $font)
        $boxBrush = [Drawing.SolidBrush]::new($script:ThumbnailBoxColor)
        $canvas.Graphics.FillRectangle($boxBrush, [float]70, [float]20, [float]($size.Width + 40), [float]($size.Height + 16))
        $canvas.Graphics.DrawString($Words, $font, [Drawing.Brushes]::White, [float]90, [float]28)
        $areaTop = 20 + $size.Height + 16 + 30
        $areaWidth = 1040
        $areaHeight = 720 - $areaTop
        $focus = if ($Scene.ContainsKey('Focus')) { $Scene.Focus } else { $source.Highlight }
        $crop = Get-CropBox -ImageWidth $source.Image.Width -ImageHeight $source.Image.Height -Focus $focus -Aspect ($areaWidth / $areaHeight) -MinimumCrop 900 -Mode 'zoom'
        $canvas.Graphics.DrawImage($source.Image, [Drawing.RectangleF]::new(120, $areaTop, $areaWidth, $areaHeight),
            [Drawing.RectangleF]::new($crop.x, $crop.y, $crop.width, $crop.height), [Drawing.GraphicsUnit]::Pixel)
        Save-Picture -Canvas $canvas -Path $OutputPath
    } finally {
        $source.Image.Dispose()
        if ($boxBrush) { $boxBrush.Dispose() }
        if ($font) { $font.Dispose() }
        Close-Picture -Canvas $canvas
    }
}

function Invoke-Ffmpeg {
    param([string[]]$Arguments)
    $output = & $script:FfmpegPath -hide_banner -nostdin -y @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed ($LASTEXITCODE): $(($output | Select-Object -Last 8) -join "`n")" }
    return $output
}

function Export-SoundTrack {
    # The song from $Offset for $Seconds, faded in and out, a tick at every click time, then two-pass loudnorm to
    # -14 LUFS with peaks at most -1.5 dB.
    [CmdletBinding()]
    param([string]$Music, [double]$Offset, [double]$Seconds, [double[]]$ClickTimes, [string]$TickPath, [string]$OutputPath)
    $work = "$OutputPath.mix.wav"
    $inputs = @('-ss', "$Offset", '-t', "$Seconds", '-i', $Music)
    $filters = @("[0]afade=t=in:d=0.4,afade=t=out:st=$([math]::Max($Seconds - 2.5, 0)):d=2.5,volume=0.8[music]")
    $labels = '[music]'
    for ($index = 0; $index -lt $ClickTimes.Count; $index++) {
        $inputs += @('-i', $TickPath)
        $delay = [int]($ClickTimes[$index] * 1000)
        $filters += "[$($index + 1)]adelay=$($delay)|$($delay)[tick$index]"
        $labels += "[tick$index]"
    }
    $filters += "$($labels)amix=inputs=$($ClickTimes.Count + 1):normalize=0:duration=first[mixed]"
    Invoke-Ffmpeg (@('-threads', '2') + $inputs + @('-filter_complex', ($filters -join ';'), '-map', '[mixed]', '-ar', '48000', '-ac', '2', $work)) | Out-Null
    Export-NormalizedSound -InputPath $work -OutputPath $OutputPath
    Remove-Item -LiteralPath $work
}

function Export-NormalizedSound {
    # Two-pass loudnorm: -14 LUFS with peaks at most -1.5 dB, as the video sites play it.
    [CmdletBinding()]
    param([string]$InputPath, [string]$OutputPath)
    $measure = Invoke-Ffmpeg @('-i', $InputPath, '-af', 'loudnorm=I=-14:TP=-1.5:LRA=11:print_format=json', '-f', 'null', '-')
    $json = (($measure | ForEach-Object { "$_" }) -join "`n") -replace '(?s)^.*(\{[^{}]*"input_i"[^{}]*\}).*$', '$1'
    $measured = $json | ConvertFrom-Json
    $loudnorm = "loudnorm=I=-14:TP=-1.5:LRA=11:measured_I=$($measured.input_i):measured_TP=$($measured.input_tp):" +
        "measured_LRA=$($measured.input_lra):measured_thresh=$($measured.input_thresh):offset=$($measured.target_offset):linear=true"
    Invoke-Ffmpeg @('-i', $InputPath, '-af', $loudnorm, '-ar', '48000', '-ac', '2', $OutputPath) | Out-Null
}

function Export-Video {
    # Joins the stills (each shown for its Seconds) with short cross-fades; a still with Cut = $true comes in at once
    # (one frame), for pictures of the same screen that should not blend. The scene starts stay on whole seconds as
    # given, so the .srt times match. $Sound is a wav as long as the video, or empty for a silent loop.
    [CmdletBinding()]
    param([object[]]$Stills, [string]$Sound, [string]$OutputPath, [int]$FramesPerSecond = $script:FramesPerSecond,
        # Filters run on the joined picture before encoding, for example a timer drawn with drawtext.
        [string]$ExtraFilter = '')
    $inputs = @()
    $filters = @()
    $start = 0.0
    $previous = '[0]'
    for ($index = 0; $index -lt $Stills.Count; $index++) {
        $isCut = $Stills[$index].PSObject.Properties['Cut'] -and $Stills[$index].Cut
        $fade = if ($isCut) { 1 / $FramesPerSecond } else { $script:FadeSeconds }
        $length = if ($index -eq 0) { $Stills[$index].Seconds } else { $Stills[$index].Seconds + $fade }
        $inputs += @('-loop', '1', '-framerate', "$FramesPerSecond", '-t', "$length", '-i', $Stills[$index].Path)
        if ($index -gt 0) {
            $label = "[v$index]"
            $filters += "$previous[$index]xfade=transition=fade:duration=$($fade):offset=$($start - $fade)$label"
            $previous = $label
        }
        $start += $Stills[$index].Seconds
    }
    $extra = if ($ExtraFilter) { "$ExtraFilter," } else { '' }
    $filters += "$($previous)$($extra)format=yuv420p[video]"
    $arguments = @('-threads', '2') + $inputs
    $map = @('-map', '[video]')
    if ($Sound) {
        $arguments += @('-i', $Sound)
        $map += @('-map', "$($Stills.Count):a", '-c:a', 'aac', '-b:a', '160k', '-ar', '48000')
    }
    $arguments += @('-filter_complex', ($filters -join ';')) + $map +
        @('-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-r', "$FramesPerSecond", '-t', "$start", '-movflags', '+faststart', $OutputPath)
    Invoke-Ffmpeg $arguments | Out-Null
    return $start
}

function Write-SubtitleFile {
    # One subtitle block per caption (scenes in a row with the same caption share a block), like the 1.2.2 files.
    [CmdletBinding()]
    param([object[]]$Scenes, [string]$EndText, [string]$OutputPath)
    $blocks = [Collections.Generic.List[object]]::new()
    $time = 0.0
    foreach ($scene in $Scenes) {
        $text = if ($scene.ContainsKey('End')) { "$EndText ScoreShaper for Windows" } else { $scene.Caption }
        if ($blocks.Count -and $blocks[-1].Text -eq $text) { $blocks[-1].End = $time + $scene.Seconds }
        else { $blocks.Add([pscustomobject]@{ Text = $text; Start = $time; End = $time + $scene.Seconds }) }
        $time += $scene.Seconds
    }
    $lines = for ($index = 0; $index -lt $blocks.Count; $index++) {
        $gap = if ($index -eq $blocks.Count - 1) { 0.05 } else { 0.1 }
        "$($index + 1)"
        '{0} --> {1}' -f (Format-SubtitleTime $blocks[$index].Start), (Format-SubtitleTime ($blocks[$index].End - $gap))
        $blocks[$index].Text
        ''
    }
    Set-Content -LiteralPath $OutputPath -Value $lines -Encoding utf8NoBOM
}

function Format-SubtitleTime {
    param([double]$Seconds)
    $span = [TimeSpan]::FromMilliseconds([math]::Round($Seconds * 1000))
    return '{0:00}:{1:00}:{2:00},{3:000}' -f [math]::Floor($span.TotalHours), $span.Minutes, $span.Seconds, $span.Milliseconds
}

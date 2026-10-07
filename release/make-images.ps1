# Makes the store cover images from the app icon and the first screenshot (release/images).
# Run from the repository folder:  pwsh release/make-images.ps1
Add-Type -AssemblyName System.Drawing
$repository = Split-Path $PSScriptRoot -Parent
$images = Join-Path $PSScriptRoot 'images'
$icon = (New-Object System.Drawing.Icon (Join-Path $repository 'src\GuitarProWizard.App\app.ico'), 256, 256).ToBitmap()
$screenshot = [System.Drawing.Image]::FromFile((Join-Path $images 'screenshot-1-results.png'))
$title = 'ScoreShaper'
$tagline = 'Split, transpose, retune and convert hundreds of Guitar Pro and MIDI songs at once'
$points = @('Split into practice loops, drop repeats', 'Transpose, retune, practice speeds', 'MIDI to tab, song catalog')

function New-Cover([int]$width, [int]$height, [string]$file, [bool]$withScreenshot, [bool]$withPoints) {
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = 'AntiAlias'
    $graphics.TextRenderingHint = 'AntiAliasGridFit'
    $graphics.InterpolationMode = 'HighQualityBicubic'
    $area = New-Object System.Drawing.Rectangle 0, 0, $width, $height
    $background = New-Object System.Drawing.Drawing2D.LinearGradientBrush $area, ([System.Drawing.Color]::FromArgb(14, 46, 94)), ([System.Drawing.Color]::FromArgb(0, 103, 192)), 35
    $graphics.FillRectangle($background, $area)
    $unit = [math]::Min($width, $height) / 100.0
    $white = [System.Drawing.Brushes]::White
    $soft = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(215, 230, 250))

    $iconSize = [int](22 * $unit)
    $left = [int](7 * $unit)
    $graphics.DrawImage($icon, $left, [int](8 * $unit), $iconSize, $iconSize)
    $titleFont = New-Object System.Drawing.Font 'Segoe UI Semibold', ([float](9.5 * $unit)), ([System.Drawing.GraphicsUnit]::Pixel)
    $textFont = New-Object System.Drawing.Font 'Segoe UI', ([float](4.6 * $unit)), ([System.Drawing.GraphicsUnit]::Pixel)
    $textWidth = if ($withScreenshot) { $width * 0.42 } else { $width - 2 * $left }
    $y = 8 * $unit + $iconSize + 3 * $unit
    $graphics.DrawString($title, $titleFont, $white, $left, $y)
    $y += 13 * $unit
    $taglineBox = New-Object System.Drawing.RectangleF $left, $y, $textWidth, (30 * $unit)
    $graphics.DrawString($tagline, $textFont, $soft, $taglineBox)
    # The tagline wraps to as many lines as the width needs; the points start below its last line.
    $taglineHeight = $graphics.MeasureString($tagline, $textFont, [int]$textWidth).Height
    if ($withPoints) {
        $y += $taglineHeight + 4 * $unit
        foreach ($point in $points) {
            $graphics.DrawString([char]0x2022 + ' ' + $point, $textFont, $white, $left, $y)
            $y += 7 * $unit
        }
    }

    if ($withScreenshot) {
        # The screenshot sits on the right, cut off at the edge like a window behind the text.
        $shotWidth = [int]($width * 0.52)
        $shotHeight = [int]($shotWidth * $screenshot.Height / $screenshot.Width)
        $shotLeft = $width - $shotWidth + [int](6 * $unit)
        $shotTop = [int](($height - $shotHeight) / 2)
        $shadow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(70, 0, 0, 0))
        $graphics.FillRectangle($shadow, $shotLeft + 8, $shotTop + 10, $shotWidth, $shotHeight)
        $graphics.DrawImage($screenshot, $shotLeft, $shotTop, $shotWidth, $shotHeight)
    }

    $bitmap.Save((Join-Path $images $file), [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $bitmap.Dispose()
    "made $file ($width x $height)"
}

New-Cover 1280 720 'cover-1280x720.png' $true $true      # Gumroad cover, Payhip, Ko-fi, Lemon Squeezy
New-Cover 600 600 'thumbnail-600x600.png' $false $false  # Gumroad thumbnail
New-Cover 630 500 'itch-cover-630x500.png' $false $true  # itch.io cover image
New-Cover 1920 1080 'banner-1920x1080.png' $true $true   # itch.io page banner / social posts
$screenshot.Dispose()

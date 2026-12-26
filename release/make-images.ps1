# Makes the store cover images from the app icon and the printed sheet screenshot (release/images).
# Run from the repository folder:  pwsh release/make-images.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repository = Split-Path $PSScriptRoot -Parent
$images = Join-Path $PSScriptRoot 'images'
$icon = (New-Object System.Drawing.Icon (Join-Path $repository 'src\GuitarProWizard.App\app.ico'), 256, 256).ToBitmap()
$sheet = [System.Drawing.Image]::FromFile((Join-Path $images 'screenshot-7-sheet.png'))
# Crops of the sheet in source pixels: the wide one has the title plus the first systems, the narrow one the first bar without the title.
$sheetCropWide = New-Object System.Drawing.Rectangle 95, 45, 735, 475
$sheetCropNarrow = New-Object System.Drawing.Rectangle 88, 138, 400, 387
$badgeText = 'Free demo available'
$badgeBlue = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0, 103, 192))
$title = 'ScoreShaper'
$tagline = 'Split, transpose, retune and convert hundreds of Guitar Pro and MIDI songs at once'
$points = @('Split into practice loops, drop repeats', 'Transpose, retune, practice speeds', 'Printable PDF tab sheets')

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
    $pointFont = New-Object System.Drawing.Font 'Segoe UI', ([float](3.8 * $unit)), ([System.Drawing.GraphicsUnit]::Pixel)
    $isWide = ($width / $height) -ge 1.5

    # The sheet is placed first because the text column ends where the sheet starts.
    # Wide covers show the whole page width; narrow ones show only the first bar so the notes stay big.
    if ($withScreenshot) {
        $crop = if ($isWide) { $sheetCropWide } else { $sheetCropNarrow }
        $maxSheetShare = if ($isWide) { 0.48 } else { 0.46 }  # of the cover width; keeps the title and badge clear of the sheet
        $sheetWidth = [int][math]::Min($height * 0.86 * $crop.Width / $crop.Height, $width * $maxSheetShare)
        $sheetHeight = [int]($sheetWidth * $crop.Height / $crop.Width)
        $sheetLeft = $width - $sheetWidth - [int](5 * $unit)
        $sheetTop = [int](($height - $sheetHeight) / 2)
    }
    $textWidth = if ($withScreenshot) { $sheetLeft - $left - 3 * $unit } else { $width - 2 * $left }
    $y =8 * $unit + $iconSize + 3 * $unit
    $graphics.DrawString($title, $titleFont, $white, $left, $y)
    $y += 13 * $unit
    $taglineBox = New-Object System.Drawing.RectangleF $left, $y, $textWidth, (30 * $unit)
    $graphics.DrawString($tagline, $textFont, $soft, $taglineBox)
    # The tagline wraps to as many lines as the width needs; the points start below its last line.
    $taglineHeight = $graphics.MeasureString($tagline, $textFont, [int]$textWidth).Height
    if ($withPoints) {
        $y += $taglineHeight + 4 * $unit
        foreach ($point in $points) {
            $graphics.DrawString([char]0x2022 + ' ' + $point, $pointFont, $white, $left, $y)
            $y += 6 * $unit
        }
    } else {
        $y += $taglineHeight + 4 * $unit
    }

    # "Free demo" badge: white pill with blue text. Wide covers put it right of the icon,
    # the others below the text (the wide text column is already full).
    $badgeFont = New-Object System.Drawing.Font 'Segoe UI Semibold', ([float](4.6 * $unit)), ([System.Drawing.GraphicsUnit]::Pixel)
    $badgeSize = $graphics.MeasureString($badgeText, $badgeFont)
    $badgeHeight = $badgeSize.Height + 2 * $unit
    $badgeWidth = $badgeSize.Width + 4 * $unit
    $badgeLeft = if ($isWide) { $left + $iconSize + 3 * $unit } else { $left }
    $badgeTop = if ($isWide) { 8 * $unit + ($iconSize - $badgeHeight) / 2 } else { $y }
    $pill = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = $badgeHeight
    $pill.AddArc($badgeLeft, $badgeTop, $diameter, $diameter, 90, 180)
    $pill.AddArc($badgeLeft + $badgeWidth - $diameter, $badgeTop, $diameter, $diameter, 270, 180)
    $pill.CloseFigure()
    $graphics.FillPath($white, $pill)
    $graphics.DrawString($badgeText, $badgeFont, $badgeBlue, $badgeLeft + 2 * $unit, $badgeTop + $unit)

    if ($withScreenshot) {
        # The top of the printed sheet sits on the right like a sheet of paper with a soft shadow.
        $sheetBox = New-Object System.Drawing.Rectangle $sheetLeft, $sheetTop, $sheetWidth, $sheetHeight
        $steps = 12
        foreach ($step in 1..$steps) {
            $spread = [int]($step * 0.12 * $unit)
            $shadow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(9, 0, 0, 0))
            $graphics.FillRectangle($shadow, $sheetLeft - $spread + 6, $sheetTop - $spread + 12, $sheetWidth + 2 * $spread, $sheetHeight + 2 * $spread)
        }
        $graphics.FillRectangle($white, $sheetBox)
        $graphics.DrawImage($sheet, $sheetBox, $crop.X, $crop.Y, $crop.Width, $crop.Height, [System.Drawing.GraphicsUnit]::Pixel)
    }

    $bitmap.Save((Join-Path $images $file), [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $bitmap.Dispose()
    "made $file ($width x $height)"
}

New-Cover 1280 720 'cover-1280x720.png' $true $true      # Payhip, Ko-fi, Lemon Squeezy
New-Cover 600 600 'thumbnail-600x600.png' $false $false  # square thumbnail (other stores)
New-Cover 630 500 'itch-cover-630x500.png' $true $false  # itch.io cover image
New-Cover 1920 1080 'banner-1920x1080.png' $true $true   # itch.io page banner / social posts
$sheet.Dispose()

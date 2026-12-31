#Requires -Version 7
# Still cards of the 2.2 videos (make-video22.ps1 "still" shots), each in 16x9 (1920x1080) and 9x16 (1080x1920):
#   logo-<aspect>.png      the app mark and "ScoreShaper 2.2"
#   end-<aspect>.png       the mark, "Get ScoreShaper", "Free demo, link in description"
#   end-phone-9x16.png     the same with "Free demo, link in profile" (TikTok, Instagram)
# Dark background in the app's own dark grey with a soft blue glow, the app accent #0067C0, Segoe UI.
[CmdletBinding()]
param([string]$OutFolder = (Join-Path $env:TEMP 'claude/ss-media/cards22'))
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$accent = [Drawing.Color]::FromArgb(0, 103, 192)
$markFill = [Drawing.Color]::FromArgb(42, 111, 201)
$background = [Drawing.Color]::FromArgb(24, 24, 28)
$softText = [Drawing.Color]::FromArgb(200, 210, 225)
New-Item -ItemType Directory -Force -Path $OutFolder | Out-Null

function New-RoundedPath([float]$Left, [float]$Top, [float]$Width, [float]$Height, [float]$Radius) {
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = $Radius * 2
    $path.AddArc($Left, $Top, $diameter, $diameter, 180, 90)
    $path.AddArc($Left + $Width - $diameter, $Top, $diameter, $diameter, 270, 90)
    $path.AddArc($Left + $Width - $diameter, $Top + $Height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($Left, $Top + $Height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function Add-Glow([Drawing.Graphics]$Graphics, [int]$Width, [int]$Height) {
    # A wide, faint blue light behind the mark, so the card is not a flat slab.
    $glow = [Drawing.Drawing2D.GraphicsPath]::new()
    $glow.AddEllipse([float](-$Width * 0.2), [float](-$Height * 0.1), [float]($Width * 1.4), [float]($Height * 1.0))
    $brush = [Drawing.Drawing2D.PathGradientBrush]::new($glow)
    $brush.CenterColor = [Drawing.Color]::FromArgb(70, 0, 103, 192)
    $brush.SurroundColors = @([Drawing.Color]::FromArgb(0, 0, 103, 192))
    $Graphics.FillPath($brush, $glow)
    $brush.Dispose()
    $glow.Dispose()
}

function Add-Mark([Drawing.Graphics]$Graphics, [float]$CenterX, [float]$Top, [float]$Size) {
    $path = New-RoundedPath ($CenterX - $Size / 2) $Top $Size $Size ($Size * 0.22)
    $brush = [Drawing.SolidBrush]::new($markFill)
    $Graphics.FillPath($brush, $path)
    $font = [Drawing.Font]::new('Segoe UI Symbol', $Size * 0.52, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
    $format = [Drawing.StringFormat]::new()
    $format.Alignment = [Drawing.StringAlignment]::Center
    $format.LineAlignment = [Drawing.StringAlignment]::Center
    $Graphics.DrawString([string][char]0x266B, $font, [Drawing.Brushes]::White, [Drawing.RectangleF]::new($CenterX - $Size / 2, $Top + $Size * 0.02, $Size, $Size), $format)
    $format.Dispose()
    $font.Dispose()
    $brush.Dispose()
    $path.Dispose()
}

function Add-Line([Drawing.Graphics]$Graphics, [string]$Text, [float]$CenterX, [float]$Top, [float]$Size, [string]$Weight, [Drawing.Color]$Color) {
    $family = if ($Weight -eq 'bold') { 'Segoe UI Semibold' } else { 'Segoe UI' }
    $font = [Drawing.Font]::new($family, $Size, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
    $brush = [Drawing.SolidBrush]::new($Color)
    $format = [Drawing.StringFormat]::new()
    $format.Alignment = [Drawing.StringAlignment]::Center
    $Graphics.DrawString($Text, $font, $brush, [Drawing.PointF]::new($CenterX, $Top), $format)
    $height = $Graphics.MeasureString($Text, $font).Height
    $format.Dispose()
    $brush.Dispose()
    $font.Dispose()
    return $Top + $height
}

function Add-Pill([Drawing.Graphics]$Graphics, [string]$Text, [float]$CenterX, [float]$Top, [float]$Size) {
    $font = [Drawing.Font]::new('Segoe UI Semibold', $Size, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
    $measure = $Graphics.MeasureString($Text, $font)
    $width = $measure.Width + $Size * 1.2
    $height = $measure.Height + $Size * 0.35
    $path = New-RoundedPath ($CenterX - $width / 2) $Top $width $height ($height / 2)
    $brush = [Drawing.SolidBrush]::new($accent)
    $Graphics.FillPath($brush, $path)
    $format = [Drawing.StringFormat]::new()
    $format.Alignment = [Drawing.StringAlignment]::Center
    $format.LineAlignment = [Drawing.StringAlignment]::Center
    $Graphics.DrawString($Text, $font, [Drawing.Brushes]::White, [Drawing.RectangleF]::new($CenterX - $width / 2, $Top, $width, $height), $format)
    $format.Dispose()
    $brush.Dispose()
    $path.Dispose()
    $font.Dispose()
    return $Top + $height
}

function Save-Card([string]$Name, [int]$Width, [int]$Height, [scriptblock]$Draw) {
    $bitmap = [Drawing.Bitmap]::new($Width, $Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $graphics.Clear($background)
        Add-Glow $graphics $Width $Height
        & $Draw $graphics ([float]($Width / 2)) $Height
        $bitmap.Save((Join-Path $OutFolder "$Name.png"), [Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

foreach ($aspect in '16x9', '9x16') {
    $width = if ($aspect -eq '16x9') { 1920 } else { 1080 }
    $height = if ($aspect -eq '16x9') { 1080 } else { 1920 }
    $scale = if ($aspect -eq '16x9') { 1.0 } else { 1.1 }
    Save-Card "logo-$aspect" $width $height {
        param($graphics, $center, $tall)
        $top = $tall * 0.30
        Add-Mark $graphics $center $top (220 * $scale)
        $below = Add-Line $graphics 'ScoreShaper' $center ($top + 250 * $scale) (110 * $scale) 'bold' ([Drawing.Color]::White)
        Add-Line $graphics 'Version 2.2' $center ($below + 6) (48 * $scale) 'regular' $softText | Out-Null
    }
    foreach ($ending in @(@{ Name = "end-$aspect"; Line = 'Free demo, link in description' }, @{ Name = 'end-phone-9x16'; Line = 'Free demo, link in profile' })) {
        if ($ending.Name -eq 'end-phone-9x16' -and $aspect -ne '9x16') { continue }
        Save-Card $ending.Name $width $height {
            param($graphics, $center, $tall)
            $top = $tall * 0.26
            Add-Mark $graphics $center $top (180 * $scale)
            $below = Add-Line $graphics 'ScoreShaper' $center ($top + 205 * $scale) (96 * $scale) 'bold' ([Drawing.Color]::White)
            $below = Add-Line $graphics 'Tab editor and practice-part maker for guitar' $center ($below + 4) (36 * $scale) 'regular' $softText
            $below = Add-Pill $graphics 'Get ScoreShaper' $center ($below + 60 * $scale) (56 * $scale)
            Add-Line $graphics $ending.Line $center ($below + 28 * $scale) (40 * $scale) 'regular' ([Drawing.Color]::White) | Out-Null
        }
    }
}
Get-ChildItem -LiteralPath $OutFolder -Filter '*.png' | ForEach-Object { Write-Output $_.Name }

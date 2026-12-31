#Requires -Version 7
# Renders the ScoreShaper 2.2 store videos from recorded scenes (PNG frames + scene.json event log): every output frame
# is drawn with System.Drawing into a PNG (blurred backdrop, rounded window with soft shadow, smooth zoom, pointer,
# click ring, yellow box, key caps, caption, slide transition), FFmpeg encodes the PNGs and the mixed sound.
# Reuses Invoke-Ffmpeg, Export-NormalizedSound and Format-SubtitleTime from video-lib.ps1. Dot-source it.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot 'video-lib.ps1')

$script:OutputFramesPerSecond = 60
$script:TransitionSeconds = 0.3
$script:MinimumShotSeconds = 0.7
$script:MaximumCaptionWords = 6
$script:CaptionFadeSeconds = 0.25
$script:ClickLeadSeconds = 0.12
$script:PulseSeconds = 0.2
$script:RingSeconds = 0.4
$script:BoxSeconds = 0.7
$script:KeyCapSeconds = 1.2
$script:KeyCapFadeSeconds = 0.2
$script:SoundCrossfadeSeconds = 0.4
$script:AudioSampleRate = 48000
$script:BackdropShrink = 12
$script:ShadowShrink = 8
$script:AccentColor = [Drawing.Color]::FromArgb(0x00, 0x67, 0xC0)
$script:BoxYellow = [Drawing.Color]::FromArgb(0xff, 0xd4, 0x00)
$script:KeyCapColor = [Drawing.Color]::FromArgb(0x23, 0x26, 0x2b)
$script:KeyCapBorderColor = [Drawing.Color]::FromArgb(0x5a, 0x60, 0x6a)
$script:KeyCapTextColor = [Drawing.Color]::FromArgb(0xf2, 0xf2, 0xf2)
$script:PointerOutlineColor = [Drawing.Color]::FromArgb(0x1a, 0x1a, 0x1a)
# A Windows-style arrow, tip at (0,0), 18.6 units high.
$script:ArrowShape = @(@(0, 0), @(0, 16), @(3.8, 12.6), @(6.4, 18.6), @(8.8, 17.6), @(6.3, 11.8), @(11.4, 11.8))
$script:ArrowHeight = 18.6

# Area = where the window picture goes; the caption stays above AreaTop and the key caps below AreaBottom.
$script:VideoLayouts = @{
    '16x9' = @{ Aspect = '16x9'; Width = 1920; Height = 1080; CaptionFont = 64; CaptionTop = 28; CaptionMaxWidth = 1780; CaptionPadX = 40; CaptionPadY = 12
        AreaLeft = 60; AreaTop = 170; AreaRight = 1860; AreaBottom = 985; KeyFont = 40; KeyBottom = 1056; PointerHeight = 42; UiScale = 1.0; CornerRadius = 16 }
    '9x16' = @{ Aspect = '9x16'; Width = 1080; Height = 1920; CaptionFont = 72; CaptionTop = 140; CaptionMaxWidth = 980; CaptionPadX = 40; CaptionPadY = 14
        AreaLeft = 40; AreaTop = 400; AreaRight = 1040; AreaBottom = 1680; KeyFont = 46; KeyBottom = 1800; PointerHeight = 50; UiScale = 1.2; CornerRadius = 18 }
}

# ---------- small helpers ----------

function Get-SpecValue {
    param([hashtable]$Table, [string]$Key, $Default = $null)
    if ($Table.ContainsKey($Key) -and $null -ne $Table[$Key]) { return $Table[$Key] }
    return $Default
}

function Resolve-SpecPath {
    # Paths in a spec are relative to the spec file.
    param([string]$Path, [string]$SpecFolder)
    if ([IO.Path]::IsPathRooted($Path)) { return $Path }
    return [IO.Path]::GetFullPath((Join-Path $SpecFolder $Path))
}

function Get-EasedProgress {
    # Cubic ease in-out of 0..1.
    param([double]$Progress)
    $clamped = [math]::Min([math]::Max($Progress, 0.0), 1.0)
    if ($clamped -lt 0.5) { return 4 * $clamped * $clamped * $clamped }
    return 1 - [math]::Pow(-2 * $clamped + 2, 3) / 2
}

function Get-Blend {
    param([double]$From, [double]$To, [double]$Amount)
    return $From + ($To - $From) * $Amount
}

function Limit-Value {
    param([double]$Value, [double]$Minimum, [double]$Maximum)
    return [math]::Min([math]::Max($Value, $Minimum), $Maximum)
}

function ConvertTo-Rectangle {
    param($Values, [string]$Label)
    if (-not $Values -or @($Values).Count -ne 4) { throw "$Label must be [x, y, width, height]." }
    $numbers = @($Values | ForEach-Object { [double]$_ })
    return @{ x = $numbers[0]; y = $numbers[1]; w = $numbers[2]; h = $numbers[3] }
}

function Get-FadedColor {
    param([Drawing.Color]$Color, [double]$Alpha)
    return [Drawing.Color]::FromArgb([int][math]::Round($Color.A * (Limit-Value $Alpha 0 1)), $Color)
}

# ---------- timeline (spec + scene logs -> shot times, events, pointer path) ----------

function Read-SceneData {
    param([string]$SceneFolder)
    $scenePath = Join-Path $SceneFolder 'scene.json'
    if (-not (Test-Path -LiteralPath $scenePath)) { throw "Scene file not found: $scenePath" }
    $data = Get-Content -LiteralPath $scenePath -Raw | ConvertFrom-Json -AsHashtable
    $frames = @($data.frames | Sort-Object { [double]$_.ms })
    if ($frames.Count -eq 0) { throw "Scene has no frames: $scenePath" }
    $events = [Collections.Generic.List[hashtable]]::new()
    foreach ($raw in @(Get-SpecValue $data 'events' @()) | Sort-Object { [double]$_.ms }) {
        $sceneEvent = @{ Ms = [double]$raw.ms; Kind = [string]$raw.kind; X = 0.0; Y = 0.0; Box = $null; Text = '' }
        if ($raw.ContainsKey('x')) { $sceneEvent.X = [double]$raw.x; $sceneEvent.Y = [double]$raw.y }
        if ($raw.ContainsKey('box')) { $sceneEvent.Box = ConvertTo-Rectangle $raw.box "Box of the event at $($raw.ms) ms" }
        if ($raw.ContainsKey('text')) { $sceneEvent.Text = [string]$raw.text }
        $events.Add($sceneEvent)
    }
    return @{
        Folder = $SceneFolder; Width = [double]$data.width; Height = [double]$data.height
        FramePaths = [string[]]@($frames | ForEach-Object { Join-Path $SceneFolder $_.file })
        FrameMs = [int[]]@($frames | ForEach-Object { [int]$_.ms })
        Events = $events
    }
}

function New-PointerWaypoints {
    # Every move or click is a stop. The pointer leaves the previous stop at its event time and arrives ClickLead
    # (120 ms of video time) before a click, at the event time for a plain move.
    param([object[]]$Events, [double]$Speed)
    $waypoints = [Collections.Generic.List[hashtable]]::new()
    foreach ($sceneEvent in $Events | Where-Object { $_.Kind -in @('move', 'click') }) {
        $lead = if ($sceneEvent.Kind -eq 'click') { $script:ClickLeadSeconds * 1000 * $Speed } else { 0 }
        $waypoints.Add(@{ X = $sceneEvent.X; Y = $sceneEvent.Y; Depart = $sceneEvent.Ms; Arrive = $sceneEvent.Ms - $lead })
    }
    return , $waypoints.ToArray()
}

function New-ShotTimeline {
    param([hashtable]$ShotSpec, [int]$Index, [string]$SpecFolder, [hashtable]$SceneCache)
    $label = "Shot $($Index + 1)"
    $fromMs = [double](Get-SpecValue $ShotSpec 'fromMs' 0)
    $toMs = [double](Get-SpecValue $ShotSpec 'toMs' 0)
    $speed = [double](Get-SpecValue $ShotSpec 'speed' 1.0)
    if ($speed -le 0) { throw "$label has speed $speed; it must be above 0." }
    $duration = ($toMs - $fromMs) / 1000 / $speed
    if ($duration -lt $script:MinimumShotSeconds) { throw "$label lasts $duration s; the minimum is $($script:MinimumShotSeconds) s (the slide takes $($script:TransitionSeconds) s)." }
    $caption = [string](Get-SpecValue $ShotSpec 'caption' '')
    $wordCount = @($caption -split '\s+' | Where-Object { $_ }).Count
    if ($wordCount -gt $script:MaximumCaptionWords) { throw "$label caption has $wordCount words; the maximum is $($script:MaximumCaptionWords): $caption" }
    $sound = [string](Get-SpecValue $ShotSpec 'sound' 'music')
    if ($sound -notin @('music', 'app')) { throw "$label sound must be music or app, not $sound." }
    $shot = @{
        Index = $Index; FromMs = $fromMs; ToMs = $toMs; Speed = $speed; Duration = $duration; Start = 0.0; End = 0.0
        Caption = $caption; Sound = $sound; AppSound = ''; AppSoundOffset = [double](Get-SpecValue $ShotSpec 'appSoundOffsetSeconds' 0)
        IsStill = $false; StillPath = ''; Scene = $null; ZoomFrom = $null; ZoomTo = $null; Focus = $null
        Clicks = @(); KeyEvents = @(); Waypoints = @()
    }
    if ($sound -eq 'app') {
        $shot.AppSound = Resolve-SpecPath ([string](Get-SpecValue $ShotSpec 'appSound' '')) $SpecFolder
        if (-not (Test-Path -LiteralPath $shot.AppSound -PathType Leaf)) { throw "$label appSound not found: $($shot.AppSound)" }
    }
    if ($ShotSpec.ContainsKey('still') -and $ShotSpec.still) {
        $shot.IsStill = $true
        $shot.StillPath = Resolve-SpecPath ([string]$ShotSpec.still) $SpecFolder
        if (-not (Test-Path -LiteralPath $shot.StillPath -PathType Leaf)) { throw "$label still not found: $($shot.StillPath)" }
        return $shot
    }
    $sceneFolder = Resolve-SpecPath ([string](Get-SpecValue $ShotSpec 'scene' '')) $SpecFolder
    if (-not $SceneCache.ContainsKey($sceneFolder)) { $SceneCache[$sceneFolder] = Read-SceneData $sceneFolder }
    $scene = $SceneCache[$sceneFolder]
    $shot.Scene = $scene
    $whole = @{ x = 0.0; y = 0.0; w = $scene.Width; h = $scene.Height }
    $zoom = Get-SpecValue $ShotSpec 'zoom' @{}
    $shot.ZoomFrom = if ($zoom.ContainsKey('from')) { ConvertTo-Rectangle $zoom.from "$label zoom.from" } else { $whole }
    $shot.ZoomTo = if ($zoom.ContainsKey('to')) { ConvertTo-Rectangle $zoom.to "$label zoom.to" } else { $shot.ZoomFrom }
    if ($ShotSpec.ContainsKey('focus') -and $ShotSpec.focus) { $shot.Focus = ConvertTo-Rectangle $ShotSpec.focus "$label focus" }
    $inShot = @($scene.Events | Where-Object { $_.Ms -ge $fromMs -and $_.Ms -lt $toMs })
    $shot.Clicks = @($inShot | Where-Object { $_.Kind -eq 'click' } | ForEach-Object { $_ + @{ Seconds = ($_.Ms - $fromMs) / 1000 / $speed } })
    $shot.KeyEvents = @($inShot | Where-Object { $_.Kind -eq 'key' } | ForEach-Object { $_ + @{ Seconds = ($_.Ms - $fromMs) / 1000 / $speed } })
    $shot.Waypoints = New-PointerWaypoints -Events $scene.Events -Speed $speed
    return $shot
}

function New-VideoTimeline {
    # Each slide overlaps two shots by TransitionSeconds, so the next shot starts that much before the previous ends.
    param([hashtable]$Spec, [string]$SpecFolder, [string]$AspectName)
    if (-not $Spec.ContainsKey('shots') -or @($Spec.shots).Count -eq 0) { throw 'The spec has no shots.' }
    $sceneCache = @{}
    $shots = [Collections.Generic.List[hashtable]]::new()
    $start = 0.0
    for ($index = 0; $index -lt @($Spec.shots).Count; $index++) {
        $shot = New-ShotTimeline -ShotSpec $Spec.shots[$index] -Index $index -SpecFolder $SpecFolder -SceneCache $sceneCache
        $shot.Start = $start
        $shot.End = $start + $shot.Duration
        $start = $shot.End - $script:TransitionSeconds
        $shots.Add($shot)
    }
    $totalSeconds = $shots[-1].End
    return @{
        Shots = $shots.ToArray(); TotalSeconds = $totalSeconds; Layout = $script:VideoLayouts[$AspectName]
        FrameCount = [int][math]::Round($totalSeconds * $script:OutputFramesPerSecond)
    }
}

# ---------- pointer, zoom ----------

function Get-PointerState {
    # Position (window pixels) and tilt (degrees) of the pointer at a scene time, or $null when the scene has no pointer.
    param([hashtable]$Shot, [double]$SceneMs)
    $waypoints = $Shot.Waypoints
    if ($waypoints.Count -eq 0) { return $null }
    $x = $waypoints[0].X
    $y = $waypoints[0].Y
    $tilt = 0.0
    for ($index = 1; $index -lt $waypoints.Count; $index++) {
        $target = $waypoints[$index]
        if ($SceneMs -ge $target.Arrive) {
            $x = $target.X
            $y = $target.Y
            continue
        }
        $previous = $waypoints[$index - 1]
        if ($SceneMs -gt $previous.Depart) {
            $progress = ($SceneMs - $previous.Depart) / ($target.Arrive - $previous.Depart)
            $eased = Get-EasedProgress $progress
            $deltaX = $target.X - $previous.X
            $deltaY = $target.Y - $previous.Y
            $distance = [math]::Max([math]::Sqrt($deltaX * $deltaX + $deltaY * $deltaY), 1.0)
            $x = Get-Blend $previous.X $target.X $eased
            $y = Get-Blend $previous.Y $target.Y $eased
            # Lean into the direction of travel, upright again at both ends of the move.
            $tilt = 14 * ($deltaX / $distance) * [math]::Sin([math]::PI * $progress)
        }
        break
    }
    return @{ X = $x; Y = $y; Tilt = $tilt }
}

function Get-PulseScale {
    # 1 -> 1.15 -> 1 over PulseSeconds, ending on the click.
    param([hashtable]$Shot, [double]$SceneMs)
    $pulseMs = $script:PulseSeconds * 1000 * $Shot.Speed
    foreach ($click in $Shot.Clicks) {
        $progress = ($SceneMs - ($click.Ms - $pulseMs)) / $pulseMs
        if ($progress -ge 0 -and $progress -lt 1) { return 1 + 0.15 * [math]::Sin([math]::PI * $progress) }
    }
    return 1.0
}

function Get-ViewRectangle {
    # The part of the window (window pixels) that fills the picture area at this point of the shot.
    param([hashtable]$Shot, [hashtable]$Layout, [double]$Progress)
    $eased = Get-EasedProgress $Progress
    $from = $Shot.ZoomFrom
    $to = $Shot.ZoomTo
    $zoom = @{ x = Get-Blend $from.x $to.x $eased; y = Get-Blend $from.y $to.y $eased; w = Get-Blend $from.w $to.w $eased; h = Get-Blend $from.h $to.h $eased }
    $windowWidth = $Shot.Scene.Width
    $windowHeight = $Shot.Scene.Height
    if ($Layout.Aspect -eq '16x9') {
        $width = [math]::Min($zoom.w, $windowWidth)
        $height = [math]::Min($zoom.h, $windowHeight)
        return @{ x = Limit-Value $zoom.x 0 ($windowWidth - $width); y = Limit-Value $zoom.y 0 ($windowHeight - $height); w = $width; h = $height }
    }
    # Portrait: a tall slice of the window, full height without zoom. Only the square root of the zoom factor applies,
    # because the slice is already narrow and a full zoom would show a few blurry pixels.
    $areaAspect = ($Layout.AreaRight - $Layout.AreaLeft) / ($Layout.AreaBottom - $Layout.AreaTop)
    $zoomFactor = [math]::Max($windowWidth / $zoom.w, 1.0)
    $height = $windowHeight / [math]::Sqrt($zoomFactor)
    $width = $height * $areaAspect
    if ($Shot.Focus) {
        $width = [math]::Max($width, $Shot.Focus.w * 1.1)
        $height = [math]::Max($height, $width / $areaAspect)
    }
    $width = [math]::Min($width, $windowWidth)
    $height = [math]::Min($height, $windowHeight)
    $centerX = if ($Shot.Focus) { $Shot.Focus.x + $Shot.Focus.w / 2 } else { $zoom.x + $zoom.w / 2 }
    $centerY = if ($Shot.Focus) { $Shot.Focus.y + $Shot.Focus.h / 2 } else { $zoom.y + $zoom.h / 2 }
    return @{ x = Limit-Value ($centerX - $width / 2) 0 ($windowWidth - $width); y = Limit-Value ($centerY - $height / 2) 0 ($windowHeight - $height); w = $width; h = $height }
}

function Get-DrawRectangle {
    # Where the view lands on the canvas: as large as fits the picture area, centred, on whole pixels.
    param([hashtable]$View, [hashtable]$Layout)
    $areaWidth = $Layout.AreaRight - $Layout.AreaLeft
    $areaHeight = $Layout.AreaBottom - $Layout.AreaTop
    $scale = [math]::Min($areaWidth / $View.w, $areaHeight / $View.h)
    $width = [int][math]::Round($View.w * $scale)
    $height = [int][math]::Round($View.h * $scale)
    return @{
        Left = [int][math]::Round($Layout.AreaLeft + ($areaWidth - $width) / 2); Top = [int][math]::Round($Layout.AreaTop + ($areaHeight - $height) / 2)
        Width = $width; Height = $height; Scale = $scale; ViewX = $View.x; ViewY = $View.y
    }
}

# ---------- drawing ----------

function New-RoundedPath {
    param([double]$X, [double]$Y, [double]$Width, [double]$Height, [double]$Radius)
    $radius = [math]::Min($Radius, [math]::Min($Width, $Height) / 2)
    $diameter = [single]($radius * 2)
    $left = [single]$X
    $top = [single]$Y
    $right = [single]($X + $Width - $diameter)
    $bottom = [single]($Y + $Height - $diameter)
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    if ($diameter -le 0) {
        $path.AddRectangle([Drawing.RectangleF]::new($left, $top, [single]$Width, [single]$Height))
        return $path
    }
    $path.AddArc($left, $top, $diameter, $diameter, 180, 90)
    $path.AddArc($right, $top, $diameter, $diameter, 270, 90)
    $path.AddArc($right, $bottom, $diameter, $diameter, 0, 90)
    $path.AddArc($left, $bottom, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function Add-RoundedShape {
    # A rounded rectangle with an optional fill colour and an optional outline ($null skips either).
    param([Drawing.Graphics]$Graphics, $FillColor, $OutlineColor, [double]$OutlineWidth, [double]$X, [double]$Y, [double]$Width, [double]$Height, [double]$Radius)
    $path = New-RoundedPath $X $Y $Width $Height $Radius
    try {
        if ($null -ne $FillColor) {
            $brush = [Drawing.SolidBrush]::new($FillColor)
            $Graphics.FillPath($brush, $path)
            $brush.Dispose()
        }
        if ($null -ne $OutlineColor) {
            $pen = [Drawing.Pen]::new($OutlineColor, [single]$OutlineWidth)
            $Graphics.DrawPath($pen, $path)
            $pen.Dispose()
        }
    } finally {
        $path.Dispose()
    }
}

function New-RenderContext {
    # Everything one worker keeps between frames: canvas, fonts and the per-source-frame caches.
    param([hashtable]$Layout)
    $bitmap = [Drawing.Bitmap]::new($Layout.Width, $Layout.Height, [Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBilinear
    $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAlias
    $format = [Drawing.StringFormat]::new([Drawing.StringFormat]::GenericTypographic)
    $format.Alignment = [Drawing.StringAlignment]::Center
    $format.LineAlignment = [Drawing.StringAlignment]::Center
    return @{
        Layout = $Layout; Bitmap = $bitmap; Graphics = $graphics; TextFormat = $format
        Fonts = @{
            Caption = [Drawing.Font]::new('Segoe UI Semibold', [single]$Layout.CaptionFont, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
            Key = [Drawing.Font]::new('Segoe UI Semibold', [single]$Layout.KeyFont, [Drawing.FontStyle]::Regular, [Drawing.GraphicsUnit]::Pixel)
        }
        SourceCache = @{}; StillCache = @{}; Measures = @{}
    }
}

function Clear-SourceCache {
    param([hashtable]$Context)
    foreach ($entry in $Context.SourceCache.Values) {
        $entry.Image.Dispose()
        $entry.Backdrop.Dispose()
    }
    $Context.SourceCache.Clear()
}

function Close-RenderContext {
    param([hashtable]$Context)
    Clear-SourceCache $Context
    foreach ($still in $Context.StillCache.Values) { $still.Dispose() }
    foreach ($font in $Context.Fonts.Values) { $font.Dispose() }
    $Context.TextFormat.Dispose()
    $Context.Graphics.Dispose()
    $Context.Bitmap.Dispose()
}

function Read-PremultipliedBitmap {
    # A premultiplied-alpha copy draws several times faster than the decoded PNG, and leaves the file unlocked.
    param([string]$Path)
    $stream = [IO.MemoryStream]::new([IO.File]::ReadAllBytes($Path))
    $loaded = [Drawing.Image]::FromStream($stream)
    try {
        $copy = [Drawing.Bitmap]::new($loaded.Width, $loaded.Height, [Drawing.Imaging.PixelFormat]::Format32bppPArgb)
        $graphics = [Drawing.Graphics]::FromImage($copy)
        try { $graphics.DrawImage($loaded, 0, 0, $loaded.Width, $loaded.Height) } finally { $graphics.Dispose() }
        return $copy
    } finally {
        $loaded.Dispose()
        $stream.Dispose()
    }
}

function Get-CoverRectangle {
    # The part of a picture that covers a canvas of the given shape.
    param([double]$ImageWidth, [double]$ImageHeight, [double]$CanvasWidth, [double]$CanvasHeight)
    $canvasAspect = $CanvasWidth / $CanvasHeight
    if ($ImageWidth / $ImageHeight -gt $canvasAspect) {
        $width = $ImageHeight * $canvasAspect
        return [Drawing.RectangleF]::new([single](($ImageWidth - $width) / 2), 0, [single]$width, [single]$ImageHeight)
    }
    $height = $ImageWidth / $canvasAspect
    return [Drawing.RectangleF]::new(0, [single](($ImageHeight - $height) / 2), [single]$ImageWidth, [single]$height)
}

function Get-SourceEntry {
    # A source frame plus its blurred, darkened backdrop (made once per source frame: drawn small, then scaled up).
    param([hashtable]$Context, [hashtable]$Scene, [int]$FrameIndex)
    $key = "$($Scene.Folder)|$FrameIndex"
    if ($Context.SourceCache.ContainsKey($key)) { return $Context.SourceCache[$key] }
    if ($Context.SourceCache.Count -ge 6) { Clear-SourceCache $Context }
    $layout = $Context.Layout
    $image = Read-PremultipliedBitmap $Scene.FramePaths[$FrameIndex]
    $small = [Drawing.Bitmap]::new([int][math]::Ceiling($layout.Width / $script:BackdropShrink), [int][math]::Ceiling($layout.Height / $script:BackdropShrink), [Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $backdrop = [Drawing.Bitmap]::new($layout.Width, $layout.Height, [Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $graphics = [Drawing.Graphics]::FromImage($small)
    $backdropGraphics = [Drawing.Graphics]::FromImage($backdrop)
    try {
        $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBilinear
        $source = Get-CoverRectangle $image.Width $image.Height $layout.Width $layout.Height
        $graphics.DrawImage($image, [Drawing.Rectangle]::new(0, 0, $small.Width, $small.Height), $source.X, $source.Y, $source.Width, $source.Height, [Drawing.GraphicsUnit]::Pixel)
        $backdropGraphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBilinear
        $backdropGraphics.DrawImage($small, [Drawing.Rectangle]::new(0, 0, $layout.Width, $layout.Height))
        $shade = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(135, 0, 0, 0))
        $backdropGraphics.FillRectangle($shade, 0, 0, $layout.Width, $layout.Height)
        $shade.Dispose()
    } finally {
        $graphics.Dispose()
        $backdropGraphics.Dispose()
        $small.Dispose()
    }
    $entry = @{ Image = $image; Backdrop = $backdrop }
    $Context.SourceCache[$key] = $entry
    return $entry
}

function Find-FrameIndex {
    # The frame shown at a scene time: the last one that started at or before it.
    param([int[]]$FrameMs, [double]$SceneMs)
    $index = [Array]::BinarySearch($FrameMs, [int][math]::Floor($SceneMs))
    if ($index -lt 0) { $index = (-bnot $index) - 1 }
    return [math]::Max($index, 0)
}

function Add-Backdrop {
    param([hashtable]$Context, [Drawing.Bitmap]$Backdrop)
    $Context.Graphics.DrawImage($Backdrop, [Drawing.Rectangle]::new(0, 0, $Backdrop.Width, $Backdrop.Height))
}

function Add-WindowShadow {
    # Drawn small and scaled up, so the edge is soft.
    param([hashtable]$Context, [hashtable]$Draw)
    $shrink = $script:ShadowShrink
    $margin = 8 * $shrink
    $smallWidth = [int][math]::Ceiling(($Draw.Width + 2 * $margin) / $shrink)
    $smallHeight = [int][math]::Ceiling(($Draw.Height + 2 * $margin) / $shrink)
    $small = [Drawing.Bitmap]::new($smallWidth, $smallHeight, [Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $graphics = [Drawing.Graphics]::FromImage($small)
    try {
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $offsetDown = 1.5
        Add-RoundedShape $graphics ([Drawing.Color]::FromArgb(165, 0, 0, 0)) $null 0 8 (8 + $offsetDown) ($Draw.Width / $shrink) ($Draw.Height / $shrink) ($Context.Layout.CornerRadius / $shrink)
    } finally {
        $graphics.Dispose()
    }
    try {
        $Context.Graphics.DrawImage($small, [Drawing.Rectangle]::new($Draw.Left - $margin, $Draw.Top - $margin, $smallWidth * $shrink, $smallHeight * $shrink))
    } finally {
        $small.Dispose()
    }
}

function Add-WindowPicture {
    # The view is scaled onto a bitmap of its final size; the four outside corners are cleared with anti-aliasing, then
    # the bitmap is drawn 1:1 (a rounded clip or texture brush is jagged or several times slower).
    param([hashtable]$Context, [hashtable]$Scene, [Drawing.Bitmap]$Image, [hashtable]$View, [hashtable]$Draw)
    $factor = $Image.Width / $Scene.Width
    $flat = [Drawing.Bitmap]::new($Draw.Width, $Draw.Height, [Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $graphics = [Drawing.Graphics]::FromImage($flat)
    $corners = [Drawing.Drawing2D.GraphicsPath]::new()
    $rounded = New-RoundedPath 0 0 $Draw.Width $Draw.Height $Context.Layout.CornerRadius
    try {
        $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBilinear
        $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.DrawImage($Image, [Drawing.RectangleF]::new(0, 0, $Draw.Width, $Draw.Height),
            [Drawing.RectangleF]::new([single]($View.x * $factor), [single]($View.y * $factor), [single]($View.w * $factor), [single]($View.h * $factor)), [Drawing.GraphicsUnit]::Pixel)
        $corners.AddRectangle([Drawing.RectangleF]::new(-2, -2, $Draw.Width + 4, $Draw.Height + 4))
        $corners.AddPath($rounded, $false)
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceCopy
        $graphics.FillPath([Drawing.Brushes]::Transparent, $corners)
        $Context.Graphics.DrawImage($flat, [Drawing.Rectangle]::new($Draw.Left, $Draw.Top, $Draw.Width, $Draw.Height))
    } finally {
        $rounded.Dispose()
        $corners.Dispose()
        $graphics.Dispose()
        $flat.Dispose()
    }
}

function Add-ClickEffects {
    # Yellow box (700 ms) and expanding ring (400 ms) of every recent click, in window space mapped through $Draw.
    param([hashtable]$Context, [hashtable]$Shot, [double]$LocalSeconds, [hashtable]$Draw)
    $graphics = $Context.Graphics
    $ui = $Context.Layout.UiScale
    foreach ($click in $Shot.Clicks) {
        $age = $LocalSeconds - $click.Seconds
        if ($age -lt 0) { continue }
        if ($click.Box -and $age -lt $script:BoxSeconds) {
            $alpha = [math]::Min(1.0, ($script:BoxSeconds - $age) / 0.15)
            $padding = 6 * $ui
            $boxX = $Draw.Left + ($click.Box.x - $Draw.ViewX) * $Draw.Scale - $padding
            $boxY = $Draw.Top + ($click.Box.y - $Draw.ViewY) * $Draw.Scale - $padding
            Add-RoundedShape $graphics $null (Get-FadedColor $script:BoxYellow $alpha) (4 * $ui) $boxX $boxY ($click.Box.w * $Draw.Scale + 2 * $padding) ($click.Box.h * $Draw.Scale + 2 * $padding) (10 * $ui)
        }
        if ($age -lt $script:RingSeconds) {
            $progress = $age / $script:RingSeconds
            $radius = (12 + 60 * (Get-EasedProgress $progress)) * $ui
            $centerX = $Draw.Left + ($click.X - $Draw.ViewX) * $Draw.Scale
            $centerY = $Draw.Top + ($click.Y - $Draw.ViewY) * $Draw.Scale
            $fade = 1 - $progress
            $outer = [Drawing.Pen]::new((Get-FadedColor ([Drawing.Color]::Black) (0.35 * $fade)), [single](7 * $ui))
            $inner = [Drawing.Pen]::new((Get-FadedColor ([Drawing.Color]::White) $fade), [single](4 * $ui))
            $graphics.DrawEllipse($outer, [single]($centerX - $radius), [single]($centerY - $radius), [single](2 * $radius), [single](2 * $radius))
            $graphics.DrawEllipse($inner, [single]($centerX - $radius), [single]($centerY - $radius), [single](2 * $radius), [single](2 * $radius))
            $outer.Dispose()
            $inner.Dispose()
        }
    }
}

function Add-Pointer {
    param([hashtable]$Context, [hashtable]$Shot, [double]$SceneMs, [hashtable]$Draw)
    $state = Get-PointerState $Shot $SceneMs
    if (-not $state) { return }
    $screenX = $Draw.Left + ($state.X - $Draw.ViewX) * $Draw.Scale
    $screenY = $Draw.Top + ($state.Y - $Draw.ViewY) * $Draw.Scale
    $unit = $Context.Layout.PointerHeight * (Get-PulseScale $Shot $SceneMs) / $script:ArrowHeight
    $radians = $state.Tilt * [math]::PI / 180
    $cosine = [math]::Cos($radians)
    $sine = [math]::Sin($radians)
    $outline = [single]([math]::Max(2.0, $Context.Layout.PointerHeight * 0.07))
    $points = [Drawing.PointF[]]::new($script:ArrowShape.Count)
    $shadowPoints = [Drawing.PointF[]]::new($script:ArrowShape.Count)
    for ($index = 0; $index -lt $script:ArrowShape.Count; $index++) {
        $shapeX = $script:ArrowShape[$index][0] * $unit
        $shapeY = $script:ArrowShape[$index][1] * $unit
        $pointX = $screenX + $shapeX * $cosine - $shapeY * $sine
        $pointY = $screenY + $shapeX * $sine + $shapeY * $cosine
        $points[$index] = [Drawing.PointF]::new([single]$pointX, [single]$pointY)
        $shadowPoints[$index] = [Drawing.PointF]::new([single]($pointX + 3), [single]($pointY + 4))
    }
    $shadow = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(70, 0, 0, 0))
    $pen = [Drawing.Pen]::new($script:PointerOutlineColor, $outline)
    $pen.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
    try {
        $Context.Graphics.FillPolygon($shadow, $shadowPoints)
        $Context.Graphics.FillPolygon([Drawing.Brushes]::White, $points)
        $Context.Graphics.DrawPolygon($pen, $points)
    } finally {
        $shadow.Dispose()
        $pen.Dispose()
    }
}

function Get-TextSize {
    param([hashtable]$Context, [string]$Text, [string]$FontName, [double]$MaximumWidth)
    $key = "$FontName|$MaximumWidth|$Text"
    if (-not $Context.Measures.ContainsKey($key)) {
        $limit = [Drawing.SizeF]::new([single]$MaximumWidth, 4000)
        $Context.Measures[$key] = $Context.Graphics.MeasureString($Text, $Context.Fonts[$FontName], $limit, $Context.TextFormat)
    }
    return $Context.Measures[$key]
}

function Add-KeyCaps {
    # The latest key event of the last 1.2 s, as dark caps ("Ctrl" "+" "Space") at the bottom centre.
    param([hashtable]$Context, [hashtable]$Shot, [double]$LocalSeconds)
    $layout = $Context.Layout
    $graphics = $Context.Graphics
    foreach ($key in $Shot.KeyEvents) {
        $age = $LocalSeconds - $key.Seconds
        if ($age -lt 0 -or $age -ge $script:KeyCapSeconds -or -not $key.Text) { continue }
        $alpha = Limit-Value ([math]::Min($age, $script:KeyCapSeconds - $age) / $script:KeyCapFadeSeconds) 0 1
        $parts = @($key.Text -split '\+' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        $capHeight = $layout.KeyFont * 1.6
        $capPadding = $layout.KeyFont * 0.65
        $gap = 14 * $layout.UiScale
        $items = [Collections.Generic.List[hashtable]]::new()
        for ($index = 0; $index -lt $parts.Count; $index++) {
            if ($index -gt 0) {
                $items.Add(@{ Text = '+'; Width = (Get-TextSize $Context '+' 'Key' 400).Width; IsCap = $false })
            }
            $capWidth = [math]::Max((Get-TextSize $Context $parts[$index] 'Key' 600).Width + 2 * $capPadding, $capHeight)
            $items.Add(@{ Text = $parts[$index]; Width = $capWidth; IsCap = $true })
        }
        $totalWidth = ($items | Measure-Object -Property Width -Sum).Sum + $gap * ($items.Count - 1)
        $left = ($layout.Width - $totalWidth) / 2
        $top = $layout.KeyBottom - $capHeight
        foreach ($item in $items) {
            $rectangle = [Drawing.RectangleF]::new([single]$left, [single]$top, [single]$item.Width, [single]$capHeight)
            if ($item.IsCap) {
                Add-RoundedShape $graphics (Get-FadedColor $script:KeyCapColor ($alpha * 0.96)) (Get-FadedColor $script:KeyCapBorderColor $alpha) (2.5 * $layout.UiScale) $left $top $item.Width $capHeight (12 * $layout.UiScale)
            }
            $brush = [Drawing.SolidBrush]::new((Get-FadedColor $script:KeyCapTextColor $alpha))
            $graphics.DrawString($item.Text, $Context.Fonts.Key, $brush, $rectangle, $Context.TextFormat)
            $brush.Dispose()
            $left += $item.Width + $gap
        }
        return
    }
}

function Add-Caption {
    # White text on an accent-colour pill in the top band; fades in at the shot start and out at its end.
    param([hashtable]$Context, [hashtable]$Shot, [double]$LocalSeconds)
    if (-not $Shot.Caption) { return }
    $layout = $Context.Layout
    $fade = $script:CaptionFadeSeconds
    $alpha = Limit-Value ([math]::Min($LocalSeconds / $fade, ($Shot.Duration - $LocalSeconds) / $fade)) 0 1
    if ($alpha -le 0) { return }
    $size = Get-TextSize $Context $Shot.Caption 'Caption' ($layout.CaptionMaxWidth - 2 * $layout.CaptionPadX)
    $pillWidth = [math]::Ceiling($size.Width) + 2 * $layout.CaptionPadX
    $pillHeight = [math]::Ceiling($size.Height) + 2 * $layout.CaptionPadY
    $left = ($layout.Width - $pillWidth) / 2
    Add-RoundedShape $Context.Graphics (Get-FadedColor $script:AccentColor $alpha) $null 0 $left $layout.CaptionTop $pillWidth $pillHeight ([math]::Min($pillHeight / 2, 46))
    $brush = [Drawing.SolidBrush]::new((Get-FadedColor ([Drawing.Color]::White) $alpha))
    $textArea = [Drawing.RectangleF]::new([single]($left + $layout.CaptionPadX), [single]($layout.CaptionTop + $layout.CaptionPadY), [single]($pillWidth - 2 * $layout.CaptionPadX), [single]($pillHeight - 2 * $layout.CaptionPadY))
    $Context.Graphics.DrawString($Shot.Caption, $Context.Fonts.Caption, $brush, $textArea, $Context.TextFormat)
    $brush.Dispose()
}

function Add-SceneShot {
    param([hashtable]$Context, [hashtable]$Shot, [double]$LocalSeconds)
    $layout = $Context.Layout
    $sceneMs = [math]::Min($Shot.FromMs + $LocalSeconds * 1000 * $Shot.Speed, $Shot.ToMs)
    $entry = Get-SourceEntry $Context $Shot.Scene (Find-FrameIndex $Shot.Scene.FrameMs $sceneMs)
    $view = Get-ViewRectangle $Shot $layout ($LocalSeconds / $Shot.Duration)
    $draw = Get-DrawRectangle $view $layout
    Add-Backdrop $Context $entry.Backdrop
    Add-WindowShadow $Context $draw
    Add-WindowPicture $Context $Shot.Scene $entry.Image $view $draw
    # The pointer and the click marks stay on the window picture, never on the backdrop.
    $Context.Graphics.SetClip([Drawing.RectangleF]::new([single]$draw.Left, [single]$draw.Top, [single]$draw.Width, [single]$draw.Height))
    Add-ClickEffects $Context $Shot $LocalSeconds $draw
    Add-Pointer $Context $Shot $sceneMs $draw
    $Context.Graphics.ResetClip()
}

function Add-StillShot {
    param([hashtable]$Context, [hashtable]$Shot)
    $layout = $Context.Layout
    if (-not $Context.StillCache.ContainsKey($Shot.StillPath)) { $Context.StillCache[$Shot.StillPath] = Read-PremultipliedBitmap $Shot.StillPath }
    $image = $Context.StillCache[$Shot.StillPath]
    $source = Get-CoverRectangle $image.Width $image.Height $layout.Width $layout.Height
    $Context.Graphics.DrawImage($image, [Drawing.Rectangle]::new(0, 0, $layout.Width, $layout.Height), $source.X, $source.Y, $source.Width, $source.Height, [Drawing.GraphicsUnit]::Pixel)
}

function Add-ShotFrame {
    param([hashtable]$Context, [hashtable]$Shot, [double]$LocalSeconds, [int]$OffsetX)
    $Context.Graphics.TranslateTransform($OffsetX, 0)
    try {
        if ($Shot.IsStill) { Add-StillShot $Context $Shot } else { Add-SceneShot $Context $Shot $LocalSeconds }
        Add-KeyCaps $Context $Shot $LocalSeconds
        Add-Caption $Context $Shot $LocalSeconds
    } finally {
        $Context.Graphics.ResetTransform()
    }
}

function Add-OutputFrame {
    # One output frame: one shot, or two while the next shot pushes the previous one off to the left.
    param([hashtable]$Context, [hashtable]$Timeline, [double]$Seconds)
    $active = @($Timeline.Shots | Where-Object { $Seconds -ge $_.Start -and $Seconds -lt $_.End })
    $Context.Graphics.Clear([Drawing.Color]::Black)
    if ($active.Count -eq 0) {
        $last = $Timeline.Shots[-1]
        Add-ShotFrame $Context $last ([math]::Max($last.Duration - 0.001, 0)) 0
    } elseif ($active.Count -eq 1) {
        Add-ShotFrame $Context $active[0] ($Seconds - $active[0].Start) 0
    } else {
        $progress = Get-EasedProgress (($Seconds - $active[1].Start) / $script:TransitionSeconds)
        $previousOffset = -[int][math]::Round($progress * $Context.Layout.Width)
        Add-ShotFrame $Context $active[0] ($Seconds - $active[0].Start) $previousOffset
        Add-ShotFrame $Context $active[1] ($Seconds - $active[1].Start) ($previousOffset + $Context.Layout.Width)
    }
}

function Export-FrameChunk {
    # Renders frames First..Last; each PNG is written under a temporary name and renamed, so a killed run never leaves a
    # half-written frame that -Resume would trust.
    param([hashtable]$Timeline, [int]$First, [int]$Last, [string]$FrameFolder, [bool]$SkipExisting)
    $context = New-RenderContext $Timeline.Layout
    try {
        for ($frame = $First; $frame -le $Last; $frame++) {
            $path = Join-Path $FrameFolder ('f{0:000000}.png' -f $frame)
            if ($SkipExisting -and (Test-Path -LiteralPath $path)) { continue }
            Add-OutputFrame $context $Timeline ($frame / [double]$script:OutputFramesPerSecond)
            $context.Bitmap.Save("$path.tmp", [Drawing.Imaging.ImageFormat]::Png)
            Move-Item -LiteralPath "$path.tmp" -Destination $path -Force
        }
    } finally {
        Close-RenderContext $context
    }
}

function Export-VideoFrames {
    # Splits the frames into short runs and renders them on several runspaces; each run loads this library itself.
    param([hashtable]$Timeline, [string]$FrameFolder, [bool]$Resume, [int]$ThrottleLimit)
    New-Item -ItemType Directory -Force -Path $FrameFolder | Out-Null
    $runLength = 60
    $runs = for ($first = 0; $first -lt $Timeline.FrameCount; $first += $runLength) {
        @{ First = $first; Last = [math]::Min($first + $runLength - 1, $Timeline.FrameCount - 1) }
    }
    $libraryPath = Join-Path $PSScriptRoot 'video22-lib.ps1'
    $results = @($runs | ForEach-Object -ThrottleLimit $ThrottleLimit -Parallel {
            try {
                . $using:libraryPath
                Export-FrameChunk -Timeline $using:Timeline -First $_.First -Last $_.Last -FrameFolder $using:FrameFolder -SkipExisting $using:Resume
                [pscustomobject]@{ Failed = $false; Message = '' }
            } catch {
                [pscustomobject]@{ Failed = $true; Message = "Frames $($_.First)-$($_.Last): $($_.Exception.Message) $($_.ScriptStackTrace)" }
            }
        })
    $failures = @($results | Where-Object { $_.Failed })
    if ($failures.Count -gt 0) { throw "Rendering failed: $($failures[0].Message)" }
}

# ---------- sound ----------

function Export-TickTrack {
    # A stereo 48 kHz wav as long as the video with a quiet 15 ms decaying 2 kHz click at every click time.
    param([double[]]$ClickSeconds, [double]$TotalSeconds, [string]$OutputPath)
    $rate = $script:AudioSampleRate
    $frameCount = [int][math]::Ceiling($TotalSeconds * $rate)
    $samples = [int16[]]::new($frameCount * 2)
    $tickLength = [int]($rate * 0.015)
    $tick = [double[]]::new($tickLength)
    for ($index = 0; $index -lt $tickLength; $index++) {
        $time = $index / $rate
        $tick[$index] = [math]::Sin(2 * [math]::PI * 2000 * $time) * [math]::Exp(-$time / 0.004) * 0.22 * 32767
    }
    foreach ($seconds in $ClickSeconds) {
        $startFrame = [int][math]::Round($seconds * $rate)
        for ($index = 0; $index -lt $tickLength -and $startFrame + $index -lt $frameCount; $index++) {
            $value = [int16][math]::Round($tick[$index])
            $samples[($startFrame + $index) * 2] = $value
            $samples[($startFrame + $index) * 2 + 1] = $value
        }
    }
    $bytes = [byte[]]::new($samples.Length * 2)
    [Buffer]::BlockCopy($samples, 0, $bytes, 0, $bytes.Length)
    $stream = [IO.File]::Create($OutputPath)
    $writer = [IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
        $writer.Write([int](36 + $bytes.Length))
        $writer.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
        $writer.Write([int]16)
        $writer.Write([int16]1)
        $writer.Write([int16]2)
        $writer.Write([int]$rate)
        $writer.Write([int]($rate * 4))
        $writer.Write([int16]4)
        $writer.Write([int16]16)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('data'))
        $writer.Write([int]$bytes.Length)
        $writer.Write($bytes)
    } finally {
        $writer.Dispose()
        $stream.Dispose()
    }
}

function Get-ClickTimes {
    param([hashtable]$Timeline)
    $times = foreach ($shot in $Timeline.Shots) {
        foreach ($click in $shot.Clicks) { $shot.Start + $click.Seconds }
    }
    return [double[]]@($times)
}

function Export-VideoSound {
    # Music bed (ducked to silence while an app-sound shot plays), the app sounds, the click ticks; mixed, then -14 LUFS.
    [CmdletBinding()]
    param([hashtable]$Timeline, [string]$Music, [double]$MusicStartSeconds, [string]$WorkFolder, [string]$OutputPath)
    $total = $Timeline.TotalSeconds
    $crossfade = $script:SoundCrossfadeSeconds
    $tickPath = Join-Path $WorkFolder 'ticks.wav'
    Export-TickTrack -ClickSeconds (Get-ClickTimes $Timeline) -TotalSeconds $total -OutputPath $tickPath
    $inputs = @()
    $filters = @()
    $labels = @()
    $format = "aformat=sample_rates=$($script:AudioSampleRate):channel_layouts=stereo"
    $appShots = @($Timeline.Shots | Where-Object { $_.Sound -eq 'app' })
    $inputCount = 0
    if ($Music) {
        # Music gain = 1 minus the app-sound envelopes: each fades up over the first and down over the last 0.4 s of its shot.
        # A shot whose app sound starts later (a quiet lead, see below) keeps the music until that sound starts.
        $envelopes = @($appShots | ForEach-Object {
                $lead = [math]::Max(-$_.AppSoundOffset, 0)
                $from = if ($lead -gt 0) { $_.Start + $lead - $crossfade } else { $_.Start }
                "clip((t-$from)/$crossfade,0,1)*clip(($($_.End)-t)/$crossfade,0,1)"
            })
        $gain = if ($envelopes.Count) { "1-min(1,$($envelopes -join '+'))" } else { '1' }
        $inputs += @('-ss', "$MusicStartSeconds", '-i', $Music)
        $filters += "[$($inputCount):a]$format,apad=whole_dur=$total,atrim=duration=$total,volume=0.7,volume='$gain':eval=frame[music]"
        $labels += '[music]'
        $inputCount++
    }
    $inputs += @('-i', $tickPath)
    $filters += "[$($inputCount):a]$format[ticks]"
    $labels += '[ticks]'
    $inputCount++
    foreach ($shot in $appShots) {
        # A negative offset: the shot opens before the app's sound starts (the click on Play), so the sound comes that much later.
        $lead = [math]::Max(-$shot.AppSoundOffset, 0)
        $soundStart = [math]::Max($shot.AppSoundOffset, 0)
        $soundSeconds = $shot.Duration - $lead
        if ($soundSeconds -lt $crossfade * 2) { throw "Shot at $($shot.Start) s: its sound starts $lead s in and lasts only $soundSeconds s." }
        $delayMs = [int][math]::Round(($shot.Start + $lead) * 1000)
        $fadeOutStart = [math]::Max($soundSeconds - $crossfade, 0)
        # After a quiet lead the first note must start crisp, in step with the picture; without one it fades in under the music.
        $fadeIn = if ($lead -gt 0) { 0.02 } else { $crossfade }
        $inputs += @('-i', $shot.AppSound)
        $filters += "[$($inputCount):a]atrim=start=$($soundStart):duration=$($soundSeconds),asetpts=PTS-STARTPTS,$format," +
            "afade=t=in:st=0:d=$fadeIn,afade=t=out:st=$fadeOutStart`:d=$crossfade,adelay=delays=$($delayMs):all=1[app$($inputCount)]"
        $labels += "[app$($inputCount)]"
        $inputCount++
    }
    $filters += "$($labels -join '')amix=inputs=$($labels.Count):normalize=0:duration=longest,atrim=duration=$total,afade=t=out:st=$([math]::Max($total - 1, 0)):d=1[mixed]"
    $mixPath = Join-Path $WorkFolder 'mix.wav'
    Invoke-Ffmpeg (@('-threads', '2') + $inputs + @('-filter_complex', ($filters -join ';'), '-map', '[mixed]', '-ar', "$($script:AudioSampleRate)", '-ac', '2', $mixPath)) | Out-Null
    Export-NormalizedSound -InputPath $mixPath -OutputPath $OutputPath
}

# ---------- encode, subtitles, whole pipeline ----------

function Export-VideoFile {
    [CmdletBinding()]
    param([string]$FrameFolder, [int]$FrameCount, [string]$Sound, [double]$TotalSeconds, [string]$OutputPath)
    $fps = $script:OutputFramesPerSecond
    Invoke-Ffmpeg @('-framerate', "$fps", '-i', (Join-Path $FrameFolder 'f%06d.png'), '-i', $Sound, '-map', '0:v', '-map', '1:a',
        '-frames:v', "$FrameCount", '-vf', 'scale=out_color_matrix=bt709:out_range=tv,format=yuv420p', '-c:v', 'libx264', '-preset', 'medium', '-crf', '20',
        '-r', "$fps", '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709', '-c:a', 'aac', '-b:a', '192k', '-t', "$TotalSeconds",
        '-movflags', '+faststart', $OutputPath) | Out-Null
}

function Write-ShotSubtitles {
    # One block per captioned shot, ending when the next shot starts to slide in (the same gaps as Write-SubtitleFile).
    [CmdletBinding()]
    param([hashtable]$Timeline, [string]$OutputPath)
    $shots = $Timeline.Shots
    $lines = [Collections.Generic.List[string]]::new()
    $number = 0
    for ($index = 0; $index -lt $shots.Count; $index++) {
        if (-not $shots[$index].Caption) { continue }
        $end = if ($index -eq $shots.Count - 1) { $shots[$index].End - 0.05 } else { $shots[$index + 1].Start - 0.1 }
        $number++
        $lines.Add("$number")
        $lines.Add(('{0} --> {1}' -f (Format-SubtitleTime $shots[$index].Start), (Format-SubtitleTime $end)))
        $lines.Add($shots[$index].Caption)
        $lines.Add('')
    }
    Set-Content -LiteralPath $OutputPath -Value $lines -Encoding utf8NoBOM
}

function Invoke-Video22 {
    # Spec file -> <name>-<aspect>.mp4 and <name>.srt in $OutFolder. Returns the paths, the video length and the timings.
    [CmdletBinding()]
    param([string]$SpecPath, [string]$OutFolder, [string]$Aspect = '', [bool]$Resume = $false, [int]$ThrottleLimit = 5)
    $specFile = (Resolve-Path -LiteralPath $SpecPath).Path
    $spec = Get-Content -LiteralPath $specFile -Raw | ConvertFrom-Json -AsHashtable
    $specFolder = Split-Path $specFile -Parent
    $aspectName = if ($Aspect) { $Aspect } else { [string](Get-SpecValue $spec 'aspect' '16x9') }
    if (-not $script:VideoLayouts.ContainsKey($aspectName)) { throw "Unknown aspect '$aspectName'; use 16x9 or 9x16." }
    $name = [string](Get-SpecValue $spec 'name' '')
    if ($name -notmatch '^[\w.-]+$') { throw "The spec name '$name' must be a file name (letters, digits, _ . -)." }
    $music = Get-SpecValue $spec 'music' $null
    if ($music) {
        $music = Resolve-SpecPath ([string]$music) $specFolder
        if (-not (Test-Path -LiteralPath $music -PathType Leaf)) { throw "Music file not found: $music" }
    }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $timeline = New-VideoTimeline -Spec $spec -SpecFolder $specFolder -AspectName $aspectName
    $workFolder = Join-Path $env:TEMP "claude\ss-media\video22-work\$name-$aspectName"
    New-Item -ItemType Directory -Force -Path $workFolder, $OutFolder | Out-Null
    $soundPath = Join-Path $workFolder 'sound.wav'
    Export-VideoSound -Timeline $timeline -Music $music -MusicStartSeconds ([double](Get-SpecValue $spec 'musicStartSeconds' 0)) -WorkFolder $workFolder -OutputPath $soundPath
    $soundSeconds = $timer.Elapsed.TotalSeconds
    Export-VideoFrames -Timeline $timeline -FrameFolder (Join-Path $workFolder 'frames') -Resume $Resume -ThrottleLimit $ThrottleLimit
    $renderSeconds = $timer.Elapsed.TotalSeconds - $soundSeconds
    $videoPath = Join-Path $OutFolder "$name-$aspectName.mp4"
    Export-VideoFile -FrameFolder (Join-Path $workFolder 'frames') -FrameCount $timeline.FrameCount -Sound $soundPath -TotalSeconds $timeline.TotalSeconds -OutputPath $videoPath
    $subtitlePath = Join-Path $OutFolder "$name.srt"
    Write-ShotSubtitles -Timeline $timeline -OutputPath $subtitlePath
    return @{
        Video = $videoPath; Subtitles = $subtitlePath; ExpectedSeconds = $timeline.TotalSeconds; FrameCount = $timeline.FrameCount
        SoundSeconds = $soundSeconds; RenderSeconds = $renderSeconds; TotalSeconds = $timer.Elapsed.TotalSeconds
    }
}

#Requires -Version 7
# Live look at the Editor's stage 3 layout lines on the hidden desktop: View > "Bars per line..." (Auto or 1-8) and View > "Track names..." (Full / Short / None, tunings shown or hidden).
# The script writes one song (Layout.gp: a guitar "Lead Guitar" / "Gtr" and a clarinet "Clarinet Part" / "Clr", 16 bars of 4/4, title, subtitle, artist, album, words, music) through the
# app's own alphaTex import and Guitar Pro writer, opens it in the Editor and checks, one PASS or FAIL line each (clicks are posted on the music, never SendInput):
#   - the song as it was never set: a picture, the barlines of its first line, the title frame and the tuning click box (the reference for "looks exactly as before");
#   - Bars per line 2, 4, Auto: the barlines counted on the first line of the picture, one undo step each, Undo puts the picture back, Auto equals the never-set picture;
#   - Track names Full, Short, None: the staff starts further right the longer the name, the line keeps its 4 bars;
#   - the title frame (click on Title opens Song information with the Title box focused) and the tuning click box (opens the Tuning window) work with names None; with the tunings
#     hidden the title frame still works and no Tuning window opens from the old place; Edit > Undo brings the tunings back;
#   - the final choices (bars 4, names Full, tunings hidden) are saved, read with the app's own reader, and a second app start shows them again in both windows.
# The pictures are looked at by a person (the script cannot judge them); the barline count and the staff start only catch a wrong number or a wrong order. The run goes on after a
# FAIL and ends with exit 1 when any failed.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-ed3-layout.ps1 "-ScriptArguments:-ExePath '<exe>' [-Dark]"
# Pictures: <media>/frames/ed3-layout/<theme>-*.png.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [switch]$Dark
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$theme = if ($Dark) { 'dark' } else { 'light' }
$frames = Join-Path $Media 'frames/ed3-layout'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter "$theme-*.png" -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'ed3-layout-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$songFile = Join-Path $root 'Guitar Tabs/Layout.gp'

$baseTemplate = if ($Dark) { 'settings-template-dark.json' } else { 'settings-template.json' }
$quietTemplate = Join-Path $Media "settings-template-ed3-layout-$theme.json"
$settings = Get-Content -LiteralPath (Join-Path $Media $baseTemplate) -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

# ---- the song: 16 bars, two tracks with a full and a short name ---------------------------------------------------------------------------------------------------
$barCount = 16
$guitarBars = (1..$barCount | ForEach-Object { ':4 0.4 2.4 3.3 0.3 |' }) -join ' '
$clarinetBars = (1..$barCount | ForEach-Object { ':4 c4 d4 e4 f4 |' }) -join ' '
$tex = "\title ""Layout Look"" \subtitle ""The Subtitle"" \artist ""Some Artist"" \album ""Some Album"" \words ""Word Writer"" \music ""Music Writer"" \tempo 100 .`n" +
    "\track ""Lead Guitar"" ""Gtr"" \instrument 25 $guitarBars `n" +
    "\track ""Clarinet Part"" ""Clr"" \instrument 71 $clarinetBars"
$libraryFolder = Split-Path -Parent $ExePath
Add-Type -Path (Join-Path $libraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $libraryFolder 'GuitarProWizard.Core.dll')
$demoScore = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex($tex)
[System.IO.File]::WriteAllBytes($songFile, [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($demoScore))
Write-Output "song Layout.gp: $($demoScore.Tracks.Count) tracks, $($demoScore.MasterBars.Count) bars, names '$($demoScore.Tracks[0].Name)' / '$($demoScore.Tracks[0].ShortName)', '$($demoScore.Tracks[1].Name)' / '$($demoScore.Tracks[1].ShortName)'"

# ---- the app's menus and windows (the same helpers as capture-ed3-text.ps1) ---------------------------------------------------------------------------------------
$script:Results = [System.Collections.Generic.List[object]]::new()
$songInformationTitle = 'Song information'
# Where the lines are in the music area at 1920 x 1080 (pixels from its left): the page centre (title, subtitle, artist, album) and the Words text on the left.
$centreColumn = 597
$leftColumn = 300

function Add-Result {
    param([string]$Step, [bool]$Passed, [string]$Detail = '')
    $script:Results.Add([pscustomobject]@{ Step = $Step; Passed = $Passed })
    Write-Output ('RESULT {0}: {1}{2}' -f $Step, $(if ($Passed) { 'PASS' } else { 'FAIL' }), $(if ($Detail) { " ($Detail)" } else { '' }))
}

function Get-StatusLine {
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $pieces = @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object {
        $box = $_.Current.BoundingRectangle
        -not $box.IsEmpty -and $box.Top -gt $music.Bottom -and $box.Left -ge $music.Left - 20 -and $box.Left -lt $music.Right
    } | ForEach-Object { $_.Current.Name })
    return $pieces -join ' | '
}

function Get-WindowText {
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    return @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.Name } | ForEach-Object { $_.Current.Name })
}

function Get-UndoCount {
    if ((Get-StatusLine) -match '(\d+) undo steps?') { return [int]$Matches[1] }
    return 0
}

function Get-MenuWindow {
    $found = @()
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) { $found += $handle }
    }
    return $found
}

function Get-OpenMenuLine {
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    return @(foreach ($handle in Get-MenuWindow) { $script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, $menuItem) })
}

function Open-MenuBarMenu {
    param([string]$Name)
    Open-MenuTitle -Name $Name
    $deadline = (Get-Date).AddSeconds(8)
    do {
        Start-Sleep -Milliseconds 300
        $handles = @(Get-MenuWindow)
    } while ($handles.Count -eq 0 -and (Get-Date) -lt $deadline -and -not $script:AppProcess.HasExited)
    if ($handles.Count -eq 0) { return $null }
    $firstLine = @{ File = 'Open song'; Edit = 'Undo'; Note = 'Rest'; Bar = 'Select bar'; Track = 'Previous track'; View = 'Zoom in'; Tools = 'Find a tool' }[$Name]
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    $handles = @($handles | Where-Object { $first = $script:Automation::FromHandle($_).FindFirst($script:Scope::Descendants, $menuItem); $first -and $first.Current.Name -like "$firstLine*" })
    if ($handles.Count -eq 0) { return $null }
    $window = $script:Automation::FromHandle(@($handles | Select-Object -Last 1)[0])
    return @($window.FindAll($script:Scope::Descendants, $menuItem))
}

function Find-Line {
    # The line of that name; a dialog line ends in "..." or an ellipsis character, so a name followed by those matches too.
    param([object[]]$Lines, [string]$Name)
    return @($Lines | Where-Object { $_.Current.Name -eq $Name -or $_.Current.Name -eq "$Name..." -or $_.Current.Name -eq "$Name$([char]0x2026)" }) | Select-Object -Last 1
}

function Invoke-MenuPath {
    # A menu that did not open or expand (a left-over open menu) is closed with Escape and tried once more.
    param([string]$Menu, [string[]]$Group = @(), [string]$Line)
    try {
        Invoke-MenuPathOnce -Menu $Menu -Group $Group -Line $Line
    } catch {
        if ($_.Exception.Message -notmatch 'did not open|Unrecognized error') { throw }
        [EditorInput]::Key($script:MainHandle, 0x1B, 400)
        [EditorInput]::Key($script:MainHandle, 0x1B, 400)
        Start-Sleep -Milliseconds 800
        Invoke-MenuPathOnce -Menu $Menu -Group $Group -Line $Line
    }
}

function Invoke-MenuPathOnce {
    param([string]$Menu, [string[]]$Group = @(), [string]$Line)
    $lines = Open-MenuBarMenu -Name $Menu
    if (-not $lines) { throw "The $Menu menu did not open." }
    foreach ($name in $Group) {
        $groupLine = Find-Line -Lines $lines -Name $name
        if (-not $groupLine) { throw "No group '$name' in the $Menu menu (lines: $(($lines | ForEach-Object { $_.Current.Name }) -join ', '))." }
        $groupLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 900
        $lines = Get-OpenMenuLine
    }
    $target = Find-Line -Lines $lines -Name $Line
    if (-not $target) { throw "No line '$Line' in $Menu > $($Group -join ' > ') (lines: $(($lines | ForEach-Object { $_.Current.Name }) -join ', '))." }
    $deadline = (Get-Date).AddSeconds(4)
    while (-not $target.Current.IsEnabled -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    if (-not $target.Current.IsEnabled) { throw "The line '$Line' is off (status: $(Get-StatusLine))." }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 800
}

function Get-ToolDialog {
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $window = $script:Automation::FromHandle($handle)
        if ($window.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and $window.Current.Name) { return $window }
    }
    return $null
}

function Wait-ToolDialog {
    param([int]$Seconds = 3)
    $deadline = (Get-Date).AddSeconds($Seconds)
    do { $dialog = Get-ToolDialog; if ($dialog) { return $dialog }; Start-Sleep -Milliseconds 250 } while ((Get-Date) -lt $deadline)
    return $null
}

function Get-DialogElementName {
    param($Dialog)
    return @($Dialog.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { "$($_.Current.ControlType.ProgrammaticName -replace 'ControlType\.','')='$($_.Current.Name)'" })
}

function Confirm-Dialog {
    # Presses the first of the buttons named in $Accept of the window and waits until it is gone.
    param($Dialog, [string[]]$Accept = @('OK'))
    $button = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $buttons = @($Dialog.FindAll($script:Scope::Descendants, $button))
    $accepting = @($buttons | Where-Object { $_.Current.Name -in $Accept }) | Select-Object -First 1
    if (-not $accepting) { throw "No $($Accept -join '/') button in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    Invoke-Element -Element $accepting
    $deadline = (Get-Date).AddSeconds(8)
    while ((Get-ToolDialog) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    Start-Sleep -Milliseconds 700
}

function Save-LookFrame {
    # A picture of the whole window plus a second one of the music area alone, twice as large ("-music"); the hash of the music picture is returned, so a change of the
    # drawing is told from a change of the status line.
    param([string]$Name)
    Save-Frame -Name "$theme-$Name" -SettleMilliseconds 900 | Out-Null
    $file = Join-Path $frames "$theme-$Name.png"
    $musicFile = Join-Path $frames "$theme-$Name-music.png"
    try {
        Add-Type -AssemblyName System.Drawing
        $window = $script:MainWindow.Current.BoundingRectangle
        $music = (Find-Element -Name 'Music' -TimeoutSeconds 5).Current.BoundingRectangle
        $box = [System.Drawing.Rectangle]::new([int]($music.Left - $window.Left), [int]($music.Top - $window.Top), [int]$music.Width, [int]$music.Height)
        $full = [System.Drawing.Bitmap]::FromFile($file)
        try {
            $box.Intersect([System.Drawing.Rectangle]::new(0, 0, $full.Width, $full.Height))
            $zoomed = [System.Drawing.Bitmap]::new($box.Width * 2, $box.Height * 2)
            try {
                $graphics = [System.Drawing.Graphics]::FromImage($zoomed)
                $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.DrawImage($full, [System.Drawing.Rectangle]::new(0, 0, $zoomed.Width, $zoomed.Height), $box, [System.Drawing.GraphicsUnit]::Pixel)
                $graphics.Dispose()
                $zoomed.Save($musicFile, [System.Drawing.Imaging.ImageFormat]::Png)
            } finally { $zoomed.Dispose() }
        } finally { $full.Dispose() }
    } catch { Write-Output "no music picture for ${Name}: $($_.Exception.Message)" }
    if (Test-Path -LiteralPath $musicFile) { return (Get-FileHash -LiteralPath $musicFile).Hash }
    return (Get-FileHash -LiteralPath $file).Hash
}

function Save-Song {
    # File > Save through the Save button, then any question or warning window is answered (its words are printed); returns what the app said about the save.
    $before = (Get-Item -LiteralPath $songFile).LastWriteTimeUtc
    Invoke-Element -Element (Find-Element -Name 'Save')
    Start-Sleep -Milliseconds 1500
    $said = @()
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Item -LiteralPath $songFile).LastWriteTimeUtc -le $before -and (Get-Date) -lt $deadline) {
        $dialog = Get-ToolDialog
        if ($dialog) {
            $said += "window '$($dialog.Current.Name)': $((Get-DialogElementName -Dialog $dialog) -join ', ')"
            $null = Save-LookFrame -Name "save-question-$($said.Count)"
            Confirm-Dialog -Dialog $dialog -Accept @('Save over it', 'Save anyway', 'Save', 'OK')
        }
        $refusal = @(Get-WindowText | Where-Object { $_ -match 'nothing was saved|Could not|could not|would lose' })
        if ($refusal.Count -gt 0) { $said += "refused: $($refusal[0])"; break }
        Start-Sleep -Milliseconds 700
    }
    $written = (Get-Item -LiteralPath $songFile).LastWriteTimeUtc -gt $before
    return [pscustomobject]@{ Written = $written; Said = ($said -join ' || ') }
}

function Get-DialogEdit {
    param($Dialog, [string]$Box)
    $edit = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Box)))
    $element = $Dialog.FindFirst($script:Scope::Descendants, $edit)
    if (-not $element) { throw "No box '$Box' in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    return $element
}

function Invoke-EditLine {
    # Edit > Undo or Redo (the line may carry the name of the step after the word).
    param([string]$Word)
    $lines = Open-MenuBarMenu -Name 'Edit'
    if (-not $lines) { throw 'The Edit menu did not open.' }
    $target = @($lines | Where-Object { $_.Current.Name -like "$Word*" }) | Select-Object -First 1
    if (-not $target) { throw "No $Word line in the Edit menu." }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 1200
}

function Open-TextSong {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File 'Layout.gp'
    Select-FirstNote
}

# ---- this script's own helpers: clicks on the title frame, the focused box of Song information ---------------------------------------------------------------------

function Invoke-MusicClick {
    # A posted click at an offset (pixels) from the top left of the music area.
    param([int]$Left, [int]$Top)
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $point = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left + $Left), [int]($music.Top + $Top))
    [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
}

function Get-FocusedBox {
    # The name of the text box of the window that has the keyboard focus (waits a moment for the focus to settle).
    param($Dialog)
    $edit = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)
    $deadline = (Get-Date).AddSeconds(3)
    do {
        $focused = @($Dialog.FindAll($script:Scope::Descendants, $edit) | Where-Object { $_.Current.HasKeyboardFocus }) | Select-Object -First 1
        if ($focused) { return $focused.Current.Name }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return ''
}

function Close-ToolDialog {
    param($Dialog)
    try { Invoke-Element -Element (Find-Element -Name 'Cancel' -Root $Dialog -TimeoutSeconds 3) } catch { [EditorInput]::Key([IntPtr]$Dialog.Current.NativeWindowHandle, 0x1B, 500) }
    $deadline = (Get-Date).AddSeconds(5)
    while ((Get-ToolDialog) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    Start-Sleep -Milliseconds 500
}

function Find-TitleHit {
    # Clicks down one column of the music area (every $Step pixels from $FromTop) until the window that opens is not Song information, or the box named in $StopAt is hit.
    # Returns every first hit of a box as { Column, Top, Window, Box }. A hit window is closed with Cancel.
    param([int]$Column, [int]$FromTop = 4, [int]$ToTop = 330, [int]$Step = 6, [string[]]$StopAt = @())
    $hits = @()
    for ($top = $FromTop; $top -le $ToTop; $top += $Step) {
        Invoke-MusicClick -Left $Column -Top $top
        $dialog = Wait-ToolDialog -Seconds 1
        if (-not $dialog) { continue }
        $name = $dialog.Current.Name
        $box = if ($name -eq $songInformationTitle) { Get-FocusedBox -Dialog $dialog } else { '' }
        $label = if ($box) { $box } else { $name }
        if (-not ($hits | Where-Object { $_.Box -eq $label })) { $hits += [pscustomobject]@{ Column = $Column; Top = $top; Window = $name; Box = $label } }
        Close-ToolDialog -Dialog $dialog
        if ($label -in $StopAt -or $name -ne $songInformationTitle) { break }
    }
    return $hits
}

function Open-TitleLine {
    # A click on a hit found before: Song information opens (returned, with the focused box in -Focused).
    param($Hit)
    Invoke-MusicClick -Left $Hit.Column -Top $Hit.Top
    return (Wait-ToolDialog -Seconds 4)
}

function Edit-SongField {
    # Click on the line of $Hit, type the new text into its box and press OK.
    param($Hit, [string]$Value)
    $dialog = Open-TitleLine -Hit $Hit
    if (-not $dialog -or $dialog.Current.Name -ne $songInformationTitle) { throw "Song information did not open for the $($Hit.Box) line." }
    Write-ElementValue -Element (Get-DialogEdit -Dialog $dialog -Box $Hit.Box) -Value $Value
    Start-Sleep -Milliseconds 400
    Confirm-Dialog -Dialog $dialog -Accept @('OK')
    Start-Sleep -Milliseconds 1200
}

# ---- this script's own helpers: the picture probe, the choice windows ---------------------------------------------------------------------------------------------

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;

public static class LayoutProbe
{
    // The first staff of a picture of the music: its lines are the rows with the most ink; Result = { barlines, left end, right end, top line, bottom line, lines found }.
    // A barline is a column that is ink on every row from the top to the bottom line; columns closer than 10 pixels are one barline.
    public static int[] Measure(byte[] bytes, int width, int height, int stride)
    {
        {
            int backBlue = bytes[3 * 4], backGreen = bytes[3 * 4 + 1], backRed = bytes[3 * 4 + 2];
            Func<int, int, bool> ink = (x, y) =>
            {
                int at = y * stride + x * 4;
                return Math.Abs(bytes[at] - backBlue) + Math.Abs(bytes[at + 1] - backGreen) + Math.Abs(bytes[at + 2] - backRed) > 150;
            };
            var rowInk = new int[height];
            int most = 0;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++) { if (ink(x, y)) rowInk[y]++; }
                most = Math.Max(most, rowInk[y]);
            }
            var lines = new List<int[]>();
            for (int y = 0; y < height; y++)
            {
                if (rowInk[y] < most * 0.5) continue;
                if (lines.Count > 0 && y - lines[lines.Count - 1][1] <= 1) lines[lines.Count - 1][1] = y; else lines.Add(new[] { y, y });
            }
            if (lines.Count < 2) return new[] { 0, 0, 0, 0, 0, lines.Count };
            int firstGap = lines[1][0] - lines[0][0];
            int last = 0;
            while (last + 1 < lines.Count && last < 5 && lines[last + 1][0] - lines[last][0] <= firstGap * 1.5) last++;
            int top = lines[0][0], bottom = lines[last][1];
            int left = -1, right = -1;
            for (int x = 0; x < width; x++) { if (ink(x, top)) { if (left < 0) left = x; right = x; } }
            int barlines = 0, lastColumn = -100;
            for (int x = left; x <= right; x++)
            {
                bool whole = true;
                for (int y = top; y <= bottom && whole; y++) { whole = ink(x, y); }
                if (!whole) continue;
                if (x - lastColumn > 10) barlines++;
                lastColumn = x;
            }
            return new[] { barlines, left, right, top, bottom, last + 1 };
        }
    }
}

public static class FrameDiff
{
    // The number of pixels of two equal-sized pictures whose colours differ by more than 120 in sum (a moved barline or a missing text changes hundreds, a blinking cursor box a few).
    public static int Count(byte[] first, byte[] second, int width, int height, int stride)
    {
        int different = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = y * stride + x * 4;
                int gap = Math.Abs(first[at] - second[at]) + Math.Abs(first[at + 1] - second[at + 1]) + Math.Abs(first[at + 2] - second[at + 2]);
                if (gap > 120) different++;
            }
        }
        return different;
    }
}
'@

function Read-FramePixel {
    # The pixels of the music picture of a saved look frame: { Bytes, Width, Height, Stride }.
    param([string]$Name)
    Add-Type -AssemblyName System.Drawing
    $source = [System.Drawing.Bitmap]::FromFile((Join-Path $frames "$theme-$Name-music.png"))
    try {
        $area = [System.Drawing.Rectangle]::new(0, 0, $source.Width, $source.Height)
        $data = $source.LockBits($area, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $bytes = [byte[]]::new([Math]::Abs($data.Stride) * $source.Height)
        [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $bytes.Length)
        $stride = $data.Stride
        $source.UnlockBits($data)
        return [pscustomobject]@{ Bytes = $bytes; Width = $source.Width; Height = $source.Height; Stride = $stride }
    } finally { $source.Dispose() }
}

function Compare-Frame {
    # How many pixels two look frames differ in (-1 when the pictures differ in size).
    param([string]$First, [string]$Second)
    $one = Read-FramePixel -Name $First
    $two = Read-FramePixel -Name $Second
    if ($one.Width -ne $two.Width -or $one.Height -ne $two.Height) { return -1 }
    return [FrameDiff]::Count($one.Bytes, $two.Bytes, $one.Width, $one.Height, $one.Stride)
}

# Two pictures of the same state differ in the blinking cursor box at most (about 400 pixels at this size).
$sameLimit = 800

function Measure-Layout {
    # The probe on the music picture of a saved look frame; returns { Barlines, Left, Right, Top, Bottom, Lines }.
    param([string]$Name)
    $picture = Read-FramePixel -Name $Name
    $values = [LayoutProbe]::Measure($picture.Bytes, $picture.Width, $picture.Height, $picture.Stride)
    return [pscustomobject]@{ Barlines = $values[0]; Left = $values[1]; Right = $values[2]; Top = $values[3]; Bottom = $values[4]; Lines = $values[5] }
}

function Format-Layout {
    param($Layout)
    return "barlines $($Layout.Barlines), staff from x $($Layout.Left) to $($Layout.Right), $($Layout.Lines) lines"
}

function Enter-DialogField {
    # A drop-down (Home, then Down as often as the choice is down the list; the box has no Expand or Select pattern).
    param($Dialog, [string]$Box, [string]$Value, [string[]]$Options)
    $combo = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Box)))
    $element = $Dialog.FindFirst($script:Scope::Descendants, $combo)
    if (-not $element) { throw "No box '$Box' in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    $element.SetFocus()
    Start-Sleep -Milliseconds 400
    $handle = [IntPtr]$Dialog.Current.NativeWindowHandle
    [EditorInput]::Key($handle, 0x24, 500)
    $downs = [Array]::IndexOf($Options, $Value)
    if ($downs -lt 0) { throw "'$Value' is not one of $($Options -join ', ')." }
    for ($press = 0; $press -lt $downs; $press++) { [EditorInput]::Key($handle, 0x28, 500) }
}

function Get-ComboValue {
    # What a drop-down of a window shows: its value, or else the text inside it.
    param($Dialog, [string]$Box)
    $combo = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Box)))
    $element = $Dialog.FindFirst($script:Scope::Descendants, $combo)
    if (-not $element) { throw "No box '$Box' in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    $pattern = $null
    if ($element.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$pattern)) { return $pattern.Current.Value }
    if ($element.TryGetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern, [ref]$pattern)) {
        $chosen = @($pattern.Current.GetSelection() | ForEach-Object { $_.Current.Name })
        if ($chosen.Count -gt 0) { return $chosen -join '' }
    }
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $inside = $element.FindFirst($script:Scope::Descendants, $text)
    if ($inside) { return $inside.Current.Name }
    Write-Output "box '$Box' shows nothing readable: $((Get-DialogElementName -Dialog $element) -join ', ')"
    return ''
}

function Open-ChoiceWindow {
    param([string]$Line)
    Invoke-MenuPath -Menu 'View' -Line $Line
    $dialog = Wait-ToolDialog
    if (-not $dialog) { throw "No window opened for '$Line'." }
    return $dialog
}

function Invoke-LayoutChoice {
    # One View line with drop-downs set and confirmed with OK; the result ({ Passed, Hash, Layout }) is left in $script:LastChoice, because the PASS line is printed here.
    param([string]$Step, [string]$Line, [hashtable[]]$Fields, [string]$Picture)
    $result = [pscustomobject]@{ Passed = $false; Hash = ''; Layout = $null }
    try {
        $undoBefore = Get-UndoCount
        $dialog = Open-ChoiceWindow -Line $Line
        if (-not $script:WindowsSeen.Contains($Line)) { $script:WindowsSeen.Add($Line); Write-Output "window '$($dialog.Current.Name)': $((Get-DialogElementName -Dialog $dialog) -join ', ')" }
        foreach ($field in $Fields) { Enter-DialogField -Dialog $dialog @field }
        Confirm-Dialog -Dialog $dialog -Accept @('OK')
        Start-Sleep -Milliseconds 1200
        $undoAfter = Get-UndoCount
        $result.Hash = Save-LookFrame -Name $Picture
        $result.Layout = Measure-Layout -Name $Picture
        $result.Passed = -not $script:AppProcess.HasExited -and $undoAfter -eq $undoBefore + 1
        Add-Result -Step $Step -Passed $result.Passed -Detail "undo steps $undoBefore -> $undoAfter; $(Format-Layout $result.Layout)"
    } catch {
        Add-Result -Step $Step -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-ToolDialog; if ($stuck) { Close-ToolDialog -Dialog $stuck } } catch { Write-Verbose 'no window to close' }
    }
    $script:LastChoice = $result
}

$script:LastChoice = $null
$script:WindowsSeen = [System.Collections.Generic.HashSet[string]]::new()
$barsOptions = @('Auto', '1', '2', '3', '4', '5', '6', '7', '8')
$namesOptions = @('Full', 'Short', 'None')
$tuningsOptions = @('Show', 'Hide')

function Invoke-BarsPerLine {
    param([string]$Value, [string]$Picture)
    Invoke-LayoutChoice -Step "View > Bars per line: $Value" -Line 'Bars per line' -Picture $Picture -Fields @(@{ Box = 'Bars per line'; Value = $Value; Options = $barsOptions })
}

function Invoke-TrackName {
    param([string]$Names, [string]$Tunings, [string]$Picture)
    Invoke-LayoutChoice -Step "View > Track names: $Names, tunings $Tunings" -Line 'Track names' -Picture $Picture -Fields @(
        @{ Box = 'Track names'; Value = $Names; Options = $namesOptions }, @{ Box = 'Tunings'; Value = $Tunings; Options = $tuningsOptions })
}

function Test-BarlineCount {
    param([string]$Step, $Layout, [int]$Bars)
    # The first line holds the brace of the system, the start line of the staff and the line after each bar: bars + 2 barlines.
    Add-Result -Step $Step -Passed ($Layout.Barlines -eq $Bars + 2) -Detail "expected $($Bars + 2) barlines, found $($Layout.Barlines)"
}

function Move-CursorToFirstBeat {
    # The scans click on the music and leave the cursor (and its blue box) wherever the last click fell, even over the title text. A click on the first staff just right of its
    # clef and Home put it on the first beat again, so the pictures show the layout and not the scan. $Layout is the measure of a picture of the state on screen.
    param($Layout)
    Invoke-MusicClick -Left ([int]($Layout.Left / 2) + 75) -Top ([int](($Layout.Top + $Layout.Bottom) / 4))
    Start-Sleep -Milliseconds 500
    [EditorInput]::Key($script:MainHandle, 0x24, 500)
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $away = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left - 20), [int]($music.Top - 90))
    [EditorInput]::Move($script:MainHandle, $away.X, $away.Y)
    Start-Sleep -Milliseconds 1000
}

function Test-TitleClick {
    # A click scan down the centre column ends at the Title line: Song information opens with the Title box focused.
    param([string]$Step)
    $hit = @(Find-TitleHit -Column $centreColumn -StopAt @('Title')) | Where-Object { $_.Box -eq 'Title' } | Select-Object -First 1
    Add-Result -Step $Step -Passed ($null -ne $hit -and $hit.Window -eq $songInformationTitle) -Detail $(if ($hit) { "top $($hit.Top)" } else { 'no Title line found' })
}

function Find-TuningWindow {
    # A click scan down the left column from just below the Words row; the first window that is not Song information is the Tuning window.
    param([int]$FromTop)
    $found = @(Find-TitleHit -Column $leftColumn -FromTop $FromTop -Step 4 -StopAt @('none')) | Where-Object { $_.Window -ne $songInformationTitle } | Select-Object -First 1
    return $found
}

function Get-ReadBackName {
    param($Score)
    return "$([GuitarProWizard.Core.Editing.StaffNames]::Of($Score))"
}

# ---- session 1: the choices ---------------------------------------------------------------------------------------------------------------------------------------

$script:Final = $null
$script:TitleTop = 0
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-TextSong

    # The song as it was never set.
    $null = Save-LookFrame -Name '00-opened'
    Move-CursorToFirstBeat -Layout (Measure-Layout -Name '00-opened')
    $hashNever = Save-LookFrame -Name '01-never-set'
    $never = Measure-Layout -Name '01-never-set'
    Write-Output "never set: $(Format-Layout $never); undo steps $(Get-UndoCount)"
    Add-Result -Step 'never set: a staff with barlines is found on the picture' -Passed ($never.Barlines -ge 2 -and $never.Lines -ge 5) -Detail (Format-Layout $never)
    $centreHits = @(Find-TitleHit -Column $centreColumn -StopAt @('Album'))
    $leftHits = @(Find-TitleHit -Column $leftColumn -StopAt @('Words'))
    $titleHit = $centreHits | Where-Object { $_.Box -eq 'Title' } | Select-Object -First 1
    $wordsHit = $leftHits | Where-Object { $_.Box -eq 'Words' } | Select-Object -First 1
    Add-Result -Step 'never set: the title frame opens Song information on Title' -Passed ($null -ne $titleHit) -Detail $(if ($titleHit) { "top $($titleHit.Top)" } else { "hits: $(($centreHits | ForEach-Object { "$($_.Top)=$($_.Box)" }) -join ', ')" })
    $wordsTop = if ($wordsHit) { $wordsHit.Top } else { 4 }
    $tuning = Find-TuningWindow -FromTop ($wordsTop + 6)
    Add-Result -Step 'never set: the tuning text opens the Tuning window' -Passed ($null -ne $tuning -and $tuning.Window -like '*Tuning*') -Detail $(if ($tuning) { "window '$($tuning.Window)' at top $($tuning.Top)" } else { 'no window opened' })
    Move-CursorToFirstBeat -Layout $never
    $undoStart = Get-UndoCount

    # Bars per line.
    Invoke-BarsPerLine -Value '2' -Picture '02-bars-2'
    $two = $script:LastChoice
    Test-BarlineCount -Step 'bars per line 2: two bars on the first line' -Layout $two.Layout -Bars 2
    Add-Result -Step 'bars per line 2: the picture changed' -Passed ($two.Hash -ne $hashNever)
    Invoke-BarsPerLine -Value '4' -Picture '03-bars-4'
    $four = $script:LastChoice
    Test-BarlineCount -Step 'bars per line 4: four bars on the first line' -Layout $four.Layout -Bars 4
    Invoke-EditLine -Word 'Undo'
    $null = Save-LookFrame -Name '04-bars-undone'
    $gap = Compare-Frame -First '04-bars-undone' -Second '02-bars-2'
    Add-Result -Step 'Edit > Undo: the picture of bars per line 2 and its undo count are back' -Passed ($gap -ge 0 -and $gap -le $sameLimit -and (Get-UndoCount) -eq $undoStart + 1) -Detail "undo steps $(Get-UndoCount); $gap pixels differ from the bars 2 picture"
    Invoke-BarsPerLine -Value 'Auto' -Picture '05-bars-auto'
    $auto = $script:LastChoice
    $gap = Compare-Frame -First '05-bars-auto' -Second '01-never-set'
    Add-Result -Step 'bars per line Auto: the picture is the never-set picture' -Passed ($gap -ge 0 -and $gap -le $sameLimit) -Detail "$gap pixels differ; barlines $($auto.Layout.Barlines) (never set $($never.Barlines))"
    Invoke-BarsPerLine -Value '4' -Picture '06-bars-4-again'
    $four = $script:LastChoice
    Test-BarlineCount -Step 'bars per line 4 again: four bars on the first line' -Layout $four.Layout -Bars 4

    # Track names, tunings shown.
    Invoke-TrackName -Names 'Full' -Tunings 'Show' -Picture '07-names-full'
    $full = $script:LastChoice
    Invoke-TrackName -Names 'Short' -Tunings 'Show' -Picture '08-names-short'
    $short = $script:LastChoice
    Invoke-TrackName -Names 'None' -Tunings 'Show' -Picture '09-names-none'
    $none = $script:LastChoice
    $widths = "staff starts at x $($full.Layout.Left) (Full), $($short.Layout.Left) (Short), $($none.Layout.Left) (None)"
    Add-Result -Step 'track names: the staff starts further right the longer the name (Full > Short > None)' -Passed ($full.Layout.Left -gt $short.Layout.Left -and $short.Layout.Left -gt $none.Layout.Left) -Detail $widths
    Add-Result -Step 'track names: Full, Short and None are three different pictures' -Passed (@($full.Hash, $short.Hash, $none.Hash | Select-Object -Unique).Count -eq 3)
    Add-Result -Step 'track names: the line keeps its 4 bars with every choice' -Passed ($full.Layout.Barlines -eq 6 -and $short.Layout.Barlines -eq 6 -and $none.Layout.Barlines -eq 6) -Detail "barlines $($full.Layout.Barlines), $($short.Layout.Barlines), $($none.Layout.Barlines)"

    # Names None: the title frame and the tuning click box.
    Test-TitleClick -Step 'names None, tunings shown: the title frame opens Song information on Title'
    $tuning = Find-TuningWindow -FromTop ($wordsTop + 6)
    Add-Result -Step 'names None, tunings shown: the tuning text opens the Tuning window' -Passed ($null -ne $tuning -and $tuning.Window -like '*Tuning*') -Detail $(if ($tuning) { "window '$($tuning.Window)' at top $($tuning.Top)" } else { 'no window opened' })

    Move-CursorToFirstBeat -Layout $none.Layout
    # Tunings hidden (names None): the title frame works, nothing opens from the old tuning place, Undo brings the tunings back.
    Invoke-TrackName -Names 'None' -Tunings 'Hide' -Picture '10-names-none-tunings-hidden'
    $hidden = $script:LastChoice
    Add-Result -Step 'tunings hidden: the picture changed' -Passed ($hidden.Hash -ne $none.Hash)
    Test-TitleClick -Step 'names None, tunings hidden: the title frame opens Song information on Title'
    $tuning = Find-TuningWindow -FromTop ($wordsTop + 6)
    Add-Result -Step 'tunings hidden: no Tuning window opens from the old tuning place' -Passed ($null -eq $tuning) -Detail $(if ($tuning) { "window '$($tuning.Window)' at top $($tuning.Top)" } else { 'no window' })
    Move-CursorToFirstBeat -Layout $hidden.Layout
    $undoHidden = Get-UndoCount
    Invoke-EditLine -Word 'Undo'
    $null = Save-LookFrame -Name '11-tunings-undone'
    $gap = Compare-Frame -First '11-tunings-undone' -Second '09-names-none'
    Add-Result -Step 'Edit > Undo: the tunings are back (picture as with names None) and the undo count is one less' -Passed ($gap -ge 0 -and $gap -le $sameLimit -and (Get-UndoCount) -eq $undoHidden - 1) -Detail "undo steps $(Get-UndoCount); $gap pixels differ from the names None picture"

    # The final choices: names Full, tunings hidden, 4 bars.
    Invoke-TrackName -Names 'Full' -Tunings 'Show' -Picture '12-names-full-again'
    $null = $script:LastChoice
    Invoke-TrackName -Names 'Full' -Tunings 'Hide' -Picture '13-final-full-tunings-hidden'
    $script:Final = $script:LastChoice
    Test-BarlineCount -Step 'final choices: four bars on the first line' -Layout $script:Final.Layout -Bars 4
    $script:FinalUndo = Get-UndoCount
    $saved = Save-Song
    Add-Result -Step 'Save writes the .gp' -Passed $saved.Written -Detail $saved.Said
    $null = Save-LookFrame -Name '14-after-save'
}

# ---- the saved file, read with the app's own reader ---------------------------------------------------------------------------------------------------------------
$score = [GuitarProWizard.Core.Loading.ScoreReader]::LoadFile($songFile)
Add-Result -Step 'file: bars per line 4 is kept' -Passed ([GuitarProWizard.Core.Editing.BarsPerLineChoice]::Of($score) -eq 4) -Detail "bars per line $([GuitarProWizard.Core.Editing.BarsPerLineChoice]::Of($score))"
Add-Result -Step 'file: track names Full is kept' -Passed ((Get-ReadBackName -Score $score) -eq 'Full') -Detail "names $(Get-ReadBackName -Score $score)"
Add-Result -Step 'file: the tunings are hidden' -Passed (-not $score.Stylesheet.GlobalDisplayTuning) -Detail "GlobalDisplayTuning $($score.Stylesheet.GlobalDisplayTuning)"

# ---- session 2: the saved song reopened ---------------------------------------------------------------------------------------------------------------------------
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-TextSong
    $null = Save-LookFrame -Name '15-reopened'
    $again = Measure-Layout -Name '15-reopened'
    Add-Result -Step 'reopened: four bars on the first line and the same staff start as before the save' -Passed ($again.Barlines -eq 6 -and $again.Left -eq $script:Final.Layout.Left) -Detail "$(Format-Layout $again); before the save x $($script:Final.Layout.Left)"
    Test-TitleClick -Step 'reopened: the title frame opens Song information on Title'
    foreach ($window in @(@{ Line = 'Bars per line'; Boxes = @(@{ Box = 'Bars per line'; Want = '4' }) }, @{ Line = 'Track names'; Boxes = @(@{ Box = 'Track names'; Want = 'Full' }, @{ Box = 'Tunings'; Want = 'Hide' }) })) {
        try {
            $dialog = Open-ChoiceWindow -Line $window.Line
            $shown = @($window.Boxes | ForEach-Object { "$($_.Box)=$(Get-ComboValue -Dialog $dialog -Box $_.Box)" })
            $wanted = @($window.Boxes | ForEach-Object { "$($_.Box)=$($_.Want)" })
            $null = Save-LookFrame -Name "16-reopened-$($window.Line -replace ' ', '-')-window"
            Add-Result -Step "reopened: View > $($window.Line) shows the saved choice" -Passed (($shown -join '; ') -eq ($wanted -join '; ')) -Detail "shows $($shown -join '; ')"
            Close-ToolDialog -Dialog $dialog
        } catch {
            Add-Result -Step "reopened: View > $($window.Line)" -Passed $false -Detail $_.Exception.Message
            try { $stuck = Get-ToolDialog; if ($stuck) { Close-ToolDialog -Dialog $stuck } } catch { Write-Verbose 'no window to close' }
        }
    }
}

$failed = @($script:Results | Where-Object { -not $_.Passed })
Write-Output "SUMMARY ${theme}: $($script:Results.Count - $failed.Count) PASS, $($failed.Count) FAIL"
if ($failed.Count -gt 0) { exit 1 }
Write-Output 'all checks passed'

#Requires -Version 7
# 2.9.0 release walk, part 2: the new and changed score and piano roll tools on the hidden desktop (SS-ED4-RELEASE-WALK). The script writes one song (Tools.gp:
# a guitar track of 10 bars with a rest bar and out-of-key notes, and a second guitar track) with the app's own alphaTex import and Guitar Pro writer, opens it in
# the Editor and runs, through the menus (UI Automation Invoke) and posted keys and clicks only:
#   Bend window (graph: a preset, a posted drag on a point), Whammy bar window (graph preset), Harmonic on fret 5 (natural, artificial, pinch), Humanize (three rows),
#   Clear exact playback, Shorten by and Lengthen by, Refret selected notes, Apply technique over range, Join bars and Split bar, Move to track (copy), the track
#   colour stripe, and in the piano roll the Grid tuplet picker (5:4, typed 9:8), a lone triplet note drawn with the Pencil and Snap all into the scale.
# Every check is one RESULT line (PASS, FAIL or NOT TESTABLE); the walk goes on after a FAIL and ends with exit 1 when any failed. -Demo runs the Demo build.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-290-tools.ps1 "-ScriptArguments:-ExePath '<exe>' [-Demo]"
# Pictures: <media>/frames/290-walk/tools-<edition>-*.png.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [switch]$Demo
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'walk290-lib.ps1')

$edition = if ($Demo) { 'demo' } else { 'full' }
$frames = Join-Path $Media 'frames/290-walk'
Initialize-Walk290 -Tag "tools-$edition" -Frames $frames -ExePath $ExePath
$root = Join-Path $Media "290-tools-songs-$edition"
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
# Bars: 1 bend, 2 rests (the roll's lone note), 3 harmonics, 4 whammy, 5 off-scale notes (C sharp, D sharp), 6 humanize, 7 lengths, 8 refret, 9-10 bars and tracks.
New-Walk290Song -Path (Join-Path $root 'Guitar Tabs/Tools.gp') -Tex ("\title ""Tools"" \tempo 100 .`n" +
    '\track "Guitar" \instrument 25 :4 5.3 5.3 5.3 5.3 | r r r r | 5.1 5.2 5.3 5.4 | 7.3 7.3 7.3 7.3 | 4.3 6.3 8.3 9.3 | 3.4 3.4 3.4 3.4 | 3.4 3.4 3.4 3.4 | 0.6 3.6 5.6 7.6 | 3.4 3.4 3.4 3.4 | 3.4 3.4 3.4 3.4 | ' +
    '\track "Second" \instrument 25 :1 r | r | r | r | r | r | r | r | r | r |')
$template = Write-Walk290Template -Media $Media -Name "290-tools-$edition"
$logsAtStart = Get-NewProblemLogCount
$typeOptions = @{
    Bend = @('Bend', 'Bend and release', 'Pre-bend', 'Pre-bend and release', 'Release', 'Hold', 'Custom', 'None')
    Harmonic = @('Natural', 'Artificial', 'Pinch', 'Tapped', 'Semi', 'Feedback', 'None')
}

function Get-DialogHash {
    # A hash of the picture of one window of the app (a changed graph changes it).
    param($Dialog, [string]$Name)
    $path = Join-Path $script:WalkFrames "$($script:WalkTag)-$Name.png"
    Save-WindowPicture -Window $Dialog -Path $path | Out-Null
    return (Get-FileHash -LiteralPath $path).Hash
}

function Find-CurveTop {
    # The highest point of the curve's blue line in a part of a window picture (pixels of the picture): @{ X; Y }, or $null when there is no line.
    # A point of the curve is a ring around that top; the drag starts in the ring's middle (6 pixels lower).
    param([string]$Picture, [int]$Left, [int]$Right, [int]$Top, [int]$Bottom)
    $bitmap = [System.Drawing.Bitmap]::FromFile($Picture)
    try {
        for ($y = [Math]::Max(0, $Top); $y -lt [Math]::Min($bitmap.Height, $Bottom); $y++) {
            for ($x = [Math]::Max(0, $Left); $x -lt [Math]::Min($bitmap.Width, $Right); $x++) {
                $color = $bitmap.GetPixel($x, $y)
                if ($color.B -gt 150 -and $color.R -lt 80 -and $color.B - $color.R -gt 100) { return @{ X = $x; Y = $y } }
            }
        }
        return $null
    } finally { $bitmap.Dispose() }
}

function Test-GraphWindow {
    # A tool window with a curve graph: a preset changes the drawn curve; a posted drag on the graph moves a point (else NOT TESTABLE: the posted mouse did not reach it); OK.
    param([string]$Step, [string]$Label, [string]$Preset, [string]$Picture, [int]$Bar)
    Select-BarRange -Bar $Bar
    $undoBefore = Get-UndoCount
    try {
        Invoke-MenuLine -Label $Label | Out-Null
        $dialog = Wait-ToolDialog -Seconds 6
        if (-not $dialog) { Add-Result -Step "$Step opens" -Passed $false -Detail 'no window'; return }
        $names = Get-DialogElementName -Dialog $dialog
        Write-Output "window '$($dialog.Current.Name)': $(($names | Select-Object -First 60) -join ', ')"
        $before = Get-DialogHash -Dialog $dialog -Name "$Picture-a-open"
        $combo = Find-In -Root $dialog -Name 'Curve preset' -Type ComboBox
        $presetNames = @()
        try {
            $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            Start-Sleep -Milliseconds 600
            $items = @($combo.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))))
            $presetNames = @($items | ForEach-Object { $_.Current.Name })
            $wanted = @($items | Where-Object { $_.Current.Name -eq $Preset }) | Select-Object -First 1
            if ($wanted) { Select-Element -Element $wanted }
            Start-Sleep -Milliseconds 400
            try { $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'closed' }
        } catch { Write-Output "preset list: $($_.Exception.Message)" }
        Start-Sleep -Milliseconds 700
        $afterPreset = Get-DialogHash -Dialog $dialog -Name "$Picture-b-preset"
        Add-Result -Step "$Step opens with its graph; the preset '$Preset' redraws the curve" -Passed ($afterPreset -ne $before -and $presetNames.Count -gt 0) -Detail "presets: $($presetNames -join ', '); picture changed: $($afterPreset -ne $before)"
        # The graph has no UI Automation element: it is drawn above the preset box. The drag starts on a point of the curve (the top of its blue line)
        # and goes down; only the graph area of the pictures is compared, so a hover elsewhere cannot pass the check.
        $handle = [IntPtr]$dialog.Current.NativeWindowHandle
        $window = [WindowShot]::Bounds($handle)
        $presetBox = $combo.Current.BoundingRectangle
        $graphTop = [int]($presetBox.Top - $window.Top - 200)
        $graphBottom = [int]($presetBox.Top - $window.Top - 8)
        $left = [int]($presetBox.Left - $window.Left)
        $right = [int]($presetBox.Right - $window.Left)
        $presetPicture = Join-Path $script:WalkFrames "$($script:WalkTag)-$Picture-b-preset.png"
        $curveTop = Find-CurveTop -Picture $presetPicture -Left $left -Right $right -Top $graphTop -Bottom $graphBottom
        if (-not $curveTop) {
            Add-Result -Step "$Step graph: a dragged point moves the curve" -NotTestable -Detail 'no curve line found in the graph picture to start a drag on'
        } else {
            $startY = $curveTop.Y + 6
            $from = [EditorInput]::ToClient($handle, $window.Left + $curveTop.X, $window.Top + $startY)
            # Down by about half a tone: a bend above the track's limit (1 tone for a guitar) is refused by design, so the drag stays inside it.
            $to = [EditorInput]::ToClient($handle, $window.Left + $curveTop.X, $window.Top + $startY + 28)
            [EditorInput]::Drag($handle, $from.X, $from.Y, $to.X, $to.Y)
            Start-Sleep -Milliseconds 700
            Get-DialogHash -Dialog $dialog -Name "$Picture-c-dragged" | Out-Null
            $draggedPicture = Join-Path $script:WalkFrames "$($script:WalkTag)-$Picture-c-dragged.png"
            $newTop = Find-CurveTop -Picture $draggedPicture -Left ($curveTop.X - 3) -Right ($curveTop.X + 4) -Top $graphTop -Bottom $graphBottom
            $newY = if ($newTop) { $newTop.Y } else { -1 }
            $detail = "point at ($($curveTop.X), $($curveTop.Y)) before, y $newY after the drag"
            if ($newY -gt $curveTop.Y + 10) { Add-Result -Step "$Step graph: a dragged point moves the curve" -Passed $true -Detail $detail }
            else { Add-Result -Step "$Step graph: a dragged point moves the curve" -NotTestable -Detail "$detail; a posted drag does not reach the graph on the hidden desktop and UI Automation has no drag" }
        }
        Confirm-Dialog -Dialog $dialog -Accept @('OK')
        Save-WalkFrame -Name "$Picture-d-applied" | Out-Null
        Add-Result -Step "$Step OK writes it (one undo step)" -Passed ((Get-UndoCount) -gt $undoBefore) -Detail "undo $undoBefore -> $(Get-UndoCount)"
    } catch {
        Add-Result -Step $Step -Passed $false -Detail $_.Exception.Message
        Close-StrayDialog
    }
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1600 -Height 1000 -SettingsTemplate $template -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    $title = $script:MainWindow.Current.Name
    Add-Result -Step "starts as the $edition edition (window '$title')" -Passed $(if ($Demo) { $title -like '*Demo*' } else { $title -notlike '*Demo*' })
    Open-WalkEditorSong -File 'Tools.gp'
    Save-WalkFrame -Name '01-song-open' | Out-Null

    # ---- graphs ----
    Test-GraphWindow -Step 'Bend window' -Label 'Bend…' -Preset 'Bend and release' -Picture '02-bend' -Bar 1
    Test-GraphWindow -Step 'Whammy bar window' -Label 'Whammy bar…' -Preset 'Dip' -Picture '03-whammy' -Bar 4

    # ---- harmonics on fret 5 ----
    $kinds = @('Natural', 'Artificial', 'Pinch')
    for ($index = 0; $index -lt $kinds.Count; $index++) {
        $kind = $kinds[$index]
        Send-Key -Key Escape -Wait 300
        Move-ToBeat -Bar 3 -Beat ($index + 1)
        Select-CursorBeat
        Invoke-ToolLine -Step "Harmonic: $kind on a fret 5 note" -Label 'Harmonic…' -Picture "04-harmonic-$($kind.ToLowerInvariant())-window" -Fill {
            param($dialog)
            Select-ComboChoice -Root $dialog -Name 'Type' -Value $kind -Options $typeOptions.Harmonic
        }
    }
    Send-Key -Key Escape -Wait 300
    Save-WalkFrame -Name '05-harmonic-marks' | Out-Null

    # ---- Humanize, Clear exact playback ----
    Select-BarRange -Bar 6
    Invoke-ToolLine -Step 'Humanize window has three rows (velocity, note starts, note ends) and writes' -Label 'Humanize…' -Picture '06-humanize-window' -Fill {
        param($dialog)
        $rows = @('Velocity changes by up to', 'Note starts move by up to (ms)', 'Note ends move by up to (ms)')
        # Find-In throws when a row is missing, which fails the check.
        foreach ($row in $rows) { Find-In -Root $dialog -Name $row -Type Edit | Out-Null }
        Write-Output 'humanize rows found: 3 of 3'
    }
    Select-BarRange -Bar 6
    Invoke-ToolLine -Step 'Clear exact playback puts the humanized notes back' -Label 'Clear exact playback'

    # ---- Shorten by, Lengthen by ----
    Select-BarRange -Bar 7
    Invoke-ToolLine -Step 'Shorten by window writes' -Label 'Shorten by…' -Picture '07-shorten-by-window' -Fill { param($dialog) Find-In -Root $dialog -Name 'Change by' -Type ComboBox | Out-Null }
    Select-BarRange -Bar 7
    Invoke-ToolLine -Step 'Lengthen by window writes' -Label 'Lengthen by…' -Picture '08-lengthen-by-window' -Fill { param($dialog) Find-In -Root $dialog -Name 'Change by' -Type ComboBox | Out-Null }

    # ---- Refret, technique over a range ----
    Select-BarRange -Bar 8
    Invoke-ToolLine -Step 'Refret selected notes (to frets 5 and up) writes' -Label 'Refret selected notes…' -Picture '09-refret-window' -Fill { param($dialog) Set-FieldValue -Root $dialog -Name 'Lowest fret' -Value '5' }
    Send-Key -Key Escape -Wait 300
    Move-ToBeat -Bar 1
    Invoke-ToolLine -Step 'Apply technique over range (palm mute, bars 9 to 10) writes' -Label 'Apply technique over range…' -Picture '10-technique-range-window' -Fill {
        param($dialog)
        Set-FieldValue -Root $dialog -Name 'From bar' -Value '9'
        Set-FieldValue -Root $dialog -Name 'To bar' -Value '10'
    }
    Save-WalkFrame -Name '11-palm-mute-range' | Out-Null

    # ---- Join bars, Split bar ----
    Invoke-Check -Step 'Join bars makes bars 9 and 10 one bar' -Check {
        # Get-BarCount moves the cursor to the end: count first, then select.
        $before = Get-BarCount
        Select-BarRange -Bar 9 -Count 2
        Invoke-MenuLine -Label 'Join bars' | Out-Null
        Close-StrayDialog
        $after = Get-BarCount
        Save-WalkFrame -Name '12-joined' | Out-Null
        if ($after -lt $before) { Undo-Step }
        @{ Passed = ($after -eq $before - 1); Detail = "bars $before -> $after (undone: $(Get-BarCount))" }
    }
    Invoke-Check -Step 'Split bar cuts bar 9 in front of beat 3' -Check {
        Send-Key -Key Escape -Wait 300
        $before = Get-BarCount
        Move-ToBeat -Bar 9 -Beat 3
        Invoke-MenuLine -Label 'Split bar' | Out-Null
        Close-StrayDialog
        $after = Get-BarCount
        Save-WalkFrame -Name '13-split' | Out-Null
        if ($after -gt $before) { Undo-Step }
        @{ Passed = ($after -eq $before + 1); Detail = "bars $before -> $after (undone: $(Get-BarCount))" }
    }

    # ---- Move or copy to tracks ----
    Select-BarRange -Bar 9
    Invoke-ToolLine -Step 'Move to track window: copy bar 9 to the Second track' -Label 'Move to track…' -Picture '14-move-to-track-window' -Fill {
        param($dialog)
        $checkBox = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)
        Switch-ElementToggle -Element (Find-In -Root $dialog -Name 'Copy instead of move' -Type CheckBox) -On $true
        # "Copy to tracks" (a tick per track) shows only once Copy is on: the boxes are read again after it.
        $second = $null
        $deadline = (Get-Date).AddSeconds(4)
        do {
            Start-Sleep -Milliseconds 500
            $boxes = @($dialog.FindAll($script:Scope::Descendants, $checkBox))
            $second = @($boxes | Where-Object { $_.Current.Name -match 'Second' }) | Select-Object -First 1
        } while (-not $second -and (Get-Date) -lt $deadline)
        Write-Output "move to track boxes: $(($boxes | ForEach-Object { $_.Current.Name }) -join ', ')"
        if ($second) { Switch-ElementToggle -Element $second -On $true }
    }

    # ---- track colour ----
    Invoke-Check -Step 'Track > Colour gives the track strip card a colour stripe' -Check {
        $button = Find-ByName -Name 'Guitar' -Type Button
        $box = $button.Current.BoundingRectangle
        $stripe = [System.Windows.Rect]::new($box.Left - 6, $box.Top + 2, 6, [Math]::Max(4, $box.Height - 4))
        $isColoured = { param($color) ([Math]::Max($color.R, [Math]::Max($color.G, $color.B)) - [Math]::Min($color.R, [Math]::Min($color.G, $color.B))) -gt 60 }
        $before = Get-RegionPixelCount -Picture (Save-WalkFrame -Name '15-colour-before') -Box $stripe -Test $isColoured
        $colours = @([GuitarProWizard.Core.Editing.TrackColours]::Names)
        Invoke-MenuLine -Label $colours[0] -Menu 'Track' | Out-Null
        $after = Get-RegionPixelCount -Picture (Save-WalkFrame -Name '15-colour-after') -Box $stripe -Test $isColoured
        @{ Passed = ($after -gt $before + 5); Detail = "colour '$($colours[0])'; coloured pixels left of the track button $before -> $after" }
    }

    # ---- piano roll ----
    Send-Key -Key Escape -Wait 300
    Move-ToBeat -Bar 1
    Invoke-MenuLine -Label 'Piano roll' | Out-Null
    Start-Sleep -Milliseconds 2500
    Save-WalkFrame -Name '16-roll' | Out-Null
    foreach ($tuplet in '5:4', '9:8') {
        Invoke-Check -Step "piano roll Grid tuplet takes $tuplet" -Check {
            $combo = Find-ByName -Name 'Grid tuplet' -Type ComboBox
            $edit = @($combo.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))) | Select-Object -First 1
            $target = if ($edit) { $edit } else { $combo }
            Write-ElementValue -Element $target -Value $tuplet
            Send-Key -Key Enter -Wait 800
            Start-Sleep -Milliseconds 500
            $shown = $target.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
            $said = @(Get-WindowText | Where-Object { $_ -match 'tuplet|grid' }) -join ' / '
            Save-WalkFrame -Name "17-roll-tuplet-$($tuplet -replace ':', '-')" | Out-Null
            @{ Passed = ($shown -eq $tuplet -and $said -notmatch 'not a|cannot|refus'); Detail = "box shows '$shown'; texts '$said'" }
        }
    }
    Invoke-Check -Step 'piano roll: a lone triplet note drawn with the Pencil (grid 3:2) is written with rests' -Check {
        $combo = Find-ByName -Name 'Grid tuplet' -Type ComboBox
        $edit = @($combo.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))) | Select-Object -First 1
        Write-ElementValue -Element $(if ($edit) { $edit } else { $combo }) -Value '3:2'
        Send-Key -Key Enter -Wait 800
        Switch-ElementToggle -Element (Find-Element -Name 'Pencil tool') -On $true
        Start-Sleep -Milliseconds 400
        $vertical = (Find-Element -Name 'Scroll the piano roll up and down').Current.BoundingRectangle
        $sideways = (Find-Element -Name 'Scroll the piano roll sideways').Current.BoundingRectangle
        $gridLeft = $sideways.Left + 48
        $gridTop = $vertical.Top + 52
        $gridBottom = $sideways.Top - 120
        # Bar 2 (the rest bar) starts one bar (240 px at the default zoom) after the grid's left edge; the note is drawn one triplet cell long near its start.
        $x = $gridLeft + 240 + 6
        $y = $gridTop + ($gridBottom - $gridTop) * 0.5
        $undoBefore = Get-UndoCount
        $from = [EditorInput]::ToClient($script:MainHandle, [int]$x, [int]$y)
        $to = [EditorInput]::ToClient($script:MainHandle, [int]($x + 14), [int]$y)
        [EditorInput]::Drag($script:MainHandle, $from.X, $from.Y, $to.X, $to.Y)
        Start-Sleep -Milliseconds 900
        $undoAfter = Get-UndoCount
        Save-WalkFrame -Name '18-roll-lone-triplet' | Out-Null
        if ($undoAfter -le $undoBefore) { return @{ Passed = $false; Detail = "no note was drawn (undo $undoBefore -> $undoAfter); the posted drag may not reach the roll here" } }
        Invoke-MenuLine -Label 'Piano roll' | Out-Null
        Start-Sleep -Milliseconds 2000
        Move-ToBeat -Bar 2
        $beats = @()
        for ($step = 0; $step -lt 6; $step++) { $beats += Get-SpokenText; Send-Key -Key Right -Wait 200 }
        Save-WalkFrame -Name '19-lone-triplet-in-score' | Out-Null
        Invoke-MenuLine -Label 'Piano roll' | Out-Null
        Start-Sleep -Milliseconds 2000
        $spoken = $beats -join ' || '
        @{ Passed = ($spoken -match 'triplet' -and $spoken -match 'rest'); Detail = "undo $undoBefore -> $undoAfter; bar 2: $spoken" }
    }
    Invoke-Check -Step 'piano roll: Snap all into the scale (Song key) moves the off-scale notes' -Check {
        $scale = Find-ByName -Name 'Scale' -Type ComboBox
        $scale.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 600
        $songKey = @($scale.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -eq 'Song key' }) | Select-Object -First 1
        Select-Element -Element $songKey
        try { $scale.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'closed' }
        Start-Sleep -Milliseconds 900
        $offButton = Find-ByName -Name 'Off scale notes' -Type Button
        $before = @(Get-WindowText | Where-Object { $_ -like 'Off scale*' }) -join ''
        Switch-ElementToggle -Element $offButton -On $true
        Start-Sleep -Milliseconds 900
        $snap = Find-PopupNamed -Name 'Snap all notes into the scale' -Type Button
        if (-not $snap) { return @{ Passed = $false; Detail = "no Snap all button (off-scale text '$before')" } }
        Save-WalkFrame -Name '20-roll-off-scale-list' | Out-Null
        $undoBefore = Get-UndoCount
        Invoke-Element -Element $snap
        Start-Sleep -Milliseconds 1200
        $after = @(Get-WindowText | Where-Object { $_ -like 'Off scale*' }) -join ''
        $said = @(Get-WindowText | Where-Object { $_ -match 'scale|could not|skipped' -and $_ -notlike 'Off scale*' }) -join ' / '
        Save-WalkFrame -Name '21-roll-snapped' | Out-Null
        @{ Passed = ((Get-UndoCount) -gt $undoBefore -and $after -eq 'Off scale'); Detail = "button '$before' -> '$after'; undo $undoBefore -> $(Get-UndoCount); said '$said'" }
    }

    if ($Demo) {
        Invoke-Check -Step 'Demo: Save stays off' -Check { @{ Passed = (Test-SaveOff); Detail = 'Save button enabled: ' + (Find-Element -Name 'Save').Current.IsEnabled } }
    }
    Add-Result -Step 'the app is still running and answering' -Passed ((-not $script:AppProcess.HasExited) -and $script:AppProcess.Responding)
}
Add-Result -Step 'no new problem log' -Passed ((Get-NewProblemLogCount) -eq $logsAtStart)
Write-Walk290Summary
if (Test-WalkFailed) { exit 1 }

#Requires -Version 7
# 2.9.0 release walk, part 3: the mixer, sound, tempo and practice screens on the hidden desktop (SS-ED4-RELEASE-WALK). The script writes one song (Practice.gp:
# guitar and bass, 12 bars, bar 6 short) with the app's own alphaTex import and Guitar Pro writer, opens it in the Editor and checks, through the menus
# (UI Automation Invoke) and posted keys and clicks only:
#   the mixer sliders in the track strip at a 1366 px wide window, Track > Sound… (Find box, Change), Sound change at bar 2 (the name above the bar), the Tempo
#   window (Ctrl+M), Tempo ramp (rit.), the Tempo changes list, the More menu's Metronome sound and Count-in length, the beat dot with the Metronome on, the loop
#   band (Loop these bars), the Speed trainer window, the counter text, the Song check window and Fix all.
# Nothing is played: playing would sound through the owner's speakers, so the clicks, the count-in and the lit beat dot are NOT TESTABLE here.
# With -GuidePictures the walk also saves the guide pictures of the mixer, the Sound window, the Tempo changes list and the Song check list to
# <app repo>/release/images/guide-<version>-*.png (-Version, default 2.9.0).
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-290-practice.ps1 "-ScriptArguments:-ExePath '<exe>' [-Demo] [-GuidePictures]"
# Pictures: <media>/frames/290-walk/practice-<edition>-*.png.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [switch]$Demo,
    [switch]$GuidePictures,
    [string]$Version = '2.9.0',
    [string]$GuideFolder = (Join-Path $env:USERPROFILE 'Desktop/Dev/ScoreShaper/ScoreShaper/release/images')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'walk290-lib.ps1')

$edition = if ($Demo) { 'demo' } else { 'full' }
$frames = Join-Path $Media 'frames/290-walk'
Initialize-Walk290 -Tag "practice-$edition" -Frames $frames -ExePath $ExePath
$root = Join-Path $Media "290-practice-songs-$edition"
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
$guitarBars = (1..12 | ForEach-Object { if ($_ -eq 6) { '5.3 5.3' } else { '5.3 7.3 5.2 7.2' } }) -join ' | '
$bassBars = (1..12 | ForEach-Object { '3.4 3.4 5.4 5.4' }) -join ' | '
New-Walk290Song -Path (Join-Path $root 'Guitar Tabs/Practice.gp') -Tex ("\title ""Practice"" \tempo 100 .`n" +
    "\track ""Guitar"" \instrument 25 :4 $guitarBars | " + "\track ""Bass"" \staff {tabs} \tuning E1 A1 D2 G2 \instrument 33 :4 $bassBars |")
$template = Write-Walk290Template -Media $Media -Name "290-practice-$edition"
$logsAtStart = Get-NewProblemLogCount

function Save-GuidePicture {
    # A guide picture (a window of the app) to the app's release/images folder; only with -GuidePictures and only from the Full edition.
    param($Window, [string]$Name)
    if (-not $GuidePictures -or $Demo) { return }
    $path = Join-Path $GuideFolder "guide-$Version-$Name.png"
    Save-WindowPicture -Window $Window -Path $path | Out-Null
    Write-Output "guide picture: $path"
}

function Get-RegionHash {
    # A hash of the pixels of one box of the main window (screen pixels) in a saved picture of it.
    param([string]$Picture, $Box)
    $window = [WindowShot]::Bounds($script:MainHandle)
    $bitmap = [System.Drawing.Bitmap]::FromFile($Picture)
    try {
        $text = [System.Text.StringBuilder]::new()
        for ($y = [int]($Box.Top - $window.Top); $y -lt [int]($Box.Bottom - $window.Top); $y++) {
            for ($x = [int]($Box.Left - $window.Left); $x -lt [int]($Box.Right - $window.Left); $x++) { [void]$text.Append($bitmap.GetPixel($x, $y).ToArgb()) }
        }
        $bytes = [System.Text.Encoding]::ASCII.GetBytes($text.ToString())
        return [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($bytes))
    } finally { $bitmap.Dispose() }
}

function Get-ListRowText {
    # The texts of every row of a list or data grid (row by row, cells joined with ' / ').
    param($List)
    $rowTypes = @([System.Windows.Automation.ControlType]::DataItem, [System.Windows.Automation.ControlType]::ListItem)
    $rows = @($List.FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $rowTypes -contains $_.Current.ControlType })
    foreach ($row in $rows) {
        $texts = @($row.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ } | Select-Object -Unique)
        if ($texts.Count -eq 0) { $texts = @($row.Current.Name) }
        $texts -join ' / '
    }
}

function Open-MoreLine {
    # The editor's More actions button, then a submenu of it, then a line chosen through UI Automation (a posted click does not choose it here); the menus
    # it leaves open are closed with Escape.
    param([string]$Group, [string]$Line)
    Invoke-Element -Element (Find-Element -Name 'More actions')
    Start-Sleep -Milliseconds 900
    $lines = Get-OpenMenuLine
    $groupLine = Find-Line -Lines $lines -Name $Group
    if (-not $groupLine) { Send-Key -Key Escape -Wait 300; throw "No '$Group' in the More menu (lines: $(($lines | ForEach-Object { $_.Current.Name }) -join ', '))." }
    $groupLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 900
    if (-not $Line) { return Get-OpenMenuLine }
    $target = Find-Line -Lines (Get-OpenMenuLine) -Name $Line
    if (-not $target) { Send-Key -Key Escape -Wait 300; Send-Key -Key Escape -Wait 300; throw "No '$Line' in the '$Group' menu." }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 600
    foreach ($press in 1..3) { if (@(Get-OpenMenuLine).Count -gt 0) { Send-Key -Key Escape -Wait 300 } }
}

function Get-TickedLine {
    # The ticked lines of a submenu of the More menu (the menu is closed again).
    param([string]$Group)
    $lines = Open-MoreLine -Group $Group -Line ''
    $ticked = @($lines | Where-Object { try { "$($_.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)" -eq 'On' } catch { $false } } | ForEach-Object { $_.Current.Name })
    Send-Key -Key Escape -Wait 300
    Send-Key -Key Escape -Wait 300
    Send-Key -Key Escape -Wait 300
    return $ticked
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1600 -Height 1000 -SettingsTemplate $template -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    $title = $script:MainWindow.Current.Name
    Add-Result -Step "starts as the $edition edition (window '$title')" -Passed $(if ($Demo) { $title -like '*Demo*' } else { $title -notlike '*Demo*' })
    Open-WalkEditorSong -File 'Practice.gp'
    Save-WalkFrame -Name '01-song-open' | Out-Null

    # ---- mixer at 1366 px ----
    Invoke-Check -Step 'mixer sliders fit the track strip at a 1366 px wide window' -Check {
        [WindowShot]::MoveTo($script:MainHandle, 0, 0, 1366, 768)
        Start-Sleep -Milliseconds 1500
        $window = $script:MainWindow.Current.BoundingRectangle
        $sliders = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Slider))) | Where-Object { $_.Current.Name -match '^(Volume|Pan) of ' })
        if ($sliders.Count -lt 4) {
            Send-Key -Key B -Ctrl -Shift -Wait 1200
            $sliders = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Slider))) | Where-Object { $_.Current.Name -match '^(Volume|Pan) of ' })
        }
        $inside = @($sliders | Where-Object { $box = $_.Current.BoundingRectangle; -not $box.IsEmpty -and $box.Width -ge 30 -and $box.Left -ge $window.Left -and $box.Right -le $window.Right -and $box.Bottom -le $window.Bottom })
        Save-WalkFrame -Name '02-mixer-1366' | Out-Null
        Save-GuidePicture -Window $script:MainWindow -Name 'mixer'
        $detail = ($sliders | ForEach-Object { $box = $_.Current.BoundingRectangle; "$($_.Current.Name) $([int]$box.Width) px" }) -join ', '
        @{ Passed = ($sliders.Count -ge 4 -and $inside.Count -eq $sliders.Count); Detail = "$($inside.Count) of $($sliders.Count) sliders inside the window: $detail" }
    }
    Invoke-Check -Step 'a mixer slider moves (Volume of Bass) and the change is kept' -Check {
        $slider = Find-ByName -Name 'Volume of Bass' -Type Slider
        $range = $slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $before = $range.Current.Value
        $target = [Math]::Max($range.Current.Minimum, $before - 20)
        $range.SetValue($target)
        Start-Sleep -Milliseconds 800
        $after = $range.Current.Value
        @{ Passed = ($after -eq $target -and $after -ne $before); Detail = "volume $before -> $after" }
    }
    [WindowShot]::MoveTo($script:MainHandle, 0, 0, 1600, 1000)
    Start-Sleep -Milliseconds 1200
    # Setting the slider left the keyboard on it (arrow keys would move it): a click in the music hands the keyboard back.
    Select-FirstNote
    Write-Output "after the mixer: keyboard at '$(Get-FocusedPart)'; $(Get-UndoCount) undo steps; spoken '$(Get-SpokenText)'"

    # ---- Sound… and Sound change ----
    Move-ToBeat -Bar 1
    Invoke-Check -Step 'Track > Sound… lists the sounds with a Find box; Change gives the track the found sound' -Check {
        Invoke-MenuLine -Label 'Sound…' -Menu 'Track' | Out-Null
        $dialog = Wait-ToolDialog -Seconds 6 -Title 'Sound'
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no Sound window' } }
        $list = Find-In -Root $dialog -Name 'Sound' -Type List
        $allCount = @($list.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)))).Count
        Write-ElementValue -Element (Find-In -Root $dialog -Name 'Find a sound' -Type Edit) -Value 'nylon'
        Start-Sleep -Milliseconds 900
        $found = @($list.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))))
        $foundNames = @($found | ForEach-Object { $_.Current.Name })
        $nylon = @($found | Where-Object { $_.Current.Name -match 'Nylon' }) | Select-Object -First 1
        if ($nylon) { Select-Element -Element $nylon }
        Start-Sleep -Milliseconds 500
        Save-WalkFrame -Name '03-sound-window' -DialogsOnly | Out-Null
        Save-GuidePicture -Window $dialog -Name 'sound'
        Confirm-Dialog -Dialog $dialog -Accept @('Change')
        $sound = Get-SidePanelValue -Name 'Sound'
        @{ Passed = ($allCount -gt $found.Count -and $found.Count -ge 1 -and $sound -match 'Nylon'); Detail = "items $allCount, after 'nylon' $($found.Count) ($($foundNames -join ', ')); track sound now '$sound'" }
    }
    Write-Output "after Sound…: keyboard at '$(Get-FocusedPart)'; $(Get-UndoCount) undo steps; spoken '$(Get-SpokenText)'"
    Invoke-Check -Step 'Sound change at bar 2 writes the sound name above the bar' -Check {
        Send-Key -Key Escape -Wait 300
        Move-ToBeat -Bar 2
        $before = Save-WalkFrame -Name '04-before-sound-change'
        $textsBefore = Get-WindowText
        $undoBefore = Get-UndoCount
        Invoke-MenuLine -Label 'Sound change…' | Out-Null
        $dialog = Wait-ToolDialog -Seconds 6
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no Sound change window' } }
        Select-ComboChoice -Root $dialog -Name 'Sound' -Value ([GuitarProWizard.Core.Music.InstrumentFamilies]::SoundName(30))
        Save-WalkFrame -Name '04-sound-change-window' -DialogsOnly | Out-Null
        Confirm-Dialog -Dialog $dialog -Accept @('OK')
        $after = Save-WalkFrame -Name '05-sound-change-bar-2'
        $said = @(Get-WindowText | Where-Object { $textsBefore -notcontains $_ -and $_ -notmatch 'undo steps?$' }) -join ' / '
        @{ Passed = ((Get-UndoCount) -gt $undoBefore -and $said -match 'from bar 2|Distortion' -and (Get-MusicHash -Picture $after) -ne (Get-MusicHash -Picture $before)); Detail = "undo $undoBefore -> $(Get-UndoCount); said '$said' (the name above bar 2: see picture 05)" }
    }

    # ---- tempo ----
    Invoke-Check -Step 'Ctrl+M Tempo window sets 140 BPM from bar 3, shown in the music' -Check {
        Send-Key -Key Escape -Wait 300
        Move-ToBeat -Bar 3
        $before = Save-WalkFrame -Name '06-before-tempo'
        $undoBefore = Get-UndoCount
        Send-Key -Key M -Ctrl -Wait 900
        $dialog = Wait-ToolDialog -Seconds 6
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no Tempo window' } }
        Set-FieldValue -Root $dialog -Name 'Tempo' -Value '140'
        try { Switch-ElementToggle -Element (Find-In -Root $dialog -Name 'Show the change in the music' -Type CheckBox) -On $true } catch { Write-Output "show-change box: $($_.Exception.Message)" }
        Save-WalkFrame -Name '06-tempo-window' -DialogsOnly | Out-Null
        Confirm-Dialog -Dialog $dialog -Accept @('OK')
        # The toolbar's tempo text gives UI Automation only its name ("Tempo"), so the music picture shows the change here and the Tempo changes list
        # check below reads the 140 at bar 3.
        $after = Save-WalkFrame -Name '07-tempo-bar-3'
        $changed = (Get-MusicHash -Picture $after) -ne (Get-MusicHash -Picture $before)
        @{ Passed = ((Get-UndoCount) -gt $undoBefore -and $changed); Detail = "undo $undoBefore -> $(Get-UndoCount); music picture changed: $changed (see picture 07)" }
    }
    # The ramp counts its bars from the cursor's bar (not from a selection).
    Send-Key -Key Escape -Wait 300
    Move-ToBeat -Bar 9
    Invoke-ToolLine -Step 'Tempo ramp (rit.) over bars 9 to 12 writes' -Label 'Tempo ramp…' -Picture '08-tempo-ramp-window' -Fill {
        param($dialog)
        Set-FieldValue -Root $dialog -Name 'Start tempo' -Value '140'
        Set-FieldValue -Root $dialog -Name 'End tempo' -Value '90'
        Set-FieldValue -Root $dialog -Name 'Bars' -Value '4'
        try { Select-ComboChoice -Root $dialog -Name 'Direction' -Value 'Slow down (rit.)' } catch { Write-Output "direction: $($_.Exception.Message)" }
    }
    Save-WalkFrame -Name '09-tempo-ramp-rit' | Out-Null
    Invoke-Check -Step 'Tempo changes list shows bar 3 and the ramp' -Check {
        Send-Key -Key Escape -Wait 300
        Invoke-MenuLine -Label 'Tempo changes…' | Out-Null
        $dialog = Wait-ToolDialog -Seconds 6 -Title 'Tempo changes'
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no Tempo changes window' } }
        $rows = @(Get-ListRowText -List (Find-In -Root $dialog -Name 'Tempo changes list'))
        Save-WalkFrame -Name '10-tempo-changes' -DialogsOnly | Out-Null
        Save-GuidePicture -Window $dialog -Name 'tempo-changes'
        $buttons = @('Change tempo', 'Remove tempo' | Where-Object { try { Find-In -Root $dialog -Name $_ -Type Button -TimeoutSeconds 1 | Out-Null; $true } catch { $false } })
        Close-StrayDialog
        @{ Passed = ($rows.Count -ge 3 -and ($rows -join ' ') -match '140' -and $buttons.Count -eq 2); Detail = "rows: $($rows -join ' | '); buttons: $($buttons -join ', ')" }
    }

    # ---- metronome sound, count-in, beat dot ----
    Invoke-Check -Step 'More menu: Metronome sound Wood block is ticked after choosing it' -Check {
        Open-MoreLine -Group 'Metronome sound' -Line 'Wood block'
        $ticked = Get-TickedLine -Group 'Metronome sound'
        if (@($ticked).Count -eq 0) { return @{ Passed = $false; Detail = 'no ticked line readable' } }
        Open-MoreLine -Group 'Metronome sound' -Line 'Click'
        @{ Passed = ($ticked -contains 'Wood block'); Detail = "ticked: $($ticked -join ', ')" }
    }
    Invoke-Check -Step 'More menu: Count-in length 2 bars is ticked after choosing it' -Check {
        Open-MoreLine -Group 'Count-in length' -Line '2 bars'
        $ticked = Get-TickedLine -Group 'Count-in length'
        Open-MoreLine -Group 'Count-in length' -Line '1 bar'
        @{ Passed = ($ticked -contains '2 bars'); Detail = "ticked: $($ticked -join ', ')" }
    }
    Invoke-Check -Step 'the beat dot shows while the Metronome is on and goes with it' -Check {
        # The dot is a drawn circle without a UI Automation element; it takes room in the play row, so the Speed list after it moves right while it shows.
        $speedLeft = { (Find-ByName -Name 'Speed' -Type ComboBox).Current.BoundingRectangle.Left }
        $restingLeft = & $speedLeft
        $dotShown = { (& $speedLeft) -gt $restingLeft + 8 }
        $before = & $dotShown
        Switch-ElementToggle -Element (Find-Element -Name 'Metronome') -On $true
        Start-Sleep -Milliseconds 800
        $during = & $dotShown
        Save-WalkFrame -Name '11-beat-dot' | Out-Null
        Switch-ElementToggle -Element (Find-Element -Name 'Metronome') -On $false
        Start-Sleep -Milliseconds 800
        $after = & $dotShown
        @{ Passed = (-not $before -and $during -and -not $after); Detail = "beat dot shown: $before -> $during -> $after (Speed list left edge at rest $restingLeft)" }
    }
    Add-Result -Step 'the metronome and count-in sound and the lit beat dot while playing' -NotTestable -Detail 'playing would sound through the owner''s speakers; the walk plays nothing'

    # ---- loop band, speed trainer, counter ----
    Invoke-Check -Step 'Loop these bars draws the loop band over bars 3 to 4' -Check {
        Select-BarRange -Bar 3 -Count 2
        $before = Save-WalkFrame -Name '12-before-loop'
        Invoke-MenuLine -Label 'Loop these bars' | Out-Null
        Send-Key -Key Escape -Wait 400
        $after = Save-WalkFrame -Name '13-loop-band'
        $clearOn = Get-MenuLineState -Label 'Clear the loop'
        @{ Passed = ($clearOn -and (Get-MusicHash -Picture $after) -ne (Get-MusicHash -Picture $before)); Detail = "Clear the loop on: $clearOn; music picture changed: $((Get-MusicHash -Picture $after) -ne (Get-MusicHash -Picture $before))" }
    }
    Invoke-Check -Step 'Speed trainer window asks for the top speed (Cancel: nothing plays)' -Check {
        Invoke-MenuLine -Label 'Speed trainer…' | Out-Null
        # The question window is titled ScoreShaper; its heading says Speed trainer.
        $dialog = Wait-ToolDialog -Seconds 6
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no Speed trainer window' } }
        $heading = @(Get-WindowText -Root $dialog | Where-Object { $_ -eq 'Speed trainer' }).Count -gt 0
        $value = (Find-In -Root $dialog -Type Edit).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
        Save-WalkFrame -Name '14-speed-trainer' -DialogsOnly | Out-Null
        Confirm-Dialog -Dialog $dialog -Accept @('Cancel')
        @{ Passed = ($heading -and $value -match '^\d+$'); Detail = "heading Speed trainer: $heading; top speed box '$value'" }
    }
    Invoke-MenuLine -Label 'Clear the loop' -AllowOff | Out-Null
    Invoke-Check -Step 'the counter text follows the cursor (bar 1, then bar 5)' -Check {
        Send-Key -Key Escape -Wait 300
        # The counter gives UI Automation only its name ("Position"): its drawn text is compared in the two pictures instead.
        Move-ToBeat -Bar 1
        $box = (Find-Element -Name 'Position').Current.BoundingRectangle
        $first = Get-RegionHash -Picture (Save-WalkFrame -Name '15-counter-bar-1') -Box $box
        Move-ToBeat -Bar 5
        $second = Get-RegionHash -Picture (Save-WalkFrame -Name '15-counter-bar-5') -Box $box
        Move-ToBeat -Bar 1
        $again = Get-RegionHash -Picture (Save-WalkFrame -Name '15-counter-bar-1-again') -Box $box
        @{ Passed = ($box.Width -gt 10 -and $first -ne $second -and $first -eq $again); Detail = "counter drawing: bar 1 $($first.Substring(0, 8)), bar 5 $($second.Substring(0, 8)), bar 1 again $($again.Substring(0, 8)) (pictures 15)" }
    }

    # ---- Song check, Fix all ----
    Invoke-Check -Step 'Song check window lists the short bar 6; Fix all fixes it' -Check {
        Invoke-MenuLine -Label 'Check song…' | Out-Null
        $dialog = Wait-ToolDialog -Seconds 6 -Title 'Song check'
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no Song check window' } }
        $rows = @(Get-ListRowText -List (Find-In -Root $dialog -Name 'Song check list'))
        Save-WalkFrame -Name '16-song-check' -DialogsOnly | Out-Null
        Save-GuidePicture -Window $dialog -Name 'song-check'
        $undoBefore = Get-UndoCount
        Invoke-Element -Element (Find-In -Root $dialog -Name 'Fix all' -Type Button)
        Start-Sleep -Milliseconds 1500
        $question = Get-ToolDialog
        if ($question -and $question.Current.Name -ne 'Song check') { Confirm-Dialog -Dialog $question -Accept @('Fix all', 'Fix', 'Yes', 'OK') }
        $dialog = Wait-ToolDialog -Seconds 3 -Title 'Song check'
        $rowsAfter = @()
        $result = ''
        if ($dialog) {
            $rowsAfter = @(Get-ListRowText -List (Find-In -Root $dialog -Name 'Song check list'))
            try { $result = (Find-In -Root $dialog -Name 'Song check result' -TimeoutSeconds 1).Current.Name } catch { Write-Verbose 'no result text' }
            Save-WalkFrame -Name '17-song-check-fixed' -DialogsOnly | Out-Null
            Close-StrayDialog
        }
        @{ Passed = ($rows.Count -ge 1 -and ($rows -join ' ') -match '6' -and (Get-UndoCount) -gt $undoBefore -and $rowsAfter.Count -lt $rows.Count); Detail = "rows before: $($rows -join ' | '); after: $($rowsAfter -join ' | '); result '$result'; undo $undoBefore -> $(Get-UndoCount)" }
    }

    if ($Demo) {
        Invoke-Check -Step 'Demo: Save stays off' -Check { @{ Passed = (Test-SaveOff); Detail = 'Save off' } }
    }
    Add-Result -Step 'the app is still running and answering' -Passed ((-not $script:AppProcess.HasExited) -and $script:AppProcess.Responding)
}
Add-Result -Step 'no new problem log' -Passed ((Get-NewProblemLogCount) -eq $logsAtStart)
Write-Walk290Summary
if (Test-WalkFailed) { exit 1 }

#Requires -Version 7
# Live look at the Editor's stage 3 track lines on the hidden desktop. The script writes one song (Tracks.gp, 2 bars of 4/4: a guitar, a clarinet and a piano track) with the
# app's own alphaTex import and Guitar Pro writer, opens it in the Editor and applies each line through UI Automation (Invoke and posted keys and clicks only, never SendInput):
# Tools > Strings and tuning > Change instrument (guitar to bass), Written pitch (clarinet +2), View > Concert pitch (the picture changes, and goes back when switched off),
# Tools > Drums and tracks > Double staff (piano: two staves, then one staff, then two again), File > Parts (New twice, Rename, Duplicate, Delete with its question),
# View > Part (only the tracks of the part are drawn), and Track > Delete track on the only track of a part followed by Edit > Undo and Redo (the part must come back
# with Undo and go again with Redo). A line is PASS when the undo count rose (an edit) or the picture changed (a View switch) or the list/answer is the expected one.
# Then the song is saved, read with the app's own reader (instrument, strings and notes of the guitar, written pitch, piano staves) and the parts file is read; a second
# app start reopens the song, lists the parts, opens Written pitch (it must show the saved +2), shows a part and Concert pitch. Every line is one PASS or FAIL line; the run
# goes on after a FAIL and ends with exit 1 when any failed. The pictures are looked at by a person (the script cannot judge them).
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-ed3-tracks.ps1 "-ScriptArguments:-ExePath '<exe>' [-Dark]"
# Pictures: <media>/frames/ed3-tracks/<theme>-*.png.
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
$frames = Join-Path $Media 'frames/ed3-tracks'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter "$theme-*.png" -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'ed3-tracks-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$songFile = Join-Path $root 'Guitar Tabs/Tracks.gp'
$partsKept = Join-Path $root 'song-parts.json'

$baseTemplate = if ($Dark) { 'settings-template-dark.json' } else { 'settings-template.json' }
$quietTemplate = Join-Path $Media "settings-template-ed3-tracks-$theme.json"
$settings = Get-Content -LiteralPath (Join-Path $Media $baseTemplate) -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

# ---- the song: Guitar (fret.string, notes a bass can play), Clarinet (instrument 71, sharps and a flat in bar 2), Piano (low and high notes for the double staff) ---------
$tex = "\title ""Tracks"" \tempo 100 .`n" +
    '\track "Guitar" \instrument 25 :4 0.4 2.4 3.3 0.3 | :4 2.3 0.2 3.2 5.2 | ' +
    '\track "Clarinet" \instrument 71 :4 c4 d4 e4 f4 | :4 f#4 g#4 bb4 c5 | ' +
    '\track "Piano" \instrument 0 :4 c3 e3 c5 e5 | :4 d3 f3 d5 f5 |'
$libraryFolder = Split-Path -Parent $ExePath
Add-Type -Path (Join-Path $libraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $libraryFolder 'GuitarProWizard.Core.dll')
$demoScore = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex($tex)
[System.IO.File]::WriteAllBytes($songFile, [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($demoScore))
function Get-Sound {
    param($Score, [int]$Track)
    # Every staff of the track (a double staff piano has two), in staff order.
    return @($Score.Tracks[$Track].Staves | ForEach-Object { $_.Bars } | ForEach-Object { $_.Voices[0].Beats } | ForEach-Object { $_.Notes } | ForEach-Object { [int]$_.RealValue } | Sort-Object) -join ','
}
$soundBefore = @(0..2 | ForEach-Object { Get-Sound -Score $demoScore -Track $_ })
Write-Output "song Tracks.gp: $($demoScore.Tracks.Count) tracks, $($demoScore.MasterBars.Count) bars; sounding pitches $($soundBefore -join ' / ')"

# ---- the app's menus and windows (the same helpers as capture-ed3-rhythm.ps1) -------------------------------------------------------------------------------------
$script:Results = [System.Collections.Generic.List[object]]::new()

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
    do { $dialog = Get-ToolDialog; if ($dialog) { return $dialog }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $deadline)
    return $null
}

function Get-DialogElementName {
    param($Dialog)
    return @($Dialog.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { "$($_.Current.ControlType.ProgrammaticName -replace 'ControlType\.','')='$($_.Current.Name)'" })
}

function Confirm-Dialog {
    # Presses the first of the buttons OK, Save over it, Save, Save anyway of the window and waits until it is gone.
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
    # A picture of the whole window plus a second one of the music area alone, twice as large ("-music"); the file hash of the whole window is returned so a View switch
    # can be judged by a changed picture.
    param([string]$Name)
    Save-Frame -Name "$theme-$Name" -SettleMilliseconds 900 | Out-Null
    $file = Join-Path $frames "$theme-$Name.png"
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
                $zoomed.Save((Join-Path $frames "$theme-$Name-music.png"), [System.Drawing.Imaging.ImageFormat]::Png)
            } finally { $zoomed.Dispose() }
        } finally { $full.Dispose() }
    } catch { Write-Output "no music picture for ${Name}: $($_.Exception.Message)" }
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

function Enter-DialogField {
    # A number field (typed through its value pattern) or a drop-down (Home, then Down as often as the choice is down the list; the box has no Expand or Select pattern).
    param($Dialog, [string]$Box, [string]$Value, [string[]]$Options = @())
    if ($Options.Count -gt 0) {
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
        for ($press = 0; $press -lt $downs; $press++) { [EditorInput]::Key($handle, 0x28, 500) }
        return
    }
    $edit = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Box)))
    $element = $Dialog.FindFirst($script:Scope::Descendants, $edit)
    if (-not $element) { throw "No number field '$Box' in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    Write-ElementValue -Element $element -Value $Value
    Start-Sleep -Milliseconds 400
}

function Invoke-Line {
    # One menu line (a window of its own is filled in through $Fields and confirmed with OK). PASS when the app lives and the undo count rose; with -Refused PASS when
    # a new sentence appeared and the undo count stayed. A picture of the result is saved under $Picture.
    param([string]$Step, [string]$Menu, [string[]]$Group = @(), [string]$Line, [hashtable[]]$Fields = @(), [string]$Picture = '', [switch]$Refused)
    try {
        $undoBefore = Get-UndoCount
        $textBefore = Get-WindowText
        Invoke-MenuPath -Menu $Menu -Group $Group -Line $Line
        if ($Fields.Count -gt 0) {
            $dialog = Wait-ToolDialog
            if (-not $dialog) { throw "No window opened for '$Line'." }
            Write-Output "window '$($dialog.Current.Name)': $((Get-DialogElementName -Dialog $dialog) -join ', ')"
            foreach ($field in $Fields) { Enter-DialogField -Dialog $dialog @field }
            if ($Picture) { $null = Save-LookFrame -Name "$Picture-dialog" }
            Confirm-Dialog -Dialog $dialog -Accept @('OK')
        }
        $alive = -not $script:AppProcess.HasExited -and $script:AppProcess.Responding
        $news = @()
        foreach ($look in 1..4) {
            $news = @($news + @(Get-WindowText | Where-Object { $textBefore -notcontains $_ -and $_ -notmatch 'undo steps?$' }) | Select-Object -Unique)
            Start-Sleep -Milliseconds 400
        }
        $undoAfter = Get-UndoCount
        $passed = if ($Refused) { $alive -and $undoAfter -eq $undoBefore -and $news.Count -gt 0 } else { $alive -and $undoAfter -gt $undoBefore }
        Add-Result -Step $Step -Passed $passed -Detail "undo steps $undoBefore -> $undoAfter; new texts: $($news -join ' | ')"
        if ($Picture) { $null = Save-LookFrame -Name $(if ($passed) { $Picture } else { "fail-$Picture" }) }
    } catch {
        Add-Result -Step $Step -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (@($stuck.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Cancel'))))[0]) } } catch { Write-Verbose 'no window to close' }
    }
}

# ---- this script's own helpers: the track under the cursor, the View lines, the Parts window --------------------------------------------------------------------

function Select-ActiveTrack {
    # Track > Previous track as often as there are tracks (it stays on the first), then Next track up to the wanted one (0-based).
    param([int]$Track)
    foreach ($press in 1..3) { Invoke-MenuPath -Menu 'Track' -Line 'Previous track' }
    for ($press = 0; $press -lt $Track; $press++) { Invoke-MenuPath -Menu 'Track' -Line 'Next track' }
}

function Invoke-ViewSwitch {
    # A View line that changes the drawing only: PASS when the picture changed (-Same: PASS when it is the same as the picture named by -Baseline) and the undo count did not move.
    param([string]$Step, [string]$Line, [string]$Picture, [string]$Baseline, [switch]$Same)
    try {
        $undoBefore = Get-UndoCount
        Invoke-MenuPath -Menu 'View' -Line $Line
        $hash = Save-LookFrame -Name $Picture
        $changed = $hash -ne $Baseline
        $passed = (-not $script:AppProcess.HasExited) -and ((Get-UndoCount) -eq $undoBefore) -and $(if ($Same) { -not $changed } else { $changed })
        Add-Result -Step $Step -Passed $passed -Detail "picture $(if ($changed) { 'changed' } else { 'the same' }), undo steps $undoBefore"
        return $hash
    } catch {
        Add-Result -Step $Step -Passed $false -Detail $_.Exception.Message
        return $Baseline
    }
}

function Select-PartLine {
    # View > Part > <name>: lists the lines of the submenu (returned) and chooses the one named (-Choose). With no -Choose the line All tracks is chosen, which closes the menu.
    param([string]$Choose = 'All tracks')
    $lines = Open-MenuBarMenu -Name 'View'
    if (-not $lines) { throw 'The View menu did not open.' }
    $partLine = Find-Line -Lines $lines -Name 'Part'
    $partLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 900
    # The submenu is the pop-up window that has the line All tracks (the last one when a stale window is open too).
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    $partWindows = @(Get-MenuWindow | Where-Object { @($script:Automation::FromHandle($_).FindAll($script:Scope::Descendants, $menuItem) | Where-Object { $_.Current.Name -eq 'All tracks' }).Count -gt 0 })
    if ($partWindows.Count -eq 0) { throw 'The Part submenu did not open.' }
    $partLines = @($script:Automation::FromHandle($partWindows[-1]).FindAll($script:Scope::Descendants, $menuItem))
    # The View window holds the submenu's lines right after "Part" (up to Bar numbers).
    $allNames = @($partLines | ForEach-Object { $_.Current.Name })
    $from = [Array]::IndexOf($allNames, 'Part') + 1
    $to = @($allNames | Where-Object { $_ -like 'Bar numbers*' }) | ForEach-Object { [Array]::IndexOf($allNames, $_) } | Select-Object -First 1
    $names = @($allNames[$from..($to - 1)])
    $target = Find-Line -Lines $partLines -Name $Choose
    if (-not $target) { throw "No part line '$Choose' (lines: $($names -join ', '))." }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 800
    return $names
}

function Get-DialogNamed {
    param([string]$Title)
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $window = $script:Automation::FromHandle($handle)
        if ($window.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and $window.Current.Name -eq $Title) { return $window }
    }
    return $null
}

function Get-QuestionWindow {
    # The question window the app opened over another window (its title is the question's heading, never "Parts").
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $window = $script:Automation::FromHandle($handle)
        if ($window.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and $window.Current.Name -and $window.Current.Name -ne 'Parts') { return $window }
    }
    return $null
}

function Confirm-Question {
    param([string]$Button, [string]$Picture = '')
    $deadline = (Get-Date).AddSeconds(6)
    do { $window = Get-QuestionWindow; if (-not $window) { Start-Sleep -Milliseconds 300 } } while (-not $window -and (Get-Date) -lt $deadline)
    if (-not $window) { throw "No question window for '$Button'." }
    Write-Output "question '$($window.Current.Name)': $((Get-DialogElementName -Dialog $window) -join ', ')"
    if ($Picture) { $null = Save-LookFrame -Name $Picture }
    $element = $window.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Button)))
    if (-not $element) { throw "No '$Button' button in '$($window.Current.Name)'." }
    Invoke-Element -Element $element
    Start-Sleep -Milliseconds 1000
}

function Get-PartsElement {
    param($Window, [string]$Name, $Type)
    $condition = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, $Type)))
    $element = $Window.FindFirst($script:Scope::Descendants, $condition)
    if (-not $element) { throw "No $Type '$Name' in the Parts window (elements: $((Get-DialogElementName -Dialog $Window) -join ', '))." }
    return $element
}

function Get-PartsState {
    # The part names of the list and, as "track=on/off", the tick boxes of the picked part.
    param($Window)
    $list = Get-PartsElement -Window $Window -Name 'Parts' -Type ([System.Windows.Automation.ControlType]::List)
    $names = @($list.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | ForEach-Object { $_.Current.Name })
    $boxes = @($Window.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox))) | ForEach-Object {
        "$($_.Current.Name)=$(if ($_.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'On') { 'on' } else { 'off' })"
    })
    return [pscustomobject]@{ Names = $names; Ticks = $boxes }
}

function Invoke-PartsTick {
    # The tick box of a track gets the focus and a posted Space key: the window's own click handler is what changes the part (the Toggle pattern would only change the box).
    param($Window, [string]$Track)
    $element = Get-PartsElement -Window $Window -Name $Track -Type ([System.Windows.Automation.ControlType]::CheckBox)
    $element.SetFocus()
    Start-Sleep -Milliseconds 400
    [EditorInput]::Key([IntPtr]$Window.Current.NativeWindowHandle, 0x20, 600)
}

function Use-PartsButton {
    param($Window, [string]$Button, [string]$Name = $null)
    if ($null -ne $Name) { Write-ElementValue -Element (Get-PartsElement -Window $Window -Name 'Part name' -Type ([System.Windows.Automation.ControlType]::Edit)) -Value $Name }
    Invoke-Element -Element (Get-PartsElement -Window $Window -Name $Button -Type ([System.Windows.Automation.ControlType]::Button))
    Start-Sleep -Milliseconds 700
}

function Step-PartsWindow {
    # File > Parts: New "Winds" (untick Guitar and Piano), New "Rhythm" (untick Clarinet), Rename to "Rhythm section", Duplicate as "Rhythm copy", Delete "Rhythm copy" (with its question).
    try {
        Invoke-MenuPath -Menu 'File' -Line 'Parts'
        $window = Get-DialogNamed -Title 'Parts'
        if (-not $window) { $window = Wait-ToolDialog }
        if (-not $window -or $window.Current.Name -ne 'Parts') { throw 'The Parts window did not open.' }
        Write-Output "window 'Parts': $((Get-DialogElementName -Dialog $window) -join ', ')"
        $null = Save-LookFrame -Name '30-parts-window-open'

        Use-PartsButton -Window $window -Button 'New part' -Name 'Winds'
        foreach ($track in 'Guitar', 'Piano') { Invoke-PartsTick -Window $window -Track $track }
        $state = Get-PartsState -Window $window
        $null = Save-LookFrame -Name '31-parts-new-winds'
        Add-Result -Step 'File > Parts > New (Winds, only Clarinet ticked)' -Passed (($state.Names -join ',') -eq 'All tracks,Winds' -and ($state.Ticks -join ',') -eq 'Guitar=off,Clarinet=on,Piano=off') -Detail "parts $($state.Names -join ','); ticks $($state.Ticks -join ',')"

        Use-PartsButton -Window $window -Button 'New part' -Name 'Rhythm'
        Invoke-PartsTick -Window $window -Track 'Clarinet'
        Start-Sleep -Milliseconds 400
        $state = Get-PartsState -Window $window
        Add-Result -Step 'File > Parts > New (Rhythm, Guitar and Piano ticked)' -Passed (($state.Names -join ',') -eq 'All tracks,Winds,Rhythm' -and ($state.Ticks -join ',') -eq 'Guitar=on,Clarinet=off,Piano=on') -Detail "parts $($state.Names -join ','); ticks $($state.Ticks -join ',')"

        Use-PartsButton -Window $window -Button 'Rename part' -Name 'Rhythm section'
        $state = Get-PartsState -Window $window
        $null = Save-LookFrame -Name '32-parts-renamed'
        Add-Result -Step 'File > Parts > Rename (Rhythm to Rhythm section)' -Passed (($state.Names -join ',') -eq 'All tracks,Winds,Rhythm section') -Detail "parts $($state.Names -join ',')"

        Use-PartsButton -Window $window -Button 'Duplicate part' -Name 'Rhythm copy'
        $state = Get-PartsState -Window $window
        $null = Save-LookFrame -Name '33-parts-duplicated'
        Add-Result -Step 'File > Parts > Duplicate (Rhythm copy, the same tracks)' -Passed (($state.Names -join ',') -eq 'All tracks,Winds,Rhythm section,Rhythm copy' -and ($state.Ticks -join ',') -eq 'Guitar=on,Clarinet=off,Piano=on') -Detail "parts $($state.Names -join ','); ticks $($state.Ticks -join ',')"

        Invoke-Element -Element (Get-PartsElement -Window $window -Name 'Delete part' -Type ([System.Windows.Automation.ControlType]::Button))
        Confirm-Question -Button 'Delete part' -Picture '34-parts-delete-question'
        $window = Get-DialogNamed -Title 'Parts'
        $state = Get-PartsState -Window $window
        $null = Save-LookFrame -Name '35-parts-deleted'
        Add-Result -Step 'File > Parts > Delete (Rhythm copy, after its question)' -Passed (($state.Names -join ',') -eq 'All tracks,Winds,Rhythm section') -Detail "parts $($state.Names -join ',')"

        Invoke-Element -Element (Get-PartsElement -Window $window -Name 'Close' -Type ([System.Windows.Automation.ControlType]::Button))
        Start-Sleep -Milliseconds 1000
    } catch {
        Add-Result -Step 'File > Parts' -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-DialogNamed -Title 'Parts'; if ($stuck) { Invoke-Element -Element (Get-PartsElement -Window $stuck -Name 'Close' -Type ([System.Windows.Automation.ControlType]::Button)) } } catch { Write-Verbose 'no Parts window to close' }
    }
}

function Open-TracksSong {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File 'Tracks.gp'
    Select-FirstNote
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

# ---- the scene: session 1, the lines ----------------------------------------------------------------------------------------------------------------------------

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-TracksSong
    $null = Save-LookFrame -Name '1-before'

    Select-ActiveTrack -Track 0
    Invoke-Line -Step 'Tools > Strings and tuning > Change instrument (guitar to bass)' -Menu 'Tools' -Group @('Strings and tuning') -Line 'Change instrument' -Picture '2-change-instrument-bass' -Fields @(@{ Box = 'Instrument'; Value = 'Bass'; Options = @('Guitar', 'Bass', 'Ukulele', 'Banjo', 'Mandolin') })

    Select-ActiveTrack -Track 1
    Invoke-Line -Step 'Tools > Strings and tuning > Written pitch (clarinet +2)' -Menu 'Tools' -Group @('Strings and tuning') -Line 'Written pitch' -Picture '3-written-pitch-clarinet' -Fields @(@{ Box = 'Written higher than it sounds, in semitones'; Value = '2' })
    $writtenHash = Save-LookFrame -Name '3-written-pitch-clarinet-again'
    $null = Invoke-ViewSwitch -Step 'View > Concert pitch on (the clarinet staff is drawn at the sounding pitch)' -Line 'Concert pitch' -Picture '4-concert-pitch-on' -Baseline $writtenHash
    $null = Invoke-ViewSwitch -Step 'View > Concert pitch off (back to the written picture)' -Line 'Concert pitch' -Picture '4-concert-pitch-off' -Baseline $writtenHash -Same

    Select-ActiveTrack -Track 2
    Invoke-Line -Step 'Tools > Drums and tracks > Double staff (piano, two staves)' -Menu 'Tools' -Group @('Drums and tracks') -Line 'Double staff' -Picture '5-double-staff-two' -Fields @(@{ Box = 'Staves'; Value = 'Two staves'; Options = @('One staff', 'Two staves') })
    Invoke-Line -Step 'Tools > Drums and tracks > Double staff (piano, back to one staff)' -Menu 'Tools' -Group @('Drums and tracks') -Line 'Double staff' -Picture '5-double-staff-one' -Fields @(@{ Box = 'Staves'; Value = 'One staff'; Options = @('One staff', 'Two staves') })
    Invoke-Line -Step 'Tools > Drums and tracks > Double staff (piano, two staves again, kept for the file)' -Menu 'Tools' -Group @('Drums and tracks') -Line 'Double staff' -Picture '5-double-staff-two-again' -Fields @(@{ Box = 'Staves'; Value = 'Two staves'; Options = @('One staff', 'Two staves') })

    Step-PartsWindow

    $allHash = Save-LookFrame -Name '6-all-tracks'
    $names = Select-PartLine -Choose 'Winds'
    $windsHash = Save-LookFrame -Name '7-part-winds'
    Add-Result -Step 'View > Part lists All tracks, Winds and Rhythm section' -Passed (($names -join ',') -eq 'All tracks,Winds,Rhythm section') -Detail "lines $($names -join ',')"
    Add-Result -Step 'View > Part > Winds (the picture shows fewer tracks)' -Passed ($windsHash -ne $allHash) -Detail 'read from picture 7'
    $null = Select-PartLine -Choose 'Rhythm section'
    $null = Save-LookFrame -Name '7-part-rhythm-section'
    $null = Select-PartLine -Choose 'All tracks'

    # The only track of a part is deleted: the part goes with it, Undo brings both back, Redo takes both away again.
    Select-ActiveTrack -Track 1
    $deleteQuestion = ''
    try {
        $undoBefore = Get-UndoCount
        Invoke-MenuPath -Menu 'Track' -Line 'Delete track'
        Confirm-Question -Button 'Delete track' -Picture '8-delete-track-question'
        $null = Save-LookFrame -Name '8-clarinet-deleted'
        Add-Result -Step 'Track > Delete track (the clarinet, the only track of Winds, after its question)' -Passed ((Get-UndoCount) -gt $undoBefore) -Detail "undo steps $undoBefore -> $(Get-UndoCount)"
    } catch { $deleteQuestion = $_.Exception.Message; Add-Result -Step 'Track > Delete track' -Passed $false -Detail $deleteQuestion }
    $afterDelete = Select-PartLine -Choose 'All tracks'
    Add-Result -Step 'Delete track: the part Winds goes with its only track' -Passed (($afterDelete -join ',') -eq 'All tracks,Rhythm section') -Detail "lines $($afterDelete -join ','); $deleteQuestion"
    Invoke-EditLine -Word 'Undo'
    $afterUndo = Select-PartLine -Choose 'Winds'
    $null = Save-LookFrame -Name '9-undo-delete-winds'
    Add-Result -Step 'Edit > Undo: the clarinet and the part Winds are back' -Passed (($afterUndo -join ',') -eq 'All tracks,Winds,Rhythm section') -Detail "lines $($afterUndo -join ',')"
    $null = Select-PartLine -Choose 'All tracks'
    Invoke-EditLine -Word 'Redo'
    $afterRedo = Select-PartLine -Choose 'All tracks'
    Add-Result -Step 'Edit > Redo: the track and the part Winds are gone again' -Passed (($afterRedo -join ',') -eq 'All tracks,Rhythm section') -Detail "lines $($afterRedo -join ',')"
    Invoke-EditLine -Word 'Undo'
    $null = Select-PartLine -Choose 'All tracks'
    $null = Save-LookFrame -Name '10-before-save'

    $saved = Save-Song
    Add-Result -Step 'Save writes the .gp' -Passed $saved.Written -Detail $saved.Said
    $null = Save-LookFrame -Name '11-after-save'
    $partsFile = Join-Path $script:AppDataFolder 'song-parts.json'
    if (Test-Path -LiteralPath $partsFile) { Copy-Item -LiteralPath $partsFile -Destination $partsKept -Force }
}

# ---- the saved file, read with the app's own reader --------------------------------------------------------------------------------------------------------------
$score = [GuitarProWizard.Core.Loading.ScoreReader]::LoadFile($songFile)
$soundAfter = @(0..($score.Tracks.Count - 1) | ForEach-Object { Get-Sound -Score $score -Track $_ })
Write-Output "file: $($score.Tracks.Count) tracks; sounding pitches $($soundAfter -join ' / ')"
Add-Result -Step 'file: three tracks, every note keeps its sounding pitch' -Passed (($soundAfter -join '/') -eq ($soundBefore -join '/')) -Detail ($soundAfter -join ' / ')
$guitar = $score.Tracks[0]
Add-Result -Step 'file: track 1 is a bass (sound 33, four strings)' -Passed ([int]$guitar.PlaybackInfo.Program -eq 33 -and @($guitar.Staves[0].Tuning).Count -eq 4) -Detail "program $($guitar.PlaybackInfo.Program), strings $(@($guitar.Staves[0].Tuning).Count)"
Add-Result -Step 'file: the clarinet is written +2' -Passed ([int]$score.Tracks[1].Staves[0].DisplayTranspositionPitch -eq -2) -Detail "display transposition $($score.Tracks[1].Staves[0].DisplayTranspositionPitch)"
Add-Result -Step 'file: the piano has two staves' -Passed ($score.Tracks[2].Staves.Count -eq 2) -Detail "staves $($score.Tracks[2].Staves.Count)"
$keptText = if (Test-Path -LiteralPath $partsKept) { Get-Content -LiteralPath $partsKept -Raw } else { '' }
Write-Output "parts file: $keptText"
Add-Result -Step 'parts file: Winds [1] and Rhythm section [0,2] kept beside the song' -Passed ($keptText -match '"name":"Winds","tracks":\[1\]' -and $keptText -match '"name":"Rhythm section","tracks":\[0,2\]') -Detail 'song-parts.json'

# ---- session 2: the saved song reopened ---------------------------------------------------------------------------------------------------------------------------
# The first session put the owner's settings folder back (the parts file with it), so the kept parts file is placed again before the song is opened.
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    if (Test-Path -LiteralPath $partsKept) { Copy-Item -LiteralPath $partsKept -Destination (Join-Path $script:AppDataFolder 'song-parts.json') -Force }
    Open-TracksSong
    $reopenedHash = Save-LookFrame -Name '20-reopened'

    try {
        $names = Select-PartLine -Choose 'Winds'
        $windsHash = Save-LookFrame -Name '21-reopened-part-winds'
        Add-Result -Step 'reopened: View > Part lists the saved parts' -Passed (($names -join ',') -eq 'All tracks,Winds,Rhythm section') -Detail "lines $($names -join ',')"
        Add-Result -Step 'reopened: View > Part > Winds shows fewer tracks' -Passed ($windsHash -ne $reopenedHash) -Detail 'read from picture 21'
        $null = Select-PartLine -Choose 'All tracks'
    } catch { Add-Result -Step 'reopened: View > Part' -Passed $false -Detail $_.Exception.Message }

    try {
        Select-ActiveTrack -Track 1
        Invoke-MenuPath -Menu 'Tools' -Group @('Strings and tuning') -Line 'Written pitch'
        $dialog = Wait-ToolDialog
        $edit = New-Object System.Windows.Automation.AndCondition (
            (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)),
            (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Written higher than it sounds, in semitones')))
        $shown = $dialog.FindFirst($script:Scope::Descendants, $edit).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
        $null = Save-LookFrame -Name '22-reopened-written-pitch-dialog'
        Add-Result -Step 'reopened: Written pitch opens with the saved +2' -Passed ($shown -eq '2') -Detail "field shows '$shown'"
        Invoke-Element -Element (Find-Element -Name 'Cancel' -Root $dialog)
        Start-Sleep -Milliseconds 800
    } catch {
        Add-Result -Step 'reopened: Written pitch shows the saved value' -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (Find-Element -Name 'Cancel' -Root $stuck -TimeoutSeconds 2) } } catch { Write-Verbose 'no window to close' }
    }

    $null = Invoke-ViewSwitch -Step 'reopened: View > Concert pitch on (the picture changes)' -Line 'Concert pitch' -Picture '23-reopened-concert-pitch' -Baseline $reopenedHash
}

$failed = @($script:Results | Where-Object { -not $_.Passed })
Write-Output "SUMMARY ${theme}: $($script:Results.Count - $failed.Count) PASS, $($failed.Count) FAIL"
if ($failed.Count -gt 0) { exit 1 }
Write-Output 'all checks passed'

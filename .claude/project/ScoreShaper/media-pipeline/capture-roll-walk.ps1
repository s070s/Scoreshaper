#Requires -Version 7
# Live walk of the piano roll (stage check of 2.3.0) on the hidden desktop: draw, move, undo from the Edit menu, arrow
# key, Delete, box select, velocity lane, stamp, erase, right-click menu, play line, drum track and the view key (F3), and the track's bend limit.
# Each step saves a frame (<media>/frames/roll-walk/NN-name.png) and checks the undo count in the status bar where an
# edit is expected. A failing step is recorded and the walk goes on; the summary lists every step, and the app must
# write no new problem report. Only posted mouse and key messages and UI Automation: no SendInput, no real cursor.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-roll-walk.ps1 -ScriptArguments "-Media '<media>' -ExePath '<exe>'"
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [string]$SongFile = 'Test Track 01.gp'
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class RollWalkInput
{
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    static IntPtr Pack(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }
    // A character as the keyboard's translation makes it (WM_CHAR): for a box that a posted key press alone does not type into.
    public static void Char(IntPtr window, char character)
    {
        PostMessage(window, 0x0102, (IntPtr)character, (IntPtr)1); System.Threading.Thread.Sleep(150);
    }
    // The ordinary wheel (WM_MOUSEWHEEL), the same way: a control for the sideways one.
    public static void Wheel(IntPtr window, int screenX, int screenY, int delta)
    {
        PostMessage(window, 0x020A, (IntPtr)(((long)delta & 0xFFFF) << 16), Pack(screenX, screenY)); System.Threading.Thread.Sleep(300);
    }
    // The sideways wheel (WM_MOUSEHWHEEL): the wheel delta in the high word of wParam, the screen point in lParam.
    public static void SidewaysWheel(IntPtr window, int screenX, int screenY, int delta)
    {
        PostMessage(window, 0x020E, (IntPtr)(((long)delta & 0xFFFF) << 16), Pack(screenX, screenY)); System.Threading.Thread.Sleep(300);
    }
    public static void RightClick(IntPtr window, int x, int y)
    {
        PostMessage(window, 0x0200, IntPtr.Zero, Pack(x, y)); System.Threading.Thread.Sleep(60);
        PostMessage(window, 0x0204, (IntPtr)2, Pack(x, y)); System.Threading.Thread.Sleep(60);
        PostMessage(window, 0x0205, IntPtr.Zero, Pack(x, y));
    }
}
'@

$frames = Join-Path $Media 'frames/roll-walk'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
$problemFolder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/logs'
$virtualKeyUp = 0x26
$virtualKeyDelete = 0x2E
$virtualKeyF3 = 0x72
$virtualKeyEscape = 0x1B
$virtualKeyL = 0x4C
$rulerHeight = 52
$keyColumnWidth = 48
$laneHeight = 120
# Every UI Automation name the walk looks up, in one place: an app rename is a one-line change here.
$pencilTool = 'Pencil tool'
$selectTool = 'Select tool'
$eraseTool = 'Erase tool'
$stampTool = 'Stamp tool'
$pointTool = 'Point tool'
$cutTool = 'Cut tool'
$brushTool = 'Brush tool'
$rollTools = @($pencilTool, $selectTool, $eraseTool, $stampTool, $pointTool, $cutTool, $brushTool)
$sideBarButton = "Velocity$([char]0x2026)"   # a side tool bar button that opens the tool's dialog (OK keeps the defaults); RollSideBar.cs: "Velocity…"
$trackListName = 'Track list'
$eyeButtonName = 'Show faint notes of *'   # the eye button of each track row (a pattern: the track's name follows); the track's own name button is the other one
# The Editor's message line is a notice (NoticeText, a text with no id): its name is the message, so it is found by the message's start.
$rulerInsertBarLine = 'Insert bars before bar'   # the ruler menu line, followed by the bar's number (PianoRollViewModel.RulerBars.cs)
$helpMenuLine = 'Piano roll help'
$helpCloseButton = 'Close'
$helpSearchBox = 'Find a shortcut'               # the piano roll help is the Keyboard shortcuts window opened with the roll's group typed in (ShortcutsWindow.xaml)
$midiPageName = 'MIDI input'                      # the Settings page (src SettingsPage.xaml)
$midiNoDeviceSentence = 'No MIDI keyboard found. Plug one in and it appears here.'   # MidiInputHub.NoDevicesSentence
$midiOffsetTitle = 'Timing offset'
$midiOffsetSlider = 'Record timing offset'
$midiTidyTitle = 'Tidy takes'
$midiLightName = 'MIDI input light'
$recordButtonName = 'Record'
$recordingDotName = 'Recording'                    # the red dot, in the UI Automation tree only while a take runs
$recordRefusalStart = 'No MIDI keyboard is on'     # PianoRollViewModel.NoKeyboardToRecord
$recordMenuLine = 'Record while playing'
$recordMenuGroup = 'Roll rhythm'                   # the note menu's submenu that holds the line (RollNoteTools.NoteMenuSubmenuGroups)
$stampInversionName ='Stamp inversion'   # the Stamp's inversion combo box, shown while the Stamp tool is chosen
$scrollSidewaysName = 'Scroll the piano roll sideways'   # present only while the roll is shown
$rowPixels = 14      # a row (a semitone) of the roll
# The roll at 100 % scale with the default zoom and the 1/16 grid step (the walk's size is fixed): a 4/4 bar is 240 px, a grid cell 15 px, the song's
# beats are eighth notes (two cells), so a drawn note is two cells long and no walk note crosses a bar line.
$barWidth = 240
$cellWidth = 15
$noteCells = 2
# The two rows of the walk's notes, from the grid's top in the view at the start: rows that the song's notes leave free.
$upperRowOffset = 39
$lowerRowOffset = 123
$halfBarWidth = $barWidth / 2
$repeatGap = 8      # RollSelectionExtras.RepeatGap
$repeatSize = 18    # RollSelectionExtras.RepeatSize
$sideBarWidthMargin = 30

function Get-ProblemReportCount {
    @(Get-ChildItem -LiteralPath $problemFolder -Filter 'problem-*.txt' -ErrorAction Ignore).Count
}

function Get-UndoStepCount {
    # The status bar says "N undo steps" (or "1 undo step").
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    foreach ($element in $script:MainWindow.FindAll($script:Scope::Descendants, $text)) {
        if ($element.Current.Name -match '^(\d+) undo steps?$') { return [int]$Matches[1] }
    }
    throw 'The undo count is not in the status bar.'
}

function Get-GridBox {
    # The grid's corners on the screen, from the roll's two scroll bars (the surface sits left of the vertical one, above the sideways one).
    $vertical = (Find-Element -Name 'Scroll the piano roll up and down').Current.BoundingRectangle
    $sideways = (Find-Element -Name $script:scrollSidewaysName).Current.BoundingRectangle
    [pscustomobject]@{
        Left = $sideways.Left + $keyColumnWidth
        Top = $vertical.Top + $rulerHeight
        Right = $vertical.Left
        Bottom = $sideways.Top - $laneHeight
        LaneMiddle = $sideways.Top - ($laneHeight / 2)
    }
}

function ConvertTo-ClientPoint([double]$X, [double]$Y) {
    [EditorInput]::ToClient($script:MainHandle, [int]$X, [int]$Y)
}

function Invoke-PostedClick([double]$X, [double]$Y) {
    $point = ConvertTo-ClientPoint $X $Y
    [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
    Start-Sleep -Milliseconds 600
}

function Invoke-PostedDrag([double]$FromX, [double]$FromY, [double]$ToX, [double]$ToY) {
    $from = ConvertTo-ClientPoint $FromX $FromY
    $to = ConvertTo-ClientPoint $ToX $ToY
    [EditorInput]::Drag($script:MainHandle, $from.X, $from.Y, $to.X, $to.Y)
    Start-Sleep -Milliseconds 600
}

function Get-ToggleState([string]$Name) {
    "$((Find-Element -Name $Name).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
}

function Select-RollTool([string]$Name) {
    # The tool buttons are toggles (not focusable): UI Automation turns one on, and the others must go off.
    Switch-ElementToggle -Element (Find-Element -Name $Name)
    Start-Sleep -Milliseconds 400
    foreach ($tool in $rollTools) {
        $wanted = if ($tool -eq $Name) { 'On' } else { 'Off' }
        $state = Get-ToggleState $tool
        if ($state -ne $wanted) { throw "$tool is $state after choosing $Name." }
    }
}

function Find-ButtonByName([string]$Name) {
    $button = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)))
    $element = $script:MainWindow.FindFirst($script:Scope::Descendants, $button)
    if (-not $element) { throw "No button $Name." }
    $element
}

function Test-ElementPresent([string]$Name) {
    # True while the named element is in the UI Automation tree (a collapsed part of the window is not).
    $condition = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)
    $null -ne $script:MainWindow.FindFirst($script:Scope::Descendants, $condition)
}

function Wait-ElementPresence([string]$Name, [bool]$Present, [int]$TimeoutSeconds = 5) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        if ((Test-ElementPresent $Name) -eq $Present) { return $true }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    $false
}

function Get-RollScrollRow {
    # The roll's vertical scroll, in rows (a row is a semitone): the roll scrolls by itself to show the cursor after an edit, and the rows of the walk's
    # notes must follow it. A larger value is a view further down, so a row's place on the screen is its content place minus value * row height.
    (Find-Element -Name 'Scroll the piano roll up and down').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value
}

function Get-NoteSlot($Grid, [int]$Bar, [int]$Half, [double]$RowOffset) {
    # Where one walk note goes, from the grid's box: the bar (0 is the first bar on screen), the bar's first or second half, and a row (its place
    # in the view as it is now, from the grid's top). The note starts on a grid line that is a beat of the song (the song's eighth-note beats cut a
    # drawn note at the next beat, so a drawn note is two cells long) and a repeat copy of it still ends inside the same bar.
    $line = $Grid.Left + $script:barWidth * $Bar + $script:halfBarWidth * $Half
    $length = $script:noteCells * $script:cellWidth
    $slot = [pscustomobject]@{
        PressX = $line + 5
        EndX = $line + $length
        MiddleX = $line + $length / 2
        RepeatButtonX = $line + $length + $script:repeatGap + $script:repeatSize / 2
        ContentY = $Grid.Top + $RowOffset + (Get-RollScrollRow) * $script:rowPixels
    }
    if (($slot.RepeatButtonX + $script:sideBarWidthMargin) -gt $Grid.Right) { throw "The grid is too narrow for bar $Bar of the walk ($($Grid.Right - $Grid.Left) px)." }
    $slot
}

function Get-SlotY($Slot) {
    # The slot's row on the screen now; a row scrolled out of the grid is an error of the walk, not a click somewhere else.
    $y = $Slot.ContentY - (Get-RollScrollRow) * $script:rowPixels
    $grid = Get-GridBox
    if ($y -lt ($grid.Top + 2) -or $y -gt ($grid.Bottom - 2)) { throw "The row of a walk note is scrolled out of the roll (y $y)." }
    $y
}

function Add-RollNote($Slot) {
    # A note with the Pencil (a drag to the right on an empty cell); the new note is selected. One undo step.
    Select-RollTool $script:pencilTool
    $y = Get-SlotY $Slot
    Invoke-PostedDrag -FromX $Slot.PressX -FromY $y -ToX $Slot.EndX -ToY $y
}

function Find-ComboByName([string]$Name) {
    # A drop-down list by its name (a label next to it can have the same text).
    $combo = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox)
    $found = @($script:MainWindow.FindAll($script:Scope::Descendants, $combo) | Where-Object { $_.Current.Name -eq $Name }) | Select-Object -First 1
    if (-not $found) { throw "There is no drop-down list called $Name." }
    $found
}

function Get-ComboSelection([System.Windows.Automation.AutomationElement]$Combo) {
    $selected = @($Combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection())
    if ($selected.Count -eq 0) { return '' }
    $selected[0].Current.Name
}

function Select-ComboChoice([System.Windows.Automation.AutomationElement]$Combo, [string]$Choice) {
    # Opens the list (its items exist only then), selects the item through UI Automation and closes the list again.
    Expand-Element -Element $Combo
    Start-Sleep -Milliseconds 400
    $item = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $wanted = @($Combo.FindAll($script:Scope::Descendants, $item) | Where-Object { $_.Current.Name -eq $Choice }) | Select-Object -First 1
    if (-not $wanted) { throw "The list has no item $Choice." }
    Select-Element -Element $wanted
    $Combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
}

function Select-RollNoteAt([double]$X, [double]$Y) {
    # The Select tool's click on a note selects it (no undo step).
    Select-RollTool $script:selectTool
    Invoke-PostedClick $X $Y
}

function Find-PopupLine([string]$Pattern, [int]$TimeoutSeconds = 10) {
    # A menu line (a wildcard pattern: a line's name may end in a number that depends on where the menu was opened) with the window that holds it.
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            if ($handle -eq $script:MainHandle) { continue }
            $root = $script:Automation::FromHandle($handle)
            $found = @($root.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) |
                Where-Object { $_.Current.Name -like $Pattern }) | Select-Object -First 1
            if ($found) { return [pscustomobject]@{ Element = $found; Handle = $handle } }
        }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    throw "Pop-up line not found: $Pattern"
}

function Test-ElementShown([System.Windows.Automation.AutomationElement]$Element) {
    try { return -not $Element.Current.IsOffscreen } catch { return $false }
}

function Select-PopupLine([string]$Pattern) {
    # Chooses a menu line as the mouse does: a posted click on it runs the line and closes the menu. (A line invoked through UI Automation leaves the
    # menu open, and an open menu takes the posted clicks of the later steps.) Only a menu that stays open after the click and an Esc is invoked through UI Automation.
    $line = Find-PopupLine $Pattern
    if ($line.Element.Current.IsOffscreen) {
        # A long menu runs past the screen's edge: a line there cannot be clicked. UI Automation runs it, and Esc closes the menu.
        Write-Output "menu line '$Pattern' is off the screen: invoked through UI Automation"
        Invoke-Element -Element $line.Element
        Start-Sleep -Milliseconds 800
        [EditorInput]::Key($line.Handle, $virtualKeyEscape, 600)
        return
    }
    $box = $line.Element.Current.BoundingRectangle
    $point = [EditorInput]::ToClient($line.Handle, [int]($box.Left + $box.Width / 2), [int]($box.Top + $box.Height / 2))
    [EditorInput]::Click($line.Handle, $point.X, $point.Y)
    # A line that changes the song repaints the roll first, so the menu may take a moment to go.
    $deadline = (Get-Date).AddSeconds(5)
    while ((Test-ElementShown $line.Element) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
    if (-not (Test-ElementShown $line.Element)) { return }
    [EditorInput]::Key($line.Handle, $virtualKeyEscape, 600)
    if (-not (Test-ElementShown $line.Element)) { return }
    # Not run again through UI Automation: the click may have run the line, and a second run would be a second edit.
    throw "The menu line '$Pattern' stays open after a posted click and Esc."
}

function Close-StalePopup {
    # An Esc to every pop-up window of the app that is still open (a menu from an earlier step), so a new menu is the only one.
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        [EditorInput]::Key($handle, $virtualKeyEscape, 300)
    }
}

function Get-PopupWindowHandle([string]$Name) {
    # The window of the pop-up that holds the named element (keys go to it, as to a window with the keyboard).
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        try {
            Find-Element -Name $Name -Root ($script:Automation::FromHandle($handle)) -TimeoutSeconds 0 | Out-Null
            return $handle
        } catch { Write-Verbose 'not in this pop-up' }
    }
    throw "No pop-up window holds $Name."
}

function Test-PopupOpen([string]$Name) {
    try { Find-PopupElement -Name $Name -TimeoutSeconds 1 | Out-Null; return $true } catch { return $false }
}

function Find-HelpSearchBox {
    # The search box itself: its hint text has the same name, so the element must be an edit box.
    $edit = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $found = @($script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, $edit) | Where-Object { $_.Current.Name -eq $script:helpSearchBox }) | Select-Object -First 1
        if ($found) { return $found }
    }
    throw "No edit box named $script:helpSearchBox."
}

function Open-RollHelp($Grid) {
    # The roll's help popup from the roll's empty-space menu; its search box has the keyboard on open.
    Select-RollTool $script:pencilTool
    Open-RollMenuAt ($Grid.Left + 200) ($Grid.Bottom - 30)
    Select-PopupLine $script:helpMenuLine
    Start-Sleep -Milliseconds 1000
    Find-PopupElement -Name $script:helpSearchBox -TimeoutSeconds 5 | Out-Null
}

function Close-RollHelp {
    # Esc to the search box's window; the main window's Esc closes a popup that lost its keyboard. True when the popup is gone.
    [EditorInput]::Key((Get-PopupWindowHandle $script:helpSearchBox), $script:virtualKeyEscape, 800)
    if (Test-PopupOpen $script:helpSearchBox) {
        [EditorInput]::Key($script:MainHandle, $script:virtualKeyEscape, 800)
    }
    if (Test-PopupOpen $script:helpSearchBox) {
        # The help is a modal window (the Keyboard shortcuts window): a posted Esc may not reach its Cancel button here, so the Close button is invoked.
        Invoke-Element -Element (Find-PopupElement -Name $script:helpCloseButton -TimeoutSeconds 2)
        Start-Sleep -Milliseconds 800
    }
    -not (Test-PopupOpen $script:helpSearchBox)
}

function Get-ActiveRollTool {
    foreach ($tool in $script:rollTools) {
        if ((Get-ToggleState $tool) -eq 'On') { return $tool }
    }
    'none'
}

function Get-ElementText([System.Windows.Automation.AutomationElement]$Element) {
    # The text of a box or a combo box: its value, else the name of its selected item.
    $pattern = $null
    if ($Element.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$pattern)) { return $pattern.Current.Value }
    $selection = $Element.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
    if ($selection.Count -eq 0) { return '' }
    $selection[0].Current.Name
}

function Open-NoteMenu($Grid) {
    # The roll's note menu (the one with "Record while playing"; the empty-space menu has not): a right-click on a note. Where the notes are is not
    # known to UI Automation, so points over the grid are tried until the menu that opens has the note menu's first line, Delete.
    foreach ($rowOffset in 120, 240, 60, 300) {
        foreach ($columnOffset in 62, 102, 142, 182, 222, 262, 302, 342, 382, 422, 462, 502, 542, 582, 622, 662, 702, 742, 782, 822, 862) {
            Open-RollMenuAt ($Grid.Left + $columnOffset) ($Grid.Top + $rowOffset)
            try {
                Find-PopupLine 'Delete' -TimeoutSeconds 1 | Out-Null
                return
            } catch { Write-Verbose 'not the note menu' }
        }
    }
    throw 'No right-click over the grid opened the note menu (no note found).'
}

function Get-EditorMessage([string]$Like = '*') {
    # The Editor's message line: the first text whose name matches $Like (the status bar's undo count is not one); "" while no message is shown
    # (the notice is collapsed, so it is not in the tree).
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    foreach ($element in $script:MainWindow.FindAll($script:Scope::Descendants, $text)) {
        $name = $element.Current.Name
        if ($name -and $name -notmatch '^\d+ undo steps?$' -and $name -like $Like) { return $name }
    }
    ''
}

function Get-ScrollValue([string]$Name) {
    (Find-Element -Name $Name).GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value
}

function Invoke-SidewaysSwipe($Grid) {
    # Three notches of the sideways wheel over the middle of the grid; right (positive) unless the roll is nearer its end than its start, so there is
    # room to scroll. The mouse is moved there first: the roll acts on the wheel only while the mouse is over it.
    $before = Get-ScrollValue $script:scrollSidewaysName
    $range = (Find-Element -Name $script:scrollSidewaysName).GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current
    $delta = if (($range.Maximum - $before) -ge ($before - $range.Minimum)) { 120 } else { -120 }
    $overX = [int](($Grid.Left + $Grid.Right) / 2)
    $overY = [int](($Grid.Top + $Grid.Bottom) / 2)
    $over = ConvertTo-ClientPoint $overX $overY
    [EditorInput]::Move($script:MainHandle, $over.X, $over.Y)
    Start-Sleep -Milliseconds 300
    foreach ($notch in 1..3) { [RollWalkInput]::SidewaysWheel($script:MainHandle, $overX, $overY, $delta) }
    Start-Sleep -Milliseconds 800
    [pscustomobject]@{ Before = $before; After = (Get-ScrollValue $script:scrollSidewaysName); Delta = $delta }
}

function Open-RollMenuAt([double]$X, [double]$Y) {
    # The roll's right-click menu (the ruler's too: the ruler is the top of the grid picture).
    Close-StalePopup
    $point = ConvertTo-ClientPoint $X $Y
    [RollWalkInput]::RightClick($script:MainHandle, $point.X, $point.Y)
    Start-Sleep -Milliseconds 1000
}

$script:Results = [System.Collections.Generic.List[object]]::new()
$script:StepNumber = 0

function Invoke-WalkStep {
    # Runs one step; ExpectedUndoChange checks the undo count (null: not checked). A thrown error fails the step, the walk goes on.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][scriptblock]$Action, [Nullable[int]]$ExpectedUndoChange)
    $script:StepNumber++
    $frameName = '{0:D2}-{1}' -f $script:StepNumber, $Name
    $outcome = 'pass'
    $detail = ''
    try {
        $before = Get-UndoStepCount
        & $Action
        Start-Sleep -Milliseconds 500
        $after = Get-UndoStepCount
        $detail = "undo $before -> $after"
        if ($null -ne $ExpectedUndoChange -and ($after - $before) -ne $ExpectedUndoChange) {
            $outcome = 'fail'
            $detail += " (expected a change of $ExpectedUndoChange)"
        }
    } catch {
        # A step that cannot be tested here (not the app's fault) says so with a message that starts with "NOT TESTABLE": it is neither a pass nor a fail.
        $outcome = if ($_.Exception.Message -like 'NOT TESTABLE*') { 'not testable' } else { 'fail' }
        $detail = "$($_.Exception.Message) [at line $($_.InvocationInfo.ScriptLineNumber)]"
    }
    try { Save-Frame -Name $frameName -SettleMilliseconds 300 | Out-Null } catch { $detail += " | no frame: $($_.Exception.Message)" }
    $script:Results.Add([pscustomobject]@{ Step = $frameName; Outcome = $outcome; Detail = $detail })
    Write-Output "$outcome $frameName $detail"
}

$template = Join-Path $Media 'settings-template-roll-walk.json'
$settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false; MusicView = 'Roll'; RollTipShown = $true; RollLaneShown = $true }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $template -Encoding utf8NoBOM

$problemsBefore = Get-ProblemReportCount
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $template -Scene {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    # The walk edits the song and ends with the app stopped (its close question is not answered), so the next walk finds a kept copy of those edits
    # and the app asks whether to restore it: Open-DemoSong discards it (Clear-RecoveryQuestion), so the walk starts from the song as it is on disk.
    Open-DemoSong -File $SongFile
    Start-Sleep -Milliseconds 1500
    $grid = Get-GridBox
    # The top rows are above the song's notes (the roll centres on them), so a click there lands on an empty cell.
    $emptyX = $grid.Left + 100
    $emptyY = $grid.Top + 8

    Invoke-WalkStep -Name 'opened' -Action { } -ExpectedUndoChange 0
    Invoke-WalkStep -Name 'pencil-draw' -ExpectedUndoChange 1 -Action {
        Select-RollTool $pencilTool
        Invoke-PostedClick $emptyX $emptyY
    }
    # The new note is selected: the arrow moves it up a semitone, Delete removes it.
    Invoke-WalkStep -Name 'arrow-up' -ExpectedUndoChange 1 -Action { [EditorInput]::Key($script:MainHandle, $virtualKeyUp, 600) }
    Invoke-WalkStep -Name 'delete-key' -ExpectedUndoChange 1 -Action { [EditorInput]::Key($script:MainHandle, $virtualKeyDelete, 600) }
    $grid = Get-GridBox
    $secondX = $grid.Left + 250
    $secondY = $grid.Top + 30
    Invoke-WalkStep -Name 'pencil-draw-again' -ExpectedUndoChange 1 -Action { Invoke-PostedClick $secondX $secondY }
    Invoke-WalkStep -Name 'move-drag' -ExpectedUndoChange 1 -Action { Invoke-PostedDrag ($secondX + 4) $secondY ($secondX + 124) $secondY }
    Invoke-WalkStep -Name 'undo-from-edit-menu' -ExpectedUndoChange -1 -Action {
        Open-MenuTitle -Name 'Edit'
        Start-Sleep -Milliseconds 600
        Invoke-Element -Element (Find-PopupElement -Name 'Undo')
    }
    Invoke-WalkStep -Name 'box-select' -ExpectedUndoChange 0 -Action {
        Select-RollTool $selectTool
        Invoke-PostedDrag ($grid.Left + 20) ($grid.Top + 30) ($grid.Left + 400) ($grid.Bottom - 10)
    }
    Invoke-WalkStep -Name 'velocity-lane' -ExpectedUndoChange 1 -Action { Invoke-PostedDrag ($grid.Left + 5) ($grid.LaneMiddle - 20) ($grid.Left + 300) ($grid.LaneMiddle + 20) }
    # A chord high on the neck at a beat whose other strings are taken is refused with a message (frame), so the stamp goes in the song's middle rows.
    # The place is a fraction of the grid's box (the side bar and the track list narrow the grid), never an offset past its width.
    $stampX = $grid.Left + ($grid.Right - $grid.Left) * 0.6
    $stampY = $grid.Top + ($grid.Bottom - $grid.Top) * 0.6
    Invoke-WalkStep -Name 'stamp' -ExpectedUndoChange 1 -Action {
        Select-RollTool $stampTool
        Invoke-PostedClick $stampX $stampY
    }
    Invoke-WalkStep -Name 'erase' -ExpectedUndoChange 1 -Action {
        Select-RollTool $eraseTool
        Invoke-PostedDrag ($emptyX + 296) ($grid.Top + 2) ($emptyX + 306) ($grid.Bottom - 2)
    }
    # Stage 2 tools. They run before the drum track is chosen (Cut, Brush and Point refuse a drum staff). Each step has its own note, drawn first at its
    # own time (a note never shares a beat with another, which would make one chord, and never crosses a bar line) in rows that the song's notes leave free.
    # The roll scrolls up and down by itself after an edit, so each row is kept as a place of the content and turned into a screen row when it is used.
    $grid = Get-GridBox
    $cutSlot = Get-NoteSlot $grid -Bar 0 -Half 0 -RowOffset $upperRowOffset
    $pointSlot = Get-NoteSlot $grid -Bar 0 -Half 1 -RowOffset $lowerRowOffset
    $vibratoSlot = Get-NoteSlot $grid -Bar 2 -Half 0 -RowOffset $upperRowOffset
    $sideSlot = Get-NoteSlot $grid -Bar 2 -Half 1 -RowOffset $lowerRowOffset
    $repeatSlot = Get-NoteSlot $grid -Bar 3 -Half 0 -RowOffset $upperRowOffset
    $brushSlot = Get-NoteSlot $grid -Bar 1 -Half 1 -RowOffset $lowerRowOffset
    Invoke-WalkStep -Name 'tool-notes-draw' -ExpectedUndoChange 5 -Action {
        foreach ($slot in $cutSlot, $pointSlot, $vibratoSlot, $sideSlot, $repeatSlot) { Add-RollNote $slot }
    }
    Invoke-WalkStep -Name 'cut-tool' -ExpectedUndoChange 1 -Action {
        Select-RollTool $cutTool
        Invoke-PostedClick $cutSlot.MiddleX (Get-SlotY $cutSlot)
    }
    # The Brush paints the cells under the path as one gesture: here the four cells from the start of the slot's last half bar, in a free row.
    Invoke-WalkStep -Name 'brush-tool' -ExpectedUndoChange 1 -Action {
        Select-RollTool $brushTool
        $brushY = Get-SlotY $brushSlot
        Invoke-PostedDrag -FromX $brushSlot.PressX -FromY $brushY -ToX ($brushSlot.PressX + 4 * $cellWidth - 10) -ToY $brushY
    }
    # A double-click on a note adds a curve point (one step). An Alt+click cannot be posted (the key state is the real keyboard's), so a refusal
    # is accepted only when the Editor's message line shows it; no step and no message fails.
    Invoke-WalkStep -Name 'point-tool' -Action {
        Select-RollTool $pointTool
        $before = Get-UndoStepCount
        $point = ConvertTo-ClientPoint $pointSlot.MiddleX (Get-SlotY $pointSlot)
        [EditorInput]::DoubleClick($script:MainHandle, $point.X, $point.Y)
        Start-Sleep -Milliseconds 800
        $change = (Get-UndoStepCount) - $before
        if ($change -eq 1) { return }
        if ($change -ne 0) { throw "The Point tool's double-click changed the undo count by $change." }
        $message = Get-EditorMessage
        if (-not $message) { throw 'The Point tool added no point and showed no refusal.' }
        Write-Output "point-tool refused with: $message"
    }
    # The track's bend limit shows next to the tools while the Point tool is chosen and starts at 2 up, 1 down. With 12 up, a drag of the point that
    # the step above added, 6 rows up, bends the note 6 semitones (one undo step; the frame shows the curve reaching 6 rows above the note).
    Invoke-WalkStep -Name 'bend-limit' -ExpectedUndoChange 1 -Action {
        Select-RollTool $pointTool
        $up = Find-ComboByName 'Bend up'
        $shown = '{0}/{1}' -f (Get-ComboSelection $up), (Get-ComboSelection (Find-ComboByName 'Bend down'))
        if ($shown -ne '2/1') { throw "The bend limit starts at $shown (up/down), not 2/1." }
        Select-ComboChoice -Combo $up -Choice '12'
        if ((Get-ComboSelection $up) -ne '12') { throw 'Bend up did not take 12.' }
        $y = Get-SlotY $pointSlot
        Invoke-PostedDrag $pointSlot.MiddleX $y $pointSlot.MiddleX ($y - 6 * $rowPixels)
    }
    # L is the roll's key of the vibrato quick key: the selected note (the roll has the keyboard after the click on it) gets a vibrato.
    Invoke-WalkStep -Name 'vibrato-key' -ExpectedUndoChange 1 -Action {
        Select-RollNoteAt $vibratoSlot.MiddleX (Get-SlotY $vibratoSlot)
        [EditorInput]::Key($script:MainHandle, $virtualKeyL, 600)
    }
    # The repeat button sits right of the selection's box, 8 px from its edge and 18 px wide (RollSelectionExtras.RepeatButtonArea). The slot's note ends
    # on a grid line, so the click aims at the button's middle.
    Invoke-WalkStep -Name 'repeat-button' -ExpectedUndoChange 1 -Action {
        Select-RollNoteAt $repeatSlot.MiddleX (Get-SlotY $repeatSlot)
        Invoke-PostedClick $repeatSlot.RepeatButtonX (Get-SlotY $repeatSlot)
    }
    # The side tool bar's Velocity button is a WPF button: UI Automation invokes it (it opens the tool's dialog; OK keeps the defaults, one undo step).
    Invoke-WalkStep -Name 'side-bar' -ExpectedUndoChange 1 -Action {
        Select-RollNoteAt $sideSlot.MiddleX (Get-SlotY $sideSlot)
        Invoke-Element -Element (Find-ButtonByName $sideBarButton)
        Start-Sleep -Milliseconds 1200
        Approve-Dialog -Answer 'OK'
        Start-Sleep -Milliseconds 800
    }
    Invoke-WalkStep -Name 'play-line' -ExpectedUndoChange 0 -Action {
        Invoke-Element -Element (Find-ButtonByName 'Play')
        Start-Sleep -Milliseconds 2500
        Save-Frame -Name 'playing' -SettleMilliseconds 0 | Out-Null
        Invoke-Element -Element (Find-ButtonByName 'Stop playing')
    }
    Invoke-WalkStep -Name 'drum-track' -ExpectedUndoChange 0 -Action {
        # The track's name button under the music (a check box of the track list has the same name).
        Invoke-Element -Element (Find-ButtonByName 'Drums')
        Start-Sleep -Milliseconds 1500
    }
    # Late in the walk: a menu item invoked through UI Automation leaves the menu's window on the hidden desktop (the score's menu, made
    # the same way, does it too), and it then takes the posted clicks. A real click on an item closes it.
    Invoke-WalkStep -Name 'right-click-menu' -ExpectedUndoChange 0 -Action {
        Select-RollTool $pencilTool
        $point = ConvertTo-ClientPoint ($grid.Left + 200) ($grid.Bottom - 30)
        [RollWalkInput]::RightClick($script:MainHandle, $point.X, $point.Y)
        Start-Sleep -Milliseconds 1000
        Save-Frame -Name 'menu-open' -SettleMilliseconds 300 -MenusOnly | Out-Null
        Select-PopupLine 'Zoom to fit'
        Start-Sleep -Milliseconds 800
    }
    # F3 switches the music area between the roll and the score: the roll leaves the UI Automation tree, and a second F3 brings it back (the steps
    # after this one need the roll).
    Invoke-WalkStep -Name 'view-key-f3' -ExpectedUndoChange 0 -Action {
        Invoke-PostedClick ($grid.Left + 200) ($grid.Top - 12)
        [EditorInput]::Key($script:MainHandle, $virtualKeyF3, 1200)
        if (-not (Wait-ElementPresence $scrollSidewaysName -Present $false)) { throw 'F3 did not switch the roll away.' }
        Save-Frame -Name 'score-view' -SettleMilliseconds 300 | Out-Null
        [EditorInput]::Key($script:MainHandle, $virtualKeyF3, 1200)
        if (-not (Wait-ElementPresence $scrollSidewaysName -Present $true)) { throw 'The second F3 did not bring the roll back.' }
    }
    # The menu steps come last: an invoked menu line leaves its window on the hidden desktop (see above), and posted clicks must not meet it.
    # The ruler is 52 px tall at the top of the grid picture; its menu has a line that puts a bar in before the bar under the mouse.
    Invoke-WalkStep -Name 'ruler-insert-bars' -ExpectedUndoChange 1 -Action {
        Open-RollMenuAt ($grid.Left + 200) ($grid.Top - $rulerHeight / 2)
        Save-Frame -Name 'ruler-menu-open' -SettleMilliseconds 300 -MenusOnly | Out-Null
        Select-PopupLine "$rulerInsertBarLine*"
        Start-Sleep -Milliseconds 1000
        Approve-Dialog -Answer 'OK'
        Start-Sleep -Milliseconds 600
    }
    Invoke-WalkStep -Name 'help-popup' -ExpectedUndoChange 0 -Action {
        Open-RollHelp $grid
        Save-Frame -Name 'help-open' -SettleMilliseconds 300 -MenusOnly | Out-Null
        if (-not (Close-RollHelp)) { throw 'The roll help stays open after Esc.' }
    }
    # The track list beside the roll: one eye button and one name button per track; the walk needs at least one track name.
    Invoke-WalkStep -Name 'track-list' -ExpectedUndoChange 0 -Action {
        $list = Find-Element -Name $trackListName -TimeoutSeconds 5
        $button = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
        $names = @($list.FindAll($script:Scope::Descendants, $button) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -and $_ -notlike $eyeButtonName })
        if ($names.Count -lt 1) { throw 'The track list shows no track name.' }
        Write-Output "track-list: $($names -join ', ')"
    }
    # Keys typed in the help popup's search box must type, not run the roll's shortcuts (C is the Cut tool, P the Point tool). A key press posted alone
    # may not make a character (a real keyboard's translation does): then the characters are posted as WM_CHAR after the key presses, and the step says so.
    Invoke-WalkStep -Name 'help-typing' -ExpectedUndoChange 0 -Action {
        # The help window is modal: while it is open the main window's buttons answer no pattern, so the tool and undo count are read before and after it.
        Select-RollTool $pencilTool
        $toolBefore = Get-ActiveRollTool
        $undoBefore = Get-UndoStepCount
        Open-RollHelp $grid
        $searchBox = Find-HelpSearchBox
        $searchHandle = Get-PopupWindowHandle $helpSearchBox
        foreach ($letter in 'c', 'p') { [EditorInput]::Key($searchHandle, [int][char]$letter.ToUpper(), 300) }
        $typed = Get-ElementText $searchBox
        if ($typed -notlike '*cp*') {
            foreach ($letter in 'c', 'p') { [RollWalkInput]::Char($searchHandle, [char]$letter) }
            Write-Output "help-typing: the posted key presses typed '$typed'; the characters were posted as WM_CHAR too"
        }
        [EditorInput]::Key($searchHandle, $virtualKeyDelete, 400)
        $typed = Get-ElementText $searchBox
        Save-Frame -Name 'help-typed' -SettleMilliseconds 300 -MenusOnly | Out-Null
        Write-Output "help-typing: search box text '$typed'"
        if (-not (Close-RollHelp)) { throw 'The roll help stays open after Esc.' }
        $toolAfter = Get-ActiveRollTool
        $undoAfter = Get-UndoStepCount
        if ($toolAfter -ne $toolBefore) { throw "Typing in the help search box changed the tool: $toolBefore -> $toolAfter." }
        if ($undoAfter -ne $undoBefore) { throw "Typing in the help search box changed the song: undo $undoBefore -> $undoAfter." }
        if ($typed -notlike '*cp*') { throw "NOT TESTABLE: posted keys and characters did not reach the search box (text '$typed'), and no shortcut ran." }
        Write-Output "help-typing: tool $toolAfter, undo $undoAfter"
    }
    # A sideways wheel over the roll scrolls it in time, also with the Stamp tool (it once changed the chord's inversion). The Stamp is greyed out on the
    # drum track, so the guitar track is chosen first. The mouse is moved over the grid first: the roll acts on the wheel only while the mouse is over it.
    Invoke-WalkStep -Name 'sideways-swipe' -ExpectedUndoChange 0 -Action {
        # A help-typing step that failed leaves its popup open: it is closed so it cannot take this step's posted input.
        if (Test-PopupOpen $helpSearchBox) { Close-RollHelp | Out-Null }
        Invoke-Element -Element (Find-ButtonByName 'Lead Guitar')
        Start-Sleep -Milliseconds 1500
        # The roll shows the whole song since step 21 (Zoom to fit), where there is nothing to scroll: a few notes are selected and the roll
        # is fitted to them, which zooms in (the view's own menu line; Ctrl+wheel needs the real keyboard's key state).
        Select-RollTool $selectTool
        Invoke-PostedDrag ($grid.Left + 20) ($grid.Top + 40) ($grid.Left + 80) ($grid.Top + 160)
        Open-RollMenuAt ($grid.Left + 50) ($grid.Top + 100)
        Select-PopupLine 'Zoom to fit'
        Start-Sleep -Milliseconds 800
        $scrollRange = (Find-Element -Name $scrollSidewaysName).GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current
        if ($scrollRange.Maximum -le $scrollRange.Minimum) { throw 'The walk could not zoom the roll in: there is nothing to scroll sideways.' }
        # A control first, with the Select tool (no wheel rule of its own): if the posted wheel does not scroll the roll then, the walk cannot deliver it.
        $control = Invoke-SidewaysSwipe $grid
        Write-Output "sideways-swipe control (Select tool): 3 notches of $($control.Delta), scroll $($control.Before) -> $($control.After)"
        if ($control.After -eq $control.Before) {
            # Tell a wheel the walk cannot deliver from a sideways wheel the app ignores: the ordinary wheel goes the same way (the mouse must be over the roll).
            $upDownBefore = Get-ScrollValue 'Scroll the piano roll up and down'
            foreach ($notch in 1..3) { [RollWalkInput]::Wheel($script:MainHandle, [int](($grid.Left + $grid.Right) / 2), [int](($grid.Top + $grid.Bottom) / 2), 120) }
            Start-Sleep -Milliseconds 800
            $upDownAfter = Get-ScrollValue 'Scroll the piano roll up and down'
            Write-Output "sideways-swipe: the ordinary wheel (3 notches) moved the up-down scroll $upDownBefore -> $upDownAfter"
            if ($upDownAfter -eq $upDownBefore) { throw "NOT TESTABLE: no posted wheel (sideways or ordinary) scrolls the roll here (sideways value $($control.Before))." }
            throw "The sideways wheel (WM_MOUSEHWHEEL, 3 x 120 over the grid) did not scroll the roll with the Select tool (value $($control.Before)), but the ordinary wheel did."
        }
        Select-RollTool $stampTool
        $inversionBox = Find-Element -Name $stampInversionName -TimeoutSeconds 5
        $inversionBefore = Get-ElementText $inversionBox
        $swipe = Invoke-SidewaysSwipe $grid
        $inversionAfter = Get-ElementText $inversionBox
        Write-Output "sideways-swipe (Stamp tool): 3 notches of $($swipe.Delta), scroll $($swipe.Before) -> $($swipe.After), inversion '$inversionBefore' -> '$inversionAfter'"
        if ($inversionAfter -ne $inversionBefore) { throw "The sideways wheel changed the chord inversion: '$inversionBefore' -> '$inversionAfter'." }
        if ($swipe.After -eq $swipe.Before) { throw "The sideways wheel did not scroll the roll with the Stamp tool (value $($swipe.Before)); with the Select tool it did." }
    }
    # Stage 3 (MIDI keyboard input and recording). No keyboard is connected to this PC and the hidden desktop has none, so these steps check the no-device
    # state: what Settings says, and that Record refuses in plain words and changes nothing.
    Invoke-WalkStep -Name 'midi-settings' -ExpectedUndoChange 0 -Action {
        # Open-SettingsPage would take the Editor's own "Split" list item for an open Settings page, so the page is opened here.
        Invoke-Element -Element (Find-Element -AutomationId 'SettingsButton')
        Start-Sleep -Milliseconds 1000
        $listItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
        $page = $script:MainWindow.FindAll($script:Scope::Descendants, $listItem) | Where-Object { $_.Current.Name -eq $midiPageName } | Select-Object -First 1
        if (-not $page) { throw "No settings page named $midiPageName." }
        Select-Element -Element $page
        Start-Sleep -Milliseconds 800
        $names = @($script:MainWindow.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name })
        # A row's title may come with its description in one name, so the titles are matched by their start.
        $missing = @(@($midiOffsetTitle, $midiTidyTitle) | Where-Object { $title = $_; -not @($names | Where-Object { $_ -like "*$title*" }) })
        if ($names -notcontains $midiOffsetSlider) { $missing += $midiOffsetSlider }
        $check = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)
        $keyboards = Find-Element -Name 'MIDI keyboards' -TimeoutSeconds 5
        $switches = @($keyboards.FindAll($script:Scope::Descendants, $check))
        $keyboardTexts = @($names | Where-Object { $_ -like '*ready to play*' -or $_ -like 'On,*' -or $_ -like 'Off*' } | Where-Object { $_ -notlike 'Off *' -or $_ -like 'Off,*' })
        Save-Frame -Name 'midi-settings-open' -SettleMilliseconds 300 | Out-Null
        # With a keyboard listed, the empty state's sentence is not on the page. The keyboard is then switched off for the walk (the runner restores the
        # settings afterwards), so that Record meets the state "no keyboard is on".
        foreach ($switch in $switches) { Switch-ElementToggle -Element $switch -On $false }
        Start-Sleep -Milliseconds 600
        Close-SettingsPage
        if ($missing.Count -gt 0) { throw "MIDI input settings lack: $($missing -join '; ')." }
        if ($switches.Count -gt 0) {
            throw "NOT TESTABLE: this PC lists $($switches.Count) MIDI input device(s) ($($keyboardTexts -join ' | ')), so the no-device sentence '$midiNoDeviceSentence' is not on the page. 'Timing offset' (slider) and 'Tidy takes' exist. The device was switched off for the walk."
        }
        if ($names -notcontains $midiNoDeviceSentence) { throw "The page shows no keyboard and not the sentence '$midiNoDeviceSentence'." }
        Write-Output "midi-settings: shows '$midiNoDeviceSentence', 'Timing offset' (slider) and 'Tidy takes'"
    }
    # Record with no keyboard on: the Editor's message line says so, the take does not start (no record dot, the button stays Record), nothing is written.
    Invoke-WalkStep -Name 'record-no-device' -ExpectedUndoChange 0 -Action {
        if (Test-ElementPresent $recordingDotName) { throw 'The record dot is lit before Record was pressed.' }
        $problems = [System.Collections.Generic.List[string]]::new()
        Invoke-Element -Element (Find-ButtonByName $recordButtonName)
        Start-Sleep -Milliseconds 1000
        $message = Get-EditorMessage "$recordRefusalStart*"
        Write-Output "record-no-device: message '$message'"
        if ($message -notlike "$recordRefusalStart*") { $problems.Add("Record showed no plain refusal (message '$message').") }
        if (Test-ElementPresent $recordingDotName) { $problems.Add('The record dot is lit: a take started with no keyboard.') }
        try { $null = Find-ButtonByName $recordButtonName } catch { $problems.Add('The button is no longer named Record (it reads Stop while a take runs).') }
        # The light is an ellipse in the roll's status row; it is looked up by the name and help text the app gives it.
        try {
            $light = Find-Element -Name $midiLightName -TimeoutSeconds 3
            Write-Output "record-no-device: input light help '$($light.Current.HelpText)'"
            if ($light.Current.HelpText -notlike '*no keyboard*') { $problems.Add("The input light does not say that no keyboard is on (help text '$($light.Current.HelpText)').") }
        } catch {
            $problems.Add("The input light '$midiLightName' is not in the UI Automation tree (an Ellipse has no automation element; its dot is in the frame).")
        }
        if ($problems.Count -gt 0) { throw ($problems -join ' ') }
    }
    # The roll's menu line for the same tool: it is run, and must give the same refusal. The message line may still show step 29's sentence, so the
    # step also says whether it was there before.
    Invoke-WalkStep -Name 'record-menu' -ExpectedUndoChange 0 -Action {
        $before = Get-EditorMessage "$recordRefusalStart*"
        Open-NoteMenu $grid
        Save-Frame -Name 'record-menu-open' -SettleMilliseconds 300 -MenusOnly | Out-Null
        # The line is in a submenu: UI Automation opens it, then the line is clicked as the mouse does.
        try { $group = Find-PopupLine $recordMenuGroup -TimeoutSeconds 3 } catch {
            $seen = foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
                if ($handle -ne $script:MainHandle) { ($script:Automation::FromHandle($handle)).FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } }
            }
            throw "$($_.Exception.Message); pop-up names: $(@($seen | Where-Object { $_ }) -join ' | ')"
        }
        # A posted click on the submenu's title opens it (an expand through UI Automation would leave its window open on the hidden desktop).
        $groupBox = $group.Element.Current.BoundingRectangle
        $groupPoint = [EditorInput]::ToClient($group.Handle, [int]($groupBox.Left + $groupBox.Width / 2), [int]($groupBox.Top + $groupBox.Height / 2))
        [EditorInput]::Click($group.Handle, $groupPoint.X, $groupPoint.Y)
        Start-Sleep -Milliseconds 600
        Select-PopupLine $recordMenuLine
        Start-Sleep -Milliseconds 1000
        $after = Get-EditorMessage "$recordRefusalStart*"
        Write-Output "record-menu: ran '$recordMenuLine'; message before '$before', after '$after'"
        if ($after -notlike "$recordRefusalStart*") { throw "The menu line showed no plain refusal (message '$after')." }
        if (Test-ElementPresent $recordingDotName) { throw 'The record dot is lit: the menu line started a take with no keyboard.' }
        if ($before -like "$recordRefusalStart*") { Write-Output 'record-menu: the refusal was already on the message line from the Record button, so the line itself is shown to leave nothing started and nothing written, not to have produced the sentence.' }
    }
}

$newProblems = (Get-ProblemReportCount) - $problemsBefore
$script:Results.Add([pscustomobject]@{ Step = 'problem-reports'; Outcome = $(if ($newProblems -eq 0) { 'pass' } else { 'fail' }); Detail = "$newProblems new" })
$script:Results | ConvertTo-Json -Compress -Depth 3

#Requires -Version 7
# Release smoke test of the built Full app (and, with -Demo, of the Demo) on the hidden desktop, made for 2.1.0: the
# Editor opens a generated song, the Tools menu exists, EVERY menu-bar menu opens and the app lives on (the class of
# crash of 2.0.1, a ContextMenu Separator), one dialog tool (Transpose…) changes the notes and Edit > Undo
# restores them, one no-dialog tool (Invert Selection) runs, the Fretboard and Percussion panes toggle from the View
# menu, and a saved song reads back. Only UI Automation Invoke and posted messages; no SendInput, no real cursor.
# The first failing check stops the run (exit 1). The song is a temp copy of the first demo song.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-release-smoke.ps1 -ScriptArguments "-ExePath '<exe>' [-Demo]"
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [switch]$Demo,
    # Reruns only: the nine one-menu app starts already passed on this build.
    [switch]$SkipMenus
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$frames = Join-Path $Media 'frames/release-smoke'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
$root = Join-Path $Media 'smoke-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$song = Join-Path $root 'Guitar Tabs/Smoke.gp'
Copy-Item -LiteralPath (Join-Path $Media 'songs/Guitar Tabs/Test Track 01.gp') -Destination $song
$logFolder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/logs'
$quietTemplate = Join-Path $Media 'settings-template-editor.json'
$settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM
$virtualKeyEscape = 0x1B
$menuNames = @('File', 'Edit', 'Note', 'Bar', 'Track', 'View', 'Play', 'Check', 'Tools')

function Report {
    # One line per check; the first failure ends the run at once (it is a bug to look at, not to step over).
    param([string]$Label, [bool]$Passed, [string]$Seen = '')
    Write-Output ('{0}: {1}{2}' -f $Label, $(if ($Passed) { 'PASS' } else { 'FAIL' }), $(if ($Seen) { " ($Seen)" } else { '' }))
    if (-not $Passed) { throw "First failing check: $Label" }
}

function Get-ProblemLogCount {
    if (-not (Test-Path -LiteralPath $logFolder)) { return 0 }
    return @(Get-ChildItem -LiteralPath $logFolder -Filter 'problem-*.txt').Count
}

function Get-StatusLine {
    # 2.9.0: the status line pieces are the Text elements on the row of the Active voice button.
    $row = (Find-Element -Name 'Active voice').Current.BoundingRectangle
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $pieces = @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object {
        $box = $_.Current.BoundingRectangle
        -not $box.IsEmpty -and $box.Width -gt 2 -and $_.Current.Name -and [Math]::Abs(($box.Top + $box.Height / 2) - ($row.Top + $row.Height / 2)) -lt 14
    } | Sort-Object { $_.Current.BoundingRectangle.Left } | ForEach-Object { $_.Current.Name })
    return $pieces -join ' | '
}

function Open-EditorSong {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File 'Smoke.gp'
    Select-FirstNote
}

function Get-NoteAtCursor {
    # "string/fret" of the note under the cursor, read from the Details panel ('' when the cursor is on no note).
    $fields = foreach ($name in 'String', 'Fret') {
        # The label shares the name; the box is the one that holds a value.
        $named = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $name)
        $box = @($script:MainWindow.FindAll($script:Scope::Descendants, $named) | Where-Object { $_.GetSupportedPatterns().ProgrammaticName -contains 'ValuePatternIdentifiers.Pattern' }) | Select-Object -First 1
        if (-not $box) { throw "No box named $name in the Details panel." }
        $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    }
    return ($fields -join '/')
}

function Move-CursorToNote {
    # Posted Right keys until the Details panel shows a fret (the first beats of a song can be rests).
    Switch-ElementToggle -Element (Find-Element -Name 'Side panel') -On $true
    Start-Sleep -Milliseconds 800
    foreach ($step in 1..12) {
        if ((Get-NoteAtCursor) -notmatch '^/?$') { return }
        [EditorInput]::Key($script:MainHandle, 0x27, 500)
    }
    throw 'No note found in the first 12 beats.'
}

function Get-MenuWindow {
    # The pop-up windows of the app that hold menu lines.
    $found = @()
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) { $found += $handle }
    }
    return $found
}

function Test-AppAlive {
    # The process runs, answers messages and the window still answers UI Automation.
    $script:AppProcess.Refresh()
    if ($script:AppProcess.HasExited) { return $false }
    if (-not $script:AppProcess.Responding) { return $false }
    return [bool]$script:MainWindow.Current.Name
}

function Open-MenuBarMenu {
    # Opens a menu-bar menu with UIA Expand and returns its window and the names of its lines ('-' for a divider).
    param([string]$Name)
    Open-MenuTitle -Name $Name
    $deadline = (Get-Date).AddSeconds(8)
    do {
        Start-Sleep -Milliseconds 300
        $handles = @(Get-MenuWindow)
    } while ($handles.Count -eq 0 -and (Get-Date) -lt $deadline -and -not $script:AppProcess.HasExited)
    if ($handles.Count -eq 0) { return $null }
    # A menu closed by choosing one of its lines can stay in the list: take the window whose first line is this menu's.
    $firstLine = @{ File = 'Open song'; Edit = 'Undo'; Note = 'Rest'; Bar = 'Select bar'; Track = 'Previous track'; View = 'Zoom in'; Play = 'Play or pause'; Check = 'Next unsure note'; Tools = 'Find a tool' }[$Name]
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    $handles = @($handles | Where-Object { $first = $script:Automation::FromHandle($_).FindFirst($script:Scope::Descendants, $menuItem); $first -and $first.Current.Name -like "$firstLine*" })
    if ($handles.Count -eq 0) { return $null }
    $script:MatchingPopups = $handles.Count
    $handles = @($handles | Select-Object -Last 1)
    $window = $script:Automation::FromHandle($handles[0])
    $lines = @($window.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem))))
    return @{ Handle = $handles[0]; Window = $window; Lines = $lines }
}

function Close-MenuBarMenu {
    # Tries, in turn: Escape posted to the pop-up, Escape posted to the main window, the menu button's collapse pattern,
    # a posted click on the title strip of the main window. Returns the way that worked ('' when none did).
    param([IntPtr]$Handle, [string]$Name)
    $ways = @(
        @{ Way = 'Escape to the pop-up'; Do = { [EditorInput]::Key($Handle, $virtualKeyEscape, 600) } },
        @{ Way = 'Escape to the main window'; Do = { [EditorInput]::Key($script:MainHandle, $virtualKeyEscape, 600) } },
        @{ Way = 'collapse pattern'; Do = { (Find-Element -Name "$Name menu").GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); Start-Sleep -Milliseconds 600 } },
        @{ Way = 'posted click away'; Do = { [EditorInput]::Click($script:MainHandle, 900, 60); Start-Sleep -Milliseconds 800 } }
    )
    foreach ($way in $ways) {
        try { & $way.Do } catch { Write-Output "  close way '$($way.Way)' failed: $($_.Exception.Message)" }
        if (@(Get-MenuWindow).Count -eq 0) { $script:ClosedBy = $way.Way; return }
    }
    $script:ClosedBy = ''
}

function Invoke-MenuLine {
    # Opens a menu and invokes the line with that name (the line closes the menu).
    # -Group: since 2.2 the tools sit in one submenu per group; the group opens first and its lines are searched too.
    param([string]$Menu, [string]$Line, [switch]$ExpectOff, [string]$Group = '')
    $opened = Open-MenuBarMenu -Name $Menu
    if (-not $opened) { throw "The $Menu menu did not open." }
    if ($Group) {
        $groupLine = $opened.Lines | Where-Object { $_.Current.Name -eq $Group } | Select-Object -First 1
        if (-not $groupLine) { throw "No group '$Group' in the $Menu menu." }
        $groupLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 900
        $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
        $opened.Lines = @(foreach ($handle in Get-MenuWindow) { $script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, $menuItem) })
    }
    $target = $opened.Lines | Where-Object { $_.Current.Name -like "$Line*" -and [bool]$_.GetCurrentPropertyValue($script:Automation::IsInvokePatternAvailableProperty) } | Select-Object -First 1
    Write-Information "$Menu menu: $script:MatchingPopups matching pop-up window(s)" -InformationAction Continue
    if (-not $target) { throw "No line '$Line' in the $Menu menu (lines: $(($opened.Lines | ForEach-Object { $_.Current.Name }) -join ', '))." }
    if ($ExpectOff) {
        Report "Demo: File > $Line is off" (-not $target.Current.IsEnabled)
        return
    }
    # The lines are switched on or off when the menu opens: give that a moment.
    $deadline = (Get-Date).AddSeconds(4)
    while (-not $target.Current.IsEnabled -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    if (-not $target.Current.IsEnabled) { throw "The line '$Line' in the $Menu menu is off (lines: $(($opened.Lines | ForEach-Object { $_.Current.Name + '=' + $_.Current.IsEnabled }) -join ', '); status: $(Get-StatusLine); toolbar buttons named Undo: $(@($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Undo'))) | ForEach-Object { $_.Current.ControlType.ProgrammaticName + '=' + $_.Current.IsEnabled }) -join ', '))." }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 800
}

function Get-ToolDialog {
    # The question or tool window of the app (a titled window that is not the main window).
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $window = $script:Automation::FromHandle($handle)
        if ($window.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and $window.Current.Name) { return $window }
    }
    return $null
}

function Wait-ToolDialog {
    $deadline = (Get-Date).AddSeconds(8)
    do { $dialog = Get-ToolDialog; if ($dialog) { return $dialog }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $deadline)
    return $null
}

$script:EditionFull = -not $Demo
$script:LogsAtStart = Get-ProblemLogCount
if (-not $Demo -and -not $SkipMenus) {
    # Every menu-bar menu (File ... Check, Tools) in a fresh app start of its own: a menu cannot be closed by UIA or posted
    # messages, so closing the window closes it. After it opens the process must live and the window answer.
    foreach ($name in $menuNames) {
        Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
            Open-EditorSong
            $opened = Open-MenuBarMenu -Name $name
            if (-not $opened) { Report "$name menu opens" $false 'no pop-up window appeared' }
            $names = @($opened.Lines | ForEach-Object { $_.Current.Name })
            Start-Sleep -Milliseconds 1500
            $alive = Test-AppAlive
            Save-Frame -Name "menu-$name" -SettleMilliseconds 300 -MenusOnly | Out-Null
            Report "$name menu opens, app alive, window responds" ($alive -and $names.Count -gt 0) "$($names.Count) lines: $($names -join ' / ')"
            if ($name -eq 'Tools') {
                Report 'Tools menu holds Find a tool and the tool groups' (($names -contains 'Find a tool...') -and ($names -contains 'Pitch') -and ($names -contains 'Selection') -and $names.Count -ge 10) "$($names.Count) lines"
            }
        }
    }
    Report 'no new problem log after all menus' ((Get-ProblemLogCount) -eq $script:LogsAtStart)
}
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    $title = $script:MainWindow.Current.Name
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Write-Output "process id $($script:AppProcess.Id)"
    if ($Demo) { Report "Demo starts, window '$title'" ($title -like '*Demo*') } else { Report "Full starts, window '$title'" ($title -notlike '*Demo*') }
    Open-EditorSong
    $status = Get-StatusLine
    Report 'Editor opens the generated song' ($status -like '*Bar 1, beat 1*') $status

    $logsBefore = Get-ProblemLogCount
    Report 'no problem log after the start and the song' ($logsBefore -eq $script:LogsAtStart)

    # (d) a dialog tool: select the bar, Transpose… (OK), the notes change, Edit > Undo restores them.
    Move-CursorToNote
    # Bar > Select bar (not Edit): a menu that UIA closes by a line stays open for WPF, so the Edit menu must be opened for the first time at Undo.
    Invoke-MenuLine -Menu 'Bar' -Line 'Select bar'
    $before = Get-StatusLine
    $noteBefore = Get-NoteAtCursor
    Write-Output "note at the cursor before: $noteBefore"
    Invoke-MenuLine -Menu 'Tools' -Line 'Transpose…' -Group 'Pitch'
    $dialog = Wait-ToolDialog
    if (-not $dialog) { Report 'Transpose… opens its dialog' $false }
    $fieldNames = @($dialog.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ })
    Write-Output "dialog '$($dialog.Current.Name)': $($fieldNames -join ' / ')"
    Save-Frame -Name 'tool-dialog' -SettleMilliseconds 300 | Out-Null
    $ok = $dialog.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'OK')))
    if (-not $ok) { Report 'The tool dialog has an OK button' $false }
    Invoke-Element -Element $ok
    Start-Sleep -Milliseconds 1500
    $after = Get-StatusLine
    $noteAfter = Get-NoteAtCursor
    Report 'Transpose… (OK) changed the notes and made one undo step' (($noteAfter -ne $noteBefore) -and ($after -like '*1 undo step*')) "note string/fret before $noteBefore, after $noteAfter; status: $after"
    Invoke-MenuLine -Menu 'Edit' -Line 'Undo'
    Start-Sleep -Milliseconds 1200
    $undone = Get-StatusLine
    $noteUndone = Get-NoteAtCursor
    Report 'Edit > Undo restored the notes' (($undone -notlike '*1 undo step*') -and ($noteUndone -eq $noteBefore)) "note after undo $noteUndone (before $noteBefore); status: $undone"

    # (e) a no-dialog tool.
    Invoke-MenuLine -Menu 'Tools' -Line 'Invert Selection' -Group 'Selection'
    Start-Sleep -Milliseconds 800
    Report 'Invert Selection ran and the app is alive' (Test-AppAlive) (Get-StatusLine)

    # (f) the Fretboard and Percussion panes, on and off from the View menu.
    foreach ($pane in 'Fretboard', 'Percussion') {
        $toggle = Find-Element -Name "$pane pane"
        $pattern = $toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        $start = "$($pattern.Current.ToggleState)"
        Invoke-MenuLine -Menu 'View' -Line $pane
        $on = "$($pattern.Current.ToggleState)"
        Start-Sleep -Milliseconds 800
        $shown = $true
        try { Find-Element -Name $pane -TimeoutSeconds 3 | Out-Null } catch { $shown = $false }
        Save-Frame -Name "pane-$pane" -SettleMilliseconds 300 | Out-Null
        Invoke-MenuLine -Menu 'View' -Line $pane
        $off = "$($pattern.Current.ToggleState)"
        Report "$pane pane toggles on and off from the View menu, app alive" (($start -ne $on) -and ($off -eq $start) -and (Test-AppAlive)) "start $start, after 1st $on, after 2nd $off, pane element found: $shown"
    }

    # (g) save: type fret 5, Save, then a second start reads it back. In the Demo, Save stays off.
    if ($Demo) {
        $saveButton = Find-Element -Name 'Save'
        Report 'Demo: Save stays off (limited as before)' (-not $saveButton.Current.IsEnabled) "Save enabled: $($saveButton.Current.IsEnabled)"
        Invoke-MenuLine -Menu 'File' -Line 'Save' -ExpectOff
        return
    }
    $beforeSave = (Get-Item -LiteralPath $song).LastWriteTimeUtc
    Select-FirstNote
    [EditorInput]::Key($script:MainHandle, 0x35, 1200)
    $typed = Get-StatusLine
    Report 'Typed fret 5 shows in the status line' ($typed -like '*fret 5*') $typed
    Invoke-Element -Element (Find-Element -Name 'Save')
    Start-Sleep -Milliseconds 1500
    Approve-Dialog -Answer 'Save over it' | Write-Output
    Start-Sleep -Milliseconds 3000
    Report 'Save wrote the file' ((Get-Item -LiteralPath $song).LastWriteTimeUtc -gt $beforeSave)
}
if (-not $Demo) {
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
        Open-EditorSong
        $status = Get-StatusLine
        Report 'Reopened song reads back fret 5' ($status -like '*fret 5*') $status
    }
}
Write-Output 'all checks passed'

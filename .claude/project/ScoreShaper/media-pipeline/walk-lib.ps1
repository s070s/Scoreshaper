#Requires -Version 7
# Helpers shared by the release walk scripts (capture-audit-walk.ps1, capture-extra-walk.ps1) for 2.6.0: the step runner (one PASS, FAIL or SKIP line per
# step, a picture and the text found; a failed step does not stop the walk, the run ends with a summary and a non-zero exit), and the Editor readers
# the walks share (status line, menus, the problem-log folder, the song opener). Dot-source after session.ps1, capture-lib.ps1 and editor-lib.ps1.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$script:WalkSteps = [System.Collections.Generic.List[object]]::new()
$script:VirtualKeyEscape = 0x1B
$script:VirtualKeyF5 = 0x74
$script:VirtualKeyF6 = 0x75
$script:LogFolder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/logs'
# The two files the app itself writes into the log folder on a normal run (the start time, and the timing lines of SCORESHAPER_PERF=1); a problem log is any other file.
$script:NormalLogFiles = @('last-start.txt', 'perf.log')

function Invoke-WalkStep {
    # Runs one step. The action returns @{ Passed = <bool>; Seen = <text found> }; an error in it is a FAIL with the error as text. A picture of the
    # window (and of an open menu or dialog on it) is saved under -Frame whatever the result, so a FAIL can be looked at.
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Label,
        [Parameter(Mandatory)][scriptblock]$Action,
        [string]$Frame = '',
        [switch]$MenusOnly,
        [switch]$DialogsOnly
    )
    $passed = $false
    $seen = ''
    try {
        $outcome = @(& $Action) | Select-Object -Last 1
        $passed = [bool]$outcome.Passed
        $seen = [string]$outcome.Seen
    } catch {
        $seen = "error: $($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))"
    }
    if ($Frame) {
        try { Save-Frame -Name $Frame -SettleMilliseconds 300 -MenusOnly:$MenusOnly -DialogsOnly:$DialogsOnly | Out-Null }
        catch { $seen = "$seen; no picture: $($_.Exception.Message)" }
    }
    $script:WalkSteps.Add([pscustomobject]@{ Label = $Label; Result = $(if ($passed) { 'PASS' } else { 'FAIL' }); Seen = $seen })
    Write-Output ('{0}: {1}{2}' -f $Label, $(if ($passed) { 'PASS' } else { 'FAIL' }), $(if ($seen) { " ($seen)" } else { '' }))
}

function Skip-WalkStep {
    # A step that cannot run here (a missing add-on build, a key that needs Ctrl): named with the reason, never silently dropped.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Label, [Parameter(Mandatory)][string]$Reason)
    $script:WalkSteps.Add([pscustomobject]@{ Label = $Label; Result = 'SKIP'; Seen = $Reason })
    Write-Output "${Label}: SKIP ($Reason)"
}

function Write-WalkSummary {
    # The count of each result and every FAIL again; ends the run with an error when any step failed.
    [CmdletBinding()]
    param()
    $failed = @($script:WalkSteps | Where-Object Result -EQ 'FAIL')
    $passedCount = @($script:WalkSteps | Where-Object Result -EQ 'PASS').Count
    $skippedCount = @($script:WalkSteps | Where-Object Result -EQ 'SKIP').Count
    Write-Output "SUMMARY: $($script:WalkSteps.Count) steps, $passedCount PASS, $($failed.Count) FAIL, $skippedCount SKIP"
    foreach ($step in $failed) { Write-Output "  FAIL: $($step.Label) ($($step.Seen))" }
    if ($failed.Count -gt 0) { throw "$($failed.Count) walk step(s) failed." }
}

function Get-ProblemLogName {
    # The names of the files in the app's log folder that are not its two normal files: a problem log ("problem-<time>.txt") or anything unexpected.
    [CmdletBinding()]
    param()
    if (-not (Test-Path -LiteralPath $script:LogFolder)) { return @() }
    @(Get-ChildItem -LiteralPath $script:LogFolder -File | Where-Object { $script:NormalLogFiles -notcontains $_.Name } | ForEach-Object Name)
}

function Get-NewProblemLog {
    # The log files that were not there in the list taken at the start of the walk.
    [CmdletBinding()]
    param([string[]]$Before = @())
    @(Get-ProblemLogName | Where-Object { $Before -notcontains $_ })
}

function Find-ByType {
    # An element by exact name and control type (a name is often shared by a label, a menu line and a button).
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][System.Windows.Automation.ControlType]$Type,
        [System.Windows.Automation.AutomationElement]$Root = $script:MainWindow,
        [int]$TimeoutSeconds = 10
    )
    $both = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, $Type)))
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $element = $Root.FindFirst($script:Scope::Descendants, $both)
        if ($element) { return $element }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    throw "No $($Type.ProgrammaticName) named '$Name'."
}

function Get-ElementName {
    # The names of every element of one control type under a root (or of every text when no type is given).
    [CmdletBinding()]
    param(
        [System.Windows.Automation.AutomationElement]$Root = $script:MainWindow,
        [System.Windows.Automation.ControlType]$Type = [System.Windows.Automation.ControlType]::Text
    )
    $condition = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, $Type)
    @($Root.FindAll($script:Scope::Descendants, $condition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ })
}

function Select-Area {
    # Chooses an area on the rail (Start, Editor, Audio) and waits for the page to draw.
    [CmdletBinding()]
    param([Parameter(Mandatory)][ValidateSet('Start', 'Editor', 'Audio')][string]$Area)
    Select-Element -Element (Find-ByType -Name $Area -Type ([System.Windows.Automation.ControlType]::RadioButton))
    Start-Sleep -Milliseconds 1200
}

function Test-AreaSelected {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Area)
    $radio = Find-ByType -Name $Area -Type ([System.Windows.Automation.ControlType]::RadioButton)
    $radio.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
}

function Get-StatusLine {
    # The text pieces of the Editor's status line, below the music.
    [CmdletBinding()]
    param()
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $pieces = @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object {
        $box = $_.Current.BoundingRectangle
        -not $box.IsEmpty -and $box.Top -gt $music.Bottom -and $box.Left -ge $music.Left - 20 -and $box.Left -lt $music.Right
    } | ForEach-Object { $_.Current.Name })
    return $pieces -join ' | '
}

function Get-BarBeatText {
    # Only the bar and beat pieces of the status line ("Bar 2 of 80 | Beat 4"): where the cursor is (the rest holds the track, the undo count and hints).
    [CmdletBinding()]
    param()
    $match = [regex]::Match((Get-StatusLine), 'Bar \d+ of \d+ \| Beat [^|]+?(?= \||$)')
    if (-not $match.Success) { throw "No bar and beat in the status line: $(Get-StatusLine)" }
    return $match.Value.Trim()
}

function Join-Name {
    param([object[]]$Name, [int]$Most = 14)
    $shown = @($Name | Select-Object -First $Most) -join ' / '
    if (@($Name).Count -gt $Most) { return "$shown / ... ($(@($Name).Count) in all)" }
    return $shown
}

function Get-FocusedPart {
    # The chain of names from the element that has the keyboard (as WPF says; UI Automation's own "focused element" is only the window here) up to the window.
    [CmdletBinding()]
    param()
    $focusCondition = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::HasKeyboardFocusProperty, $true)
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $chain = [System.Collections.Generic.List[string]]::new()
    for ($element = $script:MainWindow.FindFirst($script:Scope::Descendants, $focusCondition); $element -and $chain.Count -lt 8; $element = $walker.GetParent($element)) {
        if ($element.Current.Name) { $chain.Add($element.Current.Name) }
    }
    return $chain -join ' < '
}

function Open-WalkSong {
    # Opens the Editor, the Files panel and a song from it (answering a left-over recovery question with Discard), and puts the cursor on its first note.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$File)
    Select-Area -Area 'Editor'
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Verbose 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File $File | Write-Output
    Select-FirstNote
}

function Get-MenuWindow {
    # The pop-up windows of the app that hold menu lines.
    [CmdletBinding()]
    param()
    $found = @()
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) { $found += $handle }
    }
    return $found
}

function Get-MenuLine {
    # The menu lines (name, enabled, key text) of one pop-up window.
    [CmdletBinding()]
    param([Parameter(Mandatory)][IntPtr]$Handle)
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    @($script:Automation::FromHandle($Handle).FindAll($script:Scope::Descendants, $menuItem))
}

function Wait-NewMenuWindow {
    # The pop-up windows that were not open before (a menu or a submenu that just opened); empty after the wait when none came.
    [CmdletBinding()]
    param([IntPtr[]]$Known = @(), [int]$TimeoutSeconds = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        Start-Sleep -Milliseconds 300
        $fresh = @(Get-MenuWindow | Where-Object { $Known -notcontains $_ })
    } while ($fresh.Count -eq 0 -and (Get-Date) -lt $deadline -and -not $script:AppProcess.HasExited)
    return $fresh
}

function Open-ButtonMenu {
    # A button that opens a context menu (Help, More actions, Preset menu): Invoke, then the lines of the menu that appears ($null when none did).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name)
    $known = @(Get-MenuWindow)
    Invoke-Element -Element (Find-ByType -Name $Name -Type ([System.Windows.Automation.ControlType]::Button))
    $fresh = @(Wait-NewMenuWindow -Known $known)
    if ($fresh.Count -eq 0) { return $null }
    return @{ Handle = $fresh[-1]; Lines = @(Get-MenuLine -Handle $fresh[-1]) }
}

function Open-MenuBarMenu {
    # Opens a menu-bar menu (a click posted on its title) and returns its window handle and lines ($null when none opened).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name)
    $firstLine = @{ File = 'Open song'; Edit = 'Undo'; Note = 'Rest'; Bar = 'Select bar'; Track = 'Previous track'; View = 'Zoom in'; Play = 'Play or pause'; Check = 'Next unsure note'; Tools = 'Find a tool' }[$Name]
    $known = @(Get-MenuWindow)
    Open-MenuTitle -Name $Name
    $fresh = @(Wait-NewMenuWindow -Known $known)
    # A menu closed by choosing a line can stay in the list: take the window whose first line is this menu's.
    $matching = @($fresh | Where-Object { $first = @(Get-MenuLine -Handle $_) | Select-Object -First 1; $first -and $first.Current.Name -like "$firstLine*" })
    if ($matching.Count -eq 0) { return $null }
    return @{ Handle = $matching[-1]; Lines = @(Get-MenuLine -Handle $matching[-1]) }
}

function Stop-WalkApp {
    # Ends the app at once, by the id this run got when it started it. A pop-up menu opened through UI Automation cannot be closed on the hidden desktop (Escape and a
    # click are not seen by it), and the app would wait 15 s for a normal close with the menu up; so a step that opens a menu is the last of its session.
    [CmdletBinding(SupportsShouldProcess)]
    param()
    if (-not $script:AppProcess -or $script:AppProcess.HasExited) { return }
    if (-not $PSCmdlet.ShouldProcess("ScoreShaper process $($script:AppProcess.Id)", 'stop')) { return }
    Stop-Process -Id $script:AppProcess.Id -Force
    $script:AppProcess.WaitForExit(15000) | Out-Null
}

function Test-AppAlive {
    # The process runs, answers messages and the window still answers UI Automation.
    [CmdletBinding()]
    param()
    $script:AppProcess.Refresh()
    if ($script:AppProcess.HasExited) { return $false }
    if (-not $script:AppProcess.Responding) { return $false }
    return [bool]$script:MainWindow.Current.Name
}

function Get-ToolDialog {
    # The question or tool window of the app (a titled window that is not the main window).
    [CmdletBinding()]
    param()
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $window = $script:Automation::FromHandle($handle)
        if ($window.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and $window.Current.Name) { return $window }
    }
    return $null
}

function Wait-ToolDialog {
    [CmdletBinding()]
    param([int]$TimeoutSeconds = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do { $dialog = Get-ToolDialog; if ($dialog) { return $dialog }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $deadline)
    return $null
}

function Write-WalkTemplate {
    # A settings template for the walk: the demo template with the Editor silent (no sound for typed notes), the teaching tips already seen except
    # the Get started ones when -FreshGetStarted is given, and any extra values as "Group.Key" = value.
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Media,
        [Parameter(Mandatory)][string]$Name,
        [switch]$FreshGetStarted,
        [hashtable]$Changes = @{}
    )
    $path = Join-Path $Media "settings-template-$Name.json"
    $settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
    $settings['Editor'] = @{ HearEnteredNotes = $false }
    if ($FreshGetStarted) { $settings['SeenTips'] = @('editor-rail', 'audio-rail') }
    foreach ($key in $Changes.Keys) {
        $group, $property = $key -split '\.', 2
        $settings[$group][$property] = $Changes[$key]
    }
    $settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
    return $path
}

function New-WalkSongsRoot {
    # A songs folder of the walk's own with copies of the first demo songs, so a run never touches the demo output folders.
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory)][string]$Media, [Parameter(Mandatory)][string]$Name, [string[]]$Songs = @('Test Track 01'))
    $root = Join-Path $Media $Name
    if ($PSCmdlet.ShouldProcess($root, 'recreate the walk songs folder')) {
        Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
        New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
        foreach ($song in $Songs) {
            Copy-Item -LiteralPath (Join-Path $Media "songs/Guitar Tabs/$song.gp") -Destination (Join-Path $root "Guitar Tabs/$song.gp")
        }
    }
    return $root
}

function Add-CoreLibrary {
    # Loads the app's Core library (its menu registry, the speed list) from a build folder, so a walk step can compare the screen with the code.
    # False when the folder has no library: the steps that need it are then skipped with that reason.
    [CmdletBinding()]
    param([string]$CoreDll)
    if (-not $CoreDll -or -not (Test-Path -LiteralPath $CoreDll)) { return $false }
    [Reflection.Assembly]::LoadFrom($CoreDll) | Out-Null
    return $true
}

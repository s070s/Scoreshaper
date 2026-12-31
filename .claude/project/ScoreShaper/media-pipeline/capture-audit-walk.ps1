#Requires -Version 7
# Release walk of the 2.6.0 audit changes on the hidden desktop (SS-REL-260-WALK-AUDIT-SCRIPT, with the recovery step of SS-REL-260-WALK-RESTORE): one step for each
# changed behaviour that shows on screen, each with a picture of the window (<media>/frames/audit-walk) and the text found, as a PASS or FAIL line; a failed step
# does not stop the walk, the run ends with a summary and a non-zero exit when one failed. Only UI Automation and posted messages; no SendInput, no real cursor.
#   Start sessions:   Get started tick and preset search (QA-L02-004); the Help menu, the Start area More actions and the Preset menu, one session each
#   Editor sessions:  every menu of the bar (one session each: a pop-up menu opened through UI Automation cannot be closed on the hidden desktop, so the app is ended at
#                     once afterwards), the Tools menu against the registry, Editor More actions against the File and Play menus, Shortcuts (the list text against the
#                     guide block, a key search), then one session without menus: transport with the speed list, toolbar and track strip names, Go to closing on Esc, F6
#                     parts, F5 not starting a Preview; last, Help > Show the Get started list chosen in the Editor
#   Restore session:  the real recovery question after a crash, answered with Restore (the edited song is back)
# Not testable here: a key that needs Ctrl (the hidden desktop gives posted keys no Ctrl state), the mouse wheel. Those are named in the SKIP lines.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-audit-walk.ps1 "-ScriptArguments:-ExePath '<exe>' [-Session Start|Editor|Restore]"
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [ValidateSet('All', 'Start', 'Editor', 'Restore')][string]$Session = 'All',
    # The app repository (read only): the guide's generated key block, and the build folder whose Core library holds the menu registry.
    [string]$AppRepo = (Join-Path $PSScriptRoot '../../../Dev/ScoreShaper/ScoreShaper'),
    [string]$CoreDll = (Join-Path $AppRepo 'src/GuitarProWizard.App/bin/Release/net10.0-windows/win-x64/GuitarProWizard.Core.dll')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'perf-log-lib.ps1')
. (Join-Path $Pipeline 'walk-lib.ps1')

$frames = Join-Path $Media 'frames/audit-walk'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
$songsRoot = New-WalkSongsRoot -Media $Media -Name 'walk-songs' -Songs @('Test Track 01', 'Test Track 02', 'Test Track 03')
$template = Write-WalkTemplate -Media $Media -Name 'walk-fresh' -FreshGetStarted
$hasCore = Add-CoreLibrary -CoreDll $CoreDll
$menuNames = @('File', 'Edit', 'Note', 'Bar', 'Track', 'View', 'Play', 'Check', 'Tools')
# Names the audit found for one thing in two or three places; none may come back in a menu (QA-L07-014, QA-L08-006).
$oldNames = @('First bar', 'Last bar', 'Last beat of the song', 'Back one bar', 'Previous step', 'Beat before', 'No key')
$playSwitchNames = @('Play line as a bar', 'Hear notes while entering them', 'Mute hidden tracks')
$fileActionNames = @('Save as…', 'Save a copy…', 'Rename file…', 'Delete song…', 'Close song')
$script:LinesByMenu = @{}
$perfFileExisted = Test-Path -LiteralPath (Get-PerfLogPath)
$logsAtStart = @(Get-ProblemLogName)
# The app writes its timing lines only with this switch; the transport probe reads them. The app inherits the variable from this process.
$env:SCORESHAPER_PERF = '1'

function Join-Name {
    param([object[]]$Name, [int]$Most = 14)
    $shown = @($Name | Select-Object -First $Most) -join ' / '
    if (@($Name).Count -gt $Most) { return "$shown / ... ($(@($Name).Count) in all)" }
    return $shown
}

function Get-LineName {
    param([object[]]$Line)
    @($Line | ForEach-Object { $_.Current.Name })
}

function Get-WindowOnScreen {
    # What the app shows besides its main window (a question or a problem window), as text: where a menu did not open the reason is often a window that did.
    $dialog = Get-ToolDialog
    if (-not $dialog) { return 'no other window' }
    "window '$($dialog.Current.Name)' shows: $((Get-ElementName -Root $dialog) -join ' ')"
}

function Test-MenuNameRule {
    # The rules every menu line of the bar keeps: no access-key underscore, no 'No key' words, none of the old duplicate names. Returns the broken ones.
    param([string[]]$Name)
    @($Name | Where-Object { $_ -match '_' -or $oldNames -contains $_ -or $_ -match 'No key' })
}

# ----- Sessions -----

function Invoke-WalkSession {
    # One app start with its own settings, a scene, and an end. With -Editor the Editor is opened on the first demo song first. With -EndsAtMenu the scene opens a
    # pop-up menu that stays up, so the app is ended at once afterwards (Stop-WalkApp).
    param([Parameter(Mandatory)][scriptblock]$Steps, [switch]$Editor, [switch]$EndsAtMenu, [string]$Template = $template, [string]$Root = $songsRoot)
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $Root -Width 1920 -Height 1080 -SettingsTemplate $Template -Scene {
        Find-Element -Name 'Choose your songs folder, done' -TimeoutSeconds 40 | Out-Null
        if ($Editor) {
            # The Get started list is closed first, so that Help can bring it back from the Editor later (QA-L01-006).
            Invoke-Element -Element (Find-ByType -Name 'Close the list' -Type ([System.Windows.Automation.ControlType]::Button))
            Start-Sleep -Milliseconds 600
            Open-WalkSong -File 'Test Track 01.gp'
        }
        try { & $Steps } finally { if ($EndsAtMenu) { Stop-WalkApp } }
    }
}

function Test-ButtonMenu {
    # A button that opens an icon menu: it opens, and the lines named are in it.
    param([string]$Button, [string]$Label, [string]$Frame, [string[]]$Wanted, [string]$Key = '')
    Invoke-WalkStep $Label -Frame $Frame -MenusOnly -Action {
        $menu = Open-ButtonMenu -Name $Button
        if (-not $menu) { return @{ Passed = $false; Seen = "no menu opened; $(Get-WindowOnScreen)" } }
        $names = Get-LineName $menu.Lines
        if ($Key) { $script:LinesByMenu[$Key] = $names }
        $missing = @($Wanted | Where-Object { $names -notcontains $_ })
        $broken = @(Test-MenuNameRule -Name $names)
        @{ Passed = ($missing.Count -eq 0 -and $broken.Count -eq 0); Seen = "$(Join-Name $names 20); missing: $($missing -join ', '); broken: $($broken -join ', ')" }
    }
}

function Invoke-StartSession {
    # The Start area: the Get started tick and the preset search in one session, then each icon menu in a session of its own.
    # The preset list stays open at the end, so the app is ended at once (Stop-WalkApp).
    Invoke-WalkSession -EndsAtMenu -Steps {
        Invoke-WalkStep 'Get started: "Choose your songs folder" ticks itself, the list counts 1 of 6' -Frame 'start-get-started' -Action {
            $row = Find-Element -Name 'Choose your songs folder, done'
            $steps = Get-ElementName -Root (Find-Element -Name 'Get started steps')
            $count = @(Get-ElementName | Where-Object { $_ -match '^\d+ of \d+ done$' })
            @{ Passed = ($count -contains '1 of 6 done'); Seen = "row '$($row.Current.Name)'; count: $($count -join ', '); rows: $($steps -join ' / ')" }
        }

        # QA-L02-004: the guide's own example search "midi" kept almost every preset.
        Invoke-WalkStep 'Preset search "midi" narrows the list (QA-L02-004)' -Frame 'start-preset-search' -Action {
            $button = Find-Element -AutomationId 'PresetButton'
            $button.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
            $list = Find-PopupElement -AutomationId 'PresetList'
            $item = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
            $before = @($list.FindAll($script:Scope::Descendants, $item)).Count
            Write-ElementValue -Element (Find-PopupElement -AutomationId 'PresetSearchBox') -Value 'midi'
            Start-Sleep -Milliseconds 900
            $list = Find-PopupElement -AutomationId 'PresetList'
            $found = @($list.FindAll($script:Scope::Descendants, $item) | ForEach-Object { $_.Current.Name })
            @{ Passed = ($found.Count -gt 0 -and $found.Count -lt $before / 2); Seen = "$before presets, $($found.Count) match 'midi': $(Join-Name $found 6)" }
        }
    }
    Invoke-WalkSession -EndsAtMenu -Steps {
        Test-ButtonMenu -Button 'Help' -Label 'Help menu (icon menu): the guide, shortcuts, support and About lines' -Frame 'start-help-menu' -Key 'Help' `
            -Wanted @('User guide', 'Editor guide', 'Quick start', 'Show the Get started list', 'Keyboard shortcuts', "What's new", 'Support', 'About ScoreShaper')
    }
    Invoke-WalkSession -EndsAtMenu -Steps {
        Test-ButtonMenu -Button 'More actions' -Label 'Start area More actions (icon menu): Watch folder and Delete results' -Frame 'start-more-actions' -Wanted @('Delete results…')
    }
    Invoke-WalkSession -EndsAtMenu -Steps {
        Test-ButtonMenu -Button 'Preset menu' -Label 'Preset menu button (icon menu): Save as preset' -Frame 'start-preset-menu' -Wanted @('Save as preset…')
    }
}

# ----- Editor sessions -----

function Test-EditorMenu {
    # One session and one step per menu of the bar: it opens, its lines keep the naming rules, a picture of it open.
    param([string]$MenuTitle)
    Invoke-WalkSession -Editor -EndsAtMenu -Steps {
        Invoke-WalkStep "Menu bar: $MenuTitle menu opens, lines named by the rules" -Frame "editor-menu-$MenuTitle" -MenusOnly -Action {
            $menu = Open-MenuBarMenu -Name $MenuTitle
            if (-not $menu) { return @{ Passed = $false; Seen = 'no pop-up window appeared' } }
            $names = Get-LineName $menu.Lines
            $script:LinesByMenu[$MenuTitle] = $names
            $broken = @(Test-MenuNameRule -Name $names)
            @{ Passed = ($names.Count -gt 0 -and $broken.Count -eq 0 -and (Test-AppAlive)); Seen = "$($names.Count) lines: $(Join-Name $names 40); broken: $($broken -join ', ')" }
        }
    }
}

function Compare-ToolMenuLevel {
    # One level of the Tools menu against the registry: every registry label is on screen and nothing else is; each group is opened and its level compared too.
    param([object[]]$Registry, [object[]]$Line, [IntPtr[]]$Known, [string]$Path, [System.Collections.Generic.List[string]]$Problem, [hashtable]$Count)
    $expected = @($Registry | Where-Object { -not $_.IsSeparator })
    $actualNames = @(Get-LineName $Line)
    $expectedNames = @($expected | ForEach-Object { $_.Label })
    foreach ($label in $expectedNames | Where-Object { $actualNames -notcontains $_ }) { $Problem.Add("$Path`: '$label' is in the registry, not on screen") }
    foreach ($name in $actualNames | Where-Object { $expectedNames -notcontains $_ }) { $Problem.Add("$Path`: '$name' is on screen, not in the registry") }
    $Count.Names += $actualNames.Count
    $Count.Levels++
    foreach ($group in $expected | Where-Object { $_.IsGroup }) {
        $groupLine = $Line | Where-Object { $_.Current.Name -eq $group.Label } | Select-Object -First 1
        if (-not $groupLine) { continue }
        $pattern = $groupLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
        try { $pattern.Expand() } catch { $Problem.Add("$Path > $($group.Label): cannot be opened ($($_.Exception.Message); enabled: $($groupLine.Current.IsEnabled))"); continue }
        $fresh = @(Wait-NewMenuWindow -Known $Known -TimeoutSeconds 4)
        if ($fresh.Count -eq 0) { $Problem.Add("$Path > $($group.Label): the submenu did not open"); continue }
        $subLines = @($fresh | ForEach-Object { Get-MenuLine -Handle $_ })
        Compare-ToolMenuLevel -Registry @($group.Children) -Line $subLines -Known @($Known + $fresh) -Path "$Path > $($group.Label)" -Problem $Problem -Count $Count
        $pattern.Collapse()
        Start-Sleep -Milliseconds 300
    }
}

function Test-ToolsMenu {
    # FR-004: every name of the Tools menu, read through UI Automation, against the registry.
    if (-not $hasCore) {
        Skip-WalkStep -Label 'Tools menu names against the registry' -Reason "no Core library at $CoreDll"
        return
    }
    Invoke-WalkSession -Editor -EndsAtMenu -Steps {
        # Most groups are off until notes are selected, and an off group cannot be opened: Edit > Select all (choosing a line closes the menu by itself).
        $editMenu = Open-MenuBarMenu -Name 'Edit'
        Invoke-Element -Element ($editMenu.Lines | Where-Object { $_.Current.Name -like 'Select all*' } | Select-Object -First 1)
        Start-Sleep -Milliseconds 800
        Invoke-WalkStep 'Tools menu: every group and tool name on screen is the registry name (sentence case, one … sign)' -Frame 'editor-menu-Tools' -MenusOnly -Action {
            $menu = Open-MenuBarMenu -Name 'Tools'
            if (-not $menu) { return @{ Passed = $false; Seen = 'no pop-up window appeared' } }
            $tools = [GuitarProWizard.Core.Editing.EditorMenuBar]::Menus | Where-Object { $_.Title -eq 'Tools' }
            $problem = [System.Collections.Generic.List[string]]::new()
            $count = @{ Names = 0; Levels = 0 }
            Compare-ToolMenuLevel -Registry @($tools.Items) -Line $menu.Lines -Known @(Get-MenuWindow) -Path 'Tools' -Problem $problem -Count $count
            @{ Passed = ($problem.Count -eq 0 -and $count.Names -gt 100); Seen = "$($count.Names) names on screen in $($count.Levels) menu levels; $($problem.Count) differ: $(Join-Name $problem 6)" }
        }
    }
}

function Test-MenuConsistency {
    # QA-L07-013, QA-L08-003, QA-L08-004: the Editor's More menu says what the File and Play menus say (the names were read by the earlier menu sessions).
    Invoke-WalkSession -Editor -EndsAtMenu -Steps {
        Test-ButtonMenu -Button 'More actions' -Label 'Editor More actions (icon menu): the file and play-switch names are those of the File and Play menus (QA-L07-013, QA-L08-003)' -Frame 'editor-more-actions' -Key 'More' -Wanted @()
        Invoke-WalkStep 'Editor More actions and the File and Play menus use the same names' -Action {
            $names = $script:LinesByMenu['More']
            $missingInMore = @($playSwitchNames | Where-Object { $names -notcontains $_ })
            $missingInPlay = @($playSwitchNames | Where-Object { $script:LinesByMenu['Play'] -notcontains $_ })
            $missingFile = @($fileActionNames | Where-Object { $names -notcontains $_ -or $script:LinesByMenu['File'] -notcontains $_ })
            @{ Passed = ($missingInMore.Count + $missingInPlay.Count + $missingFile.Count -eq 0)
               Seen = "missing in More: $($missingInMore -join ', '); missing in Play: $($missingInPlay -join ', '); file names not in both More and File: $($missingFile -join ', ')" }
        }
    }
}

function Test-EditorHelp {
    # QA-L01-006 (list closed by the session first): Help > Show the Get started list, chosen in the Editor, takes you to the Start page.
    Invoke-WalkSession -Editor -EndsAtMenu -Steps {
        Invoke-WalkStep 'Help > Show the Get started list from the Editor takes you to the Start page (QA-L01-006)' -Frame 'editor-help-get-started' -Action {
            $menu = Open-ButtonMenu -Name 'Help'
            if (-not $menu) { return @{ Passed = $false; Seen = "no menu opened; $(Get-WindowOnScreen)" } }
            $line = $menu.Lines | Where-Object { $_.Current.Name -eq 'Show the Get started list' } | Select-Object -First 1
            if (-not $line) { return @{ Passed = $false; Seen = 'no line Show the Get started list' } }
            Invoke-Element -Element $line
            Start-Sleep -Milliseconds 1500
            $onStart = Test-AreaSelected -Area 'Start'
            $shown = $true
            try { Find-Element -Name 'Get started' -TimeoutSeconds 4 | Out-Null } catch { $shown = $false }
            @{ Passed = ($onStart -and $shown); Seen = "Start area selected: $onStart; Get started list shown: $shown" }
        }
    }
}

function Invoke-EditorSession {
    foreach ($name in $menuNames | Where-Object { $_ -ne 'Tools' }) { Test-EditorMenu -MenuTitle $name }
    Test-ToolsMenu
    Test-MenuConsistency

    # Shortcuts open from the View menu, which stays up: the session ends at it.
    Invoke-WalkSession -Editor -EndsAtMenu -Steps { Test-Shortcut }

    Invoke-WalkSession -Editor -Steps {
        Invoke-WalkStep 'Editor opens the generated song' -Frame 'editor-open' -Action {
            $status = Get-StatusLine
            @{ Passed = ($status -like '*Bar 1 of 80*'); Seen = $status }
        }
        Test-Transport
        Test-ToolbarName
        Test-GoToEscape
        Test-PartKey
        Invoke-WalkStep 'F5 in the Editor does not start a Preview of the Start page (QA-L01-002, QA-L07-012)' -Frame 'editor-f5-start-page' -Action {
            [EditorInput]::Key($script:MainHandle, $script:VirtualKeyF5, 3000)
            Select-Area -Area 'Start'
            $title = (Find-Element -AutomationId 'CardTitleText').Current.Name
            $rows = @(Get-ElementName -Type ([System.Windows.Automation.ControlType]::DataItem))
            @{ Passed = ($title -eq 'No run yet'); Seen = "results title '$title' (the table holds only the greyed example row: $($rows.Count) rows)" }
        }
        Invoke-WalkStep 'The app is alive and no problem log was written during the Editor walk' -Action {
            $new = @(Get-NewProblemLog -Before $logsAtStart)
            @{ Passed = ((Test-AppAlive) -and $new.Count -eq 0); Seen = "new log files: $($new -join ', ')" }
        }
    }
    Test-EditorHelp
}

function Test-Shortcut {
    # FR-003. Opened from the View menu (the Ctrl key of Ctrl+F1 cannot be posted on the hidden desktop), searched for a key, the list text compared with the guide's key block.
    Skip-WalkStep -Label 'Ctrl+F1 and Ctrl+Enter pressed as keys' -Reason 'a posted key has no Ctrl state on the hidden desktop; the window is opened from the View menu and Ctrl+Enter is read from the list'
    Invoke-WalkStep 'Shortcuts: the window opens with the key list (KeyCap chips)' -Frame 'editor-shortcuts' -DialogsOnly -Action {
        $menu = Open-MenuBarMenu -Name 'View'
        $line = $menu.Lines | Where-Object { $_.Current.Name -like 'Keyboard shortcuts*' } | Select-Object -First 1
        Invoke-Element -Element $line
        $dialog = Wait-ToolDialog
        if (-not $dialog) { return @{ Passed = $false; Seen = 'no window opened' } }
        $script:ShortcutTexts = @(Get-ElementName -Root $dialog)
        @{ Passed = ($dialog.Current.Name -eq 'Keyboard shortcuts' -and $script:ShortcutTexts.Count -gt 100); Seen = "window '$($dialog.Current.Name)', $($script:ShortcutTexts.Count) texts" }
    }
    Invoke-WalkStep 'Shortcuts: the list text equals the generated guide block' -Action {
        $guidePath = Join-Path $AppRepo 'docs/manual/guide.md'
        $block = [regex]::Match((Get-Content -LiteralPath $guidePath -Raw), '(?s)<!-- keys:start -->(.*?)<!-- keys:end -->').Groups[1].Value
        $rows = @($block -split "`n" | ForEach-Object { [regex]::Match($_, '^\|\s*`(?<key>.+?)`\s*\|\s*(?<words>.+?)\s*\|\s*$') } | Where-Object Success)
        $missing = @($rows | Where-Object { $script:ShortcutTexts -notcontains $_.Groups['key'].Value -or $script:ShortcutTexts -notcontains $_.Groups['words'].Value } |
            ForEach-Object { "$($_.Groups['key'].Value) = $($_.Groups['words'].Value)" })
        @{ Passed = ($rows.Count -gt 100 -and $missing.Count -eq 0); Seen = "$($rows.Count) guide rows, $($missing.Count) not in the window: $(Join-Name $missing 5)" }
    }
    Invoke-WalkStep 'Shortcuts: searching "F5" keeps the Preview key, drops the others' -Frame 'editor-shortcuts-search' -DialogsOnly -Action {
        $dialog = Get-ToolDialog
        Write-ElementValue -Element (Find-Element -Name 'Find a shortcut' -Root $dialog) -Value 'F5'
        Start-Sleep -Milliseconds 700
        $texts = @(Get-ElementName -Root $dialog)
        @{ Passed = (($texts -contains 'F5') -and ($texts -contains 'Preview') -and ($texts -notcontains 'Copy as MIDI') -and $texts.Count -lt 40); Seen = "$($texts.Count) texts: $(Join-Name $texts 12)" }
    }
    Invoke-WalkStep 'Shortcuts: searching "Ctrl+Enter" lists the Process key (QA-L01-001, shown only)' -Action {
        $dialog = Get-ToolDialog
        Write-ElementValue -Element (Find-Element -Name 'Find a shortcut' -Root $dialog) -Value 'Ctrl+Enter'
        Start-Sleep -Milliseconds 700
        $texts = @(Get-ElementName -Root $dialog)
        @{ Passed = (($texts -contains 'Ctrl+Enter') -and ($texts -contains 'Process')); Seen = (Join-Name $texts 10) }
    }
    Invoke-WalkStep 'Shortcuts: the window closes' -Action {
        $dialog = Get-ToolDialog
        Invoke-Element -Element (Find-ByType -Name 'Close' -Type ([System.Windows.Automation.ControlType]::Button) -Root $dialog)
        Start-Sleep -Milliseconds 800
        @{ Passed = ($null -eq (Get-ToolDialog)); Seen = 'closed' }
    }
}

function Test-Transport {
    # FR-001/FR-002: Play, Pause, Stop and the speed list, the play position read from the Editor's own status line, and the app's timing line (SCORESHAPER_PERF=1) as a probe.
    $script:PerfLinesBefore = @(Read-PerfLog -Path (Get-PerfLogPath)).Count
    $buttonType = [System.Windows.Automation.ControlType]::Button
    $script:StartPlace = Get-BarBeatText
    Invoke-WalkStep 'Transport: Play starts playing, the button turns to Pause and the play position moves' -Frame 'editor-transport-playing' -Action {
        Invoke-Element -Element (Find-ByType -Name 'Play' -Type $buttonType)
        Start-Sleep -Milliseconds 500
        $pause = Find-ByType -Name 'Pause' -Type $buttonType -TimeoutSeconds 3
        Start-Sleep -Milliseconds 2500
        $script:PlayingPlace = Get-BarBeatText
        @{ Passed = ([bool]$pause -and $script:PlayingPlace -ne $script:StartPlace); Seen = "at the start: $script:StartPlace; while playing: $script:PlayingPlace" }
    }
    Invoke-WalkStep 'Transport probe: the app logged the play start (Editor play to first note-on)' -Action {
        $lines = @(Read-PerfLog -Path (Get-PerfLogPath))
        $played = @($lines | Select-Object -Skip $script:PerfLinesBefore | Where-Object { $_.Kind -eq 'play' -and $_.What -like 'Editor play*first note-on' })
        @{ Passed = ($played.Count -ge 1); Seen = "$($played.Count) play line(s)$(if ($played.Count) { ": first note-on after $($played[0].Milliseconds) ms" })" }
    }
    Invoke-WalkStep 'Transport: Pause stops the play position where it is, the button turns back to Play' -Frame 'editor-transport-paused' -Action {
        Invoke-Element -Element (Find-ByType -Name 'Pause' -Type $buttonType)
        Start-Sleep -Milliseconds 700
        Find-ByType -Name 'Play' -Type $buttonType -TimeoutSeconds 3 | Out-Null
        $first = Get-BarBeatText
        Start-Sleep -Milliseconds 1500
        $second = Get-BarBeatText
        $script:PausedPlace = $second
        @{ Passed = ($first -eq $second -and $first -ne $script:StartPlace); Seen = "paused at: $first; 1.5 s later: $second" }
    }
    Invoke-WalkStep 'Transport: Stop returns the play position to where playing began' -Frame 'editor-transport-stopped' -Action {
        # A Play after a pause starts at the place the pause left (the app keeps the start of the latest Play, EditorTransport origin); Stop goes back to that place.
        Invoke-Element -Element (Find-ByType -Name 'Play' -Type $buttonType)
        Start-Sleep -Milliseconds 1500
        Invoke-Element -Element (Find-ByType -Name 'Stop playing' -Type $buttonType)
        Start-Sleep -Milliseconds 900
        Find-ByType -Name 'Play' -Type $buttonType -TimeoutSeconds 3 | Out-Null
        $after = Get-BarBeatText
        @{ Passed = ($after -eq $script:PausedPlace); Seen = "after Stop: $after; where this Play began (the paused place): $script:PausedPlace" }
    }

    Invoke-WalkStep 'Transport: the speed list holds 50 to 150 percent and a choice shows in the box' -Frame 'editor-speed-list' -Action {
        $combo = Find-ByType -Name 'Speed' -Type ([System.Windows.Automation.ControlType]::ComboBox)
        $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 800
        $item = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
        $items = @($combo.FindAll($script:Scope::Descendants, $item))
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            if ($handle -ne $script:MainHandle) { $items += @($script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, $item)) }
        }
        $names = @($items | ForEach-Object { $_.Current.Name } | Select-Object -Unique)
        $percents = @($names | ForEach-Object { [regex]::Match($_, '(\d+)').Groups[1].Value } | Where-Object { $_ } | ForEach-Object { [int]$_ })
        $fromCore = if ($hasCore) { @([GuitarProWizard.Core.Playback.PlaybackSpeeds]::Choices) } else { @() }
        $sameAsCore = (-not $hasCore) -or (($percents -join ',') -eq ($fromCore -join ','))
        $pick = $items | Where-Object { $_.Current.Name -match '\b50\b' } | Select-Object -First 1
        if ($pick) { Select-Element -Element $pick; Start-Sleep -Milliseconds 700 }
        $shown = @($combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() | ForEach-Object { $_.Current.Name }) -join ''
        @{ Passed = ($percents.Count -gt 0 -and $percents[0] -eq 50 -and $percents[-1] -eq 150 -and $percents -contains 100 -and $sameAsCore -and $shown -match '\b50\b')
           Seen = "list: $($percents -join ' ') (same as the code: $sameAsCore; item names like '$($names | Select-Object -First 1)'); after choosing 50 the box reads '$shown'" }
    }
    Invoke-WalkStep 'Transport: the speed box is named Speed and reads "Speed 100%" again after choosing 100 (QA-L08-007)' -Action {
        $combo = Find-ByType -Name 'Speed' -Type ([System.Windows.Automation.ControlType]::ComboBox)
        $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 800
        $item = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
        $pick = @($combo.FindAll($script:Scope::Descendants, $item)) | Where-Object { $_.Current.Name -match '\b100\b' } | Select-Object -First 1
        if ($pick) { Select-Element -Element $pick }
        Start-Sleep -Milliseconds 700
        $shown = @($combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() | ForEach-Object { $_.Current.Name }) -join ''
        @{ Passed = ($shown -match '\b100\b' -and $combo.Current.Name -eq 'Speed'); Seen = "box selection '$shown'; the box's own name is '$($combo.Current.Name)' (the picture shows the text Speed 100%)" }
    }
}

function Test-ToolbarName {
    Invoke-WalkStep 'Toolbar has no "Line +0 ms" shorthand (QA-L08-008)' -Action {
        $all = $script:MainWindow.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        $hits = @($all | Where-Object { $_.Current.Name -match '^Line \+?\d+ ?ms' } | ForEach-Object { $_.Current.Name })
        @{ Passed = ($hits.Count -eq 0); Seen = "$($all.Count) elements, shorthand found: $($hits -join ', ')" }
    }
    Invoke-WalkStep 'Track strip: show, mute, solo and menu controls carry the track name (QA-L08-011)' -Frame 'editor-track-strip' -Action {
        $strip = Find-Element -Name 'Track strip'
        $all = @($strip.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ })
        $bare = @($all | Where-Object { $_ -in @('Show', 'Mute', 'Solo', 'Track menu', 'Menu') })
        $named = @($all | Where-Object { $_ -match '^(Show|Mute|Solo|Menu of) .+' })
        @{ Passed = ($named.Count -ge 4 -and $bare.Count -eq 0); Seen = "named controls: $(Join-Name $named 8); bare names: $($bare -join ', ')" }
    }
}

function Test-GoToEscape {
    Invoke-WalkStep 'Go to box closes on Esc (QA-L08-017)' -Frame 'editor-goto-open' -Action {
        $toggle = Find-ByType -Name 'Go to' -Type ([System.Windows.Automation.ControlType]::Button)
        Switch-ElementToggle -Element $toggle -On $true
        Start-Sleep -Milliseconds 800
        # The box is in a pop-up window of its own; Esc goes to the window that holds it.
        $box = try { Find-PopupElement -Name 'Go to number' -TimeoutSeconds 4 } catch { $null }
        foreach ($handle in @([WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle })) { [EditorInput]::Key($handle, $script:VirtualKeyEscape, 400) }
        Start-Sleep -Milliseconds 600
        $state = "$($toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
        @{ Passed = ([bool]$box -and $state -eq 'Off'); Seen = "box found: $([bool]$box); Go to button after Esc: $state" }
    }
}

function Test-PartKey {
    # QA-L08-002: F6 goes through the parts of the Editor; the fretboard pane and the track strip must be among them.
    Invoke-WalkStep 'F6 reaches the fretboard pane and the track strip (QA-L08-002)' -Frame 'editor-f6' -Action {
        [WindowShot]::SetForegroundWindow($script:MainHandle) | Out-Null
        Switch-ElementToggle -Element (Find-Element -Name 'Fretboard pane') -On $true
        Start-Sleep -Milliseconds 800
        Select-FirstNote
        $visited = [System.Collections.Generic.List[string]]::new()
        foreach ($press in 1..10) {
            [EditorInput]::Key($script:MainHandle, $script:VirtualKeyF6, 600)
            $visited.Add((Get-FocusedPart))
        }
        $fretboard = @($visited | Where-Object { $_ -match 'Fretboard' }).Count -gt 0
        $strip = @($visited | Where-Object { $_ -match 'Track strip' }).Count -gt 0
        Switch-ElementToggle -Element (Find-Element -Name 'Fretboard pane') -On $false
        @{ Passed = ($fretboard -and $strip); Seen = "fretboard reached: $fretboard; track strip reached: $strip; the part with the keys on each press: $(Join-Name ($visited | ForEach-Object { ($_ -split ' < ')[0] }) 10)" }
    }
}

# ----- Restore session (SS-REL-260-WALK-RESTORE) -----

function Invoke-RestoreSession {
    $restoreRoot = New-WalkSongsRoot -Media $Media -Name 'restore-songs' -Songs @('Test Track 02')
    # One minute is the least the app allows between backup copies.
    $restoreTemplate = Write-WalkTemplate -Media $Media -Name 'walk-restore' -Changes @{ 'Output.BackupMinutes' = 1 }
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $restoreRoot -Width 1920 -Height 1080 -SettingsTemplate $restoreTemplate -Scene {
        Open-WalkSong -File 'Test Track 02.gp'
        $backupsBefore = @(Get-BackupFileState)
        Invoke-WalkStep 'Recovery: an edit (fret 5) is typed and not saved' -Action {
            [EditorInput]::Key($script:MainHandle, 0x35, 1200)
            $status = Get-StatusLine
            @{ Passed = ($status -like '*fret 5*'); Seen = $status }
        }
        Invoke-WalkStep 'Recovery: the app makes its backup copy of the unsaved song' -Action {
            $deadline = (Get-Date).AddSeconds(150)
            do { Start-Sleep -Seconds 5; $now = @(Get-BackupFileState) } while (@($now | Where-Object { $backupsBefore -notcontains $_ }).Count -eq 0 -and (Get-Date) -lt $deadline)
            $made = @($now | Where-Object { $backupsBefore -notcontains $_ })
            @{ Passed = ($made.Count -gt 0); Seen = "new backup file(s): $(($made | ForEach-Object { ($_ -split '\|')[0] }) -join ', ')" }
        }
        # A crash: the process is ended at once, so it never saves or removes its copy. This run started it, so this run ends it (by its id).
        $crashedId = $script:AppProcess.Id
        Stop-Process -Id $crashedId -Force
        $script:AppProcess.WaitForExit(15000) | Out-Null
        Open-CaptureApp -ExePath $ExePath -FrameFolder $frames -Width 1920 -Height 1080
        $question = $null
        Invoke-WalkStep 'Recovery: after the crash the next start asks to restore the unsaved changes' -Frame 'restore-question' -DialogsOnly -Action {
            $script:Question = Wait-ToolDialog -TimeoutSeconds 25
            if (-not $script:Question) { return @{ Passed = $false; Seen = 'no question window' } }
            $texts = @(Get-ElementName -Root $script:Question)
            $buttons = @(Get-ElementName -Root $script:Question -Type ([System.Windows.Automation.ControlType]::Button))
            @{ Passed = (($texts -join ' ') -like '*Restore the unsaved changes of Test Track 02.gp?*' -and $buttons -contains 'Restore' -and $buttons -contains 'Discard')
               Seen = "window '$($script:Question.Current.Name)'; text: $($texts -join ' '); buttons: $($buttons -join ', ')" }
        }
        Invoke-WalkStep 'Recovery: answering Restore brings the edited song back in the Editor' -Frame 'restore-done' -Action {
            Invoke-Element -Element (Find-ByType -Name 'Restore' -Type ([System.Windows.Automation.ControlType]::Button) -Root $script:Question)
            Start-Sleep -Milliseconds 3500
            $onEditor = Test-AreaSelected -Area 'Editor'
            $unsaved = $true
            try { Find-Element -Name 'Not saved' -TimeoutSeconds 5 | Out-Null } catch { $unsaved = $false }
            Select-FirstNote
            $status = Get-StatusLine
            @{ Passed = ($onEditor -and $unsaved -and $status -like '*fret 5*'); Seen = "Editor shown: $onEditor; 'Not saved' dot: $unsaved; first note: $status" }
        }
        Invoke-WalkStep 'Recovery: no problem log was written' -Action {
            $new = @(Get-NewProblemLog -Before $logsAtStart)
            @{ Passed = ($new.Count -eq 0); Seen = "new log files: $($new -join ', ')" }
        }
    }
}

try {
    if ($Session -in 'All', 'Start') { Invoke-StartSession }
    if ($Session -in 'All', 'Editor') { Invoke-EditorSession }
    if ($Session -in 'All', 'Restore') { Invoke-RestoreSession }
} finally {
    # The timing log is this walk's own file when it was not there before.
    if (-not $perfFileExisted -and (Test-Path -LiteralPath (Get-PerfLogPath))) { Remove-Item -LiteralPath (Get-PerfLogPath) -Force }
}
Write-WalkSummary

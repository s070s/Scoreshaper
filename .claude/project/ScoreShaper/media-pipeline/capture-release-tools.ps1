#Requires -Version 7
# Pictures of the score tools and the Fretboard pane (made for 2.1.0), each in a fresh app start (an open menu cannot be
# closed by posted messages): <media>/frames/tools/tools-menu.png (the Tools menu open, 1920x1080), tool-dialog.png
# (Transpose with its dialog open, 1366x768) and fretboard.png (the Fretboard pane with a scale marked, 1920x1080).
# UI Automation Invoke only (no keys that need Ctrl or Shift). Run through run-on-desktop.ps1:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-release-tools.ps1 "-ScriptArguments:-ExePath '<exe>'"
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [string]$SongFile = 'Test Track 01.gp',
    [string]$ScaleName = 'Minor Pentatonic',
    [string]$ScaleRoot = 'C'
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$frames = Join-Path $Media 'frames/tools'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
$quietTemplate = Join-Path $Media 'settings-template-editor.json'
$settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

function Open-EditorWithSong {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File $SongFile
    Select-FirstNote
}

function Open-MenuLine {
    # Opens a menu-bar menu (UIA Expand) and returns the line elements of its pop-up.
    param([string]$Name)
    Open-MenuTitle -Name $Name
    Start-Sleep -Milliseconds 1200
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) {
            $window = $script:Automation::FromHandle($handle)
            return @($window.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem))))
        }
    }
    throw "The $Name menu did not open."
}

function Select-AllMusic {
    # Edit > Select all: a drag on the hidden desktop selects nothing, and the tool groups stay greyed without a selection.
    $line = @(Open-MenuLine -Name 'Edit' | Where-Object { $_.Current.Name -eq 'Select all' })[0]
    Invoke-Element -Element $line
    Start-Sleep -Milliseconds 900
}

# 1. The Tools menu open in the Editor, the groups visible.
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    Open-EditorWithSong
    Select-AllMusic
    Open-MenuLine -Name 'Tools' | Out-Null
    Save-Frame -Name 'tools-menu' -SettleMilliseconds 800 -MenusOnly | Out-Null
}

# 2. One tool dialog: everything selected, Tools > Transpose... opens its dialog.
# (it starts wide, because the Files toggle is hidden in a window of 1366 pixels, then narrows like capture-editor.ps1.)
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    Open-EditorWithSong
    [WindowShot]::MoveTo($script:MainHandle, $script:ParkX, $script:ParkY, 1366, 768)
    Start-Sleep -Milliseconds 1500
    $filesToggle = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Files panel')))) | Where-Object { -not $_.Current.IsOffscreen } | Select-Object -First 1
    if ($filesToggle) { Switch-ElementToggle -Element $filesToggle -On $false }
    Switch-ElementToggle -Element (Find-Element -Name 'Side panel') -On $true
    Start-Sleep -Milliseconds 1200
    Select-FirstNote
    Select-AllMusic
    # Since 2.2 the tools sit in one submenu per group: open each group until the tool's line shows in an open menu.
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    $groups = @(Open-MenuLine -Name 'Tools' | Where-Object { $_.Current.Name -and $_.Current.Name -ne 'Find a tool...' })
    $toolLine = $null
    foreach ($group in $groups) {
        try { $group.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() } catch { continue }
        Start-Sleep -Milliseconds 700
        $lines = foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) { $script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, $menuItem) }
        }
        $toolLine = @($lines | Where-Object { $_.Current.Name -eq 'Transpose...' }) | Select-Object -First 1
        if ($toolLine) { break }
        try { $group.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'collapse' }
    }
    if (-not $toolLine) { throw 'No Transpose line in the Tools menu.' }
    Invoke-Element -Element $toolLine
    Start-Sleep -Milliseconds 2500
    # Since 2.2 the dialog opens beside the window, so the picture is the dialog window itself.
    Start-Sleep -Milliseconds 800
    $dialog = @([WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle -and -not (Test-MenuWindow -Handle $_) })[0]
    if (-not $dialog) { throw 'The Transpose dialog did not open.' }
    $image = Get-WindowImage $dialog
    $image.Save((Join-Path $frames 'tool-dialog.png')); $image.Dispose()
}

# 3. The Fretboard pane with a scale marked.
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    Open-EditorWithSong
    Switch-ElementToggle -Element (Find-Element -Name 'Fretboard pane') -On $true
    Start-Sleep -Milliseconds 1500
    foreach ($pair in @(@('Fretboard scale root', $ScaleRoot), @('Fretboard scale', $ScaleName))) {
        $box = Find-Element -Name $pair[0]
        Expand-Element -Element $box
        Start-Sleep -Milliseconds 600
        # The list items are children of the combo box itself in the UI Automation tree.
        $named = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $pair[1])
        $listItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
        $item = $box.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.AndCondition ($named, $listItem)))
        if (-not $item) { throw "No list item '$($pair[1])' in $($pair[0])." }
        Select-Element -Element $item
        $box.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
        Start-Sleep -Milliseconds 800
    }
    Save-Frame -Name 'fretboard' -SettleMilliseconds 1000 | Out-Null
}

#Requires -Version 7
# Opens each Editor menu-bar menu (File ... Check), the right-click note menu and a track's "..." menu of a build, one fresh app start for
# each (a menu cannot be closed by posted keys), saves a picture of each open menu and checks that no problem window
# and no new problem log appears. Run through run-on-desktop.ps1:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-menus.ps1 -ScriptArguments "-Media '<media>' -ExePath '<exe>'"
# Frames: <media>/frames/menus/menu-<name>.png (1920x1080 by default).
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [string]$ExePath,
    [string]$SongFile = 'Test Track 01.gp',
    [int]$Width = 1920,
    [int]$Height = 1080,
    [ValidateSet('File', 'Edit', 'Note', 'Bar', 'Track', 'View', 'Play', 'Check', 'Right-click', 'Track strip')]
    [string[]]$Menu = @('File', 'Edit', 'Note', 'Bar', 'Track', 'View', 'Play', 'Check', 'Right-click', 'Track strip')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$frames = Join-Path $Media 'frames/menus'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
$logFolder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/logs'
$quietTemplate = Join-Path $Media 'settings-template-editor.json'
$settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

$script:Failed = 0

function Get-ProblemLogCount {
    if (-not (Test-Path -LiteralPath $logFolder)) { return 0 }
    return @(Get-ChildItem -LiteralPath $logFolder -Filter 'problem-*.txt').Count
}

function Get-OpenWindowSummary {
    # Menus (windows holding menu lines) and any other pop-up window (a problem window) of the app, by name.
    $menus = 0
    $others = @()
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        if (Test-MenuWindow -Handle $handle) { $menus++; continue }
        $name = $script:Automation::FromHandle($handle).Current.Name
        if ($name) { $others += $name }
    }
    return @{ Menus = $menus; Others = $others }
}

foreach ($name in $Menu) {
    $logsBefore = Get-ProblemLogCount
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width $Width -Height $Height -SettingsTemplate $quietTemplate -Scene {
        $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
        Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
        Start-Sleep -Milliseconds 1500
        try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
        Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
        Start-Sleep -Milliseconds 1000
        Open-DemoSong -File $SongFile
        Select-FirstNote
        if ($name -eq 'Right-click') {
            [EditorInput]::Key($script:MainHandle, $virtualKeyApps, 1000)
        } elseif ($name -eq 'Track strip') {
            # Checks the menu opens and is still open a second later. It cannot catch the menu closing when the keys go back to the music
            # (the 2.5.0 bug): on the hidden desktop the window never has the real keyboard, so the old build passes too.
            $button = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
            Invoke-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $button) | Where-Object { $_.Current.Name -like 'Menu of *' })[0]
            Start-Sleep -Milliseconds 1000
        } else {
            Open-MenuTitle -Name $name
            Start-Sleep -Milliseconds 1000
        }
        $summary = Get-OpenWindowSummary
        Save-Frame -Name "menu-$name" -SettleMilliseconds 500 -MenusOnly | Out-Null
        $opened = $summary.Menus -gt 0 -and $summary.Others.Count -eq 0
        if (-not $opened) { $script:Failed++ }
        Write-Output ("{0}: {1} (menus open: {2}; other windows: {3})" -f $name, $(if ($opened) { 'PASS' } else { 'FAIL' }), $summary.Menus, ($summary.Others -join ', '))
    }
    $newLogs = (Get-ProblemLogCount) - $logsBefore
    if ($newLogs -ne 0) { $script:Failed++ }
    Write-Output ("{0}: new problem logs: {1}" -f $name, $newLogs)
}
Write-Output "failed checks: $script:Failed"
if ($script:Failed -ne 0) { exit 1 }

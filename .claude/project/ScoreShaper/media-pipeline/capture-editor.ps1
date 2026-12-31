#Requires -Version 7
# Store pictures of the Editor: the right-click menu of a note with its Bar submenu open (1920x1080) and the guide
# picture of the Editor (1366x768, menu bar and Details panel). The picture of an open menu-bar menu comes from capture-menus.ps1. Run through
# run-on-desktop.ps1 so the window never reaches the screen:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-editor.ps1 -ScriptArguments "-Media '<media>' -ExePath '<exe>'"
# The song is the first generated demo song; keys and clicks are posted to the app's window on the hidden desktop only.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [string]$ExePath,
    [string]$SongFile = 'Test Track 01.gp'
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')

. (Join-Path $Pipeline 'editor-lib.ps1')

$frames = Join-Path $Media 'frames/editor'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
$quietTemplate = Join-Path $Media 'settings-template-editor.json'
# The Editor must stay silent while the scene moves the cursor.
$settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }

    # In a wide window the files panel has a text toggle ("Files") on the right; the song is opened from the panel's list.
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File $SongFile
    Select-FirstNote

    # The guide picture: 1366x768, the menu bar and the Details panel (the files panel hides itself in a window this narrow).
    [WindowShot]::MoveTo($script:MainHandle, $script:ParkX, $script:ParkY, 1366, 768)
    Start-Sleep -Milliseconds 1500
    $filesToggle = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Files panel')))) | Where-Object { -not $_.Current.IsOffscreen } | Select-Object -First 1
    if ($filesToggle) { Switch-ElementToggle -Element $filesToggle -On $false }
    Switch-ElementToggle -Element (Find-Element -Name 'Side panel') -On $true
    Start-Sleep -Milliseconds 1200
    Select-FirstNote
    Save-Frame -Name 'guide-editor' -SettleMilliseconds 800

    # The right-click menu of the note under the cursor (the menu key opens it at the cursor), with its Bar submenu. This
    # is last: a menu cannot be closed by posted keys or clicks; closing the window closes it.
    [WindowShot]::MoveTo($script:MainHandle, $script:ParkX, $script:ParkY, 1920, 1080)
    Start-Sleep -Milliseconds 1500
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel') -On $true
    Start-Sleep -Milliseconds 1200
    Select-FirstNote
    [EditorInput]::Key($script:MainHandle, $virtualKeyApps, 900)
    $barLine = Find-PopupElement -Name 'Bar' -TimeoutSeconds 10
    $barLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 800
    Save-Frame -Name 'editor-2-right-click-menu' -SettleMilliseconds 600 -MenusOnly
}

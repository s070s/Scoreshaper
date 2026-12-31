#Requires -Version 7
# Guide pictures of the piano roll (2.3.0): the roll alone and the split view (score above, roll below), both 1366x768.
# The view is chosen in the settings the session starts from (Editor.MusicView = Roll, then Split), so no key has to
# reach the roll. Run through run-on-desktop.ps1 so the window never reaches the screen:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-roll.ps1 -ScriptArguments "-Media '<media>' -ExePath '<exe>'"
# Frames land in <media>/frames/roll as guide-roll.png and guide-roll-split.png; copy them to release/images with the
# version in the name (guide-<version>-roll.png, guide-<version>-roll-split.png), as make-manual.ps1 requires.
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

$frames = Join-Path $Media 'frames/roll'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore

function Export-RollTemplate {
    # A settings file like the template, with the Editor silent, the roll's first-use tip already seen and the music view set.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$View)
    $path = Join-Path $Media "settings-template-roll-$($View.ToLowerInvariant()).json"
    $settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
    $settings['Editor'] = @{ HearEnteredNotes = $false; MusicView = $View; RollTipShown = $true; RollLaneShown = $true }
    $settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
    Write-Output $path
}

function Save-RollPicture {
    # Opens the demo song in the Editor, selects its first note and saves the 1366x768 window as one guide picture.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$View, [Parameter(Mandatory)][string]$Name)
    $template = Export-RollTemplate -View $View
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $template -Scene {
        $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
        Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
        Start-Sleep -Milliseconds 1500
        try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }

        Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
        Start-Sleep -Milliseconds 1000
        Open-DemoSong -File $SongFile
        # The score ("Music") is shown only in the split view; the roll alone has nothing for Select-FirstNote to click.
        if ($View -eq 'Split') { Select-FirstNote }

        [WindowShot]::MoveTo($script:MainHandle, $script:ParkX, $script:ParkY, 1366, 768)
        Start-Sleep -Milliseconds 1500
        $filesToggle = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Files panel')))) | Where-Object { -not $_.Current.IsOffscreen } | Select-Object -First 1
        if ($filesToggle) { Switch-ElementToggle -Element $filesToggle -On $false }
        Start-Sleep -Milliseconds 1200
        if ($View -eq 'Split') { Select-FirstNote }
        Save-Frame -Name $Name -SettleMilliseconds 1200
    }
}

Save-RollPicture -View 'Roll' -Name 'guide-roll'
Save-RollPicture -View 'Split' -Name 'guide-roll-split'

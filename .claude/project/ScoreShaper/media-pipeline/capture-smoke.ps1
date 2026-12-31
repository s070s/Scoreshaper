#Requires -Version 7
# Smoke test of a released build on the hidden desktop: it starts, the Editor opens a song, a typed fret shows in the
# status line, Save writes the file, and a second start reads the fret back. With -Demo only the start and the window
# title are checked. The song is a temp copy of the first demo song, never a real song.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-smoke.ps1 -ScriptArguments "-Media '<media>' -ExePath '<exe>' [-Demo]"
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [string]$ExePath,
    [switch]$Demo
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$frames = Join-Path $Media 'frames/smoke'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
$root = Join-Path $Media 'smoke-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$song = Join-Path $root 'Guitar Tabs/Smoke.gp'
Copy-Item -LiteralPath (Join-Path $Media 'songs/Guitar Tabs/Test Track 01.gp') -Destination $song
$quietTemplate = Join-Path $Media 'settings-template-editor.json'
$script:Failed = 0

function Report {
    param([string]$Label, [bool]$Passed)
    if (-not $Passed) { $script:Failed++ }
    Write-Output ('{0}: {1}' -f $Label, $(if ($Passed) { 'PASS' } else { 'FAIL' }))
}

function Get-StatusLine {
    # The text pieces of the Editor's status line, below the music.
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $pieces = @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object {
        $box = $_.Current.BoundingRectangle
        -not $box.IsEmpty -and $box.Top -gt $music.Bottom -and $box.Left -ge $music.Left - 20 -and $box.Left -lt $music.Right
    } | ForEach-Object { $_.Current.Name })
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

if ($Demo) {
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1366 -Height 768 -SettingsTemplate $quietTemplate -Scene {
        $title = $script:MainWindow.Current.Name
        Report "Demo starts and its window is named '$title'" ($title -like '*Demo*')
    }
} else {
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
        Report "Full starts, window '$($script:MainWindow.Current.Name)'" ($script:MainWindow.Current.Name -notlike '*Demo*')
        Open-EditorSong
        Report 'Editor opens the song' ((Get-StatusLine) -like '*Bar 1 of 80*')
        $before = (Get-Item -LiteralPath $song).LastWriteTimeUtc
        [EditorInput]::Key($script:MainHandle, 0x35, 1200)
        $status = Get-StatusLine
        Write-Output "status after typing 5: $status"
        Report 'Typed fret 5 shows in the status line' ($status -like '*fret 5*')
        Invoke-Element -Element (Find-Element -Name 'Save')
        # The song is in the songs folder, so Save asks first (the old version of this temp copy goes to the Recycle Bin).
        Start-Sleep -Milliseconds 1500
        Approve-Dialog -Answer 'Save over it' | Write-Output
        Start-Sleep -Milliseconds 3000
        Report 'Save wrote the file' ((Get-Item -LiteralPath $song).LastWriteTimeUtc -gt $before)
    }
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
        Open-EditorSong
        $status = Get-StatusLine
        Write-Output "status after reopen: $status"
        Report 'Reopened song reads back fret 5' ($status -like '*fret 5*')
    }
}
Write-Output "failed checks: $script:Failed"
if ($script:Failed -ne 0) { exit 1 }

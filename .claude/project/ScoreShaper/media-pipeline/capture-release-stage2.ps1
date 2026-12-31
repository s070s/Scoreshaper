#Requires -Version 7
# The four guide pictures of the Editor's stage 2 (made for 2.7.0), each in a fresh app start (an open menu cannot be closed by posted
# messages): <media>/frames/stage2/technique-menu.png (Note > Technique open, 1920x1080), kit-map.png (the Kit map window of the drum track),
# lyrics.png (the Lyrics window with words typed) and chord-box.png (the Chord box window with the shape of a typed name). A window picture is
# the window itself. UI Automation Invoke only (no keys that need Ctrl or Shift). Run through run-on-desktop.ps1:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-release-stage2.ps1 "-ScriptArguments:-ExePath '<exe>'"
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [string]$SongFile = 'Test Track 01.gp',
    [string]$DrumTrackPattern = 'Drum*',
    [string]$ChordName = 'Am',
    [string]$LyricsText = "Hel-lo and wel-come to the song`nWe play it all night long",
    [ValidateSet('Technique', 'Kit map', 'Lyrics', 'Chord box')]
    [string[]]$Picture = @('Technique', 'Kit map', 'Lyrics', 'Chord box')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$frames = Join-Path $Media 'frames/stage2'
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

function Get-MenuLine {
    # The line elements of every open menu window of the app.
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) { $script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, $menuItem) }
    }
}

function Open-MenuLine {
    # Opens a menu-bar menu and returns the lines of its pop-up.
    param([string]$Name)
    Open-MenuTitle -Name $Name
    Start-Sleep -Milliseconds 1200
    $lines = @(Get-MenuLine)
    if ($lines.Count -eq 0) { throw "The $Name menu did not open." }
    return $lines
}

function Select-DrumTrack {
    $button = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $strip = Find-Element -Name 'Track strip'
    $drums = @($strip.FindAll($script:Scope::Descendants, $button) | Where-Object { $_.Current.Name -like $DrumTrackPattern -and $_.Current.Name -notlike 'Menu of *' })
    if ($drums.Count -eq 0) { throw "No drum track button like '$DrumTrackPattern' in the track strip." }
    Invoke-Element -Element $drums[0]
    Start-Sleep -Milliseconds 1200
}

function Find-DialogHandle {
    # The window the app opened after the main window (not a menu or a tooltip).
    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 400
        $found = @([WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object {
                $_ -ne $script:MainHandle -and -not (Test-MenuWindow -Handle $_) -and $script:Automation::FromHandle($_).Current.Name })
        if ($found.Count -gt 0) { return $found[0] }
    }
    throw 'No window opened.'
}

function Save-DialogFrame {
    param([IntPtr]$Handle, [string]$Name)
    New-Item -ItemType Directory -Force -Path $frames | Out-Null
    $image = Get-WindowImage $Handle
    $size = "$($image.Width)x$($image.Height)"
    try { $image.Save((Join-Path $frames "$Name.png")) } finally { $image.Dispose() }
    Write-Output "frame $Name ($size)"
}

function Open-NoteLineWindow {
    # Note > <line>: invokes the line and returns the handle of the window that opens.
    param([string]$Line, [string]$MenuName = 'Note')
    $target = @(Open-MenuLine -Name $MenuName | Where-Object { $_.Current.Name -eq $Line })[0]
    if (-not $target) { throw "No '$Line' line in the $MenuName menu." }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 1500
    return (Find-DialogHandle)
}

function Close-DialogWindow {
    param([IntPtr]$Handle)
    try {
        $cancel = $script:Automation::FromHandle($Handle).FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Cancel')))
        if ($cancel) { Invoke-Element -Element $cancel }
    } catch { Write-Output "dialog not closed: $($_.Exception.Message)" }
}

function Find-DialogElement {
    # Several elements can carry one name (a label and its box): -Type picks the control type ('Edit', 'Button').
    param([IntPtr]$Handle, [string]$Name, [string]$Type = 'Button')
    $both = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::$Type)))
    $element = $script:Automation::FromHandle($Handle).FindFirst($script:Scope::Descendants, $both)
    if (-not $element) { throw "No '$Name' in the window." }
    return $element
}

function Invoke-Session {
    param([string]$Name, [scriptblock]$Scene)
    if ($Picture -notcontains $Name) { return }
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene $Scene
}

# 1. Note > Technique open, its groups showing (the last step of its session: an open menu stays open).
Invoke-Session -Name 'Technique' -Scene {
    Open-EditorWithSong
    # Edit > Select all: with a selection the groups of the submenu that need one are not greyed.
    $selectAll = @(Open-MenuLine -Name 'Edit' | Where-Object { $_.Current.Name -eq 'Select all' })[0]
    Invoke-Element -Element $selectAll
    Start-Sleep -Milliseconds 900
    $lines = @(Open-MenuLine -Name 'Note')
    $technique = @($lines | Where-Object { $_.Current.Name -eq 'Technique' })[0]
    if (-not $technique) { throw 'No Technique line in the Note menu.' }
    $technique.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 1200
    Save-Frame -Name 'technique-menu' -SettleMilliseconds 800 -MenusOnly | Out-Null
}

# 2. The Kit map window of the drum track (Track > Kit map...).
Invoke-Session -Name 'Kit map' -Scene {
    Open-EditorWithSong
    Select-DrumTrack
    $handle = Open-NoteLineWindow -Line 'Kit map…' -MenuName 'Track'
    Save-DialogFrame -Handle $handle -Name 'kit-map'
    Close-DialogWindow -Handle $handle
}

# 3. The Lyrics window with the first words typed (Note > Lyrics...).
Invoke-Session -Name 'Lyrics' -Scene {
    Open-EditorWithSong
    $handle = Open-NoteLineWindow -Line 'Lyrics…'
    $edit = $script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))
    $names = @($edit | ForEach-Object { "'$($_.Current.Name)'" }) -join ', '
    Write-Output "edit boxes: $names"
    $verse = @($edit | Where-Object { $_.Current.Name -like '*erse*' })[0]
    if (-not $verse) { throw "No Verse box among: $names" }
    Write-ElementValue -Element $verse -Value $LyricsText
    Start-Sleep -Milliseconds 1200
    Save-DialogFrame -Handle $handle -Name 'lyrics'
    Close-DialogWindow -Handle $handle
}

# 4. The Chord box window with a chord name typed and its shape drawn from the name (Note > Chord box...).
Invoke-Session -Name 'Chord box' -Scene {
    Open-EditorWithSong
    $handle = Open-NoteLineWindow -Line 'Chord box…'
    Write-ElementValue -Element (Find-DialogElement -Handle $handle -Name 'Chord name' -Type Edit) -Value $ChordName
    Start-Sleep -Milliseconds 600
    Invoke-Element -Element (Find-DialogElement -Handle $handle -Name 'From name')
    Start-Sleep -Milliseconds 1200
    Save-DialogFrame -Handle $handle -Name 'chord-box'
    Close-DialogWindow -Handle $handle
}

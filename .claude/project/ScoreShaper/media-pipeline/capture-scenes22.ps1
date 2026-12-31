#Requires -Version 7
# Scenes of the 2.2 videos (trailer, shorts, Editor how-tos): one fresh app session per scene in the dark theme, a frame
# of the window every ~150 ms while the scene's steps run, and scene.json with each frame's time and the pointer
# moves, clicks and keys (make-video22.ps1 draws the pointer, rings and key caps from them). Run through
# run-on-desktop.ps1, so the window never reaches the screen:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-scenes22.ps1 "-ScriptArguments:-ExePath '<exe>' -SongsRoot '<root>' [-Only 'a;b']"
# <root>\Guitar Tabs holds the demo songs (a temp copy of the owner's songs, never in git). Output: <media>\scenes22\<scene>.
# Keys with Ctrl or Shift cannot be posted to a hidden window, so those steps run their menu line or button and the key
# is logged for its key cap (the app has the same key for that line).
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [Parameter(Mandatory)][string]$SongsRoot,
    [string]$SongFile = 'Iron Maiden - Powerslave',
    # The track left on the sheet: the first whose name matches.
    [string]$KeepTrack = 'Guitar|Gtr|Murray|Smith|Iommi|Lead|Rhythm',
    [string]$Only = '',
    # The real run (scene real-run): <RunRoot>\Guitar Tabs holds the owner's clean songs; output goes to <RunRoot>\Practice Parts.
    [string]$RunRoot = '',
    [string]$RunPreset = 'Practice parts by section',
    [string]$RunSearch = 'by section'
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$scenesRoot = Join-Path $Media 'scenes22'
New-Item -ItemType Directory -Force -Path $scenesRoot | Out-Null
$darkTemplate = Join-Path $Media 'settings-template-dark.json'
$settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
$settings['Look'] = @{ Theme = 'Dark'; MainColour = 'ScoreShaperBlue'; Motion = 'FollowWindows' }
$settings['Editor'] = @{ HearEnteredNotes = $false; MuteHiddenTracks = $false; PlayLineIsBar = $true }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $darkTemplate -Encoding utf8NoBOM
# The filtered catalog: the catalog preset already chosen, songs in E minor with a Drop D guitar or bass only.
$catalogTemplate = Join-Path $Media 'settings-template-catalog.json'
$settings['PresetName'] = 'Catalog of all songs, no new song files'
$settings['Library']['Keys'] = 'E Minor'
$settings['Library']['Tunings'] = 'Drop D'
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $catalogTemplate -Encoding utf8NoBOM
$byMenuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
$virtualKey = @{ Right = 0x27; Left = 0x25; Up = 0x26; Down = 0x28; Home = 0x24; Escape = 0x1B; Enter = 0x0D }

# ---- Recording -------------------------------------------------------------------------------------------------

$script:SceneClock = [System.Diagnostics.Stopwatch]::new()
$script:SceneFrames = [System.Collections.Generic.List[object]]::new()
$script:SceneEvents = [System.Collections.Generic.List[object]]::new()
$script:SceneFolder = ''

function Start-Scene([string]$Folder) {
    $script:SceneFolder = $Folder
    Remove-Item -LiteralPath $Folder -Recurse -Force -ErrorAction Ignore
    New-Item -ItemType Directory -Force -Path $Folder | Out-Null
    $script:SceneFrames.Clear()
    $script:SceneEvents.Clear()
    $script:SceneClock.Restart()
    $script:SceneRecording = $true
}

# While a press runs (capture-lib Invoke-OffThread) a recording scene keeps taking frames: the app's reaction is filmed.
$script:SceneRecording = $false
$script:WhileUiaWaits = { if ($script:SceneRecording) { Add-SceneFrame } else { Start-Sleep -Milliseconds 10 } }

function Add-SceneFrame {
    # The window with its open pop-ups (menus, drop-downs, dialogs) drawn where they are.
    $milliseconds = $script:SceneClock.ElapsedMilliseconds
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    $frame = Get-WindowImage $script:MainHandle
    if (-not $frame) { return }
    $graphics = [System.Drawing.Graphics]::FromImage($frame)
    try {
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            if ($handle -eq $script:MainHandle) { continue }
            $popupBox = [WindowShot]::Bounds($handle)
            $popup = Get-WindowImage $handle
            if (-not $popup) { continue }
            try {
                $popup.MakeTransparent([System.Drawing.Color]::FromArgb(0, 0, 0))
                $graphics.DrawImage($popup, $popupBox.Left - $windowBox.Left, $popupBox.Top - $windowBox.Top)
            } finally { $popup.Dispose() }
        }
        $name = '{0:D6}.png' -f ($script:SceneFrames.Count + 1)
        $frame.Save((Join-Path $script:SceneFolder $name), [System.Drawing.Imaging.ImageFormat]::Png)
        $script:SceneFrames.Add([ordered]@{ file = $name; ms = $milliseconds })
    } finally {
        $graphics.Dispose()
        $frame.Dispose()
    }
}

function Wait-Scene([int]$Milliseconds) {
    # Frames for this long (each frame takes ~100-200 ms to take and save).
    $until = $script:SceneClock.ElapsedMilliseconds + $Milliseconds
    do { Add-SceneFrame } while ($script:SceneClock.ElapsedMilliseconds -lt $until)
}

function Get-WindowBox([System.Windows.Automation.AutomationElement]$Element) {
    $box = $Element.Current.BoundingRectangle
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    return @([int]($box.Left - $windowBox.Left), [int]($box.Top - $windowBox.Top), [int]$box.Width, [int]$box.Height)
}

function Add-PointerTo([int[]]$Box, [switch]$Click) {
    $x = $Box[0] + [int]($Box[2] / 2)
    $y = $Box[1] + [int]($Box[3] / 2)
    $script:SceneEvents.Add([ordered]@{ ms = $script:SceneClock.ElapsedMilliseconds; kind = 'move'; x = $x; y = $y })
    Wait-Scene 450
    if ($Click) { $script:SceneEvents.Add([ordered]@{ ms = $script:SceneClock.ElapsedMilliseconds; kind = 'click'; x = $x; y = $y; box = $Box }) }
}

function Invoke-SceneElement([System.Windows.Automation.AutomationElement]$Element, [int]$After = 900) {
    # The pointer goes to the element, clicks it (UI Automation does the real work), and the scene goes on.
    Add-PointerTo -Box (Get-WindowBox $Element) -Click
    try { Invoke-Element -Element $Element } catch {
        try { Switch-ElementToggle -Element $Element } catch { Select-Element -Element $Element }
    }
    Wait-Scene $After
}

function Add-SceneKey([string]$Text) {
    $script:SceneEvents.Add([ordered]@{ ms = $script:SceneClock.ElapsedMilliseconds; kind = 'key'; text = $Text })
}

function Send-SceneKey([string]$Name, [int]$After = 350) {
    Add-SceneKey $Name
    [EditorInput]::Key($script:MainHandle, $virtualKey[$Name], 60)
    Wait-Scene $After
}

function Send-SceneText([string]$Text) {
    foreach ($character in $Text.ToCharArray()) {
        [EditorInput]::Key($script:MainHandle, [int][char]([string]$character).ToUpperInvariant(), 40)
        Add-SceneFrame
    }
}

function Save-Scene {
    $script:SceneRecording = $false
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    $scene = [ordered]@{ width = $windowBox.Right - $windowBox.Left; height = $windowBox.Bottom - $windowBox.Top; frames = $script:SceneFrames; events = $script:SceneEvents }
    $scene | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $script:SceneFolder 'scene.json') -Encoding utf8NoBOM
    [Console]::WriteLine("scene $(Split-Path $script:SceneFolder -Leaf): $($script:SceneFrames.Count) frames, $($script:SceneClock.ElapsedMilliseconds) ms")
}

# ---- App steps -------------------------------------------------------------------------------------------------

function Open-SceneEditor {
    # Editor rail, the first song of the files panel (or -SongFile), cursor on the first note, pointer out of the music.
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Verbose 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    $treeItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::TreeItem)
    $songs = @($script:MainWindow.FindAll($script:Scope::Descendants, $treeItem) | Where-Object { $_.Current.Name -match '\.(gp|gp5|gp4|gpx)$' })
    $song = if ($SongFile) { @($songs | Where-Object { $_.Current.Name -like "$SongFile*" })[0] } else { $songs[0] }
    if (-not $song) { throw 'No song in the files panel.' }
    Open-DemoSong -File $song.Current.Name
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel') -On $false
    Start-Sleep -Milliseconds 800
    Show-OnlyTrack
    Select-FirstNote
}

function Show-OnlyTrack([string]$Pattern = $KeepTrack, [switch]$All) {
    # One guitar track on the sheet (the others still sound): five staves of one bar each says nothing in a video.
    $strip = Find-Element -Name 'Track strip'
    $named = { param($name) New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $name) }
    $boxes = @($strip.FindAll($script:Scope::Descendants, (& $named 'Show')))
    # Each track's name: the first named element next to its Show box that is not one of the strip's own buttons.
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $buttons = @(foreach ($box in $boxes) {
        $walker.GetParent($box).FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) |
            Where-Object { $_.Current.Name -and $_.Current.Name -notin 'Show', 'Mute', 'Solo', 'Track menu', '...', 'M', 'S' } | Select-Object -First 1
    })
    $keep = 0
    for ($index = 0; $index -lt $buttons.Count; $index++) { if ($buttons[$index].Current.Name -match $Pattern) { $keep = $index; break } }
    for ($index = 0; $index -lt $boxes.Count; $index++) {
        $shown = if ($All) { $index -lt $buttons.Count -and $buttons[$index].Current.Name -match $Pattern } else { $index -eq $keep }
        Switch-ElementToggle -Element $boxes[$index] -On $shown
    }
    Start-Sleep -Milliseconds 1200
    if ($keep -lt $buttons.Count) { try { Invoke-Element -Element $buttons[$keep] } catch { Write-Verbose 'label only' }; Start-Sleep -Milliseconds 600 }
}

function Get-MenuLines {
    $lines = foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) { $script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, $byMenuItem) }
    }
    return @($lines)
}

function Invoke-SceneMenuLine([string]$Menu, [string]$Line, [string]$Group = '', [string]$Key = '') {
    # Shows the menu opening (the pointer goes to its title), then runs the line; a group opens its submenu first.
    $title = Find-Element -Name "$Menu menu"
    Add-PointerTo -Box (Get-WindowBox $title) -Click
    Open-MenuTitle -Name $Menu
    Wait-Scene 700
    if ($Group) {
        $groupLine = @(Get-MenuLines | Where-Object { $_.Current.Name -eq $Group })[0]
        Add-PointerTo -Box (Get-WindowBox $groupLine)
        $groupLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Wait-Scene 600
    }
    $found = @(Get-MenuLines | Where-Object { $_.Current.Name -eq $Line -and [bool]$_.GetCurrentPropertyValue($script:Automation::IsInvokePatternAvailableProperty) })[0]
    if (-not $found) { throw "No line '$Line' in the $Menu menu." }
    Add-PointerTo -Box (Get-WindowBox $found) -Click
    if ($Key) { Add-SceneKey $Key }
    $found.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Move-DialogIntoView
    Wait-Scene 900
}

function Move-DialogIntoView {
    # A tool or question window opens at the main window's right edge, outside the recorded picture: it is moved over the
    # right part of the window (where the Details panel is), as a buyer with a smaller screen sees it.
    Start-Sleep -Milliseconds 500
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    $windowWidth = $windowBox.Right - $windowBox.Left
    $windowHeight = $windowBox.Bottom - $windowBox.Top
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $window = $script:Automation::FromHandle($handle)
        if ($window.Current.ControlType -ne [System.Windows.Automation.ControlType]::Window -or -not $window.Current.Name) { continue }
        $box = [WindowShot]::Bounds($handle)
        $width = [math]::Min($box.Right - $box.Left, $windowWidth - 80)
        $height = [math]::Min($box.Bottom - $box.Top, $windowHeight - 160)
        [WindowShot]::MoveTo($handle, $windowBox.Left + $windowWidth - $width - 40, $windowBox.Top + 120, $width, $height)
    }
}

function Select-SceneChoice([string]$BoxName, [string]$Choice, [System.Windows.Automation.AutomationElement]$Root = $script:MainWindow) {
    # The drop-down itself (its label is a text of the same name).
    $comboCondition = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $BoxName)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox)))
    $box = @($Root.FindAll($script:Scope::Descendants, $comboCondition) | Where-Object { -not $_.Current.IsOffscreen })[0]
    if (-not $box) { throw "No drop-down '$BoxName'." }
    Add-PointerTo -Box (Get-WindowBox $box) -Click
    Expand-Element -Element $box
    Wait-Scene 600
    # The exact name first, else the first that starts with it ("70" for "70 %").
    $listItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $items = @($box.FindAll($script:Scope::Descendants, $listItem))
    $item = @($items | Where-Object { $_.Current.Name -eq $Choice })[0]
    if (-not $item) { $item = @($items | Where-Object { $_.Current.Name -like "$Choice*" })[0] }
    if (-not $item) { throw "No choice '$Choice' in $BoxName (choices: $((@($items | Select-Object -First 12 | ForEach-Object { $_.Current.Name })) -join ', '))." }
    try { Show-ElementInView -Element $item } catch { Write-Verbose 'in view' }
    Wait-Scene 300
    Add-PointerTo -Box (Get-WindowBox $item) -Click
    Select-Element -Element $item
    try { $box.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'collapse' }
    Wait-Scene 800
}

function Find-Visible([string]$Name) {
    $named = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)
    return @($script:MainWindow.FindAll($script:Scope::Descendants, $named) | Where-Object { -not $_.Current.IsOffscreen })[0]
}

# ---- Scenes ----------------------------------------------------------------------------------------------------

$scenes = [ordered]@{
    'sheet-play' = {
        Wait-Scene 600
        Invoke-SceneElement (Find-Visible 'Play') -After 6000
        Invoke-SceneElement (Find-Visible 'Stop playing') -After 400
    }
    'longer-note' = {
        # Bar 2 of Powerslave is sixteenths: its first note made a quarter, then a whole note, pushes the bar and ties over the bar line.
        Invoke-SceneElement (Find-Visible 'Transport next bar') -After 900
        Invoke-SceneElement (Find-Visible 'Quarter') -After 1600
        Invoke-SceneElement (Find-Visible 'Whole') -After 2200
    }
    'chord-note' = {
        # The power chord at the end of bar 2 (3 on string 6, 5 on string 5): its low note moved up an octave to another string.
        Invoke-SceneElement (Find-Visible 'Transport next bar') -After 500
        Invoke-SceneElement (Find-Visible 'Transport next bar') -After 500
        Invoke-SceneElement (Find-Visible 'Transport previous beat') -After 900
        # Up to the chord's lowest note (the cursor stays on the string it was on; the panel's String box is empty off a note).
        foreach ($step in 1..5) {
            $stringBox = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'String'))) |
                Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Edit })[0]
            if ($stringBox -and $stringBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value) { break }
            Send-SceneKey 'Up' -After 400
        }
        Select-SceneChoice 'Octave' '4'
        Wait-Scene 1200
    }
    'tracks-drums' = {
        Invoke-SceneMenuLine -Menu 'Track' -Line 'Add track...' -Key 'Ctrl+Shift+Insert'
        $dialogWindow = [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle } | Select-Object -First 1
        $dialog = $script:Automation::FromHandle($dialogWindow)
        Select-SceneChoice 'Instrument' 'Drums' -Root $dialog
        $ok = $dialog.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Add')))
        if (-not $ok) { $ok = $dialog.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'OK'))) }
        Invoke-SceneElement $ok -After 1500
        Show-OnlyTrack -Pattern '^Drums'
        Wait-Scene 600
        foreach ($key in 'Down', 'Down') { Send-SceneKey $key }
        Add-SceneKey '1'; [EditorInput]::Key($script:MainHandle, 0x31, 60); Wait-Scene 500
        Send-SceneKey 'Right'
        Add-SceneKey '1'; [EditorInput]::Key($script:MainHandle, 0x31, 60); Wait-Scene 700
        $mutes = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Mute'))) | Where-Object { -not $_.Current.IsOffscreen })
        $solos = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Solo'))) | Where-Object { -not $_.Current.IsOffscreen })
        if ($mutes.Count -gt 1) { Invoke-SceneElement $mutes[1] -After 700 }
        if ($solos.Count -gt 0) { Invoke-SceneElement $solos[0] -After 1200 }
    }
    'zoom' = {
        Wait-Scene 500
        foreach ($step in 1..5) { Invoke-SceneElement (Find-Visible 'Zoom out') -After 350 }
        Wait-Scene 900
        Invoke-SceneElement (Find-Visible 'Fit width') -After 1500
    }
    'key-scale' = {
        Invoke-SceneElement (Find-Visible 'Side panel') -After 600
        Select-SceneChoice 'Key' 'E'
        Select-SceneChoice 'Major/minor' 'Minor'
        Invoke-SceneElement (Find-Visible 'Fretboard pane') -After 900
        $scale = Find-Element -Name 'Fretboard scale'
        Add-PointerTo -Box (Get-WindowBox $scale) -Click
        Expand-Element -Element $scale
        Wait-Scene 900
        $items = @($scale.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))))
        foreach ($index in 8, 16, 24, 32, 40) {
            if ($index -lt $items.Count) { try { Show-ElementInView -Element $items[$index] } catch { Write-Verbose 'scroll' }; Wait-Scene 350 }
        }
        $pick = @($items | Where-Object { $_.Current.Name -eq 'Natural Minor' })[0]
        if ($pick) { Show-ElementInView -Element $pick; Wait-Scene 300; Add-PointerTo -Box (Get-WindowBox $pick) -Click; Select-Element -Element $pick }
        try { $scale.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'collapse' }
        Wait-Scene 1200
    }
    'play-loop' = {
        Invoke-SceneMenuLine -Menu 'Edit' -Line 'Select all' -Key 'Ctrl+A'
        Invoke-SceneElement (Find-Visible 'Loop') -After 400
        Add-SceneKey 'F4'
        Invoke-SceneElement (Find-Visible 'Metronome') -After 400
        Add-SceneKey 'F12'
        Invoke-SceneElement (Find-Visible 'Count-in') -After 400
        Add-SceneKey 'F11'
        Invoke-SceneMenuLine -Menu 'Play' -Line 'Play selection' -Key 'Ctrl+Space'
        Wait-Scene 5000
        Select-SceneChoice 'Speed' '70'
        Wait-Scene 4000
        Invoke-SceneElement (Find-Visible 'Stop playing') -After 400
    }
    'find-tool' = {
        Invoke-SceneMenuLine -Menu 'Edit' -Line 'Select all' -Key 'Ctrl+A'
        Invoke-SceneMenuLine -Menu 'Tools' -Line 'Find a tool...' -Key 'Ctrl+Q'
        Wait-Scene 500
        Send-SceneText 'strum'
        Wait-Scene 600
        Send-SceneKey 'Enter' -After 0
        Move-DialogIntoView
        Wait-Scene 2500
        Send-SceneKey 'Escape' -After 600
    }
    'chord-progression' = {
        # Bar 2 (4/4) of the guitar selected; four chords in it (I-V-vi-IV, the tool's default rows), shown while the dialog is open.
        Invoke-SceneElement (Find-Visible 'Transport next bar') -After 600
        Invoke-SceneMenuLine -Menu 'Bar' -Line 'Select bar'
        Invoke-SceneMenuLine -Menu 'Tools' -Line 'Chord progression...' -Group 'Generate'
        Wait-Scene 1500
        $dialogWindow = [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle -and -not (Test-MenuWindow -Handle $_) } | Select-Object -First 1
        $dialog = $script:Automation::FromHandle($dialogWindow)
        $perBar = $dialog.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.AndCondition (
            (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Chords per bar')),
            (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))))
        if ($perBar) { Add-PointerTo -Box (Get-WindowBox $perBar) -Click; Write-ElementValue -Element $perBar -Value '4'; Add-SceneKey '4' }
        Wait-Scene 3000
        $ok = $dialog.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'OK')))
        Invoke-SceneElement $ok -After 1800
    }
    'my-scales' = {
        # The Fretboard pane, My scales: a blues scale made from 12 tick boxes (b3, 4, b5, 5, b7 above the root) and saved.
        Invoke-SceneElement (Find-Visible 'Fretboard pane') -After 900
        Invoke-SceneElement (Find-Visible 'My scales') -After 0
        Move-DialogIntoView
        Wait-Scene 900
        # By its title: a tool tip is a window of the app too.
        $dialog = [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle } |
            ForEach-Object { $script:Automation::FromHandle($_) } | Where-Object { $_.Current.Name -eq 'My scales' } | Select-Object -First 1
        if (-not $dialog) { throw 'The My scales window did not open.' }
        $nameBox = $dialog.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Scale name')))
        Add-PointerTo -Box (Get-WindowBox $nameBox) -Click
        Write-ElementValue -Element $nameBox -Value 'Blues'
        Wait-Scene 600
        $boxes = @($dialog.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox))))
        foreach ($semitone in 3, 5, 6, 7, 10) {
            if ($semitone -le $boxes.Count) { Invoke-SceneElement $boxes[$semitone - 1] -After 250 }
        }
        Wait-Scene 600
        Invoke-SceneElement ($dialog.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Save')))) -After 1500
        Invoke-SceneElement ($dialog.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Close')))) -After 900
        $scale = Find-Element -Name 'Fretboard scale'
        Add-PointerTo -Box (Get-WindowBox $scale) -Click
        Expand-Element -Element $scale
        Wait-Scene 900
        $pick = @($scale.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -like '*Blues*' })[-1]
        if ($pick) { Show-ElementInView -Element $pick; Wait-Scene 400; Add-PointerTo -Box (Get-WindowBox $pick) -Click; Select-Element -Element $pick }
        try { $scale.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'collapse' }
        Wait-Scene 1500
    }
    'band' = {
        # Guitar, bass and drums on the sheet (the store picture of the Editor), a moment of playing.
        Show-OnlyTrack -Pattern 'Dave Murray|Steve Harris|Nicko McBrain' -All
        Wait-Scene 1200
        Invoke-SceneElement (Find-Visible 'Play') -After 4000
        Invoke-SceneElement (Find-Visible 'Stop playing') -After 800
    }
    'skip-message' = {
        Invoke-SceneMenuLine -Menu 'Edit' -Line 'Select all' -Key 'Ctrl+A'
        Invoke-SceneMenuLine -Menu 'Tools' -Line 'Transpose Diatonically...' -Group 'Pitch'
        Wait-Scene 1500
        $dialogWindow = [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle -and -not (Test-MenuWindow -Handle $_) } | Select-Object -First 1
        $ok = $script:Automation::FromHandle($dialogWindow).FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'OK')))
        Invoke-SceneElement $ok -After 3000
    }
}

function Get-SongNameOfRow([System.Windows.Automation.AutomationElement]$Row) {
    # A row is named "<song file>, <parts>, ..."; a song name may hold commas itself, so it ends at the first ", " after an extension.
    if ($Row.Current.Name -match '^(.*?\.[A-Za-z0-9]{2,8}), ') { return $Matches[1] }
    return ($Row.Current.Name -split ',')[0]
}

$runScene = {
    # The Start page: the tab folder, the preset, Process; the whole run with its timer (a frame a second after the
    # first seconds); the finished list; one part opened and played.
    Wait-Scene 1200
    Add-PointerTo -Box (Get-WindowBox (Find-Element -AutomationId 'SongsFolderBox'))
    Wait-Scene 500
    if ($script:RunShowsLibrary) {
        # The filters (key and tuning) come with the settings this run starts from; All settings > Library shows them.
        Add-PointerTo -Box (Get-WindowBox (Find-Element -AutomationId 'SettingsButton')) -Click
        Open-SettingsPage -Page 'Library' | Out-Null
        Wait-Scene 3500
        Add-PointerTo -Box (Get-WindowBox (Find-Element -Name 'Done')) -Click
        Close-SettingsPage
        Wait-Scene 800
    }
    if (-not $script:RunSkipsPreset) {
    $button = Find-Element -AutomationId 'PresetButton'
    Add-PointerTo -Box (Get-WindowBox $button) -Click
    $button.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Wait-Scene 700
    $searchBox = Find-PopupElement -AutomationId 'PresetSearchBox'
    Write-ElementValue -Element $searchBox -Value $RunSearch
    Wait-Scene 800
    Add-PointerTo -Box (Get-WindowBox (Find-PopupElement -Name $RunPreset)) -Click
    Send-EnterKey -Element $searchBox
    Wait-Scene 900
    Approve-Dialog
    }
    $process = Find-Element -Name 'Process'
    Add-PointerTo -Box (Get-WindowBox $process) -Click
    Invoke-Element -Element $process
    $runStart = $script:SceneClock.ElapsedMilliseconds
    $title = $null
    while ($true) {
        $title = (Find-Element -AutomationId 'CardTitleText').Current.Name
        if ($title -match '^(?!Making).* from [\d,]+ songs?') { break }
        if ($script:SceneClock.ElapsedMilliseconds - $runStart -gt 30 * 60 * 1000) { throw 'The run took over 30 minutes.' }
        Approve-Dialog -Answer 'Continue' | Out-Null
        Add-SceneFrame
        if ($script:SceneClock.ElapsedMilliseconds - $runStart -gt 8000) { Start-Sleep -Milliseconds 800 }
    }
    $script:SceneEvents.Add([ordered]@{ ms = $script:SceneClock.ElapsedMilliseconds; kind = 'mark'; text = "run done: $title" })
    Wait-Scene 1500
    Approve-Dialog -Answer 'OK' | Out-Null
    Wait-Scene 1500
    if (-not $script:RunOpensPart) { return }
    $song = @(Get-ResultRow)[0]
    $songName = Get-SongNameOfRow $song
    $expander = try { Find-Element -Name "Show or hide the parts of $songName" -TimeoutSeconds 2 } catch { $null }
    if ($expander) { Invoke-SceneElement $expander -After 900 }
    $part = @(Get-ResultRow | Where-Object { $_.Current.Name.StartsWith("$songName, part ") })[0]
    if (-not $part) { $part = $song }
    Add-PointerTo -Box (Get-WindowBox $part) -Click
    Select-Element -Element $part
    Wait-Scene 900
    $script:SceneEvents.Add([ordered]@{ ms = $script:SceneClock.ElapsedMilliseconds; kind = 'mark'; text = "part: $($part.Current.Name)" })
    if (-not $script:RunPlaysPart) { Wait-Scene 3000; return }
    Invoke-SceneElement (Find-Element -Name 'Play') -After 7000
    try { Invoke-SceneElement (Find-Element -Name 'Stop' -TimeoutSeconds 0) -After 600 } catch { Write-Verbose 'the part had ended' }
}

# The how-to runs: preset, its search words, the input folder under the songs root, the output folder, whether the
# first song's part is opened; Root 'run' = the owner's library (-RunRoot), else the four demo songs (-SongsRoot).
$presetRuns = @{
    'run-retune' = @{ Preset = 'Songs retuned to Drop D'; Search = 'Drop D'; Input = 'My Tabs'; Output = 'Drop D'; Opens = $true }
    'run-transpose' = @{ Preset = 'Songs moved to C Major'; Search = 'C Major'; Input = 'My Tabs'; Output = 'C Major'; Opens = $true }
    'run-midi-to-tab' = @{ Preset = 'Whole songs as Guitar Pro files'; Search = 'Guitar Pro files'; Input = 'MIDI Songs'; Output = 'Guitar Pro Tabs'; Opens = $true }
    'run-slow-down' = @{ Preset = 'Practice loops of 4 bars at 70, 85 and 100 percent speed'; Search = '70, 85'; Input = 'Guitar Tabs'; Output = 'Practice Loops'; Opens = $true }
    'run-print' = @{ Preset = 'Printable practice sheets, one per instrument'; Search = 'sheets, one per'; Input = 'Guitar Tabs'; Output = 'Sheets'; Opens = $true }
    'run-catalog' = @{ Preset = 'Catalog of all songs, no new song files'; Search = 'Catalog'; Input = 'Guitar Tabs'; Output = 'Catalog'; Opens = $false; Root = 'run' }
    'run-catalog-filtered' = @{ Preset = 'Catalog of all songs, no new song files'; Search = 'Catalog'; Input = 'Guitar Tabs'; Output = 'Catalog'; Opens = $false; Root = 'run'
        Template = $catalogTemplate; SkipsPreset = $true; ShowsLibrary = $true }
}

$names = if ($Only) { $Only -split ';' } else { @($scenes.Keys) }
foreach ($name in $names) {
    $frames = Join-Path $scenesRoot $name
    if ($name -eq 'real-run' -or $presetRuns.ContainsKey($name)) {
        $run = if ($name -eq 'real-run') { @{ Preset = $RunPreset; Search = $RunSearch; Input = 'Guitar Tabs'; Output = 'Practice Parts'; Opens = $true; Plays = $true; Root = 'run' } } else { $presetRuns[$name] }
        $RunPreset = $run.Preset
        $RunSearch = $run.Search
        $script:RunOpensPart = $run.Opens
        $script:RunPlaysPart = [bool]$run['Plays']
        $script:RunSkipsPreset = [bool]$run['SkipsPreset']
        $script:RunShowsLibrary = [bool]$run['ShowsLibrary']
        $template = if ($run['Template']) { $run.Template } else { $darkTemplate }
        $root = if ($run['Root'] -eq 'run') { $RunRoot } else { $SongsRoot }
        try {
            Invoke-CaptureSession -Media $Media -FrameFolder (Join-Path $Media 'frames/scenes22') -ExePath $ExePath -SongsRoot $root -StartTimeoutSeconds 300 `
                -InputFolder "T:\$($run.Input)" -OutputFolder "T:\$($run.Output)" -Width 1936 -Height 1168 -SettingsTemplate $template -Scene {
                $script:AppProcess.PriorityClass = [Diagnostics.ProcessPriorityClass]::Normal
                Start-Scene $frames
                & $runScene
                Save-Scene
            }
        } catch {
            Add-Content -LiteralPath (Join-Path $Media 'scenes22-errors.log') -Value "scene $name FAILED: $($_.Exception.Message) at $($_.InvocationInfo.ScriptLineNumber)"
            if ($script:SceneFrames.Count -gt 0) { Save-Scene }
        }
        continue
    }
    try {
        Invoke-CaptureSession -Media $Media -FrameFolder (Join-Path $Media 'frames/scenes22') -ExePath $ExePath -SongsRoot $SongsRoot -Width 1936 -Height 1168 -SettingsTemplate $darkTemplate -Scene {
            Open-SceneEditor
            Start-Scene $frames
            & $scenes[$name]
            Save-Scene
        }
    } catch {
        Add-Content -LiteralPath (Join-Path $Media 'scenes22-errors.log') -Value "scene $name FAILED: $($_.Exception.Message) at $($_.InvocationInfo.ScriptLineNumber)"
        if ($script:SceneFrames.Count -gt 0) { Save-Scene }
    }
}

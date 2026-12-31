#Requires -Version 7
# Live look at the Editor's stage 3 voices on the hidden desktop. The script writes five songs with the app's own alphaTex import and Guitar Pro writer
# (ed3-songs: one voice and four voices, each on 4 and 40 bars, and Menu.gp, 4 bars, two tracks, one voice), opens each in one app start and saves the
# pictures; then Menu.gp is used for the voice lines of the Bar, Edit and View menus (UI Automation Invoke and posted clicks only, never SendInput).
# Every line is one PASS (the app lives and its undo count rose, or the picture changed for a View switch) or FAIL line; the run goes on after a FAIL and
# ends with exit 1 when any failed. Keys that need Ctrl or Alt (Ctrl+Alt+1-4) cannot be posted and are not tried.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-ed3-voices.ps1 "-ScriptArguments:-ExePath '<exe>' [-Dark]"
# Pictures: <media>/frames/ed3-voices/<theme>-*.png.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [switch]$Dark,
    # Looks: the pictures and the View switches only; Menu: the Bar and Edit lines only; All: both.
    [ValidateSet('All', 'Looks', 'Menu')][string]$Part = 'All'
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$theme = if ($Dark) { 'dark' } else { 'light' }
$frames = Join-Path $Media 'frames/ed3-voices'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter "$theme-*.png" -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'ed3-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null

$baseTemplate = if ($Dark) { 'settings-template-dark.json' } else { 'settings-template.json' }
$quietTemplate = Join-Path $Media "settings-template-ed3-$theme.json"
$settings = Get-Content -LiteralPath (Join-Path $Media $baseTemplate) -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

$script:Results = [System.Collections.Generic.List[object]]::new()

function Add-Result {
    param([string]$Step, [bool]$Passed, [string]$Detail = '')
    $script:Results.Add([pscustomobject]@{ Step = $Step; Passed = $Passed })
    $script:LastPassed = $Passed
    Write-Output ('RESULT {0}: {1}{2}' -f $Step, $(if ($Passed) { 'PASS' } else { 'FAIL' }), $(if ($Detail) { " ($Detail)" } else { '' }))
}

# ---- the songs ------------------------------------------------------------------------------------------------------------------------------------

function Get-VoiceBar {
    # One bar of voice 1 to 4 (alphaTex, fret.string); voice 4 has a whole-bar rest in every fourth bar.
    param([int]$Voice, [int]$Bar)
    $step = $Bar % 4
    switch ($Voice) {
        1 { return ':4 (5.1 5.3) 7.1 8.1 7.1' }
        2 { return ':4 5.4 5.4 7.4 5.4' }
        3 { return ':2 5.5 7.5' }
        4 { if ($step -eq 3) { return ':1 r' } else { return ':8 5.6 5.6 7.6 5.6 5.6 5.6 7.6 5.6' } }
    }
}

function Get-TrackText {
    param([string]$Name, [int]$Bars, [int]$Voices)
    $text = "\track ""$Name"" \instrument 25"
    foreach ($voice in 1..$Voices) {
        if ($voice -gt 1) { $text += ' \voice' }
        $barTexts = foreach ($bar in 0..($Bars - 1)) {
            $marker = if ($voice -eq 1 -and $bar % 10 -eq 0) { "\section ""Part $([int]($bar / 10) + 1)"" " } else { '' }
            $marker + (Get-VoiceBar -Voice $voice -Bar $bar)
        }
        $text += ' ' + ($barTexts -join ' | ') + ' |'
    }
    return $text
}

function Write-DemoSong {
    param([string]$Name, [int]$Bars, [int]$Voices, [bool]$WithRhythm = $false)
    $lines = @("\title ""$Name"" \tempo 100 .", (Get-TrackText -Name 'Guitar' -Bars $Bars -Voices $Voices))
    if ($WithRhythm) {
        $rhythmBars = foreach ($bar in 0..($Bars - 1)) { ':4 3.5 3.5 5.6 3.5' }
        $lines += "\track ""Rhythm"" \instrument 25 $($rhythmBars -join ' | ') |"
    }
    $score = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex(($lines -join "`n"))
    $bytes = [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($score)
    [System.IO.File]::WriteAllBytes((Join-Path $root "Guitar Tabs/$Name.gp"), $bytes)
    Write-Output "song $Name.gp: $($score.MasterBars.Count) bars, $($score.Tracks.Count) tracks"
}

$libraryFolder = Split-Path -Parent $ExePath
Add-Type -Path (Join-Path $libraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $libraryFolder 'GuitarProWizard.Core.dll')
$demoSongs = @(
    @{ Name = 'V1-04'; Bars = 4; Voices = 1 }, @{ Name = 'V1-40'; Bars = 40; Voices = 1 },
    @{ Name = 'V4-04'; Bars = 4; Voices = 4 }, @{ Name = 'V4-40'; Bars = 40; Voices = 4 })
foreach ($demo in $demoSongs) { Write-DemoSong -Name $demo.Name -Bars $demo.Bars -Voices $demo.Voices }
Write-DemoSong -Name 'Menu' -Bars 4 -Voices 1
Write-DemoSong -Name 'Tracks' -Bars 4 -Voices 1 -WithRhythm $true

# A MIDI file with a long note (C4, a whole bar) that sounds on under two later notes (E4, G4): Split into voices has something to do.
$overlapBytes = [byte[]](0x4D,0x54,0x68,0x64,0,0,0,6,0,0,0,1,0x01,0xE0, 0x4D,0x54,0x72,0x6B,0,0,0,0x20,
    0x00,0x90,0x3C,0x64, 0x83,0x60,0x90,0x40,0x64, 0x83,0x60,0x80,0x40,0x00, 0x00,0x90,0x43,0x64, 0x83,0x60,0x80,0x43,0x00, 0x83,0x60,0x80,0x3C,0x00, 0x00,0xFF,0x2F,0x00)
[System.IO.File]::WriteAllBytes((Join-Path $root 'Guitar Tabs/Overlap.mid'), $overlapBytes)

# ---- the app's menus and windows (the same helpers as capture-release-stage2-walk.ps1) --------------------------------------------------------

function Get-StatusLine {
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $pieces = @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object {
        $box = $_.Current.BoundingRectangle
        -not $box.IsEmpty -and $box.Top -gt $music.Bottom -and $box.Left -ge $music.Left - 20 -and $box.Left -lt $music.Right
    } | ForEach-Object { $_.Current.Name })
    return $pieces -join ' | '
}

function Get-WindowText {
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    return @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.Name } | ForEach-Object { $_.Current.Name })
}

function Get-UndoCount {
    if ((Get-StatusLine) -match '(\d+) undo steps?') { return [int]$Matches[1] }
    return 0
}

function Get-ActiveVoice {
    # The "Voice N" box of the status bar.
    $box = @(Get-WindowText | Where-Object { $_ -match '^Voice \d$' }) | Select-Object -First 1
    if ($box) { return $box }
    return '(no Voice box)'
}

function Get-MenuWindow {
    $found = @()
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) { $found += $handle }
    }
    return $found
}

function Get-OpenMenuLine {
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    return @(foreach ($handle in Get-MenuWindow) { $script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, $menuItem) })
}

function Open-MenuBarMenu {
    param([string]$Name)
    Open-MenuTitle -Name $Name
    $deadline = (Get-Date).AddSeconds(8)
    do {
        Start-Sleep -Milliseconds 300
        $handles = @(Get-MenuWindow)
    } while ($handles.Count -eq 0 -and (Get-Date) -lt $deadline -and -not $script:AppProcess.HasExited)
    if ($handles.Count -eq 0) { return $null }
    $firstLine = @{ File = 'Open song'; Edit = 'Undo'; Note = 'Rest'; Bar = 'Select bar'; Track = 'Previous track'; View = 'Zoom in'; Tools = 'Find a tool' }[$Name]
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    $handles = @($handles | Where-Object { $first = $script:Automation::FromHandle($_).FindFirst($script:Scope::Descendants, $menuItem); $first -and $first.Current.Name -like "$firstLine*" })
    if ($handles.Count -eq 0) { return $null }
    $window = $script:Automation::FromHandle(@($handles | Select-Object -Last 1)[0])
    return @($window.FindAll($script:Scope::Descendants, $menuItem))
}

function Find-Line {
    param([object[]]$Lines, [string]$Name)
    return @($Lines | Where-Object { $_.Current.Name -eq $Name -or $_.Current.Name -eq "$Name..." }) | Select-Object -Last 1
}

function Invoke-MenuPath {
    # A menu that did not open or expand (a left-over open menu) is closed with Escape and tried once more.
    param([string]$Menu, [string[]]$Group = @(), [string]$Line)
    try {
        Invoke-MenuPathOnce -Menu $Menu -Group $Group -Line $Line
    } catch {
        if ($_.Exception.Message -notmatch 'did not open|Unrecognized error') { throw }
        [EditorInput]::Key($script:MainHandle, 0x1B, 400)
        [EditorInput]::Key($script:MainHandle, 0x1B, 400)
        Start-Sleep -Milliseconds 800
        Invoke-MenuPathOnce -Menu $Menu -Group $Group -Line $Line
    }
}

function Invoke-MenuPathOnce {
    param([string]$Menu, [string[]]$Group = @(), [string]$Line)
    $lines = Open-MenuBarMenu -Name $Menu
    if (-not $lines) { throw "The $Menu menu did not open." }
    foreach ($name in $Group) {
        $groupLine = Find-Line -Lines $lines -Name $name
        if (-not $groupLine) { throw "No group '$name' in the $Menu menu (lines: $(($lines | ForEach-Object { $_.Current.Name }) -join ', '))." }
        $groupLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 900
        $lines = Get-OpenMenuLine
    }
    $target = Find-Line -Lines $lines -Name $Line
    if (-not $target) { throw "No line '$Line' in $Menu > $($Group -join ' > ') (lines: $(($lines | ForEach-Object { $_.Current.Name }) -join ', '))." }
    $deadline = (Get-Date).AddSeconds(4)
    while (-not $target.Current.IsEnabled -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    if (-not $target.Current.IsEnabled) { throw "The line '$Line' is off (status: $(Get-StatusLine))." }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 800
}

function Get-ToolDialog {
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $window = $script:Automation::FromHandle($handle)
        if ($window.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and $window.Current.Name) { return $window }
    }
    return $null
}

function Wait-ToolDialog {
    param([int]$Seconds = 3)
    $deadline = (Get-Date).AddSeconds($Seconds)
    do { $dialog = Get-ToolDialog; if ($dialog) { return $dialog }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $deadline)
    return $null
}

function Get-DialogElementName {
    param($Dialog)
    return @($Dialog.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { "$($_.Current.ControlType.ProgrammaticName -replace 'ControlType\.','')='$($_.Current.Name)'" })
}

function Confirm-Dialog {
    # Presses the first of the buttons OK, Copy, Merge, Split, Remove of the window and waits until it is gone.
    param($Dialog)
    $button = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $buttons = @($Dialog.FindAll($script:Scope::Descendants, $button))
    $accept = @($buttons | Where-Object { $_.Current.Name -in 'OK', 'Copy', 'Merge', 'Split', 'Remove' }) | Select-Object -First 1
    if (-not $accept) { throw "No OK button in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    Invoke-Element -Element $accept
    $deadline = (Get-Date).AddSeconds(8)
    while ((Get-ToolDialog) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    Start-Sleep -Milliseconds 700
}

function Save-FailFrame {
    param([string]$Step)
    try { Save-Frame -Name ("$theme-fail-" + ($Step -replace '[^A-Za-z0-9]+', '-')) -SettleMilliseconds 300 | Out-Null } catch { Write-Output "no fail picture: $($_.Exception.Message)" }
}

function Invoke-Mark {
    # One menu line: PASS when the app lives and the undo count grew; the new texts of the window are the app's sentence.
    param([string]$Step, [string]$Menu, [string[]]$Group = @(), [string]$Line, [switch]$Window)
    try {
        $undoBefore = Get-UndoCount
        $textBefore = Get-WindowText
        Invoke-MenuPath -Menu $Menu -Group $Group -Line $Line
        if ($Window) {
            $dialog = Wait-ToolDialog
            if (-not $dialog) { throw "No window opened for '$Line'." }
            Write-Output "window '$($dialog.Current.Name)': $((Get-DialogElementName -Dialog $dialog) -join ', ')"
            Save-Frame -Name "$theme-win-$($Line -replace '[^A-Za-z0-9]+', '-')" -SettleMilliseconds 400 | Out-Null
            Confirm-Dialog -Dialog $dialog
        }
        $alive = -not $script:AppProcess.HasExited -and $script:AppProcess.Responding
        $news = @()
        foreach ($look in 1..4) {
            $news = @($news + @(Get-WindowText | Where-Object { $textBefore -notcontains $_ -and $_ -notmatch 'undo steps?$' }) | Select-Object -Unique)
            Start-Sleep -Milliseconds 400
        }
        $undoAfter = Get-UndoCount
        Add-Result -Step $Step -Passed ($alive -and $undoAfter -gt $undoBefore) -Detail "undo steps $undoBefore -> $undoAfter; voice box: $(Get-ActiveVoice); new texts: $($news -join ' | ')"
        if ($undoAfter -le $undoBefore) { Save-FailFrame -Step $Step }
    } catch {
        Add-Result -Step $Step -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (@($stuck.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Cancel'))))[0]) } } catch { Write-Verbose 'no window to close' }
    }
}

function Get-NoteAtCursor {
    $fields = foreach ($name in 'String', 'Fret') {
        $named = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $name)
        $box = @($script:MainWindow.FindAll($script:Scope::Descendants, $named) | Where-Object { $_.GetSupportedPatterns().ProgrammaticName -contains 'ValuePatternIdentifiers.Pattern' }) | Select-Object -First 1
        if (-not $box) { return '' }
        $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    }
    return ($fields -join '/')
}

function Open-EditorSong {
    param([string]$File)
    Open-DemoSong -File $File
    Select-FirstNote
}

function Select-NextBar {
    Invoke-MenuPath -Menu 'View' -Line 'End of bar'
    [EditorInput]::Key($script:MainHandle, 0x27, 700)
    Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
    Start-Sleep -Milliseconds 800
}

function Move-ToSongStart {
    Invoke-MenuPath -Menu 'View' -Line 'Start of song'
    Start-Sleep -Milliseconds 800
}

function Open-OtherSong {
    # Opens another song while the one on show has unsaved edits: the app asks, and the edits are not kept.
    param([string]$File)
    Invoke-SongDoubleClick -File $File
    $null = Approve-Dialog -Answer "Don't save"
    Start-Sleep -Milliseconds 2500
    Select-FirstNote
}

function Save-LookFrame {
    # A picture of the whole window; its file hash is returned so a View switch can be judged by a changed picture.
    param([string]$Name)
    Save-Frame -Name "$theme-$Name" -SettleMilliseconds 900 | Out-Null
    return (Get-FileHash -LiteralPath (Join-Path $frames "$theme-$Name.png")).Hash
}

function Invoke-ViewSwitch {
    # A View line that is a switch: PASS when the app lives and the picture of the music changed; the line is switched on again afterwards when -Restore.
    param([string]$Line, [string]$Name, [switch]$Restore)
    try {
        $before = Save-LookFrame -Name "$Name-before"
        Invoke-MenuPath -Menu 'View' -Line $Line
        $after = Save-LookFrame -Name $Name
        $alive = -not $script:AppProcess.HasExited -and $script:AppProcess.Responding
        Add-Result -Step "View > $Line" -Passed ($alive -and $before -ne $after) -Detail "picture changed: $($before -ne $after)"
        if ($Restore) { Invoke-MenuPath -Menu 'View' -Line $Line }
    } catch {
        Add-Result -Step "View > $Line" -Passed $false -Detail $_.Exception.Message
    }
}

function Test-VoiceClick {
    # A posted click on a voice 2 note (the second orange note head of bar 1, at 731 x 416 in the 1920 x 1080 picture of Menu-moved-to-voice-2) moves the cursor and makes voice 2 active.
    try {
        $window = [WindowShot]::Bounds($script:MainHandle)
        $point = [EditorInput]::ToClient($script:MainHandle, [int]($window.Left + 731), [int]($window.Top + 416))
        [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
        Start-Sleep -Milliseconds 1200
        $voice = Get-ActiveVoice
        Add-Result -Step 'Click on a voice 2 note makes voice 2 active' -Passed ($voice -eq 'Voice 2') -Detail "voice box: $voice; $(Get-StatusLine)"
        $null = Save-LookFrame -Name 'Menu-clicked-voice-2-note'
    } catch {
        Add-Result -Step 'Click on a voice 2 note makes voice 2 active' -Passed $false -Detail $_.Exception.Message
    }
}

# ---- the scene ------------------------------------------------------------------------------------------------------------------------------------

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000

    # Part 1: each song on the page, its start and (40 bars) its end, with Colour voices on (the default).
    foreach ($demo in $(if ($Part -eq 'Menu') { @() } else { $demoSongs })) {
        try {
            Open-EditorSong -File "$($demo.Name).gp"
            Move-ToSongStart
            $null = Save-LookFrame -Name "$($demo.Name)-start"
            if ($demo.Bars -gt 4) {
                Invoke-MenuPath -Menu 'View' -Line 'End of song'
                $null = Save-LookFrame -Name "$($demo.Name)-end"
            }
            Add-Result -Step "look: $($demo.Name) ($($demo.Voices) voices, $($demo.Bars) bars) opens and is pictured" -Passed ($script:AppProcess.Responding) -Detail (Get-StatusLine)
        } catch {
            Add-Result -Step "look: $($demo.Name)" -Passed $false -Detail $_.Exception.Message
        }
    }

    # Part 2: the View switches on the four-voice song (start of V4-04).
    if ($Part -ne 'Menu') {
        Open-EditorSong -File 'V4-04.gp'
        Move-ToSongStart
        Invoke-ViewSwitch -Line 'Colour voices' -Name 'V4-04-colour-off' -Restore
        Invoke-ViewSwitch -Line 'Edit one voice' -Name 'V4-04-edit-one-voice' -Restore
        Invoke-ViewSwitch -Line 'Hide empty rests' -Name 'V4-04-hide-empty-rests' -Restore
    }

    # Part 3: the Bar and Edit lines on Menu.gp (a guitar and a rhythm track, one voice each).
    if ($Part -ne 'Looks') {
        Open-EditorSong -File 'Menu.gp'
        Move-ToSongStart
        Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
        Start-Sleep -Milliseconds 800
        Invoke-Mark -Step 'Bar > Add voice (voice 2)' -Menu 'Bar' -Line 'Add voice'
        $null = Save-LookFrame -Name 'Menu-2-voices'
        Invoke-Mark -Step 'Bar > Add voice (voice 3)' -Menu 'Bar' -Line 'Add voice'
        Invoke-Mark -Step 'Bar > Add voice (voice 4)' -Menu 'Bar' -Line 'Add voice'
        $null = Save-LookFrame -Name 'Menu-4-voices'
        Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
        Invoke-Mark -Step 'Edit > Move to voice > Voice 2' -Menu 'Edit' -Group 'Move to voice' -Line 'Voice 2'
        $null = Save-LookFrame -Name 'Menu-moved-to-voice-2'
        Test-VoiceClick
        Move-ToSongStart
        Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
        Invoke-Mark -Step 'Edit > Move to voice > Voice 3' -Menu 'Edit' -Group 'Move to voice' -Line 'Voice 3'
        Invoke-Mark -Step 'Edit > Move to voice > Voice 4' -Menu 'Edit' -Group 'Move to voice' -Line 'Voice 4'
        Invoke-Mark -Step 'Edit > Move to voice > Voice 1' -Menu 'Edit' -Group 'Move to voice' -Line 'Voice 1'
        Invoke-Mark -Step 'Edit > Copy voice to...' -Menu 'Edit' -Line 'Copy voice to' -Window
        $null = Save-LookFrame -Name 'Menu-copy-voice'
        Invoke-Mark -Step 'Edit > Merge voices into chords' -Menu 'Edit' -Line 'Merge voices into chords'
        $null = Save-LookFrame -Name 'Menu-merge-voices'
        Invoke-Mark -Step 'Bar > Delete empty rests' -Menu 'Bar' -Line 'Delete empty rests'
        $null = Save-LookFrame -Name 'Menu-delete-empty-rests'
        Invoke-Mark -Step 'Bar > Remove voice...' -Menu 'Bar' -Line 'Remove voice' -Window
        $null = Save-LookFrame -Name 'Menu-remove-voice'

        # Part 3b: two tracks become two voices of one track, and back.
        Open-OtherSong -File 'Tracks.gp'
        Move-ToSongStart
        Invoke-Mark -Step 'Edit > Merge tracks as voices...' -Menu 'Edit' -Line 'Merge tracks as voices' -Window
        $null = Save-LookFrame -Name 'Tracks-merged-as-voices'
        Invoke-Mark -Step 'Edit > Split into tracks...' -Menu 'Edit' -Line 'Split into tracks' -Window
        $null = Save-LookFrame -Name 'Tracks-split-into-tracks'

        # Part 4: Split into voices needs a note that sounds on over a later note of its voice. The MIDI import already puts such notes in voices, and a
        # song made here has none, so the line is judged by its answer: the app says nothing was split and changes nothing (the effect is covered by the unit tests).
        Open-OtherSong -File 'Overlap.mid'
        Move-ToSongStart
        Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
        $null = Save-LookFrame -Name 'Overlap-before'
        try {
            $undoBefore = Get-UndoCount
            Invoke-MenuPath -Menu 'Edit' -Line 'Split into voices'
            $sentence = @(1..4 | ForEach-Object { Get-WindowText | Where-Object { $_ -match 'nothing was split' }; Start-Sleep -Milliseconds 400 }) | Select-Object -First 1
            Add-Result -Step 'Edit > Split into voices (no overlap: refused with its sentence)' -Passed ([bool]$sentence -and (Get-UndoCount) -eq $undoBefore) -Detail "sentence: $sentence"
        } catch {
            Add-Result -Step 'Edit > Split into voices (no overlap: refused with its sentence)' -Passed $false -Detail $_.Exception.Message
        }
    }
}

$failed = @($script:Results | Where-Object { -not $_.Passed })
Write-Output "SUMMARY ${theme}: $($script:Results.Count - $failed.Count) PASS, $($failed.Count) FAIL"
if ($failed.Count -gt 0) { exit 1 }
Write-Output 'all checks passed'

#Requires -Version 7
# Live walk of the Editor's stage 2 marks (made for 2.7.0) on the hidden desktop. In one app start the walk opens a copy of the demo song (a guitar and a
# drum track) and, with UI Automation Invoke only, applies: one line of each Technique group (Pitch: Bend with its dialog and Shift slide; Right hand:
# Tapping; Touch: Palm mute; Accents: Accent; Grace notes; Fingering), on the drum track a drum hit changed in the Details panel and Flam, Rim shot and Hi-hat state,
# then Song information (Title), a Section marker, a Jump, a Text, a Chord name and a Chord box on the first beat, and a Lyrics verse. Full: Save, then a
# second app start reopens the song, reads the Technique row of the Details panel and saves the picture of the page; the saved .gp is also read as a file
# (its XML before and after) so every applied mark is proved to be stored. Demo (-Demo): the same marks are applied and the page pictured; Save stays
# off there (the saving limit is unchanged), so the check is the status line and the Details panel. Every mark is one PASS or FAIL line; the run goes on
# after a FAIL (one line each) and ends with exit 1 when any failed.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-release-stage2-walk.ps1 "-ScriptArguments:-ExePath '<exe>' [-Demo]"
# Pictures: <media>/frames/stage2-walk/<edition>-*.png. The saved song stays in <media>/walk2-songs.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [switch]$Demo,
    [string]$SongFile = 'Test Track 01.gp',
    [string]$DrumTrackPattern = 'Drum*'
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
Add-Type -AssemblyName System.IO.Compression.FileSystem

$edition = if ($Demo) { 'demo' } else { 'full' }
$frames = Join-Path $Media 'frames/stage2-walk'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter "$edition-*.png" -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'walk2-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$song = Join-Path $root 'Guitar Tabs/Walk.gp'
$baseline = Join-Path $Media 'walk2-baseline.gp'
Copy-Item -LiteralPath (Join-Path $Media "songs/Guitar Tabs/$SongFile") -Destination $song
Copy-Item -LiteralPath $song -Destination $baseline -Force
$quietTemplate = Join-Path $Media 'settings-template-editor.json'
$settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM
$logFolder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/logs'

$script:Results = [System.Collections.Generic.List[object]]::new()
$script:Typed = @{ Title = 'Walk Song 270'; Section = 'Verse'; Letter = 'A'; Text = 'Walk text'; Chord = 'Am'; Lyrics = "Hel-lo and wel-come`nWe play all night" }

function Add-Result {
    param([string]$Step, [bool]$Passed, [string]$Detail = '')
    $script:Results.Add([pscustomobject]@{ Step = $Step; Passed = $Passed })
    $script:LastPassed = $Passed
    Write-Output ('RESULT {0}: {1}{2}' -f $Step, $(if ($Passed) { 'PASS' } else { 'FAIL' }), $(if ($Detail) { " ($Detail)" } else { '' }))
}

function Get-ProblemLogCount {
    if (-not (Test-Path -LiteralPath $logFolder)) { return 0 }
    return @(Get-ChildItem -LiteralPath $logFolder -Filter 'problem-*.txt').Count
}

function Get-StatusLine {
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
    Open-DemoSong -File 'Walk.gp'
    Select-FirstNote
}

function Get-NoteAtCursor {
    $fields = foreach ($name in 'String', 'Fret') {
        $named = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $name)
        $box = @($script:MainWindow.FindAll($script:Scope::Descendants, $named) | Where-Object { $_.GetSupportedPatterns().ProgrammaticName -contains 'ValuePatternIdentifiers.Pattern' }) | Select-Object -First 1
        if (-not $box) { throw "No box named $name in the Details panel." }
        $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    }
    return ($fields -join '/')
}

function Move-CursorToNote {
    Switch-ElementToggle -Element (Find-Element -Name 'Side panel') -On $true
    Start-Sleep -Milliseconds 800
    foreach ($step in 1..12) {
        if ((Get-NoteAtCursor) -notmatch '^/?$') { return }
        [EditorInput]::Key($script:MainHandle, 0x27, 500)
    }
    throw 'No note found in the first 12 beats.'
}

function Get-TechniqueRow {
    # The words of the Technique row of the Details panel (its drop-down's header: the marks of the note under the cursor).
    # The label "Technique" is a text; the drop-down is the menu of that name.
    $menuCondition = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Technique')),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Menu)))
    $menu = $script:MainWindow.FindFirst($script:Scope::Descendants, $menuCondition)
    if (-not $menu) { return '' }
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    $header = $menu.FindFirst($script:Scope::Descendants, $menuItem)
    if (-not $header) { return '' }
    return $header.Current.Name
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
    # Opens a menu-bar menu and returns the lines of its pop-up ($null when it did not open).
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
    # The line with this name (with or without the ellipsis) among the lines; $null when none.
    param([object[]]$Lines, [string]$Name)
    return @($Lines | Where-Object { $_.Current.Name -eq $Name -or $_.Current.Name -eq "$Name…" }) | Select-Object -Last 1
}

function Invoke-MenuPath {
    # Opens a menu, expands each group of -Group in turn and invokes the last line. Throws a sentence naming what is missing.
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

function Find-DialogBox {
    param($Dialog, [string]$Name, [string]$Type)
    $both = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::$Type)))
    $found = $Dialog.FindFirst($script:Scope::Descendants, $both)
    if (-not $found) {
        $names = @($Dialog.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { "$($_.Current.ControlType.ProgrammaticName -replace 'ControlType\.','')='$($_.Current.Name)'" })
        throw "No $Type named '$Name' in the window '$($Dialog.Current.Name)' (elements: $($names -join ', '))."
    }
    return $found
}

function Write-DialogText {
    param($Dialog, [string]$Name, [string]$Value)
    Write-ElementValue -Element (Find-DialogBox -Dialog $Dialog -Name $Name -Type Edit) -Value $Value
}

function Select-DialogChoice {
    # Picks the item at this position of a drop-down (0 = the first).
    param($Dialog, [string]$Name, [int]$Index)
    $combo = Find-DialogBox -Dialog $Dialog -Name $Name -Type ComboBox
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 600
    $listItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $items = @($combo.FindAll($script:Scope::Descendants, $listItem))
    if ($items.Count -le $Index) { throw "The drop-down '$Name' has $($items.Count) items; item $Index asked." }
    Select-Element -Element $items[$Index]
    Start-Sleep -Milliseconds 300
    try { $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'already closed' }
}

function Confirm-Dialog {
    # Presses OK of the window and waits until it is gone.
    param($Dialog)
    Invoke-Element -Element (Find-DialogBox -Dialog $Dialog -Name 'OK' -Type Button)
    $deadline = (Get-Date).AddSeconds(8)
    while ((Get-ToolDialog) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    Start-Sleep -Milliseconds 700
}

function Invoke-Fingering {
    # The Fingering window wants one finger character for each selected note.
    try {
        $undoBefore = Get-UndoCount
        Invoke-MenuPath -Menu 'Note' -Group 'Technique', 'Fingering' -Line 'Fingering'
        $dialog = Wait-ToolDialog
        if (-not $dialog) { throw 'No Fingering window opened.' }
        # First one character: the app answers "Type N characters, one for each selected note; you typed 1." in its message line; then N of them.
        Write-DialogText -Dialog $dialog -Name 'Fingers' -Value '1'
        Confirm-Dialog -Dialog $dialog
        $sentence = @(Get-WindowText | Where-Object { $_ -match 'Type (\d+) characters' })
        if ($sentence.Count -gt 0 -and $sentence[0] -match 'Type (\d+) characters') {
            $needed = [int]$Matches[1]
            Write-Output "fingering: the app asks for $needed characters ($($sentence[0]))"
            Invoke-MenuPath -Menu 'Note' -Group 'Technique', 'Fingering' -Line 'Fingering'
            $again = Wait-ToolDialog
            if (-not $again) { throw 'No Fingering window opened the second time.' }
            Write-DialogText -Dialog $again -Name 'Fingers' -Value ('1' * $needed)
            Confirm-Dialog -Dialog $again
        }
        $undoAfter = Get-UndoCount
        Add-Result -Step 'Fingering' -Passed ($undoAfter -gt $undoBefore) -Detail "undo steps $undoBefore -> $undoAfter"
        if ($undoAfter -le $undoBefore) { Save-FailFrame -Step 'Fingering' }
    } catch {
        Add-Result -Step 'Fingering' -Passed $false -Detail $_.Exception.Message
    }
    try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (Find-DialogBox -Dialog $stuck -Name 'Cancel' -Type Button) } } catch { Write-Verbose 'no window to close' }
}

function Get-UndoCount {
    if ((Get-StatusLine) -match '(\d+) undo steps?') { return [int]$Matches[1] }
    return 0
}

function Get-WindowText {
    # The names of the texts of the main window that are on show (the message line and the panels): compared before and after a mark.
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    return @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.Name } | ForEach-Object { $_.Current.Name })
}

function Select-NextBar {
    # Cursor to the first beat of the next bar (View > End of bar, then Right), then Bar > Select bar.
    Invoke-MenuPath -Menu 'View' -Line 'End of bar'
    [EditorInput]::Key($script:MainHandle, 0x27, 700)
    Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
    Start-Sleep -Milliseconds 800
}

function Save-FailFrame {
    # The picture of the window at a failed mark, to see what the app showed.
    param([string]$Step)
    try { Save-Frame -Name ("$edition-fail-" + ($Step -replace '[^A-Za-z0-9]+', '-')) -SettleMilliseconds 300 | Out-Null } catch { Write-Output "no fail picture: $($_.Exception.Message)" }
}

function Invoke-Mark {
    # One mark of the walk: runs the menu path, fills the window it opens (-Fill gets it), presses OK and records PASS when the app lives
    # and the undo count of the status line grew (a refused mark leaves it; the new texts of the window name the sentence).
    param([string]$Step, [string]$Menu, [string[]]$Group = @(), [string]$Line, [scriptblock]$Fill)
    try {
        $undoBefore = Get-UndoCount
        $textBefore = Get-WindowText
        Invoke-MenuPath -Menu $Menu -Group $Group -Line $Line
        $dialog = Wait-ToolDialog
        if ($dialog) {
            if ($Fill) { & $Fill $dialog }
            Confirm-Dialog -Dialog $dialog
        } elseif ($Fill) {
            throw "No window opened for '$Line'."
        }
        $alive = -not $script:AppProcess.HasExited -and $script:AppProcess.Responding
        # The app's sentence can show for a moment only: the texts are collected for 2 s.
        $news = @()
        foreach ($look in 1..5) {
            $news = @($news + @(Get-WindowText | Where-Object { $textBefore -notcontains $_ -and $_ -notmatch 'undo steps?$' }) | Select-Object -Unique)
            Start-Sleep -Milliseconds 400
        }
        $undoAfter = Get-UndoCount
        Add-Result -Step $Step -Passed ($alive -and $undoAfter -gt $undoBefore) -Detail "undo steps $undoBefore -> $undoAfter; new texts: $($news -join ' | ')"
        if ($undoAfter -le $undoBefore) { Save-FailFrame -Step $Step }
    } catch {
        Add-Result -Step $Step -Passed $false -Detail $_.Exception.Message
        # A window left open would block the next mark.
        try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (Find-DialogBox -Dialog $stuck -Name 'Cancel' -Type Button) } } catch { Write-Verbose 'no window to close' }
    }
}

function Select-Track {
    # A click on the track's name button of the track strip puts the cursor in that track.
    param([string]$Pattern)
    $button = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $strip = Find-Element -Name 'Track strip'
    $tracks = @($strip.FindAll($script:Scope::Descendants, $button) | Where-Object { $_.Current.Name -like $Pattern -and $_.Current.Name -notlike 'Menu of *' })
    if ($tracks.Count -eq 0) { throw "No track button like '$Pattern' in the track strip." }
    Invoke-Element -Element $tracks[0]
    Start-Sleep -Milliseconds 1200
}

function Move-ToSongStart {
    Invoke-MenuPath -Menu 'View' -Line 'Start of song'
    Start-Sleep -Milliseconds 800
}

function Close-ErrorLine {
    # The red line of the app (a refused save) stays until its OK is pressed; returns its words ('' when none).
    $sentence = @(Get-WindowText | Where-Object { $_ -match 'nothing was saved|Could not|could not' })
    if ($sentence.Count -eq 0) { return '' }
    try { Invoke-Element -Element (Find-Element -Name 'OK' -TimeoutSeconds 3) } catch { Write-Verbose 'no OK on the line' }
    Start-Sleep -Milliseconds 600
    return $sentence[0]
}

function Save-Song {
    # Save, answer "Save over it", wait for the file; returns the sentence of a refused save, '' when the file was written.
    $beforeSave = (Get-Item -LiteralPath $song).LastWriteTimeUtc
    Invoke-Element -Element (Find-Element -Name 'Save')
    Start-Sleep -Milliseconds 1500
    $null = Approve-Dialog -Answer 'Save over it'
    $deadline = (Get-Date).AddSeconds(30)
    $refusal = ''
    while ((Get-Item -LiteralPath $song).LastWriteTimeUtc -le $beforeSave -and (Get-Date) -lt $deadline -and -not $refusal) {
        Start-Sleep -Milliseconds 700
        $refusal = Close-ErrorLine
    }
    return $refusal
}

function Invoke-SlideStep {
    # A bend and a slide replace each other on a note, and a slide of a whole bar may not survive a Guitar Pro save: it is the last mark, in bar 6 of the guitar track.
    try {
        Select-Track -Pattern 'Lead*'
        Move-ToSongStart
        foreach ($bar in 1..5) { Select-NextBar }
    } catch { Add-Result -Step 'Slides: cursor to bar 6' -Passed $false -Detail $_.Exception.Message }
    Invoke-Mark -Step 'Slides: Shift slide' -Menu 'Note' -Group 'Technique', 'Slides' -Line 'Shift slide'
}

function Read-Gpif {
    param([string]$Path)
    $archive = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $entry = $archive.Entries | Where-Object { $_.FullName -eq 'Content/score.gpif' } | Select-Object -First 1
        if (-not $entry) { throw "No Content/score.gpif in $Path (a .gp file is a zip with it)." }
        $reader = [System.IO.StreamReader]::new($entry.Open())
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    } finally { $archive.Dispose() }
}

function Get-TagCount {
    # The number of times an XML tag or a Property name occurs: the fingerprint compared before and after.
    param([string]$Xml)
    $counts = @{}
    foreach ($match in [regex]::Matches($Xml, '<Property name="([^"]+)"|<([A-Za-z][A-Za-z0-9]*)[ >/]')) {
        $key = if ($match.Groups[1].Success) { "Property:$($match.Groups[1].Value)" } else { $match.Groups[2].Value }
        $counts[$key] = 1 + $(if ($counts.ContainsKey($key)) { $counts[$key] } else { 0 })
    }
    return $counts
}

function Test-SavedFile {
    # Reads the saved .gp and proves each mark is stored: its fingerprint grew (or its typed text is there); prints every changed tag as evidence.
    $before = Read-Gpif -Path $baseline
    $after = Read-Gpif -Path $song
    $beforeCount = Get-TagCount -Xml $before
    $afterCount = Get-TagCount -Xml $after
    $changed = foreach ($key in ($afterCount.Keys + $beforeCount.Keys | Sort-Object -Unique)) {
        $was = if ($beforeCount.ContainsKey($key)) { $beforeCount[$key] } else { 0 }
        $now = if ($afterCount.ContainsKey($key)) { $afterCount[$key] } else { 0 }
        if ($was -ne $now) { "$key $was->$now" }
    }
    Write-Output "file tags that changed: $($changed -join '; ')"
    $grew = {
        param([string]$Key)
        $was = if ($beforeCount.ContainsKey($Key)) { $beforeCount[$Key] } else { 0 }
        $now = if ($afterCount.ContainsKey($Key)) { $afterCount[$Key] } else { 0 }
        $now -gt $was
    }
    $checks = [ordered]@{
        'file: Song information title' = $after.Contains($script:Typed.Title)
        'file: Bend' = (& $grew 'Property:Bended')
        'file: Tapping' = (& $grew 'Property:Tapped')
        'file: Palm mute' = (& $grew 'Property:PalmMuted')
        'file: Accent' = (& $grew 'Accent')
        'file: Grace notes' = (& $grew 'GraceNotes')
        'file: Fingering' = ((& $grew 'LeftFingering') -or (& $grew 'RightFingering'))
        'file: Section marker' = ($after.Contains($script:Typed.Section) -and $after.Contains('<Section>'))
        'file: Jump' = (& $grew 'Jump')
        'file: Text' = $after.Contains($script:Typed.Text)
        'file: Chord name' = ($after.Contains("name=""$($script:Typed.Chord)""") -or $after.Contains(">$($script:Typed.Chord)<") -or $after.Contains("CDATA[$($script:Typed.Chord)]"))
        'file: Chord box' = ((& $grew 'Diagram') -or (& $grew 'Diagrams') -or (& $grew 'Chord'))
        'file: Lyrics' = ($after.Contains('night') -and $after.Contains('come'))
    }
    foreach ($check in $checks.GetEnumerator()) { Add-Result -Step $check.Key -Passed ([bool]$check.Value) }
}

$logsAtStart = Get-ProblemLogCount

# Session 1: the marks (and, in the Full edition, Save).
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    $title = $script:MainWindow.Current.Name
    Add-Result -Step "$edition starts, window '$title'" -Passed ($(if ($Demo) { $title -like '*Demo*' } else { $title -notlike '*Demo*' }))
    Open-EditorSong
    Move-CursorToNote
    Add-Result -Step 'song opens, cursor on a note' -Passed $true -Detail (Get-StatusLine)

    # The guitar track: one line of each Technique group on the notes of the first bar.
    # A bend and a slide replace each other on a note, so each mark that excludes another gets a bar of its own.
    Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
    Start-Sleep -Milliseconds 800
    Invoke-Mark -Step 'Pitch: Bend (Bend dialog)' -Menu 'Note' -Group 'Technique', 'Pitch' -Line 'Bend'
    Invoke-Mark -Step 'Touch: Palm mute' -Menu 'Note' -Group 'Technique', 'Touch' -Line 'Palm mute'
    Invoke-Mark -Step 'Accents: Accent' -Menu 'Note' -Group 'Technique', 'Accents' -Line 'Accent'
    Select-NextBar
    Invoke-Mark -Step 'Right hand: Tapping' -Menu 'Note' -Group 'Technique', 'Right hand' -Line 'Tapping'
    # The same mark from the Tools menu (its roll group), to tell a dead Technique line from a dead tool.
    if (-not $script:LastPassed) { Invoke-Mark -Step 'Right hand: Tapping via Tools > Piano roll > Guitar techniques' -Menu 'Tools' -Group 'Piano roll', 'Guitar techniques' -Line 'Tapping' }
    Select-NextBar
    Invoke-Mark -Step 'Grace notes' -Menu 'Note' -Group 'Technique', 'Grace notes' -Line 'Grace notes'
    Select-NextBar
    Invoke-Fingering
    # The Technique row reads the note under the cursor: the first note of the bar (all its notes got the marks).
    Invoke-MenuPath -Menu 'Edit' -Line 'Clear selection'
    Select-FirstNote
    Move-ToSongStart
    Move-CursorToNote
    $row = Get-TechniqueRow
    # Once more after the cursor left the note and came back, to tell a stale row from a wrong one.
    [EditorInput]::Key($script:MainHandle, 0x27, 700)
    [EditorInput]::Key($script:MainHandle, 0x25, 700)
    $rowAgain = Get-TechniqueRow
    Add-Result -Step 'Details panel Technique row shows Palm mute' -Passed ($row -like '*Palm mute*') -Detail "row: '$row'; after the cursor left and came back: '$rowAgain'; $(Get-StatusLine)"
    Save-Frame -Name "$edition-1-guitar-marks" -SettleMilliseconds 800 | Out-Null

    # The first beat: Text, Chord name, Chord box, then the song and bar marks (the cursor is on the first beat).
    Move-ToSongStart
    Invoke-Mark -Step 'Song information: Title' -Menu 'File' -Line 'Song information' -Fill { param($d) Write-DialogText -Dialog $d -Name 'Title' -Value $script:Typed.Title }
    Invoke-Mark -Step 'Text' -Menu 'Note' -Line 'Text' -Fill { param($d) Write-DialogText -Dialog $d -Name 'Text' -Value $script:Typed.Text }
    Invoke-Mark -Step 'Chord name' -Menu 'Note' -Line 'Chord name' -Fill { param($d) Write-DialogText -Dialog $d -Name 'Name' -Value $script:Typed.Chord }
    Invoke-Mark -Step 'Section marker' -Menu 'Bar' -Line 'Section' -Fill {
        param($d)
        Write-DialogText -Dialog $d -Name 'Letter' -Value $script:Typed.Letter
        Write-DialogText -Dialog $d -Name 'Name' -Value $script:Typed.Section
    }
    # Jump: bar 2 gets the second instruction of the list (after Keep and None).
    Invoke-Mark -Step 'Jump' -Menu 'Bar' -Line 'Jump' -Fill {
        param($d)
        Write-DialogText -Dialog $d -Name 'Bar' -Value '2'
        Select-DialogChoice -Dialog $d -Name 'Instruction' -Index 2
    }
    # Chord box and Lyrics have their own windows, with their own boxes.
    try {
        $undoBefore = Get-UndoCount
        Invoke-MenuPath -Menu 'Note' -Line 'Chord box'
        $box = Wait-ToolDialog -Seconds 10
        if (-not $box) { throw 'The Chord box window did not open.' }
        Write-ElementValue -Element (Find-DialogBox -Dialog $box -Name 'Chord name' -Type Edit) -Value $script:Typed.Chord
        Start-Sleep -Milliseconds 600
        Invoke-Element -Element (Find-DialogBox -Dialog $box -Name 'From name' -Type Button)
        Start-Sleep -Milliseconds 1000
        Confirm-Dialog -Dialog $box
        Add-Result -Step 'Chord box (From name, OK)' -Passed ((Get-UndoCount) -gt $undoBefore) -Detail "undo steps $undoBefore -> $(Get-UndoCount)"
    } catch {
        Add-Result -Step 'Chord box (From name, OK)' -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (Find-DialogBox -Dialog $stuck -Name 'Cancel' -Type Button) } } catch { Write-Verbose 'no window to close' }
    }
    try {
        $undoBefore = Get-UndoCount
        Invoke-MenuPath -Menu 'Note' -Line 'Lyrics'
        $lyrics = Wait-ToolDialog -Seconds 10
        if (-not $lyrics) { throw 'The Lyrics window did not open.' }
        $edits = $lyrics.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))
        $verse = @($edits | Where-Object { $_.Current.Name -like '*erse*' })[0]
        if (-not $verse) { throw "No Verse box among: $(@($edits | ForEach-Object { "'$($_.Current.Name)'" }) -join ', ')" }
        Write-ElementValue -Element $verse -Value $script:Typed.Lyrics
        Start-Sleep -Milliseconds 800
        Confirm-Dialog -Dialog $lyrics
        Add-Result -Step 'Lyrics verse (OK)' -Passed ((Get-UndoCount) -gt $undoBefore) -Detail "undo steps $undoBefore -> $(Get-UndoCount)"
    } catch {
        Add-Result -Step 'Lyrics verse (OK)' -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (Find-DialogBox -Dialog $stuck -Name 'Cancel' -Type Button) } } catch { Write-Verbose 'no window to close' }
    }
    Save-Frame -Name "$edition-2-text-and-bar-marks" -SettleMilliseconds 800 | Out-Null

    $drumUndoBefore = $null
    # The drum track: the Percussion pane shown, a hit changed in the Details panel, then Flam, Rim shot and Hi-hat state on the notes of the first bar.
    try {
        Select-Track -Pattern $DrumTrackPattern
        Move-ToSongStart
        Switch-ElementToggle -Element (Find-Element -Name 'Percussion pane') -On $true
        Start-Sleep -Milliseconds 1000
        # The drum of the hit under the cursor (the first beat) is changed in the Details panel's Pitch box: a kick becomes a snare.
        $drumUndoBefore = Get-UndoCount
        $pitchCondition = New-Object System.Windows.Automation.AndCondition (
            (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Pitch')),
            (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox)))
        $pitchBox = $script:MainWindow.FindFirst($script:Scope::Descendants, $pitchCondition)
        if (-not $pitchBox) { throw 'No Pitch box in the Details panel.' }
        $pitchBox.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 700
        $drumItems = @($pitchBox.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))))
        $snare = @($drumItems | Where-Object { $_.Current.Name -like '*Snare*' })[0]
        if (-not $snare) { throw "No snare among: $(@($drumItems | ForEach-Object { "'$($_.Current.Name)'" }) -join ', ')" }
        Select-Element -Element $snare
        Start-Sleep -Milliseconds 1200
    } catch {
        Add-Result -Step 'Drum hit: kick changed to snare (Details panel Pitch box)' -Passed $false -Detail $_.Exception.Message
    }
    try {
        # The box takes its value when it loses the keyboard, so the step is judged after the next menu line.
        Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
        Start-Sleep -Milliseconds 800
        if ($null -ne $drumUndoBefore) { Add-Result -Step 'Drum hit: kick changed to snare (Details panel Pitch box)' -Passed ((Get-UndoCount) -gt $drumUndoBefore) -Detail "undo steps $drumUndoBefore -> $(Get-UndoCount)" }
    } catch { Add-Result -Step 'Drum track: Select bar' -Passed $false -Detail $_.Exception.Message }
    foreach ($line in 'Hi-hat state', 'Flam', 'Rim shot') {
        Invoke-Mark -Step "Drums: $line" -Menu 'Note' -Group 'Technique', 'Drums' -Line $line
        if (-not $script:LastPassed) { Invoke-Mark -Step "Drums: $line via Tools > Drums and tracks" -Menu 'Tools' -Group 'Drums and tracks' -Line $line }
    }
    Save-Frame -Name "$edition-3-drum-marks" -SettleMilliseconds 800 | Out-Null

    if ($Demo) {
        Invoke-SlideStep
        $saveButton = Find-Element -Name 'Save'
        Add-Result -Step 'Demo: Save stays off (saving limit unchanged)' -Passed (-not $saveButton.Current.IsEnabled) -Detail "Save enabled: $($saveButton.Current.IsEnabled)"
        return
    }
    $refusal = Save-Song
    Save-Frame -Name "$edition-3b-after-save" -SettleMilliseconds 500 | Out-Null
    Add-Result -Step 'Save wrote the .gp' -Passed ($refusal -eq '') -Detail "$refusal files: $((Get-ChildItem -LiteralPath (Split-Path $song) | ForEach-Object { $_.Name }) -join ', ')"
    Invoke-SlideStep
    $refusal = Save-Song
    Add-Result -Step 'Slides: Save keeps the Shift slide in the .gp' -Passed ($refusal -eq '') -Detail $refusal
    Start-Sleep -Milliseconds 1500
}

if (-not $Demo) {
    Test-SavedFile
    # Session 2: the saved song reopened; the Technique row and the page.
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
        trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
        Open-EditorSong
        Move-CursorToNote
        $row = Get-TechniqueRow
        Add-Result -Step 'reopened: Technique row shows Palm mute' -Passed ($row -like '*Palm mute*') -Detail "row: $row"
        Save-Frame -Name "$edition-4-reopened-page" -SettleMilliseconds 1200 | Out-Null
        $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
        Write-Output "music area: $([int]$music.Width) x $([int]$music.Height)"
    }
}
Add-Result -Step 'no new problem log' -Passed ((Get-ProblemLogCount) -eq $logsAtStart)

$failed = @($script:Results | Where-Object { -not $_.Passed })
Write-Output "SUMMARY ${edition}: $($script:Results.Count - $failed.Count) PASS, $($failed.Count) FAIL"
if ($failed.Count -gt 0) { exit 1 }
Write-Output 'all checks passed'

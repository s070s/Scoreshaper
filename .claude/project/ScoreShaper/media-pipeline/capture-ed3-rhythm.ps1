#Requires -Version 7
# Live look at the Editor's stage 3 rhythm area on the hidden desktop. The script writes one song (Rhythm.gp, 16 bars of 4/4, one guitar track) with the app's own alphaTex
# import and Guitar Pro writer, opens it in the Editor and applies each line through UI Automation (Invoke and posted keys and clicks only, never SendInput):
# Technique > Marks (Stem up bar 1, Stem down bar 2, Break beam here bar 3, Break beam then the same line again = join bar 4, Stem auto), Note > Triplet (bar 5),
# Note > Other tuplet 5:3 (bar 6), Note > Spell flat and Spell sharp (bar 7), Bar > Make slashes and Back to notes (bar 8), Bar > Clean up (bar 9, after a stem, a broken
# beam and a flat were put there), View > Multi-bar rests (bars 10-12 and 14-16 are empty; a section name at bar 14 breaks the run; the cursor opens a run; a click and
# a drag across a collapsed rest are tried). A line is PASS when the undo count rose (a refusal: a sentence appeared and the count stayed) and, for the View switch, the
# picture changed. Then the song is saved, read with the app's own reader (stems, beams, tuplets, spelling, slashes, clean bar) and reopened by a second app start that
# looks at the picture and saves again. Every line is one PASS or FAIL line; the run goes on after a FAIL and ends with exit 1 when any failed. The pictures are
# looked at by a person (stems drawn up or down, tuplet numbers, beams, accidentals, slashes, the multi-bar rest), the script cannot judge them.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-ed3-rhythm.ps1 "-ScriptArguments:-ExePath '<exe>' [-Dark]"
# Pictures: <media>/frames/ed3-rhythm/<theme>-*.png.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [switch]$Dark
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$theme = if ($Dark) { 'dark' } else { 'light' }
$frames = Join-Path $Media 'frames/ed3-rhythm'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter "$theme-*.png" -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'ed3-rhythm-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$songFile = Join-Path $root 'Guitar Tabs/Rhythm.gp'

$baseTemplate = if ($Dark) { 'settings-template-dark.json' } else { 'settings-template.json' }
$quietTemplate = Join-Path $Media "settings-template-ed3-rhythm-$theme.json"
$settings = Get-Content -LiteralPath (Join-Path $Media $baseTemplate) -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

# ---- the song (fret.string, alphaTex): bars 1-2 stems, 3-4 beams, 5-6 tuplets, 7 spelling, 8 slashes, 9 clean up, 10-12 and 14-16 empty bars, 13 notes ---------
$barTexts = @(
    ':4 3.1 5.1 3.1 5.1',
    ':4 0.5 2.5 0.5 2.5',
    ':8 1.2 3.2 5.2 3.2 1.2 3.2 5.2 3.2',
    ':8 1.2 3.2 5.2 3.2 1.2 3.2 5.2 3.2',
    ':8 7.2 7.2 7.2 :4 7.2 7.2 :8 7.2',
    ':16 5.3 5.3 5.3 5.3 5.3 :4 5.3 5.3 :8 5.3 :16 5.3',
    ':4 6.1 6.1 6.1 6.1',
    ':4 5.2 7.2 5.2 7.2',
    ':8 6.1 6.1 6.1 6.1 6.1 6.1 6.1 6.1',
    ':1 r', ':1 r', ':1 r',
    ':4 5.2 7.2 5.2 7.2',
    '\section "Coda" :1 r', ':1 r', ':1 r'
)
$libraryFolder = Split-Path -Parent $ExePath
Add-Type -Path (Join-Path $libraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $libraryFolder 'GuitarProWizard.Core.dll')
$tex = "\title ""Rhythm"" \tempo 100 .`n\track ""Guitar"" \instrument 25 " + (($barTexts) -join ' | ') + ' |'
$demoScore = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex($tex)
[System.IO.File]::WriteAllBytes($songFile, [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($demoScore))
Write-Output "song Rhythm.gp: $($demoScore.MasterBars.Count) bars"

# ---- the app's menus and windows (the same helpers as capture-ed3-bars.ps1) ----------------------------------------------------------------------------------
$script:Results = [System.Collections.Generic.List[object]]::new()

function Add-Result {
    param([string]$Step, [bool]$Passed, [string]$Detail = '')
    $script:Results.Add([pscustomobject]@{ Step = $Step; Passed = $Passed })
    Write-Output ('RESULT {0}: {1}{2}' -f $Step, $(if ($Passed) { 'PASS' } else { 'FAIL' }), $(if ($Detail) { " ($Detail)" } else { '' }))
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

function Get-WindowText {
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    return @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.Name } | ForEach-Object { $_.Current.Name })
}

function Get-UndoCount {
    if ((Get-StatusLine) -match '(\d+) undo steps?') { return [int]$Matches[1] }
    return 0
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
    # The line of that name; a dialog line ends in "..." or an ellipsis character, so a name followed by those matches too.
    param([object[]]$Lines, [string]$Name)
    return @($Lines | Where-Object { $_.Current.Name -eq $Name -or $_.Current.Name -eq "$Name..." -or $_.Current.Name -eq "$Name$([char]0x2026)" }) | Select-Object -Last 1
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
    # Presses the first of the buttons OK, Save over it, Save, Save anyway of the window and waits until it is gone.
    param($Dialog, [string[]]$Accept = @('OK'))
    $button = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $buttons = @($Dialog.FindAll($script:Scope::Descendants, $button))
    $accepting = @($buttons | Where-Object { $_.Current.Name -in $Accept }) | Select-Object -First 1
    if (-not $accepting) { throw "No $($Accept -join '/') button in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    Invoke-Element -Element $accepting
    $deadline = (Get-Date).AddSeconds(8)
    while ((Get-ToolDialog) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    Start-Sleep -Milliseconds 700
}

function Save-LookFrame {
    # A picture of the whole window plus a second one of the music area alone, twice as large ("-music"), so stems and signs can be looked at; the file hash of the
    # whole window is returned so a View switch can be judged by a changed picture.
    param([string]$Name)
    Save-Frame -Name "$theme-$Name" -SettleMilliseconds 900 | Out-Null
    $file = Join-Path $frames "$theme-$Name.png"
    try {
        Add-Type -AssemblyName System.Drawing
        $window = $script:MainWindow.Current.BoundingRectangle
        $music = (Find-Element -Name 'Music' -TimeoutSeconds 5).Current.BoundingRectangle
        $box = [System.Drawing.Rectangle]::new([int]($music.Left - $window.Left), [int]($music.Top - $window.Top), [int]$music.Width, [int]$music.Height)
        $full = [System.Drawing.Bitmap]::FromFile($file)
        try {
            $box.Intersect([System.Drawing.Rectangle]::new(0, 0, $full.Width, $full.Height))
            $zoomed = [System.Drawing.Bitmap]::new($box.Width * 2, $box.Height * 2)
            try {
                $graphics = [System.Drawing.Graphics]::FromImage($zoomed)
                $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.DrawImage($full, [System.Drawing.Rectangle]::new(0, 0, $zoomed.Width, $zoomed.Height), $box, [System.Drawing.GraphicsUnit]::Pixel)
                $graphics.Dispose()
                $zoomed.Save((Join-Path $frames "$theme-$Name-music.png"), [System.Drawing.Imaging.ImageFormat]::Png)
            } finally { $zoomed.Dispose() }
        } finally { $full.Dispose() }
    } catch { Write-Output "no music picture for ${Name}: $($_.Exception.Message)" }
    return (Get-FileHash -LiteralPath $file).Hash
}

function Save-FailFrame {
    param([string]$Step)
    try { $null = Save-LookFrame -Name ('fail-' + ($Step -replace '[^A-Za-z0-9]+', '-')) } catch { Write-Output "no fail picture: $($_.Exception.Message)" }
}

function Save-Song {
    # File > Save through the Save button, then any question or warning window is answered (its words are printed); returns what the app said about the save.
    $before = (Get-Item -LiteralPath $songFile).LastWriteTimeUtc
    Invoke-Element -Element (Find-Element -Name 'Save')
    Start-Sleep -Milliseconds 1500
    $said = @()
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Item -LiteralPath $songFile).LastWriteTimeUtc -le $before -and (Get-Date) -lt $deadline) {
        $dialog = Get-ToolDialog
        if ($dialog) {
            $said += "window '$($dialog.Current.Name)': $((Get-DialogElementName -Dialog $dialog) -join ', ')"
            $null = Save-LookFrame -Name "save-question-$($said.Count)"
            Confirm-Dialog -Dialog $dialog -Accept @('Save over it', 'Save anyway', 'Save', 'OK')
        }
        $refusal = @(Get-WindowText | Where-Object { $_ -match 'nothing was saved|Could not|could not|would lose' })
        if ($refusal.Count -gt 0) { $said += "refused: $($refusal[0])"; break }
        Start-Sleep -Milliseconds 700
    }
    $written = (Get-Item -LiteralPath $songFile).LastWriteTimeUtc -gt $before
    return [pscustomobject]@{ Written = $written; Said = ($said -join ' || ') }
}

function Enter-DialogField {
    # A number field (typed through its value pattern) or a drop-down (Home, then Down as often as the choice is down the list; the box has no Expand or Select pattern).
    param($Dialog, [string]$Box, [string]$Value, [string[]]$Options = @())
    if ($Options.Count -gt 0) {
        $combo = New-Object System.Windows.Automation.AndCondition (
            (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox)),
            (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Box)))
        $element = $Dialog.FindFirst($script:Scope::Descendants, $combo)
        if (-not $element) { throw "No box '$Box' in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
        $element.SetFocus()
        Start-Sleep -Milliseconds 400
        $handle = [IntPtr]$Dialog.Current.NativeWindowHandle
        [EditorInput]::Key($handle, 0x24, 500)
        $downs = [Array]::IndexOf($Options, $Value)
        for ($press = 0; $press -lt $downs; $press++) { [EditorInput]::Key($handle, 0x28, 500) }
        return
    }
    $edit = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Box)))
    $element = $Dialog.FindFirst($script:Scope::Descendants, $edit)
    if (-not $element) { throw "No number field '$Box' in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    Write-ElementValue -Element $element -Value $Value
    Start-Sleep -Milliseconds 400
}

function Invoke-Line {
    # One menu line (a window of its own is filled in through $Fields and confirmed with OK). PASS when the app lives and the undo count rose; with -Refused PASS when
    # a new sentence appeared and the undo count stayed. A picture of the result is saved under $Picture.
    param([string]$Step, [string]$Menu, [string[]]$Group = @(), [string]$Line, [hashtable[]]$Fields = @(), [string]$Picture = '', [switch]$Refused)
    try {
        $undoBefore = Get-UndoCount
        $textBefore = Get-WindowText
        Invoke-MenuPath -Menu $Menu -Group $Group -Line $Line
        if ($Fields.Count -gt 0) {
            $dialog = Wait-ToolDialog
            if (-not $dialog) { throw "No window opened for '$Line'." }
            Write-Output "window '$($dialog.Current.Name)': $((Get-DialogElementName -Dialog $dialog) -join ', ')"
            foreach ($field in $Fields) { Enter-DialogField -Dialog $dialog @field }
            Confirm-Dialog -Dialog $dialog -Accept @('OK')
        }
        $alive = -not $script:AppProcess.HasExited -and $script:AppProcess.Responding
        $news = @()
        foreach ($look in 1..4) {
            $news = @($news + @(Get-WindowText | Where-Object { $textBefore -notcontains $_ -and $_ -notmatch 'undo steps?$' }) | Select-Object -Unique)
            Start-Sleep -Milliseconds 400
        }
        $undoAfter = Get-UndoCount
        $passed = if ($Refused) { $alive -and $undoAfter -eq $undoBefore -and $news.Count -gt 0 } else { $alive -and $undoAfter -gt $undoBefore }
        Add-Result -Step $Step -Passed $passed -Detail "undo steps $undoBefore -> $undoAfter; new texts: $($news -join ' | ')"
        if ($Picture) { $null = Save-LookFrame -Name $(if ($passed) { $Picture } else { "fail-$Picture" }) }
    } catch {
        Add-Result -Step $Step -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (@($stuck.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Cancel'))))[0]) } } catch { Write-Verbose 'no window to close' }
    }
}

# ---- the cursor (the View menu's bar lines and posted keys; $script:BarNow is the bar the cursor is in) ---------------------------------------------------------
$script:BarNow = 1

function Move-ToBar {
    param([int]$Bar)
    if ($Bar -lt $script:BarNow) {
        Invoke-MenuPath -Menu 'View' -Line 'Start of song'
        $script:BarNow = 1
    }
    while ($script:BarNow -lt $Bar) {
        Invoke-MenuPath -Menu 'View' -Line 'End of bar'
        [EditorInput]::Key($script:MainHandle, 0x27, 700)
        $script:BarNow++
    }
}

function Select-Bar {
    param([int]$Bar)
    Move-ToBar -Bar $Bar
    Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
    Start-Sleep -Milliseconds 600
}

function Select-NoteRun {
    # The first note of the bar (Start of bar), then Select right for each further note, so a group of $Count notes is selected; -From moves the start first.
    param([int]$Bar, [int]$Count = 1, [int]$From = 1)
    Move-ToBar -Bar $Bar
    Invoke-MenuPath -Menu 'View' -Line 'Start of bar'
    for ($step = 1; $step -lt $From; $step++) { [EditorInput]::Key($script:MainHandle, 0x27, 500) }
    for ($step = 1; $step -lt $Count; $step++) { Invoke-MenuPath -Menu 'Edit' -Line 'Select right' }
    Start-Sleep -Milliseconds 600
}

# What the reader makes of the saved file.
function Read-SavedBar {
    $score = [GuitarProWizard.Core.Loading.ScoreReader]::LoadFile($songFile)
    $bars = $score.Tracks[0].Staves[0].Bars
    $beatsOf = { param($index) @($bars[$index].Voices[0].Beats) }
    return [pscustomobject]@{
        Stem1 = @(& $beatsOf 0 | ForEach-Object { "$($_.PreferredBeamDirection)" })
        Stem2 = @(& $beatsOf 1 | ForEach-Object { "$($_.PreferredBeamDirection)" })
        Beam3 = @(& $beatsOf 2 | ForEach-Object { "$($_.BeamingMode)" })
        Beam4 = @(& $beatsOf 3 | ForEach-Object { "$($_.BeamingMode)" })
        Tuplet5 = @(& $beatsOf 4 | ForEach-Object { "$($_.TupletNumerator):$($_.TupletDenominator)" })
        Tuplet6 = @(& $beatsOf 5 | ForEach-Object { "$($_.TupletNumerator):$($_.TupletDenominator)" })
        Spelling7 = @(& $beatsOf 6 | ForEach-Object { $_.Notes | ForEach-Object { "$($_.AccidentalMode)" } })
        Slash8 = @(& $beatsOf 7 | ForEach-Object { "$($_.Slashed)" })
        Clean9 = @(& $beatsOf 8 | ForEach-Object { "$($_.BeamingMode)/$($_.PreferredBeamDirection)" })
        BarCount = $score.MasterBars.Count
    }
}

function Open-RhythmSong {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File 'Rhythm.gp'
    Select-FirstNote
    $script:BarNow = 1
}

# ---- the scene -------------------------------------------------------------------------------------------------------------------------------------------------

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-RhythmSong
    $null = Save-LookFrame -Name '1-before'

    $marks = @('Technique', 'Marks')
    Select-Bar -Bar 1
    Invoke-Line -Step 'Technique > Marks > Stem up (bar 1)' -Menu 'Note' -Group $marks -Line 'Stem up' -Picture '2-stem-up-bar1'
    Select-Bar -Bar 2
    Invoke-Line -Step 'Technique > Marks > Stem down (bar 2)' -Menu 'Note' -Group $marks -Line 'Stem down' -Picture '3-stem-down-bar2'
    Invoke-Line -Step 'Technique > Marks > Stem auto (bar 2, back to the page choice)' -Menu 'Note' -Group $marks -Line 'Stem auto' -Picture '3-stem-auto-bar2'
    Invoke-Line -Step 'Technique > Marks > Stem down (bar 2 again)' -Menu 'Note' -Group $marks -Line 'Stem down' -Picture '3-stem-down-bar2-again'

    Select-NoteRun -Bar 3 -From 3 -Count 2
    Invoke-Line -Step 'Technique > Marks > Break beam here (bar 3, after notes 3 and 4)' -Menu 'Note' -Group $marks -Line 'Break beam here' -Picture '4-beam-break-bar3'
    Select-NoteRun -Bar 4 -From 4 -Count 2
    Invoke-Line -Step 'Technique > Marks > Break beam here (bar 4, after notes 4 and 5)' -Menu 'Note' -Group $marks -Line 'Break beam here' -Picture '5-beam-break-bar4'
    Invoke-Line -Step 'Technique > Marks > Break beam here again (bar 4: joins notes 4 and 5 to the next)' -Menu 'Note' -Group $marks -Line 'Break beam here' -Picture '5-beam-join-bar4'

    Select-NoteRun -Bar 5 -Count 3
    Invoke-Line -Step 'Note > Triplet (bar 5, first three eighths)' -Menu 'Note' -Line 'Triplet' -Picture '6-triplet-bar5'
    Select-NoteRun -Bar 6 -Count 5
    Invoke-Line -Step 'Note > Other tuplet 5:3 (bar 6, five sixteenths)' -Menu 'Note' -Line 'Other tuplet' -Picture '7-tuplet-5-3-bar6' -Fields @(@{ Box = 'Ratio'; Value = '5:3' })

    Select-Bar -Bar 7
    Invoke-Line -Step 'Note > Spell sharp (bar 7)' -Menu 'Note' -Line 'Spell sharp' -Picture '8-spell-sharp-bar7'
    Invoke-Line -Step 'Note > Spell flat (bar 7, the one kept for the file)' -Menu 'Note' -Line 'Spell flat' -Picture '8-spell-flat-bar7'

    Select-Bar -Bar 8
    Invoke-Line -Step 'Bar > Make slashes (bar 8)' -Menu 'Bar' -Line 'Make slashes' -Picture '9-slashes-bar8'
    Invoke-Line -Step 'Bar > Back to notes (bar 8)' -Menu 'Bar' -Line 'Back to notes' -Picture '9-back-to-notes-bar8'
    Invoke-Line -Step 'Bar > Make slashes (bar 8 again, kept for the file)' -Menu 'Bar' -Line 'Make slashes' -Picture '9-slashes-bar8-again'

    Select-Bar -Bar 9
    Invoke-Line -Step 'Technique > Marks > Stem up (bar 9, before the clean up)' -Menu 'Note' -Group $marks -Line 'Stem up'
    Select-NoteRun -Bar 9 -From 4 -Count 2
    Invoke-Line -Step 'Technique > Marks > Break beam here (bar 9, before the clean up)' -Menu 'Note' -Group $marks -Line 'Break beam here'
    Select-Bar -Bar 9
    Invoke-Line -Step 'Note > Spell flat (bar 9, before the clean up)' -Menu 'Note' -Line 'Spell flat' -Picture '10-bar9-before-clean-up'
    Invoke-Line -Step 'Bar > Clean up (bar 9)' -Menu 'Bar' -Line 'Clean up' -Picture '10-bar9-after-clean-up'
    Invoke-Line -Step 'Bar > Clean up again (bar 9 is clean: refused with a sentence)' -Menu 'Bar' -Line 'Clean up' -Refused

    $saved = Save-Song
    Add-Result -Step 'Save writes the .gp' -Passed $saved.Written -Detail $saved.Said
    $null = Save-LookFrame -Name '11-after-save'
}

$read = Read-SavedBar
Write-Output "file: stem1 $($read.Stem1 -join ',') | stem2 $($read.Stem2 -join ',') | beam3 $($read.Beam3 -join ',') | beam4 $($read.Beam4 -join ',') | tuplet5 $($read.Tuplet5 -join ',') | tuplet6 $($read.Tuplet6 -join ',') | spell7 $($read.Spelling7 -join ',') | slash8 $($read.Slash8 -join ',') | clean9 $($read.Clean9 -join ';')"
Add-Result -Step 'file: bar 1 stems up' -Passed (@($read.Stem1 | Select-Object -Unique) -join ',' -eq 'Up') -Detail ($read.Stem1 -join ',')
Add-Result -Step 'file: bar 2 stems down' -Passed (@($read.Stem2 | Select-Object -Unique) -join ',' -eq 'Down') -Detail ($read.Stem2 -join ',')
Add-Result -Step 'file: bar 3 beam broken after notes 3 and 4' -Passed ((@($read.Beam3[2..3]) -join ',') -eq 'ForceSplitToNext,ForceSplitToNext') -Detail ($read.Beam3 -join ',')
Add-Result -Step 'file: bar 4 beam joined after notes 4 and 5' -Passed ((@($read.Beam4[3..4]) -join ',') -eq 'ForceMergeWithNext,ForceMergeWithNext') -Detail ($read.Beam4 -join ',')
Add-Result -Step 'file: bar 5 first three beats a triplet' -Passed ((@($read.Tuplet5[0..2]) -join ',') -eq '3:2,3:2,3:2') -Detail ($read.Tuplet5 -join ',')
Add-Result -Step 'file: bar 6 first five beats 5:3' -Passed ((@($read.Tuplet6[0..4]) -join ',') -eq '5:3,5:3,5:3,5:3,5:3') -Detail ($read.Tuplet6 -join ',')
Add-Result -Step 'file: bar 7 notes spelled flat (last line applied)' -Passed (@($read.Spelling7 | Select-Object -Unique) -join ',' -eq 'ForceFlat') -Detail ($read.Spelling7 -join ',')
Add-Result -Step 'file: bar 8 slashes' -Passed (@($read.Slash8 | Select-Object -Unique) -join ',' -eq 'True') -Detail ($read.Slash8 -join ',')
Add-Result -Step 'file: bar 9 clean (no beam or stem choice; a Guitar Pro file writes a sign on every black key, so spelling is not judged)' -Passed (@($read.Clean9 | Select-Object -Unique) -join ',' -eq 'Auto/') -Detail ($read.Clean9 -join ';')

# Session 2: the saved song reopened. View > Multi-bar rests: bars 10-12 and 15-16 become one bar each (bar 14 has a section name, which breaks the run); the cursor opens a
# run bar by bar; a click and a drag over a collapsed rest are tried and what they do is printed (the answer is read from the pictures).
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-RhythmSong
    $beforeSwitch = Save-LookFrame -Name '12-reopened'
    try {
        Invoke-MenuPath -Menu 'View' -Line 'Multi-bar rests'
        $afterSwitch = Save-LookFrame -Name '13-multibar-on'
        Add-Result -Step 'View > Multi-bar rests: the picture changes' -Passed ($afterSwitch -ne $beforeSwitch) -Detail 'bars 10-12 and 15-16 are one bar each'
        $undoNow = Get-UndoCount
        Move-ToBar -Bar 11
        $null = Save-LookFrame -Name '14-multibar-cursor-in-run'
        Move-ToBar -Bar 13
        $null = Save-LookFrame -Name '15-multibar-cursor-away'
        Add-Result -Step 'View > Multi-bar rests: no undo step (screen only)' -Passed ((Get-UndoCount) -eq $undoNow) -Detail "undo steps $undoNow"
    } catch { Add-Result -Step 'View > Multi-bar rests' -Passed $false -Detail $_.Exception.Message }

    # The mouse over the collapsed rest. The places are offsets from the top left of the music, taken from the picture 15 layout (cursor in bar 13): the bar of the run
    # 10-12 is on the third line next to bar 9; the drag goes from bar 9 across the run to bar 13.
    function Get-MusicPoint {
        param([int]$X, [int]$Y)
        $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
        return [EditorInput]::ToClient($script:MainHandle, [int]($music.Left + $X), [int]($music.Top + $Y))
    }
    try {
        $point = Get-MusicPoint -X 732 -Y 395
        [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
        Start-Sleep -Milliseconds 800
        $null = Save-LookFrame -Name '16-multibar-click-on-rest'
        Write-Output "after the click on the collapsed rest: $(Get-StatusLine)"
        $script:BarNow = 99
        Move-ToBar -Bar 13
        $from = Get-MusicPoint -X 500 -Y 376
        $to = Get-MusicPoint -X 820 -Y 385
        [EditorInput]::Drag($script:MainHandle, $from.X, $from.Y, $to.X, $to.Y)
        Start-Sleep -Milliseconds 800
        $null = Save-LookFrame -Name '17-multibar-drag-across-rest'
        Write-Output "after the drag across the collapsed rest: $(Get-StatusLine)"
        Add-Result -Step 'View > Multi-bar rests: a click and a drag over the rest leave the app running' -Passed (-not $script:AppProcess.HasExited -and $script:AppProcess.Responding) -Detail 'what they select is read from pictures 16 and 17'
    } catch { Add-Result -Step 'View > Multi-bar rests: click and drag' -Passed $false -Detail $_.Exception.Message }
}

$failed = @($script:Results | Where-Object { -not $_.Passed })
Write-Output "SUMMARY ${theme}: $($script:Results.Count - $failed.Count) PASS, $($failed.Count) FAIL"
if ($failed.Count -gt 0) { exit 1 }
Write-Output 'all checks passed'

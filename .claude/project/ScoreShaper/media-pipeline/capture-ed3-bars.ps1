#Requires -Version 7
# Live look at the Editor's stage 3 bar area on the hidden desktop. The script writes one song (Bars.gp, 12 bars of 4/4, one guitar track) with the app's own alphaTex
# import and Guitar Pro writer, opens it in the Editor and applies each line of the Bar and View menus through UI Automation (Invoke and posted clicks only, never
# SendInput): Track clef (Treble 8vb, Treble 8va, Bass, Alto, Tenor, Treble), Change clef at this bar (bar 5 Bass, bar 9 Tenor, bar 9 Same as before, bar 9 Alto),
# Pickup bar (4 sixteenths, the cut-off question answered), Barline (bar 3 Double; the last bar is refused with its sentence), View > Bar numbers (Never, First bar of
# each line, Every bar). A line is PASS when the undo count rose (a refusal: a sentence appeared and the count stayed). Then the song is saved, read with the app's own
# reader (clefs, pickup, double bar, bar numbers) and reopened by a second app start that checks the picture and saves again. Every line is one PASS or FAIL line;
# the run goes on after a FAIL and ends with exit 1 when any failed.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-ed3-bars.ps1 "-ScriptArguments:-ExePath '<exe>' [-Dark]"
# Pictures: <media>/frames/ed3-bars/<theme>-*.png.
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
$frames = Join-Path $Media 'frames/ed3-bars'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter "$theme-*.png" -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'ed3-bars-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$songFile = Join-Path $root 'Guitar Tabs/Bars.gp'

$baseTemplate = if ($Dark) { 'settings-template-dark.json' } else { 'settings-template.json' }
$quietTemplate = Join-Path $Media "settings-template-ed3-bars-$theme.json"
$settings = Get-Content -LiteralPath (Join-Path $Media $baseTemplate) -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

# ---- the song (fret.string, alphaTex): 12 bars, so the sheet breaks into several lines --------------------------------------------------------------------
$barTexts = @(1..12 | ForEach-Object { if ($_ % 2) { ':4 5.1 7.1 8.1 7.1' } else { ':8 3.2 5.2 7.2 5.2 3.2 5.2 7.2 5.2' } })
$libraryFolder = Split-Path -Parent $ExePath
Add-Type -Path (Join-Path $libraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $libraryFolder 'GuitarProWizard.Core.dll')
$tex = "\title ""Bars"" \tempo 100 .`n\track ""Guitar"" \instrument 25 " + (($barTexts) -join ' | ') + ' |'
$demoScore = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex($tex)
[System.IO.File]::WriteAllBytes($songFile, [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($demoScore))
Write-Output "song Bars.gp: $($demoScore.MasterBars.Count) bars"

# ---- the app's menus and windows (the same helpers as capture-ed3-marks.ps1) ----------------------------------------------------------------------------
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
    # A picture of the whole window; its file hash is returned so a View switch can be judged by a changed picture.
    param([string]$Name)
    Save-Frame -Name "$theme-$Name" -SettleMilliseconds 900 | Out-Null
    return (Get-FileHash -LiteralPath (Join-Path $frames "$theme-$Name.png")).Hash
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

function Invoke-BarLine {
    # One menu line with a window: the fields are set, the window is confirmed with OK, a question after it (Pickup bar) is answered with its button. PASS when the app
    # lives and the undo count rose; with -Refused PASS when a new sentence appeared and the undo count stayed.
    param([string]$Step, [string]$Menu, [string]$Line, [hashtable[]]$Fields = @(), [string]$Picture = '', [switch]$Refused)
    try {
        $undoBefore = Get-UndoCount
        $textBefore = Get-WindowText
        Invoke-MenuPath -Menu $Menu -Line $Line
        $dialog = Wait-ToolDialog
        if (-not $dialog) { throw "No window opened for '$Line'." }
        Write-Output "window '$($dialog.Current.Name)': $((Get-DialogElementName -Dialog $dialog) -join ', ')"
        foreach ($field in $Fields) { Enter-DialogField -Dialog $dialog @field }
        if ($Picture) { $null = Save-LookFrame -Name "win-$Picture" }
        Confirm-Dialog -Dialog $dialog -Accept @('OK')
        $question = Wait-ToolDialog -Seconds 2
        if ($question) {
            Write-Output "question '$($question.Current.Name)': $((Get-DialogElementName -Dialog $question) -join ', ')"
            Confirm-Dialog -Dialog $question -Accept @('Cut them off', 'OK', 'Yes')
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

$clefWords = @('Treble', 'Treble 8vb', 'Treble 8va', 'Bass', 'Alto', 'Tenor')
$changeWords = @('Same as before') + $clefWords
$numberWords = @('Every bar', 'First bar of each line', 'Never')

# What the reader makes of the saved file.
function Read-SavedBar {
    $score = [GuitarProWizard.Core.Loading.ScoreReader]::LoadFile($songFile)
    $bars = $score.Tracks[0].Staves[0].Bars
    $doubleFlag = [AlphaTab.Model.MasterBar].GetProperty('IsDoubleBar')
    return [pscustomobject]@{
        Clefs = @($bars | ForEach-Object { "$($_.Clef)/$($_.ClefOttava)" })
        Pickup = $score.MasterBars[0].IsAnacrusis
        PickupTicks = $score.MasterBars[0].CalculateDuration()
        Doubles = @(0..($score.MasterBars.Count - 1) | Where-Object { $doubleFlag.GetValue($score.MasterBars[$_]) -eq $true } | ForEach-Object { $_ + 1 })
        Numbers = "$($score.Stylesheet.BarNumberDisplay)"
        BarCount = $score.MasterBars.Count
    }
}

function Open-BarsSong {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File 'Bars.gp'
    Select-FirstNote
}

# ---- the scene -------------------------------------------------------------------------------------------------------------------------------------------

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-BarsSong
    $null = Save-LookFrame -Name '1-before'

    foreach ($clef in 'Treble 8vb', 'Treble 8va', 'Bass', 'Alto', 'Tenor', 'Treble') {
        $slug = $clef -replace '[^A-Za-z0-9]+', '-'
        Invoke-BarLine -Step "Bar > Track clef: $clef" -Menu 'Bar' -Line 'Track clef' -Picture "2-track-clef-$slug" -Fields @(@{ Box = 'Clef'; Value = $clef; Options = $clefWords })
    }
    Invoke-BarLine -Step 'Bar > Change clef at this bar: bar 5 Bass' -Menu 'Bar' -Line 'Change clef at this bar' -Picture '3-change-bar5-bass' -Fields @(@{ Box = 'Bar'; Value = '5' }, @{ Box = 'Clef'; Value = 'Bass'; Options = $changeWords })
    Invoke-BarLine -Step 'Bar > Change clef at this bar: bar 9 Tenor' -Menu 'Bar' -Line 'Change clef at this bar' -Picture '3-change-bar9-tenor' -Fields @(@{ Box = 'Bar'; Value = '9' }, @{ Box = 'Clef'; Value = 'Tenor'; Options = $changeWords })
    Invoke-BarLine -Step 'Bar > Change clef at this bar: bar 9 Same as before (takes the change away)' -Menu 'Bar' -Line 'Change clef at this bar' -Picture '3-change-bar9-same' -Fields @(@{ Box = 'Bar'; Value = '9' }, @{ Box = 'Clef'; Value = 'Same as before'; Options = $changeWords })
    Invoke-BarLine -Step 'Bar > Change clef at this bar: bar 9 Alto' -Menu 'Bar' -Line 'Change clef at this bar' -Picture '3-change-bar9-alto' -Fields @(@{ Box = 'Bar'; Value = '9' }, @{ Box = 'Clef'; Value = 'Alto'; Options = $changeWords })

    Invoke-BarLine -Step 'Bar > Pickup bar: 4 sixteenths (cut-off question answered)' -Menu 'Bar' -Line 'Pickup bar' -Picture '4-pickup-4' -Fields @(@{ Box = 'Pickup in 1/16'; Value = '4' })

    Invoke-BarLine -Step 'Bar > Barline: bar 3 Double' -Menu 'Bar' -Line 'Barline' -Picture '5-barline-bar3-double' -Fields @(@{ Box = 'Bar'; Value = '3' }, @{ Box = 'Barline'; Value = 'Double'; Options = @('Normal', 'Double') })
    Invoke-BarLine -Step 'Bar > Barline: last bar (12) is refused with a sentence' -Menu 'Bar' -Line 'Barline' -Refused -Picture '5-barline-last-refused' -Fields @(@{ Box = 'Bar'; Value = '12' }, @{ Box = 'Barline'; Value = 'Double'; Options = @('Normal', 'Double') })

    foreach ($choice in 'Never', 'First bar of each line', 'Every bar') {
        $slug = $choice -replace '[^A-Za-z0-9]+', '-'
        Invoke-BarLine -Step "View > Bar numbers: $choice" -Menu 'View' -Line 'Bar numbers' -Picture "6-numbers-$slug" -Fields @(@{ Box = 'Show bar numbers'; Value = $choice; Options = $numberWords })
    }
    Invoke-MenuPath -Menu 'View' -Line 'Start of song'
    $null = Save-LookFrame -Name '7-all-lines'

    $saved = Save-Song
    Add-Result -Step 'Save writes the .gp' -Passed $saved.Written -Detail $saved.Said
    $null = Save-LookFrame -Name '8-after-save'
}

# The saved file read with the app's own reader.
$read = Read-SavedBar
Write-Output "file: clefs $($read.Clefs -join ' ') | pickup $($read.Pickup) ($($read.PickupTicks) ticks) | double bars $($read.Doubles -join ',') | numbers $($read.Numbers)"
Add-Result -Step 'file: clefs treble bars 1-4, bass 5-8, alto 9-12' -Passed ((@($read.Clefs[0..3] | Select-Object -Unique) -join ',') -eq 'G2/Regular' -and (@($read.Clefs[4..7] | Select-Object -Unique) -join ',') -eq 'F4/Regular' -and (@($read.Clefs[8..11] | Select-Object -Unique) -join ',') -eq 'C3/Regular') -Detail ($read.Clefs -join ' ')
Add-Result -Step 'file: bar 1 is a pickup of 4 sixteenths' -Passed ($read.Pickup -and [int]$read.PickupTicks -eq 960) -Detail "ticks $($read.PickupTicks)"
Add-Result -Step 'file: only bar 3 has a double barline' -Passed ((@($read.Doubles) -join ',') -eq '3') -Detail ($read.Doubles -join ',')
Add-Result -Step 'file: bar numbers on every bar' -Passed ($read.Numbers -eq 'AllBars') -Detail $read.Numbers

# Session 2: the saved song reopened; the picture is looked at and one more change is saved.
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-BarsSong
    $null = Save-LookFrame -Name '9-reopened'
    Invoke-BarLine -Step 'reopened: Bar > Pickup bar: 0 (full bar again)' -Menu 'Bar' -Line 'Pickup bar' -Picture '10-reopened-pickup-0' -Fields @(@{ Box = 'Pickup in 1/16'; Value = '0' })
    $saved = Save-Song
    Add-Result -Step 'reopened: Save after a reopen is not refused' -Passed $saved.Written -Detail $saved.Said
}
$after = Read-SavedBar
Add-Result -Step 'file after reopen: no pickup, clefs and double bar kept' -Passed (-not $after.Pickup -and (@($after.Doubles) -join ',') -eq '3' -and $after.Clefs[8] -eq 'C3/Regular') -Detail "pickup $($after.Pickup); doubles $($after.Doubles -join ','); clef bar 9 $($after.Clefs[8])"

$failed = @($script:Results | Where-Object { -not $_.Passed })
Write-Output "SUMMARY ${theme}: $($script:Results.Count - $failed.Count) PASS, $($failed.Count) FAIL"
if ($failed.Count -gt 0) { exit 1 }
Write-Output 'all checks passed'

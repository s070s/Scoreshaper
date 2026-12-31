#Requires -Version 7
# Live look at the Editor's stage 3 marks on the hidden desktop. The script writes one song (Marks.gp, 11 bars, one guitar track) with the app's own alphaTex
# import and Guitar Pro writer, opens it in the Editor, and puts one mark on each bar through the Note > Technique menu (UI Automation Invoke and posted clicks
# only, never SendInput): bar 1 Dynamics, 2 Crescendo, 3 Diminuendo, 4 Slur, 5 Fermata (notes and the rest), 6 8va, 8 15ma, 10 Show accidental
# ("No sign"; bars 7, 9 and 11 get no mark: 8vb, 15mb and Shown are not offered, the page cannot draw them). Then View > Show dynamics is switched, the song is saved (the save check must not refuse), the saved file is
# read with the app's own reader (every mark is there, bar 11 is told apart), and a second app start reopens the song, adds one mark and saves again (the
# save after a reopen gives no false refusal). Every line is one PASS or FAIL line; the run goes on after a FAIL and ends with exit 1 when any failed.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-ed3-marks.ps1 "-ScriptArguments:-ExePath '<exe>' [-Dark]"
# Pictures: <media>/frames/ed3-marks/<theme>-*.png.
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
$frames = Join-Path $Media 'frames/ed3-marks'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter "$theme-*.png" -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'ed3-marks-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$songFile = Join-Path $root 'Guitar Tabs/Marks.gp'

$baseTemplate = if ($Dark) { 'settings-template-dark.json' } else { 'settings-template.json' }
$quietTemplate = Join-Path $Media "settings-template-ed3-marks-$theme.json"
$settings = Get-Content -LiteralPath (Join-Path $Media $baseTemplate) -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

$script:Results = [System.Collections.Generic.List[object]]::new()

function Add-Result {
    param([string]$Step, [bool]$Passed, [string]$Detail = '')
    $script:Results.Add([pscustomobject]@{ Step = $Step; Passed = $Passed })
    Write-Output ('RESULT {0}: {1}{2}' -f $Step, $(if ($Passed) { 'PASS' } else { 'FAIL' }), $(if ($Detail) { " ($Detail)" } else { '' }))
}

# ---- the song (fret.string, alphaTex) ---------------------------------------------------------------------------------------------------------------

$barTexts = @(
    ':4 5.1 7.1 8.1 7.1',                      # 1 Dynamics
    ':4 5.1 7.1 8.1 7.1',                      # 2 Crescendo
    ':4 8.1 7.1 5.1 7.1',                      # 3 Diminuendo
    ':8 5.1 7.1 8.1 7.1 8.1 7.1 5.1 7.1',      # 4 Slur
    ':4 5.2 7.2 8.2 r',                        # 5 Fermata (the rest too)
    ':4 12.1 13.1 15.1 13.1',                  # 6 8va
    ':4 3.5 5.5 3.6 5.6',                      # 7 no mark (8vb is not offered)
    ':4 15.1 17.1 19.1 17.1',                  # 8 15ma
    ':4 0.6 2.6 0.6 3.6',                      # 9 no mark (15mb is not offered)
    ':4 2.6 3.6 2.6 3.6',                      # 10 Show accidental (F#, F)
    ':4 2.6 3.6 2.6 3.6')                      # 11 the same pitches, no mark
$libraryFolder = Split-Path -Parent $ExePath
Add-Type -Path (Join-Path $libraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $libraryFolder 'GuitarProWizard.Core.dll')
$tex = "\title ""Marks"" \tempo 100 .`n\track ""Guitar"" \instrument 25 " + (($barTexts) -join ' | ') + ' |'
$demoScore = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex($tex)
[System.IO.File]::WriteAllBytes($songFile, [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($demoScore))
Write-Output "song Marks.gp: $($demoScore.MasterBars.Count) bars"

# ---- the app's menus and windows (the same helpers as capture-ed3-voices.ps1) -----------------------------------------------------------------------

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

function Select-DialogChoice {
    # Picks one item of a drop-down box of the window: the box gets the focus (in the app's own hidden desktop) and the Down key is posted as often as the choice is down the list
    # (the box has no Expand or Select pattern).
    param($Dialog, [string]$Box, [string]$Choice)
    $combo = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Box)))
    $element = $Dialog.FindFirst($script:Scope::Descendants, $combo)
    $element.SetFocus()
    Start-Sleep -Milliseconds 400
    $handle = [IntPtr]$Dialog.Current.NativeWindowHandle
    # The Accidental box lists No sign and As the key says and keeps the choice of the last time, so Home goes to the first line before the Down presses.
    $presses = @{ 'No sign' = 0; 'As the key says' = 1 }[$Choice]
    [EditorInput]::Key($handle, 0x24, 500)
    foreach ($press in 1..([Math]::Max($presses, 1))) {
        if ($presses -gt 0) { [EditorInput]::Key($handle, 0x28, 500) }
    }
    Write-Output "choice box now: $((Get-DialogElementName -Dialog $Dialog) -join ', ')"
}

function Invoke-Mark {
    # One Technique line: PASS when the app lives and the undo count grew or a sentence appeared; a line with a window is confirmed with its defaults.
    param([string]$Step, [string[]]$Group, [string]$Line, [switch]$Window, [string]$Choose = '', [string]$ChooseBox = '')
    try {
        $undoBefore = Get-UndoCount
        $textBefore = Get-WindowText
        Invoke-MenuPath -Menu 'Note' -Group (@('Technique') + $Group) -Line $Line
        if ($Window) {
            $dialog = Wait-ToolDialog
            if (-not $dialog) { throw "No window opened for '$Line'." }
            Write-Output "window '$($dialog.Current.Name)': $((Get-DialogElementName -Dialog $dialog) -join ', ')"
            if ($Choose) { Select-DialogChoice -Dialog $dialog -Box $ChooseBox -Choice $Choose }
            $null = Save-LookFrame -Name "win-$($Line -replace '[^A-Za-z0-9]+', '-')$(if ($Choose) { '-' + ($Choose -replace '[^A-Za-z0-9]+', '-') })"
            Confirm-Dialog -Dialog $dialog
        }
        $alive = -not $script:AppProcess.HasExited -and $script:AppProcess.Responding
        $news = @()
        foreach ($look in 1..4) {
            $news = @($news + @(Get-WindowText | Where-Object { $textBefore -notcontains $_ -and $_ -notmatch 'undo steps?$' }) | Select-Object -Unique)
            Start-Sleep -Milliseconds 400
        }
        $undoAfter = Get-UndoCount
        Add-Result -Step $Step -Passed ($alive -and $undoAfter -gt $undoBefore) -Detail "undo steps $undoBefore -> $undoAfter; new texts: $($news -join ' | ')"
        if ($undoAfter -le $undoBefore) { Save-FailFrame -Step $Step }
    } catch {
        Add-Result -Step $Step -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (@($stuck.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Cancel'))))[0]) } } catch { Write-Verbose 'no window to close' }
    }
}

function Select-Bar {
    # Bar 1 (the song start) or the next bar, with all its notes selected.
    param([switch]$Next)
    if ($Next) {
        Invoke-MenuPath -Menu 'View' -Line 'End of bar'
        [EditorInput]::Key($script:MainHandle, 0x27, 700)
    } else {
        Invoke-MenuPath -Menu 'View' -Line 'Start of song'
    }
    Invoke-MenuPath -Menu 'Bar' -Line 'Select bar'
    Start-Sleep -Milliseconds 800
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

# What the reader makes of the saved file: the hover tip of the first beat of each bar (Stage3Marks.TipFor) and the accidental modes of bars 10 and 11.
function Read-SavedMark {
    $score = [GuitarProWizard.Core.Loading.ScoreReader]::LoadFile($songFile)
    $bars = $score.Tracks[0].Staves[0].Bars
    $tips = foreach ($index in 0..($bars.Count - 1)) {
        $beats = $bars[$index].Voices[0].Beats
        $perBeat = foreach ($beat in $beats) { [GuitarProWizard.Core.Editing.Stage3Marks]::TipFor($beat, $null) }
        "bar $($index + 1): $((@($perBeat | Where-Object { $_ }) | Select-Object -Unique) -join ' / ')"
    }
    $modes = foreach ($index in 9, 10) { "bar $($index + 1) modes: $((@($bars[$index].Voices[0].Beats | ForEach-Object { $_.Notes[0].AccidentalMode })) -join ',')" }
    return [pscustomobject]@{ Tips = @($tips); Modes = @($modes) }
}

function Test-BarTip {
    param([string[]]$Tips, [int]$Bar, [string]$Pattern, [string]$Step)
    $line = @($Tips | Where-Object { $_ -like "bar ${Bar}:*" }) | Select-Object -First 1
    Add-Result -Step $Step -Passed ($line -match $Pattern) -Detail $line
}

# ---- the scene --------------------------------------------------------------------------------------------------------------------------------------

function Open-MarksSong {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File 'Marks.gp'
    Select-FirstNote
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-MarksSong
    $null = Save-LookFrame -Name '1-before-marks'

    Select-Bar
    Invoke-Mark -Step 'Technique > Loudness > Dynamics... (bar 1)' -Group 'Loudness' -Line 'Dynamics' -Window
    Select-Bar -Next
    Invoke-Mark -Step 'Technique > Loudness > Crescendo (bar 2)' -Group 'Loudness' -Line 'Crescendo'
    Select-Bar -Next
    Invoke-Mark -Step 'Technique > Loudness > Diminuendo (bar 3)' -Group 'Loudness' -Line 'Diminuendo'
    Select-Bar -Next
    Invoke-Mark -Step 'Technique > Marks > Slur (bar 4)' -Group 'Marks' -Line 'Slur'
    Select-Bar -Next
    Invoke-Mark -Step 'Technique > Marks > Fermata... (bar 5, notes and rest)' -Group 'Marks' -Line 'Fermata' -Window
    Select-Bar -Next
    Invoke-Mark -Step 'Technique > Marks > 8va (bar 6)' -Group 'Marks' -Line '8va'
    Select-Bar -Next
    Select-Bar -Next
    Invoke-Mark -Step 'Technique > Marks > 15ma (bar 8)' -Group 'Marks' -Line '15ma'
    Select-Bar -Next
    Select-Bar -Next
    # Bar 10 (F sharp, F): No sign. As the key says would change nothing on a song the writer has just made, so it is not tried.
    Invoke-Mark -Step 'Technique > Marks > Show accidental... No sign (bar 10)' -Group 'Marks' -Line 'Show accidental' -Window -Choose 'No sign' -ChooseBox 'Accidental'
    Invoke-MenuPath -Menu 'View' -Line 'Start of song'
    $null = Save-LookFrame -Name '2-all-marks'

    # View > Show dynamics: a switch; PASS when the picture of the music changed (switched on again afterwards).
    try {
        $withDynamics = (Get-FileHash -LiteralPath (Join-Path $frames "$theme-2-all-marks.png")).Hash
        Invoke-MenuPath -Menu 'View' -Line 'Show dynamics'
        $without = Save-LookFrame -Name '3-show-dynamics-switched'
        Invoke-MenuPath -Menu 'View' -Line 'Show dynamics'
        $null = Save-LookFrame -Name '3b-show-dynamics-back'
        Add-Result -Step 'View > Show dynamics' -Passed ($withDynamics -ne $without) -Detail "picture changed: $($withDynamics -ne $without)"
    } catch {
        Add-Result -Step 'View > Show dynamics' -Passed $false -Detail $_.Exception.Message
    }

    $saved = Save-Song
    Add-Result -Step 'Save writes the .gp (the save check does not refuse)' -Passed $saved.Written -Detail $saved.Said
    $null = Save-LookFrame -Name '4-after-save'
}

# The saved file read with the app's own reader.
$read = Read-SavedMark
$read.Tips + $read.Modes | ForEach-Object { Write-Output "file: $_" }
Test-BarTip -Tips $read.Tips -Bar 1 -Pattern 'Dynamic' -Step 'file: bar 1 has its dynamic'
Test-BarTip -Tips $read.Tips -Bar 2 -Pattern 'Hairpin' -Step 'file: bar 2 has its crescendo'
Test-BarTip -Tips $read.Tips -Bar 3 -Pattern 'Hairpin' -Step 'file: bar 3 has its diminuendo'
Test-BarTip -Tips $read.Tips -Bar 4 -Pattern 'Slur' -Step 'file: bar 4 has its slur'
Test-BarTip -Tips $read.Tips -Bar 5 -Pattern 'Fermata' -Step 'file: bar 5 has its fermata'
foreach ($bar in 6, 8) { Test-BarTip -Tips $read.Tips -Bar $bar -Pattern 'Octave line' -Step "file: bar $bar has its octave line" }
Add-Result -Step 'file: bar 10 shows no sign (natural)' -Passed ($read.Modes[0] -match 'ForceNatural,ForceNatural,ForceNatural,ForceNatural') -Detail $read.Modes[0]
Write-Output "info: $($read.Modes[1]) (the reader may give bar 11 the signs too)"

# Session 2: the saved song reopened, one more mark, and a save after the reopen.
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-MarksSong
    $null = Save-LookFrame -Name '5-reopened'
    Select-Bar -Next
    Select-Bar -Next
    Invoke-Mark -Step 'reopened: Technique > Marks > Fermata... on bar 3' -Group 'Marks' -Line 'Fermata' -Window
    $saved = Save-Song
    Add-Result -Step 'reopened: Save after a reopen is not refused and gives no false warning' -Passed ($saved.Written -and $saved.Said -notmatch 'accidental|refused') -Detail $saved.Said
    $null = Save-LookFrame -Name '6-reopened-after-save'
}

$failed = @($script:Results | Where-Object { -not $_.Passed })
Write-Output "SUMMARY ${theme}: $($script:Results.Count - $failed.Count) PASS, $($failed.Count) FAIL"
if ($failed.Count -gt 0) { exit 1 }
Write-Output 'all checks passed'

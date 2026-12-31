#Requires -Version 7
# Live look at the Editor's stage 3 text area on the hidden desktop. The script writes one song (Text.gp, 2 bars of 4/4: a guitar with the section name Intro, and a clarinet)
# with every title field filled (title, subtitle, artist, album, words, music) through the app's own alphaTex import and Guitar Pro writer, opens it in the Editor and sets the
# clarinet to written pitch +2 (Tools > Strings and tuning > Written pitch; concert C is then written in D major: two sharps). Clicks are posted on the music (never SendInput):
#   - a click scan down the title frame finds the line of each box: every hit must open Song information with that line's box focused (UI Automation focus), in the
#     order title, subtitle, artist, album, then words (left half) and music (right half) on their shared row;
#   - the tuning text under the title: its click box opens the Tuning window;
#   - a field is edited in Song information (the frame changes, one undo step), Edit > Undo puts the picture and the step count back;
#   - a second field is edited and kept, the song is saved and read with the app's own reader (fields, section name, written pitch), and a second app start reopens it:
#     a click on the line opens Song information with the saved text.
# Every line is one PASS or FAIL line; the run goes on after a FAIL and ends with exit 1 when any failed. The pictures are looked at by a person (the script cannot judge them).
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-ed3-text.ps1 "-ScriptArguments:-ExePath '<exe>' [-Dark]"
# Pictures: <media>/frames/ed3-text/<theme>-*.png.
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
$frames = Join-Path $Media 'frames/ed3-text'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter "$theme-*.png" -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'ed3-text-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$songFile = Join-Path $root 'Guitar Tabs/Text.gp'

$baseTemplate = if ($Dark) { 'settings-template-dark.json' } else { 'settings-template.json' }
$quietTemplate = Join-Path $Media "settings-template-ed3-text-$theme.json"
$settings = Get-Content -LiteralPath (Join-Path $Media $baseTemplate) -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

# ---- the song: every title field, the section name Intro on bar 1, a guitar (its tuning text shows under the title) and a clarinet in concert C --------------------------
$fields = [ordered]@{ Title = 'Live Look Title'; Subtitle = 'The Subtitle'; Artist = 'Some Artist'; Album = 'Some Album'; Words = 'Word Writer'; Music = 'Music Writer' }
$tex = "\title ""$($fields.Title)"" \subtitle ""$($fields.Subtitle)"" \artist ""$($fields.Artist)"" \album ""$($fields.Album)"" \words ""$($fields.Words)"" \music ""$($fields.Music)"" \tempo 100 .`n" +
    '\track "Guitar" \instrument 25 \section "Intro" :4 0.4 2.4 3.3 0.3 | :4 2.3 0.2 3.2 5.2 | ' +
    '\track "Clarinet" \instrument 71 :4 c4 d4 e4 f4 | :4 g4 a4 b4 c5 |'
$libraryFolder = Split-Path -Parent $ExePath
Add-Type -Path (Join-Path $libraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $libraryFolder 'GuitarProWizard.Core.dll')
$demoScore = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex($tex)
[System.IO.File]::WriteAllBytes($songFile, [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($demoScore))
Write-Output "song Text.gp: $($demoScore.Tracks.Count) tracks, $($demoScore.MasterBars.Count) bars"

# ---- the app's menus and windows (the same helpers as capture-ed3-tracks.ps1) -------------------------------------------------------------------------------------
$script:Results = [System.Collections.Generic.List[object]]::new()
$songInformationTitle = 'Song information'
$albumEdited = 'Edited Album'
$titleEdited = 'A Much Longer Edited Title'
# Where the lines are in the music area at 1920 x 1080 (pixels from its left): the page centre (title, subtitle, artist, album), the Words text on the left and the Music text on the right.
$centreColumn = 597
$leftColumn = 300
$rightColumn = 894
$rowTolerance = 12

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
    do { $dialog = Get-ToolDialog; if ($dialog) { return $dialog }; Start-Sleep -Milliseconds 250 } while ((Get-Date) -lt $deadline)
    return $null
}

function Get-DialogElementName {
    param($Dialog)
    return @($Dialog.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { "$($_.Current.ControlType.ProgrammaticName -replace 'ControlType\.','')='$($_.Current.Name)'" })
}

function Confirm-Dialog {
    # Presses the first of the buttons named in $Accept of the window and waits until it is gone.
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
    # A picture of the whole window plus a second one of the music area alone, twice as large ("-music"); the hash of the music picture is returned, so a change of the
    # drawing is told from a change of the status line.
    param([string]$Name)
    Save-Frame -Name "$theme-$Name" -SettleMilliseconds 900 | Out-Null
    $file = Join-Path $frames "$theme-$Name.png"
    $musicFile = Join-Path $frames "$theme-$Name-music.png"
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
                $zoomed.Save($musicFile, [System.Drawing.Imaging.ImageFormat]::Png)
            } finally { $zoomed.Dispose() }
        } finally { $full.Dispose() }
    } catch { Write-Output "no music picture for ${Name}: $($_.Exception.Message)" }
    if (Test-Path -LiteralPath $musicFile) { return (Get-FileHash -LiteralPath $musicFile).Hash }
    return (Get-FileHash -LiteralPath $file).Hash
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

function Get-DialogEdit {
    param($Dialog, [string]$Box)
    $edit = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Box)))
    $element = $Dialog.FindFirst($script:Scope::Descendants, $edit)
    if (-not $element) { throw "No box '$Box' in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    return $element
}

function Invoke-Line {
    # One menu line with one number box filled in and confirmed with OK. PASS when the app lives and the undo count rose.
    param([string]$Step, [string]$Menu, [string[]]$Group = @(), [string]$Line, [string]$Box, [string]$Value)
    try {
        $undoBefore = Get-UndoCount
        Invoke-MenuPath -Menu $Menu -Group $Group -Line $Line
        $dialog = Wait-ToolDialog
        if (-not $dialog) { throw "No window opened for '$Line'." }
        Write-ElementValue -Element (Get-DialogEdit -Dialog $dialog -Box $Box) -Value $Value
        Start-Sleep -Milliseconds 400
        Confirm-Dialog -Dialog $dialog -Accept @('OK')
        Start-Sleep -Milliseconds 1200
        $undoAfter = Get-UndoCount
        Add-Result -Step $Step -Passed (-not $script:AppProcess.HasExited -and $undoAfter -gt $undoBefore) -Detail "undo steps $undoBefore -> $undoAfter"
    } catch {
        Add-Result -Step $Step -Passed $false -Detail $_.Exception.Message
        try { $stuck = Get-ToolDialog; if ($stuck) { Invoke-Element -Element (Find-Element -Name 'Cancel' -Root $stuck -TimeoutSeconds 2) } } catch { Write-Verbose 'no window to close' }
    }
}

function Select-ActiveTrack {
    # Track > Previous track as often as there are tracks (it stays on the first), then Next track up to the wanted one (0-based).
    param([int]$Track)
    foreach ($press in 1..3) { Invoke-MenuPath -Menu 'Track' -Line 'Previous track' }
    for ($press = 0; $press -lt $Track; $press++) { Invoke-MenuPath -Menu 'Track' -Line 'Next track' }
}

function Invoke-EditLine {
    # Edit > Undo or Redo (the line may carry the name of the step after the word).
    param([string]$Word)
    $lines = Open-MenuBarMenu -Name 'Edit'
    if (-not $lines) { throw 'The Edit menu did not open.' }
    $target = @($lines | Where-Object { $_.Current.Name -like "$Word*" }) | Select-Object -First 1
    if (-not $target) { throw "No $Word line in the Edit menu." }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 1200
}

function Open-TextSong {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File 'Text.gp'
    Select-FirstNote
}

# ---- this script's own helpers: clicks on the title frame, the focused box of Song information ---------------------------------------------------------------------

function Invoke-MusicClick {
    # A posted click at an offset (pixels) from the top left of the music area.
    param([int]$Left, [int]$Top)
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $point = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left + $Left), [int]($music.Top + $Top))
    [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
}

function Get-FocusedBox {
    # The name of the text box of the window that has the keyboard focus (waits a moment for the focus to settle).
    param($Dialog)
    $edit = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)
    $deadline = (Get-Date).AddSeconds(3)
    do {
        $focused = @($Dialog.FindAll($script:Scope::Descendants, $edit) | Where-Object { $_.Current.HasKeyboardFocus }) | Select-Object -First 1
        if ($focused) { return $focused.Current.Name }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return ''
}

function Close-ToolDialog {
    param($Dialog)
    try { Invoke-Element -Element (Find-Element -Name 'Cancel' -Root $Dialog -TimeoutSeconds 3) } catch { [EditorInput]::Key([IntPtr]$Dialog.Current.NativeWindowHandle, 0x1B, 500) }
    $deadline = (Get-Date).AddSeconds(5)
    while ((Get-ToolDialog) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    Start-Sleep -Milliseconds 500
}

function Find-TitleHit {
    # Clicks down one column of the music area (every $Step pixels from $FromTop) until the window that opens is not Song information, or the box named in $StopAt is hit.
    # Returns every first hit of a box as { Column, Top, Window, Box }. A hit window is closed with Cancel.
    param([int]$Column, [int]$FromTop = 4, [int]$ToTop = 330, [int]$Step = 6, [string[]]$StopAt = @())
    $hits = @()
    for ($top = $FromTop; $top -le $ToTop; $top += $Step) {
        Invoke-MusicClick -Left $Column -Top $top
        $dialog = Wait-ToolDialog -Seconds 1
        if (-not $dialog) { continue }
        $name = $dialog.Current.Name
        $box = if ($name -eq $songInformationTitle) { Get-FocusedBox -Dialog $dialog } else { '' }
        $label = if ($box) { $box } else { $name }
        if (-not ($hits | Where-Object { $_.Box -eq $label })) { $hits += [pscustomobject]@{ Column = $Column; Top = $top; Window = $name; Box = $label } }
        Close-ToolDialog -Dialog $dialog
        if ($label -in $StopAt -or $name -ne $songInformationTitle) { break }
    }
    return $hits
}

function Open-TitleLine {
    # A click on a hit found before: Song information opens (returned, with the focused box in -Focused).
    param($Hit)
    Invoke-MusicClick -Left $Hit.Column -Top $Hit.Top
    return (Wait-ToolDialog -Seconds 4)
}

function Edit-SongField {
    # Click on the line of $Hit, type the new text into its box and press OK.
    param($Hit, [string]$Value)
    $dialog = Open-TitleLine -Hit $Hit
    if (-not $dialog -or $dialog.Current.Name -ne $songInformationTitle) { throw "Song information did not open for the $($Hit.Box) line." }
    Write-ElementValue -Element (Get-DialogEdit -Dialog $dialog -Box $Hit.Box) -Value $Value
    Start-Sleep -Milliseconds 400
    Confirm-Dialog -Dialog $dialog -Accept @('OK')
    Start-Sleep -Milliseconds 1200
}

# ---- session 1: the lines ---------------------------------------------------------------------------------------------------------------------------------------

$script:Hits = @{}
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-TextSong
    $null = Save-LookFrame -Name '1-before'

    Select-ActiveTrack -Track 1
    Invoke-Line -Step 'Tools > Strings and tuning > Written pitch (clarinet +2)' -Menu 'Tools' -Group @('Strings and tuning') -Line 'Written pitch' -Box 'Written higher than it sounds, in semitones' -Value '2'
    Select-ActiveTrack -Track 0
    $null = Save-LookFrame -Name '2-title-frame'
    Write-Output "start: undo steps $(Get-UndoCount)"

    # The scan: the centre column finds the lines drawn across the page (title, subtitle, artist, album), the left and the right column the shared Words and Music row.
    $hits = @()
    $hits += Find-TitleHit -Column $centreColumn -StopAt @('Album')
    $hits += Find-TitleHit -Column $leftColumn -StopAt @('Words')
    $hits += Find-TitleHit -Column $rightColumn -StopAt @('Music')
    foreach ($hit in $hits) { Write-Output "hit: column $($hit.Column) top $($hit.Top) window '$($hit.Window)' box '$($hit.Box)'" }
    foreach ($hit in $hits) { $script:Hits[$hit.Box] = $hit }
    foreach ($box in 'Title', 'Subtitle', 'Artist', 'Album', 'Words', 'Music') {
        $found = $script:Hits[$box]
        $passed = $null -ne $found -and $found.Window -eq $songInformationTitle
        Add-Result -Step "click on the $box line opens Song information with the $box box focused" -Passed $passed -Detail $(if ($found) { "top $($found.Top), column $($found.Column)" } else { "hits: $(($hits | ForEach-Object { "$($_.Top)=$($_.Box)" }) -join ', ')" })
    }
    $tops = @('Title', 'Subtitle', 'Artist', 'Album') | ForEach-Object { if ($script:Hits[$_]) { $script:Hits[$_].Top } else { -1 } }
    $inOrder = ($tops[0] -lt $tops[1]) -and ($tops[1] -lt $tops[2]) -and ($tops[2] -lt $tops[3]) -and ($tops[0] -ge 0)
    Add-Result -Step 'the lines are in the order title, subtitle, artist, album' -Passed $inOrder -Detail "tops $($tops -join ', ')"
    $wordsHit = $script:Hits['Words']
    $musicHit = $script:Hits['Music']
    $sameRow = $wordsHit -and $musicHit -and [Math]::Abs($wordsHit.Top - $musicHit.Top) -le $rowTolerance -and $wordsHit.Top -gt $tops[3] -and $wordsHit.Column -lt $musicHit.Column
    Add-Result -Step 'Words (left) and Music (right) share one row under the album' -Passed ([bool]$sameRow) -Detail "words top $($wordsHit.Top), music top $($musicHit.Top)"

    # A field is edited in Song information: the frame changes by one undo step, Undo puts the picture and the step count back.
    try {
        $titleHit = $script:Hits['Title']
        $hashBefore = Save-LookFrame -Name '3-title-before'
        $undoBefore = Get-UndoCount
        Edit-SongField -Hit $titleHit -Value $titleEdited
        $hashEdited = Save-LookFrame -Name '4-title-edited'
        $undoEdited = Get-UndoCount
        Add-Result -Step 'edit Title in Song information: the frame changes, one undo step' -Passed ($hashEdited -ne $hashBefore -and $undoEdited -eq $undoBefore + 1) -Detail "undo steps $undoBefore -> $undoEdited"
        Invoke-EditLine -Word 'Undo'
        $hashUndone = Save-LookFrame -Name '5-title-undone'
        $undoUndone = Get-UndoCount
        Add-Result -Step 'Edit > Undo: the frame and the undo count are back' -Passed ($hashUndone -eq $hashBefore -and $undoUndone -eq $undoBefore) -Detail "undo steps $undoUndone; picture $(if ($hashUndone -eq $hashBefore) { 'same as before' } else { 'differs' })"
    } catch { Add-Result -Step 'edit Title and Undo' -Passed $false -Detail $_.Exception.Message }

    # A second field is edited and kept for the file.
    try {
        $undoBefore = Get-UndoCount
        Edit-SongField -Hit $script:Hits['Album'] -Value $albumEdited
        $null = Save-LookFrame -Name '6-album-edited'
        Add-Result -Step 'edit Album in Song information (kept)' -Passed ((Get-UndoCount) -eq $undoBefore + 1) -Detail "undo steps $undoBefore -> $(Get-UndoCount)"
    } catch { Add-Result -Step 'edit Album' -Passed $false -Detail $_.Exception.Message }

    # The tuning text under the title: a click scan from just below the Words and Music row down the left column ends at the Tuning window.
    try {
        $from = if ($script:Hits['Words']) { $script:Hits['Words'].Top + 6 } else { 4 }
        $tuningHit = @(Find-TitleHit -Column $leftColumn -FromTop $from -Step 4 -StopAt @('none'))
        $tuning = $tuningHit | Where-Object { $_.Window -ne $songInformationTitle } | Select-Object -First 1
        Add-Result -Step 'tuning text: its click box opens the Tuning window' -Passed ($null -ne $tuning -and $tuning.Window -like '*Tuning*') -Detail $(if ($tuning) { "window '$($tuning.Window)' at top $($tuning.Top)" } else { 'no window opened' })
        $null = Save-LookFrame -Name '7-after-tuning-click'
    } catch { Add-Result -Step 'tuning text click' -Passed $false -Detail $_.Exception.Message }

    $saved = Save-Song
    Add-Result -Step 'Save writes the .gp' -Passed $saved.Written -Detail $saved.Said
    $null = Save-LookFrame -Name '8-after-save'
}

# ---- the saved file, read with the app's own reader ---------------------------------------------------------------------------------------------------------------
$score = [GuitarProWizard.Core.Loading.ScoreReader]::LoadFile($songFile)
$texts = "$($score.Title)|$($score.SubTitle)|$($score.Artist)|$($score.Album)|$($score.Words)|$($score.Music)"
$wanted = "$($fields.Title)|$($fields.Subtitle)|$($fields.Artist)|$albumEdited|$($fields.Words)|$($fields.Music)"
Add-Result -Step 'file: every field kept, the edited Album saved, the undone Title as before' -Passed ($texts -eq $wanted) -Detail $texts
Add-Result -Step 'file: the section name Intro is on bar 1' -Passed ($score.MasterBars[0].Section.Text -eq 'Intro') -Detail "section '$($score.MasterBars[0].Section.Text)'"
Add-Result -Step 'file: the clarinet is written +2' -Passed ([int]$score.Tracks[1].Staves[0].DisplayTranspositionPitch -eq -2) -Detail "display transposition $($score.Tracks[1].Staves[0].DisplayTranspositionPitch)"
$clarinetKeys = @($score.Tracks[1].Staves[0].Bars | ForEach-Object { [int]$_.KeySignature })
Add-Result -Step 'file: read back, the clarinet bars keep concert C (the Editor moves it to two sharps once)' -Passed (($clarinetKeys -join ',') -eq '0,0') -Detail "bar keys $($clarinetKeys -join ',')"

# ---- session 2: the saved song reopened ---------------------------------------------------------------------------------------------------------------------------
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Open-TextSong
    $null = Save-LookFrame -Name '10-reopened'
    foreach ($box in 'Title', 'Album') {
        try {
            $dialog = Open-TitleLine -Hit $script:Hits[$box]
            if (-not $dialog -or $dialog.Current.Name -ne $songInformationTitle) { throw "Song information did not open for the $box line." }
            $focused = Get-FocusedBox -Dialog $dialog
            $shown = (Get-DialogEdit -Dialog $dialog -Box $box).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
            $expected = if ($box -eq 'Title') { $fields.Title } else { $albumEdited }
            if ($box -eq 'Album') { $null = Save-LookFrame -Name '11-reopened-song-information' }
            Add-Result -Step "reopened: the $box line opens Song information with the saved text" -Passed ($focused -eq $box -and $shown -eq $expected) -Detail "focus '$focused', box shows '$shown'"
            Close-ToolDialog -Dialog $dialog
        } catch {
            Add-Result -Step "reopened: the $box line" -Passed $false -Detail $_.Exception.Message
            try { $stuck = Get-ToolDialog; if ($stuck) { Close-ToolDialog -Dialog $stuck } } catch { Write-Verbose 'no window to close' }
        }
    }
}

$failed = @($script:Results | Where-Object { -not $_.Passed })
Write-Output "SUMMARY ${theme}: $($script:Results.Count - $failed.Count) PASS, $($failed.Count) FAIL"
if ($failed.Count -gt 0) { exit 1 }
Write-Output 'all checks passed'

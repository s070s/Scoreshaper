#Requires -Version 7
# 2.9.0 release walk, part 1: the Editor's keys and typing on the hidden desktop (SS-ED4-RELEASE-WALK). The script writes one song (Keys.gp: a guitar and a rhythm track,
# full 4/4 bars and one short bar 5) with the app's own alphaTex import and Guitar Pro writer, opens it in the Editor and checks, with UI Automation and posted keys only
# (modifiers held in the app's key state, never SendInput):
#   Guitar Pro 8 keys: - longer and + shorter, Enter and a number on the staff, A to G do nothing, F4 (bar length marks and the Song check list, F4 again takes them off),
#   Ctrl+M (Tempo window), F9 (Loop), Alt+Enter (full screen and back), Ctrl+Shift+B (mixer sliders), Shift+Up and Shift+Down (velocity), B (Bend window);
#   Ctrl+Q Find a tool (menu lines with their keys and group; a greyed line says why); the spoken cursor (its UI Automation name follows the cursor);
#   empty space: Delete on a note leaves no rest sign and a red bar number, typing fills it, Alt+Insert asks how many bars, deleting every bar keeps bar 1;
#   the status line picks (Track, Typing goes to, Entry mode, Active voice, Bar), the Voice menu (Alt+O) and the toolbar voice buttons; a bar made by Right past the end
#   shows the notes typed in it; Settings > Editor keys: a key taken by another action is refused, a free key is given and works in the score.
# Every check is one RESULT line (PASS, FAIL or NOT TESTABLE); the walk goes on after a FAIL and ends with exit 1 when any failed. -Demo runs the Demo build (Save stays off).
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-290-keys.ps1 "-ScriptArguments:-ExePath '<exe>' [-Demo]"
# Pictures: <media>/frames/290-walk/keys-<edition>-*.png.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [switch]$Demo
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'walk290-lib.ps1')

$edition = if ($Demo) { 'demo' } else { 'full' }
$frames = Join-Path $Media 'frames/290-walk'
Initialize-Walk290 -Tag "keys-$edition" -Frames $frames -ExePath $ExePath
$root = Join-Path $Media "290-keys-songs-$edition"
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Walk290Song -Path (Join-Path $root 'Guitar Tabs/Keys.gp') -Tex ("\title ""Keys"" \tempo 100 .`n" +
    '\track "Guitar" \instrument 25 :4 5.3 7.3 r r | 5.2 5.2 5.2 5.2 | 0.1 0.1 0.1 0.1 | 3.4 3.4 3.4 3.4 | 3.4 3.4 | 5.3 5.3 5.3 5.3 | ' +
    '\track "Rhythm" \instrument 29 :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 | 0.6 0.6 0.6 0.6 |')
$template = Write-Walk290Template -Media $Media -Name "290-keys-$edition"
$logsAtStart = Get-NewProblemLogCount

function Test-KeyEdit {
    # Presses a key on the cursor's note and judges the change by the undo count and the spoken cursor; the edit is undone afterwards.
    param([string]$Step, [string]$Key, [switch]$Ctrl, [switch]$Shift, [string]$SpokenPattern = '', [switch]$KeepEdit)
    Invoke-Check -Step $Step -Check {
        $undoBefore = Get-UndoCount
        $spokenBefore = Get-SpokenText
        $textsBefore = Get-WindowText
        Send-Key -Key $Key -Ctrl:$Ctrl -Shift:$Shift -Wait 900
        $undoAfter = Get-UndoCount
        # A busy app (still drawing) may show the change a moment later: read once more before judging.
        if ($undoAfter -eq $undoBefore) { Start-Sleep -Milliseconds 1500; $undoAfter = Get-UndoCount }
        $spokenAfter = Get-SpokenText
        $said = @(Get-WindowText | Where-Object { $textsBefore -notcontains $_ -and $_ -notmatch 'undo steps?$|^Bar \d+, beat \d' }) -join ' / '
        $passed = $undoAfter -gt $undoBefore -and (-not $SpokenPattern -or $spokenAfter -match $SpokenPattern)
        if (-not $KeepEdit -and $undoAfter -gt $undoBefore) { Undo-Step }
        @{ Passed = $passed; Detail = "undo $undoBefore -> $undoAfter; spoken '$spokenBefore' -> '$spokenAfter'; said '$said'" }
    }
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1600 -Height 1000 -SettingsTemplate $template -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    $title = $script:MainWindow.Current.Name
    Add-Result -Step "starts as the $edition edition (window '$title')" -Passed $(if ($Demo) { $title -like '*Demo*' } else { $title -notlike '*Demo*' })
    Open-WalkEditorSong -File 'Keys.gp'
    Save-WalkFrame -Name '01-song-open' | Out-Null
    Write-Output "status: $(Get-StatusLine)"

    # ---- spoken cursor ----
    Invoke-Check -Step 'spoken cursor: the live region names bar, beat, string, fret, length and note, and follows the cursor' -Check {
        Move-ToBeat -Bar 1 -Beat 1
        $first = Get-SpokenText
        Send-Key -Key Right -Wait 600
        $second = Get-SpokenText
        @{ Passed = ($first -match '^Bar 1, beat 1, string \d, fret 5, quarter note' -and $second -match '^Bar 1, beat 2, .*fret 7'); Detail = "'$first' then '$second'" }
    }

    # ---- Guitar Pro 8 note keys ----
    # On the last bar: a longer note pushes the music after it, and the short bar 5 (kept for F4) rightly refuses a push through it.
    Move-ToBeat -Bar 6 -Beat 1
    Test-KeyEdit -Step 'key - makes the note longer (quarter to half)' -Key Subtract -SpokenPattern 'half note'
    Move-ToBeat -Bar 1 -Beat 1
    Test-KeyEdit -Step 'key + makes the note shorter (quarter to eighth)' -Key Add -SpokenPattern 'eighth note'

    # The staff: Tab sends typing there; bar 1 beat 3 is a rest.
    Move-ToBeat -Bar 1 -Beat 3
    Send-Key -Key Tab -Wait 700
    Invoke-Check -Step 'Tab sends typing to the staff (Typing goes to)' -Check { $choice = Get-ListChoice -Name 'Typing goes to'; @{ Passed = ($choice -eq 'Staff'); Detail = "Typing goes to: $choice" } }
    Invoke-Check -Step 'Enter on the staff writes a note on the rest (the cursor goes on; one beat back is the note)' -Check {
        $undoBefore = Get-UndoCount
        Send-Key -Key Enter -Wait 900
        $undoAfter = Get-UndoCount
        $next = Get-SpokenText
        Send-Key -Key Left -Wait 600
        $written = Get-SpokenText
        if ($undoAfter -gt $undoBefore) { Undo-Step }
        Move-ToBeat -Bar 1 -Beat 3
        @{ Passed = ($undoAfter -gt $undoBefore -and $written -match '^Bar 1, beat 3, string \d, fret \d+'); Detail = "undo $undoBefore -> $undoAfter; cursor after '$next'; one back '$written'" }
    }
    Test-KeyEdit -Step 'a number on the staff writes that fret on the nearest string (5)' -Key D5 -SpokenPattern 'fret 5'
    Invoke-Check -Step 'A to G on the staff write nothing' -Check {
        $undoBefore = Get-UndoCount
        $spokenBefore = Get-SpokenText
        foreach ($letter in 'A', 'B', 'C', 'D', 'E', 'F', 'G') { if ($letter -ne 'B') { Send-Key -Key $letter -Wait 300 } }
        Start-Sleep -Milliseconds 600
        $spokenAfter = Get-SpokenText
        $undoAfter = Get-UndoCount
        Close-StrayDialog
        @{ Passed = ($undoAfter -eq $undoBefore -and $spokenAfter -eq $spokenBefore); Detail = "A, C, D, E, F, G pressed (B opens the Bend window and is checked on its own); undo $undoBefore -> $undoAfter; spoken '$spokenAfter'" }
    }
    Send-Key -Key Tab -Wait 700
    Save-WalkFrame -Name '02-after-note-keys' | Out-Null

    # ---- velocity, Bend, Tempo ----
    Move-ToBeat -Bar 2 -Beat 1
    Invoke-Check -Step 'B with nothing selected says to select first (tools work on the selection)' -Check {
        $textsBefore = Get-WindowText
        Send-Key -Key B -Wait 900
        $said = @(Get-WindowText | Where-Object { $textsBefore -notcontains $_ }) -join ' / '
        Close-StrayDialog
        @{ Passed = ($said -match 'Select'); Detail = "said '$said'" }
    }
    # The velocity keys work on the selection (bar 2); the Details panel shows the velocity of the note under the cursor (bar 2 beat 1).
    Move-ToBeat -Bar 2 -Beat 1 -OnNote
    $velocityAtStart = Get-SidePanelValue -Name 'Velocity'
    Invoke-MenuLine -Label 'Select bar' | Out-Null
    Invoke-Check -Step 'Shift+Up raises the velocity of the selected notes (Increase velocity)' -Check {
        $undoBefore = Get-UndoCount
        Send-Key -Key Up -Shift -Wait 900
        $after = Get-SidePanelValue -Name 'Velocity'
        @{ Passed = ((Get-UndoCount) -gt $undoBefore -and [int]"0$after" -gt [int]"0$velocityAtStart"); Detail = "Velocity $velocityAtStart -> $after; undo $undoBefore -> $(Get-UndoCount)" }
    }
    Invoke-Check -Step 'Shift+Down lowers the velocity of the selected notes (Decrease velocity)' -Check {
        $before = Get-SidePanelValue -Name 'Velocity'
        $undoBefore = Get-UndoCount
        Send-Key -Key Down -Shift -Wait 900
        $after = Get-SidePanelValue -Name 'Velocity'
        @{ Passed = ((Get-UndoCount) -gt $undoBefore -and [int]"0$after" -lt [int]"0$before"); Detail = "Velocity $before -> $after; undo $undoBefore -> $(Get-UndoCount)" }
    }
    Undo-Step -Count 2
    Invoke-Check -Step 'B opens the Bend window (with its graph) for the selected notes; Cancel leaves the music as it was' -Check {
        $undoBefore = Get-UndoCount
        Send-Key -Key B -Wait 600
        $dialog = Wait-ToolDialog -Seconds 6
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no window opened' } }
        $name = $dialog.Current.Name
        $elements = Get-DialogElementName -Dialog $dialog
        Save-WalkFrame -Name '03-bend-window' -DialogsOnly | Out-Null
        Confirm-Dialog -Dialog $dialog -Accept @('Cancel')
        $undoAfter = Get-UndoCount
        Save-WalkFrame -Name '03b-bend-cancelled' | Out-Null
        @{ Passed = ($name -like 'Bend*' -and $undoAfter -eq $undoBefore); Detail = "window '$name'; undo $undoBefore -> $undoAfter after Cancel; $(($elements | Select-Object -First 25) -join ', ')" }
    }
    Send-Key -Key Escape -Wait 400
    Invoke-Check -Step 'Ctrl+M opens the Tempo window; Cancel leaves the music as it was' -Check {
        $undoBefore = Get-UndoCount
        Send-Key -Key M -Ctrl -Wait 600
        $dialog = Wait-ToolDialog -Seconds 6
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no window opened' } }
        $name = $dialog.Current.Name
        $elements = Get-DialogElementName -Dialog $dialog
        Save-WalkFrame -Name '04-tempo-window' -DialogsOnly | Out-Null
        Confirm-Dialog -Dialog $dialog -Accept @('Cancel')
        $undoAfter = Get-UndoCount
        @{ Passed = ($name -like 'Tempo*' -and $undoAfter -eq $undoBefore); Detail = "window '$name'; undo $undoBefore -> $undoAfter after Cancel; $(($elements | Select-Object -First 20) -join ', ')" }
    }

    # ---- F9, Alt+Enter, Ctrl+Shift+B ----
    Invoke-Check -Step 'F9 switches the loop on and off' -Check {
        $before = Get-ToggleOn -Name 'Loop'
        Send-Key -Key F9 -Wait 700
        $middle = Get-ToggleOn -Name 'Loop'
        Send-Key -Key F9 -Wait 700
        $after = Get-ToggleOn -Name 'Loop'
        @{ Passed = ($middle -ne $before -and $after -eq $before); Detail = "Loop $before -> $middle -> $after" }
    }
    Invoke-Check -Step 'Alt+Enter switches full screen on and off' -Check {
        # Full screen takes the window frame away and covers the whole screen exactly (a maximised window with a frame hangs over the edges by its
        # border, e.g. -8,-8); leaving it brings the frame back.
        Add-Type -AssemblyName System.Windows.Forms
        $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $wholeScreen = "0,0 $($screen.Width)x$($screen.Height)"
        $state = {
            $box = [WindowShot]::Bounds($script:MainHandle)
            "$($box.Left),$($box.Top) $($box.Right - $box.Left)x$($box.Bottom - $box.Top)"
        }
        $before = & $state
        Send-Key -Key Enter -Alt -Wait 1500
        $middle = & $state
        Save-WalkFrame -Name '05-full-screen' | Out-Null
        Send-Key -Key Enter -Alt -Wait 1500
        $after = & $state
        @{ Passed = ($middle -eq $wholeScreen -and $after -ne $wholeScreen); Detail = "window $before -> $middle (screen $wholeScreen) -> $after" }
    }
    # The window goes back to the walk's size and place after full screen.
    [WindowShot]::MoveTo($script:MainHandle, 0, 0, 1600, 1000)
    Start-Sleep -Milliseconds 800
    Invoke-Check -Step 'Ctrl+Shift+B shows and hides the mixer sliders in the track strip' -Check {
        $isShown = {
            $slider = $null
            try { $slider = Find-Element -Name 'Volume of Guitar' -TimeoutSeconds 1 } catch { Write-Verbose 'no slider' }
            [bool]($slider -and -not $slider.Current.IsOffscreen -and -not $slider.Current.BoundingRectangle.IsEmpty)
        }
        $before = & $isShown
        Send-Key -Key B -Ctrl -Shift -Wait 900
        $middle = & $isShown
        Save-WalkFrame -Name '06-mixer-switched' | Out-Null
        Send-Key -Key B -Ctrl -Shift -Wait 900
        $after = & $isShown
        @{ Passed = ($middle -ne $before -and $after -eq $before); Detail = "sliders shown: $before -> $middle -> $after" }
    }

    # ---- F4 ----
    Invoke-Check -Step 'F4 marks the short bar 5 and lists it in the Song check window' -Check {
        Send-Key -Key F4 -Wait 900
        $dialog = Wait-ToolDialog -Seconds 6 -Title 'Song check'
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no Song check window' } }
        $texts = @(Get-WindowText -Root $dialog)
        Save-WalkFrame -Name '07-f4-song-check' | Out-Null
        Close-StrayDialog
        Save-WalkFrame -Name '07b-f4-marks' | Out-Null
        @{ Passed = (($texts -join ' ') -match '\b5\b'); Detail = "texts: $(($texts | Select-Object -First 12) -join ' / ')" }
    }
    Invoke-Check -Step 'F4 again takes the bar length marks off (notice)' -Check {
        Send-Key -Key F4 -Wait 900
        $texts = Get-WindowText
        Close-StrayDialog
        @{ Passed = (($texts -join ' ') -match 'marks are off'); Detail = (@($texts | Where-Object { $_ -match 'marks' }) -join ' / ') }
    }

    # ---- Find a tool ----
    Invoke-Check -Step 'Ctrl+Q Find a tool lists menu lines with their keys and group' -Check {
        Send-Key -Key Q -Ctrl -Wait 900
        $box = Find-PopupNamed -Name 'Tool name' -Type Edit
        if (-not $box) { return @{ Passed = $false; Detail = 'the Find a tool box did not open' } }
        Write-ElementValue -Element $box -Value 'Undo'
        Start-Sleep -Milliseconds 800
        $list = Find-PopupNamed -Name 'Tools found' -Type List
        $rows = @($list.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ } | Select-Object -Unique)
        # The list item's own name is what a screen reader says for the row: the words, group and key, not the program's record text.
        $items = @($list.FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem } | ForEach-Object { $_.Current.Name })
        Save-WalkFrame -Name '08-find-a-tool-undo' | Out-Null
        @{ Passed = (($rows -contains 'Undo') -and ($rows -contains 'Ctrl+Z') -and (@($items | Where-Object { $_ -like 'Undo, Edit, Ctrl+Z*' }).Count -ge 1)); Detail = "row names: $(($items | Select-Object -First 4) -join ' | '); texts: $(($rows | Select-Object -First 12) -join ' / ')" }
    }
    Invoke-Check -Step 'Find a tool: a line that cannot run now is greyed and says why' -Check {
        $box = Find-PopupNamed -Name 'Tool name' -Type Edit
        if (-not $box) { return @{ Passed = $false; Detail = 'the box closed' } }
        Write-ElementValue -Element $box -Value 'Next unsure note'
        Start-Sleep -Milliseconds 800
        $list = Find-PopupNamed -Name 'Tools found' -Type List
        $row = @($list.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -eq 'Next unsure note' }) | Select-Object -First 1
        $reason = if ($row) { $row.Current.HelpText } else { '' }
        $item = @($list.FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition)) | Select-Object -First 1
        if ($item) { Select-Element -Element $item }
        [EditorInput]::Key([IntPtr](@($box) | ForEach-Object { $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker; $current = $_; while ($current.Current.NativeWindowHandle -eq 0) { $current = $walker.GetParent($current) }; $current.Current.NativeWindowHandle }), 0x0D, 800)
        $popupTexts = @()
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) { if ($handle -ne $script:MainHandle) { $popupTexts += Get-WindowText -Root ($script:Automation::FromHandle($handle)) } }
        Save-WalkFrame -Name '09-find-a-tool-greyed' | Out-Null
        Send-Key -Key Escape -Wait 600
        $said = @($popupTexts | Where-Object { $_ -match 'song|audio|unsure|check' -and $_ -ne 'Next unsure note' }) -join ' / '
        @{ Passed = ([bool]$reason -or [bool]$said); Detail = "tooltip '$reason'; sentence '$said'" }
    }
    Close-StrayDialog

    # ---- empty space ----
    Move-ToBeat -Bar 2 -Beat 2
    # The app's rule (SS-ISS-GAP-MODEL, SS-ISS-DELETE-KEEP): Delete on a note leaves a rest of its length; Delete on that rest leaves empty space,
    # and a bar with empty space shows its number in red (the short bar 5 is red already, so the count of red pixels must grow).
    $music = (Find-Element -Name 'Music').Current.BoundingRectangle
    $isRed = { param($color) $color.R -gt 150 -and ($color.R - $color.G) -gt 70 -and ($color.R - $color.B) -gt 70 }
    Invoke-Check -Step 'Delete on a note leaves a rest of its length' -Check {
        Save-WalkFrame -Name '10-before-delete' | Out-Null
        $undoBefore = Get-UndoCount
        Send-Key -Key Delete -Wait 1200
        $spoken = Get-SpokenText
        @{ Passed = ((Get-UndoCount) -gt $undoBefore -and $spoken -match '^Bar 2, beat 2, quarter rest'); Detail = "undo $undoBefore -> $(Get-UndoCount); spoken '$spoken'" }
    }
    Invoke-Check -Step 'Delete on that rest leaves empty space: no rest sign, the bar number turns red' -Check {
        $before = Save-WalkFrame -Name '10b-rest'
        $redBefore = Get-RegionPixelCount -Picture $before -Box $music -Test $isRed
        $undoBefore = Get-UndoCount
        Send-Key -Key Delete -Wait 1200
        $after = Save-WalkFrame -Name '11-after-delete-red-bar-number'
        $redAfter = Get-RegionPixelCount -Picture $after -Box $music -Test $isRed
        $spoken = Get-SpokenText
        @{ Passed = ((Get-UndoCount) -gt $undoBefore -and $redAfter -gt $redBefore + 3 -and $spoken -match '^Bar 2, beat 2, quarter of empty space$'); Detail = "undo $undoBefore -> $(Get-UndoCount); red pixels in the music $redBefore -> $redAfter; spoken '$spoken' (rest sign gone: see pictures 10b and 11)" }
    }
    Test-KeyEdit -Step 'typing a fret into the empty space fills it (3)' -Key D3 -SpokenPattern 'fret 3' -KeepEdit
    Save-WalkFrame -Name '12-empty-space-filled' | Out-Null
    # The typed fret and the two deletes are undone.
    Undo-Step -Count 3
    Invoke-Check -Step 'Alt+Insert asks how many bars and inserts them after this bar' -Check {
        $barsBefore = Get-BarCount
        Send-Key -Key Insert -Alt -Wait 800
        $dialog = Wait-ToolDialog -Seconds 6
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no window opened' } }
        # The question window's title is the app's name; its first text is the question.
        $question = (Get-WindowText -Root $dialog) -join ' / '
        $edit = Find-In -Root $dialog -Type Edit
        Write-ElementValue -Element $edit -Value '2'
        Save-WalkFrame -Name '13-insert-bars-after' -DialogsOnly | Out-Null
        Confirm-Dialog -Dialog $dialog -Accept @('Insert', 'OK')
        $barsAfter = Get-BarCount
        if ($barsAfter -gt $barsBefore) { Undo-Step }
        @{ Passed = ($question -match 'Insert bars' -and $barsAfter -eq $barsBefore + 2); Detail = "window texts '$question'; bars $barsBefore -> $barsAfter (after Undo $(Get-BarCount))" }
    }
    Invoke-Check -Step 'deleting every bar keeps bar 1 (cleared)' -Check {
        Send-Key -Key A -Ctrl -Wait 700
        Send-Key -Key Delete -Ctrl -Wait 1200
        $question = Get-ToolDialog
        $asked = ''
        if ($question) { $asked = $question.Current.Name; Confirm-Dialog -Dialog $question -Accept @('Delete', 'Delete bars', 'Yes', 'OK') }
        $line = Get-StatusLine
        Save-WalkFrame -Name '14-every-bar-deleted' | Out-Null
        $bars = Get-BarCount
        Undo-Step
        Send-Key -Key Escape -Wait 500
        @{ Passed = ($bars -eq 1); Detail = "bars after: $bars; status '$line'; question '$asked'; after Undo $(Get-BarCount) bars" }
    }

    # ---- status line picks ----
    Move-ToBeat -Bar 1 -Beat 1
    # The picks' readers: the Details panel's track name, the Typing goes to list, the toolbar's Insert and voice buttons, the Go to button.
    $readers = @{
        'Track' = { Get-SidePanelValue -Name 'Name' }
        'Typing goes to' = { Get-ListChoice -Name 'Typing goes to' }
        'Entry mode' = { $insert = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button))) | Where-Object { $_.Current.Name -like 'Insert*' -and $_.Current.Name -notlike '*bar*' }) | Select-Object -First 1; if ($insert) { "Insert $($insert.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)" } else { 'no Insert button' } }
        'Active voice' = { "Voice $(Get-ActiveVoiceNumber)" }
    }
    foreach ($pick in @(@{ Button = 'Track'; Choose = 'Rhythm'; Expect = 'Rhythm'; Back = 'Guitar' }, @{ Button = 'Typing goes to'; Choose = 'staff'; Expect = 'Staff'; Back = 'tab' },
            @{ Button = 'Entry mode'; Choose = 'Insert mode'; Expect = 'Insert On'; Back = 'Overwrite mode' }, @{ Button = 'Active voice'; Choose = 'Voice 2'; Expect = 'Voice 2'; Back = 'Voice 1' })) {
        Invoke-Check -Step "status line $($pick.Button) pick opens a list; $($pick.Choose) is chosen" -Check {
            Invoke-Element -Element (Get-StatusButton -Name $pick.Button)
            Start-Sleep -Milliseconds 900
            $lines = @(Get-OpenMenuLine | ForEach-Object { $_.Current.Name })
            Save-WalkFrame -Name "15-status-pick-$($pick.Button -replace ' ', '-')" -MenusOnly | Out-Null
            $choose = @($lines | Where-Object { $_ -like "*$($pick.Choose)*" }) | Select-Object -First 1
            if (-not $choose) { return @{ Passed = $false; Detail = "list: $($lines -join ', ')" } }
            Invoke-ContextLine -Name $choose
            $now = & $readers[$pick.Button]
            $menusLeft = @(Get-MenuWindow).Count
            Invoke-Element -Element (Get-StatusButton -Name $pick.Button)
            Start-Sleep -Milliseconds 900
            $back = @(Get-OpenMenuLine | ForEach-Object { $_.Current.Name } | Where-Object { $_ -like "*$($pick.Back)*" }) | Select-Object -First 1
            if ($back) { Invoke-ContextLine -Name $back }
            @{ Passed = ($now -eq $pick.Expect -and $menusLeft -eq 0); Detail = "list: $($lines -join ', '); now '$now'; menus left open $menusLeft; back '$(& $readers[$pick.Button])'" }
        }
    }
    Invoke-Check -Step 'status line Bar pick opens Go to' -Check {
        Invoke-Element -Element (Get-StatusButton -Name 'Bar')
        Start-Sleep -Milliseconds 900
        $open = Get-ToggleOn -Name 'Go to'
        Save-WalkFrame -Name '16-status-pick-bar' | Out-Null
        Send-Key -Key Escape -Wait 600
        if (Get-ToggleOn -Name 'Go to') { Switch-ElementToggle -Element (Find-Element -Name 'Go to') -On $false }
        @{ Passed = $open; Detail = "Go to open: $open" }
    }
    Close-StrayDialog

    # ---- Voice menu and voice buttons ----
    Select-FirstNote
    # Alt with a menu's letter opens the menu by giving it the keyboard focus; the app's window on the hidden desktop is never the active window, so
    # the menu does not open there (Alt+O, Alt+F and Alt+E were tried in a diagnosis run). The Voice menu itself is opened by a click on its title.
    Send-Key -Key O -Alt -Wait 1200
    $altLines = @(Get-OpenMenuLine | ForEach-Object { $_.Current.Name })
    if ($altLines -contains 'Voice 3') {
        Add-Result -Step 'Alt+O opens the Voice menu' -Passed $true -Detail "lines: $(($altLines | Select-Object -First 6) -join ', ')"
        Send-Key -Key Escape -Wait 400
    } else {
        Add-Result -Step 'Alt+O opens the Voice menu' -NotTestable -Detail 'the window on the hidden desktop is never active, so a menu opened by keyboard focus stays shut; the Voice menu is checked by a click on its title'
    }
    Send-Key -Key Escape -Wait 300
    Invoke-Check -Step 'Voice menu (click on its title): Voice 3 becomes the active voice' -Check {
        $menuLines = @(Open-MenuBarMenu -Name 'Voice')
        $lines = @($menuLines | ForEach-Object { $_.Current.Name })
        Save-WalkFrame -Name '17-voice-menu' -MenusOnly | Out-Null
        if ($lines -notcontains 'Voice 3') { return @{ Passed = $false; Detail = "lines: $($lines -join ', ')" } }
        # A menu bar line is chosen through UI Automation (a posted click on it does not choose it here).
        Invoke-Element -Element (Find-Line -Lines $menuLines -Name 'Voice 3')
        Start-Sleep -Milliseconds 900
        $voice = Get-ActiveVoiceNumber
        @{ Passed = ($voice -eq 3); Detail = "lines: $(($lines | Select-Object -First 12) -join ', '); active voice $voice" }
    }
    Invoke-Check -Step 'Voice menu tick follows the active voice (Voice 3)' -Check {
        $lines = Open-MenuBarMenu -Name 'Voice'
        $ticked = @($lines | Where-Object { try { "$($_.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)" -eq 'On' } catch { $false } } | ForEach-Object { $_.Current.Name })
        Save-WalkFrame -Name '17b-voice-menu-tick' -MenusOnly | Out-Null
        Send-Key -Key Escape -Wait 300
        Send-Key -Key Escape -Wait 300
        if ($ticked.Count -eq 0) { return @{ NotTestable = $true; Detail = 'the tick is drawn as an icon without a toggle state in UI Automation; see picture 17b' } }
        @{ Passed = ($ticked -contains 'Voice 3'); Detail = "ticked: $($ticked -join ', ')" }
    }
    Invoke-Check -Step 'toolbar voice button Voice 1 makes voice 1 active' -Check {
        $button = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button))) | Where-Object { $_.Current.Name -eq 'Voice 1' }) | Select-Object -First 1
        if (-not $button) { return @{ Passed = $false; Detail = 'no toolbar button Voice 1' } }
        try { Switch-ElementToggle -Element $button -On $true } catch { Invoke-Element -Element $button }
        Start-Sleep -Milliseconds 800
        $voice = Get-ActiveVoiceNumber
        $said = Get-StatusLine
        @{ Passed = ($voice -eq 1); Detail = "active voice $voice; status '$said'" }
    }

    # ---- a new bar past the end ----
    Select-FirstNote
    Invoke-Check -Step 'Right past the end makes a new bar and the fret typed there is drawn' -Check {
        $barsBefore = Get-BarCount
        # From the last beat, Right until the cursor is in a bar after the last one (at most a bar of beats).
        for ($step = 0; $step -lt 6; $step++) {
            Send-Key -Key Right -Wait 500
            if ((Get-SpokenText) -match '^Bar (\d+),' -and [int]$Matches[1] -gt $barsBefore) { break }
        }
        Write-Output "past the end: '$(Get-SpokenText)'"
        $before = Save-WalkFrame -Name '18-past-the-end'
        $hashBefore = Get-MusicHash -Picture $before
        Send-Key -Key D7 -Wait 1200
        $after = Save-WalkFrame -Name '19-new-bar-typed'
        $hashAfter = Get-MusicHash -Picture $after
        $spoken = Get-SpokenText
        @{ Passed = ((Get-BarCount) -gt $barsBefore -and $spoken -match 'fret 7' -and $hashAfter -ne $hashBefore); Detail = "bars $barsBefore -> $(Get-BarCount); spoken '$spoken'; music picture changed: $($hashAfter -ne $hashBefore)" }
    }

    # ---- Settings > Editor keys ----
    Invoke-Check -Step 'Settings > Editor keys: a key another action has is refused (Rest to T, Triplet)' -Check {
        Open-SettingsPage -Page 'Editor keys' | Out-Null
        Write-ElementValue -Element (Find-Element -Name 'Find an action or a key') -Value 'Rest'
        Start-Sleep -Milliseconds 800
        $change = Find-Element -Name 'Change the key of Rest'
        $change.SetFocus()
        Invoke-Element -Element $change
        Start-Sleep -Milliseconds 500
        Send-Key -Key T -Wait 800
        $said = @(Get-WindowText | Where-Object { $_ -match 'Triplet|already|has' }) -join ' / '
        Save-WalkFrame -Name '20-editor-keys-clash' | Out-Null
        @{ Passed = ($said -match 'Triplet'); Detail = $said }
    }
    $script:NewRestKey = $null
    Invoke-Check -Step 'Settings > Editor keys: Rest gets a free key' -Check {
        $tried = @()
        foreach ($candidate in @(@{ Key = 'R'; Shift = $true; Ctrl = $false }, @{ Key = 'G'; Shift = $true; Ctrl = $false }, @{ Key = 'M'; Shift = $true; Ctrl = $false }, @{ Key = 'F12'; Shift = $true; Ctrl = $true })) {
            $change = Find-Element -Name 'Change the key of Rest'
            $change.SetFocus()
            Invoke-Element -Element $change
            Start-Sleep -Milliseconds 500
            Send-Key -Key $candidate.Key -Shift:$candidate.Shift -Ctrl:$candidate.Ctrl -Wait 800
            $said = @(Get-WindowText | Where-Object { $_ -match '"Rest"|Rest' -and $_ -match 'now|has|refused|already|cannot' }) -join ' / '
            $tried += "$($candidate.Key): $said"
            if ($said -match 'is now') { $script:NewRestKey = $candidate; break }
        }
        Save-WalkFrame -Name '21-editor-keys-changed' | Out-Null
        @{ Passed = ($null -ne $script:NewRestKey); Detail = ($tried -join ' || ') }
    }
    Invoke-Check -Step 'the new key of Rest works in the score' -Check {
        if (-not $script:NewRestKey) { return @{ Passed = $false; Detail = 'no new key was given' } }
        Close-SettingsPage
        Show-Area -Area 'Editor'
        Select-FirstNote
        Move-ToBeat -Bar 3 -Beat 1
        $undoBefore = Get-UndoCount
        Send-Key -Key $script:NewRestKey.Key -Shift:$script:NewRestKey.Shift -Ctrl:$script:NewRestKey.Ctrl -Wait 900
        $spoken = Get-SpokenText
        $undoAfter = Get-UndoCount
        Save-WalkFrame -Name '22-new-key-rest' | Out-Null
        if ($undoAfter -gt $undoBefore) { Undo-Step }
        @{ Passed = ($undoAfter -gt $undoBefore -and $spoken -match 'rest'); Detail = "undo $undoBefore -> $undoAfter; spoken '$spoken'" }
    }

    if ($Demo) {
        Invoke-Check -Step 'Demo: Save stays off' -Check { @{ Passed = (Test-SaveOff); Detail = 'Save button enabled: ' + (Find-Element -Name 'Save').Current.IsEnabled } }
    }
    Add-Result -Step 'the app is still running and answering' -Passed ((-not $script:AppProcess.HasExited) -and $script:AppProcess.Responding)
}
Add-Result -Step 'no new problem log' -Passed ((Get-NewProblemLogCount) -eq $logsAtStart)
Write-Walk290Summary
if (Test-WalkFailed) { exit 1 }

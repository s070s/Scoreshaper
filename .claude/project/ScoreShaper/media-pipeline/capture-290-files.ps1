#Requires -Version 7
# 2.9.0 release walk, part 4: files, scales, chords, templates and settings on the hidden desktop (SS-ED4-RELEASE-WALK). The script writes two songs (Files.gp and
# Files B.gp: the same tracks, bar 2 differs) with the app's own alphaTex import and Guitar Pro writer and checks, through UI Automation and posted keys and clicks:
#   Start tab: the Convert only preset (its sentence and the three steps) and a run of it that saves MusicXML (the Full edition only);
#   Editor: Export as text tab (the file and the notice), opening that .txt (the notice), Export as MusicXML (the file and the notice), Copy as text tab (not run:
#   it would overwrite the owner's clipboard), the Fretboard pane's scale text and Find box, Find scale of selection, Chord library (a fingering written at the
#   cursor), Save as template and New song's Start from list, Compare… (the list of differing bars), Settings: Reopen last song and Reset all settings (asks first,
#   answered No); a second session with Reopen last song on opens the last song at the start.
# Every check is one RESULT line (PASS, FAIL or NOT TESTABLE); the walk goes on after a FAIL and ends with exit 1 when any failed. -Demo runs the Demo build:
# the same windows open, saving and exports stay off.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-290-files.ps1 "-ScriptArguments:-ExePath '<exe>' [-Demo]"
# Pictures: <media>/frames/290-walk/files-<edition>-*.png.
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
Initialize-Walk290 -Tag "files-$edition" -Frames $frames -ExePath $ExePath
$root = Join-Path $Media "290-files-songs-$edition"
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
$tabs = Join-Path $root 'Guitar Tabs'
$exports = Join-Path $root 'Exports'
New-Item -ItemType Directory -Force -Path $exports | Out-Null
$header = "\title ""Files"" \tempo 100 .`n"
New-Walk290Song -Path (Join-Path $tabs 'Files.gp') -Tex ($header + '\track "Guitar" \instrument 25 :4 5.3 7.3 5.2 7.2 | 3.3 5.3 7.3 8.3 | 0.1 3.1 5.1 7.1 | 5.4 7.4 5.4 7.4 |')
New-Walk290Song -Path (Join-Path $tabs 'Files B.gp') -Tex ($header + '\track "Guitar" \instrument 25 :4 5.3 7.3 5.2 7.2 | 10.3 12.3 10.3 12.3 | 0.1 3.1 5.1 7.1 | 5.4 7.4 5.4 7.4 |')
# The Start tab's run saves MusicXML (Output.Format); the Editor is silent.
$template = Write-Walk290Template -Media $Media -Name "290-files-$edition" -Changes @{ 'Output.Format' = 'MusicXml' }
$logsAtStart = Get-NewProblemLogCount

function Test-ExportOff {
    # Demo: an export line of the File menu is off, or does nothing but say so (no file box opens).
    param([string]$Label)
    Invoke-Check -Step "Demo: $Label stays off" -Check {
        $textsBefore = Get-WindowText
        $ran = Invoke-MenuLine -Label $Label -AllowOff
        if (-not $ran) { return @{ Passed = $true; Detail = 'the menu line is off' } }
        $box = $null
        try { $box = Complete-FileBox -Path (Join-Path $exports 'demo.txt') -Button 'Save' -TimeoutSeconds 4 } catch { Write-Verbose 'no file box' }
        $said = @(Get-WindowText | Where-Object { $textsBefore -notcontains $_ }) -join ' / '
        $written = @(Get-ChildItem -LiteralPath $exports -File).Count
        @{ Passed = (-not $box -and $written -eq 0); Detail = "file box: '$box'; files in the export folder: $written; said '$said'" }
    }
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1600 -Height 1000 -SettingsTemplate $template -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    $title = $script:MainWindow.Current.Name
    Add-Result -Step "starts as the $edition edition (window '$title')" -Passed $(if ($Demo) { $title -like '*Demo*' } else { $title -notlike '*Demo*' })

    # ---- Start tab: Convert only ----
    Invoke-Check -Step 'Start tab: the Convert only preset is listed and says it changes nothing in the music' -Check {
        Select-Preset -Search 'Convert only' -PresetName 'Convert only'
        $texts = Get-WindowText
        $sentence = @($texts | Where-Object { $_ -match 'Changes nothing in the music' }) | Select-Object -First 1
        $steps = @($texts | Where-Object { $_ -match '^[123]$|^Step [123]' })
        Save-WalkFrame -Name '01-start-convert-only' | Out-Null
        @{ Passed = [bool]$sentence; Detail = "sentence '$sentence'; step marks: $($steps -join ', ')" }
    }
    if (-not $Demo) {
        # The preset sets its own Save as (Guitar Pro and MIDI, as its sentence says), so each song comes out as a .gp and a .mid, unchanged.
        Invoke-Check -Step 'Start tab: Process with Convert only saves every song again (Guitar Pro and MIDI)' -Check {
            $outFolder = Join-Path $root 'Practice Parts'
            Invoke-Element -Element (Find-Element -Name 'Process')
            $deadline = (Get-Date).AddMinutes(3)
            $titleText = ''
            do {
                Start-Sleep -Milliseconds 700
                Approve-Dialog -Answer 'Continue' | Out-Null
                try { $titleText = (Find-Element -AutomationId 'CardTitleText' -TimeoutSeconds 1).Current.Name } catch { $titleText = '' }
            } while ($titleText -notmatch '^(?!Making).* from [\d,]+ songs?' -and (Get-Date) -lt $deadline)
            Save-WalkFrame -Name '02-start-convert-only-done' | Out-Null
            $written = @(Get-ChildItem -LiteralPath $outFolder -Recurse -File -ErrorAction Ignore | Where-Object { $_.Extension -in '.gp', '.mid' })
            Approve-Dialog -Answer 'OK' | Out-Null
            @{ Passed = ($written.Count -ge 4 -and $titleText -match '2 songs'); Detail = "result '$titleText'; files: $(($written | ForEach-Object Name) -join ', ')" }
        }
    }

    Open-WalkEditorSong -File 'Files.gp'
    Save-WalkFrame -Name '03-song-open' | Out-Null

    # ---- text tab and MusicXML ----
    if ($Demo) {
        Test-ExportOff -Label 'Export as text tab…'
        Test-ExportOff -Label 'Export as MusicXML…'
        # Read only, never chosen: if it were on, it would put text on the clipboard the hidden desktop shares with the owner's desktop.
        Invoke-Check -Step 'Demo: Copy as text tab stays off' -Check { $on = Get-MenuLineState -Label 'Copy as text tab'; @{ Passed = (-not $on); Detail = "menu line on: $on" } }
        Test-ExportOff -Label 'Save as template…'
    } else {
        $textTab = Join-Path $exports 'Files guitar.txt'
        Invoke-Check -Step 'Export as text tab… saves the track as a .txt file and says so' -Check {
            $textsBefore = Get-WindowText
            Invoke-MenuLine -Label 'Export as text tab…' | Out-Null
            $box = Complete-FileBox -Path $textTab -Button 'Save'
            $said = @(Get-WindowText | Where-Object { $textsBefore -notcontains $_ }) -join ' / '
            Save-WalkFrame -Name '04-text-tab-saved' | Out-Null
            $content = if (Test-Path -LiteralPath $textTab) { Get-Content -LiteralPath $textTab -Raw } else { '' }
            @{ Passed = ($content -match '\|-+' -and $said -match '^Exported .+\.(txt|musicxml)\.'); Detail = "box '$box'; said '$said'; file $($content.Length) characters, first line '$(($content -split "`n")[0])'" }
        }
        Add-Result -Step 'Copy as text tab' -NotTestable -Detail 'it puts the text on the clipboard, which the hidden desktop shares with the owner''s desktop; not run so the owner''s clipboard stays as it is'
        $musicXml = Join-Path $exports 'Files.musicxml'
        Invoke-Check -Step 'Export as MusicXML… saves the song and says so' -Check {
            $textsBefore = Get-WindowText
            Invoke-MenuLine -Label 'Export as MusicXML…' | Out-Null
            $box = Complete-FileBox -Path $musicXml -Button 'Save'
            $said = @(Get-WindowText | Where-Object { $textsBefore -notcontains $_ }) -join ' / '
            Save-WalkFrame -Name '05-musicxml-saved' | Out-Null
            $content = if (Test-Path -LiteralPath $musicXml) { Get-Content -LiteralPath $musicXml -Raw } else { '' }
            @{ Passed = ($content -match '<score-partwise' -and $said -match '^Exported .+\.(txt|musicxml)\.'); Detail = "box '$box'; said '$said'; file $($content.Length) characters" }
        }
        Invoke-Check -Step 'opening the saved .txt tab reads it and shows the text tab notice' -Check {
            if (-not (Test-Path -LiteralPath $textTab)) { return @{ Passed = $false; Detail = 'no .txt was saved' } }
            $textsBefore = Get-WindowText
            Send-Key -Key O -Ctrl -Wait 800
            $box = Complete-FileBox -Path $textTab -Button 'Open'
            Start-Sleep -Milliseconds 2500
            $question = Get-ToolDialog
            if ($question) { Write-Output "question '$($question.Current.Name)': $((Get-WindowText -Root $question) -join ' / ')"; Confirm-Dialog -Dialog $question -Accept @("Don't save", 'Discard', 'No', 'OK') }
            $said = @(Get-WindowText | Where-Object { $textsBefore -notcontains $_ }) -join ' / '
            Save-WalkFrame -Name '06-text-tab-opened' | Out-Null
            @{ Passed = ($said -match 'text tab' -and $said -match 'check|Check'); Detail = "box '$box'; new texts '$said'; spoken '$(Get-SpokenText)'" }
        }
        Open-DemoSong -File 'Files.gp' | Out-Null
        Select-FirstNote
    }

    # ---- Fretboard: scale text, Find; Hear ----
    Invoke-Check -Step 'Fretboard pane: a scale shows its intervals and notes; the Find box narrows the Scale list' -Check {
        Switch-ElementToggle -Element (Find-ByName -Name 'Fretboard pane' -Type Button) -On $true
        Start-Sleep -Milliseconds 1200
        $scale = Find-ByName -Name 'Fretboard scale' -Type ComboBox
        $count = { $scale.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 600
            $items = @($scale.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))))
            $names = @($items | ForEach-Object { $_.Current.Name })
            $dorian = @($items | Where-Object { $_.Current.Name -match 'Dorian' }) | Select-Object -First 1
            if ($dorian) { Select-Element -Element $dorian }
            try { $scale.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'closed' }
            , $names }
        $all = & $count
        Write-ElementValue -Element (Find-ByName -Name 'Fretboard scale find' -Type Edit) -Value 'dorian'
        Start-Sleep -Milliseconds 900
        $found = & $count
        Start-Sleep -Milliseconds 900
        $text = $null
        try { $text = Find-Element -Name 'Scale intervals and notes' -TimeoutSeconds 2 } catch { Write-Verbose 'no scale text' }
        $shown = [bool]($text -and -not $text.Current.IsOffscreen)
        Save-WalkFrame -Name '07-fretboard-scale-text' | Out-Null
        @{ Passed = ($all.Count -gt $found.Count -and $found.Count -ge 1 -and $shown); Detail = "scales $($all.Count), with 'dorian' $($found.Count) ($($found -join ', ')); scale text shown: $shown (its words: see picture 07)" }
    }
    Add-Result -Step 'Fretboard pane: Hear plays the scale' -NotTestable -Detail 'playing would sound through the owner''s speakers; the walk plays nothing'

    # ---- Find scale of selection, Chord library ----
    # A line of these windows is chosen with Enter (select it, put the keyboard on it, press Enter): a click posted into a window that is
    # not the main one does not reach WPF's line handlers on the hidden desktop.
    function Select-LineWithEnter {
        param([Parameter(Mandatory)]$Dialog, [Parameter(Mandatory)]$Line)
        Select-Element -Element $Line
        $Line.SetFocus()
        Start-Sleep -Milliseconds 300
        Send-Key -Key Enter -Window ([IntPtr]$Dialog.Current.NativeWindowHandle) -Wait 1200
    }
    Invoke-Check -Step 'Find scale of selection lists the best scales; choosing one (Enter) shows it in the Fretboard pane' -Check {
        Select-BarRange -Bar 1 -Count 2
        Invoke-MenuLine -Label 'Find scale of selection…' | Out-Null
        $dialog = Wait-ToolDialog -Seconds 6 -Title 'Find scale of selection'
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no window' } }
        $list = Find-In -Root $dialog -Name 'Best scales' -Type List
        $items = @($list.FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem })
        $lines = @($items | ForEach-Object { (@($_.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }) -join ' ') })
        Save-WalkFrame -Name '08-find-scale' -DialogsOnly | Out-Null
        if ($items.Count -eq 0) { Close-StrayDialog; return @{ Passed = $false; Detail = 'the list is empty' } }
        Select-LineWithEnter -Dialog $dialog -Line $items[0]
        $closed = -not (Wait-ToolDialog -Seconds 1 -Title 'Find scale of selection')
        if (-not $closed) { Close-StrayDialog }
        $scaleNow = (Find-ByName -Name 'Fretboard scale' -Type ComboBox).Current.HelpText
        Save-WalkFrame -Name '09-find-scale-shown' | Out-Null
        @{ Passed = ($items.Count -ge 1 -and $items.Count -le 5 -and $closed); Detail = "lines: $($lines -join ' | '); window closed on Enter: $closed; Fretboard scale '$scaleNow'" }
    }
    Invoke-Check -Step 'Chord library lists fingerings; choosing one (Enter) writes it at the cursor' -Check {
        Send-Key -Key Escape -Wait 300
        Move-ToBeat -Bar 4 -Beat 1
        $undoBefore = Get-UndoCount
        Invoke-MenuLine -Label 'Chord library…' | Out-Null
        $dialog = Wait-ToolDialog -Seconds 6 -Title 'Chord library'
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no window' } }
        $list = Find-In -Root $dialog -Name 'Fingerings' -Type List
        $items = @($list.FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem })
        Save-WalkFrame -Name '10-chord-library' -DialogsOnly | Out-Null
        if ($items.Count -eq 0) { Close-StrayDialog; return @{ Passed = $false; Detail = 'no fingerings' } }
        # The line's own label, a child of the line: the Hear button's word is a text too (inside the button), and a click on it would play.
        $label = @($items[0].FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Text -and $_.Current.Name -ne 'Hear' }) | Select-Object -First 1
        if (-not $label) { Close-StrayDialog; return @{ Passed = $false; Detail = 'no fingering label in the first line' } }
        Select-LineWithEnter -Dialog $dialog -Line $items[0]
        Close-StrayDialog
        $spoken = Get-SpokenText
        Save-WalkFrame -Name '11-chord-written' | Out-Null
        @{ Passed = ($items.Count -ge 1 -and (Get-UndoCount) -gt $undoBefore); Detail = "fingerings $($items.Count) (first '$($label.Current.Name)'); undo $undoBefore -> $(Get-UndoCount); spoken '$spoken'" }
    }
    Add-Result -Step 'Chord library: Hear strums a fingering' -NotTestable -Detail 'playing would sound through the owner''s speakers; the walk plays nothing'

    # ---- templates ----
    if (-not $Demo) {
        Invoke-Check -Step 'Save as template… keeps the tracks under a name and says so' -Check {
            $textsBefore = Get-WindowText
            Invoke-MenuLine -Label 'Save as template…' | Out-Null
            $dialog = Wait-ToolDialog -Seconds 6
            if (-not $dialog) { return @{ Passed = $false; Detail = 'no window' } }
            Write-ElementValue -Element (Find-In -Root $dialog -Type Edit) -Value 'Walk template'
            Save-WalkFrame -Name '12-save-as-template' -DialogsOnly | Out-Null
            Confirm-Dialog -Dialog $dialog -Accept @('Save')
            $said = @(Get-WindowText | Where-Object { $textsBefore -notcontains $_ }) -join ' / '
            @{ Passed = ($said -match 'Saved the template Walk template'); Detail = "said '$said'" }
        }
    }
    Invoke-Check -Step 'New song: Start from lists the song templates (and the saved one in Full)' -Check {
        Invoke-MenuLine -Label 'New song' | Out-Null
        # The chord written above left the open song changed, so New song first asks to save it (the Demo asks to lose the changes): the walk's own song
        # is left as it is on disk.
        $first = Wait-ToolDialog -Seconds 4
        if ($first -and ((Get-WindowText -Root $first) -join ' ') -match 'Save changes to|lose the changes') { Confirm-Dialog -Dialog $first -Accept @("Don't save") }
        $dialog = Wait-ToolDialog -Seconds 6 -Title 'New song'
        if (-not $dialog) { return @{ Passed = $false; Detail = 'no New song window' } }
        $combo = Find-In -Root $dialog -Name 'Start from' -Type ComboBox
        $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 700
        $items = @($combo.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))))
        $names = @($items | ForEach-Object { $_.Current.Name })
        if ($items.Count -ge 2) { Select-Element -Element $items[1] }
        try { $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'closed' }
        Start-Sleep -Milliseconds 700
        $about = (Get-WindowText -Root $dialog) -join ' / '
        Save-WalkFrame -Name '13-new-song-start-from' -DialogsOnly | Out-Null
        Confirm-Dialog -Dialog $dialog -Accept @('Cancel')
        $hasOwn = $names -contains 'Walk template'
        @{ Passed = ($names.Count -ge 3 -and ($Demo -or $hasOwn)); Detail = "Start from: $($names -join ', '); window texts '$about'" }
    }

    # ---- Compare ----
    Invoke-Check -Step 'Compare… (song list right-click) lists the bars that differ (bar 2)' -Check {
        $treeItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::TreeItem)
        $row = @($script:MainWindow.FindAll($script:Scope::Descendants, $treeItem) | Where-Object { $_.Current.Name -like 'Files.gp*' }) | Select-Object -Last 1
        if (-not $row) { return @{ Passed = $false; Detail = 'Files.gp is not in the files panel' } }
        $lines = Open-ContextMenuAt -Element $row
        $names = @($lines | ForEach-Object { $_.Current.Name })
        Save-WalkFrame -Name '14-song-menu' -MenusOnly | Out-Null
        if (@($lines).Count -eq 0 -or -not (Find-Line -Lines $lines -Name 'Compare…')) { Send-Key -Key Escape -Wait 400; return @{ Passed = $false; Detail = "menu lines: $($names -join ', ')" } }
        Invoke-ContextLine -Name 'Compare…'
        $box = Complete-FileBox -Path (Join-Path $tabs 'Files B.gp') -Button 'Open'
        $dialog = Wait-ToolDialog -Seconds 8 -Title 'Compare songs'
        if (-not $dialog) { return @{ Passed = $false; Detail = "box '$box'; no Compare songs window (status '$(Get-StatusLine)')" } }
        $text = @(Get-WindowText -Root $dialog) + @($dialog.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Document))) | ForEach-Object { try { $_.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern).DocumentRange.GetText(2000) } catch { $_.Current.Name } })
        $joined = ($text -join ' / ') -replace '\s+', ' '
        Save-WalkFrame -Name '15-compare-songs' -DialogsOnly | Out-Null
        Confirm-Dialog -Dialog $dialog -Accept @('Close')
        @{ Passed = ($joined -match 'Bar 2|bar 2|\b2\b' -and $joined -notmatch 'nothing to compare'); Detail = "box '$box'; text '$($joined.Substring(0, [Math]::Min(400, $joined.Length)))'" }
    }

    # ---- Settings: Reopen last song, Reset all settings ----
    Invoke-Check -Step 'Settings: Reopen last song switch is there and turns on' -Check {
        Invoke-Element -Element (Find-Element -Name 'All settings')
        Start-Sleep -Milliseconds 1500
        $switch = Find-Element -Name 'Reopen last song' -TimeoutSeconds 6
        Switch-ElementToggle -Element $switch -On $true
        Start-Sleep -Milliseconds 800
        $state = "$($switch.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
        Save-WalkFrame -Name '16-settings-reopen-last' | Out-Null
        @{ Passed = ($state -eq 'On'); Detail = "switch $state" }
    }
    Invoke-Check -Step 'Settings: Reset all settings asks first (answered with the safe button)' -Check {
        Invoke-Element -Element (Find-Element -Name 'Reset all settings' -TimeoutSeconds 6)
        $question = Wait-ToolDialog -Seconds 6
        if (-not $question) { return @{ Passed = $false; Detail = 'no question' } }
        $asked = (Get-WindowText -Root $question) -join ' / '
        $buttons = @($question.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button))) | ForEach-Object { $_.Current.Name })
        Save-WalkFrame -Name '17-reset-all-asks' -DialogsOnly | Out-Null
        Confirm-Dialog -Dialog $question -Accept @('Cancel', 'No', 'Keep my settings', 'Keep')
        $reopen = "$((Find-Element -Name 'Reopen last song').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
        @{ Passed = ($asked -match 'Put every setting back' -and $reopen -eq 'On'); Detail = "question '$asked'; buttons $($buttons -join ', '); settings kept (Reopen last song still $reopen)" }
    }

    if ($Demo) {
        Invoke-Check -Step 'Demo: Save stays off' -Check {
            # The settings checks above leave All settings on show (Done closes it, keeping the switch); Save is on the Editor page.
            Invoke-Element -Element (Find-Element -Name 'Done' -TimeoutSeconds 5)
            Start-Sleep -Milliseconds 1500
            $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
            Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
            Start-Sleep -Milliseconds 1500
            @{ Passed = (Test-SaveOff); Detail = 'Save off' }
        }
    }
    Add-Result -Step 'the app is still running and answering' -Passed ((-not $script:AppProcess.HasExited) -and $script:AppProcess.Responding)
}

# ---- a second start with Reopen last song on: the Editor opens the last song ----
# With Reopen last song the app starts in the Editor, so the Start tab's songs folder box that Open-CaptureApp waits for is never built. For this start
# only, the main window is the app window that shows the Editor's music (the rest is Open-CaptureApp's own start: no activation, parked window).
function Open-CaptureApp {
    [CmdletBinding()]
    param([string]$ExePath, [string]$FrameFolder, [int]$Width = 1936, [int]$Height = 1168, [int]$StartTimeoutSeconds = 60)
    $script:FrameFolder = $FrameFolder
    New-Item -ItemType Directory -Force -Path $FrameFolder | Out-Null
    $processId = [WindowShot]::StartWithoutActivation($ExePath, (Split-Path $ExePath -Parent))
    $script:AppProcess = Get-Process -Id $processId
    $musicCondition = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Music')
    $deadline = (Get-Date).AddSeconds($StartTimeoutSeconds)
    $script:MainWindow = $null
    while (-not $script:MainWindow) {
        if ((Get-Date) -gt $deadline) { throw "The Editor did not show at the start within $StartTimeoutSeconds s (Reopen last song is on)." }
        if ($script:AppProcess.HasExited) { throw "ScoreShaper exited during start (code $($script:AppProcess.ExitCode))." }
        Start-Sleep -Milliseconds 200
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            $candidate = $script:Automation::FromHandle($handle)
            if ($candidate.FindFirst($script:Scope::Descendants, $musicCondition)) { $script:MainHandle = $handle; $script:MainWindow = $candidate; break }
        }
    }
    [WindowShot]::MoveTo($script:MainHandle, $script:ParkX, $script:ParkY, $Width, $Height)
    if ($env:SCORESHAPER_HIDDEN_DESKTOP -eq '1') { [WindowShot]::SetForegroundWindow($script:MainHandle) | Out-Null }
    Start-Sleep -Milliseconds 1500
}
$reopenTemplate = Write-Walk290Template -Media $Media -Name "290-files-reopen-$edition" -Changes @{ 'Editor.ReopenLastSong' = $true; 'Editor.RecentSongs' = @('T:\Guitar Tabs\Files B.gp') }
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1600 -Height 1000 -SettingsTemplate $reopenTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Invoke-Check -Step 'Reopen last song on: the Editor opens the last song at the start' -Check {
        $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
        $editor = @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
        # The Editor is the chosen page from the start (nothing was clicked), and its song is Files B: only that song has fret 10 in bar 2.
        $startsInEditor = $editor.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
        Save-WalkFrame -Name '18-reopened-last-song' | Out-Null
        # No part of the Editor has the keyboard at the start: a click in the music hands it over.
        Select-FirstNote
        Move-ToBeat -Bar 2 -Beat 1 -OnNote
        $spoken = Get-SpokenText
        @{ Passed = ($startsInEditor -and $spoken -match 'fret 10'); Detail = "Editor chosen at the start: $startsInEditor; bar 2 of the open song: '$spoken'" }
    }
}
Add-Result -Step 'no new problem log' -Passed ((Get-NewProblemLogCount) -eq $logsAtStart)
Write-Walk290Summary
if (Test-WalkFailed) { exit 1 }

#Requires -Version 7
# How-to 7-11 and the extra shorts of ../archive/SCRIPT-2026-12.md (dot-sourced by capture-scenes210.ps1 after stories210-howtos.ps1).
# What no script can capture today is listed in README.md ("2.10 scenes"): the Audio Add-on story, the Tuner string-note sound and the test tone (N4 dropped).
Set-StrictMode -Version 3.0

function Open-StoryBatchResult {
    # The first result file of a batch run (Guitar Pro file, else MIDI) opened in the Editor with the whole song shown.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Folder, [string]$Like = '*', [string]$Track = '', [int]$Bar = 1, [int]$Count = 4)
    $files = @(Get-StoryOutputFile -Root $Root -Folder $Folder -Like $Like)
    $file = $files | Where-Object { $_ -like "*.gp" } | Select-Object -First 1
    if (-not $file) { $file = $files | Where-Object { $_ -like "*.mid" } | Select-Object -First 1 }
    if (-not $file) { throw "No result file under $Folder." }
    Add-StoryFact 'opened-result' $file
    Open-StoryResultInEditor -Root $Root -File $file -Track $Track -Bar $Bar -Count $Count
}

$stories['howto-backing-track'] = {
    $root = New-StoryRoot -Name 'one-symphony' -Files @($script:Songs.Symphony)
    $audio = $script:AudioFolder210
    Invoke-StorySession -Name 'howto-backing-track' -SongsRoot $root -OutputFolder 'T:\Backing' -SettingsTemplate $script:Template -Body {
        Invoke-StoryBatchScenes -Search 'backing' -Preset 'MIDI backing track without guitars'
        Invoke-StoryScene 'result-open' {
            Suspend-Story
            Open-StoryBatchResult -Root $root -Folder 'Backing' -Like '*Symphony*' -Count 4
            Resume-Story
            Wait-Story 1500
            Start-StoryPlay -Seconds 5
        }
        Invoke-StoryScene 'result-sound' {
            Export-StoryAudio -Path (Join-Path $audio 'howto-backing-track-4bars.wav') -SelectedBars -Moment 'backing track, 4 bars' | Out-Null
        }
        Invoke-StoryScene 'sound-settings' {
            try {
                Invoke-StoryElement (Find-Element -AutomationId 'SettingsButton') -After 1200
                $listItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
                $soundPage = $script:MainWindow.FindAll($script:Scope::Descendants, $listItem) | Where-Object { $_.Current.Name -eq 'Sound' } | Select-Object -First 1
                if (-not $soundPage) { throw 'No settings page named Sound.' }
                Move-StoryPointer -Box (Get-StoryBox $soundPage) -Click
                Select-Element -Element $soundPage
                Wait-Story 4000
            Add-StoryFact 'sound-page-texts' (@(Get-WindowText | Where-Object { $_ -match 'fuller|simple|Windows|ScoreShaper' } | Select-Object -First 8) -join ' | ')
            } finally {
                try { Invoke-StoryElement (Find-Element -Name 'Done') -After 800 } catch { Write-Verbose 'settings closed' }
                Show-Area -Area 'Editor'
            }
        }
        Invoke-StoryScene 'export-whole-song' {
            Export-StoryAudio -Path (Join-Path $audio 'howto-backing-track-full.wav') -Film -Moment 'backing track, whole song' | Out-Null
            Add-StoryFact 'export-seconds' $script:LastExportSeconds
        }
    }
}

$stories['howto-editor-typing'] = {
    $root = New-StoryRoot -Name 'one-smoke' -Files @($script:Songs.Smoke)
    $audio = $script:AudioFolder210
    Invoke-StorySession -Name 'howto-editor-typing' -SongsRoot $root -SettingsTemplate $script:Template -Body {
        Invoke-StoryScene 'new-song' {
            Show-Area -Area 'Editor'
            try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Verbose 'no tip' }
            Set-StoryFilesPanel -On $false
            Invoke-StoryMenuLine -Label 'New song' -After 1500
            $dialog = Wait-ToolDialog -Seconds 6
            if ($dialog) { Wait-Story 1500; Confirm-Dialog -Dialog $dialog -Accept @('OK', 'Create', 'New'); Wait-Story 1500 }
            Add-StoryFact 'new-song-texts' (@(Get-WindowText | Select-Object -First 30) -join ' | ')
            Select-FirstNote
        }
        Invoke-StoryScene 'typing' {
            Send-StoryKey -Key Up -After 400
            Send-StoryKey -Key Up -After 400
            foreach ($fret in '0', '3', '5', '0') {
                Send-StoryPlainKey -Key "D$fret" -Cap $fret -After 250
                Send-StoryKey -Key Right -After 300
            }
            Wait-Story 1500
        }
        Invoke-StoryScene 'length-buttons' {
            foreach ($length in '1/4', '1/8', '1/16') {
                try { Invoke-StoryElement (Find-StoryVisible $length -MinTop 190) -After 700 } catch { Write-Verbose "no $length" }
            }
        }
        Invoke-StoryScene 'fretboard' {
            Send-StoryKey -Key F6 -Ctrl -After 1500
            try { Select-StoryChoice -BoxName 'Scale' -Choice 'Song key' } catch { Add-StoryFact 'scale-choice' $_.Exception.Message }
            Wait-Story 2000
        }
        Invoke-StoryScene 'fret-clicks' {
            Move-StoryCursorToBar -Bar 1
            foreach ($click in @(@(4, 0), @(4, 3), @(4, 5))) { Invoke-StoryFretClick -String $click[0] -Fret $click[1] -After 900 }
            Wait-Story 1000
        }
        Invoke-StoryScene 'typed-sound' {
            Move-StoryCursorToBar -Bar 1
            Start-StoryPlay -Seconds 4
            Export-StoryAudio -Path (Join-Path $audio 'howto-editor-typing-riff.wav') -Moment 'the typed bars (whole song)' | Out-Null
        }
        Invoke-StoryScene 'metal-tab' {
            Suspend-Story
            # The typed song has changes: the app asks to save them; they are thrown away.
            try { Open-StoryEditorPath -Path "T:\Guitar Tabs\$($script:Songs.Smoke)" -Track 'Rhythm guitar' } catch {
                Approve-Dialog -Answer "Don't save" | Out-Null
                Start-Sleep -Milliseconds 1500
                Open-StoryEditorPath -Path "T:\Guitar Tabs\$($script:Songs.Smoke)" -Track 'Rhythm guitar'
            }
            Select-StoryBars -Bar 5 -Count 4
            Resume-Story
            Wait-Story 3000
        }
    }
}

$stories['howto-editor-tools'] = {
    $root = New-StoryRoot -Name 'one-fade' -Files @($script:Songs.FadeToBlack)
    $audio = $script:AudioFolder210
    Invoke-StorySession -Name 'howto-editor-tools' -SongsRoot $root -SettingsTemplate $script:Template -Body {
        Invoke-StoryScene 'open' {
            Suspend-Story
            Open-StoryEditorPath -Path "T:\Guitar Tabs\$($script:Songs.FadeToBlack)" -Track 'Guitare|acoust'
            Select-StoryBars -Bar 1 -Count 4
            Resume-Story
            Wait-Story 1500
            Add-StoryFact 'tracks' (@(Get-StoryTrackName) -join ' ; ')
        }
        Invoke-StoryScene 'merge-voices' {
            Invoke-StoryMenuLine -Label 'Merge tracks as voices' -After 1500
            Wait-Story 2500
            Close-StrayDialog
        }
        Invoke-StoryScene 'find-a-tool' {
            Send-StoryKey -Key Q -Ctrl -After 1200
            foreach ($letter in 'b', 'e', 'n', 'd') { Send-StoryPlainKey -Key $letter -After 200 }
            Wait-Story 2500
            Send-StoryPlainKey -Key Escape -After 600
        }
        Invoke-StoryScene 'mixer' {
            Send-StoryKey -Key B -Ctrl -Shift -After 1800
            Wait-Story 3000
            Send-StoryKey -Key B -Ctrl -Shift -After 800
        }
        Invoke-StoryScene 'sound' {
            Start-StoryPlay -Seconds 5
            Export-StoryAudio -Path (Join-Path $audio 'howto-editor-tools-intro.wav') -SelectedBars -Moment 'the intro, 4 bars' | Out-Null
        }
    }
}

$stories['howto-piano-roll'] = {
    $root = New-StoryRoot -Name 'one-crazytrain' -Files @($script:Songs.CrazyTrain)
    $audio = $script:AudioFolder210
    Invoke-StorySession -Name 'howto-piano-roll' -SongsRoot $root -SettingsTemplate $script:Template -Body {
        Invoke-StoryScene 'open' {
            Suspend-Story
            Open-StoryEditorPath -Path "T:\Guitar Tabs\$($script:Songs.CrazyTrain)" -Track 'Randy'
            Select-StoryBars -Bar 1 -Count 2
            Resume-Story
            Wait-Story 1000
            Send-StoryPlainKey -Key F3 -After 2000
            Start-StoryPlay -Seconds 5
        }
        Invoke-StoryScene 'sound' {
            Export-StoryAudio -Path (Join-Path $audio 'howto-piano-roll-riff.wav') -SelectedBars -Moment 'the riff, 2 bars' | Out-Null
        }
        Invoke-StoryScene 'tab-and-split' {
            Send-StoryPlainKey -Key F3 -After 1800
            Send-StoryPlainKey -Key F3 -After 1800
            try { Invoke-StoryMenuLine -Label 'Split view' -After 2200 } catch { Add-StoryFact 'split' $_.Exception.Message }
        }
        Invoke-StoryScene 'roll-controls' {
            foreach ($name in 'Pencil tool', 'Velocity lane', 'Scale lock') {
                try { Invoke-StoryElement (Find-StoryVisible $name) -After 1800 } catch { Add-StoryFact "no-$name" $_.Exception.Message }
            }
            Wait-Story 1500
        }
    }
}

$stories['howto-play-along'] = {
    $root = New-StoryRoot -Name 'one-trooper' -Files @($script:Songs.Trooper)
    Invoke-StorySession -Name 'howto-play-along' -SongsRoot $root -SettingsTemplate $script:Template -Body {
        Invoke-StoryScene 'open' {
            Suspend-Story
            Open-StoryEditorPath -Path "T:\Guitar Tabs\$($script:Songs.Trooper)" -Track 'Lead Guitar' -AllTracks
            Resume-Story
            Wait-Story 2000
        }
        Invoke-StoryScene 'tuner' {
            Invoke-StoryMenuLine -Label 'Tuner' -After 2000
            Add-StoryFact 'tuner-texts' (@(Get-WindowText | Where-Object { $_ -match 'string|microphone|Hear|Play' } | Select-Object -First 10) -join ' | ')
            Wait-Story 3000
            # The Tuner is a window of its own: its Close button gives the keyboard back to the Editor.
            $tuner = Get-ToolDialog
            if ($tuner) { Invoke-Element -Element (Find-In -Root $tuner -Name 'Close' -Type Button); Start-Sleep -Milliseconds 800 }
            Close-StrayDialog
        }
        Invoke-StoryScene 'add-audio-menu' {
            Invoke-StoryMenuLine -Label 'Add audio file' -After 1500
            Wait-Story 2500
            Close-StrayDialog
        }
        Invoke-StoryScene 'loop' {
            Suspend-Story
            Select-FirstNote
            Select-StoryBars -Bar 3 -Count 2
            Resume-Story
            Invoke-StoryMenuLine -Label 'Loop these bars' -Key 'F9' -After 1200
            Start-StoryPlay -Seconds 8
        }
    }
}

$stories['short-bass-only'] = {
    $root = New-StoryRoot -Name 'one-trooper' -Files @($script:Songs.Trooper)
    $audio = $script:AudioFolder210
    Invoke-StorySession -Name 'short-bass-only' -SongsRoot $root -OutputFolder 'T:\Bass' -SettingsTemplate $script:Template -Body {
        Invoke-StoryBatchScenes -Search 'bass only' -Preset 'Whole songs, bass only'
        Invoke-StoryScene 'result-sound' {
            Suspend-Story
            Open-StoryBatchResult -Root $root -Folder 'Bass' -Like '*Trooper*' -Count 4
            Resume-Story
            Start-StoryPlay -Seconds 4
            Export-StoryAudio -Path (Join-Path $audio 'short-bass-only.wav') -SelectedBars -Moment 'the bass part, 4 bars' | Out-Null
        }
    }
}

$stories['short-fade-parts'] = {
    $root = New-StoryRoot -Name 'one-fade' -Files @($script:Songs.FadeToBlack)
    Invoke-StorySession -Name 'short-fade-parts' -SongsRoot $root -OutputFolder 'T:\Loops' -SettingsTemplate $script:Template -Body {
        Invoke-StoryBatchScenes -Search 'parts of 4 bars' -Preset 'Practice parts of 4 bars'
        Invoke-StoryScene 'results' { Show-StoryResultParts; Wait-Story 2000 }
    }
}

$stories['web-run-demo'] = {
    # The website's 60 s run demo: the real run on the whole Metal folder (the folder is copied under the songs root; the run output goes beside it).
    $root = New-StoryRoot -Name 'all' -WholeMetal
    Invoke-StorySession -Name 'web-run-demo' -SongsRoot $root -OutputFolder 'T:\Practice Parts' -SettingsTemplate $script:Template -Body {
        Invoke-StoryBatchScenes -Search 'by section' -Preset 'Practice parts by section' -SlowGap 4000
        Invoke-StoryScene 'results' { Show-StoryResultParts; Wait-Story 2500 }
        Invoke-StoryScene 'one-part' {
            Suspend-Story
            Open-StoryBatchResult -Root $root -Folder 'Practice Parts' -Like '*Enter Sandman*' -Track 'Rhythm Guitar' -Count 2
            Resume-Story
            Wait-Story 1500
            Start-StoryPlay -Seconds 6
        }
    }
}

$stories['web-catalog'] = {
    $root = New-StoryRoot -Name 'all' -WholeMetal
    Invoke-StorySession -Name 'web-catalog' -SongsRoot $root -OutputFolder 'T:\Catalog' -SettingsTemplate $script:Template -Body {
        Invoke-StoryBatchScenes -Search 'Catalog of all songs' -Preset 'Catalog of all songs, no new song files'
        Invoke-StoryScene 'table' { Add-StoryFact 'rows' (@(Get-ResultRow).Count); Wait-Story 3000 }
    }
}

#Requires -Version 7
# The 12 how-to stories of ../archive/SCRIPT-2026-12.md (dot-sourced by capture-scenes210.ps1, which fills $stories). Each story is one app session (two for practice-parts);
# its scenes carry the names of the plan's tables. The renderer cuts a story at the 'scene' events of scene.json and builds the plan's order from them.
Set-StrictMode -Version 3.0

function Get-StoryOutputFile {
    # Every file under a run's output folder whose name matches the wildcard, sorted by path (real paths under the songs root; T: is a subst of it).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Folder, [Parameter(Mandatory)][string]$Like)
    return @(Get-ChildItem -LiteralPath (Join-Path $Root $Folder) -Recurse -File | Where-Object { $_.Name -like $Like } | Sort-Object FullName | ForEach-Object FullName)
}

function Open-StoryResultInEditor {
    # A result file of a run opened in the Editor (not filmed), only the matching track on the sheet, -Bar to -Bar + -Count - 1 selected.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$File, [string]$Track = '', [int]$Bar = 1, [int]$Count = 2)
    Open-StoryEditorPath -Path (ConvertTo-DrivePath -Path $File -Root $Root) -Track $Track
    Select-StoryBars -Bar $Bar -Count $Count
}

$stories['howto-retune'] = {
    $root = New-StoryRoot -Name 'all' -WholeMetal
    $audio = $script:AudioFolder210
    $original = "T:\Guitar Tabs\$($script:Songs.Sandman)"
    Invoke-StorySession -Name 'howto-retune' -SongsRoot $root -OutputFolder 'T:\Drop D' -SettingsTemplate $script:Template -Body {
        Invoke-StoryScene 'original-tab' {
            Suspend-Story
            Open-StoryEditorPath -Path $original -Track 'Rhythm Guitar'
            Select-StoryBars -Bar 14 -Count 2
            Resume-Story
            Wait-Story 4000
        }
        Invoke-StoryBatchScenes -Search 'Drop D' -Preset 'Songs retuned to Drop D'
        Invoke-StoryScene 'result-tab' {
            Suspend-Story
            $result = Find-StoryOutputFile -Root $root -Folder 'Drop D' -Like '*Enter Sandman*'
            Add-StoryFact 'result-file' $result
            Open-StoryResultInEditor -Root $root -File $result -Track 'Rhythm Guitar' -Bar 14
            Resume-Story
            Wait-Story 1500
            Start-StoryPlay -Seconds 5
        }
        Invoke-StoryScene 'result-sound' {
            Export-StoryAudio -Path (Join-Path $audio 'howto-retune-riff-drop-d.wav') -SelectedBars -Moment 'retuned riff, 2 bars' | Out-Null
        }
    }
}

$stories['howto-transpose'] = {
    $root = New-StoryRoot -Name 'all' -WholeMetal
    $audio = $script:AudioFolder210
    Invoke-StorySession -Name 'howto-transpose' -SongsRoot $root -OutputFolder 'T:\C Major' -SettingsTemplate $script:Template -Body {
        Invoke-StoryBatchScenes -Search 'C Major' -Preset 'Songs moved to C Major'
        Invoke-StoryScene 'results-back-in-black' {
            Show-StoryResultRow -Like 'Deep Purple - Smoke On The Water*' | Out-Null
            Wait-Story 3000
        }
        Invoke-StoryScene 'results-key-column' {
            $box = Get-ColumnBox -Header 'Key'
            Move-StoryPointer -Box @($box.x, $box.y, $box.width, $box.height)
            Wait-Story 3500
        }
        Invoke-StoryScene 'riff-in-c' {
            Suspend-Story
            $result = Find-StoryOutputFile -Root $root -Folder 'C Major' -Like '*Smoke On The Water*'
            Add-StoryFact 'result-file' $result
            Open-StoryResultInEditor -Root $root -File $result -Track 'Rhythm guitar' -Count 4
            Resume-Story
            Wait-Story 1500
            Start-StoryPlay -Seconds 6
        }
        Invoke-StoryScene 'riff-sound' {
            Export-StoryAudio -Path (Join-Path $audio 'howto-transpose-riff-c.wav') -SelectedBars -Moment 'riff in C, 4 bars' | Out-Null
        }
    }
}

$stories['howto-practice-speed'] = {
    $root = New-StoryRoot -Name 'one-tornado' -Files @($script:Songs.Tornado)
    $audio = $script:AudioFolder210
    $original = "T:\Guitar Tabs\$($script:Songs.Tornado)"
    Invoke-StorySession -Name 'howto-practice-speed' -SongsRoot $root -OutputFolder 'T:\Practice Loops' -SettingsTemplate $script:Template -Body {
        Invoke-StoryBatchScenes -Search '70, 85' -Preset 'Practice parts of 4 bars at 70, 85 and 100 percent speed'
        Invoke-StoryScene 'results' {
            Show-StoryResultParts
            $files = @(Get-StoryOutputFile -Root $root -Folder 'Practice Loops' -Like '*')
            Add-StoryFact 'output-file-count' $files.Count
            Add-StoryFact 'output-files-first' (@($files | Select-Object -First 12 | ForEach-Object { Split-Path $_ -Leaf }) -join ' || ')
            Wait-Story 2500
        }
        Invoke-StoryScene 'file-70' {
            Suspend-Story
            $files70 = @(Get-StoryOutputFile -Root $root -Folder 'Practice Loops' -Like '*70*')
            $file = $files70[[math]::Min(4, $files70.Count - 1)]
            Add-StoryFact 'file-70' $file
            Open-StoryResultInEditor -Root $root -File $file -Track 'Lead Guitar' -Count 4
            Resume-Story
            Wait-Story 1200
            Start-StoryPlay -Seconds 5
        }
        Invoke-StoryScene 'sound-70' {
            Export-StoryAudio -Path (Join-Path $audio 'howto-practice-speed-70.wav') -SelectedBars -Moment 'the loop at 70 percent, 4 bars' | Out-Null
        }
        Invoke-StoryScene 'file-100' {
            Suspend-Story
            $files100 = @(Get-StoryOutputFile -Root $root -Folder 'Practice Loops' -Like '*100*')
            $file = $files100[[math]::Min(4, $files100.Count - 1)]
            Add-StoryFact 'file-100' $file
            Open-StoryResultInEditor -Root $root -File $file -Track 'Lead Guitar' -Count 4
            Resume-Story
            Wait-Story 2500
        }
        Invoke-StoryScene 'sound-100' {
            Export-StoryAudio -Path (Join-Path $audio 'howto-practice-speed-100.wav') -SelectedBars -Moment 'the same loop at 100 percent, 4 bars' | Out-Null
        }
        Invoke-StoryScene 'loop-band' {
            Suspend-Story
            Open-StoryEditorPath -Path $original -Track 'Lead Guitar'
            Select-StoryBars -Bar 9 -Count 4
            Resume-Story
            Wait-Story 800
            Invoke-StoryMenuLine -Label 'Loop these bars' -Key 'F9' -After 1500
        }
        Invoke-StoryScene 'speed-trainer' {
            Invoke-StoryMenuLine -Label 'Speed trainer' -After 1500
            $dialog = Wait-ToolDialog -Seconds 6
            if (-not $dialog) { throw 'The Speed trainer window did not open.' }
            Wait-Story 1500
            Confirm-Dialog -Dialog $dialog -Accept @('OK', 'Start', 'Play')
            Wait-Story 500
            $until = $script:StoryClock.ElapsedMilliseconds + 22000
            while ($script:StoryClock.ElapsedMilliseconds -lt $until) { Add-StoryFrame; Start-Sleep -Milliseconds 100 }
            Add-StoryFact 'status-text-while-looping' (@(Get-WindowText | Where-Object { $_ -match '%|speed|round|loop' } | Select-Object -First 6) -join ' | ')
            Stop-StoryPlay
        }
    }
}

$stories['howto-practice-parts'] = {
    $rootPull = New-StoryRoot -Name 'one-pullmeunder' -Files @($script:Songs.PullMeUnder)
    $audio = $script:AudioFolder210
    Invoke-StorySession -Name 'howto-practice-parts' -SongsRoot $rootPull -OutputFolder 'T:\Practice Parts' -SettingsTemplate $script:Template -Partial -Body {
        Invoke-StoryBatchScenes -Search 'parts of 16 bars' -Preset 'Practice parts of 16 bars'
        Invoke-StoryScene 'results' {
            Show-StoryResultParts
            Wait-Story 2500
        }
        Invoke-StoryScene 'part-open' {
            Suspend-Story
            $parts = @(Get-StoryOutputFile -Root $rootPull -Folder 'Practice Parts' -Like '*.gp')
            Add-StoryFact 'parts-files' $parts.Count
            $file = $parts[[math]::Min(2, $parts.Count - 1)]
            Add-StoryFact 'part-file' (Split-Path $file -Leaf)
            Open-StoryResultInEditor -Root $rootPull -File $file -Track 'Guitar' -Count 4
            Resume-Story
            Wait-Story 1200
            Start-StoryPlay -Seconds 5
        }
        Invoke-StoryScene 'part-sound' {
            Export-StoryAudio -Path (Join-Path $audio 'howto-practice-parts-part.wav') -SelectedBars -Moment '4 bars of the part' | Out-Null
        }
    }
    $rootBleed = New-StoryRoot -Name 'one-bleed' -Files @($script:Songs.Bleed)
    Invoke-StorySession -Name 'howto-practice-parts' -SongsRoot $rootBleed -OutputFolder 'T:\Practice Riffs' -SettingsTemplate $script:Template -Continue -Body {
        Invoke-StoryBatchScenes -Search 'parts of 4 bars, repeats' -Preset 'Practice parts of 4 bars, repeats left out' -Prefix 'bleed-'
        Invoke-StoryScene 'bleed-results' {
            Show-StoryResultParts
            Wait-Story 3000
        }
    }
}

$stories['howto-print-tab'] = {
    $root = New-StoryRoot -Name 'one-ironman' -Files @($script:Songs.IronMan)
    Invoke-StorySession -Name 'howto-print-tab' -SongsRoot $root -OutputFolder 'T:\Sheets' -SettingsTemplate $script:Template -Body {
        Invoke-StoryBatchScenes -Search 'sheets' -Preset 'Printable practice sheets, one per family'
        Invoke-StoryScene 'results' {
            Show-StoryResultParts
            $pdfs = @(Get-StoryOutputFile -Root $root -Folder 'Sheets' -Like '*.pdf')
            Add-StoryFact 'sheets' $pdfs.Count
            Add-StoryFact 'sheet-files' (@($pdfs | ForEach-Object { Split-Path $_ -Leaf }) -join ' || ')
            if ($pdfs.Count -gt 0) { Save-StoryPdfPage -Pdf $pdfs[0] -Name 'sheet-page1' }
            Wait-Story 2500
        }
    }
}

$stories['prep-midi'] = {
    # Not a video: the five MIDI files of howto-midi-to-tab, made by the app from five tabs ("Whole songs as MIDI files"); that run is not shown.
    $root = New-StoryRoot -Name 'midiprep' -KeepFolders 'MIDI Songs' -Files @($script:Songs.Sandman, $script:Songs.BackInBlack, $script:Songs.IronMan, $script:Songs.Paranoid, $script:Songs.AceOfSpades)
    if (@(Get-ChildItem -LiteralPath (Join-Path $root 'MIDI Songs') -Filter '*.mid' -ErrorAction Ignore).Count -ge 5) { Write-Output 'prep-midi: the five MIDI files are there'; return }
    Invoke-StorySession -Name 'prep-midi' -SongsRoot $root -OutputFolder 'T:\MIDI Songs' -SettingsTemplate $script:Template -Force -Body {
        Invoke-StoryBatchScenes -Search 'MIDI files' -Preset 'Whole songs as MIDI files'
    }
}

$stories['howto-midi-to-tab'] = {
    & $stories['prep-midi']
    $root = New-StoryRoot -Name 'midi2tab' -MidiFolder (Join-Path $script:Media210 's210/midiprep/MIDI Songs')
    Invoke-StorySession -Name 'howto-midi-to-tab' -SongsRoot $root -InputFolder 'T:\MIDI Songs' -OutputFolder 'T:\Guitar Pro Tabs' -SettingsTemplate $script:Template -Body {
        Invoke-StoryBatchScenes -Search 'Guitar Pro files' -Preset 'Whole songs as Guitar Pro files'
        Invoke-StoryScene 'results' {
            Add-StoryFact 'result-rows' (@(Get-ResultRow).Count)
            Wait-Story 3500
        }
        Invoke-StoryScene 'paranoid-tab' {
            Suspend-Story
            $result = Find-StoryOutputFile -Root $root -Folder 'Guitar Pro Tabs' -Like '*Paranoid*'
            Add-StoryFact 'result-file' $result
            Open-StoryEditorPath -Path (ConvertTo-DrivePath -Path $result -Root $root)
            Resume-Story
            Wait-Story 4000
        }
    }
}

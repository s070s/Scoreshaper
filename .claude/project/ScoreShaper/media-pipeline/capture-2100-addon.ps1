#Requires -Version 7
# 2.10.0 release check of the Audio Add-on (SS-AU2-LIVE, AU-0285/0286/0289) on the hidden desktop. The app is installed as a buyer installs it (walk2100-lib:
# the release zip extracted into an empty folder, the add-on zip extracted beside ScoreShaper.exe, both zips and every add-on file checked against their
# SHA-256), then in the app's Audio area: the add-on is found, the About line names its models, and one generated file per card runs to the result screen
# (One instrument, Chords with Guitar, Chords with Piano, Drums; the files are tests/audio-set's rendered cases in %TEMP%\claude\ss-audio-set), with the time and
# the app's memory of each run and the result screen's tempo line, time signature, unsure count and left-out sentence. The One instrument song is then opened in the
# Editor and its unsure notes reviewed (Next unsure note, Keep note, Delete note, Accept all unsure notes). -Demo runs the Demo build: the One instrument run only.
# Every check is one RESULT line (PASS, FAIL or NOT TESTABLE); the walk goes on after a FAIL and ends with exit 1 when any failed. The runs' numbers are RUN lines.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-2100-addon.ps1 "-ScriptArguments:-ReleaseZip '<zip>' -AddonZip '<zip>' -LibraryFolder '<build folder>' [-Demo]"
# Pictures: <media>/frames/2100-walk/addon-<edition>-*.png.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ReleaseZip,
    [Parameter(Mandatory)][string]$AddonZip,
    # A build folder of the same commit with AlphaTab.dll and GuitarProWizard.Core.dll (the menu list of the Editor).
    [Parameter(Mandatory)][string]$LibraryFolder,
    [string]$SetFolder = (Join-Path $env:TEMP 'claude/ss-audio-set'),
    [switch]$Demo
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'walk290-lib.ps1')
. (Join-Path $Pipeline 'walk2100-lib.ps1')

if (-not (Test-Path -LiteralPath $SetFolder)) { throw "The rendered test set is not in $SetFolder (release/make-addon.ps1 renders it)." }
$edition = if ($Demo) { 'demo' } else { 'full' }
$frames = Join-Path $Media 'frames/2100-walk'
Initialize-Walk2100 -Tag "addon-$edition" -Frames $frames -LibraryFolder $LibraryFolder
Install-Walk2100App -ReleaseZip $ReleaseZip -AddonZip $AddonZip -Target (Join-Path $Media "2100-install-addon-$edition")
$exePath = $script:InstalledExe

# A songs folder of its own: the song of the run lands in its "From audio" folder.
$root = Join-Path $Media "2100-addon-songs-$edition"
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$template = Write-Walk290Template -Media $Media -Name "2100-addon-$edition"
$logsAtStart = Get-NewProblemLogCount

# One run per card; the One instrument run is last, its song is reviewed in the Editor. The Demo makes the One instrument run only (AU-0289).
$runs = @(
    @{ Card = 'Chords'; Instrument = 'Guitar'; Case = 'chords-clean' }
    @{ Card = 'Chords'; Instrument = 'Piano'; Case = 'piano' }
    @{ Card = 'Drums'; Instrument = ''; Case = 'drums' }
    @{ Card = 'One instrument'; Instrument = 'Guitar'; Case = 'mono-clean' }
)
if ($Demo) { $runs = @($runs[-1]) }
$script:RunLines = [System.Collections.Generic.List[string]]::new()

function Get-MemoryMegabyte {
    # The app's working set and private bytes in MB, now.
    $script:AppProcess.Refresh()
    return @{ WorkingSet = [Math]::Round($script:AppProcess.WorkingSet64 / 1MB); Private = [Math]::Round($script:AppProcess.PrivateMemorySize64 / 1MB) }
}

function Select-SoundFile {
    # Choose a sound file opens the Windows Open box; the path goes into its file name box (walk290-lib's Complete-FileBox).
    param([Parameter(Mandatory)][string]$Path)
    Invoke-Element -Element (Find-Element -Name 'Choose a sound file')
    Complete-FileBox -Path $Path -Button 'Open' | Out-Null
    Start-Sleep -Milliseconds 1500
}

function Select-VisibleChoice {
    # The drop-down of that name that is on show (the Chords card has its own Instrument list beside the One instrument one).
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][string]$Value)
    $combos = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox))) |
            Where-Object { $_.Current.Name -eq $Name -and -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty })
    if ($combos.Count -eq 0) { throw "No '$Name' list on show." }
    $combo = $combos[0]
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 600
    $item = @($combo.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -eq $Value }) | Select-Object -First 1
    if (-not $item) { throw "No choice '$Value' in '$Name'." }
    Select-Element -Element $item
    Start-Sleep -Milliseconds 300
    try { $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'already closed' }
    Start-Sleep -Milliseconds 400
}

function Get-CardNumber {
    # The number of a result card: the text just before the card's label ("notes found", "sure: both checks agree", "to check in the Editor"); the cards are
    # StackPanels, which UI Automation does not show, so their number is read from the window's texts in order. '' when the card is not on show.
    param([Parameter(Mandatory)][string[]]$Texts, [Parameter(Mandatory)][string]$Label)
    for ($index = 1; $index -lt $Texts.Count; $index++) {
        if ($Texts[$index] -match $Label -and $Texts[$index - 1] -match '^\d+$') { return $Texts[$index - 1] }
    }
    return ''
}

function Wait-AddonResult {
    # Waits until the result screen shows ("<file> is ready to check"), or the working page ("Finding the notes in ...") went away without it (a problem: the new
    # texts against -Before, the texts on show before Find the notes, are the sentence), or the time is up; samples the app's memory every half second.
    param([string[]]$Before = @(), [int]$TimeoutSeconds = 420)
    $peak = 0; $peakPrivate = 0
    $seenWorking = $false
    $started = Get-Date
    while (((Get-Date) - $started).TotalSeconds -lt $TimeoutSeconds) {
        $memory = Get-MemoryMegabyte
        $peak = [Math]::Max($peak, $memory.WorkingSet); $peakPrivate = [Math]::Max($peakPrivate, $memory.Private)
        # While the page changes, UI Automation can answer "Unrecognized error" for a moment; that sample is skipped.
        try { $texts = Get-WindowText } catch { Start-Sleep -Milliseconds 500; continue }
        $ready = @($texts | Where-Object { $_ -match ' is ready to check$' }) | Select-Object -First 1
        if ($ready) { return @{ State = 'ready'; Title = $ready; Peak = $peak; PeakPrivate = $peakPrivate } }
        if (@($texts | Where-Object { $_ -like 'Finding the notes in *' }).Count -gt 0) { $seenWorking = $true }
        elseif ($seenWorking -or ((Get-Date) - $started).TotalSeconds -gt 15) {
            # The result page can be on show a moment before its title is set: one more look before it counts as a problem.
            Start-Sleep -Milliseconds 1500
            try { $texts = Get-WindowText } catch { continue }
            $ready = @($texts | Where-Object { $_ -match ' is ready to check$' }) | Select-Object -First 1
            if ($ready) { return @{ State = 'ready'; Title = $ready; Peak = $peak; PeakPrivate = $peakPrivate } }
            $said = @($texts | Where-Object { $Before -notcontains $_ }) -join ' / '
            return @{ State = 'problem'; Title = $said; Peak = $peak; PeakPrivate = $peakPrivate }
        }
        Start-Sleep -Milliseconds 500
    }
    return @{ State = 'timeout'; Title = ''; Peak = $peak; PeakPrivate = $peakPrivate }
}

function Invoke-AddonRun {
    # One card from the choose page to the result screen; RESULT lines for the run and for the result screen, and one RUN line with the numbers.
    param([Parameter(Mandatory)][hashtable]$Run)
    $label = if ($Run.Instrument -and $Run.Card -eq 'Chords') { "Chords ($($Run.Instrument))" } else { $Run.Card }
    $sound = Join-Path $SetFolder "$($Run.Case)/mix.wav"
    $wave = Get-WaveInfo -Path $sound
    $script:WaitResult = $null
    $script:LastRunReady = $false
    Invoke-Check -Step "card $label runs $($Run.Case) ($($wave.Seconds) s) to the result screen" -Check {
        Select-SoundFile -Path $sound
        Select-Element -Element (Find-ByName -Name $Run.Card -Type RadioButton)
        Start-Sleep -Milliseconds 600
        if ($Run.Instrument) { Select-VisibleChoice -Name 'Instrument' -Value $Run.Instrument }
        Save-WalkFrame -Name "$($Run.Case)-a-chosen" | Out-Null
        $before = Get-MemoryMegabyte
        $textsBefore = Get-WindowText
        $clock = [Diagnostics.Stopwatch]::StartNew()
        Invoke-Element -Element (Find-ByName -Name 'Find the notes' -Type Button)
        $script:WaitResult = Wait-AddonResult -Before $textsBefore
        $clock.Stop()
        $after = Get-MemoryMegabyte
        $script:WaitResult.Seconds = [Math]::Round($clock.Elapsed.TotalSeconds, 1)
        $script:WaitResult.Before = $before.WorkingSet
        $script:WaitResult.After = $after.WorkingSet
        Save-WalkFrame -Name "$($Run.Case)-b-result" -Settle 1200 | Out-Null
        @{ Passed = ($script:WaitResult.State -eq 'ready'); Detail = "$($script:WaitResult.State): '$($script:WaitResult.Title)' after $($script:WaitResult.Seconds) s" }
    }
    $outcome = $script:WaitResult
    if (-not $outcome -or $outcome.State -ne 'ready') { return }
    $script:LastRunReady = $true

    $texts = Get-WindowText
    $took = [string](@($texts | Where-Object { $_ -match '^Took \d+ s$' }) | Select-Object -First 1)
    $tempo = [string](@($texts | Where-Object { $_ -match '^Tempo: ' }) | Select-Object -First 1)
    $timeSignature = [string](@($texts | Where-Object { $_ -match '^Time signature: ' }) | Select-Object -First 1)
    $leftOut = [string](@($texts | Where-Object { $_ -match 'left out\.$' }) | Select-Object -First 1)
    $found = Get-CardNumber -Texts $texts -Label ' found$'
    $sure = Get-CardNumber -Texts $texts -Label '^sure: '
    $toCheck = Get-CardNumber -Texts $texts -Label '^to check in the Editor$'
    $leftOutText = if ($leftOut) { $leftOut } else { 'none' }
    Add-Result -Step "card ${label}: the result screen shows the tempo line, the time signature and the counts" -Passed ($tempo -match '^Tempo: \S' -and $timeSignature -match '^Time signature: \S' -and $found -match '^\d+$' -and ($Run.Card -eq 'Drums' -or $toCheck -match '^\d+$')) `
        -Detail "$tempo; $timeSignature; found $found, sure $sure, to check $(if ($toCheck) { $toCheck } else { 'not shown' }); left out: $leftOutText; $took"
    $script:RunLines.Add(('RUN {0} [{1}]: {2} s of sound, {3} s on the clock ({4}), working set {5} MB before, peak {6} MB (+{7} MB), {8} MB after, private peak {9} MB; {10}; {11}; found {12}, to check {13}; left out: {14}' -f
            $label, $edition, $wave.Seconds, $outcome.Seconds, $took, $outcome.Before, $outcome.Peak, ($outcome.Peak - $outcome.Before), $outcome.After, $outcome.PeakPrivate, $tempo, $timeSignature, $found, $(if ($toCheck) { $toCheck } else { '-' }), $leftOutText))
    Write-Output $script:RunLines[-1]
}

function Get-ReviewCount {
    # The count of the check bar ("12 notes to check."); 0 once "All notes are checked"; -1 when neither is on show.
    $texts = Get-WindowText
    $line = @($texts | Where-Object { $_ -match '(\d+) notes? to check' }) | Select-Object -First 1
    if ($line -and $line -match '(\d+) notes? to check') { return [int]$Matches[1] }
    if (@($texts | Where-Object { $_ -like 'All notes are checked*' }).Count -gt 0) { return 0 }
    return -1
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $exePath -SongsRoot $root -Width 1600 -Height 1000 -SettingsTemplate $template -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    $title = $script:MainWindow.Current.Name
    Add-Result -Step "starts as the $edition edition (window '$title')" -Passed $(if ($Demo) { $title -like '*Demo*' } else { $title -notlike '*Demo*' })
    Show-Area -Area 'Audio'
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Verbose 'no first-use tip' }
    Save-WalkFrame -Name '01-audio-area' | Out-Null

    Invoke-Check -Step 'the app finds the unzipped add-on (its files checked) and shows the stages' -Check {
        $texts = Get-WindowText
        $missing = @($texts | Where-Object { $_ -eq 'Audio input needs the free Audio Add-on' -or $_ -eq 'The Audio Add-on cannot be used' })
        $choose = $null
        try { $choose = Find-Element -Name 'Choose a sound file' -TimeoutSeconds 10 } catch { $choose = $null }
        @{ Passed = ($missing.Count -eq 0 -and $choose -and -not $choose.Current.IsOffscreen); Detail = "missing/problem titles: $($missing -join ' / '); choose button on show: $([bool]$choose)" }
    }
    Invoke-Check -Step 'the About line of the add-on screen names Basic Pitch and beat_this (AU-0083)' -Check {
        $about = @(Get-WindowText | Where-Object { $_ -like 'About:*' }) | Select-Object -First 1
        @{ Passed = ([bool]$about -and $about -match 'Basic Pitch' -and $about -match 'beat_this'); Detail = "'$about'" }
    }

    for ($index = 0; $index -lt $runs.Count; $index++) {
        $run = $runs[$index]
        $isLast = $index -eq $runs.Count - 1
        Invoke-AddonRun -Run $run
        if ($isLast) { break }
        # The next card starts from the choose page; nothing of this run is saved.
        if ($script:LastRunReady) { Invoke-Element -Element (Find-ByName -Name 'Start over' -Type Button); Start-Sleep -Milliseconds 1500 }
        else {
            # A run whose check failed may still finish: its result page is left with Start over, so the next card starts from the choose page.
            Close-StrayDialog
            try { Invoke-Element -Element (Find-ByName -Name 'Start over' -Type Button -TimeoutSeconds 240); Start-Sleep -Milliseconds 1500 } catch { Write-Output "no Start over: $($_.Exception.Message)" }
        }
    }

    # ---- the One instrument song in the Editor: the review of its unsure notes ----
    $script:ReviewStart = -1
    Invoke-Check -Step 'Check the notes saves the song and opens it in the Editor with the check bar' -Check {
        Invoke-Element -Element (Find-ByName -Name 'Check the notes' -Type Button)
        Find-Element -Name 'Next unsure note' -TimeoutSeconds 30 | Out-Null
        Start-Sleep -Milliseconds 2500
        $script:ReviewStart = Get-ReviewCount
        $saved = @(Get-ChildItem -LiteralPath $root -Recurse -File -ErrorAction Ignore | ForEach-Object { $_.FullName.Substring($root.Length + 1) })
        Save-WalkFrame -Name '20-editor-check-bar' | Out-Null
        @{ Passed = ($script:ReviewStart -ge 0); Detail = "check bar count $($script:ReviewStart); files in the songs folder: $($saved -join ', ')" }
    }
    $start = $script:ReviewStart
    if ($start -lt 2) {
        Add-Result -Step 'review: Keep note and Delete note on unsure notes' -Passed $false -Detail "only $start unsure notes; Keep and Delete need two"
    } else {
        Invoke-Check -Step 'review: Next unsure note, then Keep note makes it sure (one fewer to check)' -Check {
            Invoke-MenuLine -Label 'Next unsure note' | Out-Null
            Start-Sleep -Milliseconds 800
            $spoken = Get-SpokenText
            Invoke-MenuLine -Label 'Keep note' | Out-Null
            Start-Sleep -Milliseconds 1000
            $after = Get-ReviewCount
            Save-WalkFrame -Name '21-kept' | Out-Null
            @{ Passed = ($after -eq $start - 1); Detail = "at '$spoken'; to check $start -> $after" }
        }
        Invoke-Check -Step 'review: Next unsure note, then Delete note takes it out (one fewer to check)' -Check {
            $before = Get-ReviewCount
            Invoke-MenuLine -Label 'Next unsure note' | Out-Null
            Start-Sleep -Milliseconds 800
            $spoken = Get-SpokenText
            Invoke-MenuLine -Label 'Delete note' | Out-Null
            Start-Sleep -Milliseconds 1000
            $after = Get-ReviewCount
            $spokenAfter = Get-SpokenText
            Save-WalkFrame -Name '22-deleted' | Out-Null
            @{ Passed = ($after -eq $before - 1); Detail = "at '$spoken' (after: '$spokenAfter'); to check $before -> $after" }
        }
    }
    Invoke-Check -Step 'review: Accept all unsure notes leaves none to check' -Check {
        $before = Get-ReviewCount
        Invoke-Element -Element (Find-ByName -Name 'Accept all unsure notes' -Type Button)
        Start-Sleep -Milliseconds 1500
        Close-StrayDialog
        $after = Get-ReviewCount
        $all = @(Get-WindowText | Where-Object { $_ -like 'All notes are checked*' }) -join ''
        Save-WalkFrame -Name '23-accepted' | Out-Null
        @{ Passed = ($after -eq 0); Detail = "to check $before -> $after; '$all'" }
    }
    if ($Demo) {
        Invoke-Check -Step 'Demo: Save stays off in the Editor' -Check { @{ Passed = (Test-SaveOff); Detail = 'Save button enabled: ' + (Find-Element -Name 'Save').Current.IsEnabled } }
    }
    Add-Result -Step 'the app is still running and answering' -Passed ((-not $script:AppProcess.HasExited) -and $script:AppProcess.Responding)
}
Add-Result -Step 'no new problem log' -Passed ((Get-NewProblemLogCount) -eq $logsAtStart)
$script:RunLines | ForEach-Object { Write-Output $_ }
Write-Walk290Summary
if (Test-WalkFailed) { exit 1 }

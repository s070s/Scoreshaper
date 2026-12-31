#Requires -Version 7
# Frames of one real run on the owner's own folders, for the 60 s demo with its processing timer: step 1 (folder),
# step 2 (preset list and choice), step 3 (Process), a frame every half second or second during the whole run, each
# named after the time since Process was pressed, then the result (capture-playback.ps1 shows a part playing).
# The folders are shown through drive T: (mapped to -SongsRoot), so the window never shows the Windows user name.
# Run through run-on-desktop.ps1. The app is raised to normal priority (the capture starts it below normal), so the
# time is the program's real speed.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [string]$SongsRoot = [Environment]::GetFolderPath('Desktop'),
    [string]$InputName = 'Scoreshaper Input',
    [string]$OutputName = 'Scoreshaper Output',
    [string]$Preset = 'Practice parts by section',
    [string]$Search = 'Practice parts by section',
    # Frames every half second at the start (the timer's first seconds), every second after that.
    [double]$BurstSeconds = 10,
    # Below run-on-desktop's own limit (110 in the README), which also counts the app start and the preset steps.
    [int]$TimeoutMinutes = 100,
    # Only the preset list pages again (real-2-all-*), into the existing frames; no run, nothing written to the output.
    [switch]$ListOnly
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')

Write-Output "real run: preset '$Preset' (search '$Search'), frames every 0.5 s for $BurstSeconds s, limit $TimeoutMinutes min"
$frames = Join-Path $Media 'frames/real-run'
if ($ListOnly) {
    if (-not (Test-Path -LiteralPath (Join-Path $frames 'run.json'))) { throw "No earlier run in $frames to add the list pages to." }
    Get-ChildItem -LiteralPath $frames -Filter 'real-2-all-*' | Remove-Item
} else {
    Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
}
$donePattern = '^(?!Making).* from [\d,]+ songs?'

function Save-RunFrame {
    # One frame named after the milliseconds since Process was pressed; returns that time.
    param([Diagnostics.Stopwatch]$Clock)
    $milliseconds = $Clock.ElapsedMilliseconds
    Save-Frame -Name ('run-{0:0000000}' -f $milliseconds) -SettleMilliseconds 0 | Out-Null
    return $milliseconds
}

function Test-RunDone {
    $title = Find-Element -AutomationId 'CardTitleText'
    return $title.Current.Name -match $donePattern
}

function Get-AppRunSecond {
    # The run time the app itself shows after the run ("Total time 9 min 54 s"), in whole seconds. Its clock starts
    # a moment after the Process click, so the video's timer follows this figure, not the capture's own clock.
    # From one hour on the app shows no seconds ("1 h 5 min"): then $null, and the video uses the capture's clock.
    $textCondition = New-Object System.Windows.Automation.PropertyCondition (
        $script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    foreach ($text in $script:MainWindow.FindAll($script:Scope::Descendants, $textCondition)) {
        if ($text.Current.Name -match '^Total time (?:(?<hours>\d+) h )?(?:(?<minutes>\d+) min ?)?(?:(?<seconds>\d+) s)?$') {
            if ($Matches['hours']) { return $null }
            $minutes = if ($Matches['minutes']) { [int]$Matches['minutes'] } else { 0 }
            $seconds = if ($Matches['seconds']) { [int]$Matches['seconds'] } else { 0 }
            return $minutes * 60 + $seconds
        }
    }
    throw 'The app shows no total time.'
}

function Write-CheckReason {
    # Opens the first song marked "Done, check", selects its first part marked so, and writes that part's Details texts
    # (the Details strip shows for a part, not for a song row).
    $song = Get-ResultRow | Where-Object { $_.Current.Name -match 'Done, check' } | Select-Object -First 1
    if (-not $song) { Write-Output 'no Done, check song in view'; return }
    # The row is named "<song file>, <parts>, ..."; a song name may hold commas itself, so the name ends at the first
    # ", " after a file extension.
    $songName = if ($song.Current.Name -match '^(.*?\.[A-Za-z0-9]{2,8}), ') { $Matches[1] } else { ($song.Current.Name -split ',')[0] }
    Invoke-Element -Element (Find-Element -Name "Show or hide the parts of $songName" -TimeoutSeconds 5)
    Start-Sleep -Milliseconds 800
    $parts = @(Get-ResultRow | Where-Object { $_.Current.Name.StartsWith("$songName, part ") })
    $row = $parts | Where-Object { $_.Current.Name -match 'Done, check' } | Select-Object -First 1
    if (-not $row) { $row = $parts | Select-Object -First 1 }
    if (-not $row) { Write-Output "no part rows of '$songName' in view"; return }
    Select-Element -Element $row
    Start-Sleep -Milliseconds 1200
    $details = Find-Element -Name 'Details list' -TimeoutSeconds 5
    $textCondition = New-Object System.Windows.Automation.PropertyCondition (
        $script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $texts = foreach ($text in $details.FindAll($script:Scope::Descendants, $textCondition)) { $text.Current.Name }
    Write-Output "check reason of '$($row.Current.Name)': $($texts -join ' | ')"
}

function Wait-RunWithFrame {
    # Saves frames until the results title says the run is done; returns the run time in milliseconds and the
    # questions answered. The app asks "Continue?" after every few thousand files written; it is answered at once,
    # so the time shown is the program's work, not a wait for a click.
    param([Diagnostics.Stopwatch]$Clock, [double]$BurstLength, [int]$LimitMinutes)
    $nextFrame = 0
    $answers = [Collections.Generic.List[string]]::new()
    while (-not (Test-RunDone)) {
        if ($Clock.Elapsed.TotalMinutes -gt $LimitMinutes) { throw "The run did not finish within $LimitMinutes minutes." }
        foreach ($answer in Approve-Dialog -Answer 'Continue') { $answers.Add("$answer at $($Clock.ElapsedMilliseconds) ms") }
        if ($Clock.ElapsedMilliseconds -ge $nextFrame) {
            $taken = Save-RunFrame -Clock $Clock
            $step = if ($taken -lt $BurstLength * 1000) { 500 } else { 1000 }
            $nextFrame = $taken + $step
        }
        Start-Sleep -Milliseconds 100
    }
    return @{ Milliseconds = $Clock.ElapsedMilliseconds; Answers = $answers }
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -SongsRoot $SongsRoot -StartTimeoutSeconds 300 `
    -InputFolder "T:\$InputName" -OutputFolder "T:\$OutputName" -Scene {
    $script:AppProcess.PriorityClass = [Diagnostics.ProcessPriorityClass]::Normal
    Save-Frame -Name 'real-0-start' -SettleMilliseconds 1500
    Save-Frame -Name 'real-1-folder' -Highlight (Find-Element -AutomationId 'SongsFolderBox')
    Save-PresetListFrame -FramePrefix 'real-2-all'
    if ($ListOnly) { return }
    Select-Preset -Search $Search -PresetName $Preset -FramePrefix 'real-2'
    Save-Frame -Name 'real-3-process' -Highlight (Find-Element -Name 'Process')

    $clock = [Diagnostics.Stopwatch]::StartNew()
    Invoke-Element -Element (Find-Element -Name 'Process')
    $wait = Wait-RunWithFrame -Clock $clock -BurstLength $BurstSeconds -LimitMinutes $TimeoutMinutes
    $clock.Stop()
    $runMilliseconds = $wait.Milliseconds
    $wait.Answers | Write-Output
    $title = (Find-Element -AutomationId 'CardTitleText').Current.Name
    $appSeconds = Get-AppRunSecond
    Write-Output "run: $title in $([math]::Round($runMilliseconds / 1000, 1)) s (the app says $appSeconds s)"
    Approve-Dialog -Answer 'OK'
    @{ Title = $title; RunMilliseconds = $runMilliseconds; AppSeconds = $appSeconds } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $frames 'run.json') -Encoding utf8NoBOM
    Save-Frame -Name 'real-5-done' -Highlight (Find-Element -AutomationId 'ResultsGrid') -SettleMilliseconds 1000
    # For the report: why the first "Done, check" song asks for a look (its Details text). Not part of the video.
    try { Write-CheckReason } catch { Write-Warning "No Done, check reason read: $_" }
}

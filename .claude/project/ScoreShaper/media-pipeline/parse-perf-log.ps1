#Requires -Version 7
# Turns one or more perf.log files (SCORESHAPER_PERF=1) into the tables of the UI baseline (SS-PERF-BASELINE):
# per kind and action p50/p95/max in ms and count, the freezes over 100 ms, the first-window times, and the peak and per-10-songs memory.
#   pwsh -NoProfile -File parse-perf-log.ps1 -LogPath a.perf.log, b.perf.log [-PhasesPath phases.json] [-TimingsPath script-timings.json]
# -PhasesPath: JSON list of {name, log, start, end, budgetP95Ms}; the lines of a log that fall inside a window belong to the phase
# of that name (several windows may share a name). Without it, each log is one phase.
# -TimingsPath: JSON {timings: [{phase, what, milliseconds, budgetMs}], notes: [text]} that the capture script measured itself.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]]$LogPath,
    [string]$PhasesPath,
    [string]$TimingsPath,
    [double]$FreezeMilliseconds = 100,
    [double]$MemoryBudgetMegabytes = 500,
    [double]$MemoryGrowthPercent = 10,
    [int]$SongsPerMemoryMark = 10,
    [double]$FirstWindowBudgetMilliseconds = 1500,
    # Logs whose name matches are the cold starts (one app start each) of the first-window summary.
    [string]$ColdLogPattern = '^cold-'
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'perf-log-lib.ps1')

$timeFormat = 'yyyy-MM-dd HH:mm:ss.fff'
$timedKinds = @('input', 'roll', 'play')
$openedPrefix = 'Editor opened '

function Format-Table220([object[]]$Rows) {
    ($Rows | Format-Table -AutoSize | Out-String -Width 220).TrimEnd()
}

function Get-Verdict($Value, $Budget) {
    if ($null -eq $Budget) { return '' }
    if ($Value -le $Budget) { return 'pass' }
    'MISS'
}

function Get-StatRow([string]$Phase, [string]$Kind, [string]$What, [double[]]$Value, $Budget) {
    $p95 = Get-Percentile -Value $Value -Percent 95
    [pscustomobject][ordered]@{
        Phase = $Phase
        Kind = $Kind
        What = $What
        Count = $Value.Count
        'p50 ms' = [math]::Round((Get-Percentile -Value $Value -Percent 50), 1)
        'p95 ms' = [math]::Round($p95, 1)
        'max ms' = [math]::Round(($Value | Measure-Object -Maximum).Maximum, 1)
        'Budget p95 ms' = $Budget
        Verdict = (Get-Verdict -Value $p95 -Budget $Budget)
    }
}

$logs = [ordered]@{}
# "pwsh -File" hands a comma list over as one string.
foreach ($path in @($LogPath | ForEach-Object { $_ -split ',' })) { $logs[(Split-Path $path -Leaf)] = @(Read-PerfLog -Path $path) }

$windows = @()
if ($PhasesPath) {
    $windows = @(Get-Content -LiteralPath $PhasesPath -Raw | ConvertFrom-Json)
} else {
    foreach ($logName in $logs.Keys) {
        $lines = $logs[$logName]
        if ($lines.Count -eq 0) { continue }
        $first = ($lines | Sort-Object When | Select-Object -First 1).When
        $last = ($lines | Sort-Object When | Select-Object -Last 1).When
        $windows += [pscustomobject]@{ name = $logName; log = $logName; start = $first.ToString($timeFormat); end = $last.ToString($timeFormat); budgetP95Ms = $null }
    }
}

function Get-PhaseLine([string]$Name) {
    foreach ($window in @($windows | Where-Object { $_.name -eq $Name })) {
        $from = [datetime]::ParseExact($window.start, $timeFormat, [cultureinfo]::InvariantCulture)
        $to = [datetime]::ParseExact($window.end, $timeFormat, [cultureinfo]::InvariantCulture)
        if (-not $logs.Contains($window.log)) { continue }
        $logs[$window.log] | Where-Object { $_.When -ge $from -and $_.When -le $to }
    }
}

function Get-PhaseOfFreeze([string]$LogName, $Line) {
    # A freeze line is written when the freeze is over, so the freeze ran from (When - ms) to When: the phase is the first window it overlaps.
    $freezeStart = $Line.When.AddMilliseconds(-$Line.Milliseconds)
    foreach ($window in @($windows | Where-Object { $_.log -eq $LogName })) {
        $from = [datetime]::ParseExact($window.start, $timeFormat, [cultureinfo]::InvariantCulture)
        $to = [datetime]::ParseExact($window.end, $timeFormat, [cultureinfo]::InvariantCulture)
        if ($freezeStart -le $to -and $Line.When -ge $from) { return $window.name }
    }
    '-'
}

$scriptData = $null
if ($TimingsPath) { $scriptData = Get-Content -LiteralPath $TimingsPath -Raw | ConvertFrom-Json }

# 1. Timings per phase, kind and action.
$rows = [System.Collections.Generic.List[object]]::new()
foreach ($name in @($windows.name | Select-Object -Unique)) {
    $budget = @($windows | Where-Object { $_.name -eq $name })[0].budgetP95Ms
    $phaseLines = @(Get-PhaseLine -Name $name | Where-Object { $_.Kind -in $timedKinds })
    foreach ($group in @($phaseLines | Group-Object Kind, What | Sort-Object Name)) {
        $first = $group.Group[0]
        $rows.Add((Get-StatRow -Phase $name -Kind $first.Kind -What $first.What -Value @($group.Group.Milliseconds) -Budget $budget))
    }
    $screenLines = @($phaseLines | Where-Object { $_.Kind -in @('input', 'roll') })
    if ($screenLines.Count -gt 0) {
        $rows.Add((Get-StatRow -Phase $name -Kind 'input+roll' -What '(all of the phase)' -Value @($screenLines.Milliseconds) -Budget $budget))
    }
}
if ($scriptData) {
    foreach ($group in @($scriptData.timings | Group-Object { "$($_.phase)|$($_.what)" })) {
        $first = $group.Group[0]
        $rows.Add((Get-StatRow -Phase $first.phase -Kind 'script' -What $first.what -Value @($group.Group.milliseconds) -Budget $first.budgetMs))
    }
}
Write-Output '== Timings (ms): per phase, kind and action =='
if ($rows.Count -gt 0) { Write-Output (Format-Table220 $rows.ToArray()) } else { Write-Output 'no timed lines' }

# 2. Freezes over the limit (the app writes a freeze line when the UI thread is late by more than 100 ms).
Write-Output ''
Write-Output "== Freezes over $FreezeMilliseconds ms =="
$freezes = [System.Collections.Generic.List[object]]::new()
foreach ($logName in $logs.Keys) {
    foreach ($line in @($logs[$logName] | Where-Object { $_.Kind -eq 'freeze' -and $_.Milliseconds -gt $FreezeMilliseconds })) {
        $freezes.Add([pscustomobject][ordered]@{
            Log = $logName
            When = $line.When.ToString('HH:mm:ss.fff')
            'ms' = [math]::Round($line.Milliseconds, 1)
            Phase = (Get-PhaseOfFreeze -LogName $logName -Line $line)
            What = $line.What
        })
    }
}
if ($freezes.Count -gt 0) { Write-Output (Format-Table220 $freezes.ToArray()) } else { Write-Output 'none' }
Write-Output "freeze count: $($freezes.Count)"
$perPhase = foreach ($name in @(@($windows.name | Select-Object -Unique) + '-')) {
    $inPhase = @($freezes | Where-Object { $_.Phase -eq $name })
    [pscustomobject][ordered]@{
        Phase = $name
        Freezes = $inPhase.Count
        'max ms' = $(if ($inPhase.Count -gt 0) { ($inPhase | Measure-Object 'ms' -Maximum).Maximum } else { 0 })
        Verdict = $(if ($inPhase.Count -eq 0) { 'pass' } else { 'MISS' })
    }
}
Write-Output (Format-Table220 @($perPhase))
Write-Output "('-' = outside the measured windows: the keys that prepare a step, the start and the close.)"

# 3. First window (cold starts).
Write-Output ''
Write-Output "== First window (budget $FirstWindowBudgetMilliseconds ms) =="
$starts = [System.Collections.Generic.List[object]]::new()
foreach ($logName in $logs.Keys) {
    $marks = @($logs[$logName] | Where-Object { $_.Kind -eq 'startup' })
    $window = @($marks | Where-Object { $_.What -eq 'first window shown' }) | Select-Object -First 1
    if (-not $window) { continue }
    $starting = @($marks | Where-Object { $_.What -eq 'app starting' }) | Select-Object -First 1
    $count = @($marks | Where-Object { $_.What -eq 'song count ready' }) | Select-Object -First 1
    $starts.Add([pscustomobject][ordered]@{
        Log = $logName
        'app starting ms' = $(if ($starting) { [math]::Round($starting.Milliseconds, 1) } else { $null })
        'first window ms' = [math]::Round($window.Milliseconds, 1)
        'song count ready ms' = $(if ($count) { [math]::Round($count.Milliseconds, 1) } else { $null })
        'working set MB' = $window.WorkingSetMb
        Verdict = (Get-Verdict -Value $window.Milliseconds -Budget $FirstWindowBudgetMilliseconds)
    })
}
if ($starts.Count -gt 0) { Write-Output (Format-Table220 $starts.ToArray()) } else { Write-Output 'no startup marks' }
$cold = @($starts | Where-Object { $_.Log -match $ColdLogPattern } | ForEach-Object { $_.'first window ms' })
if ($cold.Count -gt 0) {
    $coldP95 = Get-Percentile -Value $cold -Percent 95
    Write-Output ("cold starts: n={0}  p50={1} ms  p95={2} ms  max={3} ms  {4}" -f $cold.Count, (Get-Percentile -Value $cold -Percent 50), $coldP95, ($cold | Measure-Object -Maximum).Maximum, (Get-Verdict -Value $coldP95 -Budget $FirstWindowBudgetMilliseconds))
}

# 4. Memory: peak, and the mark after each 10 songs opened.
Write-Output ''
Write-Output "== Memory (budget $MemoryBudgetMegabytes MB; after-last within $MemoryGrowthPercent % of after-first-$SongsPerMemoryMark) =="
foreach ($logName in $logs.Keys) {
    $withMemory = @($logs[$logName] | Where-Object { $null -ne $_.WorkingSetMb })
    if ($withMemory.Count -eq 0) { continue }
    $peakSet = ($withMemory | Measure-Object WorkingSetMb -Maximum).Maximum
    $peakHeap = ($withMemory | Measure-Object HeapMb -Maximum).Maximum
    Write-Output ("{0}: peak working set {1} MB {2}, peak managed heap {3} MB, {4} memory lines" -f $logName, $peakSet, (Get-Verdict -Value $peakSet -Budget $MemoryBudgetMegabytes), $peakHeap, $withMemory.Count)
    $opened = @($withMemory | Where-Object { $_.Kind -eq 'memory' -and $_.What.StartsWith($openedPrefix, [StringComparison]::Ordinal) })
    if ($opened.Count -lt $SongsPerMemoryMark) { continue }
    $marks = [System.Collections.Generic.List[object]]::new()
    for ($count = $SongsPerMemoryMark; $count -le $opened.Count; $count += $SongsPerMemoryMark) {
        $mark = $opened[$count - 1]
        $marks.Add([pscustomobject][ordered]@{ 'Songs opened' = $count; 'working set MB' = $mark.WorkingSetMb; 'managed heap MB' = $mark.HeapMb })
    }
    Write-Output (Format-Table220 $marks.ToArray())
    $firstSet = $marks[0].'working set MB'
    $lastSet = $marks[$marks.Count - 1].'working set MB'
    $growth = [math]::Round(($lastSet - $firstSet) / $firstSet * 100, 1)
    Write-Output ("working set growth from {0} to {1} songs: {2} % {3}" -f $marks[0].'Songs opened', $marks[$marks.Count - 1].'Songs opened', $growth, (Get-Verdict -Value $growth -Budget $MemoryGrowthPercent))
}

# 5. What the capture script checked itself (edits applied, skipped parts).
if ($scriptData -and @($scriptData.notes).Count -gt 0) {
    Write-Output ''
    Write-Output '== Script notes =='
    foreach ($note in @($scriptData.notes)) { Write-Output $note }
}

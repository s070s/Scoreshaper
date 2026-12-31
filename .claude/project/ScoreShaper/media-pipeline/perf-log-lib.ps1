#Requires -Version 7
# Reads the app's perf.log (SCORESHAPER_PERF=1; written by PerfLog.cs in the app repo). Dot-source this file.
# A line is: "<yyyy-MM-dd HH:mm:ss.fff>  <kind>  <ms> ms  <what>[  working set N MB, managed heap M MB]".
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$script:PerfLineTimeFormat = 'yyyy-MM-dd HH:mm:ss.fff'
$script:PerfLinePattern = '^(?<when>\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3})\s+(?<kind>\S+)\s+(?<ms>[\d.]+) ms\s\s(?<what>.*?)(?:\s\sworking set (?<set>\d+) MB, managed heap (?<heap>\d+) MB)?$'

function Get-PerfLogPath {
    [CmdletBinding()]
    param()
    Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/logs/perf.log'
}

function ConvertFrom-PerfLine {
    # One perf.log line as an object (When, Kind, Milliseconds, What, WorkingSetMb, HeapMb; the two memory values are $null
    # on a line without memory); $null for a line that is not a perf line.
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyString()][string]$Line)
    $match = [regex]::Match($Line, $script:PerfLinePattern)
    if (-not $match.Success) { return $null }
    $culture = [cultureinfo]::InvariantCulture
    $workingSet = $null
    $heap = $null
    if ($match.Groups['set'].Success) {
        $workingSet = [double]$match.Groups['set'].Value
        $heap = [double]$match.Groups['heap'].Value
    }
    [pscustomobject]@{
        When = [datetime]::ParseExact($match.Groups['when'].Value, $script:PerfLineTimeFormat, $culture)
        Kind = $match.Groups['kind'].Value
        Milliseconds = [double]::Parse($match.Groups['ms'].Value, $culture)
        What = $match.Groups['what'].Value
        WorkingSetMb = $workingSet
        HeapMb = $heap
    }
}

function Read-PerfLog {
    # All lines of a perf.log, also while the app still has it open (the app appends one line at a time and does not hold it).
    [CmdletBinding()]
    [OutputType([object[]])]
    param([Parameter(Mandatory)][string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return @() }
    $stream = [System.IO.FileStream]::new($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        $reader = [System.IO.StreamReader]::new($stream)
        $lines = [System.Collections.Generic.List[object]]::new()
        while ($null -ne ($text = $reader.ReadLine())) {
            $parsed = ConvertFrom-PerfLine -Line $text
            if ($parsed) { $lines.Add($parsed) }
        }
        return $lines.ToArray()
    } finally {
        $stream.Dispose()
    }
}

function Get-Percentile {
    # Nearest-rank percentile (the smallest value that at least Percent % of the values are at or below).
    [CmdletBinding()]
    param([Parameter(Mandatory)][double[]]$Value, [Parameter(Mandatory)][double]$Percent)
    if ($Value.Count -eq 0) { return $null }
    $sorted = @($Value | Sort-Object)
    $rank = [math]::Max(1, [int][math]::Ceiling($Percent / 100 * $sorted.Count))
    $sorted[$rank - 1]
}

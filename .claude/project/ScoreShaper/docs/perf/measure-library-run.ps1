#Requires -Version 7
# SS-PERF library run: the command line tool over the owner's song library with each "Library check" preset
# (MAINTAINING.md), one preset at a time. Records wall time, songs per second, peak memory and the Done/Failed line.
# Build first: dotnet build src/GuitarProWizard.Cli -c Release (app repo). Run through heavy.mjs on a quiet PC:
#   node ~/.claude/scripts/heavy.mjs --pwsh -- pwsh -NoProfile -NonInteractive -File measure-library-run.ps1 -OutputFolder <temp folder>
[CmdletBinding()]
param(
    [string]$CliPath = 'C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper\src\GuitarProWizard.Cli\bin\Release\net10.0\ScoreShaper.Cli.exe',
    [string]$Library = 'C:\Users\GS\Desktop\Metal',
    [Parameter(Mandatory)][string]$OutputFolder,
    [string[]]$Preset = @(
        'Practice parts of about 16 bars, repeats left out',
        'Whole songs as MIDI files',
        'Whole songs as Guitar Pro files',
        'Songs moved to C/Am',
        'Songs retuned to Drop D',
        'Whole songs, one file per instrument')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

# How often the peak memory of the running tool is read.
$sampleMilliseconds = 250
$bytesPerMegabyte = 1MB

function Measure-PresetRun {
    [CmdletBinding()]
    param([string]$Name, [int]$Number, [string]$SongFolder, [int]$SongCount)
    $runFolder = Join-Path $OutputFolder "run-$Number"
    $logPath = Join-Path $OutputFolder "run-$Number.log"
    New-Item -ItemType Directory -Path $runFolder -Force | Out-Null
    # Start-Process joins an array without quotes, so the preset names (with spaces) are quoted here.
    $arguments = "--input `"$SongFolder`" --output `"$runFolder`" --preset `"$Name`""
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath $CliPath -ArgumentList $arguments -NoNewWindow -PassThru -RedirectStandardOutput $logPath -RedirectStandardError "$logPath.err"
    $peakBytes = 0
    while (-not $process.HasExited) {
        $process.Refresh()
        try { $peakBytes = [Math]::Max($peakBytes, $process.PeakWorkingSet64) } catch { Write-Verbose 'process ended while sampling' }
        Start-Sleep -Milliseconds $sampleMilliseconds
    }
    $clock.Stop()
    $summary = @(Get-Content $logPath | Where-Object { $_ -match '^Done \d+' }) | Select-Object -Last 1
    # Exit 0 = all done, 1 = some songs failed; anything else means the run itself did not happen.
    if ($process.ExitCode -gt 1) { throw "The run for '$Name' stopped with exit code $($process.ExitCode); see $logPath." }
    [pscustomobject]@{
        Preset        = $Name
        Seconds       = [Math]::Round($clock.Elapsed.TotalSeconds, 1)
        SongsPerSecond = [Math]::Round($SongCount / $clock.Elapsed.TotalSeconds, 1)
        PeakMegabytes = [Math]::Round($peakBytes / $bytesPerMegabyte)
        ExitCode      = $process.ExitCode
        Summary       = $summary
    }
}

if (-not (Test-Path -LiteralPath $CliPath)) { throw "Build the command line tool first: $CliPath not found." }
New-Item -ItemType Directory -Path $OutputFolder -Force | Out-Null
$librarySongCount = @(Get-ChildItem -LiteralPath $Library -File).Count
$results = for ($index = 0; $index -lt $Preset.Count; $index++) {
    Measure-PresetRun -Name $Preset[$index] -Number ($index + 1) -SongFolder $Library -SongCount $librarySongCount
}
$results | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $OutputFolder 'library-run.json')
$results | Format-Table -AutoSize | Out-String -Width 220 | Write-Output

#Requires -Version 7
# Renders the MIDI the app played (SS-REL-260-SOUND-PROBE: the sound probe in tests/GuitarProWizard.Tests/Playback/SoundProbe.cs writes
# <temp>/claude/ss-sound-probe/<name>.mid and <name>.notes.json) with FluidSynth to a WAV and reads the levels from it: the length of the WAV,
# the peak level (dBFS), each stretch of sound (start, end, peak) and each silence of at least -MinSilenceMs (where a Stop was).
# When the notes.json beside the MIDI has as many notes as the WAV has stretches of sound, each stretch is compared with its note (start and end
# in milliseconds, and whether both are within -ToleranceMs). The app's MIDI messages are the proof; this render is only for levels
# (it uses the app's own sound bank, gm.dls, unless -SoundBank is given; a sound bank has a release after a note-off, so an end is later than the note-off).
# Run it alone through heavy.mjs: node ~/.claude/scripts/heavy.mjs --pwsh -- <this script> -Midi <file>. Prints the result as JSON and writes it beside the WAV.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Midi,
    [string]$OutFolder = (Split-Path -Parent (Resolve-Path -LiteralPath $Midi)),
    [string]$FluidSynth = '',
    [string]$SoundBank = (Join-Path $env:SystemRoot 'System32/drivers/gm.dls'),
    [string]$Pipeline = $PSScriptRoot,
    [double]$SilenceDb = -60,
    [double]$MinSilenceMs = 100,
    [double]$WindowMs = 5,
    [double]$ToleranceMs = 10
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

if (-not $FluidSynth) {
    $found = Get-ChildItem -Path (Join-Path $env:TEMP 'claude/ss-media/tools/fluidsynth') -Filter fluidsynth.exe -Recurse -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $found) { throw 'FluidSynth is not in <temp>/claude/ss-media/tools/fluidsynth; pass -FluidSynth.' }
    $FluidSynth = $found.FullName
}
foreach ($required in $Midi, $FluidSynth, $SoundBank) {
    if (-not (Test-Path -LiteralPath $required)) { throw "Missing: $required" }
}

$name = [IO.Path]::GetFileNameWithoutExtension($Midi)
New-Item -ItemType Directory -Force -Path $OutFolder | Out-Null
$wav = Join-Path $OutFolder "$name.wav"
& pwsh -NoProfile -NonInteractive -File (Join-Path $Pipeline 'run-idle.ps1') $FluidSynth -ni -q -g 0.5 -r 48000 -F $wav $SoundBank $Midi | Out-Null
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $wav)) { throw "FluidSynth made no WAV from $Midi" }

Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Collections.Generic;

public static class WavLevels
{
    // Peak level per window (linear, 0 to 1) of a PCM 16-bit or float 32-bit WAV, all channels together; also its sample rate.
    public static double[] WindowPeaks(string path, double windowMs, out int sampleRate)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int position = 12, channels = 2, bits = 16, format = 1;
        sampleRate = 48000;
        int dataStart = -1, dataLength = 0;
        while (position + 8 <= bytes.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(bytes, position, 4);
            int size = BitConverter.ToInt32(bytes, position + 4);
            if (id == "fmt ")
            {
                format = BitConverter.ToInt16(bytes, position + 8);
                channels = BitConverter.ToInt16(bytes, position + 10);
                sampleRate = BitConverter.ToInt32(bytes, position + 12);
                bits = BitConverter.ToInt16(bytes, position + 22);
            }
            else if (id == "data")
            {
                dataStart = position + 8;
                dataLength = Math.Min(size < 0 ? int.MaxValue : size, bytes.Length - dataStart);
                break;
            }
            position += 8 + size + (size & 1);
        }
        if (dataStart < 0) throw new InvalidDataException("No data chunk in the WAV.");
        int bytesPerSample = bits / 8;
        int frames = dataLength / (bytesPerSample * channels);
        int framesPerWindow = Math.Max(1, (int)Math.Round(sampleRate * windowMs / 1000.0));
        var peaks = new double[(frames + framesPerWindow - 1) / framesPerWindow];
        for (int frame = 0; frame < frames; frame++)
        {
            double peak = 0;
            for (int channel = 0; channel < channels; channel++)
            {
                int at = dataStart + ((frame * channels) + channel) * bytesPerSample;
                double value = format == 3 ? Math.Abs(BitConverter.ToSingle(bytes, at)) : Math.Abs(BitConverter.ToInt16(bytes, at) / 32768.0);
                if (value > peak) peak = value;
            }
            int window = frame / framesPerWindow;
            if (peak > peaks[window]) peaks[window] = peak;
        }
        return peaks;
    }
}
'@

$sampleRate = 0
$peaks = [WavLevels]::WindowPeaks($wav, $WindowMs, [ref]$sampleRate)
$threshold = [math]::Pow(10, $SilenceDb / 20)
$toDb = { param($linear) if ($linear -le 0) { -200.0 } else { [math]::Round(20 * [math]::Log10($linear), 2) } }
$durationMs = [math]::Round($peaks.Count * $WindowMs, 1)

# Stretches of sound: runs of windows above the threshold; a gap shorter than -MinSilenceMs joins two runs.
$spans = [System.Collections.Generic.List[object]]::new()
$silences = [System.Collections.Generic.List[object]]::new()
$runStart = -1
$lastLoud = -1
$runPeak = 0.0
for ($window = 0; $window -lt $peaks.Count; $window++) {
    if ($peaks[$window] -ge $threshold) {
        $gapMs = ($window - $lastLoud - 1) * $WindowMs
        if ($runStart -ge 0 -and $gapMs -ge $MinSilenceMs) {
            $spans.Add([pscustomobject]@{ StartMs = $runStart * $WindowMs; EndMs = ($lastLoud + 1) * $WindowMs; PeakDb = (& $toDb $runPeak) })
            $runStart = -1
            $runPeak = 0.0
        }
        if ($runStart -lt 0) { $runStart = $window }
        $lastLoud = $window
        $runPeak = [math]::Max($runPeak, $peaks[$window])
    }
}
if ($runStart -ge 0) {
    $spans.Add([pscustomobject]@{ StartMs = $runStart * $WindowMs; EndMs = ($lastLoud + 1) * $WindowMs; PeakDb = (& $toDb $runPeak) })
}
for ($index = 0; $index -lt $spans.Count; $index++) {
    $from = $spans[$index].EndMs
    $to = if ($index + 1 -lt $spans.Count) { $spans[$index + 1].StartMs } else { $durationMs }
    if ($to - $from -ge $MinSilenceMs) { $silences.Add([pscustomobject]@{ StartMs = $from; EndMs = $to; LengthMs = $to - $from }) }
}

# Each stretch against the note the app sent (same order), when the numbers of both match.
$comparison = @()
$notesPath = Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $Midi)) "$name.notes.json"
if (Test-Path -LiteralPath $notesPath) {
    $notes = @(Get-Content -LiteralPath $notesPath -Raw | ConvertFrom-Json)
    if ($notes.Count -eq $spans.Count) {
        for ($index = 0; $index -lt $notes.Count; $index++) {
            $noteEnd = $notes[$index].StartMilliseconds + $notes[$index].LengthMilliseconds
            $startDiff = [math]::Round($spans[$index].StartMs - $notes[$index].StartMilliseconds, 1)
            $endDiff = [math]::Round($spans[$index].EndMs - $noteEnd, 1)
            $comparison += [pscustomobject]@{
                Key = $notes[$index].Key; Velocity = $notes[$index].Velocity
                NoteStartMs = $notes[$index].StartMilliseconds; NoteLengthMs = $notes[$index].LengthMilliseconds
                SoundStartDiffMs = $startDiff; SoundEndDiffMs = $endDiff
                StartWithinTolerance = [math]::Abs($startDiff) -le $ToleranceMs
                EndWithinTolerance = [math]::Abs($endDiff) -le $ToleranceMs
            }
        }
    }
}

$result = [pscustomobject]@{
    Midi = $Midi; Wav = $wav; SoundBank = $SoundBank; FluidSynth = $FluidSynth
    DurationMs = $durationMs; PeakDb = (& $toDb ($peaks | Measure-Object -Maximum).Maximum)
    SilenceThresholdDb = $SilenceDb; Sounds = $spans; Silences = $silences; AgainstNotes = $comparison
}
$json = $result | ConvertTo-Json -Depth 5
Set-Content -LiteralPath (Join-Path $OutFolder "$name.levels.json") -Value $json -Encoding utf8
$json

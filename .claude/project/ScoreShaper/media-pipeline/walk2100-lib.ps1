#Requires -Version 7
# Helpers of the 2.10.0 release walks (capture-2100-addon.ps1, capture-2100-features.ps1): the app installed as a buyer installs it (the release zip extracted,
# the Audio Add-on zip extracted beside ScoreShaper.exe, each zip and each add-on file checked against its SHA-256), the app's libraries loaded from a build
# folder (the released exe is a single file, so the menu list comes from the build folder of the same commit), and the header of a WAV file read from disk.
# Dot-source after walk290-lib.ps1 (its Add-Result, Save-WalkFrame and the rest are used as they are).
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

function Initialize-Walk2100 {
    # The walk's name (the prefix of every picture), its picture folder and the app's libraries (AlphaTab, GuitarProWizard.Core) from a build folder.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Tag, [Parameter(Mandatory)][string]$Frames, [Parameter(Mandatory)][string]$LibraryFolder)
    $script:WalkTag = $Tag
    $script:WalkFrames = $Frames
    New-Item -ItemType Directory -Force -Path $Frames | Out-Null
    Get-ChildItem -LiteralPath $Frames -Filter "$Tag-*" -ErrorAction Ignore | Remove-Item -Force
    Add-Type -Path (Join-Path $LibraryFolder 'AlphaTab.dll')
    Add-Type -Path (Join-Path $LibraryFolder 'GuitarProWizard.Core.dll')
}

function Test-ZipHash {
    # A zip against the SHA-256 in its .sha256.txt beside it ("<hash>  <name>"): one RESULT line.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Zip, [Parameter(Mandatory)][string]$Step)
    $listed = ((Get-Content -LiteralPath "$Zip.sha256.txt" -Raw).Trim() -split '\s+')[0]
    $actual = (Get-FileHash -LiteralPath $Zip -Algorithm SHA256).Hash
    Add-Result -Step $Step -Passed ($listed -eq $actual) -Detail "$(Split-Path $Zip -Leaf): $actual; listed $listed"
}

function Install-Walk2100App {
    # Installs as the guide says: the release zip extracted into an empty folder, then (with -AddonZip) the add-on zip extracted into the folder that holds
    # ScoreShaper.exe, so "Audio Add-on" sits right beside it. Checks both zips' SHA-256 and every add-on file against files.sha256. The exe's path is left in $script:InstalledExe (the RESULT lines are the output).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ReleaseZip, [string]$AddonZip, [Parameter(Mandatory)][string]$Target)
    Remove-Item -LiteralPath $Target -Recurse -Force -ErrorAction Ignore
    New-Item -ItemType Directory -Force -Path $Target | Out-Null
    Test-ZipHash -Zip $ReleaseZip -Step 'release zip matches its SHA-256 file'
    Expand-Archive -LiteralPath $ReleaseZip -DestinationPath $Target
    $exe = Get-ChildItem -LiteralPath $Target -Recurse -Filter 'ScoreShaper.exe' | Select-Object -First 1
    if (-not $exe) { throw "The release zip $ReleaseZip has no ScoreShaper.exe." }
    $script:InstalledExe = $exe.FullName
    if (-not $AddonZip) { return }

    Test-ZipHash -Zip $AddonZip -Step 'add-on zip matches its SHA-256 file'
    Expand-Archive -LiteralPath $AddonZip -DestinationPath $exe.DirectoryName
    $addonFolder = Join-Path $exe.DirectoryName 'Audio Add-on'
    $listPath = Join-Path $addonFolder 'files.sha256'
    if (-not (Test-Path -LiteralPath $listPath)) {
        Add-Result -Step 'clean unzip: "Audio Add-on" sits beside ScoreShaper.exe with its files.sha256' -Passed $false -Detail "no $listPath"
        return
    }
    Add-Result -Step 'clean unzip: "Audio Add-on" sits beside ScoreShaper.exe with its files.sha256' -Passed $true -Detail $addonFolder
    # files.sha256: two header lines, then "<sha256>  <relative path>" for every file but the list itself.
    $lines = @(Get-Content -LiteralPath $listPath | Where-Object { $_ -match '^[0-9a-f]{64}  ' })
    $header = @(Get-Content -LiteralPath $listPath | Where-Object { $_ -match '^(addon|contract)-version:' }) -join '; '
    $bad = @(foreach ($line in $lines) {
            $hash, $relative = $line -split '  ', 2
            $file = Join-Path $addonFolder $relative
            if (-not (Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash) { $relative }
        })
    $onDisk = @(Get-ChildItem -LiteralPath $addonFolder -Recurse -File | Where-Object Name -NE 'files.sha256').Count
    Add-Result -Step 'every add-on file matches files.sha256 and nothing else is in the folder' -Passed ($bad.Count -eq 0 -and $onDisk -eq $lines.Count) -Detail "$($lines.Count) listed, $onDisk on disk, mismatched: $($bad -join ', '); $header"
    return
}

function Get-WaveInfo {
    # The header of a WAV file read from disk (RIFF): format (1 PCM, 3 float), channels, sample rate, bits, the length in seconds from the data chunk, and the
    # loudest sample (0 to 1, every 8th frame) so a silent file shows. $null when the file is not a RIFF WAVE file.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    $bytes = [IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -lt 44 -or [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -ne 'RIFF' -or [Text.Encoding]::ASCII.GetString($bytes, 8, 4) -ne 'WAVE') { return $null }
    $info = [ordered]@{ Format = 0; Channels = 0; SampleRate = 0; Bits = 0; Seconds = 0.0; Peak = 0.0; RiffSizeOk = ([BitConverter]::ToUInt32($bytes, 4) + 8 -eq $bytes.Length) }
    $position = 12
    while ($position + 8 -le $bytes.Length) {
        $chunk = [Text.Encoding]::ASCII.GetString($bytes, $position, 4)
        $size = [int][BitConverter]::ToUInt32($bytes, $position + 4)
        $body = $position + 8
        if ($chunk -eq 'fmt ') {
            $info.Format = [BitConverter]::ToUInt16($bytes, $body)
            $info.Channels = [BitConverter]::ToUInt16($bytes, $body + 2)
            $info.SampleRate = [int][BitConverter]::ToUInt32($bytes, $body + 4)
            $info.Bits = [BitConverter]::ToUInt16($bytes, $body + 14)
            # WAVE_FORMAT_EXTENSIBLE: the real format is the first two bytes of the sub-format.
            if ($info.Format -eq 0xFFFE) { $info.Format = [BitConverter]::ToUInt16($bytes, $body + 24) }
        } elseif ($chunk -eq 'data' -and $info.SampleRate -gt 0) {
            $frameBytes = $info.Channels * $info.Bits / 8
            $size = [Math]::Min($size, $bytes.Length - $body)
            $info.Seconds = [Math]::Round(($size / $frameBytes) / $info.SampleRate, 3)
            $peak = 0.0
            for ($offset = $body; $offset + $frameBytes -le $body + $size; $offset += 8 * $frameBytes) {
                $value = if ($info.Format -eq 3) { [Math]::Abs([BitConverter]::ToSingle($bytes, $offset)) }
                elseif ($info.Bits -eq 16) { [Math]::Abs([BitConverter]::ToInt16($bytes, $offset) / 32768.0) }
                else { 0.0 }
                if ($value -gt $peak) { $peak = $value }
            }
            $info.Peak = [Math]::Round($peak, 4)
        }
        $position = $body + $size + ($size % 2)
    }
    return [pscustomobject]$info
}

function Get-WaveText {
    # One line about a WAV file for a RESULT detail.
    param([Parameter(Mandatory)]$Info)
    return ('{0} Hz, {1} ch, {2} bit {3}, {4} s, peak {5}, RIFF size ok {6}' -f $Info.SampleRate, $Info.Channels, $Info.Bits, $(if ($Info.Format -eq 3) { 'float' } else { 'PCM' }), $Info.Seconds, $Info.Peak, $Info.RiffSizeOk)
}

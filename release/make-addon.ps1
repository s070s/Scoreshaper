# Builds the ScoreShaper Audio Add-on and packs the zip that is uploaded to the stores (butler channel windows-audio-addon).
# Run from the repository folder:  pwsh release/make-addon.ps1
# Output: release/out/ScoreShaper-Audio-Addon-<version>-win-x64.zip and its SHA-256 checksum.
# The zip holds one folder, "Audio Add-on", that the buyer unzips next to ScoreShaper.exe. The app (AddonLocator) checks every
# file of the folder against files.sha256 before it loads the add-on; the list is not listed in itself.
# The add-on is published framework-dependent: the self-contained ScoreShaper.exe that loads it already carries .NET.
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
# Only one property group holds the version; the others give empty values.
$version = ([xml](Get-Content "$repository\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
# The contract version the app expects (AudioContract.Version); the add-on must be built for the same one.
$contractVersion = [regex]::Match((Get-Content "$repository\src\GuitarProWizard.Core\Audio\AudioContract.cs" -Raw), 'const int Version = (\d+);').Groups[1].Value
if (-not $contractVersion) { throw 'AudioContract.Version was not found; nothing was packed.' }

# The accuracy gate (generated music only): the whole add-on job runs on the rendered test set (tests/audio-set) and every
# precision, recall, cross-check number and tempo verdict is compared with tests/GuitarProWizard.AudioAccuracy/baseline.json.
# A drop of more than 2 points, or a changed tempo verdict, stops the build here: nothing is published or packed.
$temporaryFolder = Join-Path $env:TEMP 'claude'
$casesFolder = Join-Path $temporaryFolder 'ss-audio-set'
$scoresFolder = Join-Path $temporaryFolder 'ss-audio-scores'
$caseNames = 'mono-clean', 'mono-distorted', 'fast-run', 'bends-slides', 'bass-line', 'sung-lead', 'drums', 'two-note', 'chords-clean', 'chords-distorted', 'piano'
$renderedCases = $caseNames | Where-Object { Test-Path (Join-Path $casesFolder "$_\mix.wav") }
# The set is marked with the two scripts that made it, so a changed case is rendered again.
$setMark = Join-Path $casesFolder 'set.sha256'
$setScripts = "$repository\tests\audio-set\make-test-set.mjs", "$repository\tests\audio-set\render-test-set.mjs"
$setHashes = (Get-FileHash $setScripts -Algorithm SHA256).Hash -join ' '
$isSetCurrent = (Test-Path $setMark) -and (Get-Content $setMark -Raw).Trim() -eq $setHashes
if ($renderedCases.Count -ne $caseNames.Count -or -not $isSetCurrent) {
    # Render the set. FluidSynth and the sound bank are downloaded into the temp folder only, never shipped, and deleted after use.
    $toolsFolder = Join-Path $temporaryFolder 'ss-audio-tools'
    $fluidSynthZipUrl = 'https://github.com/FluidSynth/fluidsynth/releases/download/v2.6.3/fluidsynth-v2.6.3-win10-x64-cpp11.zip'
    $soundBankUrl = 'https://github.com/mrbumpy409/GeneralUser-GS/raw/main/GeneralUser-GS.sf2'
    $fluidSynthFolder = Join-Path $toolsFolder 'fluidsynth'
    $soundBank = Join-Path $toolsFolder 'GeneralUser-GS.sf2'
    # SHA-256 of the two files as downloaded on 2026-12-07 (the first run of this render path); pinned here so a changed or
    # replaced download (the sound bank URL follows the main branch) stops the build instead of changing the test set.
    $fluidSynthZipHash = '5522023a247de0e7d27c7678733d5abe7a591ef3b5fa400a520b8b50e0ae3791'
    $soundBankHash = '9575028c7a1f589f5770fccc8cff2734566af40cd26ed836944e9a5152688cfe'
    New-Item -ItemType Directory -Force $fluidSynthFolder | Out-Null
    try {
        $fluidSynthZip = Join-Path $toolsFolder 'fluidsynth.zip'
        Invoke-WebRequest $fluidSynthZipUrl -OutFile $fluidSynthZip
        Invoke-WebRequest $soundBankUrl -OutFile $soundBank
        foreach ($download in @(@($fluidSynthZip, $fluidSynthZipHash), @($soundBank, $soundBankHash))) {
            $actualHash = (Get-FileHash $download[0] -Algorithm SHA256).Hash
            if ($actualHash -ne $download[1]) { throw "The download $([IO.Path]::GetFileName($download[0])) has SHA-256 $actualHash, not the pinned $($download[1])." }
        }
        Expand-Archive $fluidSynthZip -DestinationPath $fluidSynthFolder -Force
        $fluidSynth = Get-ChildItem $fluidSynthFolder -Filter fluidsynth.exe -Recurse | Select-Object -First 1
        if (-not $fluidSynth) { throw 'The FluidSynth download has no fluidsynth.exe.' }
        # Gone before the files change, so a render that is cut off is made again.
        if (Test-Path $setMark) { Remove-Item $setMark -Force }
        node "$repository\tests\audio-set\make-test-set.mjs" $casesFolder
        if ($LASTEXITCODE -ne 0) { throw 'Writing the test set failed.' }
        node "$repository\tests\audio-set\render-test-set.mjs" $casesFolder $fluidSynth.FullName $soundBank
        if ($LASTEXITCODE -ne 0) { throw 'Rendering the test set failed.' }
        Set-Content $setMark $setHashes
    }
    finally {
        Remove-Item $toolsFolder -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$accuracyProject = "$repository\tests\GuitarProWizard.AudioAccuracy"
dotnet build $accuracyProject -c Release -p:RestoreLockedMode=true
if ($LASTEXITCODE -ne 0) { throw 'Building the accuracy runner failed; nothing was packed.' }
& "$accuracyProject\bin\Release\net10.0-windows\GuitarProWizard.AudioAccuracy.exe" $casesFolder $scoresFolder gate
if ($LASTEXITCODE -ne 0) { throw 'The accuracy gate failed; nothing was packed.' }

# The size budget of the zip in MB, and the size the texts name (one constant, AudioAddonScreen.AddonSizeText, "about 15 MB").
$warnMegabytes = 40
$failMegabytes = 150
$textMegabytes = [int][regex]::Match((Get-Content "$repository\src\GuitarProWizard.Core\Audio\AudioAddonScreen.cs" -Raw), 'AddonSizeText = "about (\d+) MB"').Groups[1].Value
if (-not $textMegabytes) { throw 'AudioAddonScreen.AddonSizeText was not found; nothing was packed.' }

$outFolder = Join-Path $PSScriptRoot 'out'
$name ="ScoreShaper-Audio-Addon-$version-win-x64"
$stagingFolder = Join-Path $outFolder $name
$addonFolder = Join-Path $stagingFolder 'Audio Add-on'
$publishFolder = Join-Path $stagingFolder 'publish'
# A fresh staging folder, so no file from an older build slips in.
if (Test-Path $stagingFolder) { Remove-Item $stagingFolder -Recurse -Force }
New-Item -ItemType Directory -Force $addonFolder | Out-Null

# Locked restore, as the main release. Not self-contained: the app's own .NET runs the add-on.
dotnet publish "$repository\src\GuitarProWizard.AudioAddon" -c Release -r win-x64 --self-contained false -p:RestoreLockedMode=true -o $publishFolder
if ($LASTEXITCODE -ne 0) { throw 'Publishing the add-on failed.' }

# The publish also copies everything Core needs (alphaTab, SkiaSharp with its 12 MB native file, DryWetMIDI, Core itself).
# Those stay out: the app already has them, and AddonLocator takes GuitarProWizard.Core from the app so the types match.
# Kept: the add-on, its deps file, NAudio with the one package NAudio.Core needs (System.Numerics.Tensors), and ONNX Runtime:
# its managed DLL and the win-x64 onnxruntime.dll only (not the GPU provider parts, which the add-on never uses).
$keep = 'GuitarProWizard.AudioAddon.dll', 'GuitarProWizard.AudioAddon.deps.json', 'NAudio.Core.dll', 'NAudio.Wasapi.dll', 'System.Numerics.Tensors.dll',
    'Microsoft.ML.OnnxRuntime.dll', 'onnxruntime.dll'
foreach ($file in $keep) {
    $source = Join-Path $publishFolder $file
    if (-not (Test-Path $source)) { throw "The publish has no $file; nothing was packed." }
    Copy-Item $source $addonFolder
}
# The two ONNX models (release/model-sources.md): the add-on checks each against its pinned SHA-256 before it uses it.
$modelsSource = Join-Path $publishFolder 'models'
if (-not (Test-Path $modelsSource)) { throw 'The publish has no models folder; nothing was packed.' }
Copy-Item $modelsSource $addonFolder -Recurse
# ONNX Runtime's own list of the open-source parts inside it, from its NuGet package (shipped beside the add-on's notices).
$onnxRuntimeVersion = ([xml](Get-Content "$repository\Directory.Packages.props")).Project.ItemGroup.PackageVersion |
    Where-Object { $_.Include -eq 'Microsoft.ML.OnnxRuntime' } | ForEach-Object { $_.Version }
$packagesFolder = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
$onnxRuntimeNotices = Join-Path $packagesFolder "microsoft.ml.onnxruntime\$onnxRuntimeVersion\ThirdPartyNotices.txt"
if (-not (Test-Path $onnxRuntimeNotices)) { throw "ONNX Runtime's ThirdPartyNotices.txt was not found at $onnxRuntimeNotices; nothing was packed." }
Copy-Item $onnxRuntimeNotices (Join-Path $addonFolder 'ONNX-Runtime-ThirdPartyNotices.txt')
Remove-Item $publishFolder -Recurse -Force

# The notices file (release/ADDON-NOTICES.txt) with the Apache-2.0 license and the NOTICE of Basic Pitch added word for word as Spotify's own files
# (release/model-sources.md); tests/GuitarProWizard.Tests/Audio/NoticesTests.cs checks that it names every part that ships.
$basicPitchLicense = (Get-Content "$PSScriptRoot\basic-pitch-LICENSE.txt" -Raw).TrimEnd()
$basicPitchNotice = (Get-Content "$PSScriptRoot\basic-pitch-NOTICE.txt" -Raw).TrimEnd()
$separator = '-' * 78
$noticesText = (Get-Content "$PSScriptRoot\ADDON-NOTICES.txt" -Raw).TrimEnd() + "`n`n$basicPitchLicense`n`n$separator`nNOTICE`n$separator`n$basicPitchNotice`n"
# CRLF like the other notices; the file is written without a byte order mark.
$utf8 = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText((Join-Path $addonFolder 'THIRD-PARTY-NOTICES.txt'), (($noticesText -replace "`r?`n", "`r`n")), $utf8)

# The file list AddonLocator reads: two header lines, then "<sha256>  <relative path with />" for every file but the list.
$lines = @("addon-version: $version", "contract-version: $contractVersion")
$lines += foreach ($file in Get-ChildItem $addonFolder -File -Recurse | Sort-Object FullName) {
    $relativePath = $file.FullName.Substring($addonFolder.Length + 1).Replace('\', '/')
    '{0}  {1}' -f (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $relativePath
}
[IO.File]::WriteAllText((Join-Path $addonFolder 'files.sha256'), (($lines -join "`r`n") + "`r`n"), $utf8)

# The zip is deterministic: entries in sorted order, a fixed time stamp and the same compression, so two builds of the same files give the same bytes.
$zip = Join-Path $outFolder "$name.zip"
# Packed under another name until the size checks have passed, so a refused zip cannot be uploaded by mistake.
$checkingZip = "$zip.checking"
if (Test-Path $zip) { Remove-Item $zip -Force }
if (Test-Path $checkingZip) { Remove-Item $checkingZip -Force }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$fixedTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
$archive = [IO.Compression.ZipFile]::Open($checkingZip, [IO.Compression.ZipArchiveMode]::Create)
try {
    [string[]]$entryNames = Get-ChildItem $addonFolder -File -Recurse | ForEach-Object { $_.FullName.Substring($addonFolder.Length + 1).Replace('\', '/') }
    [Array]::Sort($entryNames, [StringComparer]::Ordinal)
    foreach ($entryName in $entryNames) {
        $entry = $archive.CreateEntry("Audio Add-on/$entryName", [IO.Compression.CompressionLevel]::Optimal)
        $entry.LastWriteTime = $fixedTime
        $entryStream = $entry.Open()
        try {
            $bytes = [IO.File]::ReadAllBytes((Join-Path $addonFolder $entryName))
            $entryStream.Write($bytes, 0, $bytes.Length)
        }
        finally { $entryStream.Dispose() }
    }
}
finally { $archive.Dispose() }
# The size budget: a warning from 40 MB, a failure from 150 MB. The size in the texts (AudioAddonScreen.AddonSizeText) is this size rounded to 5 MB.
$sizeInMegabytes = (Get-Item $checkingZip).Length / 1MB
if ($sizeInMegabytes -ge $failMegabytes) { throw ('The add-on zip is {0:N1} MB; the limit is {1} MB.' -f $sizeInMegabytes, $failMegabytes) }
if ($sizeInMegabytes -ge $warnMegabytes) { Write-Warning ('The add-on zip is {0:N1} MB; the usual size is under {1} MB.' -f $sizeInMegabytes, $warnMegabytes) }
$roundedMegabytes = [int]([Math]::Round($sizeInMegabytes / 5, [MidpointRounding]::AwayFromZero) * 5)
if ($roundedMegabytes -ne $textMegabytes) { throw "The add-on zip is {0:N1} MB, about $roundedMegabytes MB, but AudioAddonScreen.AddonSizeText says about $textMegabytes MB; change the text (and the store texts) first." -f $sizeInMegabytes }
Move-Item $checkingZip $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
"$hash  $name.zip" | Set-Content "$zip.sha256.txt"
"Packed $zip ({0:N1} MB)" -f $sizeInMegabytes
"SHA-256: $hash"

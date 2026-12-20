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
if ($renderedCases.Count -ne $caseNames.Count) {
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
        node "$repository\tests\audio-set\make-test-set.mjs" $casesFolder
        if ($LASTEXITCODE -ne 0) { throw 'Writing the test set failed.' }
        node "$repository\tests\audio-set\render-test-set.mjs" $casesFolder $fluidSynth.FullName $soundBank
        if ($LASTEXITCODE -ne 0) { throw 'Rendering the test set failed.' }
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

$noticesText = @'
ScoreShaper Audio Add-on - third-party software notices

The Audio Add-on is separate from ScoreShaper.exe and is used under the ScoreShaper license agreement. It uses
the open-source work listed below, each under its own license, reproduced here. It works offline and sends nothing
anywhere.

==============================================================================
librosa (ported methods: pYIN pitch tracking and its YIN difference function, the constant-Q transform,
onset strength and the beat tracker)
Copyright (c) 2013--2023, librosa development team.
License: ISC. Source code: https://github.com/librosa/librosa
The add-on does not contain librosa; its code is a C# port of these methods, written from the librosa source.
==============================================================================
ISC License

Copyright (c) 2013--2023, librosa development team.

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

==============================================================================
NAudio 3.3.0 (NAudio.Wasapi and NAudio.Core: reads audio files)
Copyright (c) Mark Heath 2026
License: MIT. Source code: https://github.com/naudio/NAudio and https://www.nuget.org/packages/NAudio.Wasapi/3.3.0
The NAudio packages name their license (MIT) but contain no license file, so the standard MIT text follows.
==============================================================================
MIT License

Copyright (c) Mark Heath 2026

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

==============================================================================
System.Numerics.Tensors 9.0.0 (used by NAudio.Core)
Copyright (c) .NET Foundation and Contributors
License: MIT (the MIT text above). Source code: https://github.com/dotnet/runtime
==============================================================================

==============================================================================
ONNX Runtime 1.32.0 (Microsoft.ML.OnnxRuntime: runs the two models below on the CPU)
Copyright (c) Microsoft Corporation
License: MIT. Source code: https://github.com/microsoft/onnxruntime and https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.32.0
The list of the open-source parts inside ONNX Runtime, with their licenses, is in ONNX-Runtime-ThirdPartyNotices.txt in this folder.
==============================================================================
MIT License

Copyright (c) Microsoft Corporation

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

==============================================================================
Beat This! "small" model (models/beat_this_small0.onnx: finds the beats and downbeats)
Copyright (c) 2024 Institute of Computational Perception, JKU Linz, Austria
License: MIT. Source code and weights: https://github.com/CPJKU/beat_this
The file is the small0 model of Beat This!, converted from PyTorch to ONNX without other changes.
==============================================================================
MIT License

Copyright (c) 2024 Institute of Computational Perception, JKU Linz, Austria

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
'@
# Basic Pitch (models/basic_pitch_nmp.onnx, Spotify's file unchanged): its Apache-2.0 license and its NOTICE are shipped as the license asks;
# the two files are Spotify's own texts from the v0.4.0 tag (release/model-sources.md).
$basicPitchHeader = @'

==============================================================================
Basic Pitch (models/basic_pitch_nmp.onnx: finds the notes)
Copyright 2022 Spotify AB
License: Apache-2.0. Source code and model: https://github.com/spotify/basic-pitch
The file is Spotify's model file, unchanged. Its license text and its NOTICE follow.
==============================================================================
'@
$basicPitchLicense = (Get-Content "$PSScriptRoot\basic-pitch-LICENSE.txt" -Raw).TrimEnd()
$basicPitchNotice = (Get-Content "$PSScriptRoot\basic-pitch-NOTICE.txt" -Raw).TrimEnd()
$noticesText = "$noticesText`n$basicPitchHeader`n$basicPitchLicense`n`n------------------------------------------------------------------------------`nNOTICE`n------------------------------------------------------------------------------`n$basicPitchNotice`n"
# CRLF like the other notices; the file is written without a byte order mark.
$utf8 = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText((Join-Path $addonFolder 'THIRD-PARTY-NOTICES.txt'), (($noticesText -replace "`r?`n", "`r`n") + "`r`n"), $utf8)

# The file list AddonLocator reads: two header lines, then "<sha256>  <relative path with />" for every file but the list.
$lines = @("addon-version: $version", "contract-version: $contractVersion")
$lines += foreach ($file in Get-ChildItem $addonFolder -File -Recurse | Sort-Object FullName) {
    $relativePath = $file.FullName.Substring($addonFolder.Length + 1).Replace('\', '/')
    '{0}  {1}' -f (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $relativePath
}
[IO.File]::WriteAllText((Join-Path $addonFolder 'files.sha256'), (($lines -join "`r`n") + "`r`n"), $utf8)

$zip = Join-Path $outFolder "$name.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $addonFolder -DestinationPath $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
"$hash  $name.zip" | Set-Content "$zip.sha256.txt"

$sizeInMegabytes = (Get-Item $zip).Length / 1MB
if ($sizeInMegabytes -ge 40) { throw ('The add-on zip is {0:N1} MB; the limit is 40 MB.' -f $sizeInMegabytes) }
"Packed $zip ({0:N1} MB)" -f $sizeInMegabytes
"SHA-256: $hash"

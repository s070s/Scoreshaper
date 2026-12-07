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

$outFolder = Join-Path $PSScriptRoot 'out'
$name = "ScoreShaper-Audio-Addon-$version-win-x64"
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
# Kept: the add-on, its deps file and NAudio with the one package NAudio.Core needs (System.Numerics.Tensors).
$keep = 'GuitarProWizard.AudioAddon.dll', 'GuitarProWizard.AudioAddon.deps.json', 'NAudio.Core.dll', 'NAudio.Wasapi.dll', 'System.Numerics.Tensors.dll'
foreach ($file in $keep) {
    $source = Join-Path $publishFolder $file
    if (-not (Test-Path $source)) { throw "The publish has no $file; nothing was packed." }
    Copy-Item $source $addonFolder
}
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
'@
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
if ($sizeInMegabytes -ge 10) { throw ('The add-on zip is {0:N1} MB; the limit is 10 MB.' -f $sizeInMegabytes) }
"Packed $zip ({0:N1} MB)" -f $sizeInMegabytes
"SHA-256: $hash"

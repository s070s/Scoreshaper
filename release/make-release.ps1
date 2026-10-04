# Builds GuitarProWizard and packs the zip that is uploaded to the stores (Gumroad, itch.io, ...).
# Run from the repository folder:  pwsh release/make-release.ps1
# Output: release/out/GuitarProWizard-<version>-win-x64.zip and its SHA-256 checksum.
param([switch]$SkipTests)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$version = ([xml](Get-Content "$repository\Directory.Build.props")).Project.PropertyGroup.Version
$name = "GuitarProWizard-$version-win-x64"
$outFolder = Join-Path $PSScriptRoot 'out'
$packageFolder = Join-Path $outFolder $name

if (-not $SkipTests) {
    dotnet test "$repository\tests\GuitarProWizard.Tests" -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed; nothing was packed.' }
}

# A fresh package folder, so no file from an older release slips in.
if (Test-Path $packageFolder) { Remove-Item $packageFolder -Recurse -Force }
New-Item -ItemType Directory -Force $packageFolder | Out-Null

dotnet publish "$repository\src\GuitarProWizard.App" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $packageFolder
if ($LASTEXITCODE -ne 0) { throw 'Publishing the app failed.' }

# Only the program and the texts a buyer needs go into the zip.
Get-ChildItem $packageFolder -File | Where-Object { $_.Name -ne 'GuitarProWizard.exe' } | Remove-Item -Force
foreach ($text in 'QUICK-START.txt', 'EULA.txt', 'THIRD-PARTY-NOTICES.txt', 'CHANGELOG.txt', '.itch.toml') {
    Copy-Item (Join-Path $PSScriptRoot $text) $packageFolder
}

$zip = Join-Path $outFolder "$name.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path "$packageFolder\*" -DestinationPath $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
"$hash  $name.zip" | Set-Content "$zip.sha256.txt"

"Packed $zip ({0:N1} MB)" -f ((Get-Item $zip).Length / 1MB)
"SHA-256: $hash"

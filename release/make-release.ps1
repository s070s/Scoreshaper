# Builds ScoreShaper and packs the zip that is uploaded to the stores (Gumroad, itch.io, ...).
# Run from the repository folder:  pwsh release/make-release.ps1
# Output: release/out/ScoreShaper-<version>-win-x64.zip and its SHA-256 checksum.
param([switch]$SkipTests)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
# Only one property group holds the version; the others give empty values.
$version = ([xml](Get-Content "$repository\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$name = "ScoreShaper-$version-win-x64"
$outFolder = Join-Path $PSScriptRoot 'out'
$packageFolder = Join-Path $outFolder $name

if (-not $SkipTests) {
    dotnet test "$repository\tests\GuitarProWizard.Tests" -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed; nothing was packed.' }
}

# A fresh package folder, so no file from an older release slips in.
if (Test-Path $packageFolder) { Remove-Item $packageFolder -Recurse -Force }
New-Item -ItemType Directory -Force $packageFolder | Out-Null

# Locked restore: the release uses exactly the package versions in packages.lock.json. The single-file code
# check is off because it needs an extra package that changes with every SDK update (it found nothing in 1.0 and 1.1).
pwsh (Join-Path $PSScriptRoot 'make-manual.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Building the user guide failed.' }
dotnet publish "$repository\src\GuitarProWizard.App" -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableSingleFileAnalyzer=false -o $packageFolder
if ($LASTEXITCODE -ne 0) { throw 'Publishing the app failed.' }

# Only the program and the texts a buyer needs go into the zip.
Get-ChildItem $packageFolder -File | Where-Object { $_.Name -ne 'ScoreShaper.exe' } | Remove-Item -Force
foreach ($text in 'QUICK-START.txt', 'ScoreShaper-Guide.html', 'EULA.txt', 'THIRD-PARTY-NOTICES.txt', 'CHANGELOG.txt', '.itch.toml') {
    Copy-Item (Join-Path $PSScriptRoot $text) $packageFolder
}

$zip = Join-Path $outFolder "$name.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path "$packageFolder\*" -DestinationPath $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
"$hash  $name.zip" | Set-Content "$zip.sha256.txt"

"Packed $zip ({0:N1} MB)" -f ((Get-Item $zip).Length / 1MB)
"SHA-256: $hash"

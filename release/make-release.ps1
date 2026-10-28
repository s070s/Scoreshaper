# Builds ScoreShaper and packs the zips that are uploaded to the stores (Gumroad, itch.io, ...): the full version
# and the free demo (the same code built with -p:Edition=Demo; it saves at most 10 songs per run).
# Run from the repository folder:  pwsh release/make-release.ps1
# Output: release/out/ScoreShaper-<version>-win-x64.zip, ScoreShaper-Demo-<version>-win-x64.zip and their SHA-256 checksums.
# -Edition Full or Demo packs only that zip (for example a demo for a version whose full zip is already in the stores).
param([switch]$SkipTests, [ValidateSet('Both', 'Full', 'Demo')][string]$Edition = 'Both')

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
# Only one property group holds the version; the others give empty values.
$version = ([xml](Get-Content "$repository\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$outFolder = Join-Path $PSScriptRoot 'out'

if (-not $SkipTests) {
    dotnet test "$repository\tests\GuitarProWizard.Tests" -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed; nothing was packed.' }
}

pwsh (Join-Path $PSScriptRoot 'make-manual.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Building the user guide failed.' }

# Publishes one edition ('Full' or 'Demo') and packs its zip with its checksum.
function New-ReleaseZip([string]$edition, [string]$name) {
    $packageFolder = Join-Path $outFolder $name
    # A fresh package folder, so no file from an older release slips in.
    if (Test-Path $packageFolder) { Remove-Item $packageFolder -Recurse -Force }
    New-Item -ItemType Directory -Force $packageFolder | Out-Null

    # Locked restore: the release uses exactly the package versions in packages.lock.json. The single-file code
    # check is off because it needs an extra package that changes with every SDK update (it found nothing in 1.0 and 1.1).
    dotnet publish "$repository\src\GuitarProWizard.App" -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableSingleFileAnalyzer=false `
        -p:Edition=$edition -o $packageFolder
    if ($LASTEXITCODE -ne 0) { throw "Publishing the $edition edition failed." }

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
}

if ($Edition -ne 'Demo') { New-ReleaseZip 'Full' "ScoreShaper-$version-win-x64" }
if ($Edition -ne 'Full') { New-ReleaseZip 'Demo' "ScoreShaper-Demo-$version-win-x64" }

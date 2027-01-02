# Builds ScoreShaper and packs the zips that are uploaded to the stores (itch.io, ...): the full version
# and the free demo (the same code built with -p:Edition=Demo; it saves at most 10 songs per run).
# Run from the repository folder:  pwsh release/make-release.ps1
# Output: release/out/ScoreShaper-<version>-win-x64.zip, ScoreShaper-Demo-<version>-win-x64.zip and their SHA-256 checksums.
# Each zip holds one folder (ScoreShaper-<version>\ or ScoreShaper-Demo-<version>\) with the program and its texts;
# .itch.toml sits beside the folder, at the top of the zip, because the itch.io app reads it only there.
# -Edition Full or Demo packs only that zip (for example a demo for a version whose full zip is already in the stores).
param([switch]$SkipTests, [ValidateSet('Both', 'Full', 'Demo')][string]$Edition = 'Both')

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
# Only one property group holds the version; the others give empty values.
$version = ([xml](Get-Content "$repository\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$outFolder = Join-Path $PSScriptRoot 'out'

# The shipped app shows CHANGELOG.txt under "What's new", so a release must not say "(unreleased)".
if (Select-String -Path (Join-Path $PSScriptRoot 'CHANGELOG.txt') -Pattern '(unreleased)' -SimpleMatch -Quiet) {
    throw 'CHANGELOG.txt still says "(unreleased)"; nothing was packed.'
}

# Every package of the app's lock file (it includes the Core packages) ships in the exe, so each must be named in the
# notices. Project references are skipped. A package split into parts (SkiaSharp and its native assets, DryWetMIDI) is
# found by its main name.
$noticesText = Get-Content (Join-Path $PSScriptRoot 'THIRD-PARTY-NOTICES.txt') -Raw
$lock = Get-Content "$repository\src\GuitarProWizard.App\packages.lock.json" -Raw | ConvertFrom-Json
$missingNotices = foreach ($framework in $lock.dependencies.PSObject.Properties) {
    foreach ($package in $framework.Value.PSObject.Properties | Where-Object { $_.Value.type -ne 'Project' }) {
        $mainName = $package.Name -replace '^Melanchall\.', '' -replace '\.(NativeAssets\..*|Nativeless)$', ''
        if (-not $noticesText.Contains($mainName, [StringComparison]::OrdinalIgnoreCase)) { $package.Name }
    }
}
if ($missingNotices) { throw "THIRD-PARTY-NOTICES.txt does not name: $($missingNotices -join ', '); nothing was packed." }

# The sound bank ships as a file (Sounds\ beside the exe) with its license, and the notices must name it and its license text.
$soundFiles = 'GeneralUser-GS.sf2', 'GeneralUser-GS-LICENSE.txt'
foreach ($soundFile in $soundFiles) {
    if (-not (Test-Path (Join-Path $PSScriptRoot "Sounds\$soundFile"))) { throw "release\Sounds\$soundFile is missing; nothing was packed." }
}
if (-not $noticesText.Contains('GeneralUser GS', [StringComparison]::OrdinalIgnoreCase)) { throw 'THIRD-PARTY-NOTICES.txt does not name the GeneralUser GS sound bank; nothing was packed.' }

if (-not $SkipTests) {
    dotnet test "$repository\tests\GuitarProWizard.Tests" -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed; nothing was packed.' }
}

pwsh (Join-Path $PSScriptRoot 'make-manual.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Building the user guide failed.' }

# SkiaSharp's native library and the .NET runtime carry other people's code; their packages bring the list of it.
$packagesFolder = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
function Copy-PackageNotice([string]$package, [string]$version, [string]$file, [string]$destination) {
    $source = Join-Path $packagesFolder "$package\$version\$file"
    if (-not (Test-Path $source)) { throw "The third-party notices were not found at $source; nothing was packed." }
    Copy-Item $source $destination
}

# Publishes one edition ('Full' or 'Demo') and packs its zip with its checksum.
function New-ReleaseZip([string]$edition, [string]$name, [string]$folderName) {
    $stagingFolder = Join-Path $outFolder $name
    # A fresh staging folder, so no file from an older release slips in. The zip holds only the one folder inside it.
    if (Test-Path $stagingFolder) { Remove-Item $stagingFolder -Recurse -Force }
    $packageFolder = Join-Path $stagingFolder $folderName
    New-Item -ItemType Directory -Force $packageFolder | Out-Null

    # Locked restore: the release uses exactly the package versions in packages.lock.json. The single-file code
    # check is off because it needs an extra package that changes with every SDK update (it found nothing in 1.0 and 1.1).
    dotnet publish "$repository\src\GuitarProWizard.App" -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableSingleFileAnalyzer=false `
        -p:Edition=$edition -o $packageFolder
    if ($LASTEXITCODE -ne 0) { throw "Publishing the $edition edition failed." }

    # The edition is a build switch, so the built program itself is asked which one it is.
    $builtNote = (Get-Item (Join-Path $packageFolder 'ScoreShaper.exe')).VersionInfo.Comments
    if (($builtNote -eq 'Demo edition') -ne ($edition -eq 'Demo')) { throw "The $edition publish built the other edition; nothing was packed." }

    # Only the program and the texts a buyer needs go into the zip.
    Get-ChildItem $packageFolder -File | Where-Object { $_.Name -ne 'ScoreShaper.exe' } | Remove-Item -Force

    $skiaVersion = $lock.dependencies.PSObject.Properties.Value.'SkiaSharp.NativeAssets.Win32'.resolved | Select-Object -First 1
    Copy-PackageNotice 'skiasharp.nativeassets.win32' $skiaVersion 'THIRD-PARTY-NOTICES.txt' (Join-Path $packageFolder 'SkiaSharp-ThirdPartyNotices.txt')
    # The publish wrote which .NET runtime went into the exe.
    $assets = Get-Content "$repository\src\GuitarProWizard.App\obj\project.assets.json" -Raw | ConvertFrom-Json
    $runtime = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies |
        Where-Object { $_.name -eq 'Microsoft.NETCore.App.Runtime.win-x64' } | Select-Object -First 1
    $runtimeVersion = $runtime.version -replace '^\[|,.*$', ''
    Copy-PackageNotice 'microsoft.netcore.app.runtime.win-x64' $runtimeVersion 'THIRD-PARTY-NOTICES.TXT' (Join-Path $packageFolder 'DotNet-ThirdPartyNotices.txt')
    # WPF's package brings no such list: WPF-ThirdPartyNotices.txt is THIRD-PARTY-NOTICES.TXT of github.com/dotnet/wpf, tag v10.0.0.
    foreach ($text in 'ScoreShaper-Guide.html', 'EULA.txt', 'THIRD-PARTY-NOTICES.txt', 'WPF-ThirdPartyNotices.txt', 'CHANGELOG.txt') {
        Copy-Item (Join-Path $PSScriptRoot $text) $packageFolder
    }
    # The sampled sound: its bank and the bank's license, in a Sounds folder beside the exe (the program reads the bank at the first Play).
    $soundsFolder = Join-Path $packageFolder 'Sounds'
    New-Item -ItemType Directory -Force $soundsFolder | Out-Null
    foreach ($soundFile in $soundFiles) {
        Copy-Item (Join-Path $PSScriptRoot "Sounds\$soundFile") $soundsFolder -Force
    }

    # The Demo has its own quick start (the limit and how to get the full version); both are named QUICK-START.txt in the zip.
    $quickStart = if ($edition -eq 'Demo') { 'QUICK-START-Demo.txt' } else { 'QUICK-START.txt' }
    Copy-Item (Join-Path $PSScriptRoot $quickStart) (Join-Path $packageFolder 'QUICK-START.txt')

    # The itch.io app reads .itch.toml at the top of the upload, so it goes beside the folder and its paths point into it.
    $itchFile = Join-Path $stagingFolder '.itch.toml'
    $itchText = (Get-Content (Join-Path $PSScriptRoot '.itch.toml') -Raw) -replace 'path = "', "path = `"$folderName/"
    [IO.File]::WriteAllText($itchFile, $itchText, [Text.UTF8Encoding]::new($false))

    $zip = Join-Path $outFolder "$name.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path $packageFolder, $itchFile -DestinationPath $zip
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
    "$hash  $name.zip" | Set-Content "$zip.sha256.txt"

    "Packed $zip ({0:N1} MB)" -f ((Get-Item $zip).Length / 1MB)
    "SHA-256: $hash"
}

if ($Edition -ne 'Demo') { New-ReleaseZip 'Full' "ScoreShaper-$version-win-x64" "ScoreShaper-$version" }
if ($Edition -ne 'Full') { New-ReleaseZip 'Demo' "ScoreShaper-Demo-$version-win-x64" "ScoreShaper-Demo-$version" }

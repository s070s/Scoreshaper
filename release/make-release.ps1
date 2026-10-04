# Builds TabWizard and packs the zip that is uploaded to the stores (Gumroad, itch.io, ...).
# Run from the repository folder:  pwsh release/make-release.ps1
# Output: release/out/TabWizard-<version>-win-x64.zip and its SHA-256 checksum.
#
# Signing (optional): set ONE of these before running, and TabWizard.exe is signed before it is packed.
#   TABWIZARD_SIGN_THUMBPRINT     thumbprint of a code signing certificate in the Windows certificate
#                                 store (also USB tokens and cloud certificates that show up there)
#   TABWIZARD_SIGN_PFX            path of a .pfx certificate file, with TABWIZARD_SIGN_PFX_PASSWORD
#   TABWIZARD_SIGN_AZURE_DLIB     path of Azure.CodeSigning.Dlib.dll (Azure Artifact Signing), with
#                                 TABWIZARD_SIGN_AZURE_METADATA = path of its metadata.json
#   TABWIZARD_SIGN_TIMESTAMP      optional timestamp server (a default is chosen per signing type)
# With none of them set, the exe stays unsigned and the script says so.
param([switch]$SkipTests)

# Default timestamp servers: the timestamp keeps the signature valid after the certificate expires.
$CertificateTimestampServer = 'http://timestamp.digicert.com'
$AzureTimestampServer = 'http://timestamp.acs.microsoft.com'

function Find-SignTool {
    $onPath = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    # The Windows SDK puts one signtool per SDK version; the newest one is used.
    $sdkTools = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending
    if (-not $sdkTools) { throw 'Signing is set up, but signtool.exe was not found. Install the Windows SDK.' }
    return $sdkTools[0].FullName
}

# The signtool arguments that choose the certificate, or nothing when signing is not set up.
function Get-CertificateArguments {
    if ($env:TABWIZARD_SIGN_THUMBPRINT) {
        return @('/sha1', $env:TABWIZARD_SIGN_THUMBPRINT, '/tr', ($env:TABWIZARD_SIGN_TIMESTAMP ?? $CertificateTimestampServer))
    }
    if ($env:TABWIZARD_SIGN_PFX) {
        if (-not (Test-Path $env:TABWIZARD_SIGN_PFX)) { throw "Certificate file not found: $env:TABWIZARD_SIGN_PFX" }
        return @('/f', $env:TABWIZARD_SIGN_PFX, '/p', $env:TABWIZARD_SIGN_PFX_PASSWORD,
            '/tr', ($env:TABWIZARD_SIGN_TIMESTAMP ?? $CertificateTimestampServer))
    }
    if ($env:TABWIZARD_SIGN_AZURE_DLIB) {
        if (-not $env:TABWIZARD_SIGN_AZURE_METADATA) { throw 'TABWIZARD_SIGN_AZURE_METADATA is missing.' }
        return @('/dlib', $env:TABWIZARD_SIGN_AZURE_DLIB, '/dmdf', $env:TABWIZARD_SIGN_AZURE_METADATA,
            '/tr', ($env:TABWIZARD_SIGN_TIMESTAMP ?? $AzureTimestampServer))
    }
    return @()
}

function Invoke-Signing([string]$exePath) {
    $certificateArguments = Get-CertificateArguments
    if ($certificateArguments.Count -eq 0) {
        Write-Warning 'TabWizard.exe is NOT signed (no TABWIZARD_SIGN_... setting). See the top of this script.'
        return
    }
    $signTool = Find-SignTool
    & $signTool sign /fd SHA256 /td SHA256 @certificateArguments $exePath
    if ($LASTEXITCODE -ne 0) { throw 'Signing TabWizard.exe failed; nothing was packed.' }
    & $signTool verify /pa /q $exePath
    if ($LASTEXITCODE -ne 0) { throw 'The signature on TabWizard.exe could not be verified.' }
    'TabWizard.exe is signed.'
}

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$version = ([xml](Get-Content "$repository\Directory.Build.props")).Project.PropertyGroup.Version
$name = "TabWizard-$version-win-x64"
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
Get-ChildItem $packageFolder -File | Where-Object { $_.Name -ne 'TabWizard.exe' } | Remove-Item -Force
Invoke-Signing (Join-Path $packageFolder 'TabWizard.exe')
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

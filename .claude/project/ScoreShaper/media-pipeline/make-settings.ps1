#Requires -Version 7
# Writes a settings file for the CLI (--settings): a built-in preset with some values changed, made by the app's own
# code so every other value is the preset's. Example: -Preset 'Printable practice sheets, one per instrument'
# -Change 'Pitch.Retune=DropD' -OutputFile sheets-drop-d.json
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Preset,
    [Parameter(Mandatory)][string]$OutputFile,
    [string[]]$Change = @(),
    [string]$LibraryFolder = (Join-Path $env:TEMP 'claude/ss-media/cli')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

Add-Type -Path (Join-Path $LibraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $LibraryFolder 'GuitarProWizard.Core.dll')

$settings = [GuitarProWizard.Core.Settings.BuiltInPresets]::Create($Preset)
foreach ($assignment in $Change) {
    $path, $value = $assignment -split '=', 2
    $group, $key = $path -split '\.', 2
    # PowerShell turns the text into the property's own type (enum, number or true/false).
    $settings.$group.$key = $value
}

$folder = Join-Path ([IO.Path]::GetTempPath()) ("ss-settings-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
try {
    ([GuitarProWizard.Core.Settings.SettingsStore]::new($folder)).SaveLast($settings)
    $written = Get-ChildItem -LiteralPath $folder -Filter '*.json' | Select-Object -First 1
    Copy-Item -LiteralPath $written.FullName -Destination $OutputFile -Force
} finally {
    Remove-Item -LiteralPath $folder -Recurse -Force
}
Write-Output "settings written: $OutputFile"

#Requires -Version 7
# Turns the demo songs (alphaTex from make-songs.mjs) into Guitar Pro 7 files with ScoreShaper's own reader and writer.
# The app's file reader does not take alphaTex with section markers, but its alphaTex import (used by the tests) does.
# Usage: pwsh -NoProfile -File convert-songs.ps1 -AlphaTexFolder <in> -OutputFolder <out> -LibraryFolder <folder with GuitarProWizard.Core.dll>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$AlphaTexFolder,
    [Parameter(Mandatory)][string]$OutputFolder,
    [Parameter(Mandatory)][string]$LibraryFolder
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

Add-Type -Path (Join-Path $LibraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $LibraryFolder 'GuitarProWizard.Core.dll')
New-Item -ItemType Directory -Force -Path $OutputFolder | Out-Null

foreach ($file in Get-ChildItem -LiteralPath $AlphaTexFolder -Filter '*.atex') {
    $score = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex((Get-Content -LiteralPath $file.FullName -Raw))
    $bytes = [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($score)
    $target = Join-Path $OutputFolder ($file.BaseName + '.gp')
    [System.IO.File]::WriteAllBytes($target, $bytes)
    Write-Output "$($file.BaseName).gp: $($score.MasterBars.Count) bars, $($score.Tracks.Count) tracks"
}

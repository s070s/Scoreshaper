#Requires -Version 7
# The sheet still of the store (screenshot-7-sheet.png, 909x1286, page 1 of a printed practice sheet) and sample-sheet.pdf, made with the app itself on real songs
# (SCORESHAPER_SONGS_ROOT, see session.ps1): the preset "Printable practice sheets, one per family" is run on the songs folder (output <songs root>/Sheets), then page 1 of the
# PDF of -Song / -Part is turned into a picture with Poppler's pdftoppm at 110 dpi (the size release/make-images.ps1 crops from). Run through run-on-desktop.ps1:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-sheet.ps1 "-ScriptArguments:-Song 'Killswitch Engage-Holy Diver-04-24-2026' -Part '04 - Chorus'"
# Files: <media>/frames/sheet/screenshot-7-sheet.png and sample-sheet.pdf. Without -Song/-Part the script only runs the preset and lists the PDFs it made.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    # The song's name without extension and the part's file name ending (for example "03 - Chorus") of the PDF to turn into the picture.
    [string]$Song,
    [string]$Part,
    # The family folder of the song's sheets (Guitars, Bass, Drums).
    [string]$Family = 'Guitars',
    [string]$PopplerFolder = (Join-Path $env:LOCALAPPDATA 'Microsoft/WinGet/Packages/oschwartz10612.Poppler_Microsoft.Winget.Source_8wekyb3d8bbwe/poppler-26.09.0/Library/bin')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

if (-not $env:SCORESHAPER_SONGS_ROOT) { throw 'Set SCORESHAPER_SONGS_ROOT to the folder of real songs (it holds "Guitar Tabs").' }
$root = $env:SCORESHAPER_SONGS_ROOT
$sheets = Join-Path $root 'Sheets'
$frames = Join-Path $Media 'frames/sheet'
Remove-Item -LiteralPath $frames, $sheets -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path $frames | Out-Null
$presetName = 'Printable practice sheets, one per family'

Invoke-CaptureSession -Media $Media -FrameFolder $frames -OutputFolder 'T:\Sheets' -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Write-Output @(Clear-RecoveryQuestion)
    Select-Preset -Search 'Printable practice sheets' -PresetName $presetName
    Write-Output (Invoke-Run)
    Save-Frame -Name 'sheet-run' -SettleMilliseconds 1000 | Out-Null
}

$pdfs = @(Get-ChildItem -LiteralPath $sheets -Recurse -Filter '*.pdf' | ForEach-Object { $_.FullName.Substring($sheets.Length + 1) })
Write-Output "$($pdfs.Count) PDFs: $($pdfs | Select-Object -First 6 | ForEach-Object { "'$_'" })"
if (-not $Song -or -not $Part) { return }
$pdf = @(Get-ChildItem -LiteralPath $sheets -Recurse -Filter '*.pdf' | Where-Object { $_.Directory.Name -eq $Family -and $_.Name -like "$Song*$Part.pdf" }) | Select-Object -First 1
if (-not $pdf) { throw "No PDF named '$Song*$Part.pdf' (PDFs: $($pdfs -join '; '))." }
Copy-Item -LiteralPath $pdf.FullName -Destination (Join-Path $frames 'sample-sheet.pdf') -Force
& (Join-Path $PopplerFolder 'pdftoppm.exe') -r 110 -f 1 -l 1 -x 0 -y 0 -W 909 -H 1286 -png -singlefile $pdf.FullName (Join-Path $frames 'screenshot-7-sheet')
Write-Output "sheet picture from $($pdf.FullName.Substring($sheets.Length + 1))"

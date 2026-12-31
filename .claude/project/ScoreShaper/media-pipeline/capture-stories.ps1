#Requires -Version 7
# Frames for the how-to, catalog, TikTok, demo and loop videos: one fresh app session per story, each showing
# step 1 (the songs folder), step 2 (the preset list and the chosen preset), step 3 (Process), the run and the result.
# Run through run-on-desktop.ps1 so the window never reaches the screen. -Only limits the run to some stories.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [string]$Only = ''
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')

# Result: Key = the Key column; Details = first song opened, first part selected, its details strip;
# Grid = the results table; Rows = the first song opened.
$stories = @(
    @{ Name = 'transpose'; Preset = 'Songs moved to C/Am'; Search = 'C/Am'; Result = 'Key' }
    @{ Name = 'retune'; Preset = 'Songs retuned to Drop D'; Search = 'Drop D'; Result = 'Details' }
    @{ Name = 'midi-to-tab'; Preset = 'Whole songs as Guitar Pro files'; Search = 'Guitar Pro files'; Result = 'Grid'; Input = 'T:\MIDI Songs'; Output = 'T:\Guitar Pro Tabs' }
    @{ Name = 'slow-down'; Preset = 'Practice loops of 4 bars at 70, 85 and 100 percent speed'; Search = '70, 85'; Result = 'Details' }
    @{ Name = 'print-tab'; Preset = 'Printable practice sheets, one per instrument'; Search = 'sheets, one per'; Result = 'Details' }
    @{ Name = 'catalog'; Preset = 'Catalog of all songs, no new song files'; Search = 'Catalog'; Result = 'Grid' }
    @{ Name = 'parts-4-bars'; Preset = 'Practice parts of 4 bars'; Search = 'parts of 4 bars'; Result = 'Rows' }
    @{ Name = 'parts-16-bars'; Preset = 'Practice parts of about 16 bars, repeats left out'; Search = 'about 16 bars, repeats'; Result = 'Grid' }
    @{ Name = 'riffs'; Preset = '1-bar riffs from all songs, repeats left out'; Search = '1-bar riffs from'; Result = 'Rows' }
    @{ Name = 'backing'; Preset = 'MIDI backing track without guitars'; Search = 'without guitars'; Result = 'Details' }
    @{ Name = 'bass-only'; Preset = 'Whole songs, bass only'; Search = 'bass only'; Result = 'Details' }
    @{ Name = 'loop'; Preset = 'Practice parts by section'; Search = 'Practice parts by section'; Result = 'Rows'; Preview = $true }
)

function Save-StoryResult {
    param([hashtable]$Story)
    $prefix = $Story.Name
    switch ($Story.Result) {
        'Key' {
            Save-Frame -Name "$prefix-5-done" -HighlightBox (Get-ColumnBox -Header 'Key') -SettleMilliseconds 1000
        }
        'Grid' {
            Save-Frame -Name "$prefix-5-done" -Highlight (Find-Element -AutomationId 'ResultsGrid') -SettleMilliseconds 1000
        }
        default {
            Save-Frame -Name "$prefix-5-done" -Highlight (Find-Element -AutomationId 'ResultsGrid') -SettleMilliseconds 1000
            $firstSong = (Get-ResultRow)[0]
            $songName = ($firstSong.Current.Name -split ',')[0]
            Invoke-Element -Element (Find-Element -Name "Show or hide the parts of $songName" -TimeoutSeconds 5)
            Start-Sleep -Milliseconds 800
            $rows = Get-ResultRow
            if ($Story.Result -eq 'Rows') {
                Save-Frame -Name "$prefix-6-rows" -Highlight $rows[1]
            } else {
                Select-Element -Element $rows[1]
                Save-Frame -Name "$prefix-6-details" -Highlight (Find-Element -Name 'Details list') -SettleMilliseconds 1200
            }
        }
    }
}

foreach ($story in $stories) {
    if ($Only -and ($Only -split ',') -notcontains $story.Name) { continue }
    $frames = Join-Path $Media "frames/$($story.Name)"
    # A story finished in an earlier run keeps its frames, so a failed run resumes where it stopped.
    $completeMarker = Join-Path $frames 'complete.txt'
    if (Test-Path -LiteralPath $completeMarker) { continue }
    Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
    $songsFolder = if ($story.ContainsKey('Input')) { $story.Input } else { 'T:\Guitar Tabs' }
    $outputFolder = if ($story.ContainsKey('Output')) { $story.Output } else { 'T:\Practice Parts' }
    Write-Output "=== $($story.Name)"
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -InputFolder $songsFolder -OutputFolder $outputFolder -Scene {
        $prefix = $story.Name
        Save-Frame -Name "$prefix-0-start" -SettleMilliseconds 1200
        Save-Frame -Name "$prefix-1-folder" -Highlight (Find-Element -AutomationId 'SongsFolderBox')
        if ($story.Search) {
            Select-Preset -Search $story.Search -PresetName $story.Preset -FramePrefix "$prefix-2"
        }
        if ($story.ContainsKey('Preview')) {
            Save-Frame -Name "$prefix-2p-preview-button" -Highlight (Find-Element -Name 'Preview')
            Invoke-Element -Element (Find-Element -Name 'Preview')
            Wait-ElementName -AutomationId 'CardTitleText' -Pattern '^(?!Making).* from \d+ songs?' -TimeoutSeconds 600 | Out-Null
            Save-Frame -Name "$prefix-2q-preview" -Highlight (Find-Element -AutomationId 'ResultsGrid') -SettleMilliseconds 800
        }
        Save-Frame -Name "$prefix-3-process" -Highlight (Find-Element -Name 'Process')
        $title = Invoke-Run -RunningFrame "$prefix-4-running"
        Write-Output "$prefix result: $title"
        Save-StoryResult -Story $story
    }
    Set-Content -LiteralPath $completeMarker -Value (Get-Date -Format o) -Encoding utf8NoBOM
}

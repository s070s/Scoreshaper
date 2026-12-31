#Requires -Version 7
# The new store pictures of 2.10.0, 1920x1080, with real songs (SCORESHAPER_SONGS_ROOT names the folder of copies of tabs, see session.ps1): one -Shot per run, each in a fresh
# app start. Pictures land in <media>/frames/store2100:
#   Roll    screenshot-13-piano-roll    the Editor in the piano roll view with a real song
#   Sound   screenshot-14-sound         Settings > Sound
#   Export  screenshot-15-export-audio  the Export as audio window (File > Export as audio...)
#   Tuner   screenshot-16-tuner         the Tuner window as it opens (no microphone on the hidden desktop: no reading is shown)
#   Tools   screenshot-10-tools-menu    the Tools menu open with everything selected (the old capture-release-tools.ps1 no longer opens the menu on 2.10.0)
#   Fretboard screenshot-11-fretboard   the Fretboard pane with C minor pentatonic marked
#   Audio   screenshot-17-audio-addon   the Audio page with the add-on's result; the sound file is exported by the app itself (Export as audio) from -AudioSong, then
#           read by the add-on (the release zip and the add-on zip are unzipped into <media>/store2100-install, as a buyer does)
# Run through run-on-desktop.ps1 (colon form from pwsh):
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-store-2100.ps1 -TimeoutMinutes 40 "-ScriptArguments:-Shot Roll -SongFile '<song>.gp'"
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Roll', 'Sound', 'Export', 'Tuner', 'Audio', 'Tools', 'Fretboard')][string]$Shot,
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    # The song shown in the Editor (a file of the songs folder).
    [string]$SongFile = 'Killswitch Engage-Holy Diver-04-24-2026.gp',
    # The song whose sound the Audio shot exports and reads back.
    [string]$AudioSong = 'Led Zeppelin-Immigrant Song-03-17-2026.gp',
    [string]$ExePath,
    # A build folder of the same commit (AlphaTab.dll and GuitarProWizard.Core.dll: the menu list of the Editor).
    [string]$LibraryFolder = (Join-Path $PSScriptRoot '../../../Dev/ScoreShaper/ScoreShaper/src/GuitarProWizard.App/bin/Release/net10.0-windows/win-x64'),
    [string]$ReleaseZip = (Join-Path $PSScriptRoot '../../../Dev/ScoreShaper/ScoreShaper/release/out/ScoreShaper-2.10.0-win-x64.zip'),
    [string]$AddonZip = (Join-Path $PSScriptRoot '../../../Dev/ScoreShaper/ScoreShaper/release/out/ScoreShaper-Audio-Addon-2.10.0-win-x64.zip')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'walk290-lib.ps1')
. (Join-Path $Pipeline 'walk2100-lib.ps1')

if (-not $env:SCORESHAPER_SONGS_ROOT) { throw 'Set SCORESHAPER_SONGS_ROOT to the folder of real songs (it holds "Guitar Tabs").' }
if (-not $ExePath) { $ExePath = $script:DefaultExePath }
Add-Type -Path (Join-Path $LibraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $LibraryFolder 'GuitarProWizard.Core.dll')
$script:WalkTag = 'store2100'
$frames = Join-Path $Media 'frames/store2100'
$script:WalkFrames = $frames
New-Item -ItemType Directory -Force -Path $frames | Out-Null

function Write-StoreTemplate {
    # The demo template with the Editor silent, the roll's first-use tip already seen and the music view set (Score or Roll).
    param([string]$MusicView = 'Score')
    $path = Join-Path $Media "settings-template-store2100-$($MusicView.ToLowerInvariant()).json"
    $settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
    $settings['Editor'] = @{ HearEnteredNotes = $false; MusicView = $MusicView; RollTipShown = $true; RollLaneShown = $true }
    $settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
    return $path
}

function Open-StoreEditor {
    # The Editor with the Files panel and the song open (the first note selected when -SelectNote).
    param([switch]$SelectNote)
    Show-Area -Area 'Editor'
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File $SongFile | Out-Null
    if ($SelectNote) { Select-FirstNote }
}

function Save-StorePicture {
    # The window with any dialog on top as <name>.png.
    param([string]$Name, [int]$Settle = 1200, [switch]$DialogsOnly)
    Save-Frame -Name $Name -SettleMilliseconds $Settle -DialogsOnly:$DialogsOnly | Out-Null
    Write-Output "picture $Name"
}

function Invoke-AudioExport {
    # File > Export as audio...: the window opens, Export... opens the save box, which gets the path; waits until the window is gone.
    param([Parameter(Mandatory)][string]$Path)
    Invoke-MenuLine -Label 'Export as audio' | Out-Null
    $window = Wait-ToolDialog -Seconds 8 -Title 'Export as audio'
    if (-not $window) { throw 'The Export as audio window did not open.' }
    Invoke-Element -Element (Find-In -Root $window -Name 'Export' -Type Button)
    Complete-FileBox -Path $Path -Button 'Save' | Out-Null
    $deadline = (Get-Date).AddMinutes(10)
    do {
        $open = @([WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle } | ForEach-Object { $script:Automation::FromHandle($_).Current.Name } | Where-Object { $_ -eq 'Export as audio' })
        if ($open.Count -eq 0) { return }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $deadline)
    throw 'The audio export did not finish in 10 minutes.'
}

function Select-VisibleChoice {
    # The drop-down of that name that is on show.
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][string]$Value)
    $combos = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox))) |
            Where-Object { $_.Current.Name -eq $Name -and -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty })
    if ($combos.Count -eq 0) { throw "No '$Name' list on show." }
    $combo = $combos[0]
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 600
    $item = @($combo.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -eq $Value }) | Select-Object -First 1
    if (-not $item) { throw "No choice '$Value' in '$Name'." }
    Select-Element -Element $item
    Start-Sleep -Milliseconds 300
    try { $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'already closed' }
    Start-Sleep -Milliseconds 400
}

$template = Write-StoreTemplate -MusicView $(if ($Shot -eq 'Roll') { 'Roll' } else { 'Score' })
Write-Output "shot $Shot, song $SongFile, exe $ExePath"

switch ($Shot) {
    'Roll' {
        Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $template -Scene {
            trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
            Open-StoreEditor
            Save-StorePicture -Name 'screenshot-13-piano-roll'
        }
    }
    'Sound' {
        Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $template -Scene {
            trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
            Open-SettingsPage -Page 'Sound' | Out-Null
            Save-StorePicture -Name 'screenshot-14-sound'
        }
    }
    'Tools' {
        Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $template -Scene {
            trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
            Open-StoreEditor -SelectNote
            # Everything selected (Edit > Select all), or the tool groups stay greyed. The Edit menu a line was chosen from stays open for WPF, so the first click on
            # Tools only closes it: the click is posted again until a menu that starts with "Find a tool" is open.
            Invoke-MenuLine -Label 'Select all' | Out-Null
            foreach ($press in 1..2) { [EditorInput]::Key($script:MainHandle, 0x1B, 400) }
            Start-Sleep -Milliseconds 800
            $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
            $opened = $false
            for ($attempt = 0; $attempt -lt 3 -and -not $opened; $attempt++) {
                Open-MenuTitle -Name 'Tools'
                Start-Sleep -Milliseconds 1500
                foreach ($handle in @([WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle -and (Test-MenuWindow -Handle $_) })) {
                    $first = $script:Automation::FromHandle($handle).FindFirst($script:Scope::Descendants, $menuItem)
                    if ($first -and $first.Current.Name -like 'Find a tool*') { $opened = $true }
                }
            }
            if (-not $opened) { throw 'The Tools menu did not open.' }
            Save-Frame -Name 'screenshot-10-tools-menu' -SettleMilliseconds 800 -MenusOnly | Out-Null
            Write-Output 'picture screenshot-10-tools-menu'
        }
    }
    'Fretboard' {
        Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $template -Scene {
            trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
            Open-StoreEditor -SelectNote
            Switch-ElementToggle -Element (Find-Element -Name 'Fretboard pane') -On $true
            Start-Sleep -Milliseconds 1500
            foreach ($pair in @(@('Fretboard scale root', 'C'), @('Fretboard scale', 'Minor Pentatonic'))) {
                $box = Find-Element -Name $pair[0]
                Expand-Element -Element $box
                Start-Sleep -Milliseconds 600
                # The list items are children of the combo box itself in the UI Automation tree.
                $named = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $pair[1])
                $listItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
                $item = $box.FindFirst($script:Scope::Descendants, (New-Object System.Windows.Automation.AndCondition ($named, $listItem)))
                if (-not $item) { throw "No list item '$($pair[1])' in $($pair[0])." }
                Select-Element -Element $item
                $box.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
                Start-Sleep -Milliseconds 800
            }
            Save-StorePicture -Name 'screenshot-11-fretboard' -Settle 1000
        }
    }
    'Export' {
        Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $template -Scene {
            trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
            Open-StoreEditor -SelectNote
            # Everything selected, so "Selected bars" can be chosen too.
            Invoke-MenuLine -Label 'Select all' | Out-Null
            Invoke-MenuLine -Label 'Export as audio' | Out-Null
            if (-not (Wait-ToolDialog -Seconds 8 -Title 'Export as audio')) { throw 'The Export as audio window did not open.' }
            Save-StorePicture -Name 'screenshot-15-export-audio' -DialogsOnly
        }
    }
    'Tuner' {
        Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -Width 1920 -Height 1080 -SettingsTemplate $template -Scene {
            trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
            Open-StoreEditor -SelectNote
            Invoke-MenuLine -Label 'Tuner' | Out-Null
            if (-not (Wait-ToolDialog -Seconds 8 -Title 'Tuner')) { throw 'The Tuner window did not open.' }
            Save-StorePicture -Name 'screenshot-16-tuner' -DialogsOnly
        }
    }
    'Audio' {
        # The release zip and the add-on zip unzipped as a buyer does: the add-on folder beside ScoreShaper.exe.
        $install = Join-Path $Media 'store2100-install'
        Remove-Item -LiteralPath $install -Recurse -Force -ErrorAction Ignore
        New-Item -ItemType Directory -Force -Path $install | Out-Null
        Expand-Archive -LiteralPath $ReleaseZip -DestinationPath $install
        $installedExe = Get-ChildItem -LiteralPath $install -Recurse -Filter 'ScoreShaper.exe' | Select-Object -First 1
        Expand-Archive -LiteralPath $AddonZip -DestinationPath $installedExe.DirectoryName
        $soundFile = Join-Path $Media 'store2100-audio/exported-by-the-app.wav'
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $soundFile) | Out-Null
        Remove-Item -LiteralPath $soundFile -Force -ErrorAction Ignore
        Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $installedExe.FullName -Width 1920 -Height 1080 -SettingsTemplate $template -Scene {
            trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
            $SongFile = $AudioSong
            Open-StoreEditor
            $clock = [Diagnostics.Stopwatch]::StartNew()
            Invoke-AudioExport -Path $soundFile
            $wave = Get-WaveInfo -Path $soundFile
            Write-Output "exported $(Split-Path $soundFile -Leaf) from $AudioSong in $([int]$clock.Elapsed.TotalSeconds) s: $(Get-WaveText -Info $wave)"
            Show-Area -Area 'Audio'
            try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
            Invoke-Element -Element (Find-Element -Name 'Choose a sound file')
            Complete-FileBox -Path $soundFile -Button 'Open' | Out-Null
            Start-Sleep -Milliseconds 2500
            Select-Element -Element (Find-ByName -Name 'Chords' -Type RadioButton)
            Start-Sleep -Milliseconds 600
            Select-VisibleChoice -Name 'Instrument' -Value 'Guitar'
            Invoke-Element -Element (Find-ByName -Name 'Find the notes' -Type Button)
            $clock.Restart()
            $deadline = (Get-Date).AddMinutes(25)
            do {
                Start-Sleep -Seconds 2
                # While the page changes, UI Automation can answer "Unrecognized error" for a moment.
                try { $ready = @(Get-WindowText | Where-Object { $_ -match ' is ready to check$' }) } catch { $ready = @() }
            } while ($ready.Count -eq 0 -and (Get-Date) -lt $deadline)
            if ($ready.Count -eq 0) { throw 'The add-on gave no result in 25 minutes.' }
            Write-Output "add-on result after $([int]$clock.Elapsed.TotalSeconds) s"
            Save-StorePicture -Name 'screenshot-17-audio-addon' -Settle 2000
        }
    }
}

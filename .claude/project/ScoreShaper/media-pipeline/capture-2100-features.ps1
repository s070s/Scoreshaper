#Requires -Version 7
# 2.10.0 release walk of the new sound features on the hidden desktop (SS-AU2-LIVE; SS-ED4-ENGINE-*, -EXPORT-AUDIO-*, -AUDIO-*, -TUNER-*). The app is installed
# from its release zip as a buyer installs it (walk2100-lib). Through UI Automation, posted keys and clicks only:
#   Settings > Sound: both choices (saved in settings.json, the bank buttons greyed with Windows' sound), Choose a sound bank refuses a renamed .txt and takes a
#   real SF2 copy, Use the built-in bank goes back; Play in the Editor writes "sound ScoreShaper" in sound.log (the song's track volume is 0 and the walk adds
#   nothing loud: the sound itself is not heard); File > Export as audio... (whole song, selected bars, each track in its own file, Keep both, Replace, Stop on a
#   long song leaves no file) with each WAV's header and length read from disk; Play > Add audio file... (a generated WAV of tests/audio-set) with its start
#   (offset), the Audio card with the mixer's volume, the waveform strip and Remove; Tools > Tuner... (no microphone sentence or a note, the string buttons; no
#   string is pressed). -Demo runs the Demo build: Export as audio is greyed and Find a tool says why.
# Every check is one RESULT line (PASS, FAIL or NOT TESTABLE); the walk goes on after a FAIL and ends with exit 1 when any failed.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-2100-features.ps1 "-ScriptArguments:-ReleaseZip '<zip>' -LibraryFolder '<build folder>' [-Demo]"
# Pictures: <media>/frames/2100-walk/features-<edition>-*.png.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ReleaseZip,
    # A build folder of the same commit with AlphaTab.dll and GuitarProWizard.Core.dll (the menu list of the Editor, the song writer).
    [Parameter(Mandatory)][string]$LibraryFolder,
    [string]$BackingSound = (Join-Path $env:TEMP 'claude/ss-audio-set/mono-clean/mix.wav'),
    [switch]$Demo
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'walk290-lib.ps1')
. (Join-Path $Pipeline 'walk2100-lib.ps1')

if (-not (Test-Path -LiteralPath $BackingSound)) { throw "The sound file to play along with is not at $BackingSound (release/make-addon.ps1 renders the test set)." }
$edition = if ($Demo) { 'demo' } else { 'full' }
$frames = Join-Path $Media 'frames/2100-walk'
Initialize-Walk2100 -Tag "features-$edition" -Frames $frames -LibraryFolder $LibraryFolder
Install-Walk2100App -ReleaseZip $ReleaseZip -Target (Join-Path $Media "2100-install-features-$edition")
$exePath = $script:InstalledExe

$root = Join-Path $Media "2100-features-songs-$edition"
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
$tabs = Join-Path $root 'Guitar Tabs'
New-Item -ItemType Directory -Force -Path $tabs | Out-Null
# Play: 2 bars at 120, the track's volume 0, so Play makes no sound in the room while sound.log still counts the notes sent. Export: 4 bars at 120 (8 s), a guitar
# and a bass. Long: 800 bars at 120 (27 minutes), for Stop.
$playScore = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex("\title ""Play"" \tempo 120 .`n\track ""Guitar"" \instrument 25 :4 5.3 5.3 5.3 5.3 | 7.3 7.3 7.3 7.3 |")
$playScore.Tracks[0].PlaybackInfo.Volume = 0
[IO.File]::WriteAllBytes((Join-Path $tabs 'Play.gp'), [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($playScore))
New-Walk290Song -Path (Join-Path $tabs 'Export.gp') -Tex ("\title ""Export"" \tempo 120 .`n" +
    '\track "Guitar" \instrument 25 :4 5.3 5.3 5.3 5.3 | 7.3 7.3 7.3 7.3 | 5.2 5.2 5.2 5.2 | 3.4 3.4 3.4 3.4 | ' +
    '\track "Bass" \instrument 33 \tuning E1 A1 D2 G2 :2 3.3 3.3 | 5.3 5.3 | 0.2 0.2 | 3.3 3.3 |')
New-Walk290Song -Path (Join-Path $tabs 'Long.gp') -Tex ("\title ""Long"" \tempo 120 .`n\track ""Guitar"" \instrument 25 " + ((1..800 | ForEach-Object { ':1 5.3' }) -join ' | ') + ' |')

$out = Join-Path $Media "2100-export-out-$edition"
Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path $out | Out-Null
$banks = Join-Path $Media '2100-banks'
New-Item -ItemType Directory -Force -Path $banks | Out-Null
# A text file renamed to .sf2 (refused), and a copy of the app's own bank under another name (taken).
$fakeBank = Join-Path $banks 'notes-renamed.sf2'
Set-Content -LiteralPath $fakeBank -Value 'This is a text file renamed to .sf2, not a sound bank.' -Encoding utf8NoBOM
$otherBank = Join-Path $banks 'Other-bank.sf2'
Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $exePath) 'Sounds/GeneralUser-GS.sf2') -Destination $otherBank -Force

$template = Write-Walk290Template -Media $Media -Name "2100-features-$edition"
$logsAtStart = Get-NewProblemLogCount
$soundLog = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/logs/sound.log'

function Get-SoundSetting {
    # The Sound section of the settings file the app saved.
    $settings = Get-Content -LiteralPath (Join-Path $script:AppDataFolder 'settings.json') -Raw | ConvertFrom-Json
    if (-not ($settings.PSObject.Properties.Name -contains 'Sound')) { return [pscustomobject]@{ Engine = '(none)'; BankPath = '' } }
    return $settings.Sound
}

function Get-SoundPageMessage {
    # The line under the bank buttons: the texts of the page that talk about a bank or a Play.
    return (@(Get-WindowText | Where-Object { $_ -match 'next Play|bank|sound bank|SF2|not a|cannot|could not' -and $_ -notmatch '^(Sound bank|Sound bank in use|Choose a sound bank|Use the built-in bank)' -and $_ -ne "ScoreShaper's own sound bank (GeneralUser GS)" }) -join ' / ')
}

function Wait-SoundPageMessage {
    # Waits until the page's line is no longer "Checking the sound bank..." and differs from -Before.
    param([string]$Before = '', [int]$Seconds = 30)
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        Start-Sleep -Milliseconds 500
        $message = Get-SoundPageMessage
        if ($message -and $message -ne $Before -and $message -notmatch 'Checking the sound bank') { return $message }
    } while ((Get-Date) -lt $deadline)
    return (Get-SoundPageMessage)
}

function Get-SoundLogLine {
    if (-not (Test-Path -LiteralPath $soundLog)) { return @() }
    return @(Get-Content -LiteralPath $soundLog)
}

function Find-WindowWithButton {
    # The app's window (not the main one) that holds a button of that name; $null when none.
    param([Parameter(Mandatory)][string]$Name, [int]$Seconds = 10)
    return (Find-PopupNamed -Name $Name -Type Button -TimeoutSeconds $Seconds)
}

function Get-ParentWindow {
    # The window element an element sits in.
    param([Parameter(Mandatory)]$Element)
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $current = $Element
    while ($current -and $current.Current.ControlType -ne [System.Windows.Automation.ControlType]::Window) { $current = $walker.GetParent($current) }
    return $current
}

function Invoke-AudioExport {
    # File > Export as audio...: the window opens, -Fill sets its choices, Export... opens the save box, which gets the path. Returns the export window.
    param([Parameter(Mandatory)][string]$Path, [scriptblock]$Fill)
    Invoke-MenuLine -Label 'Export as audio' | Out-Null
    $window = Wait-ToolDialog -Seconds 8 -Title 'Export as audio'
    if (-not $window) { throw 'The Export as audio window did not open.' }
    if ($Fill) { & $Fill $window }
    Invoke-Element -Element (Find-In -Root $window -Name 'Export' -Type Button)
    Complete-FileBox -Path $Path -Button 'Save' | Out-Null
    return $window
}

function Wait-ExportWindowClosed {
    param([int]$Seconds = 120)
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        $open = @([WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle } | ForEach-Object { $script:Automation::FromHandle($_).Current.Name } | Where-Object { $_ -eq 'Export as audio' })
        if ($open.Count -eq 0) { return $true }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Get-OutFile {
    # The files of the export folder (names), sorted.
    return @(Get-ChildItem -LiteralPath $out -File | Sort-Object Name | ForEach-Object Name)
}

function Test-WaveFile {
    # Reads a WAV from disk: PASS when it is a RIFF WAVE file of 2 channels whose length lies between -Low and -High seconds and that is not silent.
    param([Parameter(Mandatory)][string]$Path, [double]$Low, [double]$High)
    if (-not (Test-Path -LiteralPath $Path)) { return @{ Passed = $false; Text = "no file $(Split-Path $Path -Leaf)" } }
    $info = Get-WaveInfo -Path $Path
    if (-not $info) { return @{ Passed = $false; Text = "$(Split-Path $Path -Leaf) is not a WAV file" } }
    $passed = $info.Channels -eq 2 -and $info.SampleRate -ge 22050 -and $info.Seconds -ge $Low -and $info.Seconds -le $High -and $info.Peak -gt 0.001 -and $info.RiffSizeOk
    return @{ Passed = $passed; Text = "$(Split-Path $Path -Leaf): $(Get-WaveText -Info $info)" }
}

Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $exePath -SongsRoot $root -Width 1600 -Height 1000 -SettingsTemplate $template -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    $title = $script:MainWindow.Current.Name
    Add-Result -Step "starts as the $edition edition (window '$title')" -Passed $(if ($Demo) { $title -like '*Demo*' } else { $title -notlike '*Demo*' })

    # ---- Settings > Sound ----
    Invoke-Check -Step 'Settings > Sound: both choices; Windows (simple) is saved and greys the bank buttons, ScoreShaper (fuller) comes back' -Check {
        Open-SettingsPage -Page 'Sound' | Out-Null
        $list = Find-ByName -Name 'Sound' -Type List
        $items = @($list.FindAll($script:Scope::Children, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))))
        $names = @($items | ForEach-Object { $_.Current.Name })
        $first = @($list.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() | ForEach-Object { $_.Current.Name }) -join ''
        Save-WalkFrame -Name '01-sound-page' | Out-Null
        Select-Element -Element ($items | Where-Object { $_.Current.Name -eq 'Windows (simple)' })
        Start-Sleep -Milliseconds 900
        $windowsSaved = (Get-SoundSetting).Engine
        $chooseOff = -not (Find-Element -Name 'Choose a sound bank').Current.IsEnabled
        Save-WalkFrame -Name '02-sound-windows' | Out-Null
        Select-Element -Element ($items | Where-Object { $_.Current.Name -eq 'ScoreShaper (fuller)' })
        Start-Sleep -Milliseconds 900
        $fullerSaved = (Get-SoundSetting).Engine
        $chooseOn = (Find-Element -Name 'Choose a sound bank').Current.IsEnabled
        @{ Passed = ($names -contains 'Windows (simple)' -and $names -contains 'ScoreShaper (fuller)' -and $first -eq 'ScoreShaper (fuller)' -and $windowsSaved -eq 'Windows' -and $chooseOff -and $fullerSaved -eq 'ScoreShaper' -and $chooseOn)
            Detail = "choices: $($names -join ', '); at start '$first'; saved $windowsSaved (bank buttons off: $chooseOff), then $fullerSaved (on: $chooseOn)" }
    }
    Invoke-Check -Step 'Settings > Sound: Choose a sound bank refuses a text file renamed to .sf2' -Check {
        $before = Get-SoundPageMessage
        Invoke-Element -Element (Find-Element -Name 'Choose a sound bank')
        Complete-FileBox -Path $fakeBank -Button 'Open' | Out-Null
        $message = Wait-SoundPageMessage -Before $before
        $bankPath = (Get-SoundSetting).BankPath
        Save-WalkFrame -Name '03-bank-refused' | Out-Null
        @{ Passed = ($message -and $message -notmatch 'is used from the next Play' -and $bankPath -eq ''); Detail = "said '$message'; saved bank '$bankPath'" }
    }
    Invoke-Check -Step 'Settings > Sound: a real SF2 (a copy of the bank) is taken, then Use the built-in bank goes back' -Check {
        $before = Get-SoundPageMessage
        Invoke-Element -Element (Find-Element -Name 'Choose a sound bank')
        Complete-FileBox -Path $otherBank -Button 'Open' | Out-Null
        $taken = Wait-SoundPageMessage -Before $before -Seconds 60
        $savedPath = (Get-SoundSetting).BankPath
        $builtIn = Find-Element -Name 'Use the built-in bank'
        $builtInOn = $builtIn.Current.IsEnabled
        Save-WalkFrame -Name '04-bank-taken' | Out-Null
        Invoke-Element -Element $builtIn
        $back = Wait-SoundPageMessage -Before $taken
        $backPath = (Get-SoundSetting).BankPath
        $builtInOff = -not (Find-Element -Name 'Use the built-in bank').Current.IsEnabled
        Save-WalkFrame -Name '05-bank-built-in' | Out-Null
        @{ Passed = ($taken -match 'Other-bank\.sf2 is used from the next Play' -and $savedPath -like '*Other-bank.sf2' -and $builtInOn -and $back -match "own sound bank is used from the next Play" -and $backPath -eq '' -and $builtInOff)
            Detail = "said '$taken' (saved '$savedPath', built-in button on: $builtInOn); then '$back' (saved '$backPath', button off: $builtInOff)" }
    }
    try { Close-SettingsPage } catch { Write-Output "settings: $($_.Exception.Message)" }

    # ---- Play: the sampled engine ----
    Open-WalkEditorSong -File 'Play.gp'
    Save-WalkFrame -Name '10-play-song' | Out-Null
    Invoke-Check -Step 'Play in the Editor plays through the sampled engine (sound.log says "sound ScoreShaper")' -Check {
        $linesBefore = (Get-SoundLogLine).Count
        Invoke-MenuLine -Label 'Play or pause' | Out-Null
        # 2 bars at 120 are 4 s; the line is written when the play ends.
        $deadline = (Get-Date).AddSeconds(15)
        $new = @()
        do {
            Start-Sleep -Milliseconds 1000
            $all = Get-SoundLogLine
            $new = @($all | Select-Object -Skip ([Math]::Min($linesBefore, $all.Count)))
        } while ($new.Count -eq 0 -and (Get-Date) -lt $deadline)
        if ($new.Count -eq 0) { Invoke-MenuLine -Label 'Play or pause' | Out-Null; Start-Sleep -Milliseconds 2000; $all = Get-SoundLogLine; $new = @($all | Select-Object -Skip $linesBefore) }
        $said = @(Get-WindowText | Where-Object { $_ -match "Windows' sound|sound bank|cannot" }) -join ' / '
        @{ Passed = (@($new | Where-Object { $_ -match 'sound ScoreShaper$' }).Count -ge 1); Detail = "new sound.log lines: $($new -join ' || '); app said '$said'" }
    }
    Add-Result -Step 'Play: the sound itself' -NotTestable -Detail 'not testable on the hidden desktop: nobody hears it (the walk plays at track volume 0)'

    # ---- Tuner ----
    Invoke-Check -Step 'Tools > Tuner... opens: no microphone sentence (or a note) and a button per string' -Check {
        Invoke-MenuLine -Label 'Tuner' | Out-Null
        $tuner = Wait-ToolDialog -Seconds 8 -Title 'Tuner'
        if (-not $tuner) { return @{ Passed = $false; Detail = 'no Tuner window' } }
        Start-Sleep -Milliseconds 2500
        $texts = Get-WindowText -Root $tuner
        $strings = @($tuner.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button))) |
                Where-Object { $_.Current.HelpText -like "Play this string's note*" } | ForEach-Object { $_.Current.Name })
        $noMicrophone = @($texts | Where-Object { $_ -like 'No microphone was found*' }) -join ''
        $other = @($texts | Where-Object { $_ -match 'microphone|Windows is not giving' -and $_ -notlike 'No microphone was found*' }) -join ' / '
        $note = (Find-In -Root $tuner -Name 'Note heard' -Type Text).Current.Name
        Save-WindowPicture -Window $tuner -Path (Join-Path $script:WalkFrames "$($script:WalkTag)-11-tuner.png") | Out-Null
        Close-StrayDialog
        $state = if ($noMicrophone) { "says '$noMicrophone'" } elseif ($other) { "says '$other'" } else { "listens (note text '$note')" }
        @{ Passed = ($strings.Count -eq 6); Detail = "$state; string buttons: $($strings -join ' ')" }
    }
    Add-Result -Step 'Tuner: the microphone reading and the string tones' -NotTestable -Detail 'not testable on the hidden desktop: no sound goes in or is heard (no string is pressed)'

    # ---- Export as audio ----
    if ($Demo) {
        Invoke-Check -Step 'Demo: File > Export as audio... is greyed' -Check {
            $on = Get-MenuLineState -Label 'Export as audio'
            Save-WalkFrame -Name '20-demo-export-menu' | Out-Null
            @{ Passed = (-not $on); Detail = "menu line on: $on" }
        }
        Invoke-Check -Step 'Demo: Find a tool says why Export as audio is off' -Check {
            Send-Key -Key Q -Ctrl -Wait 900
            $box = Find-PopupNamed -Name 'Tool name' -Type Edit
            if (-not $box) { return @{ Passed = $false; Detail = 'the Find a tool box did not open' } }
            Write-ElementValue -Element $box -Value 'Export as audio'
            Start-Sleep -Milliseconds 900
            $list = Find-PopupNamed -Name 'Tools found' -Type List
            # The row's name is what a screen reader says (FoundItem.ToString): "Export as audio..., File, off: <reason>"; the reason is also the line under the list.
            $itemCondition = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
            $row = @($list.FindAll($script:Scope::Descendants, $itemCondition) | Where-Object { $_.Current.Name -like 'Export as audio*' }) | Select-Object -First 1
            $rowName = if ($row) { $row.Current.Name } else { '' }
            $reason = if ($rowName -match 'off: (.+)$') { $Matches[1] } else { '' }
            $lineUnder = Find-PopupNamed -Name 'The Demo does not save.' -Type Text
            Save-WalkFrame -Name '21-demo-export-reason' | Out-Null
            Send-Key -Key Escape -Wait 600
            @{ Passed = ($reason -eq 'The Demo does not save.' -and $null -ne $lineUnder); Detail = "row '$rowName'; reason '$reason'; line under the list on show: $($null -ne $lineUnder)" }
        }
    } else {
        Open-DemoSong -File 'Export.gp' | Out-Null
        Select-FirstNote
        Save-WalkFrame -Name '20-export-song' | Out-Null
        Invoke-Check -Step 'Export as audio: whole song makes one WAV of the song''s length (8 s at 120)' -Check {
            $script:ExportWindowState = ''
            Invoke-AudioExport -Path (Join-Path $out 'Whole.wav') -Fill {
                param($window)
                $script:ExportWindowState = "selected bars on: $((Find-In -Root $window -Name 'Selected bars' -Type RadioButton).Current.IsEnabled)"
                Save-WindowPicture -Window $window -Path (Join-Path $script:WalkFrames "$($script:WalkTag)-21-export-window.png") | Out-Null
            } | Out-Null
            $closed = Wait-ExportWindowClosed
            $wave = Test-WaveFile -Path (Join-Path $out 'Whole.wav') -Low 7.9 -High 12
            $said = @(Get-WindowText | Where-Object { $_ -match 'Saved|Exported|\.wav' }) -join ' / '
            @{ Passed = ($closed -and $wave.Passed -and @(Get-OutFile).Count -eq 1); Detail = "$($wave.Text); files $((Get-OutFile) -join ', '); $($script:ExportWindowState); said '$said'" }
        }
        Invoke-Check -Step 'Export as audio: selected bars (bar 2) makes a WAV of one bar (2 s)' -Check {
            Select-BarRange -Bar 2
            Invoke-AudioExport -Path (Join-Path $out 'Bar2.wav') -Fill { param($window) Select-Element -Element (Find-In -Root $window -Name 'Selected bars' -Type RadioButton) } | Out-Null
            $closed = Wait-ExportWindowClosed
            $wave = Test-WaveFile -Path (Join-Path $out 'Bar2.wav') -Low 1.9 -High 4.5
            Send-Key -Key Escape -Wait 400
            @{ Passed = ($closed -and $wave.Passed); Detail = $wave.Text }
        }
        Invoke-Check -Step 'Export as audio: each track in its own file makes one WAV per track' -Check {
            Invoke-AudioExport -Path (Join-Path $out 'Tracks.wav') -Fill { param($window) Switch-ElementToggle -Element (Find-In -Root $window -Name 'Each track in its own file' -Type CheckBox) -On $true } | Out-Null
            $closed = Wait-ExportWindowClosed
            $guitar = Test-WaveFile -Path (Join-Path $out 'Tracks - Guitar.wav') -Low 7.9 -High 12
            $bass = Test-WaveFile -Path (Join-Path $out 'Tracks - Bass.wav') -Low 7.9 -High 12
            @{ Passed = ($closed -and $guitar.Passed -and $bass.Passed -and -not (Test-Path -LiteralPath (Join-Path $out 'Tracks.wav'))); Detail = "$($guitar.Text); $($bass.Text); files $((Get-OutFile) -join ', ')" }
        }
        Invoke-Check -Step 'Export as audio: a taken name asks Replace or Keep both; Keep both saves "Whole 2.wav" and keeps the old file' -Check {
            $oldHash = (Get-FileHash -LiteralPath (Join-Path $out 'Whole.wav')).Hash
            Invoke-MenuLine -Label 'Export as audio' | Out-Null
            $window = Wait-ToolDialog -Seconds 8 -Title 'Export as audio'
            Invoke-Element -Element (Find-In -Root $window -Name 'Export' -Type Button)
            Complete-FileBox -Path (Join-Path $out 'Whole.wav') -Button 'Save' | Out-Null
            $keep = Find-WindowWithButton -Name 'Keep both'
            if (-not $keep) { Close-StrayDialog; return @{ Passed = $false; Detail = 'no Replace or Keep both question' } }
            $question = Get-ParentWindow -Element $keep
            $hasReplace = [bool](Find-In -Root $question -Name 'Replace' -Type Button -TimeoutSeconds 1)
            Save-WindowPicture -Window $question -Path (Join-Path $script:WalkFrames "$($script:WalkTag)-22-taken-question.png") | Out-Null
            Invoke-Element -Element $keep
            $closed = Wait-ExportWindowClosed
            $second = Test-WaveFile -Path (Join-Path $out 'Whole 2.wav') -Low 7.9 -High 12
            $sameOld = (Get-FileHash -LiteralPath (Join-Path $out 'Whole.wav')).Hash -eq $oldHash
            @{ Passed = ($closed -and $hasReplace -and $second.Passed -and $sameOld); Detail = "question had Replace: $hasReplace; $($second.Text); old file unchanged: $sameOld" }
        }
        Invoke-Check -Step 'Export as audio: Replace writes over the taken file (no new name)' -Check {
            $before = Get-OutFile
            $oldTime = (Get-Item -LiteralPath (Join-Path $out 'Whole.wav')).LastWriteTimeUtc
            Start-Sleep -Milliseconds 1100
            Invoke-MenuLine -Label 'Export as audio' | Out-Null
            $window = Wait-ToolDialog -Seconds 8 -Title 'Export as audio'
            Invoke-Element -Element (Find-In -Root $window -Name 'Export' -Type Button)
            Complete-FileBox -Path (Join-Path $out 'Whole.wav') -Button 'Save' | Out-Null
            $replace = Find-WindowWithButton -Name 'Replace'
            if (-not $replace) { Close-StrayDialog; return @{ Passed = $false; Detail = 'no Replace or Keep both question' } }
            Invoke-Element -Element $replace
            $closed = Wait-ExportWindowClosed
            $newTime = (Get-Item -LiteralPath (Join-Path $out 'Whole.wav')).LastWriteTimeUtc
            $wave = Test-WaveFile -Path (Join-Path $out 'Whole.wav') -Low 7.9 -High 12
            $after = Get-OutFile
            @{ Passed = ($closed -and $newTime -gt $oldTime -and $wave.Passed -and ($after -join ',') -eq ($before -join ',')); Detail = "written again: $($newTime -gt $oldTime); $($wave.Text); files $($after -join ', ')" }
        }
        Invoke-Check -Step 'Export as audio: Stop on a long song (800 bars) leaves no file' -Check {
            Open-DemoSong -File 'Long.gp' | Out-Null
            Select-FirstNote
            $window = Invoke-AudioExport -Path (Join-Path $out 'Long.wav')
            # The Cancel button reads Stop while the sound is made (its UI Automation name stays Cancel).
            $progress = @(Get-WindowText -Root $window) -join ' / '
            $stop = Find-In -Root $window -Name 'Cancel' -Type Button
            $stopText = @($stop.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name }) -join ''
            Save-WindowPicture -Window $window -Path (Join-Path $script:WalkFrames "$($script:WalkTag)-23-export-running.png") | Out-Null
            Invoke-Element -Element $stop
            $closed = Wait-ExportWindowClosed -Seconds 60
            Start-Sleep -Milliseconds 1000
            $left = @(Get-ChildItem -LiteralPath $out -File | Where-Object { $_.Name -like 'Long*' } | ForEach-Object Name)
            $said = @(Get-WindowText | Where-Object { $_ -like 'Export stopped*' }) -join ''
            @{ Passed = ($closed -and $left.Count -eq 0 -and $stopText -eq 'Stop' -and $progress -match '(^| / )Progress( / |$)'); Detail = "window while running: '$progress', button '$stopText'; files named Long*: $($left -join ', '); said '$said'" }
        }
    }

    # ---- Add audio file ----
    Open-DemoSong -File 'Play.gp' | Out-Null
    Select-FirstNote
    Invoke-Check -Step 'Play > Add audio file... (a generated WAV) with a start of 1.5 s shows the Audio card and the waveform strip' -Check {
        Invoke-MenuLine -Label 'Add audio file' | Out-Null
        Complete-FileBox -Path $BackingSound -Button 'Open' | Out-Null
        $start = Wait-ToolDialog -Seconds 8 -Title 'ScoreShaper'
        if (-not $start) { return @{ Passed = $false; Detail = 'no Audio start window' } }
        $field = Find-In -Root $start -Type Edit
        $firstValue = $field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
        Write-ElementValue -Element $field -Value '1.5'
        Save-WindowPicture -Window $start -Path (Join-Path $script:WalkFrames "$($script:WalkTag)-30-audio-start.png") | Out-Null
        Confirm-Dialog -Dialog $start -Accept @('Add')
        Start-Sleep -Milliseconds 3000
        $card = Find-Element -Name 'Audio file' -TimeoutSeconds 10
        $cardName = @($card.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name }) -join ''
        $wave = Find-Element -Name 'Audio waveform' -TimeoutSeconds 5
        $waveBox = $wave.Current.BoundingRectangle
        Save-WalkFrame -Name '31-audio-added' | Out-Null
        @{ Passed = (-not $card.Current.IsOffscreen -and $cardName -like 'mix*' -and -not $wave.Current.IsOffscreen -and $waveBox.Width -gt 100 -and $waveBox.Height -gt 4); Detail = "start field at first '$firstValue'; card shows '$cardName' (tip '$($card.Current.HelpText)'); waveform $([int]$waveBox.Width)x$([int]$waveBox.Height)" }
    }
    Invoke-Check -Step 'Audio card: the file name button asks the start again (shows 1.5) and takes 0' -Check {
        Invoke-Element -Element (Find-Element -Name 'Audio file')
        $start = Wait-ToolDialog -Seconds 8 -Title 'ScoreShaper'
        if (-not $start) { return @{ Passed = $false; Detail = 'no Audio start window' } }
        $field = Find-In -Root $start -Type Edit
        $shown = $field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
        Write-ElementValue -Element $field -Value '0'
        Confirm-Dialog -Dialog $start -Accept @('OK')
        Start-Sleep -Milliseconds 800
        $saved = Get-Content -LiteralPath (Join-Path $script:AppDataFolder 'backing-audio.json') -Raw -ErrorAction Ignore
        @{ Passed = ($shown -eq '1.5' -and $saved -match '"Offset\w*"\s*:\s*0\b'); Detail = "field showed '$shown'; backing-audio.json: $($saved -replace '\s+', ' ')" }
    }
    Invoke-Check -Step 'Audio card in the mixer strip: its volume shows with the mixer (on at start), View > Mixer hides it and brings it back' -Check {
        # The Editor starts with the mixer on (EditorViewModel isMixerShown = true), so the volume is there first, then View > Mixer switches it off and on.
        $sliderCondition = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Volume of audio')
        $slider = Find-Element -Name 'Volume of audio' -TimeoutSeconds 5
        $value = $slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value
        Save-WalkFrame -Name '32-audio-mixer' | Out-Null
        Invoke-MenuLine -Label 'Mixer' | Out-Null
        Start-Sleep -Milliseconds 1200
        $hidden = @($script:MainWindow.FindAll($script:Scope::Descendants, $sliderCondition) | Where-Object { -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty })
        Invoke-MenuLine -Label 'Mixer' | Out-Null
        Start-Sleep -Milliseconds 1200
        $back = @($script:MainWindow.FindAll($script:Scope::Descendants, $sliderCondition) | Where-Object { -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty })
        @{ Passed = (-not $slider.Current.IsOffscreen -and $value -gt 0 -and $hidden.Count -eq 0 -and $back.Count -eq 1); Detail = "volume $value; on show with the mixer off: $($hidden.Count), on again: $($back.Count)" }
    }
    Invoke-Check -Step 'Audio card: Remove asks, then the card and the waveform strip go' -Check {
        Invoke-Element -Element (Find-Element -Name 'Remove audio')
        $question = Wait-ToolDialog -Seconds 6
        if (-not $question) { return @{ Passed = $false; Detail = 'no question' } }
        Confirm-Dialog -Dialog $question -Accept @('Remove audio')
        Start-Sleep -Milliseconds 1200
        $card = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Audio file'))) | Where-Object { -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty })
        $wave = @($script:MainWindow.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Audio waveform'))) | Where-Object { -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty })
        Save-WalkFrame -Name '33-audio-removed' | Out-Null
        @{ Passed = ($card.Count -eq 0 -and $wave.Count -eq 0); Detail = "card on show: $($card.Count); waveform on show: $($wave.Count)" }
    }
    Add-Result -Step 'Add audio file: the recording heard in sync, and a drop on the Editor' -NotTestable -Detail 'not testable on the hidden desktop: nobody hears it, and UI Automation has no drag and drop'

    Add-Result -Step 'the app is still running and answering' -Passed ((-not $script:AppProcess.HasExited) -and $script:AppProcess.Responding)
}
Add-Result -Step 'no new problem log' -Passed ((Get-NewProblemLogCount) -eq $logsAtStart)
Write-Walk290Summary
if (Test-WalkFailed) { exit 1 }

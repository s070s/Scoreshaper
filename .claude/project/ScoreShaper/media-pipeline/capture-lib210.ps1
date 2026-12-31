#Requires -Version 7
# Story recorder and helpers of the 2.10.0 video captures (../archive/SCRIPT-2026-12.md): one story per video, frames of the window every ~150 ms while the steps run
# (the same scene.json shape capture-scenes22.ps1 writes for make-video22.ps1: frames with their time, pointer moves, clicks with the clicked element's box, keys),
# the app silent (appaudio-lib), the app's own sound made with File > Export as audio (N2), play-line frames (N1) and fret clicks (N3).
# Dot-source after session.ps1, capture-lib.ps1, editor-lib.ps1, walk290-lib.ps1, walk2100-lib.ps1 and appaudio-lib.ps1; run through run-on-desktop.ps1.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$script:Media210 = Join-Path $env:TEMP 'claude/ss-media'
$script:AudioFolder210 = Join-Path $script:Media210 'audio/210'
$script:FramesFolder210 = Join-Path $script:Media210 'frames'
$script:Story = @{ Name = ''; Folder = ''; Scene = 'start'; Recording = $false; Facts = [ordered]@{}; Sounds = [System.Collections.Generic.List[object]]::new() }
$script:StoryClock = [System.Diagnostics.Stopwatch]::new()
$script:StoryFrames = [System.Collections.Generic.List[object]]::new()
$script:StoryEvents = [System.Collections.Generic.List[object]]::new()
$script:WhileUiaWaits = { if ($script:Story.Recording) { Add-StoryFrame } else { Start-Sleep -Milliseconds 10 } }
# More keys for Send-Key (walk290-lib has the first part of the table).
foreach ($letter in [char[]]'ABCDEFGHIJKLMNOPQRSTUVWXYZ') { $script:Vk[[string]$letter] = [int]$letter }
foreach ($number in 1..12) { $script:Vk["F$number"] = 0x6F + $number }
$script:Vk['Plus'] = 0xBB; $script:Vk['Minus'] = 0xBD

# ---- Story recording --------------------------------------------------------------------------------------------


$script:StoryOffsetMs = 0
$script:StoryPausedAt = -1

function Get-StoryMs {
    # The story's own time: the clock without the stretches spent between Suspend-Story and Resume-Story (set-up steps nobody should watch).
    [CmdletBinding()]
    param()
    $now = if ($script:StoryPausedAt -ge 0) { $script:StoryPausedAt } else { $script:StoryClock.ElapsedMilliseconds }
    return $now - $script:StoryOffsetMs
}

function Suspend-Story {
    # No frames and no time counted until Resume-Story: for steps that only prepare (choosing bars, a track, a song) and must not be filmed.
    [CmdletBinding()]
    param()
    if ($script:StoryPausedAt -ge 0) { return }
    $script:StoryPausedAt = $script:StoryClock.ElapsedMilliseconds
    $script:Story.Recording = $false
}

function Resume-Story {
    [CmdletBinding()]
    param()
    if ($script:StoryPausedAt -lt 0) { return }
    $script:StoryOffsetMs += $script:StoryClock.ElapsedMilliseconds - $script:StoryPausedAt
    $script:StoryPausedAt = -1
    $script:Story.Recording = $true
}
function Start-Story {
    [CmdletBinding()]
    # -Continue goes on with the frames, events, facts and sounds an earlier session of the same story wrote (a story of two app sessions, e.g. two folders);
    # its time starts 1.5 s after the last frame of the earlier part.
    param([Parameter(Mandatory)][string]$Name, [switch]$Continue)
    $folder = Join-Path $script:FramesFolder210 "210-$Name"
    $script:Story.Name = $Name
    $script:Story.Folder = $folder
    $script:Story.Scene = 'start'
    $script:Story.Facts = [ordered]@{}
    $script:Story.Sounds = [System.Collections.Generic.List[object]]::new()
    $script:StoryFrames.Clear()
    $script:StoryEvents.Clear()
    $script:StoryClock.Restart()
    $script:StoryOffsetMs = 0
    $script:StoryPausedAt = -1
    if ($Continue -and (Test-Path -LiteralPath (Join-Path $folder 'scene.json'))) {
        $before = Get-Content -LiteralPath (Join-Path $folder 'scene.json') -Raw | ConvertFrom-Json -AsHashtable
        foreach ($frame in $before.frames) { $script:StoryFrames.Add($frame) }
        foreach ($event in $before.events) { $script:StoryEvents.Add($event) }
        $lastMs = ($before.frames | ForEach-Object { [long]$_.ms } | Measure-Object -Maximum).Maximum
        $script:StoryOffsetMs = -($lastMs + 1500)
        $oldFacts = Get-Content -LiteralPath (Join-Path $folder 'facts.json') -Raw | ConvertFrom-Json -AsHashtable
        foreach ($key in $oldFacts.Keys) { $script:Story.Facts[$key] = $oldFacts[$key] }
        foreach ($sound in @(Get-Content -LiteralPath (Join-Path $folder 'sounds.json') -Raw | ConvertFrom-Json -AsHashtable)) { $script:Story.Sounds.Add($sound) }
        Remove-Item -LiteralPath (Join-Path $folder 'complete.txt'), (Join-Path $folder 'partial.txt') -Force -ErrorAction Ignore
    } else {
        Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction Ignore
        New-Item -ItemType Directory -Force -Path $folder | Out-Null
    }
    $script:Story.Recording = $true
}

function Set-StoryScene {
    # Marks where a scene of the plan table begins (the renderer cuts the story at these marks).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name)
    $script:Story.Scene = $Name
    $script:StoryEvents.Add([ordered]@{ ms = (Get-StoryMs); kind = 'scene'; text = $Name })
}

function Add-StoryFact {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Key, [Parameter(Mandatory)]$Value)
    $script:Story.Facts[$Key] = $Value
    Write-Output "fact ${Key}: $Value"
}

function Add-StoryFrame {
    # The window with its open pop-ups (menus, drop-downs, dialogs) drawn where they are.
    [CmdletBinding()]
    param()
    if ($script:StoryPausedAt -ge 0) { return }
    $milliseconds = Get-StoryMs
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    $frame = Get-WindowImage $script:MainHandle
    if (-not $frame) { return }
    $graphics = [System.Drawing.Graphics]::FromImage($frame)
    try {
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            if ($handle -eq $script:MainHandle) { continue }
            $popupBox = [WindowShot]::Bounds($handle)
            $popup = Get-WindowImage $handle
            if (-not $popup) { continue }
            try {
                $popup.MakeTransparent([System.Drawing.Color]::FromArgb(0, 0, 0))
                $graphics.DrawImage($popup, $popupBox.Left - $windowBox.Left, $popupBox.Top - $windowBox.Top)
            } finally { $popup.Dispose() }
        }
        # A Windows file box (Open, Save as) is a native dialog of the process, not a WPF window: drawn too, so the save box of an export is in the frames.
        foreach ($handle in [WalkWindow]::ProcessWindows([uint32]$script:AppProcess.Id)) {
            if ($handle -eq $script:MainHandle) { continue }
            try { $className = $script:Automation::FromHandle($handle).Current.ClassName } catch { continue }
            if ($className -ne '#32770') { continue }
            $dialogBox = [WindowShot]::Bounds($handle)
            $dialog = Get-WindowImage $handle
            if (-not $dialog) { continue }
            try { $graphics.DrawImage($dialog, $dialogBox.Left - $windowBox.Left, $dialogBox.Top - $windowBox.Top) } finally { $dialog.Dispose() }
        }
        $name = '{0:D6}.png' -f ($script:StoryFrames.Count + 1)
        $frame.Save((Join-Path $script:Story.Folder $name), [System.Drawing.Imaging.ImageFormat]::Png)
        $script:StoryFrames.Add([ordered]@{ file = $name; ms = $milliseconds; scene = $script:Story.Scene })
    } finally {
        $graphics.Dispose()
        $frame.Dispose()
    }
}

function Wait-Story {
    # Frames for this long (each frame takes ~100-200 ms to take and save).
    [CmdletBinding()]
    param([Parameter(Mandatory)][int]$Milliseconds)
    $until = $script:StoryClock.ElapsedMilliseconds + $Milliseconds
    do { Add-StoryFrame } while ($script:StoryClock.ElapsedMilliseconds -lt $until)
}

function Get-StoryBox {
    # The box of an element in window pixels: x, y, width, height.
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Element)
    $box = $Element.Current.BoundingRectangle
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    return @([int]($box.Left - $windowBox.Left), [int]($box.Top - $windowBox.Top), [int]$box.Width, [int]$box.Height)
}

function Move-StoryPointer {
    # The pointer goes to the middle of a box (a click event with the box is logged with -Click: the renderer zooms to it and rings it).
    [CmdletBinding()]
    param([Parameter(Mandatory)][int[]]$Box, [switch]$Click, [int]$Travel = 450)
    $x = $Box[0] + [int]($Box[2] / 2)
    $y = $Box[1] + [int]($Box[3] / 2)
    $script:StoryEvents.Add([ordered]@{ ms = (Get-StoryMs); kind = 'move'; x = $x; y = $y })
    Wait-Story $Travel
    if ($Click) { $script:StoryEvents.Add([ordered]@{ ms = (Get-StoryMs); kind = 'click'; x = $x; y = $y; box = $Box }) }
}

function Add-StoryKey {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Text)
    $script:StoryEvents.Add([ordered]@{ ms = (Get-StoryMs); kind = 'key'; text = $Text })
}

function Add-StoryMark {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Text)
    $script:StoryEvents.Add([ordered]@{ ms = (Get-StoryMs); kind = 'mark'; text = $Text })
}

function Invoke-StoryElement {
    # The pointer goes to the element and clicks it (UI Automation does the real work), then frames go on for -After ms.
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Element, [int]$After = 900)
    Move-StoryPointer -Box (Get-StoryBox $Element) -Click
    try { Invoke-Element -Element $Element } catch {
        try { Switch-ElementToggle -Element $Element } catch { Select-Element -Element $Element }
    }
    Wait-Story $After
}

function Find-StoryVisible {
    [CmdletBinding()]
    # -MinTop skips what sits above a screen line: the menu bar has a "Play" menu above the toolbar's Play button.
    param([Parameter(Mandatory)][string]$Name, [int]$MinTop = 0, [switch]$ButtonOnly)
    $named = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)
    $found = @($script:MainWindow.FindAll($script:Scope::Descendants, $named) | Where-Object { -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty -and $_.Current.BoundingRectangle.Top -ge $MinTop -and (-not $ButtonOnly -or $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button) })[0]
    if (-not $found) { throw "Nothing named '$Name' is on show." }
    return $found
}

function Send-StoryKey {
    # One key with its modifiers (walk290-lib's Send-Key, which waits ~1 s), logged as a key cap.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Key, [switch]$Ctrl, [switch]$Shift, [switch]$Alt, [int]$After = 500)
    $text = (@(if ($Ctrl) { 'Ctrl' }; if ($Shift) { 'Shift' }; if ($Alt) { 'Alt' }; $Key) -join '+')
    Add-StoryKey $text
    Send-Key -Key $Key -Ctrl:$Ctrl -Shift:$Shift -Alt:$Alt -Wait 100
    Wait-Story $After
}

function Send-StoryPlainKey {
    # A quick key without modifiers (posted, 60 ms) followed by one frame: typing one frame per key.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Key, [int]$After = 250, [string]$Cap = '')
    Add-StoryKey $(if ($Cap) { $Cap } else { $Key })
    [EditorInput]::Key($script:MainHandle, $script:Vk[$Key], 60)
    Wait-Story $After
}

function Invoke-StoryMenuLine {
    # The pointer goes to the menu title, the menu opens, the line (or a group and then the line) is chosen: all of it filmed.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Label, [string]$Key = '', [int]$After = 900)
    $path = Find-MenuPath -Label $Label
    $title = Find-Element -Name "$($path.Menu) menu"
    Move-StoryPointer -Box (Get-StoryBox $title) -Click
    $lines = Open-MenuBarMenu -Name $path.Menu
    if (-not $lines) { throw "The $($path.Menu) menu did not open." }
    Wait-Story 600
    foreach ($name in $path.Group) {
        $groupLine = Find-Line -Lines $lines -Name $name
        if (-not $groupLine) { throw "No group '$name' in the $($path.Menu) menu." }
        Move-StoryPointer -Box (Get-StoryBox $groupLine)
        $groupLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Wait-Story 500
        $lines = Get-OpenMenuLine
    }
    $target = Find-Line -Lines $lines -Name $Label
    if (-not $target) { throw "No line '$Label' in the $($path.Menu) menu." }
    if (-not $target.Current.IsEnabled) { throw "The line '$Label' is off." }
    Move-StoryPointer -Box (Get-StoryBox $target) -Click
    if ($Key) { Add-StoryKey $Key }
    Invoke-Element -Element $target
    Wait-Story $After
}

function Select-StoryChoice {
    # A drop-down of the main window (or of -Root): the pointer to it, opened, the choice picked.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$BoxName, [Parameter(Mandatory)][string]$Choice, $Root = $script:MainWindow)
    $comboCondition = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $BoxName)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox)))
    $box = @($Root.FindAll($script:Scope::Descendants, $comboCondition) | Where-Object { -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty })[0]
    if (-not $box) { throw "No drop-down '$BoxName' on show." }
    Move-StoryPointer -Box (Get-StoryBox $box) -Click
    Expand-Element -Element $box
    Wait-Story 600
    $listItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $items = @($box.FindAll($script:Scope::Descendants, $listItem))
    $item = @($items | Where-Object { $_.Current.Name -eq $Choice })[0]
    if (-not $item) { $item = @($items | Where-Object { $_.Current.Name -like "$Choice*" })[0] }
    if (-not $item) { throw "No choice '$Choice' in $BoxName (choices: $((@($items | Select-Object -First 12 | ForEach-Object { $_.Current.Name })) -join ', '))." }
    try { Show-ElementInView -Element $item } catch { Write-Verbose 'in view' }
    Wait-Story 300
    Move-StoryPointer -Box (Get-StoryBox $item) -Click
    Select-Element -Element $item
    try { $box.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'collapse' }
    Wait-Story 700
}

function Complete-Story {
    # Writes scene.json (frames, events), facts.json, sounds.json and the marker that tells a later run this story is done.
    [CmdletBinding()]
    param([switch]$Partial)
    $script:Story.Recording = $false
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    $scene = [ordered]@{ width = $windowBox.Right - $windowBox.Left; height = $windowBox.Bottom - $windowBox.Top; frames = $script:StoryFrames; events = $script:StoryEvents }
    $scene | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $script:Story.Folder 'scene.json') -Encoding utf8NoBOM
    $script:Story.Facts | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $script:Story.Folder 'facts.json') -Encoding utf8NoBOM
    ConvertTo-Json -InputObject @($script:Story.Sounds) -Depth 4 | Set-Content -LiteralPath (Join-Path $script:Story.Folder 'sounds.json') -Encoding utf8NoBOM
    # A partial story (more sessions follow) gets no complete.txt, so a failed run starts the whole story again.
    # A story with a failed scene (facts.json "failed:<scene>") is not complete either: the next run does it again.
    $failedScenes = @($script:Story.Facts.Keys | Where-Object { $_ -like 'failed:*' })
    $markerName = if ($failedScenes.Count -gt 0) { 'incomplete.txt' } elseif ($Partial) { 'partial.txt' } else { 'complete.txt' }
    Set-Content -LiteralPath (Join-Path $script:Story.Folder $markerName) -Value (Get-Date -Format o) -Encoding utf8NoBOM
    if ($failedScenes.Count -gt 0) { Write-Output "story $($script:Story.Name) is INCOMPLETE: $($failedScenes -join ', ')" }
    Write-Output "story $($script:Story.Name): $($script:StoryFrames.Count) frames, $([int]($script:StoryClock.ElapsedMilliseconds / 1000)) s, $($script:Story.Sounds.Count) sounds"
}

function Invoke-StorySession {
    # One fresh app session for one story (skipped when its folder has complete.txt): settings backed up and restored by Invoke-CaptureSession,
    # the app muted from its start, the story recorded around -Body. The sound files a body writes are listed with Add-StorySound.
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][scriptblock]$Body,
        [Parameter(Mandatory)][string]$SongsRoot,
        [string]$InputFolder = 'T:\Guitar Tabs',
        [string]$OutputFolder = 'T:\Practice Parts',
        [string]$ExePath = $script:DefaultExePath,
        [string]$SettingsTemplate,
        [switch]$Force,
        # More sessions of this story follow (-Partial) or this one goes on after an earlier session (-Continue).
        [switch]$Partial,
        [switch]$Continue
    )
    $marker = Join-Path $script:FramesFolder210 "210-$Name/complete.txt"
    if (-not $Continue -and (Test-Path -LiteralPath $marker) -and -not ($Force -or $script:ForceStories)) { Write-Output "story $Name is complete; skipped"; return }
    Write-Output "=== story $Name"
    $captureFolder = Join-Path $script:FramesFolder210 "210-$Name-startup"
    Invoke-CaptureSession -Media $script:Media210 -FrameFolder $captureFolder -ExePath $ExePath -SongsRoot $SongsRoot -InputFolder $InputFolder -OutputFolder $OutputFolder `
        -SettingsTemplate $SettingsTemplate -StartTimeoutSeconds 300 -Width 1936 -Height 1168 -Scene {
        trap { Write-Output "ERROR in story ${Name}: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; Get-AppMuteLog | ForEach-Object { "MUTE $_" }; throw }
        Start-AppMute -ProcessId $script:AppProcess.Id
        Start-Story -Name $Name -Continue:$Continue
        try {
            & $Body
            Complete-Story -Partial:$Partial
        } finally {
            Get-AppMuteLog | ForEach-Object { Write-Output "MUTE $_" }
            Stop-AppMute
            $script:Story.Recording = $false
        }
    }
    Remove-Item -LiteralPath $captureFolder -Recurse -Force -ErrorAction Ignore
}

# ---- Editor steps -----------------------------------------------------------------------------------------------

function New-StorySettings {
    # The settings every story starts from: the demo template, the dark look of the 2.2 videos, the Editor silent for typed notes, the roll's first-use tip seen.
    [CmdletBinding()]
    param([string]$Name = 'story210', [hashtable]$Editor = @{}, [hashtable]$Extra = @{})
    $settings = Get-Content -LiteralPath (Join-Path $script:Media210 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
    $settings['Look'] = @{ Theme = 'Dark'; MainColour = 'ScoreShaperBlue'; Motion = 'FollowWindows' }
    $settings['Editor'] = @{ HearEnteredNotes = $false; MuteHiddenTracks = $false; PlayLineIsBar = $true; RollTipShown = $true; RollLaneShown = $true }
    foreach ($key in $Editor.Keys) { $settings['Editor'][$key] = $Editor[$key] }
    foreach ($path in $Extra.Keys) { $group, $key = $path -split '\.', 2; if (-not $settings.ContainsKey($group)) { $settings[$group] = @{} }; $settings[$group][$key] = $Extra[$path] }
    $path = Join-Path $script:Media210 "settings-template-$Name.json"
    $settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
    return $path
}

function Show-StoryOnlyTrack {
    # Only the tracks whose name matches are shown on the sheet (the others still sound); -All shows every match, else the first. The track strip has a
    # check box "Show <track>" and a button named after the track per track; the first match also becomes the active track. Returns the track names.
    [CmdletBinding()]
    param([string]$Pattern = 'Guitar|Gtr|Lead|Rhythm', [switch]$All)
    $strip = Find-Element -Name 'Track strip' -TimeoutSeconds 20
    $checkType = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)
    $boxes = @($strip.FindAll($script:Scope::Descendants, $checkType) | Where-Object { $_.Current.Name -like 'Show *' })
    $trackNames = @($boxes | ForEach-Object { $_.Current.Name -replace '^Show ', '' })
    $keep = -1
    for ($index = 0; $index -lt $trackNames.Count; $index++) { if ($trackNames[$index] -match $Pattern) { $keep = $index; break } }
    if ($keep -lt 0) { throw "No track name matches '$Pattern' (tracks: $($trackNames -join ' ; '))." }
    for ($index = 0; $index -lt $boxes.Count; $index++) {
        $shown = if ($All) { $trackNames[$index] -match $Pattern } else { $index -eq $keep }
        # A song just opened rebuilds the strip for a moment: the check box may not offer its toggle yet, so try again a few times.
        for ($try = 1; $try -le 6; $try++) {
            try { Switch-ElementToggle -Element $boxes[$index] -On $shown; break } catch {
                if ($try -eq 6) { throw }
                Start-Sleep -Milliseconds 800
                $boxes = @($strip.FindAll($script:Scope::Descendants, $checkType) | Where-Object { $_.Current.Name -like 'Show *' })
            }
        }
    }
    Start-Sleep -Milliseconds 1200
    Select-StoryTrack -Pattern ('^' + [regex]::Escape($trackNames[$keep]) + '$')
    return $trackNames
}

function Open-StoryEditorSong {
    # The Editor, the files panel, the song named by -File (a start of the name), the panel closed again; -Track keeps one guitar track on the sheet.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$File, [string]$Track = '', [switch]$KeepFilesPanel, [switch]$NoFirstNote)
    Show-Area -Area 'Editor'
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Verbose 'no first-use tip' }
    $files = Find-Element -Name 'Files panel'
    if ($files.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne 'On') { Switch-ElementToggle -Element $files }
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File $File | Out-Null
    if (-not $KeepFilesPanel) { Switch-ElementToggle -Element (Find-Element -Name 'Files panel') -On $false; Start-Sleep -Milliseconds 800 }
    if ($Track) { Show-StoryOnlyTrack -Pattern $Track | Out-Null }
    if (-not $NoFirstNote) { Select-FirstNote }
}

function Open-StoryFileByPath {
    # File > Open song with a path (the Windows Open box gets it): for a song that is not in the files panel (a result file of a run).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    Invoke-MenuLine -Label 'Open song' | Out-Null
    Complete-FileBox -Path $Path -Button 'Open' | Out-Null
    Start-Sleep -Milliseconds 3000
    [void](Clear-RecoveryQuestion)
}

# ---- N1: play-line frames with the app silent -----------------------------------------------------------------------

function Assert-SilentEngine {
    # Playing is allowed only with the app's own sound (a Windows audio session that this script mutes). Windows' simple sound goes to the
    # system synthesizer, which cannot be muted per program, so a story never presses Play with it.
    [CmdletBinding()]
    param()
    $settingsPath = Join-Path $script:AppDataFolder 'settings.json'
    $settings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
    if ($settings.PSObject.Properties.Name -contains 'Sound' -and $settings.Sound.Engine -eq 'Windows') { throw 'Play is refused: the sound is Windows (simple) and cannot be muted.' }
    if ([AppAudio]::SessionsSeen -gt 0 -and [AppAudio]::FirstSeenMuted -eq 0) { Write-Output 'note: the first sight of the audio session was not muted yet (the thread muted it at once)' }
}

function Start-StoryPlay {
    # N1: Play with the toolbar button (pointer and click filmed), then frames every ~100 ms for -Seconds, the audio session checked muted.
    [CmdletBinding()]
    param([int]$Seconds = 5, [switch]$Selection, [switch]$KeepPlaying, [int]$FrameGap = 60)
    Assert-SilentEngine
    $play = Find-StoryVisible 'Play' -ButtonOnly
    Move-StoryPointer -Box (Get-StoryBox $play) -Click
    Invoke-Element -Element $play
    $until = $script:StoryClock.ElapsedMilliseconds + $Seconds * 1000
    while ($script:StoryClock.ElapsedMilliseconds -lt $until) { Add-StoryFrame; Start-Sleep -Milliseconds $FrameGap }
    if ([AppAudio]::SessionsSeen -gt 0) { Add-StoryMark "audio session muted: first sight muted=$([AppAudio]::FirstSeenMuted)" }
    if (-not $KeepPlaying) { Stop-StoryPlay }
}

function Stop-StoryPlay {
    [CmdletBinding()]
    param()
    try { Invoke-StoryElement (Find-StoryVisible 'Stop playing') -After 500 } catch { Write-Verbose 'it had stopped' }
}

# ---- N2: the app's own sound as a WAV file -------------------------------------------------------------------------

function Add-StorySound {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Moment, [Parameter(Mandatory)][string]$Path, [string]$Note = '')
    $info = Get-WaveInfo -Path $Path
    $script:Story.Sounds.Add([ordered]@{ moment = $Moment; file = $Path; seconds = $info.Seconds; peak = $info.Peak; note = $Note })
    Write-Output "sound ${Moment}: $(Split-Path $Path -Leaf) $(Get-WaveText -Info $info)"
}

function Export-StoryAudio {
    # N2: File > Export as audio for the whole song or the selected bars (-EachTrack: one file per track); the window and the progress are filmed when -Film.
    # Returns the WAV's path (for -EachTrack the app adds " - <track>" to the name: the files that exist are returned as an array).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path, [switch]$SelectedBars, [switch]$EachTrack, [switch]$Film, [string]$Moment = '', [int]$TimeoutSeconds = 600)
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
    $stem = [IO.Path]::GetFileNameWithoutExtension($Path)
    foreach ($old in @(Get-ChildItem -LiteralPath (Split-Path -Parent $Path) -Filter "$stem*.wav" -File)) { Remove-Item -LiteralPath $old.FullName -Force }
    if ($Film) { Invoke-StoryMenuLine -Label 'Export as audio' -After 300 } else { Suspend-Story; Invoke-MenuLine -Label 'Export as audio' | Out-Null }
    $window = Wait-ToolDialog -Seconds 8 -Title 'Export as audio'
    if (-not $window) { throw 'The Export as audio window did not open.' }
    Start-Sleep -Milliseconds 600
    if ($SelectedBars) {
        $radio = Find-In -Root $window -Name 'Selected bars' -Type RadioButton
        if ($Film) { Move-StoryPointer -Box (Get-StoryBox $radio) -Click }
        Select-Element -Element $radio
    } else {
        $radio = Find-In -Root $window -Name 'Whole song' -Type RadioButton
        if ($Film) { Move-StoryPointer -Box (Get-StoryBox $radio) -Click }
        Select-Element -Element $radio
    }
    if ($EachTrack) { Switch-ElementToggle -Element (Find-In -Root $window -Name 'Each track in its own file' -Type CheckBox) -On $true }
    if ($Film) { Wait-Story 1200 }
    $exportButton = Find-In -Root $window -Name 'Export' -Type Button
    if ($Film) { Move-StoryPointer -Box (Get-StoryBox $exportButton) -Click }
    Invoke-Element -Element $exportButton
    Complete-FileBox -Path $Path -Button 'Save' | Out-Null
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ((Get-Date) -lt $deadline) {
        $open = @([WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id) | Where-Object { $_ -ne $script:MainHandle } |
                ForEach-Object { $script:Automation::FromHandle($_).Current.Name } | Where-Object { $_ -eq 'Export as audio' })
        if ($open.Count -eq 0) { break }
        if ($Film) { Add-StoryFrame; Start-Sleep -Milliseconds 100 } else { Start-Sleep -Milliseconds 400 }
    }
    $script:LastExportSeconds = [math]::Round($clock.Elapsed.TotalSeconds, 1)
    if ($Film) { Wait-Story 1500 }
    $files = @(Get-ChildItem -LiteralPath (Split-Path -Parent $Path) -Filter "$stem*.wav" -File | ForEach-Object FullName)
    if ($files.Count -eq 0) { throw "The export made no file named $stem*.wav." }
    if (-not $Film) { Resume-Story }
    if ($Moment) { foreach ($file in $files) { Add-StorySound -Moment $Moment -Path $file } }
    return $files
}

function Move-StoryCursorToBar {
    # The cursor to the first beat of a bar (Ctrl+Home, then Next bar presses; the transport button name from capture-scenes22).
    [CmdletBinding()]
    param([Parameter(Mandatory)][int]$Bar)
    Move-ToBeat -Bar $Bar -Beat 1
}

# ---- N3: fret clicks in the Fretboard pane ---------------------------------------------------------------------------

function Get-FretPoint {
    # The window point (x, y) of a fret on a string in the Fretboard pane ("Fretboard strings and frets"), from the pane's box. Measured on the 2.10.0 pane
    # (1470 x 150 px): the nut is at 6.3 % of the width, every fret is 3.925 % wide (equal spacing), fret 0 (the open string) is drawn left of the nut,
    # the first string (high E) is at 12.7 % of the height and each lower string 14.7 % further down.
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Pane, [Parameter(Mandatory)][int]$String, [Parameter(Mandatory)][int]$Fret)
    $box = $Pane.Current.BoundingRectangle
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    $nutX = $box.Left + $box.Width * 0.0633
    $fretWidth = $box.Width * 0.03925
    $x = if ($Fret -eq 0) { $nutX - $fretWidth } else { $nutX + $fretWidth * ($Fret - 0.5) }
    $y = $box.Top + $box.Height * (0.1267 + 0.1467 * ($String - 1))
    return @([int]($x - $windowBox.Left), [int]($y - $windowBox.Top))
}

function Invoke-StoryFretClick {
    # N3: the pointer to a fret and a posted click on it (the Fretboard pane takes it as the mouse would: a note at the cursor).
    [CmdletBinding()]
    param([Parameter(Mandatory)][int]$String, [Parameter(Mandatory)][int]$Fret, [int]$After = 600)
    $pane = Find-StoryVisible 'Fretboard strings and frets'
    $point = Get-FretPoint -Pane $pane -String $String -Fret $Fret
    Move-StoryPointer -Box @(($point[0] - 14), ($point[1] - 14), 28, 28) -Click
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    $client = [EditorInput]::ToClient($script:MainHandle, $windowBox.Left + $point[0], $windowBox.Top + $point[1])
    [EditorInput]::Click($script:MainHandle, $client.X, $client.Y)
    Wait-Story $After
}


# ---- Batch steps (Start page) -----------------------------------------------------------------------------------

function Show-StoryFolder {
    [CmdletBinding()]
    param([int]$After = 900)
    Move-StoryPointer -Box (Get-StoryBox (Find-Element -AutomationId 'SongsFolderBox'))
    Wait-Story $After
}

function Select-StoryPreset {
    # The preset list opened with a click, the words typed, the line pointed at, Enter pressed; frames all along.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Search, [Parameter(Mandatory)][string]$PresetName)
    $button = Find-Element -AutomationId 'PresetButton'
    if ($button.Current.Name -eq "Preset: $PresetName") { Wait-Story 800; return }
    Move-StoryPointer -Box (Get-StoryBox $button) -Click
    $button.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Wait-Story 700
    $searchBox = Find-PopupElement -AutomationId 'PresetSearchBox'
    Write-ElementValue -Element $searchBox -Value $Search
    Wait-Story 800
    $line = Find-PopupElement -Name $PresetName
    Move-StoryPointer -Box (Get-StoryBox $line) -Click
    Send-EnterKey -Element $searchBox
    Wait-Story 900
    Approve-Dialog
    $deadline = (Get-Date).AddSeconds(10)
    while ((Find-Element -AutomationId 'PresetButton').Current.Name -ne "Preset: $PresetName") {
        Approve-Dialog
        if ((Get-Date) -gt $deadline) { throw "The preset '$PresetName' was not chosen (search '$Search')." }
        Start-Sleep -Milliseconds 200
    }
    Wait-Story 600
}

function Invoke-StoryProcess {
    # Process pressed (pointer and click), frames while it runs (dense in the first seconds, then every -SlowGap ms), the end read from the results title.
    # Returns @{ Title; Seconds; Songs } with the app's own timer text when the page shows one.
    [CmdletBinding()]
    param([int]$SlowGap = 2500, [int]$DenseSeconds = 12, [int]$TimeoutMinutes = 40, [switch]$Preview)
    # The time the app shows is real time: normal priority (the app starts below normal).
    $script:AppProcess.PriorityClass = [Diagnostics.ProcessPriorityClass]::Normal
    $process = Find-Element -Name $(if ($Preview) { 'Preview' } else { 'Process' })
    Move-StoryPointer -Box (Get-StoryBox $process) -Click
    Invoke-Element -Element $process
    $runStart = $script:StoryClock.ElapsedMilliseconds
    $title = ''
    while ($true) {
        $title = try { (Find-Element -AutomationId 'CardTitleText' -TimeoutSeconds 1).Current.Name } catch { '' }
        if ($title -match '^(?!Making).* from [\d,]+ songs?') { break }
        $elapsed = $script:StoryClock.ElapsedMilliseconds - $runStart
        if ($elapsed -gt $TimeoutMinutes * 60 * 1000) { throw "The run took over $TimeoutMinutes minutes." }
        Approve-Dialog -Answer 'Continue' | Out-Null
        Add-StoryFrame
        if ($elapsed -gt $DenseSeconds * 1000) { Start-Sleep -Milliseconds $SlowGap }
    }
    $seconds = ($script:StoryClock.ElapsedMilliseconds - $runStart) / 1000.0
    Add-StoryMark "run done: $title"
    Wait-Story 1500
    Approve-Dialog -Answer 'OK' | Out-Null
    Wait-Story 1200
    $songs = if ($title -match 'from ([\d,]+) songs?') { [int]($Matches[1] -replace ',', '') } else { 0 }
    return @{ Title = $title; Seconds = [math]::Round($seconds, 1); Songs = $songs }
}

function Get-StoryRunTime {
    # The app's own total time text of a finished run ("Total time ..." or "Took ...") from the texts on show; '' when none.
    [CmdletBinding()]
    param()
    $texts = @(Get-WindowText)
    return [string](@($texts | Where-Object { $_ -match 'Total time|Took |Time:|elapsed' }) | Select-Object -First 1)
}

# ---- Songs and scenes -------------------------------------------------------------------------------------------

$script:MetalFolder = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Metal'
# The tabs of the plan, named exactly as in the Metal folder (owner, 2026-12-17).
$script:Songs = [ordered]@{
    Sandman = 'Metallica-Enter Sandman-06-08-2026.gp'
    BackInBlack = 'AC_DC-Back In Black-04-07-2026.gp'
    Tornado = 'Megadeth-Tornado of Souls-05-15-2026.gp'
    PullMeUnder = 'Dream Theater-Pull Me Under-05-25-2026.gp'
    Bleed = 'Meshuggah-Bleed.gp5'
    IronMan = 'Black Sabbath - Iron Man (ver 3 by jessew).gp4'
    Paranoid = 'Black Sabbath - Paranoid.gp5'
    AceOfSpades = "Mot$([char]0xF6)rhead-Ace Of Spades-06-11-2026.gp"
    Symphony = 'Megadeth-Symphony Of Destruction-05-17-2026.gp'
    Trooper = 'Iron Maiden-The Trooper-06-05-2026.gp'
    Smoke = 'Deep Purple - Smoke On The Water.gp4'
    FadeToBlack = 'Metallica - Fade To Black (ver 4).gp5'
    CrazyTrain = 'Ozzy Osbourne - Crazy Train (ver 4 by RicardoRAVB).gp5'
}

function New-StoryRoot {
    # A songs folder of its own under <media>/s210/<Name>: "Guitar Tabs" holds copies of the named Metal tabs (or the whole Metal folder with -WholeMetal;
    # never written into Desktop\Metal), every other folder of an earlier run is removed. -MidiFolder puts the .mid files of that folder in "MIDI Songs".
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name, [string[]]$Files = @(), [switch]$WholeMetal, [string]$MidiFolder = '', [string[]]$KeepFolders = @())
    if ($WholeMetal -and $env:SS210_SMALL) { $Name = "$Name-small" }
    $root = Join-Path $script:Media210 "s210/$Name"
    $tabs = Join-Path $root 'Guitar Tabs'
    New-Item -ItemType Directory -Force -Path $tabs | Out-Null
    foreach ($folder in @(Get-ChildItem -LiteralPath $root -Directory)) {
        if ($folder.Name -eq 'Guitar Tabs' -or $KeepFolders -contains $folder.Name) { continue }
        if ($MidiFolder -and $folder.Name -eq 'MIDI Songs') { continue }
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
    if ($WholeMetal -and $env:SS210_SMALL) {
        # A test run with a small folder (the named tabs of the plan and 12 more): the numbers of such a run are not the plan's.
        $wanted = @($script:Songs.Values) + @(Get-ChildItem -LiteralPath $script:MetalFolder -File | Select-Object -First 12 | ForEach-Object Name)
        foreach ($file in @(Get-ChildItem -LiteralPath $tabs -File)) { if ($wanted -notcontains $file.Name) { Remove-Item -LiteralPath $file.FullName -Force } }
        foreach ($file in $wanted) { if (-not (Test-Path -LiteralPath (Join-Path $tabs $file))) { Copy-Item -LiteralPath (Join-Path $script:MetalFolder $file) -Destination $tabs } }
    } elseif ($WholeMetal) {
        foreach ($file in @(Get-ChildItem -LiteralPath $script:MetalFolder -File)) {
            if (-not (Test-Path -LiteralPath (Join-Path $tabs $file.Name))) { Copy-Item -LiteralPath $file.FullName -Destination $tabs }
        }
    } else {
        foreach ($file in @(Get-ChildItem -LiteralPath $tabs -File)) { if ($Files -notcontains $file.Name) { Remove-Item -LiteralPath $file.FullName -Force } }
        foreach ($file in $Files) {
            if (-not (Test-Path -LiteralPath (Join-Path $tabs $file))) { Copy-Item -LiteralPath (Join-Path $script:MetalFolder $file) -Destination $tabs }
        }
    }
    if ($MidiFolder) {
        $midi = Join-Path $root 'MIDI Songs'
        New-Item -ItemType Directory -Force -Path $midi | Out-Null
        foreach ($file in @(Get-ChildItem -LiteralPath $MidiFolder -Filter '*.mid' -File -Recurse)) { Copy-Item -LiteralPath $file.FullName -Destination $midi -Force }
    }
    return $root
}

function Invoke-StoryScene {
    # One scene of the plan table: its frames carry the scene's name; an error is written down (facts.json, "failed:<scene>"), the open pop-ups are closed and the
    # story goes on, so one scene that cannot be captured does not lose the others.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][scriptblock]$Do)
    Set-StoryScene -Name $Name
    try {
        & $Do
    } catch {
        $message = "$($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))"
        Write-Output "SCENE FAILED ${Name}: $message`n$($_.ScriptStackTrace)"
        $script:Story.Facts["failed:$Name"] = $message
        Resume-Story
        try { Close-StrayDialog } catch { Write-Verbose 'no dialog' }
        foreach ($press in 1..2) { [EditorInput]::Key($script:MainHandle, 0x1B, 300) }
        Add-StoryFrame
    }
}

function Find-StoryOutputFile {
    # The first file under a run's output folder whose name matches the wildcard (a real path under the songs root; T: is a subst of it).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Folder, [Parameter(Mandatory)][string]$Like)
    $base = Join-Path $Root $Folder
    $found = @(Get-ChildItem -LiteralPath $base -Recurse -File | Where-Object { $_.Name -like $Like } | Sort-Object FullName) | Select-Object -First 1
    if (-not $found) { throw "No file like '$Like' under $base." }
    return $found.FullName
}

function ConvertTo-DrivePath {
    # A path under a songs root as the app sees it on drive T:.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][string]$Root)
    return 'T:' + $Path.Substring($Root.Length)
}

# ---- Editor helpers for the stories ---------------------------------------------------------------------------------

function Set-StoryFilesPanel {
    [CmdletBinding()]
    param([Parameter(Mandatory)][bool]$On)
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel') -On $On
    Start-Sleep -Milliseconds 800
}

function Open-StoryEditorPath {
    # The Editor with the song at a path (File > Open song), the Files panel closed, only the tracks matching -Track on the sheet, the cursor on the first beat.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path, [string]$Track = '', [switch]$AllTracks)
    Show-Area -Area 'Editor'
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 2) } catch { Write-Verbose 'no first-use tip' }
    Open-StoryFileByPath -Path $Path
    Set-StoryFilesPanel -On $false
    if ($Track) { Show-StoryOnlyTrack -Pattern $Track -All:$AllTracks | Out-Null }
    Select-FirstNote
}

function Select-StoryBars {
    # The cursor to the first beat of a bar, then Shift+Right until the cursor reaches the first beat of the bar -Count bars further and one beat back:
    # the beats of -Count bars are the selection (any bar length). Posted keys only; nothing is filmed unless the caller records.
    [CmdletBinding()]
    param([Parameter(Mandatory)][int]$Bar, [int]$Count = 2)
    Send-Key -Key Escape -Wait 300
    Move-ToBeat -Bar $Bar -Beat 1
    $target = $Bar + $Count
    for ($press = 0; $press -lt 300; $press++) {
        Send-Key -Key Right -Shift -Wait 80
        $spoken = Get-SpokenText
        if ($spoken -match "^Bar $target, beat 1\b") { Send-Key -Key Left -Shift -Wait 300; return }
        # A bar that the cursor jumped over (a repeat, a long note): the selection ends where it is.
        # The song (a short part file) ends before the bar: the selection ends at its end.
        if ($spoken -match '^End of song') { return }
        if ($spoken -match '^Bar (\d+), beat' -and [int]$Matches[1] -gt $target) { return }
    }
    throw "The selection did not reach bar $target (spoken '$(Get-SpokenText)')."
}

function Select-StoryTrack {
    # Makes the track whose name matches the active one (its name button in the track strip).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Pattern)
    $strip = Find-Element -Name 'Track strip'
    $buttons = @($strip.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button))) |
            Where-Object { $_.Current.Name -match $Pattern -and $_.Current.Name -notmatch '^(Mute|Solo|Menu of)' })
    if ($buttons.Count -eq 0) { throw "No track matches '$Pattern'." }
    Invoke-Element -Element $buttons[0]
    Start-Sleep -Milliseconds 600
}

function Get-StoryTrackName {
    [CmdletBinding()]
    param()
    $strip = Find-Element -Name 'Track strip'
    return @($strip.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox))) |
            ForEach-Object { $_.Current.Name -replace '^Show ', '' })
}

# ---- Results page and sheets ---------------------------------------------------------------------------------------

function Get-SongNameOfRow {
    # A result row is named "<song file>, <parts>, ..."; a song name may hold commas itself, so it ends at the first ", " after an extension.
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Row)
    if ($Row.Current.Name -match '^(.*?\.[A-Za-z0-9]{2,8}), ') { return $Matches[1] }
    return ($Row.Current.Name -split ',')[0]
}

function Show-StoryResultParts {
    # The first result song opened to its parts (Show or hide the parts of ...); the part rows are counted and the first rows written to facts.json.
    [CmdletBinding()]
    param([switch]$KeepPointer)
    $song = @(Get-ResultRow)[0]
    $songName = Get-SongNameOfRow -Row $song
    $expander = try { Find-Element -Name "Show or hide the parts of $songName" -TimeoutSeconds 2 } catch { $null }
    if ($expander) { Invoke-StoryElement $expander -After 900 }
    $parts = @(Get-ResultRow | Where-Object { $_.Current.Name.StartsWith("$songName, part ") })
    Add-StoryFact 'part-rows-on-show' $parts.Count
    Add-StoryFact 'first-part-rows' (@($parts | Select-Object -First 3 | ForEach-Object { $_.Current.Name }) -join ' || ')
    if ($parts.Count -gt 0) { Move-StoryPointer -Box (Get-StoryBox $parts[0]) }
    Wait-Story 1200
}

function Show-StoryResultRow {
    # Scrolls the results list until a row whose name matches the wildcard is on show; the pointer goes to it. Returns the row.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Like)
    $grid = Find-Element -AutomationId 'ResultsGrid'
    $scroll = $grid.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
    $dataItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::DataItem)
    foreach ($percent in 0, 2, 4, 6, 8, 10, 14, 18, 22, 26, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95, 100) {
        $row = @($grid.FindAll($script:Scope::Children, $dataItem) | Where-Object { $_.Current.Name -like $Like }) | Select-Object -First 1
        if ($row) {
            try { Show-ElementInView -Element $row } catch { Write-Verbose 'in view' }
            Move-StoryPointer -Box (Get-StoryBox $row)
            return $row
        }
        $scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, $percent)
        Start-Sleep -Milliseconds 400
    }
    throw "No result row like '$Like'."
}

function Save-StoryPdfPage {
    # Page 1 of a PDF as a picture in the story folder (Poppler's pdftoppm, 110 dpi like capture-sheet.ps1): <name>.png whole page, <name>-top.png its top part.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Pdf, [Parameter(Mandatory)][string]$Name,
        [string]$PopplerFolder = (Join-Path $env:LOCALAPPDATA 'Microsoft/WinGet/Packages/oschwartz10612.Poppler_Microsoft.Winget.Source_8wekyb3d8bbwe/poppler-26.09.0/Library/bin'))
    $target = Join-Path $script:Story.Folder $Name
    & (Join-Path $PopplerFolder 'pdftoppm.exe') -r 110 -f 1 -l 1 -png -singlefile $Pdf $target
    if ($LASTEXITCODE -ne 0) { throw "pdftoppm failed ($LASTEXITCODE)." }
    $page = [System.Drawing.Image]::FromFile("$target.png")
    try {
        $top = [System.Drawing.Bitmap]::new($page.Width, [int]($page.Height * 0.45))
        $graphics = [System.Drawing.Graphics]::FromImage($top)
        try { $graphics.DrawImage($page, 0, 0, [System.Drawing.Rectangle]::new(0, 0, $page.Width, $top.Height), [System.Drawing.GraphicsUnit]::Pixel) } finally { $graphics.Dispose() }
        $top.Save("$target-top.png", [System.Drawing.Imaging.ImageFormat]::Png)
        $top.Dispose()
    } finally { $page.Dispose() }
    Add-StoryMark "picture: $Name.png and $Name-top.png (page 1 of $(Split-Path $Pdf -Leaf))"
}

function Invoke-StoryBatchScenes {
    # The Start page part every batch story shows: the folder, the preset, Process and the run; the numbers of the run go to facts.json.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Search, [Parameter(Mandatory)][string]$Preset, [int]$SlowGap = 2500, [string]$Prefix = '')
    Show-Area -Area 'Start'
    Wait-Story 500
    Invoke-StoryScene "${Prefix}folder" { Show-StoryFolder }
    Invoke-StoryScene "${Prefix}preset" { Select-StoryPreset -Search $Search -PresetName $Preset }
    Invoke-StoryScene "${Prefix}process" {
        $run = Invoke-StoryProcess -SlowGap $SlowGap
        Add-StoryFact "${Prefix}songs" $run.Songs
        Add-StoryFact "${Prefix}title" $run.Title
        Add-StoryFact "${Prefix}seconds" $run.Seconds
        Add-StoryFact "${Prefix}timer-text" (Get-StoryRunTime)
        Add-StoryFact "${Prefix}texts-after-run" (@(Get-WindowText | Select-Object -First 40) -join ' | ')
    }
}

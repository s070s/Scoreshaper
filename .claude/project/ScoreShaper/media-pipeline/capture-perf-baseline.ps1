#Requires -Version 7
# SS-PERF-BASELINE, desktop UI part: measures the Release build of ScoreShaper on the hidden desktop with SCORESHAPER_PERF=1 (the app
# writes perf.log: startup marks, input-to-render times, freeze lines over 100 ms, memory marks) and turns the logs into one table
# (parse-perf-log.ps1). The app stays silent: no Play, no recording, "Hear notes as I enter them" is off. Only posted keys and mouse
# messages and UI Automation: no SendInput, no focus taken on the owner's screen. A posted wheel never reaches WPF on the hidden
# desktop, so no scenario uses the wheel (the roll's scroll and zoom run from the keyboard).
#   1 Cold    : five separate app starts, time to the first window (budget 1.5 s).
#   2 Open    : the 1000-bar song opened from the files panel, five times: open time (budget 1 s) and any freeze.
#   3 Score   : cursor moves, a typed fret, a length change, Delete, copy and paste, a wider selection, page and bar moves (p95 50 ms).
#   4 Roll    : F3 to the piano roll (first draw), then pencil, drag move, box select, erase, velocity lane, keyboard scroll and zoom (p95 50 ms).
#   5 Memory  : open and close songs of the owner's library in name order, a memory mark after each 10 (budget 500 MB, growth within 10 %).
# The corpus song and the library are only read; the edits of 3 and 4 are never saved (the song is closed with "Don't save").
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-perf-baseline.ps1 -TimeoutMinutes 90
# (the defaults are the published build in <media>/prebuild and the folders of the task; to change one, add
#  "-ScriptArguments:-ExePath '<exe>' -Scenario Open,Score": -ScriptArguments needs the colon, as its text starts with a dash.)
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [string]$ExePath = (Join-Path $env:TEMP 'claude/ss-media/prebuild/ScoreShaper.exe'),
    # Where the perf.log copies, the table and the raw timings go.
    [string]$ResultFolder = (Join-Path $env:TEMP 'claude/ss-perf/ui-trial'),
    # A kept restore copy in the app's Backups folder blocks a capture; what is there is moved here, never deleted.
    [string]$AsideFolder = (Join-Path $env:TEMP 'claude/ss-perf/backups-aside'),
    [string]$CorpusFolder = (Join-Path $env:TEMP 'claude/ss-corpus'),
    [string]$CorpusSong = 'long-1000-bars-6-tracks.gp',
    [string]$LibraryFolder = (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Metal'),
    [ValidateSet('Cold', 'Open', 'Score', 'Roll', 'Memory')][string[]]$Scenario = @('Cold', 'Open', 'Score', 'Roll', 'Memory'),
    [int]$ColdStarts = 5,
    [int]$OpenRepeats = 5,
    [int]$ScoreRepeats = 20,
    [int]$RollRepeats = 10,
    [int]$LibrarySongs = 50,
    # The library songs are opened and closed this many times over (a few small songs many times tell a leak from bigger songs late in the list).
    [ValidateRange(1, 1000)][int]$LibraryRounds = 1,
    # Minutes between the Editor's backup copies of an edited song (the app's setting; 5 is its default).
    [ValidateRange(1, 30)][int]$BackupMinutes = 5,
    # Seconds the edited song stays open untouched before it is closed (a backup copy is made only while the song stays unchanged).
    [ValidateRange(0, 3600)][int]$EditorIdleSeconds = 0
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'perf-log-lib.ps1')

# Posted keys with Ctrl or Shift held. WPF reads the modifiers from the key state of its input queue (a posted message does not set it), so the
# state is set on the window's input queue for the moment of the key and put back (AttachThreadInput + SetKeyboardState; no SendInput).
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class PerfInput
{
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint fromThread, uint toThread, bool attach);
    [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    static IntPtr Pack(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }
    const int Shift = 0x10, Control = 0x11, LeftShift = 0xA0, LeftControl = 0xA2, Down = 0x80;

    public static void KeyWith(IntPtr window, int virtualKey, bool control, bool shift, int heldMilliseconds, int waitMilliseconds)
    {
        uint processId;
        uint windowThread = GetWindowThreadProcessId(window, out processId);
        uint thisThread = GetCurrentThreadId();
        if (!AttachThreadInput(thisThread, windowThread, true)) throw new InvalidOperationException("AttachThreadInput failed");
        var before = new byte[256];
        try
        {
            GetKeyboardState(before);
            var held = (byte[])before.Clone();
            if (control) { held[Control] = Down; held[LeftControl] = Down; }
            if (shift) { held[Shift] = Down; held[LeftShift] = Down; }
            SetKeyboardState(held);
            long scan = MapVirtualKey((uint)virtualKey, 0);
            long lParam = 1 | (scan << 16);
            PostMessage(window, 0x0100, (IntPtr)virtualKey, (IntPtr)lParam);
            PostMessage(window, 0x0101, (IntPtr)virtualKey, (IntPtr)(lParam | (1L << 30) | (1L << 31)));
            System.Threading.Thread.Sleep(heldMilliseconds);
        }
        finally
        {
            SetKeyboardState(before);
            AttachThreadInput(thisThread, windowThread, false);
        }
        System.Threading.Thread.Sleep(waitMilliseconds);
    }

    // The second half of a double click (the first click is EditorInput.Click): posted at once, so the caller can stamp the time before it.
    public static void PostDoubleClick(IntPtr window, int x, int y)
    {
        PostMessage(window, 0x0203, (IntPtr)1, Pack(x, y));
        PostMessage(window, 0x0202, IntPtr.Zero, Pack(x, y));
    }
}
'@

$virtualKeyW = 0x57
$virtualKeyHome = 0x24
$virtualKeyEscape = 0x1B
$virtualKeyF3 = 0x72
$virtualKeyLeft = 0x25
$virtualKeyRight = 0x27
$virtualKeyPageUp = 0x21
$virtualKeyPageDown = 0x22
$virtualKeyDelete = 0x2E
$virtualKeyAdd = 0x6B
$virtualKeySubtract = 0x6D
$virtualKeyC = 0x43
$virtualKeyV = 0x56
$virtualKeyDigitZero = 0x30

# The owner's budgets of 2026-12-11 (SS-PERF-BASELINE).
$openBudgetMs = 1000
$screenBudgetMs = 50
$keyWaitMilliseconds = 250     # one key per wait: the next key must not queue behind the last one's drawing
$mouseSettleMilliseconds = 250
$openTimeoutSeconds = 60

# Names of the app's controls (UI Automation), as capture-roll-walk.ps1 uses them.
$pencilTool = 'Pencil tool'
$selectTool = 'Select tool'
$eraseTool = 'Erase tool'
$stampTool = 'Stamp tool'
$pointTool = 'Point tool'
$cutTool = 'Cut tool'
$brushTool = 'Brush tool'
$rollTools = @($pencilTool, $selectTool, $eraseTool, $stampTool, $pointTool, $cutTool, $brushTool)
$scrollSidewaysName = 'Scroll the piano roll sideways'
$rulerHeight = 52
$keyColumnWidth = 48
$laneHeight = 120
$rollRowPixels = 14     # a row (a semitone) of the roll at the default zoom
$dontSaveAnswer = "Don't save"

$problemFolder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/logs'
$backupsFolder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/Backups'
$timeFormat = 'yyyy-MM-dd HH:mm:ss.fff'
# The scenes and the move-aside step run as script blocks or functions inside the session; they read the run's settings from here.
$asideFolder = $AsideFolder
$counts = @{ Open = $OpenRepeats; Score = $ScoreRepeats; Roll = $RollRepeats }
$script:Phases = [System.Collections.Generic.List[object]]::new()
$script:Timings = [System.Collections.Generic.List[object]]::new()
$script:Notes = [System.Collections.Generic.List[string]]::new()
$script:SessionPhases = [System.Collections.Generic.List[object]]::new()

function Move-FileAside {
    # Moves every file and folder of a folder to the aside folder under a time-stamped name; nothing is deleted.
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory)][string]$Folder, [Parameter(Mandatory)][string]$AsideFolder, [string]$Filter = '*')
    if (-not (Test-Path -LiteralPath $Folder)) { return }
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    foreach ($item in @(Get-ChildItem -LiteralPath $Folder -Filter $Filter -Force)) {
        New-Item -ItemType Directory -Force -Path $AsideFolder | Out-Null
        if ($PSCmdlet.ShouldProcess($item.FullName, 'move aside')) {
            Move-Item -LiteralPath $item.FullName -Destination (Join-Path $AsideFolder "$stamp-$($item.Name)")
            Write-Output "moved aside: $($item.FullName)"
        }
    }
}

function Get-ProblemReportCount {
    @(Get-ChildItem -LiteralPath $problemFolder -Filter 'problem-*.txt' -ErrorAction Ignore).Count
}

function Add-Note([string]$Text) {
    $script:Notes.Add($Text)
    Write-Output "note: $Text"
}

function Add-ScriptTiming([string]$Phase, [string]$What, [double]$Milliseconds, [Nullable[double]]$BudgetMs = $null) {
    $script:Timings.Add([pscustomobject]@{ phase = $Phase; what = $What; milliseconds = [math]::Round($Milliseconds, 1); budgetMs = $BudgetMs })
}

function Stop-PhaseWindow {
    # Notes a time span (from Start until now) as a window of the phase: the parser counts the perf.log lines inside it. The step itself
    # waits long enough for the app's last timing line (written at background priority) to be in the log before the window closes.
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][datetime]$Start, [Nullable[double]]$BudgetP95 = $null)
    $end = Get-Date
    if ($PSCmdlet.ShouldProcess($Name, 'record the window')) {
        $script:SessionPhases.Add([pscustomobject]@{ name = $Name; log = ''; start = $Start.ToString($timeFormat); end = $end.ToString($timeFormat); budgetP95Ms = $BudgetP95 })
    }
}

function Measure-Window {
    # Runs the action as one window of the phase.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name, [Nullable[double]]$BudgetP95 = $null, [Parameter(Mandatory)][scriptblock]$Action)
    $start = Get-Date
    & $Action
    Stop-PhaseWindow -Name $Name -Start $start -BudgetP95 $BudgetP95
}

function Send-Key {
    # A posted key press (with Ctrl or Shift held when asked), then a wait.
    [CmdletBinding()]
    param([Parameter(Mandatory)][int]$VirtualKey, [switch]$Control, [switch]$Shift, [int]$WaitMilliseconds = $keyWaitMilliseconds)
    if ($Control -or $Shift) {
        # The key is held for 150 ms so the handler of a slow edit still sees the modifier.
        [PerfInput]::KeyWith($script:MainHandle, $VirtualKey, [bool]$Control, [bool]$Shift, 150, $WaitMilliseconds)
        return
    }
    [EditorInput]::Key($script:MainHandle, $VirtualKey, $WaitMilliseconds)
}

function Invoke-KeyWindow {
    # One key press as a measured window of a phase.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Phase, [Parameter(Mandatory)][int]$VirtualKey, [switch]$Control, [switch]$Shift)
    $start = Get-Date
    Send-Key -VirtualKey $VirtualKey -Control:$Control -Shift:$Shift
    Stop-PhaseWindow -Name $Phase -Start $start -BudgetP95 $screenBudgetMs
}

function Get-UndoStepCount {
    # The status bar says "N undo steps" (or "1 undo step").
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    foreach ($element in $script:MainWindow.FindAll($script:Scope::Descendants, $text)) {
        if ($element.Current.Name -match '^(\d+) undo steps?$') { return [int]$Matches[1] }
    }
    throw 'The undo count is not in the status bar.'
}

function Add-UndoNote([string]$Label, [int]$Before, [int]$Expected) {
    # Proof that the posted keys and mouse messages did what the step is named for: how many undo steps they added.
    $after = Get-UndoStepCount
    Add-Note "$Label : $($after - $Before) undo steps added (about $Expected expected)"
}

function Test-ElementPresent([string]$Name) {
    $condition = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)
    $null -ne $script:MainWindow.FindFirst($script:Scope::Descendants, $condition)
}

function Wait-PerfMark {
    # Waits for a perf.log line whose text is What and that was written after the given time; $null after the timeout.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$What, [Parameter(Mandatory)][datetime]$After, [int]$TimeoutSeconds = 30)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $found = @(Read-PerfLog -Path (Get-PerfLogPath) | Where-Object { $_.What -eq $What -and $_.When -ge $After }) | Select-Object -First 1
        if ($found) { return $found }
        Start-Sleep -Milliseconds 25
    } while ((Get-Date) -lt $deadline)
    $null
}

function Enter-Editor {
    # The Editor tab with the files panel open (the songs are opened from it).
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
}

function Open-SongFromPanel {
    # Types the file name in "Find a song", double-clicks the row and waits for the app's own "Editor opened" memory mark.
    # Returns the milliseconds from the double click to that mark, and the app's click-to-screen time of the double click.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$FileName)
    Write-ElementValue -Element (Find-Element -Name 'Find a song') -Value $FileName
    $treeItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::TreeItem)
    $deadline = (Get-Date).AddSeconds(10)
    $row = $null
    while (-not $row -and (Get-Date) -lt $deadline) {
        $row = @($script:MainWindow.FindAll($script:Scope::Descendants, $treeItem) | Where-Object { $_.Current.Name -eq $FileName -and -not $_.Current.IsOffscreen }) | Select-Object -First 1
        if (-not $row) { Start-Sleep -Milliseconds 200 }
    }
    if (-not $row) { throw "The song $FileName is not in the files panel." }
    $box = $row.Current.BoundingRectangle
    # The click goes 80 px inside the list, not inside the row: a long song name scrolls the list sideways, and the row's own left edge is then off to the left.
    $listBox = (Find-Element -Name 'Songs').Current.BoundingRectangle
    $point = [EditorInput]::ToClient($script:MainHandle, [int]($listBox.Left + 80), [int]($box.Top + $box.Height / 2))
    [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
    Start-Sleep -Milliseconds 40
    $started = Get-Date
    [PerfInput]::PostDoubleClick($script:MainHandle, $point.X, $point.Y)
    $mark = Wait-PerfMark -What "Editor opened $FileName" -After $started -TimeoutSeconds $openTimeoutSeconds
    if (-not $mark) { throw "No 'Editor opened' mark for $FileName within $openTimeoutSeconds s." }
    # Before 2.5.0's background open, the double click's own click-to-screen line came right after the mark, once the song was drawn.
    # Since the song is read on a pool thread, that line comes before the mark and the mark is written when the song is shown,
    # so the mark itself is the drawn time.
    $toMark = ($mark.When - $started).TotalMilliseconds
    [pscustomobject]@{
        ToMarkMilliseconds = $toMark
        ToDrawnMilliseconds = $toMark
    }
}

function Close-EditorSong {
    # Ctrl+W; a song with edits asks, and the answer is always "Don't save" (the songs are never written).
    # The Editor ignores its window keys while a text box has the keyboard (the song search box has it after a name was typed there),
    # so a click in the music takes the keyboard first.
    # With the piano roll shown there is no music to click: the roll has the keyboard already.
    try {
        $music = (Find-Element -Name 'Music' -TimeoutSeconds 2).Current.BoundingRectangle
        $point = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left + 150), [int]($music.Top + 200))
        [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
        Start-Sleep -Milliseconds 300
    } catch { Write-Output 'no music area to click (the roll is shown)' }
    Send-Key -VirtualKey $virtualKeyW -Control -WaitMilliseconds 800
    $answer = @(Approve-Dialog -Answer $dontSaveAnswer)
    if ($answer.Count -gt 0) {
        Write-Output $answer
        Start-Sleep -Milliseconds 800
    }
}

# --- piano roll helpers (the same as capture-roll-walk.ps1 uses; that script runs its walk when loaded, so they are repeated here) ---
function Get-GridBox {
    # The grid's corners on the screen, from the roll's two scroll bars (the surface sits left of the vertical one, above the sideways one).
    $vertical = (Find-Element -Name 'Scroll the piano roll up and down').Current.BoundingRectangle
    $sideways = (Find-Element -Name $scrollSidewaysName).Current.BoundingRectangle
    [pscustomobject]@{
        Left = $sideways.Left + $keyColumnWidth
        Top = $vertical.Top + $rulerHeight
        Right = $vertical.Left
        Bottom = $sideways.Top - $laneHeight
        LaneMiddle = $sideways.Top - ($laneHeight / 2)
    }
}

function ConvertTo-ClientPoint([double]$X, [double]$Y) {
    [EditorInput]::ToClient($script:MainHandle, [int]$X, [int]$Y)
}

function Invoke-RollDrag([double]$FromX, [double]$FromY, [double]$ToX, [double]$ToY) {
    $from = ConvertTo-ClientPoint -X $FromX -Y $FromY
    $to = ConvertTo-ClientPoint -X $ToX -Y $ToY
    [EditorInput]::Drag($script:MainHandle, $from.X, $from.Y, $to.X, $to.Y)
}

function Get-RollScrollRow {
    # The roll's vertical scroll in rows (a row is a semitone): a larger value is a view further down.
    (Find-Element -Name 'Scroll the piano roll up and down').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value
}

function Get-NoteScreenY($Grid, $Note) {
    # A note's row on the screen now; $null when the roll has scrolled it out of the grid.
    $screenY = $Note.ContentY - (Get-RollScrollRow) * $rollRowPixels
    if ($screenY -lt ($Grid.Top + 2) -or $screenY -gt ($Grid.Bottom - 2)) { return $null }
    $screenY
}

function Invoke-RollClick([double]$X, [double]$Y) {
    $point = ConvertTo-ClientPoint $X $Y
    [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
    Start-Sleep -Milliseconds $mouseSettleMilliseconds
}

function Get-ToggleState([string]$Name) {
    "$((Find-Element -Name $Name).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
}

function Select-RollTool([string]$Name) {
    # The tool buttons are toggles (not focusable): UI Automation turns one on, and the others must go off.
    Switch-ElementToggle -Element (Find-Element -Name $Name)
    Start-Sleep -Milliseconds 400
    foreach ($tool in $rollTools) {
        $wanted = if ($tool -eq $Name) { 'On' } else { 'Off' }
        $state = Get-ToggleState $tool
        if ($state -ne $wanted) { throw "$tool is $state after choosing $Name." }
    }
}

function Invoke-RollDragWindow {
    # One posted drag as a measured window of a phase.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Phase, [double]$FromX, [double]$FromY, [double]$ToX, [double]$ToY)
    $start = Get-Date
    Invoke-RollDrag -FromX $FromX -FromY $FromY -ToX $ToX -ToY $ToY
    Start-Sleep -Milliseconds $mouseSettleMilliseconds
    Stop-PhaseWindow -Name $Phase -Start $start -BudgetP95 $screenBudgetMs
}

# --- sessions ---
function Save-SessionResult {
    # After the app has closed: the session's perf.log goes to the result folder under the session's name, and its windows are recorded for the parser.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name)
    $logName = "$Name.perf.log"
    $source = Get-PerfLogPath
    if (Test-Path -LiteralPath $source) {
        Move-Item -LiteralPath $source -Destination (Join-Path $ResultFolder $logName) -Force
    } else {
        Add-Note "$Name : the app wrote no perf.log"
    }
    foreach ($window in $script:SessionPhases) {
        $window.log = $logName
        $script:Phases.Add($window)
    }
    $script:SessionPhases.Clear()
}

function Invoke-PerfSession {
    # Starts the app on the hidden desktop's own settings (a copy; the owner's are restored byte for byte), runs the scene, and keeps the session's log.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][string]$SongsFolder, [Parameter(Mandatory)][scriptblock]$Scene, [int]$StartTimeoutSeconds = 60)
    Write-Output "--- session $Name"
    # T: shows the songs folder's parent, and the folder itself is the input folder: the files panel lists nothing for a drive root.
    $songsRoot = Split-Path $SongsFolder -Parent
    # Not Join-Path: drive T: does not exist until the session maps it.
    $inputFolder = 'T:\' + (Split-Path $SongsFolder -Leaf)
    Move-FileAside -Folder $backupsFolder -AsideFolder $asideFolder
    Move-FileAside -Folder (Split-Path (Get-PerfLogPath) -Parent) -AsideFolder $asideFolder -Filter 'perf.log'
    try {
        Invoke-CaptureSession -Media $Media -FrameFolder (Join-Path $Media 'frames/perf-baseline') -ExePath $ExePath -Width 1920 -Height 1080 `
            -SettingsTemplate $template -SongsRoot $songsRoot -InputFolder $inputFolder -OutputFolder $runOutputFolder -StartTimeoutSeconds $StartTimeoutSeconds -Scene $Scene
    } finally {
        Save-SessionResult -Name $Name
    }
}

if (-not (Test-Path -LiteralPath $ExePath)) { throw "The app is not at $ExePath; publish the Release Full build first (see the task)." }
if (-not (Test-Path -LiteralPath (Join-Path $CorpusFolder $CorpusSong))) { throw "The corpus song $CorpusSong is not in $CorpusFolder." }
New-Item -ItemType Directory -Force -Path $ResultFolder | Out-Null
$runOutputFolder = Join-Path $env:TEMP 'claude/ss-perf/ui-trial-output'
New-Item -ItemType Directory -Force -Path $runOutputFolder | Out-Null

# The settings of every session: the app's defaults, the Editor silent (no sound when a note is typed).
$template = Join-Path $Media 'settings-template-perf-baseline.json'
$settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false; RollTipShown = $true }
if (-not $settings.ContainsKey('Output')) { $settings['Output'] = @{} }
$settings['Output']['BackupMinutes'] = $BackupMinutes
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $template -Encoding utf8NoBOM

$env:SCORESHAPER_PERF = '1'
$problemsBefore = Get-ProblemReportCount
$runStarted = Get-Date

try {
    if ('Cold' -in $Scenario) {
        foreach ($run in 1..$ColdStarts) {
            Invoke-PerfSession -Name "cold-$run" -SongsFolder $CorpusFolder -Scene {
                # The startup marks are written by the app itself; the song count mark comes after the first window.
                $ready = Wait-PerfMark -What 'song count ready' -After $runStarted -TimeoutSeconds 20
                if (-not $ready) { Add-Note "cold-$run : no 'song count ready' mark within 20 s" }
                Start-Sleep -Milliseconds 500
            }
        }
    }

    if (@($Scenario | Where-Object { $_ -in 'Open', 'Score', 'Roll' }).Count -gt 0) {
        Invoke-PerfSession -Name 'editor' -SongsFolder $CorpusFolder -Scene {
            Enter-Editor
            $openPhase = 'open: 1000-bar song'
            # The song is opened the Open count of times (closed between); the last open stays for the next scenarios.
            $repeats = if ('Open' -in $Scenario) { $counts.Open } else { 1 }
            foreach ($run in 1..$repeats) {
                # No p95 budget on the window: its lines hold the click that picks the row too; the budget is on the open times below.
                Measure-Window -Name $openPhase -Action {
                    $opened = Open-SongFromPanel -FileName $CorpusSong
                    Add-ScriptTiming -Phase $openPhase -What 'double click to the Editor-opened mark' -Milliseconds $opened.ToMarkMilliseconds -BudgetMs $openBudgetMs
                    if ($null -ne $opened.ToDrawnMilliseconds) {
                        Add-ScriptTiming -Phase $openPhase -What 'double click to the song drawn (the app Editor click line)' -Milliseconds $opened.ToDrawnMilliseconds -BudgetMs $openBudgetMs
                    }
                    Write-Output ('open {0}: {1:0} ms to the mark, {2} ms drawn' -f $run, $opened.ToMarkMilliseconds, $opened.ToDrawnMilliseconds)
                    # A freeze after the open is written when the UI thread answers again.
                    Start-Sleep -Milliseconds 2500
                }
                if ($run -lt $repeats) { Close-EditorSong }
            }

            if ('Score' -in $Scenario) {
                Select-FirstNote
                $half = [math]::Max(1, [int]($counts.Score / 2))
                $quarter = [math]::Max(1, [int]($counts.Score / 4))
                $undoStart = Get-UndoStepCount
                foreach ($step in 1..$counts.Score) {
                    $key = if ($step -le $half) { $virtualKeyRight } else { $virtualKeyLeft }
                    Invoke-KeyWindow -Phase 'score: move cursor' -VirtualKey $key
                }
                Add-UndoNote -Label 'score: move cursor' -Before $undoStart -Expected 0

                $undoBefore = Get-UndoStepCount
                Send-Key -VirtualKey $virtualKeyHome -Control
                foreach ($step in 1..$counts.Score) {
                    Invoke-KeyWindow -Phase 'score: type a fret' -VirtualKey ($virtualKeyDigitZero + 1 + ($step % 9))
                    Send-Key -VirtualKey $virtualKeyRight
                }
                Add-UndoNote -Label 'score: type a fret' -Before $undoBefore -Expected $counts.Score

                $undoBefore = Get-UndoStepCount
                Send-Key -VirtualKey $virtualKeyHome -Control
                foreach ($step in 1..$counts.Score) {
                    $key = if ($step % 2 -eq 1) { $virtualKeyAdd } else { $virtualKeySubtract }
                    Invoke-KeyWindow -Phase 'score: change length' -VirtualKey $key
                    Send-Key -VirtualKey $virtualKeyRight
                }
                Add-UndoNote -Label 'score: change length' -Before $undoBefore -Expected $counts.Score

                $undoBefore = Get-UndoStepCount
                Send-Key -VirtualKey $virtualKeyHome -Control
                foreach ($step in 1..$counts.Score) {
                    Invoke-KeyWindow -Phase 'score: delete' -VirtualKey $virtualKeyDelete
                    Send-Key -VirtualKey $virtualKeyRight
                }
                Add-UndoNote -Label 'score: delete' -Before $undoBefore -Expected $counts.Score

                $undoBefore = Get-UndoStepCount
                Send-Key -VirtualKey $virtualKeyHome -Control
                foreach ($step in 1..$counts.Score) {
                    Invoke-KeyWindow -Phase 'score: copy and paste' -VirtualKey $virtualKeyC -Control
                    Invoke-KeyWindow -Phase 'score: copy and paste' -VirtualKey $virtualKeyV -Control
                    Send-Key -VirtualKey $virtualKeyRight
                }
                Add-UndoNote -Label 'score: copy and paste' -Before $undoBefore -Expected $counts.Score

                $undoBefore = Get-UndoStepCount
                Send-Key -VirtualKey $virtualKeyHome -Control
                foreach ($step in 1..$counts.Score) {
                    Invoke-KeyWindow -Phase 'score: extend selection' -VirtualKey $virtualKeyRight -Shift
                }
                Add-UndoNote -Label 'score: extend selection' -Before $undoBefore -Expected 0

                $undoBefore = Get-UndoStepCount
                Send-Key -VirtualKey $virtualKeyHome -Control
                $moves = @(
                    @{ Key = $virtualKeyPageDown; Control = $false }, @{ Key = $virtualKeyPageUp; Control = $false },
                    @{ Key = $virtualKeyPageDown; Control = $true }, @{ Key = $virtualKeyPageUp; Control = $true })
                foreach ($move in $moves) {
                    foreach ($step in 1..$quarter) {
                        Invoke-KeyWindow -Phase 'score: move by page or bar' -VirtualKey $move.Key -Control:$move.Control
                    }
                }
                Add-UndoNote -Label 'score: move by page or bar' -Before $undoBefore -Expected 0
            }

            if ('Roll' -in $Scenario) {
                # F3 needs the keyboard in the music (a click there gives it); the Score scenario has done this already.
                if ('Score' -notin $Scenario) { Select-FirstNote }
                $rollPhase = 'roll: first draw (F3)'
                Measure-Window -Name $rollPhase -BudgetP95 $screenBudgetMs -Action {
                    $pressed = Get-Date
                    Send-Key -VirtualKey $virtualKeyF3 -WaitMilliseconds 50
                    $deadline = (Get-Date).AddSeconds(30)
                    while (-not (Test-ElementPresent $scrollSidewaysName) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 20 }
                    $shown = ((Get-Date) - $pressed).TotalMilliseconds
                    Add-ScriptTiming -Phase $rollPhase -What 'F3 to the roll in the UI Automation tree (slow poll)' -Milliseconds $shown
                    Start-Sleep -Milliseconds 2500
                }
                if (-not (Test-ElementPresent $scrollSidewaysName)) { throw 'F3 did not show the piano roll.' }
                $grid = Get-GridBox
                $columns = [math]::Max(1, [math]::Min(8, [int](($grid.Right - $grid.Left - 120) / 90)))
                $noteLength = 30
                $notes = [System.Collections.Generic.List[object]]::new()

                # The roll scrolls up and down by itself after an edit, so each note's row is kept as a place of the content
                # (screen row + scroll * row height) and turned into a screen row when it is used.
                $undoBefore = Get-UndoStepCount
                Select-RollTool $pencilTool
                foreach ($index in 0..($counts.Roll - 1)) {
                    $noteX = $grid.Left + 30 + 90 * ($index % $columns)
                    $screenY = $grid.Top + 8 + 16 * [math]::Floor($index / $columns)
                    $notes.Add([pscustomobject]@{ X = $noteX; ContentY = $screenY + (Get-RollScrollRow) * $rollRowPixels })
                    Invoke-RollDragWindow -Phase 'roll: pencil draw' -FromX $noteX -FromY $screenY -ToX ($noteX + $noteLength) -ToY $screenY
                }
                Add-UndoNote -Label 'roll: pencil draw' -Before $undoBefore -Expected $counts.Roll

                $undoBefore = Get-UndoStepCount
                Select-RollTool $selectTool
                $missed = 0
                foreach ($note in $notes) {
                    $noteY = Get-NoteScreenY -Grid $grid -Note $note
                    if ($null -eq $noteY) { $missed++; continue }
                    Invoke-RollDragWindow -Phase 'roll: drag move' -FromX ($note.X + 4) -FromY $noteY -ToX ($note.X + 4 + $noteLength) -ToY $noteY
                }
                Add-UndoNote -Label "roll: drag move ($missed notes scrolled out of the roll, skipped)" -Before $undoBefore -Expected ($counts.Roll - $missed)

                foreach ($index in 0..($counts.Roll - 1)) {
                    Invoke-RollDragWindow -Phase 'roll: box select' -FromX ($grid.Left + 10 + 10 * $index) -FromY ($grid.Top + 4) -ToX ($grid.Left + 300 + 20 * $index) -ToY ($grid.Top + 120)
                }

                # A drag along the note's row: it crosses the note whether the move above put it 30 px on or not.
                $undoBefore = Get-UndoStepCount
                Select-RollTool $eraseTool
                $missed = 0
                foreach ($note in $notes) {
                    $noteY = Get-NoteScreenY -Grid $grid -Note $note
                    if ($null -eq $noteY) { $missed++; continue }
                    Invoke-RollDragWindow -Phase 'roll: erase' -FromX ($note.X - 5) -FromY $noteY -ToX ($note.X + 2 * $noteLength + 10) -ToY $noteY
                }
                Add-UndoNote -Label "roll: erase ($missed notes scrolled out of the roll, skipped)" -Before $undoBefore -Expected ($counts.Roll - $missed)

                $undoBefore = Get-UndoStepCount
                foreach ($index in 0..($counts.Roll - 1)) {
                    $laneX = $grid.Left + 20 + 60 * ($index % 8)
                    Invoke-RollDragWindow -Phase 'roll: velocity lane edit' -FromX $laneX -FromY ($grid.LaneMiddle - 25) -ToX ($laneX + 40) -ToY ($grid.LaneMiddle + 25)
                }
                Add-UndoNote -Label 'roll: velocity lane edit' -Before $undoBefore -Expected $counts.Roll

                # The roll has the keyboard after a click on its grid; Esc clears the selection (Shift+arrow scrolls only with no note selected).
                Select-RollTool $selectTool
                Invoke-RollClick ($grid.Left + 20) ($grid.Top + 4)
                Send-Key -VirtualKey $virtualKeyEscape
                $rollHalf = [math]::Max(1, [int]($counts.Roll / 2))
                foreach ($step in 1..$counts.Roll) {
                    $key = if ($step -le $rollHalf) { $virtualKeyRight } else { $virtualKeyLeft }
                    Invoke-KeyWindow -Phase 'roll: keyboard scroll' -VirtualKey $key -Shift
                }
                foreach ($step in 1..$counts.Roll) {
                    $key = if ($step -le $rollHalf) { $virtualKeyAdd } else { $virtualKeySubtract }
                    Invoke-KeyWindow -Phase 'roll: keyboard zoom' -VirtualKey $key -Control
                }
            }

            if ($EditorIdleSeconds -gt 0) { Start-Sleep -Seconds $EditorIdleSeconds }
            Close-EditorSong
        }
    }

    if ('Memory' -in $Scenario) {
        $librarySet = @(Get-ChildItem -LiteralPath $LibraryFolder -File | Sort-Object Name | Select-Object -First $LibrarySongs)
        if ($librarySet.Count -lt $LibrarySongs) { Add-Note "memory: the library has only $($librarySet.Count) songs" }
        $library = @(foreach ($round in 1..$LibraryRounds) { $librarySet })
        Invoke-PerfSession -Name 'memory' -SongsFolder $LibraryFolder -StartTimeoutSeconds 180 -Scene {
            Enter-Editor
            $memoryPhase = "memory: open and close $($library.Count) songs"
            Measure-Window -Name $memoryPhase -Action {
                foreach ($song in $library) {
                    $opened = Open-SongFromPanel -FileName $song.Name
                    Add-ScriptTiming -Phase $memoryPhase -What 'open one library song (double click to the mark)' -Milliseconds $opened.ToMarkMilliseconds
                    if ($null -ne $opened.ToDrawnMilliseconds) {
                        Add-ScriptTiming -Phase $memoryPhase -What 'open one library song (double click to the song drawn)' -Milliseconds $opened.ToDrawnMilliseconds
                    }
                    Start-Sleep -Milliseconds 300
                    Close-EditorSong
                }
            }
        }
    }
} finally {
    Remove-Item Env:\SCORESHAPER_PERF -ErrorAction Ignore
    # A kept restore copy from a stopped app must not stay in the app's Backups folder (it would block the next capture).
    Move-FileAside -Folder $backupsFolder -AsideFolder $asideFolder
}

$newProblems = (Get-ProblemReportCount) - $problemsBefore
Add-Note "problem reports written by the app during the run: $newProblems"

$phasesPath = Join-Path $ResultFolder 'phases.json'
$timingsPath = Join-Path $ResultFolder 'script-timings.json'
$tablePath = Join-Path $ResultFolder 'ui-trial-table.txt'
ConvertTo-Json -InputObject @($script:Phases) -Depth 4 | Set-Content -LiteralPath $phasesPath -Encoding utf8NoBOM
ConvertTo-Json -InputObject ([ordered]@{ timings = @($script:Timings); notes = @($script:Notes) }) -Depth 4 | Set-Content -LiteralPath $timingsPath -Encoding utf8NoBOM
$logs = @(Get-ChildItem -LiteralPath $ResultFolder -Filter '*.perf.log' | Sort-Object Name | ForEach-Object { $_.FullName })
$table = & (Join-Path $Pipeline 'parse-perf-log.ps1') -LogPath $logs -PhasesPath $phasesPath -TimingsPath $timingsPath
$table | Set-Content -LiteralPath $tablePath -Encoding utf8NoBOM
Write-Output $table
Write-Output ('run time: {0:0.0} minutes; table: {1}' -f ((Get-Date) - $runStarted).TotalMinutes, $tablePath)

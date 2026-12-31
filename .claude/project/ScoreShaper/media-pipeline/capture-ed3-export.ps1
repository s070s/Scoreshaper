#Requires -Version 7
# Live look at the Editor's stage 3 export and print lines on the hidden desktop: File > "Export..." (Guitar Pro, MIDI, PDF, PNG at 72 / 150 / 300 dpi; part ticks; all bars, a bar range
# or the selection; one PDF per part or one book PDF with bookmarks; the notice with its Open folder button; no overwrite) and File > "Print..." (part ticks, bars, then the Windows
# print dialog; the last choice is remembered). The script writes one song (Export.gp: "Lead Guitar" and "Clarinet Part", 40 bars of 4/4, parts "Guitar" and "Clarinet" in song-parts.json),
# opens it in the Editor and checks, one PASS or FAIL line each (clicks are posted on the music, never SendInput):
#   - the Export window: the formats, the parts, which boxes belong to which format, the problems it names (no part, bad bars, no folder);
#   - every format written to a folder in the temp folder, then the files read back: .gp and .mid with the app's own reader, PDF pages and bookmarks, PNG sizes per dpi;
#   - the bar range and the selection give fewer pages than all bars (the selection gives exactly the bars of its first to its last note);
#   - a second export of the same names writes "Name 2" files and leaves the first files as they were;
#   - the notice "Exported ..." with its Open folder button (the button is only looked for, never pressed: it would open Explorer);
#   - the Print window: the parts, the bars, a bad range is named in the notice, Next opens the Windows print dialog, which is cancelled (no job is ever sent to a printer), the last choice is
#     ticked again when the window is reopened;
#   - with -DemoExePath: the Demo has Export and Print off in the File menu.
# The pictures are looked at by a person (the script cannot judge them). The run goes on after a FAIL and ends with exit 1 when any failed.
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-ed3-export.ps1 "-ScriptArguments:-ExePath '<exe>' [-DemoExePath '<demo exe>'] [-Dark]"
# Pictures: <media>/frames/ed3-export/<theme>-*.png; the exported files: <media>/ed3-export-out/<theme>.
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [string]$DemoExePath = '',
    [switch]$Dark
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')

$theme = if ($Dark) { 'dark' } else { 'light' }
$frames = Join-Path $Media 'frames/ed3-export'
New-Item -ItemType Directory -Force -Path $frames | Out-Null
Get-ChildItem -LiteralPath $frames -Filter "$theme-*" -ErrorAction Ignore | Remove-Item -Force
$root = Join-Path $Media 'ed3-export-songs'
Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path (Join-Path $root 'Guitar Tabs') | Out-Null
$songFile = Join-Path $root 'Guitar Tabs/Export.gp'
$outFolder = Join-Path $Media "ed3-export-out/$theme"
Remove-Item -LiteralPath $outFolder -Recurse -Force -ErrorAction Ignore
New-Item -ItemType Directory -Force -Path $outFolder | Out-Null

$baseTemplate = if ($Dark) { 'settings-template-dark.json' } else { 'settings-template.json' }
$quietTemplate = Join-Path $Media "settings-template-ed3-export-$theme.json"
$settings = Get-Content -LiteralPath (Join-Path $Media $baseTemplate) -Raw | ConvertFrom-Json -AsHashtable
$settings['Editor'] = @{ HearEnteredNotes = $false }
$settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $quietTemplate -Encoding utf8NoBOM

# ---- the song: 40 bars, two tracks, two parts ---------------------------------------------------------------------------------------------------------------------
$barCount = 40
$guitarBars = (1..$barCount | ForEach-Object { ':4 0.4 2.4 3.3 0.3 |' }) -join ' '
$clarinetBars = (1..$barCount | ForEach-Object { ':4 c4 d4 e4 f4 |' }) -join ' '
$tex = "\title ""Export Look"" \artist ""Some Artist"" \tempo 100 .`n" +
    "\track ""Lead Guitar"" ""Gtr"" \instrument 25 $guitarBars `n" +
    "\track ""Clarinet Part"" ""Clr"" \instrument 71 $clarinetBars"
$libraryFolder = Split-Path -Parent $ExePath
Add-Type -Path (Join-Path $libraryFolder 'AlphaTab.dll')
Add-Type -Path (Join-Path $libraryFolder 'Melanchall.DryWetMidi.dll')
Add-Type -Path (Join-Path $libraryFolder 'GuitarProWizard.Core.dll')
$demoScore = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex($tex)
[System.IO.File]::WriteAllBytes($songFile, [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($demoScore))
Write-Output "song Export.gp: $($demoScore.Tracks.Count) tracks, $($demoScore.MasterBars.Count) bars"
# The parts are kept beside the song in the app's song-parts.json (the key is the upper-case path as the app sees it; the settings folder is restored after the run).
$partsFile = Join-Path $script:AppDataFolder 'song-parts.json'
function Write-PartsFile {
    $songs = @{ 'T:\GUITAR TABS\EXPORT.GP' = @(@{ name = 'Guitar'; tracks = @(0) }, @{ name = 'Clarinet'; tracks = @(1) }) }
    New-Item -ItemType Directory -Force -Path $script:AppDataFolder | Out-Null
    @{ version = 1; songs = $songs } | ConvertTo-Json -Depth 6 -Compress | Set-Content -LiteralPath $partsFile -Encoding utf8NoBOM
}

# ---- the app's menus and windows (the same helpers as capture-ed3-layout.ps1) ---------------------------------------------------------------------------------------
$script:Results = [System.Collections.Generic.List[object]]::new()
$script:PictureNumber = 0

function Add-Result {
    param([string]$Step, [bool]$Passed, [string]$Detail = '')
    $script:Results.Add([pscustomobject]@{ Step = $Step; Passed = $Passed })
    Write-Output ('RESULT {0}: {1}{2}' -f $Step, $(if ($Passed) { 'PASS' } else { 'FAIL' }), $(if ($Detail) { " ($Detail)" } else { '' }))
}

function Save-Look {
    # A picture of the whole window with every open dialog drawn on it; the numbers keep the order of the run.
    param([string]$Name)
    $script:PictureNumber++
    Save-Frame -Name ('{0}-{1:00}-{2}' -f $theme, $script:PictureNumber, $Name) -SettleMilliseconds 700 | Out-Null
}

function Get-WindowText {
    param($Root = $script:MainWindow)
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    return @($Root.FindAll($script:Scope::Descendants, $text) | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.Name } | ForEach-Object { $_.Current.Name })
}

function Get-MenuWindow {
    $found = @()
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) { $found += $handle }
    }
    return $found
}

function Open-MenuBarMenu {
    param([string]$Name)
    Open-MenuTitle -Name $Name
    $deadline = (Get-Date).AddSeconds(8)
    do {
        Start-Sleep -Milliseconds 300
        $handles = @(Get-MenuWindow)
    } while ($handles.Count -eq 0 -and (Get-Date) -lt $deadline -and -not $script:AppProcess.HasExited)
    if ($handles.Count -eq 0) { return $null }
    $firstLine = @{ File = 'Open song'; Edit = 'Undo'; View = 'Zoom in' }[$Name]
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    $handles = @($handles | Where-Object { $first = $script:Automation::FromHandle($_).FindFirst($script:Scope::Descendants, $menuItem); $first -and $first.Current.Name -like "$firstLine*" })
    if ($handles.Count -eq 0) { return $null }
    $window = $script:Automation::FromHandle(@($handles | Select-Object -Last 1)[0])
    return @($window.FindAll($script:Scope::Descendants, $menuItem))
}

function Find-Line {
    # The line of that name; a dialog line ends in "..." or an ellipsis character, so a name followed by those matches too.
    param([object[]]$Lines, [string]$Name)
    return @($Lines | Where-Object { $_.Current.Name -eq $Name -or $_.Current.Name -eq "$Name..." -or $_.Current.Name -eq "$Name$([char]0x2026)" }) | Select-Object -Last 1
}

function Get-FileMenuLine {
    # The File menu is opened and the named line returned (the menu stays open: Close-OpenMenu closes it).
    param([string]$Line)
    $lines = Open-MenuBarMenu -Name 'File'
    if (-not $lines) { throw 'The File menu did not open.' }
    $target = Find-Line -Lines $lines -Name $Line
    if (-not $target) { throw "No line '$Line' in File (lines: $(($lines | ForEach-Object { $_.Current.Name }) -join ', '))." }
    return $target
}

function Close-OpenMenu {
    [EditorInput]::Key($script:MainHandle, 0x1B, 400)
    [EditorInput]::Key($script:MainHandle, 0x1B, 400)
    Start-Sleep -Milliseconds 500
}

function Invoke-FileLine {
    # A menu that did not open (a left-over open menu) is closed with Escape and tried once more.
    param([string]$Line)
    try { $target = Get-FileMenuLine -Line $Line } catch {
        Close-OpenMenu
        $target = Get-FileMenuLine -Line $Line
    }
    $deadline = (Get-Date).AddSeconds(4)
    while (-not $target.Current.IsEnabled -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    if (-not $target.Current.IsEnabled) { throw "The line '$Line' is off." }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 800
}

function Get-ToolDialog {
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $window = $script:Automation::FromHandle($handle)
        if ($window.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and $window.Current.Name) { return $window }
    }
    return $null
}

function Wait-ToolDialog {
    param([int]$Seconds = 4)
    $deadline = (Get-Date).AddSeconds($Seconds)
    do { $dialog = Get-ToolDialog; if ($dialog) { return $dialog }; Start-Sleep -Milliseconds 250 } while ((Get-Date) -lt $deadline)
    return $null
}

function Get-DialogElementName {
    param($Dialog)
    return @($Dialog.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { "$($_.Current.ControlType.ProgrammaticName -replace 'ControlType\.','')='$($_.Current.Name)'" })
}

function Find-Control {
    # One control of a window by type and name, or $null (no waiting).
    param($Dialog, [System.Windows.Automation.ControlType]$Type, [string]$Name)
    $condition = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, $Type)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)))
    return $Dialog.FindFirst($script:Scope::Descendants, $condition)
}

function Get-Control {
    param($Dialog, [System.Windows.Automation.ControlType]$Type, [string]$Name)
    $found = Find-Control -Dialog $Dialog -Type $Type -Name $Name
    if (-not $found) { throw "No $($Type.ProgrammaticName) '$Name' in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    return $found
}

function Test-Shown {
    param($Dialog, [System.Windows.Automation.ControlType]$Type, [string]$Name)
    $found = Find-Control -Dialog $Dialog -Type $Type -Name $Name
    return [bool]($found -and -not $found.Current.IsOffscreen)
}

function Close-ToolDialog {
    param($Dialog)
    try { Invoke-Element -Element (Get-Control -Dialog $Dialog -Type ([System.Windows.Automation.ControlType]::Button) -Name 'Cancel') } catch { [EditorInput]::Key([IntPtr]$Dialog.Current.NativeWindowHandle, 0x1B, 500) }
    $deadline = (Get-Date).AddSeconds(8)
    while ((Get-ToolDialog) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    Start-Sleep -Milliseconds 500
}

function Open-TextSong {
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Output 'no first-use tip' }
    Switch-ElementToggle -Element (Find-Element -Name 'Files panel')
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File 'Export.gp'
    Select-FirstNote
}

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class NativeDialog
{
    delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

    // The visible top-level windows of a process that are not WPF windows (the Windows print dialog is a "#32770" window): { Handle, ClassName, Title }.
    public static List<NativeDialogInfo> Of(uint processId)
    {
        var found = new List<NativeDialogInfo>();
        foreach (var info in Collect(processId)) { if (info.ClassName == "#32770" && info.Visible) found.Add(info); }
        return found;
    }

    public static List<string> All(uint processId)
    {
        var found = new List<string>();
        foreach (var info in Collect(processId)) { found.Add(info.ClassName + " '" + info.Title + "' visible " + info.Visible); }
        return found;
    }

    static List<NativeDialogInfo> Collect(uint processId)
    {
        var found = new List<NativeDialogInfo>();
        EnumWindows((window, data) =>
        {
            uint owner; GetWindowThreadProcessId(window, out owner);
            if (owner != processId) return true;
            var className = new StringBuilder(256); GetClassName(window, className, 256);
            var title = new StringBuilder(256); GetWindowText(window, title, 256);
            found.Add(new NativeDialogInfo { Handle = window.ToInt64(), ClassName = className.ToString(), Title = title.ToString(), Visible = IsWindowVisible(window) });
            return true;
        }, IntPtr.Zero);
        return found;
    }
}

public class NativeDialogInfo { public long Handle; public string ClassName; public string Title; public bool Visible; }
"@
# ---- the windows' own controls ------------------------------------------------------------------------------------------------------------------------------------
$typeRadio = [System.Windows.Automation.ControlType]::RadioButton
$typeCheck = [System.Windows.Automation.ControlType]::CheckBox
$typeEdit = [System.Windows.Automation.ControlType]::Edit
$typeButton = [System.Windows.Automation.ControlType]::Button
$typeCombo = [System.Windows.Automation.ControlType]::ComboBox
$resolutionOptions = @('72 dpi', '150 dpi', '300 dpi')

function Get-RadioState {
    param($Dialog, [string]$Name)
    return (Get-Control -Dialog $Dialog -Type $typeRadio -Name $Name).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
}

function Get-CheckState {
    param($Dialog, [string]$Name)
    return "$((Get-Control -Dialog $Dialog -Type $typeCheck -Name $Name).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)" -eq 'On'
}

function Enter-PartTick {
    # The part boxes named in $Ticked are on, every other one off.
    param($Dialog, [string[]]$Ticked)
    foreach ($name in @('All tracks', 'Guitar', 'Clarinet')) {
        Switch-ElementToggle -Element (Get-Control -Dialog $Dialog -Type $typeCheck -Name $name) -On ($name -in $Ticked)
    }
}

function Enter-BarRange {
    param($Dialog, [string]$First, [string]$Last)
    Write-ElementValue -Element (Get-Control -Dialog $Dialog -Type $typeEdit -Name 'First bar') -Value $First
    Write-ElementValue -Element (Get-Control -Dialog $Dialog -Type $typeEdit -Name 'Last bar') -Value $Last
    Select-Element -Element (Get-Control -Dialog $Dialog -Type $typeRadio -Name 'Bar range')
}

function Enter-Resolution {
    # A drop-down (Home, then Down as often as the choice is down the list; the box has no Expand or Select pattern).
    param($Dialog, [string]$Value)
    $combo = Get-Control -Dialog $Dialog -Type $typeCombo -Name 'Resolution'
    $combo.SetFocus()
    Start-Sleep -Milliseconds 400
    $handle = [IntPtr]$Dialog.Current.NativeWindowHandle
    [EditorInput]::Key($handle, 0x24, 500)
    for ($press = 0; $press -lt [Array]::IndexOf($resolutionOptions, $Value); $press++) { [EditorInput]::Key($handle, 0x28, 500) }
}

function Open-ExportWindow {
    Invoke-FileLine -Line 'Export'
    $dialog = Wait-ToolDialog
    if (-not $dialog -or $dialog.Current.Name -ne 'Export') { throw "The Export window did not open (found: $(if ($dialog) { $dialog.Current.Name } else { 'nothing' }))." }
    return $dialog
}

function Open-ExportWindowToFolder {
    # The window opens on the folder of the song; every export of this script goes to the folder in the temp folder instead.
    $dialog = Open-ExportWindow
    Write-ElementValue -Element (Get-Control -Dialog $dialog -Type $typeEdit -Name 'Export folder') -Value $outFolder
    return $dialog
}

function Get-FolderFile {
    return @(Get-ChildItem -LiteralPath $outFolder -File | ForEach-Object { $_.Name } | Sort-Object)
}

function Invoke-Export {
    # Presses Export in the open window and waits: the window closes after a finished export (returned: the new file names), or stays with a sentence of the problem.
    param($Dialog, [string]$Picture = '')
    $before = @(Get-FolderFile)
    if ($Picture) { Save-Look -Name "$Picture-window" }
    Invoke-Element -Element (Get-Control -Dialog $Dialog -Type $typeButton -Name 'Export')
    $problem = ''
    $deadline = (Get-Date).AddSeconds(120)
    do {
        Start-Sleep -Milliseconds 600
        $open = Get-ToolDialog
        # A problem is one of the app's sentences; the same sentence may already be shown from the press before, so the text is read again, not compared.
        if ($open) { $problem = (@(Get-WindowText -Root $open) | Where-Object { $_ -match 'Tick at least|Choose bars|not there|Select notes|could not|Nothing was exported|does not export' }) -join ' ' }
    } while ($open -and -not $problem -and (Get-Date) -lt $deadline)
    Start-Sleep -Milliseconds 800
    $new = @(Get-FolderFile | Where-Object { $_ -notin $before })
    return [pscustomobject]@{ Files = $new; Problem = $problem; Closed = -not $open }
}

function Get-Notice {
    $found = @(Get-WindowText | Where-Object { $_ -like 'Exported *' -or $_ -like 'Sent to the printer*' })
    return ($found -join ' ')
}

function Close-Notice {
    try { Invoke-Element -Element (Find-Element -Name 'Dismiss save notice' -TimeoutSeconds 2) } catch { Write-Verbose 'no notice to close' }
    Start-Sleep -Milliseconds 400
}

function Test-ExportFile {
    # The files of one export: the names wanted are all there.
    param([string]$Step, $Result, [string[]]$Wanted)
    $names = @($Result.Files)
    $missing = @($Wanted | Where-Object { $_ -notin $names })
    Add-Result -Step $Step -Passed ($Result.Closed -and $missing.Count -eq 0 -and $names.Count -eq $Wanted.Count) -Detail "files: $($names -join ', ')$(if ($missing) { "; missing: $($missing -join ', ')" })$(if ($Result.Problem) { "; window says: $($Result.Problem)" })"
}

function Read-FileByte {
    param([string]$Name)
    return [System.IO.File]::ReadAllBytes((Join-Path $outFolder $Name))
}

function Measure-Pdf {
    # { Pages, Outlines, Titles }: page objects, whether a bookmark tree is there and the text of its /Title entries.
    param([string]$Name)
    $text = [System.Text.Encoding]::Latin1.GetString((Read-FileByte -Name $Name))
    $pages = [regex]::Matches($text, '/Type\s*/Page(?![s\w])').Count
    # A bookmark title is hex text: FEFF, then the letters as UTF-16 big endian.
    $titles = @([regex]::Matches($text, '/Title\s*<FEFF([0-9A-Fa-f]*)>') | ForEach-Object {
        $hex = $_.Groups[1].Value
        [System.Text.Encoding]::BigEndianUnicode.GetString([byte[]]@(0..($hex.Length / 2 - 1) | ForEach-Object { [Convert]::ToByte($hex.Substring(2 * $_, 2), 16) }))
    })
    return [pscustomobject]@{ Pages = $pages; Outlines = $text.Contains('/Outlines'); Titles = $titles }
}

function Measure-Png {
    # { Width, Height } from the header of the PNG file.
    param([string]$Name)
    $bytes = Read-FileByte -Name $Name
    if ($bytes.Length -lt 24 -or [System.Text.Encoding]::ASCII.GetString($bytes, 1, 3) -ne 'PNG') { return [pscustomobject]@{ Width = 0; Height = 0 } }
    # Each byte is made an int first: a shift of a byte would lose the high bits.
    $width = ([int]$bytes[16] -shl 24) + ([int]$bytes[17] -shl 16) + ([int]$bytes[18] -shl 8) + [int]$bytes[19]
    $height = ([int]$bytes[20] -shl 24) + ([int]$bytes[21] -shl 16) + ([int]$bytes[22] -shl 8) + [int]$bytes[23]
    return [pscustomobject]@{ Width = $width; Height = $height }
}

function Get-FileFor {
    # The first file of the folder that starts with the text and ends with the ending.
    param([string]$Start, [string]$Ending)
    return @(Get-FolderFile | Where-Object { $_.StartsWith($Start) -and $_.EndsWith($Ending) }) | Select-Object -First 1
}

function Format-TrackName {
    param($Score)
    return ($Score.Tracks | ForEach-Object { $_.Name }) -join '+'
}

# ---- session 1: the Full edition ----------------------------------------------------------------------------------------------------------------------------------
Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $ExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
    trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
    Write-PartsFile
    Open-TextSong
    Save-Look -Name 'song-opened'

    # The File menu: both lines on, in the Full edition.
    try {
        $lines = Open-MenuBarMenu -Name 'File'
        if (-not $lines) { throw 'The File menu did not open.' }
        $exportLine = Find-Line -Lines $lines -Name 'Export'
        $printLine = Find-Line -Lines $lines -Name 'Print'
        Save-Look -Name 'file-menu'
        Add-Result -Step 'Full: File > Export... and File > Print... are on' -Passed ($exportLine.Current.IsEnabled -and $null -ne $printLine -and $printLine.Current.IsEnabled) -Detail "Export on $($exportLine.Current.IsEnabled), Print on $(if ($printLine) { $printLine.Current.IsEnabled } else { 'missing' })"
        Close-OpenMenu
    } catch {
        Add-Result -Step 'Full: File > Export... and File > Print... are on' -Passed $false -Detail $_.Exception.Message
        Close-OpenMenu
    }

    # The window as it opens (no selection yet).
    $dialog = Open-ExportWindow
    Write-Output "window 'Export': $((Get-DialogElementName -Dialog $dialog) -join ', ')"
    $defaults = (Get-RadioState $dialog 'Guitar Pro') -and (Get-CheckState $dialog 'All tracks') -and -not (Get-CheckState $dialog 'Guitar') -and -not (Get-CheckState $dialog 'Clarinet')
    Add-Result -Step 'window: Guitar Pro and All tracks are chosen as it opens; the parts Guitar and Clarinet are listed, not ticked' -Passed $defaults -Detail "elements: $((Get-DialogElementName -Dialog $dialog | Where-Object { $_ -like 'CheckBox=*' }) -join ', ')"
    $guitarOnly = -not (Test-Shown -Dialog $dialog -Type $typeRadio -Name 'All bars') -and -not (Test-Shown -Dialog $dialog -Type $typeCombo -Name 'Resolution') -and -not (Test-Shown -Dialog $dialog -Type $typeRadio -Name 'One PDF per part')
    Add-Result -Step 'Guitar Pro: no bars, no PDF split and no resolution are shown' -Passed $guitarOnly
    Save-Look -Name 'export-guitar-pro'
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'PDF')
    Start-Sleep -Milliseconds 600
    $pdfShows = (Test-Shown -Dialog $dialog -Type $typeRadio -Name 'All bars') -and (Test-Shown -Dialog $dialog -Type $typeRadio -Name 'One PDF per part') -and -not (Test-Shown -Dialog $dialog -Type $typeCombo -Name 'Resolution')
    Add-Result -Step 'PDF: bars and the PDF split are shown, no resolution' -Passed $pdfShows
    $noSelection = -not (Get-Control -Dialog $dialog -Type $typeRadio -Name 'The selection').Current.IsEnabled
    Add-Result -Step 'PDF: "The selection" is off while nothing is selected' -Passed $noSelection
    Save-Look -Name 'export-pdf'
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'PNG')
    Start-Sleep -Milliseconds 600
    $pngShows = (Test-Shown -Dialog $dialog -Type $typeRadio -Name 'All bars') -and (Test-Shown -Dialog $dialog -Type $typeCombo -Name 'Resolution') -and -not (Test-Shown -Dialog $dialog -Type $typeRadio -Name 'One PDF per part')
    Add-Result -Step 'PNG: bars and the resolution are shown, no PDF split' -Passed $pngShows
    Save-Look -Name 'export-png'
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'MIDI')
    Start-Sleep -Milliseconds 400
    Add-Result -Step 'MIDI: no bars, no PDF split and no resolution are shown' -Passed (-not (Test-Shown -Dialog $dialog -Type $typeRadio -Name 'All bars') -and -not (Test-Shown -Dialog $dialog -Type $typeCombo -Name 'Resolution'))

    # The problems the window names (the window stays open).
    Enter-PartTick -Dialog $dialog -Ticked @()
    $problem = Invoke-Export -Dialog $dialog
    Add-Result -Step 'no part ticked: the window says so and stays open' -Passed (-not $problem.Closed -and $problem.Problem -like '*Tick at least one part*') -Detail $problem.Problem
    Save-Look -Name 'export-problem-no-part'
    Enter-PartTick -Dialog $dialog -Ticked @('All tracks')
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'PDF')
    Start-Sleep -Milliseconds 500
    Enter-BarRange -Dialog $dialog -First '9' -Last '3'
    $problem = Invoke-Export -Dialog $dialog
    Add-Result -Step 'bars 9 to 3: the window names the bars that fit and stays open' -Passed (-not $problem.Closed -and $problem.Problem -like "*Choose bars from 1 to $barCount*") -Detail $problem.Problem
    Save-Look -Name 'export-problem-bars'
    Enter-BarRange -Dialog $dialog -First '1' -Last '999'
    $problem = Invoke-Export -Dialog $dialog
    Add-Result -Step "bars 1 to 999: the window names the bars that fit (1 to $barCount)" -Passed (-not $problem.Closed -and $problem.Problem -like "*Choose bars from 1 to $barCount*") -Detail $problem.Problem
    $folderBox = Get-Control -Dialog $dialog -Type $typeEdit -Name 'Export folder'
    $firstFolder = $folderBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    Add-Result -Step 'the folder box starts with the folder of the song' -Passed ($firstFolder -like '*Guitar Tabs') -Detail $firstFolder
    Write-ElementValue -Element $folderBox -Value (Join-Path $outFolder 'not-there')
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'All bars')
    $problem = Invoke-Export -Dialog $dialog
    Add-Result -Step 'a folder that is not there: the window says so and stays open' -Passed (-not $problem.Closed -and $problem.Problem -like '*folder is not there*') -Detail $problem.Problem
    Write-ElementValue -Element $folderBox -Value $outFolder
    $firstBox = Get-Control -Dialog $dialog -Type $typeEdit -Name 'First bar'
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'All bars')
    $firstBox.SetFocus()
    Start-Sleep -Milliseconds 500
    Add-Result -Step 'a click into a bar box chooses "Bar range"' -Passed (Get-RadioState $dialog 'Bar range')
    Close-ToolDialog -Dialog $dialog
    Add-Result -Step 'Cancel writes nothing' -Passed (@(Get-FolderFile).Count -eq 0) -Detail "files: $((Get-FolderFile) -join ', ')"

    # Guitar Pro and MIDI: one file per part.
    $dialog = Open-ExportWindowToFolder
    Write-ElementValue -Element (Get-Control -Dialog $dialog -Type $typeEdit -Name 'Export folder') -Value $outFolder
    Enter-PartTick -Dialog $dialog -Ticked @('All tracks', 'Guitar', 'Clarinet')
    $result = Invoke-Export -Dialog $dialog -Picture 'gp-three-parts'
    Test-ExportFile -Step 'Guitar Pro, three parts: one .gp file for each' -Result $result -Wanted @('Export - All tracks.gp', 'Export - Clarinet.gp', 'Export - Guitar.gp')
    $notice = Get-Notice
    $openFolder = Find-Control -Dialog $script:MainWindow -Type $typeButton -Name 'Open the export folder'
    Save-Look -Name 'notice-gp'
    Add-Result -Step 'notice: "Exported 3 files." with an Open folder button (not pressed)' -Passed ($notice -eq 'Exported 3 files.' -and $null -ne $openFolder) -Detail "notice '$notice'; button $(if ($openFolder) { "'$($openFolder.Current.Name)' at $([int]$openFolder.Current.BoundingRectangle.Left),$([int]$openFolder.Current.BoundingRectangle.Top)" } else { 'missing' })"
    foreach ($case in @(@{ File = 'Export - All tracks.gp'; Tracks = 2 }, @{ File = 'Export - Guitar.gp'; Tracks = 1 }, @{ File = 'Export - Clarinet.gp'; Tracks = 1 })) {
        try {
            $read = [GuitarProWizard.Core.Loading.ScoreReader]::LoadFile((Join-Path $outFolder $case.File))
            Add-Result -Step "file $($case.File): read with the app's reader, $($case.Tracks) track(s) and $barCount bars" -Passed ($read.Tracks.Count -eq $case.Tracks -and $read.MasterBars.Count -eq $barCount) -Detail "$($read.Tracks.Count) tracks ($(Format-TrackName $read)), $($read.MasterBars.Count) bars"
        } catch { Add-Result -Step "file $($case.File): read with the app's reader" -Passed $false -Detail $_.Exception.Message }
    }
    Close-Notice
    Add-Result -Step 'notice: OK dismisses it and the Open folder button goes' -Passed ($null -eq (Find-Control -Dialog $script:MainWindow -Type $typeButton -Name 'Open the export folder'))

    # A second export of the same names: numbered files, the first ones untouched.
    $hashBefore = @('Export - All tracks.gp', 'Export - Guitar.gp', 'Export - Clarinet.gp') | ForEach-Object { (Get-FileHash -LiteralPath (Join-Path $outFolder $_)).Hash }
    $dialog = Open-ExportWindowToFolder
    Enter-PartTick -Dialog $dialog -Ticked @('All tracks', 'Guitar', 'Clarinet')
    $result = Invoke-Export -Dialog $dialog
    Test-ExportFile -Step 'Guitar Pro again: the same names get " 2" and nothing is overwritten' -Result $result -Wanted @('Export - All tracks 2.gp', 'Export - Clarinet 2.gp', 'Export - Guitar 2.gp')
    $hashAfter = @('Export - All tracks.gp', 'Export - Guitar.gp', 'Export - Clarinet.gp') | ForEach-Object { (Get-FileHash -LiteralPath (Join-Path $outFolder $_)).Hash }
    Add-Result -Step 'Guitar Pro again: the first three files are byte for byte as before' -Passed (($hashBefore -join ',') -eq ($hashAfter -join ','))
    Save-Look -Name 'notice-numbered'
    Close-Notice

    $dialog = Open-ExportWindowToFolder
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'MIDI')
    Enter-PartTick -Dialog $dialog -Ticked @('All tracks', 'Guitar', 'Clarinet')
    $result = Invoke-Export -Dialog $dialog
    Test-ExportFile -Step 'MIDI, three parts: one .mid file for each' -Result $result -Wanted @('Export - All tracks.mid', 'Export - Clarinet.mid', 'Export - Guitar.mid')
    Close-Notice
    foreach ($case in @(@{ File = 'Export - All tracks.mid'; Parts = 2 }, @{ File = 'Export - Guitar.mid'; Parts = 1 }, @{ File = 'Export - Clarinet.mid'; Parts = 1 })) {
        try {
            $read = [GuitarProWizard.Core.Midi.MidiFileReader]::Read([System.IO.File]::ReadAllBytes((Join-Path $outFolder $case.File)))
            $noteCounts = @($read.Parts | ForEach-Object { $_.Notes.Count })
            Add-Result -Step "file $($case.File): read with the app's MIDI reader, $($case.Parts) part(s) with notes" -Passed ($read.Parts.Count -eq $case.Parts -and @($noteCounts | Where-Object { $_ -gt 0 }).Count -eq $case.Parts) -Detail "$($read.Parts.Count) parts, notes per part: $($noteCounts -join ', ')"
        } catch { Add-Result -Step "file $($case.File): read with the app's MIDI reader" -Passed $false -Detail $_.Exception.Message }
    }
    # PDF: one per part, all bars; then a bar range; then one book PDF.
    $dialog = Open-ExportWindowToFolder
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'PDF')
    Enter-PartTick -Dialog $dialog -Ticked @('All tracks', 'Guitar', 'Clarinet')
    $result = Invoke-Export -Dialog $dialog
    Test-ExportFile -Step 'PDF, one per part, all bars: three files' -Result $result -Wanted @('Export - All tracks.pdf', 'Export - Clarinet.pdf', 'Export - Guitar.pdf')
    Save-Look -Name 'notice-pdf'
    Close-Notice
    $allPages = Measure-Pdf -Name 'Export - All tracks.pdf'
    $guitarPages = Measure-Pdf -Name 'Export - Guitar.pdf'
    Add-Result -Step "PDF all bars: $barCount bars run over several pages" -Passed ($allPages.Pages -ge 2 -and $guitarPages.Pages -ge 2) -Detail "All tracks $($allPages.Pages) pages, Guitar $($guitarPages.Pages) pages"

    $dialog = Open-ExportWindowToFolder
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'PDF')
    Enter-PartTick -Dialog $dialog -Ticked @('All tracks')
    Enter-BarRange -Dialog $dialog -First '5' -Last '8'
    $result = Invoke-Export -Dialog $dialog -Picture 'pdf-bar-range'
    Test-ExportFile -Step 'PDF, bars 5 to 8, All tracks: a numbered file' -Result $result -Wanted @('Export - All tracks 2.pdf')
    Close-Notice
    $rangePages = Measure-Pdf -Name 'Export - All tracks 2.pdf'
    $rangeBytes = Read-FileByte -Name 'Export - All tracks 2.pdf'
    $expected = [GuitarProWizard.Core.Editing.SongParts]::PrintedSheet([GuitarProWizard.Core.Loading.ScoreReader]::LoadFile($songFile), $null, (New-Object GuitarProWizard.Core.Settings.SheetSettings), [System.ValueTuple[int, int]]::new(5, 8))
    Add-Result -Step 'PDF bars 5 to 8: one page, fewer than all bars, the same bytes as the app makes for bars 5 to 8' -Passed ($rangePages.Pages -eq 1 -and $rangePages.Pages -lt $allPages.Pages -and [System.Linq.Enumerable]::SequenceEqual([byte[]]$expected.Bytes, [byte[]]$rangeBytes)) -Detail "$($rangePages.Pages) page(s); all bars $($allPages.Pages)"

    $dialog = Open-ExportWindowToFolder
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'PDF')
    Enter-PartTick -Dialog $dialog -Ticked @('Guitar', 'Clarinet')
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'One PDF with all the parts')
    $result = Invoke-Export -Dialog $dialog -Picture 'pdf-book'
    Test-ExportFile -Step 'PDF, one book with all the parts: one file' -Result $result -Wanted @('Export - sheets.pdf')
    Close-Notice
    if ($result.Files.Count -ge 1) {
        $book = Measure-Pdf -Name $result.Files[0]
        $names = $book.Titles -join ' | '
        Add-Result -Step 'book PDF: the pages of both parts and a bookmark for each part' -Passed ($book.Outlines -and $names -like '*Guitar*' -and $names -like '*Clarinet*' -and $book.Pages -eq $guitarPages.Pages + (Measure-Pdf -Name 'Export - Clarinet.pdf').Pages) -Detail "pages $($book.Pages), outlines $($book.Outlines), titles: $names"
    }

    # PNG at 72, 150 and 300 dpi (bars 5 to 8: one page each).
    $widthOf = @{}
    foreach ($dpi in 72, 150, 300) {
        $dialog = Open-ExportWindowToFolder
        Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'PNG')
        Enter-PartTick -Dialog $dialog -Ticked @('Guitar')
        Enter-BarRange -Dialog $dialog -First '5' -Last '8'
        Enter-Resolution -Dialog $dialog -Value "$dpi dpi"
        $result = Invoke-Export -Dialog $dialog -Picture $(if ($dpi -eq 300) { 'png-300' } else { '' })
        Close-Notice
        $picture = if ($result.Files.Count -ge 1) { $result.Files[0] } else { '' }
        $size = if ($picture) { Measure-Png -Name $picture } else { [pscustomobject]@{ Width = 0; Height = 0 } }
        $widthOf[$dpi] = $size.Width
        # Letter is 612 x 792 points, A4 595.28 x 841.89: the picture is the page times dpi / 72.
        # The writer cuts the size to whole pixels (no rounding).
        $isLetter = $size.Width -eq [Math]::Floor(612 * $dpi / 72) -and $size.Height -eq [Math]::Floor(792 * $dpi / 72)
        $isA4 = $size.Width -eq [Math]::Floor(595.28 * $dpi / 72) -and $size.Height -eq [Math]::Floor(841.89 * $dpi / 72)
        Add-Result -Step "PNG at $dpi dpi: one picture, the size of the page at $dpi dpi" -Passed ($result.Files.Count -eq 1 -and ($isLetter -or $isA4)) -Detail "$picture $($size.Width) x $($size.Height)$(if ($isLetter) { ' (Letter)' } elseif ($isA4) { ' (A4)' })"
    }
    Add-Result -Step 'PNG: the three resolutions are three sizes in the order 72 < 150 < 300' -Passed ($widthOf[72] -gt 0 -and $widthOf[72] -lt $widthOf[150] -and $widthOf[150] -lt $widthOf[300]) -Detail "widths $($widthOf[72]), $($widthOf[150]), $($widthOf[300])"
    Write-Output "png files: $((Get-FolderFile | Where-Object { $_ -like '*.png' }) -join ', ')"

    # PNG with all bars: every page is a file "Name - 1.png", "Name - 2.png" ...
    $dialog = Open-ExportWindowToFolder
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'PNG')
    Enter-PartTick -Dialog $dialog -Ticked @('Clarinet')
    Enter-Resolution -Dialog $dialog -Value '72 dpi'
    $result = Invoke-Export -Dialog $dialog
    Close-Notice
    $clarinetPages = (Measure-Pdf -Name 'Export - Clarinet.pdf').Pages
    $expectedNames = @(1..$clarinetPages | ForEach-Object { "Export - Clarinet - $_.png" })
    Test-ExportFile -Step 'PNG, all bars: one picture per page, "Name - 1.png" and on' -Result $result -Wanted $expectedNames
    $keep = Get-FileFor -Start 'Export - Guitar - ' -Ending '.png'
    if ($keep) { Copy-Item -LiteralPath (Join-Path $outFolder $keep) -Destination (Join-Path $frames "$theme-exported-page-$keep") }

    # The selection: a drag over the music, then "The selection" is on.
    Select-FirstNote
    # A drag over the notes of the first three bars of both staves (the page starts at about x 200 of the music area at 1920 x 1080).
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $dragFrom = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left + 300), [int]($music.Top + 140))
    $dragTo = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left + 700), [int]($music.Top + 330))
    [EditorInput]::Drag($script:MainHandle, $dragFrom.X, $dragFrom.Y, $dragTo.X, $dragTo.Y)
    Start-Sleep -Milliseconds 800
    Save-Look -Name 'selection-dragged'
    $dialog = Open-ExportWindowToFolder
    Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'PDF')
    Enter-PartTick -Dialog $dialog -Ticked @('All tracks')
    $selectionOn = (Get-Control -Dialog $dialog -Type $typeRadio -Name 'The selection').Current.IsEnabled
    Add-Result -Step 'with notes selected: "The selection" is on' -Passed $selectionOn
    if ($selectionOn) { Select-Element -Element (Get-Control -Dialog $dialog -Type $typeRadio -Name 'The selection') }
    $result = Invoke-Export -Dialog $dialog -Picture 'pdf-selection'
    if (-not $result.Closed) { Close-ToolDialog -Dialog $dialog }
    Close-Notice
    $selectionFile = @($result.Files)[0]
    if ($selectionFile) {
        $selectionPages = Measure-Pdf -Name $selectionFile
        $selectionBytes = Read-FileByte -Name $selectionFile
        $match = 0
        $song = [GuitarProWizard.Core.Loading.ScoreReader]::LoadFile($songFile)
        foreach ($last in 1..12) {
            $bars = [GuitarProWizard.Core.Editing.SongParts]::PrintedSheet($song, $null, (New-Object GuitarProWizard.Core.Settings.SheetSettings), [System.ValueTuple[int, int]]::new(1, $last))
            if ([System.Linq.Enumerable]::SequenceEqual([byte[]]$bars.Bytes, [byte[]]$selectionBytes)) { $match = $last; break }
        }
        Add-Result -Step 'PDF of the selection: fewer pages than all bars and the bars of the drag (from bar 1)' -Passed ($result.Closed -and $selectionPages.Pages -lt $allPages.Pages -and $match -gt 0) -Detail "$selectionFile, $($selectionPages.Pages) page(s); equals the app's sheet of bars 1 to $match"
    } else {
        Add-Result -Step 'PDF of the selection' -Passed $false -Detail "no file; window says: $($result.Problem)"
    }

    # The Print window.
    Invoke-FileLine -Line 'Print'
    $print = Wait-ToolDialog
    if (-not $print -or $print.Current.Name -ne 'Print') { throw "The Print window did not open (found: $(if ($print) { $print.Current.Name } else { 'nothing' }))." }
    Write-Output "window 'Print': $((Get-DialogElementName -Dialog $print) -join ', ')"
    Save-Look -Name 'print-window'
    $printDefaults = (Get-CheckState $print 'All tracks') -and (Get-RadioState $print 'All bars') -and (Test-Shown -Dialog $print -Type $typeCheck -Name 'Guitar') -and (Test-Shown -Dialog $print -Type $typeCheck -Name 'Clarinet')
    Add-Result -Step 'Print window: All tracks and All bars as it first opens; the parts are listed; "The selection" is on after a drag' -Passed ($printDefaults -and (Get-Control -Dialog $print -Type $typeRadio -Name 'The selection').Current.IsEnabled)
    Enter-PartTick -Dialog $print -Ticked @('All tracks')
    Enter-BarRange -Dialog $print -First '9' -Last '3'
    Invoke-Element -Element (Get-Control -Dialog $print -Type $typeButton -Name 'Next')
    Start-Sleep -Milliseconds 3000
    $after = Get-ToolDialog
    $afterName = if ($after) { $after.Current.Name } else { '' }
    $badNotice = @(Get-WindowText | Where-Object { $_ -like '*Choose bars*' }) -join ' '
    Save-Look -Name 'print-bad-bars'
    Add-Result -Step 'Print, bars 9 to 3: no print dialog, the notice names the bars that fit' -Passed ($afterName -ne 'Print' -and $afterName -eq '' -and $badNotice -like "*1 to $barCount*") -Detail "window '$afterName'; notice '$badNotice'"
    if ($after) { Close-ToolDialog -Dialog $after }
    Close-Notice

    # A good choice: Guitar only, bars 2 to 6, then the Windows print dialog (cancelled).
    Invoke-FileLine -Line 'Print'
    $print = Wait-ToolDialog
    $stayed = (Get-CheckState $print 'All tracks') -and (Get-RadioState $print 'Bar range')
    Add-Result -Step 'Print window opened again: the last choice (All tracks, bars) is ticked, though that print failed' -Passed $stayed
    Enter-PartTick -Dialog $print -Ticked @('Guitar')
    Enter-BarRange -Dialog $print -First '2' -Last '6'
    Invoke-Element -Element (Get-Control -Dialog $print -Type $typeButton -Name 'Next')
    $nativeDialog = $null
    $deadline = (Get-Date).AddSeconds(25)
    do {
        Start-Sleep -Milliseconds 500
        $nativeDialog = @([NativeDialog]::Of([uint32]$script:AppProcess.Id)) | Select-Object -First 1
    } while (-not $nativeDialog -and (Get-Date) -lt $deadline)
    if ($nativeDialog) {
        $dialogWindow = $script:Automation::FromHandle([IntPtr]$nativeDialog.Handle)
        $dialogName = $dialogWindow.Current.Name
        Write-Output "Windows print dialog: class $($nativeDialog.ClassName), title '$($nativeDialog.Title)', name '$dialogName': $((Get-DialogElementName -Dialog $dialogWindow | Select-Object -First 80) -join ', ')"
        $script:PictureNumber++
        $picture = Get-WindowImage ([IntPtr]$nativeDialog.Handle)
        if ($picture) { $picture.Save((Join-Path $frames ('{0}-{1:00}-windows-print-dialog.png' -f $theme, $script:PictureNumber)), [System.Drawing.Imaging.ImageFormat]::Png); $picture.Dispose() }
        # Cancel only: no job is ever sent to a printer.
        try { Invoke-Element -Element (Get-Control -Dialog $dialogWindow -Type $typeButton -Name 'Cancel') } catch { [EditorInput]::Key([IntPtr]$nativeDialog.Handle, 0x1B, 500) }
        $deadline = (Get-Date).AddSeconds(10)
        while (@([NativeDialog]::Of([uint32]$script:AppProcess.Id)).Count -gt 0 -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
        Start-Sleep -Milliseconds 800
        $sent = Get-Notice
        Add-Result -Step 'Print, Guitar and bars 2 to 6: Next opens the Windows print dialog; Cancel sends nothing' -Passed ($sent -eq '' -and @([NativeDialog]::Of([uint32]$script:AppProcess.Id)).Count -eq 0) -Detail "dialog '$($nativeDialog.Title)' cancelled; notice '$sent'"
    } else {
        Add-Result -Step 'Print, Guitar and bars 2 to 6: Next opens the Windows print dialog' -Passed $false -Detail "no window of the app opened after 25 s; windows: $(@([NativeDialog]::All([uint32]$script:AppProcess.Id)) -join '; ')"
    }
    Invoke-FileLine -Line 'Print'
    $print = Wait-ToolDialog
    $remembered = (Get-CheckState $print 'Guitar') -and -not (Get-CheckState $print 'All tracks') -and (Get-RadioState $print 'Bar range')
    Save-Look -Name 'print-remembered'
    Add-Result -Step 'Print window opened again: Guitar and Bar range are ticked as chosen last' -Passed $remembered
    Close-ToolDialog -Dialog $print
    Save-Look -Name 'end'
}

# ---- session 2: the Demo edition ------------------------------------------------------------------------------------------------------------------------------------
if ($DemoExePath) {
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $DemoExePath -SongsRoot $root -Width 1920 -Height 1080 -SettingsTemplate $quietTemplate -Scene {
        trap { Write-Output "ERROR: $($_.Exception.Message)`n$($_.ScriptStackTrace)"; throw }
        Open-TextSong
        try {
            $lines = Open-MenuBarMenu -Name 'File'
            if (-not $lines) { throw 'The File menu did not open.' }
            $exportLine = Find-Line -Lines $lines -Name 'Export'
            $printLine = Find-Line -Lines $lines -Name 'Print'
            Save-Look -Name 'demo-file-menu'
            Add-Result -Step 'Demo: File > Export... and File > Print... are off' -Passed ($null -ne $exportLine -and -not $exportLine.Current.IsEnabled -and $null -ne $printLine -and -not $printLine.Current.IsEnabled) -Detail "Export $(if ($exportLine) { "on=$($exportLine.Current.IsEnabled)" } else { 'missing' }), Print $(if ($printLine) { "on=$($printLine.Current.IsEnabled)" } else { 'missing' })"
            Close-OpenMenu
        } catch {
            Add-Result -Step 'Demo: File > Export... and File > Print... are off' -Passed $false -Detail $_.Exception.Message
            Close-OpenMenu
        }
        Add-Result -Step 'Demo: no window opened by the off lines' -Passed ($null -eq (Get-ToolDialog))
    }
}

$failed = @($script:Results | Where-Object { -not $_.Passed })
Write-Output "SUMMARY ${theme}: $($script:Results.Count - $failed.Count) PASS, $($failed.Count) FAIL"
if ($failed.Count -gt 0) { exit 1 }
Write-Output 'all checks passed'

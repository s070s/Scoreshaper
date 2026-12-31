#Requires -Version 7
# The rest of the 2.6.0 release walk on the hidden desktop (SS-REL-260-WALK-EXTRA-SCRIPT), in the style of capture-audit-walk.ps1 (one PASS, FAIL or SKIP line per step, a picture
# in <media>/frames/extra-walk, the text found; the run ends with a summary and a non-zero exit when a step failed):
#   Devices  the MIDI keyboard list on the All settings > MIDI input page loads (the list or its sentence; no keyboard is switched on, no take is played)
#   Synth    Windows' GS Wavetable synth is opened through winmm and its answer (or refusal text) is reported; no fix in 2.6.0
#   Saves    one song each as .gp, .mid and .musicxml: a bar is inserted, Save, a second start reopens it (the Full only)
#   Audio    the Audio area with the add-on missing (the install text), then with an add-on unzipped beside the app: a whole check (find the notes, check the notes);
#            -Addon200Zip is the 2.0.0 add-on a buyer already has, -AddonZip the add-on built for 2.6.0 (skipped when not given)
#   Guide    F1 opens the guide and the guide shows the version; pressing F1 starts the PC's default browser, so it runs only with -AllowBrowser (the version in the window title is read always)
#   Startup  one cold start with SCORESHAPER_PERF=1: the app's own "first window shown" time against the 1.5 s budget (1.15 s was measured before)
#   Logs     no new file in %LocalAppData%\ScoreShaper\logs apart from the app's own last-start.txt and perf.log
# Only UI Automation and posted messages (the file box of Save as and Choose a sound file by window messages sent to its own controls). Run through run-on-desktop.ps1:
#   pwsh -NoProfile -File run-on-desktop.ps1 -Script capture-extra-walk.ps1 "-ScriptArguments:-ExePath '<exe>' -Addon200Zip '<zip>' [-AddonZip '<zip>'] [-Only Devices,Synth,...]"
[CmdletBinding()]
param(
    [string]$Media = (Join-Path $env:TEMP 'claude/ss-media'),
    [string]$Pipeline = $PSScriptRoot,
    [Parameter(Mandatory)][string]$ExePath,
    [ValidateSet('Devices', 'Synth', 'Saves', 'Audio', 'Guide', 'Startup')][string[]]$Only = @('Devices', 'Synth', 'Saves', 'Audio', 'Guide', 'Startup'),
    [string]$Addon200Zip = '',
    [string]$AddonZip = '',
    [string]$SoundFile = (Join-Path $env:TEMP 'claude/ss-audio-set/mono-clean/mix.wav'),
    [string]$ExpectedVersion = '2.6.0',
    [int]$StartupBudgetMilliseconds = 1500,
    [switch]$AllowBrowser,
    # The app's build folder with its Core library (the .mid file of the Saves step is written by it).
    [string]$CoreDll = (Join-Path $PSScriptRoot '../../../Dev/ScoreShaper/ScoreShaper/src/GuitarProWizard.App/bin/Release/net10.0-windows/win-x64/GuitarProWizard.Core.dll')
)
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
. (Join-Path $Pipeline 'session.ps1')
. (Join-Path $Pipeline 'capture-lib.ps1')
. (Join-Path $Pipeline 'editor-lib.ps1')
. (Join-Path $Pipeline 'perf-log-lib.ps1')
. (Join-Path $Pipeline 'walk-lib.ps1')

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class DialogControl
{
    delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, string text);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    /// <summary>The first child window (any depth) of a class whose text, without the access-key mark, equals the given text ('' = any).</summary>
    public static IntPtr FindChild(IntPtr parent, string className, string text)
    {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(parent, (window, data) => {
            var name = new StringBuilder(256); GetClassName(window, name, name.Capacity);
            var title = new StringBuilder(256); GetWindowText(window, title, title.Capacity);
            if (found == IntPtr.Zero && name.ToString() == className && (text == "" || title.ToString().Replace("&", "") == text)) found = window;
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static void SetText(IntPtr window, string text) { SendMessage(window, 0x000C, IntPtr.Zero, text); }
    public static void Click(IntPtr button) { PostMessage(button, 0x00F5, IntPtr.Zero, IntPtr.Zero); }
}

public static class WinmmProbe
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MidiOutCaps
    {
        public ushort ManufacturerId; public ushort ProductId; public uint DriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public ushort Technology; public ushort Voices; public ushort Notes; public ushort ChannelMask; public uint Support;
    }
    [DllImport("winmm.dll")] static extern uint midiOutGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern uint midiOutGetDevCaps(UIntPtr device, ref MidiOutCaps caps, uint size);
    [DllImport("winmm.dll")] static extern uint midiOutOpen(out IntPtr handle, uint device, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] static extern uint midiOutClose(IntPtr handle);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern uint midiOutGetErrorText(uint error, StringBuilder text, uint size);

    public static string[] DeviceNames()
    {
        uint count = midiOutGetNumDevs();
        var names = new string[count];
        for (uint device = 0; device < count; device++)
        {
            var caps = new MidiOutCaps();
            midiOutGetDevCaps((UIntPtr)device, ref caps, (uint)Marshal.SizeOf(typeof(MidiOutCaps)));
            names[device] = caps.Name;
        }
        return names;
    }

    /// <summary>Opens the device and closes it at once; returns the winmm code (0 = opened) and its text.</summary>
    public static string Open(uint device, out uint code)
    {
        IntPtr handle;
        code = midiOutOpen(out handle, device, IntPtr.Zero, IntPtr.Zero, 0);
        if (code == 0) { midiOutClose(handle); return "opened and closed again"; }
        var text = new StringBuilder(256);
        midiOutGetErrorText(code, text, (uint)text.Capacity);
        return text.ToString();
    }
}
'@

$frames = Join-Path $Media 'frames/extra-walk'
Remove-Item -LiteralPath $frames -Recurse -Force -ErrorAction Ignore
$hasCore = Add-CoreLibrary -CoreDll $CoreDll
$logsAtStart = @(Get-ProblemLogName)
$perfFileExisted = Test-Path -LiteralPath (Get-PerfLogPath)
$buttonType = [System.Windows.Automation.ControlType]::Button
# The app writes its timing lines only with this switch; the Startup step reads them. The app inherits the variable from this process.
$env:SCORESHAPER_PERF = '1'

function Invoke-ExtraSession {
    # One app start on a songs folder of its own with its own settings; -Editor opens the Editor on a song first.
    param([Parameter(Mandatory)][scriptblock]$Steps, [Parameter(Mandatory)][string]$Root, [string]$Exe = $ExePath, [string]$Template = '', [string]$Song = '', [switch]$EndsAtMenu)
    if (-not $Template) { $Template = Write-WalkTemplate -Media $Media -Name 'extra' }
    Invoke-CaptureSession -Media $Media -FrameFolder $frames -ExePath $Exe -SongsRoot $Root -Width 1920 -Height 1080 -SettingsTemplate $Template -Scene {
        if ($Song) { Open-WalkSong -File $Song }
        try { & $Steps } finally { if ($EndsAtMenu) { Stop-WalkApp } }
    }
}

# ----- Devices -----

function Test-MidiDeviceList {
    $root = New-WalkSongsRoot -Media $Media -Name 'extra-songs-devices'
    Invoke-ExtraSession -Root $root -Steps {
        Invoke-WalkStep 'MIDI device list: All settings > MIDI input loads the list (keyboards or the sentence that none is connected)' -Frame 'devices-midi-input' -Action {
            Open-SettingsPage -Page 'MIDI input' | Out-Null
            Start-Sleep -Milliseconds 1500
            $page = Find-Element -Name 'MIDI input settings'
            $all = @($page.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name })
            $keyboardsTop = ($all | Where-Object { $_.Current.Name -eq 'Keyboards' } | Select-Object -First 1).Current.BoundingRectangle.Top
            $recordingTop = ($all | Where-Object { $_.Current.Name -eq 'Recording' } | Select-Object -First 1).Current.BoundingRectangle.Top
            # What the Keyboards group holds below its heading and its first sentence: a row for each keyboard (its switch is named after it), or the sentence that none is connected.
            $group = @($all | Where-Object { $_.Current.BoundingRectangle.Top -gt $keyboardsTop -and $_.Current.BoundingRectangle.Top -lt $recordingTop } | ForEach-Object { $_.Current.Name })
            $intro = 'Every connected MIDI keyboard can play in the piano roll. A keyboard plugged in later is listed here; switch it on to use it.'
            $found = @($group | Where-Object { $_ -ne $intro })
            @{ Passed = ($null -ne $keyboardsTop -and $null -ne $recordingTop -and $found.Count -gt 0 -and (Test-AppAlive)); Seen = "texts under the Keyboards heading: $(Join-Name $found 8)" }
        }
    }
}

# ----- Synth -----

function Test-GsWavetable {
    Invoke-WalkStep 'GS Wavetable synth: open it through winmm and report the answer (no fix in 2.6.0)' -Action {
        $names = @([WinmmProbe]::DeviceNames())
        $index = [array]::FindIndex($names, [Predicate[string]] { param($name) $name -like '*GS Wavetable*' })
        if ($index -lt 0) { return @{ Passed = $true; Seen = "no GS Wavetable synth among the $($names.Count) MIDI outputs ($(Join-Name $names 6)); the app then uses the mapper" } }
        $code = [uint32]0
        $text = [WinmmProbe]::Open([uint32]$index, [ref]$code)
        $verdict = if ($code -eq 0) { 'it opens' } else { "REFUSED, the text Windows gives: '$text' (a known state, no fix in 2.6.0)" }
        @{ Passed = $true; Seen = "output $index '$($names[$index])': winmm code $code, $verdict; all outputs: $(Join-Name $names 6)" }
    }
}

# ----- Saves -----

function Write-SaveSong {
    # The one song of a type: .gp is a copy of a demo song, .mid is written from it by the app's own writer, .musicxml is a two-bar part written here.
    param([ValidateSet('gp', 'mid', 'musicxml')][string]$Type, [string]$Root)
    $folder = Join-Path $Root 'Guitar Tabs'
    $demo = Join-Path $Media 'songs/Guitar Tabs/Test Track 01.gp'
    if ($Type -eq 'gp') { Copy-Item -LiteralPath $demo -Destination (Join-Path $folder 'Save-gp.gp') }
    if ($Type -eq 'mid') {
        $score = [GuitarProWizard.Core.Loading.ScoreReader]::LoadFile($demo)
        [System.IO.File]::WriteAllBytes((Join-Path $folder 'Save-mid.mid'), [GuitarProWizard.Core.Export.MidiWriter]::ToBytes($score))
    }
    if ($Type -eq 'musicxml') {
        $note = '<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note>'
        $attributes = '<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>'
        $xml = "<?xml version=`"1.0`" encoding=`"UTF-8`"?><score-partwise version=`"3.1`"><part-list><score-part id=`"P1`"><part-name>Guitar</part-name></score-part></part-list>" +
            "<part id=`"P1`"><measure number=`"1`">$attributes$($note * 4)</measure><measure number=`"2`">$($note * 4)</measure></part></score-partwise>"
        [System.IO.File]::WriteAllText((Join-Path $folder 'Save-musicxml.musicxml'), $xml, [System.Text.UTF8Encoding]::new($false))
    }
}

function Get-BarTotal {
    # "Bar 1 of 80" in the status line: 80.
    $match = [regex]::Match((Get-StatusLine), 'Bar \d+ of (\d+)')
    if (-not $match.Success) { throw "No bar count in the status line: $(Get-StatusLine)" }
    return [int]$match.Groups[1].Value
}

function Invoke-BarMenuLine {
    # Bar > a line, chosen through UI Automation (the menu stays up afterwards; the Save button still answers).
    param([string]$Line)
    $menu = Open-MenuBarMenu -Name 'Bar'
    if (-not $menu) { throw 'The Bar menu did not open.' }
    $target = $menu.Lines | Where-Object { $_.Current.Name -like "$Line*" } | Select-Object -First 1
    if (-not $target) { throw "No line '$Line' in the Bar menu." }
    $deadline = (Get-Date).AddSeconds(4)
    while (-not $target.Current.IsEnabled -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 1000
}

function Save-ThroughFileBox {
    # The Windows file box of Save as: the file name is set and Save clicked by window messages sent to the box's own controls.
    param([string]$Path)
    $dialog = $null
    $deadline = (Get-Date).AddSeconds(20)
    while (-not $dialog -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 400
        $dialog = $script:MainWindow.FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) |
            Where-Object { $_.Current.Name -like 'Save*' -and $_.Current.NativeWindowHandle -ne 0 } | Select-Object -First 1
    }
    if (-not $dialog) { throw 'The Save as file box did not open.' }
    $handle = [IntPtr]$dialog.Current.NativeWindowHandle
    $nameBox = [DialogControl]::FindChild($handle, 'Edit', '')
    $saveButton = [DialogControl]::FindChild($handle, 'Button', 'Save')
    if ($nameBox -eq [IntPtr]::Zero -or $saveButton -eq [IntPtr]::Zero) { throw 'The file box has no name box or Save button window.' }
    Save-Frame -Name 'saves-musicxml-file-box' -SettleMilliseconds 300 | Out-Null
    [DialogControl]::SetText($nameBox, $Path)
    [DialogControl]::Click($saveButton)
    Start-Sleep -Milliseconds 3000
}

function Test-SaveAndReopen {
    param([ValidateSet('gp', 'mid', 'musicxml')][string]$Type)
    $root = New-WalkSongsRoot -Media $Media -Name "extra-songs-save-$Type" -Songs @()
    Write-SaveSong -Type $Type -Root $root
    $file = (Get-ChildItem -LiteralPath (Join-Path $root 'Guitar Tabs') -File | Select-Object -First 1).Name
    # A .musicxml song is saved under a new .gp name by the file box (the Editor saves Guitar Pro and MIDI only); the others over themselves.
    $savedName = if ($Type -eq 'musicxml') { 'Saved-from-musicxml.gp' } else { $file }
    $savedPath = Join-Path $root "Guitar Tabs/$savedName"
    $script:BarsBefore = 0
    Invoke-ExtraSession -Root $root -Song $file -Steps {
        Invoke-WalkStep "Save .${Type}: open it, insert a bar, Save" -Frame "saves-$Type-saved" -Action {
            $script:BarsBefore = Get-BarTotal
            Invoke-BarMenuLine -Line 'Insert bar before'
            $inserted = Get-BarTotal
            $stamp = if (Test-Path -LiteralPath $savedPath) { (Get-Item -LiteralPath $savedPath).LastWriteTimeUtc } else { [datetime]::MinValue }
            Invoke-Element -Element (Find-ByType -Name 'Save' -Type $buttonType)
            Start-Sleep -Milliseconds 1500
            if ($Type -eq 'musicxml') { Save-ThroughFileBox -Path $savedPath } else { Approve-Dialog -Answer 'Save over it' | Write-Output; Start-Sleep -Milliseconds 3000 }
            $written = (Test-Path -LiteralPath $savedPath) -and ((Get-Item -LiteralPath $savedPath).LastWriteTimeUtc -gt $stamp)
            @{ Passed = ($inserted -eq $script:BarsBefore + 1 -and $written); Seen = "bars $script:BarsBefore -> $inserted; file written: $written ($savedName)" }
        }
    }
    Invoke-ExtraSession -Root $root -Song $savedName -Steps {
        Invoke-WalkStep "Save .${Type}: a second start reopens it with the inserted bar" -Frame "saves-$Type-reopened" -Action {
            $total = Get-BarTotal
            @{ Passed = ($total -eq $script:BarsBefore + 1); Seen = "reopened ${savedName}: $total bars (was $script:BarsBefore before the insert)" }
        }
    }
}

# ----- Audio -----

function Select-AudioFile {
    # The Windows file box of Choose a sound file, filled by window messages sent to its own controls.
    param([string]$File)
    $choose = Find-Element -Name 'Choose a sound file'
    $choose.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $dialog = $null
    $deadline = (Get-Date).AddSeconds(20)
    while (-not $dialog -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 400
        $dialog = $script:MainWindow.FindAll($script:Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -eq 'Choose a sound file' } | Select-Object -First 1
    }
    if (-not $dialog) { throw 'The sound file box did not open.' }
    $handle = [IntPtr]$dialog.Current.NativeWindowHandle
    $nameBox = [DialogControl]::FindChild($handle, 'Edit', '')
    $openButton = [DialogControl]::FindChild($handle, 'Button', 'Open')
    if ($nameBox -eq [IntPtr]::Zero -or $openButton -eq [IntPtr]::Zero) { throw 'The sound file box has no name box or Open button window.' }
    [DialogControl]::SetText($nameBox, $File)
    [DialogControl]::Click($openButton)
    Start-Sleep -Milliseconds 2500
}

function Test-AudioMissing {
    $root = New-WalkSongsRoot -Media $Media -Name 'extra-songs-audio-missing'
    Invoke-ExtraSession -Root $root -Steps {
        Invoke-WalkStep 'Audio: with the add-on missing the area shows the install text' -Frame 'audio-missing' -Action {
            Select-Area -Area 'Audio'
            $texts = @(Get-ElementName)
            $buttons = @(Get-ElementName -Type $buttonType)
            $title = $texts -contains 'Audio input needs the free Audio Add-on'
            $install = @($texts | Where-Object { $_ -like '*Unzip it into the ScoreShaper folder*' }).Count -gt 0
            $again = $buttons -contains 'Check again'
            @{ Passed = ($title -and $install -and $again); Seen = "title shown: $title; install text shown: $install; Check again button: $again" }
        }
    }
}

function Test-AudioAddon {
    # A copy of the app with the add-on unzipped beside it (the build folder stays as it was); the Audio area shows its stages and one whole check runs.
    param([string]$Zip, [string]$Label, [string]$Key)
    if (-not $Zip) {
        Skip-WalkStep -Label $Label -Reason 'no add-on zip given (-AddonZip); the add-on built for 2.6.0 comes with SS-REL-260-ADDON'
        return
    }
    $copy = Join-Path $Media "app-extra-$Key"
    $unzipped = Join-Path $Media "addon-extra-$Key"
    Remove-Item -LiteralPath $copy, $unzipped -Recurse -Force -ErrorAction Ignore
    New-Item -ItemType Directory -Force -Path $copy | Out-Null
    Copy-Item -LiteralPath $ExePath -Destination $copy
    Expand-Archive -LiteralPath $Zip -DestinationPath $unzipped
    Copy-Item -LiteralPath (Join-Path $unzipped 'Audio Add-on') -Destination $copy -Recurse
    $root = New-WalkSongsRoot -Media $Media -Name "extra-songs-audio-$Key"
    Invoke-ExtraSession -Root $root -Exe (Join-Path $copy (Split-Path $ExePath -Leaf)) -Steps {
        Invoke-WalkStep "$Label`: the Audio area accepts the add-on and shows its four stages" -Frame "audio-$Key-stages" -Action {
            Select-Area -Area 'Audio'
            $texts = @(Get-ElementName)
            $stages = @('Sound file', 'What is in it', 'Find the notes', 'Check the notes')
            $missing = @($stages | Where-Object { $texts -notcontains $_ })
            $refused = @($texts | Where-Object { $_ -match 'cannot be used|too old|newer ScoreShaper|Download the add-on again' })
            @{ Passed = ($missing.Count -eq 0 -and $refused.Count -eq 0); Seen = "stages missing: $($missing -join ', '); refusal text: $($refused -join ' | ')" }
        }
        Invoke-WalkStep "$Label`: a whole check runs (sound file, find the notes, check the notes)" -Frame "audio-$Key-check" -Action {
            if (-not (Test-Path -LiteralPath $SoundFile)) { return @{ Passed = $false; Seen = "no sound file at $SoundFile" } }
            Select-AudioFile -File $SoundFile
            $both = New-Object System.Windows.Automation.AndCondition (
                (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, 'Find the notes')),
                (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, $buttonType)))
            Invoke-Element -Element $script:MainWindow.FindFirst($script:Scope::Descendants, $both)
            $ready = Find-Element -Name 'mix is ready to check' -TimeoutSeconds 300
            Invoke-Element -Element (Find-ByType -Name 'Check the notes' -Type $buttonType)
            Start-Sleep -Milliseconds 4000
            $next = Find-Element -Name 'Next unsure note' -TimeoutSeconds 30
            @{ Passed = ([bool]$ready -and [bool]$next); Seen = "result page: '$($ready.Current.Name)'; the Editor check bar shows '$($next.Current.Name)'" }
        }
    }
}

# ----- Guide -----

function Test-GuideVersion {
    Invoke-ExtraSession -Root (New-WalkSongsRoot -Media $Media -Name 'extra-songs-guide') -Steps {
        Invoke-WalkStep "Version: the window title shows $ExpectedVersion" -Frame 'guide-title' -Action {
            $title = $script:MainWindow.Current.Name
            @{ Passed = ($title -like "*$ExpectedVersion*"); Seen = "window title '$title'" }
        }
        if (-not $AllowBrowser) {
            Skip-WalkStep -Label "Help > guide (F1) opens and shows $ExpectedVersion" -Reason 'F1 starts the default browser (and so touches its profile) from the hidden desktop; run again with -AllowBrowser when that is agreed'
            return
        }
        Invoke-WalkStep "Help > guide (F1) opens and shows $ExpectedVersion" -Action {
            $browserName = switch -Wildcard ((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\http\UserChoice' -ErrorAction Ignore).ProgId) {
                'Brave*' { 'brave' } 'Chrome*' { 'chrome' } 'MSEdge*' { 'msedge' } 'Firefox*' { 'firefox' } default { '' }
            }
            if (-not $browserName) { return @{ Passed = $false; Seen = 'the default browser is not one this step knows' } }
            # A browser that already runs would take the page to the owner's own desktop: then F1 is not pressed.
            $before = @(Get-Process -Name $browserName -ErrorAction Ignore | ForEach-Object Id)
            if ($before.Count -gt 0) { return @{ Passed = $false; Seen = "$browserName is already running on this PC; F1 not pressed" } }
            $guide = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/help/ScoreShaper-Guide.html'
            $started = Get-Date
            [EditorInput]::Key($script:MainHandle, 0x70, 3000)
            # The browser this press started is stopped by its ids.
            Get-Process -Name $browserName -ErrorAction Ignore | Where-Object { $before -notcontains $_.Id } | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction Ignore }
            $written = (Test-Path -LiteralPath $guide) -and ((Get-Item -LiteralPath $guide).LastWriteTime -ge $started)
            $shows = $written -and (Select-String -LiteralPath $guide -Pattern ([regex]::Escape($ExpectedVersion)) -Quiet)
            @{ Passed = ($written -and $shows); Seen = "guide file written by F1: $written; it holds $ExpectedVersion`: $shows" }
        }
    }
}

# ----- Startup -----

function Test-StartupTime {
    $root = New-WalkSongsRoot -Media $Media -Name 'extra-songs-startup'
    $before = @(Read-PerfLog -Path (Get-PerfLogPath)).Count
    # The Scene is empty: the start itself (Open-CaptureApp, which waits for the first window) is what the timing line records.
    Invoke-ExtraSession -Root $root -Steps { Start-Sleep -Milliseconds 1500 }
    Invoke-WalkStep "Start-up: first window shown within the $StartupBudgetMilliseconds ms budget (1.15 s measured before)" -Action {
        $marks = @(Read-PerfLog -Path (Get-PerfLogPath) | Select-Object -Skip $before | Where-Object { $_.Kind -eq 'startup' })
        $window = $marks | Where-Object { $_.What -eq 'first window shown' } | Select-Object -First 1
        if (-not $window) { return @{ Passed = $false; Seen = "no 'first window shown' mark among $($marks.Count) startup lines" } }
        $difference = [math]::Round($window.Milliseconds - 1150, 1)
        @{ Passed = ($window.Milliseconds -le $StartupBudgetMilliseconds); Seen = "first window shown after $($window.Milliseconds) ms ($(if ($difference -ge 0) { "+$difference" } else { $difference }) ms against 1150 ms); marks: $(($marks | ForEach-Object { "$($_.What) $($_.Milliseconds)" }) -join '; ')" }
    }
}

try {
    if ('Devices' -in $Only) { Test-MidiDeviceList }
    if ('Synth' -in $Only) { Test-GsWavetable }
    if ('Saves' -in $Only) {
        Test-SaveAndReopen -Type 'gp'
        if ($hasCore) { Test-SaveAndReopen -Type 'mid' } else { Skip-WalkStep -Label 'Save .mid and reopen' -Reason "no Core library at $CoreDll to write the .mid song" }
        Test-SaveAndReopen -Type 'musicxml'
    }
    if ('Audio' -in $Only) {
        Test-AudioMissing
        Test-AudioAddon -Zip $AddonZip -Label 'Audio add-on installed (built for 2.6.0)' -Key 'new'
        Test-AudioAddon -Zip $Addon200Zip -Label 'Audio add-on 2.0.0 (the one a buyer has)' -Key '200'
    }
    if ('Guide' -in $Only) { Test-GuideVersion }
    if ('Startup' -in $Only) { Test-StartupTime }
    Invoke-WalkStep 'Logs: no new file in the app log folder (problem logs) during the walk' -Action {
        $new = @(Get-NewProblemLog -Before $logsAtStart)
        @{ Passed = ($new.Count -eq 0); Seen = "new files: $($new -join ', ')" }
    }
} finally {
    # The timing log is this walk's own file when it was not there before.
    if (-not $perfFileExisted -and (Test-Path -LiteralPath (Get-PerfLogPath))) { Remove-Item -LiteralPath (Get-PerfLogPath) -Force }
}
Write-WalkSummary

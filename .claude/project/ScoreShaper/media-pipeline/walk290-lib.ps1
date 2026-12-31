#Requires -Version 7
# Helpers shared by the 2.9.0 release walks (capture-290-keys.ps1, -tools, -practice, -files): one RESULT line per check (PASS, FAIL or NOT TESTABLE, the walk goes
# on after a FAIL and ends with exit 1 when any failed), keys posted with Ctrl, Shift or Alt held (the key state is set on the app's input queue for the moment of the
# key: AttachThreadInput + SetKeyboardState, never SendInput; the hidden desktop of run-on-desktop.ps1 only), the Editor's menus by their label (the path is read from
# the app's own menu list in GuitarProWizard.Core.dll), dialogs, the status line, the spoken cursor and pictures. Dot-source after session.ps1, capture-lib.ps1 and
# editor-lib.ps1, then call Initialize-Walk290.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class WalkKeys
{
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint fromThread, uint toThread, bool attach);
    [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    const int Shift = 0x10, Control = 0x11, Menu = 0x12, LeftShift = 0xA0, LeftControl = 0xA2, LeftMenu = 0xA4, Down = 0x80;

    /// <summary>Posts one key press and release to the window with the modifiers held in the key state of its input queue. With Alt the press is a system key (WM_SYSKEYDOWN), as Windows sends it.</summary>
    public static void Press(IntPtr window, int virtualKey, bool control, bool shift, bool alt, int waitMilliseconds)
    {
        uint processId;
        uint windowThread = GetWindowThreadProcessId(window, out processId);
        uint thisThread = GetCurrentThreadId();
        bool attached = (control || shift || alt) && AttachThreadInput(thisThread, windowThread, true);
        if ((control || shift || alt) && !attached) throw new InvalidOperationException("AttachThreadInput failed");
        var before = new byte[256];
        try
        {
            if (attached)
            {
                GetKeyboardState(before);
                var held = (byte[])before.Clone();
                if (control) { held[Control] = Down; held[LeftControl] = Down; }
                if (shift) { held[Shift] = Down; held[LeftShift] = Down; }
                if (alt) { held[Menu] = Down; held[LeftMenu] = Down; }
                SetKeyboardState(held);
            }
            long scan = MapVirtualKey((uint)virtualKey, 0);
            long lParam = 1 | (scan << 16);
            uint down = 0x0100, up = 0x0101;
            if (alt && !control) { down = 0x0104; up = 0x0105; lParam |= 1L << 29; }
            // The app must be idle before the key and must have handled it before the modifiers are let go: a busy app (drawing after an edit)
            // would read the key state only after it was put back, and see the key without its Ctrl.
            var app = System.Diagnostics.Process.GetProcessById((int)processId);
            try { app.WaitForInputIdle(5000); } catch (InvalidOperationException) { }
            PostMessage(window, down, (IntPtr)virtualKey, (IntPtr)lParam);
            PostMessage(window, up, (IntPtr)virtualKey, (IntPtr)(lParam | (1L << 30) | (1L << 31)));
            System.Threading.Thread.Sleep(150);
            try { app.WaitForInputIdle(5000); } catch (InvalidOperationException) { }
            System.Threading.Thread.Sleep(250);
        }
        finally
        {
            if (attached)
            {
                SetKeyboardState(before);
                AttachThreadInput(thisThread, windowThread, false);
            }
        }
        System.Threading.Thread.Sleep(waitMilliseconds);
    }
}

public static class WalkWindow
{
    delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, string text);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr window);

    /// <summary>The first child window (any depth) of a class with the given control id; IntPtr.Zero when none.</summary>
    public static IntPtr FindChildById(IntPtr parent, string className, int id)
    {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(parent, (window, data) => {
            var name = new System.Text.StringBuilder(256); GetClassName(window, name, name.Capacity);
            if (found == IntPtr.Zero && name.ToString() == className && GetDlgCtrlID(window) == id) found = window;
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Every visible top-level window of a process, of any class (the Windows file box is no WPF window).</summary>
    public static System.Collections.Generic.List<IntPtr> ProcessWindows(uint processId)
    {
        var found = new System.Collections.Generic.List<IntPtr>();
        EnumWindows((window, data) => {
            uint owner; GetWindowThreadProcessId(window, out owner);
            if (owner == processId && IsWindowVisible(window)) found.Add(window);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>The first child window (any depth) of a class whose text, without the access-key mark, equals the given text ("" = any).</summary>
    public static IntPtr FindChild(IntPtr parent, string className, string text)
    {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(parent, (window, data) => {
            var name = new System.Text.StringBuilder(256); GetClassName(window, name, name.Capacity);
            var title = new System.Text.StringBuilder(256); GetWindowText(window, title, title.Capacity);
            if (found == IntPtr.Zero && name.ToString() == className && (text == "" || title.ToString().Replace("&", "") == text)) found = window;
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static void SetText(IntPtr window, string text) { SendMessage(window, 0x000C, IntPtr.Zero, text); }
    public static void Click(IntPtr button) { PostMessage(button, 0x00F5, IntPtr.Zero, IntPtr.Zero); }
    public static void Close(IntPtr window) { PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero); }

    /// <summary>A right-click posted at a point of the window's client area (the window opens its context menu on the button's release).</summary>
    public static void RightClick(IntPtr window, int x, int y)
    {
        var point = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(window, 0x0200, IntPtr.Zero, point);
        PostMessage(window, 0x0204, (IntPtr)0x0002, point);
        PostMessage(window, 0x0205, IntPtr.Zero, point);
    }
}
'@

$script:Results = [System.Collections.Generic.List[object]]::new()
$script:WalkTag = 'walk'
$script:EditionTag = $null
$script:WalkFrames = $null
$script:LastPassed = $false
$script:MenuItemType = [System.Windows.Automation.ControlType]::MenuItem

# Virtual key codes the walks press.
$script:Vk = @{
    Back = 0x08; Tab = 0x09; Enter = 0x0D; Escape = 0x1B; Space = 0x20; PageUp = 0x21; PageDown = 0x22; End = 0x23; Home = 0x24
    Left = 0x25; Up = 0x26; Right = 0x27; Down = 0x28; Insert = 0x2D; Delete = 0x2E
    D0 = 0x30; D1 = 0x31; D2 = 0x32; D3 = 0x33; D4 = 0x34; D5 = 0x35; D6 = 0x36; D7 = 0x37; D8 = 0x38; D9 = 0x39
    A = 0x41; B = 0x42; C = 0x43; D = 0x44; E = 0x45; F = 0x46; G = 0x47; M = 0x4D; O = 0x4F; Q = 0x51; R = 0x52; T = 0x54; Y = 0x59; Z = 0x5A
    Add = 0x6B; Subtract = 0x6D; F4 = 0x73; F9 = 0x78; F11 = 0x7A; F12 = 0x7B
}

function Initialize-Walk290 {
    # The walk's name (the prefix of every picture), its picture folder and the app's Core library (the menu list) from the build folder of the exe.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Tag, [Parameter(Mandatory)][string]$Frames, [Parameter(Mandatory)][string]$ExePath)
    $script:WalkTag = $Tag
    $script:WalkFrames = $Frames
    New-Item -ItemType Directory -Force -Path $Frames | Out-Null
    Get-ChildItem -LiteralPath $Frames -Filter "$Tag-*" -ErrorAction Ignore | Remove-Item -Force
    $library = Split-Path -Parent $ExePath
    Add-Type -Path (Join-Path $library 'AlphaTab.dll')
    Add-Type -Path (Join-Path $library 'GuitarProWizard.Core.dll')
}

function Add-Result {
    # One check: PASS, FAIL or NOT TESTABLE (-NotTestable: UI Automation cannot reach it on the hidden desktop; it never counts as passed or failed).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Step, [bool]$Passed, [string]$Detail = '', [switch]$NotTestable)
    $result = if ($NotTestable) { 'NOT TESTABLE' } elseif ($Passed) { 'PASS' } else { 'FAIL' }
    if ($script:EditionTag) { $Step = "[$($script:EditionTag)] $Step" }
    $script:Results.Add([pscustomobject]@{ Step = $Step; Result = $result; Detail = $Detail })
    $script:LastPassed = $Passed
    Write-Output ('RESULT {0}: {1}{2}' -f $Step, $result, $(if ($Detail) { " ($Detail)" } else { '' }))
    if ($result -eq 'FAIL') { Save-WalkFrame -Name ('fail-' + ($Step -replace '[^A-Za-z0-9]+', '-').Trim('-')) | Out-Null }
}

function Invoke-Check {
    # Runs one check; an error in it is a FAIL with the error as detail. The block returns @{ Passed; Detail } (or $null when it called Add-Result itself).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Step, [Parameter(Mandatory)][scriptblock]$Check)
    try {
        $output = @(& $Check)
        # The check's own notes (strings) go to the log; its result is the last hashtable.
        $output | Where-Object { $_ -is [string] } | ForEach-Object { Write-Output "  note: $_" }
        $outcome = $output | Where-Object { $_ -is [hashtable] } | Select-Object -Last 1
        if ($outcome -and $outcome.ContainsKey('NotTestable')) { Add-Result -Step $Step -NotTestable -Detail ([string]$outcome.Detail) }
        elseif ($outcome) { Add-Result -Step $Step -Passed ([bool]$outcome.Passed) -Detail ([string]$outcome.Detail) }
    } catch {
        Add-Result -Step $Step -Passed $false -Detail "error: $($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))"
        Close-StrayDialog
    }
}

function Write-Walk290Summary {
    # The counts and every FAIL again; exit code 1 when any check failed.
    [CmdletBinding()]
    param()
    $failed = @($script:Results | Where-Object Result -EQ 'FAIL')
    $passed = @($script:Results | Where-Object Result -EQ 'PASS').Count
    $notTestable = @($script:Results | Where-Object Result -EQ 'NOT TESTABLE').Count
    Write-Output "SUMMARY $($script:WalkTag): $($script:Results.Count) checks, $passed PASS, $($failed.Count) FAIL, $notTestable NOT TESTABLE"
    foreach ($step in $failed) { Write-Output "  FAIL: $($step.Step) ($($step.Detail))" }
}

function Test-WalkFailed {
    # Whether any check failed (the script then ends with exit 1).
    return (@($script:Results | Where-Object Result -EQ 'FAIL').Count -gt 0)
}

function Send-Key {
    # A key to the main window (or -Window), with modifiers held as described above.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Key, [switch]$Ctrl, [switch]$Shift, [switch]$Alt, [IntPtr]$Window = [IntPtr]::Zero, [int]$Wait = 500)
    if ($env:SCORESHAPER_HIDDEN_DESKTOP -ne '1') { throw 'Keys are only sent on the hidden desktop.' }
    if (-not $script:Vk.ContainsKey($Key)) { throw "The key '$Key' is not in the walk's key table." }
    if ($Window -eq [IntPtr]::Zero) { $Window = $script:MainHandle }
    [WalkKeys]::Press($Window, $script:Vk[$Key], $Ctrl.IsPresent, $Shift.IsPresent, $Alt.IsPresent, $Wait)
}

function Get-WindowText {
    # The texts of the main window that are on show (the message line, the panels, the status line).
    [CmdletBinding()]
    param([System.Windows.Automation.AutomationElement]$Root = $script:MainWindow)
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    @($Root.FindAll($script:Scope::Descendants, $text) | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.Name } | ForEach-Object { $_.Current.Name })
}

function Get-StatusButton {
    # A pick button of the status line (Bar, Track, Typing goes to, Entry mode, Active voice): of the buttons with that name, the lowest on the window.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name)
    $both = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
    $button = @($script:MainWindow.FindAll($script:Scope::Descendants, $both) | Where-Object { -not $_.Current.BoundingRectangle.IsEmpty } | Sort-Object { $_.Current.BoundingRectangle.Top }) | Select-Object -Last 1
    if (-not $button) { throw "No status line button '$Name'." }
    return $button
}

function Get-StatusText {
    # The text elements of the status line: those on the row of its Active voice button (the Border of the line has no UI Automation name).
    $row = (Get-StatusButton -Name 'Active voice').Current.BoundingRectangle
    $text = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    @($script:MainWindow.FindAll($script:Scope::Descendants, $text) | Where-Object {
        $box = $_.Current.BoundingRectangle
        -not $box.IsEmpty -and [Math]::Abs(($box.Top + $box.Height / 2) - ($row.Top + $row.Height / 2)) -lt 14
    })
}

function Get-StatusLine {
    # The pieces of the status line (its buttons' texts and its captions; not the 1-pixel spoken cursor).
    [CmdletBinding()]
    param()
    @(Get-StatusText | Where-Object { $_.Current.Name -and $_.Current.BoundingRectangle.Width -gt 2 } | Sort-Object { $_.Current.BoundingRectangle.Left } | ForEach-Object { $_.Current.Name }) -join ' | '
}

function Get-UndoCount {
    if ((Get-StatusLine) -match '(\d+) undo steps?') { return [int]$Matches[1] }
    return 0
}

function Get-BarCount {
    # The number of bars, read from the spoken cursor at the song's end (Ctrl+End; from "End of song" one beat back). The bar heading of the Details panel
    # names itself "Bar number" in UI Automation, not its text, so it cannot be read. The cursor stays at the song's end and a selection goes.
    Send-Key -Key End -Ctrl -Wait 600
    for ($step = 0; $step -lt 3; $step++) {
        if ((Get-SpokenText) -match '^Bar (\d+), beat ') { return [int]$Matches[1] }
        Send-Key -Key Left -Wait 400
    }
    return -1
}

function Get-SpokenText {
    # The spoken cursor: the live region at the end of the status line whose name is its sentence ("Bar 1, beat 1, string 3, fret 5, quarter note, D").
    [CmdletBinding()]
    param()
    $spoken = @(Get-StatusText | Where-Object { $_.Current.Name -match '^(Bar \d+, beat |End of song)' }) | Select-Object -First 1
    if (-not $spoken) { return '' }
    return $spoken.Current.Name
}

function Get-SidePanelValue {
    # The value of a field of the Details panel by its label: the Track's Name, Length, Velocity... The panel is a Border (no UI Automation element), so the
    # field is looked up in the main window, in the panel's strip at the window's right edge. A text box gives its value, a drop-down list its choice and a
    # read-only text its tooltip (the help text, which holds the same text). The panel is switched on when it is off.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name, [int]$Index = 0)
    $named = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)
    for ($attempt = 0; $attempt -lt 2; $attempt++) {
        $right = $script:MainWindow.Current.BoundingRectangle.Right
        # A field's label is a text of the same name in the left column; the field is a box, a list or a text with a tooltip to its right.
        $fields = @($script:MainWindow.FindAll($script:Scope::Descendants, $named) | Where-Object {
                -not $_.Current.IsOffscreen -and $_.Current.BoundingRectangle.Left -gt $right - 330 -and
                ($_.Current.ControlType -in @([System.Windows.Automation.ControlType]::Edit, [System.Windows.Automation.ControlType]::ComboBox) -or $_.Current.HelpText) })
        if ($fields.Count -gt $Index) { break }
        $toggle = Find-Element -Name 'Side panel' -TimeoutSeconds 2
        if ("$($toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)" -eq 'On') { return '' }
        Switch-ElementToggle -Element $toggle -On $true
        Start-Sleep -Milliseconds 900
    }
    if ($fields.Count -le $Index) { return '' }
    $field = $fields[$Index]
    if ($field.Current.ControlType -eq [System.Windows.Automation.ControlType]::ComboBox) {
        # The list's tooltip is its chosen text (its items exist only while it is open).
        return $field.Current.HelpText
    }
    if ($field.GetSupportedPatterns().ProgrammaticName -contains 'ValuePatternIdentifiers.Pattern') {
        return $field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    }
    return $field.Current.HelpText
}

function Get-BarText {
    # "Bar 3 of 12" (the Details panel's bar heading).
    return (@(Get-WindowText | Where-Object { $_ -match '^Bar \d+ of \d+$' }) | Select-Object -First 1)
}

function Get-ActiveVoiceNumber {
    # The toolbar voice button that is on (1 to 4); 0 when none is.
    $button = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    foreach ($element in @($script:MainWindow.FindAll($script:Scope::Descendants, $button) | Where-Object { $_.Current.Name -match '^Voice [1-4]$' })) {
        try { if ("$($element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)" -eq 'On') { return [int]($element.Current.Name -replace '\D') } } catch { Write-Verbose 'no toggle' }
    }
    return 0
}

function Get-ListChoice {
    # The picked item of a list (Typing goes to, Selection mode) of the main window.
    param([Parameter(Mandatory)][string]$Name)
    $list = Find-ByName -Name $Name -Type List
    return @($list.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() | ForEach-Object { $_.Current.Name }) -join ','
}

function Find-ByName {
    # An element of the main window by exact name and control type name.
    param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][string]$Type, [int]$TimeoutSeconds = 5)
    return (Find-In -Root $script:MainWindow -Name $Name -Type $Type -TimeoutSeconds $TimeoutSeconds)
}

function Invoke-ContextLine {
    # A line of an open pop-up menu (a status pick list, a menu a key opened) chosen with a posted click on it, as the mouse would: an Invoke through UI
    # Automation leaves such a menu open on the hidden desktop.
    param([Parameter(Mandatory)][string]$Name)
    $deadline = (Get-Date).AddSeconds(5)
    $line = $null
    do {
        $line = Find-Line -Lines (Get-OpenMenuLine) -Name $Name
        if ($line) { break }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)
    if (-not $line) { throw "No line '$Name' in the open menu (lines: $((Get-OpenMenuLine | ForEach-Object { $_.Current.Name }) -join ', '))." }
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $holder = $line
    while ($holder.Current.NativeWindowHandle -eq 0) { $holder = $walker.GetParent($holder) }
    $handle = [IntPtr]$holder.Current.NativeWindowHandle
    $box = $line.Current.BoundingRectangle
    $point = [EditorInput]::ToClient($handle, [int]($box.Left + $box.Width / 2), [int]($box.Top + $box.Height / 2))
    [EditorInput]::Click($handle, $point.X, $point.Y)
    Start-Sleep -Milliseconds 900
}

function Get-MenuWindow {
    $found = @()
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -ne $script:MainHandle -and (Test-MenuWindow -Handle $handle)) { $found += $handle }
    }
    return $found
}

function Get-OpenMenuLine {
    $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, $script:MenuItemType)
    return @(foreach ($handle in Get-MenuWindow) { $script:Automation::FromHandle($handle).FindAll($script:Scope::Descendants, $menuItem) })
}

function Find-Line {
    # The line of that name; a line that opens a window ends in an ellipsis, so the name with one matches too.
    param([object[]]$Lines, [string]$Name)
    $bare = $Name.TrimEnd([char]0x2026)
    return @($Lines | Where-Object { $_.Current.Name -eq $bare -or $_.Current.Name -eq "$bare$([char]0x2026)" -or $_.Current.Name -eq "$bare..." }) | Select-Object -Last 1
}

function Open-MenuBarMenu {
    # Opens a menu of the bar (a click posted on its title) and returns the lines of its pop-up ($null when it did not open).
    param([string]$Name)
    $firstLine = @{ File = 'Open song'; Edit = 'Undo'; Note = 'Rest'; Bar = 'Select bar'; Voice = 'Voice 1'; Track = 'Previous track'; View = 'Zoom in'; Play = 'Play or pause'; Check = 'Next unsure note'; Tools = 'Find a tool' }[$Name]
    Open-MenuTitle -Name $Name
    $deadline = (Get-Date).AddSeconds(8)
    do {
        Start-Sleep -Milliseconds 300
        $menuItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, $script:MenuItemType)
        $handles = @(Get-MenuWindow | Where-Object { $first = $script:Automation::FromHandle($_).FindFirst($script:Scope::Descendants, $menuItem); $first -and $first.Current.Name -like "$firstLine*" })
    } while ($handles.Count -eq 0 -and (Get-Date) -lt $deadline -and -not $script:AppProcess.HasExited)
    if ($handles.Count -eq 0) { return $null }
    $window = $script:Automation::FromHandle(@($handles | Select-Object -Last 1)[0])
    return @($window.FindAll($script:Scope::Descendants, $menuItem))
}

function Find-MenuPath {
    # The menu and the submenu titles that lead to a line, read from the app's own menu list (EditorMenuBar.Menus): @{ Menu; Group = @(...) }.
    param([Parameter(Mandatory)][string]$Label, [string]$Menu = '')
    $bare = $Label.TrimEnd([char]0x2026)
    $search = {
        param($items, [string[]]$trail)
        foreach ($item in $items) {
            if ($item.IsGroup) {
                $found = & $search $item.Children ($trail + $item.Label)
                if ($found) { return $found }
            } elseif ($item.Label.TrimEnd([char]0x2026) -eq $bare) {
                return , $trail
            }
        }
        return $null
    }
    foreach ($menuBarMenu in [GuitarProWizard.Core.Editing.EditorMenuBar]::Menus) {
        if ($Menu -and $menuBarMenu.Title -ne $Menu) { continue }
        $trail = & $search $menuBarMenu.Items @()
        if ($null -ne $trail) { return @{ Menu = $menuBarMenu.Title; Group = @($trail) } }
    }
    throw "No menu line '$Label' in the app's menu list."
}

function Invoke-MenuPathOnce {
    param([string]$Menu, [string[]]$Group = @(), [string]$Line, [switch]$AllowOff)
    $lines = Open-MenuBarMenu -Name $Menu
    if (-not $lines) { throw "The $Menu menu did not open." }
    foreach ($name in $Group) {
        $groupLine = Find-Line -Lines $lines -Name $name
        if (-not $groupLine) { throw "No group '$name' in the $Menu menu (lines: $(($lines | ForEach-Object { $_.Current.Name }) -join ', '))." }
        $groupLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 900
        $lines = Get-OpenMenuLine
    }
    $target = Find-Line -Lines $lines -Name $Line
    if (-not $target) { throw "No line '$Line' in $Menu > $($Group -join ' > ') (lines: $(($lines | ForEach-Object { $_.Current.Name }) -join ', '))." }
    $deadline = (Get-Date).AddSeconds(3)
    while (-not $target.Current.IsEnabled -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    if (-not $target.Current.IsEnabled) {
        if ($AllowOff) { [EditorInput]::Key($script:MainHandle, 0x1B, 300); [EditorInput]::Key($script:MainHandle, 0x1B, 300); return $false }
        throw "The line '$Line' is off (status: $(Get-StatusLine))."
    }
    Invoke-Element -Element $target
    Start-Sleep -Milliseconds 800
    return $true
}

function Invoke-MenuLine {
    # Chooses a line of the Editor's menu bar by its label (the menu and submenus come from the app's own list). A menu that did not open (a left-over open
    # menu) is closed with Escape and tried once more. With -AllowOff a line that is off returns $false (and the menu is closed) instead of throwing.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Label, [string]$Menu = '', [switch]$AllowOff)
    $path = Find-MenuPath -Label $Label -Menu $Menu
    try {
        return (Invoke-MenuPathOnce -Menu $path.Menu -Group $path.Group -Line $Label -AllowOff:$AllowOff)
    } catch {
        if ($_.Exception.Message -notmatch 'did not open|Unrecognized error|No group') { throw }
        [EditorInput]::Key($script:MainHandle, 0x1B, 400)
        [EditorInput]::Key($script:MainHandle, 0x1B, 400)
        Start-Sleep -Milliseconds 800
        return (Invoke-MenuPathOnce -Menu $path.Menu -Group $path.Group -Line $Label -AllowOff:$AllowOff)
    }
}

function Get-MenuLineState {
    # Opens the line's menu, reads whether the line is on (enabled) and closes the menu with Escape: $true, $false.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Label, [string]$Menu = '')
    $path = Find-MenuPath -Label $Label -Menu $Menu
    $lines = Open-MenuBarMenu -Name $path.Menu
    if (-not $lines) { throw "The $($path.Menu) menu did not open." }
    foreach ($name in $path.Group) {
        $groupLine = Find-Line -Lines $lines -Name $name
        $groupLine.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 900
        $lines = Get-OpenMenuLine
    }
    $target = Find-Line -Lines $lines -Name $Label
    $state = [bool]($target -and $target.Current.IsEnabled)
    foreach ($press in 0..$path.Group.Count) { [EditorInput]::Key($script:MainHandle, 0x1B, 300) }
    Start-Sleep -Milliseconds 400
    return $state
}

function Get-ToolDialog {
    # The newest titled window of the app that is not the main window (a tool window or a question).
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $window = $script:Automation::FromHandle($handle)
        if ($window.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and $window.Current.Name) { return $window }
    }
    return $null
}

function Wait-ToolDialog {
    param([int]$Seconds = 5, [string]$Title = '')
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        $dialog = Get-ToolDialog
        if ($dialog -and (-not $Title -or $dialog.Current.Name -like $Title)) { return $dialog }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)
    return $null
}

function Get-DialogElementName {
    param($Dialog)
    return @($Dialog.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { "$($_.Current.ControlType.ProgrammaticName -replace 'ControlType\.','')='$($_.Current.Name)'" } | Select-Object -Unique)
}

function Find-In {
    # An element under a root by name (exact, or -Like pattern) and optional control type name (Button, Edit, ComboBox, List, ListItem, CheckBox, Text, Slider...).
    param($Root, [string]$Name = '', [string]$Type = '', [switch]$Like, [int]$TimeoutSeconds = 3)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $all = if ($Type) {
            $Root.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::$Type)))
        } else { $Root.FindAll($script:Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) }
        $found = @($all | Where-Object { if ($Like) { $_.Current.Name -like $Name } else { -not $Name -or $_.Current.Name -eq $Name } }) | Select-Object -First 1
        if ($found) { return $found }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    throw "No $Type '$Name' in '$($Root.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Root | Select-Object -First 60) -join ', '))."
}

function Set-FieldValue {
    # Types a value into a text box through its value pattern.
    param($Root, [string]$Name, [string]$Value)
    Write-ElementValue -Element (Find-In -Root $Root -Name $Name -Type Edit) -Value $Value
    Start-Sleep -Milliseconds 400
}

function Select-ComboChoice {
    # A drop-down's choice by its text: Expand and Select when the box has those patterns, else the keyboard (Home, then Down to the choice; -Options lists them in order).
    param($Root, [string]$Name, [string]$Value, [string[]]$Options = @())
    $combo = Find-In -Root $Root -Name $Name -Type ComboBox
    if ($Options.Count -gt 0) {
        $combo.SetFocus()
        Start-Sleep -Milliseconds 400
        $handle = [IntPtr]$Root.Current.NativeWindowHandle
        if ($handle -eq [IntPtr]::Zero) { $handle = $script:MainHandle }
        [EditorInput]::Key($handle, 0x24, 400)
        $downs = [Array]::IndexOf($Options, $Value)
        if ($downs -lt 0) { throw "'$Value' is not among the options of '$Name'." }
        for ($press = 0; $press -lt $downs; $press++) { [EditorInput]::Key($handle, 0x28, 400) }
        return
    }
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 600
    $item = @($combo.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -eq $Value -or $_.Current.Name -like "*$Value*" }) | Select-Object -First 1
    if (-not $item) { throw "No choice '$Value' in '$Name'." }
    Select-Element -Element $item
    Start-Sleep -Milliseconds 300
    try { $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { Write-Verbose 'already closed' }
}

function Confirm-Dialog {
    # Presses the first of the -Accept buttons of the window and waits until it is gone.
    param($Dialog, [string[]]$Accept = @('OK'))
    $buttons = @($Dialog.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button))))
    $accepting = $null
    foreach ($name in $Accept) { $accepting = @($buttons | Where-Object { $_.Current.Name -eq $name }) | Select-Object -First 1; if ($accepting) { break } }
    if (-not $accepting) { throw "No $($Accept -join '/') button in '$($Dialog.Current.Name)' (elements: $((Get-DialogElementName -Dialog $Dialog) -join ', '))." }
    $title = $Dialog.Current.Name
    Invoke-Element -Element $accepting
    $deadline = (Get-Date).AddSeconds(8)
    do {
        Start-Sleep -Milliseconds 300
        $open = Get-ToolDialog
    } while ($open -and $open.Current.Name -eq $title -and (Get-Date) -lt $deadline)
    Start-Sleep -Milliseconds 700
}

function Close-StrayDialog {
    # A window a failed check left open is closed with Cancel, Close or No, so the next check starts clean.
    for ($round = 0; $round -lt 3; $round++) {
        $stuck = Get-ToolDialog
        if (-not $stuck) { return }
        $buttons = @($stuck.FindAll($script:Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button))))
        # The first name of this list that the window has (not the first button of the window: OK comes before Cancel there).
        $closing = $null
        foreach ($wanted in @('Cancel', 'Close', 'No', 'Keep', "Don't save", 'OK')) {
            $closing = @($buttons | Where-Object { $_.Current.Name -eq $wanted }) | Select-Object -First 1
            if ($closing) { break }
        }
        if (-not $closing) {
            try { $stuck.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { Write-Verbose 'no window pattern' }
        } else {
            try { Invoke-Element -Element $closing } catch { Write-Verbose 'close failed' }
        }
        Start-Sleep -Milliseconds 800
    }
}

function Save-WalkFrame {
    # A picture of the window (with its open pop-ups and windows drawn on top) as <tag>-<name>.png; returns the picture's path.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name, [int]$Settle = 700, [switch]$DialogsOnly, [switch]$MenusOnly)
    try {
        Save-Frame -Name "$($script:WalkTag)-$Name" -SettleMilliseconds $Settle -DialogsOnly:$DialogsOnly -MenusOnly:$MenusOnly | Out-Null
        return (Join-Path $script:WalkFrames "$($script:WalkTag)-$Name.png")
    } catch {
        Write-Output "no picture ${Name}: $($_.Exception.Message)"
        return $null
    }
}

function Save-WindowPicture {
    # A picture of one window of the app alone (a dialog) to a path; for the guide pictures.
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Window, [Parameter(Mandatory)][string]$Path)
    $handle = [IntPtr]$Window.Current.NativeWindowHandle
    $picture = Get-WindowImage $handle
    if (-not $picture) { throw "The window '$($Window.Current.Name)' has no picture." }
    try { $picture.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png) } finally { $picture.Dispose() }
    return $Path
}

function Get-RegionPixelCount {
    # How many pixels of a part of a saved picture match a colour test ({ param($color) ... }); the part is a box of the window in screen pixels.
    param([Parameter(Mandatory)][string]$Picture, [Parameter(Mandatory)]$Box, [Parameter(Mandatory)][scriptblock]$Test)
    $window = [WindowShot]::Bounds($script:MainHandle)
    $bitmap = [System.Drawing.Bitmap]::FromFile($Picture)
    try {
        $left = [Math]::Max(0, [int]($Box.Left - $window.Left)); $top = [Math]::Max(0, [int]($Box.Top - $window.Top))
        $right = [Math]::Min($bitmap.Width, [int]($Box.Right - $window.Left)); $bottom = [Math]::Min($bitmap.Height, [int]($Box.Bottom - $window.Top))
        $count = 0
        for ($y = $top; $y -lt $bottom; $y += 1) {
            for ($x = $left; $x -lt $right; $x += 1) { if (& $Test $bitmap.GetPixel($x, $y)) { $count++ } }
        }
        return $count
    } finally { $bitmap.Dispose() }
}

function Get-MusicHash {
    # A hash of the music area of a saved picture: a changed drawing changes it.
    param([Parameter(Mandatory)][string]$Picture)
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 5).Current.BoundingRectangle
    $window = [WindowShot]::Bounds($script:MainHandle)
    $bitmap = [System.Drawing.Bitmap]::FromFile($Picture)
    try {
        $box = [System.Drawing.Rectangle]::new([int]($music.Left - $window.Left), [int]($music.Top - $window.Top), [int]$music.Width, [int]$music.Height)
        $box.Intersect([System.Drawing.Rectangle]::new(0, 0, $bitmap.Width, $bitmap.Height))
        $part = $bitmap.Clone($box, $bitmap.PixelFormat)
        try {
            $stream = [System.IO.MemoryStream]::new()
            $part.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
            return [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($stream.ToArray()))
        } finally { $part.Dispose() }
    } finally { $bitmap.Dispose() }
}

function Open-WalkEditorSong {
    # The Editor, the files panel and the song (a left-over recovery question is answered with Discard), the cursor on its first beat.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$File)
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq 'Editor' })[0]
    Start-Sleep -Milliseconds 1500
    try { Invoke-Element -Element (Find-Element -Name 'Got it' -TimeoutSeconds 3) } catch { Write-Verbose 'no first-use tip' }
    $files = Find-Element -Name 'Files panel'
    if ($files.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne 'On') { Switch-ElementToggle -Element $files }
    Start-Sleep -Milliseconds 1000
    Open-DemoSong -File $File | Out-Null
    Select-FirstNote
}

function Show-Area {
    # Start, Editor or Audio on the rail.
    param([Parameter(Mandatory)][string]$Area)
    $radio = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    Select-Element -Element @($script:MainWindow.FindAll($script:Scope::Descendants, $radio) | Where-Object { $_.Current.Name -eq $Area })[0]
    Start-Sleep -Milliseconds 1200
}

function Write-Walk290Template {
    # A settings template of the walk: the demo template, the Editor silent (no sound for typed notes) and any extra "Group.Key" = value.
    param([Parameter(Mandatory)][string]$Media, [Parameter(Mandatory)][string]$Name, [hashtable]$Changes = @{})
    $path = Join-Path $Media "settings-template-$Name.json"
    $settings = Get-Content -LiteralPath (Join-Path $Media 'settings-template.json') -Raw | ConvertFrom-Json -AsHashtable
    if (-not $settings.ContainsKey('Editor')) { $settings['Editor'] = @{} }
    $settings['Editor']['HearEnteredNotes'] = $false
    foreach ($key in $Changes.Keys) {
        $group, $property = $key -split '\.', 2
        if (-not $settings.ContainsKey($group)) { $settings[$group] = @{} }
        $settings[$group][$property] = $Changes[$key]
    }
    $settings | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
    return $path
}

function New-Walk290Song {
    # A song of the walk written with the app's own alphaTex import and Guitar Pro writer.
    param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][string]$Tex)
    $score = [GuitarProWizard.Core.Loading.ScoreReader]::ImportAlphaTex($Tex)
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
    [System.IO.File]::WriteAllBytes($Path, [GuitarProWizard.Core.Export.GuitarProWriter]::ToBytes($score))
}

function Get-NewProblemLogCount {
    $folder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ScoreShaper/logs'
    if (-not (Test-Path -LiteralPath $folder)) { return 0 }
    return @(Get-ChildItem -LiteralPath $folder -Filter 'problem-*.txt').Count
}

function Get-FocusedPart {
    # The chain of names from the element that has the keyboard up to the window.
    $focusCondition = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::HasKeyboardFocusProperty, $true)
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $chain = [System.Collections.Generic.List[string]]::new()
    for ($element = $script:MainWindow.FindFirst($script:Scope::Descendants, $focusCondition); $element -and $chain.Count -lt 8; $element = $walker.GetParent($element)) {
        if ($element.Current.Name) { $chain.Add($element.Current.Name) }
    }
    return $chain -join ' < '
}

function Find-FileNameBox {
    # The file name field of a Windows file box: an Edit with automation id 1001, or the Edit (or a field that takes a value) inside the element
    # with id 1001 or 'FileNameControlHost' (the combo box around it). Returns $null when none is found.
    param([Parameter(Mandatory)]$Box)
    $valuePattern = [System.Windows.Automation.AutomationElement]::IsValuePatternAvailableProperty
    $editCondition = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)
    foreach ($id in @('1001', 'FileNameControlHost')) {
        $idCondition = [System.Windows.Automation.PropertyCondition]::new($script:Automation::AutomationIdProperty, $id)
        foreach ($holder in @($Box.FindAll($script:Scope::Descendants, $idCondition))) {
            if ($holder.Current.ControlType -eq [System.Windows.Automation.ControlType]::Edit -and $holder.GetCurrentPropertyValue($valuePattern)) { return $holder }
            $inner = $holder.FindFirst($script:Scope::Descendants, $editCondition)
            if ($inner -and $inner.GetCurrentPropertyValue($valuePattern)) { return $inner }
            if ($holder.GetCurrentPropertyValue($valuePattern)) { return $holder }
        }
    }
    return $null
}

function Get-FileBoxField {
    # The fields of a file box as 'type id name' for an error message.
    param([Parameter(Mandatory)]$Box)
    $typeCondition = [System.Windows.Automation.OrCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ComboBox))
    $fields = foreach ($field in @($Box.FindAll($script:Scope::Descendants, $typeCondition))) {
        "$($field.Current.ControlType.ProgrammaticName -replace 'ControlType\.', '') '$($field.Current.AutomationId)' '$($field.Current.Name)'"
    }
    return ($fields -join '; ')
}

function Complete-FileBox {
    # The Windows file box (Save as or Open), found among every window of the app by its Save or Open button: through UI Automation the file name box
    # (automation id 1001) gets the path and the button (id 1) is invoked. When that fails the box is closed with Cancel (id 2), so it blocks nothing
    # after. Returns the box's title; throws when no box opened.
    param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][string]$Button, [int]$TimeoutSeconds = 15)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $handle = [IntPtr]::Zero
    while ($handle -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 400
        foreach ($window in [WalkWindow]::ProcessWindows([uint32]$script:AppProcess.Id)) {
            if ($window -eq $script:MainHandle) { continue }
            if ([WalkWindow]::FindChild($window, 'Button', $Button) -ne [IntPtr]::Zero) { $handle = $window; break }
        }
    }
    if ($handle -eq [IntPtr]::Zero) { throw "No file box with a $Button button opened." }
    $box = $script:Automation::FromHandle($handle)
    $title = $box.Current.Name
    # The id and the control type together: the file list's own items have small number ids too ('1', '2'), so an id alone can find a file.
    $byId = {
        param($Id, $Type)
        $idCondition = [System.Windows.Automation.PropertyCondition]::new($script:Automation::AutomationIdProperty, [string]$Id)
        $typeCondition = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]$Type)
        $box.FindFirst($script:Scope::Descendants, [System.Windows.Automation.AndCondition]::new($idCondition, $typeCondition))
    }
    # Not $button: PowerShell names ignore case, so it would overwrite the -Button parameter.
    $buttonType = [System.Windows.Automation.ControlType]::Button
    try {
        $nameBox = Find-FileNameBox -Box $box
        Save-WalkFrame -Name "file-box-$($Button.ToLowerInvariant())" -DialogsOnly | Out-Null
        if ($nameBox) {
            $nameBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Path)
        } else {
            # On the hidden desktop UI Automation may not reach the box's lower part; its Win32 Edit (control id 1001) takes the text directly.
            # A Save box has it directly; an Open box has it inside its file name combo box (control id 1148).
            $nameEdit = [WalkWindow]::FindChildById($handle, 'Edit', 1001)
            if ($nameEdit -eq [IntPtr]::Zero) {
                $nameCombo = [WalkWindow]::FindChildById($handle, 'ComboBoxEx32', 1148)
                if ($nameCombo -ne [IntPtr]::Zero) { $nameEdit = [WalkWindow]::FindChild($nameCombo, 'Edit', '') }
            }
            if ($nameEdit -eq [IntPtr]::Zero) { throw "The file box '$title' has no file name box (fields: $(Get-FileBoxField -Box $box))." }
            [WalkWindow]::SetText($nameEdit, $Path)
        }
        Start-Sleep -Milliseconds 400
        $okButton = & $byId '1' $buttonType
        if ($okButton) { $okButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } else { [WalkWindow]::Click([WalkWindow]::FindChild($handle, 'Button', $Button)) }
        Start-Sleep -Milliseconds 2500
    } catch {
        # Closed even when the Cancel button cannot be reached: an open file box would block every later check.
        $cancel = $null
        try { $cancel = & $byId '2' $buttonType } catch { $cancel = $null }
        if ($cancel) { $cancel.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } else { [WalkWindow]::Close($handle) }
        Start-Sleep -Milliseconds 800
        throw
    }
    return $title
}

function Open-ContextMenuAt {
    # A right-click posted on the middle of an element of the main window (its context menu opens); returns the menu's lines.
    param([Parameter(Mandatory)]$Element)
    $box = $Element.Current.BoundingRectangle
    $point = [EditorInput]::ToClient($script:MainHandle, [int]($box.Left + $box.Width / 2), [int]($box.Top + $box.Height / 2))
    [WalkWindow]::RightClick($script:MainHandle, $point.X, $point.Y)
    Start-Sleep -Milliseconds 1200
    return @(Get-OpenMenuLine)
}

function Get-ToggleOn {
    param([string]$Name)
    return ((Find-Element -Name $Name -TimeoutSeconds 5).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'On')
}

function Move-ToBeat {
    # The cursor to a beat (1-based bar and beat) of the active track: Ctrl+Home, then Right until the spoken cursor names that bar and beat.
    # With -OnNote the cursor then goes up or down the strings to the beat's note (the Details panel shows a note's values only there).
    param([int]$Bar, [int]$Beat = 1, [switch]$OnNote)
    Send-Key -Key Home -Ctrl -Wait 400
    $reached = $false
    for ($step = 0; $step -lt 80; $step++) {
        if ((Get-SpokenText) -match "^Bar $Bar, beat $Beat\b") { $reached = $true; break }
        Send-Key -Key Right -Wait 150
    }
    if (-not $reached) { throw "The cursor did not reach bar $Bar beat $Beat (spoken '$(Get-SpokenText)'; keyboard at '$(Get-FocusedPart)'; $(Get-UndoCount) undo steps)." }
    if (-not $OnNote) { return }
    foreach ($direction in 'Up', 'Down') {
        for ($step = 0; $step -lt 7; $step++) {
            if ((Get-SpokenText) -match ', fret \d') { return }
            Send-Key -Key $direction -Wait 150
        }
    }
    throw "No note on bar $Bar beat $Beat (spoken '$(Get-SpokenText)')."
}

function Undo-Step {
    # Ctrl+Z; when the undo count did not fall, Edit > Undo.
    param([int]$Count = 1)
    for ($press = 0; $press -lt $Count; $press++) {
        $before = Get-UndoCount
        if ($before -eq 0) { return }
        Send-Key -Key Z -Ctrl -Wait 700
        if ((Get-UndoCount) -lt $before) { continue }
        $lines = Open-MenuBarMenu -Name 'Edit'
        $undo = @($lines | Where-Object { $_.Current.Name -like 'Undo*' }) | Select-Object -First 1
        if ($undo) { Invoke-Element -Element $undo; Start-Sleep -Milliseconds 900 }
        Write-Output "undo by the Edit menu ($before -> $(Get-UndoCount))"
    }
}

function Select-CursorBeat {
    # Shift+Right: the beat under the cursor becomes the selection (tool keys work on the selection).
    Send-Key -Key Right -Shift -Wait 600
}

function Select-BarRange {
    # The cursor to the first bar, then the bar is selected (Bar > Select bar); with -Count 2 or more, Shift+Right adds the beats of the next bars (4/4, quarters;
    # the selection runs from the first beat to the cursor beat, both in, so the last press lands on the last beat of the last bar).
    param([int]$Bar, [int]$Count = 1)
    Send-Key -Key Escape -Wait 300
    Move-ToBeat -Bar $Bar -Beat 1
    if ($Count -le 1) { Invoke-MenuLine -Label 'Select bar' | Out-Null; return }
    for ($beat = 1; $beat -lt 4 * $Count; $beat++) { Send-Key -Key Right -Shift -Wait 150 }
    Start-Sleep -Milliseconds 500
}

function Find-PopupNamed {
    # An element in a pop-up window of the app (not the main window) by name and type.
    param([string]$Name, [string]$Type, [int]$TimeoutSeconds = 5)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            if ($handle -eq $script:MainHandle) { continue }
            try { return (Find-In -Root ($script:Automation::FromHandle($handle)) -Name $Name -Type $Type -TimeoutSeconds 0) } catch { Write-Verbose 'not here' }
        }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $null
}

function Invoke-ToolLine {
    # One menu line that may open a tool window: the window's fields are set by -Fill (it gets the window), a picture of the window is saved (-Picture) and
    # OK pressed. PASS when the app lives and the undo count rose (with -Window only: the window opened). The new texts of the main window (the app's
    # sentence) are in the detail.
    param([string]$Step, [string]$Label, [scriptblock]$Fill, [string]$Picture = '', [string[]]$Accept = @('OK'), [switch]$WindowOnly, [string]$Title = '')
    Invoke-Check -Step $Step -Check {
        $undoBefore = Get-UndoCount
        $textsBefore = Get-WindowText
        Invoke-MenuLine -Label $Label | Out-Null
        $dialog = Wait-ToolDialog -Seconds 4
        $seen = ''
        if ($dialog) {
            $seen = "window '$($dialog.Current.Name)'"
            Write-Output "${seen}: $((Get-DialogElementName -Dialog $dialog | Select-Object -First 50) -join ', ')"
            if ($Fill) { & $Fill $dialog }
            if ($Picture) { Save-WalkFrame -Name $Picture -DialogsOnly | Out-Null }
            if ($WindowOnly) {
                Close-StrayDialog
                return @{ Passed = (-not $Title -or $dialog.Current.Name -like $Title); Detail = $seen }
            }
            Confirm-Dialog -Dialog $dialog -Accept $Accept
        } elseif ($Fill -or $WindowOnly) {
            return @{ Passed = $false; Detail = "no window opened for '$Label'" }
        }
        Start-Sleep -Milliseconds 600
        $said = @(Get-WindowText | Where-Object { $textsBefore -notcontains $_ -and $_ -notmatch 'undo steps?$|^Bar \d+, beat \d' }) -join ' / '
        $undoAfter = Get-UndoCount
        $alive = -not $script:AppProcess.HasExited -and $script:AppProcess.Responding
        @{ Passed = ($alive -and $undoAfter -gt $undoBefore); Detail = "$seen; undo $undoBefore -> $undoAfter; said '$said'" }
    }
}

function Test-SaveOff {
    # Demo: the Save button is off (the saving limit of the Demo).
    $save = Find-Element -Name 'Save' -TimeoutSeconds 5
    return (-not $save.Current.IsEnabled)
}

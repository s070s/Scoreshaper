#Requires -Version 7
# Drives the ScoreShaper window for store pictures and videos without focus, mouse or keyboard:
# the window is moved off every screen, controlled only through UI Automation patterns, and saved with PrintWindow.
# Dot-source this file; see capture-*.ps1 for the scenes. Every frame is saved as <name>.png plus <name>.json with
# the box of the highlighted element (in window pixels), which the scene renderer zooms to and outlines.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

public static class WindowShot
{
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    public delegate bool EnumWindowsProc(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr deviceContext, uint flags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr data);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);

    // SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER: move and size only, never bring forward or activate.
    const uint MoveQuietly = 0x0004 | 0x0010 | 0x0200;
    const uint RenderFullContent = 2;

    public static void MoveTo(IntPtr window, int x, int y, int width, int height)
    {
        SetWindowPos(window, IntPtr.Zero, x, y, width, height, MoveQuietly);
    }

    public static Rect Bounds(IntPtr window) { Rect rect; GetWindowRect(window, out rect); return rect; }

    public static uint ForegroundProcess()
    {
        uint processId; GetWindowThreadProcessId(GetForegroundWindow(), out processId); return processId;
    }

    /// <summary>The visible top-level windows of a process (the main window and open pop-ups such as lists).</summary>
    public static List<IntPtr> VisibleWindows(uint processId)
    {
        var found = new List<IntPtr>();
        EnumWindows((window, data) => {
            uint owner; GetWindowThreadProcessId(window, out owner);
            // Only the app's own WPF windows; Windows adds others to the process (the input language indicator).
            var className = new System.Text.StringBuilder(256);
            GetClassName(window, className, className.Capacity);
            if (owner == processId && IsWindowVisible(window) && className.ToString().StartsWith("HwndWrapper")) found.Add(window);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int size);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int Size; public string Reserved, Desktop, Title;
        public int X, Y, Width, Height, CountChars, CountCharsY, FillAttribute, Flags;
        public short ShowWindow, Reserved2; public IntPtr Reserved3, StdInput, StdOutput, StdError;
    }
    [StructLayout(LayoutKind.Sequential)] struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string application, string commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        bool inheritHandles, uint creationFlags, IntPtr environment, string currentDirectory, ref StartupInfo startup, out ProcessInfo info);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    /// <summary>
    /// Starts a program whose first window is shown without being activated (STARTF_USESHOWWINDOW with
    /// SW_SHOWNOACTIVATE: Windows uses it for the program's first ShowWindow call), at below-normal priority.
    /// </summary>
    public static int StartWithoutActivation(string program, string folder)
    {
        const int UseShowWindow = 0x1;
        const short ShowNoActivate = 4;
        const uint BelowNormalPriority = 0x4000;
        var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Flags = UseShowWindow, ShowWindow = ShowNoActivate };
        ProcessInfo info;
        if (!CreateProcess(program, "\"" + program + "\"", IntPtr.Zero, IntPtr.Zero, false, BelowNormalPriority, IntPtr.Zero, folder, ref startup, out info))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        CloseHandle(info.Thread);
        CloseHandle(info.Process);
        return info.ProcessId;
    }

    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

    /// <summary>
    /// Posts a key press and release to a window. Used only on the hidden desktop of run-on-desktop.ps1, where the
    /// window has the keyboard of that desktop; nothing reaches the screen the person uses.
    /// </summary>
    public static void PressKey(IntPtr window, int virtualKey)
    {
        const uint KeyDown = 0x0100, KeyUp = 0x0101;
        long scanCode = MapVirtualKey((uint)virtualKey, 0);
        PostMessage(window, KeyDown, (IntPtr)virtualKey, (IntPtr)(1 | (scanCode << 16)));
        PostMessage(window, KeyUp, (IntPtr)virtualKey, (IntPtr)(1 | (scanCode << 16) | (1L << 30) | (1L << 31)));
    }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr context);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr context);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr context, int width, int height);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr context, IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr context);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr item);

    /// <summary>The window's picture as a GDI bitmap handle; the caller turns it into an image and deletes it.</summary>
    public static IntPtr Capture(IntPtr window)
    {
        Rect rect = Bounds(window);
        // A pop-up that closed a moment ago has no size; there is nothing to draw.
        if (rect.Right <= rect.Left || rect.Bottom <= rect.Top) return IntPtr.Zero;
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr memory = CreateCompatibleDC(screen);
        IntPtr bitmap = CreateCompatibleBitmap(screen, rect.Right - rect.Left, rect.Bottom - rect.Top);
        IntPtr previous = SelectObject(memory, bitmap);
        PrintWindow(window, memory, RenderFullContent);
        SelectObject(memory, previous);
        DeleteDC(memory);
        ReleaseDC(IntPtr.Zero, screen);
        return bitmap;
    }
}
'@

$script:Automation = [System.Windows.Automation.AutomationElement]
$script:Scope = [System.Windows.Automation.TreeScope]
$script:AppProcess = $null
$script:MainWindow = $null
$script:MainHandle = [IntPtr]::Zero
$script:FrameFolder = $null
# The window sits in the top left corner of the hidden desktop's main screen; pop-up lists open next to it there.
$script:ParkX = if ($env:SCORESHAPER_PARK_X) { [int]$env:SCORESHAPER_PARK_X } else { 0 }
$script:ParkY = if ($env:SCORESHAPER_PARK_Y) { [int]$env:SCORESHAPER_PARK_Y } else { 0 }
$script:EnterKey = 0x0D

function Assert-NoFocusTaken {
    # The capture stops at once if the app ever becomes the window the owner is using. On the hidden desktop of
    # run-on-desktop.ps1 the app may take focus there: that desktop is not the one on the screen.
    if ($env:SCORESHAPER_HIDDEN_DESKTOP -eq '1') { return }
    if ($script:AppProcess -and [WindowShot]::ForegroundProcess() -eq [uint32]$script:AppProcess.Id) {
        throw 'ScoreShaper became the foreground window; capture stopped so nothing else is disturbed.'
    }
}

function Open-CaptureApp {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ExePath,
        [Parameter(Mandatory)][string]$FrameFolder,
        [int]$Width = 1936,
        [int]$Height = 1168,
        # A large songs folder keeps the window busy counting its songs at start.
        [int]$StartTimeoutSeconds = 60
    )
    $script:FrameFolder = $FrameFolder
    New-Item -ItemType Directory -Force -Path $FrameFolder | Out-Null
    $processId = [WindowShot]::StartWithoutActivation($ExePath, (Split-Path $ExePath -Parent))
    $script:AppProcess = Get-Process -Id $processId
    # The process can report an early helper window first; wait for the main window with its songs folder box.
    $songsBoxCondition = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::AutomationIdProperty, 'SongsFolderBox')
    $deadline = (Get-Date).AddSeconds($StartTimeoutSeconds)
    $script:MainWindow = $null
    while (-not $script:MainWindow) {
        if ((Get-Date) -gt $deadline) {
            $script:AppProcess.Refresh()
            $titles = foreach ($window in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
                "'$($script:Automation::FromHandle($window).Current.Name)'"
                # A failed debug picture must not hide the real error below.
                try { Save-StartupPicture -Handle $window } catch { Write-Warning "No startup picture: $_" }
            }
            throw "The ScoreShaper main window did not appear within $StartTimeoutSeconds s (exited: $($script:AppProcess.HasExited); windows: $($titles -join ', '))."
        }
        Start-Sleep -Milliseconds 200
        if ($script:AppProcess.HasExited) { throw "ScoreShaper exited during start (code $($script:AppProcess.ExitCode))." }
        # Every visible window of the process, not only MainWindowHandle: that can stay on a helper window.
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            $candidate = $script:Automation::FromHandle($handle)
            if ($candidate.FindFirst($script:Scope::Descendants, $songsBoxCondition)) {
                $script:MainHandle = $handle
                $script:MainWindow = $candidate
                break
            }
        }
    }
    [WindowShot]::MoveTo($script:MainHandle, $script:ParkX, $script:ParkY, $Width, $Height)
    if ($env:SCORESHAPER_HIDDEN_DESKTOP -eq '1') {
        # Active on the hidden desktop only, so the title bar looks as it does for a buyer using the app.
        [WindowShot]::SetForegroundWindow($script:MainHandle) | Out-Null
    }
    Start-Sleep -Milliseconds 1500
    Assert-NoFocusTaken
}

function Save-StartupPicture {
    # For a failed start: the picture of each window the app shows, in the frame folder, to see what it waits on.
    param([IntPtr]$Handle)
    $picture = Get-WindowImage $Handle
    if (-not $picture) { return }
    try { $picture.Save((Join-Path $script:FrameFolder "startup-$Handle.png"), [System.Drawing.Imaging.ImageFormat]::Png) }
    finally { $picture.Dispose() }
}

function Close-CaptureApp {
    [CmdletBinding()]
    param()
    if (-not $script:AppProcess) { return }
    if (-not $script:AppProcess.HasExited) {
        try {
            $pattern = $script:MainWindow.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
            $pattern.Close()
            $script:AppProcess.WaitForExit(15000) | Out-Null
        } catch {
            Write-Warning "Closing through UI Automation failed: $($_.Exception.Message)"
        }
        if (-not $script:AppProcess.HasExited) {
            Write-Warning 'The app did not close in 15 s; stopping it.'
            Stop-Process -Id $script:AppProcess.Id -Force
        }
        # Stop-Process returns before the process is gone; the settings restore must not race a closing app.
        if (-not $script:AppProcess.WaitForExit(15000)) { throw 'The app is still running after it was stopped.' }
    }
    $script:AppProcess = $null
}

function Find-Element {
    [CmdletBinding()]
    param(
        [string]$AutomationId,
        [string]$Name,
        [System.Windows.Automation.AutomationElement]$Root = $script:MainWindow,
        [int]$TimeoutSeconds = 20
    )
    $condition = if ($AutomationId) {
        New-Object System.Windows.Automation.PropertyCondition ($script:Automation::AutomationIdProperty, $AutomationId)
    } else {
        New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Name)
    }
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $element = $Root.FindFirst($script:Scope::Descendants, $condition)
        if ($element) { return $element }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    throw "Element not found: $AutomationId$Name"
}

function Find-PopupElement {
    # Pop-ups (the preset list) are their own top-level windows of the process.
    [CmdletBinding()]
    param([string]$AutomationId, [string]$Name, [int]$TimeoutSeconds = 10)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            if ($handle -eq $script:MainHandle) { continue }
            $root = $script:Automation::FromHandle($handle)
            try { return Find-Element -AutomationId $AutomationId -Name $Name -Root $root -TimeoutSeconds 0 } catch { Write-Verbose 'not in this pop-up' }
        }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    throw "Pop-up element not found: $AutomationId$Name"
}

# A pattern call (press, toggle, select, type) made from this script's single-threaded (STA) thread stalls about 2 s
# before it returns, so a recorded scene had no frames right after each click. The calls run on a multi-threaded
# runspace instead; while one waits, $script:WhileUiaWaits runs (a scene keeps taking frames), so the recording shows
# the moment the app reacts. Errors of the call are thrown here, like a direct call.
$script:WhileUiaWaits = $null
$script:UiaRunspace = $null

function Invoke-OffThread([scriptblock]$Call, [object[]]$Arguments) {
    if (-not $script:UiaRunspace) {
        $script:UiaRunspace = [runspacefactory]::CreateRunspace()
        $script:UiaRunspace.ApartmentState = [System.Threading.ApartmentState]::MTA
        $script:UiaRunspace.Open()
        $setup = [powershell]::Create()
        $setup.Runspace = $script:UiaRunspace
        [void]$setup.AddScript('Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes').Invoke()
        $setup.Dispose()
    }
    $shell = [powershell]::Create()
    $shell.Runspace = $script:UiaRunspace
    try {
        [void]$shell.AddScript($Call.ToString())
        foreach ($argument in $Arguments) { [void]$shell.AddArgument($argument) }
        $handle = $shell.BeginInvoke()
        while (-not $handle.IsCompleted) {
            if ($script:WhileUiaWaits) { & $script:WhileUiaWaits } else { Start-Sleep -Milliseconds 10 }
        }
        [void]$shell.EndInvoke($handle)
        if ($shell.Streams.Error.Count -gt 0) { throw $shell.Streams.Error[0].Exception }
    } finally {
        $shell.Dispose()
    }
}

function Invoke-Element {
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Element)
    Assert-NoFocusTaken
    Invoke-OffThread { param($Element) $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } @($Element)
    Assert-NoFocusTaken
}

function Switch-ElementToggle {
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Element, [bool]$On = $true)
    Assert-NoFocusTaken
    $wanted = if ($On) { 'On' } else { 'Off' }
    Invoke-OffThread {
        param($Element, $Wanted)
        $pattern = $Element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        if ("$($pattern.Current.ToggleState)" -ne $Wanted) { $pattern.Toggle() }
    } @($Element, $wanted)
    Assert-NoFocusTaken
}

function Select-Element {
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Element)
    Assert-NoFocusTaken
    Invoke-OffThread { param($Element) $Element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() } @($Element)
    Assert-NoFocusTaken
}

function Write-ElementValue {
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Element, [Parameter(Mandatory)][string]$Value)
    Assert-NoFocusTaken
    Invoke-OffThread { param($Element, $Value) $Element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Value) } @($Element, $Value)
    Assert-NoFocusTaken
}

function Expand-Element {
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Element)
    Assert-NoFocusTaken
    $Element.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Assert-NoFocusTaken
}

function Send-EnterKey {
    # Presses Enter in the window that holds the element (a pop-up list or the main window).
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Element)
    if ($env:SCORESHAPER_HIDDEN_DESKTOP -ne '1') { throw 'Keys are only sent on the hidden desktop.' }
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $current = $Element
    while ($current.Current.NativeWindowHandle -eq 0) { $current = $walker.GetParent($current) }
    [WindowShot]::PressKey([IntPtr]$current.Current.NativeWindowHandle, $script:EnterKey)
}

function Select-Preset {
    # Opens the preset list, types the search words, saves the open list, then picks the first match with Enter.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Search, [Parameter(Mandatory)][string]$PresetName, [string]$FramePrefix)
    $button = Find-Element -AutomationId 'PresetButton'
    if ($button.Current.Name -eq "Preset: $PresetName") { return }
    if ($FramePrefix) { Save-Frame -Name "$FramePrefix-a-button" -Highlight $button | Out-Null }
    $button.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    $searchBox = Find-PopupElement -AutomationId 'PresetSearchBox'
    Write-ElementValue -Element $searchBox -Value $Search
    $item = Find-PopupElement -Name $PresetName
    if ($FramePrefix) { Save-Frame -Name "$FramePrefix-b-list" -Highlight $item | Out-Null }
    Send-EnterKey -Element $searchBox
    $deadline = (Get-Date).AddSeconds(10)
    while ((Find-Element -AutomationId 'PresetButton').Current.Name -ne "Preset: $PresetName") {
        Approve-Dialog
        if ((Get-Date) -gt $deadline) { throw "The preset '$PresetName' was not chosen (search '$Search')." }
        Start-Sleep -Milliseconds 200
    }
    if ($FramePrefix) { Save-Frame -Name "$FramePrefix-c-chosen" -Highlight (Find-Element -AutomationId 'PresetButton') | Out-Null }
}

function Save-PresetListFrame {
    # Opens the preset list with no search words and saves it page by page from top to bottom (<prefix>-00, -01, ...),
    # each with the list's box as highlight, so a video can show every ready-made job; then closes the list.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$FramePrefix,
        # Each page moves on by this share of the visible height, so a line cut at a page's foot shows whole on the next.
        [double]$PageShare = 0.9)
    $button = Find-Element -AutomationId 'PresetButton'
    $toggle = $button.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    $toggle.Toggle()
    $list = Find-PopupElement -AutomationId 'PresetList'
    $scroll = $list.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
    # The visible part of the list in percent of all of it; a scroll percent counts the hidden rest (100 - visible).
    $visible = $scroll.Current.VerticalViewSize
    $stops = [Collections.Generic.List[double]]::new()
    $stops.Add(0)
    if ($scroll.Current.VerticallyScrollable -and $visible -lt 100) {
        $step = $PageShare * $visible / (100 - $visible) * 100
        for ($percent = $step; $percent -lt 100; $percent += $step) { $stops.Add($percent) }
        $stops.Add(100)
    }
    for ($index = 0; $index -lt $stops.Count; $index++) {
        $scroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, $stops[$index])
        Save-Frame -Name ('{0}-{1:00}' -f $FramePrefix, $index) -Highlight $list -SettleMilliseconds 600 | Out-Null
    }
    Write-Output "preset list: $($stops.Count) pages ($([math]::Round($visible)) % visible at a time)"
    $toggle.Toggle()
    Start-Sleep -Milliseconds 400
}

function Approve-Dialog {
    # A question window of the app is answered with the button named by -Answer ("Replace" for "Replace your
    # settings with ...?", the only question the scenes can meet). Any other question stops the capture.
    [CmdletBinding()]
    param([string]$Answer = 'Replace')
    foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
        if ($handle -eq $script:MainHandle) { continue }
        $root = $script:Automation::FromHandle($handle)
        # Pop-up lists have no title; question windows do.
        if ($root.Current.ControlType -ne [System.Windows.Automation.ControlType]::Window -or -not $root.Current.Name) { continue }
        $button =$root.FindFirst($script:Scope::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Answer)))
        if (-not $button) { throw "Unexpected question window '$($root.Current.Name)'." }
        Write-Output "answered '$($root.Current.Name)' with '$Answer'"
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    }
}

function Get-ResultRow {
    # The rows of the results table without its header row (index 0 is the first song).
    [CmdletBinding()]
    param()
    $grid = Find-Element -AutomationId 'ResultsGrid'
    $dataItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::DataItem)
    return @($grid.FindAll($script:Scope::Children, $dataItem))
}

function Get-ColumnBox {
    # The box of one results column from its header down to the last row (in window pixels).
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Header)
    $windowBox = [WindowShot]::Bounds($script:MainHandle)
    $headerCondition = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::HeaderItem)),
        (New-Object System.Windows.Automation.PropertyCondition ($script:Automation::NameProperty, $Header)))
    $headerItem = (Find-Element -AutomationId 'ResultsGrid').FindFirst($script:Scope::Descendants, $headerCondition)
    if (-not $headerItem) { throw "No results column named $Header." }
    $rows = Get-ResultRow
    $top = $headerItem.Current.BoundingRectangle
    $bottom = $rows[-1].Current.BoundingRectangle
    return @{ x = [int]($top.X - $windowBox.Left); y = [int]($top.Y - $windowBox.Top); width = [int]$top.Width; height = [int]($bottom.Bottom - $top.Y) }
}

function Open-SettingsPage {
    # Opens All settings (if closed) and shows one page of it.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Page)
    $listItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $pages = @($script:MainWindow.FindAll($script:Scope::Descendants, $listItem) | Where-Object { $_.Current.Name -eq 'Split' })
    if ($pages.Count -eq 0 -or $pages[0].Current.IsOffscreen) {
        Invoke-Element -Element (Find-Element -AutomationId 'SettingsButton')
        Start-Sleep -Milliseconds 800
    }
    $target = $script:MainWindow.FindAll($script:Scope::Descendants, $listItem) | Where-Object { $_.Current.Name -eq $Page } | Select-Object -First 1
    if (-not $target) { throw "No settings page named $Page." }
    Select-Element -Element $target
    Start-Sleep -Milliseconds 600
    return $target
}

function Close-SettingsPage {
    [CmdletBinding()]
    param()
    Invoke-Element -Element (Find-Element -Name 'Done')
    Start-Sleep -Milliseconds 600
}

function Invoke-Run {
    # Presses Process and waits until the results title reads "... from N songs" (or a Demo or catalog title).
    [CmdletBinding()]
    param([string]$DonePattern = ' from \d+ songs?', [string]$RunningFrame)
    Invoke-Element -Element (Find-Element -Name 'Process')
    if ($RunningFrame) { Save-Frame -Name $RunningFrame -SettleMilliseconds 700 | Out-Null }
    $title = Wait-ElementName -AutomationId 'CardTitleText' -Pattern $DonePattern -TimeoutSeconds 1200
    Approve-Dialog -Answer 'OK'
    return $title.Current.Name
}

function Show-ElementInView {
    [CmdletBinding()]
    param([Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Element)
    try { $Element.GetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern).ScrollIntoView() } catch { Write-Verbose 'not scrollable' }
}

function Wait-ElementName {
    # Waits until an element's name matches a pattern, for example the results title after a run.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$AutomationId, [Parameter(Mandatory)][string]$Pattern, [int]$TimeoutSeconds = 600)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $element = Find-Element -AutomationId $AutomationId
        if ($element.Current.Name -match $Pattern) { return $element }
        Start-Sleep -Milliseconds 300
        Assert-NoFocusTaken
    } while ((Get-Date) -lt $deadline)
    throw "Timed out waiting for $AutomationId to match '$Pattern' (now '$($element.Current.Name)')."
}

function Get-WindowImage {
    [CmdletBinding()]
    param([Parameter(Mandatory)][IntPtr]$Handle)
    $bitmapHandle = [WindowShot]::Capture($Handle)
    if ($bitmapHandle -eq [IntPtr]::Zero) { return $null }
    try {
        # FromHbitmap copies the pixels, so the GDI handle can be deleted right away.
        return [System.Drawing.Image]::FromHbitmap($bitmapHandle)
    } finally {
        [WindowShot]::DeleteObject($bitmapHandle) | Out-Null
    }
}

function Test-MenuWindow {
    # Whether a pop-up window of the app holds menu lines.
    [CmdletBinding()]
    param([Parameter(Mandatory)][IntPtr]$Handle)
    $menuLine = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
    return [bool]$script:Automation::FromHandle($Handle).FindFirst($script:Scope::Descendants, $menuLine)
}

function Save-Frame {
    # Saves the window (with any open pop-up drawn on top) and the box of the highlighted element.
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Name,
        [System.Windows.Automation.AutomationElement]$Highlight,
        # A box in window pixels instead of an element (for example one column of the results).
        [hashtable]$HighlightBox,
        [int]$SettleMilliseconds = 400,
        # Draw only pop-up windows that are menus on the frame (not tooltips).
        [switch]$MenusOnly,
        # Draw only the pop-up windows that are not menus (a dialog, with no stale open menu beside it).
        [switch]$DialogsOnly
    )
    if ($env:SCORESHAPER_HIDDEN_DESKTOP -eq '1') { [WindowShot]::SetForegroundWindow($script:MainHandle) | Out-Null }
    Start-Sleep -Milliseconds $SettleMilliseconds
    Assert-NoFocusTaken
    $windowBox =[WindowShot]::Bounds($script:MainHandle)
    $frame = Get-WindowImage $script:MainHandle
    if (-not $frame) { throw "The main window has no size; frame $Name cannot be taken." }
    $graphics = $null
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($frame)
        foreach ($handle in [WindowShot]::VisibleWindows([uint32]$script:AppProcess.Id)) {
            if ($handle -eq $script:MainHandle) { continue }
            # Menus only: a tooltip that stays open from an earlier pointer move is not part of the picture.
            if ($MenusOnly -and -not (Test-MenuWindow -Handle $handle)) { continue }
            if ($DialogsOnly -and (Test-MenuWindow -Handle $handle)) { continue }
            $popupBox = [WindowShot]::Bounds($handle)
            $popup = Get-WindowImage $handle
            if (-not $popup) { continue }
            try {
                # A pop-up's see-through margin comes out pure black from PrintWindow; it is drawn as transparent.
                $popup.MakeTransparent([System.Drawing.Color]::FromArgb(0, 0, 0))
                $graphics.DrawImage($popup, $popupBox.Left - $windowBox.Left, $popupBox.Top - $windowBox.Top)
            } finally { $popup.Dispose() }
        }
        $frame.Save((Join-Path $script:FrameFolder "$Name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    } finally {
        if ($graphics) { $graphics.Dispose() }
        $frame.Dispose()
    }
    $box = $HighlightBox
    if ($Highlight) {
        $rect = $Highlight.Current.BoundingRectangle
        $box = @{ x = [int]($rect.X - $windowBox.Left); y = [int]($rect.Y - $windowBox.Top); width = [int]$rect.Width; height = [int]$rect.Height }
    }
    @{ name = $Name; highlight = $box } | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $script:FrameFolder "$Name.json") -Encoding utf8NoBOM
    Write-Output "frame $Name"
}

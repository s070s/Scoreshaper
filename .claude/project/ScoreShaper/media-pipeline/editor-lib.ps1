#Requires -Version 7
# Helpers for the Editor scenes (capture-editor.ps1, capture-menus.ps1): posted keys and clicks for the hidden desktop,
# opening a demo song from the files panel (answering the crash-recovery question) and putting the cursor on its first note. Dot-source after capture-lib.ps1.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class EditorInput
{
    public struct Point { public int X, Y; }
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window, ref Point point);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
    public static Point ToClient(IntPtr window, int x, int y) { var point = new Point { X = x, Y = y }; ScreenToClient(window, ref point); return point; }
    static IntPtr Pack(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }
    public static void Key(IntPtr window, int virtualKey, int waitMilliseconds)
    {
        long scan = MapVirtualKey((uint)virtualKey, 0);
        long lParam = 1 | (scan << 16);
        PostMessage(window, 0x0100, (IntPtr)virtualKey, (IntPtr)lParam);
        PostMessage(window, 0x0101, (IntPtr)virtualKey, (IntPtr)(lParam | (1L << 30) | (1L << 31)));
        System.Threading.Thread.Sleep(waitMilliseconds);
    }
    public static void Move(IntPtr window, int x, int y)
    {
        PostMessage(window, 0x0200, IntPtr.Zero, Pack(x, y)); System.Threading.Thread.Sleep(100);
    }
    public static void Click(IntPtr window, int x, int y)
    {
        PostMessage(window, 0x0200, IntPtr.Zero, Pack(x, y)); System.Threading.Thread.Sleep(60);
        PostMessage(window, 0x0201, (IntPtr)1, Pack(x, y)); System.Threading.Thread.Sleep(60);
        PostMessage(window, 0x0202, IntPtr.Zero, Pack(x, y));
    }
    // A drag with the left button held (MK_LBUTTON) from one point to another, in steps; selects the notes in between.
    public static void Drag(IntPtr window, int fromX, int fromY, int toX, int toY)
    {
        PostMessage(window, 0x0200, IntPtr.Zero, Pack(fromX, fromY)); System.Threading.Thread.Sleep(80);
        PostMessage(window, 0x0201, (IntPtr)1, Pack(fromX, fromY)); System.Threading.Thread.Sleep(80);
        const int steps = 8;
        for (int step = 1; step <= steps; step++)
        {
            PostMessage(window, 0x0200, (IntPtr)1, Pack(fromX + (toX - fromX) * step / steps, fromY + (toY - fromY) * step / steps));
            System.Threading.Thread.Sleep(60);
        }
        PostMessage(window, 0x0202, IntPtr.Zero, Pack(toX, toY));
        System.Threading.Thread.Sleep(300);
    }
    public static void DoubleClick(IntPtr window, int x, int y)
    {
        Click(window, x, y); System.Threading.Thread.Sleep(40);
        PostMessage(window, 0x0203, (IntPtr)1, Pack(x, y)); System.Threading.Thread.Sleep(40);
        PostMessage(window, 0x0202, IntPtr.Zero, Pack(x, y));
    }
}
'@

$virtualKeyHome = 0x24
$virtualKeyApps = 0x5D

function Open-MenuTitle {
    # Opens a menu of the Editor's menu bar ("File menu"...). Since 2.2.0 the bar is a real menu: a title is no button (no Invoke), and UI Automation's
    # Expand does not open it, so a click is posted on the title, as the mouse would.
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name)
    $box = (Find-Element -Name "$Name menu").Current.BoundingRectangle
    $point = [EditorInput]::ToClient($script:MainHandle, [int]($box.Left + $box.Width / 2), [int]($box.Top + $box.Height / 2))
    [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
}

function Select-MusicByDrag {
    # Drags over the music (the left button held, no key state needed): the notes in the box become the selection.
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $from = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left + 100), [int]($music.Top + 120))
    $to = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left + 500), [int]($music.Top + 320))
    [EditorInput]::Drag($script:MainHandle, $from.X, $from.Y, $to.X, $to.Y)
    Start-Sleep -Milliseconds 800
}

function Clear-RecoveryQuestion {
    # A force-stopped run leaves a restore copy in %LOCALAPPDATA%\ScoreShaper\Backups; the next start then asks whether to restore it when the song is
    # opened, and the question blocks the open. Discard (the app's existing choice) drops the copy and the open, so the song is opened again.
    # Returns what was answered (nothing when no question was open).
    [CmdletBinding()]
    param()
    @(Approve-Dialog -Answer 'Discard')
}

function Open-DemoSong {
    # Opens the song from the files panel; when the recovery question comes up it is discarded and the song is opened again.
    param([string]$File)
    Invoke-SongDoubleClick -File $File
    $restoreQuestion = @(Clear-RecoveryQuestion)
    if ($restoreQuestion.Count -eq 0) { return }
    Write-Output $restoreQuestion
    Start-Sleep -Milliseconds 1500
    Invoke-SongDoubleClick -File $File
}

function Invoke-SongDoubleClick {
    param([string]$File)
    $treeItem = New-Object System.Windows.Automation.PropertyCondition ($script:Automation::ControlTypeProperty, [System.Windows.Automation.ControlType]::TreeItem)
    $song = @($script:MainWindow.FindAll($script:Scope::Descendants, $treeItem) | Where-Object { $_.Current.Name -like "$File*" }) | Select-Object -First 1
    if (-not $song) { throw "The song $File is not in the files panel." }
    $box = $song.Current.BoundingRectangle
    $point = [EditorInput]::ToClient($script:MainHandle, [int]($box.Left + 60), [int]($box.Top + $box.Height / 2))
    [EditorInput]::DoubleClick($script:MainHandle, $point.X, $point.Y)
    Start-Sleep -Milliseconds 3000
}

function Select-FirstNote {
    # A click in the music hands it the keyboard; Home puts the cursor on the first beat.
    $music = (Find-Element -Name 'Music' -TimeoutSeconds 10).Current.BoundingRectangle
    $point = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left + 150), [int]($music.Top + 200))
    [EditorInput]::Click($script:MainHandle, $point.X, $point.Y)
    Start-Sleep -Milliseconds 500
    [EditorInput]::Key($script:MainHandle, $virtualKeyHome, 500)
    # The pointer leaves the music, so no tooltip of the music stays open on the picture.
    $away = [EditorInput]::ToClient($script:MainHandle, [int]($music.Left - 20), [int]($music.Top - 90))
    [EditorInput]::Move($script:MainHandle, $away.X, $away.Y)
    Start-Sleep -Milliseconds 1500
}

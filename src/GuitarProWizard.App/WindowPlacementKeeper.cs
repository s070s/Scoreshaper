using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>
/// Opens a window where it was closed last time, never larger than the screen and never out of sight, and
/// remembers its place and maximised state when it closes. Places are kept in device pixels, because the
/// window's own units (1/96 inch) mean different pixel sizes on monitors with different scaling; the rules are
/// in Core (WindowPlacement).
/// </summary>
public static class WindowPlacementKeeper
{
    private const uint MainMonitorFlag = 1;
    private const int EffectiveDpi = 0;
    private const double NormalDpi = 96;
    private const uint MainMonitorDefault = 1;
    private const uint ShowNormal = 1;
    private const uint ShowMaximised = 3;
    private const uint ShowMinimised = 2;
    private const uint RestoreToMaximisedFlag = 2;
    private const uint KeepStackingAndFocus = 0x0004 | 0x0010;
    private const uint KeepSize = 0x0001;
    private const uint KeepPosition = 0x0002;

    private delegate bool MonitorCallback(IntPtr monitor, IntPtr deviceContext, IntPtr area, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelPoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public PixelRect Monitor;
        public PixelRect WorkArea;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPlacementInfo
    {
        public int Size;
        public uint Flags;
        public uint ShowCommand;
        public PixelPoint MinimisedPosition;
        public PixelPoint MaximisedPosition;
        public PixelRect NormalPosition;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr deviceContext, IntPtr clip, MonitorCallback callback, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool GetWindowPlacement(IntPtr window, ref WindowPlacementInfo placement);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int left, int top, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out PixelRect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(PixelPoint point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    /// <summary>
    /// Call from OnSourceInitialized (the window exists but is not shown yet): sets the smallest size the screen
    /// allows, then the place, the size and the maximised state.
    /// </summary>
    public static void Restore(Window window, WindowPlacementStore store)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        WindowPlacement.Start start = WindowPlacement.Resolve(store.Load(), ReadScreens(),
            window.Width, window.Height, window.MinWidth, window.MinHeight);

        // The minimum goes first, or the window would be given more than the screen offers.
        window.MinWidth = start.MinimumWidth;
        window.MinHeight = start.MinimumHeight;

        // Move first and size second: moving onto a monitor with other scaling makes Windows resize the window,
        // and the size in pixels is meant for that monitor's scale.
        WindowPlacement place = start.Place;
        SetWindowPos(handle, IntPtr.Zero, (int)place.Left, (int)place.Top, 0, 0, KeepSize | KeepStackingAndFocus);
        SetWindowPos(handle, IntPtr.Zero, 0, 0, (int)place.Width, (int)place.Height, KeepPosition | KeepStackingAndFocus);
        if (place.IsMaximised)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    /// <summary>
    /// For a dialog, call from OnSourceInitialized: opens it where it was closed last time, kept inside the screen; with <paramref name="restoreSize"/> the size
    /// comes back too (a window the musician can resize). Nothing saved, or a place on no screen any more: the window stays where its owner puts it.
    /// </summary>
    public static void RestoreDialog(Window window, WindowPlacementStore store, bool restoreSize)
    {
        WindowPlacement? saved = store.Load();
        List<ScreenArea> screens = ReadScreens();
        if (!WindowPlacement.IsOnAScreen(saved, screens))
        {
            return;
        }

        IntPtr handle = new WindowInteropHelper(window).Handle;
        WindowPlacement place = WindowPlacement.Resolve(saved, screens, saved!.Width, saved.Height, window.MinWidth, window.MinHeight).Place;
        SetWindowPos(handle, IntPtr.Zero, (int)place.Left, (int)place.Top, 0, 0, KeepSize | KeepStackingAndFocus);
        if (restoreSize)
        {
            // A window that sizes itself to its content takes the size the musician gave it from now on.
            window.SizeToContent = SizeToContent.Manual;
            SetWindowPos(handle, IntPtr.Zero, 0, 0, (int)place.Width, (int)place.Height, KeepPosition | KeepStackingAndFocus);
        }
    }

    /// <summary>
    /// Call when the window really closes. A maximised or minimised window keeps its normal place for the next
    /// start; a window minimised after being maximised still counts as maximised.
    /// </summary>
    public static void Save(Window window, WindowPlacementStore store)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        var info = new WindowPlacementInfo { Size = Marshal.SizeOf<WindowPlacementInfo>() };
        if (handle == IntPtr.Zero || !GetWindowPlacement(handle, ref info))
        {
            return;
        }

        bool isMaximised = info.ShowCommand == ShowMaximised
            || (info.ShowCommand == ShowMinimised && (info.Flags & RestoreToMaximisedFlag) != 0);
        PixelRect normal = info.NormalPosition;
        if (info.ShowCommand == ShowNormal && GetWindowRect(handle, out PixelRect current))
        {
            normal = current;
        }
        else
        {
            // Windows gives the normal place of a maximised or minimised window relative to the work area of the main screen.
            PixelPoint offset = WorkAreaOffset();
            normal = new PixelRect { Left = normal.Left + offset.X, Top = normal.Top + offset.Y, Right = normal.Right + offset.X, Bottom = normal.Bottom + offset.Y };
        }

        store.Save(new WindowPlacement(normal.Left, normal.Top, normal.Right - normal.Left, normal.Bottom - normal.Top,
            isMaximised, WindowPlacement.CurrentVersion));
    }

    /// <summary>How far the work area of the main screen starts from the screen's corner (a taskbar at the top or left).</summary>
    private static PixelPoint WorkAreaOffset()
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        IntPtr mainMonitor = MonitorFromPoint(new PixelPoint(), MainMonitorDefault);
        if (!GetMonitorInfoW(mainMonitor, ref info))
        {
            return new PixelPoint();
        }

        return new PixelPoint { X = info.WorkArea.Left - info.Monitor.Left, Y = info.WorkArea.Top - info.Monitor.Top };
    }

    /// <summary>The usable area of every screen in device pixels with its scale, the main screen first.</summary>
    private static List<ScreenArea> ReadScreens()
    {
        var mainScreens = new List<ScreenArea>();
        var otherScreens = new List<ScreenArea>();
        bool Collect(IntPtr monitor, IntPtr deviceContext, IntPtr area, IntPtr data)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfoW(monitor, ref info))
            {
                return true;
            }

            double scale = ReadScale(monitor);
            PixelRect work = info.WorkArea;
            var screen = new ScreenArea(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top, scale);
            (info.Flags == MainMonitorFlag ? mainScreens : otherScreens).Add(screen);
            return true;
        }

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, Collect, IntPtr.Zero);
        mainScreens.AddRange(otherScreens);
        return mainScreens;
    }

    /// <summary>The monitor's own scale (1.0 = 100 %); 1.0 when Windows cannot tell.</summary>
    private static double ReadScale(IntPtr monitor)
    {
        int result = GetDpiForMonitor(monitor, EffectiveDpi, out uint dpiX, out _);
        return result == 0 && dpiX > 0 ? dpiX / NormalDpi : 1.0;
    }
}

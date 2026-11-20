using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>
/// Opens a window where it was closed last time, never larger than the screen and never out of sight, and
/// remembers its size, place and maximised state when it closes (the rules are in Core: WindowPlacement).
/// </summary>
public static class WindowPlacementKeeper
{
    private const uint MainMonitorFlag = 1;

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
    private struct MonitorInfo
    {
        public int Size;
        public PixelRect Monitor;
        public PixelRect WorkArea;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr deviceContext, IntPtr clip, MonitorCallback callback, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);

    /// <summary>Call before the window is shown: sets its size, place and state.</summary>
    public static void Restore(Window window, WindowPlacementStore store)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(window);
        WindowPlacement place = WindowPlacement.Resolve(store.Load(), ReadWorkAreas(dpi.DpiScaleX, dpi.DpiScaleY),
            window.Width, window.Height, window.MinWidth, window.MinHeight);

        window.Width = place.Width;
        window.Height = place.Height;
        if (place.Left != null && place.Top != null)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = place.Left.Value;
            window.Top = place.Top.Value;
        }

        if (place.IsMaximised)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    /// <summary>Call when the window really closes. A maximised or minimised window keeps its normal size for the next start.</summary>
    public static void Save(Window window, WindowPlacementStore store)
    {
        Rect bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.Width, window.Height)
            : window.RestoreBounds;
        if (bounds.IsEmpty)
        {
            return;
        }

        store.Save(new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, window.WindowState == WindowState.Maximized));
    }

    /// <summary>The usable area of every screen in the window's units, the main screen first.</summary>
    private static List<ScreenArea> ReadWorkAreas(double scaleX, double scaleY)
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

            PixelRect work = info.WorkArea;
            var screen = new ScreenArea(work.Left / scaleX, work.Top / scaleY, (work.Right - work.Left) / scaleX, (work.Bottom - work.Top) / scaleY);
            (info.Flags == MainMonitorFlag ? mainScreens : otherScreens).Add(screen);
            return true;
        }

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, Collect, IntPtr.Zero);
        mainScreens.AddRange(otherScreens);
        return mainScreens;
    }
}

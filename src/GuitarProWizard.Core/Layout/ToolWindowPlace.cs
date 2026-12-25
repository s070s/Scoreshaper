using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Layout;

/// <summary>
/// Where a tool window stands: beside the music, on the monitor of the window that opened it, inside that monitor's work area. Places and sizes
/// are device pixels; the gaps are window units, so they are multiplied by the monitor's scale.
/// </summary>
public static class ToolWindowPlace
{
    private const double EdgeGap = 16;
    private const double TopGap = 80;
    private const double HighestShareOfScreen = 0.9;

    /// <summary>The most a tool window is high on this monitor, in window units.</summary>
    public static double MaxHeight(ScreenArea screen) => screen.Height / screen.Scale * HighestShareOfScreen;

    /// <summary>At the right edge of the owner, a little below its top. A maximised owner reaches past the work area, which the limits take back.</summary>
    public static (double Left, double Top) Beside(ScreenArea screen, double ownerRight, double ownerTop, double width, double height)
    {
        double left = Math.Max(screen.Left, Math.Min(ownerRight, screen.Right) - width - (EdgeGap * screen.Scale));
        double top = TopInside(screen, Math.Max(ownerTop, screen.Top) + (TopGap * screen.Scale), height);
        return (left, top);
    }

    /// <summary>The top that keeps the bottom inside the work area; a window higher than it starts at the top.</summary>
    public static double TopInside(ScreenArea screen, double top, double height) => Math.Max(screen.Top, Math.Min(top, screen.Bottom - height));
}

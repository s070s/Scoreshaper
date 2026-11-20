namespace GuitarProWizard.Core.Settings;

/// <summary>The work area of one screen (the part a window can use, without the taskbar), in the window's own units.</summary>
public readonly record struct ScreenArea(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;

    public double Bottom => Top + Height;
}

/// <summary>
/// Where the main window was when it was closed. A null Left or Top means "centre on the screen".
/// A file without these values (or an older app that never saved them) gives the default place.
/// </summary>
public sealed record WindowPlacement(double? Left, double? Top, double Width, double Height, bool IsMaximised)
{
    // At least this much of the window must be on a screen, or the place counts as lost (unplugged monitor).
    private const double MinimumVisibleWidth = 100;
    private const double MinimumVisibleHeight = 40;

    /// <summary>
    /// The place to open the window at: the saved place kept inside the screen it is on, or, when nothing was
    /// saved or the saved place is on no screen any more, the default size (never larger than the first, main
    /// screen) in the centre. The window's minimum size always wins over a small screen.
    /// </summary>
    public static WindowPlacement Resolve(WindowPlacement? saved, IReadOnlyList<ScreenArea> screens,
        double defaultWidth, double defaultHeight, double minimumWidth, double minimumHeight)
    {
        if (screens.Count == 0)
        {
            return new WindowPlacement(null, null, defaultWidth, defaultHeight, false);
        }

        if (saved == null || saved.Left == null || saved.Top == null || !saved.HasUsableSize())
        {
            return Centred(screens[0], defaultWidth, defaultHeight, minimumWidth, minimumHeight);
        }

        ScreenArea? screen = FindScreen(saved, screens);
        if (screen == null)
        {
            return Centred(screens[0], defaultWidth, defaultHeight, minimumWidth, minimumHeight);
        }

        double width = FitSize(saved.Width, screen.Value.Width, minimumWidth);
        double height = FitSize(saved.Height, screen.Value.Height, minimumHeight);
        double left = KeepInside(saved.Left.Value, screen.Value.Left, screen.Value.Right - width);
        double top = KeepInside(saved.Top.Value, screen.Value.Top, screen.Value.Bottom - height);
        return new WindowPlacement(left, top, width, height, saved.IsMaximised);
    }

    private bool HasUsableSize() => double.IsFinite(Width) && double.IsFinite(Height) && Width > 0 && Height > 0;

    private static WindowPlacement Centred(ScreenArea main, double width, double height, double minimumWidth, double minimumHeight) =>
        new(null, null, FitSize(width, main.Width, minimumWidth), FitSize(height, main.Height, minimumHeight), false);

    private static double FitSize(double wanted, double available, double minimum) => Math.Max(minimum, Math.Min(wanted, available));

    private static double KeepInside(double position, double lowest, double highest) =>
        highest < lowest ? lowest : Math.Clamp(position, lowest, highest);

    /// <summary>The screen that shows most of the saved window, or null when no screen shows enough of it.</summary>
    private static ScreenArea? FindScreen(WindowPlacement saved, IReadOnlyList<ScreenArea> screens)
    {
        double left = saved.Left!.Value;
        double top = saved.Top!.Value;
        ScreenArea? best = null;
        double bestArea = 0;
        foreach (ScreenArea screen in screens)
        {
            double visibleWidth = Math.Min(left + saved.Width, screen.Right) - Math.Max(left, screen.Left);
            double visibleHeight = Math.Min(top + saved.Height, screen.Bottom) - Math.Max(top, screen.Top);
            if (visibleWidth < MinimumVisibleWidth || visibleHeight < MinimumVisibleHeight)
            {
                continue;
            }

            if (visibleWidth * visibleHeight > bestArea)
            {
                best = screen;
                bestArea = visibleWidth * visibleHeight;
            }
        }

        return best;
    }
}

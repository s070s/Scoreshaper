namespace GuitarProWizard.Core.Settings;

/// <summary>
/// The work area of one screen (the part a window can use, without the taskbar) in device pixels, and the
/// scale of that screen (1.0 = 100 %, 1.5 = 150 %), which turns the window's units (1/96 inch) into pixels.
/// </summary>
public readonly record struct ScreenArea(double Left, double Top, double Width, double Height, double Scale = 1.0)
{
    public double Right => Left + Width;

    public double Bottom => Top + Height;
}

/// <summary>
/// Where the main window was when it was closed, in device pixels: the place it has when it is not maximised
/// or minimised. Version tells which unit a file was written in; a file from before pixels were used (no
/// Version) counts as "nothing saved". Scale is the scale of the screen the size was taken on; 0 in a file from before it was kept.
/// </summary>
public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool IsMaximised, int Version = 0, double Scale = 0)
{
    public const int CurrentVersion = 2;

    // The main window always opens maximised (owner 2026-12-09), on the screen it was last on; the place that is kept is the size and position it returns to when it is made smaller.
    private const bool StartsMaximised = true;

    // At least this much of the window (in units of 1/96 inch) must be on a screen, or the place counts as
    // lost (an unplugged monitor).
    private const double MinimumVisibleWidth = 100;
    private const double MinimumVisibleHeight = 40;

    /// <summary>The place to open the window at, and the smallest size it may be given on that screen.</summary>
    public sealed record Start(WindowPlacement Place, double MinimumWidth, double MinimumHeight);

    /// <summary>
    /// The place to open the window at (always maximised, on that screen): the saved place kept inside the screen it is on, or, when nothing was
    /// saved or the saved place is on no screen any more, the default size in the centre of the first (main)
    /// screen. The size never exceeds the screen: the window's minimum size (in window units) is lowered to
    /// what the screen offers, so the window is never wider or taller than the screen.
    /// </summary>
    public static Start Resolve(WindowPlacement? saved, IReadOnlyList<ScreenArea> screens,
        double defaultWidth, double defaultHeight, double minimumWidth, double minimumHeight)
    {
        if (screens.Count == 0)
        {
            return new Start(new WindowPlacement(0, 0, defaultWidth, defaultHeight, StartsMaximised, CurrentVersion), minimumWidth, minimumHeight);
        }

        ScreenArea? savedScreen = HasUsablePlace(saved) ? FindScreen(saved!, screens) : null;
        ScreenArea screen = savedScreen ?? screens[0];
        var (effectiveMinimumWidth, effectiveMinimumHeight) = SmallestOn(screen, minimumWidth, minimumHeight);

        if (savedScreen == null)
        {
            double width = FitSize(defaultWidth * screen.Scale, screen.Width, effectiveMinimumWidth * screen.Scale);
            double height = FitSize(defaultHeight * screen.Scale, screen.Height, effectiveMinimumHeight * screen.Scale);
            var centred = new WindowPlacement(screen.Left + (screen.Width - width) / 2, screen.Top + (screen.Height - height) / 2,
                width, height, StartsMaximised, CurrentVersion);
            return new Start(centred, effectiveMinimumWidth, effectiveMinimumHeight);
        }

        // The same size for the eye: on a screen with another scale the window takes more or fewer pixels.
        double pixelFactor = double.IsFinite(saved!.Scale) && saved.Scale > 0 ? screen.Scale / saved.Scale : 1;
        double savedWidth = FitSize(saved.Width * pixelFactor, screen.Width, effectiveMinimumWidth * screen.Scale);
        double savedHeight = FitSize(saved.Height * pixelFactor, screen.Height, effectiveMinimumHeight * screen.Scale);
        double left = KeepInside(saved.Left, screen.Left, screen.Right - savedWidth);
        double top = KeepInside(saved.Top, screen.Top, screen.Bottom - savedHeight);
        var place = new WindowPlacement(left, top, savedWidth, savedHeight, StartsMaximised, CurrentVersion);
        return new Start(place, effectiveMinimumWidth, effectiveMinimumHeight);
    }

    /// <summary>The smallest size a window may be given on a screen: the wished one, lowered to what the screen offers (window units).</summary>
    public static (double Width, double Height) SmallestOn(ScreenArea screen, double minimumWidth, double minimumHeight) =>
        (Math.Min(minimumWidth, screen.Width / screen.Scale), Math.Min(minimumHeight, screen.Height / screen.Scale));

    /// <summary>True when a screen shows enough of the saved place; a dialog opens at a place that is not on a screen any more where its owner is.</summary>
    public static bool IsOnAScreen(WindowPlacement? saved, IReadOnlyList<ScreenArea> screens) =>
        HasUsablePlace(saved) && FindScreen(saved!, screens) != null;

    private static bool HasUsablePlace(WindowPlacement? place) => place != null && place.Version == CurrentVersion
        && double.IsFinite(place.Left) && double.IsFinite(place.Top)
        && double.IsFinite(place.Width) && double.IsFinite(place.Height) && place.Width > 0 && place.Height > 0;

    private static double FitSize(double wanted, double available, double minimum) => Math.Max(minimum, Math.Min(wanted, available));

    private static double KeepInside(double position, double lowest, double highest) =>
        highest < lowest ? lowest : Math.Clamp(position, lowest, highest);

    /// <summary>The screen that shows most of the saved window, or null when no screen shows enough of it.</summary>
    private static ScreenArea? FindScreen(WindowPlacement saved, IReadOnlyList<ScreenArea> screens)
    {
        ScreenArea? best = null;
        double bestArea = 0;
        foreach (ScreenArea screen in screens)
        {
            double visibleWidth = Math.Min(saved.Left + saved.Width, screen.Right) - Math.Max(saved.Left, screen.Left);
            double visibleHeight = Math.Min(saved.Top + saved.Height, screen.Bottom) - Math.Max(saved.Top, screen.Top);
            if (visibleWidth < MinimumVisibleWidth * screen.Scale || visibleHeight < MinimumVisibleHeight * screen.Scale)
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

namespace GuitarProWizard.Core.Settings;

/// <summary>Windows follows the Windows light or dark setting; Light and Dark stay as chosen.</summary>
public enum LookTheme { Windows, Light, Dark }

/// <summary>ScoreShaperBlue is the app's own blue; Windows uses the accent colour of Windows.</summary>
public enum LookColour { ScoreShaperBlue, Windows }

/// <summary>FollowWindows moves things when Windows' animations are on; Off never moves anything.</summary>
public enum LookMotion { FollowWindows, Off }

/// <summary>
/// How the window looks (page Look of All settings). It belongs to the person, not to a preset, so choosing a preset keeps it.
/// Settings files saved before this page existed have no such section and load the defaults.
/// </summary>
public sealed class LookSettings
{
    public LookTheme Theme { get; set; } = LookTheme.Windows;
    public LookColour MainColour { get; set; } = LookColour.ScoreShaperBlue;
    public LookMotion Motion { get; set; } = LookMotion.FollowWindows;
}

/// <summary>A colour as three bytes, so the Core needs no drawing library.</summary>
public readonly record struct Rgb(byte Red, byte Green, byte Blue);

/// <summary>The Windows colours a contrast theme uses in place of the accent colour.</summary>
public enum ContrastRole { Highlight, LinkColour, HighlightText }

/// <summary>What each Look choice means: which theme file, which colour, whether things move. The window only applies these answers.</summary>
public static class LookChoices
{
    /// <summary>The Windows 11 (Fluent) dictionaries of WPF, in PresentationFramework.Fluent under Themes/.</summary>
    public const string FluentHighContrast = "Fluent.HC.xaml";
    public const string FluentLight = "Fluent.Light.xaml";
    public const string FluentDark = "Fluent.Dark.xaml";

    /// <summary>
    /// The accent brushes the app sets under a contrast theme. The three button colours are not among them: the theme's own
    /// table has a readable pair for each state.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, ContrastRole> ContrastBrushes = new Dictionary<string, ContrastRole>
    {
        ["AccentFillColorDefaultBrush"] = ContrastRole.Highlight,
        ["AccentFillColorSecondaryBrush"] = ContrastRole.Highlight,
        ["AccentFillColorTertiaryBrush"] = ContrastRole.Highlight,
        // The highlight colour is made as a ground; text on the window takes the colour Windows keeps for links.
        ["AccentTextFillColorPrimaryBrush"] = ContrastRole.LinkColour,
        ["AccentTextFillColorSecondaryBrush"] = ContrastRole.LinkColour,
        ["AccentTextFillColorTertiaryBrush"] = ContrastRole.LinkColour,
        ["TextOnAccentFillColorPrimaryBrush"] = ContrastRole.HighlightText,
    };

    /// <summary>ScoreShaper blue: the one blue of the logo, in the two strengths that read well on white and on dark grey.</summary>
    public static readonly Rgb BlueOnLight = new(0x00, 0x67, 0xC0);
    public static readonly Rgb BlueOnDark = new(0x4C, 0xC2, 0xFF);

    /// <summary>
    /// How strong the main colour stays on a hovered and on a pressed accent button (the theme uses 0.9 and 0.8; white text on
    /// ScoreShaper blue falls under 4.5:1 at 0.8, so these stay higher).
    /// </summary>
    public const double HoverStrength = 0.94;
    public const double PressedStrength = 0.88;

    /// <summary>
    /// The dictionary for the window now. Each of the three holds every colour; the bare Fluent.xaml of WPF holds none, so it is never named. Under
    /// Windows high contrast the contrast colours show, whatever Theme says.
    /// </summary>
    public static string FluentDictionary(LookTheme theme, bool highContrast, bool windowsIsDark)
    {
        if (highContrast)
        {
            return FluentHighContrast;
        }

        return IsDark(theme, windowsIsDark) ? FluentDark : FluentLight;
    }

    /// <summary>True when the window is dark now: Dark always, Light never, Windows when Windows is.</summary>
    public static bool IsDark(LookTheme theme, bool windowsIsDark) => theme switch
    {
        LookTheme.Light => false,
        LookTheme.Dark => true,
        _ => windowsIsDark,
    };

    /// <summary>The main colour for a light or dark window; null means "use the Windows accent colour".</summary>
    public static Rgb? MainColourFor(LookColour colour, bool isDark) =>
        colour == LookColour.ScoreShaperBlue ? (isDark ? BlueOnDark : BlueOnLight) : null;

    /// <summary>True when the app's own animations (a tip or a toast fading in) run.</summary>
    public static bool AnimationsAreOn(LookMotion motion, bool windowsAnimates) => motion == LookMotion.FollowWindows && windowsAnimates;
}

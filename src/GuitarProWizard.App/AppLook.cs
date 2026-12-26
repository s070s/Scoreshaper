using System.Windows;
using System.Windows.Media;
using GuitarProWizard.Core.Settings;
using Microsoft.Win32;

namespace GuitarProWizard.App;

/// <summary>
/// Puts the Look settings on screen: the theme (by swapping the Fluent dictionary of WPF), the main colour (by overriding the
/// accent brushes the Fluent dictionaries use) and the score colours of the Editor. What each choice means is in
/// LookChoices (Core); this class only applies the answers. Call it on the window's thread.
/// </summary>
internal static class AppLook
{
    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string FluentPackFolder = "pack://application:,,,/PresentationFramework.Fluent;component/Themes/";
    private const double CursorFillOpacity = 0.14;

    /// <summary>
    /// The accent brushes of the Fluent dictionaries that carry the main colour, with the strength each one has there. A brush
    /// in App.xaml cannot take its colour from a DynamicResource (the app does not start), so these are made here from a colour.
    /// The hovered and pressed fills are set for the Windows colour too, so their strength (and the white or black text on them
    /// staying readable) is the same for both choices.
    /// </summary>
    private static readonly (string Key, double Opacity, bool AlsoForWindowsColour)[] AccentBrushes =
    [
        ("AccentFillColorDefaultBrush", 1, false),
        ("AccentFillColorSecondaryBrush", LookChoices.HoverStrength, true),
        ("AccentFillColorTertiaryBrush", LookChoices.PressedStrength, true),
        ("AccentButtonBackground", 1, false),
        ("AccentButtonBackgroundPointerOver", LookChoices.HoverStrength, true),
        ("AccentButtonBackgroundPressed", LookChoices.PressedStrength, true),
        ("AccentTextFillColorPrimaryBrush", 1, false),
        ("AccentTextFillColorSecondaryBrush", 1, false),
        ("AccentTextFillColorTertiaryBrush", 1, false),
    ];

    private static LookSettings current = new();

    /// <summary>Raised after the score colours are set again (the theme, the main colour or the Windows setting changed), so drawn music is drawn again.</summary>
    public static event Action? ScoreColoursChanged;

    /// <summary>True when the app's own animations (a tip or a toast fading in) run.</summary>
    public static bool AnimationsAreOn => LookChoices.AnimationsAreOn(current.Motion, SystemParameters.ClientAreaAnimation);

    /// <summary>True when Windows' apps are set to the dark theme.</summary>
    public static bool WindowsIsDark
    {
        get
        {
            using RegistryKey? personalizeKey = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath);
            return personalizeKey?.GetValue("AppsUseLightTheme") is 0;
        }
    }

    public static bool WindowsAnimates => SystemParameters.ClientAreaAnimation;

    /// <summary>Takes the chosen look and shows it at once in every window.</summary>
    public static void Apply(LookSettings look)
    {
        current = new LookSettings { Theme = look.Theme, MainColour = look.MainColour, Motion = look.Motion };
        Refresh();
    }

    /// <summary>Sets everything again for the look now chosen; also done when the Windows light or dark setting or accent colour changes.</summary>
    public static void Refresh()
    {
        ResourceDictionary resources = Application.Current.Resources;
        // High contrast wins over every Look choice: Windows' own colours show everywhere, as in the piano roll and the notices.
        bool highContrast = SystemParameters.HighContrast;
        bool windowsIsDark = WindowsIsDark;
        bool isDark = LookChoices.IsDark(current.Theme, windowsIsDark);
        UseFluentDictionary(resources, LookChoices.FluentDictionary(current.Theme, highContrast, windowsIsDark));

        Rgb? mainColour = highContrast ? null : LookChoices.MainColourFor(current.MainColour, isDark);
        Color windowsAccent = highContrast ? SystemColors.HighlightColor : isDark ? SystemColors.AccentColorLight2 : SystemColors.AccentColorDark1;
        if (highContrast)
        {
            UseContrastAccentBrushes(resources);
        }
        else
        {
            // Only a contrast theme sets this one; without it the theme's own colour shows.
            resources.Remove("TextOnAccentFillColorPrimaryBrush");
            UseAccentBrushes(resources, mainColour, windowsAccent);
        }

        // Words and check marks on the red and the green ground: window colour on text colour is the pair every contrast theme keeps readable.
        resources["TextOnStatusFillBrush"] = FrozenBrush(highContrast ? SystemColors.WindowColor : isDark ? Colors.Black : Colors.White, 1);

        Color accent = mainColour is { } rgb ? Color.FromRgb(rgb.Red, rgb.Green, rgb.Blue) : windowsAccent;
        if (highContrast)
        {
            UseHighContrastScoreColours(resources, accent);
        }
        else
        {
            UseScoreColours(resources, isDark, accent);
        }

        ScoreColoursChanged?.Invoke();
    }

    /// <summary>Replaces the merged Fluent dictionary (Fluent.Light.xaml, Fluent.Dark.xaml or the contrast colours of Fluent.HC.xaml) when another one is needed.</summary>
    private static void UseFluentDictionary(ResourceDictionary resources, string dictionaryName)
    {
        var source = new Uri(FluentPackFolder + dictionaryName);
        var merged = resources.MergedDictionaries;
        int index = merged.ToList().FindIndex(dictionary => dictionary.Source?.OriginalString.StartsWith(FluentPackFolder, StringComparison.Ordinal) == true);
        if (index < 0 || merged[index].Source == source)
        {
            return;
        }

        merged[index] = new ResourceDictionary { Source = source };
    }

    /// <summary>With a colour the accent brushes of the app are set to it; without one the hovered and pressed fills are set from the Windows accent colour and the others are removed, so the Windows accent colour in the Fluent dictionary shows.</summary>
    private static void UseAccentBrushes(ResourceDictionary resources, Rgb? mainColour, Color windowsAccent)
    {
        foreach ((string key, double opacity, bool alsoForWindowsColour) in AccentBrushes)
        {
            if (mainColour is { } rgb)
            {
                resources[key] = FrozenBrush(Color.FromRgb(rgb.Red, rgb.Green, rgb.Blue), opacity);
            }
            else if (alsoForWindowsColour)
            {
                resources[key] = FrozenBrush(windowsAccent, opacity);
            }
            else
            {
                resources.Remove(key);
            }
        }
    }

    /// <summary>Under a contrast theme the accent brushes take Windows' own colours, and the theme colours the accent buttons.</summary>
    private static void UseContrastAccentBrushes(ResourceDictionary resources)
    {
        foreach ((string key, _, _) in AccentBrushes)
        {
            resources.Remove(key);
        }

        foreach ((string key, ContrastRole role) in LookChoices.ContrastBrushes)
        {
            resources[key] = FrozenBrush(ContrastColourOf(role), 1);
        }
    }

    private static Color ContrastColourOf(ContrastRole role) => role switch
    {
        ContrastRole.LinkColour => SystemColors.HotTrackColor,
        ContrastRole.HighlightText => SystemColors.HighlightTextColor,
        _ => SystemColors.HighlightColor,
    };

    /// <summary>
    /// The theme has no amber and no accent at 14 %, so App.xaml holds each fixed score colour for light and for dark. This
    /// copies the pair that matches the window's light or dark to the plain key and makes the accent brushes from the main colour.
    /// </summary>
    private static void UseScoreColours(ResourceDictionary resources, bool isDark, Color accent)
    {
        string suffix = isDark ? "Dark" : "Light";
        resources["ScoreNoteBrush"] = resources[$"ScoreNote{suffix}Brush"];
        resources["ScoreStaffLineBrush"] = resources[$"ScoreStaffLine{suffix}Brush"];
        resources["ScoreSheetBrush"] = resources[$"ScoreSheet{suffix}Brush"];
        resources["ScoreUnsureBrush"] = resources[$"ScoreUnsure{suffix}Brush"];
        resources["ScorePlayingBrush"] = FrozenBrush(accent, 1);
        resources["ScoreCursorBoxBrush"] = FrozenBrush(accent, 1);
        resources["ScoreCursorFillBrush"] = FrozenBrush(accent, CursorFillOpacity);
    }

    /// <summary>High contrast: the score is drawn with the system's window, text and grey-text colours only.</summary>
    private static void UseHighContrastScoreColours(ResourceDictionary resources, Color accent)
    {
        resources["ScoreNoteBrush"] = FrozenBrush(SystemColors.WindowTextColor, 1);
        resources["ScoreStaffLineBrush"] = FrozenBrush(SystemColors.WindowTextColor, 1);
        resources["ScoreSheetBrush"] = FrozenBrush(SystemColors.WindowColor, 1);
        resources["ScoreUnsureBrush"] = FrozenBrush(SystemColors.GrayTextColor, 1);
        resources["ScorePlayingBrush"] = FrozenBrush(accent, 1);
        resources["ScoreCursorBoxBrush"] = FrozenBrush(accent, 1);
        resources["ScoreCursorFillBrush"] = FrozenBrush(accent, CursorFillOpacity);
    }

    private static SolidColorBrush FrozenBrush(Color color, double opacity)
    {
        var brush = new SolidColorBrush(color) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }
}

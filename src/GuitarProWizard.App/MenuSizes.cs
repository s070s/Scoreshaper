using System.Windows;

namespace GuitarProWizard.App;

/// <summary>Sizes the menu styles take from the screen (App.xaml).</summary>
public static class MenuSizes
{
    // A menu may use most of the screen's height; a longer one scrolls instead of running off the screen.
    private const double ShareOfScreenHeight = 0.85;

    /// <summary>The tallest a menu or submenu gets before it scrolls.</summary>
    public static double MaxHeight => SystemParameters.WorkArea.Height * ShareOfScreenHeight;
}

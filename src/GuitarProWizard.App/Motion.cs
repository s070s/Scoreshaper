using System.Windows;
using System.Windows.Media.Animation;

namespace GuitarProWizard.App;

/// <summary>Windows' short motion times, and no motion at all when Windows turns animations off (Settings, Accessibility, Visual effects) or the Look page says Off.</summary>
internal static class Motion
{
    /// <summary>A fade.</summary>
    public static readonly TimeSpan FadeTime = TimeSpan.FromMilliseconds(83);

    /// <summary>Something that enters (a tip, a toast): 167 ms; 250 ms is the most for bigger things.</summary>
    public static readonly TimeSpan EnterTime = TimeSpan.FromMilliseconds(167);

    public static void FadeIn(UIElement element, TimeSpan time)
    {
        if (!AppLook.AnimationsAreOn)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            return;
        }

        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, time));
    }
}

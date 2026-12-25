using System.Windows;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// The frame of every window that grows with its content: the content scrolls, the buttons (<see cref="Footer"/>) stay under it, and the window is
/// never higher than the owner's screen allows. Its look is in App.xaml.
/// </summary>
public sealed class WindowFrame : ContentControl
{
    public static readonly DependencyProperty FooterProperty = DependencyProperty.Register(nameof(Footer), typeof(object), typeof(WindowFrame));

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    // The XAML reader puts the frame into its window before it fills it, so the window is known here, before it is shown.
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        if (Parent is not Window window)
        {
            return;
        }

        window.SourceInitialized += (sender, eventArgs) => WindowPlacementKeeper.LimitHeight(window, window.Owner);
        window.Loaded += (sender, eventArgs) => KeepOnScreen(window);
    }

    private static void KeepOnScreen(Window window)
    {
        WindowPlacementKeeper.KeepBottomInside(window);
        if (window.ResizeMode == ResizeMode.CanResize)
        {
            // It opened within the limit; from now on the musician sizes it, maximised too.
            window.SizeToContent = SizeToContent.Manual;
            window.ClearValue(MaxHeightProperty);
            return;
        }

        // A window that grows later (a line of text appears) moves up, so its buttons stay on the screen.
        window.SizeChanged += (sender, eventArgs) => WindowPlacementKeeper.KeepBottomInside(window);
    }
}

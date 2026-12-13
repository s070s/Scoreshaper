using System.Windows;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// A place in the window that builds its page the first time it is shown, so the start only builds the page that shows (the Start area).
/// The page keeps living after that, as it did when it was built with the window. Set <see cref="CreatePage"/> before the window shows.
/// </summary>
public sealed class LazyArea : Decorator
{
    static LazyArea()
    {
        // The window's Visibility bindings are first applied when the window is measured, so until then an area must count as hidden:
        // with the usual default (Visible) every area would build its page for the very first layout.
        VisibilityProperty.OverrideMetadata(typeof(LazyArea), new FrameworkPropertyMetadata(Visibility.Collapsed));
    }

    public LazyArea()
    {
        IsVisibleChanged += OnVisibleChanged;
    }

    /// <summary>Makes the page; called once, when the area is shown for the first time.</summary>
    public Func<UIElement>? CreatePage { get; set; }

    /// <summary>The page, or null while it has not been shown yet.</summary>
    public UIElement? Page => Child;

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (IsVisible && Child is null && CreatePage is { } createPage)
        {
            Child = createPage();
        }
    }
}

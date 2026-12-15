using System.Windows;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// Tells the lines of an IconContextMenu whether any line of their menu has an icon: a menu with none (every line is a plain word) drops the empty
/// icon column at the left. The style IconContextMenu turns <see cref="TrackProperty"/> on; the lines read <see cref="HasIconsProperty"/>.
/// </summary>
public static class IconMenus
{
    public static readonly DependencyProperty TrackProperty =
        DependencyProperty.RegisterAttached("Track", typeof(bool), typeof(IconMenus), new PropertyMetadata(false, OnTrackChanged));

    /// <summary>True when at least one line of the menu has an icon (also while it is not known yet), so the icon column stays.</summary>
    public static readonly DependencyProperty HasIconsProperty =
        DependencyProperty.RegisterAttached("HasIcons", typeof(bool), typeof(IconMenus), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetTrack(DependencyObject menu) => (bool)menu.GetValue(TrackProperty);

    public static void SetTrack(DependencyObject menu, bool value) => menu.SetValue(TrackProperty, value);

    public static bool GetHasIcons(DependencyObject menu) => (bool)menu.GetValue(HasIconsProperty);

    public static void SetHasIcons(DependencyObject menu, bool value) => menu.SetValue(HasIconsProperty, value);

    private static void OnTrackChanged(DependencyObject menu, DependencyPropertyChangedEventArgs change)
    {
        if (menu is ContextMenu contextMenu && (bool)change.NewValue)
        {
            // The lines change while the program runs (a track menu), so the answer is worked out each time the menu opens. A line that is not a plain MenuItem
            // or that can be checked or is checked keeps the column (the check mark sits where an icon goes).
            contextMenu.Opened += (sender, eventArgs) => SetHasIcons(contextMenu, NeedsIconColumn(contextMenu.Items));
        }
    }

    /// <summary>True when a line (or a line of a submenu) is not a plain MenuItem, has an icon, can be checked or is checked.</summary>
    private static bool NeedsIconColumn(ItemCollection items)
    {
        foreach (object item in items)
        {
            if (item is Separator)
            {
                continue;
            }

            if (item is not MenuItem line || line.Icon is not null || line.IsCheckable || line.IsChecked || NeedsIconColumn(line.Items))
            {
                return true;
            }
        }

        return false;
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GuitarProWizard.App;

/// <summary>Which row of a list a double click was on. WPF raises it for every part of the list and for the right button too.</summary>
internal static class ClickedRow
{
    /// <summary>The item of the row under a left click; null for a click beside the rows (the scroll bar, the free part) or with another button.</summary>
    public static object? OfLeftClick(ItemsControl list, MouseButtonEventArgs eventArgs) =>
        eventArgs.ChangedButton == MouseButton.Left && eventArgs.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(list, source) is ListBoxItem row
            ? row.DataContext
            : null;
}

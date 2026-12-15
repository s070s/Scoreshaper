using System.Windows;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// Gives the lines of a right-click menu their style and leaves its Separator lines alone. A plain ItemContainerStyle for MenuItem would land on a
/// Separator too, and WPF then throws while the menu opens (a ContextMenu, unlike a MenuItem, does not skip separators for it).
/// </summary>
public sealed class MenuLineStyleSelector : StyleSelector
{
    /// <summary>The style of every MenuItem line.</summary>
    public Style? LineStyle { get; set; }

    public override Style? SelectStyle(object item, DependencyObject container) => container is MenuItem ? LineStyle : null;
}

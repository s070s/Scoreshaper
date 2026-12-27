using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GuitarProWizard.App;

/// <summary>Gives a window that just opened the keyboard: WPF chooses no first control by itself.</summary>
internal static class FirstFocus
{
    /// <summary>The first row of a list or table takes the keyboard; it is not chosen.</summary>
    public static void Row(ItemsControl list)
    {
        list.UpdateLayout();
        if (list.ItemContainerGenerator.ContainerFromIndex(0) is not FrameworkElement row)
        {
            return;
        }

        // A list's line takes the keyboard itself; a table's row hands it to its first cell.
        if (!row.Focusable || !row.Focus())
        {
            row.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }
}

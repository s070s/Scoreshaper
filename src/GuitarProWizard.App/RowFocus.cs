using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.App;

/// <summary>After a row's button removed its row: the same button of the row that took its place (<see cref="GoneButtonFocus.RowAfterRemove"/>) takes the keyboard.</summary>
internal static class RowFocus
{
    public static void AfterRemove(ItemsControl list, int removed, Func<Button, bool> isWanted, Action noRowLeft)
    {
        if (GoneButtonFocus.RowAfterRemove(removed, list.Items.Count) is not { } place)
        {
            noRowLeft();
            return;
        }

        if (list.ItemContainerGenerator.ContainerFromIndex(place) is { } row)
        {
            ButtonsIn(row).FirstOrDefault(isWanted)?.Focus();
        }
    }

    private static IEnumerable<Button> ButtonsIn(DependencyObject parent)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is Button button)
            {
                yield return button;
            }

            foreach (var deeper in ButtonsIn(child))
            {
                yield return deeper;
            }
        }
    }
}

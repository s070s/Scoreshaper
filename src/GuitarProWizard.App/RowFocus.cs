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

        // A virtualized list builds only the rows in view: the row is scrolled there before it is looked for.
        Inside<VirtualizingPanel>(list).FirstOrDefault()?.BringIndexIntoViewPublic(place);
        list.UpdateLayout();
        if (list.ItemContainerGenerator.ContainerFromIndex(place) is { } row)
        {
            Inside<Button>(row).FirstOrDefault(isWanted)?.Focus();
        }
    }

    private static IEnumerable<T> Inside<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T wanted)
            {
                yield return wanted;
            }

            foreach (var deeper in Inside<T>(child))
            {
                yield return deeper;
            }
        }
    }
}

using System.Collections.ObjectModel;

namespace GuitarProWizard.Core.Editing;

/// <summary>Brings a shown list to a wanted list by moving, adding and removing only what differs, so the rows that stay are the same objects (the screen keeps their state).</summary>
public static class ListMerge
{
    /// <summary>
    /// After the call <paramref name="shown"/> holds the wanted items in order: an item that has a same one (<paramref name="isSame"/>) is kept, moved when its place changed and
    /// updated (<paramref name="update"/>: shown item, wanted item); a wanted item without one is added as it is; shown items no longer wanted are removed.
    /// </summary>
    public static void Sync<T>(ObservableCollection<T> shown, IReadOnlyList<T> wanted, Func<T, T, bool> isSame, Action<T, T> update)
    {
        for (int index = 0; index < wanted.Count; index++)
        {
            int found = IndexOfSame(shown, index, wanted[index], isSame);
            if (found < 0)
            {
                shown.Insert(index, wanted[index]);
                continue;
            }

            if (found != index)
            {
                shown.Move(found, index);
            }

            update(shown[index], wanted[index]);
        }

        while (shown.Count > wanted.Count)
        {
            shown.RemoveAt(shown.Count - 1);
        }
    }

    private static int IndexOfSame<T>(ObservableCollection<T> shown, int from, T wantedItem, Func<T, T, bool> isSame)
    {
        for (int index = from; index < shown.Count; index++)
        {
            if (isSame(shown[index], wantedItem))
            {
                return index;
            }
        }

        return -1;
    }
}

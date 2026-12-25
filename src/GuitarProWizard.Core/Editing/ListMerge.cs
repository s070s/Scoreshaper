using System.Collections.ObjectModel;

namespace GuitarProWizard.Core.Editing;

/// <summary>Brings a shown list to a wanted list by moving, adding and removing only what differs, so the rows that stay are the same objects (the screen keeps their state).</summary>
public static class ListMerge
{
    /// <summary>Up to this many added and removed rows are changed one by one, whatever the share.</summary>
    private const int FewChanges = 100;

    /// <summary>
    /// After the call <paramref name="shown"/> holds the wanted items in order: an item with the same key (<paramref name="keyOf"/>) is kept, moved when its place changed and
    /// updated (<paramref name="update"/>: shown item, wanted item); a wanted item without one is added as it is; shown items no longer wanted are removed.
    /// A <see cref="RowCollection{T}"/> where more than half changes is filled anew in one go, so tens of thousands of rows stay quick.
    /// </summary>
    public static void Sync<T>(ObservableCollection<T> shown, IReadOnlyList<T> wanted, Func<T, string> keyOf, Action<T, T> update)
        where T : class
    {
        var rows = new Dictionary<string, T>(shown.Count, StringComparer.Ordinal);
        foreach (var row in shown)
        {
            rows.TryAdd(keyOf(row), row);
        }

        var merged = new List<T>(wanted.Count);
        int kept = 0;
        foreach (var item in wanted)
        {
            if (rows.Remove(keyOf(item), out var row))
            {
                update(row, item);
                merged.Add(row);
                kept++;
                continue;
            }

            merged.Add(item);
        }

        int changes = shown.Count - kept + wanted.Count - kept;
        if (shown is RowCollection<T> all && changes > FewChanges && changes * 2 > Math.Max(shown.Count, wanted.Count))
        {
            all.ReplaceAll(merged);
            return;
        }

        Arrange(shown, merged);
    }

    /// <summary>Removes the rows that are not in <paramref name="merged"/>, then moves and inserts until the two are the same.</summary>
    private static void Arrange<T>(ObservableCollection<T> shown, List<T> merged)
        where T : class
    {
        var stays = new HashSet<T>(merged, ReferenceEqualityComparer.Instance);
        // From the end, so a removal shifts as few rows as possible.
        for (int index = shown.Count - 1; index >= 0; index--)
        {
            if (!stays.Contains(shown[index]))
            {
                shown.RemoveAt(index);
            }
        }

        var present = new HashSet<T>(shown, ReferenceEqualityComparer.Instance);
        for (int index = 0; index < merged.Count; index++)
        {
            Place(shown, index, merged[index], present.Contains(merged[index]));
        }
    }

    private static void Place<T>(ObservableCollection<T> shown, int index, T row, bool isPresent)
        where T : class
    {
        if (index < shown.Count && ReferenceEquals(shown[index], row))
        {
            return;
        }

        if (isPresent)
        {
            shown.Move(shown.IndexOf(row), index);
            return;
        }

        shown.Insert(index, row);
    }
}

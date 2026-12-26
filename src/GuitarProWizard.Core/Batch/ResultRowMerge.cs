namespace GuitarProWizard.Core.Batch;

/// <summary>What the merge of a watch batch needs to know about one row of the results table.</summary>
public interface IResultRow
{
    /// <summary>The song's path inside the songs folder.</summary>
    string File { get; }

    bool IsSongRow { get; }

    bool IsFailed { get; }

    string Group { get; }

    string Part { get; }

    /// <summary>0 on a song row and on a part left out as a repeat.</summary>
    int PartNumber { get; }

    string OriginalBars { get; }

    bool IsExpanded { get; set; }
}

/// <summary>Which songs were open or closed by hand and which row was chosen, so new rows of the same songs can look the same.</summary>
public sealed class RowMemory
{
    /// <summary>True: the song was open. False: it failed and was closed by hand.</summary>
    private readonly Dictionary<string, bool> openSongs = new(StringComparer.OrdinalIgnoreCase);
    private IResultRow? chosenRow;

    /// <param name="earlier">What was noted before; what the rows say now goes before it.</param>
    public static RowMemory Note(IEnumerable<IResultRow> rows, IResultRow? chosen, RowMemory? earlier = null)
    {
        var memory = new RowMemory { chosenRow = chosen ?? earlier?.chosenRow };
        foreach (var (song, isOpen) in earlier?.openSongs ?? [])
        {
            memory.openSongs[song] = isOpen;
        }

        foreach (IResultRow row in rows.Where(row => row.IsSongRow && (row.IsExpanded || row.IsFailed)))
        {
            memory.openSongs[row.File] = row.IsExpanded;
        }

        return memory;
    }

    /// <summary>Opens and closes the new song rows as noted.</summary>
    /// <returns>The new row of the chosen one, or null when its song or part is gone.</returns>
    public TRow? GiveTo<TRow>(IReadOnlyList<TRow> newRows) where TRow : class, IResultRow
    {
        foreach (TRow row in newRows.Where(row => row.IsSongRow))
        {
            // "Closed by hand" only counts for a song that still fails.
            if (openSongs.TryGetValue(row.File, out bool isOpen) && (isOpen || row.IsFailed))
            {
                row.IsExpanded = isOpen;
            }
        }

        return newRows.FirstOrDefault(IsChosen);
    }

    /// <summary>Left-out parts all have the number 0, so their bars tell them apart.</summary>
    private bool IsChosen(IResultRow row) =>
        chosenRow is not null
        && string.Equals(row.File, chosenRow.File, StringComparison.OrdinalIgnoreCase)
        && row.IsSongRow == chosenRow.IsSongRow
        && row.Group == chosenRow.Group
        && row.PartNumber == chosenRow.PartNumber
        && (row.PartNumber != 0 || row.OriginalBars == chosenRow.OriginalBars);
}

/// <summary>
/// Puts the songs of one watch batch into the table of the session: only their rows are taken out and put in, so every other
/// row stays the same object with its open state and its selection. The order is that of a table built from nothing.
/// </summary>
public static class ResultRowMerge
{
    /// <param name="newRows">The rows of the batch: each song row with its part rows after it, in the order of the table.</param>
    /// <param name="chosen">The chosen row, or null.</param>
    /// <returns>The row to choose now: the new row of a replaced chosen row (null when that part is gone), otherwise "chosen" itself.</returns>
    public static TRow? Replace<TRow>(IList<TRow> rows, IReadOnlyList<TRow> newRows, TRow? chosen) where TRow : class, IResultRow
    {
        var songs = newRows.Select(row => row.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var memory = RowMemory.Note(rows.Where(row => songs.Contains(row.File)), chosen);
        TRow? newChoice = memory.GiveTo(newRows);
        TakeOut(rows, songs);
        PutIn(rows, newRows);
        bool isReplaced = chosen is not null && songs.Contains(chosen.File);
        return isReplaced ? newChoice : chosen;
    }

    private static void TakeOut<TRow>(IList<TRow> rows, HashSet<string> songs) where TRow : class, IResultRow
    {
        for (int index = rows.Count - 1; index >= 0; index--)
        {
            if (songs.Contains(rows[index].File))
            {
                rows.RemoveAt(index);
            }
        }
    }

    /// <summary>One pass over the table: the new songs are in table order, so each one goes in after the one before.</summary>
    private static void PutIn<TRow>(IList<TRow> rows, IReadOnlyList<TRow> newRows) where TRow : class, IResultRow
    {
        int position = 0;
        foreach (TRow row in newRows)
        {
            if (row.IsSongRow)
            {
                while (position < rows.Count && !(rows[position].IsSongRow && ComesBefore(row, rows[position])))
                {
                    position++;
                }
            }

            rows.Insert(position, row);
            position++;
        }
    }

    /// <summary>Failed songs first, then by the song's path.</summary>
    private static bool ComesBefore(IResultRow song, IResultRow other)
    {
        if (song.IsFailed != other.IsFailed)
        {
            return song.IsFailed;
        }

        return StringComparer.OrdinalIgnoreCase.Compare(song.File, other.File) < 0;
    }
}

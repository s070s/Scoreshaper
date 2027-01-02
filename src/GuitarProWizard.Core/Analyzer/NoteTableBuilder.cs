namespace GuitarProWizard.Core.Analyzer;

/// <summary>Collects the rows of a <see cref="NoteTable"/> in any order.</summary>
internal sealed class NoteTableBuilder
{
    private static readonly int PropertyCount = Enum.GetValues<NoteProperty>().Length;

    private readonly List<int[]> rows = [];

    public int Count => rows.Count;

    /// <summary>A new row without any value; the number given back stays its number until <see cref="Build"/>.</summary>
    public int Add()
    {
        var row = new int[PropertyCount];
        Array.Fill(row, NoteTable.None);
        rows.Add(row);
        return rows.Count - 1;
    }

    public int this[int row, NoteProperty property]
    {
        get => rows[row][(int)property];
        set => rows[row][(int)property] = value;
    }

    /// <summary>The table, sorted by track, start and pitch; the intervals are filled in here, because they need the sorted rows.</summary>
    public NoteTable Build(NoteTableSong? song = null)
    {
        // OrderBy keeps the order of equal rows, so the same song always gives the same table.
        var sorted = rows.OrderBy(Of(NoteProperty.Track)).ThenBy(Of(NoteProperty.Start)).ThenBy(Of(NoteProperty.Pitch)).ThenBy(Of(NoteProperty.DrumPiece)).ToList();
        var columns = new int[PropertyCount][];
        for (int property = 0; property < PropertyCount; property++)
        {
            columns[property] = new int[sorted.Count];
            for (int row = 0; row < sorted.Count; row++)
            {
                columns[property][row] = sorted[row][property];
            }
        }

        FillIntervals(columns);
        return new NoteTable(columns, song ?? NoteTableSong.Empty);
    }

    private static Func<int[], int> Of(NoteProperty property) => row => row[(int)property];

    /// <summary>From the highest note of one start to the highest note of the next one in the track. Drums and muted notes have no pitch and are passed over.</summary>
    private static void FillIntervals(int[][] columns)
    {
        int[] tracks = columns[(int)NoteProperty.Track];
        int[] starts = columns[(int)NoteProperty.Start];
        int[] pitches = columns[(int)NoteProperty.Pitch];
        int[] intervals = columns[(int)NoteProperty.Interval];
        int before = NoteTable.None;
        for (int row = 0; row < pitches.Length; row++)
        {
            if (row > 0 && tracks[row] != tracks[row - 1])
            {
                before = NoteTable.None;
            }

            bool isHighest = row + 1 == pitches.Length || tracks[row + 1] != tracks[row] || starts[row + 1] != starts[row];
            if (!isHighest || pitches[row] == NoteTable.None)
            {
                continue;
            }

            intervals[row] = before == NoteTable.None ? NoteTable.None : pitches[row] - before;
            before = pitches[row];
        }
    }
}

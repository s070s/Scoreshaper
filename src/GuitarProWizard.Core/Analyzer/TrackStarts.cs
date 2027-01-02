using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>All notes that start together in one track: the rows from <paramref name="First"/> up to before <paramref name="End"/>.</summary>
/// <param name="BeginsLine">True for the first start of a track and after a rest of a whole bar or more: what came before is no neighbour.</param>
internal readonly record struct TrackStart(int First, int End, bool BeginsLine)
{
    /// <summary>The highest note stands for a chord in a melody; the rows are sorted by pitch, so it is the last one.</summary>
    public int Highest => End - 1;
}

internal static class TrackStarts
{
    /// <summary>The starts of every track of the table, in the order of its rows.</summary>
    public static List<TrackStart> Read(NoteTable table)
    {
        var tracks = table.Column(NoteProperty.Track);
        var starts = table.Column(NoteProperty.Start);
        var lengths = table.Column(NoteProperty.Length);
        var found = new List<TrackStart>();
        long soundsUntil = 0;
        for (int first = 0; first < table.RowCount;)
        {
            int end = first + 1;
            while (end < table.RowCount && tracks[end] == tracks[first] && starts[end] == starts[first])
            {
                end++;
            }

            bool isNewTrack = first == 0 || tracks[first - 1] != tracks[first];
            bool beginsLine = isNewTrack || starts[first] - soundsUntil >= MeasureTicks(table, first - 1);
            found.Add(new TrackStart(first, end, beginsLine));
            soundsUntil = isNewTrack ? 0 : soundsUntil;
            for (int row = first; row < end; row++)
            {
                soundsUntil = Math.Max(soundsUntil, (long)starts[row] + lengths[row]);
            }

            first = end;
        }

        return found;
    }

    /// <summary>The length of a full measure at the note.</summary>
    public static int MeasureTicks(NoteTable table, int row)
    {
        var (beats, unit) = NoteTable.MeterOf(table.Value(NoteProperty.Meter, row));
        return beats * MapRuler.TicksPerWhole / unit;
    }
}

/// <summary>For each row of a table the note before and after it: the highest note of the next start in the same line. All notes of a chord have the same neighbours.</summary>
internal sealed class NoteNeighbours
{
    private const int Nobody = -1;

    private readonly int[] before;
    private readonly int[] after;

    public NoteNeighbours(NoteTable table)
    {
        before = new int[table.RowCount];
        after = new int[table.RowCount];
        Array.Fill(before, Nobody);
        Array.Fill(after, Nobody);
        TrackStart earlier = default;
        foreach (var start in TrackStarts.Read(table))
        {
            if (!start.BeginsLine)
            {
                Array.Fill(before, earlier.Highest, start.First, start.End - start.First);
                Array.Fill(after, start.Highest, earlier.First, earlier.End - earlier.First);
            }

            earlier = start;
        }
    }

    /// <summary>The row of the neighbour, or -1.</summary>
    public int RowAt(int row, int offset) => offset < 0 ? before[row] : after[row];
}

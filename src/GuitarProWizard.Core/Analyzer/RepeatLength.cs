namespace GuitarProWizard.Core.Analyzer;

/// <summary>The length after which a track repeats itself in pitch and rhythm.</summary>
/// <param name="Bars">1 to 32, also with half a bar.</param>
/// <param name="Likeness">The share of the notes that stand there again, 0 to 1.</param>
public sealed record RepeatLength(double Bars, double Likeness)
{
    private const int MostHalfBars = 64;
    private const int FewestHalfBars = 2;

    /// <summary>A length counts as good as the best one within this share, so that one bar is not named two.</summary>
    private const double NearlyBest = 0.95;

    /// <summary>With less than half of the notes coming back, nothing repeats.</summary>
    private const double LeastLikeness = 0.5;

    /// <summary>Null when the track does not repeat itself.</summary>
    public static RepeatLength? Of(NoteTable table, int track)
    {
        var rows = Enumerable.Range(0, table.RowCount).Where(row => table.Value(NoteProperty.Track, row) == track).ToList();
        if (rows.Count == 0)
        {
            return null;
        }

        var notes = rows.Select(row => (Start: table.Value(NoteProperty.Start, row), Sound: SoundOf(table, row))).ToHashSet();
        int first = notes.Min(note => note.Start);
        int end = rows.Max(row => table.Value(NoteProperty.Start, row) + table.Value(NoteProperty.Length, row));
        int measure = rows.GroupBy(row => TrackStarts.MeasureTicks(table, row)).MaxBy(group => group.Count())!.Key;

        var found = new List<RepeatLength>();
        for (int halfBars = FewestHalfBars; halfBars <= MostHalfBars; halfBars++)
        {
            int shift = halfBars * measure / 2;
            // The music has to be long enough to come back once in full.
            if (first + (2 * shift) > end)
            {
                break;
            }

            found.Add(new RepeatLength(halfBars / 2.0, LikenessAt(notes, shift, first, end)));
        }

        double best = found.Select(length => length.Likeness).DefaultIfEmpty(0).Max();
        return best < LeastLikeness ? null : found.First(length => length.Likeness >= best * NearlyBest);
    }

    private static int SoundOf(NoteTable table, int row)
    {
        int pitch = table.Value(NoteProperty.Pitch, row);
        return pitch == NoteTable.None ? table.Value(NoteProperty.DrumPiece, row) : pitch;
    }

    /// <summary>The notes that stand again one shift later, against all notes that could.</summary>
    private static double LikenessAt(HashSet<(int Start, int Sound)> notes, int shift, int first, int end)
    {
        int again = 0, earlier = 0, later = 0;
        foreach (var (start, sound) in notes)
        {
            later += start >= first + shift ? 1 : 0;
            if (start + shift >= end)
            {
                continue;
            }

            earlier++;
            // A tuplet's note can stand a tick beside its place.
            again += notes.Contains((start + shift, sound)) || notes.Contains((start + shift + 1, sound)) || notes.Contains((start + shift - 1, sound)) ? 1 : 0;
        }

        return earlier + later == 0 ? 0 : 2.0 * again / (earlier + later);
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>
/// What is wrong in a song and what is only unusual, as two lists. An unusual place can be meant that way, so its words never call it a mistake. Song check
/// shows the same lines.
/// </summary>
public static class SongProblems
{
    /// <summary>A track with fewer notes has no "rest" that a note could be far from.</summary>
    private const int FewestNotes = 20;

    /// <summary>How many usual distances from the middle count as far; the distance has to be an octave as well.</summary>
    private const int FarTimes = 3;

    private const int MostFarInARow = 3;

    /// <summary>In a part that leaps up every bar the high notes belong to it: at most one start in so many may be far.</summary>
    private const int StartsForEachFarNote = 50;

    private const int StartsOnEachSide = 4;

    /// <summary>From p to ff, or from ff to p.</summary>
    private const int JumpSteps = 4;

    /// <summary>Wrong bar lengths, notes outside the range of their instrument, and tracks without a note.</summary>
    public static List<SongCheckProblem> Wrong(Score score) => [.. SongCheck.BarLengths(score), .. SongCheck.OutOfRange(score), .. SongCheck.EmptyTracks(score)];

    /// <summary>Sudden loudness jumps, and single notes far above or below the rest of their track.</summary>
    public static List<SongCheckProblem> Unusual(NoteTable table)
    {
        var tracks = TrackStarts.Read(table).GroupBy(start => table.Value(NoteProperty.Track, start.First)).Select(track => track.ToList()).ToList();
        return [.. tracks.SelectMany(track => LoudnessJumps(table, track).DistinctBy(jump => jump.BarIndex)), .. tracks.SelectMany(track => FarNotes(table, track))];
    }

    private static SongCheckProblem At(NoteTable table, int row, SongCheckKind kind, string detail) =>
        new(kind, table.Value(NoteProperty.Track, row), 0, table.Value(NoteProperty.Bar, row), 0, detail);

    // ----- Loudness -----

    /// <summary>The loudness stays another one from one note to the next. At a section and after a long rest a change is expected.</summary>
    private static IEnumerable<SongCheckProblem> LoudnessJumps(NoteTable table, List<TrackStart> starts)
    {
        const int least = JumpSteps * NoteFilter.VelocityStep;
        int[] loudness = [.. starts.Select(start => Enumerable.Range(start.First, start.End - start.First).Max(row => table.Value(NoteProperty.Loudness, row)))];
        for (int index = StartsOnEachSide; index + StartsOnEachSide <= starts.Count; index++)
        {
            int row = starts[index].First;
            bool isNewPart = starts[index].BeginsLine || table.Value(NoteProperty.Section, row) != table.Value(NoteProperty.Section, starts[index - 1].First);
            if (isNewPart || Math.Abs(loudness[index] - loudness[index - 1]) < least)
            {
                continue;
            }

            int before = Median(loudness[(index - StartsOnEachSide)..index]);
            int after = Median(loudness[index..(index + StartsOnEachSide)]);
            if (Math.Abs(after - before) >= least)
            {
                string place = $"the loudness goes from {LoudnessText(before)} to {LoudnessText(after)} at once";
                yield return At(table, row, SongCheckKind.LoudnessJump, place);
            }
        }
    }

    private static string LoudnessText(int velocity) => PropertyText.ValueOf(NoteProperty.Loudness, velocity, NoteTableSong.Empty);

    // ----- Far notes -----

    private static List<SongCheckProblem> FarNotes(NoteTable table, List<TrackStart> starts)
    {
        var pitched = starts.Where(start => table.Value(NoteProperty.Pitch, start.Highest) != NoteTable.None).ToList();
        int[] pitches = [.. pitched.SelectMany(start => Enumerable.Range(start.First, start.End - start.First))
            .Select(row => table.Value(NoteProperty.Pitch, row)).Where(pitch => pitch != NoteTable.None)];
        if (pitches.Length < FewestNotes)
        {
            return [];
        }

        int middle = Median(pitches);
        int far = Math.Max(MusicLimits.SemitonesPerOctave, (FarTimes * Median([.. pitches.Select(pitch => Math.Abs(pitch - middle))])) + 1);
        int DistanceOf(int row) => table.Value(NoteProperty.Pitch, row) is var pitch and not NoteTable.None ? pitch - middle : 0;

        var found = new List<(int Row, bool IsHigher)>();
        int farStarts = 0;
        for (int first = 0; first < pitched.Count;)
        {
            int next = first;
            var run = new List<int>();
            while (next < pitched.Count && FarRowOf(pitched[next]) is { } row)
            {
                run.Add(row);
                next++;
            }

            farStarts += run.Count;
            if (run.Count is > 0 and <= MostFarInARow)
            {
                found.AddRange(run.Select(row => (row, DistanceOf(row) > 0)));
            }

            first = next + 1;
        }

        int mostFarStarts = Math.Max(1, pitched.Count / StartsForEachFarNote);
        return farStarts > mostFarStarts ? [] : [.. found.Select(note => At(table, note.Row, SongCheckKind.FarNote, FarText(table, note.Row, note.IsHigher)))];

        int? FarRowOf(TrackStart start)
        {
            int row = Enumerable.Range(start.First, start.End - start.First).MaxBy(row => Math.Abs(DistanceOf(row)));
            return Math.Abs(DistanceOf(row)) >= far ? row : null;
        }
    }

    private static string FarText(NoteTable table, int row, bool isHigher)
    {
        string name = PropertyText.ValueOf(NoteProperty.Pitch, table.Value(NoteProperty.Pitch, row), NoteTableSong.Empty);
        return $"{name} is much {(isHigher ? "higher" : "lower")} than most notes of the track";
    }

    private static int Median(int[] values)
    {
        int[] sorted = [.. values.Order()];
        return sorted[sorted.Length / 2];
    }
}

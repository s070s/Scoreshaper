using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A Guitar Pro 7 file stores a bend or whammy bar curve as a start, one middle height held between two times, and an
/// end. Older files may hold longer or other curves, which alphaTab's writer leaves out (more than 4 points) or
/// changes (two different middle heights), and alphaTab reads a pre-bend (a bend that starts raised) back with only its
/// start and end. Such curves are reduced when a song is loaded, so every saved file (.gp and .mid) has the same bends:
/// a curve becomes its start, its peak (the height farthest from the start, from its first to its last time) and its
/// end; a pre-bend that goes past its start or end height in between becomes its start and end.
/// A reduced note bend also gets the form alphaTab leaves alone (no flat start or end, its own places, a named type): every edit finishes its whole bar again,
/// and alphaTab would then cut the curve of notes nobody touched.
/// A .gp3, .gp4 or .gp5 song gets the points of its bends from the bytes of the file, because alphaTab has cut them while it read.
/// </summary>
public static class BendSimplifier
{
    private const int MostPoints = 4;
    private const int FirstMiddle = 1;
    private const int SecondMiddle = 2;

    // An old file counts a quarter tone as 25; the places are alphaTab's own, 0 to 60.
    private const int FileQuarterTone = 25;

    public static void Fix(Score score)
    {
        foreach (var beat in Building.ScoreFacts.AllBeats(score))
        {
            if (beat.WhammyBarPoints != null && !FitsGuitarPro7(beat.WhammyBarPoints))
            {
                var kept = KeyPoints(beat.WhammyBarPoints);
                beat.WhammyBarPoints.Clear();
                beat.MaxWhammyPoint = null;
                beat.MinWhammyPoint = null;
                kept.ForEach(beat.AddWhammyBarPoint);
            }

            foreach (var note in beat.Notes.Where(note => note.BendPoints != null && note.BendPoints.Count > 0))
            {
                if (KeptBend(note.BendPoints!) != null)
                {
                    Reduce(note);
                }
            }
        }
    }

    /// <summary>Like <see cref="Fix(Score)"/>, then every bend of an old Guitar Pro song is made again from its file; null for any other song.</summary>
    internal static void Fix(Score score, OldFileSong? oldSong)
    {
        Fix(score);
        if (oldSong is null)
        {
            return;
        }

        var bent = oldSong.Beats.SelectMany(beat => beat.Notes).Where(entry => entry.Note.HasBend && entry.BendPoints.Count > 1);
        foreach (var entry in bent)
        {
            // Whole quarter tones, as alphaTab reads them.
            entry.Note.BendPoints = [.. entry.BendPoints.Select(point => new BendPoint(point.Offset, point.Value / FileQuarterTone))];
            Reduce(entry.Note);
        }
    }

    /// <summary>Gives a bend that cannot be saved as it is its lasting form: the points and the type alphaTab itself would give them.</summary>
    private static void Reduce(Note note)
    {
        var kept = LastingForm([.. note.BendPoints!]);
        note.BendPoints!.Clear();
        note.MaxBendPoint = null;
        kept.ForEach(note.AddBendPoint);
        note.BendType = TypeOf(kept, note.IsContinuedBend);
    }

    /// <summary>
    /// Flat ends off the whole curve first, then always its start, peak and end (also when the rest would fit: alphaTab cuts such a curve later),
    /// and the flat ends that can stay behind.
    /// </summary>
    private static List<BendPoint> LastingForm(List<BendPoint> points)
    {
        var trimmed = BendGraph.WithoutFlatEnds(points, point => point.Value);
        List<BendPoint> moves = IsPreBendWithOtherMiddle(trimmed) ? [Copy(trimmed[0]), Copy(trimmed[^1])] : KeyPoints(trimmed);
        var kept = BendGraph.WithoutFlatEnds(moves, point => point.Value);

        // A bend and release with one middle point has it twice, as alphaTab writes it.
        if (kept.Count == MostPoints - 1)
        {
            kept.Insert(SecondMiddle, Copy(kept[FirstMiddle]));
        }

        return kept;
    }

    /// <summary>The type alphaTab gives a bend of this form (Note.Finish); four points are always a bend and release here.</summary>
    private static BendType TypeOf(List<BendPoint> points, bool isContinued)
    {
        if (points.Count == MostPoints)
        {
            return BendType.BendRelease;
        }

        double start = points[0].Value;
        double end = points[^1].Value;
        bool isPreBend = start > 0 && !isContinued;
        if (end > start)
        {
            return isPreBend ? BendType.PrebendBend : BendType.Bend;
        }

        if (end < start)
        {
            return isContinued ? BendType.Release : BendType.PrebendRelease;
        }

        return isPreBend ? BendType.Prebend : BendType.Hold;
    }

    /// <summary>
    /// The points a saved file keeps of one bend: flat ends left out first (so a delay or a hold before the move stays where it was), then the rule of a loaded song, and once more
    /// the flat ends, which that rule can leave behind.
    /// </summary>
    internal static List<BendPoint> Reduced(IReadOnlyList<BendPoint> points)
    {
        var trimmed = BendGraph.WithoutFlatEnds(points, point => point.Value);
        return BendGraph.WithoutFlatEnds(KeptBend(trimmed) ?? trimmed, point => point.Value);
    }

    /// <summary>The reduced bend, or null when the bend can be saved as it is.</summary>
    private static List<BendPoint>? KeptBend(IList<BendPoint> points)
    {
        if (IsPreBendWithOtherMiddle(points))
        {
            return [Copy(points[0]), Copy(points[^1])];
        }

        return FitsGuitarPro7(points) ? null : KeyPoints(points);
    }

    /// <summary>A bend that starts raised and goes above or below both its start and end height in between.</summary>
    private static bool IsPreBendWithOtherMiddle(IList<BendPoint> points)
    {
        double start = points[0].Value;
        double end = points[^1].Value;
        bool startsRaised = start != 0;
        return startsRaised && points.Any(point => point.Value > Math.Max(start, end) || point.Value < Math.Min(start, end));
    }

    /// <summary>Up to 3 points always fit; 4 points fit when both middle points have the same height.</summary>
    private static bool FitsGuitarPro7(IList<BendPoint> points) =>
        points.Count < MostPoints || (points.Count == MostPoints && points[FirstMiddle].Value == points[SecondMiddle].Value);

    /// <summary>Start, the first and last point at the peak, and end, in time order.</summary>
    private static List<BendPoint> KeyPoints(IList<BendPoint> points)
    {
        double start = points[0].Value;
        // The peak is the height farthest from the start; between two equally far heights, the higher one.
        double peak = points.Select(point => point.Value)
            .OrderByDescending(value => Math.Abs(value - start))
            .ThenByDescending(value => value)
            .First();
        int firstPeak = IndexOf(points, peak, fromEnd: false);
        int lastPeak = IndexOf(points, peak, fromEnd: true);
        int[] indexes = [0, firstPeak, lastPeak, points.Count - 1];
        return indexes.Distinct().Order().Select(index => Copy(points[index])).ToList();
    }

    private static BendPoint Copy(BendPoint point) => new(point.Offset, point.Value);

    private static int IndexOf(IList<BendPoint> points, double value, bool fromEnd)
    {
        var order = fromEnd ? Enumerable.Range(0, points.Count).Reverse() : Enumerable.Range(0, points.Count);
        return order.First(index => points[index].Value == value);
    }
}

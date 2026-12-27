using System.Globalization;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A Guitar Pro 7 file stores a bend or whammy bar curve as a start, one middle height held between two times, and an
/// end. Older files may hold longer or other curves, which alphaTab's writer leaves out (more than 4 points) or
/// changes (two different middle heights), and alphaTab reads a pre-bend (a bend that starts raised) back with only its
/// start and end. Such curves are reduced when a song is loaded, so every saved file (.gp and .mid) has the same bends:
/// a curve becomes its start, its peak (the height farthest from the start, from its first to its last time) and its
/// end; a pre-bend that dips below both, or goes above both and ends lower than it began, becomes its start and end.
/// A reduced note bend also gets the form alphaTab leaves alone (no flat start or end, its own places, a named type): every edit finishes its whole bar again,
/// and alphaTab would then cut the curve of notes nobody touched.
/// A .gp3, .gp4 or .gp5 song gets the points of its bends from the bytes of the file, because alphaTab has cut them while it read.
/// </summary>
public static class BendSimplifier
{
    private const int MostPoints = 4;
    private const int FirstMiddle = 1;
    private const int SecondMiddle = 2;
    private const double EndOfNote = BendPoint.MaxPosition;

    // An old file counts a quarter tone as 25; the places are alphaTab's own, 0 to 60.
    private const int FileQuarterTone = 25;

    /// <summary>
    /// alphaTab keeps whammy heights only in whole quarter tones, so the middle of a straight move of one quarter tone falls onto one of its ends
    /// and looks like a corner. Where the text of a Guitar Pro 6 to 8 file has its middle truly between the ends, only the start and the end stay.
    /// </summary>
    internal static void StraightenSmallWhammies(Score score, string? scoreText)
    {
        if (scoreText is null || !scoreText.Contains("Whammy", StringComparison.Ordinal) || GpifPlayingTimesFixer.RootOf(scoreText) is not { } root)
        {
            return;
        }

        foreach (var (beat, element) in GpifPlayingTimesFixer.BeatsOf(score, root))
        {
            if (beat.WhammyBarPoints is { Count: > 2 } && IsSmallStraightMove(element))
            {
                KeepStartAndEnd(beat);
            }
        }
    }

    private static bool IsSmallStraightMove(XElement beat)
    {
        if (WhammyHeight(beat, "origin") is not { } start || WhammyHeight(beat, "middle") is not { } middle
            || WhammyHeight(beat, "destination") is not { } end)
        {
            return false;
        }

        bool isQuarterToneApart = Math.Abs(end - start) == FileQuarterTone;
        return isQuarterToneApart && middle > Math.Min(start, end) && middle < Math.Max(start, end);
    }

    /// <summary>A height as the file writes it, in the beat's Whammy element or in its properties (older files); null when it has none.</summary>
    private static double? WhammyHeight(XElement beat, string place)
    {
        string property = $"WhammyBar{char.ToUpperInvariant(place[0])}{place[1..]}Value";
        string? written = beat.Element("Whammy")?.Attribute($"{place}Value")?.Value
            ?? beat.Element("Properties")?.Elements("Property")
                .FirstOrDefault(found => found.Attribute("name")?.Value == property)?.Element("Float")?.Value;
        return double.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out double height) ? height : null;
    }

    private static void KeepStartAndEnd(Beat beat)
    {
        var points = beat.WhammyBarPoints!;
        List<BendPoint> ends = [Copy(points[0]), Copy(points[^1])];
        points.Clear();
        beat.MaxWhammyPoint = null;
        beat.MinWhammyPoint = null;
        ends.ForEach(beat.AddWhammyBarPoint);
        // The next finish names the move again.
        beat.WhammyBarType = WhammyType.Custom;
    }

    public static void Fix(Score score) => Fix(score, isOldFile: false);

    private static void Fix(Score score, bool isOldFile)
    {
        foreach (var beat in Building.ScoreFacts.AllBeats(score))
        {
            // First of all: every step below, the sound and the piano roll take the points to be in time order.
            PutInTimeOrder(beat.WhammyBarPoints);
            foreach (var note in beat.Notes)
            {
                PutInTimeOrder(note.BendPoints);
            }

            // Newer Guitar Pro files hold curves that fit, with their own flat starts: those stay as they are.
            if (beat.WhammyBarPoints is { Count: > 0 } whammy && (isOldFile || !FitsGuitarPro7(whammy)))
            {
                ReduceWhammy(beat);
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
    internal static void Fix(Score score, OldFileSong? oldSong, bool isOldFile)
    {
        Fix(score, isOldFile);
        if (oldSong is null)
        {
            return;
        }

        var bent = oldSong.Beats.SelectMany(beat => beat.Notes).Where(entry => entry.Note.HasBend && entry.BendPoints.Count > 1);
        foreach (var entry in bent)
        {
            // Whole quarter tones, as alphaTab reads them.
            entry.Note.BendPoints = [.. entry.BendPoints.Select(point => new BendPoint(point.Offset, point.Value / FileQuarterTone))];
            PutInTimeOrder(entry.Note.BendPoints);
            Reduce(entry.Note);
        }
    }

    /// <summary>
    /// Some Guitar Pro 7 and 8 files end a curve before its middle. A point then moves to the place of the one before it, and such a last
    /// point to the end of the note. No height changes and nothing is sorted, so the last point still says how the note ends.
    /// </summary>
    private static void PutInTimeOrder(IList<BendPoint>? points)
    {
        if (points is null || points.Count < 2)
        {
            return;
        }

        for (int index = 1; index < points.Count - 1; index++)
        {
            points[index].Offset = Math.Max(points[index].Offset, points[index - 1].Offset);
        }

        if (points[^1].Offset < points[^2].Offset)
        {
            points[^1].Offset = EndOfNote;
        }
    }

    /// <summary>
    /// The same form for a whammy bar curve: without the flat start and end, which alphaTab would cut together with the place where the move
    /// begins, then its start, peak and end.
    /// </summary>
    private static void ReduceWhammy(Beat beat)
    {
        List<BendPoint> points = [.. beat.WhammyBarPoints!];
        var trimmed = BendGraph.WithoutFlatEnds(points, point => point.Value);
        var kept = IsHeldTurn(trimmed) ? trimmed : BendGraph.WithoutFlatEnds(KeyPoints(trimmed), point => point.Value);
        // The kept points are some of the old ones, so the same number means the same curve.
        if (kept.Count == points.Count)
        {
            return;
        }

        beat.WhammyBarPoints!.Clear();
        beat.MaxWhammyPoint = null;
        beat.MinWhammyPoint = null;
        kept.ForEach(beat.AddWhammyBarPoint);
    }

    /// <summary>A move that is held in the middle and then turns back is Guitar Pro 7's own form, which the Whammy bar window writes: it stays whole.</summary>
    private static bool IsHeldTurn(List<BendPoint> points) =>
        points.Count == MostPoints && points[FirstMiddle].Value == points[SecondMiddle].Value
        && (points[FirstMiddle].Value - points[0].Value) * (points[^1].Value - points[SecondMiddle].Value) < 0;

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
        List<BendPoint> moves = LosesItsMiddle(trimmed) ? [Copy(trimmed[0]), Copy(trimmed[^1])] : BendKeyPoints(trimmed);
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
        if (LosesItsMiddle(points))
        {
            return [Copy(points[0]), Copy(points[^1])];
        }

        return FitsGuitarPro7(points) ? null : BendKeyPoints(points);
    }

    /// <summary>
    /// A bend that starts raised and whose middle alphaTab cuts: it dips below both its start and end height, or rises above both and ends lower
    /// than it began. One that rises above both and ends at least as high stays.
    /// </summary>
    private static bool LosesItsMiddle(IList<BendPoint> points)
    {
        double start = points[0].Value;
        double end = points[^1].Value;
        bool startsRaised = start != 0;
        bool rises = points.Any(point => point.Value > Math.Max(start, end));
        bool dips = points.Any(point => point.Value < Math.Min(start, end));
        return startsRaised && (rises ? end < start : dips);
    }

    /// <summary>
    /// The key points of a note's bend. One that starts raised, rises above both ends and does not end lower keeps its highest point, also when a dip
    /// lies farther from the start: alphaTab would cut the dip.
    /// </summary>
    private static List<BendPoint> BendKeyPoints(IList<BendPoint> points)
    {
        double start = points[0].Value;
        double end = points[^1].Value;
        bool keepsTheRise = start != 0 && end >= start && points.Any(point => point.Value > end);
        return keepsTheRise ? KeyPoints([.. points.Where(point => point.Value >= start)]) : KeyPoints(points);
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

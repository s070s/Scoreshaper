using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>A scale tool's rule for one pitch, and which pitches are notes of its scale.</summary>
internal sealed record ScaleBendRule(Func<int, int> NewPitch, Func<int, bool> IsInScale);

/// <summary>
/// The height a bend needs after its note moved by a scale rule. A bent note has two pitches, the fretted one and the one it reaches: a height that
/// reaches a note of the scale becomes the distance from the new fretted pitch to what the rule makes of that note. The points between keep their share,
/// so a drawn curve, a pre-bend and a release keep their shape. The whole bend keeps its height when the fretted note or the highest point is outside the
/// scale, when the highest point is a quarter tone, when a new height would be below 0 and when it goes below the note.
/// </summary>
internal static class BendInScale
{
    /// <summary>The new heights of a Guitar Pro bend (quarter tones), or null when the bend stays.</summary>
    public static double[]? Points(IReadOnlyList<double> heights, int oldPitch, int newPitch, ScaleBendRule rule)
    {
        const int QuarterTonesPerSemitone = 2;
        return Heights(heights, heights, QuarterTonesPerSemitone, oldPitch, newPitch, rule);
    }

    /// <summary>The same for an exact curve. A vibrato stays; only the highest, first, last and held values are pitches the curve rests on.</summary>
    public static List<PitchWheelPoint>? Wheel(IReadOnlyList<PitchWheelPoint> points, int oldPitch, int newPitch, ScaleBendRule rule)
    {
        if (points.Count == 0 || RollCurves.Swings(points))
        {
            return null;
        }

        var values = points.Select(point => (double)point.Value).ToList();
        var held = values.Zip(values.Skip(1)).Where(pair => pair.First == pair.Second).Select(pair => pair.First);
        var resting = held.Append(values[0]).Append(values[^1]).Append(values.Max()).ToList();
        var heights = Heights(values, resting, RollCurves.SemitoneWheel, oldPitch, newPitch, rule);
        return heights is null ? null : points.Select((point, index) => point with { Value = (int)Math.Min(heights[index], NotePerformance.MaxWheel) }).ToList();
    }

    private static double[]? Heights(
        IReadOnlyList<double> heights, IReadOnlyList<double> resting, int semitone, int oldPitch, int newPitch, ScaleBendRule rule)
    {
        double highest = heights.Max();
        if (highest <= 0 || heights.Min() < 0 || !rule.IsInScale(oldPitch))
        {
            return null;
        }

        // Old height to new height, for the heights that reach a note of the scale.
        var known = new SortedDictionary<double, double> { [0] = 0 };
        foreach (double height in resting.Where(height => height % semitone == 0))
        {
            int reached = oldPitch + (int)(height / semitone);
            if (!rule.IsInScale(reached))
            {
                continue;
            }

            double moved = (double)(rule.NewPitch(reached) - newPitch) * semitone;
            if (moved < 0)
            {
                return null;
            }

            known[height] = moved;
        }

        if (!known.ContainsKey(highest))
        {
            return null;
        }

        var result = heights.Select(height => Between(known, height)).ToArray();
        return result.SequenceEqual(heights) ? null : result;
    }

    /// <summary>The new height of an old one that lies between two known ones, at the same share of the way.</summary>
    private static double Between(SortedDictionary<double, double> known, double height)
    {
        double below = known.Keys.Last(key => key <= height);
        double above = known.Keys.First(key => key >= height);
        if (below == above)
        {
            return known[below];
        }

        double share = (height - below) / (above - below);
        return Math.Round(known[below] + (share * (known[above] - known[below])), MidpointRounding.AwayFromZero);
    }
}

/// <summary>The new bend of one note: its Guitar Pro heights, its exact curve, or both; null stays as it is.</summary>
internal sealed record NewBend(Note Note, double[]? Points, List<PitchWheelPoint>? Wheel)
{
    /// <summary>What the note's bend becomes when the note moves to <paramref name="newPitch"/>, or null when nothing of it changes.</summary>
    public static NewBend? Of(Note note, int newPitch, ScaleBendRule rule)
    {
        int oldPitch = (int)note.RealValue;
        var points = note.BendPoints is { Count: > 0 } bend
            ? BendInScale.Points(bend.Select(point => point.Value).ToList(), oldPitch, newPitch, rule)
            : null;
        var curve = NotePerformances.Get(note) is { } values ? BendInScale.Wheel(values.Wheel, oldPitch, newPitch, rule) : null;
        return points is null && curve is null ? null : new NewBend(note, points, curve);
    }

    /// <summary>Whether the bend grows past the track's bend limit; a bend that was that high before and does not grow is left to it.</summary>
    public bool IsTooHigh()
    {
        int limit = RollBendLimits.OfTrack(Note.Beat.Voice.Bar.Staff.Track.Name).UpSemitones;
        bool pointsTooHigh = Points is not null && Points.Max() > Math.Max(limit * 2, Note.BendPoints!.Max(point => point.Value));
        bool curveTooHigh = Wheel is not null
            && Wheel.Max(point => point.Value) > Math.Max(limit * RollCurves.SemitoneWheel, NotePerformances.Get(Note)!.Wheel.Max(point => point.Value));
        return pointsTooHigh || curveTooHigh;
    }

    public void Write()
    {
        if (Wheel is not null)
        {
            NotePerformances.Set(Note, NotePerformances.Get(Note)! with { PitchWheel = Wheel });
        }

        if (Points is null)
        {
            return;
        }

        if (Points.All(height => height == 0))
        {
            BendSlideExclusion.ClearGuitarProBend(Note);
            return;
        }

        for (int index = 0; index < Points.Length; index++)
        {
            Note.BendPoints![index].Value = Points[index];
        }
    }
}

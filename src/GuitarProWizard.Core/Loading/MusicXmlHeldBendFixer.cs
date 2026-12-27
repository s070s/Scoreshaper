using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MusicXML says what a bend does from where it stands: a tied note that holds a bend has no step at all, and one that lets it down has a release only.
/// alphaTab starts every bend at the fret, so a tied note gets the height at which the bend before it ends.
/// </summary>
internal static class MusicXmlHeldBendFixer
{
    public static void Fix(Score score)
    {
        // In reading order, so a bend held over three notes is carried on.
        var tied = Building.ScoreFacts.AllNotes(score).Where(note => note.IsTieDestination)
            .OrderBy(note => note.Beat.Voice.Bar.Index).ThenBy(note => note.Beat.DisplayStart);
        foreach (var note in tied)
        {
            if (HeightBefore(note) is { } height && height > 0)
            {
                GoOnFrom(note, height);
            }
        }
    }

    /// <summary>Where the last bend of the notes this one is tied from ends, in quarter tones; null when none of them bends.</summary>
    public static double? HeightBefore(Note note)
    {
        var seen = new HashSet<Note> { note };
        for (var earlier = note.TieOrigin; earlier is not null && seen.Add(earlier); earlier = earlier.TieOrigin)
        {
            if (earlier.BendPoints is { Count: > 0 } points)
            {
                return points.OrderBy(point => point.Offset).Last().Value;
            }
        }

        return null;
    }

    /// <summary>Raises the note's own bend so that it starts at <paramref name="height"/>; a note without one is held there.</summary>
    private static void GoOnFrom(Note note, double height)
    {
        List<BendPoint> own = note.BendPoints?.OrderBy(point => point.Offset).ToList() ?? [];
        List<BendPoint> raised = own.Count == 0
            ? [new BendPoint(0, height), new BendPoint(BendPoint.MaxPosition, height)]
            : [.. own.Select(point => new BendPoint(point.Offset, Math.Max(0, point.Value + height - own[0].Value)))];
        note.BendPoints?.Clear();
        note.MaxBendPoint = null;
        raised.ForEach(note.AddBendPoint);
        note.BendType = TypeOf(raised);
    }

    private static BendType TypeOf(List<BendPoint> points)
    {
        double change = points[^1].Value - points[0].Value;
        if (points.Count > 2)
        {
            return BendType.Custom;
        }

        return change > 0 ? BendType.Bend : change < 0 ? BendType.Release : BendType.Hold;
    }
}

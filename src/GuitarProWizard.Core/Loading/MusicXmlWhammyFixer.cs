using System.Globalization;
using System.Xml.Linq;
using AlphaTab.Model;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MusicXML writes a move of the whammy bar as a bend with the mark "with bar" and a negative height for a dive. alphaTab's reader knows neither and reads a
/// bend upwards. It also leaves the string up when the way back is written as a release by 0.
/// </summary>
internal static class MusicXmlWhammyFixer
{
    private const double QuarterTonesPerSemitone = 2;

    /// <summary>One bend element of the file: its height in quarter tones, with the sign of the file.</summary>
    private sealed record Step(double Height, bool IsPreBend, bool IsRelease, bool IsWithBar);

    /// <summary>True when a note has both kinds: its bend stays then, and the move of the bar is left out.</summary>
    public static bool HasBothKinds(XElement note)
    {
        var steps = StepsOf(note);
        return steps.Any(step => step.IsWithBar) && steps.Any(step => !step.IsWithBar);
    }

    /// <param name="note">The note as alphaTab read it.</param>
    /// <param name="fileNote">The same note in the file.</param>
    public static void Fix(Note note, XElement fileNote)
    {
        var steps = StepsOf(fileNote);
        var bends = steps.Where(step => !step.IsWithBar).ToList();
        bool isOnlyBar = steps.Count > 0 && bends.Count == 0;
        bool hasReleaseByNothing = bends.Any(step => step.IsRelease && step.Height == 0);
        if (isOnlyBar)
        {
            RemoveBend(note);
            AddWhammy(note.Beat, PointsOf(steps));
            return;
        }

        if (bends.Count < steps.Count || hasReleaseByNothing)
        {
            RemoveBend(note);
            // A bend of a string only goes up, whatever sign the file writes.
            PointsOf([.. bends.Select(step => step with { Height = Math.Abs(step.Height) })]).ForEach(note.AddBendPoint);
        }
    }

    private static List<Step> StepsOf(XElement note) => note.Descendants()
        .Where(element => element.Name.LocalName == "bend" && Child(element, "bend-alter") is not null)
        .Select(bend => new Step(
            HeightOf(Child(bend, "bend-alter")!), Child(bend, "pre-bend") is not null, Child(bend, "release") is not null, Child(bend, "with-bar") is not null))
        .ToList();

    private static double HeightOf(XElement alter) =>
        double.TryParse(alter.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double semitones) ? Math.Round(semitones * QuarterTonesPerSemitone) : 0;

    /// <summary>The points of one note, spread over it the way alphaTab spreads those of a bend.</summary>
    private static List<BendPoint> PointsOf(List<Step> steps)
    {
        double length = (double)BendPoint.MaxPosition / Math.Max(1, steps.Count);
        double offset = 0;
        double height = 0;
        bool isFirst = true;
        var points = new List<BendPoint>();
        foreach (var step in steps)
        {
            if (step.IsPreBend)
            {
                // The string or the bar is there before the note sounds; a later pre-bend only takes its share of the time.
                if (isFirst)
                {
                    height += step.Height;
                    points.Add(new BendPoint(offset, height));
                    points.Add(new BendPoint(offset + length, height));
                }
            }
            else if (step.IsRelease)
            {
                height = isFirst ? step.Height : height;
                points.Add(new BendPoint(offset, height));
                height = TowardsRest(height, Math.Abs(step.Height));
                points.Add(new BendPoint(offset + length, height));
            }
            else
            {
                points.Add(new BendPoint(offset, height));
                height += step.Height;
                points.Add(new BendPoint(offset + length, height));
            }

            offset += length;
            isFirst = false;
        }

        return points;
    }

    /// <summary>A release goes back by its size, never past the rest; a release by 0 goes all the way back.</summary>
    private static double TowardsRest(double height, double size) =>
        size == 0 ? 0 : Math.Sign(height) * Math.Max(0, Math.Abs(height) - size);

    private static void RemoveBend(Note note)
    {
        note.BendPoints?.Clear();
        note.MaxBendPoint = null;
        note.BendType = BendType.None;
    }

    private static void AddWhammy(Beat beat, List<BendPoint> points)
    {
        // A beat has one bar: of the notes of a chord the first one says how it moves.
        if (!beat.HasWhammyBar)
        {
            points.ForEach(beat.AddWhammyBarPoint);
        }
    }
}

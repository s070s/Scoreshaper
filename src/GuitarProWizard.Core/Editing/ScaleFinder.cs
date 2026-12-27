using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>One scale that suits some notes: the scale on its root, the share of the notes inside it (0 to 1) and the share of the notes that are its root (0 to 1).</summary>
public sealed record ScaleFit(ScaleChoice Choice, double Share, double RootShare)
{
    /// <summary>"A Natural Minor": the root as the Fretboard pane's root list names it, then the scale's name.</summary>
    public string Name => $"{KeyNames.PitchClassName(Choice.Root, false)} {Choice.Scale.Name}";

    /// <summary>"100%".</summary>
    public string ShareText => $"{Math.Round(Share * 100)}%";

    /// <summary>The line of the list: "A Natural Minor (100% of the notes)".</summary>
    public string Label => $"{Name} ({ShareText} of the notes)";

    /// <summary>What a screen reader reads for the line.</summary>
    public override string ToString() => Label;
}

/// <summary>
/// Finds the scales that suit some notes (Tools, Harmony, Find scale of selection). Every scale of the catalog (the built-in scales and "My scales", not the chromatic one that
/// holds every note) is tried on each of the 12 roots. The best fit is the scale with the largest share of the notes inside it, where a scale with more than seven tones
/// stands lower, because it holds more notes by itself (so a line with a smaller number can stand above one with a larger number); of those, the one whose root is the most-used note;
/// of those, the one with fewer notes (the tighter scale); then the catalog's order and the lower root. This one weighs the selected notes themselves, once for each note.
/// </summary>
public static class ScaleFinder
{
    public const int MostFits = 5;

    private const int UsualTones = 7;

    // Each tone above seven costs a twentieth (5 of 100) of the notes: a bigger scale catches passing notes by its size alone.
    private const int NotesPerExtraToneCost = 20;

    /// <summary>The sounding pitches of the selected notes (a drum hit and a dead note have none), lowest first; none when nothing pitched is selected.</summary>
    public static IReadOnlyList<int> SelectedPitches(EditorScreen screen)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        return problem.Length > 0 ? [] : [.. notes.Where(note => !note.IsPercussion && !note.IsDead).Select(MusicReader.SoundingPitch).Order()];
    }

    /// <summary>
    /// The scale made of exactly the notes of the pitches (the Fretboard pane's "Selected notes"): its root is the lowest pitch's note, and every other note of the pitches is a
    /// note of the scale. Null when there are no pitches.
    /// </summary>
    public static ScaleChoice? ScaleOfNotes(IReadOnlyList<int> pitches)
    {
        if (pitches.Count == 0)
        {
            return null;
        }

        int root = KeyNames.Modulo(pitches.Min(), MusicLimits.SemitonesPerOctave);
        int mask = pitches.Aggregate(0, (soFar, pitch) => soFar | (1 << KeyNames.Modulo(pitch - root, MusicLimits.SemitonesPerOctave)));
        return ScaleTable.TryCustom(mask, out var scale) ? new ScaleChoice(scale, root) : null;
    }

    /// <summary>The best <paramref name="count"/> scales for the pitches, the best first; none when there are no pitches.</summary>
    public static IReadOnlyList<ScaleFit> Best(IReadOnlyList<int> pitches, int count = MostFits)
    {
        if (pitches.Count == 0)
        {
            return [];
        }

        var timesPlayed = new int[MusicLimits.SemitonesPerOctave];
        foreach (int pitch in pitches)
        {
            timesPlayed[KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave)]++;
        }

        var scales = ScaleCatalog.Names.Select(ScaleCatalog.Find).OfType<Scale>().Where(scale => scale.Intervals.Count < MusicLimits.SemitonesPerOctave).ToList();
        var fits = new List<(ScaleFit Fit, int Order)>();
        for (int order = 0; order < scales.Count; order++)
        {
            for (int root = 0; root < MusicLimits.SemitonesPerOctave; root++)
            {
                fits.Add((FitOf(scales[order], root, timesPlayed, pitches.Count), order));
            }
        }

        return [.. fits
            .OrderByDescending(entry => SortScore(entry.Fit, pitches.Count))
            .ThenByDescending(entry => entry.Fit.RootShare)
            .ThenBy(entry => entry.Fit.Choice.Scale.Intervals.Count)
            .ThenBy(entry => entry.Order)
            .ThenBy(entry => entry.Fit.Choice.Root)
            .Take(count)
            .Select(entry => entry.Fit)];
    }

    /// <summary>The share of the notes less the cost of the extra tones, in whole numbers so that rounding never decides between two equal lines.</summary>
    private static int SortScore(ScaleFit fit, int total)
    {
        int inside = (int)Math.Round(fit.Share * total);
        int extraTones = Math.Max(0, fit.Choice.Scale.Intervals.Count - UsualTones);
        return (NotesPerExtraToneCost * inside) - (extraTones * total);
    }

    private static ScaleFit FitOf(Scale scale, int root, int[] timesPlayed, int total)
    {
        int inside = Enumerable.Range(0, MusicLimits.SemitonesPerOctave).Where(pitchClass => scale.Contains(root, pitchClass)).Sum(pitchClass => timesPlayed[pitchClass]);
        return new ScaleFit(new ScaleChoice(scale, root), inside / (double)total, timesPlayed[root] / (double)total);
    }
}

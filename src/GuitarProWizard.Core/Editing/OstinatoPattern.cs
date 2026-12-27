using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The notes of an ostinato: a motif (written in the key, with the key's note as the chord root) repeated from the start of each bar to its end (cut at the
/// bar line, a motif shorter than the bar repeats inside it), and moved in each bar by the scale steps that lead from the key's note to the bar's chord root
/// (<see cref="DiatonicStep"/>; a chord root outside the scale counts as the scale note below it; a chord root in the upper half of the scale is reached
/// downwards, so the motif stays near where it was written). A bar without a chord keeps the motif as written.
/// </summary>
public static class OstinatoPattern
{
    /// <summary>The scale steps the motif moves for a chord on this root in this key, from -(half the scale) to +(half the scale).</summary>
    public static int StepsTo(int chordRoot, ScaleChoice key)
    {
        int above = ((chordRoot - key.Root) % 12 + 12) % 12;
        var intervals = key.Scale.Intervals;
        int degree = intervals.Count(interval => interval <= above) - 1;
        return degree * 2 <= intervals.Count ? degree : degree - intervals.Count;
    }

    /// <summary>The pattern over the bars (their lengths in ticks), one chord (or null) for each bar.</summary>
    public static PatternNotes Build(PatternNotes motif, IReadOnlyList<int> barTicks, IReadOnlyList<ChordSpec?> chords, ScaleChoice key)
    {
        // A motif without length would repeat for ever.
        if (motif.LengthTicks <= 0)
        {
            throw new ArgumentException("The motif has no length.", nameof(motif));
        }

        var steps = new List<PatternStep>();
        int barStart = 0;
        for (int bar = 0; bar < barTicks.Count; bar++)
        {
            int moved = chords[bar] is { } chord ? StepsTo(chord.Root, key) : 0;
            for (int repeat = 0; repeat * motif.LengthTicks < barTicks[bar]; repeat++)
            {
                AddRepeat(steps, motif, barStart, barTicks[bar], repeat * motif.LengthTicks, step => Move(step, key, moved));
            }

            barStart += barTicks[bar];
        }

        return new PatternNotes(barTicks.Sum(), false, key.Root, key.Scale.Name, steps);
    }

    private static void AddRepeat(List<PatternStep> steps, PatternNotes motif, int barStart, int barLength, int offset, Func<PatternStep, PatternStep> move)
    {
        foreach (var step in motif.Steps.Where(step => offset + step.Start < barLength))
        {
            var moved = move(step);
            steps.Add(moved with { Start = barStart + offset + step.Start, Length = Math.Min(step.Length, barLength - offset - step.Start) });
        }
    }

    private static PatternStep Move(PatternStep step, ScaleChoice key, int scaleSteps) =>
        // No step keeps a note outside the scale as it was written.
        scaleSteps == 0 ? step : step.Moved(pitch => DiatonicStep.Step(pitch, key, scaleSteps, OutsideDirection.Up));
}

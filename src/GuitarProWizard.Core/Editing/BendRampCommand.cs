using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A ramp of bend amount over the selected notes (the pitch bend twin of <see cref="RampVelocityCommand"/>): the first note (in time) gets the start
/// amount and the last the end amount, in cents (100 = a semitone, negative = down), and the notes between follow the curve by their place in time, so a
/// chord shares one value. Influence (0-100 percent) blends the ramp with the bend amount each note has now (the highest swing of its pitch-wheel
/// curve): 0 leaves the notes, 100 gives the pure ramp, 50 the mean. A note that has a curve keeps its shape and is scaled to the new amount (an
/// amount of 0 takes the curve off); a note without one gets a bend that reaches the amount in the middle of the note and holds it. The curves are
/// exact MIDI values (<see cref="NotePerformances"/>); a Guitar Pro save rounds them and warns once. Pitch and rhythm are never touched, so no beat can
/// be skipped. Undo puts every note's earlier values back.
/// </summary>
public sealed class BendRampCommand(IReadOnlyList<SelectedItem> items, int startCents, int endCents, RampCurve curve, int influencePercent) : IEditCommand
{
    public const int LargestCents = BendSettings.HighestRange * BendSettings.CentsPerSemitone;
    private const int PercentBase = 100;

    private readonly PerformanceChanges changes = new();

    public string Description => "Pitch bend ramp";

    public EditResult Apply(Score score)
    {
        if (Math.Abs(startCents) > LargestCents || Math.Abs(endCents) > LargestCents)
        {
            return EditResult.Refused($"The bend amounts are -{LargestCents} to {LargestCents} cents.");
        }

        if (influencePercent is < 0 or > PercentBase)
        {
            return EditResult.Refused($"Influence is 0 to {PercentBase} percent.");
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        double first = VelocityNotes.StartOf(notes[0]);
        double span = VelocityNotes.StartOf(notes[^1]) - first;
        changes.Clear();
        foreach (var note in notes)
        {
            double position = span > 0 ? (VelocityNotes.StartOf(note) - first) / span : 0;
            double ramp = startCents + ((endCents - startCents) * VelocityNotes.Shape(curve, position));
            WriteNote(note, ramp, NotePerformances.Get(note) ?? new NotePerformance());
        }

        return changes.Any ? EditResult.Done(changes.Bars) : EditResult.Refused("No selected note changes with this ramp.");
    }

    public void Undo(Score score) => changes.Undo();

    private void WriteNote(Note note, double rampCents, NotePerformance now)
    {
        int currentPeak = SwingOf(now.Wheel);
        double nowCents = (double)currentPeak * BendSettings.CentsPerSemitone / BendCurve.WheelPerSemitone;
        double blended = (rampCents * influencePercent / PercentBase) + (nowCents * (PercentBase - influencePercent) / PercentBase);
        int target = Math.Clamp((int)Math.Round(blended * BendCurve.WheelPerSemitone / BendSettings.CentsPerSemitone, MidpointRounding.AwayFromZero), NotePerformance.MinWheel, NotePerformance.MaxWheel);

        var points = currentPeak == 0 ? NewBend(now, note, target) : ScaledCurve(now.Wheel, currentPeak, target);
        if (!now.Wheel.SequenceEqual(points))
        {
            changes.Write(note, now with { PitchWheel = points });
        }
    }

    /// <summary>The value of the curve's point that is farthest from the centre (0 for no curve).</summary>
    private static int SwingOf(IReadOnlyList<PitchWheelPoint> wheel) => wheel.Count == 0 ? 0 : wheel.MaxBy(point => Math.Abs(point.Value))!.Value;

    private static IReadOnlyList<PitchWheelPoint> NewBend(NotePerformance now, Note note, int target)
    {
        if (target == 0)
        {
            return [];
        }

        int length = now.LengthTicks ?? (int)note.Beat.DisplayDuration;
        return [new PitchWheelPoint(0, 0), new PitchWheelPoint(length / 2, target)];
    }

    private static IReadOnlyList<PitchWheelPoint> ScaledCurve(IReadOnlyList<PitchWheelPoint> wheel, int currentPeak, int target) =>
        target == 0
            ? []
            : [.. wheel.Select(point => point with { Value = Math.Clamp((int)Math.Round((double)point.Value * target / currentPeak, MidpointRounding.AwayFromZero), NotePerformance.MinWheel, NotePerformance.MaxWheel) })];
}

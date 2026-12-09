using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Mirrors the intervals of the selected notes around an axis pitch. Chromatic: a note n semitones above the axis goes n semitones
/// below it. Diatonic (a <paramref name="scale"/> is given): a note n scale steps above the axis goes n scale steps below it; the axis
/// and a note outside the scale first move to a scale note in the stated direction (<see cref="DiatonicStep.Snap"/>). Every new pitch is
/// worked out from the original pitches, so a chord inverts note by note and the rhythm stays.
/// </summary>
public sealed class InvertIntervalsCommand(IReadOnlyList<SelectedItem> items, int axis, ScaleChoice? scale, OutsideDirection outside) : RemapNotesCommand(items)
{
    public override string Description => "Invert intervals";

    protected override string NothingChangesSentence => "No selected note changes with this axis.";

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => Melodic.Invert((int)note.RealValue, axis, scale, outside)).ToList();
}

/// <summary>What the melodic tools (Invert, Reverse Pitch Only, and the ones that follow) share.</summary>
public static class Melodic
{
    /// <summary>The group of the melodic tools in the Tools menus.</summary>
    public const string Group = "Melodic";

    /// <summary>The pitch mirrored around the axis; chromatic when <paramref name="scale"/> is null, else by scale steps.</summary>
    public static int Invert(int pitch, int axis, ScaleChoice? scale, OutsideDirection outside)
    {
        if (scale is not { } choice)
        {
            return (2 * axis) - pitch;
        }

        int axisNote = DiatonicStep.Snap(axis, choice, outside);
        int pitchNote = DiatonicStep.Snap(pitch, choice, outside);
        return DiatonicStep.Step(axisNote, choice, -ScaleStepsBetween(axisNote, pitchNote, choice), outside);
    }

    /// <summary>How many scale steps the scale note <paramref name="to"/> is above (positive) or below (negative) the scale note <paramref name="from"/>.</summary>
    private static int ScaleStepsBetween(int from, int to, ScaleChoice choice)
    {
        int low = Math.Min(from, to);
        int high = Math.Max(from, to);
        int steps = Enumerable.Range(low + 1, high - low).Count(pitch => choice.Scale.Contains(choice.Root, pitch));
        return to >= from ? steps : -steps;
    }
}

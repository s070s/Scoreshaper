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

/// <summary>
/// What the commands that hand the selected pitches round over the rhythm that stays share: each voice of each staff is a row of units
/// (a beat with its selected notes, a chord is one unit) and unit n gets the pitches of unit <see cref="SourceUnit"/>. A unit and its
/// source that hold a different number of selected notes keep their pitches (the notes of a beat are never added or removed).
/// </summary>
public abstract class UnitPitchesCommand(IReadOnlyList<SelectedItem> items) : RemapNotesCommand(items)
{
    private readonly Dictionary<Note, int> handed = [];

    /// <summary>The 0-based unit whose pitches unit <paramref name="index"/> gets, of <paramref name="count"/> units in the voice.</summary>
    protected abstract int SourceUnit(int index, int count);

    protected override void Prepare(Dictionary<Beat, List<Note>> notesByBeat)
    {
        handed.Clear();
        var voices = notesByBeat.GroupBy(entry => (entry.Key.Voice.Bar.Staff, entry.Key.Voice.Index));
        foreach (var voice in voices)
        {
            var units = voice.OrderBy(entry => entry.Key.Voice.Bar.Index).ThenBy(entry => entry.Key.Index)
                .Select(entry => entry.Value.OrderBy(note => note.RealValue).ToList()).ToList();
            for (int index = 0; index < units.Count; index++)
            {
                var source = units[SourceUnit(index, units.Count)];
                for (int position = 0; position < units[index].Count && source.Count == units[index].Count; position++)
                {
                    handed[units[index][position]] = (int)source[position].RealValue;
                }
            }
        }
    }

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => handed.GetValueOrDefault(note, (int)note.RealValue)).ToList();
}

/// <summary>
/// Writes the selected pitches in the reverse order onto the rhythm that stays: the first selected beat gets the pitches of the last,
/// the second those of the one before it, and so on, so a chord moves as one unit.
/// </summary>
public sealed class ReversePitchesCommand(IReadOnlyList<SelectedItem> items) : UnitPitchesCommand(items)
{
    public override string Description => "Reverse pitches";

    protected override string NothingChangesSentence => "No selected note changes when the pitches are reversed.";

    protected override int SourceUnit(int index, int count) => count - 1 - index;
}

/// <summary>
/// Rotates the selected pitches over the rhythm that stays: with 1 place the last pitch becomes the first and every other pitch moves one
/// beat later; a negative number rotates the other way, and more places than beats wrap round. A chord moves as one unit.
/// </summary>
public sealed class RotatePitchesCommand(IReadOnlyList<SelectedItem> items, int places) : UnitPitchesCommand(items)
{
    public override string Description => $"Rotate pitches by {places}";

    protected override string NothingChangesSentence => "No selected note changes with this rotation.";

    protected override int SourceUnit(int index, int count) => (((index - places) % count) + count) % count;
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

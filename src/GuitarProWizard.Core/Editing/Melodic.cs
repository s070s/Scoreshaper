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
/// Writes the selected pitches in the reverse order onto the rhythm that stays: the first selected beat gets the pitches of the last,
/// the second those of the one before it, and so on, so a chord moves as one unit. Each voice of each staff is reversed on its own. A
/// beat and its mirror beat that hold a different number of selected notes keep their pitches (the notes of a beat are never added or removed).
/// </summary>
public sealed class ReversePitchesCommand(IReadOnlyList<SelectedItem> items) : RemapNotesCommand(items)
{
    private readonly Dictionary<Note, int> mirrored = [];

    public override string Description => "Reverse pitches";

    protected override string NothingChangesSentence => "No selected note changes when the pitches are reversed.";

    protected override void Prepare(Dictionary<Beat, List<Note>> notesByBeat)
    {
        mirrored.Clear();
        var voices = notesByBeat.GroupBy(entry => (entry.Key.Voice.Bar.Staff, entry.Key.Voice.Index));
        foreach (var voice in voices)
        {
            var units = voice.OrderBy(entry => entry.Key.Voice.Bar.Index).ThenBy(entry => entry.Key.Index)
                .Select(entry => entry.Value.OrderBy(note => note.RealValue).ToList()).ToList();
            for (int index = 0; index < units.Count; index++)
            {
                var mirror = units[units.Count - 1 - index];
                for (int position = 0; position < units[index].Count && mirror.Count == units[index].Count; position++)
                {
                    mirrored[units[index][position]] = (int)mirror[position].RealValue;
                }
            }
        }
    }

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => mirrored.GetValueOrDefault(note, (int)note.RealValue)).ToList();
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

using AlphaTab.Model;
using GuitarProWizard.Core.Music;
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
    public override string Description => "Mirror pitches";

    protected override string NothingChangesSentence => "No selected note changes with this axis.";

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => Melodic.Invert((int)note.RealValue, axis, scale, outside)).ToList();
}

/// <summary>
/// What the commands that hand the selected pitches round over the rhythm that stays share: each voice of each staff is a row of units
/// (a beat with its selected notes, a chord is one unit) and unit n gets the pitches of unit <see cref="SourceUnit"/>. A unit and its
/// source with the same number of selected notes swap pitch for pitch; with a different number the unit's selected notes are taken out and
/// the source's pitches put in on free strings (as Chord builder does), so every pitch moves exactly once. A beat that cannot take them
/// (a tied note to take out, no string for a pitch, one pitch twice on a track without strings) is skipped whole and named in the result's message.
/// </summary>
public abstract class UnitPitchesCommand(IReadOnlyList<SelectedItem> items) : RemapNotesCommand(items)
{
    private readonly Dictionary<Note, int> handed = [];
    private readonly List<(Beat Beat, List<Note> Selected, List<int> Pitches)> resizing = [];

    /// <summary>The 0-based unit whose pitches unit <paramref name="index"/> gets, of <paramref name="count"/> units in the voice.</summary>
    protected abstract int SourceUnit(int index, int count);

    protected override void Prepare(Dictionary<Beat, List<Note>> notesByBeat)
    {
        handed.Clear();
        resizing.Clear();
        var voices = notesByBeat.GroupBy(entry => (entry.Key.Voice.Bar.Staff, entry.Key.Voice.Index));
        foreach (var voice in voices)
        {
            var units = voice.OrderBy(entry => entry.Key.Voice.Bar.Index).ThenBy(entry => entry.Key.Index)
                .Select(entry => (Beat: entry.Key, Notes: entry.Value.OrderBy(note => note.RealValue).ToList())).ToList();
            for (int index = 0; index < units.Count; index++)
            {
                var source = units[SourceUnit(index, units.Count)].Notes;
                var target = units[index];
                if (source.Count != target.Notes.Count)
                {
                    resizing.Add((target.Beat, target.Notes, source.Select(note => (int)note.RealValue).ToList()));
                    continue;
                }

                for (int position = 0; position < target.Notes.Count; position++)
                {
                    handed[target.Notes[position]] = (int)source[position].RealValue;
                }
            }
        }
    }

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => handed.GetValueOrDefault(note, (int)note.RealValue)).ToList();

    private protected override List<BeatChange> PlanResizedBeats(List<Beat> skipped)
    {
        var changes = new List<BeatChange>();
        foreach (var (beat, selected, pitches) in resizing)
        {
            var change = PlanResize(beat, selected, pitches);
            if (change is null)
            {
                skipped.Add(beat);
            }
            else
            {
                changes.Add(change);
            }
        }

        return changes;
    }

    /// <summary>What the beat gets, or null when it cannot take it (a drum hit, a tied note to take out, a pitch with no playable string or there twice).</summary>
    private BeatChange? PlanResize(Beat beat, List<Note> selected, List<int> pitches)
    {
        var staff = beat.Voice.Bar.Staff;
        bool isPlayable = !staff.IsPercussion && selected.All(ChordWriting.IsRemovable)
            && pitches.All(pitch => pitch >= MusicLimits.LowestMidiNumber && pitch <= MusicLimits.HighestMidiNumber);
        if (!isPlayable)
        {
            return null;
        }

        if (!staff.IsStringed)
        {
            return PlanPitchedResize(beat, selected, pitches);
        }

        var kept = beat.Notes.Except(selected).Select(note => (int)note.String).ToHashSet();
        var strings = StaffPitch.ChooseStrings(staff, pitches, kept, StaffPitch.HandPositionBefore(beat));
        if (strings.Any(stringNumber => stringNumber is null))
        {
            return null;
        }

        var places = pitches.Select((pitch, index) => new ChordPlace(pitch, strings[index]!.Value, StaffPitch.FretFor(staff, strings[index]!.Value, pitch))).ToList();
        return new BeatChange(beat, selected, places);
    }

    /// <summary>On a track without strings the new notes are named by their pitch, and a chord has each pitch once.</summary>
    private BeatChange? PlanPitchedResize(Beat beat, List<Note> selected, List<int> pitches)
    {
        var after = beat.Notes.Except(selected).Select(note => (int)note.RealValue).Concat(pitches).ToList();
        if (after.Distinct().Count() < after.Count)
        {
            EqualNoteBeats.Add(beat);
            return null;
        }

        return new BeatChange(beat, selected, [.. pitches.Select(pitch => new ChordPlace(pitch, 0, 0))]);
    }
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

/// <summary>What the melodic tools (Invert, Reverse pitch only, and the ones that follow) share.</summary>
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

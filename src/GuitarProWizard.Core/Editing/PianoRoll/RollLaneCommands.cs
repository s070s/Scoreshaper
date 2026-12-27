using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Pastes copied velocities (FR-K19) onto the selected notes: the notes in time order get the copied values in their order, and when there are more
/// notes than values the values start again. The values are exact MIDI velocities, so a Guitar Pro save rounds them to the nearest dynamics mark with
/// its one warning; a MIDI file keeps them. One undo step that puts every note's earlier values back (<see cref="VelocityCommand"/>).
/// </summary>
public sealed class PasteLaneValuesCommand(IReadOnlyList<SelectedItem> items, IReadOnlyList<int> values) : VelocityCommand(items)
{
    public override string Description => "Paste lane values";

    protected override string NothingChangesSentence => "The selected notes have these values already.";

    protected override IReadOnlyList<int> NewVelocities(IReadOnlyList<Note> notes) =>
        [.. notes.Select((_, index) => values[index % values.Count])];
}

/// <summary>
/// Marks the selected notes as Guitar Pro ghost notes (FR-L02), which sound soft and are written in brackets, or takes the mark away. Every part of a tie
/// changes, so a held note stands in brackets as a whole. A ghost note is the song's own note setting, so a Guitar Pro save keeps it. Nothing but the mark changes; one undo step puts the beats back as they were.
/// </summary>
public sealed class RollGhostNoteCommand(IReadOnlyList<SelectedItem> items, bool isOn) : NoteEffectCommand(items)
{
    public override string Description => isOn ? "Set ghost note" : "Remove ghost note";

    protected override string NothingChangesSentence => isOn ? "The selected notes are ghost notes already." : "The selected notes are not ghost notes.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes) =>
        notes.SelectMany(SkipRules.TieOf).All(note => note.IsGhost == isOn) ? EffectPlan.Already : EffectPlan.Write;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes.SelectMany(SkipRules.TieOf))
        {
            note.IsGhost = isOn;
        }
    }

    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) => notes.SelectMany(SkipRules.TieOf).Select(part => part.Beat);
}

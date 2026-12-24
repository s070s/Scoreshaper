using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Clear exact playback: the selected notes lose the exact MIDI values that move their sound off the written grid (<see cref="NotePerformance"/>): the start offset
/// (Humanize, Strum and the roll's drags write it), the sound length and the velocity, so they start where they are written, last as long as they are written and
/// play at the velocity their dynamic gives. The pitch-wheel points and the keyswitch of a note are not timing or velocity, so they stay. A note without such
/// values is left alone; a run that changes no note is refused with a sentence. Undo puts every note's earlier values back.
/// </summary>
public sealed class ClearPlaybackCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private readonly PerformanceChanges changes = new();

    public string Description => "Clear exact playback";

    public EditResult Apply(Score score)
    {
        if (items.Count == 0)
        {
            return EditResult.Refused(RollOperationSupport.NoneSelected);
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        changes.Clear();
        foreach (var note in notes)
        {
            var now = NotePerformances.Get(note);
            if (now is not null)
            {
                changes.Write(note, now with { Velocity = null, OffsetTicks = 0, LengthTicks = null, SwingTicks = 0 });
            }
        }

        return changes.Any ? EditResult.Done(changes.Bars) : EditResult.Refused("The selected notes have no exact playback values to clear.");
    }

    public void Undo(Score score) => changes.Undo();
}

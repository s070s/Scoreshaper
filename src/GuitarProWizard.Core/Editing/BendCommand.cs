using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Gives every selected note the pitch-wheel curve of the bend settings (<see cref="BendCurve"/>), over the note's whole sound (a tied note counts with the notes tied to it), as its exact MIDI values
/// (<see cref="NotePerformances"/>): a MIDI save and a drag hold the curve exactly, a Guitar Pro save rounds it to a bend or a vibrato and warns once.
/// Pitch, string and rhythm are never touched, so no beat can be skipped. A note that has the same curve already is left alone. Undo puts every
/// note's earlier values back.
/// </summary>
public sealed class BendCommand(IReadOnlyList<SelectedItem> items, BendSettings settings) : IEditCommand
{
    private readonly CurveChanges changes = new();

    public string Description => "Bend and vibrato";

    public EditResult Apply(Score score)
    {
        string problem = settings.Problem();
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        problem = VelocityNotes.CollectPitched(score, items, out var notes, out string skipped);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        changes.Clear();
        foreach (var note in notes)
        {
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            int length = NoteLength.SoundTicks(note);
            var points = BendCurve.Points(settings, length);
            if (!now.Wheel.SequenceEqual(points))
            {
                changes.Write(note, now with { PitchWheel = points });
            }
        }

        return changes.Any ? changes.Done(skipped) : EditResult.Refused("The selected notes have this bend already.");
    }

    public void Undo(Score score) => changes.Undo();
}

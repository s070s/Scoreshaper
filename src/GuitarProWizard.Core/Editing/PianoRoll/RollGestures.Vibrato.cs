namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Draw vibrato by pulling up (FR-G01) in the Select tool: a press on the amber line above a selected note and a drag up. The higher the pointer goes the deeper the
/// vibrato (<see cref="RollVibratoHandle.DepthOf"/>); the status line names the depth while it is dragged, and the release adds the vibrato to every selected note as one
/// undo step, with the shape, speed and fade of <see cref="VibratoSettings"/>. A press on a note, a click without a drag, and a drum staff do nothing of the kind.
/// </summary>
public sealed partial class RollGestures
{
    private IReadOnlyList<SelectedItem> vibratoItems = [];
    private int vibratoDepth;

    /// <summary>
    /// The shape, speed and fade of the vibrato a pull adds; its depth comes from the pull. The App sets the ones the Vibrato settings tool last kept
    /// (<see cref="RollCurveTools.VibratoOf"/>); until then the sine, 4 swings in a beat and no fade.
    /// </summary>
    public RollVibratoSettings VibratoSettings { get; set; } = RollVibratoSettings.Default;

    /// <summary>A press with the Select tool on the line above a selected note starts the pull. False when the press is on a note or on no line.</summary>
    private bool StartVibrato()
    {
        if (pressedOnDrums || pressHit.Note is not null || RollVibratoHandle.At(Model, View, Selection, pressX, pressY) is null)
        {
            return false;
        }

        vibratoItems = [.. Selection.Select(Model.Find).OfType<RollNote>().Where(note => !note.IsFaint && !note.IsGrace).Select(note => note.Item)];
        vibratoDepth = 0;
        dragKind = DragKind.Vibrato;
        return true;
    }

    private void UpdateVibratoDrag(double y) => vibratoDepth = RollVibratoHandle.DepthOf(pressY - y, View, CurveLimit);

    private string VibratoStatus() => vibratoDepth == 0 ? "" : $"Vibrato {vibratoDepth} cents";

    private RollVibratoEdit? VibratoResult() =>
        vibratoDepth == 0 ? null : new RollVibratoEdit(new RollVibratoCommand(vibratoItems, VibratoSettings with { DepthCents = vibratoDepth }, CurveLimit));
}

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Which lines of the roll's note menu make no sense on a drum track (BR-GC18): the pitch-curve tools (a drum hit has no pitch curve, see
/// <see cref="RollCurveCommand.DrumRefusal"/>) and the techniques only a string has. The menu greys them out, as it does the Curve points line.
/// </summary>
public static class RollDrumMenu
{
    private static readonly HashSet<EditorAction> GreyedOnDrums =
    [
        EditorAction.RemoveBends, EditorAction.BentToPlain, EditorAction.CopyCurve, EditorAction.RampNote, EditorAction.ApplyBendPreset,
        EditorAction.TensionCurve, EditorAction.VibratoQuick, EditorAction.VibratoSettings, EditorAction.DeleteVibrato,
        EditorAction.NaturalHarmonic, EditorAction.OtherHarmonics, EditorAction.RollTapping, EditorAction.PickStroke, EditorAction.SlapAndPop,
    ];

    /// <summary>
    /// The tool the roll uses when <paramref name="chosen"/> is the saved one: on a drum track the Pencil in place of Point, Stamp, Cut and Brush, which work on
    /// pitches and pitch curves only. With the rows folded to a scale a point's height cannot be turned into a bend, so Select takes the place of Point.
    /// The saved tool is not changed, so it is back on a pitched, unfolded track.
    /// </summary>
    public static RollTool ToolOn(RollTool chosen, bool isDrumTrack, bool isFolded = false)
    {
        if (isDrumTrack && chosen is RollTool.Point or RollTool.Stamp or RollTool.Cut or RollTool.Brush)
        {
            return RollTool.Pencil;
        }

        return isFolded && chosen == RollTool.Point ? RollTool.Select : chosen;
    }

    /// <summary>True when the note menu's line for <paramref name="action"/> is greyed out on a drum track.</summary>
    public static bool IsGreyedOut(EditorAction? action, bool isDrumTrack) => isDrumTrack && action is { } known && GreyedOnDrums.Contains(known);
}

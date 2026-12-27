namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What the track in the roll is, as far as its menu cares.</summary>
public enum RollTrackKind
{
    Drums,
    Strings,
    Neither,
}

/// <summary>
/// Which lines of the roll's note menu make no sense on the track (BR-GC18): on a drum track the pitch-curve tools (a drum hit has no pitch curve, see
/// <see cref="RollCurveCommand.DrumRefusal"/>), the guitar techniques, accents, trills, the tools that change a pitch and Tie to next; on every track without
/// strings the lines only a string has.
/// The menu greys them out, as it does the Curve points line.
/// </summary>
public static class RollDrumMenu
{
    private static readonly HashSet<EditorAction> NeedsStrings =
    [
        EditorAction.ChangeStringUp, EditorAction.ChangeStringDown, EditorAction.MoveToString, EditorAction.SetFret,
        EditorAction.HammerPullOff, EditorAction.PalmMute, EditorAction.LetRing, EditorAction.DeadNote,
        EditorAction.NaturalHarmonic, EditorAction.OtherHarmonics, EditorAction.RollTapping, EditorAction.RollTrill,
        EditorAction.PickStroke, EditorAction.SlapAndPop,
    ];

    private static readonly HashSet<EditorAction> RefusedByDrums =
    [
        .. NeedsStrings,
        EditorAction.RemoveBends, EditorAction.BentToPlain, EditorAction.CopyCurve, EditorAction.RampNote, EditorAction.ApplyBendPreset,
        EditorAction.TensionCurve, EditorAction.VibratoQuick, EditorAction.VibratoSettings, EditorAction.DeleteVibrato,
        EditorAction.RollTremoloPicking, EditorAction.RollAccent, EditorAction.RollStaccato,
        EditorAction.SetPitch, EditorAction.BuildChord, EditorAction.FlipUpsideDown, EditorAction.AddGraceNote,
        EditorAction.Harmonize, EditorAction.ChordProgression, EditorAction.HearStampChord, EditorAction.TieToNext,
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

    /// <summary>True when the note menu's line for <paramref name="action"/> is greyed out on such a track.</summary>
    public static bool IsGreyedOut(EditorAction? action, RollTrackKind track)
    {
        if (action is not { } known)
        {
            return false;
        }

        return track switch
        {
            RollTrackKind.Drums => RefusedByDrums.Contains(known),
            RollTrackKind.Neither => NeedsStrings.Contains(known),
            _ => false,
        };
    }

    /// <summary>Whether the roll's menu shows the Editor's line as usable: one the Editor has switched off stays off.</summary>
    public static bool IsLineOn(MenuEntry entry, RollTrackKind track) => entry.IsEnabled && !IsGreyedOut(entry.Action, track);
}

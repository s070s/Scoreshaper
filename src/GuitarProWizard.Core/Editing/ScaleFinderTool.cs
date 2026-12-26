namespace GuitarProWizard.Core.Editing;

/// <summary>What the Find scale of selection window lists: the best scales for the selected notes (<see cref="ScaleFinder.Best"/>) and how many notes they were found from.</summary>
public sealed record ScaleFinderState(IReadOnlyList<ScaleFit> Fits, int NoteCount)
{
    /// <summary>The sentence above the list.</summary>
    public string Heading =>
        $"The best {Fits.Count} scales for the {NoteCount} selected {(NoteCount == 1 ? "note" : "notes")}, the share of the notes that are in the scale first; a scale with more than seven tones stands lower. Click one to show it in the Fretboard pane.";
}

/// <summary>
/// Tools, Harmony, Find scale of selection: a window with the best 5 scales for the selected notes. A click on one sets the Fretboard pane's Scale and root (the window and the pane
/// are the app's; the runner hands the window the state). It changes no music, so it has no undo step.
/// </summary>
public static class ScaleFinderTool
{
    /// <summary>The id of the tool; the runner shows the window for it instead of a settings dialog.</summary>
    public const string Id = "find-scale";

    public const string Group = ChordBuilderTool.Group;

    private const string NoPitchedNotes = "Select some notes first: the scale is found from them.";

    /// <summary>The window's state for the selected notes, or null with the sentence that says why there is none.</summary>
    public static ScaleFinderState? Open(EditorScreen screen, out string problem)
    {
        var pitches = ScaleFinder.SelectedPitches(screen);
        problem = pitches.Count == 0 ? NoPitchedNotes : "";
        return pitches.Count == 0 ? null : new ScaleFinderState(ScaleFinder.Best(pitches), pitches.Count);
    }
}

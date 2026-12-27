namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Soloize tool: which note stays where selected notes sound together (<see cref="SoloizeCommand"/>).</summary>
public static class SoloizeTool
{
    private const string KeepKey = "keep";
    private const string HighestChoice = "Highest note";
    private const string LowestChoice = "Lowest note";
    private const string LoudestChoice = "Loudest note";
    private const string FirstChoice = "First started note";

    /// <summary>The settings of the Soloize dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(KeepKey, "Note to keep", HighestChoice, HighestChoice, LowestChoice, LoudestChoice, FirstChoice).WithKeys("highest", "lowest", "loudest", "first"),
    ];

    /// <summary>Soloizes the selected notes, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new SoloizeCommand(screen.Selection.Items, KeepOf(values)));

    /// <summary>The sentence under the settings: how many notes go.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        int removed = SoloizeCommand.NotesToRemove(notes, KeepOf(values), out var leftTied).Count;
        if (removed == 0)
        {
            return leftTied.Count > 0 ? SoloizeCommand.OnlyTiedSoundTogether : $"{SoloizeCommand.NothingSoundsTogether}: nothing changes.";
        }

        string goes = $"{removed} {(removed == 1 ? "note goes" : "notes go")}; where notes sound together the {values.Text(KeepKey).ToLowerInvariant()} stays.";
        return leftTied.Count > 0 ? $"{goes} {SoloizeCommand.LeftSentence(leftTied)}" : goes;
    }

    private static SoloizeKeep KeepOf(ToolValues values) => values.Text(KeepKey) switch
    {
        LowestChoice => SoloizeKeep.Lowest,
        LoudestChoice => SoloizeKeep.Loudest,
        FirstChoice => SoloizeKeep.FirstStarted,
        _ => SoloizeKeep.Highest,
    };
}

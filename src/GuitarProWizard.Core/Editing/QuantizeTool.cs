namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Quantize tool: the grid, the strength, whether note ends are snapped too and whether written notes that
/// sit off the grid are moved onto it (<see cref="QuantizeCommand"/>).
/// </summary>
public static class QuantizeTool
{
    /// <summary>The group of the timing tools in the Tools menus.</summary>
    public const string Group = "Timing";

    private const string GridKey = "grid";
    private const string StrengthKey = "strength";
    private const string EndsKey = "ends";
    private const string WrittenKey = "written";
    private const string DefaultGrid = "1/16";
    private const int FullStrength = 100;

    /// <summary>The settings of the Quantize dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(GridKey, "Grid", DefaultGrid, [.. QuantizeGrid.Names]).WithKeys([.. QuantizeGrid.Keys]),
        ToolField.Number(StrengthKey, "Strength (%)", FullStrength, 0, FullStrength),
        ToolField.Toggle(EndsKey, "Snap note ends too", false),
        ToolField.Toggle(WrittenKey, "Also move written notes onto the grid", false),
    ];

    /// <summary>Quantizes the selected notes, as one undo step. A success message names the beats left where they are.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new QuantizeCommand(screen.Selection.Items, Read(values)));

    /// <summary>The sentence under the settings: how many notes, to which grid and how far.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        int strength = values.Int(StrengthKey);
        // The written notes move onto the grid whatever the strength of the sound.
        bool movesWritten = values.Flag(WrittenKey);
        if (strength == 0 && !movesWritten)
        {
            return "Nothing changes: give the strength more than 0.";
        }

        string what = values.Flag(EndsKey) ? "starts and ends" : "starts";
        string sentence = $"{notes.Count} {(notes.Count == 1 ? "note" : "notes")}: {what} move {strength}% toward the {values.Text(GridKey)} grid.";
        return movesWritten ? $"{sentence} Written notes off the grid move onto it." : sentence;
    }

    private static QuantizeSettings Read(ToolValues values) =>
        new(QuantizeGrid.Ticks(values.Text(GridKey)), values.Int(StrengthKey), values.Flag(EndsKey), values.Flag(WrittenKey));
}

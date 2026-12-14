namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Map to subdivision tool: the grid length each selected note is rewritten to (<see cref="MapSubdivisionCommand"/>).</summary>
public static class MapSubdivisionTool
{
    private const string GridKey = "grid";
    private const string DefaultGrid = "1/16";

    /// <summary>The settings of the Map to subdivision dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(GridKey, "Subdivision", DefaultGrid, [.. QuantizeGrid.Names]).WithKeys([.. QuantizeGrid.Keys]),
    ];

    /// <summary>Rewrites the selected notes, as one undo step. A success message names the beats left as they are.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new MapSubdivisionCommand([.. screen.Selection.Items.Select(item => item.Position).Distinct()], values.Text(GridKey)));

    /// <summary>The sentence under the settings: what each note becomes.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (screen.Selection.IsEmpty)
        {
            return "Select the notes to map first.";
        }

        return $"Each selected note keeps its pitch and start and becomes one {values.Text(GridKey)} note; the rest of its length becomes {values.Text(GridKey)} rests.";
    }
}

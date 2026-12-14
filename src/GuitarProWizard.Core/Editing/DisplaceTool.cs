namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Rhythmic displacement tool: later or earlier, by how many steps of which length, and what happens to the music that passes the edge (<see cref="DisplaceCommand"/>).</summary>
public static class DisplaceTool
{
    private const string DirectionKey = "direction";
    private const string StepsKey = "steps";
    private const string UnitKey = "unit";
    private const string EdgeKey = "edge";
    private const string LaterChoice = "Later";
    private const string EarlierChoice = "Earlier";
    private const string WrapChoice = "Wrap round";
    private const string CutChoice = "Cut off";
    private const string DefaultUnit = "1/8";
    private const int MostSteps = 64;
    private const int PlainGridCount = 5;

    /// <summary>The settings of the Displacement dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(DirectionKey, "Move the music", LaterChoice, LaterChoice, EarlierChoice).WithKeys("later", "earlier"),
        ToolField.Number(StepsKey, "By this many steps", 1, 1, MostSteps),
        ToolField.Choice(UnitKey, "Step length", DefaultUnit, [.. QuantizeGrid.Names.Take(PlainGridCount)]).WithKeys([.. QuantizeGrid.Keys.Take(PlainGridCount)]),
        ToolField.Choice(EdgeKey, "What passes the edge", WrapChoice, WrapChoice, CutChoice).WithKeys("wrap", "cut"),
    ];

    /// <summary>Displaces the selected music, as one undo step. A success message names what was dropped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new DisplaceCommand(screen.Selection.Items, ShiftOf(values), values.Text(EdgeKey) == CutChoice ? DisplaceEdge.Cut : DisplaceEdge.Wrap));

    /// <summary>The sentence under the settings: which way, how far, and what happens at the edge.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (screen.Selection.IsEmpty)
        {
            return "Select the music to move first.";
        }

        string edge = values.Text(EdgeKey) == CutChoice ? "what passes the edge is cut off" : "what passes the edge comes round on the other side";
        return $"The selection moves {values.Text(DirectionKey).ToLowerInvariant()} by {values.Int(StepsKey)} x {values.Text(UnitKey)}; {edge}.";
    }

    private static int ShiftOf(ToolValues values)
    {
        int ticks = values.Int(StepsKey) * QuantizeGrid.Ticks(values.Text(UnitKey));
        return values.Text(DirectionKey) == EarlierChoice ? -ticks : ticks;
    }
}

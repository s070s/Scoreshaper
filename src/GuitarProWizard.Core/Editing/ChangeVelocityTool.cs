namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Change Velocity tool: the selected notes get louder or softer by a number of points or by a percentage
/// (<see cref="ChangeVelocityCommand"/>), kept to 1-127.
/// </summary>
public static class ChangeVelocityTool
{
    private const string ModeKey = "mode";
    private const string AmountKey = "amount";
    private const string PointsChoice = "Add or subtract points";
    private const string PercentChoice = "Scale by percent";
    private const int DefaultPoints = 10;
    private const int MostPoints = NotePerformance.MaxVelocity - NotePerformance.MinVelocity;
    private const int MostPercent = 400;

    /// <summary>The settings of the Change Velocity dialog. The amount is points (negative = softer) or percent (100 = the same).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(ModeKey, "Change by", PointsChoice, PointsChoice, PercentChoice).WithKeys("points", "percent"),
        ToolField.Number(AmountKey, "Amount", DefaultPoints, -MostPoints, MostPercent),
    ];

    /// <summary>Changes the selected velocities by the dialog's amount, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new ChangeVelocityCommand(screen.Selection.Items, values.Int(AmountKey), IsPercent(values)));

    /// <summary>The sentence under the settings: what happens to how many notes.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        int amount = values.Int(AmountKey);
        string what = IsPercent(values) ? $"are scaled to {amount} percent" : amount < 0 ? $"get {-amount} points softer" : $"get {amount} points louder";
        return $"{notes.Count} {(notes.Count == 1 ? "note" : "notes")} {what}.";
    }

    private static bool IsPercent(ToolValues values) => values.Text(ModeKey) == PercentChoice;
}

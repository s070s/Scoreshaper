namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Set Velocity tool: every selected note gets one velocity (<see cref="SetVelocityCommand"/>).</summary>
public static class SetVelocityTool
{
    private const string VelocityKey = "velocity";
    private const int DefaultVelocity = 100;

    /// <summary>The settings of the Set Velocity dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(VelocityKey, "Velocity", DefaultVelocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity),
    ];

    /// <summary>Gives the selected notes the dialog's velocity, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new SetVelocityCommand(screen.Selection.Items, values.Int(VelocityKey)));

    /// <summary>The sentence under the settings: how many notes get the velocity.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        return problem.Length > 0 ? problem : $"{notes.Count} {(notes.Count == 1 ? "note gets" : "notes get")} velocity {values.Int(VelocityKey)}.";
    }
}

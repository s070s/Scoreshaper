namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Humanize tool: a small random change of every selected note's velocity and timing
/// (<see cref="HumanizeCommand"/>). The seed makes a run repeatable; the dialog's Roll button picks a new one.
/// </summary>
public static class HumanizeTool
{
    private const string VelocityKey = "velocity";
    private const string TimingKey = "timing";
    private const int DefaultVelocityRange = 8;
    private const int MostVelocityRange = 63;
    private const int DefaultTimingTicks = 15;
    private const int MostTimingTicks = 240;

    /// <summary>The settings of the Humanize dialog: how far velocity and timing may move either way (0 leaves that one alone).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(VelocityKey, "Velocity changes by up to", DefaultVelocityRange, 0, MostVelocityRange),
        ToolField.Number(TimingKey, "Starts move by up to (ticks)", DefaultTimingTicks, 0, MostTimingTicks).Explained("960 ticks are one beat."),
        HumanizeNotes.SeedField,
    ];

    /// <summary>Humanizes the selected notes, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new HumanizeCommand(screen.Selection.Items, values.Int(VelocityKey), values.Int(TimingKey), values.Int(HumanizeNotes.SeedKey)));

    /// <summary>The sentence under the settings: how many notes and by how much.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        int velocity = values.Int(VelocityKey);
        int timing = values.Int(TimingKey);
        if (velocity == 0 && timing == 0)
        {
            return "Nothing changes: give velocity or timing an amount.";
        }

        return $"{notes.Count} {(notes.Count == 1 ? "note moves" : "notes move")} by up to {velocity} velocity and {timing} ticks (960 = one beat).";
    }
}

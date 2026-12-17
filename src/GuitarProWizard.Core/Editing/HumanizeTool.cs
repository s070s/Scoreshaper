using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Humanize tool: a small random change of every selected note's velocity, start and end
/// (<see cref="HumanizeCommand"/>). The seed makes a run repeatable; the dialog's Roll button picks a new one.
/// </summary>
public static class HumanizeTool
{
    private const string VelocityKey = "velocity";
    private const string StartsKey = "starts";
    private const string EndsKey = "ends";
    private const int DefaultVelocityRange = 8;
    private const int MostVelocityRange = 127;
    private const int DefaultStartMilliseconds = 8;
    private const int DefaultEndMilliseconds = 10;
    private const int MostMilliseconds = 250;

    /// <summary>The settings of the Humanize dialog: how far velocity (in steps), starts and ends (in milliseconds) may move either way (0 leaves that one alone).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(VelocityKey, "Velocity changes by up to", DefaultVelocityRange, 0, MostVelocityRange),
        ToolField.Number(StartsKey, "Note starts move by up to (ms)", DefaultStartMilliseconds, 0, MostMilliseconds).Explained("Only the sound moves; the written notes stay on the grid."),
        ToolField.Number(EndsKey, "Note ends move by up to (ms)", DefaultEndMilliseconds, 0, MostMilliseconds).Explained("Only how long the note sounds changes; the written notes stay as they are."),
        HumanizeNotes.SeedField,
    ];

    /// <summary>Humanizes the selected notes, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new HumanizeCommand(screen.Selection.Items, values.Int(VelocityKey), values.Int(StartsKey), values.Int(EndsKey), values.Int(HumanizeNotes.SeedKey)));

    /// <summary>The sentence under the settings: how many notes and by how much.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (screen.Selection.Items.Count == 0)
        {
            return RollOperationSupport.NoneSelected;
        }

        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        int velocity = values.Int(VelocityKey);
        int starts = values.Int(StartsKey);
        int ends = values.Int(EndsKey);
        if (velocity == 0 && starts == 0 && ends == 0)
        {
            return "Nothing changes: give velocity, starts or ends an amount.";
        }

        return $"{notes.Count} {(notes.Count == 1 ? "note moves" : "notes move")} by up to {velocity} velocity, {starts} ms at the start and {ends} ms at the end.";
    }
}

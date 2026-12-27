using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Compress/expand velocity tool: the selected velocities are squeezed or widened around the average of the
/// selection or a chosen velocity (<see cref="CompressVelocityCommand"/>).
/// </summary>
public static class CompressVelocityTool
{
    private const string CentreKey = "centre";
    private const string CentreVelocityKey = "centreVelocity";
    private const string RatioKey = "ratio";
    private const string AverageChoice = "Average of the notes";
    private const string ChosenChoice = "Chosen velocity";
    private const int DefaultCentre = 64;
    private const int DefaultRatio = 50;
    private const int MostRatio = 400;

    /// <summary>The settings of the Compress/expand velocity dialog. The ratio is a percent: below 100 compresses, above 100 expands.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(CentreKey, "Centre", AverageChoice, AverageChoice, ChosenChoice).WithKeys("average", "chosen"),
        ToolField.Number(CentreVelocityKey, "Chosen velocity", DefaultCentre, NotePerformance.MinVelocity, NotePerformance.MaxVelocity).ShownOnlyWhen(CentreKey, ChosenChoice),
        ToolField.Number(RatioKey, "Ratio (%)", DefaultRatio, 0, MostRatio),
    ];

    /// <summary>Compresses or expands the selected velocities, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new CompressVelocityCommand(screen.Selection.Items, ChosenCentre(values), values.Int(RatioKey)));

    /// <summary>The sentence under the settings: what happens to how many notes, around which centre.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        int ratio = values.Int(RatioKey);
        bool isOne = notes.Count == 1;
        string be = isOne ? "is" : "are";
        string what = ratio == 100 ? (isOne ? "stays the same" : "stay the same") : ratio < 100 ? $"{be} compressed to {ratio}%" : $"{be} expanded to {ratio}%";
        string around = ChosenCentre(values) is { } centre ? $"velocity {centre}" : "their average";
        return $"{Counts.Of(notes.Count, "note")} {what} around {around}.";
    }

    private static int? ChosenCentre(ToolValues values) => values.Text(CentreKey) == ChosenChoice ? values.Int(CentreVelocityKey) : null;
}

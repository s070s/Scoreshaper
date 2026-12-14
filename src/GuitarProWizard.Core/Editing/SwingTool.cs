namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Apply Swing tool: the unit (eighths or sixteenths) and the amount in percent (<see cref="SwingCommand"/>).</summary>
public static class SwingTool
{
    private const string UnitKey = "unit";
    private const string AmountKey = "amount";
    private const string EighthsChoice = "Eighth notes";
    private const string SixteenthsChoice = "Sixteenth notes";
    private const int DefaultAmount = 66;

    /// <summary>The settings of the Swing dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(UnitKey, "Swing the off-beat", EighthsChoice, EighthsChoice, SixteenthsChoice).WithKeys("eighths", "sixteenths"),
        ToolField.Number(AmountKey, "Amount (percent, 50 = straight)", DefaultAmount, SwingMarks.Straight, SwingMarks.Hardest),
    ];

    /// <summary>Swings the selected notes, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new SwingCommand(screen.Selection.Items, UnitOf(values), values.Int(AmountKey)));

    /// <summary>The sentence under the settings: how many notes the swing reaches.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        if (values.Int(AmountKey) == SwingMarks.Straight)
        {
            return "Nothing changes: 50 percent is straight.";
        }

        return $"The off-beat {(UnitOf(values) == SwingUnit.Eighth ? "eighths" : "sixteenths")} of {notes.Count} selected {(notes.Count == 1 ? "note" : "notes")} start later ({values.Int(AmountKey)} percent).";
    }

    private static SwingUnit UnitOf(ToolValues values) => values.Text(UnitKey) == SixteenthsChoice ? SwingUnit.Sixteenth : SwingUnit.Eighth;
}

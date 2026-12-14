namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Apply swing tool: the unit (eighths or sixteenths) and the amount in percent (<see cref="SwingCommand"/>).</summary>
public static class SwingTool
{
    private const string UnitKey = "unit";
    private const string AmountKey = "amount";
    private const string EighthsChoice = "1/8";
    private const string SixteenthsChoice = "1/16";
    private const int DefaultAmount = 66;

    /// <summary>The settings of the Swing dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(UnitKey, "Swing the off-beat", EighthsChoice, EighthsChoice, SixteenthsChoice).WithKeys("eighths", "sixteenths"),
        ToolField.Number(AmountKey, "Amount (%)", DefaultAmount, SwingMarks.Straight, SwingMarks.Hardest).Explained("50 is straight."),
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
            return "Nothing changes: 50% is straight.";
        }

        return $"The off-beat {(UnitOf(values) == SwingUnit.Eighth ? "eighths" : "sixteenths")} of {notes.Count} selected {(notes.Count == 1 ? "note" : "notes")} start later ({values.Int(AmountKey)}%).";
    }

    private static SwingUnit UnitOf(ToolValues values) => values.Text(UnitKey) == SixteenthsChoice ? SwingUnit.Sixteenth : SwingUnit.Eighth;
}

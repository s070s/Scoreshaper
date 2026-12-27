namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Half/double time tool: whether the selected lengths double or halve (<see cref="HalfDoubleCommand"/>).</summary>
public static class HalfDoubleTool
{
    private const string ChangeKey = "change";
    private const string HalfChoice = "Half time (twice as long)";
    private const string DoubleChoice = "Double time (half as long)";

    /// <summary>The settings of the Half/double time dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(ChangeKey, "Change the selected lengths to", HalfChoice, HalfChoice, DoubleChoice).WithKeys("half-time", "double-time"),
    ];

    /// <summary>Changes the lengths of the selected music, as one undo step. A success message names the beats left at their length.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new HalfDoubleCommand(screen.Selection.Items, IsHalfTime(values)));

    /// <summary>The sentence under the settings: what happens to the selection and to the music after it.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (screen.Selection.IsEmpty)
        {
            return "Select the music to change first.";
        }

        return IsHalfTime(values)
            ? "Every selected length doubles; the music after the selection in the same tracks moves later."
            : "Every selected length halves; the music after the selection in the same tracks moves earlier.";
    }

    private static bool IsHalfTime(ToolValues values) => values.Text(ChangeKey) == HalfChoice;
}

namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Repeat selected tool: how many copies go after the selection (<see cref="RepeatSelectedCommand"/>).</summary>
public static class RepeatTool
{
    /// <summary>The group of the repeat tools in the Tools menus.</summary>
    public const string Group = BarTools.Group;

    private const string CopiesKey = "copies";

    /// <summary>The settings of the Repeat selected dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(CopiesKey, "Copies", 1, 1, RepeatSelectedCommand.MostCopies),
    ];

    /// <summary>Puts the copies after the selection, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new RepeatSelectedCommand(screen.Selection.Items, values.Int(CopiesKey)));

    /// <summary>The sentence under the settings: how many copies go where.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (screen.Selection.IsEmpty)
        {
            return "Select the music to repeat first.";
        }

        int copies = values.Int(CopiesKey);
        return $"{copies} {(copies == 1 ? "copy" : "copies")} of the selection {(copies == 1 ? "goes" : "go")} straight after it; the music after it in the same tracks moves on.";
    }
}

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One button of the side tool bar (FR-B27): the words on it, its tip and the action it runs. A button either runs the roll's own line of a tool
/// (Quantize and Strum, which run at once with their last settings) or the registered tool of the action.
/// </summary>
public sealed record RollSideButton(string Id, string Label, string ToolTip, EditorAction Action, bool RunsRollLine);

/// <summary>
/// The side tool bar of the piano roll (FR-B27, FR-J06): a strip of one-click buttons at the right edge for the common note tools. Each button runs an
/// existing tool on the selected notes, with the tool's last settings, so it makes the same single undo step as the tool's menu line.
/// </summary>
public static class RollSideBar
{
    /// <summary>The buttons the strip can show, in the order it shows them; the first five are the default ones.</summary>
    public static IReadOnlyList<RollSideButton> Offered { get; } =
    [
        new("strum", "Strum", "Strum the selected chords with the last Strum settings", EditorAction.RollStrum, RunsRollLine: true),
        new("join", "Join", "Join the selected notes that touch one another into one note", EditorAction.JoinRollNotes, RunsRollLine: false),
        new("arpeggio", "Arpeggio", "Turn the selected chords into arpeggios with the last Chord to Arpeggio settings", EditorAction.ArpeggioLast, RunsRollLine: false),
        new("quantize", "Quantize", "Quantize the selected notes with the last Quantize settings", EditorAction.RollQuantize, RunsRollLine: true),
        new("velocity", "Velocity…", "Set the velocity of the selected notes", EditorAction.SetVelocity, RunsRollLine: false),
        new("legato", "Legato", "Stretch each selected note to the start of the next one", EditorAction.Legato, RunsRollLine: false),
        new("split", "Split", "Split the selected notes at the grid lines", EditorAction.SplitAtGrid, RunsRollLine: false),
        new("set-length", "Length…", "Set the length of the selected notes", EditorAction.SetLength, RunsRollLine: false),
        new("remove-duplicates", "Remove duplicate notes", "Remove duplicate notes", EditorAction.RemoveDuplicates, RunsRollLine: false),
    ];

    /// <summary>The ids of the buttons on the strip at first: Strum, Join, Arpeggio, Quantize, Velocity.</summary>
    public static IReadOnlyList<string> DefaultIds { get; } = ["strum", "join", "arpeggio", "quantize", "velocity"];

    /// <summary>The buttons of the chosen ids, in the strip's own order; an id nobody knows is left out, and no ids give an empty strip.</summary>
    public static IReadOnlyList<RollSideButton> ButtonsFor(IEnumerable<string> ids)
    {
        var chosen = ids.ToHashSet();
        return [.. Offered.Where(button => chosen.Contains(button.Id))];
    }

    /// <summary>The ids of the buttons a tool dialog has switched on (each button is a check box named by its id).</summary>
    public static List<string> IdsFrom(ToolValues values) => [.. Offered.Where(button => values.Flag(button.Id)).Select(button => button.Id)];

    /// <summary>The check boxes of the Side buttons tool: one per offered button, on for the default ones.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
        [.. Offered.Select(button => ToolField.Toggle(button.Id, button.Label, DefaultIds.Contains(button.Id)))];

    /// <summary>Runs the button: the roll's line for a Quantize or Strum button, else the tool of the action.</summary>
    public static void Run(RollSideButton button, Action<EditorAction> runRollLine, Action<EditorAction> runTool)
    {
        if (button.RunsRollLine)
        {
            runRollLine(button.Action);
            return;
        }

        runTool(button.Action);
    }
}

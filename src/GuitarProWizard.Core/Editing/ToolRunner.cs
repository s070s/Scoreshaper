namespace GuitarProWizard.Core.Editing;

/// <summary>What the tool dialog is asked to show: the tool, the settings it opens with, and the preview sentence for any settings.</summary>
public sealed record ToolRequest(EditorTool Tool, ToolValues Values, Func<ToolValues, string> Preview);

/// <summary>
/// Runs a tool the one way every tool runs: checks it has what it needs, shows its dialog (when it has settings), and on OK runs it as
/// one undo step, remembers the settings and records the tool as the last one (<see cref="Last"/>, for Repeat last tool). Cancel (the
/// dialog gives back null) changes nothing and remembers nothing.
/// <paramref name="ask"/> shows the dialog and gives back the settings the person chose, or null for Cancel; the window supplies it.
/// </summary>
public sealed class ToolRunner(ToolSettingsStore settings, Func<ToolRequest, ToolValues?> ask)
{
    private const string NothingSelected = "Select some music first.";
    private const string NothingToRepeat = RepeatLastTool.NoToolYet;

    /// <summary>The last tool that ran and its settings.</summary>
    public LastToolStore Last { get; } = new();

    public EditResult Run(EditorTool tool, EditorScreen screen)
    {
        if (tool.Id == RepeatLastTool.Id)
        {
            return RepeatLast(screen, EditorTools.Registry);
        }

        if (IsMissingSelection(tool, screen))
        {
            return EditResult.Refused(NothingSelected);
        }

        var values = settings.Load(tool);
        if (tool.Fields.Count == 0)
        {
            return RunWith(tool, screen, values);
        }

        var chosen = ask(new ToolRequest(tool, values, preview => tool.Preview?.Invoke(screen, preview) ?? ""));
        if (chosen is null)
        {
            return EditResult.Done([]);
        }

        settings.Save(tool.Id, chosen);
        return RunWith(tool, screen, chosen);
    }

    /// <summary>Runs the last tool again with the settings it last ran with, on the selection as it is now, with no dialog.</summary>
    public EditResult RepeatLast(EditorScreen screen, ToolRegistry registry)
    {
        if (Last.Last is not { } last || registry.ForId(last.ToolId) is not { } tool)
        {
            return EditResult.Refused(NothingToRepeat);
        }

        return IsMissingSelection(tool, screen) ? EditResult.Refused(NothingSelected) : RunWith(tool, screen, last.Values);
    }

    private static bool IsMissingSelection(EditorTool tool, EditorScreen screen) => tool.Needs == ToolNeeds.Selection && screen.Selection.IsEmpty;

    private EditResult RunWith(EditorTool tool, EditorScreen screen, ToolValues values)
    {
        var result = tool.Run(screen, values);
        if (result.Success)
        {
            Last.Record(tool.Id, values);
        }

        return result;
    }
}

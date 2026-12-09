namespace GuitarProWizard.Core.Editing;

/// <summary>What the tool dialog is asked to show: the tool, the settings it opens with, and the preview sentence for any settings.</summary>
public sealed record ToolRequest(EditorTool Tool, ToolValues Values, Func<ToolValues, string> Preview);

/// <summary>
/// Runs a tool the one way every tool runs: checks it has what it needs, shows its dialog (when it has settings), and on OK runs it as
/// one undo step and remembers the settings. Cancel (the dialog gives back null) changes nothing and remembers nothing.
/// <paramref name="ask"/> shows the dialog and gives back the settings the person chose, or null for Cancel; the window supplies it.
/// </summary>
public sealed class ToolRunner(ToolSettingsStore settings, Func<ToolRequest, ToolValues?> ask)
{
    private const string NothingSelected = "Select some music first.";

    public EditResult Run(EditorTool tool, EditorScreen screen)
    {
        if (tool.Needs == ToolNeeds.Selection && screen.Selection.IsEmpty)
        {
            return EditResult.Refused(NothingSelected);
        }

        var values = settings.Load(tool);
        if (tool.Fields.Count == 0)
        {
            return tool.Run(screen, values);
        }

        var chosen = ask(new ToolRequest(tool, values, preview => tool.Preview?.Invoke(screen, preview) ?? ""));
        if (chosen is null)
        {
            return EditResult.Done([]);
        }

        settings.Save(tool.Id, chosen);
        return tool.Run(screen, chosen);
    }
}

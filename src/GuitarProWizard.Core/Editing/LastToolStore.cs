namespace GuitarProWizard.Core.Editing;

/// <summary>The tool that ran last and the settings it ran with. <paramref name="Fit"/> fits settings that name things of the song to a repeat (<see cref="EditorTool.KeepForRepeat"/>).</summary>
public sealed record LastTool(string ToolId, ToolValues Values, Func<EditorScreen, (ToolValues Values, string Problem)>? Fit = null);

/// <summary>
/// Remembers the last tool that ran (not one that was cancelled or refused) with its settings, for Repeat last tool. It lives as long as
/// the Editor window: a repeat on a new selection of the next song works too, and a new start has nothing to repeat.
/// </summary>
public sealed class LastToolStore
{
    public LastTool? Last { get; private set; }

    public void Record(string toolId, ToolValues values, Func<EditorScreen, (ToolValues Values, string Problem)>? fit = null) => Last = new LastTool(toolId, values, fit);

    public void Clear() => Last = null;
}

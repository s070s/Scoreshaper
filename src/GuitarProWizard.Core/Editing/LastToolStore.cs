namespace GuitarProWizard.Core.Editing;

/// <summary>The tool that ran last and the settings it ran with.</summary>
public sealed record LastTool(string ToolId, ToolValues Values);

/// <summary>
/// Remembers the last tool that ran (not one that was cancelled or refused) with its settings, for Repeat last tool. It lives as long as
/// the Editor window: a repeat on a new selection of the next song works too, and a new start has nothing to repeat.
/// </summary>
public sealed class LastToolStore
{
    public LastTool? Last { get; private set; }

    public void Record(string toolId, ToolValues values) => Last = new LastTool(toolId, values);

    public void Clear() => Last = null;
}

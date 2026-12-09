namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The Repeat Last Tool entry ("Duplicate Operations"): it runs the last tool again with the settings it last ran with, on the selection as it is now,
/// as one undo step. The work is <see cref="ToolRunner.RepeatLast"/>; the runner takes this tool's id and does it, because only the runner knows the last tool.
/// </summary>
public static class RepeatLastTool
{
    public const string Id = "repeat-last";

    /// <summary>Why the line is off when no tool has run yet (the tooltip of the menu bar line).</summary>
    public const string NoToolYet = "Run a tool first, then it can be repeated.";

    /// <summary>Never run on its own: the entry has no work of its own, the runner repeats the last tool (<see cref="ToolRunner.Run"/>).</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => EditResult.Refused(NoToolYet);
}

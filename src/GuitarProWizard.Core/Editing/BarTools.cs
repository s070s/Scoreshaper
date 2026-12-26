namespace GuitarProWizard.Core.Editing;

/// <summary>What the bar tools share (Arrange into bars, Fill with rests): the group of the Tools menus; the runs of Join bars and Split bar.</summary>
public static class BarTools
{
    /// <summary>The group of the bar tools in the Tools menus.</summary>
    public const string Group = "Bars and repeats";

    /// <summary>The group of the voice tools (Add voice, Move to voice, Copy voice and the others): they sit with the track tools, which leaves room in Bars and repeats for Join bars and Split bar (a Tools submenu fits 20 lines).</summary>
    public const string VoicesGroup = "Voices";

    /// <summary>Join bars: the bars of the selection (from the first selected bar to the last) become one bar.</summary>
    public static EditResult JoinRun(EditorScreen screen, ToolValues values)
    {
        var bars = screen.Selection.Items.Select(item => item.Position.Bar).ToList();
        if (bars.Count == 0)
        {
            return EditResult.Refused("Select music in two or more bars to join them.");
        }

        // The new bar is made in every track, so every bar in between counts.
        string problem = BarChoice.GapProblem(screen.Selection.Items);
        return problem.Length > 0 ? EditResult.Refused(problem) : screen.Apply(new JoinBarsCommand(bars.Min(), bars.Max()));
    }

    /// <summary>Split bar: the cursor's bar is cut in two in front of the cursor's beat.</summary>
    public static EditResult SplitRun(EditorScreen screen, ToolValues values) =>
        screen.Cursor.Position is { } position
            ? screen.Apply(new SplitBarCommand(position))
            : EditResult.Refused("Put the cursor on a note or rest of the bar first: the bar is split in front of it.");
}

namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the runs of the Edit menu's Move to voice (1 to 4, no window) and Copy voice to… (a window: which voices, which bars, Copy or Swap).</summary>
public static class VoiceMoveTool
{
    public const string FromKey = "from";
    public const string ToKey = "to";
    public const string FirstBarKey = "first-bar";
    public const string LastBarKey = "last-bar";
    public const string ModeKey = "mode";
    public const string CopyChoice = "Copy";
    public const string SwapChoice = "Swap";

    private const int MostBars = 99999;

    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(FromKey, "From voice", 1, 1, AddVoiceCommand.MostVoices),
        ToolField.Number(ToKey, "To voice", 2, 1, AddVoiceCommand.MostVoices),
        ToolField.Number(FirstBarKey, "First bar", 0, 0, MostBars).Explained("0 in both bar boxes: the selected bars, or the whole song when none are selected."),
        ToolField.Number(LastBarKey, "Last bar", 0, 0, MostBars).Explained("0 in both bar boxes: the selected bars, or the whole song when none are selected. 0 here alone: to the last bar."),
        ToolField.Choice(ModeKey, "Do", CopyChoice, CopyChoice, SwapChoice).WithKeys("copy", "swap")
            .Explained("Copy replaces what the second voice holds with the first voice; Swap makes the two voices change places."),
    ];

    public static EditResult MoveRun(EditorScreen screen, int voiceNumber) => screen.Apply(new MoveToVoiceCommand(screen.Selection.Items, voiceNumber));

    public static EditResult SplitRun(EditorScreen screen) => screen.Apply(new SplitIntoVoicesCommand(screen.Selection.Items));

    public static EditResult CopyRun(EditorScreen screen, ToolValues values)
    {
        var (track, staff, first, last) = BarRange(screen, values);
        return screen.Apply(new CopyVoiceCommand(track, staff, first, last, values.Int(FromKey), values.Int(ToKey), values.Text(ModeKey) == SwapChoice));
    }

    /// <summary>
    /// The staff and the bars (0-based, both included): the bars typed in the window, else the selected bars of the first selected track, else the whole song
    /// of the cursor's track and staff. A last bar of 0 alone means the end of the song; a number past the end stops at the last bar.
    /// </summary>
    private static (int Track, int Staff, int First, int Last) BarRange(EditorScreen screen, ToolValues values)
    {
        int typedFirst = values.Int(FirstBarKey);
        int typedLast = values.Int(LastBarKey);
        var first = screen.Selection.Items.Select(item => item.Position).OrderBy(position => position.Track).ThenBy(position => position.Staff).FirstOrDefault();
        int track = first?.Track ?? screen.Cursor.Track;
        int staff = first?.Staff ?? screen.Cursor.StaffIndex;
        int barCount = screen.Score.MasterBars.Count;
        if (typedFirst > 0 || typedLast > 0)
        {
            return (track, staff, Math.Max(typedFirst, 1) - 1, typedLast > 0 ? Math.Min(typedLast, barCount) - 1 : barCount - 1);
        }

        var selected = screen.Selection.Items.Select(item => item.Position).Where(position => position.Track == track && position.Staff == staff).ToList();
        return selected.Count == 0 ? (track, staff, 0, barCount - 1) : (track, staff, selected.Min(position => position.Bar), selected.Max(position => position.Bar));
    }
}

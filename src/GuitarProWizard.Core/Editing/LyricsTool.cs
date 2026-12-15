using System.Globalization;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Lyrics window (Note menu): the lyrics of the cursor's track as one text from a bar on. It opens with the lyrics the track has from
/// the cursor's bar (one line for each bar that has syllables); OK puts the typed text on the beats with notes from the chosen bar, and "Clear lyrics" takes the lyrics
/// off from that bar instead. One undo step.
/// </summary>
public static class LyricsTool
{
    /// <summary>The group of the tool in the Tools menus.</summary>
    public const string Group = "Text";

    internal const string BarKey = "bar";
    internal const string TextKey = "text";
    internal const string ClearKey = "clear";

    private const int MostBars = 99999;
    private const int FirstVerse = 0;

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(BarKey, "From bar", 1, 1, MostBars).Explained("The bar of the first syllable. It goes on the first note from this bar on; each next syllable goes on the next note."),
        ToolField.MultilineText(TextKey, "Lyrics", "", LyricsText.Problem)
            .Explained("A space splits words and a hyphen splits syllables (hel-lo). An underscore is an extension line and a lone - skips a note. A line break is a space."),
        ToolField.Toggle(ClearKey, "Clear lyrics", false).Explained("Take the lyrics off from the chosen bar to the end of the song, instead of writing the text."),
    ];

    /// <summary>The window never remembers what was typed: it always opens with the song's own lyrics.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [.. Fields.Select(field => field.Key)];

    /// <summary>The window opens at the cursor's bar with the lyrics the track has from there.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        int bar = Math.Min(screen.Cursor.Bar, screen.Score.MasterBars.Count - 1);
        var staff = screen.Score.Tracks[screen.Cursor.Track].Staves[0];
        return
        [
            (BarKey, (bar + 1).ToString(CultureInfo.InvariantCulture)), (TextKey, LyricsText.Read(staff, FirstVerse, bar)), (ClearKey, ToolField.ToggleText(false)),
        ];
    }

    public static string Preview(EditorScreen screen, ToolValues values)
    {
        int bar = values.Int(BarKey) - 1;
        var staff = screen.Score.Tracks[screen.Cursor.Track].Staves[0];
        if (bar < 0 || bar >= staff.Bars.Count)
        {
            return $"There is no bar {bar + 1}.";
        }

        if (values.Flag(ClearKey))
        {
            return $"Takes the lyrics off from bar {bar + 1} to the end of the song.";
        }

        var plan = LyricsPlan.Make(staff, bar, LyricsText.Split(values.Text(TextKey)));
        string where = plan.Placed.Count == 0 ? "No syllable is written." : $"Writes {plan.Placed.Count} syllables from bar {bar + 1} to bar {plan.Placed[^1].Beat.Voice.Bar.Index + 1}.";
        return string.Join(" ", new[] { where, LeftOverCount(plan) }.Where(part => part.Length > 0));
    }

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string text = values.Flag(ClearKey) ? "" : values.Text(TextKey);
        return screen.Apply(new SetLyricsCommand(screen.Cursor.Track, FirstVerse, values.Int(BarKey) - 1, text));
    }

    private static string LeftOverCount(LyricsPlan plan) =>
        plan.LeftOver.Count == 0 ? "" : $"{plan.LeftOver.Count.ToString(CultureInfo.InvariantCulture)} {(plan.LeftOver.Count == 1 ? "syllable is" : "syllables are")} left over: no note is left for {(plan.LeftOver.Count == 1 ? "it" : "them")}.";
}

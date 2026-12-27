using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The free text of a beat (Guitar Pro's beat text): one line, up to <see cref="MostCharacters"/> characters, no control characters.</summary>
public static class BeatText
{
    public const int MostCharacters = 100;

    /// <summary>The most characters the status line shows of a text.</summary>
    public const int MostShown = 30;

    private const string Ellipsis = "…";

    /// <summary>"" when the text may be a beat's text (an empty one is good: it deletes the text), else the plain sentence that says why not.</summary>
    public static string Problem(string text)
    {
        if (text.Any(char.IsControl))
        {
            return "The text is one line: it cannot have line breaks, tabs or other control characters.";
        }

        return text.Length > MostCharacters ? $"The text can have at most {MostCharacters} characters; this one has {text.Length}." : "";
    }

    /// <summary>
    /// The rule for a text that may have come with the song: <paramref name="rule"/> of the new text, but nothing when the old text breaks the rule
    /// already and the new one is not longer. So a long text can stay, be corrected or be made shorter.
    /// </summary>
    public static string ProblemOfChange(string before, string after, Func<string, string> rule)
    {
        bool isNoLonger = after.Length <= before.Length && rule(before).Length > 0;
        return isNoLonger ? "" : rule(after);
    }

    /// <summary>The text cut to <see cref="MostShown"/> characters, the last one an ellipsis when it was cut.</summary>
    public static string Shortened(string text) => text.Length > MostShown ? Music.TextCut.At(text, MostShown - Ellipsis.Length) + Ellipsis : text;
}

/// <summary>
/// Sets, changes or deletes the free text of one beat (an empty text deletes it) as one undo step named "Add text", "Change text" or "Delete text".
/// The text is stored as the song's own beat text, so a Guitar Pro save keeps it (on a beat with notes; the writer drops the text of an empty beat, which
/// the save warning names).
/// </summary>
public sealed class SetBeatTextCommand(BeatPosition position, string text) : IEditCommand
{
    private string? before;
    private string name = text.Length == 0 ? "Delete text" : "Change text";

    public string Description => name;

    public EditResult Apply(Score score)
    {
        var beat = Selection.Find(score, position);
        if (beat is null)
        {
            return EditResult.Refused("Place the cursor on a beat first.");
        }

        string now = beat.Text ?? "";
        string problem = BeatText.ProblemOfChange(now, text, BeatText.Problem);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (now == text)
        {
            return EditResult.Refused(text.Length == 0 ? "This beat has no text to delete." : "This beat has this text already.");
        }

        before = beat.Text;
        name = text.Length == 0 ? "Delete text" : now.Length == 0 ? "Add text" : "Change text";
        beat.Text = text.Length == 0 ? null : text;
        return EditResult.Done([]);
    }

    public void Undo(Score score)
    {
        if (Selection.Find(score, position) is { } beat)
        {
            beat.Text = before;
        }
    }
}

/// <summary>The settings and the run of the Text window (Note menu): the free text of the beat under the cursor, or of the selected beat.</summary>
public static class BeatTextTool
{
    /// <summary>The group of the tool in the Tools menus.</summary>
    public const string Group = "Text";

    internal const string TextKey = "text";

    /// <summary>The settings of the window: one line of text.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Text(TextKey, "Text", "", BeatText.Problem).MayKeepSongText().Explained("Leave it empty to delete the text of this beat."),
    ];

    /// <summary>The window never remembers what was typed: it always opens with the beat's own text.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [TextKey];

    /// <summary>The window opens with the text the beat has now.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) => [(TextKey, BeatAt(screen)?.Text ?? "")];

    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        PositionOf(screen) is { } position ? screen.Apply(new SetBeatTextCommand(position, values.Text(TextKey))) : EditResult.Refused("Place the cursor on a beat first.");

    /// <summary>The first selected beat in the music, else the beat under the cursor; null at the end of the song.</summary>
    private static BeatPosition? PositionOf(EditorScreen screen) =>
        screen.Selection.IsEmpty ? screen.Cursor.Position : screen.Selection.ItemsInMusicOrder[0].Position;

    private static Beat? BeatAt(EditorScreen screen) => PositionOf(screen) is { } position ? Selection.Find(screen.Score, position) : null;
}

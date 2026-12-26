using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Make slashes and Back to notes (Bar menu): the beats of the selected notes are drawn as slashes, and the notes under them stay in the song and still play
/// (the beat keeps its notes; only the way it is drawn changes). A Guitar Pro save keeps the slash on a beat (probes TXT-028, NOT-026); slashes above or below the
/// staff, a slash row, numbered notation and notehead schemes are lost by the file and are not built.
/// </summary>
public static class SlashTool
{
    /// <summary>The Tools menu group (the Technique menu is full; the Bar menu lists the lines).</summary>
    public const string Group = "Note length";

    private const string SlashText = "slash";

    public static Stage3Mark Slash { get; } = new(
        "slash",
        beat => beat.Slashed ? SlashText : null,
        (beat, _) => beat.Slashed = true,
        beat => beat.Slashed = false);

    private const string TabOnlySentence = "Slashes are drawn on the standard staff only. This track shows only the tab.";

    /// <summary>The selected notes' beats are drawn as slashes; on a track that shows only the tab the answer says why none is seen.</summary>
    public static EditResult RunMake(EditorScreen screen, ToolValues values)
    {
        bool isTabOnly = IsOnTabOnlyStaff(screen);
        var result = screen.Apply(new Stage3MarkCommand(screen.Selection.Items, Slash, SlashText));
        if (!result.Success || !isTabOnly)
        {
            return result;
        }

        string message = result.Message.Length > 0 ? $"{result.Message} {TabOnlySentence}" : TabOnlySentence;
        return result with { Message = message };
    }

    private static bool IsOnTabOnlyStaff(EditorScreen screen)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        return notesByBeat.Keys.Any(beat => SlashDrawing.ShowsOnlyTab(beat.Voice.Bar.Staff));
    }

    /// <summary>The selected notes' beats are drawn as notes again.</summary>
    public static EditResult RunBack(EditorScreen screen, ToolValues values) => screen.Apply(new Stage3MarkCommand(screen.Selection.Items, Slash, null));
}

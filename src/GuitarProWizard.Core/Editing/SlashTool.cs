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

    /// <summary>The selected notes' beats are drawn as slashes.</summary>
    public static EditResult RunMake(EditorScreen screen, ToolValues values) => screen.Apply(new Stage3MarkCommand(screen.Selection.Items, Slash, SlashText));

    /// <summary>The selected notes' beats are drawn as notes again.</summary>
    public static EditResult RunBack(EditorScreen screen, ToolValues values) => screen.Apply(new Stage3MarkCommand(screen.Selection.Items, Slash, null));
}

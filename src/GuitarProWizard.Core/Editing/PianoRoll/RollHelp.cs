namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>One line of the roll's help list: the key or the mouse gesture, what it does, and the group it is listed under.</summary>
public sealed record RollHelpRow(string Keys, string Words, string Group);

/// <summary>
/// The help overlay of the piano roll (FR-P11): every key of the roll's scope (<see cref="EditorKeys"/>, so a new key shows here without any more work) and
/// the mouse gestures, in one list that a typed text narrows. A tool that has no key is not listed; Find a tool (Ctrl+Q) finds those.
/// </summary>
public static class RollHelp
{
    public const string KeysGroup = "Keys";
    public const string MouseGroup = "Mouse";

    private static readonly char[] WordBreaks = [' ', ',', '.', '-'];

    /// <summary>The gestures of the mouse in the roll, in the order the guide tells them.</summary>
    private static readonly RollHelpRow[] Gestures =
    [
        new("Click an empty place", "Pencil: put a note there, as long as the grid step", MouseGroup),
        new("Drag a note", "Move it up, down, earlier or later", MouseGroup),
        new("Drag the start or end of a note", "Change its length", MouseGroup),
        new("Shift + drag a note", "Move a copy and leave the first note where it was", MouseGroup),
        new("Drag a box", "Select the notes in it (Select tool, or Ctrl + drag with any tool)", MouseGroup),
        new("Ctrl + click a note", "Add the note to the selection, or take it away", MouseGroup),
        new("Right-drag", "Erase the notes dragged over, with any tool", MouseGroup),
        new("Middle-drag", "Move the view", MouseGroup),
        new("Double-click an empty place", "Add a note", MouseGroup),
        new("Double-click a note", "Select every note of that pitch in the bar", MouseGroup),
        new("Esc, or a right-click, while dragging", "Put the notes back as they were", MouseGroup),
        new("Click a faint note", "Make its track the active track", MouseGroup),
        new("Click a key of the keyboard", "Hear its note", MouseGroup),
        new("Click the ruler", "Put the cursor there", MouseGroup),
        new("Drag along the ruler", "Make a time selection", MouseGroup),
        new("Right-click the ruler", "Loop, time signature, key and bar menu for the bar under the mouse", MouseGroup),
        new("Ctrl + mouse wheel", "Zoom in time", MouseGroup),
        new("Alt + mouse wheel", "Zoom the rows", MouseGroup),
        new("Shift + mouse wheel", "Scroll sideways", MouseGroup),
    ];

    /// <summary>The keys of the roll (those that have a key), then the mouse gestures.</summary>
    public static IReadOnlyList<RollHelpRow> All { get; } =
    [
        .. EditorKeys.All
            .Where(row => row.Scope == EditorKeyScope.Roll && !row.Keys.StartsWith(EditorKeys.NoKey, StringComparison.Ordinal))
            .Select(row => new RollHelpRow(EditorKeys.ShortcutOf(row), row.Words, KeysGroup)),
        .. Gestures,
    ];

    /// <summary>The rows that hold every typed word (in the key, the words or the group, capitals ignored); every row when nothing is typed.</summary>
    public static IReadOnlyList<RollHelpRow> Search(string text)
    {
        var typedWords = text.Split(WordBreaks, StringSplitOptions.RemoveEmptyEntries);
        if (typedWords.Length == 0)
        {
            return All;
        }

        return [.. All.Where(row => typedWords.All(word => Holds(row, word)))];
    }

    private static bool Holds(RollHelpRow row, string word) =>
        row.Keys.Contains(word, StringComparison.OrdinalIgnoreCase)
        || row.Words.Contains(word, StringComparison.OrdinalIgnoreCase)
        || row.Group.Contains(word, StringComparison.OrdinalIgnoreCase);
}

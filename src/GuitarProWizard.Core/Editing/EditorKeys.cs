namespace GuitarProWizard.Core.Editing;

/// <summary>What a key of the Editor does. <see cref="EditorKeyActions"/> runs each one.</summary>
public enum EditorAction
{
    Fret,
    Letter,
    ShorterNote,
    LongerNote,
    Rest,
    Dot,
    Triplet,
    Tie,
    InsertMode,
    PreviousBeat,
    NextBeat,
    Up,
    Down,
    OctaveUp,
    OctaveDown,
    SwitchStaff,
    BarStart,
    BarEnd,
    SongStart,
    SongEnd,
    PageUp,
    PageDown,
    GoToBar,
    ExtendLeft,
    ExtendRight,
    SelectAll,
    Undo,
    Redo,
    Copy,
    Cut,
    Paste,
    Delete,
    OpenSong,
    Save,
    ContextMenu,
    PlayPause,
    StopPlay,
    PreviousBar,
    NextBar,
    RenameSong,
    NextToCheck,
    PreviousTrack,
    NextTrack,
}

/// <summary>One row of the key list: the key (or a range such as 0-9 or A-G), whether Ctrl or Shift is held, what it does, its group and its words.</summary>
public sealed record EditorKey(string Keys, bool Ctrl, bool Shift, EditorAction Action, string Group, string Words);

/// <summary>
/// ScoreShaper's own key list for the Editor (UX-PROPOSAL 3.5): the one place that says which key does what. The window
/// looks a pressed key up here, the tooltips and the shortcuts window take their key words from here, and the tests check
/// that no key is used twice. Key names are the ones of WPF's Key (Left, PageUp, D5, OemMinus, ...).
/// </summary>
public static class EditorKeys
{
    private const string NotesGroup = "Notes";
    private const string MoveGroup = "Move";
    private const string SelectGroup = "Select";
    private const string EditGroup = "Edit";
    private const string PlayGroup = "Play";

    public static readonly IReadOnlyList<EditorKey> All =
    [
        new("0-9", false, false, EditorAction.Fret, NotesGroup, "Fret on the string"),
        new("A-G", false, false, EditorAction.Letter, NotesGroup, "Note on the staff"),
        new("-", false, false, EditorAction.ShorterNote, NotesGroup, "Shorter note"),
        new("+", false, false, EditorAction.LongerNote, NotesGroup, "Longer note"),
        new("R", false, false, EditorAction.Rest, NotesGroup, "Rest"),
        new(".", false, false, EditorAction.Dot, NotesGroup, "Dot"),
        new("T", false, false, EditorAction.Triplet, NotesGroup, "Triplet"),
        new("L", false, false, EditorAction.Tie, NotesGroup, "Tie"),
        new("Insert", false, false, EditorAction.InsertMode, NotesGroup, "Insert mode on or off"),
        new("Left", false, false, EditorAction.PreviousBeat, MoveGroup, "Beat before"),
        new("Right", false, false, EditorAction.NextBeat, MoveGroup, "Next beat"),
        new("Up", false, false, EditorAction.Up, MoveGroup, "String up, or higher note on the staff"),
        new("Down", false, false, EditorAction.Down, MoveGroup, "String down, or lower note on the staff"),
        new("Up", true, false, EditorAction.OctaveUp, MoveGroup, "An octave higher on the staff"),
        new("Down", true, false, EditorAction.OctaveDown, MoveGroup, "An octave lower on the staff"),
        new("Tab", false, false, EditorAction.SwitchStaff, MoveGroup, "Typing goes to the tab or the staff"),
        new("Tab", false, true, EditorAction.SwitchStaff, MoveGroup, "Typing goes to the tab or the staff, the other way"),
        new("Up", true, true, EditorAction.PreviousTrack, MoveGroup, "Previous track"),
        new("Down", true, true, EditorAction.NextTrack, MoveGroup, "Next track"),
        new("Home", false, false, EditorAction.BarStart, MoveGroup, "Start of the bar"),
        new("End", false, false, EditorAction.BarEnd, MoveGroup, "End of the bar"),
        new("Home", true, false, EditorAction.SongStart, MoveGroup, "Start of the song"),
        new("End", true, false, EditorAction.SongEnd, MoveGroup, "Last beat of the song"),
        new("PageUp", false, false, EditorAction.PageUp, MoveGroup, "Page up"),
        new("PageDown", false, false, EditorAction.PageDown, MoveGroup, "Page down"),
        new("G", true, false, EditorAction.GoToBar, MoveGroup, "Go to a bar or page"),
        new("Left", false, true, EditorAction.ExtendLeft, SelectGroup, "Select more to the left"),
        new("Right", false, true, EditorAction.ExtendRight, SelectGroup, "Select more to the right"),
        new("A", true, false, EditorAction.SelectAll, SelectGroup, "Select the whole song"),
        new("Z", true, false, EditorAction.Undo, EditGroup, "Undo"),
        new("Y", true, false, EditorAction.Redo, EditGroup, "Redo"),
        new("C", true, false, EditorAction.Copy, EditGroup, "Copy"),
        new("X", true, false, EditorAction.Cut, EditGroup, "Cut"),
        new("V", true, false, EditorAction.Paste, EditGroup, "Paste"),
        new("Delete", false, false, EditorAction.Delete, EditGroup, "Delete the note or the selection"),
        new("O", true, false, EditorAction.OpenSong, EditGroup, "Open a song"),
        new("S", true, false, EditorAction.Save, EditGroup, "Save the song"),
        new("Space", false, false, EditorAction.PlayPause, PlayGroup, "Play from the cursor, or pause"),
        new("Space", false, true, EditorAction.StopPlay, PlayGroup, "Stop playing"),
        new("PageUp", true, false, EditorAction.PreviousBar, PlayGroup, "Back one bar"),
        new("PageDown", true, false, EditorAction.NextBar, PlayGroup, "Forward one bar"),
        new("F8", false, false, EditorAction.NextToCheck, MoveGroup, "Next unsure note of a song made from audio"),
        new("F2", false, false, EditorAction.RenameSong, EditGroup, "Rename the open song, or the song picked in the files panel"),
        new("Apps", false, false, EditorAction.ContextMenu, EditGroup, "Menu of the selected item (the menu key)"),
        new("F10", false, true, EditorAction.ContextMenu, EditGroup, "Menu of the selected item"),
    ];

    /// <summary>The key's own name: digits, minus, plus and dot are the same key on the main keys and the number pad. WPF's Key has two names for the page keys (same value), and ToString gives either.</summary>
    public static string Normalize(string keyName) => keyName switch
    {
        "Prior" => "PageUp",
        "Next" => "PageDown",
        "OemMinus" or "Subtract" => "-",
        "OemPlus" or "Add" => "+",
        "OemPeriod" or "Decimal" => ".",
        _ when keyName.Length == 2 && keyName[0] == 'D' && char.IsDigit(keyName[1]) => keyName[1].ToString(),
        _ when keyName.Length == 7 && keyName.StartsWith("NumPad", StringComparison.Ordinal) && char.IsDigit(keyName[6]) => keyName[6].ToString(),
        _ => keyName,
    };

    /// <summary>The row for a pressed key, or null when the key does nothing here. Ctrl must match; Shift must match for named keys (arrows, Home) and is free for characters (a plus is Shift and the equals key).</summary>
    public static EditorKey? Find(string keyName, bool ctrl, bool shift)
    {
        string key = Normalize(keyName);
        return All.FirstOrDefault(row => row.Ctrl == ctrl && Contains(row, key) && (key.Length == 1 ? !row.Shift || shift : row.Shift == shift));
    }

    /// <summary>The key words of an action for a tooltip or menu item ("Ctrl+Z", "0-9"); "" when the action has no key.</summary>
    public static string ShortcutOf(EditorAction action) => All.Where(row => row.Action == action).Select(Shortcut).FirstOrDefault() ?? "";

    /// <summary>A tooltip that ends with the key in brackets: "Save the song (Ctrl+S)".</summary>
    public static string WithKey(string words, EditorAction action) => $"{words} ({ShortcutOf(action)})";

    /// <summary>The text of the shortcuts window: each group with a line per key.</summary>
    public static string HelpText() => string.Join("\n\n", All.GroupBy(row => row.Group)
        .Select(group => group.Key + "\n" + string.Join("\n", group.Select(row => $"{Shortcut(row)}  {row.Words}"))));

    /// <summary>Every single key a row stands for (a range gives each of its keys).</summary>
    public static IEnumerable<string> KeysOf(EditorKey row)
    {
        bool isRange = row.Keys.Length == 3 && row.Keys[1] == '-';
        return isRange ? Enumerable.Range(row.Keys[0], row.Keys[2] - row.Keys[0] + 1).Select(code => ((char)code).ToString()) : [row.Keys];
    }

    private static bool Contains(EditorKey row, string key) => KeysOf(row).Contains(key);

    /// <summary>The key words of one row ("Ctrl+Z", "0-9").</summary>
    public static string ShortcutOf(EditorKey row) => Shortcut(row);

    private static string Shortcut(EditorKey row) => (row.Ctrl ? "Ctrl+" : "") + (row.Shift ? "Shift+" : "") + row.Keys;
}

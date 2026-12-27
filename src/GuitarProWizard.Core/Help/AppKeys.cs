using System.Text.RegularExpressions;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Help;

/// <summary>What a key of the main window does. The window runs each one; the shortcuts window lists them.</summary>
public enum AppKeyAction
{
    Guide,
    Settings,
    Shortcuts,
    StartArea,
    EditorArea,
    AudioArea,
    Preview,
    Process,
    PlayOrStop,
    OpenInEditor,
    CopyAsMidi,
    FindSong,
}

/// <summary>One key of the main window: WPF's name for the key (F1, D1, OemComma, ...), whether Ctrl is held, what it does, its group and its words.</summary>
public sealed record AppKey(string KeyName, bool Ctrl, AppKeyAction Action, string Group, string Words);

/// <summary>One line of the shortcuts window: the group it sits in, what it does, and the key as the musician reads it ("Ctrl+1").</summary>
public sealed record ShortcutRow(string Group, string Words, string Caption);

/// <summary>
/// ScoreShaper's own key list for the main window (the Editor has its own, <see cref="EditorKeys"/>): the one place that says
/// which key does what outside the Editor. The window binds the Everywhere keys from here and looks the Start keys up here, and
/// the shortcuts window shows these lists with the Editor keys.
/// </summary>
public static partial class AppKeys
{
    public const string EverywhereGroup = "Everywhere";
    public const string StartGroup = "Start and results";

    /// <summary>The larger headings of the shortcuts window and the guide: where the keys below them work.</summary>
    public const string EditorSection = "In the Editor";
    public const string RollSection = "In the piano roll (click the roll first)";

    /// <summary>A comma, dot or hyphen directly after a plus sign is the key itself ("Ctrl+."), so it cuts no words.</summary>
    [GeneratedRegex(@" |(?<!\+)[,.\-]")]
    private static partial Regex WordBreaks();

    public static readonly IReadOnlyList<AppKey> All =
    [
        new("F1", false, AppKeyAction.Guide, EverywhereGroup, "Help"),
        new("OemComma", true, AppKeyAction.Settings, EverywhereGroup, "All settings"),
        new("D1", true, AppKeyAction.StartArea, EverywhereGroup, "Start"),
        new("D2", true, AppKeyAction.EditorArea, EverywhereGroup, "Editor"),
        new("D3", true, AppKeyAction.AudioArea, EverywhereGroup, "Audio"),
        new("F1", true, AppKeyAction.Shortcuts, EverywhereGroup, "This list (Ctrl+/ works too)"),
        new("F5", false, AppKeyAction.Preview, StartGroup, "Preview"),
        new("Enter", true, AppKeyAction.Process, StartGroup, "Process"),
        new("Space", false, AppKeyAction.PlayOrStop, StartGroup, "Play or pause a part; open or close a song"),
        new("Enter", false, AppKeyAction.OpenInEditor, StartGroup, "Open in the Editor"),
        new("C", true, AppKeyAction.CopyAsMidi, StartGroup, "Copy as MIDI"),
        new("F", true, AppKeyAction.FindSong, StartGroup, "Find a song or part"),
    ];

    /// <summary>
    /// Ctrl+/ also opens the shortcuts window, as it did before Ctrl+F1 (the F1 keys are the same on every keyboard layout; "/" is
    /// not). It is no row of <see cref="All"/>, so the list and the menu show only Ctrl+F1; the window binds it beside the rows.
    /// </summary>
    public static readonly AppKey ShortcutsSecondKey = new("OemQuestion", true, AppKeyAction.Shortcuts, EverywhereGroup, "This list");

    /// <summary>
    /// The Start keys the window runs itself in the results table and on the notes strip (they depend on which row or strip has the
    /// keyboard, so they are no <see cref="AppKey"/> rows); they are listed so the shortcuts window and the guide show them.
    /// </summary>
    public static readonly IReadOnlyList<ShortcutRow> StartTableRows =
    [
        new(StartGroup, "Show the parts of a song (a song row of the results table)", "Right"),
        new(StartGroup, "Hide the parts of a song; on a part, go back to its song row", "Left"),
        new(StartGroup, "Move the play line one beat (click the notes strip first)", "Left / Right"),
        new(StartGroup, "Mark bars from the play line (click the notes strip first)", "Shift+Left / Shift+Right"),
        new(StartGroup, "Clear the marked bars (click the notes strip first)", "Esc"),
    ];

    /// <summary>True for a key of the window that acts once however long it is held: the Everywhere keys, Open, Save, Preview and Process.</summary>
    public static bool ActsOncePerPress(string keyName, bool ctrl) => (ctrl && keyName is "O" or "S" or "OemQuestion" or "Oem2")
        || Find(keyName, ctrl) is { Group: EverywhereGroup } or { Action: AppKeyAction.Preview or AppKeyAction.Process };

    /// <summary>The row for a pressed key, or null when the key has no job in the main window.</summary>
    public static AppKey? Find(string keyName, bool ctrl)
    {
        // WPF names the Enter key "Return" (Key.Enter.ToString() gives "Return"); the list stores "Enter".
        string name = keyName == "Return" ? "Enter" : keyName;
        return All.FirstOrDefault(key => key.KeyName == name && key.Ctrl == ctrl);
    }

    /// <summary>The key as the musician reads it: "Ctrl+1", "F5", "Ctrl+,".</summary>
    public static string Caption(AppKey key) => (key.Ctrl ? "Ctrl+" : "") + key.KeyName switch
    {
        "OemComma" => ",",
        "OemQuestion" => "/",
        _ when key.KeyName.Length == 2 && key.KeyName[0] == 'D' && char.IsDigit(key.KeyName[1]) => key.KeyName[1].ToString(),
        _ => key.KeyName,
    };

    /// <summary>The key of an action as the musician reads it, for a menu item's right side ("F1", "Ctrl+,").</summary>
    public static string CaptionOf(AppKeyAction action) => Caption(All.First(key => key.Action == action));

    /// <summary>A tooltip that ends with the key in brackets: "Start (Ctrl+1)".</summary>
    public static string WithKey(string words, AppKeyAction action) => $"{words} ({CaptionOf(action)})";

    /// <summary>
    /// F6 and Shift+F6 move the keyboard between the parts of the Editor. The Editor window runs them before any tool key, so no
    /// EditorKeys row may use F6; they are listed here so the shortcuts window shows them (in the Editor's Move group).
    /// </summary>
    public static readonly IReadOnlyList<ShortcutRow> EditorPartRows =
    [
        new("Move", "To the next part: files, toolbar, notices and check bar, music, piano roll, song overview, fretboard, percussion, track strip, status line, details panel", "F6"),
        new("Move", "To the part before", "Shift+F6"),
    ];

    /// <summary>Every line of the shortcuts window, in the order of <see cref="Groups"/>: Everywhere, Start and results, the Editor's groups (Notes, Move, File, Check ...), then the piano roll's keys and mouse gestures.</summary>
    public static IReadOnlyList<ShortcutRow> Rows()
    {
        var appRows = All.Select(key => new ShortcutRow(key.Group, key.Words, Caption(key))).Concat(StartTableRows);
        var editorRows = EditorKeys.All.Where(EditorKeys.HasKey).Select(key => new ShortcutRow(key.Group, EditorKeys.LineWords(key), EditorKeys.ShortcutOf(key))).Append(new ShortcutRow(EditorKeys.NoteLetterRow.Group, EditorKeys.NoteLetterRow.Words, EditorKeys.ShortcutOf(EditorKeys.NoteLetterRow)));
        List<string> order = [.. Groups()];
        return [.. appRows.Concat(editorRows).Concat(EditorPartRows).Concat(RollHelp.CtrlKeyRows).Concat(RollHelp.MouseRows).OrderBy(row => order.IndexOf(row.Group))];
    }

    /// <summary>The headings of the shortcuts window in their order: the two main-window groups, the Editor's groups in the order of EditorKeys, then the piano roll's keys (they work only while the roll has the keyboard) and its mouse gestures.</summary>
    public static IReadOnlyList<string> Groups()
    {
        var editorGroups = EditorKeys.All.Where(EditorKeys.HasKey).Select(key => key.Group).Distinct().ToList();
        return [EverywhereGroup, StartGroup, .. editorGroups.Where(group => group != EditorKeys.RollGroup), .. editorGroups.Where(group => group == EditorKeys.RollGroup), RollHelp.MouseGroup];
    }

    /// <summary>The larger heading a group sits under ("In the Editor"), or "" for the main-window groups, which need none.</summary>
    public static string SectionOf(string group) => group switch
    {
        EverywhereGroup or StartGroup => "",
        EditorKeys.RollGroup or RollHelp.MouseGroup => RollSection,
        _ => EditorSection,
    };

    /// <summary>
    /// The lines that hold every typed word in their action, key or group (letters of any case); an empty search keeps every line.
    /// Words are split at spaces, commas, dots and hyphens, but not at the key after a plus sign; a search of only such signs ("." or "+") is looked for as typed.
    /// </summary>
    public static IReadOnlyList<ShortcutRow> Filter(IEnumerable<ShortcutRow> rows, string search)
    {
        string text = search.Trim();
        // The list writes the minus key as a word.
        string[] typedWords = [.. WordBreaks().Split(text.Replace("+-", "+Minus", StringComparison.Ordinal)).Where(word => word.Length > 0)];
        if (typedWords.Length == 0)
        {
            typedWords = text.Length == 0 ? [] : [text];
        }

        return [.. rows.Where(row => typedWords.All(word => Holds(row, word)))];
    }

    private static bool Holds(ShortcutRow row, string word) =>
        row.Words.Contains(word, StringComparison.OrdinalIgnoreCase)
        || row.Caption.Contains(word, StringComparison.OrdinalIgnoreCase)
        || row.Group.Contains(word, StringComparison.OrdinalIgnoreCase);
}

using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Core.Editing;

/// <summary>A key as a person presses it: the key's own name (see <see cref="EditorKeys.Normalize"/>) and whether Ctrl, Shift or Alt is held. <see cref="Text"/> is how the settings file keeps it ("Ctrl+Shift+PageUp").</summary>
public sealed record KeyChord(string Key, bool Ctrl, bool Shift, bool Alt)
{
    private const string CtrlWord = "Ctrl+";
    private const string AltWord = "Alt+";
    private const string ShiftWord = "Shift+";

    public static KeyChord Of(string keyName, bool ctrl, bool shift, bool alt) => new(EditorKeys.Normalize(keyName), ctrl, shift, alt);

    public string Text => (Ctrl ? CtrlWord : "") + (Alt ? AltWord : "") + (Shift ? ShiftWord : "") + Key;

    /// <summary>The key words of the settings file back as a key; null when they are empty or not a key ("Ctrl" alone).</summary>
    public static KeyChord? Parse(string? text)
    {
        string rest = text?.Trim() ?? "";
        bool ctrl = false;
        bool alt = false;
        bool shift = false;
        while (true)
        {
            if (!ctrl && rest.Length > CtrlWord.Length && rest.StartsWith(CtrlWord, StringComparison.Ordinal))
            {
                ctrl = true;
                rest = rest[CtrlWord.Length..];
            }
            else if (!alt && rest.Length > AltWord.Length && rest.StartsWith(AltWord, StringComparison.Ordinal))
            {
                alt = true;
                rest = rest[AltWord.Length..];
            }
            else if (!shift && rest.Length > ShiftWord.Length && rest.StartsWith(ShiftWord, StringComparison.Ordinal))
            {
                shift = true;
                rest = rest[ShiftWord.Length..];
            }
            else
            {
                break;
            }
        }

        bool isKeyName = rest.Length == 1 ? !char.IsWhiteSpace(rest[0]) : rest.Length > 1 && rest.All(char.IsLetterOrDigit);
        bool isModifierName = rest is "Ctrl" or "Alt" or "Shift";
        return isKeyName && !isModifierName ? Of(rest, ctrl, shift, alt) : null;
    }
}

/// <summary>
/// Puts the person's own keys (the settings' action name to key words) over the default key rows. The one rule that decides whether a key
/// may be taken lives here, so the settings page and the loading of a saved file agree.
/// </summary>
public static class EditorKeyOverrides
{
    private const string NoteLetters = "ABCDEFG";
    private const string PartKey = "F6";
    private static readonly EditorAction[] GivesWayToOwnKeys = [EditorAction.RollScrollBack, EditorAction.RollScrollOn];

    /// <summary>The rows with each valid own key put on the first row of its action (an action's other rows keep their keys). Unknown action names, texts that are not a key, actions with a range of keys (the digits) and keys that clash are left out, so a hand-edited file never breaks the Editor.</summary>
    public static IReadOnlyList<EditorKey> Apply(IReadOnlyList<EditorKey> defaults, IReadOnlyDictionary<string, string> overrides)
    {
        var wanted = ReadValid(defaults, overrides);
        if (wanted.Count == 0)
        {
            return defaults;
        }

        while (true)
        {
            var rows = Build(defaults, wanted);
            GiveWay(rows, wanted);
            var refused = wanted.Keys.Where(action => FindProblem(rows, rows.First(row => row.Action == action)) is not null).ToList();
            if (refused.Count == 0)
            {
                return rows;
            }

            refused.ForEach(action => wanted.Remove(action));
        }
    }

    /// <summary>
    /// The roll's two scroll rows came after people had chosen their keys: an own key of another roll action on Page Up or Page Down stays,
    /// and the scroll row has no key. On the settings page their keys are taken like every other.
    /// </summary>
    private static void GiveWay(List<EditorKey> rows, Dictionary<EditorAction, KeyChord> wanted)
    {
        foreach (var action in GivesWayToOwnKeys.Where(action => !wanted.ContainsKey(action)))
        {
            int index = rows.FindIndex(row => row.Action == action);
            if (index >= 0 && IsOwnKeyOfAnother(rows, rows[index], wanted))
            {
                rows[index] = rows[index] with { Keys = EditorKeys.NoKey + action };
            }
        }
    }

    private static bool IsOwnKeyOfAnother(List<EditorKey> rows, EditorKey scrollRow, Dictionary<EditorAction, KeyChord> wanted) =>
        rows.Any(row => row.Action != scrollRow.Action && wanted.ContainsKey(row.Action) && row.Scope == scrollRow.Scope
            && row.Alt == scrollRow.Alt && row.Ctrl == scrollRow.Ctrl && row.Shift == scrollRow.Shift
            && EditorKeys.Normalize(row.Keys) == scrollRow.Keys);

    /// <summary>
    /// Why this row's key cannot be taken (it could never work, or the sentence says which action has it), or null when it is free. The row's own action
    /// is never a clash.
    /// </summary>
    public static string? FindProblem(IReadOnlyList<EditorKey> rows, EditorKey row)
    {
        string key = EditorKeys.Normalize(row.Keys);
        string shortcut = EditorKeys.ShortcutOf(row);
        // The standard key of an action can always be typed again (B for Bend), so only a clash can refuse it.
        if (!IsStandardKey(row) && NeverWorks(row, key, shortcut) is { } never)
        {
            return never;
        }

        var other = rows.FirstOrDefault(candidate => candidate.Action != row.Action && candidate.Scope == row.Scope && candidate.Alt == row.Alt
            && candidate.Ctrl == row.Ctrl && candidate.Shift == row.Shift && EditorKeys.HasKey(candidate) && EditorKeys.Contains(candidate, key));
        if (other is not null)
        {
            string where = other.Scope == EditorKeyScope.Roll ? " in the piano roll" : "";
            return $"{shortcut} is already the key of \"{EditorKeyBindings.ActionName(other.Action)}\"{where}.";
        }

        var appKey = AppKeys.All.Append(AppKeys.ShortcutsSecondKey)
            .FirstOrDefault(candidate => candidate.Group == AppKeys.EverywhereGroup && candidate.Ctrl == row.Ctrl && !row.Alt && !row.Shift && EditorKeys.Normalize(candidate.KeyName) == key);
        return appKey is null ? null : $"{shortcut} is already used in the whole window: {appKey.Words}.";
    }

    /// <summary>Why the Editor window or the piano roll would never run an action with this key, or null.</summary>
    private static string? NeverWorks(EditorKey row, string key, string shortcut)
    {
        if (key == PartKey && !row.Ctrl && !row.Alt)
        {
            return $"{shortcut} cannot be used: F6 and Shift+F6 move between the parts of the Editor.";
        }

        if (row.Scope == EditorKeyScope.Roll)
        {
            return row.Ctrl || row.Alt ? $"{shortcut} cannot be used: in the piano roll an action takes a plain key, or Shift and a key." : null;
        }

        if (!row.Ctrl && !row.Alt && key.Length == 1 && NoteLetters.Contains(key[0]))
        {
            return $"{shortcut} cannot be used: the letters A to G are kept for notes.";
        }

        return row.Alt && !row.Ctrl ? AltProblem(row, key, shortcut) : null;
    }

    /// <summary>Alt with a menu's letter opens the menu; the music drops every other key with Alt, so only the window's own actions keep it.</summary>
    private static string? AltProblem(EditorKey row, string key, string shortcut)
    {
        var menu = row.Shift || key.Length != 1 ? null : EditorMenuBar.Menus.FirstOrDefault(candidate => candidate.AccessLetter == key[0]);
        if (menu is not null)
        {
            return $"{shortcut} cannot be used: it opens the {menu.Title} menu.";
        }

        return EditorKeys.IsRunByWindow(row.Action) ? null : $"{shortcut} cannot be used for this: in the music a key with Alt does nothing. Add Ctrl, or use another key.";
    }

    private static bool IsStandardKey(EditorKey row)
    {
        var standard = EditorKeys.Defaults.First(candidate => candidate.Action == row.Action);
        return KeyChord.Of(standard.Keys, standard.Ctrl, standard.Shift, standard.Alt) == KeyChord.Of(row.Keys, row.Ctrl, row.Shift, row.Alt);
    }

    private static Dictionary<EditorAction, KeyChord> ReadValid(IReadOnlyList<EditorKey> defaults, IReadOnlyDictionary<string, string> overrides)
    {
        var wanted = new Dictionary<EditorAction, KeyChord>();
        foreach (var (name, text) in overrides)
        {
            // A number in the name would parse as an action too; only the names count.
            bool isActionName = name.Length > 0 && char.IsLetter(name[0]) && Enum.TryParse(name, out EditorAction action) && Enum.IsDefined(action);
            if (!isActionName || KeyChord.Parse(text) is not { } chord)
            {
                continue;
            }

            var named = Enum.Parse<EditorAction>(name);
            if (defaults.FirstOrDefault(row => row.Action == named) is { } first && CanChange(first))
            {
                wanted[named] = chord;
            }
        }

        return wanted;
    }

    /// <summary>A row with one key can be changed; a row for a range of keys (0-9, 1-4) stands for many and cannot.</summary>
    public static bool CanChange(EditorKey row) => EditorKeys.KeysOf(row).Take(2).Count() == 1;

    /// <summary>The rows with the chord put on the first row of each action in <paramref name="wanted"/>.</summary>
    public static List<EditorKey> Build(IReadOnlyList<EditorKey> defaults, IReadOnlyDictionary<EditorAction, KeyChord> wanted)
    {
        var rows = defaults.ToList();
        foreach (var (action, chord) in wanted)
        {
            int index = rows.FindIndex(row => row.Action == action);
            rows[index] = rows[index] with { Keys = chord.Key, Ctrl = chord.Ctrl, Shift = chord.Shift, Alt = chord.Alt };
        }

        return rows;
    }
}

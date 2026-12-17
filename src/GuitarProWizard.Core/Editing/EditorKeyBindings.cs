namespace GuitarProWizard.Core.Editing;

/// <summary>One line of the Editor keys list in the settings: an action, where it works, what it does and its key now.</summary>
public sealed record KeyBindingRow(EditorAction Action, string Name, string Group, string Words, string Key, bool IsChanged, bool CanChange);

/// <summary>
/// The logic of the Editor keys list on the settings page: the list with its search, changing a key (the next key pressed becomes it,
/// Esc cancels), reset one and reset all. It works on the settings' own-keys dictionary and tells <paramref name="changed"/> after each change, so the page
/// can save the settings and make the new keys live (<see cref="EditorKeys.UseOverrides"/>). The rules for a free key are in <see cref="EditorKeyOverrides"/>.
/// </summary>
public sealed class EditorKeyBindings(Dictionary<string, string> overrides, Action? changed = null)
{
    private const string NotChangeable = "This key stands for a range of keys and cannot be changed.";
    private static readonly HashSet<string> ModifierKeyNames = ["LeftCtrl", "RightCtrl", "LeftShift", "RightShift", "LeftAlt", "RightAlt", "System", "LWin", "RWin"];

    /// <summary>The action being changed (the next key pressed becomes its key); null when none is.</summary>
    public EditorAction? Changing { get; private set; }

    /// <summary>What happened last, in plain words: the key taken, or why it was refused; "" before anything did.</summary>
    public string Message { get; private set; } = "";

    /// <summary>The name of an action in the list and in a refusal: a tool's menu name, else the action's name in words ("PreviousBeat" is "Previous beat").</summary>
    public static string ActionName(EditorAction action)
    {
        if (EditorTools.Registry.ForAction(action) is { } tool)
        {
            return tool.Label;
        }

        return string.Concat(action.ToString().Select((letter, index) => index > 0 && char.IsUpper(letter) ? " " + char.ToLowerInvariant(letter) : letter.ToString()));
    }

    /// <summary>Every action with a key row, in the order of the key list, that matches <paramref name="search"/> (every word of it in the name, group, words or key; empty lists all).</summary>
    public IReadOnlyList<KeyBindingRow> Rows(string search = "")
    {
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var rows = EditorKeyOverrides.Apply(EditorKeys.Defaults, overrides);
        return rows.GroupBy(row => row.Action).Select(group => RowOf(group.First()))
            .Where(row => words.All(word => Matches(row, word))).ToList();
    }

    /// <summary>Starts changing the key of an action. Refused (with the message) for a range of keys such as the digits.</summary>
    public void BeginChange(EditorAction action)
    {
        Changing = null;
        Message = "";
        var row = EditorKeyOverrides.Apply(EditorKeys.Defaults, overrides).FirstOrDefault(candidate => candidate.Action == action);
        if (row is null || !EditorKeyOverrides.CanChange(row))
        {
            Message = NotChangeable;
            return;
        }

        Changing = action;
        Message = $"Press the new key for \"{ActionName(action)}\" (Esc cancels).";
    }

    /// <summary>A key was pressed while changing: Esc cancels, a key by itself (Ctrl, Shift) waits for the key it goes with, any other key is tried as the new key. Nothing happens when no change was begun.</summary>
    public void Press(string keyName, bool ctrl, bool shift, bool alt)
    {
        if (Changing is not { } action || ModifierKeyNames.Contains(keyName))
        {
            return;
        }

        if (keyName == "Escape" && !ctrl && !shift && !alt)
        {
            Changing = null;
            Message = "";
            return;
        }

        string? refusal = TrySet(action, KeyChord.Of(keyName, ctrl, shift, alt));
        if (refusal is null)
        {
            Changing = null;
        }
    }

    /// <summary>Gives the action this key. Null when it worked; else the refusal in words (it names the action that has the key). The same message is in <see cref="Message"/>.</summary>
    public string? TrySet(EditorAction action, KeyChord chord)
    {
        var rows = EditorKeyOverrides.Apply(EditorKeys.Defaults, overrides);
        int index = rows.ToList().FindIndex(row => row.Action == action);
        if (index < 0 || !EditorKeyOverrides.CanChange(rows[index]))
        {
            return Refuse(NotChangeable);
        }

        var candidate = rows[index] with { Keys = chord.Key, Ctrl = chord.Ctrl, Shift = chord.Shift, Alt = chord.Alt };
        if (EditorKeyOverrides.FindProblem(rows, candidate) is { } problem)
        {
            return Refuse(problem);
        }

        var original = EditorKeys.Defaults.First(row => row.Action == action);
        bool isDefault = chord == KeyChord.Of(original.Keys, original.Ctrl, original.Shift, original.Alt);
        if (isDefault)
        {
            overrides.Remove(action.ToString());
        }
        else
        {
            overrides[action.ToString()] = chord.Text;
        }

        Message = $"\"{ActionName(action)}\" is now {EditorKeys.ShortcutOf(candidate)}.";
        changed?.Invoke();
        return null;
    }

    /// <summary>Gives the action its default key back.</summary>
    public void Reset(EditorAction action)
    {
        Changing = null;
        if (!overrides.Remove(action.ToString()))
        {
            return;
        }

        Message = $"\"{ActionName(action)}\" has its own key again.";
        changed?.Invoke();
    }

    /// <summary>Gives every action its default key back.</summary>
    public void ResetAll()
    {
        Changing = null;
        if (overrides.Count == 0)
        {
            return;
        }

        overrides.Clear();
        Message = "Every action has its own key again.";
        changed?.Invoke();
    }

    /// <summary>Stops a change that was begun (the page was left).</summary>
    public void CancelChange()
    {
        Changing = null;
        Message = "";
    }

    private string Refuse(string sentence)
    {
        Message = sentence;
        return sentence;
    }

    private KeyBindingRow RowOf(EditorKey row)
    {
        string key = EditorKeys.HasKey(row) ? EditorKeys.ShortcutOf(row) : "No key";
        bool isChanged = overrides.ContainsKey(row.Action.ToString()) && EditorKeys.Defaults.First(candidate => candidate.Action == row.Action) != row;
        return new KeyBindingRow(row.Action, ActionName(row.Action), row.Group, EditorKeys.LineWords(row), key, isChanged, EditorKeyOverrides.CanChange(row));
    }

    private static bool Matches(KeyBindingRow row, string word) =>
        row.Name.Contains(word, StringComparison.OrdinalIgnoreCase) || row.Group.Contains(word, StringComparison.OrdinalIgnoreCase)
        || row.Words.Contains(word, StringComparison.OrdinalIgnoreCase) || row.Key.Contains(word, StringComparison.OrdinalIgnoreCase);
}

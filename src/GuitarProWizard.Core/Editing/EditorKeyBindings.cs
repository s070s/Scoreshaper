namespace GuitarProWizard.Core.Editing;

/// <summary>One line of the Editor keys list in the settings: an action, where it works, what it does and its key now.</summary>
public sealed record KeyBindingRow(EditorAction Action, string Name, string Group, string Words, string Key, bool IsChanged, bool CanChange)
{
    /// <summary>The words of an action without a key, as the list shows them.</summary>
    public const string NoKeyText = "No key";

    /// <summary>What a screen reader says for the Change button of the row ("Change the key of Undo, now Ctrl+Z").</summary>
    public string ChangeName => $"Change the key of {Name}, {(Key == NoKeyText ? "no key" : $"now {Key}")}";
}

/// <summary>
/// The logic of the Editor keys list on the settings page: the list with its search, changing a key (the next key pressed becomes it,
/// Esc cancels), reset one and reset all. It works on the settings' own-keys dictionary and tells <paramref name="changed"/> after each change, so the page
/// can save the settings and make the new keys live (<see cref="EditorKeys.UseOverrides"/>). The rules for a free key are in <see cref="EditorKeyOverrides"/>.
/// </summary>
public sealed class EditorKeyBindings(Dictionary<string, string> overrides, Action? changed = null)
{
    private const string NotChangeable = "This key stands for a range of keys and cannot be changed.";
    private static readonly HashSet<string> ModifierKeyNames = ["LeftCtrl", "RightCtrl", "LeftShift", "RightShift", "LeftAlt", "RightAlt", "System", "LWin", "RWin"];

    /// <summary>Whether the key is Ctrl, Shift, Alt or Windows by itself.</summary>
    public static bool IsModifierKey(string keyName) => ModifierKeyNames.Contains(keyName);

    /// <summary>The action being changed (the next key pressed becomes its key); null when none is.</summary>
    public EditorAction? Changing { get; private set; }

    /// <summary>What happened last, in plain words: the key taken, or why it was refused; "" before anything did.</summary>
    public string Message { get; private set; } = "";

    // The actions that have no line in the menu bar and are no tool: the keys of the piano roll and a few of the score.
    private static readonly Dictionary<EditorAction, string> NamesWithoutALine = new()
    {
        [EditorAction.Letter] = "Note letter",
        [EditorAction.EnterNote] = "Enter note",
        [EditorAction.ActiveVoice] = "Choose voice",
        [EditorAction.ContextMenu] = "Context menu",
        [EditorAction.SelectAlternating] = "Select every Nth beat",
        [EditorAction.RollPencil] = "Pencil tool",
        [EditorAction.RollSelect] = "Select tool",
        [EditorAction.RollStamp] = "Stamp tool",
        [EditorAction.RollStampPlace] = "Place chord or select note",
        [EditorAction.RollErase] = "Erase tool while held",
        [EditorAction.RollCut] = "Cut tool",
        [EditorAction.RollBrush] = "Brush tool",
        [EditorAction.RollPoint] = "Point tool",
        [EditorAction.RollZoomFit] = "Zoom to fit",
        [EditorAction.RollUp] = "Notes up",
        [EditorAction.RollDown] = "Notes down",
        [EditorAction.RollLeft] = "Notes earlier",
        [EditorAction.RollRight] = "Notes later",
        [EditorAction.RollBeatLeft] = "Notes a beat earlier",
        [EditorAction.RollBeatRight] = "Notes a beat later",
        [EditorAction.RollScrollBack] = "Scroll back",
        [EditorAction.RollScrollOn] = "Scroll on",
        [EditorAction.RollDelete] = "Delete notes",
        [EditorAction.RollCancel] = "Cancel drag",
        [EditorAction.RollInsertNote] = "Add note at the cursor",
        [EditorAction.RollQuantize] = "Quantize selected notes",
        [EditorAction.RollQuantizeSettings] = "Quantize settings",
        [EditorAction.RollStrum] = "Strum a chord",
        [EditorAction.RollStrumSettings] = "Strum settings",
        [EditorAction.RollOctaveDown] = "Keyboard piano octave down",
        [EditorAction.RollOctaveUp] = "Keyboard piano octave up",
    };

    /// <summary>
    /// The name of an action in the list and in a refusal: the words of its menu bar line without the sign, else a tool's name, else a short written
    /// name. The Move to voice lines are short for their submenu, so those keep the tool's name.
    /// </summary>
    public static string ActionName(EditorAction action)
    {
        bool keepsToolName = action is >= EditorAction.MoveToVoice1 and <= EditorAction.MoveToVoice4;
        var line = keepsToolName ? null : EditorMenuBar.Menus.SelectMany(menu => menu.Lines).FirstOrDefault(item => item.Action == action);
        if (line is not null)
        {
            return line.Label.Replace(EditorMenuBar.DialogMark, "", StringComparison.Ordinal);
        }

        if (EditorTools.Registry.ForAction(action) is { } tool)
        {
            return tool.Label;
        }

        if (NamesWithoutALine.TryGetValue(action, out string? written))
        {
            return written;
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

    /// <summary>The line above a list that the search left empty.</summary>
    public const string NothingFound = "No action matches.";

    /// <summary>The line above the listed rows: <see cref="NothingFound"/> for none, else what the last change said.</summary>
    public string MessageFor(IReadOnlyCollection<KeyBindingRow> rows) => rows.Count == 0 ? NothingFound : Message;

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

        var alsoReset = ResetHoldersOfDefaultKeys(action);
        Message = alsoReset.Count == 0
            ? $"\"{ActionName(action)}\" has its own key again."
            : $"\"{ActionName(action)}\" has its own key again, so {SentenceList(alsoReset)} went back to {(alsoReset.Count == 1 ? "its own key" : "their own keys")} too.";
        changed?.Invoke();
    }

    /// <summary>
    /// The actions that were given a default key of an action that just went back lose their own key too, so no entry stays in the settings that the Editor
    /// would leave out without a word. Each of them goes back in turn, and its default key may be taken as well. Returns their quoted names.
    /// </summary>
    private List<string> ResetHoldersOfDefaultKeys(EditorAction first)
    {
        var goneBack = new Queue<EditorAction>([first]);
        var names = new List<string>();
        while (goneBack.TryDequeue(out var action))
        {
            var standard = EditorKeys.Defaults.First(row => row.Action == action);
            foreach (var holder in HoldersOf(standard))
            {
                overrides.Remove(holder.ToString());
                names.Add($"\"{ActionName(holder)}\"");
                goneBack.Enqueue(holder);
            }
        }

        return names;
    }

    /// <summary>The other actions whose own key is the key of this row, in the same place: a key of the piano roll never clashes with one of the Editor.</summary>
    private List<EditorAction> HoldersOf(EditorKey standard) => EditorKeys.Defaults.GroupBy(row => row.Action).Select(group => group.First())
        .Where(row => row.Action != standard.Action && row.Scope == standard.Scope && overrides.TryGetValue(row.Action.ToString(), out var text)
            && KeyChord.Parse(text) is { } own && own.Ctrl == standard.Ctrl && own.Shift == standard.Shift && own.Alt == standard.Alt
            && EditorKeys.Contains(standard, own.Key))
        .Select(row => row.Action).ToList();

    /// <summary>"A", "A and B" or "A, B and C".</summary>
    private static string SentenceList(List<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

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
        string key = EditorKeys.HasKey(row) ? EditorKeys.ShortcutOf(row) : KeyBindingRow.NoKeyText;
        bool isChanged = overrides.ContainsKey(row.Action.ToString()) && EditorKeys.Defaults.First(candidate => candidate.Action == row.Action) != row;
        return new KeyBindingRow(row.Action, ActionName(row.Action), row.Group, EditorKeys.LineWords(row), key, isChanged, EditorKeyOverrides.CanChange(row));
    }

    private static bool Matches(KeyBindingRow row, string word) =>
        row.Name.Contains(word, StringComparison.OrdinalIgnoreCase) || row.Group.Contains(word, StringComparison.OrdinalIgnoreCase)
        || row.Words.Contains(word, StringComparison.OrdinalIgnoreCase) || row.Key.Contains(word, StringComparison.OrdinalIgnoreCase);
}

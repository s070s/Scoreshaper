namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The saved items of one tool (remap tables, bend presets, tunings...), as the tool dialog's buttons use them: Load puts a saved item into the
/// settings, Save keeps the settings under a name, Rename and Delete change the list. Every action gives "" when it worked, else the sentence
/// that says why not. <see cref="ReplacedKeys"/> are the tool's older rows for the same actions; the dialog leaves them out (at their defaults).
/// </summary>
public interface ISavedToolItems
{
    /// <summary>What one item is called in sentences and on the buttons ("table", "preset").</summary>
    string Word { get; }

    /// <summary>The saved names now.</summary>
    IReadOnlyList<string> Names { get; }

    /// <summary>The setting keys of the older action rows that these buttons replace.</summary>
    IReadOnlyCollection<string> ReplacedKeys { get; }

    /// <summary>The settings with the saved item put into them.</summary>
    (ToolValues Values, string Problem) Load(string name, ToolValues values);

    string Save(string name, ToolValues values);

    string Rename(string name, string newName);

    /// <summary>Why <see cref="Rename"/> would refuse the new name, asked while the name window is open; nothing is changed.</summary>
    string RenameProblem(string name, string newName) => "";

    string Delete(string name);

    /// <summary>Why the item of this name can never be replaced, renamed or deleted, so nothing is asked about it; "" when it can.</summary>
    string ProblemOfChange(string name) => "";

    /// <summary>What is said after a load that worked.</summary>
    string LoadedSentence(string name) => $"Loaded the {Word} {name}.";
}

/// <summary>Saved items made from four functions, for a tool whose store keeps one kind of item under names.</summary>
public sealed class SavedToolItems(
    string word,
    Func<IReadOnlyList<string>> names,
    IReadOnlyCollection<string> replacedKeys,
    Func<string, ToolValues, (ToolValues, string)> load,
    Func<string, ToolValues, string> save,
    Func<string, string, string> rename,
    Func<string, string> delete,
    Func<string, string>? problemOfChange = null,
    Func<string, string>? loadedSentence = null,
    Func<string, string, string>? renameProblem = null) : ISavedToolItems
{
    public string Word => word;

    public IReadOnlyList<string> Names => names();

    public IReadOnlyCollection<string> ReplacedKeys => replacedKeys;

    public (ToolValues Values, string Problem) Load(string name, ToolValues values) => load(name, values);

    public string Save(string name, ToolValues values) => save(name, values);

    public string Rename(string name, string newName) => rename(name, newName);

    public string RenameProblem(string name, string newName) => renameProblem?.Invoke(name, newName) ?? "";

    public string Delete(string name) => delete(name);

    public string ProblemOfChange(string name) => problemOfChange?.Invoke(name) ?? "";

    public string LoadedSentence(string name) => loadedSentence?.Invoke(name) ?? $"Loaded the {word} {name}.";
}

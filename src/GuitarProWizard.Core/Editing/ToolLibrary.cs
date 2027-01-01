using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What a tool with plain-text settings (Chord to arpeggio, Chord to strum, and the generators to come) needs to save its settings in the Pattern library
/// (<see cref="PatternLibraryTool.Store"/>) under a name and load them again: two dialog fields (<see cref="Fields"/>) and <see cref="Resolve"/>, which a
/// tool calls with its own kind (<see cref="PatternKinds"/> or its own text), the keys of the settings that make the pattern, and the dialog values.
/// A saved pattern keeps those settings only (not a seed, not the library fields); loading puts them over the dialog values, skipping a saved value
/// that no longer suits its field (the load sentence names it). The file holds the fixed key of a choice, as the tool settings file does.
/// </summary>
internal static class ToolLibrary
{
    private const string ActionKey = "libraryAction";
    private const string NameKey = "libraryName";
    private const string UseSettings = "Use the settings";
    private const string LoadPattern = "Load the library pattern";
    private const string SavePattern = "Save the settings to the library";

    /// <summary>The two dialog rows: what to do with the library, and the pattern's name.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(ActionKey, "Pattern library", UseSettings, UseSettings, LoadPattern, SavePattern).WithKeys("use-settings", "load", "save"),
        ToolField.Text(NameKey, "Library pattern name", ""),
    ];

    /// <summary>The tool's patterns in the library for the dialog's buttons: Load puts a pattern's settings in the rows, Save keeps the rows' settings.</summary>
    public static ISavedToolItems Saved(string kind, string folder, IReadOnlyList<ToolField> fields, IReadOnlyList<string> settingKeys) => new SavedToolItems(
        "pattern",
        () => PatternLibraryTool.Store.Names(kind),
        [ActionKey, NameKey],
        (name, values) =>
        {
            var (loaded, problem) = Resolve(kind, folder, fields, settingKeys, values.With(ActionKey, LoadPattern).With(NameKey, name), saves: false);
            return (loaded.With(ActionKey, UseSettings).With(NameKey, ""), problem);
        },
        (name, values) => PatternLibraryTool.Store.Save(new LibraryPattern(name, folder, kind, SettingsOf(fields, settingKeys, values))),
        (name, newName) => PatternLibraryTool.Store.Rename(kind, name, newName),
        name => PatternLibraryTool.Store.Delete(kind, name),
        name => PatternLibraryTool.Store.ProblemOfChange(kind, name),
        name => LoadedSentence(kind, fields, settingKeys, name),
        (name, newName) => PatternLibraryTool.Store.RenameProblem(kind, name, newName));

    /// <summary>The settings as a pattern keeps them: a choice with fixed keys as its key.</summary>
    private static Dictionary<string, string> SettingsOf(IReadOnlyList<ToolField> fields, IReadOnlyList<string> settingKeys, ToolValues values)
    {
        var texts = values.SavedTexts(fields);
        return settingKeys.ToDictionary(key => key, key => texts.GetValueOrDefault(key, ""));
    }

    /// <summary>What the Load button says: the pattern was loaded, and which of its settings could not be read.</summary>
    private static string LoadedSentence(string kind, IReadOnlyList<ToolField> fields, IReadOnlyList<string> settingKeys, string name)
    {
        string loaded = $"Loaded the pattern {name}.";
        if (PatternLibraryTool.Store.Find(kind, name) is not { } pattern)
        {
            return loaded;
        }

        string[] unknown = [.. fields
            .Where(field => settingKeys.Contains(field.Key) && pattern.Settings.TryGetValue(field.Key, out string? saved) && field.Problem(field.ShownTextOf(saved)).Length > 0)
            .Select(field => char.ToLowerInvariant(field.Label[0]) + field.Label[1..])];
        if (unknown.Length == 0)
        {
            return loaded;
        }

        string rest = unknown.Length == 1 ? "is not known any more and was left as it is" : "are not known any more and were left as they are";
        return $"{loaded} Its {Counts.Listed(unknown)} {rest}.";
    }

    /// <summary>
    /// The values the tool runs with: the dialog values, or those with the saved pattern's settings over them (load). When <paramref name="saves"/> is true a save
    /// action writes the settings to the library in <paramref name="folder"/> now. The sentence that says why not ("" when it worked).
    /// </summary>
    public static (ToolValues Values, string Problem) Resolve(string kind, string folder, IReadOnlyList<ToolField> fields, IReadOnlyList<string> settingKeys, ToolValues values, bool saves)
    {
        string action = values.Text(ActionKey);
        string name = values.Text(NameKey);
        if (action == LoadPattern)
        {
            if (PatternLibraryTool.Store.Find(kind, name) is not { } pattern)
            {
                return (values, $"There is no saved pattern called {name.Trim()}.");
            }

            var loaded = values;
            foreach (var field in fields.Where(field => settingKeys.Contains(field.Key)))
            {
                if (pattern.Settings.TryGetValue(field.Key, out string? saved) && field.Problem(field.ShownTextOf(saved)).Length == 0)
                {
                    loaded = loaded.With(field.Key, field.ShownTextOf(saved));
                }
                else if (!pattern.Settings.ContainsKey(field.Key) && field.ValueWhenMissing is { } asBefore)
                {
                    loaded = loaded.With(field.Key, asBefore);
                }
            }

            return (loaded, "");
        }

        if (action == SavePattern && saves)
        {
            var settings = SettingsOf(fields, settingKeys, values);
            return (values, PatternLibraryTool.Store.Save(new LibraryPattern(name, folder, kind, settings)));
        }

        return (values, "");
    }
}

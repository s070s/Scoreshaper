using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Remap pitches tool: the selected notes get new pitches from a table of rules (<see cref="PitchRemap"/>,
/// <see cref="RemapPitchesCommand"/>). The dialog shows a row per note and drum of the selection; the rows are kept as rule text ("D2>G2, drum 38>40"),
/// which can be saved under a name (<see cref="RemapTableStore"/>). The table action says what the name is for: nothing, load that table, save the typed rules under it, or
/// rename it (the notes are not changed by a rename).
/// </summary>
public static class PitchRemapTool
{
    private const string RulesKey = "rules";
    private const string ActionKey = "tableAction";
    private const string NameKey = "tableName";
    private const string NewNameKey = "newName";
    private const string UseRules = "Use the rules";
    private const string LoadTable = "Load the saved table";
    private const string SaveTable = "Save the rules as the table";
    private const string RenameTable = "Rename the table";

    private static RemapTableStore? store;

    /// <summary>The saved tables. Tests give it a folder of their own.</summary>
    public static RemapTableStore Store
    {
        get => store ??= new RemapTableStore();
        set => store = value;
    }

    /// <summary>The saved tables for the dialog's buttons: Load puts a table's rules in the Rules row, Save keeps the typed rules.</summary>
    public static ISavedToolItems Saved { get; } = new SavedToolItems(
        "table",
        () => Store.Names,
        [ActionKey, NameKey, NewNameKey],
        (name, values) => Store.Find(name) is { } rules ? (values.With(RulesKey, rules), "") : (values, $"There is no saved table called {name.Trim()}."),
        (name, values) => PitchRemap.TryParse(values.Text(RulesKey), out var table, out string error) ? Store.Save(name, table.Text) : error,
        (name, newName) => Store.Rename(name, newName),
        name => Store.Delete(name));

    /// <summary>The settings of the Remap pitches tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.PairList(RulesKey, "Rules", "", CheckRules).Explained("Pick what each note or drum becomes; a row left as it is changes nothing."),
        ToolField.Choice(ActionKey, "Saved tables", UseRules, UseRules, LoadTable, SaveTable, RenameTable).WithKeys("use-rules", "load-table", "save-table", "rename-table"),
        ToolField.Text(NameKey, "Table name", ""),
        ToolField.Text(NewNameKey, "New name", "").Explained("Type a name here only to rename the saved item."),
    ];

    /// <summary>Remaps the selected notes with the dialog settings, as one undo step. A success message names the beats that were skipped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string action = values.Text(ActionKey);
        string name = values.Text(NameKey);
        if (action == RenameTable)
        {
            string problem = Store.Rename(name, values.Text(NewNameKey));
            return problem.Length > 0 ? EditResult.Refused(problem) : EditResult.Done([]);
        }

        var (table, error) = ReadTable(values);
        if (table is null)
        {
            return EditResult.Refused(error);
        }

        if (action == SaveTable)
        {
            string problem = Store.Save(name, table.Text);
            if (problem.Length > 0)
            {
                return EditResult.Refused(problem);
            }
        }

        // Only drum notes selected: their drum sounds change; pitched notes only: their pitches; both: both, in one undo step.
        bool hasPitched = RemapRows.FoundPitches(screen.Score, screen.Selection.Items).Count > 0;
        bool hasDrums = RemapDrumsCommand.FoundSounds(screen.Score, screen.Selection.Items).Count > 0;
        IEditCommand command = hasPitched && hasDrums ? new RemapMixedCommand(screen.Selection.Items, table)
            : hasDrums ? new RemapDrumsCommand(screen.Selection.Items, table)
            : new RemapPitchesCommand(screen.Selection.Items, table);
        return screen.Apply(command);
    }

    /// <summary>The sentence under the settings: how many selected notes and drum hits change pitch and which cannot.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (values.Text(ActionKey) == RenameTable)
        {
            return $"Renames the table {values.Text(NameKey)} to {values.Text(NewNameKey)}.";
        }

        var (table, error) = ReadTable(values);
        if (table is null)
        {
            return error;
        }

        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return problem;
        }

        return ChangeSentence(screen, table);
    }

    /// <summary>Both parts of a run are asked what they would do: the pitched notes and the drum hits.</summary>
    private static string ChangeSentence(EditorScreen screen, PitchRemap table)
    {
        var pitchedItems = RemapMixedCommand.PitchedItems(screen.Score, screen.Selection.Items);
        var pitched = new RemapPitchesCommand(pitchedItems, table).Preview(screen.Score);
        var drums = new RemapDrumsCommand(screen.Selection.Items, table).Preview(screen.Score);
        int changing = pitched.Changing + drums.Changing;
        string sentence = $"{changing} {(changing == 1 ? "note changes" : "notes change")} pitch.";
        return string.Join(" ", new[] { sentence, pitched.Skipped, drums.Skipped }.Where(part => part.Length > 0));
    }

    /// <summary>The typed rules, or the saved table of the name when the action is to load it.</summary>
    private static (PitchRemap? Table, string Error) ReadTable(ToolValues values)
    {
        string rules = values.Text(RulesKey);
        if (values.Text(ActionKey) == LoadTable)
        {
            string name = values.Text(NameKey);
            rules = Store.Find(name) ?? "";
            if (rules.Length == 0)
            {
                return (null, $"There is no saved table called {name}.");
            }
        }

        // The dialog starts with no rule: until a row is changed, no note changes (the run and the preview say so).
        if (values.Text(ActionKey) == UseRules && rules.Trim().Length == 0)
        {
            return (PitchRemap.Empty, "");
        }

        return PitchRemap.TryParse(rules, out var table, out string error) ? (table, "") : (null, error);
    }

    /// <summary>An empty text passes (a loaded table needs no rules, and no rule changes nothing).</summary>
    private static string CheckRules(string text) =>
        text.Trim().Length == 0 || PitchRemap.TryParse(text, out _, out string error) ? "" : error;
}

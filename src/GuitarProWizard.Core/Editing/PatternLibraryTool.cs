using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Pattern library tool (<see cref="PatternLibraryStore"/>): insert a note pattern at the selection, moved into the song key
/// or a chosen key (<see cref="InsertPatternCommand"/>), save the selected notes as a pattern (<see cref="PatternCapture"/>), or rename, move to a folder
/// or delete a pattern. The dialog's preview lists the patterns that match the search text, so the library can be browsed there. Only an insert changes
/// the song (one undo step); the other actions change the library file only.
/// </summary>
public static class PatternLibraryTool
{
    /// <summary>The group of the generator tools in the Tools menus.</summary>
    public const string Group = "Generate";

    private const string ActionKey = "action";
    private const string NameKey = "name";
    private const string FolderKey = "folder";
    private const string NewNameKey = "newName";
    private const string SearchKey = "search";
    private const string KeyKey = "key";
    // Not "scale": version 2.10.0 remembered "Major" there, which would now move every insert in a minor song to the major key.
    private const string ScaleKey = "targetScale";
    private const int MajorAboveRelativeMinor = 3;
    private const string AsSaved = "Leave as saved";
    private const string InsertAction = "Insert the pattern";
    private const string SaveAction = "Save the selection as the pattern";
    private const string RenameAction = "Rename the pattern";
    private const string MoveAction = "Move the pattern to the folder";
    private const string DeleteAction = "Delete the pattern";
    private const int MostListed = 12;
    private const string NoName = "Choose the pattern first.";
    private const string NoNewName = "Type the new name.";

    private static PatternLibraryStore? store;

    /// <summary>The pattern library every tool uses. Tests give it a folder of their own.</summary>
    public static PatternLibraryStore Store
    {
        get => store ??= new PatternLibraryStore();
        set => store = value;
    }

    /// <summary>The settings of the Pattern library dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(ActionKey, "Action", InsertAction, InsertAction, SaveAction, RenameAction, MoveAction, DeleteAction).WithKeys("insert", "save", "rename", "move", "delete"),
        ToolField.SavedName(NameKey, "Pattern name", () => Store.Names(PatternKinds.Notes)),
        ToolField.SavedName(FolderKey, "Folder", () => Store.Folders).ShownOnlyWhen(ActionKey, SaveAction, MoveAction),
        ToolField.Text(NewNameKey, "New name", "").ShownOnlyWhen(ActionKey, RenameAction),
        ToolField.Text(SearchKey, "Search the library", "").ShownOnlyWhen(ActionKey, InsertAction),
        ToolField.Choice(KeyKey, "Root note", ScaleRemapTool.SongKeyChoice, [AsSaved, .. ScaleRemapTool.RootChoices]).WithKeys(["as-saved", .. ScaleRemapTool.RootKeys]).ShownOnlyWhen(ActionKey, InsertAction),
        ToolField.Choice(ScaleKey, "Scale", ScaleRemapTool.SongKeyChoice, ScaleCatalog.Listed([ScaleRemapTool.SongKeyChoice], [])).NamesAreData()
            .ShownOnlyWhen(ActionKey, InsertAction).ShownOnlyWhen(values => values.Text(KeyKey) != AsSaved),
        FollowMaps.Field(MapKinds.Scale).ShownOnlyWhen(ActionKey, InsertAction).ShownOnlyWhen(values => values.Text(KeyKey) != AsSaved),
    ];

    /// <summary>The Action is not remembered: the dialog opens on "Insert the pattern" every time, so a plain OK never deletes or overwrites a pattern.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [ActionKey];

    /// <summary>The question before a delete or before a save over a pattern of the same name: neither can be undone (the library is not in the undo history); none for every other action.</summary>
    public static (string Question, string Button, bool Removes)? Question(ToolValues values)
    {
        string name = values.Text(NameKey).Trim();
        // A pattern that comes with ScoreShaper can be neither deleted nor replaced, so nothing is asked and the run says why.
        if (name.Length == 0 || Store.Find(PatternKinds.Notes, name)?.IsBuiltIn == true)
        {
            return null;
        }

        string action = values.Text(ActionKey);
        if (action == DeleteAction)
        {
            return ($"Delete the pattern {name}?\n\nThis cannot be undone.", "Delete", true);
        }

        bool replaces = action == SaveAction && Store.Find(PatternKinds.Notes, name) is not null;
        return replaces ? ($"Replace the pattern {name}?\n\n{DeleteQuestions.SavedAlready("pattern")}", "Replace", false) : null;
    }

    /// <summary>
    /// Why a delete or a save over a name cannot be done, "" when it can or for the other actions: <see cref="Question"/> asks nothing then.
    /// </summary>
    public static string Check(EditorScreen screen, ToolValues values)
    {
        string action = values.Text(ActionKey);
        string name = values.Text(NameKey).Trim();
        if (action == DeleteAction)
        {
            return name.Length == 0 ? NoName : Store.ProblemOfDelete(PatternKinds.Notes, name);
        }

        if (action != SaveAction)
        {
            return "";
        }

        PatternCapture.FromSelection(screen.Score, screen.Selection.Items, out string problem);
        return problem.Length > 0 ? problem : Store.ProblemOfChange(PatternKinds.Notes, name);
    }

    /// <summary>Only an insert changes the song; the other actions change the library file, so Repeat last tool leaves them out.</summary>
    public static bool ChangesSong(ToolValues values) => values.Text(ActionKey) == InsertAction;

    /// <summary>Does the dialog's action: insert (one undo step), or change the library (no undo step).</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string action = values.Text(ActionKey);
        string name = values.Text(NameKey);
        if (action == InsertAction && name.Trim().Length == 0)
        {
            return EditResult.Refused("Choose a saved pattern first, or save the selection as a pattern.");
        }

        if (action == InsertAction)
        {
            return Store.Find(PatternKinds.Notes, name) is { } pattern
                ? screen.Apply(new InsertPatternCommand(pattern, screen.Selection.Items, Target(screen, values, pattern.Notes)) { MapScaleAt = MapScales(screen, values) })
                : EditResult.Refused($"There is no saved pattern called {name.Trim()}.");
        }

        string problem = MissingName(values);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        problem = action switch
        {
            SaveAction => Save(screen, values),
            RenameAction => Store.Rename(PatternKinds.Notes, name, values.Text(NewNameKey)),
            MoveAction => Store.Move(PatternKinds.Notes, name, values.Text(FolderKey)),
            _ => Store.Delete(PatternKinds.Notes, name),
        };
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        // A save says which marks of the music a pattern cannot hold.
        string leftOut = action == SaveAction ? PatternCapture.LeftOutSentence(screen.Score, screen.Selection.Items) : "";
        return new EditResult(true, $"{DoneSentence(action, values)} {leftOut}".TrimEnd(), []);
    }

    /// <summary>The sentence that tells the user a library change worked (the song does not change, so nothing else shows it).</summary>
    private static string DoneSentence(string action, ToolValues values)
    {
        string name = values.Text(NameKey).Trim();
        string folder = values.Text(FolderKey).Trim();
        return action switch
        {
            SaveAction => folder.Length == 0 ? $"Saved the pattern {name}." : $"Saved the pattern {name} in the folder {folder}.",
            RenameAction => $"Renamed the pattern {name} to {values.Text(NewNameKey).Trim()}.",
            MoveAction => folder.Length == 0 ? $"Moved the pattern {name} out of its folder." : $"Moved the pattern {name} to the folder {folder}.",
            _ => $"Deleted the pattern {name}.",
        };
    }

    /// <summary>The sentence under the settings: what the action does, then the note patterns that match the search.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string name = values.Text(NameKey).Trim();
        var saved = Store.Find(PatternKinds.Notes, name)?.Notes;
        string what = values.Text(ActionKey) switch
        {
            InsertAction => $"Inserts {(name.Length == 0 ? "the pattern" : name)} at the selection, {(Target(screen, values, saved) is null ? "as saved" : "moved into the key")}.",
            SaveAction => SaveSentence(screen, name),
            _ when MissingName(values) is { Length: > 0 } missing => missing,
            RenameAction => $"Renames {name} to {values.Text(NewNameKey).Trim()}.",
            MoveAction => values.Text(FolderKey).Trim().Length == 0 ? $"Takes {name} out of its folder." : $"Moves {name} to the folder {values.Text(FolderKey).Trim()}.",
            _ => $"Deletes {name} from the library.",
        };
        // The search box is on the screen for an insert only; a text left in it must not narrow the list of the other actions.
        string search = values.Text(ActionKey) == InsertAction ? values.Text(SearchKey) : "";
        var found = Store.Search(search, PatternKinds.Notes);
        string listed = string.Join(", ", found.Take(MostListed).Select(pattern => pattern.Folder.Length == 0 ? pattern.Name : $"{pattern.Name} ({pattern.Folder})"));
        string more = found.Count > MostListed ? $" and {found.Count - MostListed} more" : "";
        return $"{what} {(found.Count == 0 ? "No pattern matches the search." : $"Patterns: {listed}{more}.")}";
    }

    /// <summary>What a rename, a move or a delete still needs before it can be done; "" for the other actions and when nothing is missing.</summary>
    private static string MissingName(ToolValues values)
    {
        string action = values.Text(ActionKey);
        if (action is not (RenameAction or MoveAction or DeleteAction))
        {
            return "";
        }

        if (values.Text(NameKey).Trim().Length == 0)
        {
            return NoName;
        }

        return action == RenameAction && values.Text(NewNameKey).Trim().Length == 0 ? NoNewName : "";
    }

    /// <summary>The preview of a save: why the selection gives no pattern, the same sentence as after OK, else what is saved.</summary>
    private static string SaveSentence(EditorScreen screen, string name) =>
        PatternCapture.FromSelection(screen.Score, screen.Selection.Items, out string problem) is null
            ? problem
            : $"Saves the selected notes as {(name.Length == 0 ? "a pattern" : name)}.";

    private static string Save(EditorScreen screen, ToolValues values)
    {
        var notes = PatternCapture.FromSelection(screen.Score, screen.Selection.Items, out string problem);
        return notes is null
            ? problem
            : Store.Save(new LibraryPattern(values.Text(NameKey), values.Text(FolderKey), PatternKinds.Notes, new Dictionary<string, string>(), notes));
    }

    /// <summary>The key a pattern moves into, or null to keep it as saved.</summary>
    private static ScaleChoice? Target(EditorScreen screen, ToolValues values, PatternNotes? saved)
    {
        if (values.Text(KeyKey) == AsSaved)
        {
            return null;
        }

        // The list has no "Custom", so no custom notes are ever read.
        var target = ScaleRemapTool.ReadChoice(screen, values, ScaleKey, KeyKey, ScaleKey);
        return IsSavedAsRelativeMajor(values, saved, target) ? null : target;
    }

    /// <summary>The scale of the song map so many ticks after a place, when the tool follows it; null when it does not.</summary>
    private static Func<MapPlace, int, ScaleChoice?>? MapScales(EditorScreen screen, ToolValues values)
    {
        if (values.Text(KeyKey) == AsSaved || !FollowMaps.Read(values).HasFlag(MapKinds.Scale))
        {
            return null;
        }

        var harmony = HarmonySource.Of(screen, values, default);
        return (start, ticks) => harmony.MapScaleAt(harmony.PlaceAfter(start, ticks))?.Choice;
    }

    /// <summary>
    /// Earlier versions saved a pattern of a minor song as the relative major (C major for A minor). Its notes are the song's scale already, so with
    /// "Song key" in both rows it goes in unchanged.
    /// </summary>
    private static bool IsSavedAsRelativeMajor(ToolValues values, PatternNotes? saved, ScaleChoice target) =>
        values.Text(KeyKey) == ScaleRemapTool.SongKeyChoice && values.Text(ScaleKey) == ScaleRemapTool.SongKeyChoice
            && target.Scale.Name == DiatonicStep.NaturalMinorName && saved is { Scale: "Major" }
            && saved.Root == KeyNames.Modulo(target.Root + MajorAboveRelativeMinor, MusicLimits.SemitonesPerOctave);
}

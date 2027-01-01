using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Tuning tool: the number of strings (3 to 10) and the pitch of each string of the cursor's track, as one undo step
/// (<see cref="SetTuningCommand"/> through <see cref="TuningWindowState"/>, which the tuning window uses too). The notes keep their sound (frets and strings
/// move) or their frets (they sound different). Notes that no longer fit a string are listed by bar and beat and nothing is written.
/// </summary>
public static class TuningTool
{
    /// <summary>The group of the instrument setup tools in the Tools menus.</summary>
    public const string Group = "Strings and tuning";

    private const string StringsKey = "strings";
    private const string EndKey = "end";
    private const string TuningKey = "tuning";
    private const string KeepKey = "keep";
    private const string LowEnd = "Low end";
    private const string HighEnd = "High end";
    private const string KeepSound = "Keep the sound";
    private const string KeepFrets = "Keep the frets";
    private const string SavedKey = "savedAction";
    private const string NameKey = "savedName";
    private const string NewNameKey = "newName";
    private const string UseSettings = "Use the settings";
    private const string LoadTuning = "Load the saved tuning";
    private const string SaveTuning = "Save the tuning";
    private const string RenameTuning = "Rename the saved tuning";
    private const string DeleteTuning = "Delete the saved tuning";
    private const int AsNow = 0;
    private const string AsNowWords = "As now";

    private static TuningStore? store;

    /// <summary>The saved tunings. Tests give it a folder of their own.</summary>
    public static TuningStore Store
    {
        get => store ??= new TuningStore();
        set => store = value;
    }

    /// <summary>The saved tunings for the dialog's buttons: Load puts a tuning's notes in the Tuning row, Save keeps the typed notes.</summary>
    public static ISavedToolItems Saved { get; } = new SavedToolItems(
        "tuning",
        () => Store.Names,
        [SavedKey, NameKey, NewNameKey],
        (name, values) => Store.Find(name) is { } saved
            ? (values.With(TuningKey, TuningStore.TextOf(saved)).With(StringsKey, AsNowWords), "")
            : (values, $"There is no saved tuning called {name.Trim()}."),
        SaveTyped,
        (name, newName) => Store.Rename(name, newName),
        name => Store.Delete(name),
        renameProblem: (name, newName) => Store.RenameProblem(name, newName));

    /// <summary>The string count: "As now" or 3 to 10; the saved key of each choice is its number (0 for "As now"), as before it was a drop-down.</summary>
    private static ToolField StringsField { get; } = ToolField.Choice(StringsKey, "Strings", AsNowWords,
        [AsNowWords, .. Enumerable.Range(Tunings.MinimumStrings, Tunings.MostStrings - Tunings.MinimumStrings + 1).Select(count => count.ToString(System.Globalization.CultureInfo.InvariantCulture))])
        .WithKeys(["0", .. Enumerable.Range(Tunings.MinimumStrings, Tunings.MostStrings - Tunings.MinimumStrings + 1).Select(count => count.ToString(System.Globalization.CultureInfo.InvariantCulture))]);

    /// <summary>The number of strings the settings ask for; <see cref="AsNow"/> for "As now" (and for a text that is no number).</summary>
    private static int StringCount(ToolValues values) =>
        int.TryParse(values.Text(StringsKey), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int count) ? count : AsNow;

    /// <summary>
    /// What describes one track is not remembered: the window opens with "As now" and no notes, and the sentence under the settings names the track's tuning.
    /// </summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [StringsKey, TuningKey, SavedKey, NameKey, NewNameKey];

    /// <summary>The settings of the Tuning dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        StringsField,
        ToolField.Choice(EndKey, "Add or remove strings at", LowEnd, LowEnd, HighEnd).WithKeys("low", "high").ShownOnlyWhen(values => StringCount(values) != AsNow),
        ToolField.NoteList(TuningKey, "Tuning", "", Tunings.MostStrings, CheckTuning).Explained("A note per string, lowest string first. Leave it empty to keep the tuning as it is now."),
        ToolField.Choice(KeepKey, "Existing notes", KeepSound, KeepSound, KeepFrets).WithKeys("sound", "frets"),
        ToolField.Choice(SavedKey, "Saved tunings", UseSettings, UseSettings, LoadTuning, SaveTuning, RenameTuning, DeleteTuning).WithKeys("use-settings", "load", "save", "rename", "delete"),
        ToolField.Text(NameKey, "Saved tuning name", ""),
        ToolField.Text(NewNameKey, "New name", "").Explained("Type a name here only to rename the saved item."),
    ];

    /// <summary>
    /// Sets the strings of the cursor's track, as one undo step. The saved-tunings action can instead load a saved tuning into the track, save the
    /// tuning as set, or rename or delete a saved one (the song is not changed by those three).
    /// </summary>
    public static EditResult Run(EditorScreen screen, ToolValues dialogValues) => Run(screen, dialogValues, null);

    /// <summary>
    /// Like <see cref="Run(EditorScreen, ToolValues)"/>, but when some notes cannot keep their sound it asks the window's question (keep the frets instead?)
    /// and on yes writes the tuning keeping the frets.
    /// </summary>
    public static EditResult RunAsking(EditorScreen screen, ToolValues dialogValues, Func<string, bool> askKeepFrets) => Run(screen, dialogValues, askKeepFrets);

    private static EditResult Run(EditorScreen screen, ToolValues dialogValues, Func<string, bool>? askKeepFrets)
    {
        string action = dialogValues.Text(SavedKey);
        string name = dialogValues.Text(NameKey);
        if (action is RenameTuning or DeleteTuning)
        {
            string problem = action == RenameTuning ? Store.Rename(name, dialogValues.Text(NewNameKey)) : Store.Delete(name);
            return problem.Length > 0 ? EditResult.Refused(problem) : EditResult.Done([]);
        }

        var values = Loaded(dialogValues, out string loadProblem);
        var state = new TuningWindowState(screen.Score, screen.ActiveTrack, CursorStaff(screen));
        var planned = loadProblem.Length > 0 ? EditResult.Refused(loadProblem) : Plan(state, values);
        if (!planned.Success || action == UseSettings || action == LoadTuning)
        {
            if (!planned.Success)
            {
                return planned;
            }

            return askKeepFrets is null ? state.ApplyWithoutQuestion(screen) : state.Apply(screen, askKeepFrets);
        }

        string saveProblem = Store.Save(name, state.Pitches);
        return saveProblem.Length > 0 ? EditResult.Refused(saveProblem) : EditResult.Done([]);
    }

    /// <summary>The staff of the cursor; the upper one when the cursor is in another track.</summary>
    private static int CursorStaff(EditorScreen screen) => screen.Cursor.Track == screen.ActiveTrack ? screen.Cursor.StaffIndex : 0;

    private static string SaveTyped(string name, ToolValues values)
    {
        string typed = values.Text(TuningKey).Trim();
        if (typed.Length == 0)
        {
            return "Add the strings with + first, then save.";
        }

        return Tunings.TryParseCustom(typed, out int[] lowToHigh, out string error) ? Store.Save(name, lowToHigh) : error;
    }

    /// <summary>The settings with the saved tuning's notes typed in (load), or the sentence that says there is no such tuning.</summary>
    private static ToolValues Loaded(ToolValues values, out string problem)
    {
        problem = "";
        if (values.Text(SavedKey) != LoadTuning)
        {
            return values;
        }

        string name = values.Text(NameKey);
        if (Store.Find(name) is not { } saved)
        {
            problem = $"There is no saved tuning called {name.Trim()}.";
            return values;
        }

        return values.With(TuningKey, TuningStore.TextOf(saved)).With(StringsKey, AsNowWords);
    }

    /// <summary>The sentence under the settings: the strings the track gets and how the notes are kept.</summary>
    public static string Preview(EditorScreen screen, ToolValues dialogValues)
    {
        string action = dialogValues.Text(SavedKey);
        if (action is RenameTuning or DeleteTuning)
        {
            string verb = action == RenameTuning ? "renamed" : "deleted";
            return $"The saved tuning {dialogValues.Text(NameKey).Trim()} is {verb}; the song is not changed.";
        }

        var values = Loaded(dialogValues, out string loadProblem);
        var state = new TuningWindowState(screen.Score, screen.ActiveTrack, CursorStaff(screen));
        var planned = loadProblem.Length > 0 ? EditResult.Refused(loadProblem) : Plan(state, values);
        if (!planned.Success)
        {
            return planned.Message;
        }

        string notes = string.Join(" ", Enumerable.Range(0, state.StringCount).Select(state.NoteName));
        string kept = values.Text(KeepKey) == KeepFrets ? "the notes keep their frets" : "the notes keep their sound";
        string saved = Store.Names.Count == 0 ? "" : $" Saved tunings: {string.Join(", ", Store.Names)}.";
        string saves = action == SaveTuning ? $" it is saved as {values.Text(NameKey).Trim()}; the song is not changed." : $" {kept}.";
        return $"{state.StringCount} strings, {state.TuningName} ({notes});{saves}{saved}";
    }

    /// <summary>Puts the settings into the state: the typed tuning, else the new number of strings. A plain sentence when it cannot.</summary>
    private static EditResult Plan(TuningWindowState state, ToolValues values)
    {
        if (state.StringCount == 0)
        {
            return EditResult.Refused("This track has no strings, so it has no tuning.");
        }

        state.Keep = values.Text(KeepKey) == KeepFrets ? TuningKeep.Frets : TuningKeep.Sound;
        int strings = StringCount(values);
        string typed = values.Text(TuningKey).Trim();
        if (typed.Length == 0)
        {
            return strings == AsNow ? EditResult.Done([]) : state.SetStringCount(strings, values.Text(EndKey) == LowEnd);
        }

        if (!Tunings.TryParseCustom(typed, out int[] pitches, out string error))
        {
            return EditResult.Refused(error);
        }

        bool disagrees = strings != AsNow && strings != pitches.Length;
        return disagrees ? EditResult.Refused($"Strings says {strings}, but the tuning lists {pitches.Length} notes.") : state.SetTuning(pitches);
    }

    private static string CheckTuning(string text) => text.Trim().Length == 0 || Tunings.TryParseCustom(text, out _, out string error) ? "" : error;
}

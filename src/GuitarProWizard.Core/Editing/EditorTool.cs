namespace GuitarProWizard.Core.Editing;

/// <summary>What a tool needs before it can run.</summary>
public enum ToolNeeds
{
    /// <summary>Some notes, beats or bars selected (the usual case).</summary>
    Selection,

    /// <summary>Only an open song.</summary>
    Song,

    /// <summary>Nothing: the tool runs with no song open (Open in roll, which asks for a file).</summary>
    Nothing,
}

/// <summary>
/// One score tool: its words, its key, what it needs, its settings (the tool dialog) and what it does. A tool is one entry here; it never
/// opens a window itself. <paramref name="Run"/> turns the selection and the settings into one command and applies it with
/// <see cref="EditorScreen.Apply"/>, so the whole tool is one undo step. <paramref name="Key"/> carries the tool's action (an
/// <see cref="EditorAction"/> value of its own), its key and its words for the Shortcuts window.
/// </summary>
public sealed record EditorTool(string Id, string Label, string Group, EditorKey Key, Func<EditorScreen, ToolValues, EditResult> Run)
{
    /// <summary>Selected music (the default) or only an open song.</summary>
    public ToolNeeds Needs { get; init; } = ToolNeeds.Selection;

    /// <summary>
    /// For a plain on/off line: whether every one of these items has the mark already, by the test the command itself uses to choose between on and off.
    /// Null for a line that keeps its words.
    /// </summary>
    public Func<EditorScreen, IReadOnlyList<SelectedItem>, bool>? HasMarkAlready { get; init; }

    /// <summary>The words of the line when <see cref="HasMarkAlready"/> says yes; "" for "Remove" and the name of the mark.</summary>
    public string LabelWhenMarked { get; init; } = "";

    /// <summary>
    /// The words of the menu line for what it would do now. With nothing selected, a line that works on the cursor's note asks about that note
    /// (<paramref name="takesCursorNote"/> false: the keyboard is in the piano roll, where it does not).
    /// </summary>
    public string MenuLabelFor(EditorScreen screen, bool takesCursorNote = true)
    {
        if (HasMarkAlready is null)
        {
            return MenuLabel;
        }

        var items = ItemsOfLine(screen, takesCursorNote);
        if (items.Count == 0 || !HasMarkAlready(screen, items))
        {
            return MenuLabel;
        }

        return LabelWhenMarked.Length > 0 ? LabelWhenMarked : $"Remove {Label.ToLowerInvariant()}";
    }

    private List<SelectedItem> ItemsOfLine(EditorScreen screen, bool takesCursorNote)
    {
        if (!screen.Selection.IsEmpty)
        {
            return [.. screen.Selection.Items];
        }

        bool looksAtCursor = takesCursorNote && TechniqueMenu.WorksOnTheCursorsNote(Id);
        return looksAtCursor && screen.Cursor.MatchingNote is { } note
            ? [new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note))]
            : [];
    }

    /// <summary>The settings of the dialog; none means the tool runs at once, with no dialog.</summary>
    public IReadOnlyList<ToolField> Fields { get; init; } = [];

    /// <summary>One plain sentence that tells what OK would do with these settings ("12 notes, 2 semitones up"); shown under the settings and updated as they change. Null shows none.</summary>
    public Func<EditorScreen, ToolValues, string>? Preview { get; init; }

    /// <summary>The tool's saved items, for the dialog's Load, Save, Rename and Delete buttons (null: none).</summary>
    public ISavedToolItems? SavedItems { get; init; }

    /// <summary>The pitches the dialog lists as rows of a pair list (the pitches of the selected notes); null: the pair list is typed.</summary>
    public Func<EditorScreen, IReadOnlyList<int>>? Found { get; init; }

    /// <summary>The drum sounds the dialog lists as rows of a pair list, by drum name (the drums of the selected notes).</summary>
    public Func<EditorScreen, IReadOnlyList<int>>? FoundDrums { get; init; }

    /// <summary>The settings the dialog opens with in place of the saved ones for the same keys, read from the song (Pitch range opens with the cursor's track range); null: the saved ones.</summary>
    public Func<EditorScreen, IReadOnlyList<(string Key, string Text)>>? StartWith { get; init; }

    /// <summary>
    /// The keys of <see cref="StartWith"/> that name the place the tool works on (the bar). Repeat last tool takes these from the song as it is now, and every
    /// other setting from the last run.
    /// </summary>
    public IReadOnlyList<string> PlaceKeys { get; init; } = [];

    /// <summary>
    /// For settings that name things of the song (Move to track): called after a run with its settings, it gives what Repeat last tool calls to fit them to the song as it is
    /// then: the settings, or "" and the sentence why they cannot be used. Null (the default): a repeat takes the settings as they are.
    /// </summary>
    public Func<EditorScreen, ToolValues, Func<EditorScreen, (ToolValues Values, string Problem)>>? KeepForRepeat { get; init; }

    /// <summary>
    /// The key of the setting whose value takes a mark off (No tremolo picking, No brush), null when these values set something. Values that take off are not
    /// remembered, so the quick commands go on with the last real speed or stroke. Null (the default): every run is remembered.
    /// </summary>
    public Func<ToolValues, string?>? TakingOffKey { get; init; }

    /// <summary>
    /// For a dialog whose boxes follow another setting from the song (the Lyrics window's verses follow From bar): called once when the dialog opens, it gives the
    /// function that takes the settings after each change and says which boxes get a new text. Null (the default): no box follows.
    /// </summary>
    public Func<EditorScreen, Func<ToolValues, IReadOnlyList<(string Key, string Text)>>>? Following { get; init; }

    /// <summary>The choices of each <see cref="ToolField.SongChoice"/> of the dialog (by the field's key), read from the song when the dialog opens; null: none.</summary>
    public Func<EditorScreen, IReadOnlyDictionary<string, IReadOnlyList<string>>>? SongChoices { get; init; }

    /// <summary>The id of another tool whose saved settings this tool runs with, at once and with no dialog (the roll's quick keys, such as the vibrato quick key); null: its own.</summary>
    public string? SettingsFromTool { get; init; }

    /// <summary>True for a tool whose run has an effect outside the undo history (a file dialog or file, playback, a view or setting): its dialog never shows the change before OK, because Cancel could not take it back.</summary>
    public bool NoTrial { get; init; }

    /// <summary>True for a tool that opens a window of its own with no settings list (Chord box): its menu line ends in "…" like the others.</summary>
    public bool OpensOwnWindow { get; init; }

    /// <summary>The keys of the fields the dialog does not remember: each opening starts them on their defaults (a field whose saved value could be harmful on a plain OK).</summary>
    public IReadOnlyList<string> ForgottenKeys { get; init; } = [];

    /// <summary>
    /// The question to ask before a run with these settings, with the words of its main button, from the settings the dialog was closed with;
    /// null asks nothing (also when the property is null). Answering no cancels the run like Cancel.
    /// </summary>
    public Func<ToolValues, (string Question, string Button, bool Removes)?>? Question { get; init; }

    /// <summary>
    /// The sentence of the refusal a run with these settings would end in, or "": looked at before the questions, so nothing is asked about a run that cannot be done.
    /// <see cref="Run"/> refuses with the same sentence. Null: the tool has no question that such a refusal could follow.
    /// </summary>
    public Func<EditorScreen, ToolValues, string>? Check { get; init; }

    /// <summary>
    /// Like <see cref="Question"/> for a question that needs the song (what a run would cut off); asked after <see cref="Question"/>. A tool that has one is also <see cref="NoTrial"/>,
    /// because a trial would already have made the change the question is about.
    /// </summary>
    public Func<EditorScreen, ToolValues, (string Question, string Button, bool Removes)?>? QuestionAbout { get; init; }

    /// <summary>
    /// The run that may ask a yes-or-no question while it works (the Tuning tool asks whether to keep the frets); it gets the asking function, which
    /// says whether the answer is yes. Used for the run after the dialog is closed, never for the try shown while the dialog is open. Null: <see cref="Run"/> is used.
    /// </summary>
    public Func<EditorScreen, ToolValues, Func<string, bool>, EditResult>? RunAsking { get; init; }

    /// <summary>
    /// Whether a run with these settings changes the song (null: it always does). A run that does not (the library actions of the Pattern library)
    /// is not recorded as the last tool, so Repeat last tool never repeats it.
    /// </summary>
    public Func<ToolValues, bool>? ChangesSong { get; init; }

    /// <summary>
    /// After an OK that worked: the settings the dialog opens with again (the tool has moved on, such as to the next beat), or null to stop. Cancel in the new
    /// dialog ends it. Null (the default): the tool runs once.
    /// </summary>
    public Func<EditorScreen, ToolValues, IReadOnlyList<(string Key, string Text)>?>? Continue { get; init; }

    public EditorAction Action => Key.Action;

    /// <summary>The words of its menu lines: a tool with a dialog ends in "..." like the other lines that open a window.</summary>
    public string MenuLabel => Fields.Count > 0 || OpensOwnWindow ? Label + EditorMenuBar.DialogMark : Label;
}

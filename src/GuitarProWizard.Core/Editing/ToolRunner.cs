using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the tool dialog is asked to show: the tool, the settings it opens with, and the preview sentence for any settings.</summary>
public sealed record ToolRequest(EditorTool Tool, ToolValues Values, Func<ToolValues, string> Preview)
{
    /// <summary>Shows the tool's change in the music while the dialog is open (null: the dialog shows only the sentence).</summary>
    public ToolTrial? Trial { get; init; }

    /// <summary>The boxes that get a new text after a setting changed (<see cref="EditorTool.Following"/>); null: none. It reads the song as it is without a shown change.</summary>
    public Func<ToolValues, IReadOnlyList<(string Key, string Text)>>? Following { get; init; }

    /// <summary>Whether the change is shown in the music now (the dialog's check box starts so).</summary>
    public bool ShowsChange { get; init; }

    /// <summary>The check box "Show the change in the music" was changed; the runner remembers it.</summary>
    public Action<bool>? ShowsChangeSet { get; init; }

    /// <summary>A change was shown or taken back: the window draws the music again.</summary>
    public Action? TrialChanged { get; init; }

    /// <summary>The pitches a pair list shows as rows (found in the selection when the dialog opened); none: it is typed.</summary>
    public IReadOnlyList<int> Found { get; init; } = [];

    /// <summary>The drum sounds a pair list shows as rows with drum names (found on drum staves when the dialog opened).</summary>
    public IReadOnlyList<int> FoundDrums { get; init; } = [];

    /// <summary>The choices of the dialog's song-based drop-downs, by the field's key (the tracks a note can move to).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> SongChoices { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>The key of the setting that takes the keyboard when the dialog opens (the first box when none).</summary>
    public string? FocusKey { get; init; }

    /// <summary>The key note of the song (0-11), which a "Song key" root stands for.</summary>
    public int SongRoot { get; init; }

    /// <summary>The scale of the song's key (major, or natural minor), which a "Song key" scale stands for.</summary>
    public string SongScaleName { get; init; } = "Major";
}

/// <summary>
/// Runs a tool the one way every tool runs: checks it has what it needs, shows its dialog (when it has settings), and on OK runs it as
/// one undo step, remembers the settings and records the tool as the last one (<see cref="Last"/>, for Repeat last tool). Cancel (the
/// dialog gives back null) changes nothing and remembers nothing.
/// <paramref name="ask"/> shows the dialog and gives back the settings the person chose, or null for Cancel; the window supplies it.
/// </summary>
public sealed class ToolRunner(ToolSettingsStore settings, Func<ToolRequest, ToolValues?> ask)
{
    private const string NothingSelected = "Select some music first.";
    private const string NoNotes = "The selection has no notes.";
    private const string NothingToRepeat = RepeatLastTool.NoToolYet;

    /// <summary>The saved settings (the Print window keeps its last choice here too).</summary>
    public ToolSettingsStore Settings => settings;

    /// <summary>The last tool that ran and its settings.</summary>
    public LastToolStore Last { get; } = new();

    /// <summary>What the tool that Repeat last tool would run needs; null when none has run.</summary>
    public ToolNeeds? LastToolNeeds => Last.Last is { } last ? EditorTools.Registry.ForId(last.ToolId)?.Needs : null;

    /// <summary>Whether a dialog shows its tool's change in the music while it is open (the musician's setting).</summary>
    public bool ShowsChange { get; set; } = true;

    /// <summary>The musician turned the showing on or off in a dialog (the window saves it).</summary>
    public Action<bool>? ShowsChangeSet { get; set; }

    /// <summary>A dialog showed a change or took it back: the window draws the music again.</summary>
    public Action? TrialChanged { get; set; }

    /// <summary>Asks a question (the first paragraph is its title) with the words of the main button; the window supplies it. Unset, every question is answered yes.</summary>
    public Func<string, string, bool, bool> Confirm { get; set; } = (_, _, _) => true;

    /// <summary>
    /// Runs before a tool that can show its change opens its dialog (and before the Kit map window). The shown change is taken back as the
    /// last undo steps, so the window finishes what still waits to be written (a recorded take, a tapped tempo) under it.
    /// </summary>
    public Action? BeforeTrial { get; set; }

    /// <summary>
    /// Keeps the playing song from moving the cursor while a tool runs, so its windows work on the place they were opened for; the window
    /// supplies it (<see cref="EditorTransport.HoldCursor"/>). Unset, nothing is held.
    /// </summary>
    public Func<IDisposable?> HoldCursor { get; set; } = () => null;

    /// <summary>A tool that goes on moved the cursor before its window opens again: the window scrolls to it and draws the music.</summary>
    public Action CursorMoved { get; set; } = () => { };

    /// <summary>Whether the keyboard is in the piano roll, which works on selected notes only; the window supplies it.</summary>
    public Func<bool> IsKeyboardInRoll { get; set; } = () => false;

    private IReadOnlyList<(string Key, string Text)> nextRunStart = [];

    /// <summary>
    /// The next <see cref="Run"/> opens with these settings in place of the saved ones for the same keys (the ruler's "Other time signature..." starts at the
    /// clicked bar); only that one run uses them. None (the default) clears them.
    /// </summary>
    public void StartNextRunWith(IReadOnlyList<(string Key, string Text)>? values = null) => nextRunStart = values ?? [];

    private string? nextRunFocusKey;

    /// <summary>The next <see cref="Run"/> opens its dialog with the setting of this key active (a click on the title frame opens Song information at that box); only that one run uses it. None (the default) clears it.</summary>
    public void FocusNextRunOn(string? key = null) => nextRunFocusKey = key;

    private ToolValues? lastChosen;

    /// <summary>Shows the Chord box window and says whether OK was pressed (the window supplies it; unset, the window is never shown and nothing is written).</summary>
    public Func<ChordBoxWindowState, bool> ShowChordBox { get; set; } = _ => false;

    /// <summary>Shows the Find scale of selection window (the window supplies it; unset, nothing is shown). A click on a scale in it is passed on to the Fretboard pane by the window's owner.</summary>
    public Action<ScaleFinderState> ShowScaleFinder { get; set; } = _ => { };

    /// <summary>Shows the Chord library window (the window supplies it; unset, nothing is shown). The window writes the chord itself, one undo step for each click, through the state.</summary>
    public Action<ChordLibraryState> ShowChordLibrary { get; set; } = _ => { };

    /// <summary>Shows the Tuner window (the window supplies it; unset, nothing is shown), or says in a sentence why it did not. It changes no music; its reference notes play through the owner's player.</summary>
    public Func<TunerState, string> ShowTuner { get; set; } = _ => "";

    /// <summary>Shows the Tempo changes window (the window supplies it; unset, nothing is shown). The window changes the song itself, one undo step for each change, through the Tempo command.</summary>
    public Action<TempoChangesWindowState> ShowTempoChanges { get; set; } = _ => { };

    /// <summary>Whether the last run showed a window or asked a question.</summary>
    public bool OpenedWindow { get; private set; }

    /// <summary>For a caller whose next step may not come through here, so an older run does not speak for it.</summary>
    public void ForgetWindow() => OpenedWindow = false;

    /// <summary>
    /// Runs the tool; a tool that goes on (<see cref="EditorTool.Continue"/>, the Chord name window's Next) opens its dialog again after each OK that
    /// worked, with the settings the tool gives, until the musician cancels or the tool has nowhere to go on.
    /// </summary>
    public EditResult Run(EditorTool tool, EditorScreen screen)
    {
        using var hold = HoldCursor();
        ForgetWindow();
        lastChosen = null;
        var stepBefore = screen.History.LastCommand;
        var result = RunOnce(tool, screen);
        List<int> changedBars = [.. result.ChangedBars];
        bool isContinued = false;
        while (result.Success && lastChosen is { } chosen && tool.Continue?.Invoke(screen, chosen) is { } start)
        {
            isContinued = true;
            CursorMoved();
            lastChosen = null;
            nextRunStart = start;
            result = RunOnce(tool, screen);
            changedBars.AddRange(result.ChangedBars);
        }

        // A later window's refusal must not hide that an earlier one changed the song.
        bool hasChanged = isContinued && !ReferenceEquals(screen.History.LastCommand, stepBefore);
        return hasChanged ? result with { Success = true, ChangedBars = [.. changedBars.Distinct()] } : result;
    }

    private EditResult RunOnce(EditorTool tool, EditorScreen screen)
    {
        var startWith = nextRunStart;
        nextRunStart = [];
        string? focusKey = nextRunFocusKey;
        nextRunFocusKey = null;
        if (tool.Id == RepeatLastTool.Id)
        {
            return RepeatLast(screen, EditorTools.Registry);
        }

        if (tool.Id == ChordBoxTool.Id)
        {
            return RunChordBox(screen);
        }

        if (tool.Id == TempoChangesWindowState.ToolId)
        {
            return RunTempoChanges(screen);
        }

        if (tool.Id == ScaleFinderTool.Id)
        {
            return RunScaleFinder(screen);
        }

        if (tool.Id == ChordLibraryTool.Id)
        {
            return RunChordLibrary(screen);
        }

        if (tool.Id == TunerTool.Id)
        {
            string problem = ShowTuner(TunerTool.Open(screen));
            OpenedWindow = problem.Length == 0;
            return OpenedWindow ? EditResult.Done([]) : EditResult.Refused(problem);
        }

        return OnTheCursorsNote(tool, screen, () => RunOnSelection(tool, screen, startWith, focusKey));
    }

    private EditResult RunOnSelection(EditorTool tool, EditorScreen screen, IReadOnlyList<(string Key, string Text)> startWith, string? focusKey)
    {
        if (IsMissingSelection(tool, screen))
        {
            return EditResult.Refused(NothingSelected);
        }

        if (IsWithoutNotes(tool, screen))
        {
            return EditResult.Refused(NoNotes);
        }

        var fromSong = tool.StartWith?.Invoke(screen) ?? [];
        var values = fromSong.Concat(startWith).Aggregate(SavedValues(tool), (current, start) => current.With(start.Key, start.Text));
        if (tool.Fields.Count == 0)
        {
            return RunWith(tool, screen, values);
        }

        if (!tool.NoTrial)
        {
            BeforeTrial?.Invoke();
        }

        var before = SongState.Of(screen);
        if (AskUntilConfirmed(tool, screen, values, focusKey) is not { } answer)
        {
            return EditResult.Done([]);
        }

        var (chosen, trial) = answer;

        if (tool.TakingOffKey?.Invoke(chosen) is null)
        {
            settings.Save(tool, chosen);
        }

        lastChosen = chosen;
        if (trial.Keep(chosen) && trial.KeptResult is { } kept)
        {
            RecordIfRepeatable(tool, chosen, screen, before);
            return kept;
        }

        return RunWith(tool, screen, chosen);
    }

    /// <summary>
    /// Shows the tool's window until it is closed with settings whose questions are answered with yes; null when the window is cancelled. No answers
    /// the question, not the window: it opens again with what was set in it.
    /// </summary>
    private (ToolValues Chosen, ToolTrial Trial)? AskUntilConfirmed(EditorTool tool, EditorScreen screen, ToolValues values, string? focusKey)
    {
        while (true)
        {
            var trial = new ToolTrial(screen, tool);
            var chosen = AskOnce(tool, screen, values, trial, focusKey);
            if (chosen is not null && IsConfirmed(tool, screen, chosen))
            {
                return (chosen, trial);
            }

            trial.Cancel();
            if (chosen is null)
            {
                return null;
            }

            values = chosen;
        }
    }

    private ToolValues? AskOnce(EditorTool tool, EditorScreen screen, ToolValues values, ToolTrial trial, string? focusKey)
    {
        OpenedWindow = true;
        return ask(new ToolRequest(tool, values, preview => tool.Preview?.Invoke(screen, preview) ?? "")
        {
            // A tool that never tries its change gets no trial, so its dialog shows no "Show the change" box.
            Trial = tool.NoTrial ? null : trial,
            Following = tool.Following?.Invoke(screen),
            FocusKey = focusKey,
            ShowsChange = ShowsChange,
            ShowsChangeSet = OnShowsChangeSet,
            TrialChanged = TrialChanged,
            Found = tool.Found?.Invoke(screen) ?? [],
            FoundDrums = tool.FoundDrums?.Invoke(screen) ?? [],
            SongChoices = tool.SongChoices?.Invoke(screen) ?? new Dictionary<string, IReadOnlyList<string>>(),
            SongRoot = GuitarProWizard.Core.Pitch.DiatonicStep.SongRoot(screen.Score, ScaleRemapTool.TouchedBars(screen)),
            SongScaleName = GuitarProWizard.Core.Pitch.DiatonicStep.SongScaleOf(screen.Score, ScaleRemapTool.TouchedBars(screen)).Scale.Name,
        });
    }

    private bool Asks(string question, string button, bool removes)
    {
        OpenedWindow = true;
        return Confirm(question, button, removes);
    }

    /// <summary>Runs a tool at once with the settings it was last given in its dialog (its defaults before that), with no dialog: the piano roll's Q and G keys.</summary>
    public EditResult RunSaved(EditorTool tool, EditorScreen screen)
    {
        using var hold = HoldCursor(); // a tool can ask a question in the middle of its run
        ForgetWindow();
        return OnTheCursorsNote(tool, screen,
            () => IsMissingSelection(tool, screen) ? EditResult.Refused(NothingSelected) : RunWith(tool, screen, SavedValues(tool)));
    }

    /// <summary>
    /// Runs a tool with the note under the cursor selected when it works on that note and nothing is selected. When the run changed
    /// nothing (Cancel, a refusal), the selection is empty again.
    /// </summary>
    private EditResult OnTheCursorsNote(EditorTool tool, EditorScreen screen, Func<EditResult> run)
    {
        bool isSelectedHere = SelectAtCursor(tool, screen);
        var lastStep = screen.History.LastCommand;
        var result = run();
        if (isSelectedHere && ReferenceEquals(screen.History.LastCommand, lastStep))
        {
            screen.Selection.Clear();
        }

        return result;
    }

    /// <summary>Selects the note (or the rest) under the cursor as a right-click does; false when the tool does not take it.</summary>
    private bool SelectAtCursor(EditorTool tool, EditorScreen screen)
    {
        if (!screen.Selection.IsEmpty || IsKeyboardInRoll() || !TechniqueMenu.WorksOnTheCursorsNote(tool.Id) || screen.Cursor.EditBeat is not { } beat)
        {
            return false;
        }

        if (screen.Cursor.MatchingNote is { } note)
        {
            screen.Selection.SelectNote(note);
            return true;
        }

        if (beat.Notes.Count > 0 || !TechniqueMenu.TakesARest(tool.Id))
        {
            return false;
        }

        screen.Selection.SelectBeat(beat);
        return true;
    }

    /// <summary>The settings a tool opens with: its own saved ones, or those of the tool it borrows them from (<see cref="EditorTool.SettingsFromTool"/>).</summary>
    public ToolValues SavedValues(EditorTool tool)
    {
        var source = tool.SettingsFromTool is { } sourceId && EditorTools.Registry.ForId(sourceId) is { } borrowed ? borrowed : tool;
        return WithoutTakingOff(source, settings.Load(source));
    }

    /// <summary>An older settings file can hold a value that takes a mark off: that box gets its standard value.</summary>
    private static ToolValues WithoutTakingOff(EditorTool tool, ToolValues values) =>
        tool.TakingOffKey?.Invoke(values) is { } key ? values.With(key, tool.Fields.First(field => field.Key == key).Default) : values;

    /// <summary>Runs the last tool again with the settings it last ran with, on the selection as it is now, with no dialog.</summary>
    public EditResult RepeatLast(EditorScreen screen, ToolRegistry registry)
    {
        if (Last.Last is not { } last || registry.ForId(last.ToolId) is not { } tool)
        {
            return EditResult.Refused(NothingToRepeat);
        }

        return OnTheCursorsNote(tool, screen, () => RepeatOnSelection(tool, screen, last));
    }

    private EditResult RepeatOnSelection(EditorTool tool, EditorScreen screen, LastTool last)
    {
        if (IsMissingSelection(tool, screen))
        {
            return EditResult.Refused(NothingSelected);
        }

        var (fitted, missing) = last.Fit?.Invoke(screen) ?? (last.Values, "");
        if (missing.Length > 0)
        {
            return EditResult.Refused(missing);
        }

        var values = OnThePlaceOfNow(tool, screen, fitted);
        string problem = ProblemOfKept(tool, values);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        return IsConfirmed(tool, screen, values) ? RunWith(tool, screen, values) : EditResult.Done([]);
    }

    /// <summary>
    /// "" when the kept settings still suit the tool. A saved scale or name can be gone since the last run, and the tool would use another one without a
    /// word; no window shows the settings here, so the sentence says where to choose again.
    /// </summary>
    private static string ProblemOfKept(EditorTool tool, ToolValues values)
    {
        var field = tool.Fields.FirstOrDefault(entry => entry.IsShown(values) && entry.Problem(values.Text(entry.Key)).Length > 0);
        if (field is null)
        {
            return "";
        }

        if (field.Kind != ToolFieldKind.Choice)
        {
            return field.Problem(values.Text(field.Key));
        }

        string gone = values.Text(field.Key);
        bool isScaleList = field.CurrentChoices().Contains(ScaleTable.All[0].Name);
        return isScaleList
            ? $"The scale {gone} is no longer saved: open the tool and choose a scale."
            : $"{field.Label}: {gone} is no longer in the list. Open the tool and choose again.";
    }

    /// <summary>The settings of the last run, with the place (the bar) taken from the song as it is now, as a normal run of the tool would start.</summary>
    private static ToolValues OnThePlaceOfNow(EditorTool tool, EditorScreen screen, ToolValues values)
    {
        if (tool.PlaceKeys.Count == 0)
        {
            return values;
        }

        var place = (tool.StartWith?.Invoke(screen) ?? []).Where(start => tool.PlaceKeys.Contains(start.Key));
        return place.Aggregate(values, (current, start) => current.With(start.Key, start.Text));
    }

    /// <summary>Asks the tool's questions about these settings; false when one is answered with no.</summary>
    private bool IsConfirmed(EditorTool tool, EditorScreen screen, ToolValues values)
    {
        // A run that would be refused is not asked about: it goes on, changes nothing and says why.
        if (tool.Check?.Invoke(screen, values).Length > 0)
        {
            return true;
        }

        if (tool.Question?.Invoke(values) is var (question, button, removes) && !Asks(question, button, removes))
        {
            return false;
        }

        if (tool.QuestionAbout?.Invoke(screen, values) is var (songQuestion, songButton, songRemoves) && !Asks(songQuestion, songButton, songRemoves))
        {
            return false;
        }

        return true;
    }

    private void OnShowsChangeSet(bool isOn)
    {
        ShowsChange = isOn;
        ShowsChangeSet?.Invoke(isOn);
    }

    /// <summary>A tool that shows a row per note found in the selection (Remap pitches) has no row for rests.</summary>
    private static bool IsWithoutNotes(EditorTool tool, EditorScreen screen) =>
        tool.Found is { } found && found(screen).Count == 0 && (tool.FoundDrums?.Invoke(screen).Count ?? 0) == 0;

    private static bool IsMissingSelection(EditorTool tool, EditorScreen screen) => tool.Needs == ToolNeeds.Selection && screen.Selection.IsEmpty;

    /// <summary>The Chord box window: OK writes its box on the selected beats as one undo step; Cancel changes nothing.</summary>
    private EditResult RunChordBox(EditorScreen screen)
    {
        if (ChordBoxTool.Open(screen, out string problem) is not { } state)
        {
            return EditResult.Refused(problem);
        }

        OpenedWindow = true;
        if (!ShowChordBox(state))
        {
            return EditResult.Done([]);
        }

        var lastStep = screen.History.LastCommand;
        var result = ChordBoxTool.Write(screen, state);
        // The Chord box cannot be repeated, so after it there is no "last tool": an older one would be a surprise.
        if (!ReferenceEquals(screen.History.LastCommand, lastStep))
        {
            Last.Clear();
        }

        return result;
    }

    /// <summary>The Find scale of selection window: it lists the best scales for the selected notes. Nothing in the song changes.</summary>
    private EditResult RunScaleFinder(EditorScreen screen)
    {
        if (ScaleFinderTool.Open(screen, out string problem) is not { } state)
        {
            return EditResult.Refused(problem);
        }

        OpenedWindow = true;
        ShowScaleFinder(state);
        return EditResult.Done([]);
    }

    /// <summary>The Chord library window: it lists the fingerings of a chord on the cursor's track and writes the clicked one itself; the music is drawn again afterwards (the result names no bar).</summary>
    private EditResult RunChordLibrary(EditorScreen screen)
    {
        if (ChordLibraryTool.Open(screen, out string problem) is not { } state)
        {
            return EditResult.Refused(problem);
        }

        OpenedWindow = true;
        ShowChordLibrary(state);
        return EditResult.Done([]);
    }

    /// <summary>The Tempo changes window: it lists the song's tempos and changes them itself; the music is drawn again afterwards (the result names no bar).</summary>
    private EditResult RunTempoChanges(EditorScreen screen)
    {
        OpenedWindow = true;
        ShowTempoChanges(new TempoChangesWindowState(screen));
        return EditResult.Done([]);
    }

    private EditResult RunWith(EditorTool tool, EditorScreen screen, ToolValues values)
    {
        var before = SongState.Of(screen);
        var result = tool.RunAsking is { } runAsking ? runAsking(screen, values, AskKeepFrets) : tool.Run(screen, values);
        if (result.Success)
        {
            RecordIfRepeatable(tool, values, screen, before);
        }

        return result;
    }

    private bool AskKeepFrets(string question) => Asks(question, "Keep the frets", false);

    /// <summary>A run that added no undo step and left the selection alone (a view, playback or file line) is not one to repeat: the last tool stays.</summary>
    private void RecordIfRepeatable(EditorTool tool, ToolValues values, EditorScreen screen, SongState before)
    {
        bool hasChanged = !ReferenceEquals(screen.History.LastCommand, before.LastStep) || !screen.Selection.Items.SequenceEqual(before.Selected);
        if (hasChanged && (tool.ChangesSong?.Invoke(values) ?? true))
        {
            Last.Record(tool.Id, values, tool.KeepForRepeat?.Invoke(screen, values));
        }
    }

    /// <summary>What a run of a tool may change that makes it worth repeating: the last undo step and the selection.</summary>
    private sealed record SongState(IEditCommand? LastStep, IReadOnlyList<SelectedItem> Selected)
    {
        public static SongState Of(EditorScreen screen) => new(screen.History.LastCommand, screen.Selection.Items);
    }
}

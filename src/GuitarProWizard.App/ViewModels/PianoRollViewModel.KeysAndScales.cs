using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One line of the out-of-scale list (FR-I09): where the note is and where it would go, and the note to snap.</summary>
public sealed record OutOfScaleRow(string Text, SelectedItem Item);

/// <summary>
/// The key guess and the scale tools of the piano roll (FR-I04 to FR-I10): the first guess, the three likeliest keys, the scale degree numbers, the list of notes
/// outside the scale with its snap buttons, and fold to scale. The rules are in Core (<see cref="RollKeyGuesser"/>, <see cref="RollOutOfScale"/>,
/// <see cref="RollOperations.SnapToScale"/>, <see cref="RollFold"/>); this file only keeps the choices and shows the answers.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string KeyListLabel = "Likeliest keys";
    private const string OffScaleLabel = "Off scale notes";
    private const string FoldLabel = "Fold to scale";
    private const string MyScalesLabel = "My scales…";
    private const string DrumTrackHasNoScale = "A drum track has no keys or scales.";
    private const string NoScaleLit = "Choose a scale in the Scale box first.";
    private const string NoKeyGuessHeader = "No notes to guess a key from";
    private const string SelectedBarsHeader = "Likeliest keys in the time chosen on the ruler";
    private const string WholeTrackHeader = "Likeliest keys in the whole track";
    private const string FirstGuessNoticeStart = "Key guessed from the notes: ";
    private const string FirstGuessNoticeEnd = ". Change it in the Scale box.";

    private IReadOnlyList<RollKeyGuess> keyGuesses = [];
    private string keyGuessHeader = NoKeyGuessHeader;
    private IReadOnlyList<OutOfScaleRow> outOfScaleRows = [];
    private bool isKeyListOpen;
    private bool isOutOfScaleListOpen;
    private RollScale? foldedBy;
    private bool mustGuessKey;

    /// <summary>Whether the song had no notes when the roll first read it; null before that read.</summary>
    private bool? songBeganEmpty;

    /// <summary>The sentence of the last first guess, for the hidden line a screen reader announces; "" before one.</summary>
    public string SpokenKeyGuess { get; private set; } = "";

    // ----- Key guessing (FR-I04 to FR-I06) -----

    /// <summary>The three likeliest keys with how sure the guess is, read when the list is opened.</summary>
    public IReadOnlyList<RollKeyGuess> KeyGuesses => keyGuesses;

    public string KeyGuessHeader => keyGuessHeader;

    public bool IsKeyListOpen
    {
        get => isKeyListOpen;
        set
        {
            isKeyListOpen = value;
            if (value)
            {
                RefreshKeyGuesses();
            }

            OnPropertyChanged();
        }
    }

    /// <summary>
    /// A song opened in the roll: its scale is guessed from its notes and lit when none was ever chosen (FR-I04), or when the lit scale came from an earlier guess
    /// (a scale the person picked stays). The song's key is not forced and the Scale box changes it.
    /// </summary>
    private void GuessKeyOfNewSong()
    {
        if (!mustGuessKey || screen is null || ModelTrack < 0)
        {
            return;
        }

        if (songBeganEmpty is null)
        {
            songBeganEmpty = RollLoopRules.IsEmptySong(screen.Score);
            ForgetGuessOfAnotherSong();
        }

        var settings = editorSettings();
        bool mayGuess = settings.RollScaleFromGuess || (!settings.RollKeyGuessed && settings.RollScaleMode == RollScaleMode.Off);
        if (!mayGuess || IsDrumTrack)
        {
            return;
        }

        var best = RollKeyGuesser.FirstGuess(screen.Score, ModelTrack, songBeganEmpty == true);
        if (best is null)
        {
            return;
        }

        mustGuessKey = false;
        UseScale(best);
        settings.RollKeyGuessed = true;
        settings.RollScaleFromGuess = true;
        saveSettings();
        SpokenKeyGuess = FirstGuessNoticeStart + best.Label + FirstGuessNoticeEnd;
        editNotice.Say(SpokenKeyGuess);
        OnPropertyChanged(nameof(SpokenKeyGuess));
        ShowScaleChanged();
    }

    /// <summary>A song with no notes yet has no key: a scale lit by the guess for the song before goes off (one the person chose stays).</summary>
    private void ForgetGuessOfAnotherSong()
    {
        var settings = editorSettings();
        if (songBeganEmpty != true || !settings.RollScaleFromGuess || settings.RollScaleMode == RollScaleMode.Off)
        {
            return;
        }

        settings.RollScaleMode = RollScaleMode.Off;
        saveSettings();
        ShowScaleChanged();
    }

    private void ShowScaleChanged()
    {
        isScaleViewStale = true;
        OnPropertyChanged(nameof(ScaleChoice));
        OnPropertyChanged(nameof(ScaleRoot));
        OnPropertyChanged(nameof(ShowsScaleRoot));
        OnPropertyChanged(nameof(CanLockScale));
        OnPropertyChanged(nameof(HasLitScale));
    }

    /// <summary>Another song opened: Fold to scale turns off (it would hide notes of a song the person has not folded), and the key is guessed again.</summary>
    private void StartScaleOfNewSong()
    {
        mustGuessKey = true;
        songBeganEmpty = null;
        SpokenKeyGuess = "";
        OnPropertyChanged(nameof(SpokenKeyGuess));
        var settings = editorSettings();
        if (!settings.RollFoldToScale)
        {
            return;
        }

        settings.RollFoldToScale = false;
        saveSettings();
        foldedBy = null;
        View.FoldTo(null);
        OnPropertyChanged(nameof(IsFolded));
    }

    private void UseScale(RollKeyGuess guess)
    {
        var settings = editorSettings();
        settings.RollScaleMode = RollScaleMode.Chosen;
        settings.RollScaleRoot = guess.Scale.Root;
        settings.RollScaleName = guess.Scale.Scale.Name;
    }

    /// <summary>The likeliest keys of the time chosen on the ruler, else of the whole track (FR-I05).</summary>
    private void RefreshKeyGuesses()
    {
        keyGuesses = [];
        keyGuessHeader = NoKeyGuessHeader;
        if (screen is not null && Model is not null && !IsDrumTrack)
        {
            var (firstBar, lastBar) = BarsToLookAt();
            keyGuesses = RollKeyGuesser.TopKeys(screen.Score, ModelTrack, firstBar, lastBar);
            keyGuessHeader = keyGuesses.Count == 0 ? NoKeyGuessHeader : TimeSelection is null ? WholeTrackHeader : SelectedBarsHeader;
        }

        OnPropertyChanged(nameof(KeyGuesses));
        OnPropertyChanged(nameof(KeyGuessHeader));
    }

    /// <summary>The bars the guess looks at: the bars of the time selection, else every bar.</summary>
    private (int FirstBar, int LastBar) BarsToLookAt()
    {
        if (TimeSelection is not { IsEmpty: false } selection)
        {
            return (0, int.MaxValue);
        }

        var range = selection.Normalized();
        var time = Model!.Time;
        return (time.BarAt(range.Start), time.BarAt(range.End - 1));
    }

    /// <summary>A key of the list was chosen: its scale is lit (the Scale box shows it), and the list closes.</summary>
    [RelayCommand]
    private void ApplyKeyGuess(RollKeyGuess? guess)
    {
        if (guess is null)
        {
            return;
        }

        UseScale(guess);
        editorSettings().RollScaleFromGuess = false;
        IsKeyListOpen = false;
        ScaleChanged();
    }

    // ----- Scale degree numbers (FR-I08) and fold to scale (FR-I10) -----

    /// <summary>True when a scale is lit on a pitched staff: what the degree numbers, the fold and the out-of-scale list need.</summary>
    public bool HasLitScale => CanLockScale;

    public bool ShowsDegrees
    {
        get => editorSettings().RollShowDegrees;
        set
        {
            editorSettings().RollShowDegrees = value;
            saveSettings();
            OnPropertyChanged();
            needsPaint = true;
            Update();
        }
    }

    /// <summary>
    /// Fold keeps the rows of one scale, so it is off while the scale follows a song that changes key (the later keys' notes would be hidden); choosing a
    /// scale in the list makes it work again.
    /// </summary>
    public bool CanFold => HasLitScale && CurrentScaleView()?.ChangesKey != true;

    public string FoldToolTip => HasLitScale && !CanFold
        ? "Fold needs one scale for the whole song. This song changes key, so choose a scale in the list instead of Song key."
        : "Show only the rows of the lit scale. The notes stay as they are; notes off the scale are hidden.";

    public bool IsFolded
    {
        get => editorSettings().RollFoldToScale && CanFold;
        set
        {
            editorSettings().RollFoldToScale = value;
            saveSettings();
            OnPropertyChanged();
            ApplyFold();
            NotifyFoldedTools();
            needsPaint = true;
            Update();
        }
    }

    /// <summary>Folds the rows to the lit scale, or unfolds them: the view keeps the middle row. With a scale that follows the song's key the first bar's key is folded to.</summary>
    private void ApplyFold()
    {
        RollScale? wanted = null;
        if (IsFolded && Model is not null)
        {
            wanted = CurrentScaleView()?.ScaleAt(0);
        }

        if (wanted == foldedBy)
        {
            return;
        }

        foldedBy = wanted;
        View.FoldTo(wanted is null ? null : RollFold.Of(wanted));
    }

    // ----- Notes outside the scale (FR-I09) -----

    public IReadOnlyList<OutOfScaleRow> OutOfScaleRows => outOfScaleRows;

    /// <summary>The label of the list's button: "Off scale" (short; the tool and menu line say Off scale notes) with the count of notes outside the scale.</summary>
    public string OutOfScaleText => outOfScaleRows.Count == 0 ? "Off scale" : $"Off scale ({outOfScaleRows.Count})";

    public bool IsOutOfScaleListOpen
    {
        get => isOutOfScaleListOpen;
        set
        {
            isOutOfScaleListOpen = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Reads the notes outside the lit scale again; called after a read of the song and when the scale changes.</summary>
    private void RefreshOutOfScale()
    {
        outOfScaleRows = [];
        if (Model is not null && !IsDrumTrack && CurrentScaleView() is { } scaleView)
        {
            outOfScaleRows = [.. RollOutOfScale.Find(Model, scaleView).Select(RowOf)];
        }

        OnPropertyChanged(nameof(OutOfScaleRows));
        OnPropertyChanged(nameof(OutOfScaleText));
    }

    private OutOfScaleRow RowOf(OutOfScaleNote outside) => new(RollOutOfScale.LineText(screen!.Score, Model!.Time, outside), outside.Note.Item);

    /// <summary>The Snap button of one line: that note goes to the nearest scale note, one undo step.</summary>
    [RelayCommand]
    private void SnapOutOfScaleNote(OutOfScaleRow? row)
    {
        if (row is not null)
        {
            SnapToScale([row.Item]);
        }
    }

    /// <summary>The Snap all button: every note outside the scale goes to its nearest scale note, one undo step.</summary>
    [RelayCommand]
    private void SnapAllOutOfScale() => SnapToScale([.. outOfScaleRows.Select(row => row.Item)]);

    /// <summary>The Delete button of one line: that note is removed, one undo step.</summary>
    [RelayCommand]
    private void DeleteOutOfScaleNote(OutOfScaleRow? row)
    {
        if (row is not null)
        {
            ChangeOutOfScale([row.Item], RollOperations.DeleteOutOfScale);
        }
    }

    /// <summary>The Delete all button: every note outside the scale is removed, one undo step.</summary>
    [RelayCommand]
    private void DeleteAllOutOfScale() => ChangeOutOfScale([.. outOfScaleRows.Select(row => row.Item)], RollOperations.DeleteOutOfScale);

    private void SnapToScale(IReadOnlyCollection<SelectedItem> items) => ChangeOutOfScale(items, RollOperations.SnapToScale);

    private void ChangeOutOfScale(
        IReadOnlyCollection<SelectedItem> items, Func<AlphaTab.Model.Score, RollModel, IReadOnlyCollection<SelectedItem>, RollScaleView, RollOperationResult> operation)
    {
        if (screen is null || Model is null || CurrentScaleView() is not { } scaleView)
        {
            return;
        }

        var made = operation(screen.Score, Model, items, scaleView);
        if (made.Command is not { } command)
        {
            host.ShowMessage(made.Refusal);
            return;
        }

        if (ApplyToEditor(command))
        {
            ShowSkipped(command, made.Skipped);
        }
    }

    // ----- The tools of the Tools menu, Find a tool and the roll's menu (IRollViewHost) -----

    EditResult IRollViewHost.ShowKeyGuesses() => OpenPopup(RollKeyToolsRefusal(needsLitScale: false), () => IsKeyListOpen = true);

    EditResult IRollViewHost.ShowOutOfScaleList() => OpenPopup(RollKeyToolsRefusal(needsLitScale: true), () => IsOutOfScaleListOpen = true);

    EditResult IRollViewHost.ToggleFoldToScale()
    {
        string refusal = RollKeyToolsRefusal(needsLitScale: true);
        if (refusal.Length > 0)
        {
            return EditResult.Refused(refusal);
        }

        if (!CanFold)
        {
            return EditResult.Refused(FoldToolTip);
        }

        IsFolded = !IsFolded;
        return EditResult.Done([]);
    }

    /// <summary>Why the key and scale tools cannot run now, or "": no roll shown, a drum track (no keys or scales there, BR-GC19), or (for the tools that need one) no lit scale.</summary>
    private string RollKeyToolsRefusal(bool needsLitScale)
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return refusal;
        }

        if (IsDrumTrack)
        {
            return DrumTrackHasNoScale;
        }

        return needsLitScale && !HasLitScale ? NoScaleLit : "";
    }

    /// <summary>Opens a popup of the roll's tool bar a moment later, so the closing menu or tool finder does not take it down again (the popups close when focus moves).</summary>
    private static EditResult OpenPopup(string refusal, Action open)
    {
        if (refusal.Length > 0)
        {
            return EditResult.Refused(refusal);
        }

        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Input, open);
        return EditResult.Done([]);
    }

    /// <summary>The roll's own menu lines for the keys, the off-scale list and the fold; they are greyed out on a drum track, and the last two without a lit scale.</summary>
    private void AddKeyAndScaleLines(List<RollMenuLine> lines)
    {
        lines.Add(new RollMenuLine(KeyListLabel, Run: () => RunKeyTool(((IRollViewHost)this).ShowKeyGuesses), IsEnabled: !IsDrumTrack));
        lines.Add(new RollMenuLine(OffScaleLabel, Run: () => RunKeyTool(((IRollViewHost)this).ShowOutOfScaleList), IsEnabled: HasLitScale));
        lines.Add(new RollMenuLine(FoldLabel, IsChecked: IsFolded, Run: () => RunKeyTool(((IRollViewHost)this).ToggleFoldToScale), IsEnabled: CanFold));
        lines.Add(new RollMenuLine(MyScalesLabel, Run: () => MyScalesRequested?.Invoke()));
    }

    /// <summary>The roll's My scales line was chosen: the Editor opens the scales window and reads the Scale lists again.</summary>
    public event Action? MyScalesRequested;

    private void RunKeyTool(Func<EditResult> tool)
    {
        var result = tool();
        if (!result.Success)
        {
            host.ShowMessage(result.Message);
        }
        else if (result.Message.Length > 0)
        {
            host.ShowNotice(result.Message);
        }
    }

    /// <summary>The scale or the song changed: the fold and the out-of-scale list follow, and the buttons that need a lit scale are enabled or not.</summary>
    private void AfterScaleOrSongRead()
    {
        ApplyFold();
        RefreshOutOfScale();
        OnPropertyChanged(nameof(HasLitScale));
        OnPropertyChanged(nameof(CanFold));
        OnPropertyChanged(nameof(FoldToolTip));
        OnPropertyChanged(nameof(IsFolded));
        NotifyFoldedTools();
    }

    /// <summary>Fold takes the Point tool away and gives it back.</summary>
    private void NotifyFoldedTools()
    {
        OnPropertyChanged(nameof(CanUsePoint));
        OnPropertyChanged(nameof(PointToolTip));
        NotifyToolChanged();
    }
}

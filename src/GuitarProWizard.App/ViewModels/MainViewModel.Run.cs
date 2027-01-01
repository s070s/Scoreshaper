using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Preview, Process and Cancel, with progress, counts, log and the result table.</summary>
public sealed partial class MainViewModel
{
    private const double PercentScale = 100;

    private CancellationTokenSource? cancellation;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(ShowGettingStarted), nameof(ShowsGetStartedInTable), nameof(PreviewButtonHint), nameof(ProcessButtonHint), nameof(WatchButtonHint), nameof(CardTitle), nameof(ShowDemoRun))]
    [NotifyPropertyChangedFor(nameof(DeleteResultsHint), nameof(ResetToPresetHint))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(CancelCommand), nameof(CleanOutputFolderCommand),
        nameof(MoveChosenSongsCommand), nameof(ToggleWatchCommand), nameof(RunAgainAndReplaceCommand), nameof(ResetToPresetCommand))]
    private bool isRunning;

    /// <summary>The PC does not go to sleep by itself while a run goes on.</summary>
    partial void OnIsRunningChanged(bool value)
    {
        RefreshResultsFolderButtons();
        if (value)
        {
            StayAwake.Wishes.BeginWork();
            return;
        }

        StayAwake.Wishes.EndWork();
        // The run may have written songs into the folders the Editor's list shows.
        if (SelectedArea == AppArea.Editor)
        {
            _ = Editor.Files.RefreshAsync();
        }
    }

    [ObservableProperty]
    private bool isStopping;

    /// <summary>False until the first Preview or Process, so the progress bar and counts stay hidden at the start.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCounts))]
    private bool hasRun;

    /// <summary>True after a run that found no songs: there is nothing to count, so the bar and chips stay hidden.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCounts))]
    private bool foundNoSongs;

    public bool ShowCounts => HasRun && !FoundNoSongs;

    [ObservableProperty]
    private double progressPercent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CardTitle))]
    private string filesText = RunInfoTexts.NoRunYet;

    private const string CountingText = "Counting the results…";

    [ObservableProperty]
    private string currentFile = "";

    [ObservableProperty]
    private int successfulCount;

    [ObservableProperty]
    private int failedCount;

    /// <summary>Songs skipped so far; the chip shows it while the run goes on, and the reasons replace it after the run.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSkippedChip))]
    private int skippedCount;

    /// <summary>One chip per reason songs were skipped ("Demo limit", "Same music", "Already there"), filled after the run.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSkippedChip))]
    private IReadOnlyList<ReasonChip> skippedChips = [];

    public bool ShowSkippedChip => SkippedCount > 0 && SkippedChips.Count == 0;

    /// <summary>The "Done, check", "Done, unchanged", "Sheets missing" and "Stopped" chips; each shows only when its count is above 0.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCheck))]
    private int checkCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnchanged))]
    private int unchangedCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSheetsMissing))]
    private int sheetsMissingCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStopped))]
    private int stoppedCount;

    public bool HasCheck => CheckCount > 0;

    public bool HasUnchanged => UnchangedCount > 0;

    public bool HasSheetsMissing => SheetsMissingCount > 0;

    public bool HasStopped => StoppedCount > 0;

    /// <summary>The time left while a run goes on ("About 40 seconds left"); "" until the run has measured enough to say.</summary>
    [ObservableProperty]
    private string timeText = "";

    /// <summary>The Demo's own count during a Process run ("Demo: 6 of 10 songs saved") and its bar; "" in the full version and in a Preview.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDemoRun))]
    private string demoRunText = "";

    [ObservableProperty]
    private double demoRunPercent;

    public bool ShowDemoRun => RunInfoTexts.ShowsDemoRun(IsRunning, IsMovingResults, DemoRunText);

    /// <summary>The chip chosen above the table: all rows, only the failed ones or only the skipped ones (not saved, like the boxes before it).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowGettingStarted), nameof(ShowsGetStartedInTable), nameof(EmptyTableText), nameof(IsAllChipChosen), nameof(IsFailedChipChosen), nameof(IsSkippedChipChosen))]
    private ResultChip chosenChip;

    /// <summary>The text of the "Find a song or part" box: only rows with this in the song's or the part's name are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowGettingStarted), nameof(ShowsGetStartedInTable), nameof(EmptyTableText))]
    private string resultSearch = "";

    public bool IsAllChipChosen
    {
        get => ChosenChip == ResultChip.All;
        set => ChooseChip(value, ResultChip.All);
    }

    public bool IsFailedChipChosen
    {
        get => ChosenChip == ResultChip.Failed;
        set => ChooseChip(value, ResultChip.Failed);
    }

    public bool IsSkippedChipChosen
    {
        get => ChosenChip == ResultChip.Skipped;
        set => ChooseChip(value, ResultChip.Skipped);
    }

    /// <summary>A chip that is switched off is not a choice: the one switched on takes its place.</summary>
    private void ChooseChip(bool isOn, ResultChip chip)
    {
        if (isOn)
        {
            ChosenChip = chip;
        }
    }

    /// <summary>After a Preview: "This is the plan. Nothing was written. ..." in the card header, with its Process button; "" otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlanText), nameof(PlanLine), nameof(ShowSizeLine), nameof(ShowPlanButton))]
    private string planText = "";

    public bool HasPlanText => PlanText.Length > 0;

    /// <summary>The card's Process button: not when the plan holds no new file.</summary>
    public bool ShowPlanButton => RunSizeNotices.OffersProcess(PlanText);

    /// <summary>The plan sentence with the file count after it ("Process will write 120 files ..."), in one line of the card header.</summary>
    public string PlanLine => PlanText.Length == 0 ? "" : RunSizeNotice.Length == 0 ? PlanText : $"{PlanText} {RunSizeNotice}";

    /// <summary>The size lines get a line of their own only when there is no plan line to hold them.</summary>
    public bool ShowSizeLine => !HasPlanText && RunSizeNotice.Length > 0;

    /// <summary>The notices of the last run that need attention (shown above the table), each with its own look and button; none when all is well.</summary>
    public ObservableCollection<NoticeItem> RunNotices { get; } = [];

    /// <summary>The text of all notices in one string, for the empty table that repeats it.</summary>
    private string RunNoticeText => string.Join(Environment.NewLine, RunNotices.Select(notice => notice.Text));

    private void SetRunNotices(IEnumerable<NoticeItem> notices)
    {
        RunNotices.Clear();
        foreach (NoticeItem notice in notices)
        {
            RunNotices.Add(notice);
        }
    }

    /// <summary>Replaced as a whole after a run: adding thousands of rows one by one froze the window for seconds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowGettingStarted), nameof(ShowsGetStartedInTable), nameof(EmptyTableText))]
    private ObservableCollection<ResultRow> results = [];

    /// <summary>"Ready" after a Preview (nothing was written), "Done" after Process.</summary>
    [ObservableProperty]
    private string doneLabel = DoneWord;

    /// <summary>Start of the log line that names the report folder; a double-click on it opens the folder.</summary>
    public const string ReportSavedPrefix = "Report saved in ";

    private const string DoneWord = "Done";
    private const string ReadyWord = "Ready";

    /// <summary>The text in the empty results table: the how-to before the first run, what happened after a run or a delete, or "No failed parts.".</summary>
    public bool ShowGettingStarted => !IsRunning && (Results.Count == 0 || FilterHidesEverything);

    /// <summary>The chip or the search leaves no song in the table.</summary>
    private bool FilterHidesEverything => Results.Count > 0 && !Results.Any(row => row.IsSongRow && IsShown(row));

    public bool IsIdle => !IsRunning && !IsWatching;

    /// <summary>The log keeps the newest lines only, so a very long run cannot grow it (or the list showing it) without end.</summary>
    private const int MostLogLines = 2000;

    public ObservableCollection<string> LogLines { get; } = [];

    /// <summary>Songs with an unclear key from the last run, so their key can be picked for "Move chosen songs".</summary>
    public ObservableCollection<KeyChoiceRow> KeyChoiceRows { get; } = [];

    public bool HasKeyChoices => KeyChoiceRows.Count > 0;

    /// <summary>Songs moved by "Move chosen songs" with their picked key; their rows stay in the key view.</summary>
    private readonly List<(string File, string Key)> movedKeyChoices = [];

    /// <summary>Rows of songs still waiting for a key when a second pass starts.</summary>
    private List<KeyChoiceRow> keptWaitingRows = [];

    /// <summary>The tooltip of "Move chosen songs": says why it is greyed when no song has a key yet.</summary>
    public string MoveChosenSongsHint
    {
        get
        {
            if (NotReadyReason() is { } reason)
            {
                return reason;
            }

            if (!ResultsAreOfThisFolder)
            {
                return OtherSongsFolderText;
            }

            return KeyChoiceRows.Any(IsPicked)
                ? "Process only the songs with a picked key, moving each from that key to the target key."
                : "Pick a key for at least one song first.";
        }
    }

    private const string OtherSongsFolderText = "These results are from another songs folder. Press Preview or Process.";
    private const string RunAgainHint = "Make the files again and replace the ones already in the save folder.";

    /// <summary>The buttons of a finished run work only while the songs folder is still the one of that run.</summary>
    private bool ResultsAreOfThisFolder => FolderPaths.IsSameFolder(resultsSettings.Input.InputFolder, Settings.InputFolder);

    private string RunAgainActionHint => NotReadyReason() ?? (ResultsAreOfThisFolder ? RunAgainHint : OtherSongsFolderText);

    private bool CanRunAgain() => CanRun() && ResultsAreOfThisFolder;

    /// <summary>Greys or lights the buttons of the old results after a setting changed, with the reason on them.</summary>
    private void RefreshResultsFolderButtons()
    {
        MoveChosenSongsCommand.NotifyCanExecuteChanged();
        RunAgainAndReplaceCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(MoveChosenSongsHint));
        for (int index = 0; index < RunNotices.Count; index++)
        {
            NoticeItem notice = RunNotices[index];
            if (notice.Command == RunAgainAndReplaceCommand && notice.ActionHint != RunAgainActionHint)
            {
                RunNotices[index] = notice with { ActionHint = RunAgainActionHint };
            }
        }
    }

    private static bool IsPicked(KeyChoiceRow row) => !row.IsMoved && row.ChosenKey.Length > 0;

    private bool CanRun() => NotReadyReason() is null;

    partial void OnChosenChipChanged(ResultChip value)
    {
        ApplyResultFilter();
        SearchOrViewChanged();
    }

    partial void OnResultSearchChanged(string value) => _ = FilterAfterPauseAsync(value);

    /// <summary>A word typed quickly is searched once: going through a big table at every letter holds the window.</summary>
    private static readonly TimeSpan ResultSearchPause = TimeSpan.FromMilliseconds(250);

    private async Task FilterAfterPauseAsync(string typed)
    {
        // An emptied box shows every row at once.
        if (typed.Length > 0)
        {
            await Task.Delay(ResultSearchPause);
            if (ResultSearch != typed)
            {
                return;
            }
        }

        ApplyResultFilter();
        SearchOrViewChanged();
    }

    /// <summary>A new table shows all its rows: the chip and the search of the last one are not a setting.</summary>
    private void ShowAllRows()
    {
        ChosenChip = ResultChip.All;
        ResultSearch = "";
    }

    partial void OnResultsChanged(ObservableCollection<ResultRow> value)
    {
        openSongs.Clear();
        partsOfSongs.Clear();
        RegisterOpenSongs(value);
        IndexParts(value);
        CountResults(value);
        RefreshDragHints(false);
        ApplyResultFilter();
    }

    /// <summary>The songs whose parts are shown (the key of a song row is its file).</summary>
    private readonly HashSet<string> openSongs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The part rows of each song (the key is the song's file), so a song row can be kept when one of its parts fits the search.</summary>
    private readonly Dictionary<string, List<ResultLine>> partsOfSongs = new(StringComparer.OrdinalIgnoreCase);

    private void IndexParts(IEnumerable<ResultRow> rows)
    {
        foreach (ResultRow row in rows.Where(row => !row.IsSongRow))
        {
            if (!partsOfSongs.TryGetValue(row.File, out List<ResultLine>? lines))
            {
                lines = [];
                partsOfSongs[row.File] = lines;
            }

            lines.Add(row.ToLine());
        }
    }

    /// <summary>Puts the rows of a watch batch into the table in place of the old rows of its songs.</summary>
    private void ReplaceRows(List<ResultRow> newRows)
    {
        ResultRow? chosen = SelectedResult;
        var songs = newRows.Select(row => row.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var oldLines = Results.Where(row => songs.Contains(row.File)).Select(row => row.ToLine()).ToList();
        foreach (ResultRow row in newRows.Where(row => row.IsSongRow))
        {
            openSongs.Remove(row.File);
            partsOfSongs.Remove(row.File);
        }

        // Before the rows go in: the table's filter looks the parts up as soon as a row is added.
        IndexParts(newRows);
        ResultRow? newChoice = ResultRowMerge.Replace(Results, newRows, chosen);
        RegisterOpenSongs(newRows);
        ChipCounts = ResultFilter.CountAfter(ChipCounts, oldLines, newRows.Select(row => row.ToLine()));
        ApplyResultFilter();
        ChooseAgain(chosen, newChoice);
    }

    /// <summary>What was open and chosen before "Move chosen songs" emptied the table.</summary>
    private RowMemory? memoryBeforeRun;

    /// <summary>The table of a whole run is new; the songs that were open stay open and the chosen row stays chosen.</summary>
    private void ShowNewRows(List<ResultRow> newRows)
    {
        ResultRow? chosen = SelectedResult;
        var memory = RowMemory.Note(Results, chosen, memoryBeforeRun);
        memoryBeforeRun = null;
        ResultRow? newChoice = memory.GiveTo(newRows);
        Results = new ObservableCollection<ResultRow>(newRows);
        ChooseAgain(chosen, newChoice);
    }

    /// <summary>The part that is playing goes on playing, and the line of the player stays where it is.</summary>
    private void ChooseAgain(ResultRow? chosen, ResultRow? newChoice)
    {
        bool isPlayingPart = chosen is not null && newChoice is not null && chosen == PlayingRow;
        double line = PreviewSeconds;
        if (isPlayingPart)
        {
            PlayingRow = newChoice;
        }

        SelectedResult = newChoice;
        if (isPlayingPart)
        {
            PreviewSeconds = line;
        }
    }

    private void CountResults(IEnumerable<ResultRow> rows) => ChipCounts = ResultFilter.Count(SongLinesOf(rows));

    /// <summary>The chips count songs, so no line is made for a part.</summary>
    private static IEnumerable<ResultLine> SongLinesOf(IEnumerable<ResultRow> rows) => rows.Where(row => row.IsSongRow).Select(row => row.ToLine());

    private void RegisterOpenSongs(IEnumerable<ResultRow> rows)
    {
        foreach (ResultRow row in rows.Where(row => row.IsSongRow && row.IsExpanded))
        {
            openSongs.Add(row.File);
        }
    }

    /// <summary>The table shows the default view of Results, so filtering that view hides rows without removing them.</summary>
    private void ApplyResultFilter()
    {
        ICollectionView view = CollectionViewSource.GetDefaultView(Results);
        if (view.Filter == null)
        {
            view.Filter = IsShown;
        }
        else
        {
            view.Refresh();
        }

        RefreshSearchCount();
    }

    /// <summary>A row is shown when it fits the chip and the search; a part row also needs its song to be open, unless a search is on.</summary>
    private bool IsShown(object item)
    {
        if (item is not ResultRow row)
        {
            return false;
        }

        IEnumerable<ResultLine> parts = partsOfSongs.GetValueOrDefault(row.File) ?? [];
        if (!ResultFilter.IsShown(ChosenChip, ResultSearch, row.ToLine(), parts))
        {
            return false;
        }

        return row.IsSongRow || ResultFilter.ShowsPartRow(openSongs.Contains(row.File), ResultSearch);
    }

    /// <summary>Opens or closes the parts of a song row; a selected part of a song that closes hands the selection to the song row.</summary>
    public void SetSongOpen(ResultRow songRow, bool isOpen)
    {
        if (!songRow.HasParts || songRow.IsExpanded == isOpen)
        {
            return;
        }

        songRow.IsExpanded = isOpen;
        if (isOpen)
        {
            openSongs.Add(songRow.File);
        }
        else
        {
            openSongs.Remove(songRow.File);
        }

        ApplyResultFilter();
        if (!isOpen && SelectedResult is { IsSongRow: false } selected && selected.File == songRow.File)
        {
            SelectedResult = songRow;
        }
    }

    [RelayCommand]
    private void ToggleSong(ResultRow? row)
    {
        if (row != null)
        {
            SetSongOpen(row, !row.IsExpanded);
        }
    }

    /// <summary>The song row a row belongs to: the row itself, or the song row of a part.</summary>
    public ResultRow? SongRowOf(ResultRow row) => row.IsSongRow ? row : Results.FirstOrDefault(other => other.IsSongRow && other.File == row.File);

    // ----- The empty table, results from earlier settings, and the table filling during a run -----

    private const string FirstRunText = "Your parts will appear here.\n\nEach row is one part you can play, drag into your music program or open in the Editor.";

    /// <summary>Shown over the table once a setting changed after the results were made.</summary>
    public const string StaleResultsText = "These results are from the earlier settings";

    /// <summary>Finished songs reach the table about this often, so a run of thousands of songs never floods the window.</summary>
    private static readonly TimeSpan TableFillInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>What the empty table says when no filter is on; set by the run or by Delete results.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyTableText))]
    private string emptyResultsText = FirstRunText;

    /// <summary>The songs each chip counts; the chips show the numbers.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FailedRowCount), nameof(AllChipText), nameof(FailedChipText), nameof(SkippedChipText), nameof(ShowGettingStarted), nameof(ShowsGetStartedInTable), nameof(EmptyTableText))]
    private ResultChipCounts chipCounts = new(0, 0, 0);

    /// <summary>Songs in the table that failed.</summary>
    public int FailedRowCount => ChipCounts.Failed;

    [ObservableProperty]
    private bool resultsAreStale;

    /// <summary>True while Delete results moves the files; closing the window then asks about that, not about a run.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StoppingText))]
    [NotifyPropertyChangedFor(nameof(StopRunHint))]
    [NotifyPropertyChangedFor(nameof(ShowDemoRun))]
    private bool isMovingResults;

    /// <summary>What the stop label says: Delete results stops after its current group of files, a run after its current part.</summary>
    public string StoppingText => IsPuttingBack ? "Stopping after the current file…"
        : IsMovingResults ? "Stopping after the current group of files…" : RunInfoTexts.StoppingText(ResultsAreCatalogOnly);

    /// <summary>The run that made the page, or goes on now, writes only the catalogue.</summary>
    private bool ResultsAreCatalogOnly => resultsSettings.Output.Format == OutputFormat.CatalogOnly;

    /// <summary>True while Undo puts deleted files back; it locks the page as Delete results does.</summary>
    public bool IsPuttingBack { get; private set; }

    /// <summary>The Stop run tooltip: what stopping keeps, which differs between a run and Delete results.</summary>
    public string StopRunHint => IsPuttingBack
        ? "Stop after the current file; files not put back stay in the Recycle Bin."
        : IsMovingResults
        ? "Stop after the current group of files; files already moved stay in the Recycle Bin."
        : RunInfoTexts.StopRunHint(ResultsAreCatalogOnly, IsWatching);

    /// <summary>When a stopped run ends: the Stop run tooltip and the closing question say it in these words.</summary>
    public const string AfterThePartBeingWritten = "after the part being written";

    /// <summary>What the empty table says: why a filter hides the rows, that watching waits for songs, or the how-to, the outcome of a run or of Delete results.</summary>
    public string EmptyTableText => RunInfoTexts.EmptyTableText(IsWatching, FilterHidesEverything, ResultSearch, ChosenChip, EmptyResultsText);

    public string AllChipText => $"All {ChipCounts.All}";

    public string FailedChipText => $"Failed {ChipCounts.Failed}";

    public string SkippedChipText => $"Skipped {ChipCounts.Skipped}";

    /// <summary>Rows of songs that finished during the run, waiting to go into the table.</summary>
    private readonly List<ResultRow> waitingRows = [];

    private readonly Stopwatch tableClock = Stopwatch.StartNew();
    private TimeSpan lastTableFill;

    /// <summary>The settings the results on screen were made with (<see cref="PersonalSettings.ResultsKey"/>); "" when two runs with different ones made them.</summary>
    private string resultsKey = "";

    /// <summary>A change of any setting that a run uses makes the results on screen stale; picking a key, showing more tabs, the gap between dragged parts, the minutes between backups and the processor cores do not (a run's output does not use them).</summary>
    private void MarkResultsStale(string? propertyName)
    {
        bool isAboutTheResults = propertyName is not (nameof(SettingsViewModel.ShowAllSettings) or nameof(SettingsViewModel.KeyChoices)
            or nameof(SettingsViewModel.PresetName))
            && !PersonalSettings.DoesNotChangeRunOutput(propertyName) && !SettingsViewModel.IsLookProperty(propertyName);
        if (isAboutTheResults && !IsRunning && Results.Count > 0)
        {
            // Put back to what the results were made with, they are up to date again.
            ResultsAreStale = PersonalSettings.ResultsKey(Settings.ToSettings()) != resultsKey;
        }
    }

    /// <summary>Concert pitch is ticked in the Editor, not on the settings pages, and changes the sheets of a run.</summary>
    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(EditorViewModel.ConcertPitch))
        {
            MarkResultsStale(eventArgs.PropertyName);
        }
    }

    /// <summary>Adds the songs that finished since the last time to the table, at most twice a second.</summary>
    private void ShowFinishedSongs(IReadOnlyList<ResultRow> finishedRows)
    {
        waitingRows.AddRange(finishedRows);

        if (waitingRows.Count == 0 || tableClock.Elapsed - lastTableFill < TableFillInterval)
        {
            return;
        }

        RegisterOpenSongs(waitingRows);
        IndexParts(waitingRows);
        // New songs go at the end, so the rows the buyer is looking at never move; the finished table puts failed songs first.
        foreach (ResultRow row in waitingRows)
        {
            Results.Add(row);
        }

        // Only the new rows are counted: counting the whole table twice a second holds the window with a big folder.
        ChipCounts = ResultFilter.CountAfter(ChipCounts, [], SongLinesOf(waitingRows));
        waitingRows.Clear();
        lastTableFill = tableClock.Elapsed;
    }

    /// <summary>The card, chips and table as before the first run, after Delete results; the table says what happened.</summary>
    private void ShowNoRunYet(string tableText)
    {
        Results = [];
        lastFiles = [];
        savedFiles = [];
        EmptyPage(RunInfoTexts.NoRunYet, tableText);
        HasRun = false;
        LastReportFolder = "";
        keptWaitingRows = [];
        movedKeyChoices.Clear();
    }

    /// <summary>
    /// Takes every line of the last run off the results page: counts, notices, plan and size lines and the card's text. The table and
    /// what is remembered beside it are the caller's, as a watch batch keeps them.
    /// </summary>
    private void EmptyPage(string cardText, string tableText)
    {
        waitingRows.Clear();
        ResetCounts();
        SkippedChips = [];
        ResultsAreStale = false;
        FoundNoSongs = false;
        FilesText = cardText;
        CurrentFile = "";
        TimeText = "";
        ProgressPercent = 0;
        EmptyResultsText = tableText;
        RunNotices.Clear();
        PlanText = "";
        RunSizeNotice = "";
        IsKeysViewOpen = false;
        KeyChoiceRows.Clear();
        OnPropertyChanged(nameof(HasKeyChoices));
    }

    /// <summary>
    /// Looks through the save folder and its reports off the window's thread, with the buttons locked. Null when the
    /// musician stopped it: nothing is asked and nothing moves.
    /// </summary>
    private async Task<CleanPlan?> CountResultsAsync(string outputFolder, string inputFolder)
    {
        string cardTextBefore = FilesText;
        using var stopCounting = new CancellationTokenSource();
        cancellation = stopCounting;
        IsStopping = false;
        IsMovingResults = true;
        IsRunning = true;
        FilesText = CountingText;
        CurrentFile = outputFolder;
        try
        {
            CleanPlan plan = await Task.Run(() => OutputCleaner.Plan(outputFolder, inputFolder, cancellationToken: stopCounting.Token));
            return stopCounting.IsCancellationRequested ? null : plan;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            FilesText = cardTextBefore;
            CurrentFile = "";
            cancellation = null;
            IsRunning = false;
            IsMovingResults = false;
            IsStopping = false;
        }
    }

    /// <summary>
    /// Moves the files off the window's thread (the Recycle Bin needs tens of milliseconds per file, so a big result set takes
    /// minutes); the card counts the files, and Cancel stops before the next one.
    /// </summary>
    private async Task MoveResultsAsync(CleanPlan plan)
    {
        string cardTextBefore = FilesText;
        double percentBefore = ProgressPercent;
        using var stopMoving = new CancellationTokenSource();
        cancellation = stopMoving;
        IsStopping = false;
        IsMovingResults = true;
        IsRunning = true;
        FilesText = ResultWords.Moving(0, plan.TotalFiles);
        CurrentFile = plan.Folder;
        var progress = new Progress<int>(done =>
        {
            FilesText = ResultWords.Moving(done, plan.TotalFiles);
            ProgressPercent = done * PercentScale / plan.TotalFiles;
        });
        try
        {
            CleanResult result = await Task.Run(() => OutputCleaner.Clean(plan, null, null, progress, cancellationToken: stopMoving.Token));
            CurrentFile = "";
            bool clearsTheTable = FolderPaths.ClearsResults(plan.Folder, resultsSaveFolder, Results.Count);
            if (result.Removed == 0 || result.FolderGone || !clearsTheTable)
            {
                FilesText = cardTextBefore;
                ProgressPercent = percentBefore;
            }

            lastMovedFolder = plan.Folder;
            ShowCleanResult(result, plan.Folder);
        }
        finally
        {
            cancellation = null;
            IsRunning = false;
            IsMovingResults = false;
            IsStopping = false;
        }
    }

    /// <summary>The window's answer to Delete results: the card goes back to "No run yet", and files that could not be moved are named.</summary>
    private void ShowCleanResult(CleanResult result, string cleanedFolder)
    {
        if (result.FolderGone)
        {
            ShowFolderGone(result);
            return;
        }

        string where = result.DeletedForGood ? "deleted" : "moved to the Recycle Bin";
        if (result.StoppedAtOnceText.Length > 0)
        {
            SetRunNotices([new NoticeItem(result.StoppedAtOnceText, NoticeKind.Info)]);
            AddLog(result.StoppedAtOnceText);
            return;
        }

        string stopped = result.WasStopped ? " (you stopped it, so some files are still in the save folder)" : "";
        if (result.Removed > 0)
        {
            bool clearsTheTable = FolderPaths.ClearsResults(cleanedFolder, resultsSaveFolder, Results.Count);
            if (clearsTheTable)
            {
                ShowNoRunYet($"The results were {where}{stopped}. Press Preview or Process to make them again.");
            }

            string whichResults = clearsTheTable ? "The results" : $"The results in {cleanedFolder}";
            AddLog($"{whichResults} were {where}: {ResultWords.Files(result.Removed)}{stopped}.");
            lastMoved = result.Moved;
            ToastRequested?.Invoke($"{ResultWords.Files(result.Removed)} {(result.DeletedForGood ? "deleted for good" : "moved to the Recycle Bin")}.", !result.DeletedForGood);
        }

        if (result.NotMoved.Count == 0)
        {
            return;
        }

        string left = result.DeletedForGood ? "could not be deleted" : "could not be moved to the Recycle Bin";
        string names = string.Join(", ", result.NotMoved.Take(MostFilesNamed).Select(file => Path.GetFileName(file.File)));
        string more = result.NotMoved.Count > MostFilesNamed ? $" and {result.NotMoved.Count - MostFilesNamed} more" : "";
        SetRunNotices([new NoticeItem($"{ResultWords.Files(result.NotMoved.Count)} {left} and {(result.NotMoved.Count == 1 ? "stays" : "stay")} in the save folder: {names}{more}. " +
            $"{result.NotMoved[0].Reason}", NoticeKind.Error)]);
        result.NotMoved.ForEach(file => AddLog($"Left in the save folder: {file.File} — {file.Reason}"));
    }

    /// <summary>The save folder went away: the table stays, as most files are still there, and Undo is only for the files really moved.</summary>
    private void ShowFolderGone(CleanResult result)
    {
        string text = CleanResult.FolderGoneText(result.NotReached);
        SetRunNotices([new NoticeItem(text, NoticeKind.Error)]);
        AddLog(text);
        if (result.Removed == 0)
        {
            return;
        }

        lastMoved = result.Moved;
        ToastRequested?.Invoke($"{ResultWords.Files(result.Removed)} {(result.DeletedForGood ? "deleted for good" : "moved to the Recycle Bin")}.", result.Moved.Count > 0);
    }

    /// <summary>Files named in the notice after Delete results; the log names them all.</summary>
    private const int MostFilesNamed = 5;

    /// <summary>Raised with the sentence of the toast and whether it has Undo; the window shows it.</summary>
    public event Action<string, bool>? ToastRequested;

    /// <summary>A sentence about the sound (loading, or why Windows' sound plays instead) arrives on any thread: it is shown as a toast on the window's thread.</summary>
    private void ShowSoundNotice(string sentence) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        if (sentence.Length == 0)
        {
            ToastDismissRequested?.Invoke();
            return;
        }

        ToastRequested?.Invoke(sentence, false);
    });

    /// <summary>The loading note of the sound is done: the window takes the toast away.</summary>
    public event Action? ToastDismissRequested;

    /// <summary>The files the last Delete results put in the Recycle Bin, for Undo.</summary>
    private List<MovedFile> lastMoved = [];

    /// <summary>The save folder those files came from.</summary>
    private string lastMovedFolder = "";

    /// <summary>The toast's Undo: puts the files of the last Delete results back, then the table says so. Files that cannot come back are named.</summary>
    [RelayCommand]
    private async Task UndoDeleteAsync()
    {
        List<MovedFile> moved = lastMoved;
        lastMoved = [];
        if (moved.Count == 0)
        {
            return;
        }

        RestoreResult result;
        try
        {
            result = await PutBackAsync(moved);
        }
        catch (Exception error)
        {
            SetRunNotices([new NoticeItem($"{ErrorText.Describe(error, "The files could not be put back from the Recycle Bin", ErrorText.TryAgainOrSupport)} You can restore them from the Recycle Bin yourself.", NoticeKind.Error)]);
            AddLog($"Undo failed: {ErrorText.Details(error)}");
            return;
        }
        finally
        {
            AskFoldersAgain();
        }

        if (result.Restored > 0)
        {
            string stopped = result.WasStopped ? " You stopped it, so the rest is still in the Recycle Bin." : "";
            bool clearsTheTable = FolderPaths.ClearsResults(lastMovedFolder, resultsSaveFolder, Results.Count);
            if (clearsTheTable)
            {
                ShowNoRunYet($"{ResultWords.Files(result.Restored)} put back in the save folder.{stopped} Press Preview or Process to see the results again.");
            }

            _ = FindLastReportAsync();
            string whichFolder = clearsTheTable ? "" : $" to {lastMovedFolder}";
            AddLog($"Undo: {ResultWords.Files(result.Restored)} put back from the Recycle Bin{whichFolder}.");
            ToastRequested?.Invoke($"{ResultWords.Files(result.Restored)} put back.", false);
        }

        if (result.NotRestored.Count > 0)
        {
            ShowNotRestored(result);
        }
    }

    /// <summary>Takes the files out of the Recycle Bin with the page locked, as Delete results is: the card counts them, and Stop ends it after a file.</summary>
    private async Task<RestoreResult> PutBackAsync(List<MovedFile> moved)
    {
        string cardTextBefore = FilesText;
        double percentBefore = ProgressPercent;
        using var stopPuttingBack = new CancellationTokenSource();
        cancellation = stopPuttingBack;
        IsStopping = false;
        IsPuttingBack = true;
        IsMovingResults = true;
        IsRunning = true;
        FilesText = ResultWords.PuttingBack(0, moved.Count);
        var progress = new Progress<int>(done =>
        {
            FilesText = ResultWords.PuttingBack(done, moved.Count);
            ProgressPercent = done * PercentScale / moved.Count;
        });
        try
        {
            return await RecycleBinShell.RestoreAsync(moved, progress, stopPuttingBack.Token);
        }
        finally
        {
            FilesText = cardTextBefore;
            ProgressPercent = percentBefore;
            cancellation = null;
            IsRunning = false;
            IsMovingResults = false;
            IsPuttingBack = false;
            IsStopping = false;
        }
    }

    private void ShowNotRestored(RestoreResult result)
    {
        string names = string.Join(", ", result.NotRestored.Take(MostFilesNamed).Select(file => Path.GetFileName(file.File)));
        string more = result.NotRestored.Count > MostFilesNamed ? $" and {result.NotRestored.Count - MostFilesNamed} more" : "";
        SetRunNotices([new NoticeItem($"{ResultWords.Files(result.NotRestored.Count)} could not be put back: {names}{more}. {result.NotRestored[0].Reason}", NoticeKind.Error)]);
        result.NotRestored.ForEach(file => AddLog($"Not put back: {file.File} — {file.Reason}"));
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task PreviewAsync() => RunBatchAsync(previewOnly: true);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ProcessAsync() => RunBatchAsync(previewOnly: false);

    /// <summary>The second pass of "Move to key": processes only the songs whose unclear key was picked.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveChosenSongs))]
    private async Task MoveChosenSongsAsync()
    {
        var pickedRows = KeyChoiceRows.Where(IsPicked).ToList();
        // A picked song may have been renamed or moved since the run that listed it.
        var songs = FolderPaths.FilesStillThere(FolderPaths.Clean(Settings.InputFolder), pickedRows.Select(row => row.File));
        var goneSongs = pickedRows.Select(row => row.File).Except(songs).ToList();
        foreach (var row in pickedRows.Where(row => songs.Contains(row.File)))
        {
            // A key filled in from the file's signature is saved only now, when the buyer confirms it by pressing the button.
            Settings.SetKeyChoice(row.File, row.ChosenKey);
            movedKeyChoices.RemoveAll(moved => moved.File == row.File);
            movedKeyChoices.Add((row.File, row.ChosenKey));
        }

        if (songs.Count > 0)
        {
            await RunBatchAsync(previewOnly: false, songs);
        }
        else
        {
            RunNotices.Clear();
        }

        if (goneSongs.Count > 0)
        {
            RunNotices.Add(new NoticeItem(RunInfoTexts.GoneSongsNotice(goneSongs), NoticeKind.Warning));
        }
    }

    private bool CanMoveChosenSongs() => CanRun() && ResultsAreOfThisFolder && KeyChoiceRows.Any(IsPicked);

    private void OnKeyChosen(string file, string key)
    {
        // A key picked for a song of another songs folder is not kept: it would be looked up in the new one.
        if (ResultsAreOfThisFolder)
        {
            Settings.SetKeyChoice(file, key);
        }

        MoveChosenSongsCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(MoveChosenSongsHint));
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel()
    {
        IsStopping = true;
        // Whoever presses Stop wants the work to end, so no further group of a watched folder starts.
        if (IsWatching)
        {
            StopWatching();
        }

        cancellation?.Cancel();
    }

    /// <param name="isWatchBatch">A run started by the watch folder: the log is kept and nothing goes to the Recycle Bin.</param>
    /// <param name="overwriteExisting">"Run again and replace": for this run only, files already in the save folder are written over (the setting itself stays as it is).</param>
    private async Task RunBatchAsync(bool previewOnly, IReadOnlyCollection<string>? onlyFiles = null, bool isWatchBatch = false, bool overwriteExisting = false)
    {
        askedBeforeRun = false;
        // A drive too full for any run is refused below, before every question.
        if (!previewOnly && onlyFiles == null && !isWatchBatch && DiskSpace.ProblemFor(FolderPaths.Clean(Settings.OutputFolder)).Length == 0 && !ConfirmLargeRun())
        {
            return;
        }

        string diskProblem = previewOnly ? "" : DiskSpace.ProblemFor(FolderPaths.Clean(Settings.OutputFolder));
        if (diskProblem.Length > 0)
        {
            Dialogs.ShowProblem(diskProblem);
            return;
        }

        if (!previewOnly && !DiskSpace.MayGoOn(FolderPaths.Clean(Settings.OutputFolder), isWatchBatch ? null : question => Dialogs.Ask(question, "Process anyway"), AddLog))
        {
            return;
        }

        // Process makes the save folder now, so a place that cannot be written to stops it here with one sentence.
        string makeProblem = previewOnly || isWatchBatch ? "" : SaveFolderMaker.TryCreate(FolderPaths.Clean(Settings.OutputFolder));
        if (makeProblem.Length > 0)
        {
            Dialogs.ShowProblem(makeProblem);
            return;
        }

        // Taken before anything changes: a run that cannot start gives this page back.
        PageBeforeRun before = RememberPage();
        if (onlyFiles == null)
        {
            // A new full run starts the key view over; only the second pass keeps the moved songs on it.
            movedKeyChoices.Clear();
        }

        WizardSettings runSettings = Settings.ToSettings();
        // Taken before the run changes its own copy.
        string screenKey = PersonalSettings.ResultsKey(runSettings);
        if (isWatchBatch)
        {
            WatchBatch.Apply(runSettings);
        }

        if (overwriteExisting)
        {
            runSettings.Output.IfFileExists = ExistingFileMode.Overwrite;
        }

        bool isCatalogRun = !previewOnly && runSettings.Output.Format == OutputFormat.CatalogOnly;
        bool hadSaidSettingsNotSaved = settingsNotSaved is not null;
        SaveLastSettings();
        // The second pass only runs some songs; the other songs still waiting for a key keep their rows (PrepareForRun clears them).
        keptWaitingRows = onlyFiles == null ? [] : KeyChoiceRows.Where(row => !row.IsMoved).ToList();
        // The files stay where this run puts them, even when the save folder setting is changed later.
        resultsSaveFolder = FolderPaths.Clean(Settings.OutputFolder);
        resultsSettings = runSettings.Clone();
        // A run of some songs keeps the rows of the others: the table is up to date only when both runs had the same settings.
        bool keepsOtherRows = onlyFiles != null && !isWatchBatch;
        resultsKey = keepsOtherRows && resultsKey != screenKey ? "" : screenKey;
        resultsStartedUtc = DateTime.UtcNow;
        DragJob runJob = NewDragJob() with { IsPreview = previewOnly };
        memoryBeforeRun = onlyFiles == null || isWatchBatch ? null : RowMemory.Note(Results, SelectedResult);
        PrepareForRun(previewOnly, isWatchBatch);

        using var runCancellation = new CancellationTokenSource();
        cancellation = runCancellation;
        CancellationToken token = runCancellation.Token;
        // Progress<T> is created here on the window's thread, so updates arrive on the window's thread.
        // A watch batch changes the table once, at its end: rows added before would stand beside the old rows of a changed song.
        var progress = new RowBuildingProgress((value, rows) => ShowProgress(value, isWatchBatch ? [] : rows));
        var processor = new BatchProcessor(songStores: MovedSongs.OfTheApp);
        RunSizeGuard? sizeGuard = NewSizeGuard(previewOnly, isWatchBatch, runCancellation);
        using IDisposable? sizeGuardScope = sizeGuard?.Use();
        using IDisposable recycleQuestionScope = NewRecycleBinQuestion().Use();
        bool isResultShown = false;
        int songsMade = 0;
        try
        {
            // Task.Run keeps the window responsive even if the work starts with a long, non-waiting step.
            Task<BatchResult> batch = Task.Run(() => processor.RunAsync(runSettings, previewOnly, progress, token, onlyFiles, watchSession), token);
            // Only a run that saves has a report worth waiting for when Windows ends the session.
            runningBatch = previewOnly ? null : batch;
            BatchResult result = await batch;
            if (isWatchBatch)
            {
                result.Files.Where(file => file.ReplacedFiles).ToList().ForEach(file => AddLog(WatchBatch.ReplacedLine(file.RelativePath)));
            }

            // The songs keep their job when a later run of other songs keeps their rows.
            foreach (FileReport file in result.Files)
            {
                file.DragJob = runJob;
            }

            // Taken before the merge adds the other songs to the result.
            List<FileReport> batchFiles = result.Files;
            songsMade = batchFiles.Count(file => file.Status == FileStatus.Success);
            bool isSecondPass = onlyFiles != null;
            if (isSecondPass)
            {
                SecondPass.Merge(result, lastFiles);
                // Songs of a Preview that were not moved are still only planned, so the page stays a plan.
                DoneLabel = result.Files.Any(SecondPass.IsOnlyPlanned) ? ReadyWord : DoneWord;
            }

            lastFiles = result.Files;
            // The run worked on a copy of the settings, so the keys it took over from moved copies are saved here.
            result.CarriedKeys.ForEach(choice => Settings.SetKeyChoice(choice.File, choice.Key));
            if (!previewOnly)
            {
                RememberSavedFiles(result.Files.Where(file => !SecondPass.IsOnlyPlanned(file)).ToList(), isWholeFolder: !isSecondPass);
            }

            // Built off the window's thread: a big folder has hundreds of thousands of rows.
            List<FileReport> tableFiles = isWatchBatch ? batchFiles : result.Files;
            List<ResultRow> newRows = await Task.Run(() => RowsOf(tableFiles));
            ShowResult(result, isCatalogRun, isSecondPass, isWatchBatch, newRows, isSecondPass ? batchFiles.Count : null);
            isResultShown = true;
            ResultsAreStale = resultsKey != screenKey;
            ShowRunSizeNotices(result, previewOnly, sizeGuard);
            RememberSpeed(result, previewOnly, runSettings);
        }
        catch (OperationCanceledException exception)
        {
            AddLog("Stopped.");
            ShowStoppedRun(exception, before, isResultShown);
        }
        catch (Exception exception)
        {
            // Last safety net: a failed run must be reported in the log, never close the window.
            AddLog($"The run stopped because of a problem: {exception.Message}");
            string logPath = CrashLog.Write(exception, "run");
            if (logPath.Length > 0)
            {
                AddLog($"The details are saved in {logPath}");
            }

            ShowStoppedRun(exception, before, isResultShown);
        }
        finally
        {
            cancellation = null;
            IsRunning = false;
            IsStopping = false;
            ShowExpectedTime();
            // The run cleared the notices; one that first appeared when it started is put back.
            if (!hadSaidSettingsNotSaved && settingsNotSaved is { } notSaved && !RunNotices.Contains(notSaved))
            {
                RunNotices.Insert(0, notSaved);
            }

            LookAtFoldersAgain();
            // A run that was stopped has no result, but the songs it counted left their memory behind.
            memoryCleanUp.AfterRun(isWatchBatch ? songsMade : Math.Max(songsMade, SuccessfulCount), isWatchBatch);
            CleanUpMemoryWhenQuiet();
        }
    }

    /// <summary>What the page showed before a run, to show it again when the run has no result.</summary>
    private sealed record PageBeforeRun(
        ObservableCollection<ResultRow> Results, List<KeyChoiceRow> KeyRows, List<NoticeItem> Notices, List<(string File, string Key)> MovedKeys,
        IReadOnlyList<ReasonChip> SkippedChips, string PlanText, string DoneLabel, bool ResultsAreStale, bool FoundNoSongs,
        (int Successful, int Failed, int Skipped, int Check, int Unchanged, int SheetsMissing, int Stopped) Counts,
        (string SaveFolder, WizardSettings Settings, DateTime StartedUtc, string Key) Run);

    private PageBeforeRun RememberPage() => new(
        Results, [.. KeyChoiceRows], [.. RunNotices], [.. movedKeyChoices], [.. SkippedChips], PlanText, DoneLabel, ResultsAreStale, FoundNoSongs,
        (SuccessfulCount, FailedCount, SkippedCount, CheckCount, UnchangedCount, SheetsMissingCount, StoppedCount),
        (resultsSaveFolder, resultsSettings, resultsStartedUtc, resultsKey));

    private void ShowStoppedRun(Exception problem, PageBeforeRun before, bool isResultShown)
    {
        var page = StoppedRunPage.For(problem, SuccessfulCount + FailedCount + SkippedCount, before.Results, before.KeyRows);
        // A problem after the result is on screen only needs its notice.
        if (!isResultShown)
        {
            ShowPageAgain(before, page);
        }

        if (page.Notice.Length > 0)
        {
            ShowProblemNotice(page.Notice);
        }
    }

    private void ShowPageAgain(PageBeforeRun before, StoppedRun<ResultRow, KeyChoiceRow> page)
    {
        (resultsSaveFolder, resultsSettings, resultsStartedUtc, resultsKey) = before.Run;
        movedKeyChoices.Clear();
        movedKeyChoices.AddRange(before.MovedKeys);
        keptWaitingRows = [];
        waitingRows.Clear();
        Results = before.Results;
        KeyChoiceRows.Clear();
        foreach (KeyChoiceRow row in page.WaitingKeys)
        {
            KeyChoiceRows.Add(row);
        }

        OnPropertyChanged(nameof(HasKeyChoices));
        OnPropertyChanged(nameof(MoveChosenSongsHint));
        MoveChosenSongsCommand.NotifyCanExecuteChanged();
        SetRunNotices(before.Notices);
        PlanText = before.PlanText;
        DoneLabel = before.DoneLabel;
        ResultsAreStale = before.ResultsAreStale;
        FoundNoSongs = before.FoundNoSongs;
        (SuccessfulCount, FailedCount, SkippedCount, CheckCount, UnchangedCount, SheetsMissingCount, StoppedCount) = before.Counts;
        SkippedChips = [.. before.SkippedChips];
        FilesText = page.CardText;
        TimeText = page.TimeText;
        CurrentFile = "";
        ProgressPercent = 0;
        EmptyResultsText = page.Notice.Length > 0 ? page.Notice : FirstRunText;
    }

    /// <summary>
    /// A run of thousands of songs leaves a lot of freed memory behind (about 1 GB after 10,000 songs); one full clean-up
    /// at the end hands it back to Windows, which matters on a PC with little memory.
    /// </summary>
    private static void ReleaseRunMemory()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect();
    }

    private readonly MemoryCleanUp memoryCleanUp = new();

    /// <summary>How often a clean-up that waits for the sound to stop looks again.</summary>
    private static readonly TimeSpan CleanUpRetry = TimeSpan.FromSeconds(2);

    private System.Windows.Threading.DispatcherTimer? cleanUpTimer;

    /// <summary>The clean-up stops every thread for a moment, so it waits while a part or the Editor's song plays.</summary>
    private void CleanUpMemoryWhenQuiet()
    {
        if (memoryCleanUp.TakeDue(PlayingRow != null || Editor.IsSongPlaying))
        {
            ReleaseRunMemory();
        }

        if (!memoryCleanUp.IsWaiting)
        {
            cleanUpTimer?.Stop();
            return;
        }

        cleanUpTimer ??= new System.Windows.Threading.DispatcherTimer(CleanUpRetry, System.Windows.Threading.DispatcherPriority.Background,
            (_, _) => CleanUpMemoryWhenQuiet(), System.Windows.Application.Current.Dispatcher);
        cleanUpTimer.Start();
    }

    /// <summary>The run on its pool thread; null before the first one and for a Preview.</summary>
    private Task? runningBatch;

    /// <summary>Holds the window's thread until the stopped run has written its report, but not longer than Windows waits.</summary>
    public void WaitForRunningBatch() => ShutdownWait.ForRun(runningBatch, ShutdownWait.Limit);

    private void PrepareForRun(bool previewOnly, bool isWatchBatch)
    {
        // The table of a watch session grows: its rows, their open state, the selection, the chip and the search stay.
        if (!isWatchBatch)
        {
            Results = [];
            ShowAllRows();
        }

        RunningTitle = RunInfoTexts.MakingLine(previewOnly, 0, 0, 0, ProductInfo.SongsPerRunLimit, ResultsAreCatalogOnly);
        // The stop words follow what this run makes.
        OnPropertyChanged(nameof(StoppingText));
        OnPropertyChanged(nameof(StopRunHint));
        if (!isWatchBatch)
        {
            LogLines.Clear();
        }

        EmptyPage(ResultWords.SongProgress(0, 0), FirstRunText);
        lastTableFill = tableClock.Elapsed;
        ExpectedTimeText = "";
        ShowDemoCount(previewOnly, 0);
        IsStopping = false;
        IsRunning = true;
        HasRun = true;
        DoneLabel = previewOnly ? ReadyWord : DoneWord;
        AddLog(previewOnly ? "Preview started (nothing is written)." : "Processing started.");
    }

    private void ResetCounts()
    {
        SuccessfulCount = 0;
        FailedCount = 0;
        SkippedCount = 0;
        CheckCount = 0;
        UnchangedCount = 0;
        SheetsMissingCount = 0;
        StoppedCount = 0;
    }

    private void ShowProgress(BatchProgress progress, IReadOnlyList<ResultRow> finishedRows)
    {
        FilesText = ResultWords.SongProgress(progress.FilesDone, progress.FilesTotal);
        bool previewOnly = DoneLabel == ReadyWord;
        RunningTitle = RunInfoTexts.MakingLine(previewOnly, progress.FilesDone, progress.FilesTotal, progress.Successful, ProductInfo.SongsPerRunLimit, ResultsAreCatalogOnly);
        ShowDemoCount(previewOnly, progress.Successful);
        ShowFinishedSongs(finishedRows);
        CurrentFile = progress.CurrentFile;
        SuccessfulCount = progress.Successful;
        FailedCount = progress.Failed;
        SkippedCount = progress.Skipped;
        ProgressPercent = progress.Fraction * PercentScale;
        TimeText = RunInfoTexts.TimeLeftLine(progress);
        if (progress.IsStopping)
        {
            IsStopping = true;
        }

        if (progress.LogLine is not null)
        {
            AddLog(progress.LogLine);
        }
    }

    private void ShowDemoCount(bool previewOnly, int saved)
    {
        if (ProductInfo.SongsPerRunLimit is not int limit || previewOnly)
        {
            DemoRunText = "";
            DemoRunPercent = 0;
            return;
        }

        DemoRunText = RunInfoTexts.DemoCountLine(saved, limit, resultsSettings?.Output.Format == OutputFormat.CatalogOnly);
        DemoRunPercent = Math.Min(saved, limit) * PercentScale / limit;
    }

    /// <summary>The songs a run must have made before its speed is taken as the speed of this PC.</summary>
    private const int SongsToMeasureSpeed = 3;

    /// <summary>
    /// The speed of a finished Process run replaces the assumed one for the settings it ran with in "Process takes about 2 minutes for 40 songs on this PC". A run
    /// counts when it was not stopped and made a few songs; the run itself gives no speed when it was not of the whole songs folder or made little of its work.
    /// </summary>
    private void RememberSpeed(BatchResult result, bool previewOnly, WizardSettings runSettings)
    {
        bool isMeasured = !previewOnly && !result.WasCancelled && result.Successful >= SongsToMeasureSpeed;
        if (isMeasured && result.WorkPerSecond is double speed)
        {
            workPerSecondBySettings[PersonalSettings.SpeedKey(runSettings)] = speed;
        }
    }

    /// <summary>The songs of the last run, so "Move chosen songs" can update their rows instead of replacing the table.</summary>
    private List<FileReport> lastFiles = [];

    /// <summary>The songs as Process saved them (never from a Preview, which saves nothing): watching starts from these.</summary>
    private List<FileReport> savedFiles = [];

    private void RememberSavedFiles(List<FileReport> runFiles, bool isWholeFolder)
    {
        var rerun = runFiles.Select(file => file.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kept = isWholeFolder ? [] : savedFiles.Where(file => !rerun.Contains(file.RelativePath));
        savedFiles = [.. kept, .. runFiles];
    }

    /// <summary>The rows of the finished table, each with the line the search reads. Songs that could not be made come first, so they are never below the fold.</summary>
    private static List<ResultRow> RowsOf(List<FileReport> files)
    {
        // By name as the other lists show songs (a run itself goes by letter code).
        var ordered = files.OrderBy(file => file.RelativePath, Core.Library.ShownText.Order);
        var rows = ReportRows.FailedFirst(ordered).SelectMany(ResultRow.FromFileReport).ToList();
        rows.ForEach(row => row.ToLine());
        return rows;
    }

    /// <param name="isWatchBatch">Only the rows of the batch's songs change; otherwise the table is built anew.</param>
    /// <param name="songsOfSmallRun">How many songs a run of only some songs had; null for a run of the whole folder.</param>
    private void ShowResult(BatchResult result, bool isCatalogRun, bool isSecondPass, bool isWatchBatch, List<ResultRow> newRows, int? songsOfSmallRun)
    {
        if (isWatchBatch)
        {
            ReplaceRows(newRows);
        }
        else
        {
            ShowNewRows(newRows);
        }

        // Counted from the table, so it also fits after "Move chosen songs" updated some rows.
        int finished = result.Files.Count(file => file.Status != FileStatus.Cancelled);
        int partsMade = SecondPass.PartsMade(result, countPlanned: !isSecondPass || DoneLabel == ReadyWord);
        // A run stopped while the folder was still read has found no songs yet, which says nothing about the folder.
        FoundNoSongs = result.Files.Count == 0 && !result.WasCancelled;
        string madeText = ResultsAreCatalogOnly
            ? ResultWords.SongsInCatalogue(finished, result.Files.Count, result.Skipped)
            : ResultWords.PartsFromSongs(partsMade, finished, result.Files.Count, result.Skipped);
        FilesText = FoundNoSongs ? NoSongsFoundText : madeText;
        int songsPlanned = result.Files.Count(SecondPass.IsOnlyPlanned);
        if (isSecondPass && songsPlanned > 0)
        {
            FilesText = SecondPass.CardText(result.Successful, songsPlanned);
        }

        ShowKeyChoices(result);
        SetRunNotices(NoticeItemsOf(result, isCatalogRun));
        PlanText = DoneLabel == ReadyWord && result.Files.Count > 0 ? PlanSentenceOf(result) : "";
        // With no songs the notice says why, and the empty table repeats it.
        EmptyResultsText = result.Files.Count == 0 ? RunNoticeText : FirstRunText;
        ResultsAreStale = false;
        SuccessfulCount = result.Successful;
        FailedCount = result.Failed;
        SkippedCount = result.Skipped;
        SkippedChips = SkipKinds.Count(result.Files).Select(reason => new ReasonChip(SkipKinds.Label(reason.Kind), reason.Songs)).ToList();
        CheckCount = result.NeedingCheck;
        UnchangedCount = result.Unchanged;
        SheetsMissingCount = result.SheetsMissing;
        StoppedCount = result.Cancelled;
        CurrentFile = "";
        TimeText = RunInfoTexts.TimeLine(songsOfSmallRun, result.Elapsed);
        ProgressPercent = result.WasCancelled ? ProgressPercent : PercentScale;
        AddSummaryToLog(result, songsOfSmallRun);
        RefreshDragHints(true);
        RecordFinishedRun(result, isCatalogRun);
    }

    /// <summary>The text of the card while a run goes on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CardTitle))]
    private string runningTitle = "";

    /// <summary>One notice for each message of the run, with its button: Show the 5, Run again and replace, Buy, Choose keys, Process, Open the catalog.</summary>
    private List<NoticeItem> NoticeItemsOf(BatchResult result, bool isCatalogRun)
    {
        var items = new List<NoticeItem>();
        foreach (string text in NoticesOf(result).Where(text => text != PlanSentenceOf(result)))
        {
            items.Add(NoticeItemFor(text, result.ActionOf(text)));
        }

        int waitingForKey = KeyChoiceRows.Count(row => !row.IsMoved);
        if (waitingForKey > 0 && !items.Any(item => item.ActionText == ChooseKeysText(waitingForKey)))
        {
            string songs = waitingForKey == 1 ? "1 song still waits" : $"{waitingForKey} songs still wait";
            items.Add(NoticeItemFor($"{songs} for a key. Pick the keys, then press \"Move chosen songs\".", NoticeAction.ChooseKeys));
        }

        string catalog = Path.Combine(result.ReportFolder, Core.Library.CatalogWriter.HtmlFileName);
        if (isCatalogRun && result.ReportFolder.Length > 0 && File.Exists(catalog))
        {
            catalogFile = catalog;
            items.Add(CatalogNotice(result));
        }

        return items;
    }

    /// <summary>"Ready" in green, or in the plain look how many songs the catalogue of a stopped run holds.</summary>
    private NoticeItem CatalogNotice(BatchResult result)
    {
        bool isStoppedByUser = result.WasCancelled && result.StoppedBecause.Length == 0;
        string stopped = isStoppedByUser ? Core.Library.CatalogWriter.StoppedSentence(result.Files) : "";
        string text = stopped.Length > 0 ? stopped : "The catalogue is ready. No song files were written.";
        NoticeKind kind = stopped.Length > 0 ? NoticeKind.Info : NoticeKind.Success;
        return new NoticeItem(text, kind, "Open the catalogue", OpenCatalogCommand, "Open the catalogue page in your web browser.");
    }

    private NoticeItem NoticeItemFor(string text, NoticeAction action)
    {
        return action switch
        {
            NoticeAction.ShowFailed => new NoticeItem(text, NoticeKind.Error, FailedRowCount == 1 ? "Show it" : $"Show the {FailedRowCount}",
                ShowFailedSongsCommand, "Show only the songs that could not be made."),
            NoticeAction.RunAgainAndReplace => new NoticeItem(text, NoticeKind.Warning, "Run again and replace", RunAgainAndReplaceCommand,
                RunAgainActionHint),
            NoticeAction.Buy => new NoticeItem(text, NoticeKind.Warning, "Buy the full version", BuyFullVersionCommand, ProductInfo.BuyTooltip),
            NoticeAction.ChooseKeys => new NoticeItem(text, NoticeKind.Warning, ChooseKeysText(KeyChoiceRows.Count(row => !row.IsMoved)), OpenKeysViewCommand,
                "Pick the key of each song that waits."),
            _ => new NoticeItem(text, NoticeKind.Warning),
        };
    }

    private static string ChooseKeysText(int songs) => $"Choose keys ({songs})";

    /// <summary>The catalog page of the last catalog-only run, "" when there is none.</summary>
    private string catalogFile = "";

    [RelayCommand]
    private void ShowFailedSongs()
    {
        // The key choices cover the table, so they close; the picked keys are kept.
        IsKeysViewOpen = false;
        ResultSearch = "";
        ChosenChip = ResultChip.Failed;
    }

    /// <summary>"Run again and replace": asks once, then makes the songs that were left alone again with their files written over.</summary>
    [RelayCommand(CanExecute = nameof(CanRunAgain))]
    private Task RunAgainAndReplaceAsync()
    {
        var songs = ExistingFilesSkips.Songs(lastFiles);
        // The old files are gone for good, so the button is red. On a full drive nothing is asked: the run refuses with its sentence.
        if (songs.Count == 0 || (DiskSpace.ProblemFor(FolderPaths.Clean(Settings.OutputFolder)).Length == 0 && !Dialogs.Ask(ExistingFilesSkips.Question(songs.Count), "Replace files", removesFiles: true)))
        {
            return Task.CompletedTask;
        }

        var onlyFiles = songs.Select(file => file.RelativePath).ToList();
        return RunBatchAsync(previewOnly: false, onlyFiles, overwriteExisting: true);
    }

    [RelayCommand]
    private void OpenCatalog()
    {
        string problem = catalogFile.Length > 0 && File.Exists(catalogFile) ? HelpTexts.OpenWithWindows(catalogFile) : "The catalogue is not there any more.";
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }

    // ----- The key choices (the Choose keys notice button opens them in place of the table) and the Details page -----

    [ObservableProperty]
    private bool isKeysViewOpen;

    [RelayCommand]
    private void OpenKeysView() => IsKeysViewOpen = true;

    [RelayCommand]
    private void CloseKeysView() => IsKeysViewOpen = false;

    /// <summary>The folder with the newest report and log ("" until a run saved one).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenLastReportCommand))]
    [NotifyPropertyChangedFor(nameof(OpenLastReportHint))]
    private string lastReportFolder = "";

    /// <summary>What "Open last report" and "Open report folder" do, or why they are off.</summary>
    public string OpenLastReportHint => HasLastReport()
        ? "Open the folder with the newest report and log."
        : "No report yet: Process saves one in the save folder's _reports folder.";

    [RelayCommand(CanExecute = nameof(HasLastReport))]
    private void OpenLastReport()
    {
        string problem = Directory.Exists(LastReportFolder) ? Dialogs.OpenFolder(LastReportFolder, "the report folder") : "The report folder does not exist any more.";
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }

    private bool HasLastReport() => LastReportFolder.Length > 0;

    [RelayCommand]
    private void ShowDetails()
    {
        _ = FindLastReportAsync();
        Dialogs.ShowDetails(this);
    }

    /// <summary>
    /// With no report of this session (the app was just started, or Undo brought results back), the newest one of the save folder is the last
    /// report. The disk is asked off the window's thread: a network drive that is away takes seconds.
    /// </summary>
    private async Task FindLastReportAsync()
    {
        if (IsWatching || LastReportFolder.Length > 0)
        {
            return;
        }

        string saveFolder = FolderPaths.Clean(Settings.OutputFolder);
        string newest = await Task.Run(() => ReportWriter.NewestReportFolder(saveFolder));
        // A run or watching that started meanwhile has its own report.
        if (!IsWatching && LastReportFolder.Length == 0)
        {
            LastReportFolder = newest;
        }
    }

    private const string NoSongsFoundText = "No songs found";

    /// <summary>The run's notices; a Preview of some songs starts with the sentence that says nothing was written.</summary>
    private IEnumerable<string> NoticesOf(BatchResult result) =>
        DoneLabel == ReadyWord && result.Files.Count > 0 ? result.Notices.Prepend(PlanSentenceOf(result)) : result.Notices;

    private string PlanSentenceOf(BatchResult result) => RunSizeNotices.PlanLine(result, ResultsAreCatalogOnly);

    private void ShowKeyChoices(BatchResult result)
    {
        KeyChoiceRows.Clear();
        foreach (FileReport file in result.SongsNeedingKeyChoice)
        {
            KeyChoiceRows.Add(WaitingKeyRow(file));
        }

        foreach (var kept in keptWaitingRows.Where(row => SecondPass.KeepsWaitingRow(row.File, result.Files)))
        {
            KeyChoiceRows.Add(kept);
        }

        keptWaitingRows = [];

        foreach (var (movedFile, movedKey) in movedKeyChoices)
        {
            var report = result.Files.FirstOrDefault(file => file.RelativePath == movedFile);
            if (report is { Status: FileStatus.Success })
            {
                string movedText = $"Moved: {report.KeyText}";
                KeyChoiceRows.Add(new KeyChoiceRow(movedFile, [movedKey], "", movedKey, OnKeyChosen, movedText));
            }
        }

        OnPropertyChanged(nameof(HasKeyChoices));
        OnPropertyChanged(nameof(MoveChosenSongsHint));
        MoveChosenSongsCommand.NotifyCanExecuteChanged();
        if (!HasKeyChoices)
        {
            IsKeysViewOpen = false;
        }
    }

    /// <summary>
    /// A row for a tied song. A key picked earlier is shown (and forgotten when the song file changed since). The file's
    /// own key signature is only named in the row text: it never fills in the choice, the buyer picks.
    /// </summary>
    private KeyChoiceRow WaitingKeyRow(FileReport file)
    {
        var candidates = file.Facts?.Key.Candidates.Select(key => key.Text).ToList() ?? [];
        string chosen = EarlierKeyChoice(file, candidates);
        string fitText = file.Facts?.Key.FitText ?? "";
        if (file.Facts?.Key.FileSignatureKey is MusicalKey signed)
        {
            fitText += $"; the file's key signature says {signed.Text}";
        }

        return new KeyChoiceRow(file.RelativePath, candidates, fitText, chosen, OnKeyChosen);
    }

    private string EarlierKeyChoice(FileReport file, List<string> candidates)
    {
        var choice = KeyChoice.Find(Settings.KeyChoices, file.RelativePath, file.SourcePath);
        if (choice == null)
        {
            // A choice of this path was made for other content: it is forgotten.
            if (Settings.KeyChoices.Any(candidate => candidate.File == file.RelativePath))
            {
                Settings.SetKeyChoice(file.RelativePath, "");
            }

            return "";
        }

        return candidates.Contains(choice.Key) ? choice.Key : "";
    }

    private void AddSummaryToLog(BatchResult result, int? songsOfSmallRun)
    {
        // One summary line, in the words of the screen's chips.
        string ending = result.WasCancelled ? "Stopped early" : "Summary";
        AddLog($"{ending}: {DoneLabel.ToLowerInvariant()} {result.Successful}, failed {result.Failed}, skipped {result.Skipped}, " +
            $"stopped {result.Cancelled}{RunInfoTexts.SummaryTime(songsOfSmallRun, result.Elapsed)}");
        result.Notices.ForEach(AddLog);
        if (result.ReportFolder.Length > 0)
        {
            AddLog(ReportSavedPrefix + result.ReportFolder);
            LastReportFolder = result.ReportFolder;
        }
    }

    private void AddLog(string line)
    {
        LogLines.Add(line);
        if (LogLines.Count > MostLogLines)
        {
            LogLines.RemoveAt(0);
        }
    }
}

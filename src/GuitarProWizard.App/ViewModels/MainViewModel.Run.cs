using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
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
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(ShowGettingStarted), nameof(PreviewButtonHint), nameof(ProcessButtonHint), nameof(WatchButtonHint))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(CancelCommand), nameof(CleanOutputFolderCommand),
        nameof(MoveChosenSongsCommand), nameof(ToggleWatchCommand))]
    private bool isRunning;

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
    private string filesText = NoRunYet;

    private const string NoRunYet = "No run yet";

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

    [ObservableProperty]
    private string timeText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowGettingStarted), nameof(EmptyTableText))]
    private bool showOnlyFailed;

    /// <summary>Messages from the last run that need attention (shown above the table); "" when there are none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RunNoticeKind))]
    private string runNotice = "";

    /// <summary>True when songs failed in the last run, so its notice is red.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RunNoticeKind))]
    private bool runNoticeIsError;

    /// <summary>The look of the run notice: red after failed songs, blue for the plan of a Preview, else amber.</summary>
    public NoticeKind RunNoticeKind =>
        RunNoticeIsError ? NoticeKind.Error : RunNotice == PlanNotice ? NoticeKind.Info : NoticeKind.Warning;

    /// <summary>Replaced as a whole after a run: adding thousands of rows one by one froze the window for seconds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowGettingStarted), nameof(EmptyTableText))]
    private ObservableCollection<ResultRow> results = [];

    /// <summary>"Ready" after a Preview (nothing was written), "Done" after Process.</summary>
    [ObservableProperty]
    private string doneLabel = DoneWord;

    /// <summary>Start of the log line that names the report folder; a double-click on it opens the folder.</summary>
    public const string ReportSavedPrefix = "Report saved in ";

    private const string DoneWord = "Done";
    private const string ReadyWord = "Ready";

    /// <summary>The text in the empty results table: the how-to before the first run, what happened after a run or a delete, or "No failed parts.".</summary>
    public bool ShowGettingStarted => !IsRunning && (Results.Count == 0 || (ShowOnlyFailed && FailedRowCount == 0));

    public bool IsIdle => !IsRunning && !IsWatching;

    /// <summary>The log keeps the newest lines only, so a very long run cannot grow it (or the list showing it) without end.</summary>
    private const int MostLogLines = 2000;

    public ObservableCollection<string> LogLines { get; } = [];

    /// <summary>Songs with an unclear key from the last run, so their key can be picked for "Move chosen songs".</summary>
    public ObservableCollection<KeyChoiceRow> KeyChoiceRows { get; } = [];

    public bool HasKeyChoices => KeyChoiceRows.Count > 0;

    /// <summary>Songs moved by "Move chosen songs" with their picked key; their rows stay on the Keys tab.</summary>
    private readonly List<(string File, string Key)> movedKeyChoices = [];

    /// <summary>Rows of songs still waiting for a key when a second pass starts.</summary>
    private List<KeyChoiceRow> keptWaitingRows = [];

    /// <summary>The tooltip of "Move chosen songs": says why it is greyed when no song has a key yet.</summary>
    public string MoveChosenSongsHint => KeyChoiceRows.Any(IsPicked)
        ? "Process only the songs with a picked key, moving each from that key to the target key."
        : "Pick a key for at least one song first.";

    private static bool IsPicked(KeyChoiceRow row) => !row.IsMoved && row.ChosenKey.Length > 0;

    private bool CanRun() => !IsRunning && !IsWatching && !HasProblems;

    partial void OnShowOnlyFailedChanged(bool value) => ApplyResultFilter();

    partial void OnResultsChanged(ObservableCollection<ResultRow> value)
    {
        FailedRowCount = value.Count(row => row.IsFailed);
        ApplyResultFilter();
    }

    /// <summary>The table shows the default view of Results, so filtering that view hides rows without removing them.</summary>
    private void ApplyResultFilter()
    {
        ICollectionView view = CollectionViewSource.GetDefaultView(Results);
        view.Filter = ShowOnlyFailed ? IsFailedRow : null;
    }

    private static bool IsFailedRow(object row) => row is ResultRow result && result.IsFailed;

    // ----- The empty table, results from earlier settings, and the table filling during a run -----

    private const string FirstRunText = "Your parts will appear here.\n\nChoose your songs folder in step 1; the save folder fills in by itself.\n" +
        "Then press Preview to see the plan without writing anything, or Process to make the files.";

    private const string NoFailedPartsText = "No failed parts.";
    private const string PlanNotice = "This is the plan. Nothing was written. Press Process to make the files.";

    /// <summary>Shown over the table once a setting changed after the results were made.</summary>
    public const string StaleResultsText = "These results are from the earlier settings";

    /// <summary>Finished songs reach the table about this often, so a run of thousands of songs never floods the window.</summary>
    private static readonly TimeSpan TableFillInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>What the empty table says when no filter is on; set by the run or by Delete results.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyTableText))]
    private string emptyResultsText = FirstRunText;

    /// <summary>Rows in the table that failed; the "Show only failed" box shows the number.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOnlyFailedText), nameof(ShowGettingStarted), nameof(EmptyTableText))]
    private int failedRowCount;

    [ObservableProperty]
    private bool resultsAreStale;

    /// <summary>True while Delete results moves the files; closing the window then asks about that, not about a run.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StoppingText))]
    private bool isMovingResults;

    /// <summary>What the stop label says: Delete results stops after its current group of files, a run after its current part.</summary>
    public string StoppingText => IsMovingResults ? "Stopping after the current group of files…" : "Stopping after the current part…";

    /// <summary>What the empty table says: that watching waits for songs, that no part failed, or the how-to, the outcome of a run or of Delete results.</summary>
    public string EmptyTableText => IsWatching ? WaitingForSongsText : ShowOnlyFailed && Results.Count > 0 ? NoFailedPartsText : EmptyResultsText;

    public string ShowOnlyFailedText => $"Show only failed ({FailedRowCount})";

    /// <summary>Rows of songs that finished during the run, waiting to go into the table.</summary>
    private readonly List<ResultRow> waitingRows = [];

    private readonly Stopwatch tableClock = Stopwatch.StartNew();
    private TimeSpan lastTableFill;

    /// <summary>A change of any setting that a run uses makes the results on screen stale; picking a key or showing more tabs does not.</summary>
    private void MarkResultsStale(string? propertyName)
    {
        bool isAboutTheResults = propertyName is not (nameof(SettingsViewModel.ShowAllSettings) or nameof(SettingsViewModel.KeyChoices)
            or nameof(SettingsViewModel.PresetName));
        if (isAboutTheResults && !IsRunning && Results.Count > 0)
        {
            ResultsAreStale = true;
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

        foreach (ResultRow row in waitingRows)
        {
            Results.Add(row);
        }

        FailedRowCount += waitingRows.Count(row => row.IsFailed);
        waitingRows.Clear();
        lastTableFill = tableClock.Elapsed;
    }

    /// <summary>The card, chips and table as before the first run, after Delete results; the table says what happened.</summary>
    private void ShowNoRunYet(string tableText)
    {
        Results = [];
        lastFiles = [];
        waitingRows.Clear();
        ResetCounts();
        SkippedChips = [];
        ResultsAreStale = false;
        FoundNoSongs = false;
        HasRun = false;
        FilesText = NoRunYet;
        CurrentFile = "";
        TimeText = "";
        ProgressPercent = 0;
        EmptyResultsText = tableText;
        RunNotice = "";
        RunSizeNotice = "";
        RunNoticeIsError = false;
        keptWaitingRows = [];
        movedKeyChoices.Clear();
        KeyChoiceRows.Clear();
        OnPropertyChanged(nameof(HasKeyChoices));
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
            CleanResult result = await Task.Run(() => OutputCleaner.Clean(plan, null, null, progress, stopMoving.Token));
            CurrentFile = "";
            if (result.Removed == 0)
            {
                FilesText = cardTextBefore;
                ProgressPercent = percentBefore;
            }

            ShowCleanResult(result);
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
    private void ShowCleanResult(CleanResult result)
    {
        string where = result.DeletedForGood ? "deleted" : "moved to the Recycle Bin";
        string stopped = result.WasStopped ? " (you stopped it, so some files are still in the save folder)" : "";
        if (result.Removed > 0)
        {
            ShowNoRunYet($"The results were {where}{stopped}. Press Preview or Process to make them again.");
            AddLog($"The results were {where}: {ResultWords.Files(result.Removed)}{stopped}.");
        }

        if (result.NotMoved.Count == 0)
        {
            return;
        }

        string left = result.DeletedForGood ? "could not be deleted" : "could not be moved to the Recycle Bin";
        string names = string.Join(", ", result.NotMoved.Take(MostFilesNamed).Select(file => Path.GetFileName(file.File)));
        string more = result.NotMoved.Count > MostFilesNamed ? $" and {result.NotMoved.Count - MostFilesNamed} more" : "";
        RunNotice = $"{ResultWords.Files(result.NotMoved.Count)} {left} and stay in the save folder: {names}{more}. " +
            $"{result.NotMoved[0].Reason}";
        RunNoticeIsError = true;
        result.NotMoved.ForEach(file => AddLog($"Left in the save folder: {file.File} — {file.Reason}"));
    }

    /// <summary>Files named in the notice after Delete results; the log names them all.</summary>
    private const int MostFilesNamed = 5;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task PreviewAsync() => RunBatchAsync(previewOnly: true);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ProcessAsync() => RunBatchAsync(previewOnly: false);

    /// <summary>The second pass of "Move to key": processes only the songs whose unclear key was picked.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveChosenSongs))]
    private Task MoveChosenSongsAsync()
    {
        var pickedRows = KeyChoiceRows.Where(IsPicked).ToList();
        foreach (var row in pickedRows)
        {
            // A key filled in from the file's signature is saved only now, when the buyer confirms it by pressing the button.
            Settings.SetKeyChoice(row.File, row.ChosenKey);
            movedKeyChoices.RemoveAll(moved => moved.File == row.File);
            movedKeyChoices.Add((row.File, row.ChosenKey));
        }

        return RunBatchAsync(previewOnly: false, pickedRows.Select(row => row.File).ToList());
    }

    private bool CanMoveChosenSongs() => CanRun() && KeyChoiceRows.Any(IsPicked);

    private void OnKeyChosen(string file, string key)
    {
        Settings.SetKeyChoice(file, key);
        MoveChosenSongsCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(MoveChosenSongsHint));
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel()
    {
        IsStopping = true;
        cancellation?.Cancel();
    }

    /// <param name="isWatchBatch">A run started by the watch folder: the log is kept and nothing goes to the Recycle Bin.</param>
    private async Task RunBatchAsync(bool previewOnly, IReadOnlyCollection<string>? onlyFiles = null, bool isWatchBatch = false)
    {
        askedBeforeRun = false;
        if (!previewOnly && onlyFiles == null && !isWatchBatch && !ConfirmLargeRun())
        {
            return;
        }

        string diskProblem = previewOnly ? "" : DiskSpace.ProblemFor(FolderPaths.Clean(Settings.OutputFolder));
        if (diskProblem.Length > 0)
        {
            Dialogs.ShowProblem(diskProblem);
            return;
        }

        // Process makes the save folder now, so a place that cannot be written to stops it here with one sentence.
        string makeProblem = previewOnly || isWatchBatch ? "" : SaveFolderMaker.TryCreate(FolderPaths.Clean(Settings.OutputFolder));
        if (makeProblem.Length > 0)
        {
            Dialogs.ShowProblem(makeProblem);
            return;
        }

        if (onlyFiles == null)
        {
            // A new full run starts the Keys tab over; only the second pass keeps the moved songs on it.
            movedKeyChoices.Clear();
        }

        WizardSettings runSettings = Settings.ToSettings();
        if (isWatchBatch)
        {
            WatchBatch.Apply(runSettings);
        }

        SaveLastSettings();
        // The second pass only runs some songs; the other songs still waiting for a key keep their rows (PrepareForRun clears them).
        keptWaitingRows = onlyFiles == null ? [] : KeyChoiceRows.Where(row => !row.IsMoved).ToList();
        PrepareForRun(previewOnly, keepLog: isWatchBatch);

        using var runCancellation = new CancellationTokenSource();
        cancellation = runCancellation;
        CancellationToken token = runCancellation.Token;
        // Progress<T> is created here on the window's thread, so updates arrive on the window's thread.
        var progress = new RowBuildingProgress(ShowProgress);
        var processor = new BatchProcessor();
        RunSizeGuard? sizeGuard = NewSizeGuard(previewOnly, isWatchBatch, runCancellation);
        using IDisposable? sizeGuardScope = sizeGuard?.Use();
        using IDisposable recycleQuestionScope = NewRecycleBinQuestion().Use();
        try
        {
            // Task.Run keeps the window responsive even if the work starts with a long, non-waiting step.
            BatchResult result = await Task.Run(() => processor.RunAsync(runSettings, previewOnly, progress, token, onlyFiles, watchSession), token);
            if (isWatchBatch)
            {
                result.Files.Where(file => file.ReplacedFiles).ToList().ForEach(file => AddLog(WatchBatch.ReplacedLine(file.RelativePath)));
            }

            if (onlyFiles != null)
            {
                MergeWithLastRun(result);
            }

            lastFiles = result.Files;
            ShowResult(result);
            ShowRunSizeNotices(result, previewOnly, sizeGuard);
        }
        catch (OperationCanceledException)
        {
            AddLog("Stopped.");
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
        }
        finally
        {
            cancellation = null;
            IsRunning = false;
            IsStopping = false;
            ReleaseRunMemory();
        }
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

    private void PrepareForRun(bool previewOnly, bool keepLog = false)
    {
        Results = [];
        RunNotice = "";
        RunSizeNotice = "";
        RunNoticeIsError = false;
        if (!keepLog)
        {
            LogLines.Clear();
        }

        ProgressPercent = 0;
        FilesText = ResultWords.SongProgress(0, 0);
        CurrentFile = "";
        ResetCounts();
        SkippedChips = [];
        waitingRows.Clear();
        lastTableFill = tableClock.Elapsed;
        ResultsAreStale = false;
        FoundNoSongs = false;
        EmptyResultsText = FirstRunText;
        TimeText = TimeEstimator.EstimatingText;
        IsStopping = false;
        IsRunning = true;
        HasRun = true;
        DoneLabel = previewOnly ? ReadyWord : DoneWord;
        KeyChoiceRows.Clear();
        OnPropertyChanged(nameof(HasKeyChoices));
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
        ShowFinishedSongs(finishedRows);
        CurrentFile = progress.CurrentFile;
        SuccessfulCount = progress.Successful;
        FailedCount = progress.Failed;
        SkippedCount = progress.Skipped;
        ProgressPercent = progress.Fraction * PercentScale;
        TimeText = $"Elapsed {FormatDuration(progress.Elapsed)} · {progress.TimeLeftText}";
        if (progress.IsStopping)
        {
            IsStopping = true;
        }

        if (progress.LogLine is not null)
        {
            AddLog(progress.LogLine);
        }
    }

    /// <summary>The songs of the last run, so "Move chosen songs" can update their rows instead of replacing the table.</summary>
    private List<FileReport> lastFiles = [];

    /// <summary>A run of only some songs (the second pass of "Move to key") replaces just those songs' rows.</summary>
    private void MergeWithLastRun(BatchResult result)
    {
        // The run's own "songs could not be made" sentence counts only its songs; it is made again from the merged songs below.
        string runFailedNotice = result.FailedNotice();
        var rerun = result.Files.Select(file => file.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        result.Files = lastFiles.Where(file => !rerun.Contains(file.RelativePath))
            .Concat(result.Files)
            .OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        result.Successful = result.Files.Count(file => file.Status == FileStatus.Success);
        result.Failed = result.Files.Count(file => file.Status == FileStatus.Failed);
        result.Skipped = result.Files.Count(file => file.Status == FileStatus.Skipped);
        result.Cancelled = result.Files.Count(file => file.Status == FileStatus.Cancelled);
        if (runFailedNotice.Length > 0)
        {
            result.Notices.Remove(runFailedNotice);
        }

        string mergedFailedNotice = result.FailedNotice();
        if (mergedFailedNotice.Length > 0)
        {
            result.Notices.Insert(0, mergedFailedNotice);
        }
    }

    private void ShowResult(BatchResult result)
    {
        // Songs that could not be made come first, so they are never below the fold.
        var failedFirst = result.Files.OrderBy(file => file.Status == FileStatus.Failed ? 0 : 1);
        Results = new ObservableCollection<ResultRow>(failedFirst.SelectMany(ResultRow.FromFileReport));
        // Counted from the table, so it also fits after "Move chosen songs" updated some rows.
        int finished = result.Files.Count(file => file.Status != FileStatus.Cancelled);
        FilesText = result.Files.Count == 0 ? NoSongsFoundText : ResultWords.PartsFromSongs(PartsMade(result), finished, result.Files.Count);
        FoundNoSongs = result.Files.Count == 0;
        RunNotice = string.Join(Environment.NewLine, NoticesOf(result));
        RunNoticeIsError = result.Failed > 0;
        // With no songs the notice says why, and the empty table repeats it.
        EmptyResultsText = FoundNoSongs ? RunNotice : FirstRunText;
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
        TimeText = $"Total time {FormatDuration(result.Elapsed)}";
        ProgressPercent = result.WasCancelled ? ProgressPercent : PercentScale;
        ShowKeyChoices(result);
        AddSummaryToLog(result);
    }

    private const string NoSongsFoundText = "No songs found";

    /// <summary>Parts that were made (or, after a Preview, would be made); skipped and failed parts are not counted.</summary>
    private static int PartsMade(BatchResult result) =>
        result.Files.Sum(file => file.Parts.Count(part => part.Status is FileStatus.Success or FileStatus.Pending));

    /// <summary>The run's notices; a Preview of some songs starts with the sentence that says nothing was written.</summary>
    private IEnumerable<string> NoticesOf(BatchResult result) =>
        DoneLabel == ReadyWord && result.Files.Count > 0 ? result.Notices.Prepend(PlanNotice) : result.Notices;

    private void ShowKeyChoices(BatchResult result)
    {
        KeyChoiceRows.Clear();
        foreach (FileReport file in result.SongsNeedingKeyChoice)
        {
            KeyChoiceRows.Add(WaitingKeyRow(file));
        }

        var knownFiles = result.Files.Select(file => file.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var kept in keptWaitingRows.Where(row => !knownFiles.Contains(row.File)))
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
        var choice = Settings.KeyChoices.FirstOrDefault(candidate => candidate.File == file.RelativePath);
        if (choice == null)
        {
            return "";
        }

        if (!choice.IsCurrentFor(file.SourcePath))
        {
            Settings.SetKeyChoice(file.RelativePath, "");
            return "";
        }

        return candidates.Contains(choice.Key) ? choice.Key : "";
    }

    private void AddSummaryToLog(BatchResult result)
    {
        // One summary line, in the words of the screen's chips.
        string ending = result.WasCancelled ? "Stopped early" : "Summary";
        AddLog($"{ending}: {DoneLabel.ToLowerInvariant()} {result.Successful}, failed {result.Failed}, skipped {result.Skipped}, " +
            $"stopped {result.Cancelled}, in {FormatDuration(result.Elapsed)}.");
        result.Notices.ForEach(AddLog);
        if (result.ReportFolder.Length > 0)
        {
            AddLog(ReportSavedPrefix + result.ReportFolder);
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

    /// <summary>The same wording as the command line tool and the time estimate.</summary>
    private static string FormatDuration(TimeSpan duration) => TimeEstimator.FormatDuration(duration);
}

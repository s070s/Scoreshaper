using System.Collections.ObjectModel;
using System.ComponentModel;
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
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(ShowGettingStarted))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(CancelCommand), nameof(CleanOutputFolderCommand),
        nameof(MoveChosenSongsCommand), nameof(ToggleWatchCommand))]
    private bool isRunning;

    [ObservableProperty]
    private bool isStopping;

    /// <summary>False until the first Preview or Process, so the progress bar and counts stay hidden at the start.</summary>
    [ObservableProperty]
    private bool hasRun;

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

    [ObservableProperty]
    private int skippedCount;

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
    private bool showOnlyFailed;

    /// <summary>Messages from the last run that need attention (shown above the table); "" when there are none.</summary>
    [ObservableProperty]
    private string runNotice = "";

    /// <summary>True when songs failed in the last run, so its notice is red.</summary>
    [ObservableProperty]
    private bool runNoticeIsError;

    /// <summary>Replaced as a whole after a run: adding thousands of rows one by one froze the window for seconds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowGettingStarted))]
    private ObservableCollection<ResultRow> results = [];

    /// <summary>"Ready" after a Preview (nothing was written), "Done" after Process.</summary>
    [ObservableProperty]
    private string doneLabel = DoneWord;

    /// <summary>Start of the log line that names the report folder; a double-click on it opens the folder.</summary>
    public const string ReportSavedPrefix = "Report saved in ";

    private const string DoneWord = "Done";
    private const string ReadyWord = "Ready";

    /// <summary>The short how-to in the empty results table, before the first run.</summary>
    public bool ShowGettingStarted => Results.Count == 0 && !IsRunning;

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

    partial void OnResultsChanged(ObservableCollection<ResultRow> value) => ApplyResultFilter();

    /// <summary>The table shows the default view of Results, so filtering that view hides rows without removing them.</summary>
    private void ApplyResultFilter()
    {
        ICollectionView view = CollectionViewSource.GetDefaultView(Results);
        view.Filter = ShowOnlyFailed ? IsFailedRow : null;
    }

    private static bool IsFailedRow(object row) => row is ResultRow result && result.IsFailed;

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
        var progress = new Progress<BatchProgress>(ShowProgress);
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
        RunNotice = WithWatchingNotice("");
        RunSizeNotice = "";
        RunNoticeIsError = false;
        if (!keepLog)
        {
            LogLines.Clear();
        }

        ProgressPercent = 0;
        FilesText = "0 / 0";
        CurrentFile = "";
        SuccessfulCount = 0;
        FailedCount = 0;
        SkippedCount = 0;
        CheckCount = 0;
        UnchangedCount = 0;
        SheetsMissingCount = 0;
        StoppedCount = 0;
        TimeText = TimeEstimator.EstimatingText;
        IsStopping = false;
        IsRunning = true;
        HasRun = true;
        DoneLabel = previewOnly ? ReadyWord : DoneWord;
        KeyChoiceRows.Clear();
        OnPropertyChanged(nameof(HasKeyChoices));
        AddLog(previewOnly ? "Preview started (nothing is written)." : "Processing started.");
    }

    private void ShowProgress(BatchProgress progress)
    {
        FilesText = $"{progress.FilesDone} / {progress.FilesTotal}";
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
        FilesText = $"{finished} / {result.Files.Count}";
        RunNotice = WithWatchingNotice(string.Join(Environment.NewLine, result.Notices));
        RunNoticeIsError = result.Failed > 0;
        SuccessfulCount = result.Successful;
        FailedCount = result.Failed;
        SkippedCount = result.Skipped;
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
        string ending = result.WasCancelled ? "Stopped early" : "Finished";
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

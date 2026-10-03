using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Preview, Process and Cancel, with progress, counts, log and the result table.</summary>
public sealed partial class MainViewModel
{
    private const double PercentScale = 100;

    private CancellationTokenSource? cancellation;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(CancelCommand), nameof(CleanOutputFolderCommand))]
    private bool isRunning;

    [ObservableProperty]
    private bool isStopping;

    [ObservableProperty]
    private double progressPercent;

    [ObservableProperty]
    private string filesText = "0 / 0";

    [ObservableProperty]
    private string currentFile = "";

    [ObservableProperty]
    private int successfulCount;

    [ObservableProperty]
    private int failedCount;

    [ObservableProperty]
    private int skippedCount;

    [ObservableProperty]
    private string timeText = "";

    [ObservableProperty]
    private bool showOnlyFailed;

    public bool IsIdle => !IsRunning;

    public ObservableCollection<string> LogLines { get; } = [];

    public ObservableCollection<ResultRow> Results { get; } = [];

    private bool CanRun() => !IsRunning && !HasProblems;

    /// <summary>The table shows the default view of Results, so filtering that view hides rows without removing them.</summary>
    partial void OnShowOnlyFailedChanged(bool value)
    {
        ICollectionView view = CollectionViewSource.GetDefaultView(Results);
        view.Filter = value ? IsFailedRow : null;
    }

    private static bool IsFailedRow(object row) => row is ResultRow result && result.Status == nameof(FileStatus.Failed);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task PreviewAsync() => RunBatchAsync(previewOnly: true);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ProcessAsync() => RunBatchAsync(previewOnly: false);

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel()
    {
        IsStopping = true;
        cancellation?.Cancel();
    }

    private async Task RunBatchAsync(bool previewOnly)
    {
        WizardSettings runSettings = Settings.ToSettings();
        SaveLastSettings();
        PrepareForRun(previewOnly);

        using var runCancellation = new CancellationTokenSource();
        cancellation = runCancellation;
        CancellationToken token = runCancellation.Token;
        // Progress<T> is created here on the window's thread, so updates arrive on the window's thread.
        var progress = new Progress<BatchProgress>(ShowProgress);
        var processor = new BatchProcessor();
        try
        {
            // Task.Run keeps the window responsive even if the work starts with a long, non-waiting step.
            BatchResult result = await Task.Run(() => processor.RunAsync(runSettings, previewOnly, progress, token), token);
            ShowResult(result);
        }
        catch (OperationCanceledException)
        {
            AddLog("Stopped.");
        }
        catch (Exception exception)
        {
            // Last safety net: a failed run must be reported in the log, never close the window.
            AddLog($"The run stopped because of a problem: {exception.Message}");
        }
        finally
        {
            cancellation = null;
            IsRunning = false;
            IsStopping = false;
        }
    }

    private void PrepareForRun(bool previewOnly)
    {
        Results.Clear();
        LogLines.Clear();
        ProgressPercent = 0;
        FilesText = "0 / 0";
        CurrentFile = "";
        SuccessfulCount = 0;
        FailedCount = 0;
        SkippedCount = 0;
        TimeText = "Estimating…";
        IsStopping = false;
        IsRunning = true;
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

    private void ShowResult(BatchResult result)
    {
        foreach (FileReport file in result.Files)
        {
            foreach (ResultRow row in ResultRow.FromFileReport(file))
            {
                Results.Add(row);
            }
        }

        SuccessfulCount = result.Successful;
        FailedCount = result.Failed;
        SkippedCount = result.Skipped;
        CurrentFile = "";
        TimeText = $"Total time {FormatDuration(result.Elapsed)}";
        ProgressPercent = result.WasCancelled ? ProgressPercent : PercentScale;
        AddSummaryToLog(result);
    }

    private void AddSummaryToLog(BatchResult result)
    {
        string ending = result.WasCancelled ? "Stopped early" : "Finished";
        AddLog($"{ending}: {result.Successful} successful, {result.Failed} failed, {result.Skipped} skipped, " +
            $"{result.Cancelled} not started, in {FormatDuration(result.Elapsed)}.");
        if (result.ReportFolder.Length > 0)
        {
            AddLog($"Report saved in {result.ReportFolder}");
        }
    }

    private void AddLog(string line)
    {
        LogLines.Add(line);
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalHours >= 1)
        {
            return $"{(int)duration.TotalHours} h {duration.Minutes} min";
        }

        if (duration.TotalMinutes >= 1)
        {
            return $"{duration.Minutes} min {duration.Seconds} s";
        }

        return $"{duration.Seconds} s";
    }
}

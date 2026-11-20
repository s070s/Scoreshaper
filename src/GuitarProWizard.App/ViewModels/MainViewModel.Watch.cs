using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Watch folder: new or changed songs in the songs folder are processed as soon as they are complete, with the
/// settings of the moment watching started. Settings stay locked while watching; it is always off when the app starts.
/// </summary>
public sealed partial class MainViewModel : IDisposable
{
    private const string WatchFolderText = "Watch folder";
    private const string StopWatchingText = "Stop watching";
    private const string WatchingNotice = "Watching the songs folder: new or changed songs are processed as soon as they are complete. " +
        "Settings are locked until you stop watching. Watching works only while this window is open.";
    private const string WaitingForSongsText = "Waiting for new songs ...";

    private FolderWatcher? folderWatcher;
    private WatchSession? watchSession;
    private string watchedFolderName = "";
    private readonly HashSet<string> waitingSongs = new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(WatchButtonText), nameof(CardTitle), nameof(EmptyTableText))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(CleanOutputFolderCommand),
        nameof(MoveChosenSongsCommand), nameof(ToggleWatchCommand))]
    private bool isWatching;

    public string WatchButtonText => IsWatching ? StopWatchingText : WatchFolderText;

    /// <summary>The big line of the progress card: the folder while watching, else the file count of the run.</summary>
    public string CardTitle => IsWatching ? $"Watching {watchedFolderName}" : FilesText;

    /// <summary>What the empty results table says: the how-to before a run, or that watching waits for songs.</summary>
    public string EmptyTableText => IsWatching ? WaitingForSongsText : GettingStartedText;

    private const string GettingStartedText = "Nothing here yet.\n\nOn the Start tab: choose your songs folder, pick what to do and choose where to save.\n" +
        "Then press Preview to see the plan, or Process to make the files.";

    private bool CanToggleWatch() => IsWatching || (!IsRunning && !HasProblems);

    [RelayCommand(CanExecute = nameof(CanToggleWatch))]
    private void ToggleWatch()
    {
        if (IsWatching)
        {
            StopWatching();
            return;
        }

        StartWatching();
    }

    private void StartWatching()
    {
        string diskProblem = DiskSpace.ProblemFor(FolderPaths.Clean(Settings.OutputFolder));
        if (diskProblem.Length > 0)
        {
            Dialogs.ShowProblem(diskProblem);
            return;
        }

        var settings = Settings.ToSettings();
        try
        {
            folderWatcher = new FolderWatcher(settings.Input, settings.Output.OutputFolder, OnSongsReady);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Dialogs.ShowProblem($"The songs folder cannot be watched: {error.Message}");
            return;
        }

        watchSession = new WatchSession();
        // The files of the run before watching count as the songs' own, so a song changed later replaces them.
        watchSession.Seed(lastFiles);
        watchedFolderName = Path.GetFileName(settings.Input.InputFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (watchedFolderName.Length == 0)
        {
            watchedFolderName = settings.Input.InputFolder;
        }

        ShowEmptySession();
        IsWatching = true;
        AddLog(WatchingNotice);
    }

    /// <summary>Watching starts with an empty table and counts at 0: they count this session only, not the earlier runs.</summary>
    private void ShowEmptySession()
    {
        lastFiles = [];
        movedKeyChoices.Clear();
        KeyChoiceRows.Clear();
        OnPropertyChanged(nameof(HasKeyChoices));
        Results = [];
        FilesText = "0 / 0";
        CurrentFile = "";
        ProgressPercent = 0;
        TimeText = "";
        SuccessfulCount = 0;
        FailedCount = 0;
        SkippedCount = 0;
        CheckCount = 0;
        UnchangedCount = 0;
        SheetsMissingCount = 0;
        StoppedCount = 0;
        DoneLabel = DoneWord;
        HasRun = true;
        RunNoticeIsError = false;
        RunNotice = WatchingNotice;
    }

    /// <summary>The notice of a run while watching starts with the sentence that says watching is on.</summary>
    private string WithWatchingNotice(string notice) =>
        !IsWatching ? notice : notice.Length == 0 ? WatchingNotice : WatchingNotice + Environment.NewLine + notice;

    private void StopWatching()
    {
        folderWatcher?.Dispose();
        folderWatcher = null;
        waitingSongs.Clear();
        watchSession = null;
        IsWatching = false;
        RunNotice = RunNotice.Replace(WatchingNotice, "").Trim();
        cancellation?.Cancel();
        AddLog("Stopped watching the songs folder.");
    }

    /// <summary>Called by the watcher on a background thread; the songs are handed to the window's thread.</summary>
    private void OnSongsReady(IReadOnlyList<string> songs) =>
        Application.Current.Dispatcher.BeginInvoke(() => _ = ProcessWaitingSongsAsync(songs));

    /// <summary>One run at a time: songs that become ready during a run wait for the next one.</summary>
    private async Task ProcessWaitingSongsAsync(IReadOnlyList<string> songs)
    {
        if (!IsWatching)
        {
            return;
        }

        waitingSongs.UnionWith(songs);
        if (IsRunning)
        {
            return;
        }

        while (IsWatching && waitingSongs.Count > 0)
        {
            var batch = waitingSongs.ToList();
            waitingSongs.Clear();
            AddLog(batch.Count == 1 ? $"New or changed song: {batch[0]}" : $"{batch.Count} new or changed songs.");
            await RunBatchAsync(previewOnly: false, batch, isWatchBatch: true);
        }
    }

    /// <summary>Stops watching and the sound when the window closes.</summary>
    public void Dispose()
    {
        StopPlaying("");
        previewBuild?.Cancel();
        previewBuild?.Dispose();
        previewBuild = null;
        player.Dispose();
        folderWatcher?.Dispose();
        folderWatcher = null;
    }
}

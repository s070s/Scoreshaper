using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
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

    private FolderWatcher? folderWatcher;
    private WatchSession? watchSession;
    private string watchedFolderName = "";
    private readonly HashSet<string> waitingSongs = new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(ShowsGetStartedInTable), nameof(WatchButtonText), nameof(WatchingTitle), nameof(CardTitle), nameof(EmptyTableText))]
    [NotifyPropertyChangedFor(nameof(PreviewButtonHint), nameof(ProcessButtonHint), nameof(WatchButtonHint), nameof(DeleteResultsHint), nameof(ResetToPresetHint))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(CleanOutputFolderCommand),
        nameof(MoveChosenSongsCommand), nameof(ToggleWatchCommand), nameof(RunAgainAndReplaceCommand), nameof(ResetToPresetCommand))]
    private bool isWatching;

    partial void OnIsWatchingChanged(bool value)
    {
        ShowExpectedTime();
        RefreshResultsFolderButtons();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchingDetailText))]
    private bool isSongsFolderMissing;

    public string WatchingDetailText => IsSongsFolderMissing ? SongsFolderMissingText : WatchingDetail;

    private const string SongsFolderMissingText = "The songs folder is not reachable. Watching goes on when it is back.";

    public string WatchButtonText => IsWatching ? StopWatchingText : WatchFolderText;

    /// <summary>The bold sentence of the green strip that shows while watching: what is watched.</summary>
    public string WatchingTitle => $"Watching {watchedFolderName}.";

    /// <summary>The short sentence after it.</summary>
    public const string WatchingDetail = "New or changed songs are processed as soon as they are complete. " +
        "Settings stay locked until you stop; keep this window open.";

    /// <summary>The big line of the progress card: the folder while watching, else the file count of the run.</summary>
    public string CardTitle => RunInfoTexts.CardTitle(IsWatching, watchedFolderName, IsRunning && !IsMovingResults, RunningTitle, FilesText);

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
            folderWatcher = new FolderWatcher(settings.Input, settings.Output.OutputFolder, OnSongsReady, OnSongsFolderReachable);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Dialogs.ShowProblem(ErrorText.Describe(error, "The songs folder cannot be watched"));
            return;
        }

        watchSession = new WatchSession();
        // The files saved before watching count as the songs' own, so a song changed later replaces them.
        watchSession.Seed(savedFiles, FolderPaths.Clean(settings.Input.InputFolder), FolderPaths.Clean(settings.Output.OutputFolder));
        watchedFolderName = Path.GetFileName(settings.Input.InputFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (watchedFolderName.Length == 0)
        {
            watchedFolderName = settings.Input.InputFolder;
        }

        ShowEmptySession();
        IsSongsFolderMissing = false;
        IsWatching = true;
        AddLog(WatchingNotice);
    }

    /// <summary>Watching starts with an empty table and counts at 0: they count this session only, not the earlier runs.</summary>
    private void ShowEmptySession()
    {
        lastFiles = [];
        movedKeyChoices.Clear();
        Results = [];
        ShowAllRows();
        EmptyPage(ResultWords.SongProgress(0, 0), FirstRunText);
        DoneLabel = DoneWord;
        HasRun = true;
        LastReportFolder = "";
    }

    private void StopWatching()
    {
        folderWatcher?.Dispose();
        folderWatcher = null;
        waitingSongs.Clear();
        EndWatchSession();
        IsWatching = false;
        bool wasSongProcessed = lastFiles.Count > 0 || IsRunning;
        FilesText = RunInfoTexts.CardTextAfterWatching(FilesText, wasSongProcessed);
        HasRun = wasSongProcessed;
        cancellation?.Cancel();
        AddLog("Stopped watching the songs folder.");
    }

    /// <summary>The report of the session is written now: it waits up to half a minute while songs come in.</summary>
    private void EndWatchSession()
    {
        try
        {
            watchSession?.End();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            AddLog(ErrorText.Describe(error, "The report could not be saved"));
        }

        watchSession = null;
    }

    /// <summary>Called by the watcher on a background thread; the songs are handed to the window's thread.</summary>
    private void OnSongsReady(IReadOnlyList<string> songs) =>
        Application.Current.Dispatcher.BeginInvoke(() => _ = ProcessWaitingSongsAsync(songs));

    /// <summary>Called by the watcher on a background thread when the songs folder goes away or comes back.</summary>
    private void OnSongsFolderReachable(bool isReachable) =>
        Application.Current.Dispatcher.BeginInvoke(() => ShowSongsFolderReachable(isReachable));

    private void ShowSongsFolderReachable(bool isReachable)
    {
        if (!IsWatching)
        {
            return;
        }

        IsSongsFolderMissing = !isReachable;
        if (!isReachable)
        {
            AddLog(SongsFolderMissingText);
        }
    }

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
            // A song renamed or moved while it waited is gone; under its new name it is reported again.
            var batch = FolderPaths.FilesStillThere(FolderPaths.Clean(Settings.InputFolder), waitingSongs);
            waitingSongs.Clear();
            if (batch.Count == 0)
            {
                return;
            }

            AddLog(batch.Count == 1 ? $"New or changed song: {batch[0]}" : $"{batch.Count} new or changed songs.");
            await RunBatchAsync(previewOnly: false, batch, isWatchBatch: true);
        }
    }

    /// <summary>Stops watching and the sound and lets go of the Editor's song when the window closes.</summary>
    public void Dispose()
    {
        StopPlaying("");
        previewBuild?.Cancel();
        previewBuild?.Dispose();
        previewBuild = null;
        songCounting?.Cancel();
        player.Dispose();
        folderWatcher?.Dispose();
        folderWatcher = null;
        EndWatchSession();
        folders.Stop();
        Editor.Dispose();
    }
}

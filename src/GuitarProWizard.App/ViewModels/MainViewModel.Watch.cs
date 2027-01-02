using System.IO;
using System.Windows;
using System.Windows.Threading;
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
    private readonly WaitingSongs waitingSongs = new();

    /// <summary>The songs saved before watching are being taken into the session; the first batch waits for it.</summary>
    private Task seeding = Task.CompletedTask;

    /// <summary>How often the waiting songs are tried again while the save drive is too full: the watcher only speaks of new songs.</summary>
    private static readonly TimeSpan RoomRetry = TimeSpan.FromSeconds(10);

    private DispatcherTimer? roomTimer;
    private NoticeItem? noRoomNotice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(ShowsGetStartedInTable), nameof(WatchButtonText), nameof(WatchingTitle), nameof(CardTitle), nameof(EmptyTableText), nameof(StopRunHint))]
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

    private bool CanToggleWatch() => IsWatching || ProductInfo.IsDemo || (!IsRunning && !HasProblems);

    [RelayCommand(CanExecute = nameof(CanToggleWatch))]
    private void ToggleWatch()
    {
        if (IsWatching)
        {
            StopWatching();
            return;
        }

        if (ProductInfo.IsDemo)
        {
            OfferFullVersion(FullVersionFeature.WatchFolder);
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

        string writeProblem = SaveFolderMaker.TryCreate(FolderPaths.Clean(Settings.OutputFolder));
        if (writeProblem.Length > 0)
        {
            Dialogs.ShowProblem(writeProblem);
            return;
        }

        var settings = Settings.ToSettings();
        try
        {
            folderWatcher = new FolderWatcher(settings.Input, settings.Output.OutputFolder, OnSongsReady, OnSongsFolderReachable);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Dialogs.ShowProblem(ErrorText.Describe(error, "The songs folder cannot be watched", ErrorText.TryAgainOrChooseFolder));
            return;
        }

        var session = new WatchSession();
        watchSession = session;
        // The files saved before watching count as the songs' own, so a song changed later replaces them. The disk is asked about
        // each of them, so that is done off the window's thread, with a copy of the list.
        List<FileReport> earlierFiles = [.. savedFiles];
        string songsFolder = FolderPaths.Clean(settings.Input.InputFolder);
        string saveFolder = FolderPaths.Clean(settings.Output.OutputFolder);
        seeding = Task.Run(() => session.Seed(earlierFiles, songsFolder, saveFolder));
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
        StopWaitingForRoom();
        EndWatchSession();
        memoryCleanUp.AfterWatching();
        CleanUpMemoryWhenQuiet();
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
            AddLog(ErrorText.Describe(error, "The report could not be saved", ErrorText.TryAgainOrChooseFolder));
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

        waitingSongs.Add(songs);
        if (IsRunning)
        {
            return;
        }

        WatchSession? session = watchSession;
        await seeding;
        // Watching may have been stopped and started again meanwhile: the songs then keep waiting for that session's call.
        if (watchSession != session)
        {
            return;
        }

        long? freeWhenTooFull = await waitingSongs.RunGroupsAsync(
            () => IsWatching && !IsRunning,
            () => WaitingSongs.FreeBytes(FolderPaths.Clean(Settings.OutputFolder)),
            async waited =>
            {
                StopWaitingForRoom();
                // A song renamed or moved while it waited is gone; under its new name it is reported again.
                var batch = FolderPaths.FilesStillThere(FolderPaths.Clean(Settings.InputFolder), waited);
                if (batch.Count == 0)
                {
                    return;
                }

                AddLog(batch.Count == 1 ? $"New or changed song: {batch[0]}" : $"{batch.Count} new or changed songs.");
                await RunBatchAsync(previewOnly: false, batch, isWatchBatch: true);
                FollowUpWatchGroup(session, batch);
            });
        if (freeWhenTooFull is long freeBytes)
        {
            WaitForRoom(freeBytes);
        }
    }

    /// <summary>
    /// After a group: songs that could not be read are tried again by the watcher, and songs left out because of a changed
    /// song wait for the next group.
    /// </summary>
    private void FollowUpWatchGroup(WatchSession? session, IReadOnlyCollection<string> batch)
    {
        // Watching may have been stopped during the run.
        if (session is null || watchSession != session)
        {
            return;
        }

        var made = lastFiles.Where(file => batch.Contains(file.RelativePath)).ToList();
        folderWatcher?.TryAgain(made.Where(file => file.CouldNotBeReadNow).Select(file => file.SourcePath));
        waitingSongs.Add(session.SongsLeftOutFor(made));
    }

    /// <summary>One notice for all waiting songs, with a second try after a while; its number follows the songs that arrive.</summary>
    private void WaitForRoom(long freeBytes)
    {
        var notice = new NoticeItem(WaitingSongs.NoRoomText(freeBytes, waitingSongs.Count), NoticeKind.Warning);
        if (noRoomNotice != notice || !RunNotices.Contains(notice))
        {
            RemoveNoRoomNotice();
            noRoomNotice = notice;
            RunNotices.Add(notice);
        }

        roomTimer ??= new DispatcherTimer(RoomRetry, DispatcherPriority.Background, (_, _) => _ = ProcessWaitingSongsAsync([]),
            Application.Current.Dispatcher);
        roomTimer.Start();
    }

    private void StopWaitingForRoom()
    {
        roomTimer?.Stop();
        RemoveNoRoomNotice();
    }

    private void RemoveNoRoomNotice()
    {
        if (noRoomNotice != null)
        {
            RunNotices.Remove(noRoomNotice);
            noRoomNotice = null;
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
        roomTimer?.Stop();
        cleanUpTimer?.Stop();
        EndWatchSession();
        folders.Stop();
        Editor.Dispose();
    }
}

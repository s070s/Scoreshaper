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

    private FolderWatcher? folderWatcher;
    private readonly HashSet<string> waitingSongs = new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(WatchButtonText))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(CleanOutputFolderCommand),
        nameof(MoveChosenSongsCommand), nameof(ToggleWatchCommand))]
    private bool isWatching;

    public string WatchButtonText => IsWatching ? StopWatchingText : WatchFolderText;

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

        IsWatching = true;
        HasRun = true;
        AddLog("Watching the songs folder: new or changed songs are processed as soon as they are complete. Settings are locked until you stop watching.");
    }

    private void StopWatching()
    {
        folderWatcher?.Dispose();
        folderWatcher = null;
        waitingSongs.Clear();
        IsWatching = false;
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

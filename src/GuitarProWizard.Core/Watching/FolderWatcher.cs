using System.ComponentModel;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Watching;

/// <summary>
/// Watches the songs folder and reports new or changed song files once they are complete (see WatchedFiles), as paths
/// inside the songs folder, ready for a run of only those files. Files in the save folder and temporary download or
/// copy files are never reported, so the program never processes its own results. A songs folder that goes away (a
/// drive pulled out, a folder renamed) is watched again when it is back.
/// </summary>
public sealed class FolderWatcher : IDisposable
{
    private static readonly TimeSpan QuietTime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TryAgainInterval = TimeSpan.FromSeconds(30);
    private const int EventBufferBytes = 64 * 1024;
    private static readonly string[] TemporaryEndings = [".partial", ".crdownload", ".tmp", ".part", ".download"];

    private readonly string inputFolder;
    private readonly string outputFolder;
    /// <summary>The save folder written the way the paths of the songs folder are, so the check of each file only compares texts.</summary>
    private readonly string saveFolderAsSeen;
    private readonly HashSet<string> fileTypes;
    private readonly bool includeSubfolders;
    private readonly Action<IReadOnlyList<string>> onReady;
    private readonly Action<bool>? onReachable;
    private readonly Func<string, FileSystemWatcher> makeWatcher;
    private readonly Func<TimeSpan> clock;
    private readonly Func<string, IEnumerable<string>> listFolder;
    private readonly WatchedFiles watched = new(QuietTime);
    private readonly Lock watchLock = new();
    /// <summary>Held for one look: the next one never starts while a slow drive still holds up the last.</summary>
    private readonly Lock lookLock = new();
    private readonly Timer timer;
    private readonly Action<string> readWhole;
    private readonly TimeSpan tryAgainAfter;
    /// <summary>Songs that could not be read at their run; one background task goes through them.</summary>
    private readonly HashSet<string> unread = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource disposing = new();
    private readonly CancellationToken disposed;
    private bool isTryingAgain;
    /// <summary>Null while the songs folder cannot be watched.</summary>
    private FileSystemWatcher? watcher;
    private volatile bool rescanNeeded;
    private volatile bool watcherStopped;
    private volatile bool isDisposed;
    private bool isReachable = true;
    private bool isListFilled;
    private TimeSpan nextTry = TimeSpan.Zero;

    /// <param name="onReady">Called (on a background thread) with the songs that are complete.</param>
    /// <param name="onReachable">Called (on a background thread) when the songs folder can no longer be watched, and when it is again.</param>
    /// <param name="makeWatcher">Makes Windows' watcher of a folder; a test hands in one whose error it can raise.</param>
    /// <param name="clock">The time since some start, one that never jumps; a test hands in its own.</param>
    /// <param name="listFolder">The song files of a folder; null = found the way a run finds them.</param>
    /// <param name="readWhole">Reads a file to its end; it throws when that cannot be done.</param>
    /// <param name="tryAgainAfter">The wait before each pass over the songs that could not be read.</param>
    public FolderWatcher(InputSettings input, string outputFolder, Action<IReadOnlyList<string>> onReady,
        Action<bool>? onReachable = null, Func<string, FileSystemWatcher>? makeWatcher = null, Func<TimeSpan>? clock = null,
        Func<string, IEnumerable<string>>? listFolder = null, Action<string>? readWhole = null, TimeSpan? tryAgainAfter = null)
    {
        this.readWhole = readWhole ?? ReadToTheEnd;
        this.tryAgainAfter = tryAgainAfter ?? TryAgainInterval;
        disposed = disposing.Token;
        inputFolder = Path.GetFullPath(input.InputFolder);
        this.outputFolder = outputFolder.Length > 0 ? Path.GetFullPath(outputFolder) : "";
        saveFolderAsSeen = AsSeenFrom(inputFolder, this.outputFolder);
        fileTypes = new HashSet<string>(input.FileTypes, StringComparer.OrdinalIgnoreCase);
        includeSubfolders = input.IncludeSubfolders;
        this.onReady = onReady;
        this.onReachable = onReachable;
        this.makeWatcher = makeWatcher ?? (folder => new FileSystemWatcher(folder));
        this.clock = clock ?? (() => TimeSpan.FromMilliseconds(Environment.TickCount64));
        this.listFolder = listFolder ?? ListSongs;
        watcher = StartWatcher();
        timer = new Timer(_ => LookUnlessBusy(), null, LookInterval, LookInterval);
    }

    private FileSystemWatcher StartWatcher()
    {
        var started = makeWatcher(inputFolder);
        started.IncludeSubdirectories = includeSubfolders;
        started.InternalBufferSize = EventBufferBytes;
        started.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size;
        started.Created += (_, change) => Notice(change.FullPath);
        started.Changed += (_, change) => NoticeChange(change.FullPath);
        started.Renamed += (_, change) => Renamed(change.OldFullPath, change.FullPath);
        started.Deleted += (_, change) => Forget(change.FullPath);
        started.Error += (_, problem) => NoteError(problem.GetException());
        started.EnableRaisingEvents = true;
        return started;
    }

    private void NoteError(Exception error)
    {
        // Too many changes at once overflow Windows' list of changes; the folder is then looked through again.
        if (error is InternalBufferOverflowException)
        {
            rescanNeeded = true;
            return;
        }

        // After any other error the watcher sends nothing more.
        watcherStopped = true;
    }

    /// <summary>A song file of a chosen type, outside the save folder, and not a temporary copy or download file.</summary>
    public bool IsSongFile(string path) => IsWatchable(path) && !EarlierResults.IsMade(path, inputFolder);

    private bool IsWatchable(string path)
    {
        string folder = Path.GetDirectoryName(path) ?? "";
        if (SourceScanner.IsSameOrInside(folder, outputFolder) || SourceScanner.IsSameOrInside(folder, saveFolderAsSeen))
        {
            return false;
        }

        if (Path.GetRelativePath(inputFolder, folder).Split(Path.DirectorySeparatorChar).Any(SourceScanner.IsBinOfAnotherSystem))
        {
            return false;
        }

        string name = Path.GetFileName(path);
        bool isTemporary = name.StartsWith("~$", StringComparison.Ordinal)
            || TemporaryEndings.Any(ending => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
        // A file that is not there (any more) has no attributes to go by.
        var info = new FileInfo(path);
        var attributes = info.Exists ? info.Attributes : FileAttributes.Normal;
        return !isTemporary && SourceScanner.IsSongFile(name, attributes, fileTypes);
    }

    /// <summary>
    /// A save folder inside the songs folder, also under another name, with the start of the songs folder; else its real path. Windows is asked once,
    /// when watching starts.
    /// </summary>
    private static string AsSeenFrom(string songsFolder, string saveFolder)
    {
        if (saveFolder.Length == 0)
        {
            return "";
        }

        string realSongs = RealPaths.Of(songsFolder);
        string realSave = RealPaths.Of(saveFolder);
        bool isInside = SourceScanner.IsSameOrInside(realSave, realSongs);
        return isInside ? Path.Combine(songsFolder, Path.GetRelativePath(realSongs, realSave)) : realSave;
    }

    private List<string> ListSongs(string folder)
    {
        var input = new InputSettings { InputFolder = folder, FileTypes = [.. fileTypes], IncludeSubfolders = includeSubfolders };
        return SourceScanner.Scan(input, outputFolder);
    }

    private void Notice(string path)
    {
        if (includeSubfolders && Directory.Exists(path))
        {
            NoticeFolderContent(path);
            return;
        }

        if (!IsSongFile(path))
        {
            return;
        }

        lock (watchLock)
        {
            watched.Notice(path, clock());
        }
    }

    /// <summary>
    /// A folder also "changes" when a file in it is made, renamed or deleted. Those files report their own events, so the
    /// folder is not looked through: its other songs are not new.
    /// </summary>
    private void NoticeChange(string path)
    {
        if (!Directory.Exists(path))
        {
            Notice(path);
        }
    }

    /// <summary>
    /// A folder moved or copied in reports one event for the folder, not for the songs inside it; its songs are taken
    /// as new whatever their last-write time is (a moved file keeps its old one).
    /// </summary>
    private void NoticeFolderContent(string folder)
    {
        foreach (string path in listFolder(folder).Where(IsSongFile))
        {
            lock (watchLock)
            {
                watched.Notice(path, clock());
            }
        }
    }

    private void Forget(string path)
    {
        lock (watchLock)
        {
            watched.Forget(path);
            // Also the songs of a folder that was renamed or deleted.
            unread.RemoveWhere(song => SourceScanner.IsSameOrInside(song, path));
        }
    }

    /// <summary>
    /// Takes songs that could not be read at their run. They are read now and then, and once a file can be read to its end
    /// it goes the usual way of a new song.
    /// </summary>
    public void TryAgain(IEnumerable<string> paths)
    {
        lock (watchLock)
        {
            unread.UnionWith(paths);
            if (isDisposed || isTryingAgain || unread.Count == 0)
            {
                return;
            }

            isTryingAgain = true;
        }

        _ = Task.Run(TryUnreadSongsAsync);
    }

    private async Task TryUnreadSongsAsync()
    {
        try
        {
            while (true)
            {
                await Task.Delay(tryAgainAfter, disposed);
                List<string> songs;
                lock (watchLock)
                {
                    songs = [.. unread];
                }

                foreach (string song in songs)
                {
                    TryToRead(song);
                }

                lock (watchLock)
                {
                    if (unread.Count == 0)
                    {
                        isTryingAgain = false;
                        return;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Watching was stopped.
        }
    }

    /// <summary>Never holds <see cref="watchLock"/> while it reads: a download can take minutes, and new songs are noticed meanwhile.</summary>
    private void TryToRead(string song)
    {
        bool isGone = false;
        try
        {
            readWhole(song);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            isGone = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }

        disposed.ThrowIfCancellationRequested();
        bool wasWaiting;
        lock (watchLock)
        {
            wasWaiting = unread.Remove(song);
        }

        if (wasWaiting && !isGone)
        {
            Notice(song);
        }
    }

    private static void ReadToTheEnd(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        stream.CopyTo(Stream.Null);
    }

    private void Renamed(string oldPath, string newPath)
    {
        Forget(oldPath);
        Notice(newPath);
    }

    internal void LookNow()
    {
        lock (lookLock)
        {
            Examine();
        }
    }

    private void LookUnlessBusy()
    {
        if (!lookLock.TryEnter())
        {
            return;
        }

        try
        {
            Examine();
        }
        finally
        {
            lookLock.Exit();
        }
    }

    private void Examine()
    {
        // While the folder is away, the noticed songs stay noticed.
        if (!KeepWatching())
        {
            return;
        }

        LookThroughTheFolder();
        HandOverCompleteFiles();
    }

    /// <summary>True when the songs folder is being watched; a watcher that stopped, or a folder that was away, is started anew.</summary>
    private bool KeepWatching()
    {
        // Asked for first: after a rename of the songs folder Windows goes on sending changes, with the old path.
        bool isThere = Directory.Exists(inputFolder);
        if (!isThere || watcherStopped)
        {
            SayReachable(false);
            StopWatcher();
        }

        if (!isThere)
        {
            return false;
        }

        if (watcher != null)
        {
            return true;
        }

        if (clock() < nextTry || !TryStartAgain())
        {
            return false;
        }

        SayReachable(true);
        rescanNeeded = true;
        return true;
    }

    private bool TryStartAgain()
    {
        // Also after a start that worked: a watcher that stops again at once is not restarted every second.
        nextTry = clock() + RetryInterval;
        try
        {
            var started = StartWatcher();
            lock (watchLock)
            {
                watcher = started;
                // Watching was stopped while the new watcher was made.
                if (isDisposed)
                {
                    StopWatcher();
                }
            }

            return true;
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            return false;
        }
    }

    private void StopWatcher()
    {
        lock (watchLock)
        {
            watcher?.Dispose();
            watcher = null;
            watcherStopped = false;
        }
    }

    private void SayReachable(bool reachable)
    {
        if (reachable == isReachable || isDisposed)
        {
            return;
        }

        isReachable = reachable;
        onReachable?.Invoke(reachable);
    }

    /// <summary>
    /// The first look lists the songs that are there; a later one, after changes were missed, notices those that are new
    /// or changed since. It runs here and not in the constructor, which runs on the thread of the window.
    /// </summary>
    private void LookThroughTheFolder()
    {
        if (isListFilled && !rescanNeeded)
        {
            return;
        }

        rescanNeeded = false;
        // The list is made by the scan, which leaves the results of earlier runs out itself.
        var found = listFolder(inputFolder).Where(IsWatchable).Select(path => new FileInfo(path)).Where(info => info.Exists)
            .Select(info => (Path: info.FullName, info.Length, info.LastWriteTimeUtc))
            .ToList();
        lock (watchLock)
        {
            foreach (var (path, size, writeTime) in found)
            {
                if (isListFilled)
                {
                    watched.NoticeIfChanged(path, size, writeTime, clock());
                }
                else
                {
                    watched.Remember(path, size, writeTime);
                }
            }
        }

        isListFilled = true;
    }

    private void HandOverCompleteFiles()
    {
        List<string> ready;
        lock (watchLock)
        {
            ready = watched.TakeSettled(clock(), Look);
        }

        if (ready.Count > 0)
        {
            onReady(ready.Select(path => Path.GetRelativePath(inputFolder, path)).ToList());
        }
    }

    private static FileLook Look(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            return new FileLook(false, false, 0, DateTime.MinValue);
        }

        return new FileLook(true, CanOpen(path), info.Length, info.LastWriteTimeUtc);
    }

    /// <summary>A file still being written by another program cannot be opened for reading alongside it.</summary>
    private static bool CanOpen(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        lock (watchLock)
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            StopWatcher();
        }

        timer.Dispose();
        // Not waited for: a read that hangs must not hold up Stop watching or closing the window.
        disposing.Cancel();
        disposing.Dispose();
    }
}

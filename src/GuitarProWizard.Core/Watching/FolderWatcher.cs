using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Watching;

/// <summary>
/// Watches the songs folder and reports new or changed song files once they are complete (see WatchedFiles), as paths
/// inside the songs folder, ready for a run of only those files. Files in the save folder and temporary download or
/// copy files are never reported, so the program never processes its own results.
/// </summary>
public sealed class FolderWatcher : IDisposable
{
    private static readonly TimeSpan QuietTime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(1);
    private const int EventBufferBytes = 64 * 1024;
    private static readonly string[] TemporaryEndings = [".partial", ".crdownload", ".tmp", ".part", ".download"];

    private readonly string inputFolder;
    private readonly string outputFolder;
    private readonly HashSet<string> fileTypes;
    private readonly bool includeSubfolders;
    private readonly Action<IReadOnlyList<string>> onReady;
    private readonly WatchedFiles watched = new(QuietTime);
    private readonly Lock watchLock = new();
    private readonly DateTime startedAt = DateTime.Now;
    private readonly FileSystemWatcher watcher;
    private readonly Timer timer;
    private bool rescanNeeded;

    /// <param name="onReady">Called (on a background thread) with the songs that are complete.</param>
    public FolderWatcher(InputSettings input, string outputFolder, Action<IReadOnlyList<string>> onReady)
    {
        inputFolder = Path.GetFullPath(input.InputFolder);
        this.outputFolder = outputFolder.Length > 0 ? Path.GetFullPath(outputFolder) : "";
        fileTypes = new HashSet<string>(input.FileTypes, StringComparer.OrdinalIgnoreCase);
        includeSubfolders = input.IncludeSubfolders;
        this.onReady = onReady;
        watcher = new FileSystemWatcher(inputFolder)
        {
            IncludeSubdirectories = includeSubfolders,
            InternalBufferSize = EventBufferBytes,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        watcher.Created += (_, change) => Notice(change.FullPath);
        watcher.Changed += (_, change) => NoticeChange(change.FullPath);
        watcher.Renamed += (_, change) => Renamed(change.OldFullPath, change.FullPath);
        watcher.Deleted += (_, change) => Forget(change.FullPath);
        // Too many changes at once overflow Windows' list of changes; the folder is then looked through again.
        watcher.Error += (_, _) => rescanNeeded = true;
        watcher.EnableRaisingEvents = true;
        timer = new Timer(_ => LookForCompleteFiles(), null, LookInterval, LookInterval);
    }

    /// <summary>A song file of a chosen type, outside the save folder, and not a temporary copy or download file.</summary>
    public bool IsSongFile(string path)
    {
        if (outputFolder.Length > 0 && SourceScanner.IsSameOrInside(Path.GetDirectoryName(path) ?? "", outputFolder))
        {
            return false;
        }

        string name = Path.GetFileName(path);
        bool isTemporary = name.StartsWith("~$", StringComparison.Ordinal)
            || TemporaryEndings.Any(ending => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
        // A file that is not there (any more) has no attributes to go by.
        var info = new FileInfo(path);
        var attributes = info.Exists ? info.Attributes : FileAttributes.Normal;
        return !isTemporary && SourceScanner.IsSongFile(info.Extension, attributes, fileTypes);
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
            watched.Notice(path, DateTime.Now);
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
        try
        {
            foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(IsSongFile))
            {
                lock (watchLock)
                {
                    watched.Notice(path, DateTime.Now);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The folder is gone or not reachable right now; the songs inside it are noticed by their own events.
        }
    }

    private void Forget(string path)
    {
        lock (watchLock)
        {
            watched.Forget(path);
        }
    }

    private void Renamed(string oldPath, string newPath)
    {
        Forget(oldPath);
        Notice(newPath);
    }

    private void LookForCompleteFiles()
    {
        List<string> ready;
        lock (watchLock)
        {
            if (rescanNeeded)
            {
                rescanNeeded = false;
                NoticeFilesChangedSinceStart();
            }

            ready = watched.TakeSettled(DateTime.Now, Look);
        }

        if (ready.Count > 0)
        {
            onReady(ready.Select(path => Path.GetRelativePath(inputFolder, path)).ToList());
        }
    }

    private void NoticeFilesChangedSinceStart()
    {
        var option = includeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        try
        {
            foreach (string path in Directory.EnumerateFiles(inputFolder, "*", option).Where(IsSongFile))
            {
                if (File.GetLastWriteTime(path) >= startedAt)
                {
                    watched.Notice(path, DateTime.Now);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The folder is not reachable right now (a drive was removed); the next overflow or change tries again.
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
        watcher.EnableRaisingEvents = false;
        watcher.Dispose();
        timer.Dispose();
    }
}

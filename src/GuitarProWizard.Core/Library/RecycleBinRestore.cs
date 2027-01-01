using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Core.Library;

/// <summary>One item of the Windows Recycle Bin, as the shell shows it. The App wraps the shell's items; tests use fake ones.</summary>
public interface IRecycleBinItem
{
    /// <summary>The full path the file had before it was deleted.</summary>
    string OriginalPath { get; }

    /// <summary>When it was put in the Recycle Bin, as the shell gives it: whether that is world time or local time is not known.</summary>
    DateTime DeletedAt { get; }

    /// <summary>Puts the file back where it was. "" when done, otherwise why not.</summary>
    string Restore();
}

/// <summary>What Undo did: how many files came back, and the files that could not, each with the reason.</summary>
public sealed class RestoreResult
{
    public int Restored { get; set; }
    public List<(string File, string Reason)> NotRestored { get; } = [];

    /// <summary>True when the musician stopped it: the files not reached yet are still in the Recycle Bin.</summary>
    public bool WasStopped { get; set; }
}

/// <summary>
/// Puts files that Delete results moved to the Recycle Bin back where they were. Each moved file is matched with a bin item by its
/// original path and the time it was deleted (the newest item within a minute, so a file deleted twice gets the right copy).
/// A file that is gone from the bin, or whose name is taken again, is named and left; the others still come back.
/// </summary>
public static class RecycleBinRestore
{
    /// <summary>How far the bin's time may be from the time recorded after the move (a group of 200 files takes seconds).</summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(1);

    /// <param name="fileExists">Tells whether a path is taken now. Null = the file system (tests pass their own).</param>
    /// <param name="zone">The time zone of the PC. Null = the real one (tests pass their own).</param>
    /// <param name="progress">Told how many files were handled, after each one.</param>
    /// <param name="driveExists">Tells whether the drive of a path is there. Null = the file system (tests pass their own).</param>
    /// <param name="stop">Looked at before each file; the file in work is finished.</param>
    public static RestoreResult Restore(IReadOnlyList<MovedFile> moved, IReadOnlyList<IRecycleBinItem> binItems, Func<string, bool>? fileExists = null, TimeZoneInfo? zone = null,
        IProgress<int>? progress = null, Func<string, bool>? driveExists = null, CancellationToken stop = default)
    {
        Func<string, bool> exists = fileExists ?? File.Exists;
        Func<string, bool> isDriveThere = driveExists ?? (path => Directory.Exists(Path.GetPathRoot(path)));
        var result = new RestoreResult();
        var unusedItems = binItems.ToList();
        TimeZoneInfo localZone = zone ?? TimeZoneInfo.Local;

        // Newest first: when one path was deleted twice, the newer move claims the newer bin item.
        int handled = 0;
        foreach (MovedFile file in moved.OrderByDescending(candidate => candidate.MovedAt))
        {
            if (stop.IsCancellationRequested)
            {
                result.WasStopped = true;
                break;
            }

            RestoreOne(file, unusedItems, exists, isDriveThere, localZone, result);
            progress?.Report(++handled);
        }

        return result;
    }

    private static void RestoreOne(MovedFile file, List<IRecycleBinItem> unusedItems, Func<string, bool> exists, Func<string, bool> isDriveThere, TimeZoneInfo zone,
        RestoreResult result)
    {
        if (exists(file.Path))
        {
            result.NotRestored.Add((file.Path, "A file with this name is there now, so it was not replaced."));
            return;
        }

        IRecycleBinItem? item = FindNewest(file, unusedItems, zone);
        if (item == null)
        {
            // A drive that is away keeps its own bin, so the file is not lost.
            string reason = isDriveThere(file.Path)
                ? "It is no longer in the Recycle Bin (it may have been emptied)."
                : "The drive is not connected. The file is still in the Recycle Bin of that drive.";
            result.NotRestored.Add((file.Path, reason));
            return;
        }

        unusedItems.Remove(item);
        string problem = TryRestore(item);
        if (problem.Length == 0 && exists(file.Path))
        {
            result.Restored++;
            return;
        }

        result.NotRestored.Add((file.Path, problem.Length > 0 ? problem : "Windows did not put it back."));
    }

    /// <summary>An item that throws is named like one that says why not, so the other files still come back.</summary>
    private static string TryRestore(IRecycleBinItem item)
    {
        try
        {
            return item.Restore();
        }
        catch (Exception error)
        {
            return ErrorText.Reason(error, ErrorText.TryAgainOrSupport);
        }
    }

    /// <summary>
    /// The newest item of the path inside the tolerance: the file just moved is always the newest of its path. The bin's time is compared with the
    /// move both in world time and in local time, as the shell does not say which of the two it hands out.
    /// </summary>
    private static IRecycleBinItem? FindNewest(MovedFile file, List<IRecycleBinItem> items, TimeZoneInfo zone) =>
        items.Where(item => string.Equals(item.OriginalPath, file.Path, StringComparison.OrdinalIgnoreCase))
            .Where(item => Distance(item.DeletedAt, file, zone) <= Tolerance)
            .OrderByDescending(item => item.DeletedAt)
            .FirstOrDefault();

    private static TimeSpan Distance(DateTime deletedAt, MovedFile file, TimeZoneInfo zone)
    {
        TimeSpan inWorldTime = DistanceFrom(deletedAt, file.MovedAt, file.MovedUntil);
        TimeSpan inLocalTime = DistanceFrom(deletedAt, TimeZoneInfo.ConvertTimeFromUtc(file.MovedAt, zone), TimeZoneInfo.ConvertTimeFromUtc(file.MovedUntil, zone));
        return inWorldTime < inLocalTime ? inWorldTime : inLocalTime;
    }

    /// <summary>Zero for a time between the two, else how far it is from the nearer one.</summary>
    private static TimeSpan DistanceFrom(DateTime time, DateTime first, DateTime last)
    {
        if (time < first)
        {
            return first - time;
        }

        return time > last ? time - last : TimeSpan.Zero;
    }
}

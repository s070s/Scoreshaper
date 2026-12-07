using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Library;

/// <summary>One item of the Windows Recycle Bin, as the shell shows it. The App wraps the shell's items; tests use fake ones.</summary>
public interface IRecycleBinItem
{
    /// <summary>The full path the file had before it was deleted.</summary>
    string OriginalPath { get; }

    /// <summary>When it was put in the Recycle Bin (local time).</summary>
    DateTime DeletedAt { get; }

    /// <summary>Puts the file back where it was. "" when done, otherwise why not.</summary>
    string Restore();
}

/// <summary>What Undo did: how many files came back, and the files that could not, each with the reason.</summary>
public sealed class RestoreResult
{
    public int Restored { get; set; }
    public List<(string File, string Reason)> NotRestored { get; } = [];
}

/// <summary>
/// Puts files that Delete results moved to the Recycle Bin back where they were. Each moved file is matched with a bin item by its
/// original path and the time it was deleted (the nearest item within a minute, so a file deleted twice gets the right copy).
/// A file that is gone from the bin, or whose name is taken again, is named and left; the others still come back.
/// </summary>
public static class RecycleBinRestore
{
    /// <summary>How far the bin's time may be from the time recorded after the move (a group of 200 files takes seconds).</summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(1);

    /// <param name="fileExists">Tells whether a path is taken now. Null = the file system (tests pass their own).</param>
    public static RestoreResult Restore(IReadOnlyList<MovedFile> moved, IReadOnlyList<IRecycleBinItem> binItems, Func<string, bool>? fileExists = null)
    {
        Func<string, bool> exists = fileExists ?? File.Exists;
        var result = new RestoreResult();
        var unusedItems = binItems.ToList();

        // Newest first: when one path was deleted twice, the newer move claims the newer bin item.
        foreach (MovedFile file in moved.OrderByDescending(candidate => candidate.MovedAt))
        {
            if (exists(file.Path))
            {
                result.NotRestored.Add((file.Path, "A file with this name is there now, so it was not replaced."));
                continue;
            }

            IRecycleBinItem? item = FindNearest(file, unusedItems);
            if (item == null)
            {
                result.NotRestored.Add((file.Path, "It is no longer in the Recycle Bin (it may have been emptied)."));
                continue;
            }

            unusedItems.Remove(item);
            string problem = item.Restore();
            if (problem.Length == 0 && exists(file.Path))
            {
                result.Restored++;
            }
            else
            {
                result.NotRestored.Add((file.Path, problem.Length > 0 ? problem : "Windows did not put it back."));
            }
        }

        return result;
    }

    private static IRecycleBinItem? FindNearest(MovedFile file, List<IRecycleBinItem> items) =>
        items.Where(item => string.Equals(item.OriginalPath, file.Path, StringComparison.OrdinalIgnoreCase))
            .Select(item => (Item: item, Distance: (item.DeletedAt - file.MovedAt).Duration()))
            .Where(candidate => candidate.Distance <= Tolerance)
            .OrderBy(candidate => candidate.Distance)
            .ThenByDescending(candidate => candidate.Item.DeletedAt)
            .Select(candidate => candidate.Item)
            .FirstOrDefault();
}

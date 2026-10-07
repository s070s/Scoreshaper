namespace GuitarProWizard.Core.Watching;

/// <summary>What a look at a file found: whether it is there and can be read, and its size and last write time.</summary>
public readonly record struct FileLook(bool Exists, bool Readable, long Size, DateTime WriteTime);

/// <summary>
/// Decides when a new or changed song file is complete: no change for a quiet time, the same size and write time on
/// two looks in a row, and the file can be opened (a file still being copied or downloaded is locked or still growing).
/// Pure rules: the time and the looks are passed in, so they are easy to test.
/// </summary>
public sealed class WatchedFiles(TimeSpan quietTime)
{
    private sealed record Seen(DateTime LastChange, long Size, DateTime WriteTime);

    private const long NotLookedAtYet = -1;

    private readonly Dictionary<string, Seen> files = new(StringComparer.OrdinalIgnoreCase);

    public int Count => files.Count;

    /// <summary>The file was created or changed now; it must be quiet again before it counts as complete.</summary>
    public void Notice(string path, DateTime now) => files[path] = new Seen(now, NotLookedAtYet, DateTime.MinValue);

    public void Forget(string path) => files.Remove(path);

    /// <summary>The files that are complete now; they are no longer watched (a later change notices them again).</summary>
    public List<string> TakeSettled(DateTime now, Func<string, FileLook> look)
    {
        var ready = new List<string>();
        foreach (var (path, seen) in files.ToList())
        {
            if (now - seen.LastChange < quietTime)
            {
                continue;
            }

            var current = look(path);
            if (!current.Exists)
            {
                files.Remove(path);
                continue;
            }

            bool unchanged = current.Size == seen.Size && current.WriteTime == seen.WriteTime;
            if (unchanged && current.Readable)
            {
                ready.Add(path);
                files.Remove(path);
                continue;
            }

            files[path] = seen with { Size = current.Size, WriteTime = current.WriteTime };
        }

        return ready;
    }
}

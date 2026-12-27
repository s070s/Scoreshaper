namespace GuitarProWizard.Core.Watching;

/// <summary>What a look at a file found: whether it is there and can be read, and its size and last write time.</summary>
public readonly record struct FileLook(bool Exists, bool Readable, long Size, DateTime WriteTime);

/// <summary>
/// Decides when a new or changed song file is complete: no change for a quiet time, the same size and write time on
/// two looks in a row, it is not empty, and the file can be opened (a file still being copied or downloaded is locked or still growing).
/// It also keeps the songs seen (size and write time), so a look through the folder notices only new or changed ones.
/// Pure rules: the time and the looks are passed in, so they are easy to test. The time is one that never jumps: the clock on the wall goes back in
/// autumn and when the PC corrects it, and a song noted just before would wait until it has caught up.
/// </summary>
public sealed class WatchedFiles(TimeSpan quietTime)
{
    private sealed record Seen(TimeSpan LastChange, long Size, DateTime WriteTime);

    private const long NotLookedAtYet = -1;
    /// <summary>USB sticks keep file times in steps of two seconds.</summary>
    private static readonly TimeSpan TimeSlack = TimeSpan.FromSeconds(2);
    /// <summary>On FAT32 sticks Windows shows every time one hour off after summer time begins or ends.</summary>
    private static readonly TimeSpan SummerTimeShift = TimeSpan.FromHours(1);

    private readonly Dictionary<string, Seen> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (long Size, DateTime WriteTime)> seenSongs = new(StringComparer.OrdinalIgnoreCase);

    public int Count => files.Count;

    /// <summary>The file was created or changed now; it must be quiet again before it counts as complete.</summary>
    public void Notice(string path, TimeSpan now) => files[path] = new Seen(now, NotLookedAtYet, DateTime.MinValue);

    public void Forget(string path)
    {
        files.Remove(path);
        seenSongs.Remove(path);
    }

    /// <summary>A file as it was when watching started.</summary>
    public void Remember(string path, long size, DateTime writeTime)
    {
        // A song that is noticed already came with its own event and is still to be handed over.
        if (!files.ContainsKey(path))
        {
            seenSongs[path] = (size, writeTime);
        }
    }

    /// <summary>A file found by a look through the folder: noticed when it is new or changed since it was last seen.</summary>
    public void NoticeIfChanged(string path, long size, DateTime writeTime, TimeSpan now)
    {
        if (files.ContainsKey(path))
        {
            return;
        }

        if (seenSongs.TryGetValue(path, out var seen) && seen.Size == size && IsSameWriteTime(seen.WriteTime, writeTime))
        {
            seenSongs[path] = (size, writeTime);
            return;
        }

        Notice(path, now);
    }

    private static bool IsSameWriteTime(DateTime first, DateTime second)
    {
        var difference = (first - second).Duration();
        return difference <= TimeSlack || (difference - SummerTimeShift).Duration() <= TimeSlack;
    }

    /// <summary>The files that are complete now; they are no longer watched (a later change notices them again).</summary>
    public List<string> TakeSettled(TimeSpan now, Func<string, FileLook> look)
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
            // An empty file is the placeholder of a download that is still running: it is looked at again until it holds something.
            if (unchanged && current.Readable && current.Size > 0)
            {
                ready.Add(path);
                files.Remove(path);
                seenSongs[path] = (current.Size, current.WriteTime);
                continue;
            }

            files[path] = seen with { Size = current.Size, WriteTime = current.WriteTime };
        }

        return ready;
    }
}

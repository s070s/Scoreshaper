namespace GuitarProWizard.Core.Editing;

/// <summary>
/// When the Editor's songs list is read again. Coming back to the window asks <see cref="MayReadOnReturn"/>, so a slow network folder is not read again and
/// again; a reading after a change that ScoreShaper made itself does not ask.
/// </summary>
public sealed class FilesRereading
{
    /// <summary>The time between two readings that coming back to the window starts.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    private int readingsRunning;
    private DateTime? lastStart;

    /// <summary>A reading began.</summary>
    public void Began(DateTime now)
    {
        readingsRunning++;
        lastStart = now;
    }

    /// <summary>A reading ended, also one that failed.</summary>
    public void Ended() => readingsRunning = Math.Max(0, readingsRunning - 1);

    public bool MayReadOnReturn(DateTime now) => readingsRunning == 0 && (lastStart is not { } last || now - last >= Pause);

    /// <summary>True when the path is one of the two folders or lies below one of them.</summary>
    public static bool LiesIn(string path, string songsFolder, string saveFolder) => IsBelow(path, songsFolder) || IsBelow(path, saveFolder);

    private static bool IsBelow(string path, string folder)
    {
        if (path.Length == 0 || folder.Length == 0)
        {
            return false;
        }

        // With the separator at the end, "Songs old" is not taken for a folder inside "Songs"; a drive has it already.
        string whole = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar;
        string start = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        start = Path.EndsInDirectorySeparator(start) ? start : start + Path.DirectorySeparatorChar;
        return whole.StartsWith(start, StringComparison.OrdinalIgnoreCase);
    }
}

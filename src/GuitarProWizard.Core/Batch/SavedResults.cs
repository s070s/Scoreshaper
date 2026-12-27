using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// What one report folder says about one file of the save folder. Written is the line of written-files.tsv; a report made
/// without that list (version 2.10.0 and older) has only the time until which it vouches for the file.
/// </summary>
public sealed record SavedFile(string FullPath, string ReportFolder, string SongsFolder, string Song, string Bars)
{
    public WrittenFile? Written { get; init; }

    /// <summary>Without a list: a file changed after this time is not the one the report names. MinValue = never vouches.</summary>
    public DateTime ReportTimeUtc { get; init; }
}

/// <summary>
/// The reports in the _reports folder of a save folder, read once: which files ScoreShaper wrote there, from which songs,
/// and whether a file is still as it was written. Whatever cannot be read counts for nothing, so a file is then the user's own.
/// </summary>
public sealed partial class SavedResults
{
    /// <summary>USB sticks keep file times in steps of two seconds.</summary>
    private static readonly TimeSpan TimeSlack = TimeSpan.FromSeconds(2);

    private readonly string saveFolder;
    /// <summary>By full path; the entries of one file are in the order of the report folders, the last one newest.</summary>
    private readonly Dictionary<string, List<SavedFile>> files = new(StringComparer.OrdinalIgnoreCase);

    private SavedResults(string saveFolder) => this.saveFolder = saveFolder;

    /// <summary>Report folders that could not be read, as full paths: nobody can tell which files they name.</summary>
    private readonly HashSet<string> unreadableFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True for a file of a report folder that could not be read.</summary>
    public bool IsOfUnreadableReport(string reportFile) =>
        unreadableFolders.Contains(Path.GetDirectoryName(Path.GetFullPath(reportFile)) ?? "");

    public static SavedResults Read(string saveFolder, CancellationToken cancellationToken = default)
    {
        var results = new SavedResults(saveFolder);
        string reports = Path.Combine(saveFolder, ReportWriter.ReportsFolderName);
        if (saveFolder.Length == 0 || !Directory.Exists(reports))
        {
            return results;
        }

        foreach (string folder in ReportFoldersIn(reports))
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.ReadFolder(folder);
        }

        return results;
    }

    /// <summary>The report folders in a _reports folder, oldest first by name; none when it cannot be read.</summary>
    internal static string[] ReportFoldersIn(string reports)
    {
        try
        {
            return [.. Directory.GetDirectories(reports).Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void ReadFolder(string folder)
    {
        try
        {
            string list = Path.Combine(folder, ReportWriter.WrittenFilesName);
            if (File.Exists(list))
            {
                ReadList(folder, list);
            }
            else
            {
                ReadReportWithoutList(folder);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            unreadableFolders.Add(Path.GetFullPath(folder));
        }
    }

    partial void ReadReportWithoutList(string folder);

    private void ReadList(string folder, string list)
    {
        // What stands after the last line end is a line that was cut off (or nothing), so it is left out.
        foreach (string line in File.ReadAllText(list).Split('\n').SkipLast(1))
        {
            WrittenFile? written = WrittenFile.FromLine(line);
            if (written != null && FullPathInSaveFolder(written.Path) is string fullPath)
            {
                Add(new SavedFile(fullPath, folder, written.SongsFolder, written.Song, written.Bars) { Written = written });
            }
        }
    }

    /// <summary>Null when a path in a report leads out of the save folder.</summary>
    private string? FullPathInSaveFolder(string pathInSaveFolder)
    {
        if (pathInSaveFolder.Length == 0 || Path.IsPathRooted(pathInSaveFolder))
        {
            return null;
        }

        string fullPath = Path.GetFullPath(Path.Combine(saveFolder, pathInSaveFolder));
        return Loading.SourceScanner.IsSameOrInside(fullPath, saveFolder) ? fullPath : null;
    }

    private void Add(SavedFile file)
    {
        if (!files.TryGetValue(file.FullPath, out var entries))
        {
            entries = [];
            files[file.FullPath] = entries;
        }

        entries.Add(file);
    }

    /// <summary>The full paths of every file a report names.</summary>
    public IEnumerable<string> NamedFiles => files.Keys;

    /// <summary>What the reports say about a file, the newest last; empty when none names it.</summary>
    public IReadOnlyList<SavedFile> Naming(string path) =>
        files.TryGetValue(Path.GetFullPath(path), out var entries) ? entries : [];

    /// <summary>For each song of the songs folder, the files that the newest report naming it says it made.</summary>
    public Dictionary<string, List<SavedFile>> NewestBySong(string songsFolder)
    {
        if (songsFolder.Length == 0)
        {
            return [];
        }

        string folder = WrittenList.FullFolder(songsFolder);
        return files.Values.SelectMany(entries => entries)
            .Where(entry => entry.SongsFolder.Equals(folder, StringComparison.OrdinalIgnoreCase))
            .GroupBy(entry => entry.Song, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(song => song.Key, NewestReportOf, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The full paths of the songs for which the newest report names a file that is still there: they are saved already.</summary>
    public HashSet<string> SavedSongPaths(string songsFolder) =>
        NewestBySong(songsFolder)
            .Where(song => song.Value.Any(file => File.Exists(file.FullPath)))
            .Select(song => Path.Combine(songsFolder, song.Key))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static List<SavedFile> NewestReportOf(IEnumerable<SavedFile> entries)
    {
        string newest = entries.Select(entry => entry.ReportFolder).Max(StringComparer.OrdinalIgnoreCase)!;
        return entries.Where(entry => entry.ReportFolder.Equals(newest, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The song the file was made from, by the newest report that names it; "" when none does.</summary>
    public string SongOf(string path)
    {
        var entries = Naming(path);
        return entries.Count > 0 ? entries[^1].Song : "";
    }

    /// <summary>
    /// True when the file is still as ScoreShaper wrote it. With lists: a line has its size and either its time or its sum.
    /// Without: a report vouches for a file not changed after it.
    /// </summary>
    public bool IsUntouched(string path)
    {
        var entries = Naming(path);
        if (entries.Count == 0)
        {
            return false;
        }

        if (entries.Any(entry => entry.Written != null))
        {
            return FittingLine(path) != null;
        }

        var file = new FileInfo(path);
        return file.Exists && entries.Any(entry => file.LastWriteTimeUtc - TimeSlack <= entry.ReportTimeUtc);
    }

    /// <summary>Whatever the reports cannot vouch for: a file no report names, or one changed since it was written.</summary>
    public bool IsUsersOwn(string path) => !IsUntouched(path);

    /// <summary>
    /// The newest line that fits the file as it is now, or null. The size is compared first and the file is read only when a
    /// size fits and no time does.
    /// </summary>
    private SavedFile? FittingLine(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return null;
            }

            var sameSize = Naming(path).Where(entry => entry.Written?.Size == file.Length).ToList();
            SavedFile? sameTime = sameSize.LastOrDefault(entry => (file.LastWriteTimeUtc - entry.Written!.ChangedUtc).Duration() <= TimeSlack);
            if (sameTime != null || sameSize.Count == 0)
            {
                return sameTime;
            }

            string sum = WrittenFile.ShortSum(FileSum.OfFile(path));
            return sum.Length == 0 ? null : sameSize.LastOrDefault(entry => entry.Written!.Sum == sum);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

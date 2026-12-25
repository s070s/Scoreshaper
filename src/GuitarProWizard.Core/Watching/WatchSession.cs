using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Watching;

/// <summary>
/// Everything the songs of one watch session made: one report folder for the whole session, with the newest report of
/// every song (a changed song replaces its earlier row) and the log of all its batches.
/// </summary>
public sealed class WatchSession
{
    private readonly Dictionary<string, FileReport> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileReport> seededFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> logLines = [];
    private readonly Dictionary<string, HashSet<string>> ownedPaths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The session's report folder; "" until the first batch saved a report.</summary>
    public string ReportFolder { get; private set; } = "";

    public IReadOnlyList<FileReport> Files => [.. files.Values];

    /// <summary>The songs a new song can be compared with for the same music: the run before watching, then the songs of this session (the newer run of a song wins).</summary>
    public IReadOnlyList<FileReport> SongsForComparison => [.. seededFiles.Values.Where(file => !files.ContainsKey(file.RelativePath)), .. files.Values];

    public IReadOnlyList<string> LogLines => logLines;

    /// <summary>The report folder of the session: made by the first batch, the same one for every later batch.</summary>
    public string EnsureReportFolder(string outputFolder, DateTime startedAt)
    {
        if (ReportFolder.Length == 0)
        {
            ReportFolder = ReportWriter.CreateReportFolder(outputFolder, startedAt);
        }

        return ReportFolder;
    }

    /// <summary>Adds one batch: its songs (a song already in the session is replaced) and its log lines.</summary>
    public void Add(IEnumerable<FileReport> batchFiles, IEnumerable<string> batchLog)
    {
        foreach (FileReport file in batchFiles)
        {
            files[file.RelativePath] = file;
            Remember(file.RelativePath, RealOutputs(file));
        }

        logLines.AddRange(batchLog);
    }

    /// <summary>
    /// Makes the files of a run before watching started count as the songs' own files (Process, then watch, then edit). Only songs
    /// of the watched songs folder count, and of them only the files in the present save folder: a song of another folder with
    /// the same name is another song, and its files are never written over.
    /// </summary>
    public void Seed(IEnumerable<FileReport> earlierFiles, string songsFolder, string saveFolder)
    {
        foreach (FileReport file in earlierFiles.Where(file => IsFromFolder(file, songsFolder)))
        {
            var saved = RealOutputs(file).Where(path => SourceScanner.IsSameOrInside(path, saveFolder)).ToList();
            if (saved.Count > 0)
            {
                seededFiles[file.RelativePath] = file;
                Remember(file.RelativePath, saved);
            }
        }
    }

    private static bool IsFromFolder(FileReport file, string songsFolder) =>
        string.Equals(Path.GetFullPath(file.SourcePath), Path.GetFullPath(Path.Combine(songsFolder, file.RelativePath)), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The files this song made earlier as far as the session knows, or null when it made none. What may be written over is
    /// decided by the lists in the save folder (see SavedResults), so a file changed since is never among them.
    /// </summary>
    public IReadOnlySet<string>? OwnedBy(string song) => ownedPaths.GetValueOrDefault(song);

    /// <summary>Files the song made earlier that its newest run did not write again, for example because it has fewer parts now.</summary>
    public IReadOnlyList<string> OldFilesNotWritten(FileReport file)
    {
        if (file.Status != FileStatus.Success || !ownedPaths.TryGetValue(file.RelativePath, out var owned))
        {
            return [];
        }

        var written = RealOutputs(file).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return owned.Where(path => !written.Contains(path) && File.Exists(path)).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Also told the song's own files of earlier days, so the old ones among them are named.</summary>
    internal void Remember(string song, IEnumerable<string> outputs)
    {
        if (!ownedPaths.TryGetValue(song, out var owned))
        {
            owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ownedPaths[song] = owned;
        }

        owned.UnionWith(outputs);
    }

    /// <summary>The song's real files: entries like "a.gp (exists, skipped)" are only names of files that were not written.</summary>
    internal static IEnumerable<string> RealOutputs(FileReport file) =>
        file.Parts.SelectMany(part => part.Outputs).Append(file.SongSheet).Where(path => Path.IsPathRooted(path) && File.Exists(path));
}

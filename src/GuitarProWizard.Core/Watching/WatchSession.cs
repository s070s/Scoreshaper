using System.Text;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Watching;

/// <summary>
/// Everything the songs of one watch session made: one report folder for the whole session, with the newest report of
/// every song (a changed song replaces its earlier row) and the log of all its batches.
/// </summary>
public sealed class WatchSession(TimeProvider? clock = null)
{
    /// <summary>The report holds every song of the session, so it is not written again for each new song.</summary>
    private static readonly TimeSpan ShortestTimeBetweenReports = TimeSpan.FromSeconds(30);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly object reportGate = new();
    private DateTimeOffset? reportWrittenAt;
    private bool isReportWaiting;
    private bool isCatalogWanted;
    private bool hasEnded;
    private readonly Dictionary<string, FileReport> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileReport> seededFiles = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The log lines that are not in log.txt yet.</summary>
    private readonly List<string> logLines = [];
    /// <summary>The lines of written-files.tsv by the file they name, so a list that was deleted can be written again.</summary>
    private readonly Dictionary<string, string> writtenLines = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> ownedPaths = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Songs whose missing song file was told, or was missing already when the session took them over.</summary>
    private readonly HashSet<string> knownGone = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Songs called in by <see cref="SongsLeftOutFor"/> that have not run yet.</summary>
    private readonly HashSet<string> calledIn = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The session's report folder; "" until the first batch saved a report.</summary>
    public string ReportFolder { get; private set; } = "";

    public IReadOnlyList<FileReport> Files => [.. files.Values];

    /// <summary>The songs a new song can be compared with for the same music: the run before watching, then the songs of this session (the newer run of a song wins).</summary>
    public IReadOnlyList<FileReport> SongsForComparison => [.. seededFiles.Values.Where(file => !files.ContainsKey(file.RelativePath)), .. files.Values];

    public IReadOnlyList<string> UnwrittenLogLines => logLines;

    /// <summary>The report folder of the session: made by the first batch, the same one for every later batch.</summary>
    public string EnsureReportFolder(string outputFolder, DateTime startedAt)
    {
        if (ReportFolder.Length == 0)
        {
            ReportFolder = ReportWriter.CreateReportFolder(outputFolder, startedAt);
        }

        lock (reportGate)
        {
            RepairReportFolder();
        }

        return ReportFolder;
    }

    /// <summary>Told each line that goes into written-files.tsv.</summary>
    internal void NoteWritten(string path, string line)
    {
        lock (reportGate)
        {
            writtenLines[path] = line;
        }
    }

    /// <summary>The folder may be deleted or moved away while watching: it is made again, with the list of the files written so far.</summary>
    private void RepairReportFolder()
    {
        Directory.CreateDirectory(ReportFolder);
        string list = Path.Combine(ReportFolder, ReportWriter.WrittenFilesName);
        if (!File.Exists(list) && writtenLines.Count > 0)
        {
            string text = string.Concat(writtenLines.Where(written => File.Exists(written.Key)).Select(written => written.Value + "\n"));
            File.AppendAllText(list, text, new UTF8Encoding(false));
        }
    }

    /// <summary>Adds one batch: its songs (a song already in the session is replaced) and its log lines.</summary>
    public void Add(IEnumerable<FileReport> batchFiles, IEnumerable<string> batchLog)
    {
        lock (reportGate)
        {
            foreach (FileReport file in batchFiles)
            {
                files[file.RelativePath] = file;
                knownGone.Remove(file.RelativePath);
                Remember(file.RelativePath, RealOutputs(file));
            }

            logLines.AddRange(batchLog);
            isReportWaiting = true;
        }
    }

    /// <summary>
    /// After a batch: the new log lines go to the end of log.txt, and report.csv (with the catalogue, when wanted) is written
    /// again when the last time is half a minute ago or watching has ended.
    /// </summary>
    public void SaveReport(bool writeCatalog)
    {
        lock (reportGate)
        {
            isCatalogWanted = writeCatalog;
            RepairReportFolder();
            AppendLog();
            bool isReportGone = !File.Exists(Path.Combine(ReportFolder, ReportWriter.ReportFileName));
            bool isDue = hasEnded || isReportGone || reportWrittenAt is not { } last || time.GetUtcNow() - last >= ShortestTimeBetweenReports;
            if (isDue)
            {
                WriteReport();
            }
        }
    }

    /// <summary>Watching stops or the app closes: what still waits is written now. A batch that is still going writes at once.</summary>
    public void End()
    {
        lock (reportGate)
        {
            hasEnded = true;
            if (ReportFolder.Length == 0)
            {
                return;
            }

            RepairReportFolder();
            AppendLog();
            if (isReportWaiting)
            {
                WriteReport();
            }
        }
    }

    private void AppendLog()
    {
        string text = string.Concat(logLines.Select(line => line + Environment.NewLine));
        File.AppendAllText(Path.Combine(ReportFolder, ReportWriter.LogFileName), text, new UTF8Encoding(false));
        logLines.Clear();
    }

    private void WriteReport()
    {
        ReportWriter.WriteReport(ReportFolder, Files);
        if (isCatalogWanted)
        {
            CatalogWriter.Write(ReportFolder, Files);
        }

        reportWrittenAt = time.GetUtcNow();
        isReportWaiting = false;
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
                if (!File.Exists(file.SourcePath))
                {
                    knownGone.Add(file.RelativePath);
                }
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

    /// <summary>
    /// The songs whose song file is not there any more (renamed, moved or deleted) while files made from it are, each song
    /// once, with the number of those files. Nothing is said while the songs folder itself cannot be reached.
    /// </summary>
    public IReadOnlyList<(string Song, int Files)> SongsGone(string songsFolder)
    {
        if (!Directory.Exists(songsFolder))
        {
            return [];
        }

        var gone = new List<(string Song, int Files)>();
        foreach (FileReport report in SongsForComparison.Where(report => !File.Exists(report.SourcePath)))
        {
            int made = ownedPaths.TryGetValue(report.RelativePath, out var owned) ? owned.Count(File.Exists) : 0;
            if (made > 0 && knownGone.Add(report.RelativePath))
            {
                gone.Add((report.RelativePath, made));
            }
        }

        return gone;
    }

    /// <summary>
    /// The songs to make after a group: those left out, as a whole or in parts, because of a song of the group that wrote
    /// over its files. Only a song the watcher itself reported calls others in, so two songs never call each other for ever.
    /// </summary>
    public IReadOnlyList<string> SongsLeftOutFor(IReadOnlyList<FileReport> group)
    {
        var inGroup = group.Select(file => file.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changed = group.Where(file => file.ReplacedFiles && !calledIn.Contains(file.RelativePath))
            .Select(file => file.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var leftOut = SongsForComparison
            .Where(file => !inGroup.Contains(file.RelativePath) && WasLeftOutFor(file, changed) && File.Exists(file.SourcePath))
            .Select(file => file.RelativePath)
            .ToList();
        calledIn.ExceptWith(inGroup);
        calledIn.UnionWith(leftOut);
        return leftOut;
    }

    private static bool WasLeftOutFor(FileReport file, HashSet<string> songs)
    {
        bool isWholeSong = file.Status == FileStatus.Skipped && (songs.Contains(file.SameMusicAs) || songs.Contains(file.ExactCopyOf));
        return isWholeSong || file.Parts.Any(part => part.SkippedAcrossSongs && songs.Contains(PartRegister.SongPathOf(part.SameAs)));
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

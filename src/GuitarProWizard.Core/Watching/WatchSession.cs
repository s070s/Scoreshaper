using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Core.Watching;

/// <summary>
/// Everything the songs of one watch session made: one report folder for the whole session, with the newest report of
/// every song (a changed song replaces its earlier row) and the log of all its batches.
/// </summary>
public sealed class WatchSession
{
    private readonly Dictionary<string, FileReport> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> logLines = [];

    /// <summary>The session's report folder; "" until the first batch saved a report.</summary>
    public string ReportFolder { get; private set; } = "";

    public IReadOnlyList<FileReport> Files => [.. files.Values];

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
        }

        logLines.AddRange(batchLog);
    }
}

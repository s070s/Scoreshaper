using System.Text;

namespace GuitarProWizard.Core.Batch;

/// <summary>Writes report.csv (one row per part) and log.txt into &lt;output&gt;/_reports/&lt;timestamp&gt;/.</summary>
public static class ReportWriter
{
    public const string ReportsFolderName = "_reports";
    public const string ReportFileName = "report.csv";
    public const string LogFileName = "log.txt";

    private static readonly string[] Header =
    [
        "source", "outputs", "status", "original bars", "section", "boundary", "Patterns", "removed duplicates",
        "same as", "tracks", "warnings", "reason", "time taken (s)",
    ];

    public static string CreateReportFolder(string outputFolder, DateTime startedAt)
    {
        string folder = Path.Combine(outputFolder, ReportsFolderName, startedAt.ToString("yyyy-MM-dd_HH-mm-ss"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    public static void Write(string reportFolder, IEnumerable<FileReport> files, IReadOnlyList<string> logLines)
    {
        File.WriteAllText(Path.Combine(reportFolder, ReportFileName), BuildCsv(files), new UTF8Encoding(true));
        File.WriteAllLines(Path.Combine(reportFolder, LogFileName), logLines, new UTF8Encoding(false));
    }

    public static string BuildCsv(IEnumerable<FileReport> files)
    {
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", Header.Select(Quote)));
        var sortedFiles = files.OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase);
        foreach (var file in sortedFiles)
        {
            foreach (var part in file.Parts.OrderBy(part => part.PartNumber))
            {
                AppendPartRow(csv, file, part);
            }

            // A file-level result (unreadable file, or a failure no part explains) gets its own row.
            bool partsExplainFailure = file.Parts.Any(part => part.Status == FileStatus.Failed);
            bool needsFileRow = file.Parts.Count == 0 || (file.Status == FileStatus.Failed && !partsExplainFailure);
            if (needsFileRow)
            {
                AppendFileRow(csv, file);
            }
        }

        return csv.ToString();
    }

    private static void AppendFileRow(StringBuilder csv, FileReport file)
    {
        string[] cells =
        [
            file.RelativePath, "", file.Status.ToString(), "", "", "", "", "", "", "",
            string.Join(" | ", file.Warnings), file.Reason, Seconds(file.TimeTaken),
        ];
        csv.AppendLine(string.Join(",", cells.Select(Quote)));
    }

    private static void AppendPartRow(StringBuilder csv, FileReport file, PartReport part)
    {
        var warnings = file.Warnings.Concat(part.Warnings);
        string[] cells =
        [
            file.RelativePath, string.Join(" | ", part.Outputs), part.Status.ToString(), part.OriginalBars,
            part.Section, part.BoundaryReason, part.Patterns, part.RemovedDuplicates, part.SameAs, part.Tracks,
            string.Join(" | ", warnings), part.Reason, Seconds(part.TimeTaken),
        ];
        csv.AppendLine(string.Join(",", cells.Select(Quote)));
    }

    private static string Seconds(TimeSpan time) =>
        time.TotalSeconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}

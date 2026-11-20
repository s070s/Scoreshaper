using System.Text;
using GuitarProWizard.Core.Export;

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
        "same as", "tracks", "key", "level", "pitch changes", "warnings", "reason", "time taken (s)", "details",
    ];

    public static string CreateReportFolder(string outputFolder, DateTime startedAt)
    {
        string folder = Path.Combine(outputFolder, ReportsFolderName, startedAt.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        return folder;
    }

    public static void Write(string reportFolder, IEnumerable<FileReport> files, IReadOnlyList<string> logLines)
    {
        SafeFile.WriteAllText(Path.Combine(reportFolder, ReportFileName), BuildCsv(files), new UTF8Encoding(true));
        SafeFile.WriteAllText(Path.Combine(reportFolder, LogFileName), string.Concat(logLines.Select(line => line + Environment.NewLine)), new UTF8Encoding(false));
    }

    public static string BuildCsv(IEnumerable<FileReport> files)
    {
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", Header.Select(Quote)));
        var sortedFiles = files.OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase);
        foreach (var file in sortedFiles)
        {
            // The library's own error text, for support, is shown once, on the song's first row.
            string details = string.Join(" | ", file.Details);
            var rows = ReportRows.Of(file);
            for (int index = 0; index < rows.Count; index++)
            {
                AppendRow(csv, rows[index], index == 0 ? details : "");
            }
        }

        return csv.ToString();
    }

    private static void AppendRow(StringBuilder csv, ReportRow row, string details)
    {
        var part = row.Part;
        string[] cells = part == null
            ?
            [
                row.File.RelativePath, "", row.File.Status.ToString(), "", "", "", "", "", "", "",
                row.File.KeyText, row.File.LevelText, string.Join(" | ", row.File.Changes),
                string.Join(" | ", row.Warnings), row.Reason, Seconds(row.File.TimeTaken), details,
            ]
            :
            [
                row.File.RelativePath, string.Join(" | ", part.Outputs), part.Status.ToString(), part.OriginalBars,
                part.Section, part.BoundaryReason, part.Patterns, part.RemovedDuplicates, part.SameAs, part.Tracks,
                row.File.KeyText, row.File.LevelText, string.Join(" | ", row.File.Changes),
                string.Join(" | ", row.Warnings), row.Reason, Seconds(part.TimeTaken), details,
            ];
        csv.AppendLine(string.Join(",", cells.Select(Quote)));
    }

    private static string Seconds(TimeSpan time) =>
        time.TotalSeconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}

using System.Text;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// Writes report.csv (one row per part) and log.txt into &lt;output&gt;/_reports/&lt;timestamp&gt;/. The columns use the
/// words of the results table, outputs are paths inside the save folder, and bars read "bars 1-4" (a spreadsheet would
/// turn a bare 1-4 into a date).
/// </summary>
public static class ReportWriter
{
    public const string ReportsFolderName = "_reports";
    public const string ReportFileName = "report.csv";
    public const string LogFileName = "log.txt";
    /// <summary>The list of the files a run wrote, beside report.csv (see WrittenList).</summary>
    public const string WrittenFilesName = "written-files.tsv";

    private static readonly string[] Header =
    [
        "Song", "New files", "Status", "Bars", "Section", "Cut at", "Repeats", "Left-out repeats",
        "Same as", "Tracks", "Key", "Level", "Pitch changes", "Warnings", "Reason", "Time taken (s)", "Details",
    ];

    public static string CreateReportFolder(string outputFolder, DateTime startedAt)
    {
        string folder = Path.Combine(outputFolder, ReportsFolderName, startedAt.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>The save folder a report folder (&lt;save folder&gt;/_reports/&lt;timestamp&gt;) was made in.</summary>
    private static string SaveFolderOf(string reportFolder) =>
        Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(reportFolder))) ?? "";

    public static void Write(string reportFolder, IEnumerable<FileReport> files, IReadOnlyList<string> logLines)
    {
        WriteReport(reportFolder, files);
        SafeFile.WriteAllText(Path.Combine(reportFolder, LogFileName), string.Concat(logLines.Select(line => line + Environment.NewLine)), new UTF8Encoding(false));
    }

    /// <summary>report.csv alone.</summary>
    public static void WriteReport(string reportFolder, IEnumerable<FileReport> files) =>
        SafeFile.WriteAllText(Path.Combine(reportFolder, ReportFileName), BuildCsv(files, SaveFolderOf(reportFolder)), new UTF8Encoding(true));

    /// <param name="outputFolder">The save folder: written files are named by their path inside it.</param>
    public static string BuildCsv(IEnumerable<FileReport> files, string outputFolder = "")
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
                AppendRow(csv, rows[index], index == 0 ? details : "", outputFolder);
            }
        }

        return csv.ToString();
    }

    private static void AppendRow(StringBuilder csv, ReportRow row, string details, string outputFolder)
    {
        var part = row.Part;
        string[] cells = part == null
            ?
            [
                row.File.RelativePath, InSaveFolder(row.File.SongSheet, outputFolder), StatusWords.Of(row.File.Status, row.DoneKind), "", "", "", "", "", "", "",
                row.File.KeyText, row.File.LevelText, string.Join(" | ", row.File.Changes),
                string.Join(" | ", row.Warnings), row.Reason, Seconds(row.File.TimeTaken), details,
            ]
            :
            [
                row.File.RelativePath, string.Join(" | ", part.Outputs.Select(output => InSaveFolder(output, outputFolder))),
                StatusWords.Of(part.Status, row.DoneKind), BarsText(part.OriginalBars),
                part.Section, part.BoundaryReason, part.Patterns, part.RemovedDuplicates, part.SameAs, part.Tracks,
                row.File.KeyText, row.File.LevelText, string.Join(" | ", row.File.Changes),
                string.Join(" | ", row.Warnings), row.Reason, Seconds(part.TimeTaken), details,
            ];
        csv.AppendLine(string.Join(",", cells.Select(Quote)));
    }

    /// <summary>A written file's path inside the save folder; a note like "name.gp (exists, skipped)" is not a path and stays as it is.</summary>
    private static string InSaveFolder(string output, string outputFolder)
    {
        bool isInside = outputFolder.Length > 0 && Path.IsPathRooted(output);
        return isInside ? Path.GetRelativePath(outputFolder, output) : output;
    }

    /// <summary>A part's bars as the Bars column has them.</summary>
    internal static string BarsText(string originalBars) => originalBars.Length > 0 ? "bars " + originalBars : "";

    private static string Seconds(TimeSpan time) =>
        time.TotalSeconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}

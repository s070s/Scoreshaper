using System.Globalization;
using System.Text;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Music;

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
    private const string ReportFolderNameForm = "yyyy-MM-dd_HH-mm-ss";

    private static readonly string[] Header =
    [
        "Song", "New files", "Status", "Bars", "Section", "Cut at", "Repeats", "Left-out repeats",
        "Same as", "Tracks", "Key", "Level", "Pitch changes", "Warnings", "Reason", "Time taken (s)", "Details",
    ];

    /// <summary>A folder of this run alone: a second run that starts in the same second gets " (2)" behind the name.</summary>
    public static string CreateReportFolder(string outputFolder, DateTime startedAt)
    {
        string name = Path.Combine(outputFolder, ReportsFolderName, startedAt.ToString(ReportFolderNameForm, CultureInfo.InvariantCulture));
        string folder = name;
        for (int run = 2; !TryClaim(folder); run++)
        {
            folder = $"{name} ({run})";
        }

        return folder;
    }

    /// <summary>Only one run can make the new log.txt of a folder; the run's log takes its place later.</summary>
    private static bool TryClaim(string folder)
    {
        Directory.CreateDirectory(folder);
        string log = Path.Combine(folder, LogFileName);
        try
        {
            new FileStream(log, FileMode.CreateNew).Dispose();
            return true;
        }
        catch (IOException) when (File.Exists(log))
        {
            return false;
        }
    }

    /// <summary>The newest report folder of a save folder (a date and time as its name, with report.csv in it); "" when there is none or it cannot be read.</summary>
    public static string NewestReportFolder(string saveFolder)
    {
        string reports = Path.Combine(saveFolder, ReportsFolderName);
        if (saveFolder.Length == 0 || !Directory.Exists(reports))
        {
            return "";
        }

        return SavedResults.ReportFoldersIn(reports).LastOrDefault(IsReport) ?? "";
    }

    private static bool IsReport(string folder) => IsReportFolderName(Path.GetFileName(folder)) && File.Exists(Path.Combine(folder, ReportFileName));

    /// <summary>A date and time, for a second run of the same second with its number behind it.</summary>
    private static bool IsReportFolderName(string name)
    {
        string[] pieces = name.Split(" (");
        bool isNumbered = pieces.Length == 1
            || (pieces.Length == 2 && pieces[1].EndsWith(')') && int.TryParse(pieces[1][..^1], NumberStyles.None, CultureInfo.InvariantCulture, out _));
        return isNumbered && DateTime.TryParseExact(pieces[0], ReportFolderNameForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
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
        csv.AppendLine(string.Join(",", Header.Select(CatalogWriter.Quote)));
        var sortedFiles = files.OrderBy(file => file.RelativePath, Library.ShownText.Order);
        foreach (var file in sortedFiles)
        {
            // The library's own error text, for support, is shown once, on the song's first row.
            string details = string.Join(" | ", file.Details);
            var rows = ReportRows.Of(file);
            var songRowTime = TimeOfNoPartRow(file, rows);
            for (int index = 0; index < rows.Count; index++)
            {
                AppendRow(csv, rows[index], index == 0 ? details : "", outputFolder, songRowTime);
            }
        }

        return csv.ToString();
    }

    /// <summary>The time of the song that no part row has (reading, looking for parts, the song PDF), so the column of a song adds up.</summary>
    private static TimeSpan TimeOfNoPartRow(FileReport file, List<ReportRow> rows)
    {
        var timeOfParts = TimeSpan.FromTicks(rows.Sum(row => row.Part?.TimeTaken.Ticks ?? 0));
        return timeOfParts < file.TimeTaken ? file.TimeTaken - timeOfParts : TimeSpan.Zero;
    }

    private static void AppendRow(StringBuilder csv, ReportRow row, string details, string outputFolder, TimeSpan songRowTime)
    {
        var part = row.Part;
        string[] cells = part == null
            ?
            [
                row.File.RelativePath, InSaveFolder(row.File.SongSheet, outputFolder), StatusWords.Of(row.File.Status, row.DoneKind), "", "", "", "", "", "", "",
                row.File.KeyText, row.File.LevelText, string.Join(" | ", row.File.Changes),
                string.Join(" | ", row.Warnings), row.Reason, Seconds(songRowTime), details,
            ]
            :
            [
                row.File.RelativePath, string.Join(" | ", part.Outputs.Select(output => InSaveFolder(output, outputFolder))),
                StatusWords.Of(part.Status, row.DoneKind), BarsText(part.OriginalBars),
                part.Section, part.BoundaryReason, part.Patterns, part.RemovedDuplicates, part.SameAs, part.Tracks,
                row.File.KeyText, row.File.LevelText, string.Join(" | ", row.File.Changes),
                string.Join(" | ", row.Warnings), row.Reason, Seconds(part.TimeTaken), details,
            ];
        csv.AppendLine(string.Join(",", cells.Select(CatalogWriter.Quote)));
    }

    /// <summary>A written file's path inside the save folder; a note like "name.gp (exists, skipped)" is not a path and stays as it is.</summary>
    private static string InSaveFolder(string output, string outputFolder)
    {
        bool isInside = outputFolder.Length > 0 && Path.IsPathRooted(output);
        return isInside ? Path.GetRelativePath(outputFolder, output) : output;
    }

    /// <summary>A part's bars as the Bars column has them.</summary>
    internal static string BarsText(string originalBars) => originalBars.Length > 0 ? BarRanges.InWords(originalBars) : "";

    /// <summary>True when the bars noted for a saved file are these; version 2.10 and older wrote "bars 5" for one bar.</summary>
    internal static bool SameBars(string savedWords, string originalBars) =>
        savedWords == BarsText(originalBars) || savedWords == "bars " + originalBars;

    private static string Seconds(TimeSpan time) =>
        time.TotalSeconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}

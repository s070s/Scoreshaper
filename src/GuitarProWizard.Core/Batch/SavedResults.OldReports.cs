using System.Text;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Core.Batch;

/// <summary>Reports without written-files.tsv (version 2.10.0 and older): report.csv names the files, log.txt the songs folder.</summary>
public sealed partial class SavedResults
{
    private const string StartedMarker = "started. Preset:";
    private const string InputMarker = ". Input: ";
    private const string OutputSeparator = " | ";

    partial void ReadReportWithoutList(string folder)
    {
        string report = Path.Combine(folder, ReportWriter.ReportFileName);
        if (!File.Exists(report))
        {
            return;
        }

        string log = Path.Combine(folder, ReportWriter.LogFileName);
        var startedLines = File.ReadAllLines(log).Where(line => line.Contains(StartedMarker, StringComparison.Ordinal)).ToList();
        var rows = CsvRows(File.ReadAllText(report));
        var header = rows.FirstOrDefault() ?? [];
        int song = header.IndexOf("Song");
        int newFiles = header.IndexOf("New files");
        int bars = header.IndexOf("Bars");
        if (song < 0 || newFiles < 0 || bars < 0)
        {
            // Not a report as ScoreShaper writes it, so it vouches for nothing.
            return;
        }

        var reportFacts = new SavedFile("", folder, SongsFolderOf(startedLines), "", "")
        {
            ReportTimeUtc = VouchesUntil(startedLines.Count, report, log),
        };
        foreach (var row in rows.Skip(1).Where(row => row.Count == header.Count))
        {
            var rowFacts = reportFacts with { Song = CatalogWriter.Unquote(row[song]), Bars = row[bars] };
            AddOutputs(rowFacts, CatalogWriter.Unquote(row[newFiles]));
        }
    }

    private void AddOutputs(SavedFile rowFacts, string newFiles)
    {
        var names = newFiles.Split(OutputSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(name => !PartWriter.IsSkippedOutputText(name));
        foreach (string name in names)
        {
            if (FullPathInSaveFolder(name) is string fullPath)
            {
                Add(rowFacts with { FullPath = fullPath });
            }
        }
    }

    /// <summary>The one songs folder every run of the report names, or "" when they differ or one names none.</summary>
    private static string SongsFolderOf(List<string> startedLines)
    {
        var folders = startedLines.Select(InputFolderOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return folders.Count == 1 ? folders[0] : "";
    }

    private static string InputFolderOf(string startedLine)
    {
        int marker = startedLine.LastIndexOf(InputMarker, StringComparison.Ordinal);
        string folder = marker < 0 ? "" : startedLine[(marker + InputMarker.Length)..].Trim();
        return folder.Length == 0 ? "" : WrittenList.FullFolder(folder);
    }

    /// <summary>
    /// The time of the report vouches for its files only after one single run: a watch session writes its report again after
    /// every song, so it is often newer than an edit of an earlier part.
    /// </summary>
    private static DateTime VouchesUntil(int runs, string report, string log)
    {
        if (runs != 1)
        {
            return DateTime.MinValue;
        }

        DateTime reportTime = File.GetLastWriteTimeUtc(report);
        DateTime logTime = File.GetLastWriteTimeUtc(log);
        return reportTime < logTime ? reportTime : logTime;
    }

    /// <summary>The rows of a CSV file as ReportWriter writes it: quoted cells, doubled quotes, line ends inside cells.</summary>
    private static List<List<string>> CsvRows(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int index = 0; index < text.Length; index++)
        {
            char letter = text[index];
            if (letter == '"' && quoted && index + 1 < text.Length && text[index + 1] == '"')
            {
                cell.Append('"');
                index++;
            }
            else if (letter == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && letter is ',' or '\n')
            {
                row.Add(cell.ToString());
                cell.Clear();
                row = letter == '\n' ? EndRow(rows, row) : row;
            }
            else if (quoted || letter != '\r')
            {
                cell.Append(letter);
            }
        }

        return rows;
    }

    private static List<string> EndRow(List<List<string>> rows, List<string> row)
    {
        rows.Add(row);
        return [];
    }
}

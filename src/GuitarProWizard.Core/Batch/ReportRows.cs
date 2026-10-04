namespace GuitarProWizard.Core.Batch;

/// <summary>One row of the results: a part, or the song itself (Part is null).</summary>
public sealed record ReportRow(FileReport File, PartReport? Part, string Reason, IReadOnlyList<string> Warnings);

/// <summary>
/// The rows a song shows, used by both the app's table and report.csv: one per part in the order they were made, plus a
/// song row when no part explains the song's result. Song-level warnings appear once, on the song's first row.
/// </summary>
public static class ReportRows
{
    public static List<ReportRow> Of(FileReport file)
    {
        var rows = new List<ReportRow>();
        foreach (var part in file.Parts)
        {
            bool isFirstRow = rows.Count == 0;
            var warnings = isFirstRow ? [.. file.Warnings, .. part.Warnings] : part.Warnings;
            rows.Add(new ReportRow(file, part, part.Reason, warnings));
        }

        if (NeedsSongRow(file))
        {
            var warnings = rows.Count == 0 ? file.Warnings : [];
            rows.Add(new ReportRow(file, null, file.Reason, warnings));
        }

        return rows;
    }

    /// <summary>A song without parts (unreadable, skipped) or a failure that no part explains gets its own row.</summary>
    private static bool NeedsSongRow(FileReport file)
    {
        bool partsExplainFailure = file.Parts.Any(part => part.Status == FileStatus.Failed);
        return file.Parts.Count == 0 || (file.Status == FileStatus.Failed && !partsExplainFailure);
    }
}

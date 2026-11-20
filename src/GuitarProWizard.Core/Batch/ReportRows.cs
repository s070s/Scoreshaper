namespace GuitarProWizard.Core.Batch;

/// <summary>One row of the results: a part, or the song itself (Part is null).</summary>
public sealed record ReportRow(FileReport File, PartReport? Part, string Reason, IReadOnlyList<string> Warnings)
{
    /// <summary>How this row's "Done" ended: a sheet missing, notes to check, or nothing changed; Plain for any other status.</summary>
    public DoneKind DoneKind
    {
        get
        {
            // A Preview row that would be written ("Ready") is judged the same way as a written one.
            if ((Part?.Status ?? File.Status) is not (FileStatus.Success or FileStatus.Pending))
            {
                return DoneKind.Plain;
            }

            return Part?.SheetsMissing > 0 ? DoneKind.SheetMissing : UnchangedNote.KindOf(Warnings, File.Changes.Count > 0, File.Parts.Count);
        }
    }
}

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

    /// <summary>Songs that could not be made first, so they are never below the fold; every other song keeps its place.</summary>
    public static IEnumerable<FileReport> FailedFirst(IEnumerable<FileReport> files) =>
        files.OrderBy(file => file.Status == FileStatus.Failed ? 0 : 1);

    /// <summary>
    /// A song without parts (unreadable, skipped), a failure that no part explains, a stopped song, or a song with its
    /// own PDF (that file belongs to no part) gets its own row.
    /// </summary>
    private static bool NeedsSongRow(FileReport file)
    {
        bool partsExplainFailure = file.Parts.Any(part => part.Status == FileStatus.Failed);
        return file.Parts.Count == 0 || file.Status == FileStatus.Cancelled || (file.Status == FileStatus.Failed && !partsExplainFailure)
            || file.SongSheet.Length > 0;
    }
}

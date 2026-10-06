using System.Globalization;
using System.IO;
using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One row of the preview/result table: one part, or one file that has no parts.</summary>
public sealed class ResultRow
{
    private const string NoteSeparator = "; ";

    public string File { get; init; } = "";
    public string Part { get; init; } = "";
    public string OriginalBars { get; init; } = "";
    public string Section { get; init; } = "";
    public string CutReason { get; init; } = "";
    public string Patterns { get; init; } = "";
    public string RemovedDuplicates { get; init; } = "";
    public string SameAs { get; init; } = "";
    public string Tracks { get; init; } = "";
    public string Key { get; init; } = "";
    public string Level { get; init; } = "";
    public string FileNames { get; init; } = "";
    public string Status { get; init; } = "";
    public string Notes { get; init; } = "";

    /// <summary>The same rows as report.csv (see ReportRows), so song warnings and failures show in the app too.</summary>
    public static IEnumerable<ResultRow> FromFileReport(FileReport file) => ReportRows.Of(file).Select(FromRow);

    private static ResultRow FromRow(ReportRow row) => row.Part == null ? FromSong(row) : FromPart(row, row.Part);

    private static ResultRow FromSong(ReportRow row) => new()
    {
        File = DisplayName(row.File),
        Key = row.File.KeyText,
        Level = row.File.LevelText,
        Status = StatusText(row.File.Status),
        Notes = JoinNotes(row.Reason, [.. row.File.Changes, .. row.Warnings]),
    };

    private static ResultRow FromPart(ReportRow row, PartReport part) => new()
    {
        File = DisplayName(row.File),
        Part = part.PartNumber.ToString(CultureInfo.InvariantCulture),
        OriginalBars = part.OriginalBars,
        Section = part.Section,
        CutReason = part.BoundaryReason,
        Patterns = part.Patterns,
        RemovedDuplicates = part.RemovedDuplicates,
        SameAs = part.SameAs,
        Tracks = part.Tracks,
        Key = row.File.KeyText,
        Level = row.File.LevelText,
        FileNames = string.Join(", ", part.Outputs.Select(output => Path.GetFileName(output))),
        Status = StatusText(part.Status),
        Notes = JoinNotes(row.Reason, IsFirstPart(row, part) ? [.. row.File.Changes, .. row.Warnings] : row.Warnings),
    };

    /// <summary>The song's pitch changes are shown once, on its first part.</summary>
    private static bool IsFirstPart(ReportRow row, PartReport part) => row.File.Parts.Count > 0 && row.File.Parts[0] == part;

    /// <summary>Plain status words: "Ready" (Preview: would be written), "Done", "Failed", "Skipped", "Stopped".</summary>
    public static string StatusText(FileStatus status) => status switch
    {
        FileStatus.Pending => "Ready",
        FileStatus.Processing => "Working",
        FileStatus.Success => "Done",
        FileStatus.Cancelled => "Stopped",
        _ => status.ToString(),
    };

    private static string DisplayName(FileReport file)
    {
        if (file.RelativePath.Length > 0)
        {
            return file.RelativePath;
        }

        return Path.GetFileName(file.SourcePath);
    }

    private static string JoinNotes(string reason, IReadOnlyList<string> warnings)
    {
        var notes = new List<string>();
        if (reason.Length > 0)
        {
            notes.Add(reason);
        }

        notes.AddRange(warnings);
        return string.Join(NoteSeparator, notes);
    }
}

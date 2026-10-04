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
    public string FileNames { get; init; } = "";
    public string Status { get; init; } = "";
    public string Notes { get; init; } = "";

    /// <summary>The same rows as report.csv (see ReportRows), so song warnings and failures show in the app too.</summary>
    public static IEnumerable<ResultRow> FromFileReport(FileReport file) => ReportRows.Of(file).Select(FromRow);

    private static ResultRow FromRow(ReportRow row) => row.Part == null ? FromSong(row) : FromPart(row, row.Part);

    private static ResultRow FromSong(ReportRow row) => new()
    {
        File = DisplayName(row.File),
        Status = row.File.Status.ToString(),
        Notes = JoinNotes(row.Reason, row.Warnings),
    };

    private static ResultRow FromPart(ReportRow row, PartReport part) => new()
    {
        File = DisplayName(row.File),
        Part = part.PartNumber.ToString(),
        OriginalBars = part.OriginalBars,
        Section = part.Section,
        CutReason = part.BoundaryReason,
        Patterns = part.Patterns,
        RemovedDuplicates = part.RemovedDuplicates,
        SameAs = part.SameAs,
        Tracks = part.Tracks,
        FileNames = string.Join(", ", part.Outputs.Select(output => Path.GetFileName(output))),
        Status = part.Status.ToString(),
        Notes = JoinNotes(row.Reason, row.Warnings),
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

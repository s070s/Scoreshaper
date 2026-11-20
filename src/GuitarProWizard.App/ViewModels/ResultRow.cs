using System.Globalization;
using System.IO;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One row of the preview/result table: one part, or one file that has no parts.</summary>
public sealed class ResultRow
{
    private const string NoteSeparator = "; ";
    private const string SongRowText = "(song)";
    private const string FailedMark = "✗ ";
    private const string NameShortenedNote = "File name shortened to fit";

    /// <summary>The song's path inside the songs folder: the key of the row (the table shows SongName, its tooltip shows this).</summary>
    public string File { get; init; } = "";

    /// <summary>Only the song's file name, so songs in Artist\Album folders can be told apart at a glance.</summary>
    public string SongName => Path.GetFileName(File);

    public string Part { get; init; } = "";

    /// <summary>The instrument (family or track) when each gets its own files, otherwise "".</summary>
    public string Group { get; init; } = "";

    /// <summary>True for a row about the whole song (for example one that failed), not about one part.</summary>
    public bool IsSongRow { get; init; }

    /// <summary>
    /// The Part cell: the part's number ("Guitar · 3" when the output is per instrument), "(song)" for a row about the
    /// whole song, and no number for a part left out as a repeat (only written parts are numbered).
    /// </summary>
    public string PartText => IsSongRow ? SongRowText : PartLabel();

    private string PartLabel()
    {
        if (Part.Length == 0)
        {
            return Group;
        }

        return Group.Length > 0 ? $"{Group} · {Part}" : Part;
    }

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

    /// <summary>True for a failed row (its Status says so with a red cross, and its notes show in full).</summary>
    public bool IsFailed { get; init; }

    /// <summary>True for a "Done" row whose notes or missing sheet need a look (amber).</summary>
    public bool NeedsAttention { get; init; }
    public string Notes { get; init; } = "";

    /// <summary>The full paths of the files this row wrote (FileNames shows only their names); empty for a song row.</summary>
    public IReadOnlyList<string> OutputPaths { get; init; } = [];

    /// <summary>"" when Play can play this row, otherwise the plain reason (the Play button's tooltip).</summary>
    public string WhyNotPlayable { get; init; } = "";

    /// <summary>The name shown while the row plays, like "song.gp, part 2".</summary>
    public string PlayName => Part.Length > 0 ? $"{SongName}, part {Part}" : SongName;

    /// <summary>The same rows as report.csv (see ReportRows), so song warnings and failures show in the app too.</summary>
    public static IEnumerable<ResultRow> FromFileReport(FileReport file) => ReportRows.Of(file).Select(FromRow);

    private static ResultRow FromRow(ReportRow row) => row.Part == null ? FromSong(row) : FromPart(row, row.Part);

    private static ResultRow FromSong(ReportRow row) => new()
    {
        File = DisplayName(row.File),
        IsSongRow = true,
        Key = row.File.KeyText,
        Level = row.File.LevelText,
        Status = StatusText(row.File.Status, row.DoneKind),
        IsFailed = row.File.Status == FileStatus.Failed,
        NeedsAttention = NeedsAttentionOf(row.DoneKind),
        Notes = JoinNotes("", row.Reason, [.. row.File.Changes, .. row.Warnings]),
        WhyNotPlayable = PartPlayback.WhyNotPlayable(row.File.Status, []),
    };

    private static ResultRow FromPart(ReportRow row, PartReport part) => new()
    {
        File = DisplayName(row.File),
        // A part left out as a repeat has no number: only the parts that are written are numbered.
        Part = part.PartNumber > 0 ? part.PartNumber.ToString(CultureInfo.InvariantCulture) : "",
        Group = part.Group,
        OriginalBars = part.OriginalBars,
        Section = part.Section,
        CutReason = part.BoundaryReason,
        Patterns = part.Patterns,
        RemovedDuplicates = part.RemovedDuplicates,
        SameAs = part.SameAs,
        Tracks = part.Tracks,
        Key = row.File.KeyText,
        Level = row.File.LevelText,
        FileNames = ResultWords.FileNames(part.Outputs, TempoOf(row.File)),
        Status = StatusText(part.Status, row.DoneKind),
        IsFailed = part.Status == FileStatus.Failed,
        NeedsAttention = NeedsAttentionOf(row.DoneKind),
        Notes = JoinNotes(part.LeftOutSummary, row.Reason, WarningsWithNameNote(row, part)),
        OutputPaths = [.. part.Outputs],
        WhyNotPlayable = PartPlayback.WhyNotPlayable(part.Status, part.Outputs),
    };

    /// <summary>The song's one tempo, or 0 when it changes (a speed file's BPM would then only be right for part of it).</summary>
    private static int TempoOf(FileReport file) =>
        file.Facts is { } facts && facts.LowestTempo == facts.HighestTempo ? facts.MainTempo : 0;

    /// <summary>The part's warnings (and the song's pitch changes on its first part), then the note about a shortened file name.</summary>
    private static IReadOnlyList<string> WarningsWithNameNote(ReportRow row, PartReport part)
    {
        IEnumerable<string> notes = IsFirstPart(row, part) ? [.. row.File.Changes, .. row.Warnings] : row.Warnings;
        return part.NameShortened ? [.. notes, NameShortenedNote] : [.. notes];
    }

    /// <summary>The song's pitch changes are shown once, on its first part.</summary>
    private static bool IsFirstPart(ReportRow row, PartReport part) => row.File.Parts.Count > 0 && row.File.Parts[0] == part;

    private static bool NeedsAttentionOf(DoneKind doneKind) => doneKind is DoneKind.Check or DoneKind.SheetMissing;

    /// <summary>
    /// Plain status words: "Ready" (Preview: would be written), "Done" (also "Done, check", "Done, unchanged",
    /// "Done, sheet missing"), "✗ Failed", "Skipped", "Stopped".
    /// </summary>
    public static string StatusText(FileStatus status, DoneKind doneKind = DoneKind.Plain)
    {
        string word = StatusWords.Of(status, doneKind);
        return status == FileStatus.Failed ? FailedMark + word : word;
    }

    private static string DisplayName(FileReport file)
    {
        if (file.RelativePath.Length > 0)
        {
            return file.RelativePath;
        }

        return Path.GetFileName(file.SourcePath);
    }

    /// <summary>The notes in reading order: what was left out first, then why the row is as it is, then the warnings.</summary>
    private static string JoinNotes(string leftOut, string reason, IReadOnlyList<string> warnings)
    {
        var notes = new List<string>();
        if (leftOut.Length > 0)
        {
            notes.Add(leftOut);
        }

        if (reason.Length > 0)
        {
            notes.Add(reason);
        }

        notes.AddRange(warnings);
        return string.Join(NoteSeparator, notes);
    }
}

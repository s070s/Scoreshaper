using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One label and value of the details strip.</summary>
public sealed record DetailLine(string Label, string Value)
{
    /// <summary>What a screen reader reads for the line.</summary>
    public override string ToString() => $"{Label}: {Value}";
}

/// <summary>
/// One row of the results table: a song row (the header of its parts, which can be opened and closed) or one part of a song.
/// A song that has no parts (failed, skipped) is only its song row.
/// </summary>
public sealed partial class ResultRow : ObservableObject, IResultRow
{
    private const string NoteSeparator = "; ";
    private const string NameShortenedNote = "File name shortened to fit";
    private const string OpenTheSongText = "Open the song and select a part to hear it.";

    /// <summary>The song's path inside the songs folder: the key of the row (the table shows SongName, its tooltip shows this).</summary>
    public string File { get; init; } = "";

    /// <summary>Only the song's file name, so songs in Artist\Album folders can be told apart at a glance.</summary>
    public string SongName => Path.GetFileName(File);

    public string Part { get; init; } = "";

    /// <summary>The instrument (family or track) when each gets its own files, otherwise "".</summary>
    public string Group { get; init; } = "";

    /// <summary>True for the row of a whole song: it holds the song's key and level and opens and closes its parts.</summary>
    public bool IsSongRow { get; init; }

    /// <summary>How many part rows follow a song row (0 for a song that has none).</summary>
    public int PartCount { get; init; }

    /// <summary>True for a song row that has part rows under it, so it shows the arrow.</summary>
    public bool HasParts => IsSongRow && PartCount > 0;

    /// <summary>True for a song that was skipped, or a part that was left out: the Skipped chip lists it.</summary>
    public bool IsSkipped { get; init; }

    /// <summary>On a part row: its whole song was left out.</summary>
    public bool IsSongSkipped { get; init; }

    /// <summary>Whether the parts of this song row are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RowName))]
    private bool isExpanded;

    /// <summary>True while this row's sound plays: its icon is Pause.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayGlyph), nameof(PlayButtonName))]
    private bool isPlaying;

    private const string PlayIcon = "";
    private const string PauseIcon = "";

    public string PlayGlyph => IsPlaying ? PauseIcon : PlayIcon;

    /// <summary>The screen-reader name of the row's play icon.</summary>
    public string PlayButtonName => $"{(IsPlaying ? "Pause" : "Play")} {PlayName}";

    /// <summary>True for a part row that can be played (it has a play icon).</summary>
    public bool CanPlay => !IsSongRow && WhyNotPlayable.Length == 0;

    /// <summary>
    /// The first cell: the song's name on a song row; on a part row the part's number ("Guitar · 3" when the output is per
    /// instrument), and no number for a part left out as a repeat (only written parts are numbered).
    /// </summary>
    public string PartText => IsSongRow ? SongName : PartLabel();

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

    /// <summary>The Section cell: "5 parts" on a song row that has parts, the plain reason on one that has none, else the section.</summary>
    public string SectionText
    {
        get
        {
            // The plain reason of a failed row comes first: it is what the buyer needs to see.
            if (IsFailed && Notes.Length > 0)
            {
                return Notes;
            }

            if (!IsSongRow)
            {
                return Section;
            }

            if (PartCount == 0)
            {
                return Notes;
            }

            return SkipReason.Length > 0 ? ResultWords.SkippedSongParts(PartCount, SkipReason) : ResultWords.Parts(PartCount);
        }
    }

    /// <summary>On a song row: why the whole song was left out, or "".</summary>
    public string SkipReason { get; init; } = "";

    public string CutReason { get; init; } = "";
    public string Patterns { get; init; } = "";
    public string RemovedDuplicates { get; init; } = "";
    public string SameAs { get; init; } = "";
    public string Tracks { get; init; } = "";
    public string Key { get; init; } = "";
    public string Level { get; init; } = "";
    public string FileNames { get; init; } = "";

    /// <summary>The status word ("Done", "Done, check", "Failed", "Skipped", "Stopped", "Ready"); "" on a song row whose parts say it.</summary>
    public string Status { get; init; } = "";

    /// <summary>The colour of the status pill (None = no pill).</summary>
    public StatusPillKind PillKind { get; init; } = StatusPillKind.None;

    /// <summary>True for a failed row (its Status says so with a red cross, and its notes show in full).</summary>
    public bool IsFailed { get; init; }

    /// <summary>True for a "Done" row whose notes or missing sheet need a look (amber).</summary>
    public bool NeedsAttention { get; init; }
    public string Notes { get; init; } = "";

    /// <summary>What a screen reader adds to the row's name: what there is to check, or why it failed.</summary>
    public string SpokenHelp => SpokenLines.Join(Notes.Split(NoteSeparator, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The full paths of the files this row wrote (FileNames shows only their names); empty for a song row.</summary>
    public IReadOnlyList<string> OutputPaths { get; init; } = [];

    /// <summary>The status of the song or part as the run left it (the words in Status are made from it); dragging needs it.</summary>
    public FileStatus FileState { get; init; }

    /// <summary>True for a row that can be dragged out (its drag handle shows): a written song with parts, or a part with a music file.</summary>
    public bool CanDrag => HasParts ? FileState == FileStatus.Success : PartPlayback.WhyNotPlayable(FileState, OutputPaths).Length == 0;

    /// <summary>True for the row the "New: drag parts out" tip points at: its drag handle shows while the tip does.</summary>
    [ObservableProperty]
    private bool isDragTipTarget;

    /// <summary>The song's file and its path inside the songs folder; dragging a song row makes the MIDI of the whole song from them.</summary>
    public string SourcePath { get; init; } = "";
    public string RelativePath { get; init; } = "";

    /// <summary>The run that made the row; null while that run still goes on.</summary>
    public DragJob? DragJob { get; init; }

    /// <summary>The part's number in its song (0 on a song row and on a part left out as a repeat); a joined file is named from the numbers.</summary>
    public int PartNumber { get; init; }

    /// <summary>The row as dragging sees it: a song row stands for its whole song, a part row for its status, the files it wrote and its number.</summary>
    public DragRow ToDragRow()
    {
        DragRow row = IsSongRow
            ? DragRow.ForSong(FileState, SourcePath, RelativePath)
            : new DragRow(FileState, OutputPaths, SourcePath, RelativePath, PartNumber);
        return row with { Job = DragJob };
    }

    /// <summary>"" when Play can play this row, otherwise the plain reason (the Play button's tooltip).</summary>
    public string WhyNotPlayable { get; init; } = "";

    /// <summary>The name shown while the row plays, like "song.gp, part Guitar · 3": the part as its first cell shows it.</summary>
    public string PlayName => IsSongRow || PartText.Length == 0 ? SongName : $"{SongName}, part {PartText}";

    /// <summary>The second line of the Now playing bar: the part and its section, or how many parts a song has.</summary>
    public string NowPlayingDetail
    {
        get
        {
            if (IsSongRow)
            {
                return PartCount > 0 ? ResultWords.Parts(PartCount) : Status;
            }

            string part = PartText.Length > 0 ? $"Part {PartText}" : "Part left out";
            return Section.Length > 0 ? $"{part} · {Section}" : part;
        }
    }

    private ResultLine? line;

    /// <summary>
    /// The row as the search box and the chips see it: the song's name, and what the page and the folder call the part. Made once, as
    /// nothing it is made from changes.
    /// </summary>
    public ResultLine ToLine() => line ??= new(SongName, IsSongRow ? "" : SearchText(), IsSongRow, IsFailed, IsSkipped, IsSongSkipped, PartNumber);

    private string SearchText()
    {
        string number = Part.Length > 0 ? $"Part {Part}" : "";
        return $"{number} {PartText} {Section} {FileNames}".Trim();
    }

    /// <summary>The other columns of the row for the details strip; a value that is empty is left out.</summary>
    public IReadOnlyList<DetailLine> Details() =>
        new DetailLine[]
        {
            new("Notes", Notes),
            new("New files", FileNames),
            new("Cut at", CutReason),
            new("Repeats", Patterns),
            new("Left-out repeats", RemovedDuplicates),
            new("Same as", SameAs),
            new("Tracks", Tracks),
        }.Where(line => line.Value.Length > 0).ToList();

    /// <summary>The name a screen reader reads for the row; a song row also says whether its parts are shown.</summary>
    public string RowName
    {
        get
        {
            // The Key and Level columns cannot be reached with the arrow keys, so a song row says them in its name.
            string name = IsSongRow ? ToString() + SpokenRows.KeyAndLevel(Key, Level) : ToString();
            return HasParts ? $"{name}, {(IsExpanded ? "open" : "closed")}" : name;
        }
    }

    /// <summary>The name a screen reader reads for the row (without the open or closed word).</summary>
    public override string ToString()
    {
        if (IsSongRow)
        {
            string parts = PartCount > 0 ? $", {ResultWords.Parts(PartCount)}" : "";
            string status = Status.Length > 0 ? $", {Status}" : "";
            return $"{SongName}{parts}{status}";
        }

        string bars = OriginalBars.Length > 0 ? GuitarProWizard.Core.Music.BarRanges.InWords(OriginalBars) : "";
        return SpokenRows.Part(PlayName, Section, bars, Status);
    }

    /// <summary>The song row of each song, then its part rows, in the order of report.csv (see ReportRows), so warnings and failures show in the app too.</summary>
    public static IEnumerable<ResultRow> FromFileReport(FileReport file)
    {
        var rows = ReportRows.Of(file);
        var partRows = rows.Where(row => row.Part != null).ToList();
        ReportRow? songRow = rows.FirstOrDefault(row => row.Part == null);
        yield return SongRowOf(file, songRow, partRows.Count);
        foreach (ReportRow row in partRows)
        {
            yield return FromPart(row, row.Part!);
        }
    }

    /// <summary>The song row shows the song's own status only when the parts below it do not say it (failed, skipped, stopped, notes to check).</summary>
    private static ResultRow SongRowOf(FileReport file, ReportRow? songRow, int partCount)
    {
        DoneKind doneKind = file.DoneKind;
        // The parts below a song row say "Done"; a song without parts (a catalog run) says it itself.
        bool isPlainDone = file.Status is FileStatus.Success or FileStatus.Pending && doneKind == DoneKind.Plain && partCount > 0;
        string reason = songRow?.Reason ?? file.Reason;
        return new ResultRow
        {
            File = DisplayName(file),
            IsSongRow = true,
            DragJob = file.DragJob,
            SourcePath = file.SourcePath,
            RelativePath = file.RelativePath,
            FileState = file.Status,
            PartCount = partCount,
            SkipReason = file.Status == FileStatus.Skipped ? file.Reason : "",
            Key = file.KeyText,
            Level = file.LevelText,
            // The song's own PDF (One PDF per song) belongs to no part, so it is named on the song row.
            FileNames = file.SongSheet.Length > 0 ? ResultWords.FileNames([file.SongSheet], new Dictionary<string, int>(), 0) : "",
            Status = isPlainDone ? "" : StatusWords.OfSong(file),
            PillKind = isPlainDone ? StatusPillKind.None : ResultFilter.PillOf(file.Status, doneKind),
            IsFailed = file.Status == FileStatus.Failed,
            IsSkipped = file.Status == FileStatus.Skipped,
            NeedsAttention = NeedsAttentionOf(doneKind),
            Notes = JoinNotes("", reason, [.. file.Changes, .. (songRow?.Warnings ?? [])]),
            WhyNotPlayable = partCount > 0 ? OpenTheSongText : PartPlayback.WhyNotPlayable(file.Status, []),
            // A song that failed and has parts shows them at once, so the part that failed is in view.
            IsExpanded = file.Status == FileStatus.Failed && partCount > 0,
        };
    }

    private static ResultRow FromPart(ReportRow row, PartReport part) => new()
    {
        File = DisplayName(row.File),
        DragJob = row.File.DragJob,
        SourcePath = row.File.SourcePath,
        RelativePath = row.File.RelativePath,
        PartNumber = part.PartNumber,
        // A part left out as a repeat has no number: only the parts that are written are numbered.
        FileState = part.Status,
        Part = part.PartNumber > 0 ? part.PartNumber.ToString(CultureInfo.InvariantCulture) : "",
        Group = part.Group,
        OriginalBars = part.OriginalBars,
        Section = part.Section,
        CutReason = part.BoundaryReason,
        Patterns = part.Patterns,
        RemovedDuplicates = part.RemovedDuplicates,
        SameAs = part.SameAs,
        Tracks = part.Tracks,
        Key = "",
        Level = "",
        FileNames = ResultWords.FileNames(part.Outputs, part.OutputSpeeds, TempoOf(row.File)),
        Status = StatusText(part.Status, row.DoneKind),
        PillKind = ResultFilter.PillOf(part.Status, row.DoneKind),
        IsFailed = part.Status == FileStatus.Failed,
        IsSkipped = part.Status == FileStatus.Skipped,
        IsSongSkipped = row.File.Status == FileStatus.Skipped,
        NeedsAttention = NeedsAttentionOf(row.DoneKind),
        Notes = JoinNotes(part.LeftOutSummary, row.Reason, WarningsWithNameNote(row, part)),
        OutputPaths = PartPlayback.FilesOf(part),
        WhyNotPlayable = PartPlayback.WhyNotPlayable(part.Status, PartPlayback.FilesOf(part)),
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
    /// "Done, sheet missing"), "Failed", "Skipped", "Stopped". The icon beside the word says it with a symbol.
    /// </summary>
    public static string StatusText(FileStatus status, DoneKind doneKind = DoneKind.Plain) => StatusWords.Of(status, doneKind);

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

using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// One row of the results table, as far as dragging needs it. A part row also names its song file and its part number (the name of a
/// joined file uses them); a song row (<see cref="ForSong"/>) stands for the whole song.
/// </summary>
public sealed record DragRow(FileStatus Status, IReadOnlyList<string> Outputs, string SourcePath = "", string RelativePath = "", int PartNumber = 0)
{
    public bool IsSong { get; init; }

    /// <summary>The run that made this row; null takes the job of the whole drag (the newest run).</summary>
    public DragJob? Job { get; init; }

    public static DragRow ForSong(FileStatus status, string sourcePath, string relativePath) =>
        new(status, [], sourcePath, relativePath) { IsSong = true };
}

/// <summary>The bytes of a joined file and where it goes: <paramref name="Tail"/> ends its name and is never cut off.</summary>
internal sealed record PendingJoin(string Folder, string Name, string Tail, byte[] Bytes, int PartCount);

/// <summary>The MIDI files to drag for a selection, and a one-line notice about the rows that had none.</summary>
public sealed class DragList
{
    public IReadOnlyList<string> Paths { get; init; } = [];
    public int LeftOutCount { get; init; }

    /// <summary>"" when no row was left out.</summary>
    public string LeftOutText { get; init; } = "";

    /// <summary>The joined file of several parts, made ready but not written: only a drag or a copy writes it.</summary>
    internal PendingJoin? Pending { get; init; }

    /// <summary>Why each left out row was left out.</summary>
    internal IReadOnlyList<string> Reasons { get; init; } = [];

    /// <summary>True when a drag of this list has a file to give.</summary>
    public bool HasFiles => Paths.Count > 0 || Pending is not null;

    /// <summary>The list with its joined file written; a list that waits for none is handed back as it is.</summary>
    public DragList WithJoinedFile() => Pending is null ? this : DragSelection.WriteJoined(this, Pending);

    /// <summary>The write time of every file a row could be made from, as it was when the list was made.</summary>
    internal IReadOnlyDictionary<string, DateTime> SourceTimes { get; init; } = new Dictionary<string, DateTime>();

    /// <summary>False when a file of the list is gone, or a file it was made from was written or deleted since.</summary>
    public bool StillFits() =>
        Paths.All(File.Exists) && SourceTimes.All(source => File.GetLastWriteTimeUtc(source.Key) == source.Value);
}

/// <summary>
/// The MIDI file to drag into a music program for one part: the MIDI the run saved, or one made from the part's Guitar Pro
/// file in the "MIDI for dragging" folder inside the save folder. Nothing is written anywhere else and nothing is deleted.
/// </summary>
public static class DragMidi
{
    public const string FolderName = "MIDI for dragging";

    private const string ProblemStart = "This part cannot be dragged: ";

    // Windows paths longer than this fail in many programs; the temporary ".saving" name must fit too.
    internal const int LongestPath = 259;

    /// <summary>True for a path that many programs cannot open.</summary>
    internal static bool IsTooLong(string path) => Path.GetFullPath(path).Length > LongestPath;

    /// <summary>Finds or makes the MIDI of one part. Problem is a short plain sentence when the part cannot be dragged.</summary>
    public static bool TryGetFile(IReadOnlyList<string> outputs, string saveFolder, out string? midiPath, out string problem)
    {
        midiPath = null;
        problem = "";
        string? chosen = PartPlayback.ChooseFile(outputs);
        if (chosen == null)
        {
            problem = ProblemStart + (outputs.Any(PartPlayback.IsMusicFile) ? "its file is not there any more." : "it has no MIDI or Guitar Pro file.");
            return false;
        }

        // The saved MIDI is dragged as it is: no copy, nothing written.
        if (PartPlayback.IsMidi(chosen))
        {
            midiPath = chosen;
            return true;
        }

        try
        {
            return TryMakeMidi(chosen, saveFolder, out midiPath, out problem);
        }
        catch (Exception error)
        {
            // Any reader, writer or disk failure means this one part cannot be dragged; the window shows the sentence, never a crash.
            midiPath = null;
            problem = ProblemStart + ErrorText.Reason(error, ErrorText.TryAgainOrSupport);
            return false;
        }
    }

    /// <summary>
    /// The files to drag for the rows in table order, each part once, and one sentence about the rows left out. Rows that
    /// were not saved, and parts whose MIDI cannot be made, are left out.
    /// </summary>
    public static DragList Collect(IEnumerable<DragRow> rows, string saveFolder)
    {
        var paths = new List<string>();
        var reasons = new List<string>();
        foreach (var row in rows)
        {
            string reason = FindReason(row, saveFolder, out string? midiPath);
            if (reason.Length > 0)
            {
                reasons.Add(reason);
            }
            else if (!paths.Contains(midiPath!, StringComparer.OrdinalIgnoreCase))
            {
                paths.Add(midiPath!);
            }
        }

        return new DragList { Paths = paths, LeftOutCount = reasons.Count, LeftOutText = LeftOutSentence(reasons) };
    }

    /// <summary>"" when the row has a file to drag (then midiPath is set), otherwise why not.</summary>
    internal static string FindReason(DragRow row, string saveFolder, out string? midiPath)
    {
        midiPath = null;
        string notSaved = row.Status == FileStatus.Pending ? "This part is only planned, so there is no file yet." : PartPlayback.WhyNotPlayable(row.Status, row.Outputs);
        if (notSaved.Length > 0)
        {
            return notSaved;
        }

        return TryGetFile(row.Outputs, saveFolder, out midiPath, out string problem) ? "" : problem;
    }

    internal static string LeftOutSentence(List<string> reasons)
    {
        if (reasons.Count == 0)
        {
            return "";
        }

        string lowerReason = char.ToLowerInvariant(reasons[0][0]) + reasons[0][1..];
        if (reasons.Count == 1)
        {
            return $"1 row was left out: {lowerReason}";
        }

        bool sameReason = reasons.All(reason => reason == reasons[0]);
        return sameReason
            ? $"{reasons.Count} rows were left out: {lowerReason}"
            : $"{reasons.Count} rows were left out for different reasons; the first: {lowerReason}";
    }

    private static bool TryMakeMidi(string guitarProPath, string saveFolder, out string? midiPath, out string problem)
    {
        midiPath = null;
        problem = "";
        if (string.IsNullOrWhiteSpace(saveFolder) || !Directory.Exists(saveFolder))
        {
            problem = ProblemStart + "the save folder is not there.";
            return false;
        }

        string target = TargetPath(guitarProPath, saveFolder);
        if (target.Length == 0)
        {
            problem = ProblemStart + "its file is not inside the save folder.";
            return false;
        }

        if ((target + SafeFile.TemporaryEnding).Length > LongestPath)
        {
            problem = ProblemStart + $"the path of its MIDI file would be longer than {LongestPath} characters.";
            return false;
        }

        // A MIDI made from this very part is the part's MIDI already: a music program that links to it keeps working.
        DateTime partWritten = File.GetLastWriteTimeUtc(guitarProPath);
        if (DragFileTime.IsMadeFrom(target, partWritten))
        {
            midiPath = target;
            return true;
        }

        byte[] midi = MidiWriter.ToBytes(ScoreReader.LoadFile(guitarProPath));
        string check = OutputValidator.CheckMidi(midi);
        if (check.Length > 0)
        {
            problem = ProblemStart + check;
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        SafeFile.WriteAllBytes(target, midi);
        DragFileTime.Tie(target, partWritten);
        midiPath = target;
        return true;
    }

    /// <summary>The MIDI path for a Guitar Pro file, mirroring its subfolders; "" when the file is not inside the save folder.</summary>
    private static string TargetPath(string guitarProPath, string saveFolder)
    {
        string fullSaveFolder = Path.GetFullPath(saveFolder);
        string guitarProFolder = Path.GetDirectoryName(Path.GetFullPath(guitarProPath)) ?? "";
        if (!SourceScanner.IsSameOrInside(guitarProFolder, fullSaveFolder))
        {
            return "";
        }

        string mirroredFolder = Path.GetRelativePath(fullSaveFolder, guitarProFolder);
        string fileName = Path.GetFileNameWithoutExtension(guitarProPath) + MidiWriter.Extension;
        return Path.GetFullPath(Path.Combine(fullSaveFolder, FolderName, mirroredFolder, fileName));
    }
}

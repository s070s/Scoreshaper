using System.Globalization;
using System.Text.RegularExpressions;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// Plain sentences about the size of a run: how many files Process will write (from a Preview), the question before a
/// very large run, and the note that "Every N beats" left cuts out to keep held notes whole.
/// </summary>
public static partial class RunSizeNotices
{
    /// <summary>Process asks before writing more files than this.</summary>
    public const int AskAboveFiles = 2000;

    [GeneratedRegex(@"(\d+) (?:" + BeatChunker.LeftOutCutsText + "|" + BeatChunker.LeftOutOneCutText + ")")]
    private static partial Regex LeftOutCutsPattern();

    /// <summary>
    /// The new files a Preview plans: the names Process would use, without the ones that exist and are skipped. In the Demo the
    /// Preview has already left the songs past the limit out of the plan.
    /// </summary>
    public static int CountFilesToWrite(BatchResult preview) => preview.Files.Sum(PlannedFilesOf);

    /// <summary>The first sentence of the card after a Preview; a stopped Preview has planned only some of the songs.</summary>
    public static string PlanNotice(bool wasStopped, bool isCatalogOnly = false) =>
        $"This is {(wasStopped ? "only a part of the plan" : "the plan")}. Nothing was written. Press Process to make the {(isCatalogOnly ? "catalogue" : "files")}.";

    /// <summary>The notice of a run or Preview the person stopped.</summary>
    public static string StoppedNotice(BatchResult result, bool previewOnly) => previewOnly
        ? $"Preview stopped by you: {string.Join(", ", StoppedSongs(result, "looked at"))}. Nothing was written."
        : $"Stopped by you: {string.Join(", ", StoppedSongs(result, "written"))}. Finished files are kept.";

    /// <summary>How many songs were stopped in the middle, begun without a file, and not started.</summary>
    /// <param name="done">What happens to a song in this run: "written", or "looked at" in a Preview.</param>
    public static List<string> StoppedSongs(BatchResult result, string done)
    {
        int partly = result.PartlyWritten;
        int notStarted = result.Files.Count(file => file.Status == FileStatus.Cancelled && file.NeverBegun);
        int begunOnly = result.Cancelled - partly - notStarted;
        var sentences = new List<string>();
        if (partly > 0)
        {
            string songs = partly == 1 ? "1 song is" : $"{partly} songs are";
            sentences.Add($"{songs} only partly {done}");
        }

        if (begunOnly > 0)
        {
            string songs = begunOnly == 1 ? "1 song was" : $"{begunOnly} songs were";
            sentences.Add($"{songs} begun, but nothing was {done}");
        }

        if (notStarted > 0)
        {
            string songs = notStarted == 1 ? "1 song was" : $"{notStarted} songs were";
            sentences.Add($"{songs} not started");
        }

        return sentences;
    }

    /// <summary>"Process will write 3,180 files (5 songs, 1,590 parts)."; "about" in the Demo; "" when nothing would be written.</summary>
    public static string FileCountLine(BatchResult preview, int? songLimit = null)
    {
        int files = CountFilesToWrite(preview);
        if (files == 0)
        {
            return "";
        }

        if (preview.WasCancelled)
        {
            // The songs that were not reached are in no plan, so the number is only the least Process will write.
            int looked = preview.Files.Count(file => file.Status != FileStatus.Cancelled);
            return $"Process will write at least {Count(files, "file")}: the Preview was stopped after {looked.ToString("N0", CultureInfo.InvariantCulture)} of {Count(preview.Files.Count, "song")}.";
        }

        var songsToWrite = preview.Files.Where(file => PlannedFilesOf(file) > 0).ToList();
        int songs = songsToWrite.Count;
        int parts = songsToWrite.Sum(file => file.Parts.Count(part => PlannedFilesOf(part) > 0));
        string about = songLimit == null ? "" : "about ";
        // A song whose PDF is the only new file has no part to count.
        string partsText = parts == 0 ? "" : $", {Count(parts, "part")}";
        return $"Process will write {about}{Count(files, "file")} ({Count(songs, "song")}{partsText}).";
    }

    /// <summary>
    /// What a dry run of the command line says before its notices: each song that would be skipped, with its reason, then how many files would
    /// be written. Songs that wait for a key get their own lines.
    /// </summary>
    public static List<string> DryRunLines(BatchResult preview, int? songLimit = null)
    {
        var waiting = preview.SongsNeedingKeyChoice.ToHashSet();
        var lines = preview.Files
            .Where(file => file.Status == FileStatus.Skipped && !waiting.Contains(file))
            .Select(file => $"  Skipped: {file.RelativePath} — {file.Reason}")
            .ToList();
        string files = FileCountLine(preview, songLimit);
        lines.Add(files.Length > 0 ? files : "No song files would be written.");
        return lines;
    }

    /// <summary>The question in the middle of a run that reaches the limit without a Preview having shown it.</summary>
    public static string MidRunAskText(int filesWritten, string saveFolder) =>
        $"This run has written {Count(filesWritten, "file")} and would write more into {saveFolder}.{Environment.NewLine}{Environment.NewLine}Continue?";

    public static string StoppedLine(int filesWritten) =>
        $"You stopped the run before it wrote more files: {Count(filesWritten, "file")} {(filesWritten == 1 ? "was" : "were")} written, the rest was not.";

    public static string AskText(int fileCount, string saveFolder) =>
        $"This will write {Count(fileCount, "file")} into {saveFolder}.{Environment.NewLine}{Environment.NewLine}Continue?";

    /// <summary>
    /// "Every N beats" never cuts a held note, so some cuts are left out and those parts are longer; each song says so in
    /// its Notes, and this is the one sentence for the whole run. "" when no cut was left out.
    /// </summary>
    public static string HeldNoteLine(BatchResult result)
    {
        int songs = 0;
        int cuts = 0;
        foreach (var file in result.Files)
        {
            int songCuts = file.Warnings.Sum(CutsLeftOutIn);
            songs += songCuts > 0 ? 1 : 0;
            cuts += songCuts;
        }

        if (cuts == 0)
        {
            return "";
        }

        return $"Held notes inside a bar are not cut: {Count(cuts, "cut")} in {Count(songs, "song")} {(cuts == 1 ? "was" : "were")} left out, so those parts are longer than the beats you asked for.";
    }

    private static int CutsLeftOutIn(string warning)
    {
        Match match = LeftOutCutsPattern().Match(warning);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
    }

    private static int PlannedFilesOf(FileReport file) =>
        file.Status == FileStatus.Failed ? 0 : file.Parts.Sum(PlannedFilesOf) + (file.HasNewSongSheet ? 1 : 0);

    // A preview part with something to write is Pending; a skipped name is only a file name, a planned one is a full path.
    private static int PlannedFilesOf(PartReport part) =>
        part.Status == FileStatus.Pending ? part.Outputs.Count(Path.IsPathRooted) : 0;

    private static string Count(int number, string word) =>
        $"{number.ToString("N0", CultureInfo.InvariantCulture)} {word}{(number == 1 ? "" : "s")}";
}

using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Export;

/// <summary>What "Delete results" would remove. Problem is "" when cleaning is allowed.</summary>
public sealed class CleanPlan
{
    public string Folder { get; init; } = "";
    public List<string> Files { get; } = [];

    /// <summary>The files inside the _reports folder.</summary>
    public List<string> ReportFiles { get; } = [];
    public bool HasReports { get; set; }
    public string Problem { get; set; } = "";

    /// <summary>Every file that will be moved: the planned files and the report files.</summary>
    public int TotalFiles => Files.Count + ReportFiles.Count;

    /// <summary>False on a network drive, USB stick or memory card: the files cannot go to the Recycle Bin and would be deleted for good.</summary>
    public bool HasRecycleBin { get; set; } = true;

    public int GuitarProCount { get; set; }
    public int MidiCount { get; set; }
    public int PdfCount { get; set; }
    public int UnfinishedCount { get; set; }

    /// <summary>The question asked before anything is removed; it names every kind of file that goes.</summary>
    public string Question()
    {
        string reportsText = HasReports ? " and the reports" : "";
        string what = Files.Count == 0 ? "the reports" : $"{FilesText()}{reportsText}";
        if (!HasRecycleBin)
        {
            return $"Delete {what} for good?\n\nThe save folder is on a drive with no Recycle Bin (a network drive, a USB stick or a memory card), " +
                $"so they cannot be brought back.\n\n{Folder}";
        }

        return $"Move {what} to the Recycle Bin?\n\n{Folder}\n\nOther files in that folder are kept. You can bring the moved files back from the Recycle Bin.";
    }

    /// <summary>The text of the question's main button: "Move 20 files", "Move the reports" or, with no Recycle Bin, "Delete 20 files".</summary>
    public string ActionText()
    {
        string verb = HasRecycleBin ? "Move" : "Delete";
        if (Files.Count == 0)
        {
            return $"{verb} the reports";
        }

        string noun = Files.Count == 1 ? "file" : "files";
        return $"{verb} {Files.Count} {noun}";
    }

    /// <summary>"124 files (Guitar Pro, MIDI, PDF)" or "1 file (PDF)".</summary>
    private string FilesText()
    {
        string noun = Files.Count == 1 ? "file" : "files";
        return $"{Files.Count} {noun} ({string.Join(", ", KindNames())})";
    }

    private IEnumerable<string> KindNames()
    {
        if (GuitarProCount > 0)
        {
            yield return "Guitar Pro";
        }

        if (MidiCount > 0)
        {
            yield return "MIDI";
        }

        if (PdfCount > 0)
        {
            yield return "PDF";
        }

        if (UnfinishedCount > 0)
        {
            yield return "unfinished";
        }
    }
}

/// <summary>
/// A file Delete results put in the Recycle Bin: where it was, and the world time before and after the call that moved it (Undo finds it in the
/// bin by both).
/// </summary>
public sealed record MovedFile(string Path, DateTime MovedAt, DateTime MovedUntil);

/// <summary>What "Delete results" did: files moved to the Recycle Bin (or deleted for good where there is none) and files left in place.</summary>
public sealed class CleanResult
{
    public int Removed { get; set; }
    public bool DeletedForGood { get; set; }

    /// <summary>The files now in the Recycle Bin; empty when they were deleted for good.</summary>
    public List<MovedFile> Moved { get; } = [];

    /// <summary>True when the musician stopped it: the files not yet reached are still in the save folder.</summary>
    public bool WasStopped { get; set; }

    /// <summary>Files that stayed in the save folder, each with the reason (a file open in another program, for example).</summary>
    public List<(string File, string Reason)> NotMoved { get; } = [];
}

/// <summary>
/// Moves what this app writes into the output folder to the Recycle Bin: Guitar Pro (.gp), MIDI (.mid) and PDF sheet (.pdf)
/// files, unfinished temporary files and the files of the _reports folder. Other files are kept; folders left empty are removed.
/// </summary>
public static class OutputCleaner
{
    /// <summary>Files handed to Windows in one Recycle Bin call.</summary>
    private const int FilesPerCall = 200;

    private static readonly string[] OutputExtensions = [GuitarProWriter.Extension, MidiWriter.Extension, Sheets.SheetWriter.Extension, PartWriter.TemporarySuffix];

    public static CleanPlan Plan(string outputFolder, string inputFolder)
    {
        var plan = new CleanPlan { Folder = outputFolder };
        plan.Problem = FindProblem(outputFolder, inputFolder);
        if (plan.Problem.Length > 0)
        {
            return plan;
        }

        plan.HasRecycleBin = RecycleBin.HasRecycleBin(outputFolder);
        foreach (string file in Directory.EnumerateFiles(outputFolder, "*", SearchOption.AllDirectories))
        {
            if (IsReportFile(outputFolder, file))
            {
                plan.HasReports = true;
                plan.ReportFiles.Add(file);
                continue;
            }

            string extension = Path.GetExtension(file);
            if (OutputExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                plan.Files.Add(file);
                CountKind(plan, extension);
            }
        }

        return plan;
    }

    private static void CountKind(CleanPlan plan, string extension)
    {
        if (extension.Equals(GuitarProWriter.Extension, StringComparison.OrdinalIgnoreCase))
        {
            plan.GuitarProCount++;
        }
        else if (extension.Equals(MidiWriter.Extension, StringComparison.OrdinalIgnoreCase))
        {
            plan.MidiCount++;
        }
        else if (extension.Equals(Sheets.SheetWriter.Extension, StringComparison.OrdinalIgnoreCase))
        {
            plan.PdfCount++;
        }
        else
        {
            plan.UnfinishedCount++;
        }
    }

    /// <summary>
    /// Moves the planned files and the report files to the Recycle Bin (deletes them for good on a drive that has none, which
    /// the question said first), then removes empty folders. A file that cannot be moved stays and is named in the result.
    /// </summary>
    /// <param name="moveMany">Moves a group of files at once; returns "" when all were moved, otherwise why not. Null = the real Recycle Bin (tests pass their own).</param>
    /// <param name="moveOne">Moves one file; used again for each file of a group that failed, so a locked file is named. Null = the real Recycle Bin.</param>
    /// <param name="progress">Told how many files are done after each group: the Recycle Bin needs tens of milliseconds per call.</param>
    /// <param name="cancellationToken">Stops before the next group; the files not yet reached stay in the folder.</param>
    /// <param name="clock">Tells when each call was made. Null = the clock of the PC (tests move their own).</param>
    public static CleanResult Clean(
        CleanPlan plan, Func<IReadOnlyList<string>, string>? moveMany = null, Func<string, string>? moveOne = null,
        IProgress<int>? progress = null, TimeProvider? clock = null, CancellationToken cancellationToken = default)
    {
        if (plan.Problem.Length > 0)
        {
            throw new InvalidOperationException(plan.Problem);
        }

        Func<IReadOnlyList<string>, string> removeMany = moveMany ?? RecycleBin.MoveMany;
        Func<string, string> removeOne = plan.HasRecycleBin ? moveOne ?? RecycleBin.Move : DeleteForGood;
        var result = new CleanResult { DeletedForGood = !plan.HasRecycleBin };
        TimeProvider time = clock ?? TimeProvider.System;
        int done = 0;
        foreach (string[] group in plan.Files.Concat(plan.ReportFiles).Chunk(FilesPerCall))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                result.WasStopped = true;
                break;
            }

            DateTime groupStart = time.GetUtcNow().UtcDateTime;
            bool allMoved = plan.HasRecycleBin && removeMany(group).Length == 0;
            if (allMoved)
            {
                result.Removed += group.Length;
                NoteMoved(group, groupStart, time, result);
            }
            else
            {
                RemoveOneByOne(group, removeOne, groupStart, time, result);
            }

            done += group.Length;
            progress?.Report(done);
        }

        RemoveEmptyFolders(plan.Folder);
        return result;
    }

    /// <summary>The Recycle Bin keeps the time of each move; it lies between the start of the call and now, which is all Undo needs.</summary>
    private static void NoteMoved(IEnumerable<string> files, DateTime callStart, TimeProvider time, CleanResult result)
    {
        if (result.DeletedForGood)
        {
            return;
        }

        DateTime callEnd = time.GetUtcNow().UtcDateTime;
        result.Moved.AddRange(files.Select(file => new MovedFile(file, callStart, callEnd)));
    }

    /// <summary>After a failed group call (or without a Recycle Bin): each file on its own, so the ones that cannot go are named.</summary>
    private static void RemoveOneByOne(string[] group, Func<string, string> removeOne, DateTime groupStart, TimeProvider time, CleanResult result)
    {
        foreach (string file in group)
        {
            // The failed group call may have moved some of them already.
            if (!File.Exists(file))
            {
                result.Removed++;
                NoteMoved([file], groupStart, time, result);
                continue;
            }

            DateTime callStart = time.GetUtcNow().UtcDateTime;
            string problem = removeOne(file);
            if (problem.Length == 0)
            {
                result.Removed++;
                NoteMoved([file], callStart, time, result);
            }
            else
            {
                result.NotMoved.Add((file, problem));
            }
        }
    }

    /// <summary>"" when the file is gone, otherwise why it could not be deleted.</summary>
    private static string DeleteForGood(string path)
    {
        try
        {
            File.Delete(path);
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ErrorText.Reason(error);
        }
    }

    /// <summary>Guards so cleaning can never reach the musician's songs or a whole drive.</summary>
    private static string FindProblem(string outputFolder, string inputFolder)
    {
        if (string.IsNullOrWhiteSpace(outputFolder) || !Directory.Exists(outputFolder))
        {
            return "The save folder does not exist, so there is nothing to delete.";
        }

        string fullOutput = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputFolder));
        string driveRoot = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(fullOutput) ?? "");
        if (string.Equals(fullOutput, driveRoot, StringComparison.OrdinalIgnoreCase))
        {
            return "The save folder is a whole drive; choose a folder on it instead.";
        }

        bool inputIsInside = !string.IsNullOrWhiteSpace(inputFolder) && SourceScanner.IsSameOrInside(inputFolder, outputFolder);
        return inputIsInside
            ? "The songs folder is the save folder or inside it, so cleaning could delete your songs."
            : "";
    }

    private static bool IsReportFile(string outputFolder, string file) =>
        SourceScanner.IsSameOrInside(Path.GetDirectoryName(file) ?? "", Path.Combine(outputFolder, ReportWriter.ReportsFolderName));

    /// <summary>Deepest folders first, so a folder emptied by its subfolders is removed too. The output folder stays.</summary>
    private static void RemoveEmptyFolders(string outputFolder)
    {
        List<string> folders;
        try
        {
            folders = Directory.EnumerateDirectories(outputFolder, "*", SearchOption.AllDirectories)
                .OrderByDescending(folder => folder.Length).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }

        folders.ForEach(RemoveIfEmpty);
    }

    /// <summary>A folder that cannot be read or removed (locked, no access) is left as it is; the files are already moved.</summary>
    private static void RemoveIfEmpty(string folder)
    {
        try
        {
            if (!Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }
    }
}

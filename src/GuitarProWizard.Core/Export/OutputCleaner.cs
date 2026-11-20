using GuitarProWizard.Core.Batch;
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

/// <summary>What "Delete results" did: files moved to the Recycle Bin (or deleted for good where there is none) and files left in place.</summary>
public sealed class CleanResult
{
    public int Removed { get; set; }
    public bool DeletedForGood { get; set; }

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
    /// <param name="moveToRecycleBin">Returns "" when the file was moved, otherwise why not; null = the real Recycle Bin (tests pass their own).</param>
    /// <param name="progress">Told how many files are done after each file: the Recycle Bin needs tens of milliseconds per file.</param>
    /// <param name="cancellationToken">Stops before the next file; the files not yet reached stay in the folder.</param>
    public static CleanResult Clean(
        CleanPlan plan, Func<string, string>? moveToRecycleBin = null, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        if (plan.Problem.Length > 0)
        {
            throw new InvalidOperationException(plan.Problem);
        }

        Func<string, string> remove = plan.HasRecycleBin ? moveToRecycleBin ?? RecycleBin.Move : DeleteForGood;
        var result = new CleanResult { DeletedForGood = !plan.HasRecycleBin };
        int done = 0;
        foreach (string file in plan.Files.Concat(plan.ReportFiles))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                result.WasStopped = true;
                break;
            }

            string problem = remove(file);
            if (problem.Length == 0)
            {
                result.Removed++;
            }
            else
            {
                result.NotMoved.Add((file, problem));
            }

            done++;
            progress?.Report(done);
        }

        RemoveEmptyFolders(plan.Folder);
        return result;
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
            return error.Message;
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
        var folders = Directory.EnumerateDirectories(outputFolder, "*", SearchOption.AllDirectories)
            .OrderByDescending(folder => folder.Length);
        foreach (string folder in folders)
        {
            if (!Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
    }
}

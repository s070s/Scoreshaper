using System.Globalization;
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

    /// <summary>For each report folder, the planned files it names; it stays while one of them is still there.</summary>
    public Dictionary<string, List<string>> NamedByReport { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Guitar Pro, MIDI, PDF, MusicXML and text files that stay: no report names them, or they were changed later.</summary>
    public int KeptCount { get; set; }

    /// <summary>Folders inside the save folder that could not be opened; nothing in them is planned.</summary>
    public List<string> UnreadableFolders { get; } = [];

    /// <summary>Every file that will be moved: the planned files and the report files.</summary>
    public int TotalFiles => Files.Count + ReportFiles.Count;

    /// <summary>False on a network drive, USB stick or memory card: the files cannot go to the Recycle Bin and would be deleted for good.</summary>
    public bool HasRecycleBin { get; set; } = true;

    public int GuitarProCount { get; set; }
    public int MidiCount { get; set; }
    public int PdfCount { get; set; }
    public int MusicXmlCount { get; set; }
    public int TextTabCount { get; set; }
    public int UnfinishedCount { get; set; }

    /// <summary>The question asked before anything is removed; it names every kind of file that goes.</summary>
    public string Question()
    {
        string reportsText = HasReports ? " and the reports" : "";
        string what = Files.Count == 0 ? "the reports" : $"{FilesText()}{reportsText}";
        string kept = LeftText().Length > 0 ? $"{LeftText()}\n\n" : "";
        if (!HasRecycleBin)
        {
            return $"Delete {what} for good?\n\nThe save folder is on a drive with no Recycle Bin (a network drive, a USB stick or a memory card), " +
                $"so they cannot be brought back.\n\n{kept}{Folder}";
        }

        return $"Move {what} to the Recycle Bin?\n\n{Folder}\n\n{kept}Other files in that folder are kept. You can bring the moved files back from the Recycle Bin.";
    }

    /// <summary>What stays and why: the kept files and the folders that could not be opened; "" when nothing.</summary>
    public string LeftText() => string.Join("\n\n", new[] { KeptText(), UnreadableText() }.Where(text => text.Length > 0));

    private string UnreadableText()
    {
        const int MostNamed = 3;
        if (UnreadableFolders.Count == 0)
        {
            return "";
        }

        string names = string.Join(", ", UnreadableFolders.Take(MostNamed).Select(folder => Path.GetRelativePath(Folder, folder)));
        string more = UnreadableFolders.Count > MostNamed ? $" and {UnreadableFolders.Count - MostNamed} more" : "";
        string start = UnreadableFolders.Count == 1
            ? "1 folder could not be opened, so nothing in it is removed"
            : $"{UnreadableFolders.Count} folders could not be opened, so nothing in them is removed";
        return $"{start}: {names}{more}.";
    }

    /// <summary>How many files stay and why; "" when none.</summary>
    public string KeptText()
    {
        const string Kinds = "Guitar Pro, MIDI, PDF, MusicXML or text";
        return KeptCount switch
        {
            0 => "",
            1 => $"1 other {Kinds} file is kept: no report names it, or it was changed later.",
            _ => $"{KeptCount} other {Kinds} files are kept: no report names them, or they were changed later.",
        };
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
        (int Count, string Name)[] kinds =
        [
            (GuitarProCount, "Guitar Pro"), (MidiCount, "MIDI"), (PdfCount, "PDF"), (MusicXmlCount, "MusicXML"),
            (TextTabCount, "text tab"), (UnfinishedCount, "unfinished"),
        ];
        return kinds.Where(kind => kind.Count > 0).Select(kind => kind.Name);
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

    /// <summary>True when the save folder went away during the clean-up (a stick pulled out, a server gone).</summary>
    public bool FolderGone { get; set; }

    /// <summary>The planned files nobody could reach any more. They are only counted: there can be tens of thousands.</summary>
    public int NotReached { get; set; }

    /// <summary>The sentence when the musician stopped it before anything was moved, else "": nothing else would say so.</summary>
    public string StoppedAtOnceText => WasStopped && Removed == 0 && NotMoved.Count == 0 && !FolderGone
        ? "You stopped it before anything was moved. All files are still in the save folder."
        : "";

    /// <summary>The one sentence for a save folder that went away.</summary>
    public static string FolderGoneText(int notReached)
    {
        string files = notReached == 1 ? "1 file was" : $"{notReached.ToString("N0", CultureInfo.InvariantCulture)} files were";
        return $"The save folder is not there any more, so {files} not deleted. Check that the drive is connected, then use Delete results again.";
    }
}

/// <summary>
/// Moves what this app wrote into the output folder to the Recycle Bin: the files a report vouches for (see SavedResults),
/// the MIDI made for dragging, unfinished temporary files and the files of the _reports folder. Every other file is the
/// user's own and is kept; folders left empty are removed.
/// </summary>
public static class OutputCleaner
{
    /// <summary>Files handed to Windows in one Recycle Bin call.</summary>
    private const int FilesPerCall = 200;

    private static readonly string[] ResultExtensions =
        [GuitarProWriter.Extension, MidiWriter.Extension, Sheets.SheetWriter.Extension, MusicXmlWriter.Extension, TextTabWriter.Extension];

    /// <param name="cancellationToken">Stops the look through the folder; it then throws OperationCanceledException.</param>
    /// <param name="filesIn">The files directly in one folder. Null = the disk (tests pass their own, to make a folder that cannot be opened).</param>
    public static CleanPlan Plan(
        string outputFolder, string inputFolder, Func<string, string[]>? filesIn = null, CancellationToken cancellationToken = default)
    {
        var plan = new CleanPlan { Folder = outputFolder };
        plan.Problem = FindProblem(outputFolder, inputFolder);
        if (plan.Problem.Length > 0)
        {
            return plan;
        }

        plan.HasRecycleBin = RecycleBin.HasRecycleBin(outputFolder);
        var saved = SavedResults.Read(outputFolder, cancellationToken);
        var folders = new Stack<string>([outputFolder]);
        while (folders.TryPop(out string? folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddFolderToPlan(plan, saved, folder, filesIn ?? Directory.GetFiles, folders);
        }

        return plan;
    }

    /// <summary>A folder that cannot be opened is left out and named, so one locked folder does not stop the whole clean-up.</summary>
    private static void AddFolderToPlan(CleanPlan plan, SavedResults saved, string folder, Func<string, string[]> filesIn, Stack<string> folders)
    {
        string[] files;
        string[] subfolders;
        try
        {
            files = filesIn(folder);
            subfolders = Directory.GetDirectories(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            plan.UnreadableFolders.Add(folder);
            return;
        }

        foreach (string file in files)
        {
            AddToPlan(plan, saved, file);
        }

        foreach (string subfolder in subfolders)
        {
            folders.Push(subfolder);
        }
    }

    private static void AddToPlan(CleanPlan plan, SavedResults saved, string file)
    {
        if (IsInFolder(plan.Folder, ReportWriter.ReportsFolderName, file))
        {
            // A report nobody could read may name files that are still there, so it stays.
            if (saved.IsOfUnreadableReport(file))
            {
                return;
            }

            plan.HasReports = true;
            plan.ReportFiles.Add(file);
            return;
        }

        string extension = Path.GetExtension(file);
        bool isUnfinished = extension.Equals(PartWriter.TemporarySuffix, StringComparison.OrdinalIgnoreCase);
        if (!isUnfinished && !ResultExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        bool isForDragging = extension.Equals(MidiWriter.Extension, StringComparison.OrdinalIgnoreCase)
            && IsInFolder(plan.Folder, DragMidi.FolderName, file);
        if (!isUnfinished && !isForDragging && !saved.IsUntouched(file))
        {
            plan.KeptCount++;
            return;
        }

        plan.Files.Add(file);
        CountKind(plan, extension);
        foreach (string reportFolder in saved.Naming(file).Select(entry => entry.ReportFolder).Distinct())
        {
            NoteNamedFile(plan, reportFolder, file);
        }
    }

    private static void NoteNamedFile(CleanPlan plan, string reportFolder, string file)
    {
        string folder = Path.GetFullPath(reportFolder);
        if (!plan.NamedByReport.TryGetValue(folder, out var named))
        {
            named = [];
            plan.NamedByReport[folder] = named;
        }

        named.Add(file);
    }

    private static void CountKind(CleanPlan plan, string extension)
    {
        switch (extension.ToLowerInvariant())
        {
            case GuitarProWriter.Extension:
                plan.GuitarProCount++;
                break;
            case MidiWriter.Extension:
                plan.MidiCount++;
                break;
            case Sheets.SheetWriter.Extension:
                plan.PdfCount++;
                break;
            case MusicXmlWriter.Extension:
                plan.MusicXmlCount++;
                break;
            case TextTabWriter.Extension:
                plan.TextTabCount++;
                break;
            default:
                plan.UnfinishedCount++;
                break;
        }
    }

    /// <summary>
    /// Moves the planned files and then the report files to the Recycle Bin (deletes them for good on a drive that has none,
    /// which the question said first), then removes empty folders. A file that cannot be moved stays and is named in the result,
    /// and the reports that name it stay too.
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

        var run = new CleanRun(plan, moveMany ?? RecycleBin.MoveMany,
            plan.HasRecycleBin ? moveOne ?? RecycleBin.Move : DeleteForGood,
            progress, clock ?? TimeProvider.System, cancellationToken);
        run.Remove(plan.Files);
        // When the save folder went away, nobody knows which files are still there, so every report stays.
        if (run.Result.FolderGone)
        {
            run.Result.NotReached += plan.ReportFiles.Count;
        }
        else
        {
            run.Remove(ReportsFreeToGo(plan));
            RemoveEmptyFolders(plan.Folder);
        }

        return run.Result;
    }

    /// <summary>The report files, without those of a report folder that names a file which is still in the save folder.</summary>
    private static List<string> ReportsFreeToGo(CleanPlan plan)
    {
        var held = plan.NamedByReport.Where(report => report.Value.Any(File.Exists))
            .Select(report => report.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return plan.ReportFiles.Where(file => !held.Contains(Path.GetFullPath(Path.GetDirectoryName(file) ?? ""))).ToList();
    }

    /// <summary>One clean-up: the result and how many files are done.</summary>
    private sealed class CleanRun(
        CleanPlan plan, Func<IReadOnlyList<string>, string> removeMany, Func<string, string> removeOne,
        IProgress<int>? progress, TimeProvider time, CancellationToken cancellationToken)
    {
        private int done;

        public CleanResult Result { get; } = new() { DeletedForGood = !plan.HasRecycleBin };

        public void Remove(IReadOnlyList<string> files)
        {
            foreach (string[] group in files.Chunk(FilesPerCall))
            {
                if (Result.WasStopped || cancellationToken.IsCancellationRequested)
                {
                    Result.WasStopped = true;
                    return;
                }

                RemoveGroup(group);
                done += group.Length;
                progress?.Report(done);
            }
        }

        private void RemoveGroup(string[] group)
        {
            if (Result.FolderGone)
            {
                Result.NotReached += group.Length;
                return;
            }

            DateTime groupStart = time.GetUtcNow().UtcDateTime;
            bool allMoved = plan.HasRecycleBin && removeMany(group).Length == 0;
            if (!allMoved)
            {
                RemoveOneByOne(group, groupStart);
                return;
            }

            Result.Removed += group.Length;
            NoteMoved(group, groupStart);
        }

        /// <summary>The Recycle Bin keeps the time of each move; it lies between the start of the call and now, which is all Undo needs.</summary>
        private void NoteMoved(IEnumerable<string> files, DateTime callStart)
        {
            if (Result.DeletedForGood)
            {
                return;
            }

            DateTime callEnd = time.GetUtcNow().UtcDateTime;
            Result.Moved.AddRange(files.Select(file => new MovedFile(file, callStart, callEnd)));
        }

        /// <summary>After a failed group call (or without a Recycle Bin): each file on its own, so the ones that cannot go are named.</summary>
        private void RemoveOneByOne(string[] group, DateTime groupStart)
        {
            for (int index = 0; index < group.Length; index++)
            {
                string file = group[index];
                bool isThere = File.Exists(file);
                if (isThere && RemoveFile(file))
                {
                    continue;
                }

                // A file that is not found or cannot be removed says nothing while the whole folder is out of reach.
                if (!Directory.Exists(plan.Folder))
                {
                    Result.FolderGone = true;
                    Result.NotReached += group.Length - index;
                    return;
                }

                // A file that is not found was moved by the failed group call.
                if (!isThere)
                {
                    Result.Removed++;
                    NoteMoved([file], groupStart);
                }
            }
        }

        /// <summary>False when the file stays; it is named unless the folder itself went away.</summary>
        private bool RemoveFile(string file)
        {
            DateTime callStart = time.GetUtcNow().UtcDateTime;
            string problem = removeOne(file);
            if (problem.Length > 0)
            {
                if (Directory.Exists(plan.Folder))
                {
                    Result.NotMoved.Add((file, problem));
                }

                return false;
            }

            Result.Removed++;
            NoteMoved([file], callStart);
            return true;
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
            return ErrorText.Reason(error, ErrorText.TryAgainOrSupport);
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

        bool inputIsInside = !string.IsNullOrWhiteSpace(inputFolder)
            && SourceScanner.IsSameOrInside(RealPaths.Of(inputFolder), RealPaths.Of(outputFolder));
        return inputIsInside
            ? "The songs folder is the save folder or inside it, so cleaning could delete your songs."
            : "";
    }

    /// <summary>True when the file lies in the named folder of the save folder, at any depth.</summary>
    private static bool IsInFolder(string outputFolder, string folderName, string file) =>
        SourceScanner.IsSameOrInside(Path.GetDirectoryName(file) ?? "", Path.Combine(outputFolder, folderName));

    /// <summary>Deepest folders first, so a folder emptied by its subfolders is removed too. The output folder stays.</summary>
    private static void RemoveEmptyFolders(string outputFolder)
    {
        List<string> folders;
        try
        {
            var everyFolder = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true };
            folders = Directory.EnumerateDirectories(outputFolder, "*", everyFolder)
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

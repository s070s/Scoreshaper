using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Export;

/// <summary>What "Clean output folder" would delete. Problem is "" when cleaning is allowed.</summary>
public sealed class CleanPlan
{
    public string Folder { get; init; } = "";
    public List<string> Files { get; } = [];
    public bool HasReports { get; set; }
    public string Problem { get; set; } = "";
}

/// <summary>
/// Deletes what this app writes into the output folder: Guitar Pro (.gp) and MIDI (.mid) files, unfinished
/// temporary files and the _reports folder. Other files are kept; folders left empty are removed.
/// </summary>
public static class OutputCleaner
{
    private const string TemporarySuffix = ".partial";
    private static readonly string[] OutputExtensions = [GuitarProWriter.Extension, MidiWriter.Extension, TemporarySuffix];

    public static CleanPlan Plan(string outputFolder, string inputFolder)
    {
        var plan = new CleanPlan { Folder = outputFolder };
        plan.Problem = FindProblem(outputFolder, inputFolder);
        if (plan.Problem.Length > 0)
        {
            return plan;
        }

        foreach (string file in Directory.EnumerateFiles(outputFolder, "*", SearchOption.AllDirectories))
        {
            if (IsReportFile(outputFolder, file))
            {
                plan.HasReports = true;
                continue;
            }

            if (OutputExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            {
                plan.Files.Add(file);
            }
        }

        return plan;
    }

    /// <summary>Deletes the planned files, the _reports folder and empty folders. Returns how many files were deleted.</summary>
    public static int Clean(CleanPlan plan)
    {
        if (plan.Problem.Length > 0)
        {
            throw new InvalidOperationException(plan.Problem);
        }

        foreach (string file in plan.Files)
        {
            File.Delete(file);
        }

        string reports = Path.Combine(plan.Folder, ReportWriter.ReportsFolderName);
        if (Directory.Exists(reports))
        {
            Directory.Delete(reports, recursive: true);
        }

        RemoveEmptyFolders(plan.Folder);
        return plan.Files.Count;
    }

    /// <summary>Guards so cleaning can never reach the musician's songs or a whole drive.</summary>
    private static string FindProblem(string outputFolder, string inputFolder)
    {
        if (string.IsNullOrWhiteSpace(outputFolder) || !Directory.Exists(outputFolder))
        {
            return "The output folder does not exist, so there is nothing to clean.";
        }

        string fullOutput = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputFolder));
        string driveRoot = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(fullOutput) ?? "");
        if (string.Equals(fullOutput, driveRoot, StringComparison.OrdinalIgnoreCase))
        {
            return "The output folder is a whole drive; choose a folder on it instead.";
        }

        string output = SourceScanner.NormalizeFolder(outputFolder);
        string input = SourceScanner.NormalizeFolder(inputFolder);
        bool inputIsInside = input.Length > 0 && input.StartsWith(output, StringComparison.OrdinalIgnoreCase);
        return inputIsInside
            ? "The input folder is the output folder or inside it, so cleaning could delete your songs."
            : "";
    }

    private static bool IsReportFile(string outputFolder, string file)
    {
        string reports = SourceScanner.NormalizeFolder(Path.Combine(outputFolder, ReportWriter.ReportsFolderName));
        return file.StartsWith(reports, StringComparison.OrdinalIgnoreCase);
    }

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

using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A folder inside the songs folder that holds reports of ScoreShaper is a save folder of an earlier run. The files its reports
/// name and its own folders are not songs; everything else in it is.
/// </summary>
internal static class EarlierResults
{
    public static bool HoldsReports(string folder)
    {
        var reports = new DirectoryInfo(Path.Combine(folder, ReportWriter.ReportsFolderName));
        try
        {
            return reports.Exists && reports.EnumerateDirectories().Any(run =>
                File.Exists(Path.Combine(run.FullName, ReportWriter.ReportFileName))
                || File.Exists(Path.Combine(run.FullName, ReportWriter.WrittenFilesName)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The reports and the MIDI made for dragging: never songs.</summary>
    public static bool IsOwnFolder(string folderName) =>
        folderName.Equals(ReportWriter.ReportsFolderName, StringComparison.OrdinalIgnoreCase)
        || folderName.Equals(DragMidi.FolderName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when a results folder between the file and the songs folder says ScoreShaper made it. The songs folder itself
    /// is not asked: somebody who chooses a results folder wants its files.
    /// </summary>
    public static bool IsMade(string path, string songsFolder)
    {
        string fullPath = Path.GetFullPath(path);
        string top = SourceScanner.NormalizeFolder(songsFolder);
        string childName = "";
        string? folder = Path.GetDirectoryName(fullPath);
        while (folder != null && SourceScanner.NormalizeFolder(folder).Length > top.Length)
        {
            if (HoldsReports(folder) && (IsOwnFolder(childName) || IsNamed(fullPath, folder)))
            {
                return true;
            }

            childName = Path.GetFileName(folder);
            folder = Path.GetDirectoryName(folder);
        }

        return false;
    }

    private static bool IsNamed(string fullPath, string resultsFolder) => SavedResults.Read(resultsFolder).Naming(fullPath).Count > 0;
}

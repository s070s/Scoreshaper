namespace GuitarProWizard.Core.Settings;

/// <summary>Cleans up a folder path as people paste it: Explorer's "Copy as path" adds quotes, and spaces and %TEMP% come along.</summary>
public static class FolderPaths
{
    private const char Quote = '"';

    /// <summary>True when step 1 shows the folder box: a folder is typed, or the person is in the box and has just emptied it.</summary>
    public static bool ShowsBox(string typedPath, bool isInUse) => isInUse || Clean(typedPath).Length > 0;

    /// <summary>Trims spaces, takes off one pair of quotes and fills in %VARIABLES%. "" stays "".</summary>
    public static string Clean(string typedPath)
    {
        string path = typedPath.Trim();
        bool isQuoted = path.Length >= 2 && path[0] == Quote && path[^1] == Quote;
        if (isQuoted)
        {
            path = path[1..^1].Trim();
        }

        path = Environment.ExpandEnvironmentVariables(path);
        return Path.IsPathFullyQualified(path) ? InWindowsForm(path) : path;
    }

    /// <summary>
    /// A whole path as Windows writes it (backslashes, no ".."), so it compares equal to the paths Windows gives back. It never throws,
    /// because it also runs while the folder is typed.
    /// </summary>
    private static string InWindowsForm(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    /// <summary>The songs, given by their paths inside the folder, that are still there.</summary>
    public static List<string> FilesStillThere(string folder, IEnumerable<string> relativePaths) =>
        relativePaths.Where(path => File.Exists(Path.Combine(folder, path))).ToList();

    /// <summary>True when both texts name one folder: letter case and a closing backslash do not count.</summary>
    public static bool IsSameFolder(string first, string second) =>
        string.Equals(Trimmed(first), Trimmed(second), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when deleting or putting back results in <paramref name="changedFolder"/> takes the table of results with it: it is the folder
    /// those results are in, or the page shows none.
    /// </summary>
    public static bool ClearsResults(string changedFolder, string resultsFolder, int resultRows) =>
        resultRows == 0 || IsSameFolder(changedFolder, resultsFolder);

    private static string Trimmed(string typedPath) =>
        Clean(typedPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    /// <summary>Cleans both folders of the settings in place, so a run reads the same folders the checks looked at.</summary>
    public static void CleanFolders(WizardSettings settings)
    {
        settings.Input.InputFolder = Clean(settings.Input.InputFolder);
        settings.Output.OutputFolder = Clean(settings.Output.OutputFolder);
    }
}

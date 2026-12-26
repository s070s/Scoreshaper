namespace GuitarProWizard.Core.Settings;

/// <summary>Cleans up a folder path as people paste it: Explorer's "Copy as path" adds quotes, and spaces and %TEMP% come along.</summary>
public static class FolderPaths
{
    private const char Quote = '"';

    /// <summary>Trims spaces, takes off one pair of quotes and fills in %VARIABLES%. "" stays "".</summary>
    public static string Clean(string typedPath)
    {
        string path = typedPath.Trim();
        bool isQuoted = path.Length >= 2 && path[0] == Quote && path[^1] == Quote;
        if (isQuoted)
        {
            path = path[1..^1].Trim();
        }

        return Environment.ExpandEnvironmentVariables(path);
    }

    /// <summary>True when both texts name one folder: letter case and a closing backslash do not count.</summary>
    public static bool IsSameFolder(string first, string second) =>
        string.Equals(Trimmed(first), Trimmed(second), StringComparison.OrdinalIgnoreCase);

    private static string Trimmed(string typedPath) =>
        Clean(typedPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    /// <summary>Cleans both folders of the settings in place, so a run reads the same folders the checks looked at.</summary>
    public static void CleanFolders(WizardSettings settings)
    {
        settings.Input.InputFolder = Clean(settings.Input.InputFolder);
        settings.Output.OutputFolder = Clean(settings.Output.OutputFolder);
    }
}

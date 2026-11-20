namespace GuitarProWizard.Core.Settings;

/// <summary>The save folder the app fills in by itself, so a buyer can press Preview or Process with only the songs folder chosen.</summary>
public static class DefaultSaveFolder
{
    public const string Suffix = " - ScoreShaper";

    /// <summary>A drive or network share has no folder next to it, so the results go in a folder inside it.</summary>
    public const string RootFolderName = "ScoreShaper results";

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    /// <summary>
    /// "C:\Songs" gives "C:\Songs - ScoreShaper" (next to the songs, never inside them); "E:\" gives "E:\ScoreShaper results".
    /// "" when the songs folder is empty or not a full path yet (a half-typed name).
    /// </summary>
    public static string For(string songsFolder)
    {
        string folder = FolderPaths.Clean(songsFolder);
        if (folder.Length == 0 || !Path.IsPathRooted(folder))
        {
            return "";
        }

        string root = (Path.GetPathRoot(folder) ?? "").TrimEnd(Separators);
        string trimmed = folder.TrimEnd(Separators);
        bool isRoot = trimmed.Length <= root.Length;
        return isRoot ? $"{root}{Path.DirectorySeparatorChar}{RootFolderName}" : trimmed + Suffix;
    }

    /// <summary>
    /// The save folder to use once the songs folder changed. It follows the songs folder while it is empty or still the
    /// default of the earlier songs folder; a folder the buyer chose is kept.
    /// </summary>
    public static string AfterSongsFolderChange(string oldSongsFolder, string newSongsFolder, string currentSaveFolder)
    {
        string current = FolderPaths.Clean(currentSaveFolder).TrimEnd(Separators);
        bool isStillTheDefault = current.Length == 0 || string.Equals(current, For(oldSongsFolder), StringComparison.OrdinalIgnoreCase);
        return isStillTheDefault ? For(newSongsFolder) : currentSaveFolder;
    }
}

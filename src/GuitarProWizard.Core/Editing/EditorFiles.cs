using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>The song files of the Editor's files panel, by group (paths, sorted by path).</summary>
public sealed record EditorFileLists(IReadOnlyList<string> YourSongs, IReadOnlyList<string> FromAudio, IReadOnlyList<string> MadeByScoreShaper)
{
    public static EditorFileLists Empty { get; } = new([], [], []);
}

/// <summary>Finds the songs the files panel lists and filters them by a part of the file name.</summary>
public static class EditorFiles
{
    /// <summary>The songs folder's subfolder where songs made from audio are saved (owner rule).</summary>
    public const string FromAudioFolder = "From audio";

    /// <summary>Where songs made from audio go: the songs folder itself when it is the "From audio" folder, else the one inside it.</summary>
    public static string AudioFolderOf(string songsFolder)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(songsFolder));
        return name.Equals(FromAudioFolder, StringComparison.OrdinalIgnoreCase) ? songsFolder : Path.Combine(songsFolder, FromAudioFolder);
    }

    /// <summary>
    /// Your songs: the songs folder with its subfolders; the ones in "From audio" are their own list, and the save folder
    /// (when it is inside) is left out. Made by ScoreShaper: the save folder. A folder that cannot be read gives an empty list.
    /// </summary>
    public static EditorFileLists Scan(string songsFolder, string saveFolder)
    {
        try
        {
            string audioFolder = AudioFolderOf(songsFolder);
            var songs = Find(songsFolder, saveFolder);
            var fromAudio = songs.Where(path => SourceScanner.IsSameOrInside(Path.GetDirectoryName(path) ?? "", audioFolder)).ToList();
            return new EditorFileLists(songs.Except(fromAudio).ToList(), fromAudio, Find(saveFolder, ""));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return EditorFileLists.Empty;
        }
    }

    /// <summary>What the files panel says in place of the list: nothing while it has songs.</summary>
    public static string EmptyPanelText(bool isRead, bool hasSongs)
    {
        if (hasSongs)
        {
            return "";
        }

        return isRead ? "No songs found." : "Reading the folders…";
    }

    /// <summary>
    /// The song the files panel chooses after one of a group was renamed (<paramref name="newPath"/>) or deleted (""): the renamed one, else the song that
    /// stood below the deleted one, else the one above it; null when the group has no other.
    /// </summary>
    public static string? ChosenAfterChange(IReadOnlyList<string> group, string changedPath, string newPath)
    {
        if (newPath.Length > 0)
        {
            return newPath;
        }

        int at = group.ToList().FindIndex(path => path.Equals(changedPath, StringComparison.OrdinalIgnoreCase));
        if (at < 0)
        {
            return null;
        }

        if (at + 1 < group.Count)
        {
            return group[at + 1];
        }

        return at > 0 ? group[at - 1] : null;
    }

    /// <summary>
    /// For the songs of a group whose file name stands there more than once: the shortest end of the folder path that tells each of them apart. Other
    /// songs are not in the answer.
    /// </summary>
    public static Dictionary<string, string> FolderHints(IEnumerable<string> paths)
    {
        var hints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var namesakes = paths.Distinct(StringComparer.OrdinalIgnoreCase)
            .GroupBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .Where(sameName => sameName.Count() > 1);
        foreach (var sameName in namesakes)
        {
            var folders = sameName.ToDictionary(path => path, FolderNamesOf);
            foreach (var (path, names) in folders)
            {
                hints[path] = ShortestEndOf(names, folders.Values);
            }
        }

        return hints;
    }

    /// <summary>" It is in the folder Bass." for the questions about a song file; "" for a file at the top of a drive.</summary>
    public static string FolderSentence(string path)
    {
        string folder = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(path)) ?? "");
        return folder.Length == 0 ? "" : $" It is in the folder {folder}.";
    }

    private static string[] FolderNamesOf(string path) =>
        (Path.GetDirectoryName(path) ?? "").Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

    private static string ShortestEndOf(string[] names, IEnumerable<string[]> all)
    {
        for (int length = 1; length < names.Length; length++)
        {
            string end = EndOf(names, length);
            if (all.Count(other => EndOf(other, length).Equals(end, StringComparison.OrdinalIgnoreCase)) == 1)
            {
                return end;
            }
        }

        return EndOf(names, names.Length);
    }

    private static string EndOf(string[] names, int length) => string.Join('\\', names.TakeLast(length));

    /// <summary>The paths whose file name has the text in it, or every word of it (any case, accents or not); an empty text keeps all.</summary>
    public static List<string> Filter(IEnumerable<string> paths, string searchText)
    {
        string text = searchText.Trim();
        return paths.Where(path => Library.ShownText.Matches(text, Path.GetFileName(path), "", 0)).ToList();
    }

    private static List<string> Find(string folder, string ignoredFolder)
    {
        var input = new InputSettings { InputFolder = folder, IncludeSubfolders = true };
        return [.. SourceScanner.Scan(input, ignoredFolder).Order(Library.ShownText.Order)];
    }
}

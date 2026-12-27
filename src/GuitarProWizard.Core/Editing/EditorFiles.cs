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

    /// <summary>
    /// Your songs: the songs folder with its subfolders; the ones in "From audio" are their own list, and the save folder
    /// (when it is inside) is left out. Made by ScoreShaper: the save folder. A folder that cannot be read gives an empty list.
    /// </summary>
    public static EditorFileLists Scan(string songsFolder, string saveFolder)
    {
        try
        {
            string audioFolder = Path.Combine(songsFolder, FromAudioFolder);
            var songs = Find(songsFolder, saveFolder);
            var fromAudio = songs.Where(path => SourceScanner.IsSameOrInside(Path.GetDirectoryName(path) ?? "", audioFolder)).ToList();
            return new EditorFileLists(songs.Except(fromAudio).ToList(), fromAudio, Find(saveFolder, ""));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return EditorFileLists.Empty;
        }
    }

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

using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Settings;

/// <summary>What a drop of files and folders on the first step stands for: the songs folder taken, and the sentence about it.</summary>
public static class DroppedSongsFolder
{
    public const string ShortcutSentence = "This is a shortcut. Drop the folder itself, or press Change… and choose it.";
    public const string ZipSentence = "This is a zip file. Unzip it first (right-click the zip, Extract All), then drop the folder.";
    public const string NoSongSentence = "This is not a folder or a song.";

    /// <summary>
    /// The folder of the first dropped folder or song (a song stands for its folder) and the sentence for the count line: several folders are
    /// said, and so is that the whole folder of dropped songs is read; "" when the drop needs no sentence. Other things are passed over;
    /// with nothing but them the folder is "" and the sentence says why.
    /// </summary>
    public static (string Folder, string Note) Take(IReadOnlyList<string> dropped, Func<string, bool> isFolder)
    {
        List<string> paths = dropped.Where(path => isFolder(path) || IsSong(path)).ToList();
        if (paths.Count == 0)
        {
            return ("", WhyNot(dropped[0]));
        }

        var folders = paths.Select(path => isFolder(path) ? path : Path.GetDirectoryName(path) ?? "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string folder = folders[0];
        if (folders.Count > 1)
        {
            return (folder, $"Several folders were dropped; using {folder}. ");
        }

        int songs = paths.Count(IsSong);
        if (songs == 0 || paths.Any(isFolder))
        {
            return (folder, "");
        }

        string which = songs == 1 ? "this song" : "these songs";
        return (folder, $"Using the folder of {which}: every song in it is read. ");
    }

    private static string WhyNot(string path)
    {
        string ending = Path.GetExtension(path).ToLowerInvariant();
        return ending switch
        {
            ".lnk" => ShortcutSentence,
            ".zip" => ZipSentence,
            _ => NoSongSentence,
        };
    }

    private static bool IsSong(string path)
    {
        string ending = Path.GetExtension(path);
        return InputFileTypes.All.Append(TextTabWriter.Extension).Contains(ending, StringComparer.OrdinalIgnoreCase);
    }
}

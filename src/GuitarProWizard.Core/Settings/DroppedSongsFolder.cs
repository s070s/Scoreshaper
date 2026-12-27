using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Settings;

/// <summary>What a drop of files and folders on the first step stands for: the songs folder taken, and the sentence about it.</summary>
public static class DroppedSongsFolder
{
    /// <summary>
    /// The folder of the first dropped path (a file stands for its folder) and the sentence for the count line: several folders are
    /// said, and so is that the whole folder of dropped songs is read; "" when the drop needs no sentence.
    /// </summary>
    public static (string Folder, string Note) Take(IReadOnlyList<string> paths, Func<string, bool> isFolder)
    {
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

    private static bool IsSong(string path)
    {
        string ending = Path.GetExtension(path);
        return InputFileTypes.All.Append(TextTabWriter.Extension).Contains(ending, StringComparer.OrdinalIgnoreCase);
    }
}

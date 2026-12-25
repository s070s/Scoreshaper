namespace GuitarProWizard.Core.Batch;

/// <summary>The files earlier runs made of a song, for the notice about old files left beside the new ones.</summary>
public sealed partial class SavedResults
{
    /// <summary>The paths named for each song path without its ending, made at the first question.</summary>
    private ILookup<string, string>? pathsBySongName;

    /// <summary>
    /// The files still there that an earlier run of this songs folder made of this song, or of a song file of the same name
    /// with another ending that is gone. Each is told by the newest report that names it.
    /// </summary>
    public List<SavedFile> EarlierFiles(string songsFolder, string song)
    {
        string fullFolder = WrittenList.FullFolder(songsFolder);
        pathsBySongName ??= files.Values.SelectMany(entries => entries)
            .ToLookup(entry => WithoutEnding(entry.Song), entry => entry.FullPath, StringComparer.OrdinalIgnoreCase);
        return pathsBySongName[WithoutEnding(song)]
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => files[path][^1])
            .Where(newest => newest.SongsFolder.Equals(fullFolder, StringComparison.OrdinalIgnoreCase)
                && IsThisSongOrItsOldFile(newest.Song, song, fullFolder) && File.Exists(newest.FullPath))
            .ToList();
    }

    /// <summary>A path without its ending, so the .gp, .mid and .pdf of one part compare as the same.</summary>
    public static string WithoutEnding(string path) => Path.ChangeExtension(path, null);

    private static bool IsThisSongOrItsOldFile(string named, string song, string songsFolder) =>
        named.Equals(song, StringComparison.OrdinalIgnoreCase)
            || (WithoutEnding(named).Equals(WithoutEnding(song), StringComparison.OrdinalIgnoreCase)
                && !File.Exists(Path.Combine(songsFolder, named)));
}

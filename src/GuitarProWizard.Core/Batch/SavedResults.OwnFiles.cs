namespace GuitarProWizard.Core.Batch;

/// <summary>Which files of the save folder are a song's own, so a changed song may write over them (watch folder).</summary>
public sealed partial class SavedResults
{
    /// <summary>The paths each song's lines name, made at the first question.</summary>
    private ILookup<string, string>? pathsBySong;

    /// <summary>
    /// The untouched files whose line names this song of this songs folder. A report without the list gives none.
    /// The paths are spelled like the ones a run into this save folder plans.
    /// </summary>
    public HashSet<string> OwnFiles(string songsFolder, string song)
    {
        string fullFolder = WrittenList.FullFolder(songsFolder);
        return ListedPaths(song)
            .Where(path => FittingLine(path) is { } line && IsSameSong(line, fullFolder, song))
            .Select(AsGiven)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Files listed for this song that are still there but were changed since: the user's own now.</summary>
    public List<string> ChangedFiles(string songsFolder, string song)
    {
        string fullFolder = WrittenList.FullFolder(songsFolder);
        return ListedPaths(song)
            .Where(path => Naming(path).Any(entry => IsSameSong(entry, fullFolder, song)) && File.Exists(path) && !IsUntouched(path))
            .Select(AsGiven)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// True for a file that is there and was made from another song of this songs folder, which is still there: its name is
    /// not free for this song, or the two would write over each other in turns.
    /// </summary>
    public bool IsOfAnotherSong(string path, string songsFolder, string song)
    {
        var entries = Naming(path);
        if (entries.Count == 0 || !File.Exists(path))
        {
            return false;
        }

        SavedFile line = FittingLine(path) ?? entries[^1];
        return line.SongsFolder.Equals(WrittenList.FullFolder(songsFolder), StringComparison.OrdinalIgnoreCase)
            && !line.Song.Equals(song, StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(songsFolder, line.Song));
    }

    private IEnumerable<string> ListedPaths(string song)
    {
        pathsBySong ??= files.Values.SelectMany(entries => entries)
            .Where(entry => entry.Written != null)
            .ToLookup(entry => entry.Song, entry => entry.FullPath, StringComparer.OrdinalIgnoreCase);
        return pathsBySong[song].Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsSameSong(SavedFile entry, string songsFolder, string song) =>
        entry.SongsFolder.Equals(songsFolder, StringComparison.OrdinalIgnoreCase) && entry.Song.Equals(song, StringComparison.OrdinalIgnoreCase);

    private string AsGiven(string fullPath) => Path.Combine(saveFolder, Path.GetRelativePath(saveFolder, fullPath));
}

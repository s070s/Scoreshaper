namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Reads what the small files of the songs' extras hold (colours, ranges, parts, play-along audio): a file that was edited by hand can have
/// empty entries, which are left out, and the rest is kept.
/// </summary>
internal static class KeptEntries
{
    /// <summary>The songs whose entry is there and whole.</summary>
    public static Dictionary<string, TEntry> Whole<TEntry>(Dictionary<string, TEntry> songs, Func<TEntry, bool> isWhole)
        where TEntry : class =>
        songs.Where(song => song.Value is not null && isWhole(song.Value)).ToDictionary(song => song.Key, song => song.Value);

    /// <summary>The songs with a list, each list without its empty entries; a song with nothing left is left out.</summary>
    public static Dictionary<string, List<TEntry>> WholeLists<TEntry>(Dictionary<string, List<TEntry>> songs, Func<TEntry, bool> isWhole)
        where TEntry : class =>
        songs.Where(song => song.Value is not null)
            .Select(song => (song.Key, Entries: song.Value.Where(entry => entry is not null && isWhole(entry)).ToList()))
            .Where(song => song.Entries.Count > 0)
            .ToDictionary(song => song.Key, song => song.Entries);
}

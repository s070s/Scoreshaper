using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The files that keep something for each song under the song's full path (parts, pitch ranges, track colours, backing audio): the one key, and what
/// a rename, delete or move of the song does to its entry. A file that cannot be read or written is left as it is.
/// </summary>
internal static class SongEntries
{
    public static string KeyOf(string path) => Path.GetFullPath(path).ToUpperInvariant();

    /// <summary>The entry goes with the song. What another song had under the new path goes first, so the renamed song never gets it.</summary>
    public static void Rename<TValue>(KeptFile<Dictionary<string, TValue>> file, string oldPath, string newPath)
    {
        string oldKey = KeyOf(oldPath);
        string newKey = KeyOf(newPath);
        if (oldKey == newKey)
        {
            // Only upper and lower case differ: the entry is under this key already.
            return;
        }

        file.Change(songs =>
        {
            bool hadOtherEntry = songs.Remove(newKey);
            if (songs.Remove(oldKey, out var entry))
            {
                songs[newKey] = entry;
                return "";
            }

            return hadOtherEntry ? "" : null;
        });
    }

    /// <summary>
    /// The songs folder moved: an entry is copied to the song's new path. An entry the new path already has stays, except
    /// when the old drive is gone, where the last songs folder has the newer work and the two entries change places.
    /// </summary>
    /// <param name="moved">The entry as it is at the new path.</param>
    public static void Follow<TValue>(KeptFile<Dictionary<string, TValue>> file, FolderMove move, Func<TValue, TValue>? moved = null) =>
        file.Change(songs =>
        {
            bool isChanged = false;
            foreach (string oldKey in songs.Keys.ToList())
            {
                if (move.NewPathFor(oldKey) is { } newPath)
                {
                    isChanged |= CopyEntry(songs, oldKey, KeyOf(newPath), move.IsOldDriveMissing, moved);
                }
            }

            return isChanged ? "" : null;
        });

    private static bool CopyEntry<TValue>(
        Dictionary<string, TValue> songs, string oldKey, string newKey, bool isOldDriveMissing, Func<TValue, TValue>? moved)
    {
        bool hasNewEntry = songs.TryGetValue(newKey, out var newEntry);
        if (hasNewEntry && !isOldDriveMissing)
        {
            return false;
        }

        var oldEntry = songs[oldKey];
        songs[newKey] = moved is null ? oldEntry : moved(oldEntry);
        if (hasNewEntry)
        {
            songs[oldKey] = newEntry!;
        }

        return true;
    }

    public static void Remove<TValue>(KeptFile<Dictionary<string, TValue>> file, string path) =>
        file.Change(songs => songs.Remove(KeyOf(path)) ? "" : null);
}

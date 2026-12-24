using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The files that keep something for each song under the song's full path (parts, pitch ranges, track colours, backing audio): the one key, and what
/// a rename or delete of the song does to its entry. A file that cannot be read or written is left as it is.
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

    public static void Remove<TValue>(KeptFile<Dictionary<string, TValue>> file, string path) =>
        file.Change(songs => songs.Remove(KeyOf(path)) ? "" : null);
}

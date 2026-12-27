using System.Text.Json;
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
    public static void Rename<TValue>(KeptFile<Dictionary<string, TValue>> file, string oldPath, string newPath) =>
        file.Change(songs => RenameIn(songs, oldPath, newPath) ? "" : null);

    /// <summary><see cref="Rename"/> in one list of a file; true when the list changed.</summary>
    public static bool RenameIn<TValue>(Dictionary<string, TValue> songs, string oldPath, string newPath)
    {
        string oldKey = KeyOf(oldPath);
        string newKey = KeyOf(newPath);
        if (oldKey == newKey)
        {
            // Only upper and lower case differ: the entry is under this key already.
            return false;
        }

        bool hadOtherEntry = songs.Remove(newKey);
        if (songs.Remove(oldKey, out var entry))
        {
            songs[newKey] = entry;
            return true;
        }

        return hadOtherEntry;
    }

    /// <summary>
    /// The songs folder moved: an entry is copied to the song's new path. An entry the new path already has stays, except
    /// when the old drive is gone, where the last songs folder has the newer work and the two entries change places. The old
    /// entry goes once it is copied and the old song file is gone from a drive that is there.
    /// </summary>
    /// <param name="moved">The entry as it is at the new path.</param>
    public static void Follow<TValue>(KeptFile<Dictionary<string, TValue>> file, FolderMove move, Func<TValue, TValue>? moved = null) =>
        file.Change(songs => FollowIn(songs, move, moved) ? "" : null);

    /// <summary><see cref="Follow"/> in one list of a file; true when the list changed.</summary>
    public static bool FollowIn<TValue>(Dictionary<string, TValue> songs, FolderMove move, Func<TValue, TValue>? moved = null)
    {
        bool isChanged = false;
        foreach (string oldKey in songs.Keys.ToList())
        {
            if (move.NewPathFor(oldKey) is { } newPath)
            {
                isChanged |= CopyEntry(songs, oldKey, KeyOf(newPath), move.IsOldDriveMissing, moved);
            }
        }

        return isChanged;
    }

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
        else if (!isOldDriveMissing && !File.Exists(oldKey))
        {
            // Copied just above, and the file was moved: a second old place would only confuse a later search for the song.
            songs.Remove(oldKey);
        }

        return true;
    }

    /// <summary>
    /// A copy of a song goes to the Recycle Bin: the file that stays gets the copy's entry when it has none. The old entry stays, so a restored file
    /// has everything again. True when the file that stays has another entry of its own.
    /// </summary>
    public static bool Carry<TValue>(KeptFile<Dictionary<string, TValue>> file, string copyPath, string keptPath)
    {
        bool isDifferent = false;
        file.Change(songs => CarryIn(songs, copyPath, keptPath, out isDifferent) ? "" : null);
        return isDifferent;
    }

    /// <summary><see cref="Carry"/> in one list of a file; true when the list changed.</summary>
    public static bool CarryIn<TValue>(Dictionary<string, TValue> songs, string copyPath, string keptPath, out bool isDifferent)
    {
        isDifferent = false;
        if (!songs.TryGetValue(KeyOf(copyPath), out var copied))
        {
            return false;
        }

        if (songs.TryGetValue(KeyOf(keptPath), out var kept))
        {
            isDifferent = JsonSerializer.Serialize(copied) != JsonSerializer.Serialize(kept);
            return false;
        }

        songs[KeyOf(keptPath)] = copied;
        return true;
    }

    public static void Remove<TValue>(KeptFile<Dictionary<string, TValue>> file, string path) =>
        file.Change(songs => songs.Remove(KeyOf(path)) ? "" : null);
}

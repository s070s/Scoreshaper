using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>The Editor's Recent list, kept in the settings: the songs opened lately (newest first) and the pinned ones, which stay at the top.</summary>
public static class RecentSongs
{
    public const int MostRecent = 12;

    /// <summary>Puts the song at the front of the recent list (once); the oldest ones drop off.</summary>
    public static void Add(EditorSettings editor, string path)
    {
        string fullPath = Path.GetFullPath(path);
        editor.RecentSongs.RemoveAll(item => IsSame(item, fullPath));
        editor.RecentSongs.Insert(0, fullPath);
        if (editor.RecentSongs.Count > MostRecent)
        {
            editor.RecentSongs.RemoveRange(MostRecent, editor.RecentSongs.Count - MostRecent);
        }
    }

    public static bool IsPinned(EditorSettings editor, string path) => editor.PinnedSongs.Any(item => IsSame(item, path));

    /// <summary>Pins the song (it goes last among the pins) or takes the pin off.</summary>
    public static void SetPinned(EditorSettings editor, string path, bool isPinned)
    {
        editor.PinnedSongs.RemoveAll(item => IsSame(item, path));
        if (isPinned)
        {
            editor.PinnedSongs.Add(Path.GetFullPath(path));
        }
    }

    /// <summary>A renamed song keeps its place in the recent and pinned lists under its new name; a song that had the new name before (it was replaced) is dropped.</summary>
    public static void Rename(EditorSettings editor, string oldPath, string newPath)
    {
        string fullNewPath = Path.GetFullPath(newPath);
        foreach (var list in new[] { editor.RecentSongs, editor.PinnedSongs })
        {
            bool hadOldName = list.Any(item => IsSame(item, oldPath));
            list.RemoveAll(item => IsSame(item, fullNewPath) && !IsSame(item, oldPath));
            int position = list.FindIndex(item => IsSame(item, oldPath));
            if (hadOldName)
            {
                list[position] = fullNewPath;
            }
        }
    }

    /// <summary>A deleted song leaves the recent and pinned lists.</summary>
    public static void Remove(EditorSettings editor, string path)
    {
        editor.RecentSongs.RemoveAll(item => IsSame(item, path));
        editor.PinnedSongs.RemoveAll(item => IsSame(item, path));
    }

    /// <summary>The song to open at the start: the newest recent one, when Reopen last song is on and its file still exists; otherwise null (nothing opens).</summary>
    public static string? SongToReopen(EditorSettings editor)
    {
        if (!editor.ReopenLastSong || editor.RecentSongs.Count == 0)
        {
            return null;
        }

        string lastSong = editor.RecentSongs[0];
        return File.Exists(lastSong) ? lastSong : null;
    }

    /// <summary>Forgets the recent songs; the pinned ones stay.</summary>
    public static void Clear(EditorSettings editor) => editor.RecentSongs.Clear();

    /// <summary>The pinned songs in the order they were pinned, then the other recent songs, newest first; each song once.</summary>
    public static List<string> Ordered(EditorSettings editor)
    {
        var ordered = new List<string>(editor.PinnedSongs);
        ordered.AddRange(editor.RecentSongs.Where(path => !IsPinned(editor, path)));
        return ordered;
    }

    private static bool IsSame(string first, string second) =>
        Path.GetFullPath(first).Equals(Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
}

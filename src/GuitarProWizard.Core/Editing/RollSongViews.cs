using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The view each song was last edited in (FR-T16): the score, the piano roll or both. A song that reopens shows the view it was left in; a song with no
/// memory (never opened here) keeps the view that is on now. The list lives in the Editor's settings, the song edited last at its end, and the oldest
/// songs drop off after <see cref="MostSongs"/>.
/// </summary>
public static class RollSongViews
{
    public const int MostSongs = 200;

    /// <summary>The view the song was left in, or null when it has not been remembered.</summary>
    public static MusicViewKind? ViewOf(EditorSettings editor, string path)
    {
        if (path.Length == 0)
        {
            return null;
        }

        var remembered = editor.SongViews.FirstOrDefault(entry => IsSame(entry.Path, path));
        return remembered?.View;
    }

    /// <summary>Remembers the view of the song as the newest memory; a song without a file (a new song) is not remembered.</summary>
    public static void Remember(EditorSettings editor, string path, MusicViewKind view)
    {
        if (path.Length == 0)
        {
            return;
        }

        editor.SongViews.RemoveAll(entry => IsSame(entry.Path, path));
        editor.SongViews.Add(new SongViewEntry { Path = Path.GetFullPath(path), View = view });
        if (editor.SongViews.Count > MostSongs)
        {
            editor.SongViews.RemoveRange(0, editor.SongViews.Count - MostSongs);
        }
    }

    /// <summary>A renamed song keeps its remembered view under the new name (a view remembered for a song the rename replaced goes).</summary>
    public static void Rename(EditorSettings editor, string oldPath, string newPath)
    {
        var remembered = editor.SongViews.FirstOrDefault(entry => IsSame(entry.Path, oldPath));
        // The renamed entry itself stays: a rename that changes only capital letters has the same path.
        editor.SongViews.RemoveAll(entry => entry != remembered && IsSame(entry.Path, newPath));
        if (remembered is null)
        {
            return;
        }

        remembered.Path = Path.GetFullPath(newPath);
    }

    /// <summary>
    /// The songs folder moved: the view is copied to the song's new path. A view the new path has stays, except when the old
    /// drive is gone, where the two change places. The old view goes once it is copied and the old file is gone.
    /// </summary>
    public static void Follow(EditorSettings editor, string oldPath, string newPath, bool isOldDriveMissing, bool isOldFileGone)
    {
        var old = editor.SongViews.FirstOrDefault(entry => IsSame(entry.Path, oldPath));
        if (old is null)
        {
            return;
        }

        var there = editor.SongViews.FirstOrDefault(entry => IsSame(entry.Path, newPath));
        if (there is null)
        {
            editor.SongViews.Insert(editor.SongViews.IndexOf(old) + 1, new SongViewEntry { Path = Path.GetFullPath(newPath), View = old.View });
            if (isOldFileGone && !isOldDriveMissing)
            {
                editor.SongViews.Remove(old);
            }

            editor.SongViews.RemoveRange(0, Math.Max(0, editor.SongViews.Count - MostSongs));
        }
        else if (isOldDriveMissing)
        {
            (old.View, there.View) = (there.View, old.View);
        }
    }

    private static bool IsSame(string first, string second) =>
        Path.GetFullPath(first).Equals(Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
}

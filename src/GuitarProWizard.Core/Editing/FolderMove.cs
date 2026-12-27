using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The songs were moved from one songs folder to another. A song is followed when the file with the same path below the
/// folder is there in the new one. What is kept for it is copied while the old file or its drive is there to use it (a
/// backup folder, a drive that is only unplugged), and moved when the old file is gone.
/// </summary>
/// <param name="IsOldDriveMissing">The drive of the old folder is not there at all: mostly the same stick under another letter.</param>
public sealed record FolderMove(string OldFolder, string NewFolder, bool IsOldDriveMissing)
{
    /// <param name="driveIsThere">Whether a drive is connected; tests pass a fake.</param>
    public static FolderMove Between(string oldFolder, string newFolder, Func<string, bool>? driveIsThere = null)
    {
        string drive = Path.GetPathRoot(Path.GetFullPath(oldFolder)) ?? "";
        return new FolderMove(oldFolder, newFolder, !(driveIsThere ?? Directory.Exists)(drive));
    }

    /// <summary>Where the file is now, or null when it was not below the old folder or is not in the new one.</summary>
    public string? NewPathFor(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string start = Path.GetFullPath(OldFolder);
        if (!Path.EndsInDirectorySeparator(start))
        {
            start += Path.DirectorySeparatorChar;
        }

        if (!fullPath.StartsWith(start, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string newPath = Path.Combine(Path.GetFullPath(NewFolder), fullPath[start.Length..]);
        return File.Exists(newPath) ? newPath : null;
    }
}

/// <summary>
/// What a move of the songs folder changes in the Editor's lists in the settings. It is looked up off the window's thread
/// (the look at the disk can be slow) and applied on it.
/// </summary>
public sealed record MovedListEntries(
    IReadOnlyDictionary<string, string> GoneSongs, IReadOnlyList<(string OldPath, string NewPath)> Views, bool IsOldDriveMissing)
{
    /// <param name="pinnedAndRecent">A copy of the pinned and recent paths.</param>
    /// <param name="viewed">A copy of the paths with a remembered view.</param>
    public static MovedListEntries Find(FolderMove move, IReadOnlyList<string> pinnedAndRecent, IReadOnlyList<string> viewed)
    {
        // A pin or a recent song changes only when the old file is not there any more.
        var goneSongs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in pinnedAndRecent.Where(path => !File.Exists(path)))
        {
            if (move.NewPathFor(path) is { } newPath)
            {
                goneSongs[path] = newPath;
            }
        }

        var views = new List<(string OldPath, string NewPath)>();
        foreach (string path in viewed)
        {
            if (move.NewPathFor(path) is not { } newPath)
            {
                continue;
            }

            views.Add((path, newPath));
            if (!File.Exists(path))
            {
                goneSongs[path] = newPath;
            }
        }

        return new MovedListEntries(goneSongs, views, move.IsOldDriveMissing);
    }

    public void ApplyTo(EditorSettings editor)
    {
        ChangePaths(editor.PinnedSongs);
        ChangePaths(editor.RecentSongs);
        foreach (var (oldPath, newPath) in Views)
        {
            RollSongViews.Follow(editor, oldPath, newPath, IsOldDriveMissing, GoneSongs.ContainsKey(oldPath));
        }
    }

    private void ChangePaths(List<string> songs)
    {
        var changed = songs.Select(path => GoneSongs.GetValueOrDefault(path, path)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        songs.Clear();
        songs.AddRange(changed);
    }
}

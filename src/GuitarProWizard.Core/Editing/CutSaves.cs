using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>At the start: finishes the saves that a power cut or a forced close stopped half way, for the recent and pinned songs.</summary>
public static class CutSaves
{
    /// <summary>The line to show, one sentence for each song that got its name back, or "".</summary>
    /// <param name="isInsideThePc">Which songs are looked at; tests give their own answer.</param>
    public static string Finish(EditorSettings editor, SongSaver saver, EditorBackups backups, Func<string, bool>? isInsideThePc = null)
    {
        var lines = new List<string>();
        // Only a drive inside the PC can be left without the file, and a server or stick that is away would hold the start.
        foreach (string path in RecentSongs.Ordered(editor).Where(isInsideThePc ?? IsOnFixedDrive))
        {
            // Read before the file gets its name: copies older than this hold less than the song.
            var written = File.GetLastWriteTimeUtc(path + SongSaver.CheckingEnding);
            if (saver.FinishCutSave(path))
            {
                backups.RemoveOlderThan(path, written);
                lines.Add($"The last save of {Path.GetFileName(path)} was cut off; the saved song was put back in its place.");
            }
        }

        return string.Join(" ", lines);
    }

    /// <summary>Told from the path's own root, before any file is asked for.</summary>
    public static bool IsOnFixedDrive(string path)
    {
        string root = Path.GetPathRoot(path) ?? "";
        // A server root names no drive, and DriveInfo refuses it.
        if (root.Length == 0 || root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        return new DriveInfo(root).DriveType == DriveType.Fixed;
    }
}

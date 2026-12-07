using System.Windows.Threading;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Backup copies of unsaved changes (ED-RECOVER) and getting them back. EditorBackups has the logic.</summary>
public sealed partial class EditorViewModel
{
    private readonly EditorBackups backups = new(EditorBackups.DefaultFolder);
    private readonly DispatcherTimer backupTimer = new();
    private string newSongId = Guid.NewGuid().ToString("N");

    /// <summary>True when the song has changed since the last backup copy was written (or since it was opened).</summary>
    private bool changedSinceBackup;

    private BackupInfo CurrentBackupInfo => new(OpenFilePath, newSongId, EditorSaving.NameOf(OpenFilePath, SongTitle));

    /// <summary>Starts the timer for the song that was just opened; the Demo never saves, so it has no timer.</summary>
    private void StartBackups()
    {
        if (ProductInfo.IsDemo || screen is null)
        {
            return;
        }

        changedSinceBackup = false;
        screen.History.Changed += () => changedSinceBackup = true;
        backupTimer.Interval = EditorBackups.IntervalFor(backupMinutes());
        backupTimer.Start();
    }

    private void OnBackupTick()
    {
        // The setting may have changed since the last tick.
        backupTimer.Interval = EditorBackups.IntervalFor(backupMinutes());
        if (screen is null || openSong is null || !EditorBackups.IsDue(ProductInfo.IsDemo, screen.History.IsModified, changedSinceBackup))
        {
            return;
        }

        // A failed backup is tried again at the next tick; the song and the musician's work are not touched by it.
        changedSinceBackup = backups.Write(CurrentBackupInfo, screen.Score).Length > 0;
    }

    /// <summary>The song is closed or replaced by another: its backup copies are not needed any more, and the timer stops.</summary>
    private void ForgetBackups()
    {
        backupTimer.Stop();
        RemoveBackups();
    }

    private void RemoveBackups()
    {
        if (openSong is not null)
        {
            backups.Remove(CurrentBackupInfo);
        }

        changedSinceBackup = false;
    }

    /// <summary>
    /// After a crash: asks for each song that has a backup copy, Restore or Discard. Restore opens the copy and stops asking (a second song would
    /// have to wait for this one); Cancel keeps all copies for the next start. True when a song was restored.
    /// </summary>
    public bool OfferLeftOverBackups()
    {
        foreach (var backup in backups.LeftOver())
        {
            var answer = AskRestore(backup);
            if (answer == ThreeWayChoice.Cancel)
            {
                return false;
            }

            if (answer == ThreeWayChoice.Second)
            {
                backups.Remove(backup.Info);
                continue;
            }

            if (Restore(backup))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A song that cannot be read: when it has a backup copy, asks to restore it. True when the question was answered with Restore and the copy opened.</summary>
    private bool OfferBackupFor(string path)
    {
        var backup = backups.For(path);
        if (backup is null)
        {
            return false;
        }

        var answer = AskRestore(backup);
        if (answer == ThreeWayChoice.Second)
        {
            backups.Remove(backup.Info);
        }

        return answer == ThreeWayChoice.First && Restore(backup);
    }

    private static ThreeWayChoice AskRestore(Backup backup) =>
        Dialogs.AskThreeWay(EditorBackups.RestoreQuestion(backup.Info.Name), "Restore", "Discard");

    /// <summary>Opens the copy as the song with unsaved changes (the blue dot is on; Save goes to the song's own file). Its copies stay until the song is saved or closed.</summary>
    private bool Restore(Backup backup)
    {
        var (songsFolder, saveFolder) = folders();
        var result = EditorBackups.Restore(backup, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder));
        Show(result);
        if (result.Song is null)
        {
            return false;
        }

        // A restored new song goes on under the id its copies already have.
        newSongId = backup.Info.NewSongId;
        screen!.History.MarkUnsaved();
        changedSinceBackup = false;
        RefreshToolbar();
        return true;
    }
}

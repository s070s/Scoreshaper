using System.Diagnostics;
using System.Windows.Threading;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Backup copies of unsaved changes (ED-RECOVER) and getting them back. EditorBackups has the logic.</summary>
public sealed partial class EditorViewModel
{
    private readonly EditorBackups backups = new(EditorBackups.DefaultFolder);
    private readonly DispatcherTimer backupTimer = new();

    /// <summary>True while the question of a Windows session that ends is about to be asked.</summary>
    private bool isWindowsEnding;

    /// <summary>The minutes the timer was last set to.</summary>
    private int timedMinutes;

    private string newSongId = Guid.NewGuid().ToString("N");

    /// <summary>A copy an edit spoiled while it was made is tried again this soon, not a whole interval later.</summary>
    private static readonly TimeSpan SpoiledBackupRetry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DrawnOverBackupRetry = TimeSpan.FromSeconds(5);

    /// <summary>True when the song has changed since the last backup copy was written (or since it was opened).</summary>
    private bool changedSinceBackup;

    /// <summary>True while a copy is made on a pool thread: a tick meanwhile does not start a second one.</summary>
    private bool isMakingBackup;

    /// <summary>Copies an edit spoiled in a row: after a few, the next copy is made on the window's thread, so nonstop editing still gets one.</summary>
    private readonly SpoiledBackups spoiledBackups = new();

    /// <summary>Grows when the song's copies are removed (closed, saved, replaced), so a copy still on its way is not written after them.</summary>
    private int backupRound;

    /// <summary>Says once that backup copies cannot be written.</summary>
    private readonly BackupWarning backupWarning = new();

    private BackupInfo CurrentBackupInfo => new(OpenFilePath, newSongId, EditorSaving.NameOf(OpenFilePath, SongTitle), openSong?.Stamp);

    /// <summary>Starts the timer for the song that was just opened; the Demo never saves, so it has no timer.</summary>
    private void StartBackups()
    {
        if (ProductInfo.IsDemo || screen is null)
        {
            return;
        }

        changedSinceBackup = false;
        backupWarning.AnotherSong();
        screen.History.Changed += () => changedSinceBackup = true;
        TimeBackups(backupMinutes());
        backupTimer.Start();
    }

    /// <summary>The minutes setting may have changed: a running timer waits the new time from now on, not only after its old wait ends.</summary>
    public void ApplyBackupInterval()
    {
        int minutes = backupMinutes();
        // A new interval starts the wait again, so the same number of minutes leaves the timer alone.
        if (!backupTimer.IsEnabled || minutes == timedMinutes)
        {
            return;
        }

        TimeBackups(minutes);
    }

    private void TimeBackups(int minutes)
    {
        timedMinutes = minutes;
        backupTimer.Interval = EditorBackups.IntervalFor(minutes);
    }

    private void OnBackupTick()
    {
        // A tick after a spoiled copy comes sooner; the next one waits the setting's time again.
        TimeBackups(backupMinutes());
        if (isMakingBackup || isMakingFiles || screen is null || openSong is null)
        {
            return;
        }

        bool isShownOverSavedSong = screen.ShownChange is { HadUnsavedChanges: false };
        var tick = EditorBackups.TickFor(ProductInfo.IsDemo, screen.History.IsModified, changedSinceBackup, isShownOverSavedSong);
        if (tick == BackupTick.RemoveCopies)
        {
            RemoveBackups();
        }

        if (tick != BackupTick.Copy)
        {
            return;
        }

        // A change from now on is not in this copy, so it makes the next one due.
        changedSinceBackup = false;
        if (spoiledBackups.IsNextMadeOnWindowThread)
        {
            MakeBackupOnWindowThread(screen, CurrentBackupInfo);
            return;
        }

        _ = MakeBackup(screen, CurrentBackupInfo, backupRound);
    }

    private bool AskWithCopyFirst(Func<bool> ask)
    {
        // A value still being typed belongs in the copy.
        if (isWindowsEnding)
        {
            TakeTypedValue();
        }

        bool hasUnsavedChanges = screen?.History.IsModified == true;
        return EditorBackups.AskWithCopyFirst(isWindowsEnding, ProductInfo.IsDemo, hasUnsavedChanges, changedSinceBackup, StartBackupBesideTheQuestion, ask);
    }

    // Never on the window's thread: a long song takes seconds, and the question must show at once.
    private void StartBackupBesideTheQuestion()
    {
        if (isMakingBackup || isMakingFiles || screen is null || openSong is null)
        {
            return;
        }

        changedSinceBackup = false;
        _ = MakeBackup(screen, CurrentBackupInfo, backupRound);
    }

    /// <summary>The copy made the old way, holding the window (about 5 seconds for a 1000-bar song): no edit can spoil it.</summary>
    private void MakeBackupOnWindowThread(EditorScreen song, BackupInfo info)
    {
        long started = Stopwatch.GetTimestamp();
        string problem = backups.Write(info, song.Score, song.Review?.Check);
        PerfLog.Write(PerfLog.BackupKind, $"Backup copy made on the window's thread after {SpoiledBackups.MostSpoiledInARow} spoiled copies", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        spoiledBackups.Reset();
        // A failed backup is tried again at the next tick, beside the window.
        NoteBackupResult(problem);
    }

    /// <summary>A failed backup is told on the message line, its technical reason goes to a log, and it becomes due again.</summary>
    private void NoteBackupResult(string problem)
    {
        string sentence = backupWarning.Next(problem);
        if (sentence.Length > 0)
        {
            Message = sentence;
            if (backups.LastError is { } error)
            {
                CrashLog.Write(error, "backup copy");
            }
        }

        if (problem.Length > 0)
        {
            changedSinceBackup = true;
        }
    }

    /// <summary>
    /// The copy is made on a pool thread (alphaTab writes a 1000-bar song in about 5 seconds, which froze the window) without holding edits back;
    /// a copy that an edit spoiled meanwhile is thrown away and made again soon. The file is written here on the window's thread (a few milliseconds).
    /// </summary>
    private async Task MakeBackup(EditorScreen song, BackupInfo info, int round)
    {
        isMakingBackup = true;
        var score = song.Score;
        var audioCheck = song.Review?.Check;
        var gate = song.History.ReadGate;
        // Taken here on the window's thread, never inside one of its short changes of the song (drawing, a save).
        var start = gate.MarkNow();
        long started = Stopwatch.GetTimestamp();
        BackupCopy? copy;
        try
        {
            copy = await Task.Run(() => gate.ReadWithoutHolding(start, () => EditorBackups.MakeCopy(score, audioCheck)));
        }
        finally
        {
            isMakingBackup = false;
        }

        double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        // The song was closed, saved or replaced meanwhile: its copies were removed, and this one must not come back.
        if (round != backupRound)
        {
            return;
        }

        if (copy is null)
        {
            PerfLog.Write(PerfLog.BackupKind, "Backup copy made on a pool thread, thrown away: the song changed meanwhile", milliseconds);
            changedSinceBackup = true;
            bool byEdit = start.Edits != gate.MarkNow().Edits;
            spoiledBackups.Spoiled(byEdit);
            backupTimer.Interval = byEdit ? SpoiledBackupRetry : DrawnOverBackupRetry;
            return;
        }

        spoiledBackups.Reset();

        PerfLog.Write(PerfLog.BackupKind, "Backup copy made on a pool thread", milliseconds);
        // A failed backup is tried again at the next tick; the song and the musician's work are not touched by it.
        NoteBackupResult(backups.Write(info, copy));
    }

    /// <summary>The song is closed or replaced by another: the copies made or restored here are not needed any more, and the timer stops.</summary>
    private void ForgetBackups()
    {
        backupTimer.Stop();
        RemoveBackups();
    }

    private void RemoveBackups()
    {
        if (openSong is not null)
        {
            backups.RemoveOwn(CurrentBackupInfo);
        }

        changedSinceBackup = false;
        spoiledBackups.Reset();
        backupRound++;
    }

    /// <summary>
    /// After a crash: asks for each song that has a backup copy, Restore or Discard. Restore opens the copy and stops asking (a second song would
    /// have to wait for this one); Cancel keeps all copies for the next start. True when a song was restored.
    /// </summary>
    public bool OfferLeftOverBackups()
    {
        backups.TrimSetAside();
        // Before the copies are offered: a save that was cut off is finished, and the copies it makes old go.
        CutSaveLine = CutSaves.Finish(editorSettings(), new SongSaver(), backups);
        SayCutSaves();
        var offers = backups.LeftOver(out var unreadableNames, out var damagedMessages);
        // A window of its own: the Editor's line is emptied by the song that is opened next, and is not seen on the start page.
        ShowUnreadableCopies(unreadableNames.Select(backups.UnreadableMessage).Concat(damagedMessages));
        foreach (var backup in offers)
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
                SayCutSaves();
                return true;
            }
        }

        return false;
    }

    /// <summary>What was done about saves that were cut off before the start, or "".</summary>
    public string CutSaveLine { get; private set; } = "";

    /// <summary>Shows that line; opening a song clears the lines above the music, so it is said again after one.</summary>
    public void SayCutSaves() => ShowDropSentence(CutSaveLine);

    /// <summary>"Reopen last song" at the start: the line about cut off saves stays above the song.</summary>
    public void OpenLastSong(string path) => OpenPath(path, SayCutSaves);

    /// <summary>
    /// Opens a song and runs <paramref name="whenShown"/> once it is the open song: not after a question about unsaved changes was answered Cancel, and
    /// not for a file that cannot be read.
    /// </summary>
    public void OpenPathThen(string path, Action? whenShown) =>
        OpenPath(path, () =>
        {
            if (IsOpenSong(path))
            {
                whenShown?.Invoke();
            }
        });

    /// <summary>A song that cannot be read: when it has a backup copy, asks to restore it. True when the question was answered with Restore and the copy opened.</summary>
    private bool OfferBackupFor(string path)
    {
        var backup = backups.For(path, out var unreadableNames);
        ShowUnreadableCopies(unreadableNames.Select(backups.UnreadableMessage));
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

    private static void ShowUnreadableCopies(IEnumerable<string> sentences)
    {
        string text = string.Join(" ", sentences);
        if (text.Length > 0)
        {
            Dialogs.ShowMessage(text);
        }
    }

    private static ThreeWayChoice AskRestore(Backup backup) =>
        Dialogs.AskThreeWay(EditorBackups.RestoreQuestion(backup), "Restore", "Discard");

    /// <summary>Opens the copy as the song with unsaved changes (the blue dot is on; Save goes to the song's own file). Its copies stay until the song is saved or closed.</summary>
    private bool Restore(Backup backup)
    {
        var (songsFolder, saveFolder) = folders();
        var result = EditorBackups.Restore(backup, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder));
        if (result.Song is null)
        {
            // The copy cannot be read after all: the next older copy of the song is tried; with none left the copies are removed.
            var older = backups.Newest(backup.Info);
            if (older is not null && older.FilePath != backup.FilePath)
            {
                return Restore(older);
            }

            Show(older is null ? new EditorSongResult(null, backups.UnreadableMessage(backup.Info.Name)) : result);
            return false;
        }

        Show(result);
        backups.Claim(backup);

        // A restored new song goes on under the id its copies already have.
        newSongId = backup.Info.NewSongId;
        screen!.History.MarkUnsaved();
        changedSinceBackup = false;
        RefreshToolbar();
        return true;
    }
}

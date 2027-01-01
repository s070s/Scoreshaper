using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which song a backup copy belongs to. A saved song is told by its path; a new song that has no file yet by an id the Editor made up. Name is for the question.</summary>
public sealed record BackupInfo(string SongPath, string NewSongId, string Name, FileStamp? Stamp = null);

/// <summary>The newest backup copy of one song: the song it belongs to and the file that holds the copy.</summary>
public sealed record Backup(BackupInfo Info, string FilePath);

/// <summary>The bytes of a backup copy made from the song, or null and why the song could not be written.</summary>
public sealed record BackupCopy(byte[]? Bytes, string Problem, Exception? Error = null);

/// <summary>Whether a failed backup is told: once, and again only after one has worked or another song was opened.</summary>
public sealed class BackupWarning
{
    private bool isTold;

    /// <summary>The sentence to show for the outcome of one backup ("" = it worked), or "" when nothing is to be said.</summary>
    public string Next(string problem)
    {
        if (problem.Length == 0)
        {
            isTold = false;
            return "";
        }

        if (isTold)
        {
            return "";
        }

        isTold = true;
        return problem;
    }

    public void AnotherSong() => isTold = false;
}

/// <summary>
/// Backup copies made beside the window that an edit spoiled, counted in a row. Someone who edits without a pause would never get a copy that way,
/// so after <see cref="MostSpoiledInARow"/> of them the next copy is made on the window's thread (one short freeze, as all copies were before).
/// A copy that was made, on either thread, starts the count again.
/// </summary>
public sealed class SpoiledBackups
{
    public const int MostSpoiledInARow = 3;

    private int spoiledInARow;

    /// <summary>True when the next copy is made on the window's thread, which no edit can spoil.</summary>
    public bool IsNextMadeOnWindowThread => spoiledInARow >= MostSpoiledInARow;

    /// <summary>
    /// A copy was thrown away because the song changed while it was made. Only an edit counts: a drawing changes the song for a moment, and drawings
    /// (a page turned while playing) must not lead to the copy that holds the window.
    /// </summary>
    public void Spoiled(bool byEdit)
    {
        if (byEdit)
        {
            spoiledInARow++;
        }
    }

    /// <summary>A copy was made (beside the window or on its thread), or the song's copies were removed: the count starts again.</summary>
    public void Reset() => spoiledInARow = 0;
}

/// <summary>
/// Backup copies of the unsaved changes of the Editor's song (ED-RECOVER). Each copy is a Guitar Pro file in the backup folder, written under a
/// temporary name first so a crash never leaves a half file; the last three of a song are kept. A small ".song" file next to the copies says
/// which song they belong to. A copy still there at the next start means the Editor did not close normally. The folder is passed in, so tests never touch the real one.
/// </summary>
/// <param name="isDemo">The Demo Editor never saves, so it keeps no backup copies and offers none.</param>
public sealed class EditorBackups(string folder, bool? isDemo = null)
{
    public const int DefaultMinutes = 5;
    public const int LeastMinutes = 1;
    public const int MostMinutes = 30;
    public const int KeepPerSong = 3;

    private const string SongFileChangedSentence =
        "The song file was changed by another program or another computer since you opened it. Restore shows your own state; use Save as to keep both.";

    private const string CopyEnding = ".gp";
    private const string InfoEnding = ".song";
    private const string SetAsideEnding = ".unreadable";
    private const int MostSetAside = 20;
    private const string UnnamedSong = "Untitled";
    private const int HashLetters = 8;
    private const int LongestNameLetters = 40;
    private const string BackupFolderName = "Backups";

    private readonly bool demo = isDemo ?? ProductInfo.IsDemo;

    // The copy files this window wrote or restored: closing a song removes these and no others, so the copies a crash left stay.
    private readonly HashSet<string> ownCopies = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Why the last copy could not be written, for the log; null after one that worked.</summary>
    public Exception? LastError { get; private set; }

    /// <summary>%LocalAppData%\ScoreShaper\Backups, next to the logs.</summary>
    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductInfo.Name, BackupFolderName);

    /// <summary>The time between two backups: the setting, kept between 1 and 30 minutes.</summary>
    public static TimeSpan IntervalFor(int minutes) => TimeSpan.FromMinutes(Math.Clamp(minutes, LeastMinutes, MostMinutes));

    /// <summary>A backup is written when the song has unsaved changes that no backup holds yet (never in the Demo).</summary>
    public static bool IsDue(bool demoEdition, bool hasUnsavedChanges, bool changedSinceBackup) => !demoEdition && hasUnsavedChanges && changedSinceBackup;

    /// <summary>
    /// Asks about unsaved changes. When Windows is ending, a copy that is due is started first, because the question may never be answered.
    /// </summary>
    public static bool AskWithCopyFirst(bool isWindowsEnding, bool demoEdition, bool hasUnsavedChanges, bool changedSinceBackup, Action startCopy, Func<bool> ask)
    {
        if (isWindowsEnding && IsDue(demoEdition, hasUnsavedChanges, changedSinceBackup))
        {
            startCopy();
        }

        return ask();
    }

    /// <summary>
    /// What a tick of the backup timer does. A change that a window only shows over a saved song is not kept. A song that is clean again after a change (saved,
    /// or undone by hand) needs no copy of this session any more.
    /// </summary>
    public static BackupTick TickFor(bool demoEdition, bool hasUnsavedChanges, bool changedSinceBackup, bool isShownOverSavedSong)
    {
        if (isShownOverSavedSong)
        {
            return BackupTick.Nothing;
        }

        if (IsDue(demoEdition, hasUnsavedChanges, changedSinceBackup))
        {
            return BackupTick.Copy;
        }

        return changedSinceBackup && !hasUnsavedChanges ? BackupTick.RemoveCopies : BackupTick.Nothing;
    }

    /// <summary>"Restore the unsaved changes of Test Track 03.gp?" with what the two answers do.</summary>
    public static string RestoreQuestion(Backup backup)
    {
        string madeAt = File.GetLastWriteTime(backup.FilePath).ToString("d MMMM, HH:mm", CultureInfo.InvariantCulture);
        string question = $"Restore the unsaved changes of {backup.Info.Name}?\n\nScoreShaper closed before they were saved, but it kept a copy. Discard deletes the copy."
            + $"\n\nCopy of {madeAt}.";
        return IsSongFileChanged(backup.Info) ? $"{question} {SongFileChangedSentence}" : question;
    }

    // The stamp says what the song's file looked like for this copy. Times of the two files are not compared: a sync program touches them.
    private static bool IsSongFileChanged(BackupInfo info) => info.Stamp is { } stamp && File.Exists(info.SongPath) && stamp.IsChanged(info.SongPath);

    /// <summary>Writes a new backup copy of the song and removes the older ones beyond the last three. "" when done, otherwise why not (the older copies stay).</summary>
    public string Write(BackupInfo info, Score score, AudioCheck? audioCheck = null)
    {
        if (demo)
        {
            return "";
        }

        var copy = MakeCopy(score, audioCheck);
        return Write(info, copy);
    }

    /// <summary>
    /// The bytes of a backup copy of the song, or why there are none. Only reads the song and touches no file: this is the slow part (alphaTab
    /// writes a 1000-bar song in about 5 seconds), so the Editor makes it on a pool thread.
    /// </summary>
    public static BackupCopy MakeCopy(Score score, AudioCheck? audioCheck = null)
    {
        try
        {
            // The copy holds the exact MIDI values too (BR-GG11), so a restored song keeps what the roll gave its notes.
            byte[] bytes = NotePerformanceEntry.AddTo(EmptySpaceFile.Write(score, () => GuitarProWriter.ToBytes(score)), score);
            // A song made from audio keeps its notes to check in the copy, so a restored song still stays out of runs.
            return new BackupCopy(audioCheck is null ? bytes : AudioCheckFile.AddTo(bytes, audioCheck), "");
        }
        catch (Exception error)
        {
            // Writing the song can fail in many ways; a backup must never stop the Editor, so every one becomes a sentence.
            return new BackupCopy(null, CannotWrite(error), error);
        }
    }

    /// <summary>Writes a copy made by <see cref="MakeCopy"/> and removes the older ones beyond the last three. "" when done, otherwise why not (the older copies stay).</summary>
    public string Write(BackupInfo info, BackupCopy copy)
    {
        if (demo)
        {
            return "";
        }

        LastError = copy.Error;
        if (copy.Bytes is null)
        {
            return copy.Problem;
        }

        try
        {
            Directory.CreateDirectory(folder);
            string baseName = BaseNameOf(info);
            WriteInfo(Path.Combine(folder, baseName + InfoEnding), JsonSerializer.Serialize(info));
            var copies = CopiesOf(baseName);
            int nextNumber = copies.Count == 0 ? 1 : NumberOf(copies[^1]) + 1;
            string copyFile = Path.Combine(folder, $"{baseName}.{nextNumber:D6}{CopyEnding}");
            SafeFile.WriteAllBytes(copyFile, copy.Bytes);
            ownCopies.Add(copyFile);
            // Only this window's copies make room: one that waits for an answer is never removed for a newer one.
            var own = OwnCopiesOf(baseName);
            own.Take(own.Count - KeepPerSong).ToList().ForEach(DeleteCopy);
            return "";
        }
        catch (Exception error)
        {
            // A full disk, a locked file or a missing right; the backup must never stop the Editor either.
            LastError = error;
            return CannotWrite(error);
        }
    }

    // Nobody asked for this copy, so "choose another folder" would make no sense.
    private static string CannotWrite(Exception error) => ErrorText.Describe(error, "The backup copy could not be written", "Save the song now.");

    /// <summary>All copies of a song depend on this small file, so it is only written when it is missing or says something else.</summary>
    private static void WriteInfo(string path, string json)
    {
        if (!File.Exists(path) || File.ReadAllText(path, Encoding.UTF8) != json)
        {
            SafeFile.WriteAllText(path, json, new UTF8Encoding(false));
        }
    }

    /// <summary>Deletes every backup copy of the song: it was saved or deleted, or the musician chose Discard. The Demo removes none.</summary>
    public void Remove(BackupInfo info)
    {
        if (demo || !Directory.Exists(folder))
        {
            return;
        }

        string baseName = BaseNameOf(info);
        if (IsInfoDamaged(baseName))
        {
            return;
        }

        // A copy that was set aside stays: only TrimSetAside takes one away.
        foreach (string file in Directory.GetFiles(folder, baseName + ".*").Where(file => IsPartOf(file, baseName) && !file.EndsWith(SetAsideEnding, StringComparison.OrdinalIgnoreCase)))
        {
            DeleteCopy(file);
        }
    }

    // Copies whose ".song" file is damaged were never offered, so they stay until a backup writes the file anew.
    private bool IsInfoDamaged(string baseName)
    {
        string infoFile = Path.Combine(folder, baseName + InfoEnding);
        return File.Exists(infoFile) && ReadInfo(infoFile) is null;
    }

    /// <summary>The song is closed without a save: removes the copies this window wrote or restored. Those a crash left are offered again.</summary>
    public void RemoveOwn(BackupInfo info)
    {
        string baseName = BaseNameOf(info);
        if (demo || IsInfoDamaged(baseName))
        {
            return;
        }

        OwnCopiesOf(baseName).ForEach(DeleteCopy);
        if (CopiesOf(baseName).Count == 0)
        {
            Remove(info);
        }
    }

    /// <summary>The restored copy and the older ones of its song are this window's from now on: closing the song removes them.</summary>
    public void Claim(Backup backup)
    {
        int restored = NumberOf(backup.FilePath);
        foreach (string copy in CopiesOf(BaseNameOf(backup.Info)).Where(copy => NumberOf(copy) <= restored))
        {
            ownCopies.Add(copy);
        }
    }

    /// <summary>Whether the song with this file has a copy that this window did not write or restore: it still waits for an answer.</summary>
    public bool HasWaiting(string songPath) => !demo && CopiesOf(BaseNameOf(new BackupInfo(songPath, "", ""))).Any(copy => !ownCopies.Contains(copy));

    /// <summary>
    /// A renamed song keeps its copies: they take the new name with their numbers, and the ".song" file is written for the new path. A copy
    /// that cannot be renamed stays under the old name.
    /// </summary>
    public void MoveTo(string oldPath, string newPath)
    {
        string oldBase = BaseNameOf(new BackupInfo(oldPath, "", ""));
        var copies = CopiesOf(oldBase);
        if (demo || copies.Count == 0 || IsInfoDamaged(oldBase))
        {
            return;
        }

        // The renamed file is the same file, so what it looked like when it was read goes with it.
        var stamp = ReadInfo(Path.Combine(folder, oldBase + InfoEnding))?.Stamp;
        var newInfo = new BackupInfo(newPath, "", Path.GetFileName(newPath), stamp);
        string newBase = BaseNameOf(newInfo);
        try
        {
            WriteInfo(Path.Combine(folder, newBase + InfoEnding), JsonSerializer.Serialize(newInfo));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }

        // Only the capitals changed: the files are the same ones.
        if (string.Equals(oldBase, newBase, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        copies.ForEach(copy => TryMove(copy, Path.Combine(folder, newBase + Path.GetFileName(copy)[oldBase.Length..])));
        if (CopiesOf(oldBase).Count == 0)
        {
            TryDelete(Path.Combine(folder, oldBase + InfoEnding));
        }
    }

    private void TryMove(string from, string to)
    {
        try
        {
            File.Move(from, to);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // It stays under the old name; the rename of the song counts as done all the same.
            return;
        }

        if (ownCopies.Remove(from))
        {
            ownCopies.Add(to);
        }
    }

    private void DeleteCopy(string file)
    {
        TryDelete(file);
        ownCopies.Remove(file);
    }

    /// <summary>The copies of the song that this window wrote or restored, the oldest first.</summary>
    private List<string> OwnCopiesOf(string baseName) => [.. CopiesOf(baseName).Where(ownCopies.Contains)];

    /// <summary>Deletes every backup copy of the song with this file.</summary>
    public void RemoveFor(string songPath) => Remove(new BackupInfo(songPath, "", ""));

    /// <summary>"The backup copy of Test Track 03.gp could not be read. It was set aside in ..." with the folder.</summary>
    public string UnreadableMessage(string name) => $"The backup copy of {name} could not be read. It was set aside in {folder}.";

    /// <summary>
    /// Once at the start, before the copies are looked at: of the copies that were set aside, the 20 set aside last stay. A running number in the
    /// name says which those are, as dates can be old or wrong.
    /// </summary>
    public void TrimSetAside()
    {
        if (!demo)
        {
            SetAsideFiles().OrderByDescending(NumberOf).Skip(MostSetAside).ToList().ForEach(TryDelete);
        }
    }

    /// <summary>A save that was cut off is finished: the copies written before the saved file was are older than the song and go.</summary>
    public void RemoveOlderThan(string songPath, DateTime writtenUtc)
    {
        var info = new BackupInfo(songPath, "", "");
        string baseName = BaseNameOf(info);
        if (demo || IsInfoDamaged(baseName))
        {
            return;
        }

        CopiesOf(baseName).Where(copy => File.GetLastWriteTimeUtc(copy) < writtenUtc).ToList().ForEach(DeleteCopy);
        if (CopiesOf(baseName).Count == 0)
        {
            Remove(info);
        }
    }

    private string[] SetAsideFiles() => Directory.Exists(folder) ? Directory.GetFiles(folder, "*" + SetAsideEnding) : [];

    /// <summary>A copy that did not open may be fine another time, so it is renamed, never deleted. No name is taken twice.</summary>
    private void SetAside(string copy)
    {
        int next = SetAsideFiles().Select(NumberOf).DefaultIfEmpty(0).Max() + 1;
        string name = $"{Path.GetFileNameWithoutExtension(copy)}.{next:D4}{SetAsideEnding}";
        ownCopies.Remove(copy);
        TryMove(copy, Path.Combine(folder, name));
    }

    /// <summary>The newest copy of every song that has one, the newest song first: at the start of the app these are the songs of a crash.</summary>
    public List<Backup> LeftOver() => LeftOver(out _);

    /// <summary>
    /// Like <see cref="LeftOver()"/>, and the names of the songs whose copies could all not be read: those copies are set aside here.
    /// </summary>
    public List<Backup> LeftOver(out List<string> unreadableNames) => LeftOver(out unreadableNames, out _);

    /// <summary>
    /// Like <see cref="LeftOver(out List{string})"/>, and one sentence for each song whose ".song" file is damaged: its
    /// copies cannot be offered and stay in the folder.
    /// </summary>
    public List<Backup> LeftOver(out List<string> unreadableNames, out List<string> damagedMessages)
    {
        var found = new List<Backup>();
        unreadableNames = [];
        damagedMessages = [];
        if (demo || !Directory.Exists(folder))
        {
            return found;
        }

        foreach (string infoFile in Directory.GetFiles(folder, "*" + InfoEnding))
        {
            var info = ReadInfo(infoFile);
            if (info is null)
            {
                string baseName = Path.GetFileNameWithoutExtension(infoFile);
                if (CopiesOf(baseName).Count > 0)
                {
                    damagedMessages.Add(DamagedInfoMessage(NameOfBase(baseName)));
                }

                continue;
            }

            if (CopiesOf(BaseNameOf(info)).Count == 0)
            {
                continue;
            }

            var newest = Newest(info);
            if (newest is null)
            {
                unreadableNames.Add(info.Name);
                continue;
            }

            found.Add(newest);
        }

        return [.. found.OrderByDescending(backup => File.GetLastWriteTimeUtc(backup.FilePath))];
    }

    private string DamagedInfoMessage(string name) =>
        $"The backup copies of {name} cannot be offered: the file that says which song they belong to is damaged. They stay in {folder}.";

    /// <summary>The song's name in a base name, which ends in "-" and the short code of its path.</summary>
    private static string NameOfBase(string baseName) => baseName.Length > HashLetters + 1 ? baseName[..^(HashLetters + 1)] : baseName;

    /// <summary>The newest copy of the song that can be read (an older one when the newest is damaged). A copy that cannot be read is set aside; when none can be read the result is null.</summary>
    public Backup? Newest(BackupInfo info)
    {
        foreach (string copy in Enumerable.Reverse(CopiesOf(BaseNameOf(info))))
        {
            if (CanRead(copy))
            {
                return new Backup(info, copy);
            }

            SetAside(copy);
        }

        // Every copy is set aside, so nothing is left that needs the file naming the song.
        string baseName = BaseNameOf(info);
        if (CopiesOf(baseName).Count == 0)
        {
            TryDelete(Path.Combine(folder, baseName + InfoEnding));
        }

        return null;
    }

    private static bool CanRead(string copyFile) => EditorSongs.Open(copyFile, "", "").Song is not null;

    /// <summary>The copy of the song with this file, or null. Used when the song cannot be read.</summary>
    public Backup? For(string songPath) => For(songPath, out _);

    /// <summary>
    /// Like <see cref="For(string)"/>, and the names of the songs (any song) whose copies could all not be read: looking for one song sets
    /// those aside too, so this is the only time they can be told.
    /// </summary>
    public Backup? For(string songPath, out List<string> unreadableNames) =>
        LeftOver(out unreadableNames).FirstOrDefault(backup => backup.Info.SongPath.Length > 0 && SongFiles.SamePath(backup.Info.SongPath, songPath));

    /// <summary>Opens the backup copy as the song it belongs to: its file and place are the song's own, so a save goes there.</summary>
    public static EditorSongResult Restore(Backup backup, string songsFolder, string saveFolder)
    {
        var opened = EditorSongs.Open(backup.FilePath, songsFolder, saveFolder);
        if (opened.Song is null)
        {
            return opened;
        }

        NotePerformanceEntry.ApplyTo(backup.FilePath, opened.Song.Score);
        bool hasOwnMarks = NotePerformanceEntry.ApplyMarksTo(backup.FilePath, opened.Song.Score);
        string path = backup.Info.SongPath;
        var place = path.Length == 0 ? SongPlace.New : EditorSongs.PlaceOf(path, songsFolder, saveFolder);
        // The copy's own stamp says nothing about the song's file; the one kept with the copy does.
        return new EditorSongResult(opened.Song with { FilePath = path, Place = place, Stamp = backup.Info.Stamp, HasOwnMarks = hasOwnMarks }, "");
    }

    /// <summary>The start of every file name of the song: its name and a short code of its path, so two songs with one name in two folders never meet.</summary>
    private static string BaseNameOf(BackupInfo info)
    {
        bool isNew = info.SongPath.Length == 0;
        string identity = isNew ? "new:" + info.NewSongId : Path.GetFullPath(info.SongPath).ToUpperInvariant();
        string code = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..HashLetters];
        string name = isNew ? UnnamedSong : Path.GetFileNameWithoutExtension(info.SongPath);
        char[] invalidLetters = Path.GetInvalidFileNameChars();
        string cleanName = string.Concat(name.Select(letter => invalidLetters.Contains(letter) || letter == '.' ? '_' : letter));
        return $"{Music.TextCut.At(cleanName, LongestNameLetters)}-{code}";
    }

    /// <summary>The copies of the song, the oldest first (the number in the name only grows).</summary>
    private List<string> CopiesOf(string baseName) => Directory.Exists(folder)
        ? [.. Directory.GetFiles(folder, baseName + ".*" + CopyEnding).Where(file => IsPartOf(file, baseName) && NumberOf(file) > 0).OrderBy(NumberOf)]
        : [];

    // A name like "Song-1A2B3C4D.000007.gp" or "Song-1A2B3C4D.song"; another song's name cannot start with this song's code. Capitals do not count:
    // a rename that changes only them leaves the old files.
    private static bool IsPartOf(string file, string baseName) => Path.GetFileName(file).StartsWith(baseName + ".", StringComparison.OrdinalIgnoreCase);

    private static int NumberOf(string copyFile) =>
        int.TryParse(Path.GetExtension(Path.GetFileNameWithoutExtension(copyFile)).TrimStart('.'), out int number) ? number : 0;

    private static BackupInfo? ReadInfo(string infoFile)
    {
        try
        {
            var info = JsonSerializer.Deserialize<BackupInfo>(File.ReadAllText(infoFile, Encoding.UTF8));
            return info is { SongPath: not null, NewSongId: not null, Name: not null } ? info : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A copy that cannot be deleted now is offered again at the next start; nothing is lost.
        }
    }
}

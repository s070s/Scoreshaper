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
public sealed record BackupInfo(string SongPath, string NewSongId, string Name);

/// <summary>The newest backup copy of one song: the song it belongs to and the file that holds the copy.</summary>
public sealed record Backup(BackupInfo Info, string FilePath);

/// <summary>The bytes of a backup copy made from the song, or null and why the song could not be written.</summary>
public sealed record BackupCopy(byte[]? Bytes, string Problem);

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

    /// <summary>A copy was thrown away because an edit changed the song while it was made.</summary>
    public void Spoiled() => spoiledInARow++;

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

    private const string CopyEnding = ".gp";
    private const string InfoEnding = ".song";
    private const string UnnamedSong = "Untitled";
    private const int HashLetters = 8;
    private const int LongestNameLetters = 40;
    private const string BackupFolderName = "Backups";

    private readonly bool demo = isDemo ?? ProductInfo.IsDemo;

    /// <summary>%LocalAppData%\ScoreShaper\Backups, next to the logs.</summary>
    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductInfo.Name, BackupFolderName);

    /// <summary>The time between two backups: the setting, kept between 1 and 30 minutes.</summary>
    public static TimeSpan IntervalFor(int minutes) => TimeSpan.FromMinutes(Math.Clamp(minutes, LeastMinutes, MostMinutes));

    /// <summary>A backup is written when the song has unsaved changes that no backup holds yet (never in the Demo).</summary>
    public static bool IsDue(bool demoEdition, bool hasUnsavedChanges, bool changedSinceBackup) => !demoEdition && hasUnsavedChanges && changedSinceBackup;

    /// <summary>"Restore the unsaved changes of Test Track 03.gp?" with what the two answers do.</summary>
    public static string RestoreQuestion(string name) =>
        $"Restore the unsaved changes of {name}?\n\nScoreShaper closed before they were saved, but it kept a copy. Discard deletes the copy.";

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
            return new BackupCopy(null, CannotWrite(error));
        }
    }

    /// <summary>Writes a copy made by <see cref="MakeCopy"/> and removes the older ones beyond the last three. "" when done, otherwise why not (the older copies stay).</summary>
    public string Write(BackupInfo info, BackupCopy copy)
    {
        if (demo)
        {
            return "";
        }

        if (copy.Bytes is null)
        {
            return copy.Problem;
        }

        try
        {
            Directory.CreateDirectory(folder);
            string baseName = BaseNameOf(info);
            SafeFile.WriteAllText(Path.Combine(folder, baseName + InfoEnding), JsonSerializer.Serialize(info), new UTF8Encoding(false));
            var copies = CopiesOf(baseName);
            int nextNumber = copies.Count == 0 ? 1 : NumberOf(copies[^1]) + 1;
            SafeFile.WriteAllBytes(Path.Combine(folder, $"{baseName}.{nextNumber:D6}{CopyEnding}"), copy.Bytes);
            copies.Take(copies.Count - (KeepPerSong - 1)).ToList().ForEach(TryDelete);
            return "";
        }
        catch (Exception error)
        {
            // A full disk, a locked file or a missing right; the backup must never stop the Editor either.
            return CannotWrite(error);
        }
    }

    private static string CannotWrite(Exception error) => ErrorText.Describe(error, "The backup copy could not be written");

    /// <summary>Deletes every backup copy of the song (it was saved, closed, renamed or deleted).</summary>
    public void Remove(BackupInfo info)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        string baseName = BaseNameOf(info);
        foreach (string file in Directory.GetFiles(folder, baseName + ".*").Where(file => IsPartOf(file, baseName)))
        {
            TryDelete(file);
        }
    }

    /// <summary>Deletes every backup copy of the song with this file.</summary>
    public void RemoveFor(string songPath) => Remove(new BackupInfo(songPath, "", ""));

    /// <summary>"The backup copy of Test Track 03.gp could not be read, so it was removed."</summary>
    public static string UnreadableMessage(string name) => $"The backup copy of {name} could not be read, so it was removed.";

    /// <summary>The newest copy of every song that has one, the newest song first: at the start of the app these are the songs of a crash.</summary>
    public List<Backup> LeftOver() => LeftOver(out _);

    /// <summary>
    /// Like <see cref="LeftOver()"/>, and the names of the songs whose copies could all not be read: those copies are removed here.
    /// </summary>
    public List<Backup> LeftOver(out List<string> unreadableNames)
    {
        var found = new List<Backup>();
        unreadableNames = [];
        if (demo || !Directory.Exists(folder))
        {
            return found;
        }

        foreach (string infoFile in Directory.GetFiles(folder, "*" + InfoEnding))
        {
            var info = ReadInfo(infoFile);
            if (info is null || CopiesOf(BaseNameOf(info)).Count == 0)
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

    /// <summary>The newest copy of the song that can be read (an older one when the newest is damaged). When none can be read, all copies of the song are removed and the result is null.</summary>
    public Backup? Newest(BackupInfo info)
    {
        foreach (string copy in Enumerable.Reverse(CopiesOf(BaseNameOf(info))))
        {
            if (CanRead(copy))
            {
                return new Backup(info, copy);
            }
        }

        Remove(info);
        return null;
    }

    private static bool CanRead(string copyFile) => EditorSongs.Open(copyFile, "", "").Song is not null;

    /// <summary>The copy of the song with this file, or null. Used when the song cannot be read.</summary>
    public Backup? For(string songPath) =>
        LeftOver().FirstOrDefault(backup => backup.Info.SongPath.Length > 0 && SongFiles.SamePath(backup.Info.SongPath, songPath));

    /// <summary>Opens the backup copy as the song it belongs to: its file and place are the song's own, so a save goes there.</summary>
    public static EditorSongResult Restore(Backup backup, string songsFolder, string saveFolder)
    {
        var opened = EditorSongs.Open(backup.FilePath, songsFolder, saveFolder);
        if (opened.Song is null)
        {
            return opened;
        }

        NotePerformanceEntry.ApplyTo(backup.FilePath, opened.Song.Score);
        string path = backup.Info.SongPath;
        var place = path.Length == 0 ? SongPlace.New : EditorSongs.PlaceOf(path, songsFolder, saveFolder);
        return new EditorSongResult(opened.Song with { FilePath = path, Place = place }, "");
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
        return $"{(cleanName.Length > LongestNameLetters ? cleanName[..LongestNameLetters] : cleanName)}-{code}";
    }

    /// <summary>The copies of the song, the oldest first (the number in the name only grows).</summary>
    private List<string> CopiesOf(string baseName) => Directory.Exists(folder)
        ? [.. Directory.GetFiles(folder, baseName + ".*" + CopyEnding).Where(file => IsPartOf(file, baseName) && NumberOf(file) > 0).OrderBy(NumberOf)]
        : [];

    // A name like "Song-1A2B3C4D.000007.gp" or "Song-1A2B3C4D.song"; another song's name cannot start with this song's code.
    private static bool IsPartOf(string file, string baseName) => Path.GetFileName(file).StartsWith(baseName + ".", StringComparison.Ordinal);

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

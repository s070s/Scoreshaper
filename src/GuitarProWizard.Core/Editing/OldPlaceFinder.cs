using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A song that was moved in Windows under the same name: what is kept for it (parts, track colours, pitch ranges, backing audio, pin,
/// recent list and view) is still under the old path. It is looked for when the song is opened and no list knows the new path.
/// </summary>
public static class OldPlaceFinder
{
    public const string TakenOverLine = "The parts, colours and recording of this song were taken over from its old place.";

    /// <summary>
    /// The old path of a song that was just opened, or null when nothing is to take over. A new song has no file, and a temporary copy is
    /// not the song's new home. It reads the lists and looks at the disk, so the window calls it off its thread. A search that fails is
    /// logged and gives null: the song opens without it.
    /// </summary>
    /// <param name="listedSongs">A copy of the pinned songs, the recent songs and the songs with a remembered view.</param>
    /// <param name="storeFolder">Where the four files of kept things are (null = next to settings.json).</param>
    /// <param name="writeLog">Where the details of a failure go (null = <see cref="CrashLog"/>); tests pass a fake.</param>
    public static string? FindFor(EditorSong? song, IReadOnlyList<string> listedSongs, string songsFolder, string saveFolder, string? storeFolder = null,
        Func<Exception, string, string>? writeLog = null)
    {
        if (song is null || song.FilePath.Length == 0 || song.Place == SongPlace.TemporaryCopy)
        {
            return null;
        }

        try
        {
            var stores = new MovedSongs(
                new PartStore(storeFolder), new TrackColourStore(storeFolder), new TrackRangeStore(storeFolder), new BackingAudioStore(storeFolder));
            return Find(song.FilePath, listedSongs.Concat(stores.Paths), songsFolder, saveFolder);
        }
        catch (Exception error)
        {
            // Nobody waits for the opening, so an error left alone would keep the song from ever showing.
            (writeLog ?? CrashLog.Write)(error, "song opening: looking for its old place");
            return null;
        }
    }

    /// <summary>
    /// The one path among <paramref name="keptPaths"/> the song had before: the same file name, the file gone although its drive is there, and
    /// on the same side of the save folder. Of several, the only one below the songs folder. Null when a list knows the song's path already.
    /// </summary>
    /// <param name="fileIsThere">Whether a file exists; asked only about songs of the same name. Tests pass a fake.</param>
    /// <param name="driveIsThere">Whether a drive or network folder is connected; tests pass a fake.</param>
    public static string? Find(string songPath, IEnumerable<string> keptPaths, string songsFolder, string saveFolder,
        Func<string, bool>? fileIsThere = null, Func<string, bool>? driveIsThere = null)
    {
        string fullSongPath = Path.GetFullPath(songPath);
        var paths = keptPaths.Where(path => path.Length > 0).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // What the new place has already stays as it is.
        if (paths.Contains(fullSongPath, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        string name = Path.GetFileName(fullSongPath);
        bool isInSaveFolder = EditorSongs.PlaceOf(fullSongPath, songsFolder, saveFolder) == SongPlace.SaveFolder;
        var hasDrive = driveIsThere ?? Directory.Exists;
        var hasFile = fileIsThere ?? File.Exists;
        // Names first, so the disk is asked only about songs of the same name.
        var candidates = paths
            .Where(path => Path.GetFileName(path).Equals(name, StringComparison.OrdinalIgnoreCase))
            .Where(path => (EditorSongs.PlaceOf(path, songsFolder, saveFolder) == SongPlace.SaveFolder) == isInSaveFolder)
            .Where(path => hasDrive(Path.GetPathRoot(path) ?? "") && !hasFile(path))
            .ToList();
        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        var inSongsFolder = candidates.Where(path => SourceScanner.IsSameOrInside(path, songsFolder)).ToList();
        return inSongsFolder.Count == 1 ? inSongsFolder[0] : null;
    }

    /// <summary>
    /// Moves everything kept under the old path to the song's path, as a rename in the files panel does. Returns <see cref="TakenOverLine"/>
    /// when parts, colours or the recording came along, else "". A list that cannot be written keeps its old entry. A failure is logged and
    /// gives "", so the song is still shown.
    /// </summary>
    public static string TakeOver(EditorSettings editor, string oldPath, string songPath, string? storeFolder = null,
        Func<Exception, string, string>? writeLog = null)
    {
        try
        {
            EditorFileActions.UpdateLists(editor, oldPath, new FileOutcome(FileOutcomeKind.Renamed, NewPath: songPath), storeFolder);
            var audio = new BackingAudioStore(storeFolder);
            FindMovedRecording(audio, oldPath, songPath);
            bool hasTakenOver = new PartStore(storeFolder).HasParts(songPath)
                || new TrackColourStore(storeFolder).Has(songPath)
                || audio.Load(songPath) is not null;
            return hasTakenOver ? TakenOverLine : "";
        }
        catch (Exception error)
        {
            (writeLog ?? CrashLog.Write)(error, "song opening: taking over from its old place");
            return "";
        }
    }

    /// <summary>A recording that lay in the song's old folder or below it and was moved with the song is found at the same place beside it.</summary>
    private static void FindMovedRecording(BackingAudioStore audio, string oldPath, string songPath)
    {
        if (audio.Load(songPath) is not { } entry || File.Exists(entry.Path))
        {
            return;
        }

        var move = new FolderMove(Path.GetDirectoryName(oldPath)!, Path.GetDirectoryName(songPath)!, IsOldDriveMissing: false);
        if (move.NewPathFor(entry.Path) is { } newAudioPath)
        {
            audio.Save(songPath, newAudioPath, entry.OffsetSeconds);
        }
    }
}

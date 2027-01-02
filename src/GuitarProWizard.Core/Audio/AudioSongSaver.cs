using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Audio;

/// <summary>What one save of a song made from audio gave: the new file, or the one plain sentence that says why there is none.</summary>
public sealed record AudioSaveResult(string Path, string Problem)
{
    public bool Saved => Problem.Length == 0;
}

/// <summary>
/// Saves the songs of one audio run as .gp files in the "From audio" folder of the songs folder, named after the sound file. The
/// song and its check entry (the unsure notes) are written in one safe write. A song from audio saved in the Demo cannot be opened
/// for saving in the editor (see <c>EditorSaving</c>). In the Demo the song takes one of its places; the saved song shares it, so a run may use the
/// song, and the same sound file may be made into a song again.
/// </summary>
/// <param name="demoSongs">The Demo's count of saved songs; null = the one of this PC (no limit in the full version).</param>
public sealed class AudioSongSaver(DemoSongCount? demoSongs = null)
{
    private readonly DemoSongCount places = demoSongs ?? new DemoSongCount();
    // Shared by the saves of one run, so two sound files with the same name never take the same file name.
    private readonly HashSet<string> usedPaths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>"" when the songs folder is a full path; else the plain sentence that asks for one (a relative folder would save next to the program).</summary>
    public static string FolderProblem(string songsFolder) =>
        Path.IsPathFullyQualified(songsFolder.Trim()) ? "" : AudioChoice.NoSongsFolder;

    /// <summary>Why the Demo cannot make a song from this sound file, said before the long work; "" when it can, and always in the full version.</summary>
    public string LimitProblem(string soundFilePath)
    {
        if (!places.IsLimited)
        {
            return "";
        }

        DemoCount count = places.Read();
        if (count.Problem.Length > 0)
        {
            return count.Problem;
        }

        return count.Left > 0 || count.Has(soundFilePath) ? "" : AllPlacesUsed(count.Places);
    }

    private static string AllPlacesUsed(int songs) =>
        $"The {songs} songs of the Demo are used, so it cannot make a song from this sound file. {DemoLimits.FullVersionSentence("has no such limit")}";

    /// <param name="songsFolder">The songs folder as it is now; the "From audio" folder is made inside it when needed.</param>
    public AudioSaveResult Save(AudioSong song, string soundFilePath, string songsFolder)
    {
        string folderProblem = FolderProblem(songsFolder);
        if (folderProblem.Length > 0)
        {
            return new AudioSaveResult("", folderProblem);
        }

        string folder = EditorFiles.AudioFolderOf(songsFolder);
        string path = PlanPath(songsFolder, folder, soundFilePath);
        if (DragMidi.IsTooLong(path))
        {
            return new AudioSaveResult("", SongSaver.PathTooLongMessage);
        }

        string problem = places.IsLimited ? WriteInTheDemo(song, folder, path, soundFilePath) : Write(song, folder, path);
        return new AudioSaveResult(problem.Length > 0 ? "" : path, problem);
    }

    private string WriteInTheDemo(AudioSong song, string folder, string path, string soundFilePath)
    {
        string soundId = DemoSongCount.IdOf(soundFilePath);
        // A sound file that is gone since it was listened to is known by its name.
        string id = soundId.Length > 0 ? soundId : soundFilePath;
        PlaceTaken taken = places.Take(id);
        if (taken is PlaceTaken.None or PlaceTaken.CountNotKept)
        {
            return taken == PlaceTaken.None ? AllPlacesUsed(places.Places) : places.Problem;
        }

        string problem = Write(song, folder, path);
        if (problem.Length == 0)
        {
            places.Keep(DemoSongCount.IdOf(path), id);
        }
        else if (taken == PlaceTaken.New)
        {
            places.GiveBack(id);
        }

        return problem;
    }

    /// <summary>The name the song gets in the songs folder, without ".gp" and before a number for a taken name.</summary>
    /// <param name="songsFolder">The songs folder as it is now; while it is not a full path the name is not cut to fit.</param>
    public static string PlannedName(string songsFolder, string soundFilePath)
    {
        // The whole name of the sound file stays: the date and the take at its end tell two recordings apart.
        string name = FileNamer.SafeName(Path.GetFileNameWithoutExtension(soundFilePath));
        if (FolderProblem(songsFolder).Length > 0)
        {
            return name;
        }

        return FileNamer.FitFileName(EditorFiles.AudioFolderOf(songsFolder), name, GuitarProWriter.Extension);
    }

    /// <summary>The path for the song: the planned name, with a number added when it is taken.</summary>
    private string PlanPath(string songsFolder, string folder, string soundFilePath)
    {
        string name = PlannedName(songsFolder, soundFilePath);
        string plannedPath = Path.Combine(folder, name + GuitarProWriter.Extension);
        return FileNamer.ResolveConflict(plannedPath, ExistingFileMode.AddNumber, usedPaths) ?? plannedPath;
    }

    private static string Write(AudioSong song, string folder, string path)
    {
        try
        {
            byte[] bytes = GuitarProWriter.ToBytes(song.Score);
            var unsureNotes = song.UnsureMarks.ToList();
            Directory.CreateDirectory(folder);
            AudioCheckFile.Write(path, bytes, new AudioCheck(unsureNotes.Count == 0, unsureNotes));
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return SongSaver.WriteProblem(error, path);
        }
        catch (InvalidDataException error)
        {
            return ErrorText.Describe(error, "The song could not be written", ErrorText.TryAgainOrSupport);
        }
    }
}

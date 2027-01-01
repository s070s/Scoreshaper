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
/// for saving in the editor (see <c>EditorSaving</c>).
/// </summary>
public sealed class AudioSongSaver
{
    // Shared by the saves of one run, so two sound files with the same name never take the same file name.
    private readonly HashSet<string> usedPaths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>"" when the songs folder is a full path; else the plain sentence that asks for one (a relative folder would save next to the program).</summary>
    public static string FolderProblem(string songsFolder) =>
        Path.IsPathFullyQualified(songsFolder.Trim()) ? "" : AudioChoice.NoSongsFolder;

    /// <param name="songsFolder">The songs folder as it is now; the "From audio" folder is made inside it when needed.</param>
    public AudioSaveResult Save(AudioSong song, string soundFilePath, string songsFolder)
    {
        string folderProblem = FolderProblem(songsFolder);
        if (folderProblem.Length > 0)
        {
            return new AudioSaveResult("", folderProblem);
        }

        string folder = Path.Combine(songsFolder, EditorFiles.FromAudioFolder);
        string path = PlanPath(songsFolder, folder, soundFilePath);
        if (DragMidi.IsTooLong(path))
        {
            return new AudioSaveResult("", SongSaver.PathTooLongMessage);
        }

        string problem = Write(song, folder, path);
        if (problem.Length > 0)
        {
            return new AudioSaveResult("", problem);
        }

        return new AudioSaveResult(path, "");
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

        return FileNamer.FitFileName(Path.Combine(songsFolder, EditorFiles.FromAudioFolder), name, GuitarProWriter.Extension);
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

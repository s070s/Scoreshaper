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
/// song and its check entry (the unsure notes) are written in one safe write. The Demo saves at most <see cref="ProductInfo.DemoSongsPerRun"/>
/// songs per run; a song from audio saved in the Demo cannot be opened for saving in the editor (see <c>EditorSaving</c>).
/// </summary>
/// <param name="songsFolder">The songs folder; the "From audio" folder is made inside it when needed.</param>
/// <param name="songLimit">Songs one run may save; null = the edition's limit (none in the full version).</param>
public sealed class AudioSongSaver(string songsFolder, int? songLimit = null)
{
    private readonly int? limit = songLimit ?? ProductInfo.SongsPerRunLimit;

    // Shared by the saves of one run, so two sound files with the same name never take the same file name.
    private readonly HashSet<string> usedPaths = new(StringComparer.OrdinalIgnoreCase);
    private int savedCount;

    /// <summary>"" when the songs folder is a full path; else the plain sentence that asks for one (a relative folder would save next to the program).</summary>
    public static string FolderProblem(string songsFolder) =>
        Path.IsPathFullyQualified(songsFolder.Trim()) ? "" : AudioChoice.NoSongsFolder;

    public AudioSaveResult Save(AudioSong song, string soundFilePath)
    {
        string folderProblem = FolderProblem(songsFolder);
        if (folderProblem.Length > 0)
        {
            return new AudioSaveResult("", folderProblem);
        }

        if (limit is int songsPerRun && savedCount >= songsPerRun)
        {
            return new AudioSaveResult("", BatchProcessor.OverTheLimitReason(songsPerRun));
        }

        string folder = Path.Combine(songsFolder, EditorFiles.FromAudioFolder);
        string path = PlanPath(folder, soundFilePath);
        if ((path + SafeFile.TemporaryEnding).Length > DragMidi.LongestPath)
        {
            return new AudioSaveResult("", SongSaver.PathTooLongMessage);
        }

        string problem = Write(song, folder, path);
        if (problem.Length > 0)
        {
            return new AudioSaveResult("", problem);
        }

        savedCount++;
        return new AudioSaveResult(path, "");
    }

    /// <summary>The path for the song: the sound file's name, made safe and short, with a number added when the name is taken.</summary>
    private string PlanPath(string folder, string soundFilePath)
    {
        string name = Path.GetFileNameWithoutExtension(soundFilePath);
        name = FileNamer.SafeName(FileNamer.Shorten(name, FileNamer.MaxSongNameLength));
        name = FileNamer.FitFileName(folder, name, GuitarProWriter.Extension);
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

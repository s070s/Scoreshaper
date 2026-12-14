using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Editing;

/// <summary>What Save does next for a target file.</summary>
public enum SaveStep
{
    /// <summary>The Demo Editor never saves.</summary>
    Blocked,

    /// <summary>The file cannot be saved as it is (a new song, or a type other than .gp and .mid): the musician picks a file first.</summary>
    ChooseFile,

    /// <summary>A song is there: the save-over question comes first.</summary>
    AskSaveOver,

    /// <summary>Nothing is there: the song can be written.</summary>
    Write,
}

/// <summary>
/// The words and decisions of saving in the Editor (ED-SAVE): which step a Save takes, the save-over and leave questions, the
/// file name and type of a Save as. The window asks the questions and calls <see cref="SongSaver"/>.
/// </summary>
public static class EditorSaving
{
    /// <summary>The line of the Demo Editor, next to the Buy button.</summary>
    public const string DemoLine = "The Demo Editor does not save. The full version saves your songs.";

    /// <summary>The file types of Save as, in the order of the file dialog's choices.</summary>
    public static readonly IReadOnlyList<string> SaveEndings = [GuitarProWriter.Extension, MidiWriter.Extension];

    private const string CopyWord = " copy";
    private const string UnnamedSong = "Untitled";

    /// <summary>The step for saving to this path (the song's own file, or the one chosen in Save as).</summary>
    public static SaveStep StepFor(string targetPath, bool isDemo)
    {
        if (isDemo)
        {
            return SaveStep.Blocked;
        }

        if (!HasSaveEnding(targetPath))
        {
            return SaveStep.ChooseFile;
        }

        return File.Exists(targetPath) ? SaveStep.AskSaveOver : SaveStep.Write;
    }

    /// <summary>"Save over Test Track 03.gp?" with where the song is and what happens to the old version (for good on a drive without a Recycle Bin).</summary>
    public static string SaveOverQuestion(string targetPath, string songsFolder, string saveFolder, bool hasRecycleBin)
    {
        string where = EditorSongs.PlaceOf(targetPath, songsFolder, saveFolder) switch
        {
            SongPlace.SongsFolder => "your songs folder",
            SongPlace.SaveFolder => "the folder where ScoreShaper saves its songs",
            _ => "another folder",
        };
        string fate = hasRecycleBin
            ? "The old version goes to the Recycle Bin, so you can get it back from there."
            : "This drive has no Recycle Bin, so the old version is deleted for good.";
        return $"Save over {Path.GetFileName(targetPath)}?\n\nThis song is in {where}. {fate}";
    }

    /// <summary>"Save changes to Test Track 03.gp?"; the Demo cannot save, so it only says the changes are lost.</summary>
    public static string LeaveQuestion(string songName, bool isDemo) => isDemo
        ? $"Close {songName} and lose the changes?\n\n{DemoLine}"
        : $"Save changes to {songName}?\n\nIf you do not save, the changes are lost.";

    /// <summary>The name the questions use: the file's name, or the song's title for a new song that has no file yet.</summary>
    public static string NameOf(string filePath, string title)
    {
        if (filePath.Length > 0)
        {
            return Path.GetFileName(filePath);
        }

        return string.IsNullOrWhiteSpace(title) ? UnnamedSong : title;
    }

    /// <summary>The name the Save as dialog starts with: the song's file name (a copy gets " copy"), or its title as a .gp file.</summary>
    public static string SuggestedName(string filePath, string title, bool isCopy)
    {
        string name = filePath.Length > 0 ? Path.GetFileNameWithoutExtension(filePath) : NameOf("", title);
        string ending = HasSaveEnding(filePath) ? Path.GetExtension(filePath) : SaveEndings[0];
        char[] invalidLetters = Path.GetInvalidFileNameChars();
        string cleanName = string.Concat(name.Select(letter => invalidLetters.Contains(letter) ? '_' : letter));
        return cleanName + (isCopy ? CopyWord : "") + ending;
    }

    /// <summary>The path to save to: a name that already ends in .gp or .mid stays as typed, otherwise the chosen file type's ending is added (choice is 1-based, as the file dialog counts).</summary>
    public static string TargetPath(string chosenPath, int fileTypeChoice)
    {
        if (HasSaveEnding(chosenPath))
        {
            return chosenPath;
        }

        int index = Math.Clamp(fileTypeChoice - 1, 0, SaveEndings.Count - 1);
        return chosenPath + SaveEndings[index];
    }

    /// <summary>"Saved Test Track 03.gp." or, for a copy, "Saved a copy as Test Track 03 copy.gp.".</summary>
    public static string SavedLine(string path, bool isCopy) =>
        isCopy ? $"Saved a copy as {Path.GetFileName(path)}." : $"Saved {Path.GetFileName(path)}.";

    private static bool HasSaveEnding(string path) =>
        SaveEndings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}

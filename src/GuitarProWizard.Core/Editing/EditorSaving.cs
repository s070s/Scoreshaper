using System.Globalization;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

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

    /// <summary>The open song's own file is not in its folder any more: ask before a new one is made.</summary>
    AskSaveAgain,

    /// <summary>The folder of the file is not there: offer another place.</summary>
    FolderMissing,
}

/// <summary>Why the Editor is left: another page of the window keeps the song open, the rest close it.</summary>
public enum EditorLeaving { PageChange, SongGoesAway }

/// <summary>The saved line of the notice, and the folder its Open folder button shows ("" for no button).</summary>
public sealed record SavedPlace(string Line, string Folder);

/// <summary>The two buttons of the save-over question besides Cancel, and which of them means a new song.</summary>
public sealed record SaveOverAnswers(string First, string Second, bool IsNewSongFirst);

/// <summary>
/// The words and decisions of saving in the Editor (ED-SAVE): which step a Save takes, the save-over and leave questions, the
/// file name and type of a Save as. The window asks the questions and calls <see cref="SongSaver"/>.
/// </summary>
public static class EditorSaving
{
    /// <summary>The line of the Demo Editor, next to the Buy button.</summary>
    public const string DemoLine = "The Demo Editor does not save, export or print. The full version does.";

    /// <summary>The file types of Save as, in the order of the file dialog's choices.</summary>
    public static readonly IReadOnlyList<string> SaveEndings = [GuitarProWriter.Extension, MidiWriter.Extension];

    private const string CopyWord = " copy";
    private const string NewSongTip = "New song, not saved yet";
    private const string UnnamedSong = "Untitled";

    /// <summary>
    /// The step for saving to this path (the song's own file, or the one chosen in Save as). <paramref name="openSongPath"/> is the open
    /// song's own file for a plain Save, else "".
    /// </summary>
    public static SaveStep StepFor(string targetPath, bool isDemo, string openSongPath = "")
    {
        if (isDemo)
        {
            return SaveStep.Blocked;
        }

        if (!HasSaveEnding(targetPath))
        {
            return SaveStep.ChooseFile;
        }

        if (!Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(targetPath))))
        {
            return SaveStep.FolderMissing;
        }

        if (File.Exists(targetPath))
        {
            return SaveStep.AskSaveOver;
        }

        return IsGoneFromItsFolder(targetPath, openSongPath) ? SaveStep.AskSaveAgain : SaveStep.Write;
    }

    /// <summary>True when the path is the file of the open song, in any capitals and spelling; a song without a file has none.</summary>
    public static bool IsOwnFile(string path, string openSongPath) =>
        openSongPath.Length > 0 && Path.GetFullPath(path).Equals(Path.GetFullPath(openSongPath), StringComparison.OrdinalIgnoreCase);

    /// <summary>Unsaved changes are asked about only when the song goes away: another song, New, Close song, closing the program.</summary>
    public static bool AsksBeforeLeaving(EditorLeaving leaving) => leaving == EditorLeaving.SongGoesAway;

    /// <summary>The path a plain Save writes to. A temporary copy has none, so the musician picks a file.</summary>
    public static string PlainSavePath(EditorSong? song) => song is null || song.Place == SongPlace.TemporaryCopy ? "" : song.FilePath;

    /// <summary>"The folder of this song is not there: D:\Songs." with what to do about it.</summary>
    public static string FolderMissingQuestion(string targetPath) =>
        $"The folder of this song is not there: {Path.GetDirectoryName(Path.GetFullPath(targetPath))}\n\nIf it is on a drive, connect the drive and save again. Or choose another place for the song.";

    /// <summary>
    /// The name to suggest after "Save as a new song" turned the file <paramref name="refusedPath"/> down: "Song 2.gp", "Song 3.gp" ...
    /// The refused name counts as taken also when no file is there.
    /// </summary>
    public static string NextFreeName(string refusedPath, Func<string, bool> isThere)
    {
        string folder = Path.GetDirectoryName(refusedPath) ?? "";
        string name = Path.GetFileNameWithoutExtension(refusedPath);
        string ending = Path.GetExtension(refusedPath);
        for (int number = 2; ; number++)
        {
            string fileName = string.Create(CultureInfo.InvariantCulture, $"{name} {number}{ending}");
            if (!isThere(Path.Combine(folder, fileName)))
            {
                return fileName;
            }
        }
    }

    /// <summary>Where the Save as and export windows start: the folder of the open song's file; for a new song, a temporary copy or a folder that is gone the songs folder, else Documents.</summary>
    public static string StartFolder(EditorSong? song, string songsFolder, string documentsFolder)
    {
        string songPath = PlainSavePath(song);
        string songFolder = Path.GetDirectoryName(songPath) ?? "";
        if (Directory.Exists(songFolder))
        {
            return songFolder;
        }

        return Directory.Exists(songsFolder) ? songsFolder : documentsFolder;
    }

    private static bool IsGoneFromItsFolder(string targetPath, string openSongPath) =>
        openSongPath.Length > 0 && SongFiles.SamePath(openSongPath, targetPath);

    /// <summary>"Idea.gp is not in its folder any more." with what saving it here again does.</summary>
    public static string GoneQuestion(string targetPath)
    {
        string name = Path.GetFileName(targetPath);
        return $"{name} is not in its folder any more. It was renamed, moved or deleted after you opened it. If you save it here again, a new {name} is made; a renamed or moved file stays as it is.";
    }

    /// <summary>
    /// "Save over Test Track 03.gp?" with where the song is and what happens to the old version (for good on a drive without a Recycle Bin),
    /// then what the old file holds that cannot be kept (<see cref="GuitarProFileLosses"/>), when there is something. With
    /// <paramref name="changedOutsideAt"/> the question says instead that the file was changed after the song was opened.
    /// </summary>
    public static string SaveOverQuestion(string targetPath, string songsFolder, string saveFolder, bool hasRecycleBin, string lostSentence = "",
        DateTime? changedOutsideAt = null)
    {
        if (changedOutsideAt is { } changedAt)
        {
            return ChangedOutsideQuestion(targetPath, changedAt, hasRecycleBin, lostSentence);
        }

        string where = EditorSongs.PlaceOf(targetPath, songsFolder, saveFolder) switch
        {
            SongPlace.SongsFolder => "your songs folder",
            SongPlace.SaveFolder => "the folder where ScoreShaper saves its songs",
            _ => "another folder",
        };
        string fate = hasRecycleBin
            ? "The old version goes to the Recycle Bin, so you can get it back from there."
            : "This drive has no Recycle Bin, so the old version is deleted for good.";
        string question = $"Save over {Path.GetFileName(targetPath)}?\n\nThis song is in {where}. {fate} {lostSentence}".TrimEnd();
        return question + EditorFiles.FolderSentence(targetPath);
    }

    private static string ChangedOutsideQuestion(string targetPath, DateTime changedAt, bool hasRecycleBin, string lostSentence)
    {
        string fate = hasRecycleBin ? "goes to the Recycle Bin" : "is deleted for good";
        string when = changedAt.ToString("d MMM, HH:mm", CultureInfo.InvariantCulture);
        string question = $"{Path.GetFileName(targetPath)} was changed by another program or another computer after you opened it ({when}). If you save over it, that newer version {fate}. {lostSentence}".TrimEnd();
        return question + EditorFiles.FolderSentence(targetPath);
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

    /// <summary>The title of the window: the open file first while the Editor shows a song ("Solo 2.gp - ScoreShaper 2.10.0"), else only the product and its version.</summary>
    public static string WindowTitle(bool showsSong, string filePath, string title, string productAndVersion) =>
        showsSong ? $"{NameOf(filePath, title)} - {productAndVersion}" : productAndVersion;

    /// <summary>What the place beside the song's title says about the file: its whole path.</summary>
    public static string FileTip(string filePath) => filePath.Length > 0 ? filePath : NewSongTip;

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

    /// <summary>
    /// "Saved Test Track 03.gp." or, for a copy, "Saved a copy as Test Track 03 copy.gp."; when the file box chose the place, the folder is
    /// named too.
    /// </summary>
    public static string SavedLine(string path, bool isCopy, bool isPicked = false)
    {
        string saved = isCopy ? $"Saved a copy as {Path.GetFileName(path)}" : $"Saved {Path.GetFileName(path)}";
        return isPicked ? $"{saved} in {FolderNameOf(path)}." : $"{saved}.";
    }

    private static string FolderNameOf(string path)
    {
        string folder = Path.GetDirectoryName(path) ?? "";
        string name = Path.GetFileName(folder);
        // A drive has no name of its own, so it stands as it is (E:\).
        return name.Length > 0 ? name : folder;
    }

    /// <summary>The one builder of the saved line after a save in the Editor, with what it says about an older file that stays.</summary>
    public static SavedPlace Saved(string openedPath, string path, bool isCopy, bool isPicked, string songsFolder, string saveFolder)
    {
        string line = SavedLine(path, isCopy, isPicked);
        if (!isCopy && LeavesOlderSong(openedPath, path, songsFolder, saveFolder))
        {
            line += $" The old {Path.GetFileName(openedPath)} is still in your songs folder and counts as a song of its own. To keep only the new one, delete the old one in the files panel.";
        }

        return new SavedPlace(line, isPicked ? Path.GetDirectoryName(path) ?? "" : "");
    }

    /// <summary>The song came from a file of another kind that runs read, and both files are in the songs folder, so a run takes both.</summary>
    private static bool LeavesOlderSong(string openedPath, string path, string songsFolder, string saveFolder)
    {
        string openedEnding = Path.GetExtension(openedPath);
        bool isOtherKind = InputFileTypes.All.Contains(openedEnding, StringComparer.OrdinalIgnoreCase)
            && !openedEnding.Equals(GuitarProWriter.Extension, StringComparison.OrdinalIgnoreCase)
            && !openedEnding.Equals(Path.GetExtension(path), StringComparison.OrdinalIgnoreCase);
        return isOtherKind && File.Exists(openedPath)
            && EditorSongs.PlaceOf(openedPath, songsFolder, saveFolder) == SongPlace.SongsFolder
            && EditorSongs.PlaceOf(path, songsFolder, saveFolder) == SongPlace.SongsFolder;
    }

    /// <summary>When something cannot be kept or the file was changed outside, a new song is the first and so the suggested button.</summary>
    public static SaveOverAnswers AnswersFor(string lostSentence, bool isChangedOutside = false)
    {
        const string SaveOver = "Save over it";
        const string NewSong = "Save as a new song";
        bool isNewSongFirst = lostSentence.Length > 0 || isChangedOutside;
        return isNewSongFirst ? new(NewSong, SaveOver, IsNewSongFirst: true) : new(SaveOver, NewSong, IsNewSongFirst: false);
    }

    /// <summary>For a Guitar Pro save under a new name: what the file the song was opened from holds and the new one does not, else "".</summary>
    public static string LostFromOpenedFile(string openedPath, string targetPath)
    {
        bool isNewGuitarProFile = openedPath.Length > 0
            && Path.GetExtension(targetPath).Equals(GuitarProWriter.Extension, StringComparison.OrdinalIgnoreCase)
            && !Path.GetFullPath(openedPath).Equals(Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase);
        return isNewGuitarProFile ? GuitarProFileLosses.Sentence(openedPath) : "";
    }

    /// <summary>The saved line, then what was rounded and what the new file does not hold.</summary>
    public static string SavedNotice(string savedLine, string roundingWarning, string lostSentence)
    {
        string[] sentences = [savedLine, roundingWarning, lostSentence];
        return string.Join(" ", sentences.Where(sentence => sentence.Length > 0));
    }

    private static bool HasSaveEnding(string path) =>
        SaveEndings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}

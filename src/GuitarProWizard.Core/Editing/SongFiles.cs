using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the musician has agreed to in the confirmation dialog; every answer starts as No.</summary>
/// <param name="ReplaceExisting">Rename: a song with the new name may be replaced (it goes to the Recycle Bin).</param>
/// <param name="ConfirmedForGood">A file may be gone for good; needed only on a drive without a Recycle Bin.</param>
public sealed record FileAnswers(bool ReplaceExisting = false, bool ConfirmedForGood = false);

/// <summary>"" in Problem when it worked, otherwise why not (the sentence says what was changed, if anything); Path is the song's file after the call.</summary>
public sealed record FileChange(string Problem, string Path);

/// <summary>
/// Renames and deletes song files for the editor. A file that is replaced or deleted goes to the Recycle Bin, on a drive without one only
/// after "for good" was confirmed. Every problem is one plain sentence and changes nothing. The caller asks the musician first.
/// </summary>
/// <param name="moveToRecycleBin">The Recycle Bin move (returns "" or why not); tests pass a fake.</param>
/// <param name="hasRecycleBin">Whether the file's drive has a Recycle Bin; tests pass a fake.</param>
/// <param name="isDemo">The Demo edition never renames or deletes.</param>
public sealed class SongFiles(Func<string, string>? moveToRecycleBin = null, Func<string, bool>? hasRecycleBin = null, bool? isDemo = null)
{
    public const string DemoMessage = "The Demo does not rename or delete songs. The full version does.";
    public const string MissingFileMessage = "The file is not there any more. Nothing was changed.";
    private const string NoRecycleBinMessage = "This drive has no Recycle Bin, so the file would be gone for good. Nothing was changed.";

    private static readonly string[] ReservedNames =
        ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];

    private readonly Func<string, string> moveOldFile = moveToRecycleBin ?? RecycleBin.Move;
    private readonly Func<string, bool> driveHasRecycleBin = hasRecycleBin ?? RecycleBin.HasRecycleBin;
    private readonly bool demo = isDemo ?? ProductInfo.IsDemo;

    /// <summary>The song's file under a new name in the same folder; the extension stays. Without ReplaceExisting a clash is refused.</summary>
    public FileChange Rename(string path, string newName, FileAnswers? answers = null)
    {
        answers ??= new FileAnswers();
        string name = NameWithoutEnding(path, newName);
        string newPath = NewPathFor(path, newName);
        string problem = demo ? DemoMessage : CheckRename(path, name, newPath);
        bool isOtherSongInTheBin = false;
        if (problem.Length == 0 && !SamePath(path, newPath) && File.Exists(newPath))
        {
            bool goesToTheBin = driveHasRecycleBin(newPath);
            problem = CheckReplacing(newPath, answers);
            isOtherSongInTheBin = problem.Length == 0 && goesToTheBin;
        }

        if (problem.Length == 0)
        {
            problem = Move(path, newPath, isOtherSongInTheBin);
        }

        return new FileChange(problem, problem.Length == 0 ? newPath : path);
    }

    /// <summary>Moves the song's file to the Recycle Bin; on a drive without one it is deleted only with ConfirmedForGood.</summary>
    public string Delete(string path, FileAnswers? answers = null)
    {
        if (demo)
        {
            return DemoMessage;
        }

        if (!File.Exists(path))
        {
            return MissingFileMessage;
        }

        bool hasBin = driveHasRecycleBin(path);
        if (!hasBin && answers?.ConfirmedForGood != true)
        {
            return NoRecycleBinMessage;
        }

        if (!SongSaver.IsFree(path))
        {
            return LockedMessage(path, "deleted");
        }

        string moved = hasBin ? moveOldFile(path) : DeleteForGood(path);
        return moved.Length == 0 ? "" : $"The file \"{Path.GetFileName(path)}\" could not be deleted: {moved}";
    }

    /// <summary>The arguments for explorer.exe that open the file's folder with the file selected.</summary>
    public static string ShowInFolder(string path) => $"/select,\"{Path.GetFullPath(path)}\"";

    /// <summary>The path the song gets when renamed: the same folder, the typed name (an ending that matches is not added twice) and the song's own extension.</summary>
    public static string NewPathFor(string path, string newName) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)) ?? "", NameWithoutEnding(path, newName).Trim() + Path.GetExtension(path));

    /// <summary>"" when the typed name can be a song's name, otherwise one plain sentence (empty, a character a file name cannot have, a name Windows keeps for itself).</summary>
    public static string NameProblem(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return "Type a name for the song.";
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return $"A name cannot have these characters: {SettingsValidator.InvalidCharactersText}, \\ or /.";
        }

        string firstPart = trimmed.Split('.')[0].TrimEnd();
        return ReservedNames.Contains(firstPart, StringComparer.OrdinalIgnoreCase)
            ? $"\"{firstPart}\" is a name Windows keeps for itself. Type another name."
            : "";
    }

    public static bool SamePath(string first, string second) =>
        Path.GetFullPath(first).Equals(Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);

    private static string NameWithoutEnding(string path, string newName)
    {
        string extension = Path.GetExtension(path);
        return newName.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? newName[..^extension.Length] : newName;
    }

    private static string LockedMessage(string path, string verb) =>
        $"The file \"{Path.GetFileName(path)}\" cannot be {verb}: it is read-only or open in another program. Nothing was changed.";

    private static string CheckRename(string path, string name, string newPath)
    {
        if (!File.Exists(path))
        {
            return MissingFileMessage;
        }

        string nameProblem = NameProblem(name);
        if (nameProblem.Length > 0)
        {
            return nameProblem;
        }

        if (DragMidi.IsTooLong(newPath))
        {
            return SongSaver.PathTooLongMessage;
        }

        return SongSaver.IsFree(path) ? "" : LockedMessage(path, "renamed");
    }

    /// <summary>The song that already has the new name: the musician must have agreed, and it must be free to go to the Recycle Bin.</summary>
    private string CheckReplacing(string newPath, FileAnswers answers)
    {
        if (!answers.ReplaceExisting)
        {
            return $"A song named {Path.GetFileNameWithoutExtension(newPath)} already exists.";
        }

        if (!driveHasRecycleBin(newPath) && !answers.ConfirmedForGood)
        {
            return NoRecycleBinMessage;
        }

        if (!SongSaver.IsFree(newPath))
        {
            return LockedMessage(newPath, "replaced");
        }

        string moved = driveHasRecycleBin(newPath) ? moveOldFile(newPath) : "";
        return moved.Length == 0 ? "" : $"The old file could not be moved to the Recycle Bin, so nothing was changed: {moved}";
    }

    private static string Move(string path, string newPath, bool isOtherSongInTheBin)
    {
        if (Path.GetFullPath(path) == newPath)
        {
            return "";
        }

        try
        {
            SongSaver.MoveWithRetries(path, newPath);
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            string done = isOtherSongInTheBin ? "The song that had the new name is in the Recycle Bin." : "Nothing was changed.";
            return $"The file \"{Path.GetFileName(path)}\" could not be renamed: the folder is read-only or the file is open in another program. {done}";
        }
    }

    private static string DeleteForGood(string path)
    {
        try
        {
            File.Delete(path);
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ErrorText.Describe(error, $"The file \"{Path.GetFileName(path)}\" could not be deleted", ErrorText.TryAgainOrSupport);
        }
    }
}

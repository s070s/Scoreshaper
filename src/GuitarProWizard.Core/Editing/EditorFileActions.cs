using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>The questions the Editor's file actions ask; the window shows them, tests answer them.</summary>
public interface IFileQuestions
{
    /// <summary>The rename question with a name field that starts with <paramref name="currentName"/>. Returns the typed name, or null for Cancel. <paramref name="check"/> gives "" or why a name does not do; the window keeps asking until it does.</summary>
    string? AskName(string question, string currentName, Func<string, string> check);

    /// <summary>A question with the action's button and Cancel; true when the musician chose the action.</summary>
    bool Confirm(string question, string actionText);

    /// <summary>The song open in the Editor is about to be replaced or deleted: true when it has changes that are not saved (a running take counts).</summary>
    bool OpenSongHasChanges();
}

/// <summary>What a rename or delete did.</summary>
public enum FileOutcomeKind { Unchanged, Renamed, Deleted, Failed }

/// <summary>Message is the plain sentence of what was done, or of the failure. NewPath is the renamed file. OpenSongAffected: the song open in the Editor was renamed, replaced or deleted. OpenSongRenamed: it was the renamed file itself, so the Editor keeps it as it is under the new name.</summary>
public sealed record FileOutcome(FileOutcomeKind Kind, string Message = "", string NewPath = "", bool OpenSongAffected = false, bool OpenSongRenamed = false);

/// <summary>
/// Rename, Delete and Show in folder for a song of the files panel (ED-FILES): the words of the questions, the order of asking and what
/// the Editor must do afterwards. Nothing changes before the musician said yes; <see cref="SongFiles"/> does the change and the Recycle Bin move.
/// A renamed song keeps its backup copies under the new name, a deleted or replaced one loses them (<paramref name="backups"/>; none in tests
/// that do not look at them).
/// </summary>
public sealed class EditorFileActions(IFileQuestions questions, SongFiles? songFiles = null, Func<string, bool>? hasRecycleBin = null, bool? isDemo = null,
    EditorBackups? backups = null)
{
    private readonly SongFiles files = songFiles ?? new SongFiles();
    private readonly Func<string, bool> driveHasRecycleBin = hasRecycleBin ?? RecycleBin.HasRecycleBin;
    private readonly bool demo = isDemo ?? ProductInfo.IsDemo;

    /// <summary>"Rename Test Track 04.gp?" with the new name field.</summary>
    public static string RenameQuestion(string path) =>
        $"Rename {Path.GetFileName(path)}?\n\nType the new name. The ending {Path.GetExtension(path)} stays.{EditorFiles.FolderSentence(path)}";

    /// <summary>"Replace Test Track 05.gp?": a song has the new name already; its fate depends on the drive.</summary>
    public static string ReplaceQuestion(string newPath, bool hasBin, bool hasWaitingCopy = false, bool losesChanges = false)
    {
        string fate = hasBin
            ? "The old song goes to the Recycle Bin, so you can get it back from there."
            : "This drive has no Recycle Bin, so the old song is deleted for good.";
        return $"Replace {Path.GetFileName(newPath)}?\n\nA song with this name is already there. {fate}{LostChangesWarning(losesChanges)}{WaitingCopyWarning(hasWaitingCopy)}";
    }

    /// <summary>"Move Test Track 04.gp to the Recycle Bin?"; on a drive without one it says "for good".</summary>
    public static string DeleteQuestion(string path, bool hasBin, bool hasWaitingCopy = false, bool losesChanges = false)
    {
        string question = hasBin
            ? $"Move {Path.GetFileName(path)} to the Recycle Bin?\n\nYou can get it back from there."
            : $"Delete {Path.GetFileName(path)} for good?\n\nThis drive has no Recycle Bin, so the song cannot be got back.";
        return question + LostChangesWarning(losesChanges) + WaitingCopyWarning(hasWaitingCopy) + EditorFiles.FolderSentence(path);
    }

    private static string LostChangesWarning(bool losesChanges) => losesChanges ? " Your unsaved changes to it are lost." : "";

    /// <summary>The extra paragraph when unsaved changes that nobody answered for go with the song.</summary>
    private static string WaitingCopyWarning(bool hasWaitingCopy) => hasWaitingCopy
        ? "\n\nScoreShaper still keeps unsaved changes of this song from before it closed. They are deleted for good."
        : "";

    private static string DeletedLine(string path, bool hasBin) =>
        hasBin ? $"Moved {Path.GetFileName(path)} to the Recycle Bin." : $"Deleted {Path.GetFileName(path)} for good.";

    /// <summary>The text of the button that does the delete.</summary>
    public static string DeleteButtonText(bool hasBin) => hasBin ? "Move to Recycle Bin" : "Delete for good";

    /// <summary>Rename: asks for the name, asks to replace a song that has it (the question names the unsaved changes of the open song), then renames.</summary>
    /// <param name="openSongPath">Asked after the questions: a song that was still being read may have arrived under one of them.</param>
    public FileOutcome Rename(string path, Func<string> openSongPath)
    {
        if (demo)
        {
            return new FileOutcome(FileOutcomeKind.Failed, SongFiles.DemoMessage);
        }

        if (!File.Exists(path))
        {
            return new FileOutcome(FileOutcomeKind.Failed, SongFiles.MissingFileMessage);
        }

        if (AskNewName(path, openSongPath) is not var (typedName, newPath, replaces, hasBin))
        {
            return new FileOutcome(FileOutcomeKind.Unchanged);
        }

        string openPath = openSongPath();
        bool affectsOpenSong = IsOpenSong(openPath, path) || (replaces && IsOpenSong(openPath, newPath));
        // The renamed song itself stays open with its changes.
        bool openSongRenamed = IsOpenSong(openPath, path);

        // The question said "for good" on a drive without a Recycle Bin, so the Replace answer is that agreement.
        var change = files.Rename(path, typedName, new FileAnswers(ReplaceExisting: replaces, ConfirmedForGood: !hasBin));
        if (change.Problem.Length > 0)
        {
            return new FileOutcome(FileOutcomeKind.Failed, change.Problem);
        }

        // The copies of a replaced song would be offered for the wrong music.
        if (replaces)
        {
            backups?.RemoveFor(change.Path);
        }

        backups?.MoveTo(path, change.Path);
        return new FileOutcome(FileOutcomeKind.Renamed, $"Renamed to {Path.GetFileName(change.Path)}.", change.Path, affectsOpenSong, OpenSongRenamed: openSongRenamed);
    }

    /// <summary>What was agreed about the new name of a renamed song.</summary>
    private sealed record NewName(string TypedName, string NewPath, bool Replaces, bool HasBin);

    // Cancel at "Replace?" brings the name box back with what was typed; Cancel in the name box (or the old name) ends it.
    private NewName? AskNewName(string path, Func<string> openSongPath)
    {
        string shownName = Path.GetFileNameWithoutExtension(path);
        while (true)
        {
            string? typedName = questions.AskName(RenameQuestion(path), shownName, SongFiles.NameProblem);
            if (typedName is null || Path.GetFullPath(path) == SongFiles.NewPathFor(path, typedName))
            {
                return null;
            }

            string newPath = SongFiles.NewPathFor(path, typedName);
            bool replaces = !SongFiles.SamePath(path, newPath) && File.Exists(newPath);
            bool hasBin = !replaces || driveHasRecycleBin(newPath);
            bool losesChanges = replaces && IsOpenSong(openSongPath(), newPath) && questions.OpenSongHasChanges();
            if (!replaces || questions.Confirm(ReplaceQuestion(newPath, hasBin, HasWaitingCopy(newPath), losesChanges), "Replace"))
            {
                return new NewName(typedName, newPath, replaces, hasBin);
            }

            shownName = typedName;
        }
    }

    /// <summary>Delete: asks once (the question names the unsaved changes of the open song), then moves the file to the Recycle Bin (for good only on a drive without one).</summary>
    public FileOutcome Delete(string path, Func<string> openSongPath)
    {
        if (demo)
        {
            return new FileOutcome(FileOutcomeKind.Failed, SongFiles.DemoMessage);
        }

        if (!File.Exists(path))
        {
            return new FileOutcome(FileOutcomeKind.Failed, SongFiles.MissingFileMessage);
        }

        bool hasBin = driveHasRecycleBin(path);
        bool losesChanges = IsOpenSong(openSongPath(), path) && questions.OpenSongHasChanges();
        if (!questions.Confirm(DeleteQuestion(path, hasBin, HasWaitingCopy(path), losesChanges), DeleteButtonText(hasBin)))
        {
            return new FileOutcome(FileOutcomeKind.Unchanged);
        }

        // Asked again: a song that was still being read may have arrived under the question.
        bool affectsOpenSong = IsOpenSong(openSongPath(), path);

        string problem = files.Delete(path, new FileAnswers(ConfirmedForGood: !hasBin));
        if (problem.Length > 0)
        {
            return new FileOutcome(FileOutcomeKind.Failed, problem);
        }

        backups?.RemoveFor(path);
        return new FileOutcome(FileOutcomeKind.Deleted, DeletedLine(path, hasBin), OpenSongAffected: affectsOpenSong);
    }

    /// <summary>
    /// The Recent and Pinned lists, the remembered views and what is kept beside the song file (parts, pitch ranges, track colours, backing audio) after
    /// the outcome: a renamed song under its new name, a deleted one gone. <paramref name="storeFolder"/> is where those four files are (null = next to settings.json).
    /// </summary>
    public static void UpdateLists(EditorSettings editor, string path, FileOutcome outcome, string? storeFolder = null)
    {
        if (outcome.Kind == FileOutcomeKind.Renamed)
        {
            RecentSongs.Rename(editor, path, outcome.NewPath);
            RollSongViews.Rename(editor, path, outcome.NewPath);
            RenameKeptEntries(path, outcome.NewPath, storeFolder);
        }
        else if (outcome.Kind == FileOutcomeKind.Deleted)
        {
            RecentSongs.Remove(editor, path);
            RemoveKeptEntries(path, storeFolder);
        }
    }

    private static void RenameKeptEntries(string oldPath, string newPath, string? storeFolder)
    {
        new PartStore(storeFolder).Rename(oldPath, newPath);
        new TrackRangeStore(storeFolder).Rename(oldPath, newPath);
        new TrackColourStore(storeFolder).Rename(oldPath, newPath);
        new BackingAudioStore(storeFolder).Rename(oldPath, newPath);
    }

    private static void RemoveKeptEntries(string path, string? storeFolder)
    {
        new PartStore(storeFolder).Remove(path);
        new TrackRangeStore(storeFolder).Remove(path);
        new TrackColourStore(storeFolder).Remove(path);
        new BackingAudioStore(storeFolder).Remove(path);
    }

    private bool HasWaitingCopy(string path) => backups?.HasWaiting(path) == true;

    private static bool IsOpenSong(string openSongPath, string path) => openSongPath.Length > 0 && SongFiles.SamePath(openSongPath, path);
}

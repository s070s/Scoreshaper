using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the musician chose when asked a question with two answers: the first button, the second, or Cancel.</summary>
public enum ThreeWayChoice { Cancel, First, Second }

/// <summary>What a save asks of the window: its questions, the file box, the warning line and the write itself. Tests answer them.</summary>
public interface ISaveSteps
{
    bool Ask(string question, string actionText);

    ThreeWayChoice AskThreeWay(string question, string firstText, string secondText);

    /// <summary>The file box. Null when it was cancelled or the open song cannot be saved.</summary>
    string? PickSavePath(bool isCopy);

    /// <summary>Takes a value still being typed into the song. False when there is no song to save.</summary>
    bool SongIsReady();

    /// <summary>Shows what a file of this kind will not keep, and returns that sentence ("" when nothing).</summary>
    string WarnBeforeSave(string path);

    /// <summary>Takes the warning away again when it is still the sentence on show.</summary>
    void WithdrawWarning(string warning);

    (string SongsFolder, string SaveFolder) Folders { get; }

    /// <summary>Writes the song; false when it could not be written (the window says why).</summary>
    bool Write(string path, bool isCopy);
}

/// <summary>
/// The order of asking and doing when the Editor saves a song or is about to leave it with changes that are not saved. The words of the
/// questions are in <see cref="EditorSaving"/>.
/// </summary>
public sealed class EditorSaveFlow(ISaveSteps steps, bool isDemo, Func<string, bool>? hasRecycleBin = null)
{
    private readonly Func<string, bool> driveHasRecycleBin = hasRecycleBin ?? RecycleBin.HasRecycleBin;

    /// <summary>
    /// Before the song is left: true when it may go on. Changes that are not saved are asked about: Save (goes on only when the save
    /// worked), Don't save, Cancel. The Demo cannot save, so it only asks whether to lose them.
    /// </summary>
    public bool ConfirmLeave(bool hasUnsavedChanges, string songPath, string songTitle)
    {
        if (!hasUnsavedChanges)
        {
            return true;
        }

        string question = EditorSaving.LeaveQuestion(EditorSaving.NameOf(songPath, songTitle), isDemo);
        if (isDemo)
        {
            return steps.Ask(question, "Don't save");
        }

        return steps.AskThreeWay(question, "Save", "Don't save") switch
        {
            ThreeWayChoice.First => SaveTo(songPath, isCopy: false),
            ThreeWayChoice.Second => true,
            _ => false,
        };
    }

    /// <summary>Saves to the path: a save over a song asks first. True when the song was written.</summary>
    public bool SaveTo(string path, bool isCopy)
    {
        if (!steps.SongIsReady())
        {
            return false;
        }

        // FR-O20: the warning line says what the file will not keep, before the questions and the file box.
        string warning = steps.WarnBeforeSave(path);
        bool isSaved = SaveAfterWarning(path, isCopy);
        if (!isSaved && warning.Length > 0)
        {
            // The save was cancelled or refused without a notice of its own: the warning no longer applies.
            steps.WithdrawWarning(warning);
        }

        return isSaved;
    }

    /// <summary>Asks for a file, then saves to it.</summary>
    public bool ChooseFileAndSave(bool isCopy)
    {
        string? path = steps.PickSavePath(isCopy);
        return path is not null && SaveTo(path, isCopy);
    }

    private bool SaveAfterWarning(string path, bool isCopy)
    {
        switch (EditorSaving.StepFor(path, isDemo))
        {
            case SaveStep.Blocked:
                return false;
            case SaveStep.ChooseFile:
                return ChooseFileAndSave(isCopy);
            case SaveStep.AskSaveOver:
                return AskAndSaveOver(path, isCopy);
            default:
                return steps.Write(path, isCopy);
        }
    }

    private bool AskAndSaveOver(string path, bool isCopy)
    {
        var (songsFolder, saveFolder) = steps.Folders;
        // The old file is looked through now, so a file this app wrote itself gives no warning the second time.
        string lost = GuitarProFileLosses.Sentence(path);
        string question = EditorSaving.SaveOverQuestion(path, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder), driveHasRecycleBin(path), lost);
        var answers = EditorSaving.AnswersFor(lost);
        var answer = steps.AskThreeWay(question, answers.First, answers.Second);
        if (answer == ThreeWayChoice.Cancel)
        {
            return false;
        }

        var newSongAnswer = answers.IsNewSongFirst ? ThreeWayChoice.First : ThreeWayChoice.Second;
        return answer == newSongAnswer ? ChooseFileAndSave(isCopy) : steps.Write(path, isCopy);
    }
}

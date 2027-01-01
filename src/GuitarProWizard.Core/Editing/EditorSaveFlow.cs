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

    /// <summary>
    /// The file box. Null when it was cancelled or the open song cannot be saved. <paramref name="refusedPath"/> is the file "Save as a new
    /// song" turned down ("" otherwise).
    /// </summary>
    string? PickSavePath(bool isCopy, string refusedPath);

    /// <summary>Takes a value still being typed into the song. False when there is no song to save.</summary>
    bool SongIsReady();

    /// <summary>Shows what a file of this kind will not keep, and returns that sentence ("" when nothing).</summary>
    string WarnBeforeSave(string path);

    /// <summary>Takes the warning away again when it is still the sentence on show.</summary>
    void WithdrawWarning(string warning);

    (string SongsFolder, string SaveFolder) Folders { get; }

    /// <summary>The open song's own file ("" for a new song) and what it looked like when it was read or written.</summary>
    (string Path, FileStamp? Stamp) OpenFile { get; }

    /// <summary>Writes the song; false when it could not be written (the window says why). <paramref name="isPicked"/>: the file box chose the path.</summary>
    bool Write(string path, bool isCopy, bool isPicked);
}

/// <summary>
/// The order of asking and doing when the Editor saves a song or is about to leave it with changes that are not saved. The words of the
/// questions are in <see cref="EditorSaving"/>.
/// </summary>
public sealed class EditorSaveFlow(ISaveSteps steps, bool isDemo, Func<string, bool>? hasRecycleBin = null, LatestOpen? openings = null)
{
    // A song that is still being read must not take the open song's place while a question about the open one is asked.
    private readonly LatestOpen songOpenings = openings ?? new LatestOpen();
    private readonly Func<string, bool> driveHasRecycleBin = hasRecycleBin ?? RecycleBin.HasRecycleBin;

    /// <summary>
    /// Before the song is left: true when it may go on. A value still being typed is taken into the song first, so that
    /// <paramref name="hasUnsavedChanges"/> counts it. Changes that are not saved are asked about: Save (goes on only when the save
    /// worked), Don't save, Cancel. The Demo cannot save, so it only asks whether to lose them.
    /// </summary>
    public bool ConfirmLeave(Func<bool> hasUnsavedChanges, string songPath, string songTitle) =>
        songOpenings.WhileAsking(() =>
        {
            steps.SongIsReady();
            return AskBeforeLeaving(hasUnsavedChanges(), songPath, songTitle);
        });

    private bool AskBeforeLeaving(bool hasUnsavedChanges, string songPath, string songTitle)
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
    public bool SaveTo(string path, bool isCopy) => songOpenings.WhileAsking(() => Save(path, isCopy, isPicked: false));

    /// <summary>Asks for a file, then saves to it.</summary>
    public bool ChooseFileAndSave(bool isCopy) => songOpenings.WhileAsking(() => PickAndSave(isCopy));

    private bool PickAndSave(bool isCopy, string refusedPath = "")
    {
        string? path = steps.PickSavePath(isCopy, refusedPath);
        return path is not null && Save(path, isCopy, isPicked: true);
    }

    private bool Save(string path, bool isCopy, bool isPicked)
    {
        if (!steps.SongIsReady())
        {
            return false;
        }

        // FR-O20: the warning line says what the file will not keep, before the questions and the file box.
        string warning = steps.WarnBeforeSave(path);
        bool isSaved = SaveAfterWarning(path, isCopy, isPicked);
        if (!isSaved && warning.Length > 0)
        {
            // The save was cancelled or refused without a notice of its own: the warning no longer applies.
            steps.WithdrawWarning(warning);
        }

        return isSaved;
    }

    private bool SaveAfterWarning(string path, bool isCopy, bool isPicked)
    {
        // Only a plain Save of the song to its own file asks about a file that is gone.
        string ownPath = isCopy || isPicked ? "" : steps.OpenFile.Path;
        switch (EditorSaving.StepFor(path, isDemo, ownPath))
        {
            case SaveStep.Blocked:
                return false;
            case SaveStep.ChooseFile:
                return PickAndSave(isCopy);
            case SaveStep.AskSaveOver:
                return AskAndSaveOver(path, isCopy, isPicked);
            case SaveStep.AskSaveAgain:
                return AskAndSaveAgain(path, isCopy);
            case SaveStep.FolderMissing:
                return steps.Ask(EditorSaving.FolderMissingQuestion(path), "Choose another place") && PickAndSave(isCopy);
            default:
                return steps.Write(path, isCopy, isPicked);
        }
    }

    private bool AskAndSaveAgain(string path, bool isCopy)
    {
        var answer = steps.AskThreeWay(EditorSaving.GoneQuestion(path), "Save it here again", "Save as a new song");
        if (answer == ThreeWayChoice.Cancel)
        {
            return false;
        }

        return answer == ThreeWayChoice.Second ? PickAndSave(isCopy, path) : steps.Write(path, isCopy, isPicked: false);
    }

    /// <summary>When another program saved the open song's own file since it was read: the time of that change, else null.</summary>
    private DateTime? ChangedOutsideAt(string path)
    {
        var (ownPath, stamp) = steps.OpenFile;
        bool isOwnFile = ownPath.Length > 0 && SongFiles.SamePath(ownPath, path);
        return isOwnFile && stamp is not null && stamp.IsChanged(path) ? File.GetLastWriteTime(path) : null;
    }

    private bool AskAndSaveOver(string path, bool isCopy, bool isPicked)
    {
        var (songsFolder, saveFolder) = steps.Folders;
        // The old file is looked through now, so a file this app wrote itself gives no warning the second time.
        string lost = GuitarProFileLosses.Sentence(path);
        DateTime? changedAt = ChangedOutsideAt(path);
        string question = EditorSaving.SaveOverQuestion(path, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder), driveHasRecycleBin(path), lost, changedAt);
        var answers = EditorSaving.AnswersFor(lost, changedAt is not null);
        var answer = steps.AskThreeWay(question, answers.First, answers.Second);
        if (answer == ThreeWayChoice.Cancel)
        {
            return false;
        }

        var newSongAnswer = answers.IsNewSongFirst ? ThreeWayChoice.First : ThreeWayChoice.Second;
        return answer == newSongAnswer ? PickAndSave(isCopy, path) : steps.Write(path, isCopy, isPicked);
    }
}

/// <summary>
/// The Editor's question when the app window closes. It is asked on every close, so what was changed while the window waited for a run to stop
/// is not lost. The close that waited does not ask again when nothing changed since the last answer.
/// </summary>
public sealed class EditorCloseGuard(Action takeTypedValue, Func<bool> confirmLeave)
{
    private long? answeredStamp;

    /// <summary>True when every question about leaving was answered with yes and the app closes whatever follows (Windows ends the session).</summary>
    public bool IsLeavingAgreed { get; private set; }

    public void AgreeLeaving() => IsLeavingAgreed = true;

    /// <summary>True when the window may close; false after Cancel. A running take is not in the song yet, so it is always asked about.</summary>
    public bool ConfirmClose(bool isWaitingForRun, bool isRecording)
    {
        if (IsLeavingAgreed)
        {
            return true;
        }

        // A value still being typed is not in the song yet: taken in first, it changes the stamp.
        takeTypedValue();
        bool isAnswered = isWaitingForRun && !isRecording && answeredStamp == EditHistory.ChangeStamp;
        if (isAnswered)
        {
            return true;
        }

        if (!confirmLeave())
        {
            return false;
        }

        // Read after the question: it turns a running take into a change of the song first.
        answeredStamp = EditHistory.ChangeStamp;
        return true;
    }
}

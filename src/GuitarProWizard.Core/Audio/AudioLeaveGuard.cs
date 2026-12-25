namespace GuitarProWizard.Core.Audio;

/// <summary>What closing the app has to ask about the Audio area first.</summary>
public enum AudioLeaveQuestion { None, StopSearch, SaveResult }

/// <summary>
/// The rule for closing while the notes of a sound file are being found, or while the song found is not saved yet (it is only in
/// memory), and the words of the questions.
/// </summary>
public sealed class AudioLeaveGuard
{
    public const string StopQuestion = "Stop finding the notes and close?\n\nNo song is saved. The sound file is not changed.";
    public const string StillBuildingProblem = "The song is still being built again. Try once more in a moment.";

    private object? declined;

    public static string SaveQuestion(string soundFileName) =>
        $"Save the notes found in {soundFileName}?\n\nThey are not saved yet. Closing ScoreShaper without saving throws them away.";

    /// <summary>
    /// <paramref name="isWaitingForRun"/>: this closing is the one that waited for a run to stop, so a result whose saving was
    /// declined a moment ago is not asked about again.
    /// </summary>
    public AudioLeaveQuestion Question(bool isWorking, object? unsavedResult, bool isWaitingForRun)
    {
        if (isWorking)
        {
            return AudioLeaveQuestion.StopSearch;
        }

        bool isAnswered = unsavedResult is null || (isWaitingForRun && unsavedResult == declined);
        return isAnswered ? AudioLeaveQuestion.None : AudioLeaveQuestion.SaveResult;
    }

    /// <summary>The person chose not to save this result.</summary>
    public void Decline(object result) => declined = result;
}

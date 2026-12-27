using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing;

/// <summary>What Record does: end the take that runs, or start one in the view that is shown.</summary>
public enum RecordStep
{
    EndScoreTake,
    EndRollTake,
    StartInScore,
    StartInRoll,
}

/// <summary>The score and the piano roll each record their own take; these rules see both, so there is one answer for both views.</summary>
public static class TakeRules
{
    public static bool IsRunning(bool isScoreTakeRunning, bool isRollTakeRunning) => isScoreTakeRunning || isRollTakeRunning;

    /// <summary>
    /// Why a take ends when the sound ends by itself, from the sentence of the player: "" for a normal end, and for a PC that was asleep,
    /// which the take finds and says itself.
    /// </summary>
    public static string ReasonOfSoundEnd(string problem) =>
        problem.Length == 0 || problem == PlaybackEngine.AsleepSentence ? "" : $"{problem} Recording stopped.";

    /// <summary>A running take is ended first, whichever view it was started in; no second take starts.</summary>
    public static RecordStep OnRecord(bool isScoreTakeRunning, bool isRollTakeRunning, bool isRollShown)
    {
        if (isScoreTakeRunning)
        {
            return RecordStep.EndScoreTake;
        }

        if (isRollTakeRunning)
        {
            return RecordStep.EndRollTake;
        }

        return isRollShown ? RecordStep.StartInRoll : RecordStep.StartInScore;
    }

    /// <summary>
    /// True when a key of a MIDI keyboard enters a note. False: it only sounds and an open chord is forgotten, because the music is not what the person
    /// works in (another page, or a window over it) or the key belongs to a take.
    /// </summary>
    public static bool EntersPlayedKeys(bool isPageShown, bool isWindowInFront, bool isTakeRunning) => isPageShown && isWindowInFront && !isTakeRunning;
}

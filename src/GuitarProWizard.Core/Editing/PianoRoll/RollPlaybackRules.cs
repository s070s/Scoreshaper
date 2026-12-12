namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The small rules of the roll's playback extras that need no sound: the typed bar of "Play from bar" (FR-M09).</summary>
public static class RollPlaybackRules
{
    /// <summary>The plain sentence that says why the typed bar (counted from 1) cannot be played from, or "" when the song has it.</summary>
    public static string BarProblem(int typedBar, int barCount)
    {
        if (barCount == 0)
        {
            return "The song has no bars.";
        }

        return typedBar >= 1 && typedBar <= barCount ? "" : $"Type a bar from 1 to {barCount}.";
    }
}

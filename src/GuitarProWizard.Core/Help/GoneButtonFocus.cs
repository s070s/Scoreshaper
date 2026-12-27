namespace GuitarProWizard.Core.Help;

/// <summary>Where the keyboard goes back to when a run is over.</summary>
public enum RunReturn { Remembered, Process, Results }

/// <summary>Where the keyboard goes when the button that has it is gone: hidden, switched off or removed with its row.</summary>
public static class GoneButtonFocus
{
    /// <summary>
    /// The music takes the keyboard from a button that was pressed with a key and can no longer be pressed. Not while the key is still down: a held
    /// Enter repeats, and in the music Enter writes a note.
    /// </summary>
    public static bool MusicTakesIt(bool isVisible, bool isEnabled, bool isKeyDown) => !isKeyDown && !(isVisible && isEnabled);

    /// <summary>Stop run takes the keyboard from the button that started the run on the same rule as the music: a held Enter would press Stop at once.</summary>
    public static bool StopRunTakesIt(bool isVisible, bool isEnabled, bool isKeyDown) => MusicTakesIt(isVisible, isEnabled, isKeyDown);

    /// <summary>After a run: the remembered element when it is there and on, else Process, else (Process grey too) the results table.</summary>
    public static RunReturn AfterRun(bool isVisible, bool isEnabled, bool isProcessOn)
    {
        if (isVisible && isEnabled)
        {
            return RunReturn.Remembered;
        }

        return isProcessOn ? RunReturn.Process : RunReturn.Results;
    }

    /// <summary>
    /// After a row of a list was removed: the row that took its place, else the row before it. Null when no row is left, and the button that adds
    /// one takes the keyboard.
    /// </summary>
    public static int? RowAfterRemove(int removed, int rowsLeft) => rowsLeft == 0 ? null : Math.Min(removed, rowsLeft - 1);
}

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The message line above the music while the left mouse button is down: it does not appear, change or go away, because the music under
/// it would slide while the finger is still on the button. A click takes away only the line that stood before its press.
/// </summary>
public sealed class HeldMessage
{
    private string? heldText;
    private bool wasWrittenSincePress;

    public bool IsHeld => heldText is not null;

    /// <summary>True unless a line was written since the last press: a click answers only the line it found.</summary>
    public bool ClickTakesLineAway => !wasWrittenSincePress;

    public void Press(string message)
    {
        heldText = message;
        wasWrittenSincePress = false;
    }

    /// <summary>A sentence was written (also an equal one again); it shows when the button is let go.</summary>
    public void Written(string message)
    {
        if (IsHeld && message.Length > 0)
        {
            wasWrittenSincePress = true;
        }
    }

    public void Release() => heldText = null;

    /// <summary>What the line shows now.</summary>
    public string Shown(string message) => heldText ?? message;
}

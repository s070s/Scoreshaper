namespace GuitarProWizard.Core.Playback;

/// <summary>
/// The arrow key held on the preview strip, and the place that waits for the sound (the strip sends at most ten jumps a second). While the key
/// is held the line stays where the key puts it; when it is up, or the strip lost the keyboard and will never hear of it, the line follows the sound again.
/// </summary>
public sealed class HeldSeek
{
    private bool isKeyHeld;

    /// <summary>A new play position moves the line.</summary>
    public bool FollowsPlayback => !isKeyHeld;

    /// <summary>A place was held back: it goes to the sound when the key is let go.</summary>
    public bool HasWaitingPlace { get; private set; }

    public void KeyDown(bool isRepeat) => isKeyHeld |= isRepeat;

    public void HoldBack() => HasWaitingPlace = true;

    public void Sent() => HasWaitingPlace = false;

    /// <summary>The key is up or the keyboard is gone. True when the place that waited goes to the sound now.</summary>
    public bool EndHeldKey()
    {
        bool sendsNow = isKeyHeld && HasWaitingPlace;
        isKeyHeld = false;
        return sendsNow;
    }
}

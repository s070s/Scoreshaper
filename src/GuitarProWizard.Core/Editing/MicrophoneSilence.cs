namespace GuitarProWizard.Core.Editing;

/// <summary>
/// When the Tuner shows a hint about a microphone that sends only silence: after two seconds of nothing but zeros, and never once it has given
/// any sound. A muted microphone and noise removal send zeros too, so this is no proof that Windows blocks the microphone.
/// </summary>
public sealed class MicrophoneSilence
{
    public const string Hint = "No sound comes from the microphone. Check that it is not muted; if it is not, look in Windows Settings, Privacy & security, Microphone, and turn on Microphone access and Let desktop apps access your microphone.";

    /// <summary>The looks in two seconds, at 20 a second.</summary>
    private const int LooksBeforeHint = 40;

    private int silentLooks;
    private bool hasHeardSound;

    /// <summary>Takes one look at the microphone's sound and says whether the hint shows now.</summary>
    public bool ShowsHint(bool isAllZeros)
    {
        hasHeardSound |= !isAllZeros;
        if (hasHeardSound)
        {
            return false;
        }

        silentLooks = Math.Min(silentLooks + 1, LooksBeforeHint);
        return silentLooks == LooksBeforeHint;
    }
}

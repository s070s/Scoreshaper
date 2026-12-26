namespace GuitarProWizard.Core.Playback;

/// <summary>Who asks for the sampled sound: a Play, a key on a MIDI keyboard, or what waited for the sounds and runs now that the loading ended.</summary>
public enum SoundAsker
{
    Play,
    KeyboardKey,
    AfterLoad,
}

/// <summary>
/// What failed with the sampled sound. A bank that cannot be read stays failed. Speakers that failed (pulled out, or busy) are tried again by the next Play only,
/// so a key of a keyboard does not read the bank again and again.
/// </summary>
public sealed class SampledSoundFailures
{
    private string? unreadableBank;
    private string? bankWithoutSpeakers;

    /// <summary>True when <paramref name="asker"/> may load the bank and open the speakers.</summary>
    public bool MayLoad(string bank, SoundAsker asker) => bank != unreadableBank && (bank != bankWithoutSpeakers || asker == SoundAsker.Play);

    public void BankUnreadable(string bank) => unreadableBank = bank;

    public void SpeakersFailed(string bank) => bankWithoutSpeakers = bank;

    public void Clear() => (unreadableBank, bankWithoutSpeakers) = (null, null);

    /// <summary>True when the open output is on another device than Windows' default now; an unknown device changes nothing.</summary>
    public static bool IsOtherDevice(string? openDevice, string? defaultDevice) => openDevice is not null && defaultDevice is not null && openDevice != defaultDevice;
}

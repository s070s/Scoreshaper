namespace GuitarProWizard.Core.Playback;

/// <summary>The sample rate ScoreShaper's own sound is made at.</summary>
public static class SpeakerRate
{
    // The range the synthesizer takes.
    private const int LowestRate = 16000;
    private const int HighestRate = 192000;
    private const int FallbackRate = 48000;

    /// <summary>The speakers' own rate when the synthesizer takes it, else 48 kHz: Windows brings that to the rate of the speakers.</summary>
    public static int ForEngine(int speakerRate) => speakerRate is >= LowestRate and <= HighestRate ? speakerRate : FallbackRate;
}

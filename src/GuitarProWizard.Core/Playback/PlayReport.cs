namespace GuitarProWizard.Core.Playback;

/// <summary>How a play went: the notes sent, the notes skipped because their time had passed, and the latest a note went out (song milliseconds).</summary>
public sealed record PlayReport(int Played, int SkippedLate, double MostLateMilliseconds)
{
    public bool IsEmpty => Played == 0 && SkippedLate == 0;
}

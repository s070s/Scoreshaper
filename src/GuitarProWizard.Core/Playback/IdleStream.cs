namespace GuitarProWizard.Core.Playback;

/// <summary>
/// Tells when the speakers' stream has had nothing to play for long enough to be stopped: an open stream keeps Windows from going to sleep.
/// A playing song or a sounding voice keeps it.
/// </summary>
public sealed class IdleStream(IPlaybackClock clock)
{
    public const double QuietLimitMilliseconds = 30_000;

    private double idleSince = clock.Milliseconds;

    /// <summary>A message for the sound came: the quiet time starts again.</summary>
    public void Used() => idleSince = clock.Milliseconds;

    /// <summary>True when nothing has played and no voice has sounded for the whole limit.</summary>
    public bool HasRestedLongEnough(bool isPlaying, int soundingVoices)
    {
        if (isPlaying || soundingVoices > 0)
        {
            Used();
            return false;
        }

        return clock.Milliseconds - idleSince >= QuietLimitMilliseconds;
    }
}

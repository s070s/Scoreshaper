namespace GuitarProWizard.Core.Playback;

/// <summary>
/// The time maths of a backing audio file that plays beside the song on its own output (no sound device is needed here). The audio plays at 100 percent only, so
/// song time and the file's time run side by side: the file's frame at song time t is t less the offset.
/// </summary>
public static class BackingAudioTiming
{
    private const double MillisecondsPerSecond = 1000;

    /// <summary>
    /// The song time (milliseconds) of the first frame the audio output is given, when the output starts at the moment the engine's clock is set.
    /// The engine's clock starts <see cref="PlaybackEngine.LeadMilliseconds"/> later and the notes reach the ears <paramref name="engineDelayMilliseconds"/> after they are sent;
    /// the audio reaches them <paramref name="audioLatencyMilliseconds"/> after it is given. A first frame before the play start is silence (the count-in comes first);
    /// one after it leaves out the first few milliseconds of the audio, which no output can play before its own delay has passed.
    /// </summary>
    public static double FirstFrameMilliseconds(double startMilliseconds, double countInMilliseconds, double engineDelayMilliseconds, double audioLatencyMilliseconds) =>
        startMilliseconds - countInMilliseconds - (PlaybackEngine.LeadMilliseconds + engineDelayMilliseconds - audioLatencyMilliseconds);

    /// <summary>
    /// How many milliseconds of the audio's start no output can play because the audio is the slower of the two sounds (0 when the notes are the slower one, which the audio waits for
    /// with silence). With a count-in these milliseconds fall into the count-in and nothing of the audio is lost; the sound log says it.
    /// </summary>
    public static double StartCutMilliseconds(double engineDelayMilliseconds, double audioLatencyMilliseconds) =>
        Math.Max(0, audioLatencyMilliseconds - engineDelayMilliseconds - PlaybackEngine.LeadMilliseconds);

    /// <summary>How many frames a time is at a sample rate (rounded to the nearest frame).</summary>
    public static long FramesOf(double milliseconds, int sampleRate) => (long)Math.Round(milliseconds * sampleRate / MillisecondsPerSecond);

    /// <summary>The audio file's time, in seconds, that sounds at a song time.</summary>
    public static double FileSecondsAt(double songMilliseconds, double offsetSeconds) => (songMilliseconds / MillisecondsPerSecond) - offsetSeconds;
}

/// <summary>
/// Hands out the frames of a backing audio file, one stretch after the other, for the output's buffers. A stretch is either frames of the file (<see cref="Next"/> gives the
/// first frame's number) or silence: before the play starts (the count-in), before the file begins or after it ends. It goes round the loop's time range as the engine does
/// (the count-in comes once, before the first pass) and is silent after the end of a played range. One cursor serves one play and one thread.
/// </summary>
public sealed class BackingAudioCursor
{
    /// <summary>The first-frame number <see cref="Next"/> gives for a stretch of silence.</summary>
    public const long Silence = -1;

    private readonly long fileFrames;
    private readonly long startFrame;
    private readonly long offsetFrames;
    private readonly (long Start, long End)? loop;
    private readonly long? untilFrame;
    private long position;
    private bool hasStarted;

    /// <param name="sampleRate">The rate of the file's frames, which is the output's.</param>
    /// <param name="fileFrames">How many frames the file has.</param>
    /// <param name="offsetSeconds">The song time at which the file's first frame sounds (negative: the file's first seconds are left out).</param>
    /// <param name="startMilliseconds">The song time where the play starts (the first note's time); frames before it are silent.</param>
    /// <param name="firstFrameMilliseconds">The song time of the first frame handed out (<see cref="BackingAudioTiming.FirstFrameMilliseconds"/>).</param>
    /// <param name="loop">The loop's time range in song milliseconds, or null.</param>
    /// <param name="untilMilliseconds">Where a played range ends (song milliseconds), or null for the end of the song; the audio is silent after it.</param>
    public BackingAudioCursor(
        int sampleRate, long fileFrames, double offsetSeconds, double startMilliseconds, double firstFrameMilliseconds, (double Start, double End)? loop = null, double? untilMilliseconds = null)
    {
        this.fileFrames = fileFrames;
        offsetFrames = BackingAudioTiming.FramesOf(offsetSeconds * 1000, sampleRate);
        startFrame = BackingAudioTiming.FramesOf(startMilliseconds, sampleRate);
        position = BackingAudioTiming.FramesOf(firstFrameMilliseconds, sampleRate);
        untilFrame = untilMilliseconds is { } until ? BackingAudioTiming.FramesOf(until, sampleRate) : null;
        // The engine plays a loop only when it is long enough; a shorter one is played once, and so is it here.
        if (loop is { } range && range.End - range.Start >= PlaybackEngine.ShortestLoopMilliseconds)
        {
            this.loop = (BackingAudioTiming.FramesOf(range.Start, sampleRate), BackingAudioTiming.FramesOf(range.End, sampleRate));
        }
    }

    /// <summary>The song position in frames of the next frame handed out.</summary>
    public long Position => position;

    /// <summary>
    /// The next stretch of at most <paramref name="maxFrames"/> frames: its first frame's number in the file (<see cref="Silence"/> for a stretch of silence) and how many
    /// frames it has (at least 1). Never ends: after the audio it hands out silence.
    /// </summary>
    public (long FileFrame, int Frames) Next(int maxFrames)
    {
        if (maxFrames < 1)
        {
            return (Silence, 0);
        }

        WrapAtLoopEnd();
        long limit = LimitFrame();
        long room = Math.Min(maxFrames, Math.Max(1, limit - position));
        if (!hasStarted && position >= startFrame)
        {
            hasStarted = true;
        }

        long fileFrame = position - offsetFrames;
        long count;
        long handedOut = Silence;
        if (position >= limit && loop is null)
        {
            // Past the end of a played range: nothing but silence.
            count = maxFrames;
        }
        else if (!hasStarted)
        {
            count = Math.Min(room, startFrame - position);
        }
        else if (fileFrame < 0)
        {
            count = Math.Min(room, -fileFrame);
        }
        else if (fileFrame >= fileFrames)
        {
            count = room;
        }
        else
        {
            count = Math.Min(room, fileFrames - fileFrame);
            handedOut = fileFrame;
        }

        position += count;
        return (handedOut, (int)count);
    }

    /// <summary>The loop's end is reached: the position goes back to the loop's start (keeping what went over), which ends the count-in gate for good.</summary>
    private void WrapAtLoopEnd()
    {
        if (loop is { } range && position >= range.End)
        {
            hasStarted = true;
            position = range.Start + ((position - range.End) % (range.End - range.Start));
        }
    }

    /// <summary>The frame a stretch must end at: the loop's end, or the end of a played range (long.MaxValue when neither is set).</summary>
    private long LimitFrame() => loop?.End ?? untilFrame ?? long.MaxValue;
}

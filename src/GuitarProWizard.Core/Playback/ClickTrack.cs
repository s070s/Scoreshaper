namespace GuitarProWizard.Core.Playback;

/// <summary>A bar as it is played (a repeated bar is played more than once): its start and end in song milliseconds and its time signature.</summary>
public sealed record PlayedBar(double StartMilliseconds, double EndMilliseconds, int Numerator, int Denominator);

/// <summary>
/// The metronome: a click on every beat of the time signature (6/8 clicks every eighth), a higher click on the first
/// beat of each bar, played on the drum channel. The count-in is one bar of the same clicks before the song starts.
/// </summary>
public static class ClickTrack
{
    /// <summary>The chunk number of clicks: no MIDI track has it, so muting tracks never silences the metronome.</summary>
    public const int ClickChunk = -1;

    public const int DrumChannel = 9;
    public const int FirstBeatKey = 76;
    public const int BeatKey = 77;
    public const int FirstBeatVelocity = 110;
    public const int BeatVelocity = 85;
    public const double ClickMilliseconds = 60;

    /// <summary>The clicks of every played bar, in time order.</summary>
    public static IReadOnlyList<SoundEvent> For(IEnumerable<PlayedBar> bars) =>
        [.. bars.SelectMany(BarClicks).OrderBy(click => click.Milliseconds).ThenBy(click => click.IsNoteOn ? 1 : 0)];

    /// <summary>One bar of clicks before the song, in the time signature and length of the bar where playing starts.</summary>
    public static CountIn CountInFor(PlayedBar bar)
    {
        double length = bar.EndMilliseconds - bar.StartMilliseconds;
        return new CountIn(BarClicks(bar with { StartMilliseconds = 0, EndMilliseconds = length }).ToList(), length);
    }

    /// <summary>The song with the clicks added: what is played while the metronome is on.</summary>
    public static SoundTimeline WithClicks(SoundTimeline song, IEnumerable<PlayedBar> bars) => song.With(For(bars));

    private static IEnumerable<SoundEvent> BarClicks(PlayedBar bar)
    {
        int beats = Math.Max(1, bar.Numerator);
        double beatLength = (bar.EndMilliseconds - bar.StartMilliseconds) / beats;
        double clickLength = Math.Min(ClickMilliseconds, beatLength / 2);
        for (int beat = 0; beat < beats; beat++)
        {
            double start = bar.StartMilliseconds + (beat * beatLength);
            int key = beat == 0 ? FirstBeatKey : BeatKey;
            yield return SoundEvent.Of(start, ClickChunk, SoundEvent.NoteOnKind, DrumChannel, key, beat == 0 ? FirstBeatVelocity : BeatVelocity);
            yield return SoundEvent.Of(start + clickLength, ClickChunk, SoundEvent.NoteOffKind, DrumChannel, key, 0);
        }
    }
}

/// <summary>Which MIDI track (chunk) plays a track of the song: the MIDI writer puts the tempo in a first track of its own, then one track per song track.</summary>
public static class PlaybackMix
{
    public static int ChunkOf(int track) => track + 1;

    /// <summary>The chunks of the silent tracks.</summary>
    public static IEnumerable<int> SilentChunks(IEnumerable<int> silentTracks) => silentTracks.Select(ChunkOf);
}

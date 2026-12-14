namespace GuitarProWizard.Core.Playback;

/// <summary>
/// A bar as it is played (a repeated bar is played more than once): its start and end in song milliseconds and its time signature.
/// <paramref name="BeatMilliseconds"/> is the length of one beat of that signature (the lower number) when known: a bar shorter than the signature (a pickup) then clicks fewer beats;
/// null takes the bar as full.
/// </summary>
public sealed record PlayedBar(double StartMilliseconds, double EndMilliseconds, int Numerator, int Denominator, double? BeatMilliseconds = null)
{
    /// <summary>The length of one beat: the signature's own, else the bar's length shared out over its beats.</summary>
    public double BeatLengthMilliseconds => BeatMilliseconds ?? ((EndMilliseconds - StartMilliseconds) / Math.Max(1, Numerator));

    /// <summary>The length of a full bar of this signature.</summary>
    public double FullLengthMilliseconds => BeatLengthMilliseconds * Math.Max(1, Numerator);

    public bool IsShort => EndMilliseconds - StartMilliseconds < FullLengthMilliseconds - ClickTrack.EdgeMilliseconds;
}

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

    /// <summary>How near a time must be to a bar's edge to count as on it.</summary>
    public const double EdgeMilliseconds = 1;

    /// <summary>How loud the clicks are, in percent of their usual loudness (FR-M12): 100 is the usual click, 0 is silent.</summary>
    public const int LoudestVolumePercent = 100;
    public const int SilentVolumePercent = 0;

    private const int MostVelocity = 127;
    private const double PercentDivisor = 100;

    /// <summary>The clicks of every played bar, in time order, at the volume (percent of the usual loudness).</summary>
    public static IReadOnlyList<SoundEvent> For(IEnumerable<PlayedBar> bars, int volumePercent = LoudestVolumePercent) =>
        [.. bars.SelectMany(bar => BarClicks(bar, volumePercent)).OrderBy(click => click.Milliseconds).ThenBy(click => click.IsNoteOn ? 1 : 0)];

    /// <summary>One bar of clicks before the song, in the time signature and length of the bar where playing starts.</summary>
    public static CountIn CountInFor(PlayedBar bar, int volumePercent = LoudestVolumePercent)
    {
        double length = bar.EndMilliseconds - bar.StartMilliseconds;
        return new CountIn(BarClicks(bar with { StartMilliseconds = 0, EndMilliseconds = length }, volumePercent).ToList(), length);
    }

    /// <summary>
    /// One bar of clicks before <paramref name="startMilliseconds"/>, on the song's own beats: the clicks of the played bars that fall in the bar before the start, the high click on the real first beats.
    /// The bar is as long as a full bar of the bar where playing starts (of the next bar after a pickup); before the first bar the same meter is carried back.
    /// Null when no bar is played at the start.
    /// </summary>
    public static CountIn? CountInBefore(IReadOnlyList<PlayedBar> bars, double startMilliseconds, int volumePercent = LoudestVolumePercent)
    {
        int startIndex = bars.ToList().FindIndex(played => played.EndMilliseconds > startMilliseconds);
        if (startIndex < 0)
        {
            return null;
        }

        var meter = bars[startIndex].IsShort && startIndex + 1 < bars.Count ? bars[startIndex + 1] : bars[startIndex];
        double length = meter.FullLengthMilliseconds;
        double countInStart = startMilliseconds - length;
        var before = bars.Where(played => played.EndMilliseconds > countInStart + EdgeMilliseconds && played.StartMilliseconds < startMilliseconds).ToList();
        if (bars[0].StartMilliseconds > countInStart)
        {
            before.Insert(0, meter with { StartMilliseconds = bars[0].StartMilliseconds - length, EndMilliseconds = bars[0].StartMilliseconds });
        }

        // A click is a note-on and its note-off, one after the other. A faster bar before a slower start bar can put more than one bar's beats in the window: the last ones are the count.
        var found = before
            .SelectMany(bar => BarClicks(bar, volumePercent).Chunk(2))
            .Where(click => click[0].Milliseconds >= countInStart - EdgeMilliseconds && click[0].Milliseconds < startMilliseconds - EdgeMilliseconds)
            .ToList();
        var clicks = found
            .Skip(Math.Max(0, found.Count - Math.Max(1, meter.Numerator)))
            .SelectMany(click => click)
            .Select(click => click with { Milliseconds = click.Milliseconds - countInStart })
            .ToList();
        return new CountIn(clicks, length);
    }

    /// <summary>The song with the clicks added: what is played while the metronome is on.</summary>
    public static SoundTimeline WithClicks(SoundTimeline song, IEnumerable<PlayedBar> bars, int volumePercent = LoudestVolumePercent) => song.With(For(bars, volumePercent));

    /// <summary>
    /// The channel volume (controller 7) a synth has before a song sets one: General MIDI says 100. The results' count-in clicks play on the song's drum
    /// channel, so their velocity is raised by what that volume takes off.
    /// </summary>
    public const int DefaultChannelVolume = 100;

    /// <summary>
    /// The velocity that sounds as <paramref name="wantedVelocity"/> on a channel whose volume is <paramref name="channelVolume"/> (of 127): the channel volume scales the
    /// loudness, so the velocity is divided by its share; never above the MIDI most.
    /// </summary>
    public static int VelocityOnChannel(int wantedVelocity, int channelVolume) =>
        Math.Clamp((int)Math.Round(wantedVelocity / (Math.Clamp(channelVolume, 1, MostVelocity) / (double)MostVelocity)), 1, MostVelocity);

    /// <summary>The loudness of a click: the usual one scaled by the volume, never silent (a velocity of 0 would end the note) and never above the MIDI most.</summary>
    public static int VelocityAt(int usualVelocity, int volumePercent) =>
        Math.Clamp((int)Math.Round(usualVelocity * Math.Clamp(volumePercent, SilentVolumePercent, LoudestVolumePercent) / PercentDivisor), 1, MostVelocity);

    private static IEnumerable<SoundEvent> BarClicks(PlayedBar bar, int volumePercent)
    {
        if (volumePercent <= SilentVolumePercent)
        {
            yield break;
        }

        double beatLength = bar.BeatLengthMilliseconds;
        int beats = Math.Clamp((int)Math.Ceiling(((bar.EndMilliseconds - bar.StartMilliseconds) - EdgeMilliseconds) / beatLength), 1, Math.Max(1, bar.Numerator));
        double clickLength = Math.Min(ClickMilliseconds, beatLength / 2);
        for (int beat = 0; beat < beats; beat++)
        {
            double start = bar.StartMilliseconds + (beat * beatLength);
            int key = beat == 0 ? FirstBeatKey : BeatKey;
            yield return SoundEvent.Of(start, ClickChunk, SoundEvent.NoteOnKind, DrumChannel, key, VelocityAt(beat == 0 ? FirstBeatVelocity : BeatVelocity, volumePercent));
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

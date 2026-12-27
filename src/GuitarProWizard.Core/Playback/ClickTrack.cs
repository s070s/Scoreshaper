using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Playback;

/// <summary>
/// A bar as it is played (a repeated bar is played more than once): its start and end in song milliseconds and its time signature.
/// <paramref name="BeatMilliseconds"/> is the length of one beat of that signature (the lower number) when known: a bar shorter than the signature (a pickup) then clicks fewer beats;
/// null takes the bar as full. <paramref name="WrittenStartTick"/> and <paramref name="WrittenEndTick"/> are the written place of the bar (alphaTab ticks, in written bar order).
/// <paramref name="BeatOffsets"/> gives each beat's start from the bar's start when the tempo changes inside the bar; null when the beats are even.
/// <paramref name="LeadMilliseconds"/> is the time by which the real first beat lies before the bar's start: a pickup is the end of its bar.
/// <paramref name="CountBeatMilliseconds"/> is the even beat a count-in clicks: at the tempo the bar starts with, without the hold of a fermata.
/// <paramref name="LeadsIntoMeter"/> is true for a first bar of the song that is shorter than the second in a time signature the song never comes back to.
/// </summary>
public sealed record PlayedBar(
    double StartMilliseconds, double EndMilliseconds, int Numerator, int Denominator, double? BeatMilliseconds = null, long WrittenStartTick = 0, long WrittenEndTick = 0,
    IReadOnlyList<double>? BeatOffsets = null, double LeadMilliseconds = 0, double? CountBeatMilliseconds = null, bool LeadsIntoMeter = false)
{
    /// <summary>The length of one beat: the signature's own, else the bar's length shared out over its beats.</summary>
    public double BeatLengthMilliseconds => BeatMilliseconds ?? ((EndMilliseconds - StartMilliseconds) / Math.Max(1, Numerator));

    /// <summary>The length of a full bar of this signature.</summary>
    public double FullLengthMilliseconds => BeatLengthMilliseconds * Math.Max(1, Numerator);

    public bool IsShort => BeatOffsets is { } offsets
        ? offsets.Count < Numerator
        : EndMilliseconds - StartMilliseconds < FullLengthMilliseconds - ClickTrack.EdgeMilliseconds;

    /// <summary>The beat a count-in clicks.</summary>
    public double EvenBeatMilliseconds => CountBeatMilliseconds ?? BeatLengthMilliseconds;

    /// <summary>The beats of the signature that are over when the bar starts; 0 but in a pickup.</summary>
    public int BeatsBefore => (int)Math.Ceiling(Math.Max(0, LeadMilliseconds - ClickTrack.EdgeMilliseconds) / BeatLengthMilliseconds);

    /// <summary>Where the bar's beat (from 0) starts, in milliseconds from the bar's start.</summary>
    public double BeatOffset(int beat) => BeatOffsets?[beat] ?? (((BeatsBefore + beat) * BeatLengthMilliseconds) - LeadMilliseconds);

    /// <summary>The time from this beat to the next one; the last beat of an uneven bar lasts to the bar's end.</summary>
    public double BeatLength(int beat) =>
        BeatOffsets is { } offsets ? (beat + 1 < offsets.Count ? offsets[beat + 1] : EndMilliseconds - StartMilliseconds) - offsets[beat] : BeatLengthMilliseconds;
}

/// <summary>
/// The metronome: a click on every beat of the time signature (6/8 clicks every eighth), a higher click on the first
/// beat of each bar, played on the drum channel (the sound is Click or Claves). The count-in is one or two bars of the same clicks before the song starts.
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
    public static IReadOnlyList<SoundEvent> For(IEnumerable<PlayedBar> bars, int volumePercent = LoudestVolumePercent, ClickSound sound = ClickSound.Click) =>
        [.. bars.SelectMany(bar => BarClicks(bar, volumePercent, sound)).OrderBy(click => click.Milliseconds).ThenBy(click => click.IsNoteOn ? 1 : 0)];

    /// <summary>One bar of clicks before the song, in the time signature and length of the bar where playing starts.</summary>
    public static CountIn CountInFor(PlayedBar bar, int volumePercent = LoudestVolumePercent, ClickSound sound = ClickSound.Click)
    {
        // A count-in is even: where the tempo changes inside the bar, at the tempo the bar starts with.
        double length = bar.BeatOffsets is null ? bar.EndMilliseconds - bar.StartMilliseconds : bar.FullLengthMilliseconds;
        var fromZero = bar with { StartMilliseconds = 0, EndMilliseconds = length, BeatOffsets = null, LeadMilliseconds = 0 };
        return new CountIn(BarClicks(fromZero, volumePercent, sound).ToList(), length);
    }

    /// <summary>
    /// One or two bars (<paramref name="countInBars"/>) of clicks before <paramref name="startMilliseconds"/>, on the song's own beats: the clicks of the played bars that fall in the bars before the start, the high click on the real first beats.
    /// A bar is as long as a full bar of the bar where playing starts (a pickup counts in a full bar of its own signature); before the first bar the same meter is carried back.
    /// Null when no bar is played at the start.
    /// </summary>
    public static CountIn? CountInBefore(IReadOnlyList<PlayedBar> bars, double startMilliseconds, int volumePercent = LoudestVolumePercent, ClickSound sound = ClickSound.Click, int countInBars = ClickSounds.OneBar)
    {
        int startIndex = bars.ToList().FindIndex(played => played.EndMilliseconds > startMilliseconds);
        if (startIndex < 0)
        {
            return null;
        }

        int barCount = ClickSounds.CountInBarsOf(countInBars);
        if (startIndex == 0 && bars.Count > 1 && IsCountedAsTheSecond(bars[0], bars[1]))
        {
            return EvenBars(WithMeterOf(bars[1], bars[0]), barCount, volumePercent, sound);
        }

        var meter = bars[startIndex];
        var evenBar = meter with { BeatMilliseconds = meter.EvenBeatMilliseconds, BeatOffsets = null, LeadMilliseconds = 0 };
        double length = evenBar.FullLengthMilliseconds;
        double countInStart = startMilliseconds - (length * barCount);
        var before = BarsToCount(bars, startIndex, evenBar, countInStart).Where(played => played.StartMilliseconds < startMilliseconds).ToList();

        // A click is a note-on and its note-off, one after the other. A faster bar before a slower start bar can put more than one bar's beats in the window: the last ones are the count.
        var found = before
            .SelectMany(bar => BarClicks(bar, volumePercent, sound).Chunk(2))
            .Where(click => click[0].Milliseconds >= countInStart - EdgeMilliseconds && click[0].Milliseconds < startMilliseconds - EdgeMilliseconds)
            .ToList();
        var clicks = found
            .Skip(Math.Max(0, found.Count - (Math.Max(1, meter.Numerator) * barCount)))
            .SelectMany(click => click)
            .Select(click => click with { Milliseconds = click.Milliseconds - countInStart })
            .ToList();
        return new CountIn(clicks, length * barCount);
    }

    /// <summary>A first bar that is not marked as a pickup and is too short to count in with (<see cref="ShortFirstBar"/>).</summary>
    private static bool IsCountedAsTheSecond(PlayedBar first, PlayedBar second) =>
        first.LeadsIntoMeter && first.LeadMilliseconds <= 0
        && ShortFirstBar.IsShort(SignatureTicks(first), SignatureTicks(second), Sheets.MeterGrid.QuarterTicks);

    private static long SignatureTicks(PlayedBar bar) => bar.Numerator * 4L * Sheets.MeterGrid.QuarterTicks / Math.Max(1, bar.Denominator);

    /// <summary>A bar of the second bar's time signature at the first bar's tempo.</summary>
    private static PlayedBar WithMeterOf(PlayedBar second, PlayedBar first)
    {
        double beat = first.EvenBeatMilliseconds * first.Denominator / second.Denominator;
        return first with { Numerator = second.Numerator, Denominator = second.Denominator, BeatMilliseconds = beat, CountBeatMilliseconds = beat, BeatOffsets = null };
    }

    /// <summary>Whole even bars of clicks, one after the other.</summary>
    private static CountIn EvenBars(PlayedBar bar, int barCount, int volumePercent, ClickSound sound)
    {
        double length = bar.FullLengthMilliseconds;
        var clicks = Enumerable.Range(0, barCount)
            .SelectMany(index => BarClicks(bar with { StartMilliseconds = index * length, EndMilliseconds = (index + 1) * length }, volumePercent, sound))
            .ToList();
        return new CountIn(clicks, length * barCount);
    }

    /// <summary>
    /// The bars the count-in takes its clicks from: the song's own ones up to the start, as far back as they have the start bar's beats, and before them
    /// even bars of those beats. A pickup is first filled up to its real first beat.
    /// </summary>
    private static List<PlayedBar> BarsToCount(IReadOnlyList<PlayedBar> bars, int startIndex, PlayedBar evenBar, double countInStart)
    {
        int first = startIndex;
        while (first > 0 && bars[first - 1].EndMilliseconds > countInStart + EdgeMilliseconds && HasTheBeatsOf(bars[first - 1], evenBar))
        {
            first--;
        }

        var counted = bars.Skip(first).Take(startIndex - first + 1).ToList();
        double anchor = bars[first].StartMilliseconds;
        double lead = bars[first].LeadMilliseconds;
        if (lead > 0 && anchor > countInStart + EdgeMilliseconds)
        {
            counted.Insert(0, evenBar with { StartMilliseconds = anchor - lead, EndMilliseconds = anchor });
            anchor -= lead;
        }

        while (anchor > countInStart + EdgeMilliseconds)
        {
            anchor -= evenBar.FullLengthMilliseconds;
            counted.Insert(0, evenBar with { StartMilliseconds = anchor, EndMilliseconds = anchor + evenBar.FullLengthMilliseconds });
        }

        return counted;
    }

    private static bool HasTheBeatsOf(PlayedBar bar, PlayedBar evenBar) =>
        bar.Numerator == evenBar.Numerator && bar.Denominator == evenBar.Denominator && bar.BeatOffsets is null
        && Math.Abs(bar.BeatLengthMilliseconds - evenBar.BeatLengthMilliseconds) < EdgeMilliseconds
        && bar.EndMilliseconds - bar.StartMilliseconds <= evenBar.FullLengthMilliseconds + EdgeMilliseconds;

    /// <summary>The song with the clicks added: what is played while the metronome is on.</summary>
    public static SoundTimeline WithClicks(SoundTimeline song, IEnumerable<PlayedBar> bars, int volumePercent = LoudestVolumePercent, ClickSound sound = ClickSound.Click) =>
        song.With(For(bars, volumePercent, sound));

    /// <summary>The loudness of a click: the usual one scaled by the volume, never silent (a velocity of 0 would end the note) and never above the MIDI most.</summary>
    public static int VelocityAt(int usualVelocity, int volumePercent) =>
        Math.Clamp((int)Math.Round(usualVelocity * Math.Clamp(volumePercent, SilentVolumePercent, LoudestVolumePercent) / PercentDivisor), 1, MostVelocity);

    /// <summary>How long the beat dot stays lit after a beat, at most (half a beat for a fast one).</summary>
    public const double DotLitMilliseconds = 100;

    /// <summary>
    /// What the beat dot shows at a song time (milliseconds) inside the song: the same beats the metronome's clicks fall on, whatever the volume.
    /// None between beats and outside the bars (the count-in's beats are <see cref="CountInBeatAt"/>).
    /// </summary>
    public static ClickBeat BeatAt(IReadOnlyList<PlayedBar> bars, double songMilliseconds)
    {
        var bar = bars.FirstOrDefault(played => songMilliseconds >= played.StartMilliseconds && songMilliseconds < played.EndMilliseconds);
        if (bar is null)
        {
            return ClickBeat.None;
        }

        double elapsed = songMilliseconds - bar.StartMilliseconds;
        int beat = BeatNumberAt(bar, elapsed);
        if (beat < 0 || beat >= BeatCount(bar) || !IsLit(elapsed - bar.BeatOffset(beat), bar.BeatLength(beat)))
        {
            return ClickBeat.None;
        }

        return bar.BeatsBefore + beat == 0 ? ClickBeat.FirstBeat : ClickBeat.Beat;
    }

    /// <summary>
    /// What the beat dot shows during a count-in that was made at full volume (the dot ignores the volume) for a play that starts at <paramref name="startMilliseconds"/>, at the song time
    /// <paramref name="songMilliseconds"/> (before the start): lit with each click of the count-in, brighter on its first beats.
    /// </summary>
    public static ClickBeat CountInBeatAt(CountIn countIn, double startMilliseconds, double songMilliseconds)
    {
        double sinceCountInStart = songMilliseconds - (startMilliseconds - countIn.LengthMilliseconds);
        var onsets = countIn.Clicks.Where(click => click.IsNoteOn).ToList();
        for (int index = 0; index < onsets.Count; index++)
        {
            double beatLength = (index + 1 < onsets.Count ? onsets[index + 1].Milliseconds - onsets[index].Milliseconds : countIn.LengthMilliseconds - onsets[index].Milliseconds);
            double elapsed = sinceCountInStart - onsets[index].Milliseconds;
            if (elapsed >= 0 && elapsed < beatLength && IsLit(elapsed, beatLength))
            {
                return onsets[index].Data2 == FirstBeatVelocity ? ClickBeat.FirstBeat : ClickBeat.Beat;
            }
        }

        return ClickBeat.None;
    }

    /// <summary>The dot is lit for the start of a beat: up to <see cref="DotLitMilliseconds"/>, and half a beat at most.</summary>
    private static bool IsLit(double millisecondsSinceBeat, double beatLength) => millisecondsSinceBeat < Math.Min(DotLitMilliseconds, beatLength / 2);

    private static int BeatNumberAt(PlayedBar bar, double elapsed) => bar.BeatOffsets is { } offsets
        ? offsets.Count(offset => offset <= elapsed) - 1
        : (int)Math.Floor((elapsed + bar.LeadMilliseconds) / bar.BeatLengthMilliseconds) - bar.BeatsBefore;

    /// <summary>The clicks of a bar: its beats, fewer for a bar shorter than its signature. A pickup can hold no beat at all.</summary>
    private static int BeatCount(PlayedBar bar)
    {
        if (bar.BeatOffsets is { } offsets)
        {
            return offsets.Count;
        }

        double fromFirstBeat = bar.LeadMilliseconds + (bar.EndMilliseconds - bar.StartMilliseconds) - EdgeMilliseconds;
        int upToEnd = Math.Min((int)Math.Ceiling(fromFirstBeat / bar.BeatLengthMilliseconds), Math.Max(1, bar.Numerator));
        return bar.LeadMilliseconds > 0 ? Math.Max(0, upToEnd - bar.BeatsBefore) : Math.Max(1, upToEnd);
    }

    private static IEnumerable<SoundEvent> BarClicks(PlayedBar bar, int volumePercent, ClickSound sound)
    {
        if (volumePercent <= SilentVolumePercent)
        {
            yield break;
        }

        int beats = BeatCount(bar);
        for (int beat = 0; beat < beats; beat++)
        {
            double start = bar.StartMilliseconds + bar.BeatOffset(beat);
            double clickLength = Math.Min(ClickMilliseconds, bar.BeatLength(beat) / 2);
            bool isFirstBeat = bar.BeatsBefore + beat == 0;
            int key = isFirstBeat ? ClickSounds.FirstBeatKeyOf(sound) : ClickSounds.BeatKeyOf(sound);
            yield return SoundEvent.Of(start, ClickChunk, SoundEvent.NoteOnKind, DrumChannel, key, VelocityAt(isFirstBeat ? FirstBeatVelocity : BeatVelocity, volumePercent));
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

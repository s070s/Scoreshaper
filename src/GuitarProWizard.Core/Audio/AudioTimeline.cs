using GuitarProWizard.Core.Midi;

namespace GuitarProWizard.Core.Audio;

/// <summary>A tempo in beats a minute that starts on a beat (0 = the first beat of the song).</summary>
public sealed record BeatTempo(int Beat, double BeatsPerMinute);

/// <summary>
/// Turns seconds of the sound file into MIDI ticks by way of the beats: beat number n sits at tick n * TicksPerQuarter, a time
/// between two beats is placed in proportion, so the notes keep their place against the beats even when the playing speeds up
/// or slows down. The beats are extended back to the start of the file and forward past the last note, at the speed of the
/// first and the last beat. A beat is a quarter note, or an eighth note in 6/8 (the unit of the job's time signature). When the job
/// names where its first bar starts (the first downbeat), a shorter first bar (the pickup) holds what comes before, so the first
/// downbeat starts a bar. A stretch with no beat is first filled with beats (<see cref="BeatHoles"/>).
/// </summary>
public sealed class AudioTimeline
{
    public const int TicksPerQuarter = 480;

    // How far a written beat may lie from the found one before a new tempo starts: three of the finder's 20 ms steps,
    // so its jitter gives no new tempo while a band that speeds up stays with its recording.
    private const double MostDriftSeconds = 0.06;

    // A found beat that is exactly at the limit counts as inside it, whatever the rounding of the sums.
    private const double SameSeconds = 1e-9;

    private const int UnitOfQuarterNote = 4;

    // A first beat no later than this share of a beat is the start of the file, only found a moment late.
    private const double LateStartShare = 0.25;

    private readonly List<double> beatSeconds;
    private readonly int beatsInBar;

    private AudioTimeline(List<double> beatSeconds, int ticksPerBeat, int pickupBeats, int beatsInBar)
    {
        this.beatSeconds = beatSeconds;
        this.beatsInBar = beatsInBar;
        TicksPerBeat = ticksPerBeat;
        PickupBeats = pickupBeats;
    }

    /// <summary>The MIDI ticks of one beat: <see cref="TicksPerQuarter"/> for a quarter-note beat, half of it for an eighth-note beat (6/8).</summary>
    public int TicksPerBeat { get; }

    /// <summary>Where the sound file starts in the song, in seconds after the start of bar 1 (negative when the file starts before it).</summary>
    public double RecordingStartSeconds => 0 - beatSeconds[0];

    /// <summary>The beats of the short first bar before the first downbeat; 0 when the first bar is a whole bar or no downbeat is known.</summary>
    public int PickupBeats { get; }

    /// <summary>The beats of the job (or a steady grid from its tempo when it has under two beats), from the first one with music up to lastSeconds.</summary>
    public static AudioTimeline Build(AudioJobResult result, double lastSeconds)
    {
        var beats = result.BeatSeconds.Where(seconds => seconds >= 0).Distinct().Order().ToList();
        if (beats.Count < 2)
        {
            if (result.TempoBeatsPerMinute <= 0)
            {
                throw new InvalidDataException("No beat or tempo was found in this sound file, so no song was made.");
            }

            beats = [0, 60 / result.TempoBeatsPerMinute];
        }

        beats = [.. BeatHoles.Fill(beats)];
        double firstInterval = beats[1] - beats[0];
        double lastInterval = beats[^1] - beats[^2];
        int unit = result.TimeSignatureUnit > 0 ? result.TimeSignatureUnit : UnitOfQuarterNote;
        double firstNote = result.Notes.Count > 0 ? result.Notes.Min(note => note.StartSeconds) : lastSeconds;
        // Half a 32nd note: a 32nd is an eighth of a quarter-note beat and a quarter of an eighth-note beat.
        double halfThirtySecond = firstInterval * unit / 64;
        while (beats[0] > firstInterval * LateStartShare || firstNote < beats[0] - halfThirtySecond)
        {
            beats.Insert(0, beats[0] - firstInterval);
            CheckBeatCount(beats);
        }

        while (beats[^1] <= lastSeconds)
        {
            beats.Add(beats[^1] + lastInterval);
            CheckBeatCount(beats);
        }

        int beatsInBar = result.TimeSignatureBeats > 0 ? result.TimeSignatureBeats : UnitOfQuarterNote;
        return new AudioTimeline(beats, TicksPerQuarter * UnitOfQuarterNote / unit, PickupBeatsOf(beats, result), beatsInBar);
    }

    // The beats from the start to the first downbeat that do not fill a bar: they make a short first bar, so the downbeat starts the next one.
    private static int PickupBeatsOf(List<double> beats, AudioJobResult result)
    {
        if (result.FirstBarStartSeconds is not double firstBar || result.TimeSignatureBeats < 2)
        {
            return 0;
        }

        int firstDownbeatBeat = beats.IndexOf(beats.MinBy(beat => Math.Abs(beat - firstBar)));
        return firstDownbeatBeat % result.TimeSignatureBeats;
    }

    private static void CheckBeatCount(List<double> beats)
    {
        if (beats.Count > BarLayout.MostBars * 4)
        {
            throw new InvalidDataException("The beats found are far too close together for this sound file, so no song was made.");
        }
    }

    /// <summary>The MIDI tick of a time in seconds; a time before the first beat of the song is its start.</summary>
    public long ToTick(double seconds)
    {
        double inSong = Math.Max(beatSeconds[0], seconds);
        int index = beatSeconds.BinarySearch(inSong);
        int beat = Math.Clamp(index >= 0 ? index : ~index - 1, 0, beatSeconds.Count - 2);
        double inBeat = (inSong - beatSeconds[beat]) / (beatSeconds[beat + 1] - beatSeconds[beat]);
        return (long)Math.Round((beat + inBeat) * TicksPerBeat);
    }

    /// <summary>The number of the bar (from 1, the pickup counted) that holds a time of the sound file.</summary>
    public int BarNumberAt(double seconds)
    {
        int beat = (int)(ToTick(seconds) / TicksPerBeat);
        if (PickupBeats == 0)
        {
            return 1 + (beat / beatsInBar);
        }

        return beat < PickupBeats ? 1 : 2 + ((beat - PickupBeats) / beatsInBar);
    }

    /// <summary>
    /// The tempos, each from a bar line on: a stretch goes on bar by bar while every found beat lies within
    /// <see cref="MostDriftSeconds"/> of evenly spaced beats, and has the average tempo of its real length.
    /// </summary>
    public List<BeatTempo> Tempos()
    {
        var tempos = new List<BeatTempo>();
        int start = 0;
        while (start < beatSeconds.Count - 1)
        {
            int end = StretchEnd(start);
            tempos.Add(new BeatTempo(start, 60 * (end - start) / (beatSeconds[end] - beatSeconds[start])));
            start = end;
        }

        return tempos;
    }

    // At least one bar, even an uneven one, so the next stretch starts further on.
    private int StretchEnd(int start)
    {
        int end = NextBarLine(start);
        while (end < beatSeconds.Count - 1 && IsEven(start, NextBarLine(end)))
        {
            end = NextBarLine(end);
        }

        return end;
    }

    // The bar line after the beat (the pickup goes with the first whole bar), or the last beat.
    private int NextBarLine(int beat)
    {
        int barsBefore = Math.Max(0, beat - PickupBeats) / beatsInBar;
        return Math.Min(PickupBeats + ((barsBefore + 1) * beatsInBar), beatSeconds.Count - 1);
    }

    private bool IsEven(int start, int end)
    {
        double space = (beatSeconds[end] - beatSeconds[start]) / (end - start);
        return Enumerable.Range(start + 1, end - start - 1)
            .All(beat => Math.Abs(beatSeconds[beat] - beatSeconds[start] - ((beat - start) * space)) <= MostDriftSeconds + SameSeconds);
    }
}

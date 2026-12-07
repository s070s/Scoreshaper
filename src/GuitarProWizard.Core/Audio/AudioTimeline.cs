using GuitarProWizard.Core.Midi;

namespace GuitarProWizard.Core.Audio;

/// <summary>A tempo that starts on a beat (0 = the first beat of the song).</summary>
public sealed record BeatTempo(int Beat, double BeatsPerMinute);

/// <summary>
/// Turns seconds of the sound file into MIDI ticks by way of the beats: beat number n sits at tick n * TicksPerQuarter, a time
/// between two beats is placed in proportion, so the notes keep their place against the beats even when the playing speeds up
/// or slows down. The beats are extended back to the start of the file and forward past the last note, at the speed of the
/// first and the last beat.
/// </summary>
public sealed class AudioTimeline
{
    public const int TicksPerQuarter = 480;

    // Local tempo is taken over one 4/4 bar of beats, which smooths a beat tracker's small jitter (a single beat is often 5 % off).
    public const int DriftWindowBeats = 4;

    // A tempo change is written when the local tempo is more than 4 % from the tempo in force: about the smallest speed
    // change a listener hears (4 bpm at 100 bpm), and above the jitter that a 4-beat average leaves.
    public const double DriftShare = 0.04;

    private readonly List<double> beatSeconds;

    private AudioTimeline(List<double> beatSeconds) => this.beatSeconds = beatSeconds;

    /// <summary>The beats of the job (or a steady grid from its tempo when it has under two beats), covering 0 to lastSeconds.</summary>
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

        double firstInterval = beats[1] - beats[0];
        double lastInterval = beats[^1] - beats[^2];
        while (beats[0] > 0)
        {
            beats.Insert(0, beats[0] - firstInterval);
            CheckBeatCount(beats);
        }

        while (beats[^1] <= lastSeconds)
        {
            beats.Add(beats[^1] + lastInterval);
            CheckBeatCount(beats);
        }

        return new AudioTimeline(beats);
    }

    private static void CheckBeatCount(List<double> beats)
    {
        if (beats.Count > BarLayout.MostBars * 4)
        {
            throw new InvalidDataException("The beats found are far too close together for this sound file, so no song was made.");
        }
    }

    /// <summary>The MIDI tick of a time in seconds (0 or later).</summary>
    public long ToTick(double seconds)
    {
        int index = beatSeconds.BinarySearch(Math.Max(0, seconds));
        int beat = Math.Clamp(index >= 0 ? index : ~index - 1, 0, beatSeconds.Count - 2);
        double inBeat = (Math.Max(0, seconds) - beatSeconds[beat]) / (beatSeconds[beat + 1] - beatSeconds[beat]);
        return (long)Math.Round((beat + inBeat) * TicksPerQuarter);
    }

    /// <summary>
    /// One tempo when the local tempo never leaves the median by more than <see cref="DriftShare"/>; otherwise a change on each
    /// beat where the local tempo is more than <see cref="DriftShare"/> from the tempo in force.
    /// </summary>
    public List<BeatTempo> Tempos()
    {
        int intervals = beatSeconds.Count - 1;
        int window = Math.Min(DriftWindowBeats, intervals);
        var local = Enumerable.Range(0, intervals).Select(beat =>
        {
            int first = Math.Min(beat, intervals - window);
            return 60 * window / (beatSeconds[first + window] - beatSeconds[first]);
        }).ToList();

        double median = local.Order().ElementAt(intervals / 2);
        if (local.All(tempo => !Drifts(tempo, median)))
        {
            return [new BeatTempo(0, median)];
        }

        var tempos = new List<BeatTempo> { new(0, local[0]) };
        for (int beat = 1; beat < intervals; beat++)
        {
            if (Drifts(local[beat], tempos[^1].BeatsPerMinute))
            {
                tempos.Add(new BeatTempo(beat, local[beat]));
            }
        }

        return tempos;
    }

    private static bool Drifts(double tempo, double inForce) => Math.Abs(tempo - inForce) > inForce * DriftShare;
}

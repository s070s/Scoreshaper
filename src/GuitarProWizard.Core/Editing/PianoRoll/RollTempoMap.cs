using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>A tempo from a tick on, in beats per minute (a quarter note).</summary>
public readonly record struct RollTempoPoint(long Tick, double BeatsPerMinute);

/// <summary>
/// Turns song time into ticks and back, for recording: the tempo changes of the song as points, a quarter note is 960 ticks. Between two points the tempo is
/// steady, so a take that crosses a tempo change is converted piece by piece.
/// </summary>
public sealed class RollTempoMap
{
    private const double MillisecondsPerMinute = 60000;
    private const double TicksPerQuarter = 960;
    private const double FallbackTempo = 120;

    private readonly long[] ticks;
    private readonly double[] tempos;
    private readonly double[] milliseconds;

    /// <summary>The points may come in any order; a point at tick 0 is added from the first one when missing. Tempos must be above 0.</summary>
    public RollTempoMap(IEnumerable<RollTempoPoint> points)
    {
        var sorted = points.OrderBy(point => point.Tick).ToList();
        if (sorted.Count == 0)
        {
            throw new ArgumentException("A tempo map needs at least one tempo.", nameof(points));
        }

        if (sorted.Any(point => point.BeatsPerMinute <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(points), "A tempo must be above 0.");
        }

        if (sorted[0].Tick > 0)
        {
            sorted.Insert(0, new RollTempoPoint(0, sorted[0].BeatsPerMinute));
        }

        ticks = sorted.Select(point => Math.Max(0, point.Tick)).ToArray();
        tempos = sorted.Select(point => point.BeatsPerMinute).ToArray();
        milliseconds = new double[ticks.Length];
        for (int index = 1; index < ticks.Length; index++)
        {
            milliseconds[index] = milliseconds[index - 1] + (ticks[index] - ticks[index - 1]) * MillisecondsPerTick(tempos[index - 1]);
        }
    }

    /// <summary>The bars of the song the map was made from, so a recorded note snaps to the grid of its bar; null for a map made by hand.</summary>
    public RollTimeMap? Bars { get; private init; }

    /// <summary>A map with one steady tempo.</summary>
    public static RollTempoMap Steady(double beatsPerMinute) => new([new RollTempoPoint(0, beatsPerMinute)]);

    /// <summary>
    /// The tempo map of the song: its first tempo, then every tempo mark of the bars at its place in the bar (a gradual change in its steps). A later mark at
    /// the same tick wins.
    /// </summary>
    public static RollTempoMap From(Score score, RollTimeMap time)
    {
        var points = new List<RollTempoPoint> { new(0, score.Tempo > 0 ? score.Tempo : FallbackTempo) };
        var curve = new TempoCurve(score);
        if (curve.HasGradualChange)
        {
            return new RollTempoMap(points.Take(score.Tempo > 0 ? 0 : 1).Concat(StepsOf(curve, time, score.MasterBars.Count))) { Bars = time };
        }

        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            long barLength = time.BarEnd(bar) - time.BarStart(bar);
            foreach (var mark in score.MasterBars[bar].TempoAutomations.Where(mark => mark.Value > 0))
            {
                long tick = time.BarStart(bar) + (long)Math.Round(mark.RatioPosition * barLength);
                points.RemoveAll(point => point.Tick == tick);
                points.Add(new RollTempoPoint(tick, mark.Value));
            }
        }

        return new RollTempoMap(points) { Bars = time };
    }

    private static IEnumerable<RollTempoPoint> StepsOf(TempoCurve curve, RollTimeMap time, int bars) =>
        Enumerable.Range(0, bars).SelectMany(bar => curve.ChangesIn(curve.BarStart(bar), curve.BarStart(bar + 1))
            .Where(change => change.BeatsPerMinute > 0)
            .Select(change => new RollTempoPoint(time.BarStart(bar) + (long)Math.Round(change.Tick - curve.BarStart(bar)), change.BeatsPerMinute)));

    /// <summary>The song time of a tick in milliseconds from the song start.</summary>
    public double MillisecondsAt(long tick)
    {
        long safeTick = Math.Max(0, tick);
        int index = Array.FindLastIndex(ticks, start => start <= safeTick);
        return milliseconds[index] + (safeTick - ticks[index]) * MillisecondsPerTick(tempos[index]);
    }

    /// <summary>The tick of a song time (milliseconds from the song start) as a fraction of a tick; a time before the start is tick 0.</summary>
    public double TickAt(double songMilliseconds)
    {
        if (songMilliseconds <= 0)
        {
            return 0;
        }

        int index = Array.FindLastIndex(milliseconds, start => start <= songMilliseconds);
        return ticks[index] + (songMilliseconds - milliseconds[index]) / MillisecondsPerTick(tempos[index]);
    }

    private static double MillisecondsPerTick(double beatsPerMinute) => MillisecondsPerMinute / (beatsPerMinute * TicksPerQuarter);
}

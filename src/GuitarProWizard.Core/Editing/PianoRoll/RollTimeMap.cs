using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The time axis of the piano roll: the bars of the song in written order (repeats are not written out) and where each one
/// starts and ends, in alphaTab ticks (a quarter note is 960). Built once and rebuilt only when bars or time signatures change.
/// </summary>
public sealed class RollTimeMap
{
    private readonly long[] starts;
    private readonly long[] ends;
    private readonly int[] beatTicks;

    // The time a pickup bar lacks at its front; 0 for every other bar.
    private readonly long[] missing;

    private RollTimeMap(long[] starts, long[] ends, int[] beatTicks, long[] missing)
    {
        this.starts = starts;
        this.ends = ends;
        this.beatTicks = beatTicks;
        this.missing = missing;
    }

    public int BarCount => starts.Length;

    /// <summary>The end tick of the last bar (0 for a song without bars).</summary>
    public long SongEnd => ends.Length == 0 ? 0 : ends[^1];

    public static RollTimeMap From(Score score)
    {
        var masterBars = score.MasterBars;
        var starts = new long[masterBars.Count];
        var ends = new long[masterBars.Count];
        var beatTicks = new int[masterBars.Count];
        var missing = new long[masterBars.Count];
        for (int bar = 0; bar < masterBars.Count; bar++)
        {
            var masterBar = masterBars[bar];
            starts[bar] = (long)Math.Round(masterBar.Start);
            ends[bar] = starts[bar] + (long)Math.Round(masterBar.CalculateDuration());
            beatTicks[bar] = MeterGrid.BeatTicks(masterBar);
            missing[bar] = (long)Math.Round(TupletTime.MissingBeforeBar(masterBar));
        }

        return new RollTimeMap(starts, ends, beatTicks, missing);
    }

    public long BarStart(int bar) => starts[bar];

    public long BarEnd(int bar) => ends[bar];

    /// <summary>
    /// Where beats and grid steps of the bar are counted from: its start, and for a pickup bar the bar line it would have had as a full bar,
    /// as a pickup is the end of a bar. No note can stand between this place and the start of the bar.
    /// </summary>
    public long GridOrigin(int bar) => starts[bar] - missing[bar];

    /// <summary>The ticks of one beat of the bar (a dotted quarter in 6/8, 9/8 and 12/8).</summary>
    public int BeatTicks(int bar) => beatTicks[bar];

    /// <summary>The bar that holds the tick; a tick before the song is in bar 0, a tick at or after the end in the last bar.</summary>
    public int BarAt(long tick)
    {
        if (starts.Length == 0 || tick < starts[0])
        {
            return 0;
        }

        int found = Array.BinarySearch(starts, tick);
        return found >= 0 ? found : ~found - 1;
    }

    /// <summary>
    /// The tick of every grid step inside the bar, counted from <see cref="GridOrigin"/> (each rounded from its own count, so a step that is not
    /// whole ticks does not drift); the step must be more than 0. A pickup bar can begin between two steps.
    /// </summary>
    public IEnumerable<long> GridSteps(int bar, double stepTicks)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(stepTicks, 0);
        long origin = GridOrigin(bar);
        long count = StepsBeforeBar(bar, stepTicks);
        for (long tick = origin + (long)Math.Round(count * stepTicks); tick < ends[bar]; tick = origin + (long)Math.Round(++count * stepTicks))
        {
            yield return tick;
        }
    }

    /// <summary>How many steps a full bar would have before the first one inside this bar: 0 for every bar but a pickup.</summary>
    public int StepsBeforeBar(int bar, double stepTicks)
    {
        int count = 0;
        while (GridOrigin(bar) + (long)Math.Round(count * stepTicks) < starts[bar])
        {
            count++;
        }

        return count;
    }

    /// <summary>The beats that begin inside the bar; a beat on the bar line itself is left out, as the bar line is drawn on its own.</summary>
    public IEnumerable<long> BeatLines(int bar)
    {
        for (long tick = GridOrigin(bar) + beatTicks[bar]; tick < ends[bar]; tick += beatTicks[bar])
        {
            if (tick > starts[bar])
            {
                yield return tick;
            }
        }
    }

    /// <summary>The place for the status line: bar and beat, both counted from 1 ("12.3").</summary>
    public string BarBeatText(long tick)
    {
        if (starts.Length == 0)
        {
            return "1.1";
        }

        int bar = BarAt(tick);
        long beat = (Math.Max(tick, starts[bar]) - GridOrigin(bar)) / beatTicks[bar] + 1;
        return string.Create(CultureInfo.InvariantCulture, $"{bar + 1}.{beat}");
    }

    /// <summary>True when the other map has the same bars at the same places (so a bar-only change keeps every note's place).</summary>
    internal bool HasSameBars(RollTimeMap other) =>
        starts.AsSpan().SequenceEqual(other.starts) && ends.AsSpan().SequenceEqual(other.ends) && beatTicks.AsSpan().SequenceEqual(other.beatTicks)
        && missing.AsSpan().SequenceEqual(other.missing);
}

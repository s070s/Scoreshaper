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

    private RollTimeMap(long[] starts, long[] ends, int[] beatTicks)
    {
        this.starts = starts;
        this.ends = ends;
        this.beatTicks = beatTicks;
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
        for (int bar = 0; bar < masterBars.Count; bar++)
        {
            var masterBar = masterBars[bar];
            starts[bar] = (long)Math.Round(masterBar.Start);
            ends[bar] = starts[bar] + (long)Math.Round(masterBar.CalculateDuration());
            beatTicks[bar] = MeterGrid.BeatTicks(masterBar);
        }

        return new RollTimeMap(starts, ends, beatTicks);
    }

    public long BarStart(int bar) => starts[bar];

    public long BarEnd(int bar) => ends[bar];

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

    /// <summary>The tick of every grid step of the bar, from its start (each rounded from its own count, so a step that is not whole ticks does not drift); the step must be more than 0.</summary>
    public IEnumerable<long> GridSteps(int bar, double stepTicks)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(stepTicks, 0);
        long count = 0;
        for (long tick = starts[bar]; tick < ends[bar]; tick = starts[bar] + (long)Math.Round(++count * stepTicks))
        {
            yield return tick;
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
        long beat = Math.Max(0, tick - starts[bar]) / beatTicks[bar] + 1;
        return string.Create(CultureInfo.InvariantCulture, $"{bar + 1}.{beat}");
    }

    /// <summary>True when the other map has the same bars at the same places (so a bar-only change keeps every note's place).</summary>
    internal bool HasSameBars(RollTimeMap other) =>
        starts.AsSpan().SequenceEqual(other.starts) && ends.AsSpan().SequenceEqual(other.ends) && beatTicks.AsSpan().SequenceEqual(other.beatTicks);
}

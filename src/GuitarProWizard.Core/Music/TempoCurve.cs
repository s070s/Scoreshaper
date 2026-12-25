using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>A tempo that takes force at a place of the song: ticks from its start in written order (a quarter note is 960), beats per minute.</summary>
internal readonly record struct TempoChange(double Tick, double BeatsPerMinute);

/// <summary>
/// The tempo in force at each place of the song in written order, gradual marks counted in: a gradual mark (Guitar Pro's gradual tempo change) goes to the
/// next mark in even steps of one quarter note; any other mark holds until the next one. The sound, the lengths and the piano roll all ask here.
/// </summary>
internal sealed class TempoCurve
{
    private const double TicksPerStep = 960;

    private sealed record Mark(double Tick, double BeatsPerMinute, bool IsGradual);

    private readonly List<Mark> marks;
    private readonly double[] barStarts;

    public TempoCurve(Score score)
    {
        barStarts = new double[score.MasterBars.Count + 1];
        // Of several marks at one place the last one counts, as it does when the song plays.
        var byTick = new SortedDictionary<double, Mark> { [0] = new(0, score.Tempo, IsGradual: false) };
        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            var masterBar = score.MasterBars[bar];
            double length = masterBar.CalculateDuration();
            foreach (var automation in masterBar.TempoAutomations.Where(mark => mark.Value > 0).OrderBy(mark => mark.RatioPosition))
            {
                double tick = barStarts[bar] + Math.Round(automation.RatioPosition * length);
                byTick[tick] = new Mark(tick, automation.Value, automation.IsLinear);
            }

            barStarts[bar + 1] = barStarts[bar] + length;
        }

        marks = [.. byTick.Values];
        HasGradualChange = Enumerable.Range(0, marks.Count).Any(IsGliding);
    }

    /// <summary>True when the tempo glides somewhere in the song.</summary>
    public bool HasGradualChange { get; }

    /// <summary>Where the bar starts; the number of bars gives the end of the song.</summary>
    public double BarStart(int bar) => barStarts[bar];

    /// <summary>The tempo at the place.</summary>
    public double At(double tick) => At(IndexAt(tick), tick);

    /// <summary>True when the place lies inside a gradual change, so a mark set there has to be gradual too.</summary>
    public bool IsGradualAt(double tick) => IsGliding(IndexAt(tick));

    /// <summary>
    /// Every tempo that takes force from <paramref name="from"/> up to <paramref name="until"/>, in time order: the marks, the steps of a gradual change, and
    /// the tempo reached at <paramref name="from"/> when a gradual change runs through it.
    /// </summary>
    public IEnumerable<TempoChange> ChangesIn(double from, double until)
    {
        for (int index = IndexAt(from); index < marks.Count && marks[index].Tick < until; index++)
        {
            var mark = marks[index];
            bool isGliding = IsGliding(index);
            if (mark.Tick >= from)
            {
                yield return new TempoChange(mark.Tick, mark.BeatsPerMinute);
            }
            else if (isGliding)
            {
                yield return new TempoChange(from, At(index, from));
            }

            if (!isGliding)
            {
                continue;
            }

            double end = Math.Min(until, marks[index + 1].Tick);
            for (double tick = mark.Tick + TicksPerStep; tick < end; tick += TicksPerStep)
            {
                if (tick > from)
                {
                    yield return new TempoChange(tick, At(index, tick));
                }
            }
        }
    }

    private bool IsGliding(int index) =>
        marks[index].IsGradual && index + 1 < marks.Count && marks[index + 1].BeatsPerMinute != marks[index].BeatsPerMinute;

    private double At(int index, double tick)
    {
        var mark = marks[index];
        if (!IsGliding(index))
        {
            return mark.BeatsPerMinute;
        }

        var next = marks[index + 1];
        double share = (tick - mark.Tick) / (next.Tick - mark.Tick);
        return mark.BeatsPerMinute + ((next.BeatsPerMinute - mark.BeatsPerMinute) * share);
    }

    /// <summary>The last mark at or before the place (the first one is at the start of the song).</summary>
    private int IndexAt(double tick)
    {
        int low = 0;
        int high = marks.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (marks[middle].Tick <= tick)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }
}

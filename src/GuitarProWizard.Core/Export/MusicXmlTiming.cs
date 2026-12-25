using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// How the ticks of alphaTab (960 for a quarter note) become the whole-number lengths of one MusicXML part. The part's "divisions" (units for a quarter note) are as small
/// as every length in the part allows; a part with tuplets counts in finer units, so a triplet eighth is a whole number of them and the bar adds up exactly (alphaTab itself
/// rounds the length of a beat in a septuplet to whole ticks, so seven of them are a tick short).
/// </summary>
internal sealed class MusicXmlTiming
{
    private const long TicksPerQuarter = 960;
    private const double TicksPerWholeNote = 4 * TicksPerQuarter;
    private const int MostTupletNotes = 32;
    private const long MostDivisions = 100_000;

    /// <summary>A length that differs from the beat's note value by less than this is only alphaTab's rounding; a bigger difference is a length of its own (a whole-bar rest).</summary>
    private const double RoundingTicks = 1;

    private readonly long tupletScale;
    private readonly long ticksPerUnit;

    /// <param name="beats">Every beat of the part.</param>
    /// <param name="tempoTicks">The places in their bars of the tempos the part writes: the unit is fine enough to reach them, when a sensible unit can.</param>
    public MusicXmlTiming(IEnumerable<Beat> beats, IEnumerable<double> tempoTicks)
    {
        var timed = beats.Where(beat => beat.GraceType == GraceType.None).ToList();
        long exactScale = timed.Select(TupletNotesOf).Aggregate(1L, LeastCommonMultiple);
        (tupletScale, ticksPerUnit) = Measure(timed, exactScale);
        if (TicksPerQuarter * tupletScale / ticksPerUnit > MostDivisions)
        {
            // Such a part cannot be counted exactly in a sensible unit; its tuplet lengths are rounded to a tick.
            (tupletScale, ticksPerUnit) = Measure(timed, 1);
        }

        long finer = tempoTicks.Select(ticks => (long)Math.Round(ticks * tupletScale)).Aggregate(ticksPerUnit, GreatestCommonDivisor);
        if (TicksPerQuarter * tupletScale / finer <= MostDivisions)
        {
            ticksPerUnit = finer;
        }

        Divisions = (int)(TicksPerQuarter * tupletScale / ticksPerUnit);
    }

    /// <summary>Units for a quarter note.</summary>
    public int Divisions { get; }

    /// <summary>The length of a beat in units (at least 1).</summary>
    public int DurationOf(Beat beat) => (int)Math.Max(1, Scaled(beat, tupletScale) / ticksPerUnit);

    /// <summary>A place in a bar in units, counted from the bar's start.</summary>
    public int UnitsOf(double ticks) => (int)Math.Round(ticks * tupletScale / ticksPerUnit);

    /// <summary>The finest unit that holds every length: the scale (ticks are counted in 1/scale) and how many of those fine ticks one unit is.</summary>
    private static (long Scale, long TicksPerUnit) Measure(List<Beat> beats, long scale)
    {
        long unit = beats.Select(beat => Scaled(beat, scale)).Aggregate(TicksPerQuarter * scale, GreatestCommonDivisor);
        return (scale, unit);
    }

    private static long Scaled(Beat beat, long scale) => Math.Max(1, (long)Math.Round(TicksOf(beat) * scale));

    /// <summary>The length of the beat in ticks, from its note value, dots and tuplet; the length alphaTab gives it when that is not the same thing.</summary>
    private static double TicksOf(Beat beat)
    {
        double noteTicks = beat.Duration > 0 ? TicksPerWholeNote / (int)beat.Duration : TicksPerWholeNote * -(int)beat.Duration;
        double dotted = noteTicks * (2 - Math.Pow(0.5, beat.Dots));
        double exact = beat.HasTuplet && beat.TupletNumerator > 0 && beat.TupletDenominator > 0 ? dotted * beat.TupletDenominator / beat.TupletNumerator : dotted;
        return Math.Abs(exact - beat.DisplayDuration) < RoundingTicks ? exact : beat.DisplayDuration;
    }

    /// <summary>The "3" of a triplet; 1 for a beat that is no tuplet or whose tuplet is too big to count in.</summary>
    private static long TupletNotesOf(Beat beat)
    {
        bool isCountable = beat.HasTuplet && beat.TupletNumerator >= 2 && beat.TupletNumerator <= MostTupletNotes;
        return isCountable ? (long)beat.TupletNumerator : 1;
    }

    private static long GreatestCommonDivisor(long first, long second)
    {
        while (second != 0)
        {
            (first, second) = (second, first % second);
        }

        return first;
    }

    private static long LeastCommonMultiple(long first, long second) => first / GreatestCommonDivisor(first, second) * second;
}

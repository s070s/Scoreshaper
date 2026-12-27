namespace GuitarProWizard.Core.Midi;

/// <summary>One bar on the grid. Start and Length are in grid steps.</summary>
public sealed record BarSlot(int Start, int Length, int Numerator, int Denominator)
{
    public int End => Start + Length;
}

/// <summary>
/// MIDI notes start at any tick; written music needs a grid. A quarter note has 48 steps, so 32nd notes (6 steps),
/// 16th-note triplets (8 steps), 64th notes (3 steps) and 32nd-note triplets (4 steps) fit; <see cref="RhythmGrid"/> picks one of them beat by beat. Bars are whole 32nd notes long.
/// </summary>
public static class BarLayout
{
    public const int StepsPerQuarter = 48;
    private const int StepsPerThirtySecond = 6;
    private const int ThirtySecondsPerWhole = 32;
    /// <summary>Real songs have a few hundred bars; a damaged file (one note lasting hours) would fill the memory.</summary>
    public const int MostBars = 10_000;

    /// <summary>The first grid step at or after a MIDI time (capped, so a huge time cannot wrap around).</summary>
    public static int StepAtOrAfter(long tick, int ticksPerQuarter) =>
        (int)Math.Min(int.MaxValue, Math.Ceiling(tick * (double)StepsPerQuarter / ticksPerQuarter));

    /// <summary>
    /// Bars from the start to at least endStep, and <paramref name="spareBars"/> more after them. Time signature changes start at the next
    /// bar line.
    /// </summary>
    public static List<BarSlot> Build(MidiSong song, int endStep, List<string> warnings, int spareBars = 0)
    {
        var bars = new List<BarSlot>();
        bool warnedAboutSignature = false;
        int start = 0;
        do
        {
            long tick = ToTick(start, song.TicksPerQuarter);
            var signature = song.TimeSignatures.Last(change => change.Tick <= tick);
            int thirtySeconds = ThirtySecondsPerWhole * signature.Numerator / signature.Denominator;
            bool fitsGrid = thirtySeconds * signature.Denominator == ThirtySecondsPerWhole * signature.Numerator && thirtySeconds > 0;
            if (!fitsGrid && !warnedAboutSignature)
            {
                warnings.Add($"Time signature {signature.Numerator}/{signature.Denominator} does not fit the 1/32 grid; bars were rounded.");
                warnedAboutSignature = true;
            }

            // A spare bar is cut off again when nothing is written in it, so it does not count against the limit.
            if (bars.Count == MostBars && start < endStep)
            {
                throw new InvalidDataException(
                    $"This MIDI file is longer than {MostBars:N0} bars (a note probably lasts far too long), so it was not read.");
            }

            int length = Math.Max(1, thirtySeconds) * StepsPerThirtySecond;
            bars.Add(new BarSlot(start, length, signature.Numerator, signature.Denominator));
            start += length;
        }
        while (start < endStep || spareBars-- > 0);

        return bars;
    }

    private static long ToTick(int step, int ticksPerQuarter) =>
        (long)Math.Round(step * (double)ticksPerQuarter / StepsPerQuarter);
}

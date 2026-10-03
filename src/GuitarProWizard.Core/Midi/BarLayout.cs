namespace GuitarProWizard.Core.Midi;

/// <summary>One bar on the grid. Start and Length are in grid steps.</summary>
public sealed record BarSlot(int Start, int Length, int Numerator, int Denominator, int BeatsPerMinute)
{
    public int End => Start + Length;
}

/// <summary>
/// MIDI notes start at any tick; written music needs a grid. A quarter note has 24 steps, so both 32nd notes (3 steps)
/// and 16th-note triplets (4 steps) fit; <see cref="RhythmGrid"/> picks one of them beat by beat. Bars are whole 32nd notes long.
/// </summary>
public static class BarLayout
{
    public const int StepsPerQuarter = 24;
    private const int StepsPerThirtySecond = 3;
    private const int ThirtySecondsPerWhole = 32;

    /// <summary>The first grid step at or after a MIDI time.</summary>
    public static int StepAtOrAfter(long tick, int ticksPerQuarter) =>
        (int)Math.Ceiling(tick * (double)StepsPerQuarter / ticksPerQuarter);

    /// <summary>Bars from the start to at least endStep. Time signature and tempo changes start at the next bar line.</summary>
    public static List<BarSlot> Build(MidiSong song, int endStep, List<string> warnings)
    {
        var bars = new List<BarSlot>();
        bool warnedAboutSignature = false;
        int start = 0;
        do
        {
            long tick = ToTick(start, song.TicksPerQuarter);
            var signature = song.TimeSignatures.Last(change => change.Tick <= tick);
            var tempo = song.Tempos.Last(change => change.Tick <= tick);
            int thirtySeconds = ThirtySecondsPerWhole * signature.Numerator / signature.Denominator;
            bool fitsGrid = thirtySeconds * signature.Denominator == ThirtySecondsPerWhole * signature.Numerator && thirtySeconds > 0;
            if (!fitsGrid && !warnedAboutSignature)
            {
                warnings.Add($"Time signature {signature.Numerator}/{signature.Denominator} does not fit the 32nd-note grid; bars were rounded.");
                warnedAboutSignature = true;
            }

            int length = Math.Max(1, thirtySeconds) * StepsPerThirtySecond;
            bars.Add(new BarSlot(start, length, signature.Numerator, signature.Denominator, (int)Math.Round(tempo.BeatsPerMinute)));
            start += length;
        }
        while (start < endStep);

        return bars;
    }

    private static long ToTick(int step, int ticksPerQuarter) =>
        (long)Math.Round(step * (double)ticksPerQuarter / StepsPerQuarter);
}

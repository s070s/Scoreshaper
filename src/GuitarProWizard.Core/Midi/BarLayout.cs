namespace GuitarProWizard.Core.Midi;

/// <summary>One bar on the 32nd-note grid. Start and Length are in grid steps.</summary>
public sealed record BarSlot(int Start, int Length, int Numerator, int Denominator, int BeatsPerMinute)
{
    public int End => Start + Length;
}

/// <summary>
/// MIDI notes start at any tick; written music needs a grid. Everything is rounded to the nearest 32nd note, which keeps
/// fast riffs and keeps the written rhythm readable.
/// </summary>
public static class BarLayout
{
    public const int StepsPerQuarter = 8;
    private const int StepsPerWhole = StepsPerQuarter * 4;

    public static int ToStep(long tick, int ticksPerQuarter) =>
        (int)Math.Round(tick * (double)StepsPerQuarter / ticksPerQuarter);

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
            int length = StepsPerWhole * signature.Numerator / signature.Denominator;
            bool fitsGrid = length * signature.Denominator == StepsPerWhole * signature.Numerator && length > 0;
            if (!fitsGrid && !warnedAboutSignature)
            {
                warnings.Add($"Time signature {signature.Numerator}/{signature.Denominator} does not fit the 32nd-note grid; bars were rounded.");
                warnedAboutSignature = true;
            }

            length = Math.Max(1, length);
            bars.Add(new BarSlot(start, length, signature.Numerator, signature.Denominator, (int)Math.Round(tempo.BeatsPerMinute)));
            start += length;
        }
        while (start < endStep);

        return bars;
    }

    private static long ToTick(int step, int ticksPerQuarter) =>
        (long)Math.Round(step * (double)ticksPerQuarter / StepsPerQuarter);
}

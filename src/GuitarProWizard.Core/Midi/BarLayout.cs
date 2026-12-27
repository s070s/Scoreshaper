using System.Globalization;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Midi;

/// <summary>One bar on the grid. Start and Length are in grid steps.</summary>
public sealed record BarSlot(int Start, int Length, int Numerator, int Denominator)
{
    public int End => Start + Length;

    /// <summary>True when the next bar is part of the same bar of the file, which was too long and was cut.</summary>
    public bool GoesOn { get; init; }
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
    // alphaTab and Guitar Pro know no time signature with more beats.
    private const int MostBeatsInABar = 32;
    /// <summary>Real songs have a few hundred bars; a damaged file (one note lasting hours) would fill the memory.</summary>
    public const int MostBars = 10_000;

    /// <summary>The first grid step at or after a MIDI time (capped, so a huge time cannot wrap around).</summary>
    public static int StepAtOrAfter(long tick, int ticksPerQuarter) =>
        (int)Math.Min(int.MaxValue, Math.Ceiling(tick * (double)StepsPerQuarter / ticksPerQuarter));

    /// <summary>
    /// Bars from the start to at least endStep, and <paramref name="spareBars"/> more after them. A time signature change inside a bar ends
    /// that bar there; a change less than a 32nd away from a bar line counts as on it.
    /// </summary>
    public static List<BarSlot> Build(MidiSong song, int endStep, List<string> warnings, int spareBars = 0)
    {
        var bars = new List<BarSlot>();
        bool warnedAboutSignature = false;
        bool warnedAboutLength = false;
        int start = 0;
        do
        {
            var signature = song.TimeSignatures.Last(change => StepOf(change.Tick, song.TicksPerQuarter) < start + StepsPerThirtySecond);
            int thirtySeconds = ThirtySecondsPerWhole * signature.Numerator / signature.Denominator;
            bool fitsGrid = thirtySeconds * signature.Denominator == ThirtySecondsPerWhole * signature.Numerator && thirtySeconds > 0;
            if (!fitsGrid && !warnedAboutSignature)
            {
                warnings.Add($"Time signature {signature.Numerator}/{signature.Denominator} does not fit the 1/32 grid; bars were rounded.");
                warnedAboutSignature = true;
            }

            if (signature.Numerator > MostBeatsInABar && !warnedAboutLength)
            {
                warnings.Add($"A bar of {signature.Numerator}/{signature.Denominator} is longer than Guitar Pro allows, so it was cut into shorter bars.");
                warnedAboutLength = true;
            }

            start = AddBar(bars, start, endStep, EndedByAChange(song, start, signature));
        }
        while (start < endStep || spareBars-- > 0);

        return bars;
    }

    /// <summary>Adds one bar, or all the bars a too long one is cut into, and returns where the next bar starts.</summary>
    private static int AddBar(List<BarSlot> bars, int start, int endStep, MidiTimeSignature signature)
    {
        int beatsLeft = signature.Numerator;
        do
        {
            // A spare bar is cut off again when nothing is written in it, so it does not count against the limit.
            if (bars.Count >= MostBars && start < endStep)
            {
                throw new InvalidDataException(
                    string.Create(CultureInfo.InvariantCulture, $"This MIDI file is longer than {MostBars:N0} bars (a note probably lasts far too long), so it was not read."));
            }

            int numerator = Math.Min(beatsLeft, MostBeatsInABar);
            beatsLeft -= numerator;
            int length = Math.Max(1, ThirtySecondsPerWhole * numerator / signature.Denominator) * StepsPerThirtySecond;
            bars.Add(new BarSlot(start, length, numerator, signature.Denominator) { GoesOn = beatsLeft > 0 });
            start += length;
        }
        while (beatsLeft > 0);

        return start;
    }

    /// <summary>
    /// The signature of the bar that starts at <paramref name="start"/>. When another one begins inside it, the bar ends there and gets the
    /// signature of its real length (an upbeat that the file does not name shifts every later change this way).
    /// </summary>
    private static MidiTimeSignature EndedByAChange(MidiSong song, int start, MidiTimeSignature signature)
    {
        int length = Math.Max(1, ThirtySecondsPerWhole * signature.Numerator / signature.Denominator) * StepsPerThirtySecond;
        var change = song.TimeSignatures.FirstOrDefault(next =>
            (next.Numerator, next.Denominator) != (signature.Numerator, signature.Denominator)
            && StepOf(next.Tick, song.TicksPerQuarter) - start >= StepsPerThirtySecond
            && start + length - StepOf(next.Tick, song.TicksPerQuarter) >= StepsPerThirtySecond);
        if (change is null)
        {
            return signature;
        }

        int thirtySeconds = (int)Math.Round((StepOf(change.Tick, song.TicksPerQuarter) - start) / StepsPerThirtySecond);
        var shorter = BeatChunker.TimeSignatureFor(thirtySeconds * (BeatChunker.TicksPerWhole / ThirtySecondsPerWhole), signature.Denominator);
        // A length of whole 32nd notes always has a signature.
        return shorter is { } real ? new MidiTimeSignature(signature.Tick, real.Numerator, real.Denominator) : signature;
    }

    private static double StepOf(long tick, int ticksPerQuarter) => tick * (double)StepsPerQuarter / ticksPerQuarter;
}

using AlphaTab.Model;

namespace GuitarProWizard.Core.Sheets;

/// <summary>A written length: the note value, its dot, and its length in alphaTab ticks (a quarter note is 960).</summary>
public sealed record NoteLength(Duration Duration, int Dots, int Ticks);

/// <summary>
/// How rests are written in a bar so the beat stays visible, following common engraving rules: every rest starts on
/// a multiple of its own length; in 6/8, 9/8 and 12/8 a rest never crosses a dotted-quarter beat unless it fills whole
/// beats; dotted rests only for whole compound beats.
/// </summary>
public static class MeterGrid
{
    public const int QuarterTicks = 960;
    public const int WholeTicks = QuarterTicks * 4;

    /// <summary>Plain note values from the longest to the shortest that sheets use.</summary>
    private static readonly NoteLength[] PlainLengths =
    [
        new(Duration.Whole, 0, WholeTicks),
        new(Duration.Half, 0, QuarterTicks * 2),
        new(Duration.Quarter, 0, QuarterTicks),
        new(Duration.Eighth, 0, QuarterTicks / 2),
        new(Duration.Sixteenth, 0, QuarterTicks / 4),
        new(Duration.ThirtySecond, 0, QuarterTicks / 8),
        new(Duration.SixtyFourth, 0, QuarterTicks / 16),
    ];

    public static int BarTicks(MasterBar bar) => WholeTicks * (int)bar.TimeSignatureNumerator / (int)bar.TimeSignatureDenominator;

    /// <summary>6/8, 9/8, 12/8 (and x/16 alike): the beat is three of the written unit.</summary>
    public static bool IsCompound(MasterBar bar) => IsCompound((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator);

    public static bool IsCompound(int numerator, int denominator) => numerator > 3 && numerator % 3 == 0 && denominator >= 8;

    public static int BeatTicks(MasterBar bar) =>
        (int)BeatTicks((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator, WholeTicks);

    /// <summary>The same rule for a time signature's two numbers, with the ticks of a whole note of the caller's clock.</summary>
    public static long BeatTicks(int numerator, int denominator, long wholeTicks)
    {
        long unit = wholeTicks / denominator;
        return IsCompound(numerator, denominator) ? unit * 3 : unit;
    }

    /// <summary>The written length of exactly these ticks (plain or with one dot), or null when there is none.</summary>
    public static NoteLength? LengthOf(int ticks)
    {
        foreach (var plain in PlainLengths)
        {
            if (plain.Ticks == ticks)
            {
                return plain;
            }

            if (plain.Ticks * 3 / 2 == ticks)
            {
                return plain with { Dots = 1, Ticks = ticks };
            }
        }

        return null;
    }

    /// <summary>
    /// The rests for a stretch of silence that starts `start` ticks into the bar, or null when it cannot be written
    /// cleanly (the stretch then keeps its rests as they are).
    /// </summary>
    public static List<NoteLength>? RestsFor(int start, int length, MasterBar bar)
    {
        var rests = new List<NoteLength>();
        int position = start;
        int left = length;
        while (left > 0)
        {
            var rest = LongestRestAt(position, left, bar);
            if (rest == null)
            {
                return null;
            }

            rests.Add(rest);
            position += rest.Ticks;
            left -= rest.Ticks;
        }

        return rests;
    }

    private static NoteLength? LongestRestAt(int position, int left, MasterBar bar)
    {
        int beat = BeatTicks(bar);
        if (IsCompound(bar))
        {
            var wholeBeats = CompoundBeatRest(position, left, beat);
            if (wholeBeats != null)
            {
                return wholeBeats;
            }
        }

        foreach (var plain in PlainLengths)
        {
            if (plain.Ticks > left || position % plain.Ticks != 0)
            {
                continue;
            }

            // In compound time a plain rest stays inside one dotted beat (two eighths may share a quarter rest).
            bool crossesBeat = IsCompound(bar) && position % beat + plain.Ticks > beat;
            if (!crossesBeat)
            {
                return plain;
            }
        }

        return null;
    }

    /// <summary>A dotted rest that fills one or two whole compound beats from a beat start (dotted quarter, dotted half).</summary>
    private static NoteLength? CompoundBeatRest(int position, int left, int beat)
    {
        if (position % beat != 0)
        {
            return null;
        }

        foreach (int beats in new[] { 2, 1 })
        {
            int ticks = beats * beat;
            bool aligned = position / beat % beats == 0;
            var length = LengthOf(ticks);
            if (ticks <= left && aligned && length != null)
            {
                return length;
            }
        }

        return null;
    }
}

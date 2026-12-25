using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The time of beats with a tuplet counted exactly. alphaTab cuts the length of every tuplet beat to whole ticks (a 7:4 sixteenth lasts 137 ticks, not 137.14), so a
/// group of such beats ends a tick or two before its time and every beat after it starts that much early. The roll counts a tuplet beat at its exact length
/// (written length times the time it fits in, over its notes) and rounds only the places it shows, so a group adds up to its time and the beats after it keep their place.
/// </summary>
internal static class TupletTime
{
    /// <summary>Where the beat starts and ends in its bar in whole ticks. Both places are rounded (not the length), so beats next to each other meet.</summary>
    public static (int Start, int End) WrittenSpan(Beat beat)
    {
        double start = StartInBar(beat);
        return ((int)Math.Round(start), (int)Math.Round(start + ExactDuration(beat)));
    }

    /// <summary>How long the beat lasts: its alphaTab length, or for a tuplet beat its exact length; a grace beat takes no time.</summary>
    public static double ExactDuration(Beat beat)
    {
        if (beat.GraceType != GraceType.None)
        {
            return 0;
        }

        bool isTuplet = beat.TupletNumerator > 1 && beat.TupletDenominator >= 1;
        return isTuplet ? RhythmCommand.Ticks(beat.Duration, (int)beat.Dots) * beat.TupletDenominator / beat.TupletNumerator : beat.DisplayDuration;
    }

    /// <summary>The time a pickup bar lacks at its front (the time signature's length minus its own); 0 for any other bar.</summary>
    public static double MissingBeforeBar(MasterBar bar) =>
        bar.IsAnacrusis ? Math.Max(0, bar.CalculateDuration(respectAnacrusis: false) - bar.CalculateDuration()) : 0;

    /// <summary>Where the beat stands in its measure: its start in the bar, in a pickup bar after the time the bar lacks, as a pickup is the end of a measure.</summary>
    public static double StartInMeasure(Beat beat) => StartInBar(beat) + MissingBeforeBar(beat.Voice.Bar.MasterBar);

    /// <summary>Where the beat starts in its bar, counting the beats of its voice before it at their exact lengths.</summary>
    public static double StartInBar(Beat beat)
    {
        double start = beat.DisplayStart;
        foreach (var earlier in beat.Voice.Beats)
        {
            if (earlier == beat)
            {
                break;
            }

            start += ExactDuration(earlier) - earlier.DisplayDuration;
        }

        return start;
    }
}

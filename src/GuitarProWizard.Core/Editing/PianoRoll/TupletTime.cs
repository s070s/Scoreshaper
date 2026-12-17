using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The time of beats with a tuplet counted exactly. alphaTab cuts the length of every tuplet beat to whole ticks (a 7:4 sixteenth lasts 137 ticks, not 137.14), so a
/// group of such beats ends a tick or two before its time and every beat after it starts that much early. The roll counts a tuplet beat at its exact length
/// (written length times the time it fits in, over its notes) and rounds only the places it shows, so a group adds up to its time and the beats after it keep their place.
/// </summary>
internal static class TupletTime
{
    /// <summary>How long the beat lasts: its alphaTab length, or for a tuplet beat its exact length.</summary>
    public static double ExactDuration(Beat beat)
    {
        bool isTuplet = beat.TupletNumerator > 1 && beat.TupletDenominator >= 1;
        return isTuplet ? RhythmCommand.Ticks(beat.Duration, (int)beat.Dots) * beat.TupletDenominator / beat.TupletNumerator : beat.DisplayDuration;
    }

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

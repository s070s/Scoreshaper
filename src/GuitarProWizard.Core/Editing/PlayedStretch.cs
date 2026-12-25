namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Which passes of the bars play a range of written bars, for Loop these bars, Play selection, the piano roll's time selection and Export of selected
/// bars. The bars are given in the order they are played (written bar numbers from 0); a place in that order is a pass.
/// </summary>
internal static class PlayedStretch
{
    /// <summary>
    /// The first and the last pass of the first run that stays inside the bars <paramref name="firstBar"/> to <paramref name="lastBar"/> and holds the
    /// first one and, later, the last one; null when there is none. A range that is played once (<paramref name="isPlayedOnce"/>) stops before a
    /// repeat, so it ends the first time its last bar is played; a loop and an export play the repeats inside the range and end the last time.
    /// </summary>
    public static (int First, int Last)? Unbroken(IReadOnlyList<int> order, int firstBar, int lastBar, bool isPlayedOnce)
    {
        int pass = 0;
        while (pass < order.Count)
        {
            int start = -1;
            int firstEnd = -1;
            int lastEnd = -1;
            while (pass < order.Count && order[pass] >= firstBar && order[pass] <= lastBar)
            {
                if (start < 0 && order[pass] == firstBar)
                {
                    start = pass;
                }

                if (start >= 0 && order[pass] == lastBar)
                {
                    firstEnd = firstEnd < 0 ? pass : firstEnd;
                    lastEnd = pass;
                }

                pass++;
            }

            if (firstEnd >= 0)
            {
                // A loop whose run goes on to the end of the music ends there.
                int loopEnd = pass == order.Count ? order.Count - 1 : lastEnd;
                return (start, isPlayedOnce ? firstEnd : loopEnd);
            }

            pass++;
        }

        return null;
    }

    /// <summary>
    /// The passes of a loop or an export: the unbroken run, else across the bars between (a first and a second ending), else up to the last bar before
    /// the song goes on behind it. Null when one of the two bars is never played after the other.
    /// </summary>
    public static (int First, int Last)? ForLoop(IReadOnlyList<int> order, int firstBar, int lastBar) =>
        Unbroken(order, firstBar, lastBar, isPlayedOnce: false)
        ?? AcrossOtherBars(order, firstBar, lastBar)
        ?? UpToTheFirstBarBehind(order, firstBar, lastBar);

    /// <summary>From the first time the first bar is played to the first time the last bar is played after which the song does not go back into the range.</summary>
    private static (int First, int Last)? AcrossOtherBars(IReadOnlyList<int> order, int firstBar, int lastBar)
    {
        int start = IndexOf(order, firstBar);
        for (int pass = start; start >= 0 && pass < order.Count; pass++)
        {
            bool goesBackInside = pass + 1 < order.Count && order[pass + 1] >= firstBar && order[pass + 1] <= lastBar;
            if (order[pass] == lastBar && !goesBackInside)
            {
                return (start, pass);
            }
        }

        return null;
    }

    /// <summary>For a last bar that the song goes back from: the last time it is played before a bar behind it is.</summary>
    private static (int First, int Last)? UpToTheFirstBarBehind(IReadOnlyList<int> order, int firstBar, int lastBar)
    {
        int start = IndexOf(order, firstBar);
        int end = -1;
        for (int pass = start; start >= 0 && pass < order.Count && order[pass] <= lastBar; pass++)
        {
            end = order[pass] == lastBar ? pass : end;
        }

        return end < 0 ? null : (start, end);
    }

    private static int IndexOf(IReadOnlyList<int> order, int bar)
    {
        for (int pass = 0; pass < order.Count; pass++)
        {
            if (order[pass] == bar)
            {
                return pass;
            }
        }

        return -1;
    }
}

using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// The ending each bar lies in, as the MusicXML file states it (a bit for each pass, 0 outside endings). Many songs mark only the first bar of an
/// ending: the ending then lasts until its repeat sign, on the page and when it plays, so the file says so too.
/// </summary>
internal static class MusicXmlEndings
{
    public const int HighestEndingBit = 8;

    public static int[] Of(IList<MasterBar> bars)
    {
        int[] endings = [.. bars.Select(MarkOf)];
        bool isOneClosed = false;
        for (int index = 0; index < bars.Count; index++)
        {
            isOneClosed = isOneClosed && !bars[index].IsRepeatStart;
            if (MarkOf(bars[index]) != 0)
            {
                CarryOn(bars, endings, index, isOneClosed);
            }

            isOneClosed = isOneClosed || (endings[index] != 0 && bars[index].IsRepeatEnd);
        }

        return endings;
    }

    private static int MarkOf(MasterBar bar) => (int)bar.AlternateEndings & ((1 << HighestEndingBit) - 1);

    /// <summary>
    /// Gives the unmarked bars after a marked one its ending, up to the repeat sign or the next mark. The last ending of a repeat has no sign of
    /// its own: once a sign has closed an ending, a later sign counts only when another ending follows it.
    /// </summary>
    private static void CarryOn(IList<MasterBar> bars, int[] endings, int marked, bool isOneClosed)
    {
        int sign = RepeatSignAfter(bars, marked);
        bool anEndingFollows = sign >= 0 && sign + 1 < bars.Count && MarkOf(bars[sign + 1]) != 0;
        if (sign < 0 || (isOneClosed && !anEndingFollows))
        {
            return;
        }

        for (int index = marked + 1; index <= sign && MarkOf(bars[index]) == 0; index++)
        {
            endings[index] = endings[marked];
        }
    }

    /// <summary>The bar with the repeat sign the marked bar's ending runs to; -1 when it has the sign itself or a repeat start or the song's end comes first.</summary>
    private static int RepeatSignAfter(IList<MasterBar> bars, int marked)
    {
        if (bars[marked].IsRepeatEnd)
        {
            return -1;
        }

        for (int index = marked + 1; index < bars.Count && !bars[index].IsRepeatStart; index++)
        {
            if (bars[index].IsRepeatEnd)
            {
                return index;
            }
        }

        return -1;
    }
}

using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A version 3 or 4 file stores only the highest number of an ending. alphaTab 1.8.4 takes off the numbers of earlier endings, but stops looking
/// at the second repeat sign, so a third or fourth ending gets an earlier number again.
/// </summary>
internal static class OldEndingFixer
{
    // A bar holds the endings as one bit for each of the numbers 1 to 8.
    private const int MostNumbers = 8;

    public static void Fix(Score score, OldFileSong? song)
    {
        int used = 0;
        foreach (var bar in score.MasterBars)
        {
            int ending = (int)bar.AlternateEndings;
            if (bar.IsRepeatStart)
            {
                used = 0;
            }

            // alphaTab counts the numbers of the repeat before too, so an ending of a later repeat without a start sign can get none.
            int highest = song?.HighestEndings[(int)bar.Index] ?? 0;
            if (ending == 0 && highest > 0)
            {
                ending = 1 << (Math.Min(highest, MostNumbers) - 1);
                bar.AlternateEndings = ending;
            }

            // At least one number stays, so an ending of a later repeat without a start sign keeps its own.
            int ownNumbers = ending & ~used;
            if (ownNumbers != 0)
            {
                bar.AlternateEndings = ownNumbers;
            }

            used |= ending;
        }
    }
}

using AlphaTab.Model;

namespace GuitarProWizard.Tests.Export;

/// <summary>Songs with "repeat the previous bar" signs, each with the same music written out in full, ties over the bar lines too.</summary>
public static class PercentBarSongs
{
    /// <summary>The song with signs, the 0-based bars that carry one (bars 2 and 3 together: the two-bar sign), the song written out.</summary>
    public static TheoryData<string, int[], string> Cases => new()
    {
        { ":4 3.6 5.6 7.6 8.6 | r | r |", [1, 2], ":4 3.6 5.6 7.6 8.6 | 3.6 5.6 7.6 8.6 | 3.6 5.6 7.6 8.6 |" },
        { ":1 3.6 | 5.6 | r | r |", [2, 3], ":1 3.6 | 5.6 | 3.6 | 5.6 |" },
        // A note tied into the repeated bar is struck when the bar before the sign does not hold it, and tied when it does.
        { ":4 3.6 3.6 3.6 3.6 | -.6 r r r | r |", [2], ":4 3.6 3.6 3.6 3.6 | -.6 r r r | 3.6 r r r |" },
        { ":4 3.6 3.6 3.6 3.6 | -.6 r r 3.6 | r |", [2], ":4 3.6 3.6 3.6 3.6 | -.6 r r 3.6 | -.6 r r 3.6 |" },
        // A note tied out of the repeated bar.
        { ":4 r r r 3.6 | r | -.6 r r r |", [1], ":4 r r r 3.6 | r r r 3.6 | -.6 r r r |" },
        { ":4 r r r 3.6 | -.6 r r 3.6 | r | r |", [2, 3], ":4 r r r 3.6 | -.6 r r 3.6 | r r r 3.6 | -.6 r r 3.6 |" },
    };

    /// <summary>Puts the signs on the bars of the first track.</summary>
    public static Score Marked(Score score, int[] marks)
    {
        var bars = score.Tracks[0].Staves[0].Bars;
        bool isTwoBarSign = marks is [2, 3];
        foreach (int bar in marks)
        {
            var oneOfTwo = bar == marks[0] ? SimileMark.FirstOfDouble : SimileMark.SecondOfDouble;
            bars[bar].SimileMark = isTwoBarSign ? oneOfTwo : SimileMark.Simple;
        }

        return score;
    }
}

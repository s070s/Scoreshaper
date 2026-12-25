using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>The choice of View > Bar numbers reaches a print and a PDF, of the whole song and of some bars.</summary>
public class SheetBarNumberTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryChoice_PrintsItsOwnNumbers(bool someBars)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 " + string.Concat(Enumerable.Repeat("5.6 6.6 7.6 8.6 | ", 12)));
        (int First, int Last)? bars = someBars ? (3, 10) : null;
        byte[] Print(BarNumberDisplay choice)
        {
            new BarNumbersCommand(choice).Apply(score);
            return SongParts.PrintedSheet(score, null, new SheetSettings { BarsPerLine = 4 }, bars).Bytes;
        }

        byte[] everyBar = Print(BarNumberDisplay.AllBars);
        byte[] eachLine = Print(BarNumberDisplay.FirstOfSystem);
        byte[] never = Print(BarNumberDisplay.Hide);

        Assert.NotEqual(everyBar, eachLine);
        Assert.NotEqual(eachLine, never);
    }
}

using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>The key in a part's heading in a song that changes its key signature.</summary>
[Collection(AlphaTabCollection.Name)]
public class SheetKeyLineTests
{
    private static (string First, string Second) HeadingsOf(string firstSignature, string firstBar, string secondSignature, string secondBar)
    {
        var bars = Enumerable.Repeat(firstBar, 16).Concat(Enumerable.Repeat(secondBar, 8)).ToList();
        bars[0] = $"\\ks {firstSignature} {bars[0]}";
        bars[16] = $"\\ks {secondSignature} {bars[16]}";
        var score = TestSongs.FromAlphaTex("\\tempo 120 . " + string.Join(" | ", bars) + " |");
        var songKey = KeyFinder.Find(score).Key;
        var others = SheetKeyLine.KeysOfOtherSignatures(score);
        return (SheetKeyLine.For(score, [.. Enumerable.Range(0, 8)], songKey, others),
            SheetKeyLine.For(score, [.. Enumerable.Range(16, 8)], songKey, others));
    }

    [Theory]
    [InlineData("G", ":4 3.1 1.2 2.1 2.1", "C", ":4 1.2 3.2 1.1 0.2", "Key G/Em", "Key C/Am")]
    [InlineData("A", ":4 5.1 3.2 4.1 4.1", "D", ":4 3.2 5.2 3.1 2.2", "Key A/F#m", "Key D/Bm")]
    public void EachPart_NamesTheKeyOfItsOwnBars(
        string firstSignature, string firstBar, string secondSignature, string secondBar, string firstLine, string secondLine)
    {
        var headings = HeadingsOf(firstSignature, firstBar, secondSignature, secondBar);

        Assert.Equal((firstLine, secondLine), headings);
    }

    [Fact]
    public void APartWithoutNotesInTheSecondSignature_NamesTheKeyOfThatSignature()
    {
        var headings = HeadingsOf("G", ":4 3.1 1.2 2.1 2.1", "F", ":1 r");

        Assert.Equal("Key F/Dm", headings.Second);
    }
}

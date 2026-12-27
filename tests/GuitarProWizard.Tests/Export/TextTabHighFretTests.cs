using GuitarProWizard.Core.Export;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Export;

/// <summary>A text tab with a fret above the highest one ScoreShaper opens says so when it is written.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TextTabHighFretTests
{
    private static IReadOnlyList<string> NoticesOf(string bars) =>
        TextTabWriter.Write(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lead\" " + bars).Tracks[0]).Notices;

    [Theory]
    [InlineData(":4 25.1 3.6 r r |", "1 note")]
    [InlineData(":4 25.1 26.1 3.6 r |", "2 notes")]
    public void AFretAbove24_IsCounted(string bars, string notes)
    {
        Assert.Contains($"Lead has {notes} above fret 24, so ScoreShaper cannot open this text tab again. Keep the Guitar Pro file.", NoticesOf(bars));
    }

    [Theory]
    [InlineData(":4 24.1 3.6 r r |")]
    [InlineData(":4 25.1{x} 3.6 r r |")]
    public void Fret24AndADeadNote_GiveNoNotice(string bars)
    {
        Assert.DoesNotContain(NoticesOf(bars), notice => notice.Contains("above fret", StringComparison.Ordinal));
    }
}

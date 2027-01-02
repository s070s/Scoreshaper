using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Editor's music at 100 % against Guitar Pro 8's page view: 22 bars of eighths, 3 bars a line, about 110-115 pixels per staff and tab, the last line at its natural width.</summary>
public sealed class EditorSheetTests
{
    /// <summary>The width the bars of a full line share, in drawing units.</summary>
    private static double BarsWidthUnits => EditorSheet.WidthUnits - (2 * EditorSheet.InnerMarginUnits);

    private const int BarCount = 22;
    private const string BarOfEighths = ":8 0.3 2.3 4.3 0.2 1.2 3.2 5.2 3.2 |";

    private static EditorPage DrawnSheet(out IReadOnlyList<EditorLine> lines)
    {
        var score = TestSongs.FromAlphaTex("\\title \"Eighths\" . \\track \"Lead\" " + string.Concat(Enumerable.Repeat(BarOfEighths, BarCount)));
        var page = new EditorPage(score, [0], EditorLayout.Page, EditorSheet.WidthUnits);
        lines = page.DrawWindow(0, BarCount);
        return page;
    }

    [Fact]
    public void TwentyTwoBarsOfEighths_ThreeBarsALine_AsInGuitarPro()
    {
        using var page = DrawnSheet(out var lines);

        Assert.Equal(8, lines.Count);
        Assert.All(lines.Take(7), line => Assert.Equal(3, line.LastBar - line.FirstBar + 1));
        Assert.Equal(BarCount - 1, lines[^1].FirstBar);
    }

    [Fact]
    public void AStaffAndTabLine_TakesAbout110To125PixelsAt100Percent()
    {
        using var page = DrawnSheet(out var lines);

        double pitchPixels = (lines[2].Top - lines[1].Top) * EditorSheet.BaseScale;
        Assert.InRange(pitchPixels, 100, 125);
    }

    [Fact]
    public void TheSongsLastLine_KeepsItsNaturalWidth_AndTheOthersFillTheSheet()
    {
        using var page = DrawnSheet(out var lines);

        static double BarsWidth(EditorLine line) => line.Bars.Sum(bar => bar.Box.Width);
        // alphaTab keeps a few units at the left of each line for the brace.
        Assert.InRange(BarsWidth(lines[1]), BarsWidthUnits * 0.98, BarsWidthUnits + 1);
        Assert.True(BarsWidth(lines[^1]) < BarsWidthUnits / 2);
        Assert.InRange(lines[1].Bars[0].Box.X, EditorSheet.InnerMarginUnits - 1, EditorSheet.InnerMarginUnits + 8);
    }

    [Fact]
    public void AWindowThatEndsBeforeTheSongsEnd_FillsItsLastLine()
    {
        var score = TestSongs.FromAlphaTex("\\title \"Eighths\" . \\track \"Lead\" " + string.Concat(Enumerable.Repeat(BarOfEighths, BarCount)));
        using var page = new EditorPage(score, [0], EditorLayout.Page, EditorSheet.WidthUnits);

        var lines = page.DrawWindow(0, 4);

        Assert.InRange(lines[^1].Bars.Sum(bar => bar.Box.Width), BarsWidthUnits * 0.98, BarsWidthUnits + 1);
    }

    [Fact]
    public void ThePageSheet_IsCentredInAWideArea_AndFillsANarrowOne()
    {
        var score = TestSongs.FromAlphaTex("\\title \"Eighths\" . \\track \"Lead\" " + string.Concat(Enumerable.Repeat(BarOfEighths, 6)));
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(1600, 800, 1);

        using var wide = screen.Draw();
        double sheetPixels = EditorSheet.WidthUnits * screen.DrawScale;
        Assert.InRange(screen.Placed[0].X, ((1600 - sheetPixels) / 2) - 1, ((1600 - sheetPixels) / 2) + 1);

        screen.SetViewport(500, 800, 1);
        using var narrow = screen.Draw();
        Assert.True(screen.Placed[0].X < 20);
        Assert.True(screen.Placed[0].Line.Width * screen.DrawScale <= 500);
    }
}

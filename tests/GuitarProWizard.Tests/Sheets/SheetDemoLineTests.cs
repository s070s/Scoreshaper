using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>Every page of a sheet of the Demo carries a small line under the page number (owner, 2027-01-01).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SheetDemoLineTests
{
    private const float BottomMargin = 12 * 72 / 25.4f;
    private const int DotsPerInch = 144;

    private static readonly SheetHeading Heading = new("The song", "Guitar", "Tempo 120");

    private static (SheetDrawing Drawing, double Scale) DrawingFor(PaperSize paper)
    {
        var sheet = new SheetSettings { Paper = paper };
        var score = TestSongs.FromBarFrets([.. Enumerable.Range(0, 200).Select(bar => bar % 9)]);
        double scale = SheetWriter.DrawingScale(sheet);
        return (SheetRenderer.Draw(score, sheet, SheetPdfWriter.MusicWidth(paper) / scale), scale);
    }

    private static SKBitmap Page(SheetDrawing drawing, PaperSize paper, double scale, int page, bool isDemo) =>
        SKBitmap.Decode(SheetPdfWriter.PreviewPage(drawing, Heading, paper, scale, page, DotsPerInch, isDemo));

    [Theory]
    [InlineData(PaperSize.A4)]
    [InlineData(PaperSize.Letter)]
    public void EveryDemoPage_HasTheLineInTheBottomMargin_AndNothingElseChanges(PaperSize paper)
    {
        var (drawing, scale) = DrawingFor(paper);
        int pages = SheetPdfWriter.Write(drawing, Heading, paper, scale, isDemo: false).PageCount;
        Assert.InRange(pages, 2, 50);
        Assert.Equal(pages, SheetPdfWriter.Write(drawing, Heading, paper, scale, isDemo: true).PageCount);

        for (int page = 0; page < pages; page++)
        {
            using SKBitmap full = Page(drawing, paper, scale, page, isDemo: false);
            using SKBitmap demo = Page(drawing, paper, scale, page, isDemo: true);
            var changed = ChangedPixels(full, demo);

            // Below the page number, above the strip most printers leave empty (about 6 mm), and inside the side margins.
            float numberLine = (SheetPdfWriter.PageSize(paper).Height - BottomMargin) * DotsPerInch / 72;
            Assert.NotEmpty(changed);
            Assert.InRange(changed.Min(pixel => pixel.Y), numberLine + 3, full.Height);
            Assert.InRange(changed.Max(pixel => pixel.Y), numberLine, full.Height - 6 / 25.4 * DotsPerInch);
            Assert.InRange(changed.Min(pixel => pixel.X), 100, full.Width / 2);
            Assert.InRange(changed.Max(pixel => pixel.X), full.Width / 2, full.Width - 100);
            Assert.All(changed, pixel => Assert.Equal(SKColors.White, full.GetPixel(pixel.X, pixel.Y)));
        }
    }

    private static List<(int X, int Y)> ChangedPixels(SKBitmap full, SKBitmap demo)
    {
        Assert.Equal((full.Width, full.Height), (demo.Width, demo.Height));
        var (fullPixels, demoPixels) = (full.Pixels, demo.Pixels);
        return [.. Enumerable.Range(0, fullPixels.Length).Where(index => fullPixels[index] != demoPixels[index]).Select(index => (index % full.Width, index / full.Width))];
    }

    [Fact]
    public void TheFullVersionsPdf_IsTheSameAsBefore_AndTheDemosPdfHoldsTheLine()
    {
        var (drawing, scale) = DrawingFor(PaperSize.A4);

        byte[] full = SheetPdfWriter.Write(drawing, Heading, PaperSize.A4, scale, isDemo: false).Bytes;
        byte[] demo = SheetPdfWriter.Write(drawing, Heading, PaperSize.A4, scale, isDemo: true).Bytes;
        byte[] demoBook = SheetPdfWriter.WriteBook([new SheetSection(drawing, Heading)], PaperSize.A4, scale, "The song", isDemo: true).Bytes;

        Assert.Equal(ProductInfo.IsDemo ? demo : full, SheetPdfWriter.Write(drawing, Heading, PaperSize.A4, scale).Bytes);
        Assert.True(demo.Length > full.Length);
        Assert.True(demoBook.Length > SheetPdfWriter.WriteBook([new SheetSection(drawing, Heading)], PaperSize.A4, scale, "The song", isDemo: false).Bytes.Length);
        Assert.Equal("ScoreShaper Demo · https://s070s.itch.io/scoreshaper", DemoLimits.SheetLine);
    }

    /// <summary>For a look at the pages: set the environment variable to a folder.</summary>
    [Theory]
    [InlineData(PaperSize.A4)]
    [InlineData(PaperSize.Letter)]
    public void OnePagePerPaperSize_CanBeLookedAt(PaperSize paper)
    {
        var (drawing, scale) = DrawingFor(paper);
        byte[] picture = SheetPdfWriter.PreviewPage(drawing, Heading, paper, scale, 1, DotsPerInch, isDemo: true);
        Assert.NotEmpty(picture);
        if (Environment.GetEnvironmentVariable("SCORESHAPER_SHEET_PICTURES") is { Length: > 0 } folder)
        {
            File.WriteAllBytes(Path.Combine(folder, $"demo-{paper}.png"), picture);
        }
    }
}

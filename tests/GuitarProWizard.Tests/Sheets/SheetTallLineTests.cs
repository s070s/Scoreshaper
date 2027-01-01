using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>A line much taller than the page makes the whole sheet smaller, so the lines still fill the width.</summary>
[Collection(AlphaTabCollection.Name)]
public class SheetTallLineTests
{
    private static byte[] Band(int tracks)
    {
        string bars = string.Join(" | ", Enumerable.Repeat("0.6 1.6 2.6 3.6", 12));
        string song = "\\title \"T\" . " + string.Concat(Enumerable.Range(1, tracks).Select(track => $"\\track \"T{track}\" :4 {bars} "));
        return TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(song));
    }

    private static List<SheetPiece> Music(SheetDrawing drawing) => drawing.Pieces.Where(piece => piece.FirstBar != SheetRenderer.NoBar).ToList();

    private static SheetDrawing Made(byte[] bytes, SheetSettings sheet) => SheetWriter.Make(bytes, new SheetHeading("T", "All tracks", ""), sheet).Drawing!;

    [Fact]
    public void ALargeBand_IsDrawnSmaller_WithOneSizeThatFillsTheWidth()
    {
        var bytes = Band(20);
        var sheet = new SheetSettings();
        var normal = Music(SheetWriter.Draw(bytes, sheet));

        var music = Music(Made(bytes, sheet));

        double size = music[0].Size;
        Assert.True(size < normal[0].Size);
        Assert.All(music, piece => Assert.Equal(size, piece.Size));
        Assert.InRange(music[0].Width * size, normal[0].Width - 5, normal[0].Width + 5);
        // Every track still stands in the first line.
        Assert.InRange(music[0].Height, normal[0].Height * 0.9, normal[0].Height * 1.1);
    }

    [Fact]
    public void ALineThatNeedsLittleShrinking_IsDrawnAsBefore()
    {
        var bytes = Band(20);
        var sheet = new SheetSettings();
        var normal = SheetWriter.Draw(bytes, sheet);
        const double TallestBand = 14;
        double tallest = Music(normal).Max(piece => piece.Height * SheetWriter.DrawingScale(sheet) * piece.Size) + TallestBand;

        var drawing = SheetWriter.Draw(bytes, sheet, firstPageRoom: tallest * 0.9);

        Assert.Equal(normal.Pieces.Select(piece => (piece.FirstBar, piece.Size, piece.Height)), drawing.Pieces.Select(piece => (piece.FirstBar, piece.Size, piece.Height)));
    }

    [Fact]
    public void ASmallBand_IsDrawnAtTodaysSize()
    {
        var bytes = Band(5);
        var sheet = new SheetSettings();

        var made = Made(bytes, sheet);

        var normal = SheetWriter.Draw(bytes, sheet);
        Assert.Equal(normal.Pieces.Select(piece => (piece.FirstBar, piece.Size, piece.Height)), made.Pieces.Select(piece => (piece.FirstBar, piece.Size, piece.Height)));
    }
}

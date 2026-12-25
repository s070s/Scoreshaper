using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>A written pitch moves the key for the drawing only: a part drawn again (at a smaller size) keeps the same key.</summary>
public class SheetWrittenKeyTests
{
    private const int Bars = 6;

    /// <summary>Three parts in C written two semitones up, full of 16th notes: one bar fills a line, so the sheet draws it smaller.</summary>
    private static byte[] DenseBandWrittenUp()
    {
        string bar = ":16 " + string.Join(" ", Enumerable.Range(0, 16).Select(note => $"{note % 12}.{1 + (note % 6)}")) + " | ";
        var tracks = Enumerable.Range(1, 3).Select(track => $"\\track \"Gtr {track}\" " + string.Concat(Enumerable.Repeat(bar, Bars)));
        var score = TestSongs.FromAlphaTex(string.Join(" ", tracks));
        score.Tracks.SelectMany(track => track.Staves).ToList().ForEach(staff => staff.DisplayTranspositionPitch = -2);
        return GuitarProWriter.ToBytes(score);
    }

    [Fact]
    public void ADensePartDrawnSmaller_KeepsItsKeys_AndShowsTheSameTwoSharps()
    {
        byte[] part = DenseBandWrittenUp();
        var sheet = new SheetSettings();
        var read = ScoreReader.Load(part);

        var drawing = SheetWriter.Draw(part, sheet, read);

        Assert.True(drawing.MusicSize < 1, "the music should be drawn smaller");
        Assert.All(read.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars), bar => Assert.Equal(KeySignature.C, bar.KeySignature));
        double width = SheetPdfWriter.MusicWidth(sheet.Paper) / SheetWriter.DrawingScale(sheet) / drawing.MusicSize;
        var drawnOnce = SheetRenderer.Draw(ScoreReader.Load(part), sheet, width);
        var smaller = drawing.Pieces.Where(piece => piece.FirstBar != SheetRenderer.NoBar).Select(piece => SheetPictures.Pixels(piece.Picture));
        var expected = drawnOnce.Pieces.Where(piece => piece.FirstBar != SheetRenderer.NoBar).Select(piece => SheetPictures.Pixels(piece.Picture));
        Assert.Equal(expected.ToList(), smaller.ToList());
    }

    [Fact]
    public void TwoDrawingsOfOneScore_ShowTheSameKey()
    {
        var score = ScoreReader.Load(DenseBandWrittenUp());

        var first = SheetPictures.Draw(score);
        var second = SheetPictures.Draw(score);

        Assert.Equal(SheetPictures.Of(first), SheetPictures.Of(second));
    }
}

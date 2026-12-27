using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using SkiaSharp;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>A long part line and long section names stay inside the page.</summary>
public class LongHeadingTests
{
    private const float LineSize = 9.5f;
    private const float Margin = 15f * 72f / 25.4f;
    private const string LongName = "Second chorus with the long guitar solo and the whole choir";

    private static SheetPiece PieceWith(params SectionLabel[] labels)
    {
        using var recorder = new SKPictureRecorder();
        recorder.BeginRecording(new SKRect(0, 0, 500, 100));
        return new SheetPiece(recorder.EndRecording(), 500, 100, 0) { Labels = labels };
    }

    [Fact]
    public void ALongPartLine_GoesOverSeveralLines()
    {
        string parts = string.Join(", ", Enumerable.Range(0, 30).Select(part => $"Bars {(part * 4) + 1}-{(part * 4) + 4}"));

        var lines = SheetPdfWriter.SmallLines(new SheetHeading("Song", parts, "Tempo 120"), PaperSize.A4);

        using var font = new SKFont(SheetFonts.FindTypeface(["Segoe UI"], bold: false, italic: false), LineSize);
        Assert.True(lines.Count > 2);
        Assert.All(lines, line => Assert.True(SheetFonts.MeasureText(line, font) <= SheetPdfWriter.MusicWidth(PaperSize.A4), line));
    }

    [Fact]
    public void AShortHeading_IsAsBefore()
    {
        var lines = SheetPdfWriter.SmallLines(new SheetHeading("Song", "Guitar, bars 1-8", "Tempo 120"), PaperSize.A4);

        Assert.Equal(["Guitar, bars 1-8", "Tempo 120"], lines);
    }

    [Fact]
    public void LongSectionNames_StayOnThePage_AndAShortOneStaysWhole()
    {
        float pageWidth = SheetPdfWriter.PageSize(PaperSize.A4).Width;

        var marks = SheetPdfWriter.PlaceBandMarks(PieceWith(new SectionLabel(400, LongName), new SectionLabel(480, "Solo")), 1, pageWidth);

        Assert.Equal(2, marks.Count);
        Assert.All(marks, mark => Assert.True(mark.Left >= 0 && mark.Left + mark.Width <= pageWidth - Margin + 0.5f, mark.Text));
        Assert.Equal("Solo", marks[1].Text);
        Assert.True(marks[0].Left + marks[0].Width <= marks[1].Left);
    }

    [Fact]
    public void AShortSectionName_StandsAtItsBar()
    {
        var mark = SheetPdfWriter.PlaceBandMarks(PieceWith(new SectionLabel(40, "Verse")), 1, 600).Single();

        Assert.Equal("Verse", mark.Text);
        Assert.Equal(Margin + 40, mark.Left, 0.5f);
    }
}

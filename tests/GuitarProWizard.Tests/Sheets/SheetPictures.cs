using System.Security.Cryptography;
using AlphaTab.Model;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using SkiaSharp;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>Drawn sheets as short marks of their pixels, so a test can say that two drawings look the same or differ.</summary>
internal static class SheetPictures
{
    public static string Pixels(SKPicture picture)
    {
        using var bitmap = new SKBitmap((int)Math.Ceiling(picture.CullRect.Width), (int)Math.Ceiling(picture.CullRect.Height));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        canvas.DrawPicture(picture);
        return Convert.ToHexString(SHA256.HashData(bitmap.Bytes));
    }

    public static List<string> Of(SheetDrawing drawing) => drawing.Pieces.Select(piece => Pixels(piece.Picture)).ToList();

    /// <summary>The score drawn at the width a sheet of these settings is drawn at.</summary>
    public static SheetDrawing Draw(Score score, SheetSettings? settings = null)
    {
        var sheet = settings ?? new SheetSettings();
        return SheetRenderer.Draw(score, sheet, SheetPdfWriter.MusicWidth(sheet.Paper) / SheetWriter.DrawingScale(sheet));
    }

    /// <summary>The first page of the drawing under a heading, as PNG bytes.</summary>
    public static byte[] FirstPage(SheetDrawing drawing, string title = "T") => SheetPdfWriter.PreviewPage(
        drawing, new SheetHeading(title, "", ""), PaperSize.A4, SheetWriter.DrawingScale(new SheetSettings()), 0, 72);
}

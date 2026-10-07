using SkiaSharp;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// Draws text as the outlines of its letters. The PDF then needs no embedded fonts (which would make every sheet
/// about 2 MB) and still looks sharp at any zoom.
/// </summary>
internal static class SheetText
{
    public static void Draw(SKCanvas canvas, string text, float x, float baselineY, SKTextAlign align, SKFont font, SKPaint paint)
    {
        if (text.Length == 0)
        {
            return;
        }

        float width = font.MeasureText(text, paint);
        float left = align switch
        {
            SKTextAlign.Center => x - width / 2,
            SKTextAlign.Right => x - width,
            _ => x,
        };
        using var outline = font.GetTextPath(text, new SKPoint(left, baselineY));
        canvas.DrawPath(outline, paint);
    }
}

using System.Collections.Concurrent;
using SkiaSharp;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// Draws music symbols as font text: the PDF then holds each used symbol's shape once (about 30 times smaller and twice
/// as fast as an outline per symbol), and Bravura adds only the symbols used, not the whole font. Skia reads a font
/// loaded from a file one thread at a time, so each symbol's glyph and width are looked up once for the whole run;
/// drawing then needs no font look-up, and songs drawn at the same time no longer wait for each other.
/// </summary>
internal static class SheetMusicText
{
    /// <summary>Font size used to look up widths; widths grow in step with the size.</summary>
    private const float LookUpSize = 100;

    /// <summary>
    /// Room around the symbols, in font sizes, for Skia's quick "is it on the page" test; some Bravura symbols reach
    /// far outside their width.
    /// </summary>
    private const float BoundsMargin = 4;

    private static readonly ConcurrentDictionary<int, (ushort Glyph, float WidthPerSize)> Glyphs = new();

    /// <param name="missingSymbols">Gets every code point the font has no symbol for (nothing is drawn for those).</param>
    public static void Draw(SKCanvas canvas, string text, float x, float baselineY, bool centered, float size, SKPaint paint, ISet<int> missingSymbols)
    {
        var glyphs = new List<ushort>();
        var positions = new List<float>();
        float width = 0;
        for (int index = 0; index < text.Length; index += char.IsSurrogatePair(text, index) ? 2 : 1)
        {
            int codePoint = char.ConvertToUtf32(text, index);
            var (glyph, widthPerSize) = Glyphs.GetOrAdd(codePoint, LookUp);
            if (glyph == 0)
            {
                missingSymbols.Add(codePoint);
                continue;
            }

            glyphs.Add(glyph);
            positions.Add(width);
            width += widthPerSize * size;
        }

        if (glyphs.Count == 0)
        {
            return;
        }

        using var font = new SKFont(SheetFonts.Music, size) { LinearMetrics = true };
        using var builder = new SKTextBlobBuilder();
        float margin = BoundsMargin * size;
        var bounds = new SKRect(-margin, -margin, width + margin, margin);
        var run = builder.AllocateHorizontalRun(font, glyphs.Count, 0, bounds);
        run.SetGlyphs(glyphs.ToArray());
        run.SetPositions(positions.ToArray());
        using var blob = builder.Build();
        float left = centered ? x - width / 2 : x;
        canvas.DrawText(blob, left, baselineY, paint);
    }

    private static (ushort Glyph, float WidthPerSize) LookUp(int codePoint)
    {
        using var font = new SKFont(SheetFonts.Music, LookUpSize) { LinearMetrics = true };
        ushort glyph = font.GetGlyph(codePoint);
        if (glyph == 0)
        {
            return (0, 0);
        }

        float width = font.GetGlyphWidths([glyph], null)[0];
        return (glyph, width / LookUpSize);
    }
}

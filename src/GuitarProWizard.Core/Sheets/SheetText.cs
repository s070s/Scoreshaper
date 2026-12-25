using SkiaSharp;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// Draws text as the outlines of its letters. The PDF then needs no embedded fonts (which would make every sheet
/// about 2 MB) and still looks sharp at any zoom. Each text's outline is made once and moved into place: a sheet
/// repeats the same tab numbers and names hundreds of times, and identical outlines pack far smaller in the PDF.
/// </summary>
internal sealed class SheetText(ISet<int>? unprinted = null) : IDisposable
{
    /// <summary>The letters of the drawn texts that did not come out as written (<see cref="SheetFonts.LettersNotPrinted"/>).</summary>
    public ISet<int> Unprinted { get; } = unprinted ?? new HashSet<int>();

    private readonly Dictionary<(SKTypeface Typeface, float Size, string Text), (SKPath Outline, float Width)> outlines = [];

    public void Draw(SKCanvas canvas, string text, float x, float baselineY, SKTextAlign align, SKFont font, SKPaint paint)
    {
        if (text.Length == 0)
        {
            return;
        }

        var (outline, width) = OutlineOf(text, font, paint);
        float left = align switch
        {
            SKTextAlign.Center => x - width / 2,
            SKTextAlign.Right => x - width,
            _ => x,
        };
        canvas.Save();
        canvas.Translate(left, baselineY);
        canvas.DrawPath(outline, paint);
        canvas.Restore();
    }

    public void Dispose()
    {
        foreach (var (outline, _) in outlines.Values)
        {
            outline.Dispose();
        }

        outlines.Clear();
    }

    /// <summary>The text's outline with its baseline start at (0, 0), and its width.</summary>
    private (SKPath Outline, float Width) OutlineOf(string text, SKFont font, SKPaint paint)
    {
        var key = (font.Typeface, font.Size, text);
        if (!outlines.TryGetValue(key, out var found))
        {
            found = (SheetFonts.Outline(text, font), SheetFonts.MeasureText(text, font, paint));
            outlines[key] = found;
            Unprinted.UnionWith(SheetFonts.LettersNotPrinted(text, font.Typeface));
        }

        return found;
    }
}

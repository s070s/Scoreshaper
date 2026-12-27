using GuitarProWizard.Core.Sheets;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Small drawing helpers the roll's painters share: colour mixing, sharp 1 px lines and the text font.</summary>
internal static class RollDrawing
{
    /// <summary>9 points (BR-GF14) in device-independent pixels (96 per inch, 72 points per inch).</summary>
    public const float LabelSize = 12;

    /// <summary>The small size of the string number inside a note and of the ruler text.</summary>
    public const float SmallSize = 10;

    private const string TextFamily = "Segoe UI";
    private const float PixelCenter = 0.5f;

    /// <summary>The closing sign of a chord or section name that is cut on the ruler.</summary>
    public const string Ellipsis = "…";

    private static readonly SKTypeface TextTypeface = SheetFonts.FindTypeface([TextFamily], bold: false, italic: false);

    public static SKFont NewFont(float size) => new(TextTypeface, size) { Edging = SKFontEdging.SubpixelAntialias };

    /// <summary>The colour that is <paramref name="amount"/> (0 to 1) of the way from the first colour to the second; opaque.</summary>
    public static SKColor Mix(SKColor from, SKColor to, float amount)
    {
        float clamped = Math.Clamp(amount, 0f, 1f);
        return new SKColor(
            (byte)Math.Round(from.Red + ((to.Red - from.Red) * clamped)),
            (byte)Math.Round(from.Green + ((to.Green - from.Green) * clamped)),
            (byte)Math.Round(from.Blue + ((to.Blue - from.Blue) * clamped)));
    }

    public static SKColor WithOpacity(SKColor colour, float opacity) => colour.WithAlpha((byte)Math.Round(255 * Math.Clamp(opacity, 0f, 1f) * (colour.Alpha / 255f)));

    /// <summary>The position (in DIPs) of the middle of the device pixel that holds it, so a 1 px line stays sharp.</summary>
    public static float Snap(double position, float scale) => (float)((Math.Floor(position * scale) + PixelCenter) / scale);

    /// <summary>
    /// The name cut at its end, with the sign after it, until it fits the room; "" when not even its first letter and the sign fit, as half a name can
    /// read as another chord.
    /// </summary>
    public static string FittedName(string name, SKFont font, float room, string sign)
    {
        if (SheetFonts.MeasureText(name, font) <= room)
        {
            return name;
        }

        string cut = name;
        while (cut.Length > 1 && SheetFonts.MeasureText(cut.TrimEnd() + sign, font) > room)
        {
            cut = cut[..^1];
        }

        string fitted = cut.TrimEnd() + sign;
        return SheetFonts.MeasureText(fitted, font) <= room ? fitted : "";
    }

    /// <summary>Draws the text with its middle on the given y, starting at x (or ending at x when <paramref name="alignRight"/>).</summary>
    public static void DrawText(SKCanvas canvas, string text, float x, float middleY, SKFont font, SKPaint paint, bool alignRight = false)
    {
        float baseline = middleY + (font.Size * 0.36f);
        // A name may hold letters the roll's font lacks, so it is drawn run by run.
        float left = alignRight ? x - SheetFonts.MeasureText(text, font) : x;
        foreach (var (run, typeface) in SheetFonts.Runs(text, font.Typeface))
        {
            using var runFont = SheetFonts.WithTypeface(font, typeface);
            canvas.DrawText(run, left, baseline, SKTextAlign.Left, runFont, paint);
            left += runFont.MeasureText(run);
        }
    }
}

using System.Collections.Concurrent;
using AlphaTab.Model;
using AlphaTab.Platform;
using SkiaSharp;
using AlphaTabColor = AlphaTab.Model.Color;
using AlphaTabFont = AlphaTab.Model.Font;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// The drawing surface alphaTab draws printed sheets on. Everything is recorded as vector drawing (one picture per line
/// of music), so the PDF stays sharp at any zoom. Follows alphaTab's own Skia canvas, at scale 1 (pages scale later).
/// </summary>
internal sealed class SheetCanvas : ICanvas, IDisposable
{
    private const string NoText = "";

    private readonly SKPaint fillPaint = new() { IsAntialias = true, Style = SKPaintStyle.Fill, Color = SKColors.Black };
    private readonly SKPaint strokePaint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = SKColors.Black, StrokeWidth = 1 };
    private SKPictureRecorder? recorder;
    private SKCanvas? canvas;
    private readonly SKPathBuilder path = new();
    private readonly SheetText letters = new();

    /// <summary>
    /// alphaTab measures the same short texts (tab numbers, names) thousands of times per part, and Skia measures
    /// behind one program-wide lock, so songs drawn at the same time queued there. Measurements are kept for the run.
    /// </summary>
    private static readonly ConcurrentDictionary<(SKTypeface Typeface, float Size, string Text), MeasuredText> Measured = new();
    private const int MostMeasuredTexts = 100_000;
    private AlphaTabColor color = new(0, 0, 0, 255);
    private double lineWidth = 1;

    /// <summary>Music symbols the music font cannot draw; a sheet with any of them is not made.</summary>
    public HashSet<int> MissingSymbols { get; } = [];

    /// <summary>Letters of the drawn texts that did not come out as written.</summary>
    public IEnumerable<int> UnprintedLetters => letters.Unprinted;

    public AlphaTab.Settings Settings { get; set; } = null!;

    public AlphaTabFont Font { get; set; } = new("Arial", 10, FontStyle.Plain, FontWeight.Regular);

    public TextAlign TextAlign { get; set; } = TextAlign.Left;

    public TextBaseline TextBaseline { get; set; } = TextBaseline.Top;

    public AlphaTabColor Color
    {
        get => color;
        set
        {
            color = value;
            var skiaColor = new SKColor((byte)value.R, (byte)value.G, (byte)value.B, (byte)value.A);
            fillPaint.Color = skiaColor;
            strokePaint.Color = skiaColor;
        }
    }

    public double LineWidth
    {
        get => lineWidth;
        set
        {
            lineWidth = value;
            strokePaint.StrokeWidth = (float)value;
        }
    }

    private SKCanvas Drawing => canvas ?? throw new InvalidOperationException("alphaTab drew outside a render.");

    public void BeginRender(double width, double height)
    {
        recorder?.Dispose();
        recorder = new SKPictureRecorder();
        canvas = recorder.BeginRecording(SKRect.Create((float)width, (float)height));
    }

    /// <summary>The finished line of music as a vector picture (alphaTab hands it on as the render result).</summary>
    public object EndRender()
    {
        var picture = recorder!.EndRecording();
        recorder.Dispose();
        recorder = null;
        canvas = null;
        return picture;
    }

    public object OnRenderFinished() => NoText;

    public void FillRect(double x, double y, double w, double h)
    {
        if (w > 0)
        {
            Drawing.DrawRect((float)x, (float)y, (float)w, (float)h, fillPaint);
        }
    }

    public void StrokeRect(double x, double y, double w, double h) =>
        Drawing.DrawRect((float)x, (float)y, (float)w, (float)h, strokePaint);

    public void FillCircle(double x, double y, double radius) =>
        Drawing.DrawCircle((float)x, (float)y, (float)radius, fillPaint);

    public void StrokeCircle(double x, double y, double radius) =>
        Drawing.DrawCircle((float)x, (float)y, (float)radius, strokePaint);

    public void BeginGroup(string identifier)
    {
        // Groups only matter for SVG; a PDF picture has none.
    }

    public void EndGroup()
    {
    }

    public void FillText(string text, double x, double y)
    {
        if (text.Length == 0)
        {
            return;
        }

        using var font = TextFont();
        float baselineY = (float)y + BaselineOffset(font.Metrics, font.Size, TextBaseline);
        letters.Draw(Drawing, text, (float)x, baselineY, ToSkiaAlign(TextAlign), font, fillPaint);
    }

    public MeasuredText MeasureText(string text)
    {
        if (Measured.Count > MostMeasuredTexts)
        {
            Measured.Clear();
        }

        var key = (SheetFonts.TextTypeface(Font), (float)Font.Size, text);
        return Measured.GetOrAdd(key, _ => MeasureNow(text));
    }

    private MeasuredText MeasureNow(string text)
    {
        using var font = TextFont();
        using var paint = new SKPaint();
        var (width, height) = SheetFonts.MeasureInk(text, font, paint);
        return new MeasuredText(width, height);
    }

    public void FillMusicFontSymbol(double x, double y, double relativeScale, MusicFontSymbol symbol, bool? centerAtPosition)
    {
        if (symbol == MusicFontSymbol.None)
        {
            return;
        }

        FillMusicText(char.ConvertFromUtf32((int)symbol), x, y, relativeScale, centerAtPosition == true);
    }

    public void FillMusicFontSymbols(double x, double y, double relativeScale, IList<MusicFontSymbol> symbols, bool? centerAtPosition)
    {
        string text = string.Concat(symbols.Where(symbol => symbol != MusicFontSymbol.None)
            .Select(symbol => char.ConvertFromUtf32((int)symbol)));
        if (text.Length > 0)
        {
            FillMusicText(text, x, y, relativeScale, centerAtPosition == true);
        }
    }

    /// <summary>Music symbols sit on the alphabetic baseline, like in alphaTab's own canvas.</summary>
    private void FillMusicText(string text, double x, double y, double relativeScale, bool centered)
    {
        float size = (float)(Settings.Display.Resources.EngravingSettings.MusicFontSize * relativeScale);
        SheetMusicText.Draw(Drawing, text, (float)x, (float)y, centered, size, fillPaint, MissingSymbols);
    }

    public void BeginRotate(double centerX, double centerY, double angle)
    {
        Drawing.Save();
        Drawing.Translate((float)centerX, (float)centerY);
        Drawing.RotateDegrees((float)angle);
    }

    public void EndRotate() => Drawing.Restore();

    public void BeginPath() => path.Reset();

    public void ClosePath() => path.Close();

    public void MoveTo(double x, double y) => path.MoveTo((float)x, (float)y);

    public void LineTo(double x, double y) => path.LineTo((float)x, (float)y);

    public void BezierCurveTo(double cp1X, double cp1Y, double cp2X, double cp2Y, double x, double y) =>
        path.CubicTo((float)cp1X, (float)cp1Y, (float)cp2X, (float)cp2Y, (float)x, (float)y);

    public void QuadraticCurveTo(double cpx, double cpy, double x, double y) =>
        path.QuadTo((float)cpx, (float)cpy, (float)x, (float)y);

    public void Fill()
    {
        using var shape = path.Snapshot();
        Drawing.DrawPath(shape, fillPaint);
    }

    public void Stroke()
    {
        using var shape = path.Snapshot();
        Drawing.DrawPath(shape, strokePaint);
    }

    public void Dispose() => Destroy();

    public void Destroy()
    {
        path.Dispose();
        letters.Dispose();
        fillPaint.Dispose();
        strokePaint.Dispose();
        recorder?.Dispose();
    }

    private SKFont TextFont() => new(SheetFonts.TextTypeface(Font), (float)Font.Size);

    private static SKTextAlign ToSkiaAlign(TextAlign align) => align switch
    {
        TextAlign.Center => SKTextAlign.Center,
        TextAlign.Right => SKTextAlign.Right,
        _ => SKTextAlign.Left,
    };

    /// <summary>
    /// How far below y the text's baseline is, for alphaTab's baseline choice. Like a web browser canvas, top and
    /// bottom are the edges of the font size's "em box", split between ascent and descent as the font's metrics say
    /// (Skia's ascent is negative).
    /// </summary>
    private static float BaselineOffset(SKFontMetrics metrics, float fontSize, TextBaseline baseline)
    {
        float ascent = -metrics.Ascent;
        float total = ascent + metrics.Descent;
        if (total <= 0)
        {
            return 0;
        }

        float emAscent = fontSize * ascent / total;
        float emDescent = fontSize - emAscent;
        return baseline switch
        {
            TextBaseline.Top => emAscent,
            TextBaseline.Middle => (emAscent - emDescent) / 2,
            TextBaseline.Bottom => -emDescent,
            _ => 0,
        };
    }
}

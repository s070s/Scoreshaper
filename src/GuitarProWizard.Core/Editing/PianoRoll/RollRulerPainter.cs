using System.Globalization;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the ruler on top of the roll: bar numbers, beat ticks (FR-A08), tempo and time-signature marks (FR-A32) and repeat signs (FR-S20).
/// Its top-left corner above the key column has the ruler colour too.
/// </summary>
internal static class RollRulerPainter
{
    private const double MinBeatSpacing = 8;
    private const float NumberMiddleY = 7;
    private const float MarkMiddleY = 17;
    private const float TextPadding = 3;
    private const float LabelGap = 6;
    private const float TickHeight = 4;
    private const float RepeatLineWidth = 2;
    private const float RepeatDotRadius = 1.5f;

    public static void Paint(SKCanvas canvas, RollPaintInput input, float scale)
    {
        var view = input.View;
        var colours = input.Colours;
        float height = (float)RollViewport.RulerHeight;
        using var paint = new SKPaint { IsAntialias = false, StrokeWidth = 1f / scale };
        paint.Color = colours.Ruler;
        canvas.DrawRect(0, 0, (float)view.Width, height, paint);

        canvas.Save();
        canvas.ClipRect(new SKRect((float)RollViewport.KeyColumnWidth, 0, (float)view.Width, height));
        using var font = RollDrawing.NewFont(RollDrawing.SmallSize);
        PaintBars(canvas, input, font, paint, scale);
        PaintMarks(canvas, input, font, paint);
        PaintRepeats(canvas, input, paint);
        canvas.Restore();

        paint.Color = colours.GridBar;
        float lineY = RollDrawing.Snap(height - 1, scale);
        canvas.DrawLine(0, lineY, (float)view.Width, lineY, paint);
    }

    /// <summary>A line and the number at every visible bar start (numbers are skipped when they would touch), a tick at each beat while beats are wide enough.</summary>
    private static void PaintBars(SKCanvas canvas, RollPaintInput input, SKFont font, SKPaint paint, float scale)
    {
        var view = input.View;
        var time = input.Model.Time;
        if (time.BarCount == 0)
        {
            return;
        }

        float rulerHeight = (float)RollViewport.RulerHeight;
        float lastLabelEnd = float.MinValue;
        var (fromTick, toTick) = view.VisibleTicks;
        for (int bar = time.BarAt(fromTick); bar <= time.BarAt(toTick) && bar < time.BarCount; bar++)
        {
            if (time.BeatTicks(bar) * view.PixelsPerTick >= MinBeatSpacing)
            {
                paint.Color = input.Colours.GridBeat;
                for (long tick = time.BarStart(bar) + time.BeatTicks(bar); tick < time.BarEnd(bar); tick += time.BeatTicks(bar))
                {
                    float beatX = RollDrawing.Snap(view.XOf(tick), scale);
                    canvas.DrawLine(beatX, rulerHeight - TickHeight, beatX, rulerHeight, paint);
                }
            }

            float x = RollDrawing.Snap(view.XOf(time.BarStart(bar)), scale);
            paint.Color = input.Colours.GridBar;
            canvas.DrawLine(x, 0, x, rulerHeight, paint);

            string number = (bar + 1).ToString(CultureInfo.InvariantCulture);
            float labelEnd = x + TextPadding + font.MeasureText(number);
            if (x + TextPadding >= lastLabelEnd + LabelGap)
            {
                paint.Color = input.Colours.RulerText;
                RollDrawing.DrawText(canvas, number, x + TextPadding, NumberMiddleY, font, paint);
                lastLabelEnd = labelEnd;
            }
        }
    }

    /// <summary>Tempo and time-signature text at its bar, on the lower row; a time signature on the same bar follows the tempo text.</summary>
    private static void PaintMarks(SKCanvas canvas, RollPaintInput input, SKFont font, SKPaint paint)
    {
        paint.Color = input.Colours.Marker;
        var tempoWidthByBar = new Dictionary<int, float>();
        foreach (var (bar, text) in input.Marks.Tempos)
        {
            if (DrawMark(canvas, input, bar, text, 0, font, paint, out float width))
            {
                tempoWidthByBar[bar] = width + TextPadding;
            }
        }

        foreach (var (bar, text) in input.Marks.TimeSignatures)
        {
            DrawMark(canvas, input, bar, text, tempoWidthByBar.GetValueOrDefault(bar), font, paint, out _);
        }
    }

    private static bool DrawMark(SKCanvas canvas, RollPaintInput input, int bar, string text, float offset, SKFont font, SKPaint paint, out float width)
    {
        width = font.MeasureText(text);
        if (bar < 0 || bar >= input.Model.Time.BarCount)
        {
            return false;
        }

        float x = (float)input.View.XOf(input.Model.Time.BarStart(bar)) + TextPadding + offset;
        bool isVisible = x + width > RollViewport.KeyColumnWidth && x < input.View.Width;
        if (isVisible)
        {
            RollDrawing.DrawText(canvas, text, x, MarkMiddleY, font, paint);
        }

        return isVisible;
    }

    /// <summary>A start sign (thick line, two dots after it) at the bar's start, an end sign (two dots, thick line) at the bar's end.</summary>
    private static void PaintRepeats(SKCanvas canvas, RollPaintInput input, SKPaint paint)
    {
        var time = input.Model.Time;
        paint.Color = input.Colours.Marker;
        foreach (var (bar, isStart) in input.Marks.Repeats.Where(repeat => repeat.Bar >= 0 && repeat.Bar < time.BarCount))
        {
            float x = (float)input.View.XOf(isStart ? time.BarStart(bar) : time.BarEnd(bar));
            float direction = isStart ? 1 : -1;
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawRect(isStart ? x : x - RepeatLineWidth, 0, RepeatLineWidth, (float)RollViewport.RulerHeight, paint);
            float dotX = x + (direction * (RepeatLineWidth + 3));
            canvas.DrawCircle(dotX, MarkMiddleY - 3, RepeatDotRadius, paint);
            canvas.DrawCircle(dotX, MarkMiddleY + 3, RepeatDotRadius, paint);
            paint.Style = SKPaintStyle.Stroke;
        }
    }
}

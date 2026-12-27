using System.Globalization;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the ruler on top of the roll: section names in a strip above (FR-A33), bar numbers, beat ticks (FR-A08), tempo and time-signature marks (FR-A32),
/// the tempo line (FR-S15), repeat signs (FR-S20) and endings under it, and the chord names (FR-S14) in a strip at the bottom.
/// Its top-left corner above the key column has the ruler colour too.
/// </summary>
internal static class RollRulerPainter
{
    private const double MinBeatSpacing = 8;
    private const float SectionRowHeight = (float)RollViewport.SectionRowHeight;
    private const float SectionMiddleY = SectionRowHeight / 2;
    private const float NumberMiddleY = SectionRowHeight + 7;
    private const float MarkMiddleY = SectionRowHeight + 17;
    private const float ChordRowTop = (float)RollViewport.ChordRowTop;
    private const float ChordMiddleY = ChordRowTop + ((float)RollViewport.ChordRowHeight / 2);
    private const float TempoLineInset = 5;
    private const byte TempoLineAlpha = 150;
    private const byte WrongBarAlpha = 41;
    private const float SectionLabelGap = 2;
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
        PaintSections(canvas, input, font, paint, scale);
        PaintTempoLine(canvas, input, paint);
        PaintBars(canvas, input, font, paint, scale);
        PaintMarks(canvas, input, font, paint);
        PaintRepeats(canvas, input, paint);
        PaintEndings(canvas, input, font, paint, scale);
        PaintChords(canvas, input, font, paint, scale);
        RollSelectionPainter.PaintTimeHandles(canvas, input, paint);
        canvas.Restore();

        paint.Color = colours.GridBar;
        float lineY = RollDrawing.Snap(height - 1, scale);
        canvas.DrawLine(0, lineY, (float)view.Width, lineY, paint);
    }

    /// <summary>The cell of a bar that is too short or too long, in the warning colour of the score.</summary>
    private static void TintWrongBar(SKCanvas canvas, RollPaintInput input, int bar, SKPaint paint)
    {
        float left = (float)input.View.XOf(input.Model.Time.BarStart(bar));
        float right = (float)input.View.XOf(input.Model.Time.BarEnd(bar));
        paint.Color = input.Colours.OutOfRange.WithAlpha(WrongBarAlpha);
        canvas.DrawRect(new SKRect(left, SectionRowHeight, right, (float)RollViewport.RulerHeight), paint);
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
        float beatTickBottom = ChordRowTop;
        float lastLabelEnd = float.MinValue;
        var (fromTick, toTick) = view.VisibleTicks;
        for (int bar = time.BarAt(fromTick); bar <= time.BarAt(toTick) && bar < time.BarCount; bar++)
        {
            if (input.WrongBars?.Contains(bar) == true)
            {
                TintWrongBar(canvas, input, bar, paint);
            }

            if (time.BeatTicks(bar) * view.PixelsPerTick >= MinBeatSpacing)
            {
                paint.Color = input.Colours.GridBeat;
                foreach (long tick in time.BeatLines(bar))
                {
                    float beatX = RollDrawing.Snap(view.XOf(tick), scale);
                    canvas.DrawLine(beatX, beatTickBottom - TickHeight, beatX, beatTickBottom, paint);
                }
            }

            float x = RollDrawing.Snap(view.XOf(time.BarStart(bar)), scale);
            paint.Color = input.Colours.GridBar;
            canvas.DrawLine(x, SectionRowHeight, x, rulerHeight, paint);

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

    /// <summary>
    /// The name of each section at its bar, in the strip above the bar numbers: a flag line at the bar's start and the name after it, shortened with an
    /// ellipsis before the next section's name so two names never overlap.
    /// </summary>
    private static void PaintSections(SKCanvas canvas, RollPaintInput input, SKFont font, SKPaint paint, float scale)
    {
        var time = input.Model.Time;
        var sections = input.Marks.Sections.Where(section => section.Bar >= 0 && section.Bar < time.BarCount).OrderBy(section => section.Bar).ToList();
        for (int index = 0; index < sections.Count; index++)
        {
            float left = (float)input.View.XOf(time.BarStart(sections[index].Bar));
            float right = index + 1 < sections.Count ? (float)input.View.XOf(time.BarStart(sections[index + 1].Bar)) : (float)input.View.Width;
            if (right < RollViewport.KeyColumnWidth || left > input.View.Width)
            {
                continue;
            }

            float flagX = RollDrawing.Snap(left, scale);
            paint.Color = input.Colours.Marker;
            canvas.DrawLine(flagX, 0, flagX, SectionRowHeight, paint);

            canvas.Save();
            canvas.ClipRect(new SKRect(Math.Max(left, (float)RollViewport.KeyColumnWidth), 0, right - SectionLabelGap, SectionRowHeight));
            paint.Color = input.Colours.RulerText;
            string name = RollDrawing.FittedName(sections[index].Text, font, right - SectionLabelGap - (left + TextPadding), RollDrawing.Ellipsis);
            RollDrawing.DrawText(canvas, name, left + TextPadding, SectionMiddleY, font, paint);
            canvas.Restore();
        }

        paint.Color = input.Colours.GridStep;
        float separatorY = RollDrawing.Snap(SectionRowHeight - 1, scale);
        canvas.DrawLine((float)RollViewport.KeyColumnWidth, separatorY, (float)input.View.Width, separatorY, paint);
    }

    /// <summary>
    /// The song's tempo as a line behind the bar numbers (FR-S15): it steps up and down where the tempo changes, higher for faster. A song with one tempo has
    /// no line, as there is nothing to follow; the tempo text of the first bar tells it.
    /// </summary>
    private static void PaintTempoLine(SKCanvas canvas, RollPaintInput input, SKPaint paint)
    {
        var steps = input.Marks.TempoLine;
        double slowest = steps.Count == 0 ? 0 : steps.Min(step => step.BeatsPerMinute);
        double fastest = steps.Count == 0 ? 0 : steps.Max(step => step.BeatsPerMinute);
        if (steps.Count < 2 || fastest <= slowest)
        {
            return;
        }

        float top = SectionRowHeight + TempoLineInset;
        float bottom = ChordRowTop - TempoLineInset;
        float YOf(double tempo) => bottom - (float)((tempo - slowest) / (fastest - slowest) * (bottom - top));

        paint.Color = input.Colours.Marker.WithAlpha(TempoLineAlpha);
        float x = (float)input.View.XOf(0);
        float y = YOf(steps[0].BeatsPerMinute);
        foreach (var (tick, tempo) in steps.Skip(1))
        {
            float nextX = (float)input.View.XOf(tick);
            float nextY = YOf(tempo);
            canvas.DrawLine(x, y, nextX, y, paint);
            canvas.DrawLine(nextX, y, nextX, nextY, paint);
            (x, y) = (nextX, nextY);
        }

        canvas.DrawLine(x, y, (float)input.View.Width, y, paint);
    }

    /// <summary>The song's chord names in the strip at the bottom (FR-S14): a line at the beat and the name after it, shortened with an ellipsis before the next name.</summary>
    private static void PaintChords(SKCanvas canvas, RollPaintInput input, SKFont font, SKPaint paint, float scale)
    {
        var chords = input.Marks.Chords;
        paint.Color = input.Colours.GridStep;
        float separatorY = RollDrawing.Snap(ChordRowTop, scale);
        canvas.DrawLine((float)RollViewport.KeyColumnWidth, separatorY, (float)input.View.Width, separatorY, paint);
        for (int index = 0; index < chords.Count; index++)
        {
            float left = (float)input.View.XOf(chords[index].Tick);
            float right = index + 1 < chords.Count ? (float)input.View.XOf(chords[index + 1].Tick) : (float)input.View.Width;
            if (right < RollViewport.KeyColumnWidth || left > input.View.Width)
            {
                continue;
            }

            float flagX = RollDrawing.Snap(left, scale);
            paint.Color = input.Colours.Marker;
            canvas.DrawLine(flagX, ChordRowTop, flagX, (float)RollViewport.RulerHeight, paint);

            canvas.Save();
            canvas.ClipRect(new SKRect(Math.Max(left, (float)RollViewport.KeyColumnWidth), ChordRowTop, right - SectionLabelGap, (float)RollViewport.RulerHeight));
            paint.Color = input.Colours.RulerText;
            string name = RollDrawing.FittedName(chords[index].Text, font, right - SectionLabelGap - (left + TextPadding), RollDrawing.Ellipsis);
            RollDrawing.DrawText(canvas, name, left + TextPadding, ChordMiddleY, font, paint);
            canvas.Restore();
        }
    }

    /// <summary>Tempo and time-signature texts on the lower row, where <see cref="RollRulerMarks.PlaceTexts"/> puts them.</summary>
    private static void PaintMarks(SKCanvas canvas, RollPaintInput input, SKFont font, SKPaint paint)
    {
        paint.Color = input.Colours.Marker;
        foreach (var (text, x) in input.Marks.PlaceTexts(input.View, input.Model.Time, words => font.MeasureText(words)))
        {
            bool isVisible = x + font.MeasureText(text) > RollViewport.KeyColumnWidth && x < input.View.Width;
            if (isVisible)
            {
                RollDrawing.DrawText(canvas, text, (float)x, MarkMiddleY, font, paint);
            }
        }
    }

    /// <summary>An ending as a thin line over its bars on the row of the bar numbers, with its numbers behind the first bar number.</summary>
    private static void PaintEndings(SKCanvas canvas, RollPaintInput input, SKFont font, SKPaint paint, float scale)
    {
        float lineY = RollDrawing.Snap(SectionRowHeight + 1, scale);
        foreach (var (left, right, textX, text) in input.Marks.PlaceEndings(input.View, input.Model.Time, words => font.MeasureText(words)))
        {
            if (right < RollViewport.KeyColumnWidth || left > input.View.Width)
            {
                continue;
            }

            float startX = RollDrawing.Snap((float)left, scale);
            paint.Color = input.Colours.Marker;
            canvas.DrawLine(startX, lineY, (float)right, lineY, paint);
            canvas.DrawLine(startX, lineY, startX, lineY + TickHeight, paint);
            if (text.Length > 0)
            {
                RollDrawing.DrawText(canvas, text, (float)textX, NumberMiddleY, font, paint);
            }
        }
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
            canvas.DrawRect(isStart ? x : x - RepeatLineWidth, SectionRowHeight, RepeatLineWidth, (float)RollViewport.BarRowHeight, paint);
            float dotX = x + (direction * (RepeatLineWidth + 3));
            canvas.DrawCircle(dotX, MarkMiddleY - 3, RepeatDotRadius, paint);
            canvas.DrawCircle(dotX, MarkMiddleY + 3, RepeatDotRadius, paint);
        }
    }
}

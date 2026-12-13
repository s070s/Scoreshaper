using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the piano roll: sheet, black-key rows, grid, notes, key column and ruler, in this order. Every change repaints the visible
/// region (no cache of the grid, PIANO-ROLL-SPEC 5). Sizes are in device-independent pixels; the canvas is scaled once by <see cref="RollViewport.Scale"/>.
/// </summary>
public static class RollPainter
{
    private const double MinBeatSpacing = 8;
    private const double MinStepSpacing = 6;

    /// <summary>A bitmap of the roll's size in device pixels with the roll painted on it.</summary>
    public static SKBitmap Render(RollPaintInput input)
    {
        double scale = input.View.Scale;
        int width = Math.Max(1, (int)Math.Ceiling(input.View.Width * scale));
        int height = Math.Max(1, (int)Math.Ceiling(input.View.Height * scale));
        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        Paint(canvas, input);
        return bitmap;
    }

    public static void Paint(SKCanvas canvas, RollPaintInput input)
    {
        float scale = (float)input.View.Scale;
        canvas.Save();
        canvas.Scale(scale);
        PaintSheet(canvas, input);

        canvas.Save();
        canvas.ClipRect(GridArea(input.View));
        PaintBlackKeyRows(canvas, input);
        PaintUnplayableRows(canvas, input);
        PaintScaleRows(canvas, input);
        PaintDrumRowLines(canvas, input, scale);
        PaintGridLines(canvas, input, scale);
        RollOriginalPainter.Paint(canvas, input, scale);
        RollNotePainter.Paint(canvas, input, scale);
        RollPedalPainter.Paint(canvas, input, scale);
        RollSelectionPainter.PaintBox(canvas, input, scale);
        RollSelectionPainter.PaintVibratoHandles(canvas, input, scale);
        canvas.Restore();

        RollKeyColumnPainter.Paint(canvas, input, scale);
        RollLanePainter.Paint(canvas, input, scale);
        RollRulerPainter.Paint(canvas, input, scale);
        canvas.Restore();
    }

    private static SKRect GridArea(RollViewport view) =>
        new((float)RollViewport.KeyColumnWidth, (float)RollViewport.RulerHeight, (float)view.Width, (float)(RollViewport.RulerHeight + view.GridHeight));

    private static void PaintSheet(SKCanvas canvas, RollPaintInput input)
    {
        using var paint = new SKPaint { Color = input.Colours.Sheet, IsAntialias = false };
        canvas.DrawRect(0, 0, (float)input.View.Width, (float)input.View.Height, paint);
    }

    /// <summary>The rows of the black piano keys get a tint (FR-A10); a drum staff has none.</summary>
    private static void PaintBlackKeyRows(SKCanvas canvas, RollPaintInput input)
    {
        if (input.IsDrumStaff || input.View.DrumRows is not null)
        {
            return;
        }

        var view = input.View;
        using var paint = new SKPaint { Color = input.Colours.BlackKeyRow, IsAntialias = false };
        var (low, high) = view.VisiblePitches;
        for (int value = low; value <= high; value++)
        {
            if (PianoKeyboard.IsBlackPitch(view.PitchOfValue(value)))
            {
                float top = (float)view.YOfValue(value);
                canvas.DrawRect((float)RollViewport.KeyColumnWidth, top, (float)view.GridWidth, (float)view.RowHeight, paint);
            }
        }
    }

    /// <summary>On a guitar or bass staff the rows no string can play (below the lowest string, above the top fret) are shaded (FR-Q06).</summary>
    private static void PaintUnplayableRows(SKCanvas canvas, RollPaintInput input)
    {
        if (input.Strings is not { } strings || input.IsDrumStaff || input.View.DrumRows is not null)
        {
            return;
        }

        var view = input.View;
        using var paint = new SKPaint { Color = RollKeyColumnPainter.UnplayableColour(input.Colours), IsAntialias = false };
        var (low, high) = view.VisiblePitches;
        for (int value = low; value <= high; value++)
        {
            if (!strings.IsPlayable(view.PitchOfValue(value)))
            {
                canvas.DrawRect((float)RollViewport.KeyColumnWidth, (float)view.YOfValue(value), (float)view.GridWidth, (float)view.RowHeight, paint);
            }
        }
    }

    /// <summary>The rows of the scale's notes get a light tint, bar by bar so a key change shows from its bar on (FR-I01, GL41); a drum staff has none (GC19).</summary>
    private static void PaintScaleRows(SKCanvas canvas, RollPaintInput input)
    {
        if (input.IsDrumStaff || input.View.DrumRows is not null || input.ScaleView is not { Mode: not RollScaleMode.Off } scaleView || input.Model.Time.BarCount == 0)
        {
            return;
        }

        var view = input.View;
        var time = input.Model.Time;
        using var paint = new SKPaint { Color = scaleView.Tint, IsAntialias = false };
        var (low, high) = view.VisiblePitches;
        var (fromTick, toTick) = view.VisibleTicks;
        for (int bar = time.BarAt(fromTick); bar <= time.BarAt(toTick) && bar < time.BarCount; bar++)
        {
            var scale = scaleView.ScaleAt(bar);
            if (scale is null)
            {
                continue;
            }

            float left = (float)Math.Max(view.XOf(time.BarStart(bar)), RollViewport.KeyColumnWidth);
            float right = (float)view.XOf(time.BarEnd(bar));
            for (int value = low; value <= high; value++)
            {
                if (scale.Contains(view.PitchOfValue(value)))
                {
                    canvas.DrawRect(left, (float)view.YOfValue(value), right - left, (float)view.RowHeight, paint);
                }
            }
        }
    }

    /// <summary>A line under every drum row, so the hits of a row read along it (FR-R01).</summary>
    private static void PaintDrumRowLines(SKCanvas canvas, RollPaintInput input, float scale)
    {
        var view = input.View;
        if (view.DrumRows is null)
        {
            return;
        }

        using var lines = new SKPathBuilder();
        var (low, high) = view.VisiblePitches;
        for (int slot = low; slot <= high; slot++)
        {
            float y = RollDrawing.Snap(view.YOfValue(slot) + view.RowHeight, scale);
            lines.MoveTo((float)RollViewport.KeyColumnWidth, y);
            lines.LineTo((float)view.Width, y);
        }

        DrawLines(canvas, lines, input.Colours.GridBeat, scale);
    }

    /// <summary>Vertical lines for the visible ticks only (BR-GF7): grid steps lightest, beats lighter, bar lines strongest (FR-A09).</summary>
    private static void PaintGridLines(SKCanvas canvas, RollPaintInput input, float scale)
    {
        var view = input.View;
        var time = input.Model.Time;
        if (time.BarCount == 0)
        {
            return;
        }

        using var barLines = new SKPathBuilder();
        using var beatLines = new SKPathBuilder();
        using var stepLines = new SKPathBuilder();
        var (fromTick, toTick) = view.VisibleTicks;
        bool showSteps = input.GridStepTicks > 0 && input.GridStepTicks * view.PixelsPerTick >= MinStepSpacing;
        for (int bar = time.BarAt(fromTick); bar <= time.BarAt(toTick) && bar < time.BarCount; bar++)
        {
            bool showBeats = time.BeatTicks(bar) * view.PixelsPerTick >= MinBeatSpacing;
            if (showSteps)
            {
                AddLines(stepLines, view, time.GridSteps(bar, input.GridStepTicks).Skip(1), scale);
            }

            if (showBeats)
            {
                AddLines(beatLines, view, BeatTicksOf(time, bar), scale);
            }

            AddLines(barLines, view, [time.BarStart(bar)], scale);
        }

        DrawLines(canvas, stepLines, input.Colours.GridStep, scale);
        DrawLines(canvas, beatLines, input.Colours.GridBeat, scale);
        DrawLines(canvas, barLines, input.Colours.GridBar, scale);
    }

    /// <summary>The beat ticks of a bar after its first (the bar line is drawn on its own), from the time map's own beat length (FR-H15).</summary>
    private static IEnumerable<long> BeatTicksOf(RollTimeMap time, int bar)
    {
        for (long tick = time.BarStart(bar) + time.BeatTicks(bar); tick < time.BarEnd(bar); tick += time.BeatTicks(bar))
        {
            yield return tick;
        }
    }

    private static void AddLines(SKPathBuilder path, RollViewport view, IEnumerable<long> ticks, float scale)
    {
        float top = (float)RollViewport.RulerHeight;
        float bottom = (float)(RollViewport.RulerHeight + view.GridHeight);
        foreach (long tick in ticks)
        {
            float x = RollDrawing.Snap(view.XOf(tick), scale);
            path.MoveTo(x, top);
            path.LineTo(x, bottom);
        }
    }

    private static void DrawLines(SKCanvas canvas, SKPathBuilder lines, SKColor colour, float scale)
    {
        using var paint = new SKPaint { Color = colour, Style = SKPaintStyle.Stroke, StrokeWidth = 1f / scale, IsAntialias = false };
        using var path = lines.Detach();
        canvas.DrawPath(path, paint);
    }
}

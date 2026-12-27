using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the pitch curve of a note over its bar (FR-F01, FR-Q11, FR-G14, FR-G15): a line from the middle of the note's row, up for a bend and down for a dip,
/// so a bend, a release, a pre-bend, a vibrato wave and a whammy dip each look as they sound. The curve is drawn true to the rows (a semitone is one row).
/// Its points (FR-F14) are small dots, each with a label of the pitch it reaches and how far it bends (FR-F09); the one being dragged is drawn in the
/// selection colour and the curve of the drag replaces the note's own while it lasts (FR-F03).
/// </summary>
internal static class RollCurvePainter
{
    private const float PointRadius = 3;
    private const float DraggedPointRadius = 4;
    private const float LineWidth = 1.5f;
    private const float OutlineWidth = 3.5f;
    private const float LabelPadding = 1;
    private const float LabelGap = 3;
    private const float LabelSpacing = 4;

    public static void Paint(SKCanvas canvas, RollPaintInput input, RollNote note)
    {
        var view = input.View;
        if (note.Curve is not { } curve || note.IsFaint || view.DrumRows is not null)
        {
            return;
        }

        var preview = view.CurvePreview is { } drag && drag.Item == note.Item ? drag : null;
        var points = preview?.Points ?? curve.Points;
        var places = points.Select(point => RollCurves.PlaceOf(view, note, point)).ToList();
        using var line = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = LineWidth, IsAntialias = true, Color = input.Colours.Marker };
        // A wider black or white line under the coloured one, so the pair is seen on the note and on the sheet.
        using var under = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = OutlineWidth, IsAntialias = true, Color = RollNotePainter.OutlineOn(input, note) };
        PaintLine(canvas, places, under);
        PaintLine(canvas, places, line);
        if (!curve.HasPoints || !view.ShowCurvePoints)
        {
            return;
        }

        PaintPoints(canvas, input, note, points, places, preview?.DraggedIndex);
    }

    private static void PaintLine(SKCanvas canvas, List<(double X, double Y)> places, SKPaint line)
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo((float)places[0].X, (float)places[0].Y);
        foreach (var (x, y) in places.Skip(1))
        {
            builder.LineTo((float)x, (float)y);
        }

        using var path = builder.Detach();
        canvas.DrawPath(path, line);
    }

    private static void PaintPoints(SKCanvas canvas, RollPaintInput input, RollNote note, IReadOnlyList<PitchWheelPoint> points, List<(double X, double Y)> places, int? draggedIndex)
    {
        using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
        using var outline = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true, Color = input.Colours.NoteBorder };
        using var text = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = input.Colours.RulerText };
        using var font = RollDrawing.NewFont(RollDrawing.SmallSize);
        float labelRight = float.NegativeInfinity;
        for (int index = 0; index < places.Count; index++)
        {
            bool isDragged = index == draggedIndex;
            fill.Color = isDragged ? input.Colours.Selected : input.Colours.Marker;
            float radius = isDragged ? DraggedPointRadius : PointRadius;
            canvas.DrawCircle((float)places[index].X, (float)places[index].Y, radius, fill);
            canvas.DrawCircle((float)places[index].X, (float)places[index].Y, radius, outline);

            // A label is left out when it would run into the one before it, so close points stay readable.
            string label = RollCurves.PointLabel(note, points[index]);
            float left = (float)places[index].X - (font.MeasureText(label) / 2);
            if (left < labelRight + LabelSpacing)
            {
                continue;
            }

            float middleY = (float)places[index].Y - radius - LabelGap - (RollDrawing.SmallSize / 2);
            fill.Color = input.Colours.Sheet;
            float halfHeight = (RollDrawing.SmallSize / 2) + LabelPadding;
            canvas.DrawRect(new SKRect(left - LabelPadding, middleY - halfHeight, left + font.MeasureText(label) + LabelPadding, middleY + halfHeight), fill);
            RollDrawing.DrawText(canvas, label, left, middleY, font, text);
            labelRight = left + font.MeasureText(label);
        }
    }
}

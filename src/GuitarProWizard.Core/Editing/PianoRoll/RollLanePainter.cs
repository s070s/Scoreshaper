using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the lane panel under the grid when <see cref="RollViewport.LaneHeight"/> is above 0: the separator with its grip (BR-GF32),
/// the lane's name in the key column's area, a faint band per written dynamics mark (BR-GB41) and a stem with a small head per note,
/// in the note's colour (darker when louder, BR-GF31) or the selection colour.
/// </summary>
internal static class RollLanePainter
{
    private const float LabelGap = 2;
    private const float GripWidth = 32;
    private const float GripHeight = 3;
    private const float NameLeft = 4;
    private const float StemWidth = 2;
    private const float HeadRadius = 3;
    private const float BandOpacity = 0.18f;
    private const int BandHalfRange = 8;

    public static void Paint(SKCanvas canvas, RollPaintInput input, float scale)
    {
        var view = input.View;
        if (view.LaneHeight <= 0)
        {
            return;
        }

        float top = (float)view.LaneTop;
        var gridArea = new SKRect((float)RollViewport.KeyColumnWidth, top, (float)view.Width, (float)view.Height);

        using var paint = new SKPaint { IsAntialias = false, Style = SKPaintStyle.Fill };
        paint.Color = input.Colours.Sheet;
        canvas.DrawRect(0, top, (float)view.Width, (float)view.LaneHeight, paint);

        canvas.Save();
        canvas.ClipRect(gridArea);
        if (input.LaneKind == RollLaneKind.Dynamics)
        {
            PaintDynamicsBeats(canvas, input, paint);
        }
        else
        {
            PaintDynamicsBands(canvas, input, paint);
            PaintStems(canvas, input, paint);
        }

        canvas.Restore();

        PaintNameArea(canvas, input, paint);
        PaintSeparator(canvas, input, paint, scale);
    }

    private static void PaintDynamicsBands(SKCanvas canvas, RollPaintInput input, SKPaint paint)
    {
        var marks = input.Dynamics;
        if (marks is null || marks.Count == 0)
        {
            return;
        }

        var view = input.View;
        paint.Color = RollDrawing.WithOpacity(input.Colours.Marker, BandOpacity);
        for (int index = 0; index < marks.Count; index++)
        {
            float left = (float)view.XOf(marks[index].Tick);
            float right = index + 1 < marks.Count ? (float)view.XOf(marks[index + 1].Tick) : (float)view.Width;
            float top = (float)RollLane.YOf(view, marks[index].Velocity + BandHalfRange);
            float bottom = (float)RollLane.YOf(view, marks[index].Velocity - BandHalfRange);
            canvas.DrawRect(left, top, right - left, bottom - top, paint);
        }
    }

    private static void PaintStems(SKCanvas canvas, RollPaintInput input, SKPaint paint)
    {
        var view = input.View;
        // Two equal hits of a beat share their item and get the same value, so the last entry wins.
        var previewed = new Dictionary<SelectedItem, int>();
        foreach (var (item, shownVelocity) in input.LanePreview ?? [])
        {
            previewed[item] = shownVelocity;
        }

        float bottom = (float)RollLane.ContentBottom(view);
        foreach (var stem in RollLane.Stems(input.Model, view))
        {
            var note = stem.Note;
            int velocity = previewed.TryGetValue(note.Item, out int shown) ? shown : note.Velocity;
            paint.Color = input.Selected.Contains(note.Item) ? input.Colours.Selected : RollNotePainter.FillColour(input, note, velocity);
            float y = (float)RollLane.YOf(view, velocity);
            float left = (float)stem.X - (StemWidth / 2);
            canvas.DrawRect(left, y, StemWidth, bottom - y, paint);
            canvas.DrawCircle((float)stem.X, y, HeadRadius, paint);
        }
    }

    /// <summary>
    /// The dynamics lane (FR-K06): a stem with a small head for the written dynamics of every beat, at the height of the velocity they stand for; where
    /// the dynamics change, the mark's letters (ppp to fff) stand beside the head, when the lane has room for them.
    /// </summary>
    private static void PaintDynamicsBeats(SKCanvas canvas, RollPaintInput input, SKPaint paint)
    {
        var beats = input.DynamicsBeats;
        if (beats is null || beats.Count == 0)
        {
            return;
        }

        var view = input.View;
        float bottom = (float)RollLane.ContentBottom(view);
        using var font = RollDrawing.NewFont(RollDrawing.SmallSize);
        foreach (var beat in beats.Where(beat => view.XOf(beat.Tick) >= RollViewport.KeyColumnWidth - HeadRadius && view.XOf(beat.Tick) <= view.Width + HeadRadius))
        {
            float x = (float)view.XOf(beat.Tick);
            float y = (float)RollLane.YOf(view, beat.Velocity);
            paint.Color = input.Colours.Marker;
            canvas.DrawRect(x - (StemWidth / 2), y, StemWidth, bottom - y, paint);
            canvas.DrawCircle(x, y, HeadRadius, paint);
            if (beat.IsChange || beat == beats[0])
            {
                paint.Color = input.Colours.RulerText;
                RollDrawing.DrawText(canvas, beat.Text, x + HeadRadius + LabelGap, Math.Max(y, (float)RollLane.ContentTop(view) + (font.Size / 2)), font, paint);
            }
        }
    }

    /// <summary>The lane's name where the key column is (FR-K01); the column's own colour so it reads like the keys beside it.</summary>
    private static void PaintNameArea(SKCanvas canvas, RollPaintInput input, SKPaint paint)
    {
        var view = input.View;
        paint.Color = input.Colours.KeyWhite;
        canvas.DrawRect(0, (float)view.LaneTop, (float)RollViewport.KeyColumnWidth, (float)view.LaneHeight, paint);
        paint.Color = input.Colours.KeyText;
        using var font = RollDrawing.NewFont(RollDrawing.LabelSize);
        float middleY = (float)(RollLane.ContentTop(view) + (RollLane.ContentBottom(view) - RollLane.ContentTop(view)) / 2);
        RollDrawing.DrawText(canvas, RollDynamicsLane.NameOf(input.LaneKind), NameLeft, middleY, font, paint);
    }

    /// <summary>A thin line along the top of the lane with a small grip in the middle to drag (BR-GF32).</summary>
    private static void PaintSeparator(SKCanvas canvas, RollPaintInput input, SKPaint paint, float scale)
    {
        var view = input.View;
        paint.Color = input.Colours.GridBar;
        float y = RollDrawing.Snap(view.LaneTop, scale);
        canvas.DrawRect(0, y - (0.5f / scale), (float)view.Width, 1f / scale, paint);
        float gripLeft = (float)(RollViewport.KeyColumnWidth + ((view.GridWidth - GripWidth) / 2));
        canvas.DrawRect(gripLeft, (float)view.LaneTop + 1, GripWidth, GripHeight, paint);
    }
}

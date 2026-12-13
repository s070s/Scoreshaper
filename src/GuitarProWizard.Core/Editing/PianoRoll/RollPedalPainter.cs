using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the sustain pedal of a keyboard track (FR-S01, BR-GC22): one bar along the bottom of the grid for every stretch with the pedal down, under the notes,
/// with a short upright line where the pedal goes down and where it comes up. A pedal that is never lifted runs to the end of the song.
/// </summary>
internal static class RollPedalPainter
{
    private const float BarHeight = 5;
    private const float BottomGap = 2;
    private const float CapHeight = 9;
    private const float CornerRadius = 2;

    public static void Paint(SKCanvas canvas, RollPaintInput input, float scale)
    {
        if (input.Pedals is not { Count: > 0 } spans)
        {
            return;
        }

        var view = input.View;
        var (fromTick, toTick) = view.VisibleTicks;
        long songEnd = input.Model.Time.SongEnd;
        float bottom = (float)(RollViewport.RulerHeight + view.GridHeight) - BottomGap;
        using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = input.Colours.Pedal };
        using var cap = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1f / scale, IsAntialias = true, Color = input.Colours.Pedal };
        foreach (var span in spans.Where(span => span.Start < toTick && span.EndOrSongEnd(songEnd) > fromTick))
        {
            float left = (float)view.XOf(span.Start);
            float right = (float)view.XOf(span.EndOrSongEnd(songEnd));
            canvas.DrawRoundRect(new SKRect(left, bottom - BarHeight, Math.Max(right, left + 1), bottom), CornerRadius, CornerRadius, fill);
            canvas.DrawLine(left, bottom - CapHeight, left, bottom, cap);
            if (span.End is not null)
            {
                canvas.DrawLine(right, bottom - CapHeight, right, bottom, cap);
            }
        }
    }
}

using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the notes of the other visible tracks (FR-A29): plain bars (a diamond for a drum hit) at 30 % of their track's colour (BR-GF33), without labels
/// or marks. The notes of the edited track are painted over them.
/// </summary>
internal static class RollOtherTracksPainter
{
    private const float CornerRadius = 2;
    private const float FaintOpacity = 0.3f;
    private const float BorderOpacity = 0.5f;
    private const float MinHitRadius = 2;

    public static void Paint(SKCanvas canvas, RollPaintInput input, float scale)
    {
        if (input.OtherTracks is not { } others)
        {
            return;
        }

        var view = input.View;
        var (fromTick, toTick) = view.VisibleTicks;
        var (lowPitch, highPitch) = view.VisiblePitchRange;
        using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
        using var line = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1f / scale, IsAntialias = true };
        if (view.DrumRows is not null)
        {
            // A hit is drawn around its start, so hits just outside the window can reach into it.
            long reachTicks = (long)Math.Ceiling(RollHitTest.DrumHitWidth(view) / view.PixelsPerTick);
            foreach (var hit in others.NotesIn(fromTick - reachTicks, toTick + reachTicks, int.MinValue, int.MaxValue))
            {
                PaintHit(canvas, input, hit, fill, line);
            }

            return;
        }

        foreach (var note in others.NotesIn(fromTick, toTick, lowPitch, highPitch).Where(note => view.ValueOf(note.Pitch) >= 0))
        {
            PaintNote(canvas, input, note, fill, line);
        }
    }

    private static void PaintNote(SKCanvas canvas, RollPaintInput input, RollNote note, SKPaint fill, SKPaint line)
    {
        var view = input.View;
        bool hasGap = view.RowHeight >= 8;
        float left = (float)view.XOf(note.Start);
        float width = (float)Math.Max(RollHitTest.MinNoteWidth, note.SoundTicks * view.PixelsPerTick);
        float top = (float)view.YOf(note.Pitch) + (hasGap ? 0.5f : 0);
        var box = new SKRect(left, top, left + width, top + (float)view.RowHeight - (hasGap ? 1 : 0));
        var colour = RollTrackColours.Of(note.Position.Track, input.ChosenColours, input.Colours);

        fill.Color = RollDrawing.WithOpacity(colour, FaintOpacity);
        canvas.DrawRoundRect(box, CornerRadius, CornerRadius, fill);
        line.Color = RollDrawing.WithOpacity(colour, BorderOpacity);
        canvas.DrawRoundRect(box, CornerRadius, CornerRadius, line);
    }

    private static void PaintHit(SKCanvas canvas, RollPaintInput input, RollNote note, SKPaint fill, SKPaint line)
    {
        var view = input.View;
        if (view.DrumRows!.SlotOf(note.Pitch) is null)
        {
            return;
        }

        float radius = Math.Max(MinHitRadius, (float)Math.Min(RollHitTest.DrumHitWidth(view), view.RowHeight) / 2);
        float centerX = (float)view.XOf(note.Start);
        float centerY = (float)(view.YOf(note.Pitch) + (view.RowHeight / 2));
        var colour = RollTrackColours.Of(note.Position.Track, input.ChosenColours, input.Colours);

        using var diamond = RollNotePainter.DiamondPath(centerX, centerY, radius);
        fill.Color = RollDrawing.WithOpacity(colour, FaintOpacity);
        canvas.DrawPath(diamond, fill);
        line.Color = RollDrawing.WithOpacity(colour, BorderOpacity);
        canvas.DrawPath(diamond, line);
    }
}

using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the notes as they were before the tool whose settings are open changed them (FR-L07): plain faint bars (a faint diamond for a drum hit) in the
/// note colour, without labels or marks, behind the notes. Only the notes that the change moved, resized, re-pitched or removed are drawn; a note that is
/// still the same stays under its own solid bar and needs no second one.
/// </summary>
internal static class RollOriginalPainter
{
    private const float CornerRadius = 2;
    private const float FaintOpacity = 0.25f;
    private const float BorderOpacity = 0.55f;
    private const float MinHitRadius = 2;

    public static void Paint(SKCanvas canvas, RollPaintInput input, float scale)
    {
        if (input.Original is not { } original || !RollOriginalNotes.IsOnStaffOf(original, input.Model))
        {
            return;
        }

        var view = input.View;
        var (fromTick, toTick) = view.VisibleTicks;
        var (lowPitch, highPitch) = view.VisiblePitchRange;
        using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
        using var line = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1f / scale, IsAntialias = true };
        bool isDrumRoll = view.DrumRows is not null;
        // A drum hit is drawn around its start, so hits just outside the window can reach into it.
        long reachTicks = isDrumRoll ? (long)Math.Ceiling(RollHitTest.DrumHitWidth(view) / view.PixelsPerTick) : 0;
        var changed = RollOriginalNotes.Changed(original, input.Model, fromTick - reachTicks, toTick + reachTicks, isDrumRoll ? int.MinValue : lowPitch, isDrumRoll ? int.MaxValue : highPitch);
        foreach (var note in changed)
        {
            if (isDrumRoll)
            {
                PaintHit(canvas, input, note, fill, line);
            }
            else if (view.ValueOf(note.Pitch) >= 0)
            {
                PaintNote(canvas, input, note, fill, line);
            }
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

        fill.Color = RollDrawing.WithOpacity(input.Colours.Note, FaintOpacity);
        canvas.DrawRoundRect(box, CornerRadius, CornerRadius, fill);
        line.Color = RollDrawing.WithOpacity(input.Colours.Note, BorderOpacity);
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

        using var diamond = RollNotePainter.DiamondPath(centerX, centerY, radius);
        fill.Color = RollDrawing.WithOpacity(input.Colours.Note, FaintOpacity);
        canvas.DrawPath(diamond, fill);
        line.Color = RollDrawing.WithOpacity(input.Colours.Note, BorderOpacity);
        canvas.DrawPath(diamond, line);
    }
}

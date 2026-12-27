using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the selection extras (FR-D08, D10, D11): the box round the selected notes with its eight handles and the repeat button beside it, and the arrows
/// and the x of the time selection on the ruler. The places come from <see cref="RollSelectionExtras"/>, so what is drawn is what the mouse hits.
/// </summary>
internal static class RollSelectionPainter
{
    private const float ArrowInset = 2;
    private const float ClearInset = 4;
    private const float RepeatBarWidth = 3;
    private const float RepeatDotRadius = 1.5f;
    private const float RepeatCornerRadius = 3;
    private const float VibratoHandleWidth = 2;

    /// <summary>The amber of the vibrato line by the sheet behind it: a dark one on a light sheet, a light one on a dark sheet.</summary>
    public static SKColor VibratoHandleColour(SKColor sheet) =>
        VoiceColours.IsDarkSheet(sheet) ? new SKColor(0xFF, 0xB5, 0x47) : new SKColor(0x9A, 0x51, 0x00);

    /// <summary>The box outline and its handles (from two notes on; one note has its own edges), and the repeat button; nothing with no note selected or on a drum staff.</summary>
    public static void PaintBox(SKCanvas canvas, RollPaintInput input, float scale)
    {
        var chrome = RollSelectionExtras.ChromeOf(input.Model, input.View, input.Selected, input.IsDrumStaff);
        if (chrome is null)
        {
            return;
        }

        var area = RollSelectionExtras.AreaOf(input.View, chrome.Box);
        using var paint = new SKPaint { Color = input.Colours.Selected, IsAntialias = false, StrokeWidth = 1f / scale, Style = SKPaintStyle.Stroke };
        if (chrome.HasHandles)
        {
            canvas.DrawRect(ToRect(area), paint);
            PaintHandles(canvas, area, chrome.Box, input, paint);
        }

        var selected = RollSelectionExtras.NotesOf(input.Model, input.Selected);
        if (RollSelectionExtras.RepeatButtonFor(input.Model, input.View, selected, input.Tool) is { } button)
        {
            PaintRepeatButton(canvas, button, input, paint);
        }
    }

    /// <summary>The amber line above each selected note that a drag pulls up to add vibrato (FR-G01); none on a drum staff.</summary>
    public static void PaintVibratoHandles(SKCanvas canvas, RollPaintInput input, float scale)
    {
        if (input.IsDrumStaff || input.View.DrumRows is not null)
        {
            return;
        }

        using var paint = new SKPaint { Color = VibratoHandleColour(input.Colours.Sheet), IsAntialias = false, StrokeWidth = VibratoHandleWidth / scale, Style = SKPaintStyle.Stroke };
        foreach (var note in RollVibratoHandle.NotesWithALine(input.Model, input.View, input.Selected))
        {
            float left = (float)RollHitTest.DrawnLeft(input.View, note);
            float right = left + (float)RollHitTest.DrawnWidth(input.View, note);
            float y = (float)RollVibratoHandle.LineY(input.View, note);
            canvas.DrawLine(left, y, right, y, paint);
        }
    }

    /// <summary>The arrow at each end of the time selection and the x that clears it, in the ruler's lower row.</summary>
    public static void PaintTimeHandles(SKCanvas canvas, RollPaintInput input, SKPaint paint)
    {
        if (input.TimeSelection is not { IsEmpty: false } selection)
        {
            return;
        }

        paint.Color = input.Colours.Selected;
        paint.Style = SKPaintStyle.Fill;
        PaintArrow(canvas, RollSelectionExtras.TimeHandleArea(input.View, selection, RollTimeHandle.Start), pointsRight: false, paint);
        PaintArrow(canvas, RollSelectionExtras.TimeHandleArea(input.View, selection, RollTimeHandle.End), pointsRight: true, paint);

        paint.Style = SKPaintStyle.Stroke;
        var clear = RollSelectionExtras.TimeHandleArea(input.View, selection, RollTimeHandle.Clear);
        canvas.DrawRect(ToRect(clear), paint);
        paint.Color = input.Colours.RulerText;
        var cross = new SKRect((float)clear.Left + ClearInset, (float)clear.Top + ClearInset, (float)clear.Right - ClearInset, (float)clear.Bottom - ClearInset);
        canvas.DrawLine(cross.Left, cross.Top, cross.Right, cross.Bottom, paint);
        canvas.DrawLine(cross.Left, cross.Bottom, cross.Right, cross.Top, paint);
    }

    private static void PaintHandles(SKCanvas canvas, RollScreenRect area, RollNoteBox box, RollPaintInput input, SKPaint paint)
    {
        foreach (var handle in RollSelectionExtras.HandlesOf(box))
        {
            var (x, y) = RollSelectionExtras.HandleCentre(area, handle);
            var square = new SKRect((float)(x - (RollSelectionExtras.HandleSize / 2)), (float)(y - (RollSelectionExtras.HandleSize / 2)),
                (float)(x + (RollSelectionExtras.HandleSize / 2)), (float)(y + (RollSelectionExtras.HandleSize / 2)));
            paint.Style = SKPaintStyle.Fill;
            paint.Color = input.Colours.Sheet;
            canvas.DrawRect(square, paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = input.Colours.Selected;
            canvas.DrawRect(square, paint);
        }
    }

    /// <summary>The repeat sign of music (a thick line and two dots) on a rounded button, so it reads as "repeat".</summary>
    private static void PaintRepeatButton(SKCanvas canvas, RollScreenRect button, RollPaintInput input, SKPaint paint)
    {
        var rect = ToRect(button);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = input.Colours.Selected;
        canvas.DrawRoundRect(rect, RepeatCornerRadius, RepeatCornerRadius, paint);

        paint.Color = input.Colours.Sheet;
        float barLeft = rect.Left + (rect.Width / 4);
        canvas.DrawRect(barLeft, rect.Top + RepeatBarWidth, RepeatBarWidth, rect.Height - (2 * RepeatBarWidth), paint);
        float dotX = barLeft + RepeatBarWidth + 4;
        canvas.DrawCircle(dotX, rect.MidY - 3, RepeatDotRadius, paint);
        canvas.DrawCircle(dotX, rect.MidY + 3, RepeatDotRadius, paint);
        paint.Style = SKPaintStyle.Stroke;
    }

    private static void PaintArrow(SKCanvas canvas, RollScreenRect area, bool pointsRight, SKPaint paint)
    {
        float top = (float)area.Top + ArrowInset;
        float bottom = (float)area.Bottom - ArrowInset;
        float middle = (top + bottom) / 2;
        float tip = pointsRight ? (float)area.Right - ArrowInset : (float)area.Left + ArrowInset;
        float back = pointsRight ? (float)area.Left + ArrowInset : (float)area.Right - ArrowInset;
        using var path = new SKPathBuilder();
        path.MoveTo(tip, middle);
        path.LineTo(back, top);
        path.LineTo(back, bottom);
        path.Close();
        using var triangle = path.Detach();
        canvas.DrawPath(triangle, paint);
    }

    private static SKRect ToRect(RollScreenRect area) => new((float)area.Left, (float)area.Top, (float)area.Right, (float)area.Bottom);
}

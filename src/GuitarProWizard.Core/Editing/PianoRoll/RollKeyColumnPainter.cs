using GuitarProWizard.Core.Music;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the key column on the left of the grid: equal rows, black keys shorter (BR-GF42), C names (FR-A06), or on a drum staff
/// the drum name of each row (FR-R01).
/// </summary>
internal static class RollKeyColumnPainter
{
    private const float BlackKeyLength = 32;
    private const float MinNameRowHeight = 12;
    private const float NameRightPadding = 3;
    private const int SemitonesPerOctave = 12;
    private const byte SeparatorOpacity = 70;

    public static void Paint(SKCanvas canvas, RollPaintInput input, float scale)
    {
        var view = input.View;
        float columnWidth = (float)RollViewport.KeyColumnWidth;
        canvas.Save();
        canvas.ClipRect(new SKRect(0, (float)RollViewport.RulerHeight, columnWidth, (float)(RollViewport.RulerHeight + view.GridHeight)));
        using var paint = new SKPaint { IsAntialias = false, StrokeWidth = 1f / scale };
        using var font = RollDrawing.NewFont(RollDrawing.LabelSize);
        var (low, high) = view.VisiblePitches;
        for (int pitch = low; pitch <= high; pitch++)
        {
            PaintKey(canvas, input, pitch, paint, scale);
            PaintName(canvas, input, pitch, font, paint);
        }

        canvas.Restore();
    }

    private static void PaintKey(SKCanvas canvas, RollPaintInput input, int pitch, SKPaint paint, float scale)
    {
        var colours = input.Colours;
        float top = (float)input.View.YOf(pitch);
        float height = (float)input.View.RowHeight;
        float width = (float)RollViewport.KeyColumnWidth;
        bool isBlack = !input.IsDrumStaff && PianoKeyboard.IsBlackPitch(pitch);

        paint.Style = SKPaintStyle.Fill;
        paint.Color = colours.KeyWhite;
        canvas.DrawRect(0, top, width, height, paint);
        if (isBlack)
        {
            paint.Color = colours.KeyBlack;
            canvas.DrawRect(0, top, BlackKeyLength, height, paint);
        }

        bool separates = input.IsDrumStaff || (!isBlack && !PianoKeyboard.IsBlackPitch(pitch - 1));
        if (separates)
        {
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = colours.KeyText.WithAlpha(SeparatorOpacity);
            float y = RollDrawing.Snap(top + height, scale);
            canvas.DrawLine(0, y, width, y, paint);
        }
    }

    private static void PaintName(SKCanvas canvas, RollPaintInput input, int pitch, SKFont font, SKPaint paint)
    {
        string? name = input.IsDrumStaff ? DrumName(input, pitch) : (pitch % SemitonesPerOctave == 0 ? NoteNames.ToName(pitch) : null);
        if (name is null)
        {
            return;
        }

        paint.Style = SKPaintStyle.Fill;
        paint.Color = input.Colours.KeyText;
        float middleY = (float)(input.View.YOf(pitch) + (input.View.RowHeight / 2));
        RollDrawing.DrawText(canvas, name, (float)RollViewport.KeyColumnWidth - NameRightPadding, middleY, font, paint, alignRight: true);
    }

    /// <summary>The drum's name from the Percussion pane's list (<see cref="DrumKit.NameOf"/>); only the common kit pieces, and only when rows are tall enough.</summary>
    private static string? DrumName(RollPaintInput input, int pitch)
    {
        bool isKitPiece = EuclidTool.DrumSounds.Any(entry => entry.Sound == pitch);
        return isKitPiece && input.View.RowHeight >= MinNameRowHeight ? DrumKit.NameOf(pitch) : null;
    }
}

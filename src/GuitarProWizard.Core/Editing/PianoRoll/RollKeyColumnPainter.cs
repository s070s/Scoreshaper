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
    private const byte UnplayableKeyOpacity = 110;
    private const float UnplayableShare = 0.3f;
    private const float OpenMarkRadius = 3;
    private const float OpenMarkX = 8;
    private const float CapoTextX = 3;
    private const float CapoTextGap = 8;

    /// <summary>The colour of the rows no string can play: the grid's bar-line colour thinly mixed into the sheet, so it reads on a light and on a dark sheet (FR-Q06).</summary>
    internal static SKColor UnplayableColour(RollColours colours) => RollDrawing.Mix(colours.Sheet, colours.GridBar, UnplayableShare);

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

        PaintOpenStrings(canvas, input, font, paint);
        PaintCapo(canvas, input, font, paint);
        canvas.Restore();
    }

    private static void PaintKey(SKCanvas canvas, RollPaintInput input, int pitch, SKPaint paint, float scale)
    {
        var colours = input.Colours;
        float top = (float)input.View.YOfValue(pitch);
        float height = (float)input.View.RowHeight;
        float width = (float)RollViewport.KeyColumnWidth;
        bool isBlack = !input.IsDrumStaff && input.View.DrumRows is null && PianoKeyboard.IsBlackPitch(pitch);

        paint.Style = SKPaintStyle.Fill;
        paint.Color = colours.KeyWhite;
        canvas.DrawRect(0, top, width, height, paint);
        if (isBlack)
        {
            paint.Color = colours.KeyBlack;
            canvas.DrawRect(0, top, BlackKeyLength, height, paint);
        }

        if (input.Strings is { } strings && !input.IsDrumStaff && !strings.IsPlayable(pitch))
        {
            paint.Color = UnplayableColour(input.Colours).WithAlpha(UnplayableKeyOpacity);
            canvas.DrawRect(0, top, width, height, paint);
        }

        bool separates = input.IsDrumStaff || input.View.DrumRows is not null || (!isBlack && !PianoKeyboard.IsBlackPitch(pitch - 1));
        if (separates)
        {
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = colours.KeyText.WithAlpha(SeparatorOpacity);
            float y = RollDrawing.Snap(top + height, scale);
            canvas.DrawLine(0, y, width, y, paint);
        }
    }

    /// <summary>A dot and the string's Guitar Pro number on the row of each open string (FR-Q05); the number only when the row is tall enough.</summary>
    private static void PaintOpenStrings(SKCanvas canvas, RollPaintInput input, SKFont font, SKPaint paint)
    {
        if (input.Strings is not { } strings || input.IsDrumStaff)
        {
            return;
        }

        var (low, high) = input.View.VisiblePitches;
        paint.Style = SKPaintStyle.Fill;
        paint.Color = input.Colours.Marker;
        for (int stringNumber = 1; stringNumber <= strings.StringCount; stringNumber++)
        {
            int pitch = strings.OpenPitches[stringNumber - 1];
            if (pitch < low || pitch > high)
            {
                continue;
            }

            float middleY = (float)(input.View.YOfValue(pitch) + (input.View.RowHeight / 2));
            canvas.DrawCircle(OpenMarkX, middleY, OpenMarkRadius, paint);
            if (input.View.RowHeight >= MinNameRowHeight)
            {
                RollDrawing.DrawText(canvas, RollStrings.StringText(stringNumber, strings), OpenMarkX + OpenMarkRadius + 2, middleY, font, paint);
            }
        }
    }

    /// <summary>"Capo 3" at the top of the key column when the track has a capo (FR-Q07); the pitches in the roll already include it (BR-GC24).</summary>
    private static void PaintCapo(SKCanvas canvas, RollPaintInput input, SKFont font, SKPaint paint)
    {
        if (input.Strings is not { Capo: > 0 } strings || input.IsDrumStaff)
        {
            return;
        }

        paint.Style = SKPaintStyle.Fill;
        paint.Color = input.Colours.Marker;
        float middleY = (float)RollViewport.RulerHeight + CapoTextGap;
        RollDrawing.DrawText(canvas, $"Capo {strings.Capo}", CapoTextX, middleY, font, paint);
    }

    /// <summary>Paints the name of the row: on a drum staff the drum's name (FR-R01), cut to fit the column; else the C names. <paramref name="value"/> is the row's pitch, or its slot on a drum staff.</summary>
    private static void PaintName(SKCanvas canvas, RollPaintInput input, int value, SKFont font, SKPaint paint)
    {
        string? name = DrumRowName(input, value) ?? (input.IsDrumStaff ? DrumName(input, value) : (value % SemitonesPerOctave == 0 ? NoteNames.ToName(value) : null));
        if (name is null || (input.View.DrumRows is not null && input.View.RowHeight < MinNameRowHeight))
        {
            return;
        }

        paint.Style = SKPaintStyle.Fill;
        paint.Color = input.Colours.KeyText;
        float middleY = (float)(input.View.YOfValue(value) + (input.View.RowHeight / 2));
        RollDrawing.DrawText(canvas, FittedName(name, font), (float)RollViewport.KeyColumnWidth - NameRightPadding, middleY, font, paint, alignRight: true);
    }

    /// <summary>The name of the drum row of the slot, or null when the view has no drum rows (or no row at the slot).</summary>
    private static string? DrumRowName(RollPaintInput input, int slot) =>
        input.View.DrumRows is { } rows && rows.SoundAtSlot(slot) is { } sound ? rows.RowOf(sound)?.Name : null;

    /// <summary>The name cut at its end, with a dot, until it fits the key column.</summary>
    private static string FittedName(string name, SKFont font)
    {
        float room = (float)RollViewport.KeyColumnWidth - (2 * NameRightPadding);
        if (font.MeasureText(name) <= room)
        {
            return name;
        }

        string cut = name;
        while (cut.Length > 1 && font.MeasureText(cut.TrimEnd() + ".") > room)
        {
            cut = cut[..^1];
        }

        return cut.TrimEnd() + ".";
    }

    /// <summary>The drum's name from the Percussion pane's list (<see cref="DrumKit.NameOf"/>); only the common kit pieces, and only when rows are tall enough.</summary>
    private static string? DrumName(RollPaintInput input, int pitch)
    {
        bool isKitPiece = EuclidTool.DrumSounds.Any(entry => entry.Sound == pitch);
        return isKitPiece && input.View.RowHeight >= MinNameRowHeight ? DrumKit.NameOf(pitch) : null;
    }
}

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
    private const float CapoBoxPadding = 2;
    private const float DegreeX = 22;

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
        var degreeScale = DegreeScale(input);
        for (int value = low; value <= high; value++)
        {
            PaintKey(canvas, input, value, paint, scale);
            PaintName(canvas, input, value, font, paint);
            PaintDegree(canvas, input, degreeScale, value, font, paint);
        }

        PaintOpenStrings(canvas, input, font, paint);
        PaintCapo(canvas, input, font, paint);
        canvas.Restore();
    }

    /// <summary>The scale whose degrees the key column numbers (FR-I08): the one lit at the bar on the left edge; null when the numbers are off, nothing is lit or the staff is a drum staff.</summary>
    private static RollScale? DegreeScale(RollPaintInput input)
    {
        var time = input.Model.Time;
        if (!input.ShowDegrees || input.IsDrumStaff || input.View.DrumRows is not null || time.BarCount == 0)
        {
            return null;
        }

        return input.ScaleView?.ScaleAt(time.BarAt(input.View.ScrollTick));
    }

    /// <summary>The number of the row's note in the scale (1 = the root) at the right of the black keys, on a row of the scale (FR-I08); only when rows are tall enough to read it.</summary>
    private static void PaintDegree(SKCanvas canvas, RollPaintInput input, RollScale? degreeScale, int value, SKFont font, SKPaint paint)
    {
        int pitch = input.View.PitchOfValue(value);
        if (degreeScale?.DegreeOf(pitch) is not { } degree || input.View.RowHeight < MinNameRowHeight)
        {
            return;
        }

        // On the dark row of a black key the number is drawn in the light key colour so it reads.
        bool isBlack = PianoKeyboard.IsBlackPitch(pitch);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = isBlack ? input.Colours.KeyWhite : input.Colours.KeyText;
        float middleY = (float)(input.View.YOfValue(value) + (input.View.RowHeight / 2));
        RollDrawing.DrawText(canvas, degree.ToString(System.Globalization.CultureInfo.InvariantCulture), DegreeX, middleY, font, paint);
    }

    private static void PaintKey(SKCanvas canvas, RollPaintInput input, int value, SKPaint paint, float scale)
    {
        var colours = input.Colours;
        int pitch = input.View.PitchOfValue(value);
        float top = (float)input.View.YOfValue(value);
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

        // With folded rows the row below is not the next semitone, so every row has its line.
        bool separates = input.IsDrumStaff || input.View.DrumRows is not null || input.View.Fold is not null || (!isBlack && !PianoKeyboard.IsBlackPitch(pitch - 1));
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
        for (int stringNumber = 1; stringNumber <= strings.StringCount; stringNumber++)
        {
            int pitch = strings.OpenPitches[stringNumber - 1];
            int row = input.View.ValueOf(pitch);
            if (row < low || row > high)
            {
                continue;
            }

            float middleY = (float)(input.View.YOfValue(row) + (input.View.RowHeight / 2));
            // On the dark part of a black key the mark is drawn in the light key colour, as the scale numbers are.
            paint.Color = PianoKeyboard.IsBlackPitch(pitch) ? input.Colours.KeyWhite : input.Colours.Marker;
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
        float middleY = (float)RollViewport.RulerHeight + CapoTextGap;
        string text = $"Capo {strings.Capo}";

        // A light box, so the text reads when a black key lies behind it.
        paint.Color = input.Colours.KeyWhite;
        float top = middleY - (font.Size / 2) - CapoBoxPadding;
        canvas.DrawRect(CapoTextX - CapoBoxPadding, top, font.MeasureText(text) + (2 * CapoBoxPadding), font.Size + (2 * CapoBoxPadding), paint);

        paint.Color = input.Colours.Marker;
        RollDrawing.DrawText(canvas, text, CapoTextX, middleY, font, paint);
    }

    /// <summary>Paints the name of the row: on a drum staff the drum's short column name (FR-R01, <see cref="RollDrumRow.ColumnName"/>), cut to fit the column if need be; else the C names. <paramref name="value"/> is the row's pitch, or its slot on a drum staff.</summary>
    private static void PaintName(SKCanvas canvas, RollPaintInput input, int value, SKFont font, SKPaint paint)
    {
        string? name = DrumRowName(input, value) ?? (input.IsDrumStaff ? DrumName(input, value) : NoteNameOfRow(input, value));
        if (name is null || (input.View.DrumRows is not null && input.View.RowHeight < MinNameRowHeight))
        {
            return;
        }

        paint.Style = SKPaintStyle.Fill;
        paint.Color = input.Colours.KeyText;
        float middleY = (float)(input.View.YOfValue(value) + (input.View.RowHeight / 2));
        RollDrawing.DrawText(canvas, FittedName(name, font), (float)RollViewport.KeyColumnWidth - NameRightPadding, middleY, font, paint, alignRight: true);
    }

    /// <summary>The C name ("C4") of a row that is a C, else null; with folded rows the row's pitch is looked at, not its slot.</summary>
    private static string? NoteNameOfRow(RollPaintInput input, int value)
    {
        int pitch = input.View.PitchOfValue(value) + input.PitchLabelShift;
        return pitch >= 0 && pitch % SemitonesPerOctave == 0 ? NoteNames.ToName(pitch) : null;
    }

    /// <summary>The name of the drum row of the slot, or null when the view has no drum rows (or no row at the slot).</summary>
    private static string? DrumRowName(RollPaintInput input, int slot) =>
        input.View.DrumRows is { } rows && rows.SoundAtSlot(slot) is { } sound ? rows.RowOf(sound)?.ColumnName : null;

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

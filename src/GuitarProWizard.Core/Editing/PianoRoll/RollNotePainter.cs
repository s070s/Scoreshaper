using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Paints the notes of the visible window (BR-GF7), one rounded bar per note with its marks and label; on a drum staff (<see cref="RollViewport.DrumRows"/>)
/// every hit is a diamond on its drum's row, bigger when louder (FR-R04, FR-R09).
/// </summary>
internal static class RollNotePainter
{
    private const float CornerRadius = 2;
    private const float FaintOpacity = 0.3f;
    private const float GhostOpacity = 0.55f;
    private const float QuietShare = 0.6f;
    private const float MinLabelRowHeight = 12;
    private const float LabelPadding = 3;
    private const float StringNumberGap = 1;
    private const float MaxCrossSize = 9;
    private const float WavePeriod = 6;
    private const float WaveHeight = 2;
    private const float MinMarkWidth = 12;
    private const float OutlineWidth = 2;
    private const int MaxVelocity = 127;
    private const float QuietHitShare = 0.45f;
    private const float SlideLength = 7;
    private const float GraceHeightShare = 0.6f;
    private const float RingOpacity = 0.55f;
    private const float RingCapHeight = 3;
    private const float LetterGap = 1;
    private const float DimmedOpacity = 0.3f;
    private const string WideStretchLetters = "wide";
    private const float GraceHitShare = 0.6f;
    private const float RollStrokeGap = 3;
    private const float RollStrokeSize = 3;
    private const float RollStrokeAbove = 2;
    private const float HatchGap = 4;

    public static void Paint(SKCanvas canvas, RollPaintInput input, float scale)
    {
        var view = input.View;
        var (fromTick, toTick) = view.VisibleTicks;
        var (lowPitch, highPitch) = view.VisiblePitchRange;
        using var paints = new NotePaints(scale);
        RollOtherTracksPainter.Paint(canvas, input, scale);
        if (view.DrumRows is not null)
        {
            // A hit is drawn around its start, so hits just outside the window can reach into it; the rows are looked up by sound.
            long reachTicks = (long)Math.Ceiling(RollHitTest.DrumHitWidth(view) / view.PixelsPerTick);
            // Grace notes last, so that no main hit covers one.
            foreach (var hit in input.Model.NotesIn(fromTick - reachTicks, toTick + reachTicks, int.MinValue, int.MaxValue).OrderBy(note => note.IsGrace))
            {
                PaintHit(canvas, input, hit, paints);
            }

            return;
        }

        // With folded rows a note outside the scale has no row and is not drawn (FR-I10).
        var shown = input.Model.NotesIn(fromTick, toTick, lowPitch, highPitch).Where(note => view.ValueOf(note.Pitch) >= 0).ToList();
        foreach (var note in shown.OrderBy(note => note.IsGrace))
        {
            PaintNote(canvas, input, note, paints);
        }

        PaintOverlaps(canvas, input, shown, paints);
    }

    /// <summary>Thin slanting lines over the time two notes of one pitch share (BR-GL14, BR-GL60): the bar painted last hides the other one.</summary>
    private static void PaintOverlaps(SKCanvas canvas, RollPaintInput input, List<RollNote> shown, NotePaints paints)
    {
        var view = input.View;
        paints.Line.Color = input.Colours.NoteBorder;
        foreach (var overlap in RollOverlaps.Among(shown))
        {
            float left = Math.Max(0, (float)view.XOf(overlap.FromTick));
            float right = Math.Min((float)view.Width, (float)view.XOf(overlap.ToTick));
            float top = (float)view.YOf(overlap.First.Pitch);
            float height = (float)view.RowHeight;
            canvas.Save();
            canvas.ClipRect(new SKRect(left, top, right, top + height));
            for (float x = left - height; x < right; x += HatchGap)
            {
                canvas.DrawLine(x, top + height, x + height, top, paints.Line);
            }

            canvas.Restore();
        }
    }

    /// <summary>A drum hit: a diamond in the middle of its row at its start. Its size follows its velocity (an accent is big, a soft hit small); its length is not drawn.</summary>
    private static void PaintHit(SKCanvas canvas, RollPaintInput input, RollNote note, NotePaints paints)
    {
        var view = input.View;
        if (view.DrumRows!.SlotOf(note.Pitch) is null)
        {
            return;
        }

        float fullRadius = FullHitRadius(view);
        var (centerX, radius) = HitPlaceOf(view, note);
        float centerY = (float)(view.YOf(note.Pitch) + (view.RowHeight / 2));
        float opacity = note.IsFaint ? FaintOpacity : note.IsGhost ? GhostOpacity : 1;

        using var diamond = DiamondPath(centerX, centerY, radius);
        paints.Fill.Color = RollDrawing.WithOpacity(FillColour(input, note), opacity);
        canvas.DrawPath(diamond, paints.Fill);
        paints.Line.Color = RollDrawing.WithOpacity(input.Colours.NoteBorder, opacity);
        canvas.DrawPath(diamond, paints.Line);
        PaintRollStrokes(canvas, note, centerX, centerY - radius, opacity, input, paints);
        if (!note.IsFaint && input.Selected.Contains(note.Item))
        {
            using var outline = DiamondPath(centerX, centerY, fullRadius + 1);
            paints.Outline.Color = input.Colours.Selected;
            canvas.DrawPath(outline, paints.Outline);
        }
    }

    private static float FullHitRadius(RollViewport view) => (float)Math.Min(RollHitTest.DrumHitWidth(view), view.RowHeight) / 2;

    /// <summary>Where the middle of a hit's diamond is and how far it reaches.</summary>
    internal static (float CenterX, float Radius) HitPlaceOf(RollViewport view, RollNote note)
    {
        float loudness = Math.Clamp(note.Velocity, 0, MaxVelocity) / (float)MaxVelocity;
        float fullRadius = FullHitRadius(view);
        float radius = Math.Max(2, fullRadius * (QuietHitShare + ((1 - QuietHitShare) * loudness)));
        float centerX = (float)view.XOf(note.Start);
        if (!note.IsGrace)
        {
            return (centerX, radius);
        }

        // The grace hit of a flam (FR-R10) is a smaller diamond left of its main hit, several in their order.
        radius *= GraceHitShare;
        float besideMain = (float)view.XOf(note.MainStart) - fullRadius - radius - (note.GracesAfter * 2 * radius);
        bool hasRoom = besideMain - radius >= (float)view.XOf(0);
        return (hasRoom ? Math.Min(centerX, besideMain) : centerX, radius);
    }

    /// <summary>The roll of a drum hit (FR-R11): one, two or three short slashes above the hit, as the score marks tremolo.</summary>
    private static void PaintRollStrokes(SKCanvas canvas, RollNote note, float centerX, float top, float opacity, RollPaintInput input, NotePaints paints)
    {
        if (note.RollStrokes <= 0)
        {
            return;
        }

        paints.Line.Color = RollDrawing.WithOpacity(input.Colours.NoteBorder, opacity);
        float firstX = centerX - ((note.RollStrokes - 1) * RollStrokeGap / 2);
        for (int stroke = 0; stroke < note.RollStrokes; stroke++)
        {
            float x = firstX + (stroke * RollStrokeGap);
            canvas.DrawLine(x - (RollStrokeSize / 2), top - RollStrokeAbove, x + (RollStrokeSize / 2), top - RollStrokeAbove - RollStrokeSize, paints.Line);
        }
    }

    internal static SKPath DiamondPath(float centerX, float centerY, float radius)
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(centerX, centerY - radius);
        builder.LineTo(centerX + radius, centerY);
        builder.LineTo(centerX, centerY + radius);
        builder.LineTo(centerX - radius, centerY);
        builder.Close();
        return builder.Detach();
    }

    private static void PaintNote(SKCanvas canvas, RollPaintInput input, RollNote note, NotePaints paints)
    {
        var box = BoxOf(input.View, note);
        float opacity = OpacityOf(input, note);

        if (note.IsDead)
        {
            PaintDeadNote(canvas, input, note, box, opacity, paints);
        }
        else
        {
            PaintBar(canvas, input, note, box, opacity, paints);
        }

        if (!note.IsFaint)
        {
            PaintRingTail(canvas, input, note, box, paints);
            PaintSlides(canvas, input, note, box, paints);
            PaintTechniqueLetters(canvas, input, note, box, paints);
            PaintKeyswitchLetters(canvas, input, note, box, paints);
            RollCurvePainter.Paint(canvas, input, note);
        }

        if (!note.IsFaint && input.Selected.Contains(note.Item))
        {
            paints.Outline.Color = input.Colours.Selected;
            canvas.DrawRoundRect(box, CornerRadius, CornerRadius, paints.Outline);
        }
    }

    /// <summary>The bar of a note; a grace note is slimmer and ends where its main note begins at the latest (FR-H19).</summary>
    internal static SKRect BoxOf(RollViewport view, RollNote note)
    {
        bool hasGap = view.RowHeight >= 8;
        float left = (float)view.XOf(note.Start);
        float width = (float)Math.Max(RollHitTest.MinNoteWidth, note.SoundTicks * view.PixelsPerTick);
        float top = (float)view.YOf(note.Pitch) + (hasGap ? 0.5f : 0);
        float height = (float)view.RowHeight - (hasGap ? 1 : 0);
        if (!note.IsGrace)
        {
            return new SKRect(left, top, left + width, top + height);
        }

        float besideMain = (float)view.XOf(note.MainStart) - ((note.GracesAfter + 1) * width);
        // At the very start of the song there is no place to the left: there it lies on its main note.
        bool hasRoom = besideMain >= (float)view.XOf(0);
        left = hasRoom ? Math.Min(left, besideMain) : left;
        float slimming = height * (1 - GraceHeightShare) / 2;
        return new SKRect(left, top + slimming, left + width, top + height - slimming);
    }

    private static void PaintBar(SKCanvas canvas, RollPaintInput input, RollNote note, SKRect box, float opacity, NotePaints paints)
    {
        var colours = input.Colours;
        paints.Fill.Color = RollDrawing.WithOpacity(FillColour(input, note), opacity);
        canvas.DrawRoundRect(box, CornerRadius, CornerRadius, paints.Fill);
        paints.Line.Color = RollDrawing.WithOpacity(colours.NoteBorder, opacity);
        canvas.DrawRoundRect(Inset(box), CornerRadius, CornerRadius, paints.Line);
        if (note.IsFaint)
        {
            return;
        }

        PaintTieMarks(canvas, input, note, box, paints);
        PaintTechniqueMarks(canvas, input, note, box, paints);
        PaintLabel(canvas, input, note, box, paints);
    }

    /// <summary>Black or white for the lines drawn on a note (tie marks, the outline under a curve).</summary>
    internal static SKColor OutlineOn(RollPaintInput input, RollNote note) => LabelColour(input, note);

    private static SKColor LabelColour(RollPaintInput input, RollNote note) => LabelColour(FillColour(input, note), input.Colours.Sheet, OpacityOf(input, note));

    /// <summary>Black or white, whichever is easier to read on the fill as it is painted: see-through over the sheet for a ghost or dimmed note.</summary>
    internal static SKColor LabelColour(SKColor fill, SKColor sheet, float opacity)
    {
        var painted = RollDrawing.Mix(sheet, fill, opacity);
        var rgb = new Rgb(painted.Red, painted.Green, painted.Blue);
        bool isBlackEasier = ContrastColours.Between(rgb, new Rgb(0, 0, 0)) >= ContrastColours.Between(rgb, new Rgb(255, 255, 255));
        return isBlackEasier ? SKColors.Black : SKColors.White;
    }

    private static float OpacityOf(RollPaintInput input, RollNote note)
    {
        float opacity = note.IsFaint ? FaintOpacity : note.IsGhost ? GhostOpacity : 1;
        // "Show technique only" (FR-Q31): the notes without it step back.
        return RollMarks.IsLit(input.View.HighlightMarks, note.Marks) ? opacity : Math.Min(opacity, DimmedOpacity);
    }

    /// <summary>The note colour mixed with the sheet: a louder note has more of the note colour, so it is darker (BR-GF8); red when out of range.</summary>
    private static SKColor FillColour(RollPaintInput input, RollNote note) => FillColour(input, note, note.Velocity);

    /// <summary>The same colour for another velocity (the velocity lane draws a stem in the colour of its note).</summary>
    internal static SKColor FillColour(RollPaintInput input, RollNote note, int velocity)
    {
        var colours = input.Colours;
        var baseColour = input.IsOutOfRange(note) ? colours.OutOfRange : BaseColour(input, note);
        float loudness = Math.Clamp(velocity, 0, MaxVelocity) / (float)MaxVelocity;
        return RollDrawing.Mix(colours.Sheet, baseColour, QuietShare + ((1 - QuietShare) * loudness));
    }

    /// <summary>The colour the note has before its loudness: its voice, the chosen colouring, the track's colour, else the usual one.</summary>
    private static SKColor BaseColour(RollPaintInput input, RollNote note) =>
        VoiceColourOf(input, note) ?? RollNoteColours.Of(input.ColourMode, note, input.Colours) ?? input.TrackColour
        ?? (IsLeftHand(input, note) ? input.Colours.LeftHand : input.Colours.Note);

    /// <summary>The colour of the note's voice (voices 2 to 4) when the roll colours voices; a colouring the user chose by pitch, string or bend wins over it.</summary>
    private static SKColor? VoiceColourOf(RollPaintInput input, RollNote note) =>
        input.ColourVoices && input.ColourMode == RollNoteColourMode.Velocity ? VoiceColours.Of(note.Voice, VoiceColours.IsDarkSheet(input.Colours.Sheet)) : null;

    /// <summary>True when the roll colours the hands (a keyboard track) and the note is below middle C (FR-S03).</summary>
    private static bool IsLeftHand(RollPaintInput input, RollNote note) => input.ShowsHands && RollHands.IsLeftHand(note.Pitch);

    /// <summary>A dead note is an x on its pitch instead of a bar (BR-GC10).</summary>
    private static void PaintDeadNote(SKCanvas canvas, RollPaintInput input, RollNote note, SKRect box, float opacity, NotePaints paints)
    {
        float size = Math.Min(box.Height, MaxCrossSize);
        float middleY = (box.Top + box.Bottom) / 2;
        float half = size / 2;
        // A dead note is never out of range, and loudness would make the thin lines too pale.
        paints.Line.Color = RollDrawing.WithOpacity(BaseColour(input, note), opacity);
        paints.Line.StrokeWidth = 1.5f;
        canvas.DrawLine(box.Left, middleY - half, box.Left + size, middleY + half, paints.Line);
        canvas.DrawLine(box.Left, middleY + half, box.Left + size, middleY - half, paints.Line);
        paints.Line.StrokeWidth = paints.LineWidth;
    }

    /// <summary>A small mark where the bar lines cut the written tie chain (BR-GF35).</summary>
    private static void PaintTieMarks(SKCanvas canvas, RollPaintInput input, RollNote note, SKRect box, NotePaints paints)
    {
        if (!note.IsTiedChain)
        {
            return;
        }

        var time = input.Model.Time;
        long chainEnd = note.WrittenStart + note.WrittenTicks;
        paints.Line.Color = OutlineOn(input, note);
        float quarter = box.Height / 4;
        for (int bar = time.BarAt(note.WrittenStart) + 1; bar < time.BarCount && time.BarStart(bar) < chainEnd; bar++)
        {
            float x = (float)input.View.XOf(time.BarStart(bar));
            if (x > box.Left && x < box.Right)
            {
                canvas.DrawLine(x, box.Top + quarter, x, box.Bottom - quarter, paints.Line);
            }
        }
    }

    private static void PaintTechniqueMarks(SKCanvas canvas, RollPaintInput input, RollNote note, SKRect box, NotePaints paints)
    {
        if (box.Width < MinMarkWidth)
        {
            return;
        }

        var markColour = LabelColour(input, note);
        paints.Line.Color = RollDrawing.WithOpacity(markColour, 0.8f);
        // A note with a curve gets the real curve (RollCurvePainter) instead of these two small marks.
        if (note.HasBend && note.Curve is null)
        {
            PaintBend(canvas, box, paints);
        }

        if (note.HasVibrato && note.Curve is null)
        {
            PaintVibrato(canvas, box, paints);
        }

        if (note.IsHarmonic)
        {
            PaintDiamond(canvas, box, markColour, paints);
        }
    }

    /// <summary>A let-ring note is drawn on to where it really stops: a thin line from the end of its bar to a small end cap (FR-Q13, BR-GB33); palm mute is drawn as written.</summary>
    private static void PaintRingTail(SKCanvas canvas, RollPaintInput input, RollNote note, SKRect box, NotePaints paints)
    {
        if (note.RingTicks <= note.SoundTicks)
        {
            return;
        }

        float endX = (float)input.View.XOf(note.Start + note.RingTicks);
        float middleY = (box.Top + box.Bottom) / 2;
        paints.Line.Color = RollDrawing.WithOpacity(input.IsOutOfRange(note) ? input.Colours.OutOfRange : BaseColour(input, note), RingOpacity);
        canvas.DrawLine(box.Right, middleY, endX, middleY, paints.Line);
        canvas.DrawLine(endX, middleY - RingCapHeight, endX, middleY + RingCapHeight, paints.Line);
    }

    /// <summary>
    /// Slides as short diagonal strokes: into the note a ramp before it (BR-GC31), out of it (shift, legato, out down, out up) a stroke after it (FR-Q10).
    /// A shift or legato slide rises when the note after it is higher (read from the notes of the bar and the next one).
    /// </summary>
    private static void PaintSlides(SKCanvas canvas, RollPaintInput input, RollNote note, SKRect box, NotePaints paints)
    {
        float middleY = (box.Top + box.Bottom) / 2;
        float rise = Math.Min(box.Height, SlideLength) / 2;
        paints.Line.Color = input.Colours.NoteBorder;
        if (note.SlideIn is SlideInType.IntoFromBelow or SlideInType.IntoFromAbove)
        {
            float startY = note.SlideIn == SlideInType.IntoFromBelow ? middleY + rise : middleY - rise;
            canvas.DrawLine(box.Left - SlideLength, startY, box.Left, middleY, paints.Line);
        }

        // A pick scrape has its letters above the note instead of a stroke.
        if (note.SlideOut is SlideOutType.None or SlideOutType.PickSlideUp or SlideOutType.PickSlideDown)
        {
            return;
        }

        bool goesUp = note.SlideOut switch
        {
            SlideOutType.OutUp => true,
            SlideOutType.OutDown => false,
            _ => NextOnString(input, note)?.Fret >= note.Fret,
        };
        float endY = goesUp ? middleY - rise : middleY + rise;
        canvas.DrawLine(box.Right, middleY, box.Right + SlideLength, endY, paints.Line);
    }

    /// <summary>A keyswitch has its letters under the note (BR-GB39).</summary>
    private static void PaintKeyswitchLetters(SKCanvas canvas, RollPaintInput input, RollNote note, SKRect box, NotePaints paints)
    {
        if (!note.Marks.HasFlag(RollMark.Keyswitch) || input.IsDrumStaff)
        {
            return;
        }

        string letters = string.Join(" ", RollMarks.LettersOf(RollMark.Keyswitch));
        RollDrawing.DrawText(canvas, letters, box.Left, box.Bottom + (paints.SmallFont.Size / 2) + LetterGap, paints.SmallFont, paints.Text);
    }

    /// <summary>Small letters just above the note (FR-Q32): PM, LR, and H (hammer-on, to a higher fret) or P (pull-off, to a lower one) on a hammer-on or pull-off.</summary>
    private static void PaintTechniqueLetters(SKCanvas canvas, RollPaintInput input, RollNote note, SKRect box, NotePaints paints)
    {
        string letters = TechniqueLetters(input, note);
        if (letters.Length == 0 || input.IsDrumStaff || box.Top - paints.SmallFont.Size < RollViewport.RulerHeight)
        {
            return;
        }

        paints.Text.Color = input.Colours.RulerText;
        RollDrawing.DrawText(canvas, letters, box.Left, box.Top - (paints.SmallFont.Size / 2) - LetterGap, paints.SmallFont, paints.Text);
    }

    private static string TechniqueLetters(RollPaintInput input, RollNote note)
    {
        var letters = new List<string>();
        if (note.IsPalmMute)
        {
            letters.Add("PM");
        }

        if (note.IsLetRing)
        {
            letters.Add("LR");
        }

        if (note.IsHammerPullOrigin)
        {
            bool isPull = NextOnString(input, note)?.Fret < note.Fret;
            letters.Add(isPull ? "P" : "H");
        }

        // The harmonic, tapping, tremolo, trill, accent, staccato, pick stroke, slap and pop marks (FR-Q15 to Q25).
        letters.AddRange(RollMarks.LettersOf(note.Marks & ~RollMark.Keyswitch));

        if (note.FretSpan > input.View.WidestStretch)
        {
            letters.Add(WideStretchLetters);
        }

        // The kind of the bend in words (FR-Q11); a vibrato shows as its wave and needs none.
        if (note.Curve is { Kind: not (RollCurveKind.Vibrato or RollCurveKind.Flat) } curve)
        {
            letters.Add(curve.KindText);
        }

        return string.Join(" ", letters);
    }

    /// <summary>The next note on the note's string, looked for in its bar and the next one (what a hammer-on, pull-off or shift slide leads to); null when there is none.</summary>
    private static RollNote? NextOnString(RollPaintInput input, RollNote note)
    {
        if (note.StringNumber is null)
        {
            return null;
        }

        // A held note leads on from its last written part, which can be bars after the one it starts in.
        int firstBar = Math.Max(note.Position.Bar, note.LastPartBar);
        int lastBar = Math.Min(firstBar + 1, input.Model.Time.BarCount - 1);
        return Enumerable.Range(firstBar, lastBar - firstBar + 1)
            .SelectMany(input.Model.NotesInBar)
            .Where(other => !other.IsFaint && other.StringNumber == note.StringNumber && other.Start > note.Start)
            .MinBy(other => other.Start);
    }

    /// <summary>A curve inside the note, rising from the note's pitch (BR-GF37).</summary>
    private static void PaintBend(SKCanvas canvas, SKRect box, NotePaints paints)
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(box.Left + LabelPadding, box.Bottom - LabelPadding);
        builder.QuadTo((box.Left + box.Right) / 2, box.Bottom - LabelPadding, box.Right - LabelPadding, box.Top + LabelPadding);
        using var path = builder.Detach();
        canvas.DrawPath(path, paints.Line);
    }

    /// <summary>A small wave along the middle of the note (BR-GF38).</summary>
    private static void PaintVibrato(SKCanvas canvas, SKRect box, NotePaints paints)
    {
        using var builder = new SKPathBuilder();
        float middleY = (box.Top + box.Bottom) / 2;
        float startX = box.Left + LabelPadding;
        builder.MoveTo(startX, middleY);
        for (float x = startX; x <= box.Right - LabelPadding; x += 1)
        {
            builder.LineTo(x, middleY + (WaveHeight * MathF.Sin((x - startX) * 2 * MathF.PI / WavePeriod)));
        }

        using var path = builder.Detach();
        canvas.DrawPath(path, paints.Line);
    }

    private static void PaintDiamond(SKCanvas canvas, SKRect box, SKColor colour, NotePaints paints)
    {
        float radius = Math.Max(2, Math.Min(box.Height / 3, 4));
        float centerX = box.Right - LabelPadding - radius;
        float centerY = (box.Top + box.Bottom) / 2;
        using var builder = new SKPathBuilder();
        builder.MoveTo(centerX, centerY - radius);
        builder.LineTo(centerX + radius, centerY);
        builder.LineTo(centerX, centerY + radius);
        builder.LineTo(centerX - radius, centerY);
        builder.Close();
        paints.Text.Color = colour;
        using var path = builder.Detach();
        canvas.DrawPath(path, paints.Text);
    }

    /// <summary>The fret (and the string number, small) on a stringed staff, else the note name; only when it fits (FR-C20, BR-GF29).</summary>
    private static void PaintLabel(SKCanvas canvas, RollPaintInput input, RollNote note, SKRect box, NotePaints paints)
    {
        if (input.IsDrumStaff || box.Height < MinLabelRowHeight)
        {
            return;
        }

        bool isStringed = note.StringNumber is not null && note.Fret is not null;
        string main = isStringed ? note.Fret!.Value.ToString(CultureInfo.InvariantCulture) : NoteNames.ToName(note.Pitch + input.PitchLabelShift);
        main = note.IsGhost ? $"({main})" : main;
        string small = isStringed ? RollStrings.StringText(note.StringNumber!.Value, input.Strings) : "";
        float mainWidth = paints.LabelFont.MeasureText(main);
        float smallWidth = small.Length == 0 ? 0 : paints.SmallFont.MeasureText(small) + StringNumberGap;
        if (mainWidth + smallWidth + (2 * LabelPadding) > box.Width)
        {
            return;
        }

        paints.Text.Color = LabelColour(input, note);
        float middleY = (box.Top + box.Bottom) / 2;
        RollDrawing.DrawText(canvas, main, box.Left + LabelPadding, middleY, paints.LabelFont, paints.Text);
        if (small.Length > 0)
        {
            float smallMiddle = box.Top + (box.Height * 0.3f);
            RollDrawing.DrawText(canvas, small, box.Left + LabelPadding + mainWidth + StringNumberGap, smallMiddle, paints.SmallFont, paints.Text);
        }
    }

    private static SKRect Inset(SKRect box) => new(box.Left + 0.5f, box.Top + 0.5f, box.Right - 0.5f, box.Bottom - 0.5f);

    /// <summary>The paints and fonts of one paint pass, made once and reused for every note.</summary>
    private sealed class NotePaints : IDisposable
    {
        public NotePaints(float scale)
        {
            LineWidth = 1f / scale;
            Fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
            Line = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = LineWidth, IsAntialias = true };
            Outline = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = OutlineWidth, IsAntialias = true };
            Text = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
            LabelFont = RollDrawing.NewFont(RollDrawing.LabelSize);
            SmallFont = RollDrawing.NewFont(RollDrawing.SmallSize);
        }

        public float LineWidth { get; }

        public SKPaint Fill { get; }

        public SKPaint Line { get; }

        public SKPaint Outline { get; }

        public SKPaint Text { get; }

        public SKFont LabelFont { get; }

        public SKFont SmallFont { get; }

        public void Dispose()
        {
            Fill.Dispose();
            Line.Dispose();
            Outline.Dispose();
            Text.Dispose();
            LabelFont.Dispose();
            SmallFont.Dispose();
        }
    }
}

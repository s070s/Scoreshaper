using System.Windows;
using System.Windows.Media;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The cursor, selection and red bar marks over the music picture (see EditorOverlay). It draws plain rectangles from the
/// shapes it is given, so a new cursor spot or selection never draws the music again. Colours are the score colours
/// of App.xaml, looked up at each drawing, so a Windows theme change shows at once.
/// </summary>
public sealed class ScoreOverlay : FrameworkElement
{
    public static readonly DependencyProperty ShapesProperty = DependencyProperty.Register(
        nameof(Shapes), typeof(IReadOnlyList<OverlayShape>), typeof(ScoreOverlay),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HasKeyboardProperty = DependencyProperty.Register(
        nameof(HasKeyboard), typeof(bool), typeof(ScoreOverlay),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, OnHasKeyboardChanged));

    private const double CursorNoteThickness = 2;
    private const double OutlineThickness = 1;
    private const double BarProblemFillOpacity = 0.16;
    private const double OutOfRangeFillOpacity = 0.35;
    private const double HoverNoteOpacity = 0.45;
    private const double PlayingNoteOpacity = 0.55;
    private const double PlayBarOpacity = 0.14;
    private const double UnsureFillOpacity = 0.22;
    private const double UnsureThickness = 1.5;
    private const double UnsureRingGrowth = 3;
    private const double SelectedBeatOpacity = 0.22;
    private const double SelectedNoteOpacity = 0.4;
    private const double SelectedNoteGrowth = 2;
    private const double VoiceCursorFillOpacity = 0.18;
    private const double LoopBandRingGrowth = 2;
    private const double LengthMarkFontSize = 14;

    /// <summary>The shapes in the window's pixels (the music picture's own pixels).</summary>
    public IReadOnlyList<OverlayShape>? Shapes
    {
        get => (IReadOnlyList<OverlayShape>?)GetValue(ShapesProperty);
        set => SetValue(ShapesProperty, value);
    }

    /// <summary>True while the music has the keyboard: the Windows caret then stands on the cursor box.</summary>
    public bool HasKeyboard
    {
        get => (bool)GetValue(HasKeyboardProperty);
        set => SetValue(HasKeyboardProperty, value);
    }

    // At once, not at the next drawing: a text box that takes the keyboard makes its own caret.
    private static void OnHasKeyboardChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.NewValue is false)
        {
            SystemCaret.Release((ScoreOverlay)sender);
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        SystemCaret.Follow(this, EditorOverlay.CursorBox(Shapes ?? []), HasKeyboard);
        if (Shapes is null)
        {
            return;
        }

        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Brush fill = ResourceBrush("ScoreCursorFillBrush", Brushes.Transparent);
        Brush box = ResourceBrush("ScoreCursorBoxBrush", Brushes.DodgerBlue);
        Brush playing = ResourceBrush("ScorePlayingBrush", Brushes.DodgerBlue);
        Brush accent = ResourceBrush("AccentFillColorDefaultBrush", Brushes.DodgerBlue);
        Brush critical = ResourceBrush("SystemFillColorCriticalBrush", Brushes.Red);
        var amber = ResourceBrush("SystemFillColorCautionBrush", Brushes.DarkOrange);
        var dotted = new Pen(amber, UnsureThickness) { DashStyle = DashStyles.Dot };
        foreach (var shape in Shapes)
        {
            var area = new Rect(shape.X / scale, shape.Y / scale, shape.Width / scale, shape.Height / scale);
            switch (shape.Kind)
            {
                case OverlayKind.BarProblem:
                    drawingContext.PushOpacity(BarProblemFillOpacity);
                    drawingContext.DrawRectangle(critical, null, area);
                    drawingContext.Pop();
                    drawingContext.DrawRectangle(null, new Pen(critical, OutlineThickness), area);
                    break;
                case OverlayKind.CursorColumn:
                    DrawCursor(drawingContext, shape.Voice, fill, null, area);
                    break;
                case OverlayKind.CursorNote:
                    DrawCursor(drawingContext, shape.Voice, fill, box, area);
                    break;
                case OverlayKind.HoverNote:
                    // A faint round note head where a click would put the note.
                    drawingContext.PushOpacity(HoverNoteOpacity);
                    drawingContext.DrawEllipse(box, null, area.TopLeft + new Vector(area.Width / 2, area.Height / 2), area.Width / 2, area.Height / 2);
                    drawingContext.Pop();
                    break;
                case OverlayKind.PlayingNote:
                    drawingContext.PushOpacity(PlayingNoteOpacity);
                    drawingContext.DrawRectangle(playing, null, area);
                    drawingContext.Pop();
                    break;
                case OverlayKind.PlayLine:
                    drawingContext.DrawRectangle(playing, null, area);
                    break;
                case OverlayKind.PlayBar:
                    drawingContext.PushOpacity(PlayBarOpacity);
                    drawingContext.DrawRectangle(playing, null, area);
                    drawingContext.Pop();
                    drawingContext.DrawRectangle(null, new Pen(playing, OutlineThickness), area);
                    break;
                case OverlayKind.UnsureStaffNote:
                    var ring = area;
                    ring.Inflate(UnsureRingGrowth, UnsureRingGrowth);
                    drawingContext.PushOpacity(UnsureFillOpacity);
                    drawingContext.DrawEllipse(amber, null, ring.TopLeft + new Vector(ring.Width / 2, ring.Height / 2), ring.Width / 2, ring.Height / 2);
                    drawingContext.Pop();
                    drawingContext.DrawEllipse(null, dotted, ring.TopLeft + new Vector(ring.Width / 2, ring.Height / 2), ring.Width / 2, ring.Height / 2);
                    break;
                case OverlayKind.UnsureTabNote:
                    drawingContext.PushOpacity(UnsureFillOpacity);
                    drawingContext.DrawRectangle(amber, null, area);
                    drawingContext.Pop();
                    drawingContext.DrawRectangle(null, dotted, area);
                    break;
                case OverlayKind.OutOfRange:
                    // A note outside the track's pitch range: red box over the note head or fret.
                    drawingContext.PushOpacity(OutOfRangeFillOpacity);
                    drawingContext.DrawRectangle(critical, null, area);
                    drawingContext.Pop();
                    drawingContext.DrawRectangle(null, new Pen(critical, OutlineThickness), area);
                    break;
                case OverlayKind.Selected:
                    // A whole beat: a tinted column with an outline.
                    drawingContext.PushOpacity(SelectedBeatOpacity);
                    drawingContext.DrawRectangle(box, null, area);
                    drawingContext.Pop();
                    drawingContext.DrawRectangle(null, new Pen(box, OutlineThickness), area);
                    break;
                case OverlayKind.SelectedNote:
                    // One note: a stronger, slightly larger mark of its own, so it stands apart from a whole selected chord.
                    var head = area;
                    head.Inflate(SelectedNoteGrowth, SelectedNoteGrowth);
                    drawingContext.PushOpacity(SelectedNoteOpacity);
                    drawingContext.DrawRectangle(box, null, head);
                    drawingContext.Pop();
                    drawingContext.DrawRectangle(null, new Pen(box, CursorNoteThickness), head);
                    break;
                case OverlayKind.LoopBand:
                case OverlayKind.LoopBandFocused:
                    // One thin band in the accent blue over the bar numbers; a clicked band has a ring, so it shows that Esc clears the loop.
                    drawingContext.DrawRectangle(accent, null, area);
                    if (shape.Kind == OverlayKind.LoopBandFocused)
                    {
                        var ringArea = area;
                        ringArea.Inflate(LoopBandRingGrowth, LoopBandRingGrowth);
                        drawingContext.DrawRectangle(null, new Pen(accent, OutlineThickness), ringArea);
                    }

                    break;
                case OverlayKind.BarTooLongMark:
                case OverlayKind.BarTooShortMark:
                    DrawLengthMark(drawingContext, shape.Kind == OverlayKind.BarTooLongMark ? "+" : "-", critical, area);
                    break;
                case OverlayKind.MarkTip:
                    break; // only the tooltip
                case OverlayKind.MatchingNote:
                    drawingContext.DrawRectangle(null, new Pen(box, OutlineThickness), area);
                    break;
                default:
                    drawingContext.DrawRectangle(fill, new Pen(box, OutlineThickness), area);
                    break;
            }
        }
    }

    /// <summary>A bold "+" or "-" in the critical colour above a bar number (Check bar lengths); the shape's box also carries the tooltip.</summary>
    private void DrawLengthMark(DrawingContext drawingContext, string sign, Brush brush, Rect area)
    {
        var typeface = new Typeface(SystemFonts.MessageFontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var text = new FormattedText(sign, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection, typeface, LengthMarkFontSize, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawingContext.DrawRectangle(Brushes.Transparent, null, area);
        drawingContext.DrawText(text, new Point(area.X + ((area.Width - text.Width) / 2), area.Y + ((area.Height - text.Height) / 2)));
    }

    /// <summary>The cursor in the active voice's colour (voices 2 to 4); voice 1 uses the theme's fill and box colours.</summary>
    private static void DrawCursor(DrawingContext drawingContext, int voice, Brush fill, Brush? box, Rect area)
    {
        if (voice <= 0)
        {
            drawingContext.DrawRectangle(fill, box is null ? null : new Pen(box, CursorNoteThickness), area);
            return;
        }

        var voiceBrush = VoiceBrush(voice);
        drawingContext.PushOpacity(VoiceCursorFillOpacity);
        drawingContext.DrawRectangle(voiceBrush, null, area);
        drawingContext.Pop();
        if (box is not null)
        {
            drawingContext.DrawRectangle(null, new Pen(voiceBrush, CursorNoteThickness), area);
        }
    }

    /// <summary>The voice's colour of the score and the roll (<see cref="VoiceColours"/>), looked up at each drawing: the look can change.</summary>
    private static SolidColorBrush VoiceBrush(int voice)
    {
        var sheet = ((SolidColorBrush)Application.Current.Resources["ScoreSheetBrush"]).Color;
        bool isDarkSheet = VoiceColours.IsDarkSheet(new SkiaSharp.SKColor(sheet.R, sheet.G, sheet.B));
        var colour = VoiceColours.Of(voice, isDarkSheet)!.Value;
        return new SolidColorBrush(Color.FromRgb(colour.Red, colour.Green, colour.Blue));
    }

    private static Brush ResourceBrush(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;
}

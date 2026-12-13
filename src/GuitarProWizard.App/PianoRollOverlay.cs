using System.Windows;
using System.Windows.Media;
using GuitarProWizard.App.ViewModels;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App;

/// <summary>
/// The marks of a drag over the piano roll's picture: faint notes where the drag will put them, red marks on notes it will erase, and the
/// selection box. It draws plain rectangles from the values it is given, so a mouse move never paints the notes again. Colours are the score
/// colours of App.xaml, looked up at each drawing, so a Windows theme change shows at once.
/// </summary>
public sealed class PianoRollOverlay : FrameworkElement
{
    public static readonly DependencyProperty GhostsProperty = DependencyProperty.Register(
        nameof(Ghosts), typeof(IReadOnlyList<RollOverlayRect>), typeof(PianoRollOverlay),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BoxProperty = DependencyProperty.Register(
        nameof(Box), typeof(Rect?), typeof(PianoRollOverlay),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PlayMarksProperty = DependencyProperty.Register(
        nameof(PlayMarks), typeof(RollPlayMarks), typeof(PianoRollOverlay),
        new FrameworkPropertyMetadata(RollPlayMarks.None, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double GhostFillOpacity = 0.35;
    private const double LitNoteOpacity = 0.7;
    private const double BandOpacity = 0.12;
    private const double TimeBandOpacity = 0.18;
    private const double SelectedBarOpacity = 0.1;
    private const double UnsureFillOpacity = 0.22;
    private const double RecordedNoteOpacity = 0.45;
    private const double UnsureRingGrowth = 2;
    private const double LoopOffOpacity = 0.4;
    private const double FlagHeight = 10;
    private const double FlagWidth = 8;
    private const double MarkerSize = 6;
    private const double EraseFillOpacity = 0.5;
    private const double BoxFillOpacity = 0.15;
    private const double OutlineThickness = 1;

    public PianoRollOverlay()
    {
        // The marks take their colours from the theme at each drawing, so a switch of the look draws them again (FR-P01).
        Loaded += (_, _) => AppLook.ScoreColoursChanged += InvalidateVisual;
        Unloaded += (_, _) => AppLook.ScoreColoursChanged -= InvalidateVisual;
    }

    public IReadOnlyList<RollOverlayRect>? Ghosts
    {
        get => (IReadOnlyList<RollOverlayRect>?)GetValue(GhostsProperty);
        set => SetValue(GhostsProperty, value);
    }

    /// <summary>The selection box in the roll's DIPs, or null.</summary>
    public Rect? Box
    {
        get => (Rect?)GetValue(BoxProperty);
        set => SetValue(BoxProperty, value);
    }

    /// <summary>The play line, lit notes, time selection, loop flags and start marker, in the roll's DIPs.</summary>
    public RollPlayMarks PlayMarks
    {
        get => (RollPlayMarks)GetValue(PlayMarksProperty);
        set => SetValue(PlayMarksProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        Brush accent = ResourceBrush("ScoreCursorBoxBrush", Brushes.DodgerBlue);
        Brush critical = ResourceBrush("SystemFillColorCriticalBrush", Brushes.Red);
        DrawPlayMarks(drawingContext, ResourceBrush("ScorePlayingBrush", Brushes.OrangeRed), accent);
        foreach (var ghost in Ghosts ?? [])
        {
            Brush colour = ghost.IsErase ? critical : accent;
            drawingContext.PushOpacity(ghost.IsErase ? EraseFillOpacity : GhostFillOpacity);
            drawingContext.DrawRectangle(colour, null, ghost.Area);
            drawingContext.Pop();
            drawingContext.DrawRectangle(null, new Pen(colour, OutlineThickness), ghost.Area);
        }

        if (Box is { } box)
        {
            drawingContext.PushOpacity(BoxFillOpacity);
            drawingContext.DrawRectangle(accent, null, box);
            drawingContext.Pop();
            drawingContext.DrawRectangle(null, new Pen(accent, OutlineThickness), box);
        }
    }

    /// <summary>Under the drag marks: the time selection, the sounding bar, the lit notes, the play line, then the loop flags and the start marker on the ruler.</summary>
    private void DrawPlayMarks(DrawingContext drawingContext, Brush playing, Brush accent)
    {
        var marks = PlayMarks;
        foreach (var bar in marks.SelectedBars ?? [])
        {
            FillRect(drawingContext, accent, bar, SelectedBarOpacity);
        }

        FillRect(drawingContext, accent, marks.TimeBand, TimeBandOpacity);
        FillRect(drawingContext, playing, marks.Band, BandOpacity);
        foreach (var note in marks.LitNotes)
        {
            FillRect(drawingContext, playing, note, LitNoteOpacity);
        }

        DrawUnsureNotes(drawingContext, marks.UnsureNotes ?? []);
        DrawRecordedNotes(drawingContext, marks.RecordedNotes ?? []);
        FillRect(drawingContext, playing, marks.Line, 1);
        if (marks.Loop is { } loop)
        {
            drawingContext.PushOpacity(loop.IsOn ? 1 : LoopOffOpacity);
            DrawFlag(drawingContext, playing, loop.StartX, pointsRight: true);
            DrawFlag(drawingContext, playing, loop.EndX, pointsRight: false);
            drawingContext.Pop();
        }

        if (marks.StartMarkerX is { } markerX)
        {
            DrawMarker(drawingContext, playing, markerX);
        }
    }

    /// <summary>The notes the Audio add-on was unsure about: a faint amber fill and a dotted ring, as the score marks them (FR-L09).</summary>
    private void DrawUnsureNotes(DrawingContext drawingContext, IReadOnlyList<Rect> notes)
    {
        Brush amber = ResourceBrush("ScoreUnsureBrush", Brushes.Orange);
        var dotted = new Pen(amber, OutlineThickness) { DashStyle = DashStyles.Dot };
        foreach (var note in notes)
        {
            var ring = note;
            ring.Inflate(UnsureRingGrowth, UnsureRingGrowth);
            FillRect(drawingContext, amber, ring, UnsureFillOpacity);
            drawingContext.DrawRectangle(null, dotted, ring);
        }
    }

    /// <summary>The notes of the take being recorded (FR-N16): the record colour, faint, with an outline; the song itself does not change until the take ends.</summary>
    private void DrawRecordedNotes(DrawingContext drawingContext, IReadOnlyList<Rect> notes)
    {
        Brush recording = ResourceBrush("SystemFillColorCriticalBrush", Brushes.Red);
        var outline = new Pen(recording, OutlineThickness);
        foreach (var note in notes)
        {
            FillRect(drawingContext, recording, note, RecordedNoteOpacity);
            drawingContext.DrawRectangle(null, outline, note);
        }
    }

    private static void FillRect(DrawingContext drawingContext, Brush brush, Rect? area, double opacity)
    {
        if (area is not { } rect)
        {
            return;
        }

        drawingContext.PushOpacity(opacity);
        drawingContext.DrawRectangle(brush, null, rect);
        drawingContext.Pop();
    }

    /// <summary>A flag on the ruler: a pole at the loop's end and a pennant toward the inside of the loop; skipped when the x is outside the grid.</summary>
    private void DrawFlag(DrawingContext drawingContext, Brush brush, double x, bool pointsRight)
    {
        if (x < RollViewport.KeyColumnWidth || x > ActualWidth)
        {
            return;
        }

        double direction = pointsRight ? 1 : -1;
        var pennant = new StreamGeometry();
        using (var context = pennant.Open())
        {
            context.BeginFigure(new Point(x, 0), true, true);
            context.LineTo(new Point(x + (direction * FlagWidth), FlagHeight / 2), true, false);
            context.LineTo(new Point(x, FlagHeight), true, false);
        }

        pennant.Freeze();
        drawingContext.DrawGeometry(brush, null, pennant);
        drawingContext.DrawLine(new Pen(brush, OutlineThickness), new Point(x, 0), new Point(x, RollViewport.RulerHeight));
    }

    /// <summary>A small triangle on the bottom edge of the ruler where playing would start.</summary>
    private static void DrawMarker(DrawingContext drawingContext, Brush brush, double x)
    {
        double bottom = RollViewport.RulerHeight;
        var triangle = new StreamGeometry();
        using (var context = triangle.Open())
        {
            context.BeginFigure(new Point(x - MarkerSize, bottom - MarkerSize), true, true);
            context.LineTo(new Point(x + MarkerSize, bottom - MarkerSize), true, false);
            context.LineTo(new Point(x, bottom), true, false);
        }

        triangle.Freeze();
        drawingContext.DrawGeometry(brush, null, triangle);
    }

    private Brush ResourceBrush(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;
}

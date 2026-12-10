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

    /// <summary>The shapes in the window's pixels (the music picture's own pixels).</summary>
    public IReadOnlyList<OverlayShape>? Shapes
    {
        get => (IReadOnlyList<OverlayShape>?)GetValue(ShapesProperty);
        set => SetValue(ShapesProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Shapes is null)
        {
            return;
        }

        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Brush fill = ResourceBrush("ScoreCursorFillBrush", Brushes.Transparent);
        Brush box = ResourceBrush("ScoreCursorBoxBrush", Brushes.DodgerBlue);
        Brush playing = ResourceBrush("ScorePlayingBrush", Brushes.DodgerBlue);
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
                    drawingContext.DrawRectangle(fill, null, area);
                    break;
                case OverlayKind.CursorNote:
                    drawingContext.DrawRectangle(fill, new Pen(box, CursorNoteThickness), area);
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
                case OverlayKind.MatchingNote:
                    drawingContext.DrawRectangle(null, new Pen(box, OutlineThickness), area);
                    break;
                default:
                    drawingContext.DrawRectangle(fill, new Pen(box, OutlineThickness), area);
                    break;
            }
        }
    }

    private static Brush ResourceBrush(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;
}

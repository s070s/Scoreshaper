using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Layout;

namespace GuitarProWizard.App;

/// <summary>
/// The fretboard pane of the Editor: the strings and frets of the track (Fretboard is its model), the notes under the cursor, and the scale and chord
/// marks (PaneHighlight). It only draws, and says which spot a click hit (<see cref="SpotClicked"/>); the model works out the cell under the point.
/// Colours are the score colours of App.xaml, looked up at each drawing, so a Windows theme change shows at once.
/// </summary>
public sealed class FretboardControl : FrameworkElement
{
    public static readonly DependencyProperty BoardProperty = DependencyProperty.Register(
        nameof(Board), typeof(Fretboard), typeof(FretboardControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty NotesProperty = DependencyProperty.Register(
        nameof(Notes), typeof(IReadOnlyList<FretSpot>), typeof(FretboardControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HighlightProperty = DependencyProperty.Register(
        nameof(Highlight), typeof(PaneHighlight), typeof(FretboardControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FretsProperty = DependencyProperty.Register(
        nameof(Frets), typeof(FretRange), typeof(FretboardControl), new FrameworkPropertyMetadata(FretRange.All, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double RowHeight = WindowLayout.FretboardStringRowHeight;
    private const double LabelWidth = 28;
    private const double NumberRowHeight = WindowLayout.FretboardNumberRowHeight;
    private const double LabelSize = 12;
    private const double NoteRadius = 10;
    private const double NoteThickness = 2;
    private const double StringThickness = 1.2;
    private const double FretThickness = 1;
    private const double NutThickness = 4;
    private const double LineOpacity = 0.6;
    private const double NumberOpacity = 0.7;
    private static readonly int[] NumberedFrets = [3, 5, 7, 9, 12, 15, 17, 19, 21, 24, 27, 30];

    /// <summary>A click on the board: the spot it hit.</summary>
    public event Action<FretSpot>? SpotClicked;

    public FretboardControl() => SameSpotMouse.Listen<FretSpot>(this, SpotUnder, spot => SpotClicked?.Invoke(spot));

    public Fretboard? Board
    {
        get => (Fretboard?)GetValue(BoardProperty);
        set => SetValue(BoardProperty, value);
    }

    /// <summary>The notes of the beat under the cursor.</summary>
    public IReadOnlyList<FretSpot>? Notes
    {
        get => (IReadOnlyList<FretSpot>?)GetValue(NotesProperty);
        set => SetValue(NotesProperty, value);
    }

    public PaneHighlight? Highlight
    {
        get => (PaneHighlight?)GetValue(HighlightProperty);
        set => SetValue(HighlightProperty, value);
    }

    /// <summary>The frets the scale and chord marks are drawn on (the notes under the cursor are always drawn).</summary>
    public FretRange Frets
    {
        get => (FretRange)GetValue(FretsProperty);
        set => SetValue(FretsProperty, value);
    }

    private double GridWidth => Math.Max(0, ActualWidth - LabelWidth);

    private double GridHeight => (Board?.StringCount ?? 0) * RowHeight;

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, Board is null ? 0 : GridHeight + NumberRowHeight);

    protected override AutomationPeer OnCreateAutomationPeer() => new DrawnElementPeer(this, AutomationControlType.Custom);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Board is not { } board)
        {
            return;
        }

        Brush ink = PaneDrawing.Resource("ScoreNoteBrush", Brushes.Black);
        Brush line = PaneDrawing.Resource("ScoreStaffLineBrush", Brushes.Gray);
        double width = GridWidth;
        double height = GridHeight;
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, height + NumberRowHeight));
        DrawLines(drawingContext, board, line, width, height);
        var filledSpots = DrawMarks(drawingContext, board, width, height);
        DrawNotes(drawingContext, board, ink, filledSpots, width, height);
        for (int stringNumber = 1; stringNumber <= board.StringCount; stringNumber++)
        {
            var (_, y) = board.CentreOf(new FretSpot(stringNumber, 0), width, height);
            PaneDrawing.DrawText(drawingContext, this, board.StringName(stringNumber), ink, LabelSize, new Point(LabelWidth / 2, y));
        }

        drawingContext.PushOpacity(NumberOpacity);
        foreach (int fret in NumberedFrets.Where(fret => fret <= board.ShownFrets))
        {
            var (x, _) = board.CentreOf(new FretSpot(1, fret), width, height);
            PaneDrawing.DrawText(drawingContext, this, fret.ToString(CultureInfo.InvariantCulture), ink, LabelSize, new Point(LabelWidth + x, height + (NumberRowHeight / 2)));
        }

        drawingContext.Pop();
    }

    private void DrawLines(DrawingContext drawingContext, Fretboard board, Brush line, double width, double height)
    {
        drawingContext.PushOpacity(LineOpacity);
        for (int stringNumber = 1; stringNumber <= board.StringCount; stringNumber++)
        {
            var (_, y) = board.CentreOf(new FretSpot(stringNumber, 0), width, height);
            drawingContext.DrawLine(new Pen(line, StringThickness), new Point(LabelWidth, y), new Point(LabelWidth + width, y));
        }

        double cellWidth = width / board.ColumnCount;
        for (int fret = 0; fret <= board.ShownFrets; fret++)
        {
            double x = LabelWidth + ((fret + 1) * cellWidth);
            drawingContext.DrawLine(new Pen(line, fret == 0 ? NutThickness : FretThickness), new Point(x, 0), new Point(x, height));
        }

        drawingContext.Pop();
    }

    // Returns the spots under the cursor that got a filled mark: their fret numbers are written in the sheet's colour.
    private HashSet<FretSpot> DrawMarks(DrawingContext drawingContext, Fretboard board, double width, double height)
    {
        var filledSpots = new HashSet<FretSpot>();
        if (Highlight is not { } highlight)
        {
            return filledSpots;
        }

        foreach (var (spot, mark) in board.MarksIn(highlight, Frets))
        {
            var (x, y) = board.CentreOf(spot, width, height);
            double radius = PaneDrawing.DotRadius;
            if (PaneDrawing.IsFilled(mark) && Notes?.Contains(spot) == true)
            {
                radius = PaneDrawing.PlayedDotRadius;
                filledSpots.Add(spot);
            }

            PaneDrawing.DrawMark(drawingContext, mark, new Point(LabelWidth + x, y), radius);
        }

        return filledSpots;
    }

    private void DrawNotes(DrawingContext drawingContext, Fretboard board, Brush ink, HashSet<FretSpot> filledSpots, double width, double height)
    {
        Brush sheet = PaneDrawing.Resource("ScoreSheetBrush", Brushes.White);
        foreach (var spot in Notes ?? [])
        {
            var (x, y) = board.CentreOf(spot, width, height);
            var middle = new Point(LabelWidth + x, y);
            drawingContext.DrawEllipse(Brushes.Transparent, new Pen(ink, NoteThickness), middle, NoteRadius, NoteRadius);
            Brush numberBrush = filledSpots.Contains(spot) ? sheet : ink;
            PaneDrawing.DrawText(drawingContext, this, spot.Fret.ToString(CultureInfo.InvariantCulture), numberBrush, LabelSize, middle);
        }
    }

    private FretSpot? SpotUnder(Point point) => Board?.SpotAt(point.X - LabelWidth, point.Y, GridWidth, GridHeight);
}

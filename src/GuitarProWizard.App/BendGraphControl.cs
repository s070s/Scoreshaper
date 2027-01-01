using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The bend graph: Guitar Pro's grid (12 steps across the note, a quarter tone up each line, a line stronger at every whole tone; on a large grid the whole tones only), the curve and its points. It only draws and
/// turns the mouse into the graph's own units (<see cref="BendGraphEditor"/> does the rest and says when the curve changed). The height range comes from the graph, so the
/// whammy bar can use it with heights below zero. Colours are the theme brushes of App.xaml, looked up at each drawing, so a theme change shows at once.
/// </summary>
public sealed class BendGraphControl : FrameworkElement
{
    private const double GraphHeight = 190;
    private const double LeftMargin = 34;
    private const double RightMargin = 10;
    private const double TopMargin = 10;
    private const double BottomMargin = 8;
    private const double PointRadius = 6;
    private const double GrabReach = 9;
    private const double LineReach = 7;
    private const double CurveThickness = 2.5;
    private const double MinorLineOpacity = 0.35;
    private const double LabelSize = 12;
    private const int QuartersPerTone = 4;
    private const int FallbackWidth = 340;
    private const string KeyHelp = "Keys: Left and Right choose a point, Up and Down change its height, Ctrl+Left and Ctrl+Right its time, Space adds a point, Delete removes it.";

    private readonly BendGraphEditor editor;

    public BendGraphControl(BendGraphEditor editor)
    {
        this.editor = editor;
        editor.Changed += InvalidateVisual;
        Focusable = true;
        // So that the tool window does not scroll with a finger that pulls a point up (OnManipulationStarting).
        IsManipulationEnabled = true;
        SetResourceReference(FocusVisualStyleProperty, "ListFocus");
        ToolTip = "Drag a point to move it. Click the line to add a point. Right-click a point to delete it.\n" + KeyHelp;
        // Above the graph: a sentence at the mouse would cover the curve while a point is aimed at.
        System.Windows.Controls.ToolTipService.SetPlacement(this, System.Windows.Controls.Primitives.PlacementMode.Top);
        System.Windows.Automation.AutomationProperties.SetName(this, "Bend graph");
        System.Windows.Automation.AutomationProperties.SetHelpText(this, KeyHelp);
    }

    /// <summary>The sentence about the point the keyboard is on, or why a key did nothing.</summary>
    public event Action<string>? Said;

    private double PlotWidth => Math.Max(1, ActualWidth - LeftMargin - RightMargin);

    private double PlotHeight => Math.Max(1, ActualHeight - TopMargin - BottomMargin);

    protected override Size MeasureOverride(Size availableSize) => new(double.IsInfinity(availableSize.Width) ? FallbackWidth : availableSize.Width, GraphHeight);

    protected override AutomationPeer OnCreateAutomationPeer() => new DrawnElementPeer(this, AutomationControlType.Custom);

    /// <summary>The place of a point on the screen (up the grid is up the screen).</summary>
    private Point ScreenOf((int Offset, int Value) point)
    {
        var (x, y) = editor.UnitOf(point);
        return new Point(LeftMargin + (x * PlotWidth), TopMargin + ((1 - y) * PlotHeight));
    }

    /// <summary>The place on the graph (0 to 1 across, 0 to 1 up) of a place on the screen.</summary>
    private (double X, double Y) UnitOf(Point screen) => ((screen.X - LeftMargin) / PlotWidth, 1 - ((screen.Y - TopMargin) / PlotHeight));

    protected override void OnRender(DrawingContext drawingContext)
    {
        Brush text = PaneDrawing.Resource("TextFillColorSecondaryBrush", Brushes.Gray);
        Brush line = PaneDrawing.Resource("CardStrokeColorDefaultBrush", Brushes.LightGray);
        Brush strongLine = PaneDrawing.Resource("ControlStrongStrokeColorDefaultBrush", Brushes.Gray);
        Brush accent = PaneDrawing.Resource("AccentFillColorDefaultBrush", Brushes.DodgerBlue);
        Brush ink = PaneDrawing.Resource("TextFillColorPrimaryBrush", Brushes.Black);
        Brush surface = PaneDrawing.Resource("ControlFillColorDefaultBrush", Brushes.White);
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        DrawGrid(drawingContext, text, line, strongLine);
        var points = editor.Graph.Points.Select(ScreenOf).ToList();
        // A move that starts late or ends early holds its first and last height to the edges of the note.
        drawingContext.DrawLine(new Pen(accent, CurveThickness), new Point(LeftMargin, points[0].Y), points[0]);
        drawingContext.DrawLine(new Pen(accent, CurveThickness), points[^1], new Point(LeftMargin + PlotWidth, points[^1].Y));
        for (int index = 1; index < points.Count; index++)
        {
            drawingContext.DrawLine(new Pen(accent, CurveThickness), points[index - 1], points[index]);
        }

        for (int index = 0; index < points.Count; index++)
        {
            bool isMarked = index == editor.Grabbed || (IsKeyboardFocused && index == editor.Chosen);
            drawingContext.DrawEllipse(isMarked ? accent : surface, new Pen(isMarked ? ink : accent, CurveThickness), points[index], PointRadius, PointRadius);
        }
    }

    /// <summary>A vertical line at each of the 12 time steps and a horizontal line at each quarter tone; the whole tones are stronger and named in tones at the left.</summary>
    private void DrawGrid(DrawingContext drawingContext, Brush text, Brush line, Brush strongLine)
    {
        var graph = editor.Graph;
        for (int step = 0; step <= BendGraph.TimeSteps; step++)
        {
            double x = LeftMargin + (PlotWidth * step / BendGraph.TimeSteps);
            drawingContext.PushOpacity(MinorLineOpacity);
            drawingContext.DrawLine(new Pen(line, 1), new Point(x, TopMargin), new Point(x, TopMargin + PlotHeight));
            drawingContext.Pop();
        }

        for (int quarters = graph.Lowest; quarters <= graph.Highest; quarters++)
        {
            double y = TopMargin + (PlotHeight * (graph.Highest - quarters) / (graph.Highest - graph.Lowest));
            bool isWholeTone = quarters % QuartersPerTone == 0;
            if (!isWholeTone && !graph.DrawsQuarterLines)
            {
                continue;
            }

            drawingContext.PushOpacity(isWholeTone ? 1 : MinorLineOpacity);
            drawingContext.DrawLine(new Pen(isWholeTone ? strongLine : line, 1), new Point(LeftMargin, y), new Point(LeftMargin + PlotWidth, y));
            drawingContext.Pop();
            if (isWholeTone)
            {
                PaneDrawing.DrawText(drawingContext, this, (quarters / QuartersPerTone).ToString(CultureInfo.InvariantCulture), text, LabelSize, new Point(LeftMargin / 2, y));
            }
        }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
        Said?.Invoke(editor.ChosenText);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Step(e.Key, Keyboard.Modifiers) is not { } sentence)
        {
            return;
        }

        e.Handled = true;
        InvalidateVisual();
        Said?.Invoke(sentence);
    }

    /// <summary>What a key does on the graph (<see cref="BendGraphEditor"/>), as the sentence to say; null for a key the window keeps.</summary>
    private string? Step(Key key, ModifierKeys modifiers)
    {
        if (modifiers == ModifierKeys.Control)
        {
            return key switch { Key.Left => editor.ShiftChosen(-1), Key.Right => editor.ShiftChosen(1), _ => null };
        }

        if (modifiers != ModifierKeys.None)
        {
            return null;
        }

        return key switch
        {
            Key.Left => editor.Choose(-1),
            Key.Right => editor.Choose(1),
            Key.Up => editor.RaiseChosen(1),
            Key.Down => editor.RaiseChosen(-1),
            Key.Space => editor.AddAfterChosen(),
            Key.Delete => editor.DeleteChosen(),
            _ => null,
        };
    }

    /// <summary>A finger works on the graph as the mouse does.</summary>
    protected override void OnManipulationStarting(ManipulationStartingEventArgs e)
    {
        base.OnManipulationStarting(e);
        e.Cancel();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        var (x, y) = UnitOf(e.GetPosition(this));
        if (editor.Press(x, y, GrabReach / PlotWidth, GrabReach / PlotHeight, LineReach / PlotHeight))
        {
            CaptureMouse();
        }

        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured)
        {
            var (x, y) = UnitOf(e.GetPosition(this));
            editor.Drag(x, y);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        // Raises LostMouseCapture, which ends the drag.
        ReleaseMouseCapture();
    }

    // Also when another program, the lock screen or a menu takes the mouse: no point stays marked as held.
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        editor.Release();
        InvalidateVisual();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        var (x, y) = UnitOf(e.GetPosition(this));
        // A point deleted while it is dragged ends the drag.
        if (editor.Delete(x, y, GrabReach / PlotWidth, GrabReach / PlotHeight) && IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        e.Handled = true;
    }
}

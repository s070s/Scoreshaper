using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The keyboard of the fretboard pane: the white and black keys of the track's range (PianoKeyboard is its model), the keys of the notes under the
/// cursor, and the scale and chord marks (PaneHighlight). It only draws, and says which pitch a click hit (<see cref="KeyClicked"/>).
/// Colours are the score colours of App.xaml, looked up at each drawing, so a Windows theme change shows at once.
/// </summary>
public sealed class PianoControl : FrameworkElement
{
    public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(
        nameof(Layout), typeof(PianoKeyboard), typeof(PianoControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PitchesProperty = DependencyProperty.Register(
        nameof(Pitches), typeof(IReadOnlyList<int>), typeof(PianoControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HighlightProperty = DependencyProperty.Register(
        nameof(Highlight), typeof(PaneHighlight), typeof(PianoControl), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double KeyboardHeight = 72;
    private const double OutlineThickness = 1;
    private const double LineOpacity = 0.6;
    private const double PlayedOpacity = 0.45;
    private const double MarkInset = 10;

    /// <summary>A click on the keyboard: the pitch of the key it hit.</summary>
    public event Action<int>? KeyClicked;

    public PianoKeyboard? Layout
    {
        get => (PianoKeyboard?)GetValue(LayoutProperty);
        set => SetValue(LayoutProperty, value);
    }

    /// <summary>The sounding pitches of the beat under the cursor.</summary>
    public IReadOnlyList<int>? Pitches
    {
        get => (IReadOnlyList<int>?)GetValue(PitchesProperty);
        set => SetValue(PitchesProperty, value);
    }

    public PaneHighlight? Highlight
    {
        get => (PaneHighlight?)GetValue(HighlightProperty);
        set => SetValue(HighlightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, Layout is null ? 0 : KeyboardHeight);

    protected override AutomationPeer OnCreateAutomationPeer() => new DrawnElementPeer(this, AutomationControlType.Custom);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Layout is not { } keyboard)
        {
            return;
        }

        Brush ink = PaneDrawing.Resource("ScoreNoteBrush", Brushes.Black);
        Brush line = PaneDrawing.Resource("ScoreStaffLineBrush", Brushes.Gray);
        Brush played = PaneDrawing.Resource("ScoreCursorBoxBrush", Brushes.DodgerBlue);
        var outline = new Pen(line, OutlineThickness);
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, KeyboardHeight));

        // The white keys first, then the black keys over them.
        foreach (var key in keyboard.Keys.OrderBy(key => key.IsBlack))
        {
            var area = keyboard.RectangleOf(key, ActualWidth, KeyboardHeight);
            var rectangle = new Rect(area.X, area.Y, area.Width, area.Height);
            drawingContext.PushOpacity(key.IsBlack ? 1 : LineOpacity);
            drawingContext.DrawRectangle(key.IsBlack ? ink : null, outline, rectangle);
            drawingContext.Pop();
            if (Pitches?.Contains(key.Pitch) == true)
            {
                drawingContext.PushOpacity(PlayedOpacity);
                drawingContext.DrawRectangle(played, null, rectangle);
                drawingContext.Pop();
            }

            var mark = Highlight?.MarkOf(key.Pitch) ?? PaneMark.None;
            PaneDrawing.DrawMark(drawingContext, mark, new Point(area.X + (area.Width / 2), area.Y + area.Height - MarkInset));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (Layout is not { } keyboard)
        {
            return;
        }

        var point = e.GetPosition(this);
        if (keyboard.KeyAt(point.X, point.Y, ActualWidth, KeyboardHeight) is { } key)
        {
            KeyClicked?.Invoke(key.Pitch);
            e.Handled = true;
        }
    }
}

using System.Windows;
using System.Windows.Media;
using GuitarProWizard.App.ViewModels;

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

    private const double GhostFillOpacity = 0.35;
    private const double EraseFillOpacity = 0.5;
    private const double BoxFillOpacity = 0.15;
    private const double OutlineThickness = 1;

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

    protected override void OnRender(DrawingContext drawingContext)
    {
        Brush accent = ResourceBrush("ScoreCursorBoxBrush", Brushes.DodgerBlue);
        Brush critical = ResourceBrush("SystemFillColorCriticalBrush", Brushes.Red);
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

    private Brush ResourceBrush(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;
}

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>What the fretboard and the keyboard controls share: the theme brushes, text, and the dot that marks a scale or chord note.</summary>
internal static class PaneDrawing
{
    private const double DotRadius = 6;
    private const double RootRingThickness = 2;
    private const double ScaleRingThickness = 1.5;

    public static Brush Resource(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;

    /// <summary>Draws the text with its middle at the point.</summary>
    public static void DrawText(DrawingContext drawingContext, FrameworkElement owner, string text, Brush brush, double size, Point middle)
    {
        var typeface = new Typeface(System.Windows.Documents.TextElement.GetFontFamily(owner), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush, VisualTreeHelper.GetDpi(owner).PixelsPerDip);
        drawingContext.DrawText(formatted, new Point(middle.X - (formatted.Width / 2), middle.Y - (formatted.Height / 2)));
    }

    /// <summary>The dot of a scale note (a ring), the scale's root (filled), a chord tone (filled in the success colour) or the chord's root (the same, with a ring). Nothing for no mark.</summary>
    public static void DrawMark(DrawingContext drawingContext, PaneMark mark, Point middle)
    {
        if (mark == PaneMark.None)
        {
            return;
        }

        Brush accent = Resource("AccentFillColorDefaultBrush", Brushes.DodgerBlue);
        Brush success = Resource("SystemFillColorSuccessBrush", Brushes.SeaGreen);
        Brush text = Resource("TextFillColorPrimaryBrush", Brushes.Black);
        switch (mark)
        {
            case PaneMark.Scale:
                drawingContext.DrawEllipse(null, new Pen(accent, ScaleRingThickness), middle, DotRadius, DotRadius);
                break;
            case PaneMark.ScaleRoot:
                drawingContext.DrawEllipse(accent, null, middle, DotRadius, DotRadius);
                break;
            case PaneMark.Chord:
                drawingContext.DrawEllipse(success, null, middle, DotRadius, DotRadius);
                break;
            case PaneMark.ChordRoot:
                drawingContext.DrawEllipse(success, new Pen(text, RootRingThickness), middle, DotRadius, DotRadius);
                break;
        }
    }
}

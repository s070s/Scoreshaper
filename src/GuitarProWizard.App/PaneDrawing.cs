using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>What the fretboard and the keyboard controls share: the theme brushes, text, and the dot that marks a scale or chord note.</summary>
internal static class PaneDrawing
{
    public const double DotRadius = 6;

    /// <summary>The filled mark under a played note of the fretboard, wide enough to carry the fret number.</summary>
    public const double PlayedDotRadius = 9;

    private const double KeyDiscRadius = 8;
    private const double RootGapThickness = 2;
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

    /// <summary>Whether the mark is a filled dot; a scale note's mark is only a ring.</summary>
    public static bool IsFilled(PaneMark mark) => mark is PaneMark.ScaleRoot or PaneMark.Chord or PaneMark.ChordRoot;

    /// <summary>A disc in the sheet's colour under a mark that lies on a dark ground (a black or a played key), so the mark stands out.</summary>
    public static void DrawDisc(DrawingContext drawingContext, PaneMark mark, Point middle)
    {
        if (mark == PaneMark.None)
        {
            return;
        }

        // The root's disc reaches past its ring, which has the text colour and would not show on a black key.
        double radius = mark == PaneMark.ChordRoot ? DotRadius + RootGapThickness + RootRingThickness + 1 : KeyDiscRadius;
        drawingContext.DrawEllipse(Resource("ScoreSheetBrush", Brushes.White), null, middle, radius, radius);
    }

    /// <summary>The dot of a scale note (a ring), the scale's root (filled), a chord tone (filled in the success colour) or the chord's root (the same, with a ring). Nothing for no mark.</summary>
    public static void DrawMark(DrawingContext drawingContext, PaneMark mark, Point middle, double radius = DotRadius)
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
                drawingContext.DrawEllipse(null, new Pen(accent, ScaleRingThickness), middle, radius, radius);
                break;
            case PaneMark.ScaleRoot:
                drawingContext.DrawEllipse(accent, null, middle, radius, radius);
                break;
            case PaneMark.Chord:
                drawingContext.DrawEllipse(success, null, middle, radius, radius);
                break;
            case PaneMark.ChordRoot:
                drawingContext.DrawEllipse(success, null, middle, radius, radius);
                DrawRootRing(drawingContext, text, middle, radius);
                break;
        }
    }

    // A gap in the sheet's colour keeps the ring apart from the dot, so the root is told by its shape, not by colour.
    private static void DrawRootRing(DrawingContext drawingContext, Brush text, Point middle, double dotRadius)
    {
        var gap = new Pen(Resource("ScoreSheetBrush", Brushes.White), RootGapThickness);
        double gapRadius = dotRadius + (RootGapThickness / 2);
        drawingContext.DrawEllipse(null, gap, middle, gapRadius, gapRadius);
        double ringRadius = dotRadius + RootGapThickness + (RootRingThickness / 2);
        drawingContext.DrawEllipse(null, new Pen(text, RootRingThickness), middle, ringRadius, ringRadius);
    }
}

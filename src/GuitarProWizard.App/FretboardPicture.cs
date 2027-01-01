using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GuitarProWizard.App;

/// <summary>
/// The Copy picture button of the Fretboard pane: a click draws the fretboard as it stands (strings, frets, numbers, scale, chord and cursor notes)
/// on the score's page colour, at twice the size, and puts it on the clipboard.
/// </summary>
public static class FretboardPicture
{
    private const int Scale = 2;
    private const double DotsPerInch = 96;
    private const string ButtonWords = "Copy picture";

    public static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached(
        "Of", typeof(FretboardControl), typeof(FretboardPicture), new PropertyMetadata(null, OnOfChanged));

    public static FretboardControl? GetOf(Button button) => (FretboardControl?)button.GetValue(OfProperty);

    public static void SetOf(Button button, FretboardControl? board) => button.SetValue(OfProperty, board);

    private static void OnOfChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        var button = (Button)sender;
        button.Click -= Copy;
        button.Click += Copy;
        // "Copied" is about the picture of that moment, so the button offers a new one when it is left.
        button.MouseLeave -= OfferAgain;
        button.MouseLeave += OfferAgain;
        button.LostFocus -= OfferAgain;
        button.LostFocus += OfferAgain;
    }

    private static void OfferAgain(object sender, RoutedEventArgs eventArgs) => ((Button)sender).Content = ButtonWords;

    private static void Copy(object sender, RoutedEventArgs eventArgs)
    {
        var button = (Button)sender;
        if (GetOf(button) is { ActualWidth: > 0, ActualHeight: > 0 } board)
        {
            Dialogs.CopyPicture(Draw(board), button);
        }
    }

    private static RenderTargetBitmap Draw(FretboardControl board)
    {
        var area = new Rect(0, 0, board.ActualWidth, board.ActualHeight);
        var picture = new DrawingVisual();
        using (DrawingContext drawingContext = picture.RenderOpen())
        {
            drawingContext.DrawRectangle(PaneDrawing.Resource("ScoreSheetBrush", Brushes.White), null, area);
            var drawn = new VisualBrush(board) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = area };
            drawingContext.DrawRectangle(drawn, null, area);
        }

        int width = (int)Math.Ceiling(area.Width * Scale);
        int height = (int)Math.Ceiling(area.Height * Scale);
        var bitmap = new RenderTargetBitmap(width, height, DotsPerInch * Scale, DotsPerInch * Scale, PixelFormats.Pbgra32);
        bitmap.Render(picture);
        return bitmap;
    }
}

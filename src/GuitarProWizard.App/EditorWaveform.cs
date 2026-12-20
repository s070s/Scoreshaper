using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App;

/// <summary>
/// The thin strip under the Editor's overview that shows the waveform of the audio file the song plays along with. It has the overview's columns: bar by bar over the same
/// width, each bar from the time it is played (BarStarts) to the time the next one is, so the bar lines of the two strips are one above the other and the strip follows the
/// score's bars as the overview does. Each pixel column is the loudest sample of the file's time it covers, the offset taken into account. Colours are the score colours of
/// App.xaml, looked up at each drawing, so a Windows theme change shows at once.
/// </summary>
public sealed class EditorWaveform : FrameworkElement
{
    public static readonly DependencyProperty PeaksProperty = DependencyProperty.Register(
        nameof(Peaks), typeof(IReadOnlyList<float>), typeof(EditorWaveform), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The time in seconds at which each bar is first played, then the end of the last bar.</summary>
    public static readonly DependencyProperty BarStartsProperty = DependencyProperty.Register(
        nameof(BarStarts), typeof(IReadOnlyList<double>), typeof(EditorWaveform), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OffsetSecondsProperty = DependencyProperty.Register(
        nameof(OffsetSeconds), typeof(double), typeof(EditorWaveform), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double StripHeight = 28;
    private const double WaveOpacity = 0.6;
    private const double BarLineOpacity = 0.25;
    private const double SmallestBarWidth = 3;
    private const double QuietLevel = 0.01;

    public IReadOnlyList<float>? Peaks
    {
        get => (IReadOnlyList<float>?)GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    public IReadOnlyList<double>? BarStarts
    {
        get => (IReadOnlyList<double>?)GetValue(BarStartsProperty);
        set => SetValue(BarStartsProperty, value);
    }

    public double OffsetSeconds
    {
        get => (double)GetValue(OffsetSecondsProperty);
        set => SetValue(OffsetSecondsProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, StripHeight);

    protected override AutomationPeer OnCreateAutomationPeer() => new DrawnElementPeer(this, AutomationControlType.Image);

    protected override void OnRender(DrawingContext drawingContext)
    {
        AutomationProperties.SetItemStatus(this, Peaks is { Count: > 0 } ? "Waveform of the audio file" : "");
        Brush wave = ResourceBrush("ScoreNoteBrush", Brushes.Black);
        Brush line = ResourceBrush("ScoreStaffLineBrush", Brushes.Gray);
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, StripHeight));
        if (Peaks is not { Count: > 0 } peaks || BarStarts is not { Count: > 1 } starts || ActualWidth < 1)
        {
            return;
        }

        int bars = starts.Count - 1;
        double unit = ActualWidth / bars;
        if (unit >= SmallestBarWidth)
        {
            drawingContext.PushOpacity(BarLineOpacity);
            for (int bar = 0; bar < bars; bar++)
            {
                drawingContext.DrawRectangle(line, null, new Rect(bar * unit, 0, 1, StripHeight));
            }

            drawingContext.Pop();
        }

        drawingContext.PushOpacity(WaveOpacity);
        double middle = StripHeight / 2;
        for (double x = 0; x < ActualWidth; x++)
        {
            float level = LevelAt(peaks, starts, x, unit);
            if (level >= QuietLevel)
            {
                double height = Math.Max(1, level * StripHeight);
                drawingContext.DrawRectangle(wave, null, new Rect(x, middle - (height / 2), 1, height));
            }
        }

        drawingContext.Pop();
    }

    /// <summary>The loudest sample of the file's time that the pixel column at x covers: its place in its bar gives a time of the song, less the offset a time of the file.</summary>
    private float LevelAt(IReadOnlyList<float> peaks, IReadOnlyList<double> starts, double x, double unit)
    {
        int bar = Math.Min(starts.Count - 2, (int)(x / unit));
        double barSeconds = starts[bar + 1] - starts[bar];
        double songFrom = starts[bar] + (((x / unit) - bar) * barSeconds);
        double songTo = songFrom + (barSeconds / unit);
        return BackingWaveform.PeakBetween(peaks, songFrom - OffsetSeconds, songTo - OffsetSeconds);
    }

    private static Brush ResourceBrush(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;
}

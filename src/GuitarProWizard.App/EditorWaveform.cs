using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App;

/// <summary>
/// The thin strip under the Editor's overview that shows the waveform of the audio file the song plays along with. It has the overview's columns: bar by bar over the same
/// width, each bar from its start to its end the first time it is played (BarTimes), so the bar lines of the two strips are one above the other and the strip follows the
/// score's bars as the overview does. A bar that is never played stays empty. Each pixel column is the loudest sample of the file's time it covers, the offset taken into account. Colours are the score colours of
/// App.xaml, looked up at each drawing, so a Windows theme change shows at once.
/// </summary>
public sealed class EditorWaveform : FrameworkElement
{
    public static readonly DependencyProperty PeaksProperty = DependencyProperty.Register(
        nameof(Peaks), typeof(IReadOnlyList<float>), typeof(EditorWaveform),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnPeaksChanged));

    /// <summary>For each written bar the start and end of its first time, in seconds; null for a bar that is never played.</summary>
    public static readonly DependencyProperty BarTimesProperty = DependencyProperty.Register(
        nameof(BarTimes), typeof(IReadOnlyList<(double Start, double End)?>), typeof(EditorWaveform), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OffsetSecondsProperty = DependencyProperty.Register(
        nameof(OffsetSeconds), typeof(double), typeof(EditorWaveform), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double StripHeight = 28;
    private const double WaveOpacity = 0.6;
    private const double BarLineOpacity = 0.25;
    private const double SmallestBarWidth = 3;
    private const double QuietLevel = 0.01;

    // Worked out once for a file, not at every drawing.
    private float[] heights = [];

    public IReadOnlyList<float>? Peaks
    {
        get => (IReadOnlyList<float>?)GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    public IReadOnlyList<(double Start, double End)?>? BarTimes
    {
        get => (IReadOnlyList<(double Start, double End)?>?)GetValue(BarTimesProperty);
        set => SetValue(BarTimesProperty, value);
    }

    public double OffsetSeconds
    {
        get => (double)GetValue(OffsetSecondsProperty);
        set => SetValue(OffsetSecondsProperty, value);
    }

    private static void OnPeaksChanged(DependencyObject element, DependencyPropertyChangedEventArgs change) =>
        ((EditorWaveform)element).heights = BackingWaveform.Heights(change.NewValue as IReadOnlyList<float> ?? []);

    protected override Size MeasureOverride(Size availableSize) => new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, StripHeight);

    protected override AutomationPeer OnCreateAutomationPeer() => new DrawnElementPeer(this, AutomationControlType.Image);

    protected override void OnRender(DrawingContext drawingContext)
    {
        AutomationProperties.SetItemStatus(this, Peaks is { Count: > 0 } ? "Waveform of the audio file" : "");
        Brush wave = ResourceBrush("ScoreNoteBrush", Brushes.Black);
        Brush line = ResourceBrush("ScoreStaffLineBrush", Brushes.Gray);
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, StripHeight));
        if (heights.Length == 0 || BarTimes is not { Count: > 0 } times || ActualWidth < 1)
        {
            return;
        }

        int bars = times.Count;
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
            float level = LevelAt(heights, times, x, unit);
            if (level >= QuietLevel)
            {
                double height = Math.Max(1, level * StripHeight);
                drawingContext.DrawRectangle(wave, null, new Rect(x, middle - (height / 2), 1, height));
            }
        }

        drawingContext.Pop();
    }

    /// <summary>The loudest sample of the file's time that the pixel column at x covers: its place in its bar gives a time of the song, less the offset a time of the file.</summary>
    private float LevelAt(float[] peaks, IReadOnlyList<(double Start, double End)?> times, double x, double unit)
    {
        int bar = Math.Min(times.Count - 1, (int)(x / unit));
        // Skipped here: an empty stretch would still give the level of one short piece.
        if (times[bar] is not { } time)
        {
            return 0;
        }

        double barSeconds = time.End - time.Start;
        double songFrom = time.Start + (((x / unit) - bar) * barSeconds);
        double songTo = songFrom + (barSeconds / unit);
        return BackingWaveform.PeakBetween(peaks, songFrom - OffsetSeconds, songTo - OffsetSeconds);
    }

    private static Brush ResourceBrush(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;
}
